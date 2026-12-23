using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Wires up the subway cab model at runtime: finds the parts by name, makes buttons/levers/switches
    /// touchable, runs a tiny traction model (speed, brake pressure, gauges), builds a moving track outside
    /// and drives the Cab_HUD Canvas placed in the scene (CabHud). Added automatically by CabBootstrap to any model that contains "Mascon_Lever".
    /// </summary>
    public class CabController : MonoBehaviour
    {
        public static readonly string[] NotchNames = { "EB", "B3", "B2", "B1", "N", "P1", "P2", "P3", "P4" };
        public static readonly string[] ReverserNames = { "F", "N", "R" };

        [Header("Options")]
        public bool buildTrack = true;
        [Tooltip("Drive through the Subway_Tunnel placed in the scene (if there is one) instead of building the open-air track.")]
        public bool useTunnel = true;
        public bool addCabLight = true;
        public bool showHud = true;

        [Header("State (read only)")]
        public float speedKmh;
        public float brakeCylinder;
        [Tooltip("Current acceleration, km/h per second (negative while slowing).")]
        public float accelKmhS;
        public bool doorOpen;
        float _pitch;

        public NotchLever mascon;
        public NotchLever reverser;
        GaugeNeedle _gSpeed, _gBrakeCyl, _gMainRes;

        Dictionary<string, Transform> _parts;
        float _unit = 1f;

        // frame of the model: Blender +Y = toward windshield, +Z = up
        public Vector3 Forward => transform.TransformDirection(Vector3.up).normalized;
        public Vector3 Up => transform.TransformDirection(Vector3.forward).normalized;
        public Vector3 Target => transform.TransformPoint(new Vector3(0f, 0.55f, 0.95f));
        public Vector3 DriverPoint => transform.TransformPoint(new Vector3(0f, -0.6f, 1.3f));

        static readonly Regex KeyNames = new Regex("^(Keypad_|ATC_Key|ATC_Func|Phone_Key)");
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            { "Btn_Emergency_L", "비상정지" }, { "Btn_Emergency_R", "비상정지" },
            { "Btn_DoorOpen", "출입문 열기" }, { "Btn_DoorClose", "출입문 닫기" },
            { "Btn_Horn", "기적" }, { "Lamp_Amber", "경고등" },
            { "Rotary_Mode", "운전모드" }, { "Rotary_Headlight", "전조등" }, { "Rotary_Selector", "운전실 공조" },
            { "KeySwitch_Master", "운전실 키" },
            { "Btn_PantoUp", "팬터 상승" }, { "Btn_PantoDown", "팬터 하강" }, { "Btn_MCB", "주차단기" }, { "Btn_Reset", "리셋" },
            { "Btn_CabLight", "운전실등" }, { "Btn_RoomLight", "객실등" }, { "Btn_Wiper", "와이퍼" }, { "Btn_Washer", "세척" },
            { "Btn_Buzzer", "차장 호출" }, { "Btn_Cool", "객실 냉방" }, { "Btn_Heat", "객실 난방" }, { "Btn_Vent", "환기" },
            { "Btn_Defrost", "성에 제거" }, { "Btn_ATS", "ATS 확인" }, { "Btn_PA", "안내방송" }, { "Btn_EmgLight", "비상등" },
            { "Btn_Parking", "주차제동" },
        };

        void Awake()
        {
            _unit = Mathf.Abs(transform.lossyScale.x) > 1e-4f ? Mathf.Abs(transform.lossyScale.x) : 1f;
            _parts = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (!_parts.ContainsKey(t.name)) _parts.Add(t.name, t);

            ApplyMaterials();
            SetupButtons();
            SetupSwitches();
            SetupLevers();
            SetupGauges();
            SetupTcmsScreen();
            if (addCabLight) AddCabLight();
            if (buildTrack)
            {
                _route = FindInScenes<SubwayRoute>();
                if (_route != null) _route.Attach(this);                 // drive along the line placed in the scene
                else if (useTunnel) _tunnel = FindInScenes<SubwayTunnel>();
                if (_route == null && _tunnel == null) BuildTrack();
            }
            SetupCamera();
            SetupAudio();
            if (showHud)
            {
                _hud = FindInScenes<CabHud>();                 // the Cab_HUD Canvas placed in the scene
                if (_hud != null) _hud.Bind(this);
                else Debug.LogWarning("[SubwayCab] No Cab_HUD (CabHud) found in the scene; the driver HUD is not shown.");
            }
        }

        Transform Part(string n) => _parts.TryGetValue(n, out var t) ? t : null;

        // ------------------------------------------------------------------ setup
        /// <summary>Makes sure the textured cab materials really carry their textures (and reports what it found).</summary>
        static void BindTextures()
        {
            foreach (var n in new[] { "Cab_Glow", "Cab_Decals", "Cab_Floor" })
            {
                var m = Resources.Load<Material>("SubwayCabMaterials/" + n);
                var t = Resources.Load<Texture2D>("SubwayCabMaterials/" + n + "_Tex");
                Texture bound = m != null && m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                Debug.Log($"[SubwayCab] {n}: material={(m != null ? m.shader.name : "missing")}, texture={(t != null ? t.width + "x" + t.height + " " + t.format : "missing")}, bound={(bound != null ? bound.name : "none")}");
                if (m == null || t == null || bound == t) continue;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t);
            }
        }

        void ApplyMaterials()
        {
            BindTextures();
            // materials created by the editor script (Tools > Subway Cab) live in Resources/SubwayCabMaterials
            var cache = new Dictionary<string, Material>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.Replace(" (Instance)", "");
                    if (!cache.TryGetValue(n, out var m)) { m = Resources.Load<Material>("SubwayCabMaterials/" + n); cache[n] = m; }
                    if (m != null && m != mats[i]) { mats[i] = m; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        T AddControl<T>(Transform t, string id) where T : CabControl
        {
            var c = t.gameObject.AddComponent<T>();
            c.cab = this;
            c.label = Labels.TryGetValue(id, out var l) ? l : id;
            return c;
        }

        void AddSphere(Transform t, float radius, float z)
        {
            var col = t.gameObject.AddComponent<SphereCollider>();
            float s = Mathf.Max(1e-4f, Mathf.Abs(t.lossyScale.x));
            col.isTrigger = true;
            col.radius = radius * _unit / s;
            col.center = new Vector3(0f, 0f, z * _unit / s);
        }

        void SetupButtons()
        {
            foreach (var t in new List<Transform>(_parts.Values))
            {
                if (t.name.EndsWith("_Cap") && t.parent != null)
                {
                    var grp = t.parent;
                    var b = AddControl<PushButton>(grp, grp.name);
                    b.latching = !(grp.name.StartsWith("Btn_Door") || grp.name == "Btn_Horn" || grp.name.StartsWith("Btn_Emergency"));
                    b.Init(t);
                    AddSphere(grp, 0.022f, 0.012f);
                }
                else if (KeyNames.IsMatch(t.name) && t.GetComponent<MeshFilter>() != null)
                {
                    AddControl<KeyButton>(t, t.name);
                    var box = t.gameObject.AddComponent<BoxCollider>();
                    box.isTrigger = true;
                    box.size *= 1.35f;
                }
            }
        }

        Transform MakePivot(Transform group, params string[] childNames)
        {
            var pivot = new GameObject(group.name + "_Pivot").transform;
            pivot.SetParent(group, false);
            foreach (var n in childNames)
            {
                var c = Part(n);
                if (c != null) c.SetParent(pivot, true);
            }
            return pivot;
        }

        void SetupSwitches()
        {
            foreach (var t in new List<Transform>(_parts.Values))
            {
                if (!t.name.StartsWith("Rotary_") || Part(t.name + "_Knob") == null) continue;
                var r = AddControl<RotarySwitch>(t, t.name);
                r.pivot = MakePivot(t, t.name + "_Knob", t.name + "_Pointer");
                AddSphere(t, 0.03f, 0.012f);
            }
            var key = Part("KeySwitch_Master");
            if (key != null)
            {
                var k = AddControl<RotarySwitch>(key, key.name);
                k.pivot = MakePivot(key, "KeySwitch_Master_Key", "KeySwitch_Master_KeyHead");
                k.angles = new[] { 0f, 90f };   // OFF (up) -> ON (right)
                k.index = 0;
                AddSphere(key, 0.03f, 0.03f);
            }
        }

        void SetupLevers()
        {
            var lev = Part("Mascon_Lever");
            if (lev != null)
            {
                mascon = AddControl<NotchLever>(lev, "주간제어기");
                mascon.count = 9; mascon.neutral = 4; mascon.index = 4; mascon.stepDegrees = 8f;
                mascon.Init(DriverPoint, 0.16f);
                mascon.onChanged = _ => { };
                var box = lev.gameObject.AddComponent<BoxCollider>();
                float s = Mathf.Max(1e-4f, Mathf.Abs(lev.lossyScale.x));
                box.isTrigger = true;
                box.center = new Vector3(0f, 0f, 0.15f) * _unit / s;
                box.size = new Vector3(0.2f, 0.08f, 0.12f) * _unit / s;
            }
            var rev = Part("Reverser_Lever");
            if (rev != null)
            {
                reverser = AddControl<NotchLever>(rev, "역전기");
                reverser.count = 3; reverser.neutral = 1; reverser.index = 1; reverser.stepDegrees = 20f;
                reverser.tapCycles = true;
                reverser.Init(DriverPoint, 0.075f);
                AddSphere(rev, 0.04f, 0.07f);
            }
        }

        GaugeNeedle Gauge(string name, float v0)
        {
            var g = Part(name);
            var n = Part(name + "_Needle");
            if (g == null || n == null) return null;
            var gn = g.gameObject.AddComponent<GaugeNeedle>();
            gn.Init(n, v0);
            return gn;
        }

        void SetupGauges()
        {
            _gSpeed = Gauge("Gauge_Speed", 0f);                       // 0-120 km/h dial
            _gBrakeCyl = Gauge("Gauge_BrakeCylinder", 0.03f);         // 0-10 kgf/cm2 dials
            _gMainRes = Gauge("Gauge_MainReservoir", 0.82f);
        }

        /// <summary>
        /// Puts the TCMS train-status image on the right-hand monitor (Monitor_TCMS_Right):
        /// hides the placeholder tiles and lays a textured quad over the screen.
        /// </summary>
        void SetupTcmsScreen()
        {
            var mon = Part("Monitor_TCMS_Right");
            if (mon == null) return;
            var tex = Resources.Load<Texture2D>("SubwayCabMaterials/TCMS_Screen");
            if (tex == null) { Debug.LogWarning("[SubwayCab] Resources/SubwayCabMaterials/TCMS_Screen.png not found."); return; }
            tex.wrapMode = TextureWrapMode.Clamp;

            // built at runtime: clone an emissive Lit screen material (keeps the shader variant in builds)
            Material mat;
            var basis = Resources.Load<Material>("SubwayCabMaterials/Screen_Background");
            if (basis != null)
            {
                mat = new Material(basis) { name = "Screen_TCMS (Runtime)" };
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.15f, 0.15f, 0.15f, 1f));
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", tex);
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(0.95f, 0.95f, 0.95f, 1f));
            }
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Unlit/Texture");
                if (sh == null) return;
                mat = new Material(sh) { name = "Screen_TCMS (Runtime)" };
                mat.mainTexture = tex;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            }

            foreach (Transform c in mon)
                if (c.name.StartsWith("Monitor_TCMS_Right_Tile") || c.name == "Monitor_TCMS_Right_Header")
                    c.gameObject.SetActive(false);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Monitor_TCMS_Right_Display";
            Destroy(quad.GetComponent<Collider>());
            quad.GetComponent<Renderer>().sharedMaterial = mat;
            quad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // screen size in the model: monitor 0.34 x 0.27 m, glass 86% x 80%, centred 6 mm up, surface at z 0.032
            const float w = 0.34f * 0.86f, h = 0.27f * 0.8f;
            Vector3 n = mon.forward;                                 // panel normal (out of the screen)
            Vector3 up = mon.TransformDirection(Vector3.up).normalized; // up the panel
            quad.transform.SetParent(mon, false);
            quad.transform.position = mon.TransformPoint(new Vector3(0f, 0.006f, 0.0328f));
            quad.transform.rotation = Quaternion.LookRotation(-n, up);  // quad faces the viewer, image upright
            float s = Mathf.Max(1e-4f, Mathf.Abs(mon.lossyScale.x));
            quad.transform.localScale = new Vector3(w * _unit / s, h * _unit / s, 1f);
        }

        void AddCabLight()
        {
            var go = new GameObject("Cab_CeilingLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -0.4f, 2.05f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 4f * _unit;
            l.intensity = 0.6f;  // kept low so the tunnel outside stays visible
            l.color = new Color(1f, 0.96f, 0.9f);
            l.shadows = LightShadows.None;
        }

        void SetupCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            var rig = cam.GetComponent<CabCameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CabCameraRig>();
            rig.cab = this;
        }

        // ------------------------------------------------------------------ track outside
        readonly List<Transform> _sleepers = new List<Transform>();
        readonly List<Transform> _poles = new List<Transform>();
        float _trackOffset;
        SubwayTunnel _tunnel;
        SubwayRoute _route;
        const float SleeperSpacing = 0.6f;

        Transform Block(Transform parent, string n, Vector3 pos, Vector3 size, string matName)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = n;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var m = Resources.Load<Material>("SubwayCabMaterials/" + matName);
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
            return go.transform;
        }

        void BuildTrack()
        {
            var track = new GameObject("Cab_Track").transform;
            track.SetPositionAndRotation(transform.position, transform.rotation);
            track.localScale = Vector3.one * _unit;
            Block(track, "Ground", new Vector3(0f, 100f, -0.47f), new Vector3(60f, 200f, 0.02f), "Track_Ground");
            foreach (float x in new[] { -0.72f, 0.72f, 3.3f, 4.74f, -3.3f, -4.74f })
                Block(track, "Rail", new Vector3(x, 100f, -0.33f), new Vector3(0.07f, 200f, 0.15f), "Track_Rail");
            for (int lane = -1; lane <= 1; lane++)
                for (int i = 0; i < 150; i++)
                    _sleepers.Add(Block(track, "Sleeper", new Vector3(lane * 4.02f, 1.4f + i * SleeperSpacing, -0.4f),
                        new Vector3(2.4f, 0.22f, 0.1f), "Track_Sleeper"));
            for (int i = 0; i < 24; i++)
                _poles.Add(Block(track, "Pole", new Vector3(i % 2 == 0 ? -2.4f : 2.4f, 4f + (i / 2) * 12f, 2f),
                    new Vector3(0.18f, 0.18f, 5f), "Track_Pole"));
        }

        static T FindInScenes<T>() where T : Component
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var c = root.GetComponentInChildren<T>(true);
                    if (c != null) return c;
                }
            }
            return null;
        }

        void MoveTrack(float metres)
        {
            if (_route != null) _route.Advance(metres);
            if (_tunnel != null) _tunnel.Advance(metres);
            if (_sleepers.Count == 0 || Mathf.Abs(metres) < 1e-6f) return;
            _trackOffset = Mathf.Repeat(_trackOffset + metres, SleeperSpacing);
            for (int k = 0; k < _sleepers.Count; k++)
            {
                var p = _sleepers[k].localPosition;
                p.y = 1.4f + (k % 150) * SleeperSpacing - _trackOffset;
                _sleepers[k].localPosition = p;
            }
            foreach (var pole in _poles)
            {
                var p = pole.localPosition;
                p.y -= metres;
                if (p.y < -2f) p.y += 144f;
                if (p.y > 142f) p.y -= 144f;
                pole.localPosition = p;
            }
        }

        // ------------------------------------------------------------------ simulation
        void Update()
        {
            int n = mascon != null ? mascon.index - 4 : 0;
            int rev = reverser != null ? reverser.index : 1;
            int dir = rev == 0 ? 1 : rev == 2 ? -1 : 0;
            bool eb = mascon != null && mascon.index == 0;

            // what the notch asks for (km/h per s): traction fades above ~45 km/h, running resistance grows with speed
            float want = -(0.1f + speedKmh * speedKmh * 0.00004f);
            if (n > 0 && dir != 0 && !doorOpen) want += n * 0.9f * Mathf.Min(1f, 45f / Mathf.Max(speedKmh, 1f));
            if (n < 0) want = eb ? -6f : want + n * 1.4f;
            // the train answers gradually (jerk limit), the emergency brake bites faster
            accelKmhS = Mathf.MoveTowards(accelKmhS, want, (eb ? 12f : 3f) * Time.deltaTime);
            if (speedKmh <= 0f && accelKmhS < 0f) accelKmhS = 0f;
            speedKmh = Mathf.Clamp(speedKmh + accelKmhS * Time.deltaTime, 0f, 100f);

            if (_route != null)
            {
                // body motion: nose dips under braking and lifts under power, the car rocks and bounces more the faster it goes
                float v = speedKmh / 100f, tt = Time.time;
                _pitch = Mathf.Lerp(_pitch, -accelKmhS * 0.1f, Time.deltaTime * 4f);
                float roll = (Mathf.PerlinNoise(tt * 1.3f, 0.3f) - 0.5f) * 1.2f * v;
                float bob = (Mathf.PerlinNoise(tt * 6.5f, 1.7f) - 0.5f) * 0.014f * v;
                _route.SetSway(Quaternion.Euler(_pitch, 0f, roll), bob);
            }

            float bcTarget = n < 0 ? (eb ? 1f : -n / 3f * 0.8f) : 0f;
            brakeCylinder = Mathf.Lerp(brakeCylinder, bcTarget, Time.deltaTime * 3f);

            if (_gSpeed) _gSpeed.value = speedKmh / 120f;
            if (_gBrakeCyl) _gBrakeCyl.value = 0.03f + brakeCylinder * 0.42f;
            if (_gMainRes) _gMainRes.value = 0.82f - brakeCylinder * 0.04f;

            MoveTrack(speedKmh / 3.6f * Time.deltaTime * (rev == 2 ? -1f : 1f));
        }

        public void StepMascon(int delta) { if (mascon != null) mascon.SetIndex(mascon.index + delta); }

        public void OnButton(PushButton b)
        {
            string id = b.gameObject.name;
            if (id == "Btn_Horn") { Beep(330f, 0.6f, 0.08f, true); Toast("기적"); }
            else if (id.StartsWith("Btn_Emergency")) { if (mascon != null) mascon.SetIndex(0); Toast("비상정지"); }
            else if (id == "Btn_DoorOpen")
            {
                if (speedKmh > 0.5f) Toast("주행 중엔 출입문을 열 수 없어요");
                else if (_route != null && !_route.CanOpenDoors()) Toast("승강장 정차 위치가 아니에요");
                else { doorOpen = true; Toast("출입문 열림"); }
            }
            else if (id == "Btn_DoorClose") { doorOpen = false; Toast("출입문 닫힘"); }
            else if (Labels.ContainsKey(id)) Toast(b.label + (b.lit ? " 켜짐" : " 꺼짐"));
        }

        // ------------------------------------------------------------------ audio
        AudioSource _audio;
        readonly Dictionary<int, AudioClip> _clips = new Dictionary<int, AudioClip>();

        void SetupAudio()
        {
            var cam = Camera.main;
            _audio = (cam != null ? cam.gameObject : gameObject).AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
        }

        public void Click() => Beep(1500f, 0.025f);

        public void Beep(float freq, float dur, float vol = 0.25f, bool saw = false)
        {
            if (_audio == null) return;
            int key = Mathf.RoundToInt(freq) * 10000 + Mathf.RoundToInt(dur * 1000f) * 2 + (saw ? 1 : 0);
            if (!_clips.TryGetValue(key, out var clip))
            {
                const int rate = 44100;
                int len = Mathf.Max(1, Mathf.RoundToInt(rate * dur));
                var data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)rate;
                    float ph = t * freq % 1f;
                    float w = saw ? ph * 2f - 1f : (ph < 0.5f ? 1f : -1f);
                    if (saw) w = 0.6f * w + 0.4f * ((t * freq * 1.26f % 1f) * 2f - 1f); // two-tone horn
                    data[i] = w * Mathf.Exp(-4f * i / (float)len);
                }
                clip = AudioClip.Create("beep" + key, len, 1, rate, false);
                clip.SetData(data, 0);
                _clips[key] = clip;
            }
            _audio.PlayOneShot(clip, vol);
        }

        // ------------------------------------------------------------------ HUD (Cab_HUD Canvas in the scene, see CabHud)
        CabHud _hud;

        public void Toast(string s) { if (_hud != null) _hud.ShowToast(s); }

        public bool IsOverHud(Vector2 screenPos) => showHud && _hud != null && _hud.Contains(screenPos);

        /// <summary>Text for the next-station line ("" when there is no route).</summary>
        public string StationInfo()
        {
            if (_route == null) return "";
            if (_route.CurrentStation() >= 0 && speedKmh < 0.5f && _route.CanOpenDoors() && _route.NextStop(out var nm, out var d))
            {
                string stopTxt = Mathf.Abs(d) < 1.5f ? "정위치" : (d > 0 ? d.ToString("0") + "m 부족" : (-d).ToString("0") + "m 지나침");
                return nm + "역 정차중  ·  " + stopTxt;
            }
            if (_route.NextStop(out var nm2, out var d2))
                return d2 > 0.5f ? "다음역  " + nm2 + "  ·  정차위치까지 " + d2.ToString("0") + "m" : nm2 + "  ·  정차위치 " + (-d2).ToString("0") + "m 지나침";
            return "";
        }

        public CabControl Pick(Camera cam, Vector2 screenPos)
        {
            var ray = cam.ScreenPointToRay(screenPos);
            var hits = Physics.RaycastAll(ray, 6f * _unit, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            CabControl result = null;
            foreach (var h in hits)
            {
                var c = h.collider.GetComponentInParent<CabControl>();
                if (c != null && c.cab == this && h.distance < best) { best = h.distance; result = c; }
            }
            return result;
        }
    }
}

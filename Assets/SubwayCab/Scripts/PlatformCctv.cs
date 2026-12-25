using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// The platform cameras on the cab's small monitor (Monitor_Camera), on Subway_Line. While the train stands at a
    /// station with its doors open, the monitor's two panes show the platform seen from its two ends, looking along
    /// the train; the rest of the time the monitor keeps its own picture. The cameras only render while shown.
    /// </summary>
    [RequireComponent(typeof(SubwayRoute))]
    public class PlatformCctv : MonoBehaviour
    {
        [Tooltip("Which side of the track the platforms are on (1 = right of travel, -1 = left).")]
        public float side = 1f;
        [Tooltip("How far from the track centre the cameras hang, metres (the platform edge is at about 1.6).")]
        public float lateral = 2.7f;
        [Tooltip("Camera height above the platform, metres.")]
        public float height = 2.7f;
        [Tooltip("Distance of each camera from its end of the platform, metres.")]
        public float fromEnd = 3f;
        [Tooltip("The rear camera comes no further back than this behind the last car (a platform can be much longer than the train).")]
        public float behindTrain = 14f;
        public float fieldOfView = 52f;
        public Vector2Int resolution = new Vector2Int(384, 200);
        [Tooltip("Keep showing the platform this long after the doors have closed, seconds.")]
        public float holdAfterClose = 3f;
        [Tooltip("How far the picture sits above the monitor glass, metres in the model. Raise it if the picture is hidden inside the monitor.")]
        public float surface = 0.004f;
        [Tooltip("Moves the picture on the monitor: right and up, metres in the model.")]
        public Vector2 nudge;

        SubwayRoute _route;
        Camera _front, _rear;
        GameObject _panes;
        int _station = -1;
        float _hold;

        void Awake() { _route = GetComponent<SubwayRoute>(); }

        void Build(CabController cab)
        {
            // Where the monitor's glass is. The cab model has no separate monitor part (its screens are painted on the
            // console), so the place is worked out from the keypad keys beside it: in the model the middle of the glass
            // lies 120 mm left of and 44 mm below the top-left key, and the keys are 24 mm apart.
            Transform k00 = null, k02 = null, k30 = null;
            foreach (var t in cab.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Keypad_00") k00 = t; else if (t.name == "Keypad_02") k02 = t; else if (t.name == "Keypad_30") k30 = t;
            }
            if (k00 == null || k02 == null || k30 == null)
            {
                Debug.LogWarning("[SubwayCab] Keypad_00/02/30 not found in the cab; platform cameras are off.");
                enabled = false;
                return;
            }
            Vector3 across = k02.position - k00.position, down = k30.position - k00.position;
            float unit = across.magnitude / 0.048f;                       // model metres to world
            Vector3 right = across.normalized, up = -down.normalized;
            Vector3 n = Vector3.Cross(right, up).normalized;
            if (Vector3.Dot(n, cab.DriverPoint - k00.position) < 0f) n = -n;      // out of the screen, toward the driver
            Vector3 centre = k00.position + (-0.12f * right - 0.044f * up + (0.028f + surface) * n + nudge.x * right + nudge.y * up) * unit;

            _panes = new GameObject("Monitor_Camera_Live");
            var basis = Resources.Load<Material>("SubwayCabMaterials/Screen_Background");
            // the glass is 0.146 x 0.16 m: two panes, one above the other
            const float w = 0.142f, h = 0.076f;

            Camera Pane(string name, float y)
            {
                var rt = new RenderTexture(Mathf.Max(64, resolution.x), Mathf.Max(64, resolution.y), 16) { name = name };
                Material mat;
                if (basis != null)
                {
                    mat = new Material(basis) { name = name + " (Runtime)" };
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.1f, 0.1f, 0.1f, 1f));
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", rt);
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.white);
                }
                else
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                    if (sh == null) sh = Shader.Find("Unlit/Texture");
                    mat = new Material(sh) { name = name + " (Runtime)", mainTexture = rt };
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);
                }
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = name;
                Destroy(quad.GetComponent<Collider>());
                var r = quad.GetComponent<Renderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                quad.transform.SetParent(_panes.transform, false);
                quad.transform.position = centre + up * (y * unit);
                quad.transform.rotation = Quaternion.LookRotation(-n, up);
                quad.transform.localScale = new Vector3(w * unit, h * unit, 1f);

                var go = new GameObject(name + "_Camera");
                go.transform.SetParent(transform, false);
                var cam = go.AddComponent<Camera>();
                cam.targetTexture = rt;
                cam.fieldOfView = fieldOfView;
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = 160f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.03f, 0.03f, 0.035f);
                cam.enabled = false;
                return cam;
            }
            _front = Pane("Cctv_Front", 0.04f);        // upper pane: from the front end, looking back along the train
            _rear = Pane("Cctv_Rear", -0.04f);         // lower pane: from the rear end, looking forward
            _panes.transform.SetParent(cab.transform, true);       // rides with the cab from here on
            _panes.SetActive(false);
        }

        /// <summary>Hangs a camera over the platform at route distance d, looking along it toward distance `toward`.</summary>
        void Aim(Camera cam, float d, float toward)
        {
            _route.Sample(d, out var p, out var dir);
            _route.Sample(toward, out var q, out var dirQ);
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized, rightQ = Vector3.Cross(Vector3.up, dirQ).normalized;
            float top = _route.cabFloorAboveGround;                              // platform level = the train's floor
            Vector3 eye = p + right * (side * lateral) + Vector3.up * (top + height);
            Vector3 look = q + rightQ * (side * 1.9f) + Vector3.up * (top + 1.1f);   // the door line, at chest height
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
        }

        void LateUpdate()
        {
            var cab = _route.Cab;
            if (cab == null) return;
            if (_panes == null) { Build(cab); if (_panes == null) return; }

            int here = cab.doorOpen ? _route.CurrentStation() : -1;
            if (here >= 0) _hold = holdAfterClose; else _hold -= Time.deltaTime;
            bool show = here >= 0 || (_hold > 0f && _station >= 0);
            if (here >= 0 && here != _station)
            {
                _station = here;
                float total = _route.Length, stop = _route.stationStops[here];
                float lenBack = Mathf.Repeat(stop - _route.stationStarts[here], total), lenAhead = Mathf.Repeat(_route.stationEnds[here] - stop, total);
                var train = TrainConsist.Instance;
                float trainLen = TrainCar.FrontOffset + (train != null ? train.cars.Count : 1) * TrainCar.Pitch;
                float ahead = Mathf.Max(1f, lenAhead - fromEnd);
                float back = Mathf.Min(Mathf.Max(1f, lenBack - fromEnd), trainLen + behindTrain);
                Aim(_front, stop + ahead, stop + ahead - 25f);
                Aim(_rear, stop - back, stop - back + 25f);
            }
            if (!show) _station = -1;
            if (_panes.activeSelf != show)
            {
                _panes.SetActive(show);
                _front.enabled = _rear.enabled = show;
            }
        }
    }
}

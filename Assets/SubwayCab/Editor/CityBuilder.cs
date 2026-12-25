using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubwayCab
{
    /// <summary>Collects boxes into one mesh with a sub-mesh per material (world coordinates).</summary>
    class MeshBuilder
    {
        readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<Material> _mats = new List<Material>();
        readonly List<List<int>> _tris = new List<List<int>>();

        List<int> Sub(Material m)
        {
            int i = _mats.IndexOf(m);
            if (i < 0) { _mats.Add(m); _tris.Add(new List<int>()); i = _mats.Count - 1; }
            return _tris[i];
        }

        // one rectangle: normal n, "up" b; the third direction is n x b. uvMetres > 0 tiles the texture every that many metres.
        void Face(Matrix4x4 m, Vector3 c, Vector3 n, Vector3 b, float halfT, float halfB, Material mat, float uvMetres, Vector2 uvOff)
        {
            Vector3 T = Vector3.Cross(n, b) * halfT, B = b * halfB;
            int i = _v.Count;
            _v.Add(m.MultiplyPoint3x4(c - T - B)); _v.Add(m.MultiplyPoint3x4(c - T + B));
            _v.Add(m.MultiplyPoint3x4(c + T + B)); _v.Add(m.MultiplyPoint3x4(c + T - B));
            Vector3 wn = m.MultiplyVector(n).normalized;
            for (int k = 0; k < 4; k++) _n.Add(wn);
            float U = uvMetres > 0f ? 2f * halfT / uvMetres : 1f, V = uvMetres > 0f ? 2f * halfB / uvMetres : 1f;
            _uv.Add(uvOff); _uv.Add(uvOff + new Vector2(0f, V)); _uv.Add(uvOff + new Vector2(U, V)); _uv.Add(uvOff + new Vector2(U, 0f));
            var t = Sub(mat);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        /// <summary>A box centred at c (in m's axes). `top` = other material for the top and bottom; caps = the two Z ends.</summary>
        public void Box(Matrix4x4 m, Vector3 c, Vector3 size, Material side, Material top = null, float uvMetres = 0f, Vector2 uvOff = default, bool caps = true)
        {
            Vector3 h = size * 0.5f;
            Face(m, c + Vector3.right * h.x, Vector3.right, Vector3.up, h.z, h.y, side, uvMetres, uvOff);
            Face(m, c - Vector3.right * h.x, Vector3.left, Vector3.up, h.z, h.y, side, uvMetres, uvOff);
            if (caps)
            {
                Face(m, c + Vector3.forward * h.z, Vector3.forward, Vector3.up, h.x, h.y, side, uvMetres, uvOff);
                Face(m, c - Vector3.forward * h.z, Vector3.back, Vector3.up, h.x, h.y, side, uvMetres, uvOff);
            }
            Material t = top != null ? top : side;
            Face(m, c + Vector3.up * h.y, Vector3.up, Vector3.forward, h.x, h.z, t, 0f, default);
            Face(m, c - Vector3.up * h.y, Vector3.down, Vector3.forward, h.x, h.z, t, 0f, default);
        }

        /// <summary>A bar of w x h from a to b (world points).</summary>
        public void Beam(Vector3 a, Vector3 b, float w, float h, Material mat, float extra = 0f, bool caps = true)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector3 up = Mathf.Abs(d.y) > 0.98f * len ? Vector3.forward : Vector3.up;
            Box(Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(d, up), Vector3.one), Vector3.zero, new Vector3(w, h, len + extra), mat, null, 0f, default, caps);
        }

        public Mesh Build(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(_v); mesh.SetNormals(_n); mesh.SetUVs(0, _uv);
            mesh.subMeshCount = _mats.Count;
            for (int i = 0; i < _mats.Count; i++) mesh.SetTriangles(_tris[i], i);
            mesh.RecalculateBounds();
            materials = _mats.ToArray();
            return mesh;
        }
    }

    /// <summary>
    /// Tools > Subway Cab > Build City: opens up a stretch of the line (StationDressing: openAirStart..openAirEnd) and
    /// builds a city around it. The tunnel pieces and lamps of that stretch are switched off (not deleted); in their
    /// place come a double-track viaduct with parapets, railings, a second track, catenary gantries and wires, a portal
    /// at each end, blocks of buildings with lit windows on snowy ground, and a concrete cover over the rest of the
    /// line so the tunnels cannot be seen from outside. Everything is under "City" (meshes in Assets/SubwayCab/City);
    /// its OpenAirZone fades daylight in and out and runs the snow, and "Oncoming_Train" runs the other way on the
    /// second track. Remove City puts the tunnel back.
    /// </summary>
    [InitializeOnLoad]
    public static class CityBuilder
    {
        const string Folder = "Assets/SubwayCab/City";
        const string Marker = "Library/SubwayCity3.applied";
        const string UndoName = "Build City";

        static CityBuilder() { EditorApplication.delayCall += AutoApplyOnce; }

        static void AutoApplyOnce()
        {
            if (File.Exists(Marker) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var route = StationDressingBuilder.FindRoute();
            if (route == null) return;
            File.WriteAllText(Marker, "The city was built once; use Tools > Subway Cab > Build City to rebuild.");
            Build(route);
        }

        [MenuItem("Tools/Subway Cab/Build City")]
        static void BuildMenu()
        {
            var route = StationDressingBuilder.FindRoute();
            if (route == null) { EditorUtility.DisplayDialog("Subway Cab", "No Subway_Line (SubwayRoute) in the open scene.", "OK"); return; }
            Build(route);
        }

        [MenuItem("Tools/Subway Cab/Remove City")]
        static void RemoveMenu()
        {
            var route = StationDressingBuilder.FindRoute();
            if (route == null) return;
            Remove(route);
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
        }

        static OpenAirZone FindZone(SubwayRoute route)
        {
            foreach (var root in route.gameObject.scene.GetRootGameObjects())
            {
                var z = root.GetComponent<OpenAirZone>();
                if (z != null) return z;
            }
            return null;
        }

        internal static void Remove(SubwayRoute route)
        {
            var zone = FindZone(route);
            if (zone == null) return;
            foreach (var go in zone.hidden)
                if (go != null) { Undo.RecordObject(go, UndoName); go.SetActive(true); }
            Undo.DestroyObjectImmediate(zone.gameObject);
        }

        // ------------------------------------------------------------------ the line as a table
        static Vector3[] _pts;
        static float[] _cum;

        static void Table(SubwayRoute route)
        {
            _pts = route.points;
            _cum = new float[_pts.Length + 1];
            for (int i = 0; i < _pts.Length; i++) _cum[i + 1] = _cum[i] + Vector3.Distance(_pts[i], _pts[(i + 1) % _pts.Length]);
        }

        /// <summary>Distance along the line of the point nearest to p; gap = how far p is from the line (in plan).</summary>
        static float Nearest(Vector3 p, out float gap)
        {
            float best = float.MaxValue, at = 0f;
            for (int i = 0; i < _pts.Length; i++)
            {
                Vector3 a = _pts[i], ab = _pts[(i + 1) % _pts.Length] - a, ap = p - a;
                ab.y = 0f; ap.y = 0f;
                float l2 = ab.sqrMagnitude;
                float t = l2 > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / l2) : 0f;
                float d2 = (ap - ab * t).sqrMagnitude;
                if (d2 < best) { best = d2; at = _cum[i] + t * (_cum[i + 1] - _cum[i]); }
            }
            gap = Mathf.Sqrt(best);
            return at;
        }

        static bool WorldBounds(Transform t, out Bounds b)
        {
            b = new Bounds();
            bool has = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return has;
        }

        // ------------------------------------------------------------------ assets
        internal static Material Mat(string name, Color c, float smooth, Texture2D tex = null, Texture2D emission = null)
        {
            StationDressingBuilder.EnsureFolder(Folder + "/Materials");
            string path = Folder + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var basis = Resources.Load<Material>("SubwayCabMaterials/Wall_OffWhite");
                m = basis != null ? new Material(basis) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            if (emission != null && m.HasProperty("_EmissionMap"))
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
                m.SetTexture("_EmissionMap", emission);
                m.SetColor("_EmissionColor", Color.white * 1.1f);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Paints the building facade: 8 x 8 windows (3.2 m each), a fifth of them lit, and the matching glow map.</summary>
        static void Facade(out Texture2D albedo, out Texture2D emission)
        {
            const int N = 512, cells = 8, cs = N / cells;
            var rng = new System.Random(11);
            var a = new Color32[N * N];
            var e = new Color32[N * N];
            for (int cy = 0; cy < cells; cy++)
                for (int cx = 0; cx < cells; cx++)
                {
                    bool lit = rng.NextDouble() < 0.2;
                    float shade = 0.85f + 0.15f * (float)rng.NextDouble();
                    for (int py = 0; py < cs; py++)
                        for (int px = 0; px < cs; px++)
                        {
                            float grain = 0.97f + 0.03f * (float)rng.NextDouble();
                            Color c = new Color(0.80f, 0.80f, 0.78f) * grain, em = Color.black;
                            if (py < 5) c *= 0.72f;                                           // floor slab line
                            else if (px >= 9 && px < 55 && py >= 14 && py < 52)               // window
                            {
                                bool frame = px < 11 || px >= 53 || py < 16 || py >= 50 || (px >= 31 && px < 33);
                                if (frame) c = new Color(0.30f, 0.32f, 0.34f);
                                else if (lit) { c = new Color(1f, 0.84f, 0.55f) * shade; em = c * 0.9f; }
                                else { float g = 0.16f + 0.10f * (py - 14) / 38f; c = new Color(g, g * 1.12f, g * 1.3f); }
                            }
                            c.a = 1f; em.a = 1f;
                            int i = (cy * cs + py) * N + cx * cs + px;
                            a[i] = c; e[i] = em;
                        }
                }
            albedo = SaveTexture("Facade", a, N);
            emission = SaveTexture("Facade_Glow", e, N);
        }

        static Texture2D SaveTexture(string name, Color32[] pixels, int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.SetPixels32(pixels);
            t.Apply();
            StationDressingBuilder.EnsureFolder(Folder);
            string path = Folder + "/" + name + ".png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void SaveMesh(Mesh mesh)
        {
            StationDressingBuilder.EnsureFolder(Folder);
            string path = Folder + "/" + mesh.name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
        }

        static float Ray(Vector3 from, Vector3 dir, float max, float fallback, float lo, float hi)
        {
            float d = Physics.Raycast(from, dir, out var hit, max, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : fallback;
            return d < lo || d > hi ? fallback : d;
        }

        // ------------------------------------------------------------------ build
        internal static void Build(SubwayRoute route)
        {
            Undo.SetCurrentGroupName(UndoName);
            Remove(route);
            route.RefreshTable();
            Table(route);
            float total = route.Length;
            var opt = route.GetComponent<StationDressing>();
            if (opt == null) opt = Undo.AddComponent<StationDressing>(route.gameObject);
            float wantA = opt.openAirStart, wantB = opt.openAirEnd, drop = Mathf.Max(3f, opt.viaductHeight);

            // ---- switch off the tunnel pieces that lie wholly inside the stretch; the portals go where they end
            var hidden = new List<GameObject>();
            float A = float.MaxValue, B = float.MinValue;
            Transform tunnel = route.transform.Find("Tunnel");
            if (tunnel != null)
                foreach (Transform c in tunnel)
                {
                    if (!WorldBounds(c, out var b)) continue;
                    float dc = Nearest(b.center, out _);
                    var bent = c.GetComponent<BentMesh>();
                    float half;
                    if (bent != null) half = bent.arcLength * 0.5f;
                    else { route.Sample(dc, out _, out var dir); half = (Mathf.Abs(dir.x) * b.size.x + Mathf.Abs(dir.z) * b.size.z) * 0.5f; }
                    if (dc - half < wantA - 0.5f || dc + half > wantB + 0.5f) continue;
                    hidden.Add(c.gameObject);
                    if (c.name.StartsWith("Tunnel")) { A = Mathf.Min(A, dc - half); B = Mathf.Max(B, dc + half); }
                }
            if (A >= B)
            {
                EditorUtility.DisplayDialog("Subway Cab", "No tunnel pieces found between openAirStart and openAirEnd (StationDressing on the Subway_Line).", "OK");
                return;
            }
            Transform lamps = route.transform.Find("Lamps");
            if (lamps != null)
                foreach (Transform c in lamps)
                {
                    float d = Nearest(c.position, out _);
                    if (d > A && d < B) hidden.Add(c.gameObject);
                }

            // ---- frame of the line: x = right of the direction of travel, y = above the track bed, at distance d
            float g = _pts[0].y;
            Vector3 P(float d, float x, float y)
            {
                route.Sample(d, out var p, out var dir);
                return p + Vector3.Cross(Vector3.up, dir) * x + Vector3.up * y;
            }
            Matrix4x4 Frame(float d)
            {
                route.Sample(d, out var p, out var dir);
                return Matrix4x4.TRS(p, Quaternion.LookRotation(dir, Vector3.up), Vector3.one);
            }
            float Turn(float d0, float d1)
            {
                route.Sample(d0, out _, out var a); route.Sample(d1, out _, out var b);
                return Vector3.Angle(a, b) * Mathf.Deg2Rad;
            }

            // tunnel opening, measured just inside each portal
            Physics.SyncTransforms();
            void Opening(float d, out float left, out float right, out float height)
            {
                route.Sample(d, out var p, out var dir);
                Vector3 r = Vector3.Cross(Vector3.up, dir), o = p + Vector3.up * 2.2f;
                right = Ray(o, r, 9f, 2.9f, 1.7f, 6.5f);
                left = Ray(o, -r, 9f, 2.9f, 1.7f, 6.5f);
                height = 0.4f + Ray(p + Vector3.up * 0.4f, Vector3.up, 10f, 4.6f, 3f, 9f);
            }

            // ---- materials
            Facade(out var facadeTex, out var glowTex);
            Material concrete = Mat("Concrete", new Color(0.62f, 0.62f, 0.60f), 0.2f);
            Material concreteLight = Mat("Concrete_Light", new Color(0.80f, 0.80f, 0.78f), 0.2f);
            Material coverMat = Mat("Cover", new Color(0.50f, 0.51f, 0.52f), 0.15f);
            Material gravel = Mat("Gravel", new Color(0.40f, 0.39f, 0.38f), 0.05f);
            Material sleeper = Mat("Sleeper", new Color(0.72f, 0.71f, 0.68f), 0.1f);
            Material rail = Mat("Rail", new Color(0.42f, 0.30f, 0.24f), 0.5f);
            Material steel = Mat("Steel", new Color(0.55f, 0.58f, 0.60f), 0.5f);
            Material wire = Mat("Wire", new Color(0.08f, 0.08f, 0.09f), 0.3f);
            Material dark = Mat("Tunnel_Dark", new Color(0.03f, 0.03f, 0.035f), 0f);
            Material snowGround = Mat("Snow_Ground", new Color(0.82f, 0.84f, 0.87f), 0.1f);
            Material roof = Mat("Roof", new Color(0.78f, 0.80f, 0.83f), 0.1f);
            Material[] facades =
            {
                Mat("Facade_A", new Color(1f, 1f, 1f), 0.25f, facadeTex, glowTex),
                Mat("Facade_B", new Color(0.86f, 0.80f, 0.72f), 0.25f, facadeTex, glowTex),
                Mat("Facade_C", new Color(0.72f, 0.76f, 0.82f), 0.25f, facadeTex, glowTex),
            };

            // =================================================================== structures
            var mb = new MeshBuilder();
            void Run(float d0, float d1, float x, float y, float w, float h, Material m, bool caps = true) =>
                mb.Beam(P(d0, x, y), P(d1, x, y), w, h, m, w * 0.5f * Turn(d0, d1) + 0.02f, caps);

            // ---- viaduct: deck, track beds, walkways, parapets and railings; a second (unused) track on the left
            // the second track (for the oncoming train) clears the tunnel wall, so its own mouth fits beside the tunnel's at each portal
            Opening(A - 3f, out float wlA, out float wrA, out float hoA);
            Opening(B + 3f, out float wlB, out float wrB, out float hoB);
            float second = -Mathf.Clamp(Mathf.Max(wlA, wlB) + 2.5f, 4f, 7f), deckL = second - 2.8f;
            const float deckR = 2.8f;
            // alongside an open-air platform there is no right-hand walkway, parapet or mast: the platform is there
            bool AtPlatform(float d)
            {
                if (route.stationStarts == null) return false;
                for (int i = 0; i < route.stationStarts.Length; i++)
                    if (d > route.stationStarts[i] - 1f && d < route.stationEnds[i] + 1f) return true;
                return false;
            }
            int segs = Mathf.Max(1, Mathf.CeilToInt((B - A) / 8f));
            float step = (B - A) / segs;
            for (int i = 0; i < segs; i++)
            {
                float d0 = A + i * step, d1 = d0 + step;
                Run(d0, d1, (deckL + deckR) * 0.5f, -0.47f, deckR - deckL, 0.9f, concrete);
                Run(d0, d1, 0f, 0f, 3.4f, 0.04f, gravel);
                Run(d0, d1, second, 0.04f, 3.4f, 0.12f, gravel);
                Run(d0, d1, second - 0.7175f, 0.29f, 0.07f, 0.16f, rail);
                Run(d0, d1, second + 0.7175f, 0.29f, 0.07f, 0.16f, rail);
                Run(d0, d1, (second) * 0.5f, 0.09f, 0.9f, 0.18f, concreteLight);
                bool platform = AtPlatform((d0 + d1) * 0.5f);
                foreach (float x in new[] { deckR - 0.75f, deckL + 0.75f }) if (!(platform && x > 0f)) Run(d0, d1, x, 0.15f, 0.9f, 0.3f, concreteLight);
                foreach (float x in new[] { deckR - 0.15f, deckL + 0.15f })
                {
                    if (platform && x > 0f) continue;
                    Run(d0, d1, x, 0.55f, 0.3f, 1.1f, concreteLight);
                    Run(d0, d1, x, 2.05f, 0.05f, 0.05f, steel);
                    Run(d0, d1, x, 1.6f, 0.04f, 0.04f, steel);
                    for (int k = 0; k < 4; k++) mb.Box(Frame(d0 + step * k / 4f), new Vector3(x, 1.6f, 0f), new Vector3(0.06f, 1f, 0.06f), steel);
                }
            }
            for (float d = A + 0.3f; d < B; d += 0.65f) mb.Box(Frame(d), new Vector3(second, 0.15f, 0f), new Vector3(2.5f, 0.14f, 0.24f), sleeper);
            for (float d = A + 16f; d < B - 8f; d += 32f)
            {
                var f = Frame(d);
                float cx = (deckL + deckR) * 0.5f;
                mb.Box(f, new Vector3(cx, -1.42f, 0f), new Vector3(deckR - deckL - 1.5f, 1f, 2.8f), concrete);
                mb.Box(f, new Vector3(cx, -1.92f - (drop - 1.92f) * 0.5f, 0f), new Vector3(2.6f, drop - 1.92f, 2.4f), concrete);
            }

            // ---- catenary: lattice gantries across both tracks, contact and messenger wires
            const float mastTop = 7.6f, beamLow = 6.7f;
            float mastL = deckL + 0.55f;
            for (float d = A + 12f; d < B - 4f; d += 40f)
            {
                var f = Frame(d);
                float mastR = AtPlatform(d) ? StationDecor.OpenAirFence + 0.75f : 2.25f;     // behind the platform fence
                void Bar(Vector3 a, Vector3 b, float th) => mb.Beam(f.MultiplyPoint3x4(a), f.MultiplyPoint3x4(b), th, th, steel);
                foreach (float mx in new[] { mastR, mastL })
                {
                    const float q = 0.2f;
                    for (int cx = -1; cx <= 1; cx += 2)
                        for (int cz = -1; cz <= 1; cz += 2)
                            Bar(new Vector3(mx + cx * q, 0f, cz * q), new Vector3(mx + cx * q, mastTop, cz * q), 0.07f);
                    for (int lv = 0; lv < 8; lv++)
                    {
                        float y0 = 0.4f + lv * 0.9f, y1 = y0 + 0.9f;
                        int flip = lv % 2 == 0 ? 1 : -1;
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Bar(new Vector3(mx - q, y0, s * q), new Vector3(mx + q, y0, s * q), 0.04f);
                            Bar(new Vector3(mx + s * q, y0, -q), new Vector3(mx + s * q, y0, q), 0.04f);
                            Bar(new Vector3(mx - q * flip, y0, s * q), new Vector3(mx + q * flip, y1, s * q), 0.035f);
                            Bar(new Vector3(mx + s * q, y0, -q * flip), new Vector3(mx + s * q, y1, q * flip), 0.035f);
                        }
                    }
                    mb.Box(f, new Vector3(mx, 0.25f, 0f), new Vector3(0.7f, 0.5f, 0.7f), concreteLight);
                }
                // truss beam between the masts
                for (int s = -1; s <= 1; s += 2)
                {
                    Bar(new Vector3(mastL, beamLow, s * 0.2f), new Vector3(mastR, beamLow, s * 0.2f), 0.07f);
                    Bar(new Vector3(mastL, mastTop, s * 0.2f), new Vector3(mastR, mastTop, s * 0.2f), 0.07f);
                    const int bays = 10;
                    float bay = (mastR - mastL) / bays;
                    for (int k = 0; k < bays; k++)
                    {
                        float x0 = mastL + k * bay, x1 = x0 + bay;
                        Bar(new Vector3(x0, beamLow, s * 0.2f), new Vector3(x0, mastTop, s * 0.2f), 0.04f);
                        if (k % 2 == 0) Bar(new Vector3(x0, beamLow, s * 0.2f), new Vector3(x1, mastTop, s * 0.2f), 0.04f);
                        else Bar(new Vector3(x0, mastTop, s * 0.2f), new Vector3(x1, beamLow, s * 0.2f), 0.04f);
                    }
                }
                // droppers and arms holding the wires over each track
                foreach (float tx in new[] { 0f, second })
                {
                    Bar(new Vector3(tx - 0.9f, beamLow, 0f), new Vector3(tx - 0.9f, 5.1f, 0f), 0.06f);
                    Bar(new Vector3(tx - 0.9f, 5.9f, 0f), new Vector3(tx + 0.1f, 5.9f, 0f), 0.04f);
                    Bar(new Vector3(tx - 0.9f, 5.15f, 0f), new Vector3(tx + 0.1f, 5.05f, 0f), 0.035f);
                    mb.Box(f, new Vector3(tx - 0.9f, 6.3f, 0f), new Vector3(0.12f, 0.35f, 0.12f), concreteLight);
                }
            }
            for (int i = 0; i < segs; i++)
            {
                float d0 = A + i * step, d1 = d0 + step;
                foreach (float tx in new[] { 0f, second })
                {
                    mb.Beam(P(d0, tx, 5.05f), P(d1, tx, 5.05f), 0.025f, 0.025f, wire, 0.01f);
                    mb.Beam(P(d0, tx, 5.9f), P(d1, tx, 5.9f), 0.025f, 0.025f, wire, 0.01f);
                }
                foreach (float mx in new[] { mastL }) mb.Beam(P(d0, mx, mastTop + 0.25f), P(d1, mx, mastTop + 0.25f), 0.02f, 0.02f, wire, 0.01f);
            }

            // ---- cover over the rest of the line (tunnels and stations), so they cannot be seen from outside
            const float coverHalf = 9f, coverTop = 9f;
            for (float d = B; d < A + total - 0.01f; d += 10f)
            {
                float d1 = Mathf.Min(d + 10f, A + total);
                Run(d, d1, 0f, (coverTop - drop) * 0.5f, coverHalf * 2f, coverTop + drop, coverMat, false);
            }

            // ---- portals: a wall across the end of the cover with the tunnel's opening in it, and a lighter surround
            foreach (bool entry in new[] { false, true })
            {
                float at = entry ? B : A, inside = entry ? 1f : -1f;      // +Z of the frame is the direction of travel
                float wl = entry ? wlB : wlA, wr = entry ? wrB : wrA, ho = entry ? hoB : hoA;
                var f = Frame(at + inside * 0.5f);
                float yMid = (coverTop - drop) * 0.5f, full = coverTop + drop;
                // left of the tunnel: the mouth of the second track, a pier between the two, and a dark bore behind the mouth
                const float mouthHalf = 1.65f, mouthTop = 4.7f, bore = 30f;
                float mL = second - mouthHalf, mR = second + mouthHalf, zc = inside * (bore * 0.5f + 0.5f);
                mb.Box(f, new Vector3((mL - coverHalf) * 0.5f, yMid, 0f), new Vector3(mL + coverHalf, full, 1f), coverMat);
                if (-wl - mR > 0.05f) mb.Box(f, new Vector3((mR - wl) * 0.5f, yMid, 0f), new Vector3(-wl - mR, full, 1f), coverMat);
                mb.Box(f, new Vector3(second, (mouthTop + coverTop) * 0.5f, 0f), new Vector3(mouthHalf * 2f, coverTop - mouthTop, 1f), coverMat);
                mb.Box(f, new Vector3(second, (-drop - 0.02f) * 0.5f, 0f), new Vector3(mouthHalf * 2f, drop - 0.02f, 1f), coverMat);
                mb.Box(f, new Vector3((wr - wl) * 0.5f, (-drop - 0.02f) * 0.5f, 0f), new Vector3(wl + wr, drop - 0.02f, 1f), coverMat);
                mb.Box(f, new Vector3(mL - 0.1f, mouthTop * 0.5f, zc), new Vector3(0.2f, mouthTop, bore), dark);
                mb.Box(f, new Vector3(mR + 0.1f, mouthTop * 0.5f, zc), new Vector3(0.2f, mouthTop, bore), dark);
                mb.Box(f, new Vector3(second, mouthTop + 0.1f, zc), new Vector3(mouthHalf * 2f + 0.4f, 0.2f, bore), dark);
                mb.Box(f, new Vector3(second, -0.1f, zc), new Vector3(mouthHalf * 2f, 0.2f, bore), dark);
                mb.Box(f, new Vector3(second, mouthTop * 0.5f, inside * (bore + 0.6f)), new Vector3(mouthHalf * 2f, mouthTop, 0.2f), dark);
                mb.Box(f, new Vector3(second, mouthTop + 0.3f, -inside * 0.6f), new Vector3(mouthHalf * 2f + 1.2f, 0.6f, 0.4f), concreteLight);
                mb.Box(f, new Vector3(mL - 0.3f, mouthTop * 0.5f + 0.3f, -inside * 0.6f), new Vector3(0.6f, mouthTop + 0.6f, 0.4f), concreteLight);
                mb.Box(f, new Vector3((coverHalf + wr) * 0.5f, yMid, 0f), new Vector3(coverHalf - wr, full, 1f), coverMat);
                mb.Box(f, new Vector3((wr - wl) * 0.5f, (ho + coverTop) * 0.5f, 0f), new Vector3(wl + wr, coverTop - ho, 1f), coverMat);
                float face = -inside * 0.6f;                                 // just proud of the wall, on the open side
                mb.Box(f, new Vector3(-wl - 0.3f, ho * 0.5f + 0.3f, face), new Vector3(0.6f, ho + 0.6f, 0.4f), concreteLight);
                mb.Box(f, new Vector3(wr + 0.3f, ho * 0.5f + 0.3f, face), new Vector3(0.6f, ho + 0.6f, 0.4f), concreteLight);
                mb.Box(f, new Vector3((wr - wl) * 0.5f, ho + 0.3f, face), new Vector3(wl + wr + 1.2f, 0.6f, 0.4f), concreteLight);
                Debug.Log($"[SubwayCab] Portal at {at:0} m: tunnel opening {wl:0.00} m left, {wr:0.00} m right, {ho:0.00} m high.");
            }
            Mesh structures = mb.Build("City_Structures", out var structureMats);

            // =================================================================== buildings and ground
            var bb = new MeshBuilder();
            Vector3 centre = Vector3.zero;
            foreach (var p in _pts) centre += p;
            centre /= _pts.Length;
            float streetY = g - drop;
            bb.Box(Matrix4x4.identity, new Vector3(centre.x, streetY - 0.1f, centre.z), new Vector3(1800f, 0.2f, 1800f), snowGround);

            var rng = new System.Random(opt.seed + 500);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var placed = new List<Vector3>();   // x, z, radius
            int count = 0;
            for (float d = A - 30f; d < B + 30f; d += 26f)
                foreach (int side in new[] { -1, 1 })
                    for (int row = 0; row < 4; row++)
                    {
                        float lat = side * ((side < 0 ? 24f : 20f) + row * 34f + R(-4f, 4f));
                        float dd = d + R(-8f, 8f);
                        float w = R(14f, 28f), dep = R(14f, 26f);
                        float h = row == 0 ? R(8f, 24f) : R(16f, 30f + row * 24f);
                        Vector3 c = P(dd, lat, 0f);
                        float rad = 0.5f * Mathf.Sqrt(w * w + dep * dep);
                        Nearest(c, out float gap);
                        if (gap < rad + coverHalf + 2f) continue;          // keep clear of the whole line
                        bool clash = false;
                        foreach (var o in placed)
                            if ((new Vector2(o.x, o.y) - new Vector2(c.x, c.z)).magnitude < o.z + rad + 2f) { clash = true; break; }
                        if (clash) continue;
                        placed.Add(new Vector3(c.x, c.z, rad));

                        route.Sample(dd, out _, out var dir);
                        var m = Matrix4x4.TRS(new Vector3(c.x, streetY, c.z), Quaternion.LookRotation(dir, Vector3.up), Vector3.one);
                        float tall = h + drop;                               // h = height above the rails
                        var uvOff = new Vector2(rng.Next(8) / 8f, rng.Next(8) / 8f);
                        bb.Box(m, new Vector3(0f, tall * 0.5f, 0f), new Vector3(w, tall, dep), facades[rng.Next(facades.Length)], roof, 25.6f, uvOff);
                        bb.Box(m, new Vector3(R(-0.2f, 0.2f) * w, tall + 1.3f, R(-0.2f, 0.2f) * dep), new Vector3(w * 0.3f, 2.6f, dep * 0.3f), concreteLight, roof);
                        bb.Box(m, new Vector3(0f, tall + 0.25f, 0f), new Vector3(w + 0.3f, 0.5f, dep + 0.3f), concreteLight, roof);
                        count++;
                    }
            Mesh buildings = bb.Build("City_Buildings", out var buildingMats);

            // =================================================================== scene objects
            SaveMesh(structures);
            SaveMesh(buildings);
            var root = new GameObject("City");
            SceneManager.MoveGameObjectToScene(root, route.gameObject.scene);
            void Add(string name, Mesh mesh, Material[] mats)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Add("Structures", structures, structureMats);
            Add("Buildings", buildings, buildingMats);

            var zone = root.AddComponent<OpenAirZone>();
            zone.route = route;
            zone.start = A;
            zone.end = B;
            zone.hidden = hidden;
            foreach (var sceneRoot in route.gameObject.scene.GetRootGameObjects())
                foreach (var l in sceneRoot.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && zone.sun == null) zone.sun = l;
            if (zone.sun == null)
            {
                var sg = new GameObject("City_Sun");
                sg.transform.SetParent(root.transform, false);
                sg.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                zone.sun = sg.AddComponent<Light>();
                zone.sun.type = LightType.Directional;
                zone.sun.enabled = false;
            }
            if (opt.snow) AddSnow(zone);
            BuildOncoming(route, opt, zone, second);

            foreach (var go in hidden) { Undo.RecordObject(go, UndoName); go.SetActive(false); }
            Undo.RegisterCreatedObjectUndo(root, UndoName);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
            Debug.Log($"[SubwayCab] City built: the line runs in the open from {A:0} m to {B:0} m ({B - A:0} m), {count} buildings, {hidden.Count} tunnel pieces and lamps switched off. Daylight only shows while playing. Save the scene (Ctrl+S) to keep it.", root);
        }

        /// <summary>The train on the second track: the player train's car mesh again, with a driving end on the first and last car.</summary>
        static void BuildOncoming(SubwayRoute route, StationDressing opt, OpenAirZone zone, float lateral)
        {
            // its own copy of the car body, so rebuilding or removing the player's train never leaves it without one
            var saved = new Dictionary<Material, Material>();
            var proto = TrainCar.BuildBody(opt.lineColor);
            Mesh mesh = StationDressingBuilder.Combine(proto, saved, out var mats);
            Object.DestroyImmediate(proto);
            mesh.name = "Oncoming_Car_Body";
            mesh = StationDressingBuilder.SaveMeshAsset(mesh, Folder + "/Oncoming_Car_Body.asset");

            var root = new GameObject("Oncoming_Train");
            root.transform.SetParent(zone.transform, false);
            var train = root.AddComponent<OncomingTrain>();
            train.route = route;
            train.zone = zone;
            train.lateral = lateral;

            Material shell = StationDressing.Tinted("Wall_OffWhite", new Color(0.86f, 0.87f, 0.88f), 0.5f);
            Material band = StationDressing.Tinted("Wall_OffWhite", opt.lineColor, 0.5f);
            Material black = StationDressing.Tinted("Wall_OffWhite", new Color(0.05f, 0.055f, 0.065f), 0.8f);
            Material white = Resources.Load<Material>("SubwayCabMaterials/Ceiling_Light");
            Material red = Resources.Load<Material>("SubwayCabMaterials/LED_Red");
            Material amber = Resources.Load<Material>("SubwayCabMaterials/Screen_Orange");
            if (white == null) white = shell;
            if (red == null) red = band;
            if (amber == null) amber = white;

            // a flat driving end closing one end of a car; s = +1 front, -1 rear
            void End(Transform car, float s, bool head)
            {
                float hw = TrainCar.Width * 0.5f, z = s * (TrainCar.Length * 0.5f + 0.35f), face = s * (TrainCar.Length * 0.5f + 0.71f);
                var end = new GameObject(head ? "Head" : "Tail").transform;
                end.SetParent(car, false);
                StationDressing.Part(PrimitiveType.Cube, end, "Shell", new Vector3(0f, 1.1f, z), new Vector3(TrainCar.Width, 2.9f, 0.7f), shell);
                StationDressing.Part(PrimitiveType.Cube, end, "Windshield", new Vector3(0f, 1.62f, face), new Vector3(2.5f, 0.95f, 0.03f), black);
                StationDressing.Part(PrimitiveType.Cube, end, "Sign", new Vector3(0f, 2.28f, face), new Vector3(1.1f, 0.2f, 0.03f), head ? amber : black);
                StationDressing.Part(PrimitiveType.Cube, end, "Band", new Vector3(0f, 0.95f, face), new Vector3(TrainCar.Width - 0.1f, 0.22f, 0.03f), band);
                StationDressing.Part(PrimitiveType.Cube, end, "Skirt", new Vector3(0f, -0.2f, face), new Vector3(TrainCar.Width - 0.2f, 0.3f, 0.03f), black);
                for (int k = -1; k <= 1; k += 2)
                    StationDressing.Part(PrimitiveType.Cube, end, "Lamp", new Vector3(k * (hw - 0.4f), 0.55f, face), new Vector3(0.34f, 0.16f, 0.04f), head ? white : red);
                if (!head) return;
                var lg = new GameObject("Headlight");
                lg.transform.SetParent(end, false);
                lg.transform.localPosition = new Vector3(0f, 0.6f, face + 0.2f);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Spot;
                l.spotAngle = 70f;
                l.range = 45f;
                l.intensity = 30f;
                l.color = new Color(1f, 0.97f, 0.9f);
                l.shadows = LightShadows.None;
            }

            var rng = new System.Random(opt.seed + 311);
            int count = Mathf.Max(1, opt.trainCars);
            for (int i = 0; i < count; i++)
            {
                var car = new GameObject("Car_" + (i + 1)).transform;
                car.SetParent(root.transform, false);
                var body = new GameObject("Body");
                body.transform.SetParent(car, false);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = body.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                TrainCar.AddDoors(car, 1f, null, null, null);        // the body only has doors on its left
                TrainCar.AddPassengers(car, rng, Mathf.Max(0, opt.passengersPerCar - 3));
                if (i == 0) End(car, 1f, true);
                if (i == count - 1) End(car, -1f, false);
                train.cars.Add(car);
            }

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++) ms[k] = StationDressingBuilder.Persist(ms[k], saved);
                r.sharedMaterials = ms;
            }
            // parked in the middle of the section so it can be looked at in the Scene view; in Play it starts out of sight
            train.Place((zone.start + zone.end) * 0.5f, false);
        }

        /// <summary>Two snow emitters, one each side of the train; OpenAirZone keeps them beside the cab.</summary>
        static void AddSnow(OpenAirZone zone)
        {
            StationDressingBuilder.EnsureFolder(Folder + "/Materials");
            string path = Folder + "/Materials/Snow.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                mat = sh != null ? new Material(sh) : new Material(Resources.Load<Material>("SubwayCabMaterials/Wall_OffWhite"));
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                AssetDatabase.CreateAsset(mat, path);
            }
            var rootT = new GameObject("Snow").transform;
            rootT.SetParent(zone.transform, false);
            zone.snowRoot = rootT;
            var list = new List<ParticleSystem>();
            foreach (int side in new[] { -1, 1 })
            {
                var go = new GameObject(side < 0 ? "Snow_Left" : "Snow_Right");
                go.transform.SetParent(rootT, false);
                go.transform.localPosition = new Vector3(side * 14f, 5f, 25f);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.startLifetime = 3.5f;
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
                main.startColor = new Color(1f, 1f, 1f, 0.9f);
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 2500;
                var em = ps.emission;
                em.rateOverTime = 0f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(23f, 12f, 110f);
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = 0f; vel.y = -zone.snowFallSpeed; vel.z = 0f;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                list.Add(ps);
            }
            zone.snow = list.ToArray();
        }
    }
}

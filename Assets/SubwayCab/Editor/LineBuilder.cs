using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubwayCab
{
    /// <summary>
    /// Tools > Subway Cab > Rebuild Line (10 Stations) lays the whole line again in the open scene: a 4.7 km loop
    /// (two 2400 m and two 1100 m straights joined by 150 m curves) with ten stations. Six are underground halls like
    /// the old ones; the four on the third straight stand in the open on the viaduct, with a canopy, a glass fence and
    /// the city around them. It replaces the Tunnel, Rails, Ballast, Lamps and Stations of Subway_Line, writes the
    /// route's points and stations, then runs Build Train &amp; Stations and Build City. Undo (Ctrl+Z) or closing the
    /// scene without saving brings the old line back.
    /// </summary>
    [InitializeOnLoad]
    static class LineBuilder
    {
        const string Marker = "Library/SubwayLine10b.applied";
        const string UndoName = "Rebuild Subway Line";
        const string Pack = "Assets/Abandoned World/Modular Subway Tunnels";
        const string MeshFolder = "Assets/SubwayCab/Stations/Meshes";

        const float Radius = 150f, LongSide = 2400f, ShortSide = 1100f, Bed = -1.36f, Top = 1.36f;
        const float PlatformLength = 120f, StopAt = 105f, PortalInset = 25f;
        const int OpenSide = 2;                               // the straight that runs in the open

        // straight (0-3), distance of the platform's start from the start of that straight, name
        static readonly (int side, float offset, string name)[] Stations =
        {
            (0, 40f, "중앙"), (0, 840f, "시청"), (0, 1640f, "한강"),
            (1, 100f, "동문"), (1, 800f, "강변"),
            (2, 110f, "하늘공원"), (2, 810f, "누리공원"), (2, 1510f, "새봄"), (2, 2210f, "햇살"),
            (3, 500f, "별빛"),
        };

        static LineBuilder() { EditorApplication.delayCall += AutoApplyOnce; EditorApplication.delayCall += PlaceCabOnce; }

        static void AutoApplyOnce()
        {
            if (File.Exists(Marker) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var route = StationDressingBuilder.FindRoute();
            if (route == null) return;
            File.WriteAllText(Marker, "The 10-station line was built once; use Tools > Subway Cab > Rebuild Line to do it again.");
            Rebuild(route);
        }

        [MenuItem("Tools/Subway Cab/Rebuild Line (10 Stations)")]
        static void RebuildMenu()
        {
            var route = StationDressingBuilder.FindRoute();
            if (route == null) { EditorUtility.DisplayDialog("Subway Cab", "No Subway_Line (SubwayRoute) in the open scene.", "OK"); return; }
            Rebuild(route);
        }

        // ------------------------------------------------------------------ the path
        static readonly float[] SegLength = new float[8], SegStart = new float[8], SegYaw = new float[8];
        static readonly Vector3[] SegPos = new Vector3[8];
        static float _total;

        static Vector3 Dir(float yaw) => new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));
        static Vector3 Right(float yaw) => new Vector3(Mathf.Cos(yaw * Mathf.Deg2Rad), 0f, -Mathf.Sin(yaw * Mathf.Deg2Rad));
        static float Quarter => Mathf.PI * 0.5f * Radius;
        static float StraightStart(int side) => SegStart[side * 2];


        const string CabMarker = "Library/SubwayCabPlace.applied";

        static void PlaceCabOnce()
        {
            if (File.Exists(CabMarker) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var route = StationDressingBuilder.FindRoute();
            if (route == null) return;
            File.WriteAllText(CabMarker, "The cab was moved to the first station once; use Tools > Subway Cab > Move Cab To First Station to do it again.");
            PlaceCab(route);
        }

        [MenuItem("Tools/Subway Cab/Move Cab To First Station")]
        static void PlaceCabMenu()
        {
            var route = StationDressingBuilder.FindRoute();
            if (route == null) { Debug.LogWarning("[SubwayCab] No SubwayRoute in the open scene."); return; }
            PlaceCab(route);
        }

        /// <summary>
        /// Stands the cab model, the camera and the headlights at the line's start. The CabController only exists while
        /// playing (CabBootstrap adds it), so the cab is found the way the bootstrap finds it: by its master controller lever.
        /// </summary>
        static void PlaceCab(SubwayRoute route)
        {
            Transform frame = null;
            foreach (var root in route.gameObject.scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Mascon_Lever") { frame = t.parent != null && t.parent.parent != null ? t.parent.parent : t.root; break; }
                if (frame != null) break;
            }
            if (frame == null) { Debug.LogWarning("[SubwayCab] No cab model (Mascon_Lever) in the scene; the cab was not moved.", route); return; }

            route.RefreshTable();
            route.Sample(route.startDistance, out var p, out var dir);
            Vector3 target = p + Vector3.up * route.cabFloorAboveGround;

            // what rides with the cab: the camera and the headlights standing next to it in the scene
            var riders = new List<Transform>();
            var cam = Camera.main;
            if (cam != null && !cam.transform.IsChildOf(frame.root)) riders.Add(cam.transform);
            foreach (var root in route.gameObject.scene.GetRootGameObjects())
                if (root.name.StartsWith("Cab_Headlight")) riders.Add(root.transform);
            var local = new List<Pose>();
            foreach (var r in riders)
                local.Add(new Pose(frame.InverseTransformPoint(r.position), Quaternion.Inverse(frame.rotation) * r.rotation));

            Vector3 from = frame.position;
            // the model's forward is its local up; turn it about the vertical by the change of heading only
            Vector3 was = frame.TransformDirection(Vector3.up); was.y = 0f;
            float turn = was.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(was.normalized, dir, Vector3.up) : 0f;
            Transform top = frame.root;
            Undo.RecordObject(top, UndoName);
            if (Mathf.Abs(turn) > 0.01f) top.RotateAround(frame.position, Vector3.up, turn);
            top.position += target - frame.position;

            for (int i = 0; i < riders.Count; i++)
            {
                Undo.RecordObject(riders[i], UndoName);
                riders[i].SetPositionAndRotation(frame.TransformPoint(local[i].position), frame.rotation * local[i].rotation);
            }

            var train = Object.FindAnyObjectByType<TrainConsist>(FindObjectsInactive.Include);
            if (train != null)
            {
                foreach (var car in train.cars) if (car != null) Undo.RecordObject(car, UndoName);
                train.Place();
            }
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
            Debug.Log($"[SubwayCab] Cab moved {Vector3.Distance(from, frame.position):0.0} m to the start of the line at {route.startDistance:0} m "
                + $"(turned {turn:0.#} deg), with {riders.Count} camera/headlight objects. Save the scene (Ctrl+S) to keep it.", frame);
        }
        static void Path()
        {
            Vector3 p = new Vector3(0f, Bed, 120f);
            float yaw = 180f, d = 0f;                     // sets off toward -Z, every curve turns right
            for (int i = 0; i < 8; i++)
            {
                bool arc = i % 2 == 1;
                SegLength[i] = arc ? Quarter : (i % 4 == 0 ? LongSide : ShortSide);
                SegStart[i] = d; SegPos[i] = p; SegYaw[i] = yaw;
                d += SegLength[i];
                if (arc) { p = p + Right(yaw) * Radius - Right(yaw + 90f) * Radius; yaw += 90f; }
                else p += Dir(yaw) * SegLength[i];
            }
            _total = d;
        }

        /// <summary>Track centre (at bed level) and heading at distance d along the line.</summary>
        static void At(float d, out Vector3 pos, out float yaw)
        {
            d = Mathf.Repeat(d, _total);
            int i = 7;
            while (i > 0 && d < SegStart[i]) i--;
            float s = d - SegStart[i];
            if (i % 2 == 0) { yaw = SegYaw[i]; pos = SegPos[i] + Dir(yaw) * s; return; }
            yaw = SegYaw[i] + s / Radius * Mathf.Rad2Deg;
            pos = SegPos[i] + Right(SegYaw[i]) * Radius - Right(yaw) * Radius;
        }

        /// <summary>A point beside the track: `lateral` metres to the right, `y` metres above the bed.</summary>
        static Vector3 Point(float d, float lateral, float y)
        {
            At(d, out var p, out float yaw);
            return p + Right(yaw) * lateral + Vector3.up * y;
        }

        static Matrix4x4 Frame(float d)
        {
            At(d, out var p, out float yaw);
            return Matrix4x4.TRS(p, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
        }

        // ------------------------------------------------------------------ pieces
        static GameObject Load(string folder, string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{Pack}/Prefabs/{folder}/{name}.prefab");
            if (go == null) Debug.LogWarning($"[SubwayCab] Prefab {folder}/{name} not found in {Pack}.");
            return go;
        }

        static Material PackMat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{Pack}/Materials/{name}.mat");

        /// <summary>Extent of a prefab's renderers in its own axes.</summary>
        static Bounds Measure(GameObject prefab)
        {
            var temp = Object.Instantiate(prefab);
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            temp.transform.localScale = Vector3.one;
            var b = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (var r in temp.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            Object.DestroyImmediate(temp);
            return b;
        }

        /// <summary>
        /// Where to put a piece (modelled along Z, facing back down the line like the pack's pieces were placed) so its
        /// extent `b` covers the track from d0 to d1 on a straight; `centred` puts the middle of its width on the track.
        /// </summary>
        static void Fit(Transform t, Bounds b, float d0, float d1, bool centred)
        {
            At((d0 + d1) * 0.5f, out var mid, out float yaw);
            var rot = Quaternion.Euler(0f, yaw + 180f, 0f);
            float k = (d1 - d0) / Mathf.Max(0.01f, b.size.z);
            t.SetPositionAndRotation(mid - rot * new Vector3(centred ? b.center.x : 0f, 0f, b.center.z * k), rot);
            t.localScale = new Vector3(1f, 1f, k);
        }

        static GameObject Spawn(GameObject prefab, Transform parent, string name)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            return go;
        }

        static void Bent(Transform parent, string name, float d, GameObject prefab, float arc, Vector3 offset, float yawPre)
        {
            var mf = prefab != null ? prefab.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null) return;
            At(d, out var p, out float yaw);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterials = mf.GetComponent<MeshRenderer>().sharedMaterials;
            var bent = go.AddComponent<BentMesh>();
            bent.source = mf.sharedMesh;
            bent.radius = Radius;
            bent.arcLength = arc;
            bent.offset = offset;
            bent.yaw = yawPre;
            bent.Rebuild();
        }

        static Transform Cube(Transform parent, string name, float d, float lateral, float y, Vector3 size, Material mat, float yawOffset = 0f)
        {
            At(d, out _, out float yaw);
            var t = StationDressing.Part(PrimitiveType.Cube, parent, name, Vector3.zero, size, mat);
            t.SetPositionAndRotation(Point(d, lateral, y), Quaternion.Euler(0f, yaw + yawOffset, 0f));
            return t;
        }

        static Transform Node(Transform parent, string name, float d, float lateral, float y, float yawOffset)
        {
            At(d, out _, out float yaw);
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(Point(d, lateral, y), Quaternion.Euler(0f, yaw + yawOffset, 0f));
            return t;
        }

        static Transform Group(Transform line, string name)
        {
            var old = line.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var t = new GameObject(name).transform;
            t.SetParent(line, false);
            Undo.RegisterCreatedObjectUndo(t.gameObject, UndoName);
            return t;
        }

        // ------------------------------------------------------------------ rebuild
        static void Rebuild(SubwayRoute route)
        {
            Undo.SetCurrentGroupName(UndoName);
            Path();
            Transform line = route.transform;
            var opt = route.GetComponent<StationDressing>();
            if (opt == null) opt = Undo.AddComponent<StationDressing>(route.gameObject);
            StationDecor.SignFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/SubwayCab/Fonts/NotoSansKR SDF.asset");

            GameObject tube1 = Load("Tunnel", "SM_Tunnel_tubing_1"), tube2 = Load("Tunnel", "SM_Tunnel_tubing_2");
            GameObject wire1 = Load("Wire", "SM_Wire_tunnel_1"), wire2 = Load("Wire", "SM_Wire_tunnel_2");
            GameObject rail1 = Load("Tunnel", "SM_Railway"), rail2 = Load("Tunnel", "SM_Railway_2");
            GameObject hall = Load("Tunnel", "SM_Tunnel_Big"), bench = Load("Train", "SM_bench_1");
            if (tube1 == null || rail1 == null || hall == null) { Debug.LogError("[SubwayCab] The tunnel pack's prefabs are missing; the line was not rebuilt."); return; }
            if (tube2 == null) tube2 = tube1;
            if (rail2 == null) rail2 = rail1;
            Bounds tubeB = Measure(tube1), railB = Measure(rail1), hallB = Measure(hall);
            Debug.Log($"[SubwayCab] Pieces: tunnel {tubeB.size.z:0.00} m long, centred {tubeB.center.x:0.00} m off its pivot; rail {railB.size.z:0.00} m; hall {hallB.size.z:0.00} m.");

            // lamps are copied from the ones in the scene (colour, fixture, render pipeline data)
            GameObject Template(string group, string name)
            {
                var g = line.Find(group);
                if (g == null) return null;
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                    if (t.name == name && t.GetComponent<Light>() != null) { var c = Object.Instantiate(t.gameObject); c.SetActive(false); c.hideFlags = HideFlags.HideAndDontSave; return c; }
                return null;
            }
            GameObject tunnelLamp = Template("Lamps", "Tunnel_Lamp"), trackLamp = Template("Stations", "Track_Lamp");
            void Lamp(GameObject template, Transform parent, string name, float d, float lateral, float y, float range, float intensity)
            {
                At(d, out _, out float yaw);
                GameObject go;
                if (template != null) { go = Object.Instantiate(template, parent); go.hideFlags = HideFlags.None; go.SetActive(true); }
                else
                {
                    go = new GameObject();
                    go.transform.SetParent(parent, false);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point; l.range = range; l.intensity = intensity; l.color = new Color(1f, 0.93f, 0.8f); l.shadows = LightShadows.None;
                }
                go.name = name;
                go.transform.SetPositionAndRotation(Point(d, lateral, y), Quaternion.Euler(0f, yaw, 0f));
            }

            // the city and the station dressing hang on the old line: take them away first
            CityBuilder.Remove(route);

            // ---- stations along the line
            int n = Stations.Length;
            var names = new string[n]; var starts = new float[n]; var stops = new float[n]; var ends = new float[n];
            var open = new bool[n];
            for (int i = 0; i < n; i++)
            {
                names[i] = Stations[i].name;
                starts[i] = StraightStart(Stations[i].side) + Stations[i].offset;
                stops[i] = starts[i] + StopAt;
                ends[i] = starts[i] + PlatformLength;
                open[i] = Stations[i].side == OpenSide;
            }
            float openA = StraightStart(OpenSide) + PortalInset, openB = StraightStart(OpenSide) + LongSide - PortalInset;
            bool AtStation(float d)
            {
                for (int i = 0; i < n; i++) if (d > starts[i] - 2f && d < ends[i] + 2f) return true;
                return false;
            }

            Transform tunnel = Group(line, "Tunnel"), rails = Group(line, "Rails"), ballast = Group(line, "Ballast");
            Transform lamps = Group(line, "Lamps"), stationsRoot = Group(line, "Stations");

            // ---- tunnel: tubes with their cables on the straights (not through the halls), bent ones round the curves
            int tubes = 0, curves = 0;
            for (int s = 0; s < 8; s++)
            {
                float a = SegStart[s], b = a + SegLength[s];
                if (s % 2 == 1)
                {
                    const int pieces = 21;
                    float arc = SegLength[s] / pieces;
                    for (int k = 0; k < pieces; k++, curves++)
                    {
                        Bent(tunnel, "Tunnel_Curve_" + curves.ToString("000"), a + k * arc, tube1, arc, new Vector3(tubeB.center.x, 0f, 0f), 180f);
                        Bent(tunnel, "Cable_Curve_" + curves.ToString("000"), a + k * arc, wire1, arc, new Vector3(tubeB.center.x, 0f, 0f), 0f);
                    }
                    continue;
                }
                // the stretches of this straight between the halls
                var cuts = new List<float> { a };
                for (int i = 0; i < n; i++)
                    if (!open[i] && Stations[i].side == s / 2) { cuts.Add(starts[i] - 0.25f); cuts.Add(ends[i] + 0.25f); }
                cuts.Add(b);
                for (int c = 0; c + 1 < cuts.Count; c += 2)
                {
                    float r0 = cuts[c], r1 = cuts[c + 1];
                    if (r1 - r0 < 1f) continue;
                    int count = Mathf.Max(1, Mathf.RoundToInt((r1 - r0) / tubeB.size.z));
                    float len = (r1 - r0) / count;
                    for (int k = 0; k < count; k++, tubes++)
                    {
                        var g = new GameObject("Tunnel_" + tubes.ToString("000")).transform;
                        g.SetParent(tunnel, false);
                        Fit(g, tubeB, r0 + k * len, r0 + (k + 1) * len, true);
                        Spawn(tubes % 2 == 0 ? tube1 : tube2, g, tubes % 2 == 0 ? tube1.name : tube2.name);
                        var wire = tubes % 2 == 0 ? wire1 : wire2;
                        if (wire != null) Spawn(wire, g, wire.name).transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    }
                }
            }

            // ---- rails all the way round
            int railCount = 0, railCurves = 0;
            for (int s = 0; s < 8; s++)
            {
                float a = SegStart[s];
                if (s % 2 == 1)
                {
                    const int pieces = 39;
                    float arc = SegLength[s] / pieces;
                    for (int k = 0; k < pieces; k++, railCurves++) Bent(rails, "Rail_Curve_" + railCurves.ToString("000"), a + k * arc, rail1, arc, Vector3.zero, 180f);
                    continue;
                }
                int count = Mathf.Max(1, Mathf.RoundToInt(SegLength[s] / railB.size.z));
                float len = SegLength[s] / count;
                for (int k = 0; k < count; k++, railCount++)
                    Fit(Spawn(railCount % 2 == 0 ? rail1 : rail2, rails, "Rail_" + railCount.ToString("000")).transform, railB, a + k * len, a + (k + 1) * len, false);
            }

            // ---- ballast under the track (the viaduct has its own bed) and the tunnel lamps
            Material ground = Resources.Load<Material>("SubwayCabMaterials/Track_Ground");
            for (float d = 0f; d < _total - 1f; d += 10f)
                if (d + 5f < openA + 5f || d + 5f > openB - 5f)
                    Cube(ballast, "Ballast", d + 5f, 0f, -0.03f, new Vector3(10.4f, 0.06f, 10.4f), ground);
            int lampCount = 0;
            for (float d = 10f; d < _total; d += 20f, lampCount++)
                if (!AtStation(d) && (d < openA || d > openB))
                    Lamp(tunnelLamp, lamps, "Tunnel_Lamp", d, lampCount % 2 == 0 ? 3.3f : -3.3f, 3.2f, 22f, 12f);

            // ---- stations
            var saved = new Dictionary<Material, Material>();
            Material concreteWall = PackMat("M_Concrete_Wall"), concrete = PackMat("M_Concrete_1"), tiles = PackMat("M_Concrete_Plite"), hazard = PackMat("M_BlackYellow");
            Material white = StationDressing.Tinted("Wall_OffWhite", new Color(0.94f, 0.94f, 0.92f), 0.3f);
            Material band = StationDressing.Tinted("Wall_OffWhite", opt.lineColor, 0.5f);
            Material yellow = StationDressing.Tinted("Wall_OffWhite", new Color(0.93f, 0.74f, 0.12f), 0.2f);
            Color ink = new Color(0.08f, 0.08f, 0.1f);
            float drop = Mathf.Max(3f, opt.viaductHeight);
            StationDressingBuilder.EnsureFolder(MeshFolder);

            for (int i = 0; i < n; i++)
            {
                var st = new GameObject("Station_" + names[i]).transform;
                st.SetParent(stationsRoot, false);
                float s0 = starts[i], s1 = ends[i];

                // a name board on the wall or fence behind the platform, every 40 m
                void NameBoards(float lateral, float y)
                {
                    for (float z = 25f; z < PlatformLength; z += 40f)        // clear of the middle, where the walls are measured
                    {
                        var a = Node(st, "Name_Board", s0 + z, lateral, y, 90f);       // faces the track
                        StationDressing.Part(PrimitiveType.Cube, a, "Board", Vector3.zero, new Vector3(4.3f, 1.2f, 0.08f), white);
                        StationDressing.Part(PrimitiveType.Cube, a, "Band", new Vector3(0f, -0.47f, -0.01f), new Vector3(4.3f, 0.16f, 0.08f), band);
                        StationDecor.Label(a, names[i], new Vector3(0f, 0.1f, -0.045f), 0f, 3.9f, 0.75f, ink);
                    }
                }
                void Benches(float lateral)
                {
                    if (bench == null) return;
                    int k = 0;
                    for (float z = 10f; z < PlatformLength - 5f; z += 15f, k++)
                    {
                        At(s0 + z, out _, out float yaw);
                        var b = Spawn(bench, st, "SM_bench_" + k);
                        b.transform.SetPositionAndRotation(Point(s0 + z, lateral, Top), Quaternion.Euler(0f, yaw - 90f, 0f));
                    }
                }

                if (!open[i])
                {
                    // ---- underground: the big hall, its end walls, a 3 m platform on the right
                    float h0 = s0 - 0.25f, h1 = s1 + 0.25f;
                    int count = Mathf.Max(1, Mathf.RoundToInt((h1 - h0) / hallB.size.z));
                    float len = (h1 - h0) / count;
                    for (int k = 0; k < count; k++) Fit(Spawn(hall, st, "Hall_" + k.ToString("00")).transform, hallB, h0 + k * len, h0 + (k + 1) * len, false);
                    foreach (float d in new[] { h0, h1 })
                    {
                        Cube(st, "Wall_L", d, -4.75f, 4f, new Vector3(1.4f, 8f, 0.5f), concreteWall);
                        Cube(st, "Wall_R", d, 4.75f, 4f, new Vector3(1.4f, 8f, 0.5f), concreteWall);
                        Cube(st, "Wall_Top", d, 0f, 7.3f, new Vector3(8.2f, 1.4f, 0.5f), concreteWall);
                    }
                    for (float z = 2.5f; z < PlatformLength; z += 5f)
                    {
                        Cube(st, "Platform", s0 + z, 3.195f, 0.66f, new Vector3(3.15f, 1.32f, 5f), concrete);
                        Cube(st, "Platform_Tiles", s0 + z, 3.395f, 1.34f, new Vector3(2.75f, 0.04f, 5f), tiles);
                        Cube(st, "Platform_Edge", s0 + z, 1.82f, 1.345f, new Vector3(0.4f, 0.05f, 5f), hazard);
                    }
                    Benches(4.15f);
                    NameBoards(4.6f, 3.2f);
                    for (float z = 20f; z <= PlatformLength - 20f; z += 20f) Lamp(trackLamp, st, "Track_Lamp", s0 + z, -3f, 5.4f, 15f, 8f);
                    continue;
                }

                // ---- open air: a 6.6 m platform beside the viaduct, glass fence behind, canopy overhead
                float fence = StationDecor.OpenAirFence, roofY = Top + StationDecor.OpenAirCanopy;
                for (float z = 2.5f; z < PlatformLength; z += 5f)
                {
                    Cube(st, "Platform", s0 + z, (1.62f + fence) * 0.5f, 0.66f, new Vector3(fence - 1.62f, 1.32f, 5f), concrete);
                    Cube(st, "Platform_Tiles", s0 + z, (2.02f + fence) * 0.5f, 1.34f, new Vector3(fence - 2.02f, 0.04f, 5f), tiles);
                    Cube(st, "Platform_Edge", s0 + z, 1.82f, 1.345f, new Vector3(0.4f, 0.05f, 5f), hazard);
                    Cube(st, "Tactile_Strip", s0 + z, 2.45f, 1.366f, new Vector3(0.3f, 0.012f, 5f), yellow);
                }
                Benches(fence - 1.1f);
                NameBoards(fence - 0.16f, Top + 1.95f);

                var mb = new MeshBuilder();
                Material slab = CityBuilder.Mat("Concrete", new Color(0.62f, 0.62f, 0.60f), 0.2f);
                Material light = CityBuilder.Mat("Concrete_Light", new Color(0.80f, 0.80f, 0.78f), 0.2f);
                Material steel = CityBuilder.Mat("Steel", new Color(0.55f, 0.58f, 0.60f), 0.5f);
                Material frame = CityBuilder.Mat("Canopy_Frame", Color.Lerp(opt.lineColor, new Color(0.2f, 0.25f, 0.25f), 0.55f), 0.4f);
                Material roof = CityBuilder.Mat("Canopy_Roof", new Color(0.86f, 0.87f, 0.88f), 0.3f);
                Material glass = StationDressingBuilder.Persist(StationDressing.Tinted("Glass", new Color(0.7f, 0.85f, 0.9f, 0.18f)), saved);
                Material glow = Resources.Load<Material>("SubwayCabMaterials/Ceiling_Light");
                var f = Frame((s0 + s1) * 0.5f);
                float full = PlatformLength + 2f, slabL = 2.8f, slabR = fence + 1.2f, cx = (slabL + slabR) * 0.5f;
                mb.Box(f, new Vector3(cx, -0.47f, 0f), new Vector3(slabR - slabL, 0.9f, full), slab);                       // deck under the platform
                for (float z = -PlatformLength * 0.5f + 10f; z < PlatformLength * 0.5f; z += 20f)
                    mb.Box(f, new Vector3(cx, (-0.92f - drop) * 0.5f, z), new Vector3(1.6f, drop - 0.92f, 1.6f), slab);     // piers
                // fence: low wall, line band, glass between posts, top rail
                mb.Box(f, new Vector3(fence, Top + 0.55f, 0f), new Vector3(0.2f, 1.1f, PlatformLength), light);
                mb.Box(f, new Vector3(fence - 0.11f, Top + 1f, 0f), new Vector3(0.02f, 0.14f, PlatformLength), band);
                mb.Box(f, new Vector3(fence, Top + 1.85f, 0f), new Vector3(0.03f, 1.5f, PlatformLength), glass);
                mb.Box(f, new Vector3(fence, Top + 2.63f, 0f), new Vector3(0.1f, 0.06f, PlatformLength), steel);
                for (float z = -PlatformLength * 0.5f; z <= PlatformLength * 0.5f + 0.01f; z += 2.5f)
                    mb.Box(f, new Vector3(fence, Top + 1.85f, z), new Vector3(0.08f, 1.5f, 0.08f), steel);
                foreach (float z in new[] { -PlatformLength * 0.5f, PlatformLength * 0.5f })                               // railings closing the two ends
                {
                    mb.Box(f, new Vector3((2.6f + fence) * 0.5f, Top + 1.1f, z), new Vector3(fence - 2.6f, 0.06f, 0.06f), steel);
                    mb.Box(f, new Vector3((2.6f + fence) * 0.5f, Top + 0.6f, z), new Vector3(fence - 2.6f, 0.04f, 0.04f), steel);
                    for (float x = 2.6f; x <= fence; x += 1.4f) mb.Box(f, new Vector3(x, Top + 0.55f, z), new Vector3(0.06f, 1.1f, 0.06f), steel);
                }
                // canopy: columns, cross beams, three beams along, the roof, a cable tray and light fittings
                const float colX = 5.5f, roofL = 0.9f;
                float roofR = fence + 0.5f, roofC = (roofL + roofR) * 0.5f;
                for (float z = -PlatformLength * 0.5f + 5f; z < PlatformLength * 0.5f; z += 10f)
                {
                    mb.Box(f, new Vector3(colX, Top + 0.1f, z), new Vector3(0.55f, 0.2f, 0.55f), light);
                    mb.Box(f, new Vector3(colX, (Top + roofY) * 0.5f, z), new Vector3(0.3f, roofY - Top, 0.3f), steel);
                    mb.Box(f, new Vector3(roofC, roofY, z), new Vector3(roofR - roofL, 0.26f, 0.2f), frame);
                    mb.Box(f, new Vector3(3.2f, roofY - 0.2f, z + 5f), new Vector3(0.28f, 0.07f, 2.6f), glow != null ? glow : light);
                    mb.Box(f, new Vector3(3.2f, roofY - 0.1f, z + 5f), new Vector3(0.05f, 0.2f, 0.05f), steel);
                }
                foreach (float x in new[] { roofL + 0.2f, colX, roofR - 0.2f }) mb.Box(f, new Vector3(x, roofY, 0f), new Vector3(0.16f, 0.3f, PlatformLength), frame);
                mb.Box(f, new Vector3(roofC, roofY + 0.2f, 0f), new Vector3(roofR - roofL + 0.4f, 0.08f, PlatformLength + 1f), roof);
                mb.Box(f, new Vector3(4.2f, roofY - 0.35f, 0f), new Vector3(0.45f, 0.07f, PlatformLength - 6f), steel);

                Mesh mesh = mb.Build("OpenAir_Station_" + i, out var mats);
                mesh = StationDressingBuilder.SaveMeshAsset(mesh, $"{MeshFolder}/OpenAir_Station_{i}.asset");
                var go = new GameObject(StationDressing.OpenAirName);
                go.transform.SetParent(st, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            }
            foreach (var r in stationsRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++) ms[k] = StationDressingBuilder.Persist(ms[k], saved);
                r.sharedMaterials = ms;
            }
            if (tunnelLamp != null) Object.DestroyImmediate(tunnelLamp);
            if (trackLamp != null) Object.DestroyImmediate(trackLamp);

            // ---- the route itself
            Undo.RecordObject(route, UndoName);
            int samples = Mathf.RoundToInt(_total / 2f);
            var pts = new Vector3[samples];
            for (int k = 0; k < samples; k++) { At(k * _total / samples, out var p, out _); pts[k] = p; }
            route.loop = true;
            route.points = pts;
            route.stationNames = names;
            route.stationStarts = starts;
            route.stationStops = stops;
            route.stationEnds = ends;
            route.startDistance = stops[0];
            route.RefreshTable();
            EditorUtility.SetDirty(route);
            Undo.RecordObject(opt, UndoName);
            opt.openAirStart = openA;
            opt.openAirEnd = openB;
            EditorUtility.SetDirty(opt);
            PlaceCab(route);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
            Debug.Log($"[SubwayCab] Line rebuilt: {_total:0} m loop, {n} stations ({System.Array.FindAll(open, o => o).Length} in the open, {openA:0}-{openB:0} m), "
                + $"{tubes} tunnel pieces + {curves} curved, {railCount} rails + {railCurves} curved. Dressing the stations and building the city next.", route);

            StationDressingBuilder.Build(route);
            CityBuilder.Build(route);
            Debug.Log("[SubwayCab] 10-station line ready. Save the scene (Ctrl+S) to keep it.", route);
        }
    }
}

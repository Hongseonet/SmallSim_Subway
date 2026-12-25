using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubwayCab
{
    /// <summary>
    /// Tools > Subway Cab > Build Train &amp; Stations: places in the open scene
    ///  - "Train": the passenger cars behind the cab (their fixed parts merged into one mesh, Assets/SubwayCab/Train/Car_Body.asset),
    ///  - under every Stations/Station_xxx: "Screen_Doors", "People" and "Decor",
    /// using the options on the StationDressing component of the Subway_Line. Materials are saved in
    /// Assets/SubwayCab/Stations/Materials. Building again replaces what was built before.
    /// Runs once by itself the first time the scene with the line is open; after that only from the menu.
    /// </summary>
    [InitializeOnLoad]
    public static class StationDressingBuilder
    {
        const string MatFolder = "Assets/SubwayCab/Stations/Materials";
        const string TrainFolder = "Assets/SubwayCab/Train";
        const string Marker = "Library/SubwayTrainAndStations.applied";
        const string UndoName = "Build Train & Stations";

        static StationDressingBuilder() { EditorApplication.delayCall += AutoApplyOnce; }

        const string SignalFixMarker = "Library/SubwaySignalFix.applied";

        /// <summary>
        /// Departure signals placed while TrackSignal still shared StationDecor.cs have no script asset behind them, which
        /// makes the built player reject the scene. This puts a proper TrackSignal on each (once, and from the menu).
        /// </summary>
        [MenuItem("Tools/Subway Cab/Repair Departure Signals")]
        static void RepairSignals()
        {
            var route = FindRoute();
            if (route == null) return;
            var saved = new Dictionary<Material, Material>();
            int n = 0;
            foreach (var t in route.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Departure_Signal") continue;
                var old = t.GetComponent<TrackSignal>();
                int station = old != null ? old.station : (t.parent != null && t.parent.parent != null ? t.parent.parent.GetSiblingIndex() : 0);
                if (old != null) Undo.DestroyObjectImmediate(old);
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                var sig = Undo.AddComponent<TrackSignal>(t.gameObject);
                sig.route = route;
                sig.station = station;
                var r = t.Find("Lamp_Red"); var g = t.Find("Lamp_Green");
                sig.red = r != null ? r.GetComponent<Renderer>() : null;
                sig.green = g != null ? g.GetComponent<Renderer>() : null;
                StationDecor.SignalMaterials(sig);
                sig.redOn = Persist(sig.redOn, saved); sig.redOff = Persist(sig.redOff, saved);
                sig.greenOn = Persist(sig.greenOn, saved); sig.greenOff = Persist(sig.greenOff, saved);
                if (sig.red != null) sig.red.sharedMaterial = sig.redOff;
                if (sig.green != null) sig.green.sharedMaterial = sig.greenOn;
                EditorUtility.SetDirty(sig);
                n++;
            }
            if (n == 0) return;
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
            Debug.Log($"[SubwayCab] Repaired {n} departure signals. Save the scene (Ctrl+S), then build again.", route);
        }

        static void AutoApplyOnce()
        {
            if (!File.Exists(SignalFixMarker) && !EditorApplication.isPlayingOrWillChangePlaymode && FindRoute() != null)
            {
                File.WriteAllText(SignalFixMarker, "Departure signals were repaired once.");
                RepairSignals();
            }
            if (File.Exists(Marker) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var route = FindRoute();
            if (route == null) return;                       // line not in the open scene: try again later
            File.WriteAllText(Marker, "The train and station furnishing were placed once; use Tools > Subway Cab to rebuild.");
            if (FindTrain(route) != null) return;
            Build(route);
        }

        [MenuItem("Tools/Subway Cab/Build Train && Stations")]
        static void BuildMenu()
        {
            var route = FindRoute();
            if (route == null) { EditorUtility.DisplayDialog("Subway Cab", "No Subway_Line (SubwayRoute) in the open scene.", "OK"); return; }
            Build(route);
        }

        [MenuItem("Tools/Subway Cab/Remove Train && Stations")]
        static void RemoveMenu()
        {
            var route = FindRoute();
            if (route == null) return;
            Remove(route);
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
        }

        internal static SubwayRoute FindRoute()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var r = root.GetComponentInChildren<SubwayRoute>(true);
                    if (r != null) return r;
                }
            }
            return null;
        }

        static TrainConsist FindTrain(SubwayRoute route)
        {
            foreach (var root in route.gameObject.scene.GetRootGameObjects())
            {
                var t = root.GetComponent<TrainConsist>();
                if (t != null) return t;
            }
            return null;
        }

        static List<GameObject> Existing(SubwayRoute route)
        {
            var found = new List<GameObject>();
            var stations = route.transform.Find("Stations");
            var parents = new List<Transform> { route.transform };
            if (stations != null) foreach (Transform s in stations) parents.Add(s);
            foreach (var p in parents)
                foreach (Transform c in p)
                    if (c.name == StationDressing.DoorsName || c.name == StationDressing.PeopleName || c.name == StationDressing.DecorName) found.Add(c.gameObject);
            for (var train = FindTrain(route); train != null; train = null) found.Add(train.gameObject);
            return found;
        }

        static void Remove(SubwayRoute route)
        {
            foreach (var go in Existing(route)) Undo.DestroyObjectImmediate(go);
        }

        internal static void Build(SubwayRoute route)
        {
            Undo.SetCurrentGroupName(UndoName);
            StationDecor.SignFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/SubwayCab/Fonts/NotoSansKR SDF.asset");
            var dressing = route.GetComponent<StationDressing>();
            if (dressing == null) dressing = Undo.AddComponent<StationDressing>(route.gameObject);
            Remove(route);
            var saved = new Dictionary<Material, Material>();

            var created = dressing.BuildAll();
            created.Add(BuildTrain(route, dressing, saved));

            int doors = 0, persons = 0;
            foreach (var go in created)
            {
                Undo.RegisterCreatedObjectUndo(go, UndoName);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = Persist(mats[i], saved);
                    r.sharedMaterials = mats;
                }
                foreach (var psd in go.GetComponentsInChildren<PlatformScreenDoors>(true))
                {
                    psd.lampShut = Persist(psd.lampShut, saved);
                    psd.lampOpen = Persist(psd.lampOpen, saved);
                    doors += psd.transform.childCount;
                }
                foreach (var sig in go.GetComponentsInChildren<TrackSignal>(true))
                {
                    sig.redOn = Persist(sig.redOn, saved); sig.redOff = Persist(sig.redOff, saved);
                    sig.greenOn = Persist(sig.greenOn, saved); sig.greenOff = Persist(sig.greenOff, saved);
                }
                persons += go.GetComponentsInChildren<StationPerson>(true).Length;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(route.gameObject.scene);
            Debug.Log($"[SubwayCab] Placed a {dressing.trainCars}-car train, {doors} screen door modules and {persons} people on '{route.name}'. Save the scene (Ctrl+S) to keep them.", route);
        }

        // ------------------------------------------------------------------ train
        static GameObject BuildTrain(SubwayRoute route, StationDressing dressing, Dictionary<Material, Material> saved)
        {
            var root = new GameObject("Train");
            SceneManager.MoveGameObjectToScene(root, route.gameObject.scene);
            var consist = root.AddComponent<TrainConsist>();
            consist.route = route;

            // the fixed parts of a car, merged into one mesh that every car shares
            var proto = TrainCar.BuildBody(dressing.lineColor);
            Mesh mesh = Combine(proto, saved, out var mats);
            Object.DestroyImmediate(proto);
            EnsureFolder(TrainFolder);
            mesh = SaveMeshAsset(mesh, TrainFolder + "/Car_Body.asset");

            var rng = new System.Random(dressing.seed + 99);
            int cars = Mathf.Max(1, dressing.trainCars);
            for (int i = 0; i < cars; i++)
            {
                var car = new GameObject("Car_" + (i + 1)).transform;
                car.SetParent(root.transform, false);
                var body = new GameObject("Body");
                body.transform.SetParent(car, false);
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = body.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                consist.AddDoors(car, 1f);                       // platforms are on the right
                TrainCar.AddPassengers(car, rng, dressing.passengersPerCar);
                for (int k = -1; k <= 1; k += 2)
                {
                    var lg = new GameObject("Cabin_Light");
                    lg.transform.SetParent(car, false);
                    lg.transform.localPosition = new Vector3(0f, TrainCar.Height - 0.3f, k * 4.9f);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = 7f;
                    l.intensity = 5f;
                    l.color = new Color(1f, 0.98f, 0.94f);
                    l.shadows = LightShadows.None;
                }
                if (i == cars - 1)
                    StationDressing.Part(PrimitiveType.Cube, car, "Rear_Door", new Vector3(0f, 1f, -(TrainCar.Pitch - TrainCar.Length * 0.5f)),
                        new Vector3(0.95f, 2.05f, 0.05f), StationDressing.Tinted("Wall_OffWhite", new Color(0.86f, 0.87f, 0.88f), 0.5f));
                consist.cars.Add(car);
            }
            consist.Place();
            return root;
        }

        /// <summary>Merges every mesh under root into one mesh with a sub-mesh per material (in root's axes).</summary>
        internal static Mesh Combine(GameObject root, Dictionary<Material, Material> saved, out Material[] materials)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var order = new List<Material>();
            Matrix4x4 inv = root.transform.worldToLocalMatrix;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null) continue;
                Material m = Persist(mr.sharedMaterial, saved);
                if (!groups.TryGetValue(m, out var list)) { list = new List<CombineInstance>(); groups[m] = list; order.Add(m); }
                list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = inv * mf.transform.localToWorldMatrix });
            }
            var parts = new List<CombineInstance>();
            foreach (var m in order)
            {
                var sub = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                sub.CombineMeshes(groups[m].ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = sub });
            }
            var mesh = new Mesh { name = "Car_Body", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), false, false);
            mesh.RecalculateBounds();
            foreach (var p in parts) Object.DestroyImmediate(p.mesh);
            materials = order.ToArray();
            return mesh;
        }

        // ------------------------------------------------------------------ assets
        /// <summary>Saves a mesh at path. An asset already there is overwritten in place, so objects that use it keep their reference.</summary>
        internal static Mesh SaveMeshAsset(Mesh mesh, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            string name = old.name;
            EditorUtility.CopySerialized(mesh, old);
            old.name = name;
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(mesh);
            return old;
        }

        internal static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        /// <summary>Makes a material created in memory into an asset (or reuses the asset of that name saved earlier).</summary>
        internal static Material Persist(Material m, Dictionary<Material, Material> saved)
        {
            if (m == null || AssetDatabase.Contains(m)) return m;
            if (saved.TryGetValue(m, out var done)) return done;
            EnsureFolder(MatFolder);
            string path = MatFolder + "/" + m.name + ".mat";
            var asset = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (asset == null) { AssetDatabase.CreateAsset(m, path); asset = m; }
            saved[m] = asset;
            return asset;
        }
    }
}

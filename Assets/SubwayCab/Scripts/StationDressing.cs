using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>Where a station's platform is, measured from the track: lets things be placed by "metres along the platform, metres out from the track".</summary>
    [System.Serializable]
    public class PlatformFrame
    {
        public SubwayRoute route;
        public float start, length, stop;   // distance along the line where the platform starts; its length; stopping point (from the start)
        public float side = 1f;             // +1 = platform on the right of the direction of travel, -1 = left
        public float edge = 1.62f;          // track centre to platform edge
        public float topY;                  // height of the platform floor

        /// <summary>Point on the platform floor z metres along and `lateral` metres out from the track centre; rot faces the direction of travel.</summary>
        public void Pose(float z, float lateral, out Vector3 pos, out Quaternion rot)
        {
            route.Sample(start + z, out var p, out var dir);
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            pos = new Vector3(p.x, topY, p.z) + right * (side * lateral);
            rot = Quaternion.LookRotation(dir, Vector3.up);
        }
    }

    /// <summary>
    /// Sits on the Subway_Line next to SubwayRoute. The platform screen doors ("Screen_Doors"), people ("People") and furnishing ("Decor")
    /// of every station are placed in the scene under Stations/Station_xxx by Tools > Subway Cab > Build Train &amp; Stations
    /// (which calls BuildAll with the options below); nothing is created at play time.
    /// While playing, this opens the doors of the station the train is stopped at together with the cab's doors,
    /// and hides the doors and people of stations that are far from the cab.
    /// </summary>
    [RequireComponent(typeof(SubwayRoute))]
    public class StationDressing : MonoBehaviour
    {
        /// <summary>A station with a child of this name is an open-air one (fence and canopy, no walls).</summary>
        public const string OpenAirName = "OpenAir_Structure";
        public const string DoorsName = "Screen_Doors", PeopleName = "People", DecorName = "Decor";

        [Header("Train (used when building)")]
        [Tooltip("Passenger cars behind the cab. 3 cars (60 m) fit every platform of this line.")]
        public int trainCars = 3;
        public int passengersPerCar = 7;
        [Tooltip("Colour of the line: band on the cars and on the station walls.")]
        public Color lineColor = new Color(0.05f, 0.42f, 0.72f);

        [Header("City: open-air stretch (used by Build City)")]
        [Tooltip("Roughly where the line comes out of the tunnel and goes back in, metres along the line. The portals land on the nearest tunnel piece joints.")]
        public float openAirStart = 190f;
        public float openAirEnd = 990f;
        [Tooltip("City street level, metres below the rails: the open stretch runs on a viaduct this high.")]
        public float viaductHeight = 10f;
        public bool snow = true;

        [Header("Station furnishing (used when building)")]
        public bool decor = true;

        [Header("Screen doors (used when building)")]
        public bool screenDoors = true;
        [Tooltip("Length of one door module (fixed glass + one double door). The platform slabs are 5 m.")]
        public float moduleLength = 5f;
        public float doorWidth = 2f;
        public float doorHeight = 2.1f;
        [Tooltip("How far in from the platform edge the door line stands (metres).")]
        public float setback = 0.13f;

        [Header("People (used when building)")]
        public bool people = true;
        [Tooltip("One person per this many metres of platform.")]
        public float metresPerPerson = 11f;
        public int seed = 7;

        [Header("Performance (while playing)")]
        [Tooltip("A station's doors and people are only shown while the cab is within this distance of it (metres).")]
        public float showWithin = 300f;

        class Station
        {
            public int index;
            public float start, length;
            public GameObject doorsRoot, peopleRoot, decorRoot;
            public PlatformScreenDoors doors;
        }

        SubwayRoute _route;
        readonly List<Station> _stations = new List<Station>();

        int StationCount(SubwayRoute r) => r.stationNames == null ? 0
            : Mathf.Min(r.stationNames.Length, r.stationStarts.Length, r.stationEnds.Length, r.stationStops.Length);

        /// <summary>The station object placed in the scene for station i (Stations/Station_name), or null.</summary>
        public Transform StationTransform(int i) => transform.Find("Stations/Station_" + GetComponent<SubwayRoute>().stationNames[i]);

        // ------------------------------------------------------------------ build (editor)
        /// <summary>Places doors and people at every station (stations that already have them are left alone). Returns what was created.</summary>
        public List<GameObject> BuildAll()
        {
            var created = new List<GameObject>();
            var route = GetComponent<SubwayRoute>();
            route.RefreshTable();
            if (route.Length <= 0f) return created;
            for (int i = 0; i < StationCount(route); i++) BuildStation(route, i, created);
            return created;
        }

        void BuildStation(SubwayRoute route, int i, List<GameObject> created)
        {
            float total = route.Length;
            var f = new PlatformFrame
            {
                route = route,
                start = route.stationStarts[i],
                length = Mathf.Repeat(route.stationEnds[i] - route.stationStarts[i], total),
                stop = Mathf.Repeat(route.stationStops[i] - route.stationStarts[i], total),
            };
            if (f.length < 1f) return;

            // platform side, edge and height from the pieces placed in the scene
            Transform stationTf = StationTransform(i);
            route.Sample(f.start + 1f, out var p0, out var dir0);
            Vector3 right0 = Vector3.Cross(Vector3.up, dir0);
            f.topY = p0.y + route.cabFloorAboveGround;
            var benches = new List<Transform>();
            if (stationTf != null)
            {
                bool gotEdge = false;
                foreach (Transform c in stationTf)
                {
                    if (!gotEdge && c.name.StartsWith("Platform_Edge"))
                    {
                        float lat = Vector3.Dot(c.position - p0, right0);
                        f.side = lat >= 0f ? 1f : -1f;
                        f.edge = Mathf.Abs(lat) - c.lossyScale.x * 0.5f;
                        f.topY = c.position.y + c.lossyScale.y * 0.5f;
                        gotEdge = true;
                    }
                    else if (c.name.StartsWith("SM_bench") || c.name.StartsWith("Bench")) benches.Add(c);
                }
            }
            Transform parent = stationTf != null ? stationTf : transform;

            float doorLine = f.edge + setback;
            if (screenDoors && parent.Find(DoorsName) == null)
                created.Add(PlatformScreenDoors.Build(parent, f, doorLine, moduleLength, doorWidth, doorHeight, trainCars).gameObject);
            if (decor && parent.Find(DecorName) == null)
            {
                Material sign = null;
                if (stationTf != null)
                    foreach (Transform c in stationTf)
                        if (c.name.StartsWith("Station_Sign") && c.GetComponent<Renderer>() != null) { sign = c.GetComponent<Renderer>().sharedMaterial; break; }
                created.Add(StationDecor.Build(parent, f, doorLine, i, lineColor, sign, benches, stationTf != null && stationTf.Find(OpenAirName) != null));
            }
            if (people && parent.Find(PeopleName) == null)
                created.Add(StationPerson.Populate(parent, f, doorLine, moduleLength, benches,
                    Mathf.Clamp(Mathf.RoundToInt(f.length / Mathf.Max(1f, metresPerPerson)), 3, 24), seed * 1000 + i));
        }

        // ------------------------------------------------------------------ runtime
        void Start()
        {
            _route = GetComponent<SubwayRoute>();
            float total = _route.Length;
            if (total <= 0f) return;
            for (int i = 0; i < StationCount(_route); i++)
            {
                Transform tf = StationTransform(i);
                if (tf == null) continue;
                var st = new Station
                {
                    index = i,
                    start = _route.stationStarts[i],
                    length = Mathf.Repeat(_route.stationEnds[i] - _route.stationStarts[i], total),
                };
                Transform d = tf.Find(DoorsName), p = tf.Find(PeopleName), dc = tf.Find(DecorName);
                if (dc != null) st.decorRoot = dc.gameObject;
                if (d != null) { st.doorsRoot = d.gameObject; st.doors = d.GetComponent<PlatformScreenDoors>(); }
                if (p != null) st.peopleRoot = p.gameObject;
                if (d != null || p != null || dc != null) _stations.Add(st);
            }
            Update();
        }

        void Update()
        {
            if (_route == null) return;
            var cab = _route.Cab;
            float total = _route.Length;
            int here = cab != null ? _route.CurrentStation() : -1;
            foreach (var st in _stations)
            {
                // distance from the cab to the platform along the line (0 while alongside it)
                float rel = Mathf.Repeat(_route.Distance - st.start, total);
                float gap = rel <= st.length ? 0f : Mathf.Min(rel - st.length, total - rel);
                bool near = gap < showWithin;
                if (st.doorsRoot != null && st.doorsRoot.activeSelf != near) st.doorsRoot.SetActive(near);
                if (st.peopleRoot != null && st.peopleRoot.activeSelf != near) st.peopleRoot.SetActive(near);
                if (st.decorRoot != null && st.decorRoot.activeSelf != near) st.decorRoot.SetActive(near);
                if (st.doors != null) st.doors.open = cab != null && cab.doorOpen && here == st.index;
            }
        }

        // ------------------------------------------------------------------ shared helpers
        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        /// <summary>
        /// A copy of one of the cab materials (Resources/SubwayCabMaterials) in another colour; copies are shared.
        /// The editor builder saves these as assets in Assets/SubwayCab/Stations/Materials (by name).
        /// </summary>
        public static Material Tinted(string baseName, Color color, float smoothness = -1f)
        {
            string key = baseName + "_" + ColorUtility.ToHtmlStringRGBA(color) + (smoothness >= 0f ? "_" + Mathf.RoundToInt(smoothness * 100f) : "");
            if (Mats.TryGetValue(key, out var m) && m != null) return m;
            var basis = Resources.Load<Material>("SubwayCabMaterials/" + baseName);
            if (basis != null) m = new Material(basis);
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
            }
            m.name = key;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (smoothness >= 0f && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            Mats[key] = m;
            return m;
        }

        /// <summary>A primitive without a collider, sized and placed inside its parent.</summary>
        public static Transform Part(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool shadows = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
    }
}

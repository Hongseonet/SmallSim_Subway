using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// A simple figure on a station platform, put together from primitives (there is no character model in the
    /// project): stands waiting at the screen doors, looks at a phone, sits on a bench or strolls along the platform.
    /// Placed in the scene by StationDressing (Populate); swap in real character models later by replacing Create().
    /// </summary>
    public class StationPerson : MonoBehaviour
    {
        public enum Mode { Stand, Phone, Sit, Walk }
        public Mode mode;

        [SerializeField] Transform _body, _head, _thighL, _thighR, _shinL, _shinR, _armL, _armR, _foreL, _foreR;
        [SerializeField] float _seed, _phase, _hipY;

        // walking: back and forth along the platform
        [SerializeField] PlatformFrame _frame;
        [SerializeField] float _z, _zMin, _zMax, _lateral, _speed, _dir = 1f;

        static readonly Color[] Skin = { new Color(0.96f, 0.80f, 0.69f), new Color(0.89f, 0.72f, 0.58f), new Color(0.78f, 0.60f, 0.46f) };
        static readonly Color[] Hair = { new Color(0.07f, 0.06f, 0.06f), new Color(0.16f, 0.11f, 0.08f), new Color(0.32f, 0.22f, 0.14f), new Color(0.55f, 0.55f, 0.56f) };
        static readonly Color[] Tops =
        {
            new Color(0.15f, 0.18f, 0.28f), new Color(0.75f, 0.74f, 0.70f), new Color(0.55f, 0.16f, 0.16f), new Color(0.20f, 0.38f, 0.32f),
            new Color(0.82f, 0.68f, 0.30f), new Color(0.30f, 0.42f, 0.62f), new Color(0.12f, 0.12f, 0.13f), new Color(0.62f, 0.45f, 0.55f),
            new Color(0.45f, 0.36f, 0.26f), new Color(0.88f, 0.88f, 0.90f),
        };
        static readonly Color[] Bottoms = { new Color(0.10f, 0.11f, 0.14f), new Color(0.17f, 0.22f, 0.34f), new Color(0.30f, 0.29f, 0.27f), new Color(0.48f, 0.42f, 0.33f) };

        // ------------------------------------------------------------------ placement
        /// <summary>Puts `count` people on one platform: some on the benches, one or two walking, the rest waiting at the doors.</summary>
        public static GameObject Populate(Transform parent, PlatformFrame f, float doorLine, float moduleLength, List<Transform> benches, int count, int seed)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var root = new GameObject(StationDressing.PeopleName);
            root.transform.SetParent(parent, false);

            f.Pose(0f, 0f, out var origin, out var rot0);
            Vector3 dir = rot0 * Vector3.forward, right = rot0 * Vector3.right;
            Quaternion faceTrack = Quaternion.Euler(0f, -f.side * 90f, 0f);
            int left = count;

            // seated, where there are benches
            int sitters = Mathf.Min(benches.Count, Mathf.Max(1, count / 4));
            var free = new List<Transform>(benches);
            for (int k = 0; k < sitters && free.Count > 0; k++)
            {
                int bi = rng.Next(free.Count);
                var bench = free[bi]; free.RemoveAt(bi);
                if (!WorldBounds(bench, out var b)) continue;
                float len = Mathf.Abs(dir.x) * b.size.x + Mathf.Abs(dir.z) * b.size.z;      // along the platform
                float depth = Mathf.Abs(right.x) * b.size.x + Mathf.Abs(right.z) * b.size.z;
                float z = Vector3.Dot(b.center - origin, dir) + R(-1f, 1f) * Mathf.Max(0f, len * 0.5f - 0.4f);
                float lat = Mathf.Abs(Vector3.Dot(b.center - origin, right)) - depth * 0.5f + 0.24f;   // hips a little in from the front edge
                float seat = b.size.y > 0.65f ? 0.45f : b.size.y;                              // taller than that = has a backrest
                var p = Create(root.transform, rng, Mode.Sit, seat);
                f.Pose(z, lat, out var pos, out var rot);
                p.transform.SetPositionAndRotation(pos, rot * faceTrack);
                left--;
            }

            // strolling along the platform, behind the people waiting
            int walkers = Mathf.Min(left, count >= 8 ? 2 : 1);
            for (int k = 0; k < walkers; k++)
            {
                var p = Create(root.transform, rng, Mode.Walk, 0f);
                p._frame = f;
                p._zMin = 3f; p._zMax = Mathf.Max(4f, f.length - 3f);
                p._z = R(p._zMin, p._zMax);
                p._lateral = doorLine + R(1.55f, 1.9f);
                p._speed = R(0.95f, 1.35f);
                p._dir = rng.Next(2) == 0 ? 1f : -1f;
                p.PlaceWalker();
                left--;
            }

            // waiting in front of the doors that the train stops at
            int modules = Mathf.Max(1, Mathf.RoundToInt(f.length / Mathf.Max(1f, moduleLength)));
            float L = f.length / modules;
            int served = Mathf.Clamp(Mathf.FloorToInt((f.stop + 1f) / L + 0.5f), 1, modules);
            var taken = new List<Vector2>();
            for (int k = 0; k < left; k++)
            {
                Vector2 spot = Vector2.zero;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    spot = new Vector2((rng.Next(served) + 0.5f) * L + R(-0.9f, 0.9f), doorLine + R(0.5f, 1.25f));
                    bool clear = true;
                    foreach (var t in taken) if ((t - spot).sqrMagnitude < 0.5f) { clear = false; break; }
                    if (clear) break;
                }
                taken.Add(spot);
                var p = Create(root.transform, rng, rng.Next(5) < 2 ? Mode.Phone : Mode.Stand, 0f);
                f.Pose(spot.x, spot.y, out var pos, out var rot);
                p.transform.SetPositionAndRotation(pos, rot * faceTrack * Quaternion.Euler(0f, R(-35f, 35f), 0f));
            }
            return root;
        }

        static bool WorldBounds(Transform t, out Bounds b)
        {
            b = new Bounds();
            bool has = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return has;
        }

        // ------------------------------------------------------------------ figure
        public static StationPerson Create(Transform parent, System.Random rng, Mode mode, float seatHeight)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Color Pick(Color[] set) => set[rng.Next(set.Length)];
            Material skin = StationDressing.Tinted("Wall_OffWhite", Pick(Skin), 0.25f);
            Material hair = StationDressing.Tinted("Wall_OffWhite", Pick(Hair), 0.3f);
            Material top = StationDressing.Tinted("Wall_OffWhite", Pick(Tops), 0.15f);
            Material bottom = StationDressing.Tinted("Wall_OffWhite", Pick(Bottoms), 0.15f);
            Material shoe = StationDressing.Tinted("Wall_OffWhite", new Color(0.08f, 0.08f, 0.09f), 0.35f);

            var go = new GameObject("Person");
            go.transform.SetParent(parent, false);
            float scale = R(1.52f, 1.86f) / 1.72f;              // figure is modelled 1.72 m tall
            go.transform.localScale = Vector3.one * scale;
            var p = go.AddComponent<StationPerson>();
            p.mode = mode;
            p._seed = R(0f, 100f);
            p._phase = R(0f, 6.28f);

            Transform Pivot(Transform par, string n, Vector3 pos)
            {
                var t = new GameObject(n).transform;
                t.SetParent(par, false);
                t.localPosition = pos;
                return t;
            }
            Transform Limb(Transform pivot, string n, float length, float thick, Material m) =>
                StationDressing.Part(PrimitiveType.Capsule, pivot, n, new Vector3(0f, -length * 0.5f, 0f), new Vector3(thick, length * 0.5f, thick), m, true);

            p._hipY = mode == Mode.Sit ? seatHeight / scale + 0.07f : 0.9f;
            p._body = Pivot(go.transform, "Body", new Vector3(0f, p._hipY, 0f));
            float build = R(0.92f, 1.12f);
            StationDressing.Part(PrimitiveType.Capsule, p._body, "Torso", new Vector3(0f, 0.31f, 0f), new Vector3(0.34f * build, 0.31f, 0.21f * build), top, true);
            StationDressing.Part(PrimitiveType.Cube, p._body, "Hips", new Vector3(0f, 0.03f, 0f), new Vector3(0.31f * build, 0.16f, 0.19f * build), bottom, true);

            p._head = Pivot(p._body, "Head", new Vector3(0f, 0.62f, 0f));
            StationDressing.Part(PrimitiveType.Sphere, p._head, "Skull", new Vector3(0f, 0.13f, 0.01f), new Vector3(0.2f, 0.23f, 0.21f), skin, true);
            StationDressing.Part(PrimitiveType.Sphere, p._head, "Hair", new Vector3(0f, 0.165f, -0.02f), new Vector3(0.22f, 0.2f, 0.225f), hair, true);

            for (int e = -1; e <= 1; e += 2)
            {
                var arm = Pivot(p._body, e < 0 ? "Arm_L" : "Arm_R", new Vector3(e * 0.205f * build, 0.55f, 0f));
                Limb(arm, "Upper", 0.3f, 0.095f, top);
                var fore = Pivot(arm, "Fore", new Vector3(0f, -0.28f, 0f));
                Limb(fore, "Lower", 0.27f, 0.08f, top);
                StationDressing.Part(PrimitiveType.Sphere, fore, "Hand", new Vector3(0f, -0.29f, 0f), Vector3.one * 0.085f, skin, true);

                var thigh = Pivot(p._body, e < 0 ? "Leg_L" : "Leg_R", new Vector3(e * 0.09f, 0f, 0f));
                Limb(thigh, "Thigh", 0.47f, 0.145f, bottom);
                var shin = Pivot(thigh, "Shin", new Vector3(0f, -0.45f, 0f));
                Limb(shin, "Calf", 0.44f, 0.115f, bottom);
                StationDressing.Part(PrimitiveType.Cube, shin, "Shoe", new Vector3(0f, -0.415f, 0.05f), new Vector3(0.1f, 0.07f, 0.25f), shoe, true);

                if (e < 0) { p._armL = arm; p._foreL = fore; p._thighL = thigh; p._shinL = shin; }
                else { p._armR = arm; p._foreR = fore; p._thighR = thigh; p._shinR = shin; }
            }

            // rotation about X: negative swings a hanging limb forward
            if (mode == Mode.Sit)
            {
                p._thighL.localRotation = Quaternion.Euler(-90f, 4f, 0f); p._thighR.localRotation = Quaternion.Euler(-90f, -4f, 0f);
                p._shinL.localRotation = p._shinR.localRotation = Quaternion.Euler(90f, 0f, 0f);
                p._armL.localRotation = p._armR.localRotation = Quaternion.Euler(-28f, 0f, 0f);
                p._foreL.localRotation = p._foreR.localRotation = Quaternion.Euler(-50f, 0f, 0f);
            }
            else if (mode == Mode.Phone)
            {
                p._armR.localRotation = Quaternion.Euler(-20f, 0f, 0f);
                p._foreR.localRotation = Quaternion.Euler(-100f, 0f, 0f);
                StationDressing.Part(PrimitiveType.Cube, p._foreR, "Phone", new Vector3(0f, -0.33f, -0.02f), new Vector3(0.075f, 0.012f, 0.15f), shoe);
                p._foreL.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            }
            else p._foreL.localRotation = p._foreR.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            return p;
        }

        // ------------------------------------------------------------------ motion
        void PlaceWalker()
        {
            _frame.Pose(_z, _lateral, out var pos, out var rot);
            transform.SetPositionAndRotation(pos, _dir > 0f ? rot : rot * Quaternion.Euler(0f, 180f, 0f));
        }

        // ------------------------------------------------------------------ boarding and leaving a train
        [System.NonSerialized] List<Vector3> _path;
        int _leg;
        float _delay, _travelSpeed;
        Mode _then;
        Transform _thenParent;

        /// <summary>True while walking a path given to Travel().</summary>
        public bool Travelling => _path != null;

        /// <summary>
        /// Walks through the given world points after `delay` seconds (a seated person stays seated until then), then
        /// becomes a child of `thenParent` and stands there in mode `then`.
        /// </summary>
        public void Travel(List<Vector3> worldPoints, float speed, float delay, Mode then, Transform thenParent)
        {
            if (worldPoints == null || worldPoints.Count == 0) return;
            _path = worldPoints; _leg = 0; _delay = delay; _travelSpeed = Mathf.Max(0.2f, speed);
            _then = then; _thenParent = thenParent;
        }

        /// <summary>Ends a Travel() at once, at its last point (the train is about to leave).</summary>
        public void FinishTravel()
        {
            if (_path == null) return;
            transform.position = _path[_path.Count - 1];
            EndTravel();
        }

        void EndTravel()
        {
            _path = null;
            if (_thenParent != null) transform.SetParent(_thenParent, true);
            mode = _then;
            _hipY = 0.9f;
            _body.localPosition = new Vector3(0f, _hipY, 0f);
            _thighL.localRotation = _thighR.localRotation = _shinL.localRotation = _shinR.localRotation = Quaternion.identity;
            _armL.localRotation = _armR.localRotation = Quaternion.identity;
            _foreL.localRotation = _foreR.localRotation = Quaternion.Euler(-10f, 0f, 0f);
        }

        void TravelStep()
        {
            if (_delay > 0f) { _delay -= Time.deltaTime; return; }
            mode = Mode.Stand; _hipY = 0.9f;                       // on its feet from here on
            Vector3 target = _path[_leg], pos = transform.position;
            Vector3 flat = target - pos; flat.y = 0f;
            if (flat.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), Time.deltaTime * 9f);
            transform.position = Vector3.MoveTowards(pos, target, _travelSpeed * Time.deltaTime);
            Stride(_travelSpeed);
            if ((transform.position - target).sqrMagnitude < 1e-4f && ++_leg >= _path.Count) EndTravel();
        }

        /// <summary>One frame of the walk cycle at the given speed.</summary>
        void Stride(float speed)
        {
            _phase += speed / 0.7f * Mathf.PI * Time.deltaTime;      // one step every 0.7 m
            float sw = Mathf.Sin(_phase);
                _thighL.localRotation = Quaternion.Euler(-sw * 26f, 0f, 0f);
                _thighR.localRotation = Quaternion.Euler(sw * 26f, 0f, 0f);
                _shinL.localRotation = Quaternion.Euler(Mathf.Max(0f, -Mathf.Cos(_phase)) * 38f, 0f, 0f);   // knee bends as the leg comes through
                _shinR.localRotation = Quaternion.Euler(Mathf.Max(0f, Mathf.Cos(_phase)) * 38f, 0f, 0f);
                _armL.localRotation = Quaternion.Euler(sw * 18f, 0f, 0f);
                _armR.localRotation = Quaternion.Euler(-sw * 18f, 0f, 0f);
                _body.localPosition = new Vector3(0f, _hipY - 0.012f + Mathf.Abs(Mathf.Cos(_phase)) * 0.024f, 0f);
        }

        void Update()
        {
            if (_path != null) { TravelStep(); return; }
            float t = Time.time + _seed;
            if (mode == Mode.Walk)
            {
                _z += _dir * _speed * Time.deltaTime;
                if (_z > _zMax) { _z = _zMax; _dir = -1f; }
                else if (_z < _zMin) { _z = _zMin; _dir = 1f; }
                PlaceWalker();
                Stride(_speed);
                return;
            }

            // standing / sitting: shift weight a little and look around
            _body.localRotation = Quaternion.Euler(mode == Mode.Sit ? -4f : 0f, 0f, Mathf.Sin(t * 0.55f) * 1.3f);
            if (mode == Mode.Phone) _head.localRotation = Quaternion.Euler(24f + Mathf.Sin(t * 0.4f) * 3f, 0f, 0f);
            else _head.localRotation = Quaternion.Euler(2f, (Mathf.PerlinNoise(t * 0.12f, _seed) - 0.5f) * 90f, 0f);
        }
    }
}

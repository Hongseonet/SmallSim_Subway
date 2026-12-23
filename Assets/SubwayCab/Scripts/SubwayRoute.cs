using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubwayCab
{
    /// <summary>
    /// The subway line placed in the scene (Subway_Line). Holds the track centre line (straights and curves,
    /// sampled every ~2 m at ground level) and the stations along it. At runtime the cab drives along this line:
    /// CabController calls Advance() with the distance travelled each frame, and the cab is placed on the track
    /// and turned to follow its curves. The tunnel, rails and stations themselves never move.
    /// </summary>
    public class SubwayRoute : MonoBehaviour
    {
        public bool loop = true;
        [Tooltip("Height of the cab floor above the track ground level (rail head + 1.0 m).")]
        public float cabFloorAboveGround = 1.36f;
        [Tooltip("Distance along the line where the cab starts (metres from the first point).")]
        public float startDistance;
        public Vector3[] points;

        [Header("Stations (distances along the line, metres)")]
        public string[] stationNames;
        public float[] stationStops;
        public float[] stationStarts;
        public float[] stationEnds;
        [Tooltip("Doors may open when the cab is stopped within this distance of a station's stopping point.")]
        public float doorTolerance = 12f;

        public float Distance { get; private set; }
        public float Length { get { if (_cum == null) BuildTable(); return _total; } }
        /// <summary>The cab driving along this line (null until one attaches).</summary>
        public CabController Cab { get; private set; }

        float[] _cum;
        float _total;
        Transform _cab;
        Quaternion _rotOffset = Quaternion.identity;

        /// <summary>Recomputes the distance table after the points were edited.</summary>
        public void RefreshTable() => BuildTable();

        void BuildTable()
        {
            if (points == null || points.Length < 2) return;
            int n = points.Length;
            _cum = new float[n + 1];
            for (int i = 0; i < n; i++)
            {
                Vector3 b = i + 1 < n ? points[i + 1] : (loop ? points[0] : points[i]);
                _cum[i + 1] = _cum[i] + Vector3.Distance(points[i], b);
            }
            _total = loop ? _cum[n] : _cum[n - 1];
        }

        /// <summary>Puts the cab on the line at startDistance and keeps it there from now on.</summary>
        public void Attach(CabController cab)
        {
            BuildTable();
            if (_cum == null) return;
            _cab = cab.transform;
            Cab = cab;
            Distance = Wrap(startDistance);
            Sample(Distance, out _, out var dir);
            // keep whatever way the model is rotated relative to the direction of travel
            _rotOffset = Quaternion.Inverse(Quaternion.LookRotation(dir, Vector3.up)) * _cab.rotation;

            // lights placed in front of the cab in the scene travel with it
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                var scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    if (root.name.StartsWith("Cab_Headlight")) root.transform.SetParent(_cab, true);
            }
            Apply();
        }

        public void Advance(float metres)
        {
            if (_cab == null) return;
            Distance = Wrap(Distance + metres);
            Apply();
        }

        Quaternion _sway = Quaternion.identity;
        float _bob;

        /// <summary>Small body motion of the cab on top of its place on the track (rotation in the track's frame: X pitch, Z roll; bob in metres).</summary>
        public void SetSway(Quaternion rotation, float bob) { _sway = rotation; _bob = bob; }

        float Wrap(float d) => loop ? Mathf.Repeat(d, _total) : Mathf.Clamp(d, 0f, _total);

        void Apply()
        {
            Sample(Distance, out var p, out var dir);
            _cab.SetPositionAndRotation(p + Vector3.up * (cabFloorAboveGround + _bob),
                Quaternion.LookRotation(dir, Vector3.up) * _sway * _rotOffset);
        }

        /// <summary>Position on the track at distance d, and the smoothed direction of travel there.</summary>
        public void Sample(float d, out Vector3 pos, out Vector3 dir)
        {
            if (_cum == null) BuildTable();   // usable in the editor and before a cab attaches
            pos = PointAt(d);
            Vector3 a = PointAt(d - 3f), b = PointAt(d + 3f);
            dir = b - a; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();
        }

        Vector3 PointAt(float d)
        {
            d = Wrap(d);
            int lo = 0, hi = _cum.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (_cum[mid] <= d) lo = mid; else hi = mid; }
            int n = points.Length;
            Vector3 a = points[lo % n], b = points[(lo + 1) % n];
            float seg = _cum[lo + 1] - _cum[lo];
            return seg > 1e-5f ? Vector3.Lerp(a, b, (d - _cum[lo]) / seg) : a;
        }

        // ------------------------------------------------------------------ stations
        int StationCount => stationNames == null ? 0 : stationNames.Length;

        /// <summary>Signed distance from the cab to station i's stopping point, measured forward along the line.</summary>
        float Ahead(int i)
        {
            float d = stationStops[i] - Distance;
            if (loop) d = Mathf.Repeat(d + _total * 0.5f, _total) - _total * 0.5f;
            return d;
        }

        /// <summary>The station whose platform the cab is at right now (-1 if none).</summary>
        public int CurrentStation()
        {
            for (int i = 0; i < StationCount; i++)
            {
                float s0 = stationStarts[i], s1 = stationEnds[i];
                if (Distance >= s0 && Distance <= s1) return i;
            }
            return -1;
        }

        public bool CanOpenDoors()
        {
            int i = CurrentStation();
            return i >= 0 && Mathf.Abs(Ahead(i)) <= doorTolerance;
        }

        /// <summary>Next stopping point ahead (or the one the cab is overshooting by a little).</summary>
        public bool NextStop(out string name, out float distance)
        {
            name = null; distance = 0f;
            float best = float.MaxValue; int bi = -1;
            for (int i = 0; i < StationCount; i++)
            {
                float d = stationStops[i] - Distance;
                if (loop) d = Mathf.Repeat(d + doorTolerance, _total) - doorTolerance;
                if (d >= -doorTolerance && d < best) { best = d; bi = i; }
            }
            if (bi < 0) return false;
            name = stationNames[bi]; distance = best;
            return true;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            if (points == null || points.Length < 2) return;
            Gizmos.color = new Color(0.2f, 0.9f, 0.4f);
            for (int i = 0; i + 1 < points.Length; i++) Gizmos.DrawLine(points[i], points[i + 1]);
            if (loop) Gizmos.DrawLine(points[points.Length - 1], points[0]);
        }
#endif
    }
}

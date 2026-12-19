using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Sits on the "Subway_Tunnel" object placed in the scene. Its child groups (Tunnel_Segments, Rails, Lamps)
    /// hold the tunnel pieces laid out along its local +Z (the direction the train drives). Nothing is created
    /// at runtime: the cab stays still and these placed pieces stream past it at the train's speed, each one
    /// moving from behind to the front (or back again when reversing) once it leaves the visible range.
    /// Edit, add or remove pieces in the editor; spacing is worked out from where they are placed.
    /// </summary>
    public class SubwayTunnel : MonoBehaviour
    {
        [Tooltip("Pieces further than this behind the cab move to the front (metres).")]
        public float keepBehind = 30f;
        [Tooltip("Pieces further than this ahead move back behind the cab when reversing (metres).")]
        public float viewAhead = 170f;
        public string[] laneGroups = { "Tunnel_Segments", "Rails", "Lamps" };

        class Piece { public Transform t; public float length, minZ, start; }

        class Lane
        {
            public readonly List<Piece> items = new List<Piece>();

            public void Place(Piece p)
            {
                var lp = p.t.localPosition;
                lp.z = p.start - p.minZ;
                p.t.localPosition = lp;
            }

            public void Shift(float d, float back, float front)
            {
                if (items.Count < 2) return;
                foreach (var p in items) { p.start -= d; Place(p); }
                int guard = items.Count;
                while (items[0].start + items[0].length < back && guard-- > 0)
                {
                    var p = items[0]; var last = items[items.Count - 1];
                    items.RemoveAt(0);
                    p.start = last.start + last.length; Place(p);
                    items.Add(p);
                }
                guard = items.Count;
                while (items[items.Count - 1].start > front && guard-- > 0)
                {
                    var p = items[items.Count - 1]; var first = items[0];
                    items.RemoveAt(items.Count - 1);
                    p.start = first.start - p.length; Place(p);
                    items.Insert(0, p);
                }
            }
        }

        readonly List<Lane> _lanes = new List<Lane>();

        void Awake()
        {
            foreach (var groupName in laneGroups)
            {
                var group = transform.Find(groupName);
                if (group == null || group.childCount == 0) continue;
                var lane = new Lane();
                foreach (Transform child in group)
                {
                    // moving pieces don't need physics; the tunnel asset ships with mesh colliders
                    foreach (var c in child.GetComponentsInChildren<Collider>(true)) Destroy(c);
                    float minZ = 0f;
                    if (MeshBounds(child, out var b)) minZ = b.min.z;
                    lane.items.Add(new Piece { t = child, minZ = minZ, start = child.localPosition.z + minZ });
                }
                lane.items.Sort((a, c) => a.start.CompareTo(c.start));
                // each piece's length = gap to the next one as placed in the scene
                for (int i = 0; i < lane.items.Count; i++)
                {
                    lane.items[i].length = i + 1 < lane.items.Count
                        ? lane.items[i + 1].start - lane.items[i].start
                        : (i > 0 ? lane.items[i - 1].length : 10f);
                    if (lane.items[i].length < 0.1f) lane.items[i].length = 0.1f;
                }
                _lanes.Add(lane);
            }
        }

        /// <summary>Called by CabController every frame with the distance the train moved (negative = reversing).</summary>
        public void Advance(float metres)
        {
            if (Mathf.Abs(metres) < 1e-6f) return;
            foreach (var lane in _lanes) lane.Shift(metres, -keepBehind, viewAhead);
        }

        /// <summary>Bounds of the meshes under a piece, in that piece's own axes.</summary>
        static bool MeshBounds(Transform piece, out Bounds result)
        {
            bool has = false;
            result = new Bounds();
            Matrix4x4 toPiece = piece.worldToLocalMatrix;
            foreach (var mf in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                Matrix4x4 m = toPiece * mf.transform.localToWorldMatrix;
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3(
                        (c & 1) == 0 ? mb.min.x : mb.max.x,
                        (c & 2) == 0 ? mb.min.y : mb.max.y,
                        (c & 4) == 0 ? mb.min.z : mb.max.z);
                    var p = m.MultiplyPoint3x4(corner);
                    if (!has) { result = new Bounds(p, Vector3.zero); has = true; }
                    else result.Encapsulate(p);
                }
            }
            return has;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// The departure signal at the end of a platform: red while the train stands there with its doors open, green otherwise.
    /// </summary>
    public class TrackSignal : MonoBehaviour
    {
        public SubwayRoute route;
        public int station;
        public Renderer red, green;
        public Material redOn, redOff, greenOn, greenOff;
        bool _stop;

        void Update()
        {
            bool stop = route != null && route.Cab != null && route.Cab.doorOpen && route.CurrentStation() == station;
            if (stop == _stop) return;
            _stop = stop;
            if (red != null) red.sharedMaterial = stop ? redOn : redOff;
            if (green != null) green.sharedMaterial = stop ? greenOff : greenOn;
        }
    }

    /// <summary>
    /// Furnishes one station ("Decor" under the station): tiled wall with the line's colour band behind the platform,
    /// hanging name signs, lit advertising panels on the wall across the track, a vending machine and bins, the
    /// departure signal and the stop marker. Where the walls and ceiling are is measured from the tunnel's colliders.
    /// </summary>
    public static class StationDecor
    {
        static Material M(float r, float g, float b, float smooth) => StationDressing.Tinted("Wall_OffWhite", new Color(r, g, b), smooth);
        static Transform Box(Transform p, string n, float x, float y, float z, float sx, float sy, float sz, Material m) =>
            StationDressing.Part(PrimitiveType.Cube, p, n, new Vector3(x, y, z), new Vector3(sx, sy, sz), m);

        /// <summary>A material that glows in its own colour.</summary>
        static Material Glow(Color c, float strength)
        {
            var m = StationDressing.Tinted("Ceiling_Light", c);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * strength);
            return m;
        }

        static Transform Anchor(Transform parent, string name, PlatformFrame f, float z, float lateral)
        {
            f.Pose(z, lateral, out var pos, out var rot);
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(pos, rot);
            return t;
        }

        static float Probe(Vector3 from, Vector3 dir, float max, float fallback, float lo, float hi)
        {
            float d = Physics.Raycast(from, dir, out var hit, max, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : fallback;
            return d < lo || d > hi ? fallback : d;
        }

        public static GameObject Build(Transform parent, PlatformFrame f, float doorLine, int station, Color lineColor, Material signMaterial, List<Transform> benches)
        {
            var root = new GameObject(StationDressing.DecorName);
            root.transform.SetParent(parent, false);
            float s = f.side;

            // measure the station box from the middle of the platform
            Physics.SyncTransforms();
            f.Pose(f.length * 0.5f, 3.6f, out var mid, out var rot);
            Vector3 toWall = rot * Vector3.right * s;
            float wallLat = 3.6f + Probe(mid + Vector3.up * 2.75f, toWall, 5f, 1.15f, 0.3f, 4f);
            float ceiling = 0.4f + Probe(mid + Vector3.up * 0.4f, Vector3.up, 9f, 4f, 2.6f, 8f);
            f.Pose(f.length * 0.5f, 0f, out var centre, out _);
            float farLat = Probe(centre + Vector3.up * 1.9f, -toWall, 7f, 4f, 1.9f, 6.5f);
            Debug.Log($"[SubwayCab] Station {station}: platform wall {wallLat:0.00} m and far wall {farLat:0.00} m from the track, ceiling {ceiling:0.00} m above the platform.");

            // ---- wall behind the platform: tile wainscot, white panels, line colour band
            Material tile = M(0.80f, 0.76f, 0.66f, 0.45f), panel = M(0.90f, 0.90f, 0.88f, 0.4f);
            Material band = StationDressing.Tinted("Wall_OffWhite", lineColor, 0.5f), dark = M(0.14f, 0.15f, 0.17f, 0.4f), steel = M(0.74f, 0.76f, 0.78f, 0.65f);
            float top = Mathf.Min(3.1f, ceiling - 0.15f);
            int segs = Mathf.Max(1, Mathf.CeilToInt(f.length / 10f));
            float seg = f.length / segs;
            for (int i = 0; i < segs; i++)
            {
                var a = Anchor(root.transform, "Wall_" + i.ToString("00"), f, (i + 0.5f) * seg, wallLat - 0.04f);
                Box(a, "Tile", 0f, 0.55f, 0f, 0.04f, 1.1f, seg, tile);
                Box(a, "Panel", 0f, 1.8f, 0f, 0.04f, 1.4f, seg, panel);
                Box(a, "Line_Band", 0f, 2.6f, 0f, 0.045f, 0.2f, seg, band);
                if (top > 2.75f) Box(a, "Panel_Top", 0f, (2.7f + top) * 0.5f, 0f, 0.04f, top - 2.7f, seg, panel);
                Box(a, "Skirting", -s * 0.015f, 0.06f, 0f, 0.05f, 0.12f, seg, dark);
            }

            // ---- name signs hanging over the platform, readable from both directions
            float signLat = (doorLine + wallLat) * 0.5f;
            for (float z = 20f; z < f.length - 5f; z += 30f)
            {
                var a = Anchor(root.transform, "Hanging_Sign", f, z, signLat);
                Box(a, "Board", 0f, 2.75f, 0f, 1.9f, 0.5f, 0.06f, dark);
                if (signMaterial != null)
                {
                    StationDressing.Part(PrimitiveType.Quad, a, "Face_A", new Vector3(0f, 2.75f, -0.034f), new Vector3(1.8f, 0.45f, 1f), signMaterial);
                    var b = StationDressing.Part(PrimitiveType.Quad, a, "Face_B", new Vector3(0f, 2.75f, 0.034f), new Vector3(1.8f, 0.45f, 1f), signMaterial);
                    b.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
                float rod = Mathf.Max(0.1f, ceiling - 3f);
                Box(a, "Rod", 0.8f, 3f + rod * 0.5f, 0f, 0.03f, rod, 0.03f, steel);
                Box(a, "Rod", -0.8f, 3f + rod * 0.5f, 0f, 0.03f, rod, 0.03f, steel);
            }

            // ---- lit advertising panels on the wall across the track
            Color[] ads = { new Color(0.95f, 0.85f, 0.6f), new Color(0.6f, 0.8f, 0.95f), new Color(0.95f, 0.65f, 0.6f), new Color(0.7f, 0.9f, 0.7f), new Color(0.85f, 0.75f, 0.95f) };
            int ad = station;
            for (float z = 10f; z < f.length - 4f; z += 15f)
            {
                var a = Anchor(root.transform, "Ad_Panel", f, z, -(farLat - 0.07f));
                Box(a, "Frame", 0f, 1.9f, 0f, 0.1f, 1.5f, 3.3f, dark);
                Box(a, "Light", s * 0.055f, 1.9f, 0f, 0.02f, 1.3f, 3.1f, Glow(ads[ad++ % ads.Length], 1.4f));
            }

            // ---- vending machine and bins against the platform wall, clear of the benches
            f.Pose(0f, 0f, out var origin, out var rot0);
            Vector3 dir = rot0 * Vector3.forward;
            var used = new List<float>();
            foreach (var b in benches) used.Add(Vector3.Dot(b.position - origin, dir));
            float Free(float want)
            {
                for (int k = 0; k < 20; k++)
                {
                    float z = Mathf.Repeat(want + k * 4f, Mathf.Max(1f, f.length - 6f)) + 3f;
                    bool clear = true;
                    foreach (float u in used) if (Mathf.Abs(u - z) < 3f) { clear = false; break; }
                    if (clear) { used.Add(z); return z; }
                }
                return want;
            }
            var vm = Anchor(root.transform, "Vending_Machine", f, Free(f.length * 0.3f), wallLat - 0.48f);
            Box(vm, "Body", 0f, 0.925f, 0f, 0.75f, 1.85f, 1.1f, M(0.10f, 0.26f, 0.62f, 0.5f));
            Box(vm, "Window", -s * 0.38f, 1.25f, 0f, 0.02f, 0.95f, 0.85f, Glow(new Color(0.92f, 0.95f, 1f), 1.2f));
            Box(vm, "Slot", -s * 0.38f, 0.4f, 0f, 0.02f, 0.28f, 0.85f, dark);
            foreach (float want in new[] { f.length * 0.55f, f.length * 0.8f })
            {
                var bin = Anchor(root.transform, "Bin", f, Free(want), wallLat - 0.3f);
                Box(bin, "Body", 0f, 0.375f, 0f, 0.38f, 0.75f, 0.38f, steel);
                Box(bin, "Lid", 0f, 0.77f, 0f, 0.41f, 0.04f, 0.41f, dark);
            }

            // ---- departure signal past the stopping point and the stop marker beside the cab, on the far wall
            var sg = Anchor(root.transform, "Departure_Signal", f, f.stop + 7f, -(farLat - 0.3f));
            Box(sg, "Post", 0f, 0.45f, 0f, 0.08f, 3.7f, 0.08f, dark);
            Box(sg, "Head", 0f, 2.3f, 0f, 0.26f, 0.72f, 0.22f, dark);
            var signal = sg.gameObject.AddComponent<TrackSignal>();
            signal.route = f.route;
            signal.station = station;
            signal.redOn = Glow(new Color(1f, 0.12f, 0.08f), 3f);
            signal.greenOn = Glow(new Color(0.1f, 0.9f, 0.35f), 3f);
            signal.redOff = M(0.22f, 0.04f, 0.04f, 0.3f);
            signal.greenOff = M(0.04f, 0.18f, 0.08f, 0.3f);
            signal.red = StationDressing.Part(PrimitiveType.Sphere, sg, "Lamp_Red", new Vector3(0f, 2.47f, -0.1f), Vector3.one * 0.17f, signal.redOff).GetComponent<Renderer>();
            signal.green = StationDressing.Part(PrimitiveType.Sphere, sg, "Lamp_Green", new Vector3(0f, 2.13f, -0.1f), Vector3.one * 0.17f, signal.greenOn).GetComponent<Renderer>();

            var marker = Anchor(root.transform, "Stop_Marker", f, f.stop + 1.2f, -(farLat - 0.06f));
            var plate = Box(marker, "Plate", 0f, 1.7f, 0f, 0.03f, 0.45f, 0.45f, M(0.95f, 0.78f, 0.1f, 0.4f));
            plate.localRotation = Quaternion.Euler(45f, 0f, 0f);
            return root;
        }
    }
}

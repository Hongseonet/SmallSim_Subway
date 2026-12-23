using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Builds one passenger car out of primitives (the project has no modern car model): shell with windows, three
    /// double doors a side, bench seats, grab rails and straps, ceiling lights, underframe and bogies.
    /// Car axes: +Z toward the front of the train, Y = 0 at floor level (= platform level), X = right.
    /// The editor builder merges the fixed parts into one mesh shared by every car; doors and passengers stay separate.
    /// </summary>
    public static class TrainCar
    {
        public const float Length = 19.5f, Pitch = 20f, Width = 3f, Height = 2.3f, Wall = 0.08f;
        public const float DoorWidth = 1.3f, DoorHeight = 1.9f, SeatHeight = 0.48f;
        /// <summary>Cab origin (the point that follows the track) to the front end of the first car: the cab's rear wall.</summary>
        public const float FrontOffset = 1.9f;
        /// <summary>Door centres, metres behind the front end of the car. With FrontOffset they fall on the 5 m screen door grid.</summary>
        public static readonly float[] DoorsFromFront = { 5.6f, 10.6f, 15.6f };

        /// <summary>True if a train of `cars` cars has a door `behindCab` metres behind the cab's stopping point.</summary>
        public static bool HasDoorAt(float behindCab, int cars)
        {
            for (int i = 0; i < cars; i++)
                foreach (float d in DoorsFromFront)
                    if (Mathf.Abs(behindCab - (FrontOffset + i * Pitch + d)) < 0.6f) return true;
            return false;
        }

        static Material M(float r, float g, float b, float smooth) => StationDressing.Tinted("Wall_OffWhite", new Color(r, g, b), smooth);
        static Material Shell => M(0.86f, 0.87f, 0.88f, 0.5f);
        static Material Glass => StationDressing.Tinted("Glass", new Color(0.6f, 0.75f, 0.8f, 0.15f));

        static Transform Box(Transform p, string n, float x, float y, float z, float sx, float sy, float sz, Material m) =>
            StationDressing.Part(PrimitiveType.Cube, p, n, new Vector3(x, y, z), new Vector3(sx, sy, sz), m);

        /// <summary>A round bar from a cylinder: along Z when `alongZ`, upright otherwise.</summary>
        static void Bar(Transform p, string n, float x, float y, float z, float length, bool alongZ, Material m)
        {
            var t = StationDressing.Part(PrimitiveType.Cylinder, p, n, new Vector3(x, y, z), new Vector3(0.035f, length * 0.5f, 0.035f), m);
            if (alongZ) t.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        /// <summary>The stretches of side wall between the doors (x = rear end, y = front end, in car Z).</summary>
        public static List<Vector2> Stretches()
        {
            var r = new List<Vector2>();
            float a = -Length * 0.5f;
            for (int k = DoorsFromFront.Length - 1; k >= 0; k--)
            {
                float c = Length * 0.5f - DoorsFromFront[k];
                r.Add(new Vector2(a, c - DoorWidth * 0.5f));
                a = c + DoorWidth * 0.5f;
            }
            r.Add(new Vector2(a, Length * 0.5f));
            return r;
        }

        // ------------------------------------------------------------------ fixed parts
        /// <summary>Everything of a car that never moves. `staticDoorSide` gets doors that stay shut (-1 = left), the other side is left open for AddDoors.</summary>
        public static GameObject BuildBody(Color lineColor, float staticDoorSide = -1f)
        {
            var go = new GameObject("Body");
            var t = go.transform;
            Material shell = Shell, glass = Glass;
            Material band = StationDressing.Tinted("Wall_OffWhite", lineColor, 0.5f);
            Material dark = M(0.12f, 0.13f, 0.15f, 0.4f);
            Material floor = M(0.56f, 0.58f, 0.61f, 0.35f);
            Material steel = M(0.76f, 0.78f, 0.8f, 0.7f);
            Material seat = M(0.12f, 0.33f, 0.72f, 0.25f), seatPriority = M(0.85f, 0.3f, 0.55f, 0.25f);
            Material white = M(0.95f, 0.95f, 0.95f, 0.4f);
            Material lamp = Resources.Load<Material>("SubwayCabMaterials/Ceiling_Light");
            if (lamp == null) lamp = white;
            float hw = Width * 0.5f, H = Height, L = Length;

            // floor, roof, ends
            Box(t, "Floor", 0f, -0.05f, 0f, Width, 0.1f, L, floor);
            Box(t, "Aisle_Stripe", 0f, 0.004f, 0f, 0.5f, 0.008f, L - 0.4f, band);
            Box(t, "Roof", 0f, H + 0.05f, 0f, Width, 0.1f, L, shell);
            Box(t, "Roof_Crown", 0f, H + 0.16f, 0f, Width - 0.5f, 0.12f, L - 0.6f, shell);
            Box(t, "Aircon", 0f, H + 0.34f, 5f, 1.8f, 0.26f, 3.2f, dark);
            Box(t, "Aircon", 0f, H + 0.34f, -5f, 1.8f, 0.26f, 3.2f, dark);
            for (int e = -1; e <= 1; e += 2)
            {
                float z = e * (L * 0.5f - Wall * 0.5f);
                for (int s = -1; s <= 1; s += 2) Box(t, "End_Wall", s * 0.975f, H * 0.5f, z, 1.05f, H, Wall, shell);
                Box(t, "End_Top", 0f, 2f + (H - 2f) * 0.5f, z, 0.9f, H - 2f, Wall, shell);
                Box(t, "Light_Strip", e * 0.5f, H - 0.012f, 0f, 0.22f, 0.02f, L - 1.5f, lamp);
            }
            // gangway to the next car, at the rear end
            float gz = -(L * 0.5f + (Pitch - L) * 0.5f);
            Box(t, "Gangway_Floor", 0f, -0.03f, gz, 0.9f, 0.05f, Pitch - L + 0.1f, dark);
            Box(t, "Gangway_Top", 0f, 2.03f, gz, 1f, 0.05f, Pitch - L + 0.1f, dark);
            for (int s = -1; s <= 1; s += 2) Box(t, "Gangway_Side", s * 0.475f, 1f, gz, 0.05f, 2.05f, Pitch - L + 0.1f, dark);
            for (int k = -1; k <= 1; k++) Box(t, "Display", 0f, 2.14f, k * 6f, 1.1f, 0.24f, 0.06f, dark);

            // sides
            foreach (int s in new[] { -1, 1 })
            {
                float wx = s * (hw - Wall * 0.5f);
                Box(t, "Side_Header", wx, DoorHeight + (H - DoorHeight) * 0.5f, 0f, Wall, H - DoorHeight, L, shell);
                var stretches = Stretches();
                for (int i = 0; i < stretches.Count; i++)
                {
                    float a = stretches[i].x, b = stretches[i].y, len = b - a, mid = (a + b) * 0.5f;
                    Box(t, "Side_Lower", wx, 0.45f, mid, Wall, 0.9f, len, shell);
                    Box(t, "Side_Pillar", wx, 1.4f, a + 0.15f, Wall, 1f, 0.3f, shell);
                    Box(t, "Side_Pillar", wx, 1.4f, b - 0.15f, Wall, 1f, 0.3f, shell);
                    Box(t, "Window", wx, 1.4f, mid, 0.03f, 1f, len - 0.6f, glass);
                    Box(t, "Line_Band", s * (hw + 0.007f), 0.72f, mid, 0.012f, 0.18f, len, band);

                    // bench along the wall, rail and straps above it, a pole at each end
                    float a2 = a + (i == 0 ? Wall + 0.15f : 0.25f), b2 = b - (i == stretches.Count - 1 ? Wall + 0.15f : 0.25f);
                    float bl = b2 - a2, bm = (a2 + b2) * 0.5f;
                    Material sm = i == 0 ? seatPriority : seat;
                    Box(t, "Seat", s * (hw - Wall - 0.23f), SeatHeight - 0.05f, bm, 0.46f, 0.1f, bl, sm);
                    Box(t, "Seat_Back", s * (hw - Wall - 0.04f), 0.72f, bm, 0.08f, 0.42f, bl, sm);
                    Box(t, "Seat_Base", s * (hw - Wall - 0.2f), 0.2f, bm, 0.36f, 0.4f, bl - 0.1f, steel);
                    Box(t, "Seat_End", s * (hw - Wall - 0.24f), 0.62f, a2 - 0.015f, 0.48f, 0.74f, 0.03f, steel);
                    Box(t, "Seat_End", s * (hw - Wall - 0.24f), 0.62f, b2 + 0.015f, 0.48f, 0.74f, 0.03f, steel);
                    float rx = s * (hw - Wall - 0.5f);
                    Bar(t, "Rail", rx, 1.86f, bm, bl, true, steel);
                    Bar(t, "Pole", rx, H * 0.5f, a2, H, false, steel);
                    Bar(t, "Pole", rx, H * 0.5f, b2, H, false, steel);
                    for (float z = a2 + 0.45f; z < b2 - 0.3f; z += 0.6f)
                    {
                        Box(t, "Strap", rx, 1.74f, z, 0.02f, 0.2f, 0.03f, white);
                        Box(t, "Strap_Grip", rx, 1.63f, z, 0.03f, 0.025f, 0.12f, white);
                    }
                }
                if (s == Mathf.RoundToInt(staticDoorSide)) AddDoors(t, s, null, null, null);
            }

            // underframe, equipment boxes, bogies (rail head is 1 m below the floor)
            Box(t, "Underframe", 0f, -0.3f, 0f, Width - 0.3f, 0.4f, L - 0.6f, dark);
            for (int k = -1; k <= 1; k++) Box(t, "Equipment", 0f, -0.68f, k * 3f, 2.4f, 0.4f, 2.4f, dark);
            for (int e = -1; e <= 1; e += 2)
            {
                float bz = e * 6.5f;
                Box(t, "Bogie", 0f, -0.66f, bz, 2.2f, 0.28f, 3f, dark);
                for (int s = -1; s <= 1; s += 2)
                    for (int w = -1; w <= 1; w += 2)
                    {
                        var wheel = StationDressing.Part(PrimitiveType.Cylinder, t, "Wheel", new Vector3(s * 0.7175f, -0.57f, bz + w * 1.05f), new Vector3(0.86f, 0.065f, 0.86f), steel);
                        wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    }
            }
            return go;
        }

        // ------------------------------------------------------------------ doors
        /// <summary>
        /// The double doors of one side (s = +1 right, -1 left). With lists given, each leaf is recorded with its shut
        /// position and slide distance so TrainConsist can move it; without, they are plain shut doors.
        /// </summary>
        public static void AddDoors(Transform car, float s, List<Transform> leaves, List<float> closedZ, List<float> travel)
        {
            Material shell = Shell, glass = Glass;
            float w = DoorWidth * 0.5f;
            foreach (float d in DoorsFromFront)
            {
                float c = Length * 0.5f - d;
                for (int e = -1; e <= 1; e += 2)
                {
                    var leaf = new GameObject(e < 0 ? "Door_A" : "Door_B").transform;
                    leaf.SetParent(car, false);
                    leaf.localPosition = new Vector3(s * (Width * 0.5f - Wall * 0.5f), 0f, c + e * w * 0.5f);
                    Box(leaf, "Panel", 0f, 0.5f, 0f, 0.05f, 1f, w, shell);
                    Box(leaf, "Top", 0f, 1.775f, 0f, 0.05f, 0.25f, w, shell);
                    Box(leaf, "Stile", 0f, 1.325f, w * 0.5f - 0.035f, 0.05f, 0.65f, 0.07f, shell);
                    Box(leaf, "Stile", 0f, 1.325f, -(w * 0.5f - 0.035f), 0.05f, 0.65f, 0.07f, shell);
                    Box(leaf, "Glass", 0f, 1.325f, 0f, 0.025f, 0.65f, w - 0.14f, glass);
                    if (leaves == null) continue;
                    leaves.Add(leaf);
                    closedZ.Add(leaf.localPosition.z);
                    travel.Add(e * (w - 0.04f));
                }
            }
        }

        // ------------------------------------------------------------------ passengers
        /// <summary>Seats some people on the benches and stands the rest in the aisle.</summary>
        public static GameObject AddPassengers(Transform car, System.Random rng, int count)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var root = new GameObject("Passengers");
            root.transform.SetParent(car, false);
            var stretches = Stretches();
            var taken = new List<Vector2>();
            int seated = Mathf.RoundToInt(count * 0.6f);
            for (int k = 0; k < count; k++)
            {
                bool sit = k < seated;
                Vector2 spot = Vector2.zero;
                float s = 1f;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    if (sit)
                    {
                        var st = stretches[rng.Next(stretches.Count)];
                        s = rng.Next(2) == 0 ? -1f : 1f;
                        spot = new Vector2(s * (Width * 0.5f - Wall - 0.26f), R(st.x + 0.7f, st.y - 0.7f));
                    }
                    else spot = new Vector2(R(-0.4f, 0.4f), R(-Length * 0.5f + 1f, Length * 0.5f - 1f));
                    bool clear = true;
                    foreach (var o in taken) if ((o - spot).sqrMagnitude < 0.36f) { clear = false; break; }
                    if (clear) break;
                }
                taken.Add(spot);
                var mode = sit ? StationPerson.Mode.Sit : (rng.Next(2) == 0 ? StationPerson.Mode.Phone : StationPerson.Mode.Stand);
                var p = StationPerson.Create(root.transform, rng, mode, SeatHeight);
                p.transform.localPosition = new Vector3(spot.x, 0f, spot.y);
                p.transform.localRotation = Quaternion.Euler(0f, sit ? -s * 90f : (rng.Next(2) == 0 ? 90f : -90f) + R(-25f, 25f), 0f);
            }
            return root;
        }
    }
}

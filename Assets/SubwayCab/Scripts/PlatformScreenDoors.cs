using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// The platform screen doors of one station, placed in the scene as "Screen_Doors": a row of modules along the platform edge, each a fixed glass wall
    /// with one double sliding door in the middle. Built by StationDressing. Set `open` to slide the doors; only the
    /// doors that line up with a door of the stopped train move, the others stay shut.
    /// </summary>
    public class PlatformScreenDoors : MonoBehaviour
    {
        [Tooltip("Seconds for the doors to slide fully open or shut.")]
        public float slideTime = 1.8f;
        public bool open;

        [SerializeField] List<Transform> _leaves = new List<Transform>();
        [SerializeField] List<float> _closedZ = new List<float>();
        [SerializeField] List<float> _travel = new List<float>();
        [SerializeField] List<Renderer> _lamps = new List<Renderer>();
        [Tooltip("Materials of the lamp above each door.")]
        public Material lampShut, lampOpen;
        float _t;
        bool _lampState;

        void Update()
        {
            if (open != _lampState)
            {
                _lampState = open;
                foreach (var l in _lamps) l.sharedMaterial = open ? lampOpen : lampShut;
            }
            float target = open ? 1f : 0f;
            if (Mathf.Approximately(_t, target)) return;
            _t = Mathf.MoveTowards(_t, target, Time.deltaTime / Mathf.Max(0.05f, slideTime));
            float k = Mathf.SmoothStep(0f, 1f, _t);
            for (int i = 0; i < _leaves.Count; i++)
            {
                var lp = _leaves[i].localPosition;
                lp.z = _closedZ[i] + _travel[i] * k;
                _leaves[i].localPosition = lp;
            }
        }

        /// <summary>Builds the door row for one platform. doorLine = distance from the track centre to the doors.</summary>
        public static PlatformScreenDoors Build(Transform parent, PlatformFrame f, float doorLine, float moduleLength, float doorWidth, float height, int trainCars = 0)
        {
            var root = new GameObject(StationDressing.DoorsName);
            root.transform.SetParent(parent, false);
            var psd = root.AddComponent<PlatformScreenDoors>();

            Material frame = StationDressing.Tinted("Wall_OffWhite", new Color(0.70f, 0.72f, 0.74f), 0.55f);
            Material dark = StationDressing.Tinted("Wall_OffWhite", new Color(0.20f, 0.22f, 0.25f), 0.45f);
            Material glass = StationDressing.Tinted("Glass", new Color(0.55f, 0.78f, 0.85f, 0.13f));
            Material stripe = StationDressing.Tinted("Wall_OffWhite", new Color(0.95f, 0.95f, 0.92f), 0.3f);
            psd.lampShut = Resources.Load<Material>("SubwayCabMaterials/LED_Red");
            psd.lampOpen = StationDressing.Tinted("LED_Red", new Color(0.1f, 0.75f, 0.3f));
            if (psd.lampOpen.HasProperty("_EmissionColor")) psd.lampOpen.SetColor("_EmissionColor", new Color(0.3f, 2.6f, 0.9f));
            if (psd.lampShut == null) psd.lampShut = StationDressing.Tinted("Wall_OffWhite", new Color(0.7f, 0.05f, 0.05f));

            int count = Mathf.Max(1, Mathf.RoundToInt(f.length / Mathf.Max(1f, moduleLength)));
            float L = f.length / count;                         // modules share the platform evenly
            float W = Mathf.Min(doorWidth, L - 1f);             // door opening
            float H = height;
            float s = f.side;                                   // local +X * s points away from the track
            const float baseH = 0.4f;                           // solid band at the foot of the glass
            float fixedLen = L * 0.5f - W * 0.5f - 0.15f;       // glass wall each side of the door
            float fixedMid = (W * 0.5f + 0.1f + L * 0.5f - 0.05f) * 0.5f;
            float leafW = W * 0.5f;

            for (int i = 0; i < count; i++)
            {
                float zc = (i + 0.5f) * L;
                bool served = zc <= f.stop + 1f && (trainCars <= 0 || TrainCar.HasDoorAt(f.stop - zc, trainCars));
                f.Pose(zc, doorLine, out var pos, out var rot);
                var mod = new GameObject("Module_" + i.ToString("00")).transform;
                mod.SetParent(root.transform, false);
                mod.SetPositionAndRotation(pos, rot);

                StationDressing.Part(PrimitiveType.Cube, mod, "Header", new Vector3(0f, H + 0.17f, 0f), new Vector3(0.22f, 0.34f, L), frame);
                StationDressing.Part(PrimitiveType.Cube, mod, "Post", new Vector3(0f, H * 0.5f, -L * 0.5f), new Vector3(0.1f, H, 0.1f), frame);
                if (i == count - 1)
                    StationDressing.Part(PrimitiveType.Cube, mod, "Post_End", new Vector3(0f, H * 0.5f, L * 0.5f), new Vector3(0.1f, H, 0.1f), frame);

                for (int e = -1; e <= 1; e += 2)
                {
                    StationDressing.Part(PrimitiveType.Cube, mod, "Jamb", new Vector3(-s * 0.02f, H * 0.5f, e * (W * 0.5f + 0.05f)), new Vector3(0.07f, H, 0.1f), frame);
                    StationDressing.Part(PrimitiveType.Cube, mod, "Fixed_Base", new Vector3(0f, baseH * 0.5f, e * fixedMid), new Vector3(0.07f, baseH, fixedLen), dark);
                    StationDressing.Part(PrimitiveType.Cube, mod, "Fixed_Glass", new Vector3(0f, baseH + (H - baseH) * 0.5f, e * fixedMid), new Vector3(0.025f, H - baseH, fixedLen), glass);

                    // sliding leaf, on the platform side of the fixed wall so it can slide behind it
                    var leaf = new GameObject(e < 0 ? "Door_A" : "Door_B").transform;
                    leaf.SetParent(mod, false);
                    leaf.localPosition = new Vector3(s * 0.065f, 0f, e * leafW * 0.5f);
                    float top = H - 0.02f;
                    StationDressing.Part(PrimitiveType.Cube, leaf, "Band", new Vector3(0f, baseH * 0.5f, 0f), new Vector3(0.045f, baseH, leafW), dark);
                    StationDressing.Part(PrimitiveType.Cube, leaf, "Glass", new Vector3(0f, baseH + (top - baseH) * 0.5f, 0f), new Vector3(0.02f, top - baseH, leafW - 0.05f), glass);
                    StationDressing.Part(PrimitiveType.Cube, leaf, "Stile", new Vector3(0f, top * 0.5f, -e * (leafW * 0.5f - 0.025f)), new Vector3(0.05f, top, 0.05f), frame);
                    StationDressing.Part(PrimitiveType.Cube, leaf, "Stripe", new Vector3(0f, 1.15f, 0f), new Vector3(0.028f, 0.07f, leafW - 0.12f), stripe);

                    // only the doors that line up with a door of the stopped train ever open
                    if (served)
                    {
                        psd._leaves.Add(leaf);
                        psd._closedZ.Add(leaf.localPosition.z);
                        psd._travel.Add(e * (leafW - 0.06f));
                    }
                }

                var lamp = StationDressing.Part(PrimitiveType.Cube, mod, "Door_Lamp", new Vector3(0f, H + 0.17f, 0f), new Vector3(0.24f, 0.07f, Mathf.Min(0.6f, W * 0.4f)), psd.lampShut);
                if (served) psd._lamps.Add(lamp.GetComponent<Renderer>());
            }
            return psd;
        }
    }
}

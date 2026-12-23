using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubwayCab
{
    /// <summary>
    /// The passenger cars behind the cab ("Train" in the scene, placed by Tools > Subway Cab > Build Train &amp; Stations).
    /// Every frame each car is put on the line behind the cab, riding on its two bogies so it follows curves; the
    /// platform-side doors slide with the cab's door buttons. The HUD camera buttons (and Q) switch between the cab and a view from
    /// inside the first car; drag to look around there as in the cab.
    /// </summary>
    [DefaultExecutionOrder(50)]   // after CabController moved the cab and after the cab camera
    public class TrainConsist : MonoBehaviour
    {
        public SubwayRoute route;
        public List<Transform> cars = new List<Transform>();
        [Tooltip("Distance between the two bogies of a car (metres).")]
        public float bogieSpacing = 13f;
        [Tooltip("Seconds for the car doors to slide open or shut.")]
        public float doorTime = 2.2f;

        [Header("Cabin view (Q)")]
        public bool cabinView;
        [Tooltip("Camera position inside the first car, in the car's axes (Z toward the front).")]
        public Vector3 cabinEye = new Vector3(0f, 1.55f, -8.2f);
        [Tooltip("The cab camera looks down at the desk by about this much; taken out again in the cabin view (degrees).")]
        public float cabinLookUp = 12f;

        [SerializeField] List<Transform> _leaves = new List<Transform>();
        [SerializeField] List<float> _closedZ = new List<float>();
        [SerializeField] List<float> _travel = new List<float>();
        float _t;

        /// <summary>The train in the loaded scene (null if none).</summary>
        public static TrainConsist Instance { get; private set; }
        void OnEnable() { Instance = this; }
        void OnDisable() { if (Instance == this) Instance = null; }

        /// <summary>Used by the builder to register the sliding door leaves of a car.</summary>
        public void AddDoors(Transform car, float side) => TrainCar.AddDoors(car, side, _leaves, _closedZ, _travel);

        public void ToggleCabinView() => cabinView = !cabinView;

        /// <summary>Puts every car on the line behind the cab (in the editor: behind where the cab starts).</summary>
        public void Place()
        {
            if (route == null || route.Length <= 0f) return;
            float front = (Application.isPlaying && route.Cab != null ? route.Distance : route.startDistance) - TrainCar.FrontOffset;
            for (int i = 0; i < cars.Count; i++)
            {
                if (cars[i] == null) continue;
                float centre = front - TrainCar.Length * 0.5f - i * TrainCar.Pitch;
                route.Sample(centre + bogieSpacing * 0.5f, out var a, out _);
                route.Sample(centre - bogieSpacing * 0.5f, out var b, out _);
                Vector3 fwd = a - b;
                if (fwd.sqrMagnitude < 1e-6f) continue;
                cars[i].SetPositionAndRotation((a + b) * 0.5f + Vector3.up * route.cabFloorAboveGround, Quaternion.LookRotation(fwd, Vector3.up));
            }
        }

        void LateUpdate()
        {
            Place();

            bool open = route != null && route.Cab != null && route.Cab.doorOpen;
            float target = open ? 1f : 0f;
            if (!Mathf.Approximately(_t, target))
            {
                _t = Mathf.MoveTowards(_t, target, Time.deltaTime / Mathf.Max(0.05f, doorTime));
                float k = Mathf.SmoothStep(0f, 1f, _t);
                for (int i = 0; i < _leaves.Count; i++)
                {
                    var lp = _leaves[i].localPosition;
                    lp.z = _closedZ[i] + _travel[i] * k;
                    _leaves[i].localPosition = lp;
                }
            }

            if (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame) ToggleCabinView();
            if (cabinView && cars.Count > 0 && cars[0] != null)
            {
                var cam = Camera.main;
                var cab = route != null ? route.Cab : null;
                if (cam != null)
                {
                    // keep the look-around of the cab camera (drag to turn), but standing in the car and looking level
                    Quaternion look = cab != null ? Quaternion.Inverse(Quaternion.LookRotation(cab.Forward, cab.Up)) * cam.transform.rotation : Quaternion.identity;
                    cam.transform.SetPositionAndRotation(cars[0].TransformPoint(cabinEye), cars[0].rotation * look * Quaternion.Euler(-cabinLookUp, 0f, 0f));
                }
            }
        }
    }
}

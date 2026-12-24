using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// A train that runs the other way on the second track of the open-air section: it comes out of the far portal,
    /// passes the player's train and goes into the near one. Built into the scene by Tools > Subway Cab > Build City.
    /// </summary>
    [DefaultExecutionOrder(55)]
    public class OncomingTrain : MonoBehaviour
    {
        public SubwayRoute route;
        public OpenAirZone zone;
        [Tooltip("Sideways offset of its track from the player's track (negative = left of travel).")]
        public float lateral = -5f;
        public List<Transform> cars = new List<Transform>();
        public float bogieSpacing = 13f;

        [Header("Running")]
        public float speedKmh = 60f;
        [Tooltip("How far inside each portal the train appears and disappears (the length of the dark bore).")]
        public float bore = 30f;
        [Tooltip("Seconds between one train leaving and the next one coming, picked at random in this range.")]
        public Vector2 gapSeconds = new Vector2(12f, 30f);
        [Tooltip("The first train comes when the player's cab is this far before the open-air section.")]
        public float triggerAhead = 80f;

        float _front;        // route distance of the nose (it decreases as the train runs)
        float _wait;
        bool _running;

        /// <summary>True while a train is out on the line.</summary>
        public bool Running => _running;
        /// <summary>Route distance of its nose while running.</summary>
        public float Front => _front;

        float TrainLength => Mathf.Max(1, cars.Count) * TrainCar.Pitch;

        void Start() { Show(false); }

        void Show(bool on)
        {
            foreach (var c in cars) if (c != null && c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
        }

        /// <summary>Puts the cars along the second track with the nose at route distance `front`, facing down the line.</summary>
        public void Place(float front, bool clip)
        {
            if (route == null || route.Length <= 0f) return;
            float lo = zone != null ? zone.start - bore : float.MinValue, hi = zone != null ? zone.end + bore : float.MaxValue;
            for (int i = 0; i < cars.Count; i++)
            {
                if (cars[i] == null) continue;
                float nose = front + i * TrainCar.Pitch, centre = nose + TrainCar.Length * 0.5f;
                if (clip)
                {
                    // a car exists only between the two bore ends: beyond them there is no second track
                    bool on = nose < hi && nose + TrainCar.Length > lo;
                    if (cars[i].gameObject.activeSelf != on) cars[i].gameObject.SetActive(on);
                    if (!on) continue;
                }
                Vector3 a = OnTrack(centre - bogieSpacing * 0.5f), b = OnTrack(centre + bogieSpacing * 0.5f);
                Vector3 fwd = a - b;
                if (fwd.sqrMagnitude < 1e-6f) continue;
                cars[i].SetPositionAndRotation((a + b) * 0.5f + Vector3.up * route.cabFloorAboveGround, Quaternion.LookRotation(fwd, Vector3.up));
            }
        }

        Vector3 OnTrack(float d)
        {
            route.Sample(d, out var p, out var dir);
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            return p + right * lateral;
        }

        void LateUpdate()
        {
            if (route == null || zone == null || cars.Count == 0) return;

            if (!_running)
            {
                _wait -= Time.deltaTime;
                float cab = route.Distance;
                // only send one when the player will actually meet it out in the open
                if (_wait > 0f || cab < zone.start - triggerAhead || cab > zone.end - 150f) return;
                _front = zone.end + bore;
                _running = true;
            }

            _front -= speedKmh / 3.6f * Time.deltaTime;
            if (_front + TrainLength < zone.start - bore)
            {
                _running = false;
                _wait = Random.Range(gapSeconds.x, gapSeconds.y);
                Show(false);
                return;
            }
            Place(_front, true);
        }
    }
}

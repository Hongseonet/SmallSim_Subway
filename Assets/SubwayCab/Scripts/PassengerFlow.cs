using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Passengers getting off and on (on Subway_Line). When the train's doors open at a platform, a few people in each
    /// car walk out through the nearest door and away along the platform, then some of those waiting walk in. Works
    /// the same whether the doors were opened by hand or by AutoDrive, which waits for Busy to clear before leaving.
    /// </summary>
    [RequireComponent(typeof(SubwayRoute))]
    public class PassengerFlow : MonoBehaviour
    {
        [Tooltip("Up to this many people leave each car at a stop.")]
        public int alightPerCar = 2;
        [Tooltip("Up to this many people board each car at a stop.")]
        public int boardPerCar = 2;
        public float walkSpeed = 1.3f;
        [Tooltip("Nobody gets on or off if the train stopped further than this from the mark (its doors miss the screen doors).")]
        public float maxStopError = 1.5f;
        [Tooltip("Seconds after the doors start to open before the first person steps out.")]
        public float firstStep = 1.8f;

        /// <summary>True while anyone is still on the way in or out.</summary>
        public bool Busy => _moving.Count > 0;

        SubwayRoute _route;
        StationDressing _dressing;
        bool _wasOpen;
        readonly List<StationPerson> _moving = new List<StationPerson>();

        void Awake()
        {
            _route = GetComponent<SubwayRoute>();
            _dressing = GetComponent<StationDressing>();
        }

        void Update()
        {
            var cab = _route.Cab;
            if (cab == null) return;
            bool open = cab.doorOpen;
            if (open && !_wasOpen) Begin(cab);
            else if (!open && _wasOpen)
            {
                // doors closing: whoever is still walking is put where they were going
                foreach (var p in _moving) if (p != null) p.FinishTravel();
                _moving.Clear();
            }
            _wasOpen = open;
            for (int i = _moving.Count - 1; i >= 0; i--)
                if (_moving[i] == null || !_moving[i].Travelling) _moving.RemoveAt(i);
        }

        void Begin(CabController cab)
        {
            int station = _route.CurrentStation();
            var train = TrainConsist.Instance;
            if (station < 0 || train == null || _dressing == null) return;
            float total = _route.Length;
            float err = Mathf.Repeat(_route.stationStops[station] - _route.Distance + total * 0.5f, total) - total * 0.5f;
            if (Mathf.Abs(err) > maxStopError) { cab.Toast("정차 위치가 어긋나 승객이 타고 내리지 못해요"); return; }

            Transform stationTf = _dressing.StationTransform(station);
            Transform platform = stationTf != null ? stationTf.Find(StationDressing.PeopleName) : null;
            if (platform == null) return;

            var waiting = new List<StationPerson>();
            foreach (var p in platform.GetComponentsInChildren<StationPerson>(false))
                if (!p.Travelling && (p.mode == StationPerson.Mode.Stand || p.mode == StationPerson.Mode.Phone)) waiting.Add(p);

            float half = TrainCar.Width * 0.5f;
            for (int ci = 0; ci < train.cars.Count; ci++)
            {
                Transform car = train.cars[ci];
                if (car == null) continue;
                Transform seats = car.Find("Passengers");
                if (seats == null) seats = car;
                Vector3 At(float x, float z) => car.TransformPoint(new Vector3(x, 0f, z));
                float DoorZ(float z)
                {
                    float best = 0f, gap = float.MaxValue;
                    foreach (float fromFront in TrainCar.DoorsFromFront)
                    {
                        float dz = TrainCar.Length * 0.5f - fromFront;
                        if (Mathf.Abs(dz - z) < gap) { gap = Mathf.Abs(dz - z); best = dz; }
                    }
                    return best;
                }

                // ---- off: standing passengers first, then seated ones
                var riders = new List<StationPerson>();
                foreach (var p in seats.GetComponentsInChildren<StationPerson>(false)) if (!p.Travelling) riders.Add(p);
                riders.Sort((a, b) => (a.mode == StationPerson.Mode.Sit ? 1 : 0).CompareTo(b.mode == StationPerson.Mode.Sit ? 1 : 0));
                int off = Mathf.Min(riders.Count, Random.Range(1, alightPerCar + 1));
                // they walk away toward the middle of the train, which is always alongside the platform
                float away = ci == 0 ? -1f : ci == train.cars.Count - 1 ? 1f : (Random.value < 0.5f ? -1f : 1f);
                for (int k = 0; k < off; k++)
                {
                    var p = riders[Random.Range(0, Mathf.Min(riders.Count, off + 1))];
                    riders.Remove(p);
                    Vector3 local = car.InverseTransformPoint(p.transform.position);
                    float dz = DoorZ(local.z);
                    var path = new List<Vector3>
                    {
                        At(Random.Range(-0.15f, 0.15f), local.z),                       // into the aisle
                        At(Random.Range(-0.1f, 0.2f), dz + Random.Range(-0.25f, 0.25f)), // to the door
                        At(half + 0.9f, dz + Random.Range(-0.2f, 0.2f)),                 // out onto the platform
                        At(half + Random.Range(1.2f, 2f), dz + away * Random.Range(5f, 13f)),
                    };
                    p.transform.SetParent(platform, true);
                    p.Travel(path, walkSpeed * Random.Range(0.9f, 1.15f), firstStep + k * 1.1f + Random.Range(0f, 0.5f), StationPerson.Mode.Stand, platform);
                    _moving.Add(p);
                }

                // ---- on: the people waiting closest to this car's doors
                var near = new List<StationPerson>();
                foreach (var p in waiting)
                {
                    Vector3 local = car.InverseTransformPoint(p.transform.position);
                    if (local.x > half && local.x < half + 4f && Mathf.Abs(local.z) < TrainCar.Length * 0.5f + 1f) near.Add(p);
                }
                near.Sort((a, b) =>
                {
                    float za = car.InverseTransformPoint(a.transform.position).z, zb = car.InverseTransformPoint(b.transform.position).z;
                    return Mathf.Abs(za - DoorZ(za)).CompareTo(Mathf.Abs(zb - DoorZ(zb)));
                });
                int on = Mathf.Min(near.Count, boardPerCar);
                for (int k = 0; k < on; k++)
                {
                    var p = near[k];
                    waiting.Remove(p);
                    float dz = DoorZ(car.InverseTransformPoint(p.transform.position).z);
                    var path = new List<Vector3>
                    {
                        At(half + 0.9f, dz + Random.Range(-0.2f, 0.2f)),
                        At(Random.Range(-0.1f, 0.2f), dz + Random.Range(-0.25f, 0.25f)),
                        At(Random.Range(-0.35f, 0.35f), dz + Random.Range(-1.7f, 1.7f)),
                    };
                    // after those getting off are clear of the door
                    p.Travel(path, walkSpeed * Random.Range(0.9f, 1.15f), firstStep + off * 1.1f + 2.2f + k * 1.2f, StationPerson.Mode.Stand, seats);
                    _moving.Add(p);
                }
            }
        }
    }
}

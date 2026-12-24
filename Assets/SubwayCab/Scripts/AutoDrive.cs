using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Automatic train operation (on Subway_Line, switched on and off by the HUD's auto button): works the master
    /// controller to run to the next station, stops at its stopping point, opens the doors, waits for the passengers,
    /// closes the doors and sets off again.
    /// </summary>
    [RequireComponent(typeof(SubwayRoute))]
    public class AutoDrive : MonoBehaviour
    {
        public static AutoDrive Instance { get; private set; }

        public bool engaged;
        [Tooltip("Top speed between stations, km/h.")]
        public float cruiseKmh = 65f;
        [Tooltip("Service braking used for the approach to a station, m/s2.")]
        public float brakingMs2 = 0.5f;
        [Tooltip("The doors stay open at least this long, seconds (longer while passengers are still moving).")]
        public float dwellSeconds = 9f;
        [Tooltip("Seconds between the doors starting to close and the train moving off.")]
        public float closeToDepart = 4f;
        [Tooltip("Off: keeps running the line, station after station. On: stops at the next station, lets the passengers off and on, then switches itself off.")]
        public bool oneStationAtATime;

        SubwayRoute _route;
        PassengerFlow _flow;
        int _served = -1;            // the station already dealt with (do not stop there again)
        float _openFor, _departAt, _notchAt;

        void Awake()
        {
            Instance = this;
            _route = GetComponent<SubwayRoute>();
            _flow = GetComponent<PassengerFlow>();
        }

        public void Toggle()
        {
            engaged = !engaged;
            var cab = _route != null ? _route.Cab : null;
            if (cab == null) return;
            cab.Toast(engaged ? "자동 운전 켜짐" : "자동 운전 꺼짐");
            if (!engaged && cab.mascon != null && cab.mascon.index > 4) cab.mascon.SetIndex(4, true);   // do not leave the power on
        }

        /// <summary>Distance ahead to station i's stopping point (a little negative just after passing it).</summary>
        float Ahead(int i)
        {
            float total = _route.Length;
            return Mathf.Repeat(_route.stationStops[i] - _route.Distance + 3f, total) - 3f;
        }

        void Update()
        {
            var cab = _route != null ? _route.Cab : null;
            if (!engaged || cab == null || cab.mascon == null || _route.stationStops == null || _route.stationStops.Length == 0) return;
            if (cab.reverser != null && cab.reverser.index != 0) cab.reverser.SetIndex(0, true);

            // standing with the doors open: hold the brake until everyone is in and the dwell time is over
            if (cab.doorOpen)
            {
                Notch(cab, -1);
                _openFor += Time.deltaTime;
                if (_openFor >= dwellSeconds && (_flow == null || !_flow.Busy))
                {
                    cab.doorOpen = false;
                    cab.Toast("출입문 닫힘");
                    _served = _route.CurrentStation();
                    _departAt = Time.time + closeToDepart;
                    if (oneStationAtATime) { engaged = false; cab.Toast("자동 운전 꺼짐  ·  다시 누르면 다음 역으로"); }
                }
                return;
            }
            _openFor = 0f;
            if (Time.time < _departAt) { Notch(cab, -1); return; }

            // the next station to stop at
            int target = -1; float d = float.MaxValue;
            for (int i = 0; i < _route.stationStops.Length; i++)
            {
                if (i == _served) continue;
                float a = Ahead(i);
                if (a < d) { d = a; target = i; }
            }
            if (_served >= 0 && Ahead(_served) > 40f) _served = -1;       // well clear of it (it is ahead again, a lap away)
            if (target < 0) return;

            float v = cab.speedKmh;
            if (v < 0.05f && d < 1.5f && _route.CanOpenDoors())
            {
                Notch(cab, -1);
                cab.doorOpen = true;
                cab.Toast(_route.stationNames[target] + "역 도착  ·  출입문 열림");
                return;
            }
            Notch(cab, Decide(v, d));
        }

        /// <summary>The notch (-3 = B3 ... 4 = P4) for speed v km/h with d metres to go. Tuned against CabController's physics.</summary>
        int Decide(float v, float d)
        {
            if (d <= 0.4f + v / 3.6f * 0.55f && v < 9f) return -3;                       // final stop
            float limit = Mathf.Min(cruiseKmh, 3.6f * Mathf.Sqrt(2f * brakingMs2 * Mathf.Max(0f, d - 1f)));
            if (d > 0.8f) limit = Mathf.Max(limit, 4f);                                   // creep up to the mark, never stall short
            float err = v - limit;
            if (err > 6f) return -3;
            if (err > 2.5f) return -2;
            if (err > 0.4f) return -1;
            if (err > -1.2f) return 0;
            if (err > -4f) return 1;
            if (err > -9f) return 2;
            return 4;
        }

        void Notch(CabController cab, int n)
        {
            int index = Mathf.Clamp(4 + n, 1, 8);
            if (cab.mascon.index == index) return;
            if (n != -3 && Time.time - _notchAt < 0.3f) return;      // do not flutter between notches
            _notchAt = Time.time;
            cab.mascon.SetIndex(index, true);
        }
    }
}

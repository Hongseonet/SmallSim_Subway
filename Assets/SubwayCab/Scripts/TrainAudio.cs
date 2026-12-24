using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// The train's sounds (on Subway_Line; clips are assigned by Tools > Subway Cab > Setup Operation and can be
    /// swapped in the Inspector): running noise that follows the speed, the announcement before a station, the door
    /// chime, the door-closing buzzer, the announcement after leaving, and the other train going by.
    /// </summary>
    [RequireComponent(typeof(SubwayRoute))]
    public class TrainAudio : MonoBehaviour
    {
        [Header("Running noise (a part of the clip, looped with a crossfade)")]
        public AudioClip running;
        [Tooltip("The part of the running clip that is looped, seconds.")]
        public float loopStart = 24f, loopEnd = 50f;
        public float crossfade = 2f;
        [Range(0f, 1f)] public float runningVolume = 0.8f;
        [Tooltip("Speed at which the running noise is at full volume, km/h.")]
        public float fullVolumeKmh = 55f;

        [Header("Station sounds")]
        [Tooltip("Played when the train is this far from the next stopping point.")]
        public float announceDistance = 260f;
        public AudioClip arrivalAnnouncement;
        public AudioClip doorChime;
        public AudioClip doorCloseBuzzer;
        public AudioClip departureAnnouncement;
        [Range(0f, 1f)] public float voiceVolume = 1f;
        [Range(0f, 1f)] public float effectVolume = 0.8f;

        [Header("Other train")]
        public AudioClip passingTrain;
        [Tooltip("The passing sound starts when the other train's nose is this far ahead, metres.")]
        public float passingDistance = 140f;

        SubwayRoute _route;
        OncomingTrain _oncoming;
        AudioSource _runA, _runB, _voice, _fx;
        bool _aLeads = true, _wasOpen, _passed, _departPending;
        float _mix = 1f, _gain;
        int _announced = -1;

        AudioSource Source(bool loopless = true)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.loop = !loopless;
            return s;
        }

        void Awake()
        {
            _route = GetComponent<SubwayRoute>();
            _runA = Source(); _runB = Source(); _voice = Source(); _fx = Source();
            _runA.clip = _runB.clip = running;
        }

        void Start() { _oncoming = FindAnyObjectByType<OncomingTrain>(FindObjectsInactive.Include); }

        void Say(AudioClip clip) { if (clip == null) return; _voice.Stop(); _voice.clip = clip; _voice.volume = voiceVolume; _voice.Play(); }
        void Effect(AudioClip clip) { if (clip != null) _fx.PlayOneShot(clip, effectVolume); }

        void Update()
        {
            var cab = _route.Cab;
            if (cab == null) return;
            Running(cab.speedKmh);

            // doors: chime as they open, buzzer as they close; the next-station announcement follows once under way
            if (cab.doorOpen != _wasOpen)
            {
                _wasOpen = cab.doorOpen;
                Effect(cab.doorOpen ? doorChime : doorCloseBuzzer);
                if (!cab.doorOpen) _departPending = true;
            }
            if (_departPending && !cab.doorOpen && cab.speedKmh > 18f && !_fx.isPlaying)
            {
                _departPending = false;
                Say(departureAnnouncement);
            }

            // coming up to a station
            float total = _route.Length;
            if (_route.stationStops != null && total > 0f)
            {
                int next = -1; float d = float.MaxValue;
                for (int i = 0; i < _route.stationStops.Length; i++)
                {
                    float a = Mathf.Repeat(_route.stationStops[i] - _route.Distance, total);
                    if (a < d) { d = a; next = i; }
                }
                if (next >= 0 && next != _announced && d < announceDistance && d > 40f && cab.speedKmh > 10f && !_voice.isPlaying)
                {
                    _announced = next;
                    _departPending = false;
                    Say(arrivalAnnouncement);
                }
            }

            // the other train
            if (_oncoming != null && passingTrain != null)
            {
                if (!_oncoming.Running) _passed = false;
                else if (!_passed && Mathf.Repeat(_oncoming.Front - _route.Distance, total) < passingDistance)
                {
                    _passed = true;
                    Effect(passingTrain);
                }
            }
        }

        /// <summary>Keeps a stretch of the running clip going on two sources that hand over to each other.</summary>
        void Running(float kmh)
        {
            if (running == null) return;
            float end = Mathf.Min(loopEnd, running.length - 0.2f), start = Mathf.Clamp(loopStart, 0f, Mathf.Max(0f, end - 1f));
            float fade = Mathf.Clamp(crossfade, 0.05f, (end - start) * 0.4f);
            AudioSource lead = _aLeads ? _runA : _runB, other = _aLeads ? _runB : _runA;

            float want = runningVolume * Mathf.Clamp01(kmh / Mathf.Max(1f, fullVolumeKmh));
            _gain = Mathf.MoveTowards(_gain, want, Time.deltaTime * 0.6f);
            if (_gain <= 0.001f && want <= 0f)
            {
                if (lead.isPlaying) lead.Pause();
                if (other.isPlaying) other.Stop();
                return;
            }
            if (!lead.isPlaying) { if (lead.time < start || lead.time >= end) lead.time = start; lead.Play(); }

            // near the end of the stretch the other source starts it again and takes over
            if (lead.time >= end - fade && _mix >= 1f)
            {
                other.time = start;
                other.Play();
                _aLeads = !_aLeads;
                _mix = 0f;
                (lead, other) = (other, lead);
            }
            if (_mix < 1f)
            {
                _mix = Mathf.Min(1f, _mix + Time.deltaTime / fade);
                if (_mix >= 1f) other.Stop();
            }
            float pitch = Mathf.Lerp(0.92f, 1.06f, Mathf.Clamp01(kmh / 80f));
            lead.pitch = other.pitch = pitch;
            lead.volume = _gain * Mathf.Sqrt(_mix);
            other.volume = _gain * Mathf.Sqrt(1f - _mix);
        }
    }
}

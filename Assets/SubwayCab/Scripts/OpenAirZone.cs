using System.Collections.Generic;
using UnityEngine;

namespace SubwayCab
{
    /// <summary>
    /// Sits on the "City" object: the stretch of the line that runs in the open (placed by Tools > Subway Cab > Build City).
    /// The scene itself is lit for tunnels (dark fog, dark sky, no sun); as the cab comes out of the portal this fades
    /// in daylight - sky colour, long fog, ambient light, the sun - and fades it out again on the way back in. It also
    /// keeps the snow beside the train. `hidden` are the tunnel pieces switched off to open the line up.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class OpenAirZone : MonoBehaviour
    {
        public SubwayRoute route;
        [Tooltip("Where the open stretch starts and ends, metres along the line (the two portals).")]
        public float start, end;
        [Tooltip("Daylight fades in/out over this distance each side of a portal (metres).")]
        public float blend = 60f;

        [Header("Daylight")]
        public Color skyColor = new Color(0.74f, 0.78f, 0.82f);
        public float fogStart = 70f, fogEnd = 700f;
        public Color ambient = new Color(0.60f, 0.62f, 0.66f);
        public Light sun;
        public float sunIntensity = 1.3f;

        [Header("Snow")]
        public Transform snowRoot;
        public ParticleSystem[] snow;
        [Tooltip("Flakes per second from each emitter in full daylight (0 = no snow).")]
        public float snowRate = 350f;
        public float snowFallSpeed = 1.6f;

        [Header("Tunnel pieces switched off for the open stretch")]
        public List<GameObject> hidden = new List<GameObject>();

        /// <summary>0 in the tunnels, 1 out in the open.</summary>
        public float Daylight { get; private set; }

        Color _fog0, _ambient0, _bg0;
        float _fogStart0, _fogEnd0, _sun0;
        bool _sunOn0;
        Camera _cam;

        void Start()
        {
            _fog0 = RenderSettings.fogColor; _fogStart0 = RenderSettings.fogStartDistance; _fogEnd0 = RenderSettings.fogEndDistance;
            _ambient0 = RenderSettings.ambientLight;
            _cam = Camera.main;
            if (_cam != null) _bg0 = _cam.backgroundColor;
            if (sun != null) { _sun0 = sun.intensity; _sunOn0 = sun.enabled; }
        }

        void LateUpdate()
        {
            if (route == null || route.Length <= 0f) return;
            float total = route.Length;
            float len = Mathf.Repeat(end - start, total);
            float rel = Mathf.Repeat(route.Distance - start, total);
            // half way at the portal itself, full `blend` metres inside, none `blend` metres before it
            float t = rel <= len
                ? 0.5f + 0.5f * Mathf.Clamp01(Mathf.Min(rel, len - rel) / Mathf.Max(1f, blend))
                : 0.5f - 0.5f * Mathf.Clamp01(Mathf.Min(rel - len, total - rel) / Mathf.Max(1f, blend));
            t = Mathf.SmoothStep(0f, 1f, t);
            Daylight = t;

            RenderSettings.fogColor = Color.Lerp(_fog0, skyColor, t);
            RenderSettings.fogStartDistance = Mathf.Lerp(_fogStart0, fogStart, t);
            RenderSettings.fogEndDistance = Mathf.Lerp(_fogEnd0, fogEnd, t);
            RenderSettings.ambientLight = Color.Lerp(_ambient0, ambient, t);
            if (_cam == null) _cam = Camera.main;
            if (_cam != null) _cam.backgroundColor = Color.Lerp(_bg0, skyColor, t);
            if (sun != null)
            {
                sun.enabled = _sunOn0 || t > 0.01f;
                sun.intensity = Mathf.Lerp(_sunOn0 ? _sun0 : 0f, sunIntensity, t);
            }

            // snow rides along beside the train (never through it): it drifts back at the train's speed
            var cab = route.Cab;
            if (snowRoot != null && cab != null && snow != null)
            {
                snowRoot.SetPositionAndRotation(cab.transform.position, Quaternion.LookRotation(cab.Forward, Vector3.up));
                float v = cab.speedKmh / 3.6f;
                foreach (var ps in snow)
                {
                    if (ps == null) continue;
                    var em = ps.emission;
                    em.rateOverTime = snowRate * t * t;
                    var vel = ps.velocityOverLifetime;
                    vel.x = 0f; vel.y = -snowFallSpeed; vel.z = -v;
                }
            }
        }

        void OnDisable()
        {
            if (_cam == null) return;   // never started
            RenderSettings.fogColor = _fog0; RenderSettings.fogStartDistance = _fogStart0; RenderSettings.fogEndDistance = _fogEnd0;
            RenderSettings.ambientLight = _ambient0;
            _cam.backgroundColor = _bg0;
            if (sun != null) { sun.enabled = _sunOn0; sun.intensity = _sun0; }
        }
    }
}

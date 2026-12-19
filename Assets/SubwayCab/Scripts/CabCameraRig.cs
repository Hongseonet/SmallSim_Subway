using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using ITouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SubwayCab
{
    /// <summary>
    /// Orbit camera for the cab. Touch: one-finger drag rotates, two-finger pinch zooms, tap presses a control,
    /// dragging a lever moves the lever instead of the camera. Mouse: left-drag rotates, wheel zooms, click taps.
    /// Keyboard: Up/Down arrows move the master controller.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CabCameraRig : MonoBehaviour
    {
        public CabController cab;

        [Header("Limits")]
        public float minYaw = -43f, maxYaw = 43f;
        public float minPitch = -15f, maxPitch = 65f;
        public float minDistance = 0.3f, maxDistance = 2.1f;
        public float rotateDegreesPerScreen = 220f;

        [Header("Current")]
        public float yaw, pitch = 16f, distance = 1.2f;

        Camera _cam;
        float _cYaw, _cPitch, _cDist;
        // default view = where the camera is placed in the scene (captured at start, relative to the cab)
        float _homeYaw, _homePitch, _homeDist, _homeFov;
        Vector3 _pivotLocal;
        bool _hasPivot;
        bool _down, _moved;
        Vector2 _downPos, _lastMouse;
        float _downTime;
        CabControl _dragging;
        bool _started;

        void OnEnable() { EnhancedTouchSupport.Enable(); }
        void OnDisable() { EnhancedTouchSupport.Disable(); }

        void Start()
        {
            _cam = GetComponent<Camera>();
            _cam.nearClipPlane = 0.02f;
            CaptureSceneView();
            SetView(false, true);
            _started = true;
        }

        bool Portrait => Screen.height > Screen.width;

        static float Signed(float a) { a = Mathf.Repeat(a + 180f, 360f) - 180f; return a; }

        /// <summary>Turns the camera's placement in the scene into the default orbit (pivot, yaw, pitch, distance).</summary>
        void CaptureSceneView()
        {
            if (cab == null) return;
            Vector3 camPos = transform.position, fwd = transform.forward;
            // orbit around the point the camera looks at, level with the console
            float d = Vector3.Dot(cab.Target - camPos, fwd);
            if (d < 0.3f) d = 1.0f;
            Vector3 pivot = camPos + fwd * d;
            _pivotLocal = cab.transform.InverseTransformPoint(pivot);
            _hasPivot = true;

            Quaternion rel = Quaternion.Inverse(Quaternion.LookRotation(cab.Forward, cab.Up)) * transform.rotation;
            Vector3 e = rel.eulerAngles;
            _homePitch = Signed(e.x);
            _homeYaw = Signed(e.y);
            _homeDist = d;
            _homeFov = _cam.fieldOfView;
            maxDistance = Mathf.Max(maxDistance, d * 1.5f);
            minPitch = Mathf.Min(minPitch, _homePitch - 10f);
            maxPitch = Mathf.Max(maxPitch, _homePitch + 10f);
        }

        Vector3 Pivot => _hasPivot ? cab.transform.TransformPoint(_pivotLocal) : cab.Target;

        public void SetView(bool overview, bool snap = false)
        {
            if (overview) { yaw = _homeYaw - 32f; pitch = Mathf.Max(_homePitch, 28f); distance = Mathf.Max(_homeDist, 1.9f); }
            else { yaw = _homeYaw; pitch = _homePitch; distance = _homeDist; }
            if (snap) { _cYaw = yaw; _cPitch = pitch; _cDist = distance; }
        }

        void Update()
        {
            if (cab == null) return;

            var touches = ETouch.activeTouches;
            if (touches.Count >= 2)
            {
                CancelPointer();
                var a = touches[0];
                var b = touches[1];
                float now = Vector2.Distance(a.screenPosition, b.screenPosition);
                float prev = Vector2.Distance(a.screenPosition - a.delta, b.screenPosition - b.delta);
                if (prev > 1f && now > 1f) distance = Mathf.Clamp(distance * prev / now, minDistance, maxDistance);
            }
            else if (touches.Count == 1)
            {
                var t = touches[0];
                switch (t.phase)
                {
                    case ITouchPhase.Began: PointerDown(t.screenPosition); break;
                    case ITouchPhase.Moved:
                    case ITouchPhase.Stationary: PointerMove(t.screenPosition, t.delta); break;
                    case ITouchPhase.Ended: PointerUp(t.screenPosition, false); break;
                    case ITouchPhase.Canceled: PointerUp(t.screenPosition, true); break;
                }
            }
            else if (Mouse.current != null)
            {
                var m = Mouse.current;
                Vector2 p = m.position.ReadValue();
                if (m.leftButton.wasPressedThisFrame) { PointerDown(p); _lastMouse = p; }
                else if (m.leftButton.isPressed) { PointerMove(p, p - _lastMouse); _lastMouse = p; }
                if (m.leftButton.wasReleasedThisFrame) PointerUp(p, false);
                float s = m.scroll.ReadValue().y;
                if (Mathf.Abs(s) > 0.01f) distance = Mathf.Clamp(distance * (s > 0f ? 0.9f : 1.1f), minDistance, maxDistance);
            }

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame) cab.StepMascon(-1);
                if (kb.downArrowKey.wasPressedThisFrame) cab.StepMascon(1);
            }
        }

        void LateUpdate()
        {
            if (cab == null || !_started) return;
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 12f);
            _cYaw = Mathf.Lerp(_cYaw, yaw, k);
            _cPitch = Mathf.Lerp(_cPitch, pitch, k);
            _cDist = Mathf.Lerp(_cDist, distance, k);

            Quaternion rot = Quaternion.LookRotation(cab.Forward, cab.Up) * Quaternion.Euler(_cPitch, _cYaw, 0f);
            transform.SetPositionAndRotation(Pivot - rot * Vector3.forward * _cDist, rot);
            _cam.fieldOfView = Portrait ? Mathf.Max(_homeFov, 70f) : _homeFov;   // the scene camera's field of view
        }

        void PointerDown(Vector2 p)
        {
            if (cab.IsOverHud(p)) { _down = false; return; }
            _down = true; _moved = false; _downPos = p; _downTime = Time.unscaledTime;
            _dragging = null;
            var c = cab.Pick(_cam, p);
            if (c != null && c.Draggable) { _dragging = c; c.BeginDrag(); }
        }

        void PointerMove(Vector2 p, Vector2 delta)
        {
            if (!_down) return;
            if ((p - _downPos).sqrMagnitude > 100f) _moved = true;
            if (_dragging != null)
            {
                _dragging.Drag(_downPos.y - p.y); // screen y grows upward, so pulling down is positive
                return;
            }
            if (!_moved) return;
            float k = rotateDegreesPerScreen / Mathf.Max(1f, Screen.height);
            yaw = Mathf.Clamp(yaw + delta.x * k, _homeYaw + minYaw, _homeYaw + maxYaw);
            pitch = Mathf.Clamp(pitch - delta.y * k, minPitch, maxPitch);
        }

        void PointerUp(Vector2 p, bool cancelled)
        {
            if (!_down) return;
            if (_dragging != null)
            {
                if (!_moved && !cancelled) _dragging.Tap();
                _dragging.EndDrag();
                _dragging = null;
            }
            else if (!_moved && !cancelled && Time.unscaledTime - _downTime < 0.5f)
            {
                var c = cab.Pick(_cam, p);
                if (c != null) c.Tap();
            }
            _down = false;
        }

        void CancelPointer()
        {
            if (_dragging != null) { _dragging.EndDrag(); _dragging = null; }
            _down = false;
        }
    }
}

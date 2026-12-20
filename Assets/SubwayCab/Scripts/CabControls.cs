using UnityEngine;

namespace SubwayCab
{
    /// <summary>Base class for every touchable part of the cab (buttons, switches, levers).</summary>
    public abstract class CabControl : MonoBehaviour
    {
        public string label;
        [HideInInspector] public CabController cab;

        public virtual bool Draggable => false;
        public virtual void Tap() { }
        public virtual void BeginDrag() { }
        /// <param name="pixelsTowardDriver">Finger travel in pixels, positive = pulled down the screen (toward the driver).</param>
        public virtual void Drag(float pixelsTowardDriver) { }
        public virtual void EndDrag() { }
    }

    /// <summary>Round push button: the cap sinks while pressed and the lamp toggles.</summary>
    public class PushButton : CabControl
    {
        public Transform cap;
        public bool latching = true;
        public bool lit;

        Material _mat;
        Color _emitOn, _emitOff;
        Vector3 _capRest;
        float _pressTimer;

        public void Init(Transform capTransform)
        {
            cap = capTransform;
            _capRest = cap.localPosition;
            var r = cap.GetComponent<Renderer>();
            if (r != null)
            {
                _mat = r.material; // per-button instance
                Color baseC = _mat.HasProperty("_BaseColor") ? _mat.GetColor("_BaseColor") : _mat.color;
                _emitOn = baseC * 2.2f;
                _emitOff = baseC * 0.04f;
                _mat.EnableKeyword("_EMISSION");
            }
            SetLit(false);
        }

        public void SetLit(bool on)
        {
            lit = on;
            if (_mat != null && _mat.HasProperty("_EmissionColor")) _mat.SetColor("_EmissionColor", on ? _emitOn : _emitOff);
        }

        public override void Tap()
        {
            _pressTimer = 0.14f;
            if (latching) SetLit(!lit);
            else { SetLit(true); CancelInvoke(nameof(LampOff)); Invoke(nameof(LampOff), 0.4f); }
            if (cab != null) { cab.Click(); cab.OnButton(this); }
        }

        void LampOff() => SetLit(false);

        void Update()
        {
            if (cap == null) return;
            float depth = _pressTimer > 0f ? 0.005f : 0f;
            if (_pressTimer > 0f) _pressTimer -= Time.deltaTime;
            // push along the panel normal (local +Z of the button group), measured in world metres
            Vector3 offset = transform.InverseTransformVector(-transform.forward * depth);
            cap.localPosition = Vector3.Lerp(cap.localPosition, _capRest + offset, Time.deltaTime * 40f);
        }
    }

    /// <summary>Square key (keypad, ATC keys): momentary press with a short glow.</summary>
    public class KeyButton : CabControl
    {
        Material _mat;
        Color _emitOn, _emitOff;
        Vector3 _rest;
        float _pressTimer;

        void Awake()
        {
            _rest = transform.localPosition;
            var r = GetComponent<Renderer>();
            if (r != null)
            {
                _mat = r.material;
                Color baseC = _mat.HasProperty("_BaseColor") ? _mat.GetColor("_BaseColor") : _mat.color;
                _emitOn = baseC * 1.6f;
                _emitOff = baseC * 0.03f;
                _mat.EnableKeyword("_EMISSION");
                if (_mat.HasProperty("_EmissionColor")) _mat.SetColor("_EmissionColor", _emitOff);
            }
        }

        public override void Tap()
        {
            _pressTimer = 0.15f;
            if (_mat != null && _mat.HasProperty("_EmissionColor")) _mat.SetColor("_EmissionColor", _emitOn);
            if (cab != null) cab.Beep(2200f, 0.02f);
        }

        void Update()
        {
            float depth = 0f;
            if (_pressTimer > 0f)
            {
                depth = 0.004f;
                _pressTimer -= Time.deltaTime;
                if (_pressTimer <= 0f && _mat != null && _mat.HasProperty("_EmissionColor")) _mat.SetColor("_EmissionColor", _emitOff);
            }
            Transform p = transform.parent;
            Vector3 offset = p != null ? p.InverseTransformVector(-p.forward * depth) : Vector3.zero;
            transform.localPosition = Vector3.Lerp(transform.localPosition, _rest + offset, Time.deltaTime * 40f);
        }
    }

    /// <summary>Rotary switch or key switch: each tap turns the knob to the next detent.</summary>
    public class RotarySwitch : CabControl
    {
        public Transform pivot;
        public float[] angles = { -50f, 0f, 50f };   // left, centre, right as seen by the driver
        public int index = 1;

        public override void Tap()
        {
            index = (index + 1) % angles.Length;
            if (cab != null) { cab.Beep(900f, 0.04f); cab.Toast($"{label} {index + 1}단"); }
        }

        void Update()
        {
            if (pivot == null) return;
            Quaternion target = Quaternion.AngleAxis(angles[index], Vector3.forward);
            pivot.localRotation = Quaternion.Slerp(pivot.localRotation, target, Time.deltaTime * 18f);
        }
    }

    /// <summary>Lever that tilts forward/back through fixed notches (master controller, reverser).</summary>
    public class NotchLever : CabControl
    {
        public int count = 9;
        public int neutral = 4;
        public int index = 4;
        public float stepDegrees = 8f;
        public bool tapCycles;
        public System.Action<int> onChanged;

        Quaternion _rest = Quaternion.identity;
        float _sign = 1f;
        int _dragStart;

        public override bool Draggable => true;

        /// <summary>Works out which tilt direction moves the grip toward the driver, so higher index = pulled back.</summary>
        public void Init(Vector3 driverWorld, float gripHeight)
        {
            _rest = Quaternion.identity;
            Quaternion saved = transform.localRotation;
            Vector3 tip = new Vector3(0f, 0f, gripHeight);
            transform.localRotation = _rest * Quaternion.AngleAxis(10f, Vector3.right);
            float dPlus = Vector3.Distance(transform.TransformPoint(tip), driverWorld);
            transform.localRotation = _rest * Quaternion.AngleAxis(-10f, Vector3.right);
            float dMinus = Vector3.Distance(transform.TransformPoint(tip), driverWorld);
            transform.localRotation = saved;
            _sign = dPlus < dMinus ? 1f : -1f;
        }

        public void SetIndex(int i, bool silent = false)
        {
            i = Mathf.Clamp(i, 0, count - 1);
            if (i == index && !silent) return;
            index = i;
            if (!silent && cab != null) cab.Beep(i == neutral ? 520f : 1200f, 0.03f);
            onChanged?.Invoke(index);
        }

        public override void Tap() { if (tapCycles) SetIndex((index + 1) % count); }
        public override void BeginDrag() { _dragStart = index; }

        public override void Drag(float pixelsTowardDriver)
        {
            float stepPx = Mathf.Max(22f, Screen.height / 22f);
            SetIndex(_dragStart + Mathf.RoundToInt(pixelsTowardDriver / stepPx));
        }

        void Update()
        {
            float angle = _sign * (index - neutral) * stepDegrees;
            Quaternion target = _rest * Quaternion.AngleAxis(angle, Vector3.right);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, target, Time.deltaTime * 18f);
        }
    }

    /// <summary>Spins a gauge needle around the gauge centre. value 0..1 maps to -135°..+135°.</summary>
    public class GaugeNeedle : MonoBehaviour
    {
        public float value;
        Transform _pivot;
        float _a0, _mirror = 1f, _shown;

        public void Init(Transform needle, float initialValue)
        {
            _pivot = new GameObject(name + "_Pivot").transform;
            _pivot.SetParent(transform, false);
            needle.SetParent(_pivot, true);
            _a0 = (-135f + 270f * initialValue) * Mathf.Deg2Rad;
            // the importer may mirror X; detect it from where the needle actually sits
            Vector3 d0 = needle.localPosition;
            if (Mathf.Abs(Mathf.Sin(_a0)) > 0.1f && Mathf.Sign(d0.x) != Mathf.Sign(Mathf.Sin(_a0))) _mirror = -1f;
            value = _shown = initialValue;
        }

        void Update()
        {
            if (_pivot == null) return;
            _shown = Mathf.Lerp(_shown, value, Time.deltaTime * 6f);
            float a = (-135f + 270f * _shown) * Mathf.Deg2Rad;
            Vector2 from = new Vector2(_mirror * Mathf.Sin(_a0), Mathf.Cos(_a0));
            Vector2 to = new Vector2(_mirror * Mathf.Sin(a), Mathf.Cos(a));
            float deg = Mathf.Atan2(from.x * to.y - from.y * to.x, Vector2.Dot(from, to)) * Mathf.Rad2Deg;
            _pivot.localRotation = Quaternion.AngleAxis(deg, Vector3.forward);
        }
    }
}

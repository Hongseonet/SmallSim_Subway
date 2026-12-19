using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SubwayCab
{
    /// <summary>
    /// Driver HUD built as a uGUI Canvas (Screen Space - Overlay): status panel (speed, master controller,
    /// reverser, doors), next-station line, toast messages and the bottom button bar. Created by CabController.
    /// Layout is in a 420-unit reference space scaled to the shorter screen side, and kept inside the safe area.
    /// </summary>
    public class CabHud : MonoBehaviour
    {
        public CabController cab;

        static readonly Color PanelColor = new Color(0.08f, 0.085f, 0.095f, 0.78f);
        static readonly Color ButtonColor = new Color(0.17f, 0.18f, 0.2f, 0.95f);
        static readonly Color Muted = new Color(0.65f, 0.68f, 0.72f);
        static readonly Color Accent = new Color(1f, 0.42f, 0.1f);

        Font _font;
        RectTransform _safe, _stat, _info, _bar, _toast;
        Text _speed, _notch, _rev, _door, _infoText, _toastText;
        float _toastUntil;
        Rect _lastSafe;

        // ------------------------------------------------------------------ build
        public static CabHud Create(CabController cab)
        {
            var go = new GameObject("Cab_HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(420f, 420f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;   // scale by the shorter side

            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var hud = go.AddComponent<CabHud>();
            hud.cab = cab;
            hud.Build();
            return hud;
        }

        void Build()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _safe = NewRect("SafeArea", (RectTransform)transform);
            _safe.anchorMin = Vector2.zero; _safe.anchorMax = Vector2.one;
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            ApplySafeArea();

            // status panel: top-left
            _stat = Panel("Status", _safe, new Vector2(0, 1), new Vector2(8, -8), new Vector2(270, 52));
            string[] heads = { "속도", "주간제어기", "역전기", "출입문" };
            var values = new Text[4];
            for (int i = 0; i < 4; i++)
            {
                var head = Label(heads[i], _stat, 11, Muted, FontStyle.Normal, TextAnchor.UpperLeft);
                Place(head.rectTransform, new Vector2(0, 1), new Vector2(12 + i * 64, -4), new Vector2(64, 16));
                values[i] = Label("-", _stat, 19, i == 1 ? Accent : Color.white, FontStyle.Bold, TextAnchor.UpperLeft);
                Place(values[i].rectTransform, new Vector2(0, 1), new Vector2(12 + i * 64, -19), new Vector2(64, 28));
            }
            _speed = values[0]; _notch = values[1]; _rev = values[2]; _door = values[3];

            // next-station line under it
            _info = Panel("StationInfo", _safe, new Vector2(0, 1), new Vector2(8, -64), new Vector2(270, 28));
            _infoText = Label("", _info, 13, Color.white, FontStyle.Normal, TextAnchor.MiddleLeft);
            Place(_infoText.rectTransform, new Vector2(0, 1), new Vector2(12, -2), new Vector2(256, 24));

            // toast: top-right
            _toast = Panel("Toast", _safe, new Vector2(1, 1), new Vector2(-8, -8), new Vector2(160, 36));
            _toastText = Label("", _toast, 14, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            _toastText.rectTransform.anchorMin = Vector2.zero; _toastText.rectTransform.anchorMax = Vector2.one;
            _toastText.rectTransform.offsetMin = new Vector2(10, 0); _toastText.rectTransform.offsetMax = new Vector2(-10, 0);
            _toast.gameObject.SetActive(false);

            // bottom bar: centred
            const float bw = 64f, gap = 6f;
            float barW = bw * 4f + gap * 5f + 8f;
            _bar = Panel("ButtonBar", _safe, new Vector2(0.5f, 0), new Vector2(0, 8), new Vector2(barW, 54));
            float x = gap;
            AddButton("밀기", x, () => cab.StepMascon(-1)); x += bw + gap;
            AddButton("당기기", x, () => cab.StepMascon(1)); x += bw + gap + 8f;
            AddButton("운전석", x, () => Rig()?.SetView(false)); x += bw + gap;
            AddButton("전체", x, () => Rig()?.SetView(true));
        }

        CabCameraRig Rig() => Camera.main != null ? Camera.main.GetComponent<CabCameraRig>() : null;

        // ------------------------------------------------------------------ update
        void Update()
        {
            if (cab == null) return;
            if (Screen.safeArea != _lastSafe) ApplySafeArea();

            _speed.text = cab.speedKmh.ToString("0");
            _notch.text = cab.mascon != null ? CabController.NotchNames[cab.mascon.index] : "-";
            _rev.text = cab.reverser != null ? CabController.ReverserNames[cab.reverser.index] : "-";
            _door.text = cab.doorOpen ? "열림" : "닫힘";

            string info = cab.StationInfo();
            _info.gameObject.SetActive(!string.IsNullOrEmpty(info));
            _infoText.text = info;

            if (_toast.gameObject.activeSelf && Time.unscaledTime > _toastUntil) _toast.gameObject.SetActive(false);
        }

        public void ShowToast(string s)
        {
            _toastText.text = s;
            float w = _toastText.preferredWidth + 26f;
            _toast.sizeDelta = new Vector2(Mathf.Max(80f, w), 36f);
            _toast.gameObject.SetActive(true);
            _toastUntil = Time.unscaledTime + 1.3f;
        }

        /// <summary>True when a screen point is over a HUD panel, so the camera rig ignores that touch.</summary>
        public bool Contains(Vector2 screenPos)
        {
            foreach (var r in new[] { _stat, _info, _bar })
                if (r != null && r.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r, screenPos, null))
                    return true;
            return false;
        }

        void ApplySafeArea()
        {
            _lastSafe = Screen.safeArea;
            if (Screen.width <= 0 || Screen.height <= 0) return;
            _safe.anchorMin = new Vector2(_lastSafe.xMin / Screen.width, _lastSafe.yMin / Screen.height);
            _safe.anchorMax = new Vector2(_lastSafe.xMax / Screen.width, _lastSafe.yMax / Screen.height);
        }

        // ------------------------------------------------------------------ helpers
        static RectTransform NewRect(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static void Place(RectTransform rt, Vector2 corner, Vector2 offset, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
        }

        RectTransform Panel(string name, RectTransform parent, Vector2 corner, Vector2 offset, Vector2 size)
        {
            var rt = NewRect(name, parent);
            Place(rt, corner, offset, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = PanelColor;
            img.raycastTarget = true;
            return rt;
        }

        Text Label(string text, RectTransform parent, int size, Color color, FontStyle style, TextAnchor align)
        {
            var rt = NewRect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        void AddButton(string label, float x, UnityEngine.Events.UnityAction onClick)
        {
            var rt = NewRect("Button_" + label, _bar);
            Place(rt, new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(64, 44));
            rt.pivot = new Vector2(0, 0.5f);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = ButtonColor;
            var b = rt.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = new Color(1.45f, 1.45f, 1.45f, 1f);
            cb.colorMultiplier = 1.4f;
            b.colors = cb;
            b.onClick.AddListener(onClick);
            var t = Label(label, rt, 14, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
        }
    }
}

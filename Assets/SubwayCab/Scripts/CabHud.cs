using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SubwayCab
{
    /// <summary>
    /// Driver HUD on the "Cab_HUD" Canvas placed in the scene. Edit the layout, colours and fonts freely in the
    /// editor; this component only fills in the texts, shows toasts and wires the buttons
    /// (accelerate, slow down, cab camera, passenger cabin camera, automatic driving).
    /// CabController finds it in the scene and calls Bind() at start.
    /// </summary>
    public class CabHud : MonoBehaviour
    {
        [Header("Panels")]
        public RectTransform safeArea;
        public RectTransform statusPanel;
        public RectTransform infoPanel;
        public RectTransform toastPanel;
        public RectTransform buttonBar;

        [Header("Texts (TextMeshPro)")]
        public TMP_Text speedText;
        public TMP_Text notchText;
        public TMP_Text reverserText;
        public TMP_Text doorText;
        public TMP_Text infoText;
        public TMP_Text toastText;

        [Header("Buttons")]
        public Button pushButton;
        public Button pullButton;
        public Button driverViewButton;
        public Button overviewButton;
        [Tooltip("Switches automatic driving (AutoDrive on Subway_Line) on and off.")]
        public Button autoButton;
        public Color autoOnColor = new Color(0.2f, 0.75f, 0.4f, 1f);

        [Header("Options")]
        [Tooltip("Keep SafeArea inside the device's safe area (notches, rounded corners).")]
        public bool fitSafeArea = true;
        public float toastSeconds = 1.3f;

        CabController _cab;
        TMP_Text _autoLabel;
        Graphic _autoGraphic;
        Color _autoOffColor;
        bool _autoShown;
        float _toastUntil;
        Rect _lastSafe;

        public void Bind(CabController cab) { _cab = cab; }

        void Awake()
        {
            if (pushButton) pushButton.onClick.AddListener(() => { if (_cab) _cab.StepMascon(-1); });
            if (pullButton) pullButton.onClick.AddListener(() => { if (_cab) _cab.StepMascon(1); });
            if (driverViewButton) driverViewButton.onClick.AddListener(() =>
            {
                if (TrainConsist.Instance) TrainConsist.Instance.cabinView = false;
                var r = Rig(); if (r) r.SetView(false);
            });
            // second camera button: the view from inside the first passenger car (the wide cab view if the scene has no train)
            if (overviewButton)
            {
                overviewButton.onClick.AddListener(() =>
                {
                    var r = Rig();
                    if (TrainConsist.Instance) { TrainConsist.Instance.cabinView = true; if (r) r.SetView(false); }
                    else if (r) r.SetView(true);
                });
                var label = overviewButton.GetComponentInChildren<TMP_Text>(true);
                if (label) label.text = "카메라\n객실";
            }
            if (autoButton)
            {
                autoButton.onClick.AddListener(() => { if (AutoDrive.Instance) AutoDrive.Instance.Toggle(); });
                _autoLabel = autoButton.GetComponentInChildren<TMP_Text>(true);
                _autoGraphic = autoButton.targetGraphic;
                if (_autoGraphic) _autoOffColor = _autoGraphic.color;
                if (_autoLabel) _autoLabel.text = "자동\n운전";
            }
            if (toastPanel) toastPanel.gameObject.SetActive(false);
        }

        void Start()
        {
            // the scene's EventSystem uses the Input System UI module; give it the default UI actions if none are set
            var es = EventSystem.current;
            var module = es != null ? es.GetComponent<InputSystemUIInputModule>() : null;
            if (module != null && module.actionsAsset == null) module.AssignDefaultActions();
            if (fitSafeArea) ApplySafeArea();
        }

        static CabCameraRig Rig() => Camera.main != null ? Camera.main.GetComponent<CabCameraRig>() : null;

        void Update()
        {
            if (fitSafeArea && Screen.safeArea != _lastSafe) ApplySafeArea();
            if (_cab == null) return;

            bool auto = AutoDrive.Instance != null && AutoDrive.Instance.engaged;
            if (autoButton && auto != _autoShown)
            {
                _autoShown = auto;
                if (_autoLabel) _autoLabel.text = auto ? "자동\nON" : "자동\n운전";
                if (_autoGraphic) _autoGraphic.color = auto ? autoOnColor : _autoOffColor;
            }

            if (speedText) speedText.text = _cab.speedKmh.ToString("0");
            if (notchText) notchText.text = _cab.mascon != null ? CabController.NotchNames[_cab.mascon.index] : "-";
            if (reverserText) reverserText.text = _cab.reverser != null ? CabController.ReverserNames[_cab.reverser.index] : "-";
            if (doorText) doorText.text = _cab.doorOpen ? "열림" : "닫힘";

            string info = _cab.StationInfo();
            if (infoPanel) infoPanel.gameObject.SetActive(!string.IsNullOrEmpty(info));
            if (infoText) infoText.text = info;

            if (toastPanel && toastPanel.gameObject.activeSelf && Time.unscaledTime > _toastUntil)
                toastPanel.gameObject.SetActive(false);
        }

        public void ShowToast(string s)
        {
            if (toastPanel == null || toastText == null) return;
            toastText.text = s;
            var size = toastPanel.sizeDelta;
            toastPanel.sizeDelta = new Vector2(Mathf.Max(80f, toastText.preferredWidth + 26f), size.y);
            toastPanel.gameObject.SetActive(true);
            _toastUntil = Time.unscaledTime + toastSeconds;
        }

        /// <summary>True when a screen point is over a HUD panel, so the camera rig ignores that touch.</summary>
        public bool Contains(Vector2 screenPos)
        {
            return Over(statusPanel, screenPos) || Over(infoPanel, screenPos) || Over(buttonBar, screenPos);
        }

        static bool Over(RectTransform r, Vector2 p) =>
            r != null && r.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r, p, null);

        void ApplySafeArea()
        {
            _lastSafe = Screen.safeArea;
            if (safeArea == null || Screen.width <= 0 || Screen.height <= 0) return;
            safeArea.anchorMin = new Vector2(_lastSafe.xMin / Screen.width, _lastSafe.yMin / Screen.height);
            safeArea.anchorMax = new Vector2(_lastSafe.xMax / Screen.width, _lastSafe.yMax / Screen.height);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        }
    }
}

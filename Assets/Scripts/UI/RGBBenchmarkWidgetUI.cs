using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Building;

namespace UI
{
    /// <summary>
    /// Compact UI widget for Interactive RGB Control and Thermal Benchmark Stress Testing.
    /// Provides 5 RGB buttons ([Rainbow], [Static Red], [Static Cyan], [Static White], [Stealth Off])
    /// and a [RUN BENCHMARK (10s)] trigger with live CPU/GPU thermal telemetry.
    /// </summary>
    public class RGBBenchmarkWidgetUI : MonoBehaviour
    {
        private static RGBBenchmarkWidgetUI _instance;
        public static RGBBenchmarkWidgetUI Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<RGBBenchmarkWidgetUI>();
                    if (_instance == null)
                    {
                        var canvas = GameObject.Find("PartSelectionCanvas");
                        var parent = canvas != null ? canvas.transform : null;
                        var go = new GameObject("RGBBenchmarkWidget");
                        if (parent != null) go.transform.SetParent(parent, false);
                        _instance = go.AddComponent<RGBBenchmarkWidgetUI>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("UI Containers")]
        [SerializeField] private RectTransform widgetRoot;
        [SerializeField] private TextMeshProUGUI telemetryText;

        [Header("RGB Buttons")]
        [SerializeField] private Button btnRainbow;
        [SerializeField] private Button btnStaticRed;
        [SerializeField] private Button btnStaticCyan;
        [SerializeField] private Button btnStaticWhite;
        [SerializeField] private Button btnStealthOff;

        [Header("Benchmark Button")]
        [SerializeField] private Button btnRunBenchmark;
        [SerializeField] private TextMeshProUGUI benchmarkBtnText;

        [Header("Fan Profile Buttons")]
        [SerializeField] private Button btnFanQuiet;
        [SerializeField] private Button btnFanStd;
        [SerializeField] private Button btnFanFull;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void Start()
        {
            BuildWidgetHierarchy();
            WireButtons();
        }

        private void Update()
        {
            UpdateTelemetry();
        }

        public void BuildWidgetHierarchy()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                var foundCanvas = GameObject.Find("PartSelectionCanvas");
                if (foundCanvas != null)
                {
                    transform.SetParent(foundCanvas.transform, false);
                }
            }

            var existing = transform.Find("RGBWidgetPanel");
            if (existing != null)
            {
                widgetRoot = existing.GetComponent<RectTransform>();
                var row = existing.Find("ButtonRow");
                if (row != null)
                {
                    btnRainbow = row.Find("BtnRainbow")?.GetComponent<Button>();
                    btnStaticRed = row.Find("BtnStaticRed")?.GetComponent<Button>();
                    btnStaticCyan = row.Find("BtnStaticCyan")?.GetComponent<Button>();
                    btnStaticWhite = row.Find("BtnStaticWhite")?.GetComponent<Button>();
                    btnStealthOff = row.Find("BtnStealthOff")?.GetComponent<Button>();
                    btnRunBenchmark = row.Find("BtnBenchmark")?.GetComponent<Button>();
                    if (btnRunBenchmark != null) benchmarkBtnText = btnRunBenchmark.GetComponentInChildren<TextMeshProUGUI>();

                    btnFanQuiet = EnsureWidgetButton(row, "BtnFanQuiet", "QUIET", new Color(0.12f, 0.40f, 0.65f, 1f), 160f);
                    btnFanStd = EnsureWidgetButton(row, "BtnFanStd", "STD", new Color(0.12f, 0.55f, 0.38f, 1f), 160f);
                    btnFanFull = EnsureWidgetButton(row, "BtnFanFull", "FULL", new Color(0.85f, 0.40f, 0.12f, 1f), 160f);
                }
                var telem = existing.Find("TelemetryText");
                if (telem != null) telemetryText = telem.GetComponent<TextMeshProUGUI>();
                ApplyVerticalRightSideLayout(existing.gameObject, telem, row);
                return;
            }

            // Panel Root (Right-side vertical dock)
            var panelGo = new GameObject("RGBWidgetPanel");
            panelGo.transform.SetParent(transform, false);
            widgetRoot = panelGo.AddComponent<RectTransform>();

            var bgImage = panelGo.AddComponent<Image>();
            bgImage.color = new Color(0.04f, 0.08f, 0.14f, 0.92f);

            var outline = panelGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.12f, 0.28f, 0.45f, 0.8f);
            outline.effectDistance = new Vector2(1f, -1f);

            // Telemetry & Header (Top)
            var telemGo = new GameObject("TelemetryText");
            telemGo.transform.SetParent(panelGo.transform, false);
            telemGo.AddComponent<RectTransform>();

            telemetryText = telemGo.AddComponent<TextMeshProUGUI>();
            telemetryText.fontSize = 11f;
            telemetryText.color = new Color(0.35f, 0.85f, 1.0f, 0.95f);
            telemetryText.text = "RGB: RAINBOW\nCPU: 35.0°C | GPU: 32.0°C";

            // Vertical Button Column Container
            var buttonRowGo = new GameObject("ButtonRow");
            buttonRowGo.transform.SetParent(panelGo.transform, false);
            buttonRowGo.AddComponent<RectTransform>();

            // Create 5 RGB Mode Buttons
            btnRainbow = CreateButton(buttonRowGo.transform, "BtnRainbow", "RAINBOW", new Color(0.18f, 0.40f, 0.70f, 1f), 160f);
            btnStaticRed = CreateButton(buttonRowGo.transform, "BtnStaticRed", "RED", new Color(0.65f, 0.12f, 0.12f, 1f), 160f);
            btnStaticCyan = CreateButton(buttonRowGo.transform, "BtnStaticCyan", "CYAN", new Color(0.08f, 0.52f, 0.58f, 1f), 160f);
            btnStaticWhite = CreateButton(buttonRowGo.transform, "BtnStaticWhite", "WHITE", new Color(0.40f, 0.45f, 0.50f, 1f), 160f);
            btnStealthOff = CreateButton(buttonRowGo.transform, "BtnStealthOff", "STEALTH", new Color(0.20f, 0.22f, 0.25f, 1f), 160f);

            // Create Benchmark Trigger Button
            btnRunBenchmark = CreateButton(buttonRowGo.transform, "BtnBenchmark", "BENCHMARK (10s)", new Color(0.85f, 0.45f, 0.10f, 1f), 160f);
            benchmarkBtnText = btnRunBenchmark.GetComponentInChildren<TextMeshProUGUI>();

            // Fan Profile Buttons
            btnFanQuiet = CreateButton(buttonRowGo.transform, "BtnFanQuiet", "QUIET", new Color(0.12f, 0.40f, 0.65f, 1f), 160f);
            btnFanStd = CreateButton(buttonRowGo.transform, "BtnFanStd", "STD", new Color(0.12f, 0.55f, 0.38f, 1f), 160f);
            btnFanFull = CreateButton(buttonRowGo.transform, "BtnFanFull", "FULL", new Color(0.85f, 0.40f, 0.12f, 1f), 160f);

            ApplyVerticalRightSideLayout(panelGo, telemGo.transform, buttonRowGo.transform);
        }

        public void ApplyVerticalRightSideLayout(GameObject panelGo, Transform telemTr, Transform buttonRowTr)
        {
            if (panelGo == null) return;

            // Ensure parent RGBBenchmarkWidget fills the Canvas so right-edge anchoring is exact
            var selfRt = GetComponent<RectTransform>();
            if (selfRt != null)
            {
                selfRt.anchorMin = Vector2.zero;
                selfRt.anchorMax = Vector2.one;
                selfRt.offsetMin = Vector2.zero;
                selfRt.offsetMax = Vector2.zero;
            }

            var rt = panelGo.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = new Vector2(1f, 0.5f);
                rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchoredPosition = new Vector2(-16f, -12f);
                rt.sizeDelta = new Vector2(184f, 410f);
            }

            var oldH = panelGo.GetComponent<HorizontalLayoutGroup>();
            if (oldH != null) DestroyImmediate(oldH);

            var panelV = panelGo.GetComponent<VerticalLayoutGroup>();
            if (panelV == null) panelV = panelGo.AddComponent<VerticalLayoutGroup>();
            panelV.padding = new RectOffset(10, 10, 10, 10);
            panelV.spacing = 8f;
            panelV.childAlignment = TextAnchor.UpperCenter;
            panelV.childControlWidth = true;
            panelV.childControlHeight = true;
            panelV.childForceExpandWidth = true;
            panelV.childForceExpandHeight = false;

            var csf = panelGo.GetComponent<ContentSizeFitter>();
            if (csf == null) csf = panelGo.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (telemTr != null)
            {
                telemTr.SetAsFirstSibling();
                var tmp = telemTr.GetComponent<TextMeshProUGUI>();
                if (tmp != null)
                {
                    tmp.fontSize = 10.5f;
                    tmp.textWrappingMode = TextWrappingModes.Normal;
                    tmp.alignment = TextAlignmentOptions.Center;
                }
                var tle = telemTr.GetComponent<LayoutElement>();
                if (tle == null) tle = telemTr.gameObject.AddComponent<LayoutElement>();
                tle.minHeight = 42f;
                tle.preferredHeight = 48f;
            }

            if (buttonRowTr != null)
            {
                var rowH = buttonRowTr.GetComponent<HorizontalLayoutGroup>();
                if (rowH != null) DestroyImmediate(rowH);

                var rowV = buttonRowTr.GetComponent<VerticalLayoutGroup>();
                if (rowV == null) rowV = buttonRowTr.gameObject.AddComponent<VerticalLayoutGroup>();
                rowV.spacing = 6f;
                rowV.childAlignment = TextAnchor.UpperCenter;
                rowV.childControlWidth = true;
                rowV.childControlHeight = true;
                rowV.childForceExpandWidth = true;
                rowV.childForceExpandHeight = false;

                // Hide horizontal spacers & size every button cleanly in the vertical column
                foreach (Transform child in buttonRowTr)
                {
                    if (child.name.Contains("Spacer"))
                    {
                        child.gameObject.SetActive(false);
                        continue;
                    }
                    var le = child.GetComponent<LayoutElement>();
                    if (le == null) le = child.gameObject.AddComponent<LayoutElement>();
                    le.preferredWidth = 160f;
                    le.preferredHeight = 30f;
                    le.minHeight = 30f;
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }

        private Button EnsureWidgetButton(Transform parent, string name, string label, Color bgColor, float width)
        {
            var tr = parent.Find(name);
            if (tr != null)
            {
                var b = tr.GetComponent<Button>();
                if (b == null) b = tr.gameObject.AddComponent<Button>();
                return b;
            }
            return CreateButton(parent, name, label, bgColor, width);
        }

        private Button CreateButton(Transform parent, string name, string label, Color bgColor, float width)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent, false);

            var rt = btnGo.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 28f);

            var le = btnGo.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = 28f;

            var img = btnGo.AddComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            var btn = btnGo.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = Color.Lerp(bgColor, Color.white, 0.25f);
            colors.pressedColor = Color.Lerp(bgColor, Color.black, 0.2f);
            btn.colors = colors;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(btnGo.transform, false);
            var textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.sizeDelta = Vector2.zero;

            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 10f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;

            return btn;
        }

        public void WireButtons()
        {
            if (btnRainbow != null)
            {
                btnRainbow.onClick.RemoveAllListeners();
                btnRainbow.onClick.AddListener(() => RGBLightingController.Instance?.SetMode(RGBMode.RainbowWave));
            }

            if (btnStaticRed != null)
            {
                btnStaticRed.onClick.RemoveAllListeners();
                btnStaticRed.onClick.AddListener(() => RGBLightingController.Instance?.SetStaticColor(Color.red, "Red"));
            }

            if (btnStaticCyan != null)
            {
                btnStaticCyan.onClick.RemoveAllListeners();
                btnStaticCyan.onClick.AddListener(() => RGBLightingController.Instance?.SetStaticColor(new Color(0.0f, 0.9f, 1.0f, 1.0f), "Cyan"));
            }

            if (btnStaticWhite != null)
            {
                btnStaticWhite.onClick.RemoveAllListeners();
                btnStaticWhite.onClick.AddListener(() => RGBLightingController.Instance?.SetStaticColor(Color.white, "White"));
            }

            if (btnStealthOff != null)
            {
                btnStealthOff.onClick.RemoveAllListeners();
                btnStealthOff.onClick.AddListener(() => RGBLightingController.Instance?.SetMode(RGBMode.StealthOff));
            }

            if (btnRunBenchmark != null)
            {
                btnRunBenchmark.onClick.RemoveAllListeners();
                btnRunBenchmark.onClick.AddListener(() =>
                {
                    if (ThermalBenchmarkEngine.Instance != null)
                    {
                        ThermalBenchmarkEngine.Instance.RunStressTest(10f);
                    }
                });
            }

            if (btnFanQuiet != null)
            {
                btnFanQuiet.onClick.RemoveAllListeners();
                btnFanQuiet.onClick.AddListener(() => BIOSFirmwareUI.Instance?.SetFanProfile(FanProfileMode.Quiet));
            }

            if (btnFanStd != null)
            {
                btnFanStd.onClick.RemoveAllListeners();
                btnFanStd.onClick.AddListener(() => BIOSFirmwareUI.Instance?.SetFanProfile(FanProfileMode.Standard));
            }

            if (btnFanFull != null)
            {
                btnFanFull.onClick.RemoveAllListeners();
                btnFanFull.onClick.AddListener(() => BIOSFirmwareUI.Instance?.SetFanProfile(FanProfileMode.FullSpeed));
            }
        }

        private void UpdateTelemetry()
        {
            if (telemetryText == null) return;

            string rgbModeStr = "OFF";
            if (RGBLightingController.Instance != null)
            {
                rgbModeStr = RGBLightingController.Instance.CurrentMode switch
                {
                    RGBMode.RainbowWave => "RAINBOW WAVE",
                    RGBMode.Breathing => "BREATHING",
                    RGBMode.StaticColor => "STATIC",
                    RGBMode.StealthOff => "STEALTH OFF",
                    _ => "RGB"
                };
            }

            float cpuT = 25f;
            float gpuT = 25f;
            float cpuLoad = 0f;
            bool isTesting = false;

            if (ThermalBenchmarkEngine.Instance != null)
            {
                cpuT = ThermalBenchmarkEngine.Instance.cpuTemp;
                gpuT = ThermalBenchmarkEngine.Instance.gpuTemp;
                cpuLoad = ThermalBenchmarkEngine.Instance.currentCpuLoad;
                isTesting = ThermalBenchmarkEngine.Instance.isStressTesting;
            }

            FanProfileMode fanMode = BIOSFirmwareUI.Instance != null ? BIOSFirmwareUI.Instance.CurrentFanProfile : FanProfileMode.Standard;
            string fanStr = fanMode switch
            {
                FanProfileMode.Quiet => "<color=#55CCFF>QUIET (850 RPM)</color>",
                FanProfileMode.Standard => "<color=#4AFFB2>STD (1400 RPM)</color>",
                FanProfileMode.FullSpeed => "<color=#FFAA33>FULL (2200 RPM)</color>",
                _ => "STD"
            };

            string tempColorHex = cpuT > 85f ? "#FF3B30" : (cpuT > 70f ? "#FF9500" : "#30D158");
            string status = isTesting ? $"[STRESS TEST: {ThermalBenchmarkEngine.Instance.stressTestTimer:F1}s]" : "NORMAL";

            telemetryText.text = $"RGB: <color=#00E5FF>{rgbModeStr}</color>\nFAN: {fanStr}\nCPU: <color={tempColorHex}>{cpuT:F1}°C</color> | GPU: {gpuT:F1}°C\n{status}";

            if (benchmarkBtnText != null)
            {
                benchmarkBtnText.text = isTesting
                    ? $"TESTING... ({ThermalBenchmarkEngine.Instance.stressTestTimer:F0}s)"
                    : "BENCHMARK (10s)";
            }

            // Update fan button active styles
            if (btnFanQuiet != null)
            {
                btnFanQuiet.GetComponent<Image>().color = fanMode == FanProfileMode.Quiet ? new Color(0.18f, 0.65f, 0.95f, 1f) : new Color(0.08f, 0.16f, 0.25f, 0.85f);
            }
            if (btnFanStd != null)
            {
                btnFanStd.GetComponent<Image>().color = fanMode == FanProfileMode.Standard ? new Color(0.18f, 0.75f, 0.45f, 1f) : new Color(0.08f, 0.16f, 0.25f, 0.85f);
            }
            if (btnFanFull != null)
            {
                btnFanFull.GetComponent<Image>().color = fanMode == FanProfileMode.FullSpeed ? new Color(0.95f, 0.45f, 0.12f, 1f) : new Color(0.08f, 0.16f, 0.25f, 0.85f);
            }
        }
    }
}

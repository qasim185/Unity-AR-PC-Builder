using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Core;

namespace UI
{
    public class BuildSummaryUI : MonoBehaviour
    {
        private static BuildSummaryUI _instance;
        public static BuildSummaryUI Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<BuildSummaryUI>();
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Spec Badges")]
        [SerializeField] private TextMeshProUGUI socketText;
        [SerializeField] private TextMeshProUGUI ramText;

        [Header("Power Budget Elements")]
        [SerializeField] private Slider powerBudgetSlider;
        [SerializeField] private Image sliderFillImage;
        [SerializeField] private TextMeshProUGUI powerBudgetText;

        [Header("Action Buttons")]
        [SerializeField] private Button powerOnButton;
        [SerializeField] private Button powerOffButton;

        [Header("Status Colors")]
        [SerializeField] private Color normalPowerColor = new Color(0.13f, 0.77f, 0.36f, 1f); // #22C55E Green
        [SerializeField] private Color warningPowerColor = new Color(0.96f, 0.62f, 0.04f, 1f); // #F59E0B Yellow
        [SerializeField] private Color dangerPowerColor = new Color(0.94f, 0.27f, 0.27f, 1f);  // #EF4444 Red

        public TextMeshProUGUI SocketText => socketText;
        public TextMeshProUGUI RamText => ramText;
        public Slider PowerBudgetSlider => powerBudgetSlider;
        public Image SliderFillImage => sliderFillImage;
        public TextMeshProUGUI PowerBudgetText => powerBudgetText;
        public Button PowerOnButton => powerOnButton;
        public Button PowerOffButton => powerOffButton;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void OnEnable()
        {
            BuildSummaryManager.OnBuildSummaryChanged += UpdateUI;
            BuildSummaryManager.OnPowerStateChanged += UpdatePowerButtonState;

            if (powerOnButton != null)
            {
                powerOnButton.onClick.RemoveAllListeners();
                powerOnButton.onClick.AddListener(OnPowerButtonClicked);
            }
            if (powerOffButton != null)
            {
                powerOffButton.onClick.RemoveAllListeners();
                powerOffButton.onClick.AddListener(OnPowerOffClicked);
            }
        }

        private void OnDisable()
        {
            BuildSummaryManager.OnBuildSummaryChanged -= UpdateUI;
            BuildSummaryManager.OnPowerStateChanged -= UpdatePowerButtonState;
        }

        private void Start()
        {
            if (powerOnButton != null)
            {
                powerOnButton.onClick.RemoveAllListeners();
                powerOnButton.onClick.AddListener(OnPowerButtonClicked);
            }
            if (powerOffButton != null)
            {
                powerOffButton.onClick.RemoveAllListeners();
                powerOffButton.onClick.AddListener(OnPowerOffClicked);
            }

            if (BuildSummaryManager.Instance != null)
            {
                UpdateUI(BuildSummaryManager.Instance.CurrentSummary);
                UpdatePowerButtonState(BuildSummaryManager.Instance.IsPoweredOn);
            }
        }

        public void SetReferences(
            TextMeshProUGUI socketTxt,
            TextMeshProUGUI ramTxt,
            Slider slider,
            Image fillImg,
            TextMeshProUGUI powerTxt,
            Button powerBtn)
        {
            socketText = socketTxt;
            ramText = ramTxt;
            powerBudgetSlider = slider;
            sliderFillImage = fillImg;
            powerBudgetText = powerTxt;
            powerOnButton = powerBtn;

            if (powerOnButton != null)
            {
                powerOnButton.onClick.RemoveAllListeners();
                powerOnButton.onClick.AddListener(OnPowerButtonClicked);
            }
        }

        public void UpdateUI(BuildSummaryInfo info)
        {
            if (info == null) return;

            // 1. Socket display
            if (socketText != null)
            {
                socketText.text = "Processor Socket: " + (string.IsNullOrEmpty(info.socketType) ? "None" : info.socketType);
            }

            // 2. RAM display
            if (ramText != null)
            {
                ramText.text = "RAM: " + (string.IsNullOrEmpty(info.ramSpecs) ? "None" : info.ramSpecs);
            }

            // 3. Power draw & PSU budget
            int draw = info.totalEstimatedWattage;
            int psuCap = info.psuRatedWattage;

            if (powerBudgetText != null)
            {
                if (psuCap > 0)
                {
                    powerBudgetText.text = $"Draw: {draw}W / {psuCap}W PSU";
                }
                else
                {
                    powerBudgetText.text = draw > 0 ? $"Draw: {draw}W / No PSU" : "Draw: 0W / No PSU";
                }
            }

            // 4. Slider fill and color logic
            float ratio = 0f;
            Color barColor = normalPowerColor;

            if (psuCap > 0)
            {
                ratio = Mathf.Clamp01((float)draw / psuCap);
                if (draw > psuCap)
                {
                    barColor = dangerPowerColor;
                }
                else if (ratio >= 0.8f)
                {
                    barColor = warningPowerColor;
                }
                else
                {
                    barColor = normalPowerColor;
                }
            }
            else
            {
                // No PSU installed
                ratio = draw > 0 ? 1f : 0f;
                barColor = draw > 0 ? dangerPowerColor : normalPowerColor;
            }

            if (powerBudgetSlider != null)
            {
                powerBudgetSlider.value = ratio;
            }

            if (sliderFillImage != null)
            {
                sliderFillImage.color = barColor;
            }
        }

        private void OnPowerButtonClicked()
        {
            Audio.BuildAudioFeedback.Instance?.PlayPowerSwitch();

            bool isCurrentlyOn = (Building.VirtualMonitorBIOS.Instance != null && Building.VirtualMonitorBIOS.Instance.IsPoweredOn) ||
                                 (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn);

            if (!isCurrentlyOn)
            {
                // Enforce: PC won't turn on until cables are connected
                bool cablesConnected = Building.CableManager.Instance != null && Building.CableManager.Instance.AllCablesConnected;
                if (!cablesConnected)
                {
                    Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                    FeedbackToastUI.Show("Cannot Power On: Power cables disconnected! Connect cables first.", true);
                    return;
                }
            }

            if (Building.VirtualMonitorBIOS.Instance != null)
            {
                if (Building.VirtualMonitorBIOS.Instance.IsPoweredOn)
                {
                    Building.VirtualMonitorBIOS.Instance.PowerOffSystem();
                }
                else
                {
                    Building.VirtualMonitorBIOS.Instance.PowerOnButtonClicked();
                }
            }
            else if (BuildSummaryManager.Instance != null)
            {
                BuildSummaryManager.Instance.TogglePower();
            }
        }

        private void OnPowerOffClicked()
        {
            if (Building.VirtualMonitorBIOS.Instance != null)
            {
                Building.VirtualMonitorBIOS.Instance.PowerOffSystem();
            }
            else if (BuildSummaryManager.Instance != null)
            {
                BuildSummaryManager.Instance.PowerOffSystem();
            }
        }

        public void UpdatePowerButtonState(bool isPoweredOn)
        {
            if (powerOnButton != null)
            {
                var btnImg = powerOnButton.GetComponent<Image>();
                var btnTxt = powerOnButton.GetComponentInChildren<TextMeshProUGUI>();

                if (isPoweredOn)
                {
                    if (btnTxt != null) btnTxt.text = "POWER OFF";
                    if (btnImg != null) btnImg.color = dangerPowerColor;
                }
                else
                {
                    if (btnTxt != null) btnTxt.text = "POWER ON";
                    if (btnImg != null) btnImg.color = normalPowerColor;
                }
            }

            // Keep powerOffButton hidden to prevent duplicate power off toggles
            if (powerOffButton != null)
            {
                powerOffButton.gameObject.SetActive(false);
            }
        }
    }
}

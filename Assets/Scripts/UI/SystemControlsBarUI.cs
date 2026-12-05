using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Building;

namespace UI
{
    public class SystemControlsBarUI : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] private Button connectCablesButton;
        [SerializeField] private Button toggleSidePanelButton;
        [SerializeField] private Button toggleBiosScreenButton;
        [SerializeField] private Button thermalPasteButton;
        [SerializeField] private Button arModeButton;
        [SerializeField] private Button arRelocateButton;

        [Header("Button Text References")]
        [SerializeField] private TextMeshProUGUI cablesButtonText;
        [SerializeField] private TextMeshProUGUI sidePanelButtonText;
        [SerializeField] private TextMeshProUGUI biosButtonText;
        [SerializeField] private TextMeshProUGUI pasteButtonText;
        [SerializeField] private TextMeshProUGUI arModeButtonText;

        [Header("Button Images")]
        [SerializeField] private Image cablesButtonImage;
        [SerializeField] private Image sidePanelButtonImage;
        [SerializeField] private Image biosButtonImage;
        [SerializeField] private Image pasteButtonImage;
        [SerializeField] private Image arModeButtonImage;

        private void Start()
        {
            WireButtons();
            UpdateButtonVisuals();
        }

        private void Update()
        {
            UpdateButtonVisuals();
        }

        public void WireButtons()
        {
            if (connectCablesButton == null)
            {
                var t = transform.Find("Btn_ConnectCables");
                if (t != null) connectCablesButton = t.GetComponent<Button>();
            }
            if (toggleSidePanelButton == null)
            {
                var t = transform.Find("Btn_SidePanel");
                if (t != null) toggleSidePanelButton = t.GetComponent<Button>();
            }
            if (toggleBiosScreenButton == null)
            {
                var t = transform.Find("Btn_BiosScreen");
                if (t != null) toggleBiosScreenButton = t.GetComponent<Button>();
            }
            if (thermalPasteButton == null)
            {
                var t = transform.Find("Btn_ThermalPaste");
                if (t != null) thermalPasteButton = t.GetComponent<Button>();
            }

            // Remove any legacy screw button
            var screwBtn = transform.Find("Btn_FastenScrews");
            if (screwBtn != null)
            {
                if (Application.isPlaying) Destroy(screwBtn.gameObject);
                else DestroyImmediate(screwBtn.gameObject);
            }

            if (connectCablesButton != null)
            {
                connectCablesButton.onClick.RemoveAllListeners();
                connectCablesButton.onClick.AddListener(OnConnectCablesClicked);
                cablesButtonText = connectCablesButton.GetComponentInChildren<TextMeshProUGUI>();
                cablesButtonImage = connectCablesButton.GetComponent<Image>();
            }

            if (toggleSidePanelButton != null)
            {
                toggleSidePanelButton.onClick.RemoveAllListeners();
                toggleSidePanelButton.onClick.AddListener(OnToggleSidePanelClicked);
                sidePanelButtonText = toggleSidePanelButton.GetComponentInChildren<TextMeshProUGUI>();
                sidePanelButtonImage = toggleSidePanelButton.GetComponent<Image>();
            }

            if (toggleBiosScreenButton != null)
            {
                toggleBiosScreenButton.onClick.RemoveAllListeners();
                toggleBiosScreenButton.onClick.AddListener(OnToggleBiosScreenClicked);
                biosButtonText = toggleBiosScreenButton.GetComponentInChildren<TextMeshProUGUI>();
                biosButtonImage = toggleBiosScreenButton.GetComponent<Image>();
            }

            if (thermalPasteButton != null)
            {
                thermalPasteButton.onClick.RemoveAllListeners();
                thermalPasteButton.onClick.AddListener(OnThermalPasteClicked);
                pasteButtonText = thermalPasteButton.GetComponentInChildren<TextMeshProUGUI>();
                pasteButtonImage = thermalPasteButton.GetComponent<Image>();
            }

            // Ensure AR Mode & Relocate buttons exist cleanly inside SystemControlsBar
            EnsureARModeButtons();
        }

        private void EnsureARModeButtons()
        {
            Button template = toggleBiosScreenButton != null ? toggleBiosScreenButton : connectCablesButton;
            if (template == null) return;

            if (arModeButton == null)
            {
                var existing = transform.Find("Btn_ARMode");
                if (existing != null)
                {
                    arModeButton = existing.GetComponent<Button>();
                }
                else
                {
                    var clone = Instantiate(template.gameObject, transform);
                    clone.name = "Btn_ARMode";
                    arModeButton = clone.GetComponent<Button>();
                }
            }

            if (arModeButton != null)
            {
                arModeButton.onClick.RemoveAllListeners();
                arModeButton.onClick.AddListener(OnToggleARModeClicked);
                arModeButtonText = arModeButton.GetComponentInChildren<TextMeshProUGUI>();
                arModeButtonImage = arModeButton.GetComponent<Image>();
            }

            if (arRelocateButton == null)
            {
                var existingRel = transform.Find("Btn_ARRelocate");
                if (existingRel != null)
                {
                    arRelocateButton = existingRel.GetComponent<Button>();
                }
                else
                {
                    var cloneRel = Instantiate(template.gameObject, transform);
                    cloneRel.name = "Btn_ARRelocate";
                    arRelocateButton = cloneRel.GetComponent<Button>();
                }
            }

            if (arRelocateButton != null)
            {
                arRelocateButton.onClick.RemoveAllListeners();
                arRelocateButton.onClick.AddListener(OnRelocateARClicked);
                var relText = arRelocateButton.GetComponentInChildren<TextMeshProUGUI>();
                if (relText != null) relText.text = "MOVE PC";
                var relImg = arRelocateButton.GetComponent<Image>();
                if (relImg != null) relImg.color = new Color(0.10f, 0.50f, 0.72f, 0.95f);
                arRelocateButton.gameObject.SetActive(false);
            }
        }

        private void OnToggleARModeClicked()
        {
            InteractiveBuildARModeController.Instance?.ToggleARMode();
            // Auto-collapse parts sidebar on mobile when entering AR Mode so camera view is wide open
            if (Application.isMobilePlatform && InteractiveBuildARModeController.IsCurrentlyActive)
            {
                FindAnyObjectByType<MobileUIScaler>()?.SetPartsDrawerOpen(false);
            }
            UpdateButtonVisuals();
        }

        private void OnRelocateARClicked()
        {
            InteractiveBuildARModeController.Instance?.RelocateOnFloor();
            UpdateButtonVisuals();
        }

        private void OnThermalPasteClicked()
        {
            ThermalPasteManager.Instance?.ApplyThermalPaste();
            UpdateButtonVisuals();
        }

        private void OnConnectCablesClicked()
        {
            bool isPowered = (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn) ||
                             (Building.VirtualMonitorBIOS.Instance != null && Building.VirtualMonitorBIOS.Instance.IsPoweredOn);
            bool cablesConnected = Building.CableManager.Instance != null && (Building.CableManager.Instance.AllCablesConnected || Building.CableManager.Instance.ConnectedCount > 0);

            if (isPowered && cablesConnected)
            {
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                UI.FeedbackToastUI.Show("Cannot disconnect cables while PC is powered on! Turn off PC first.", true);
                UpdateButtonVisuals();
                return;
            }

            CableManager.Instance?.ToggleCables();
            UpdateButtonVisuals();
        }

        private void OnToggleSidePanelClicked()
        {
            if (CasePanelController.Instance != null)
            {
                CasePanelController.Instance.TogglePanel();
            }
            else
            {
                FastenerSystem.Instance?.ToggleSidePanel();
            }
            UpdateButtonVisuals();
        }

        private void OnToggleBiosScreenClicked()
        {
            VirtualMonitorBIOS.Instance?.ToggleOverlayScreen();
            UpdateButtonVisuals();
        }

        public void UpdateButtonVisuals()
        {
            // 1. Cables button state
            bool cablesConnected = CableManager.Instance != null && CableManager.Instance.AllCablesConnected;
            bool isPowered = (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn) ||
                             (Building.VirtualMonitorBIOS.Instance != null && Building.VirtualMonitorBIOS.Instance.IsPoweredOn);

            if (cablesButtonText != null)
            {
                if (isPowered && cablesConnected)
                {
                    cablesButtonText.text = "CABLES LOCKED (PC ON)";
                }
                else
                {
                    cablesButtonText.text = cablesConnected ? "DISCONNECT CABLES" : "TOGGLE / CONNECT CABLES";
                }
            }
            if (cablesButtonImage != null)
            {
                if (isPowered && cablesConnected)
                {
                    cablesButtonImage.color = new Color(0.18f, 0.45f, 0.35f, 0.95f);
                }
                else
                {
                    cablesButtonImage.color = cablesConnected
                        ? new Color(0.08f, 0.55f, 0.38f, 0.95f) // Connected green
                        : new Color(0.12f, 0.40f, 0.75f, 0.95f); // Unconnected blue
                }
            }

            // 2. Side Panel button state
            bool panelOpen = CasePanelController.Instance != null ? CasePanelController.Instance.IsPanelOpen : (FastenerSystem.Instance != null && !FastenerSystem.Instance.SidePanelClosed);
            if (sidePanelButtonText != null)
            {
                sidePanelButtonText.text = panelOpen ? "CLOSE CASE PANEL [C]" : "OPEN CASE PANEL [C]";
            }
            if (sidePanelButtonImage != null)
            {
                sidePanelButtonImage.color = panelOpen
                    ? new Color(0.60f, 0.30f, 0.85f, 0.95f) // Open brighter purple
                    : new Color(0.42f, 0.24f, 0.65f, 0.95f); // Closed purple
            }

            // 3. BIOS Screen button state
            bool biosOpen = VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsOverlayScreenOpen;
            if (biosButtonText != null)
            {
                biosButtonText.text = biosOpen ? "CLOSE BIOS" : "BIOS SCREEN";
            }
            if (biosButtonImage != null)
            {
                biosButtonImage.color = biosOpen
                    ? new Color(0.15f, 0.65f, 0.65f, 0.95f) // Active teal
                    : new Color(0.10f, 0.45f, 0.45f, 0.95f); // Inactive dark teal
            }

            // 4. Thermal Paste button state
            if (thermalPasteButton != null)
            {
                MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
                bool hasCPU = cpuSlot != null && cpuSlot.IsOccupied && cpuSlot.InstalledPartTransform != null;
                MountSlot coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);
                bool hasCooler = coolerSlot != null && coolerSlot.IsOccupied;
                bool pasteApplied = ThermalPasteManager.Instance != null && ThermalPasteManager.Instance.IsPasteApplied;

                if (!hasCPU)
                {
                    if (pasteButtonText != null) pasteButtonText.text = "PASTE: NO CPU";
                    if (pasteButtonImage != null) pasteButtonImage.color = new Color(0.20f, 0.22f, 0.26f, 0.70f);
                    thermalPasteButton.interactable = false;
                }
                else if (hasCooler)
                {
                    if (pasteButtonText != null) pasteButtonText.text = pasteApplied ? "PASTE: APPLIED [✓]" : "PASTE: BLOCKED (COOLER)";
                    if (pasteButtonImage != null) pasteButtonImage.color = pasteApplied ? new Color(0.12f, 0.55f, 0.35f, 0.85f) : new Color(0.55f, 0.20f, 0.20f, 0.85f);
                    thermalPasteButton.interactable = false;
                }
                else if (pasteApplied)
                {
                    if (pasteButtonText != null) pasteButtonText.text = "PASTE APPLIED [✓]";
                    if (pasteButtonImage != null) pasteButtonImage.color = new Color(0.10f, 0.60f, 0.40f, 0.95f);
                    thermalPasteButton.interactable = true;
                }
                else
                {
                    if (pasteButtonText != null) pasteButtonText.text = "APPLY PASTE [SYRINGE]";
                    float pulse = (Mathf.Sin(Time.time * 4f) + 1f) * 0.5f;
                    Color baseCol = new Color(0.20f, 0.55f, 0.85f, 0.95f);
                    Color highlightCol = new Color(0.0f, 0.80f, 1.0f, 1f);
                    if (pasteButtonImage != null) pasteButtonImage.color = Color.Lerp(baseCol, highlightCol, pulse);
                    thermalPasteButton.interactable = true;
                }
            }

            // 5. AR Mode & Relocate button state
            bool arActive = InteractiveBuildARModeController.IsCurrentlyActive;
            if (arModeButtonText != null)
            {
                arModeButtonText.text = arActive ? "AR MODE: ON" : "AR MODE";
            }
            if (arModeButtonImage != null)
            {
                arModeButtonImage.color = arActive
                    ? new Color(0.08f, 0.68f, 0.54f, 0.95f) // Active bright teal-green
                    : new Color(0.14f, 0.36f, 0.58f, 0.95f); // Inactive steel blue
            }
            if (arRelocateButton != null && arRelocateButton.gameObject.activeSelf != arActive)
            {
                arRelocateButton.gameObject.SetActive(arActive);
            }

            // Expand top controls bar width cleanly so AR Mode & Move PC buttons stay roomy and legible
            if (transform is RectTransform barRt)
            {
                float targetWidth = Application.isMobilePlatform
                    ? (arActive ? 740f : 630f)
                    : (arActive ? 650f : 550f);
                if (Mathf.Abs(barRt.sizeDelta.x - targetWidth) > 1f)
                {
                    barRt.sizeDelta = new Vector2(targetWidth, barRt.sizeDelta.y);
                }
            }
        }
    }
}

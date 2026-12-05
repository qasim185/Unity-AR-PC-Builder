using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Core;

namespace Building
{
    public enum BIOSTab
    {
        EZMode,
        HardwareMonitor,
        SaveExit
    }

    public enum FanProfileMode
    {
        Quiet,
        Standard,
        FullSpeed
    }

    /// <summary>
    /// Interactive BIOS Firmware & Hardware Monitor:
    /// - Extends the Virtual Monitor with interactive top navigation tabs:
    ///   [EZ Mode / Main] [Hardware Monitor] [Save & Exit]
    /// - EZ Mode: Displays detected CPU, Memory slots, GPU, and Storage drives.
    /// - Hardware Monitor: Interactive Fan Profile toggles (Quiet, Standard, Full Speed - updates audio pitch & lowers temps 3°C - 6°C).
    /// - Save & Exit: Reboots the virtual monitor directly into the simulated desktop / stress test app.
    /// </summary>
    public class BIOSFirmwareUI : MonoBehaviour
    {
        private static BIOSFirmwareUI _instance;
        public static BIOSFirmwareUI Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<BIOSFirmwareUI>();
                    if (_instance == null)
                    {
                        var go = new GameObject("BIOSFirmwareUI");
                        _instance = go.AddComponent<BIOSFirmwareUI>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Active Tab")]
        [SerializeField] private BIOSTab currentTab = BIOSTab.EZMode;

        [Header("Tuning Settings")]
        [SerializeField] private FanProfileMode currentFanProfile = FanProfileMode.Standard;

        [Header("UI Containers")]
        [SerializeField] private GameObject overlayBiosPanel;
        [SerializeField] private Transform tabHeaderContainer;
        [SerializeField] private TextMeshProUGUI contentText;

        [Header("Interactive Tab Buttons")]
        [SerializeField] private Button btnTabEZMode;
        [SerializeField] private Button btnTabHwMonitor;
        [SerializeField] private Button btnTabSaveExit;

        [Header("Interactive Sub-Controls")]
        [SerializeField] private GameObject interactiveControlsPanel;

        [SerializeField] private Button btnFanQuiet;
        [SerializeField] private Button btnFanStandard;
        [SerializeField] private Button btnFanFullSpeed;

        [SerializeField] private Button btnSaveAndReboot;
        [SerializeField] private Button btnRunStressTest;

        public bool IsXmpEnabled => false;
        public FanProfileMode CurrentFanProfile => currentFanProfile;
        public BIOSTab CurrentTab => currentTab;

        public static event Action<FanProfileMode> OnFanProfileChanged;

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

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
            StartCoroutine(InitializeAfterFrames());
        }

        private IEnumerator InitializeAfterFrames()
        {
            yield return null;
            BuildInteractiveUI();
            bool isPowered = (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn) ||
                             (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn);
            if (isPowered)
            {
                RefreshTabDisplay();
            }
            else
            {
                VirtualMonitorBIOS.Instance?.SetScreenStateOff();
            }
        }

        private void Update()
        {
            if (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn)
            {
                // Periodically refresh HW monitor readings if that tab is open
                if (currentTab == BIOSTab.HardwareMonitor && overlayBiosPanel != null && overlayBiosPanel.activeSelf)
                {
                    RefreshTabDisplay();
                }
            }
        }

        public void BuildInteractiveUI()
        {
            var mainCanvas = GameObject.Find("PartSelectionCanvas");
            if (mainCanvas == null) return;

            var overlay = mainCanvas.transform.Find("BIOS_OverlayScreen");
            if (overlay == null)
            {
                VirtualMonitorBIOS.Instance?.EnsureOverlayScreen();
                overlay = mainCanvas.transform.Find("BIOS_OverlayScreen");
            }
            if (overlay == null) return;

            overlayBiosPanel = overlay.gameObject;

            // 1. Locate or create Tab Bar directly below HeaderBar
            var existingTabBar = overlayBiosPanel.transform.Find("BIOS_TabBar");
            if (existingTabBar == null)
            {
                var tabBarGo = new GameObject("BIOS_TabBar");
                tabBarGo.transform.SetParent(overlayBiosPanel.transform, false);
                var tbRt = tabBarGo.AddComponent<RectTransform>();
                tbRt.anchorMin = new Vector2(0.02f, 0.85f);
                tbRt.anchorMax = new Vector2(0.98f, 0.92f);
                tbRt.sizeDelta = Vector2.zero;

                var hlg = tabBarGo.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 10f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                btnTabEZMode = CreateTabButton(tabBarGo.transform, "Btn_EZMode", "[EZ MODE / MAIN]", () => SwitchTab(BIOSTab.EZMode));
                btnTabHwMonitor = CreateTabButton(tabBarGo.transform, "Btn_HwMonitor", "[HARDWARE MONITOR]", () => SwitchTab(BIOSTab.HardwareMonitor));
                btnTabSaveExit = CreateTabButton(tabBarGo.transform, "Btn_SaveExit", "[SAVE & EXIT]", () => SwitchTab(BIOSTab.SaveExit));

                tabHeaderContainer = tabBarGo.transform;
            }
            else
            {
                tabHeaderContainer = existingTabBar;
                btnTabEZMode = tabHeaderContainer.Find("Btn_EZMode")?.GetComponent<Button>();
                btnTabHwMonitor = tabHeaderContainer.Find("Btn_HwMonitor")?.GetComponent<Button>();
                btnTabSaveExit = tabHeaderContainer.Find("Btn_SaveExit")?.GetComponent<Button>();

                var oldOc = tabHeaderContainer.Find("Btn_Overclock");
                if (oldOc != null) SafeDestroy(oldOc.gameObject);
            }

            // 2. Adjust OverlayContentText rect to leave room for tab bar and action buttons
            var textTransform = overlayBiosPanel.transform.Find("OverlayContentText");
            if (textTransform != null)
            {
                contentText = textTransform.GetComponent<TextMeshProUGUI>();
                if (contentText != null) contentText.raycastTarget = false;
                var tRt = textTransform.GetComponent<RectTransform>();
                tRt.anchorMin = new Vector2(0.03f, 0.16f);
                tRt.anchorMax = new Vector2(0.97f, 0.84f);
            }

            // 3. Create interactive controls panel at the bottom (anchors 0.02f to 0.15f)
            Transform barTransform;
            var existingControls = overlayBiosPanel.transform.Find("BIOS_InteractiveBar");
            if (existingControls == null)
            {
                var barGo = new GameObject("BIOS_InteractiveBar");
                barGo.transform.SetParent(overlayBiosPanel.transform, false);
                var barRt = barGo.AddComponent<RectTransform>();
                barRt.anchorMin = new Vector2(0.02f, 0.03f);
                barRt.anchorMax = new Vector2(0.98f, 0.14f);
                barRt.sizeDelta = Vector2.zero;

                var img = barGo.AddComponent<Image>();
                img.color = new Color(0.04f, 0.08f, 0.14f, 0.90f);

                var hlg = barGo.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 12f;
                hlg.padding = new RectOffset(10, 10, 6, 6);
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                barTransform = barGo.transform;
                interactiveControlsPanel = barGo;
            }
            else
            {
                var oldXmp = existingControls.Find("Btn_XmpToggle");
                if (oldXmp != null) SafeDestroy(oldXmp.gameObject);
                barTransform = existingControls;
                interactiveControlsPanel = existingControls.gameObject;
            }

            // Always ensure action buttons are wired and assigned
            btnFanQuiet = EnsureActionButton(barTransform, "Btn_FanQuiet", "FAN: QUIET", () => SetFanProfile(FanProfileMode.Quiet));
            btnFanStandard = EnsureActionButton(barTransform, "Btn_FanStd", "FAN: STANDARD", () => SetFanProfile(FanProfileMode.Standard));
            btnFanFullSpeed = EnsureActionButton(barTransform, "Btn_FanFull", "FAN: FULL SPEED", () => SetFanProfile(FanProfileMode.FullSpeed));
            btnSaveAndReboot = EnsureActionButton(barTransform, "Btn_SaveExitAction", "SAVE & REBOOT TO DESKTOP", OnSaveAndExitClicked);
            if (btnSaveAndReboot != null)
            {
                var saveImg = btnSaveAndReboot.GetComponent<Image>();
                if (saveImg != null) saveImg.color = new Color(0.12f, 0.55f, 0.35f, 0.95f);
            }
        }

        private Button EnsureActionButton(Transform parent, string name, string label, UnityEngine.Events.UnityAction onClick)
        {
            var tr = parent.Find(name);
            GameObject btnGo;
            if (tr == null)
            {
                btnGo = CreateActionButton(parent, name, label, onClick);
                return btnGo.GetComponent<Button>();
            }
            btnGo = tr.gameObject;
            var btn = btnGo.GetComponent<Button>();
            if (btn == null) btn = btnGo.AddComponent<Button>();
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(onClick);

            var img = btnGo.GetComponent<Image>();
            if (img == null) img = btnGo.AddComponent<Image>();
            img.raycastTarget = true;

            var txt = btnGo.GetComponentInChildren<TextMeshProUGUI>();
            if (txt != null)
            {
                txt.text = label;
                txt.raycastTarget = false;
            }
            return btn;
        }

        private Button CreateTabButton(Transform parent, string name, string label, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent, false);

            var img = btnGo.AddComponent<Image>();
            img.color = new Color(0.08f, 0.14f, 0.22f, 0.95f);

            var btn = btnGo.AddComponent<Button>();
            btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Text");
            txtGo.transform.SetParent(btnGo.transform, false);
            var trt = txtGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.sizeDelta = Vector2.zero;

            var txt = txtGo.AddComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = 11f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = new Color(0.7f, 0.85f, 1.0f, 1f);
            txt.raycastTarget = false;

            return btn;
        }

        private GameObject CreateActionButton(Transform parent, string name, string label, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject(name);
            btnGo.transform.SetParent(parent, false);

            var img = btnGo.AddComponent<Image>();
            img.color = new Color(0.12f, 0.22f, 0.35f, 0.95f);

            var btn = btnGo.AddComponent<Button>();
            btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Text");
            txtGo.transform.SetParent(btnGo.transform, false);
            var trt = txtGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.sizeDelta = Vector2.zero;

            var txt = txtGo.AddComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = 11f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = Color.white;
            txt.raycastTarget = false;

            return btnGo;
        }

        public void SwitchTab(BIOSTab tab)
        {
            currentTab = tab;
            RefreshTabDisplay();
            UI.FeedbackToastUI.Show($"BIOS Tab: {GetTabTitle(tab)}", false);
        }

        private string GetTabTitle(BIOSTab tab) => tab switch
        {
            BIOSTab.EZMode => "EZ Mode / Main Overview",
            BIOSTab.HardwareMonitor => "Hardware Monitor & Fan Profiles",
            BIOSTab.SaveExit => "Save & Exit / Reboot",
            _ => "BIOS Utility"
        };

        public void RefreshTabDisplay()
        {
            bool isPowered = (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn) ||
                             (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn);

            if (!isPowered)
            {
                var offMonitor = VirtualDeskMonitorText();
                if (offMonitor != null) offMonitor.text = "";
                return;
            }

            UpdateTabButtonVisuals();
            UpdateSubControlVisuals();

            var summary = BuildSummaryManager.Instance != null ? BuildSummaryManager.Instance.CurrentSummary : new BuildSummaryInfo();
            string text = "";

            switch (currentTab)
            {
                case BIOSTab.EZMode:
                    text = GenerateEZModeText(summary);
                    break;
                case BIOSTab.HardwareMonitor:
                    text = GenerateHardwareMonitorText(summary);
                    break;
                case BIOSTab.SaveExit:
                    text = GenerateSaveExitText(summary);
                    break;
            }

            if (contentText != null)
            {
                contentText.text = text;
            }

            // Sync to physical world monitor screen too
            var worldMonitor = VirtualDeskMonitorText();
            if (worldMonitor != null)
            {
                worldMonitor.text = text;
            }
        }

        private TextMeshProUGUI VirtualDeskMonitorText()
        {
            var deskMon = GameObject.Find("VirtualDeskMonitor");
            if (deskMon != null)
            {
                var txtObj = deskMon.transform.Find("MonitorScreenCanvas/BiosText");
                if (txtObj != null) return txtObj.GetComponent<TextMeshProUGUI>();
            }
            return null;
        }

        private void UpdateTabButtonVisuals()
        {
            SetTabBtnColor(btnTabEZMode, currentTab == BIOSTab.EZMode);
            SetTabBtnColor(btnTabHwMonitor, currentTab == BIOSTab.HardwareMonitor);
            SetTabBtnColor(btnTabSaveExit, currentTab == BIOSTab.SaveExit);
        }

        private void SetTabBtnColor(Button btn, bool active)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = active ? new Color(0.18f, 0.45f, 0.90f, 1f) : new Color(0.07f, 0.12f, 0.18f, 0.95f);
            }
            var txt = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (txt != null)
            {
                txt.color = active ? Color.white : new Color(0.6f, 0.75f, 0.85f, 1f);
            }
        }

        private void UpdateSubControlVisuals()
        {
            bool isHwTab = currentTab == BIOSTab.HardwareMonitor || currentTab == BIOSTab.EZMode;
            if (btnFanQuiet != null)
            {
                btnFanQuiet.gameObject.SetActive(isHwTab);
                bool isActive = currentFanProfile == FanProfileMode.Quiet;
                btnFanQuiet.GetComponent<Image>().color = isActive ? new Color(0.15f, 0.65f, 0.95f, 1f) : new Color(0.08f, 0.14f, 0.22f, 0.85f);
                var txt = btnFanQuiet.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.color = isActive ? Color.white : new Color(0.6f, 0.75f, 0.85f, 1f);
            }
            if (btnFanStandard != null)
            {
                btnFanStandard.gameObject.SetActive(isHwTab);
                bool isActive = currentFanProfile == FanProfileMode.Standard;
                btnFanStandard.GetComponent<Image>().color = isActive ? new Color(0.18f, 0.75f, 0.45f, 1f) : new Color(0.08f, 0.14f, 0.22f, 0.85f);
                var txt = btnFanStandard.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.color = isActive ? Color.white : new Color(0.6f, 0.75f, 0.85f, 1f);
            }
            if (btnFanFullSpeed != null)
            {
                btnFanFullSpeed.gameObject.SetActive(isHwTab);
                bool isActive = currentFanProfile == FanProfileMode.FullSpeed;
                btnFanFullSpeed.GetComponent<Image>().color = isActive ? new Color(0.95f, 0.45f, 0.12f, 1f) : new Color(0.08f, 0.14f, 0.22f, 0.85f);
                var txt = btnFanFullSpeed.GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null) txt.color = isActive ? Color.white : new Color(0.6f, 0.75f, 0.85f, 1f);
            }

            if (btnSaveAndReboot != null)
            {
                btnSaveAndReboot.gameObject.SetActive(currentTab == BIOSTab.SaveExit || currentTab == BIOSTab.EZMode);
            }
        }

        #region Tab Content Generators

        private string GenerateEZModeText(BuildSummaryInfo summary)
        {
            string cpu = !string.IsNullOrEmpty(summary.cpuName) ? summary.cpuName : "AMD Ryzen 5 5600X (6 Cores / 12 Threads)";
            string mobo = !string.IsNullOrEmpty(summary.motherboardName) ? summary.motherboardName : "MSI B450 TOMAHAWK MAX";
            string ram = !string.IsNullOrEmpty(summary.ramSpecs) ? summary.ramSpecs : (summary.hasRAM ? "16GB (2x8GB) DDR4" : "NO RAM DETECTED");
            string gpu = !string.IsNullOrEmpty(summary.gpuName) ? summary.gpuName : (summary.hasGPU ? "NVIDIA GeForce RTX 3080" : "Integrated Video");
            string storage = !string.IsNullOrEmpty(summary.storageName) ? summary.storageName : (summary.hasStorage ? "Gen4 M.2 NVMe SSD 1TB" : "No Storage Device");
            string cooler = !string.IsNullOrEmpty(summary.coolerName) ? summary.coolerName : (summary.hasCooler ? "Tower Air Cooler" : "NO COOLER INSTALLED");

            bool paste = ThermalPasteManager.Instance != null && ThermalPasteManager.Instance.IsPasteApplied;
            float cpuTemp = ThermalBenchmarkEngine.Instance != null ? ThermalBenchmarkEngine.Instance.cpuTemp : 36.5f;
            float gpuTemp = ThermalBenchmarkEngine.Instance != null ? ThermalBenchmarkEngine.Instance.gpuTemp : 33.0f;

            string fanStatus = currentFanProfile switch
            {
                FanProfileMode.Quiet => "<color=#55CCFF>QUIET (800 RPM)</color>",
                FanProfileMode.Standard => "<color=#4AFFB2>STANDARD (1350 RPM)</color>",
                FanProfileMode.FullSpeed => "<color=#FFAA33>FULL SPEED (2200 RPM • -5°C Airflow Boost)</color>",
                _ => "STANDARD"
            };

            var bootDrives = ModularStorageMount.GetInstalledDrives();
            string storageSection = "";
            if (bootDrives.Count > 0)
            {
                storageSection = "► <b>DETECTED BOOT DRIVES:</b>\n";
                for (int i = 0; i < bootDrives.Count; i++)
                {
                    var d = bootDrives[i];
                    storageSection += $"   • Boot Priority #{i + 1}: {d.driveName} ({d.capacity} • {d.interfaceBus}) [SMART: OK]\n";
                }
            }
            else
            {
                storageSection = $"► <b>STORAGE DRIVES:</b> M.2_1: {storage} [PCIe NVMe 4.0 x4 • SMART Status: OK]\n";
            }

            return
                "<b><size=15>UEFI BIOS UTILITY — EZ MODE & HARDWARE OVERVIEW</size></b>\n" +
                "========================================================================================\n" +
                $"► <b>MAINBOARD:</b>      {mobo} (Chipset Socket: {summary.socketType})\n" +
                $"► <b>PROCESSOR:</b>      {cpu} | Base: 3.7 GHz (Boost: 4.6 GHz)\n" +
                $"► <b>MEMORY SLOTS:</b>   DIMM_A2, DIMM_B2: {ram} [Dual-Channel Mode]\n" +
                $"► <b>GRAPHICS CARD:</b>  {gpu} (PCIe 4.0 x16 @ Link Speed: 16.0 GT/s)\n" +
                storageSection +
                $"► <b>COOLING SYSTEM:</b> {cooler} | Thermal Compound: {(paste ? "<color=#4AFFB2>APPLIED [✓]</color>" : "<color=#FF4444>MISSING [!]</color>")}\n" +
                $"   • Fan Curve:         {fanStatus}\n" +
                "----------------------------------------------------------------------------------------\n" +
                $"<b>LIVE SENSORS:</b> CPU Core Temp: <color=#00FFFF>{cpuTemp:F1}°C</color> | GPU Temp: <color=#00FFFF>{gpuTemp:F1}°C</color> | VCore: 1.224V | +12V Rail: 12.048V\n" +
                "<i>Click tabs above to inspect Hardware Monitor or Save & Reboot.</i>";
        }

        private string GenerateHardwareMonitorText(BuildSummaryInfo summary)
        {
            float cpuTemp = ThermalBenchmarkEngine.Instance != null ? ThermalBenchmarkEngine.Instance.cpuTemp : 36.5f;
            float gpuTemp = ThermalBenchmarkEngine.Instance != null ? ThermalBenchmarkEngine.Instance.gpuTemp : 33.0f;

            string fanRpmDesc = currentFanProfile switch
            {
                FanProfileMode.Quiet => "820 RPM [SILENT CURVE]",
                FanProfileMode.Standard => "1,350 RPM [BALANCED CURVE]",
                FanProfileMode.FullSpeed => "2,200 RPM [100% MAXIMUM FLOW • -5°C THERMAL ADVANTAGE]",
                _ => "1,350 RPM"
            };

            return
                "<b><size=15>HARDWARE MONITOR — THERMAL TELEMETRY & FAN CURVES</size></b>\n" +
                "========================================================================================\n" +
                "<b>REALTIME TEMPERATURE & VOLTAGE SENSORS:</b>\n" +
                $"► CPU PACKAGE TEMPERATURE:    <color=#00FFFF>{cpuTemp:F1} °C</color> (Safety Threshold: 95.0 °C)\n" +
                $"► GPU CORE TEMPERATURE:       <color=#00FFFF>{gpuTemp:F1} °C</color> (Hotspot: {(gpuTemp + 9.5f):F1} °C)\n" +
                $"► ACTIVE FAN PROFILE:         <b>{currentFanProfile.ToString().ToUpper()}</b>\n" +
                $"► CPU CHASSIS FAN SPEED:      <color=#4AFFB2>{fanRpmDesc}</color>\n" +
                "► MOTHERBOARD SYSTEM TEMP:    29.4 °C\n" +
                "► PSU VOLTAGE RAILS:          +12V: 12.048 V  |  +5V: 5.012 V  |  +3.3V: 3.328 V\n\n" +
                "<b>FAN CURVE PRESETS:</b>\n" +
                " • <b>QUIET:</b> Decreases fan RPM and noise pitch for whisper-quiet desktop operation (+2°C).\n" +
                " • <b>STANDARD:</b> Balanced acoustic and cooling response for daily productivity.\n" +
                " • <b>FULL SPEED:</b> Spools all fans to maximum RPM, lowering equilibrium temperatures by <b>3°C - 6°C</b>.\n\n" +
                "<i>Click [QUIET], [STANDARD], or [FULL SPEED] below to tune cooling performance.</i>";
        }

        private string GenerateSaveExitText(BuildSummaryInfo summary)
        {
            return
                "<b><size=15>EXIT & REBOOT SETUP</size></b>\n" +
                "========================================================================================\n" +
                "<b>CONFIGURATION SUMMARY:</b>\n" +
                $"► Thermal Fan Profile:             <b>{currentFanProfile.ToString().ToUpper()}</b>\n" +
                "► Boot Device:                     UEFI OS Partition (Primary NVMe)\n" +
                "► Fast Boot:                       ENABLED\n\n" +
                "Click <b>[SAVE & REBOOT TO DESKTOP]</b> below to commit all settings and boot directly\n" +
                "into the CyberOS Desktop where you can run live stress benchmarks.";
        }

        #endregion

        #region Actions

        public void SetFanProfile(FanProfileMode mode)
        {
            currentFanProfile = mode;

            float rpm = mode switch
            {
                FanProfileMode.Quiet => 850f,
                FanProfileMode.Standard => 1400f,
                FanProfileMode.FullSpeed => 2200f,
                _ => 1400f
            };

            float accel = mode == FanProfileMode.FullSpeed ? 3.5f : 2.0f;

            // Update SpinningFan speeds in scene
            var allFans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in allFans)
            {
                fan.maxRpm = rpm;
                fan.acceleration = accel;
            }

            // Sync acoustic audio loop volume and pitch
            float audioVol = mode switch
            {
                FanProfileMode.Quiet => 0.18f,
                FanProfileMode.Standard => 0.35f,
                FanProfileMode.FullSpeed => 0.70f,
                _ => 0.35f
            };
            float audioPitch = mode switch
            {
                FanProfileMode.Quiet => 0.75f,
                FanProfileMode.Standard => 1.0f,
                FanProfileMode.FullSpeed => 1.50f,
                _ => 1.0f
            };

            Audio.BuildAudioFeedback.Instance?.SetFanLoopTarget(audioVol, audioPitch);
            bool isPowered = (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn) ||
                             (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn);
            if (isPowered)
            {
                Audio.BuildAudioFeedback.Instance?.PlayFanLoop(true);
            }
            ThermalBenchmarkEngine.Instance?.UpdateFanNoise(audioVol, audioPitch);

            UI.FeedbackToastUI.Show($"Fan Profile set to {mode.ToString().ToUpper()} ({rpm:F0} RPM).", false);
            OnFanProfileChanged?.Invoke(mode);
            RefreshTabDisplay();
        }

        public void OnSaveAndExitClicked()
        {
            StartCoroutine(RebootToDesktopRoutine());
        }

        private IEnumerator RebootToDesktopRoutine()
        {
            UI.FeedbackToastUI.Show("Saving UEFI settings & rebooting system to CyberOS Desktop...", false);

            if (contentText != null)
            {
                contentText.text =
                    "\n\n\n" +
                    "       ===============================================================\n" +
                    "                        SAVING UEFI SETTINGS & REBOOTING...           \n" +
                    "       ===============================================================\n\n" +
                    "       ► Writing CMOS Registers... [OK]\n" +
                    "       ► Applying X.M.P. Timings... [OK]\n" +
                    "       ► Updating Fan PWM Profile... [OK]\n" +
                    "       ► Initializing CyberOS Boot Loader...";
            }

            // Quick reboot chime
            VirtualMonitorBIOS.Instance?.PlaySuccessBootChime();

            yield return new WaitForSeconds(1.8f);

            // Display simulated Desktop OS on the monitor screen
            DisplaySimulatedDesktop();

            UI.FeedbackToastUI.Show("CyberOS Desktop loaded. You can now launch Stress Test & Benchmark!", false);
        }

        public void DisplaySimulatedDesktop()
        {
            var summary = BuildSummaryManager.Instance != null ? BuildSummaryManager.Instance.CurrentSummary : new BuildSummaryInfo();
            string cpu = !string.IsNullOrEmpty(summary.cpuName) ? summary.cpuName : "High-Performance CPU";
            string gpu = !string.IsNullOrEmpty(summary.gpuName) ? summary.gpuName : "Dedicated GPU";

            float cpuTemp = ThermalBenchmarkEngine.Instance != null ? ThermalBenchmarkEngine.Instance.cpuTemp : 36.5f;
            float gpuTemp = ThermalBenchmarkEngine.Instance != null ? ThermalBenchmarkEngine.Instance.gpuTemp : 33.0f;

            string desktopView =
                "<b><size=15>CYBER OS DESKTOP v4.2 — PERFORMANCE BENCHMARK SUITE</size></b>\n" +
                "========================================================================================\n" +
                $"► <b>SYSTEM HARDWARE:</b> {cpu} | {gpu}\n" +
                "► <b>MEMORY FREQUENCY:</b> Standard DDR4 (2133 - 3200 MHz JEDEC)\n" +
                $"► <b>FAN PROFILE:</b>     <b>{currentFanProfile.ToString().ToUpper()}</b>\n" +
                $"► <b>THERMAL TELEMETRY:</b> CPU Temp: <color=#00FFFF>{cpuTemp:F1}°C</color> | GPU Temp: <color=#00FFFF>{gpuTemp:F1}°C</color>\n\n" +
                "----------------------------------------------------------------------------------------\n" +
                "<b>BENCHMARK & STRESS TESTING UTILITY:</b>\n" +
                "Ready to evaluate real-time thermal dissipation under 100% full CPU and GPU workload.\n" +
                "• Press <b>[RUN STRESS TEST]</b> in the RGB Benchmark widget or bottom bar to benchmark.\n" +
                "• Click tabs above to return to UEFI BIOS Setup anytime.\n" +
                "========================================================================================";

            if (contentText != null) contentText.text = desktopView;

            var worldMon = VirtualDeskMonitorText();
            if (worldMon != null) worldMon.text = desktopView;
        }

        #endregion
    }
}

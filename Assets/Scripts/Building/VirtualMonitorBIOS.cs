using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Core;

namespace Building
{
    public class VirtualMonitorBIOS : MonoBehaviour
    {
        private static VirtualMonitorBIOS _instance;
        public static VirtualMonitorBIOS Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<VirtualMonitorBIOS>();
                    if (_instance == null)
                    {
                        var go = new GameObject("VirtualMonitorBIOS");
                        _instance = go.AddComponent<VirtualMonitorBIOS>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Physical Monitor Setup")]
        [SerializeField] private GameObject monitorObject;
        [SerializeField] private Canvas worldSpaceCanvas;
        [SerializeField] private TextMeshProUGUI biosScreenText;
        [SerializeField] private Image screenBackgroundImage;

        [Header("Overlay Screen Setup")]
        [SerializeField] private GameObject overlayBiosPanel;
        [SerializeField] private TextMeshProUGUI overlayBiosText;
        [SerializeField] private Image overlayBackground;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;

        [Header("Runtime State")]
        [SerializeField] private bool isPoweredOn = false;
        [SerializeField] private float cpuIdleTemp = 36.5f;
        [SerializeField] private float gpuIdleTemp = 38.0f;

        public bool IsPoweredOn => isPoweredOn;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void Start()
        {
            EnsurePhysicalMonitor();
            EnsureOverlayScreen();
            SetScreenStateOff();
        }

        private void Update()
        {
            if (isPoweredOn)
            {
                if (ThermalBenchmarkEngine.Instance != null)
                {
                    cpuIdleTemp = ThermalBenchmarkEngine.Instance.cpuTemp;
                    gpuIdleTemp = ThermalBenchmarkEngine.Instance.gpuTemp;
                }
                else
                {
                    // Subtle thermal temperature oscillation (~34°C - 42°C)
                    cpuIdleTemp = 36.5f + Mathf.Sin(Time.time * 0.4f) * 1.5f + Mathf.PerlinNoise(Time.time * 0.2f, 0f) * 0.8f;
                    gpuIdleTemp = 38.0f + Mathf.Cos(Time.time * 0.3f) * 1.8f + Mathf.PerlinNoise(0f, Time.time * 0.2f) * 0.8f;
                }
            }
        }

        public void EnsurePhysicalMonitor()
        {
            if (monitorObject == null)
            {
                var existing = GameObject.Find("VirtualDeskMonitor");
                if (existing != null)
                {
                    monitorObject = existing;
                }
                else
                {
                    // Create stylish physical monitor on the desk to the left of the chassis
                    monitorObject = new GameObject("VirtualDeskMonitor");
                    monitorObject.transform.position = new Vector3(-0.45f, 0.425f, -0.05f);
                    monitorObject.transform.rotation = Quaternion.Euler(0f, 25f, 0f); // Angled toward camera

                    // Stand base
                    var basePlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    basePlate.name = "MonitorBase";
                    basePlate.transform.SetParent(monitorObject.transform, false);
                    basePlate.transform.localPosition = new Vector3(0f, 0.005f, 0f);
                    basePlate.transform.localScale = new Vector3(0.18f, 0.01f, 0.14f);
                    ApplyMatColor(basePlate, new Color(0.12f, 0.12f, 0.14f));

                    // Stand neck
                    var neck = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    neck.name = "MonitorNeck";
                    neck.transform.SetParent(monitorObject.transform, false);
                    neck.transform.localPosition = new Vector3(0f, 0.14f, -0.03f);
                    neck.transform.localScale = new Vector3(0.04f, 0.28f, 0.03f);
                    ApplyMatColor(neck, new Color(0.15f, 0.15f, 0.18f));

                    // Bezel frame (16:9 monitor)
                    var bezel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bezel.name = "MonitorBezel";
                    bezel.transform.SetParent(monitorObject.transform, false);
                    bezel.transform.localPosition = new Vector3(0f, 0.26f, 0f);
                    bezel.transform.localScale = new Vector3(0.48f, 0.30f, 0.02f);
                    ApplyMatColor(bezel, new Color(0.08f, 0.08f, 0.10f));

                    // World Space Canvas for the BIOS Screen
                    var canvasGo = new GameObject("MonitorScreenCanvas");
                    canvasGo.transform.SetParent(monitorObject.transform, false);
                    canvasGo.transform.localPosition = new Vector3(0f, 0.26f, 0.011f);
                    canvasGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                    worldSpaceCanvas = canvasGo.AddComponent<Canvas>();
                    worldSpaceCanvas.renderMode = RenderMode.WorldSpace;
                    var rt = canvasGo.GetComponent<RectTransform>();
                    rt.sizeDelta = new Vector2(460f, 280f);
                    rt.localScale = Vector3.one * 0.001f;

                    canvasGo.AddComponent<CanvasScaler>();

                    var bgGo = new GameObject("ScreenBackground");
                    bgGo.transform.SetParent(canvasGo.transform, false);
                    var bgRt = bgGo.AddComponent<RectTransform>();
                    bgRt.anchorMin = Vector2.zero;
                    bgRt.anchorMax = Vector2.one;
                    bgRt.sizeDelta = Vector2.zero;
                    screenBackgroundImage = bgGo.AddComponent<Image>();
                    screenBackgroundImage.color = Color.black;

                    var textGo = new GameObject("BiosText");
                    textGo.transform.SetParent(canvasGo.transform, false);
                    var textRt = textGo.AddComponent<RectTransform>();
                    textRt.anchorMin = Vector2.zero;
                    textRt.anchorMax = Vector2.one;
                    textRt.sizeDelta = new Vector2(-20f, -20f);
                    biosScreenText = textGo.AddComponent<TextMeshProUGUI>();
                    biosScreenText.fontSize = 11f;
                    biosScreenText.alignment = TextAlignmentOptions.TopLeft;
                    biosScreenText.color = new Color(0.2f, 1.0f, 0.8f, 1f); // Cyber cyan
                    biosScreenText.text = "";
                }
            }

            // Ensure canvas localRotation is not mirrored on existing monitor
            if (monitorObject != null)
            {
                var canvas = monitorObject.transform.Find("MonitorScreenCanvas");
                if (canvas != null)
                {
                    canvas.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    canvas.localPosition = new Vector3(0f, 0.26f, 0.011f);
                }
            }
        }

        private void ApplyMatColor(GameObject go, Color col)
        {
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                var s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
                mr.material = new Material(s) { color = col };
            }
        }

        public void EnsureOverlayScreen()
        {
            var mainCanvas = GameObject.Find("PartSelectionCanvas");
            if (mainCanvas == null) return;

            if (overlayBiosPanel == null)
            {
                var existing = mainCanvas.transform.Find("BIOS_OverlayScreen");
                if (existing != null)
                {
                    overlayBiosPanel = existing.gameObject;
                }
                else
                {
                    var panelGo = new GameObject("BIOS_OverlayScreen");
                    panelGo.transform.SetParent(mainCanvas.transform, false);
                    var rt = panelGo.AddComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.25f, 0.15f);
                    rt.anchorMax = new Vector2(0.75f, 0.85f);
                    rt.sizeDelta = Vector2.zero;

                    overlayBackground = panelGo.AddComponent<Image>();
                    overlayBackground.color = new Color(0.02f, 0.04f, 0.07f, 0.95f); // Deep dark BIOS navy

                    // Add outline
                    var outline = panelGo.AddComponent<Outline>();
                    outline.effectColor = new Color(0.0f, 0.8f, 1.0f, 0.6f);
                    outline.effectDistance = new Vector2(2f, 2f);

                    // Header Bar
                    var headerGo = new GameObject("HeaderBar");
                    headerGo.transform.SetParent(panelGo.transform, false);
                    var hRt = headerGo.AddComponent<RectTransform>();
                    hRt.anchorMin = new Vector2(0f, 0.92f);
                    hRt.anchorMax = new Vector2(1f, 1f);
                    hRt.sizeDelta = Vector2.zero;
                    var hImg = headerGo.AddComponent<Image>();
                    hImg.color = new Color(0.05f, 0.25f, 0.45f, 1f);

                    var hTextGo = new GameObject("HeaderText");
                    hTextGo.transform.SetParent(headerGo.transform, false);
                    var htRt = hTextGo.AddComponent<RectTransform>();
                    htRt.anchorMin = Vector2.zero;
                    htRt.anchorMax = Vector2.one;
                    htRt.sizeDelta = Vector2.zero;
                    var ht = hTextGo.AddComponent<TextMeshProUGUI>();
                    ht.text = "  AMERICAN MEGATRENDS UEFI BIOS UTILITY v2.40";
                    ht.fontSize = 14f;
                    ht.alignment = TextAlignmentOptions.MidlineLeft;
                    ht.color = Color.white;

                    // Close / Minimize button
                    var closeGo = new GameObject("CloseBtn");
                    closeGo.transform.SetParent(headerGo.transform, false);
                    var cRt = closeGo.AddComponent<RectTransform>();
                    cRt.anchorMin = new Vector2(0.92f, 0f);
                    cRt.anchorMax = new Vector2(1f, 1f);
                    cRt.sizeDelta = Vector2.zero;
                    var cBtn = closeGo.AddComponent<Button>();
                    var cImg = closeGo.AddComponent<Image>();
                    cImg.color = new Color(0.8f, 0.2f, 0.2f, 0.9f);
                    var cTxtGo = new GameObject("X");
                    cTxtGo.transform.SetParent(closeGo.transform, false);
                    var cxRt = cTxtGo.AddComponent<RectTransform>();
                    cxRt.anchorMin = Vector2.zero;
                    cxRt.anchorMax = Vector2.one;
                    var cxTxt = cTxtGo.AddComponent<TextMeshProUGUI>();
                    cxTxt.text = "✕";
                    cxTxt.alignment = TextAlignmentOptions.Center;
                    cxTxt.raycastTarget = false;

                    // Content text
                    var textGo = new GameObject("OverlayContentText");
                    textGo.transform.SetParent(panelGo.transform, false);
                    var tRt = textGo.AddComponent<RectTransform>();
                    tRt.anchorMin = new Vector2(0f, 0f);
                    tRt.anchorMax = new Vector2(1f, 0.91f);
                    tRt.sizeDelta = new Vector2(-30f, -20f);
                    overlayBiosText = textGo.AddComponent<TextMeshProUGUI>();
                    overlayBiosText.fontSize = 13f;
                    overlayBiosText.lineSpacing = 1.2f;
                    overlayBiosText.alignment = TextAlignmentOptions.TopLeft;
                    overlayBiosText.color = new Color(0.3f, 1.0f, 0.85f, 1f);
                    overlayBiosText.raycastTarget = false;

                    overlayBiosPanel = panelGo;
                    overlayBiosPanel.SetActive(false);
                }
            }

            // Always ensure the Close Button is wired up and child text does not block clicks
            if (overlayBiosPanel != null)
            {
                var closeBtnTransform = overlayBiosPanel.transform.Find("HeaderBar/CloseBtn");
                if (closeBtnTransform != null)
                {
                    var cBtn = closeBtnTransform.GetComponent<Button>();
                    if (cBtn == null) cBtn = closeBtnTransform.gameObject.AddComponent<Button>();
                    cBtn.onClick.RemoveAllListeners();
                    cBtn.onClick.AddListener(CloseOverlayScreen);

                    var cImg = closeBtnTransform.GetComponent<Image>();
                    if (cImg != null) cImg.raycastTarget = true;

                    var childTexts = closeBtnTransform.GetComponentsInChildren<TextMeshProUGUI>(true);
                    foreach (var txt in childTexts)
                    {
                        txt.raycastTarget = false;
                    }
                }
            }
        }

        public void CloseOverlayScreen()
        {
            if (overlayBiosPanel != null)
            {
                var dismissBtn = overlayBiosPanel.transform.Find("Btn_DismissThermalAlert");
                if (dismissBtn != null) dismissBtn.gameObject.SetActive(false);
                overlayBiosPanel.SetActive(false);
                UI.FeedbackToastUI.Show("BIOS screen closed. Ready to build.", false);
            }
        }

        public void SetScreenStateOff()
        {
            isPoweredOn = false;
            if (screenBackgroundImage != null) screenBackgroundImage.color = Color.black;
            if (biosScreenText != null) biosScreenText.text = "";
            if (monitorObject != null)
            {
                var txtTr = monitorObject.transform.Find("MonitorScreenCanvas/BiosText");
                if (txtTr != null && txtTr.TryGetComponent<TextMeshProUGUI>(out var tmp))
                {
                    tmp.text = "";
                }
            }
            if (overlayBiosPanel != null) overlayBiosPanel.SetActive(false);
        }

        /// <summary>
        /// Validates hardware readiness and cables for boot.
        /// Returns true if system can post, false with error diagnostic and beep code.
        /// </summary>
        public bool ValidateBootReadiness(out string failureReason, out int beepCode)
        {
            failureReason = "";
            beepCode = 0;

            if (BuildSummaryManager.Instance != null)
            {
                BuildSummaryManager.Instance.RefreshBuild();
            }

            var summary = BuildSummaryManager.Instance != null ? BuildSummaryManager.Instance.CurrentSummary : new BuildSummaryInfo();

            // 1. Motherboard check
            if (!summary.hasMotherboard)
            {
                failureReason = "CRITICAL: Motherboard Not Detected!";
                beepCode = 1; // 1 continuous beep
                return false;
            }

            // 2. CPU check
            if (!summary.hasCPU)
            {
                failureReason = "CRITICAL: Processor (CPU) Missing!";
                beepCode = 5; // 5 short beeps
                return false;
            }

            // 3. Socket compatibility check
            var moboSlot = MountSlot.FindSlotForCategory(PCPartCategory.Motherboard);
            var cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            if (moboSlot != null && cpuSlot != null && moboSlot.IsOccupied && cpuSlot.IsOccupied)
            {
                string moboSocket = CompatibilityEngine.GetSocket(moboSlot.InstalledPartTransform.gameObject);
                string cpuSocket = CompatibilityEngine.GetSocket(cpuSlot.InstalledPartTransform.gameObject);
                if (!CompatibilityEngine.ValidateCPUMotherboard(cpuSocket, moboSocket))
                {
                    failureReason = $"CRITICAL: Socket Mismatch (CPU: {cpuSocket} vs Motherboard: {moboSocket})!";
                    beepCode = 5;
                    return false;
                }
            }

            // 4. RAM check
            if (!summary.hasRAM)
            {
                failureReason = "CRITICAL: System Memory (RAM) Missing!";
                beepCode = 3; // 3 short beeps
                return false;
            }

            // 5. Dedicated GPU check (if CPU has no iGPU)
            bool isRyzen5600X = !string.IsNullOrEmpty(summary.cpuName) && (summary.cpuName.Contains("5600X") || summary.cpuName.Contains("5600 x"));
            if (isRyzen5600X && !summary.hasGPU)
            {
                failureReason = "CRITICAL: Dedicated GPU Required (Ryzen 5 5600X lacks iGPU)!";
                beepCode = 2; // 1 long, 2 short beeps
                return false;
            }

            // 6. Power Supply check
            if (!summary.hasPSU || summary.psuRatedWattage <= 0)
            {
                failureReason = "CRITICAL: Power Supply Unit (PSU) Missing!";
                beepCode = 0; // No power
                return false;
            }

            // 7. Interactive Cable Manager check
            if (CableManager.Instance != null && !CableManager.Instance.AllCablesConnected)
            {
                failureReason = $"NO POWER: Power Cables Disconnected ({CableManager.Instance.ConnectedCount}/{CableManager.Instance.TotalCables} connected)!";
                beepCode = 0;
                return false;
            }

            // All valid!
            return true;
        }

        private Coroutine activeBootCoroutine;

        /// <summary>
        /// Invoked when the user clicks the green "POWER ON" button.
        /// </summary>
        public void PowerOnButtonClicked()
        {
            if (isPoweredOn)
            {
                PowerOffSystem();
                return;
            }

            // Enforce rule: PC won't turn on until cable is connected
            bool cablesConnected = CableManager.Instance != null && CableManager.Instance.AllCablesConnected;
            if (!cablesConnected)
            {
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                UI.FeedbackToastUI.Show("Cannot Power On: Power cables disconnected! Connect cables first.", true);
                Debug.LogWarning("[VirtualMonitorBIOS] Power On Blocked: Power cables are disconnected.");
                return;
            }

            if (activeBootCoroutine != null) StopCoroutine(activeBootCoroutine);
            activeBootCoroutine = StartCoroutine(RunInteractiveBootSequence());
        }

        public IEnumerator RunInteractiveBootSequence()
        {
            if (BuildSummaryManager.Instance != null)
            {
                BuildSummaryManager.Instance.RefreshBuild();
            }

            var summary = BuildSummaryManager.Instance != null ? BuildSummaryManager.Instance.CurrentSummary : new BuildSummaryInfo();

            bool hasCPU = summary.hasCPU;
            bool hasRAM = summary.hasRAM;
            bool hasGPU = summary.hasGPU;
            bool hasPSU = summary.hasPSU && summary.psuRatedWattage > 0;
            bool hasCables = CableManager.Instance != null && CableManager.Instance.AreCablesConnected;

            if (!hasCables)
            {
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                UI.FeedbackToastUI.Show("Cannot Power On: Power cables disconnected! Connect cables first.", true);
                yield break;
            }

            // 1. Initial State: Real-world PC boot behavior.
            // Monitor receives NO video signal until POST succeeds. Screen stays completely black/off.
            EnsurePhysicalMonitor();
            EnsureOverlayScreen();
            SetScreenStateOff();
            if (overlayBiosPanel != null) overlayBiosPanel.SetActive(false);

            // 2. Start Motherboard POST Debug LEDs (1.5s amber cycle through CPU -> DRAM -> VGA -> BOOT)
            var debugLEDs = MotherboardDebugLEDs.Instance;
            if (debugLEDs != null)
            {
                debugLEDs.StartCoroutine(debugLEDs.RunPOSTCheck(hasCPU, hasRAM, hasGPU, hasCables && hasPSU));
            }

            // Wait for 1.5s POST cycle
            yield return new WaitForSeconds(1.55f);

            // 3. Check for failures
            string failureReason = "";
            string failedComponent = "";

            // Check Motherboard presence
            if (!summary.hasMotherboard)
            {
                failureReason = "Motherboard Missing / Not Installed!";
                failedComponent = "BOOT";
            }
            else if (!hasCPU)
            {
                failureReason = "Processor (CPU) Missing or Unseated!";
                failedComponent = "CPU";
            }
            else
            {
                // Validate CPU socket compatibility with Motherboard
                var moboSlot = MountSlot.FindSlotForCategory(PCPartCategory.Motherboard);
                var cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
                if (moboSlot != null && cpuSlot != null && moboSlot.IsOccupied && cpuSlot.IsOccupied)
                {
                    string moboSocket = CompatibilityEngine.GetSocket(moboSlot.InstalledPartTransform.gameObject);
                    string cpuSocket = CompatibilityEngine.GetSocket(cpuSlot.InstalledPartTransform.gameObject);
                    if (!CompatibilityEngine.ValidateCPUMotherboard(cpuSocket, moboSocket))
                    {
                        failureReason = $"Socket Incompatibility (CPU: {cpuSocket} vs Motherboard: {moboSocket})!";
                        failedComponent = "CPU";
                    }
                }

                if (string.IsNullOrEmpty(failureReason) && !summary.hasCooler)
                {
                    failureReason = "CPU Cooler / Heatsink Missing! Install a heatsink before powering on.";
                    failedComponent = "CPU";
                }
            }

            if (string.IsNullOrEmpty(failureReason))
            {
                if (!hasRAM)
                {
                    failureReason = "System Memory (RAM) Missing or Unseated!";
                    failedComponent = "DRAM";
                }
                else if (!hasGPU)
                {
                    failureReason = "Dedicated Graphics Card (GPU) Missing (Required for Display Output)!";
                    failedComponent = "VGA";
                }
                else if (!hasPSU)
                {
                    failureReason = "Power Supply Unit (PSU) Missing!";
                    failedComponent = "BOOT";
                }
                else if (!hasCables)
                {
                    int count = CableManager.Instance != null ? CableManager.Instance.ConnectedCount : 0;
                    int total = CableManager.Instance != null ? CableManager.Instance.TotalCables : 3;
                    failureReason = $"Power Cables Disconnected ({count}/{total} Connected)!";
                    failedComponent = "BOOT";
                }
            }

            if (!string.IsNullOrEmpty(failureReason))
            {
                // POST FAILED: In reality, without working CPU/RAM/GPU, the PC cannot output video.
                // The desk monitor and overlay screen remain completely off/black.
                isPoweredOn = false;
                SetScreenStateOff();
                if (overlayBiosPanel != null) overlayBiosPanel.SetActive(false);

                // Stop fan spin
                var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
                foreach (var f in fans)
                {
                    f.PowerOff();
                }

                // Keep case lighting off
                PCSystemLighting.Instance?.PowerOff();

                // Hold failed component's debug LED solid RED
                if (debugLEDs != null)
                {
                    DebugLEDType errorType = DebugLEDType.BOOT;
                    if (failedComponent == "CPU") errorType = DebugLEDType.CPU;
                    else if (failedComponent == "DRAM") errorType = DebugLEDType.DRAM;
                    else if (failedComponent == "VGA") errorType = DebugLEDType.VGA;
                    else if (failedComponent == "BOOT") errorType = DebugLEDType.BOOT;

                    debugLEDs.SetLED(errorType, LEDColorState.Red);
                }

                PlayDiagnosticBeeps(1);
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                Audio.BuildAudioFeedback.Instance?.PlayFanLoop(false);

                // Display single clear error toast outside the screen
                UI.FeedbackToastUI.Show($"Boot Failed: {failureReason} (Check Debug LED [{failedComponent}])", true);
                Debug.LogWarning($"[VirtualMonitorBIOS] Boot Failed: {failureReason}. Monitor remains OFF. Debug LED: {failedComponent}");

                activeBootCoroutine = null;
                yield break;
            }

            // =================================================================
            // 4. POST SUCCESS!
            // =================================================================
            isPoweredOn = true;

            // Turn BOOT LED green
            if (debugLEDs != null)
            {
                debugLEDs.SetLED(DebugLEDType.BOOT, LEDColorState.Green);
            }

            // Play successful POST chime and start airflow hum
            PlaySuccessBootChime();
            Audio.BuildAudioFeedback.Instance?.PlayFanLoop(true);

            // Hardware Animation:
            // Find fan meshes on Casing 5 and installed GPU; spin them smoothly around their forward axis when powered on.
            SpinningFan.SetupAllFansInScene();
            var allFans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in allFans)
            {
                fan.PowerOn();
            }

            // Toggle interior case lighting intensity on power-on
            PCSystemLighting.Instance?.PowerOn();

            // Notify BuildSummaryManager
            BuildSummaryManager.Instance?.PowerOnSystem();

            // Virtual Monitor Display:
            // Displays when powered on:
            // - Processor model detected
            // - RAM capacity & speed detected
            // - GPU model detected
            // - Detected Boot Drives
            // - Simulated Idle Temp (~36°C)
            if (screenBackgroundImage != null) screenBackgroundImage.color = new Color(0.01f, 0.04f, 0.08f, 1f);

            string cpuModel = !string.IsNullOrEmpty(summary.cpuName) ? summary.cpuName : "AMD Ryzen 5 5600X 6-Core Processor";
            string ramDetected = !string.IsNullOrEmpty(summary.ramSpecs) ? summary.ramSpecs : "16GB (2x8GB) DDR4 @ 3200 MHz";
            string gpuModel = !string.IsNullOrEmpty(summary.gpuName) ? summary.gpuName : (summary.hasGPU ? "NVIDIA GeForce RTX 3080 10GB" : "Integrated Graphics");
            string moboModel = !string.IsNullOrEmpty(summary.motherboardName) ? summary.motherboardName : "MSI B450 TOMAHAWK MAX";
            string psuModel = !string.IsNullOrEmpty(summary.psuName) ? summary.psuName : "Power Supply Unit";

            var bootDrives = ModularStorageMount.GetInstalledDrives();
            string bootDrivesSection = "";
            if (bootDrives.Count > 0)
            {
                bootDrivesSection = "► DETECTED BOOT DRIVES:\n";
                for (int i = 0; i < bootDrives.Count; i++)
                {
                    var d = bootDrives[i];
                    bootDrivesSection += $"   • Boot Priority #{i + 1}: {d.driveName} ({d.capacity} • {d.interfaceBus}) [ONLINE]\n";
                }
            }
            else
            {
                string storageModel = !string.IsNullOrEmpty(summary.storageName) ? summary.storageName : "Gen4 M.2 NVMe SSD 1TB";
                bootDrivesSection = $"► STORAGE:       {storageModel} [ONLINE]\n";
            }

            string successLog =
                "UEFI BIOS UTILITY - SYSTEM OVERVIEW (BUILD SUCCESS)\n" +
                "-----------------------------------------------------------------\n" +
                $"► MOTHERBOARD:   {moboModel} (Socket: {summary.socketType})\n" +
                $"► PROCESSOR:     {cpuModel}\n" +
                $"► MEMORY:        {ramDetected} [Dual Channel Active]\n" +
                $"► GRAPHICS:      {gpuModel}\n" +
                bootDrivesSection +
                $"► POWER:         {psuModel} ({summary.psuRatedWattage}W | Draw: {summary.totalEstimatedWattage}W)\n" +
                "-----------------------------------------------------------------\n" +
                $"[✓] POST SUCCESS: System Operating Normally | Fans Active\n" +
                $"SIMULATED THERMALS: CPU Idle Temp: {cpuIdleTemp:F1}°C (~36°C) | GPU Temp: {gpuIdleTemp:F1}°C\n" +
                "Press <DEL> or <F2> to enter UEFI Setup | <F11> Boot Menu";

            if (biosScreenText != null)
            {
                biosScreenText.color = new Color(0.25f, 1.0f, 0.85f, 1f);
                biosScreenText.text = successLog;
            }

            if (overlayBiosText != null)
            {
                overlayBiosText.color = new Color(0.25f, 1.0f, 0.85f, 1f);
                overlayBiosText.text = successLog;
            }
            // Keep overlay panel closed on power on. User can open on-demand via the [BIOS SCREEN] toggle button.
            if (overlayBiosPanel != null)
            {
                overlayBiosPanel.SetActive(false);
            }

            UI.FeedbackToastUI.Show("POST SUCCESS: System Booted. Use [BIOS SCREEN] to inspect UEFI Setup.", false);
            activeBootCoroutine = null;
        }

        public void PowerOffSystem()
        {
            if (activeBootCoroutine != null)
            {
                StopCoroutine(activeBootCoroutine);
                activeBootCoroutine = null;
            }

            isPoweredOn = false;
            SetScreenStateOff();
            Audio.BuildAudioFeedback.Instance?.PlayFanLoop(false);

            // Stop all fans
            var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in fans)
            {
                fan.PowerOff();
            }

            // Turn off lighting
            PCSystemLighting.Instance?.PowerOff();

            // Stop any active benchmark / stress test
            ThermalBenchmarkEngine.Instance?.CancelStressTest();

            // Reset Motherboard LEDs
            MotherboardDebugLEDs.Instance?.ResetLEDs();

            // Notify BuildSummaryManager (guarded against recursion)
            if (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn)
            {
                BuildSummaryManager.Instance.PowerOffSystem();
            }

            UI.FeedbackToastUI.Show("System Powered Off.", false);
        }

        public void DisplayBenchmarkResults(int score, float fps, float cpuTemp, float gpuTemp, float cpuScore, float gpuScore, float efficiency)
        {
            EnsurePhysicalMonitor();
            EnsureOverlayScreen();

            if (screenBackgroundImage != null) screenBackgroundImage.color = new Color(0.01f, 0.08f, 0.05f, 1f);

            string report =
                "=================================================================\n" +
                "               SYSTEM BENCHMARK & STRESS REPORT                  \n" +
                "=================================================================\n\n" +
                $" ► OVERALL BENCHMARK SCORE:    {score} PTS\n" +
                $" ► ESTIMATED GAMING FPS:       {fps:F0} FPS (1440p Ultra)\n" +
                $" ► CPU BENCHMARK SUB-SCORE:    {cpuScore:F0} PTS\n" +
                $" ► GPU BENCHMARK SUB-SCORE:    {gpuScore:F0} PTS\n" +
                $" ► THERMAL EFFICIENCY FACTOR:  {(efficiency * 100f):F0}%\n\n" +
                "THERMAL TELEMETRY UNDER MAXIMUM LOAD:\n" +
                $" ► CPU PEAK TEMPERATURE:       {cpuTemp:F1}°C {(cpuTemp > 85f ? "[HOT]" : "[OPTIMAL]")}\n" +
                $" ► GPU PEAK TEMPERATURE:       {gpuTemp:F1}°C {(gpuTemp > 80f ? "[WARM]" : "[COOL]")}\n" +
                $" ► COOLING DISSIPATION:        {(cpuTemp < 80f ? "EXCELLENT AIRFLOW" : "ACCEPTABLE")}\n\n" +
                "STATUS: BENCHMARK COMPLETED SUCCESSFULLY • HARDWARE STABLE";

            if (biosScreenText != null)
            {
                biosScreenText.color = new Color(0.3f, 1.0f, 0.5f, 1f);
                biosScreenText.text = report;
            }

            if (overlayBiosText != null)
            {
                overlayBiosText.color = new Color(0.3f, 1.0f, 0.5f, 1f);
                overlayBiosText.text = report;
            }
        }

        public void DisplayThermalShutdownAlert(float cpuTemp)
        {
            isPoweredOn = false;
            EnsurePhysicalMonitor();
            EnsureOverlayScreen();

            if (screenBackgroundImage != null) screenBackgroundImage.color = new Color(0.20f, 0.02f, 0.02f, 1f);

            string alert =
                "=================================================================\n" +
                "       CRITICAL ALERT: THERMAL PROTECTION SHUTDOWN TRIPPED       \n" +
                "=================================================================\n\n" +
                $"[!] EMERGENCY HARDWARE SHUTDOWN: CPU Overheated ({cpuTemp:F1}°C > 95°C)!\n\n" +
                "FAILURE ANALYSIS:\n" +
                " ► CPU temperature exceeded thermal threshold of 95.0°C.\n" +
                " ► Insufficient heat dissipation detected.\n" +
                " ► Ensure a CPU Heatsink / Cooler is securely mounted with thermal paste.\n" +
                " ► Verify case intake and exhaust fans are connected and spinning.\n\n" +
                "PC POWERED OFF FOR HARDWARE PROTECTION. COOL DOWN BEFORE REBOOT.";

            if (biosScreenText != null)
            {
                biosScreenText.color = new Color(1.0f, 0.2f, 0.2f, 1f);
                biosScreenText.text = alert;
            }

            // Keep modal overlay closed so the user can immediately inspect/fix the PC in the live scene
            if (overlayBiosPanel != null)
            {
                overlayBiosPanel.SetActive(false);
            }
        }

        private void EnsureThermalDismissButton()
        {
            if (overlayBiosPanel == null) return;
            var existingBtn = overlayBiosPanel.transform.Find("Btn_DismissThermalAlert");
            if (existingBtn != null)
            {
                existingBtn.gameObject.SetActive(true);
                return;
            }

            var btnGo = new GameObject("Btn_DismissThermalAlert");
            btnGo.transform.SetParent(overlayBiosPanel.transform, false);
            var rt = btnGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.2f, 0.03f);
            rt.anchorMax = new Vector2(0.8f, 0.12f);
            rt.sizeDelta = Vector2.zero;

            var img = btnGo.AddComponent<Image>();
            img.color = new Color(0.85f, 0.15f, 0.15f, 1f);
            img.raycastTarget = true;

            var btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() =>
            {
                CloseOverlayScreen();
                btnGo.SetActive(false);
            });

            var txtGo = new GameObject("Text");
            txtGo.transform.SetParent(btnGo.transform, false);
            var txtRt = txtGo.AddComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.sizeDelta = Vector2.zero;

            var txt = txtGo.AddComponent<TextMeshProUGUI>();
            txt.text = "DISMISS ALERT & RETURN TO WORKBENCH";
            txt.fontSize = 13f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = Color.white;
            txt.raycastTarget = false;
        }

        public bool ToggleOverlayScreen()
        {
            if (!isPoweredOn)
            {
                UI.FeedbackToastUI.Show("No Video Signal: PC is not powered on or failed POST.", true);
                return false;
            }

            EnsureOverlayScreen();
            if (overlayBiosPanel != null)
            {
                bool active = !overlayBiosPanel.activeSelf;
                overlayBiosPanel.SetActive(active);
                if (active)
                {
                    BIOSFirmwareUI.Instance?.BuildInteractiveUI();
                    BIOSFirmwareUI.Instance?.RefreshTabDisplay();
                    UI.FeedbackToastUI.Show("BIOS screen opened.", false);
                }
                else
                {
                    UI.FeedbackToastUI.Show("BIOS screen closed.", false);
                }
                return active;
            }
            return false;
        }

        public bool IsOverlayScreenOpen => overlayBiosPanel != null && overlayBiosPanel.activeSelf;

        #region Procedural Audio Synthesis

        public void PlayDiagnosticBeeps(int beepCount)
        {
            if (audioSource == null) return;

            int sampleRate = 44100;
            float beepDuration = 0.12f;
            float pauseDuration = 0.10f;

            if (beepCount <= 0)
            {
                // Click failure sound
                PlayToneBurst(200f, 0.08f);
                return;
            }

            float totalDuration = beepCount * (beepDuration + pauseDuration);
            int totalSamples = Mathf.FloorToInt(sampleRate * totalDuration);
            float[] data = new float[totalSamples];

            for (int b = 0; b < beepCount; b++)
            {
                int startSample = Mathf.FloorToInt(b * (beepDuration + pauseDuration) * sampleRate);
                int beepSamples = Mathf.FloorToInt(beepDuration * sampleRate);

                for (int i = 0; i < beepSamples; i++)
                {
                    int index = startSample + i;
                    if (index < totalSamples)
                    {
                        // 880Hz Motherboard Buzzer Square-Sine Tone
                        float t = (float)i / sampleRate;
                        float val = Mathf.Sin(2f * Mathf.PI * 880f * t);
                        data[index] = (val > 0f ? 0.35f : -0.35f);
                    }
                }
            }

            var clip = AudioClip.Create("DiagnosticBeeps", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            audioSource.PlayOneShot(clip, 0.8f);
        }

        public void PlayToneBurst(float freq, float duration)
        {
            if (audioSource == null) return;
            int sampleRate = 44100;
            int samples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * (1f - (float)i / samples) * 0.4f;
            }
            var clip = AudioClip.Create("ToneBurst", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            audioSource.PlayOneShot(clip, 0.7f);
        }

        public void PlaySuccessBootChime()
        {
            if (audioSource == null) return;

            int sampleRate = 44100;
            float duration = 0.6f;
            int samples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[samples];

            // Harmonic chord: C5 (523Hz) + E5 (659Hz) + G5 (784Hz)
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float decay = 1f - (float)i / samples;
                float c = Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.25f;
                float e = Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.25f;
                float g = Mathf.Sin(2f * Mathf.PI * 783.99f * t) * 0.25f;
                data[i] = (c + e + g) * decay;
            }

            var clip = AudioClip.Create("POSTSuccessChime", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            audioSource.PlayOneShot(clip, 0.8f);
        }

        #endregion
    }
}

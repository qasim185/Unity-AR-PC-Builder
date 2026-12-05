using System;
using System.Collections.Generic;
using UnityEngine;
using Building;
using UI;

namespace Core
{
    [System.Serializable]
    public class BuildSummaryInfo
    {
        public string motherboardName;
        public string cpuName;
        public string gpuName;
        public string ramName;
        public string psuName;
        public string storageName;
        public string coolerName;

        public string socketType;
        public string ramSpecs;

        public int baseBoardWattage;
        public int cpuWattage;
        public int gpuWattage;
        public int auxiliaryWattage; // RAM + Storage + Fans
        public int totalEstimatedWattage;
        public int psuRatedWattage;

        public bool hasMotherboard;
        public bool hasCPU;
        public bool hasGPU;
        public bool hasRAM;
        public bool hasStorage;
        public bool hasPSU;
        public bool hasCooler;

        public float PowerUsageRatio => psuRatedWattage > 0 ? (float)totalEstimatedWattage / psuRatedWattage : 0f;
        public bool IsOverBudget => psuRatedWattage > 0 && totalEstimatedWattage > psuRatedWattage;
    }

    public class BuildSummaryManager : MonoBehaviour
    {
        private static BuildSummaryManager _instance;
        public static BuildSummaryManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<BuildSummaryManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("BuildSummaryManager");
                        _instance = go.AddComponent<BuildSummaryManager>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        public static event Action<BuildSummaryInfo> OnBuildSummaryChanged;
        public static event Action<bool> OnPowerStateChanged;

        [Header("Runtime State")]
        [SerializeField] private BuildSummaryInfo currentSummary = new BuildSummaryInfo();
        [SerializeField] private bool isPoweredOn = false;

        public BuildSummaryInfo CurrentSummary => currentSummary;
        public bool IsPoweredOn => isPoweredOn;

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
            RefreshBuild();
        }

        /// <summary>
        /// Inspects all mount slots in the scene, calculates power draw, and notifies subscribers.
        /// </summary>
        public void RefreshBuild()
        {
            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);

            var info = new BuildSummaryInfo();
            info.socketType = "None";
            info.ramSpecs = "None";

            GameObject moboPart = null;
            GameObject cpuPart = null;
            GameObject gpuPart = null;
            GameObject ramPart = null;
            GameObject psuPart = null;
            GameObject storagePart = null;
            GameObject coolerPart = null;

            foreach (var slot in slots)
            {
                if (!slot.IsOccupied || slot.InstalledPartTransform == null) continue;

                var partGo = slot.InstalledPartTransform.gameObject;
                switch (slot.slotCategory)
                {
                    case PCPartCategory.Motherboard:
                        moboPart = partGo;
                        info.hasMotherboard = true;
                        info.motherboardName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                    case PCPartCategory.CPU:
                        cpuPart = partGo;
                        info.hasCPU = true;
                        info.cpuName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                    case PCPartCategory.GPU:
                        gpuPart = partGo;
                        info.hasGPU = true;
                        info.gpuName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                    case PCPartCategory.RAM:
                        ramPart = partGo;
                        info.hasRAM = true;
                        info.ramName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                    case PCPartCategory.PSU:
                        psuPart = partGo;
                        info.hasPSU = true;
                        info.psuName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                    case PCPartCategory.Storage:
                        storagePart = partGo;
                        info.hasStorage = true;
                        info.storageName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                    case PCPartCategory.Cooler:
                        coolerPart = partGo;
                        info.hasCooler = true;
                        info.coolerName = CompatibilityEngine.GetPartDisplayName(partGo);
                        break;
                }
            }

            // 1. Socket Resolution
            if (moboPart != null)
            {
                info.socketType = CompatibilityEngine.GetSocket(moboPart);
            }
            else if (cpuPart != null)
            {
                info.socketType = CompatibilityEngine.GetSocket(cpuPart);
            }

            // 2. RAM Specs Resolution
            if (ramPart != null)
            {
                info.ramSpecs = ResolveRAMInfo(info.ramName);
            }

            // 3. Power Calculations
            // Base board draw: ~50W if Motherboard is present
            info.baseBoardWattage = info.hasMotherboard ? 50 : 0;

            // CPU TDP
            if (cpuPart != null)
            {
                info.cpuWattage = CompatibilityEngine.GetWattage(cpuPart);
                if (info.cpuWattage <= 0) info.cpuWattage = 65; // fallback
            }

            // GPU Wattage
            if (gpuPart != null)
            {
                info.gpuWattage = CompatibilityEngine.GetWattage(gpuPart);
                if (info.gpuWattage <= 0) info.gpuWattage = 200; // fallback
            }

            // Auxiliary draw (Fans + RAM + Storage ~20W)
            if (info.hasRAM || info.hasStorage || info.hasCooler)
            {
                info.auxiliaryWattage = 20;
            }

            // Sum of all draws
            info.totalEstimatedWattage = info.baseBoardWattage + info.cpuWattage + info.gpuWattage + info.auxiliaryWattage;

            // PSU Rated Capacity
            if (psuPart != null)
            {
                info.psuRatedWattage = CompatibilityEngine.GetWattage(psuPart);
                if (info.psuRatedWattage <= 0)
                {
                    // Check if name contains 500 or 1000
                    if (info.psuName.Contains("1000")) info.psuRatedWattage = 1000;
                    else info.psuRatedWattage = 500;
                }
            }
            else
            {
                info.psuRatedWattage = 0;
            }

            currentSummary = info;
            OnBuildSummaryChanged?.Invoke(info);
            UI.BuildSummaryUI.Instance?.UpdateUI(info);
        }

        private string ResolveRAMInfo(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "DDR4";
            if (rawName.IndexOf("Gradient", StringComparison.OrdinalIgnoreCase) >= 0 || rawName.Contains("32GB"))
            {
                return "32GB DDR4";
            }
            if (rawName.IndexOf("Standard", StringComparison.OrdinalIgnoreCase) >= 0 || rawName.Contains("8GB"))
            {
                return "8GB DDR4";
            }
            return "16GB DDR4";
        }

        /// <summary>
        /// Validates if the PC build is complete and sufficient power is provided to boot.
        /// </summary>
        public bool ValidateBoot(out string failureReason)
        {
            failureReason = "";
            RefreshBuild();

            // 1. Motherboard check
            if (!currentSummary.hasMotherboard)
            {
                failureReason = "No Motherboard installed!";
                return false;
            }

            // 2. CPU check
            if (!currentSummary.hasCPU)
            {
                failureReason = "No Processor installed!";
                return false;
            }

            // 3. Socket compatibility verification
            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            MountSlot moboSlot = null, cpuSlot = null;
            foreach (var s in slots)
            {
                if (s.slotCategory == PCPartCategory.Motherboard) moboSlot = s;
                if (s.slotCategory == PCPartCategory.CPU) cpuSlot = s;
            }

            if (moboSlot != null && cpuSlot != null && moboSlot.IsOccupied && cpuSlot.IsOccupied)
            {
                string moboSocket = CompatibilityEngine.GetSocket(moboSlot.InstalledPartTransform.gameObject);
                string cpuSocket = CompatibilityEngine.GetSocket(cpuSlot.InstalledPartTransform.gameObject);
                if (!CompatibilityEngine.ValidateCPUMotherboard(cpuSocket, moboSocket))
                {
                    failureReason = $"Incompatible Socket ({cpuSocket} != {moboSocket})!";
                    return false;
                }
            }

            // 3b. CPU Cooler / Heatsink check (PC will not turn on without a heatsink)
            if (!currentSummary.hasCooler)
            {
                failureReason = "No CPU Cooler / Heatsink installed! Install a heatsink first.";
                return false;
            }

            // 4. RAM check
            if (!currentSummary.hasRAM)
            {
                failureReason = "No RAM installed!";
                return false;
            }

            // 5. Storage check
            if (!currentSummary.hasStorage)
            {
                failureReason = "No Storage drive installed!";
                return false;
            }

            // 6. Graphics check: if CPU lacks integrated graphics, dedicated GPU is required
            bool cpuHasIGPU = CheckCPUHasIGPU(currentSummary.cpuName);
            if (!cpuHasIGPU && !currentSummary.hasGPU)
            {
                failureReason = $"Dedicated GPU required ({currentSummary.cpuName} has no integrated graphics)!";
                return false;
            }

            // 7. Power Supply check
            if (!currentSummary.hasPSU || currentSummary.psuRatedWattage <= 0)
            {
                failureReason = "No Power Supply (PSU) installed!";
                return false;
            }

            // 8. Power sufficiency check
            if (currentSummary.totalEstimatedWattage > currentSummary.psuRatedWattage)
            {
                failureReason = $"Over wattage! (Draw: {currentSummary.totalEstimatedWattage}W > PSU: {currentSummary.psuRatedWattage}W)";
                return false;
            }

            // 9. Power cables check: PC won't turn on until cables are connected
            if (Building.CableManager.Instance != null && !Building.CableManager.Instance.AllCablesConnected)
            {
                failureReason = "Power cables disconnected! Connect cables first.";
                return false;
            }

            return true;
        }

        private bool CheckCPUHasIGPU(string cpuName)
        {
            if (string.IsNullOrEmpty(cpuName)) return false;
            string lower = cpuName.ToLowerInvariant();
            // Ryzen 5 5600X has NO integrated graphics (requires GPU)
            if (lower.Contains("5600x") || lower.Contains("5600 x")) return false;

            // Ryzen 7000 / 7600 has RDNA2 iGPU, Core i9 / i5-661 / Celeron have Intel HD Graphics
            return true;
        }

        /// <summary>
        /// Attempts to power on and boot the PC, displaying appropriate UI toast feedback.
        /// </summary>
        public bool TestBoot()
        {
            if (ValidateBoot(out string failureReason))
            {
                PowerOnSystem();
                Debug.Log("[BuildSummaryManager] Boot Successful! Power: " + currentSummary.totalEstimatedWattage + "W / " + currentSummary.psuRatedWattage + "W");
                return true;
            }
            else
            {
                PCBootAudio.Instance?.PlayErrorSound();
                FeedbackToastUI.Show("Boot Failed: " + failureReason, true);
                Debug.LogWarning("[BuildSummaryManager] Boot Failed: " + failureReason);
                return false;
            }
        }

        /// <summary>
        /// Powers on the PC, spins all fans, turns on chassis lighting, and plays boot audio.
        /// </summary>
        public void PowerOnSystem()
        {
            RefreshBuild();

            // Block power on if CPU Cooler / Heatsink is not installed
            if (!currentSummary.hasCooler)
            {
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                FeedbackToastUI.Show("Cannot Power On: No CPU Cooler / Heatsink installed!", true);
                Debug.LogWarning("[BuildSummaryManager] Power On Blocked: No CPU Cooler / Heatsink installed.");
                return;
            }

            // Block power on if cables are not connected
            if (Building.CableManager.Instance != null && !Building.CableManager.Instance.AllCablesConnected)
            {
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                FeedbackToastUI.Show("Cannot Power On: Power cables disconnected! Connect cables first.", true);
                Debug.LogWarning("[BuildSummaryManager] Power On Blocked: Power cables are disconnected.");
                return;
            }

            isPoweredOn = true;

            // 1. Ensure all installed fans/coolers/GPUs have SpinningFan components and power them on
            SpinningFan.SetupAllFansInScene();
            var allFans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in allFans)
            {
                fan.PowerOn();
            }

            // 2. Activate dynamic system lighting & RGB Controller
            PCSystemLighting.Instance?.PowerOn();
            Building.RGBLightingController.Instance?.OnPowerStateChanged(true);
            Building.ThermalBenchmarkEngine.Instance?.OnPowerStateChanged(true);

            // 3. Play procedural boot audio (relay click + POST beep) & start airflow acoustic loop
            PCBootAudio.Instance?.PlayBootSound();
            Audio.BuildAudioFeedback.Instance?.PlayFanLoop(true);

            // 4. UI Toast and event notification
            FeedbackToastUI.Show("System Boot Successful! PC is running.", false);
            OnPowerStateChanged?.Invoke(true);
        }

        /// <summary>
        /// Shuts down the PC, decelerates all fans to zero, turns off chassis lighting, and plays shutdown audio.
        /// </summary>
        public void PowerOffSystem()
        {
            if (!isPoweredOn)
            {
                // Still ensure benchmark is stopped even if already flagged off
                Building.ThermalBenchmarkEngine.Instance?.OnPowerStateChanged(false);
                return;
            }

            isPoweredOn = false;

            // 1. Decelerate all fans
            var allFans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in allFans)
            {
                fan.PowerOff();
            }

            // 2. Turn off system lighting, RGB Controller, and thermal benchmark
            PCSystemLighting.Instance?.PowerOff();
            Building.RGBLightingController.Instance?.OnPowerStateChanged(false);
            Building.ThermalBenchmarkEngine.Instance?.OnPowerStateChanged(false);

            // 3. Play shutdown relay click & stop airflow acoustic loop
            PCBootAudio.Instance?.PlayShutdownSound();
            Audio.BuildAudioFeedback.Instance?.PlayFanLoop(false);

            // 4. Keep VirtualMonitorBIOS synchronized without recursion
            if (Building.VirtualMonitorBIOS.Instance != null && Building.VirtualMonitorBIOS.Instance.IsPoweredOn)
            {
                Building.VirtualMonitorBIOS.Instance.PowerOffSystem();
            }

            // 5. UI Toast and event notification
            FeedbackToastUI.Show("System Powered Off.", false);
            OnPowerStateChanged?.Invoke(false);
            Debug.Log("[BuildSummaryManager] System Powered Off.");
        }

        /// <summary>
        /// Toggles between Power On and Power Off states.
        /// </summary>
        public void TogglePower()
        {
            if (isPoweredOn)
            {
                PowerOffSystem();
            }
            else
            {
                TestBoot();
            }
        }
    }
}

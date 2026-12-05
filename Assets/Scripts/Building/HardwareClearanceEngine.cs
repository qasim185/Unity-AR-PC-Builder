using System;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    /// <summary>
    /// Evaluates physical hardware dimensions and spatial clearances inside the chassis.
    /// Validates GPU length vs chassis clearance and RAM heat-spreader height vs CPU air cooler clearance.
    /// </summary>
    public class HardwareClearanceEngine : MonoBehaviour
    {
        private static HardwareClearanceEngine _instance;
        public static HardwareClearanceEngine Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<HardwareClearanceEngine>();
                    if (_instance == null)
                    {
                        var go = new GameObject("HardwareClearanceEngine");
                        _instance = go.AddComponent<HardwareClearanceEngine>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Default Thresholds (mm)")]
        [SerializeField] private float defaultMaxCaseGPULengthMm = 325f; // Standard mid-tower default
        [SerializeField] private float defaultGPULengthMm = 240f;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        #region Core Required Clearance Checks

        /// <summary>
        /// Validates GPU physical length against chassis interior mounting clearance.
        /// If GPU length > case clearance, returns false.
        /// </summary>
        public bool CheckGPUClearance(float gpuLengthMm, float maxCaseLengthMm)
        {
            return gpuLengthMm <= maxCaseLengthMm;
        }

        /// <summary>
        /// Validates RAM height against CPU cooler form factor.
        /// Large dual-tower air heatsinks overhang the motherboard DIMM slots and conflict with tall RGB RAM heat spreaders.
        /// Low-profile RAM or AIO Liquid Coolers have 100% zero clearance conflict.
        /// </summary>
        public bool CheckRAMCoolerClearance(bool isTallRAM, bool isDualTowerAirCooler)
        {
            if (isTallRAM && isDualTowerAirCooler)
            {
                return false;
            }
            return true;
        }

        #endregion

        #region Staged Part Validation

        /// <summary>
        /// Validates physical clearance for any part currently staged at the staging bay.
        /// Returns false with specific failure reason if a clearance collision is detected.
        /// </summary>
        public bool ValidateStagedPartClearance(GameObject stagedPart, PCPartCategory category, out string failureReason)
        {
            failureReason = "";
            if (stagedPart == null) return true;

            string partName = stagedPart.name;
            var meta = stagedPart.GetComponent<Core.PartMetadata>();
            if (meta != null && !string.IsNullOrEmpty(meta.partName))
            {
                partName = meta.partName;
            }

            // 1. GPU Clearance Check
            if (category == PCPartCategory.GPU)
            {
                float gpuLength = GetGPULengthMm(partName);
                float caseClearance = GetCurrentCaseMaxGPULengthMm();

                if (!CheckGPUClearance(gpuLength, caseClearance))
                {
                    failureReason = $"GPU too long for this chassis! (GPU: {gpuLength:F0}mm > Chassis Max: {caseClearance:F0}mm)";
                    return false;
                }
            }

            // 2. Cooler Clearance Check vs Installed RAM
            if (category == PCPartCategory.Cooler || category == PCPartCategory.Cooling)
            {
                bool isDualTower = IsDualTowerAirCooler(partName);
                if (isDualTower)
                {
                    string installedRAM = GetInstalledRAMName();
                    if (!string.IsNullOrEmpty(installedRAM) && IsTallRAM(installedRAM))
                    {
                        failureReason = "Cooler conflicts with tall RAM heat spreaders! Use low-profile RAM or Liquid Cooler.";
                        return false;
                    }
                }
            }

            // 3. RAM Clearance Check vs Installed Cooler
            if (category == PCPartCategory.RAM)
            {
                bool isTall = IsTallRAM(partName);
                if (isTall)
                {
                    string installedCooler = GetInstalledCoolerName();
                    if (!string.IsNullOrEmpty(installedCooler) && IsDualTowerAirCooler(installedCooler))
                    {
                        failureReason = "Cooler conflicts with tall RAM heat spreaders! Use low-profile RAM or Liquid Cooler.";
                        return false;
                    }
                }
            }

            return true;
        }

        #endregion

        #region Hardware Specification Database & Helpers

        /// <summary>
        /// Retrieves physical GPU length in millimeters based on model name or bounds.
        /// </summary>
        public float GetGPULengthMm(string gpuName)
        {
            if (string.IsNullOrEmpty(gpuName)) return defaultGPULengthMm;
            string l = gpuName.ToLowerInvariant();

            // Flagship Triple Fan
            if (l.Contains("3080")) return 320f;
            // High-End Vega
            if (l.Contains("vega")) return 280f;
            // Mainstream Dual Fan
            if (l.Contains("3060")) return 242f;
            if (l.Contains("580")) return 240f;
            // Compact & Low Profile
            if (l.Contains("750")) return 150f;
            if (l.Contains("r7")) return 145f;

            return defaultGPULengthMm;
        }

        /// <summary>
        /// Retrieves maximum GPU clearance in millimeters for the currently active chassis.
        /// </summary>
        public float GetCurrentCaseMaxGPULengthMm()
        {
            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            string caseName = activeCasing != null ? activeCasing.name : "";
            return GetCaseMaxGPULengthMm(caseName);
        }

        /// <summary>
        /// Maps chassis models to their maximum allowable internal GPU clearance in millimeters.
        /// </summary>
        public float GetCaseMaxGPULengthMm(string caseName)
        {
            if (string.IsNullOrEmpty(caseName)) return defaultMaxCaseGPULengthMm;
            string l = caseName.ToLowerInvariant();

            // Compact Micro-ATX cases with restricted front clearance
            if (l.Contains("casing 2") || l.Contains("mini tower")) return 250f;

            // Full Tower & Showcase Chassis
            if (l.Contains("casing 9") || l.Contains("workstation")) return 380f;
            if (l.Contains("casing 6") || l.Contains("open frame")) return 360f;

            // Standard Mid Towers
            if (l.Contains("casing 10")) return 340f;
            if (l.Contains("casing 1")) return 340f;
            if (l.Contains("casing 5")) return 325f; // Casing 5 accepts up to 325mm

            return defaultMaxCaseGPULengthMm;
        }

        /// <summary>
        /// Determines whether a RAM module has tall RGB heat spreaders (>44mm height) that overhang DIMM slots.
        /// </summary>
        public bool IsTallRAM(string ramName)
        {
            if (string.IsNullOrEmpty(ramName)) return false;
            string l = ramName.ToLowerInvariant();

            // Gradient RGB DDR4 has tall, thick RGB diffuser bars
            if (l.Contains("gradient") || l.Contains("rgb ddr4")) return true;

            // Standard low-profile or standard height RAM
            return false;
        }

        /// <summary>
        /// Determines whether a CPU heatsink is a bulky dual-tower air cooler that encroaches on DIMM slot height.
        /// </summary>
        public bool IsDualTowerAirCooler(string coolerName)
        {
            if (string.IsNullOrEmpty(coolerName)) return false;
            string l = coolerName.ToLowerInvariant();

            // Simple Heatsink is modeled as a massive twin-tower air heatsink
            if (l.Contains("simple heatsink") || l.Contains("tower")) return true;

            // Liquid AIO coolers and compact AMD Wraith coolers have zero DIMM interference
            return false;
        }

        private string GetInstalledRAMName()
        {
            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in slots)
            {
                if (slot.slotCategory == PCPartCategory.RAM && slot.IsOccupied && slot.InstalledPartTransform != null)
                {
                    return slot.InstalledPartTransform.name;
                }
            }
            return "";
        }

        private string GetInstalledCoolerName()
        {
            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in slots)
            {
                if ((slot.slotCategory == PCPartCategory.Cooler || slot.slotCategory == PCPartCategory.Cooling) &&
                    slot.IsOccupied && slot.InstalledPartTransform != null)
                {
                    return slot.InstalledPartTransform.name;
                }
            }
            return "";
        }

        #endregion
    }
}

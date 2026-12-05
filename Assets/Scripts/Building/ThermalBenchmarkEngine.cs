using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    /// <summary>
    /// Thermal & Benchmark Simulator:
    /// Simulates dynamic CPU and GPU thermal dissipation, fan airflow cooling, and benchmark stress testing.
    /// Provides thermal throttling protection (triggers shutdown if cpuTemp > 95°C) and outputs FPS & score metrics.
    /// </summary>
    public class ThermalBenchmarkEngine : MonoBehaviour
    {
        private static ThermalBenchmarkEngine _instance;
        public static ThermalBenchmarkEngine Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<ThermalBenchmarkEngine>();
                    if (_instance == null)
                    {
                        var go = new GameObject("ThermalBenchmarkEngine");
                        _instance = go.AddComponent<ThermalBenchmarkEngine>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Thermal State")]
        public float cpuTemp = 35f;
        public float gpuTemp = 32f;
        public bool isStressTesting = false;

        [Header("Environmental Parameters")]
        public float ambientBaseTemp = 25f;
        public float maxSafeTemp = 95f;

        [Header("Stress Test / Benchmark State")]
        public float stressTestTimer = 0f;
        public float stressTestDuration = 10f;
        public float currentCpuLoad = 5f; // % load
        public float currentGpuLoad = 3f; // % load
        public int lastBenchmarkScore = 0;
        public float lastFpsEstimate = 0f;
        public bool hasCompletedStableStressTest = false;

        [Header("Audio")]
        [SerializeField] private AudioSource fanNoiseAudioSource;
        private AudioClip fanHumClip;

        private bool thermalShutdownTriggered = false;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            EnsureFanAudioSource();
        }

        private void Start()
        {
            cpuTemp = 35f;
            gpuTemp = 32f;
        }

        private void Update()
        {
            bool isPowered = BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn;

            if (!isPowered)
            {
                // When powered off, cool smoothly and quickly to ambient (25°C)
                cpuTemp = Mathf.MoveTowards(cpuTemp, ambientBaseTemp, 18.0f * Time.deltaTime);
                gpuTemp = Mathf.MoveTowards(gpuTemp, ambientBaseTemp, 18.0f * Time.deltaTime);
                currentCpuLoad = 0f;
                currentGpuLoad = 0f;
                if (isStressTesting)
                {
                    CancelStressTest();
                }
                UpdateFanNoise(0f, 1f);
                return;
            }

            // =================================================================
            // 1. THERMAL EQUILIBRIUM CALCULATION
            // =================================================================
            var summary = BuildSummaryManager.Instance != null ? BuildSummaryManager.Instance.CurrentSummary : new BuildSummaryInfo();
            float cpuWattage = summary.hasCPU ? (summary.cpuWattage > 0 ? summary.cpuWattage : 65f) : 0f;
            float gpuWattage = summary.hasGPU ? (summary.gpuWattage > 0 ? summary.gpuWattage : 220f) : 0f;

            bool hasCooler = summary.hasCooler;
            int fanCount = CountInstalledFans();
            bool isPanelOpen = CasePanelController.Instance != null && CasePanelController.Instance.IsPanelOpen;

            // Prompt formulas:
            // Heat generation = Base draw + (isStressTesting ? (CPU_Wattage * 0.18f + GPU_Wattage * 0.15f) : 10f)
            float baseDraw = 10f;
            float heatGeneration = baseDraw + (isStressTesting ? (cpuWattage * 0.18f + gpuWattage * 0.15f) : 10f);

            // Cooling power = (HasCooler ? 35f : 15f) + (FanCount * 4f) + (IsPanelOpen ? 5f : 0f)
            float coolingPower = (hasCooler ? 35f : 15f) + (fanCount * 4f) + (isPanelOpen ? 5f : 0f);

            // Thermal Paste Impact:
            // Check if thermal paste has been applied to CPU
            bool isPasteApplied = ThermalPasteManager.Instance != null && ThermalPasteManager.Instance.IsPasteApplied;
            // Severe thermal penalty (+55°C delta) on stress test causing quick throttle & shutdown; mild realistic delta (+10°C) in idle
            float pasteThermalPenalty = isPasteApplied ? 0f : (isStressTesting ? 55f : 10f);

            // Fan Profile Adjustments from BIOS Firmware:
            float fanTempOffset = 0f;
            float fanPitchFactor = 1.0f;
            if (BIOSFirmwareUI.Instance != null)
            {
                switch (BIOSFirmwareUI.Instance.CurrentFanProfile)
                {
                    case FanProfileMode.Quiet:
                        fanTempOffset = 2.0f;
                        fanPitchFactor = 0.82f;
                        break;
                    case FanProfileMode.Standard:
                        fanTempOffset = 0f;
                        fanPitchFactor = 1.0f;
                        break;
                    case FanProfileMode.FullSpeed:
                        fanTempOffset = -5.0f; // Lowers simulated equilibrium temperatures by 3°C - 6°C
                        fanPitchFactor = 1.45f;
                        break;
                }
            }

            // Equilibrium temperatures:
            // If hasCooler is false (no heatsink installed), cooling power is only 2f + fans,
            // so cpuTemp climbs well beyond 95°C, triggering thermal protection!
            float cpuHeat = isStressTesting ? (cpuWattage * 0.22f + 15f) : (cpuWattage * 0.05f + 5f);
            float gpuHeat = isStressTesting ? (gpuWattage * 0.18f + 15f) : (gpuWattage * 0.04f + 5f);

            float targetCpuTemp = ambientBaseTemp + (cpuHeat / Mathf.Max(coolingPower, 1f)) * 42f + pasteThermalPenalty + fanTempOffset;
            float targetGpuTemp = ambientBaseTemp + (gpuHeat / Mathf.Max(coolingPower, 2f)) * 38f + fanTempOffset;

            // System 3: Each installed active fan reduces equilibrium temperatures under load by 4°C
            if (isStressTesting && fanCount > 0)
            {
                float fanLoadReduction = fanCount * 4.0f;
                targetCpuTemp = Mathf.Max(ambientBaseTemp + 5f, targetCpuTemp - fanLoadReduction);
                targetGpuTemp = Mathf.Max(ambientBaseTemp + 5f, targetGpuTemp - fanLoadReduction);
            }

            // Smooth lerp towards equilibrium
            float lerpRate = isStressTesting ? 2.5f : 1.0f;
            cpuTemp = Mathf.MoveTowards(cpuTemp, targetCpuTemp, lerpRate * Time.deltaTime * (Mathf.Abs(targetCpuTemp - cpuTemp) * 0.3f + 1f));
            gpuTemp = Mathf.MoveTowards(gpuTemp, targetGpuTemp, lerpRate * Time.deltaTime * (Mathf.Abs(targetGpuTemp - gpuTemp) * 0.3f + 1f));

            // Small dynamic fluctuation for realism
            float jitter = Mathf.Sin(Time.time * 2f) * 0.2f;
            cpuTemp += jitter * Time.deltaTime;

            // =================================================================
            // 2. THERMAL THROTTLING & EMERGENCY SHUTDOWN
            // =================================================================
            // "Thermal Throttling: If cpuTemp > 95°C, trigger emergency thermal shutdown, cut power, and display 'THERMAL PROTECTION TRIPPED: CPU Overheated'."
            if (cpuTemp > maxSafeTemp && !thermalShutdownTriggered)
            {
                thermalShutdownTriggered = true;
                TriggerEmergencyThermalShutdown();
                return;
            }

            // =================================================================
            // 3. STRESS TEST / BENCHMARK TIMER
            // =================================================================
            if (isStressTesting)
            {
                currentCpuLoad = 100f;
                currentGpuLoad = 100f;
                UpdateFanNoise(0.7f, 1.55f * fanPitchFactor);

                stressTestTimer -= Time.deltaTime;
                if (stressTestTimer <= 0f)
                {
                    CompleteStressTest(summary, cpuWattage, gpuWattage);
                }
            }
            else
            {
                currentCpuLoad = Mathf.MoveTowards(currentCpuLoad, 5f, 50f * Time.deltaTime);
                currentGpuLoad = Mathf.MoveTowards(currentGpuLoad, 3f, 50f * Time.deltaTime);
                UpdateFanNoise(0.25f, 1.0f * fanPitchFactor);
            }
        }

        private int CountInstalledFans()
        {
            return CaseFanMount.CountActiveFans();
        }

        /// <summary>
        /// Runs a live CPU/GPU benchmark stress test for the specified duration (default 10 seconds).
        /// </summary>
        public void RunStressTest(float duration = 10f)
        {
            bool isPowered = BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn;
            if (!isPowered)
            {
                UI.FeedbackToastUI.Show("Cannot Benchmark: System is Powered Off! Click Power On first.", true);
                return;
            }

            isStressTesting = true;
            stressTestDuration = duration > 0f ? duration : 10f;
            stressTestTimer = stressTestDuration;
            thermalShutdownTriggered = false;

            // Boost all fans to maximum RPM
            var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in fans)
            {
                fan.maxRpm = 2200f;
                fan.acceleration = 4.0f;
            }

            UpdateFanNoise(0.75f, 1.6f);

            UI.FeedbackToastUI.Show($"[STRESS TEST STARTED] 100% Load Applied ({duration:F0}s)...", false);
            Debug.Log("[ThermalBenchmarkEngine] Stress Test & Benchmark started.");
        }

        private void CompleteStressTest(BuildSummaryInfo summary, float cpuWattage, float gpuWattage)
        {
            isStressTesting = false;

            // Reset fans back to active BIOS fan profile curves
            float normalRpm = BIOSFirmwareUI.Instance != null ? (BIOSFirmwareUI.Instance.CurrentFanProfile switch
            {
                FanProfileMode.Quiet => 850f,
                FanProfileMode.Standard => 1400f,
                FanProfileMode.FullSpeed => 2200f,
                _ => 1400f
            }) : 1400f;

            var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in fans)
            {
                fan.maxRpm = normalRpm;
                fan.acceleration = 2.0f;
            }

            float audioVol = BIOSFirmwareUI.Instance != null && BIOSFirmwareUI.Instance.CurrentFanProfile == FanProfileMode.Quiet ? 0.18f : (BIOSFirmwareUI.Instance != null && BIOSFirmwareUI.Instance.CurrentFanProfile == FanProfileMode.FullSpeed ? 0.70f : 0.35f);
            float audioPitch = BIOSFirmwareUI.Instance != null && BIOSFirmwareUI.Instance.CurrentFanProfile == FanProfileMode.Quiet ? 0.75f : (BIOSFirmwareUI.Instance != null && BIOSFirmwareUI.Instance.CurrentFanProfile == FanProfileMode.FullSpeed ? 1.50f : 1.0f);
            UpdateFanNoise(audioVol, audioPitch);
            Audio.BuildAudioFeedback.Instance?.SetFanLoopTarget(audioVol, audioPitch);

            // =================================================================
            // 4. BENCHMARK SCORE CALCULATION
            // Formula: (CPUBenchmarkScore + GPUBenchmarkScore + RAMBenchmarkScore) * ThermalEfficiencyFactor
            // =================================================================
            float cpuBenchmarkScore = cpuWattage * 45f + (summary.cpuName.Contains("7600") || summary.cpuName.Contains("i9") ? 4200f : 2400f);
            float gpuBenchmarkScore = gpuWattage * 55f + (summary.gpuName.Contains("3080") ? 9500f : (summary.gpuName.Contains("3060") ? 6200f : 2800f));
            float ramBenchmarkScore = summary.hasRAM ? (summary.ramSpecs.Contains("32GB") ? 2200f : 1400f) : 0f;

            // Memory runs at standard clock without overclocking

            // Thermal efficiency factor: drops if temperatures are hot, optimal under 65°C
            float thermalEfficiencyFactor = Mathf.Clamp(1.0f - Mathf.Max(0f, (cpuTemp - 55f) / 60f), 0.45f, 1.0f);

            lastBenchmarkScore = Mathf.RoundToInt((cpuBenchmarkScore + gpuBenchmarkScore + ramBenchmarkScore) * thermalEfficiencyFactor);

            // FPS estimates based on hardware tier and thermal efficiency
            lastFpsEstimate = Mathf.Round((gpuBenchmarkScore * 0.013f + cpuBenchmarkScore * 0.005f) * thermalEfficiencyFactor);
            hasCompletedStableStressTest = true;

            // Update Virtual BIOS / OS Monitor
            if (VirtualMonitorBIOS.Instance != null)
            {
                VirtualMonitorBIOS.Instance.DisplayBenchmarkResults(
                    lastBenchmarkScore,
                    lastFpsEstimate,
                    cpuTemp,
                    gpuTemp,
                    cpuBenchmarkScore,
                    gpuBenchmarkScore,
                    thermalEfficiencyFactor
                );
            }

            UI.FeedbackToastUI.Show($"BENCHMARK FINISHED! Score: {lastBenchmarkScore} | Est: {lastFpsEstimate:F0} FPS", false);
            Debug.Log($"[ThermalBenchmarkEngine] Benchmark Complete! Score: {lastBenchmarkScore}, FPS: {lastFpsEstimate}, Temp: {cpuTemp:F1}°C");
        }

        public void CancelStressTest()
        {
            isStressTesting = false;
            stressTestTimer = 0f;
            UpdateFanNoise(0.2f, 1.0f);

            var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in fans)
            {
                fan.maxRpm = 1200f;
            }
        }

        private void TriggerEmergencyThermalShutdown()
        {
            // Stop benchmark & stress test cleanly without pausing or stopping the Unity scene
            CancelStressTest();
            hasCompletedStableStressTest = false;

            // Power off the virtual PC (VirtualMonitorBIOS + BuildSummaryManager + fans + lighting)
            if (VirtualMonitorBIOS.Instance != null)
            {
                VirtualMonitorBIOS.Instance.PowerOffSystem();
                VirtualMonitorBIOS.Instance.DisplayThermalShutdownAlert(cpuTemp);
            }
            else if (BuildSummaryManager.Instance != null)
            {
                BuildSummaryManager.Instance.PowerOffSystem();
            }

            // Show toast notification (use LogWarning instead of LogError so Editor Error Pause never stops the scene)
            UI.FeedbackToastUI.Show($"THERMAL SHUTDOWN: CPU Overheated ({cpuTemp:F1}°C > 95°C). PC powered off.", true);
            Debug.LogWarning($"[ThermalBenchmarkEngine] THERMAL PROTECTION TRIPPED: CPU Overheated ({cpuTemp:F1}°C > 95°C). PC powered off.");
        }

        public void OnPowerStateChanged(bool isPowered)
        {
            if (isPowered)
            {
                thermalShutdownTriggered = false;
                if (cpuTemp > 75f)
                {
                    cpuTemp = 42f;
                }
            }
            else
            {
                CancelStressTest();
            }
        }

        #region Procedural Fan Audio & Pitch System

        private void EnsureFanAudioSource()
        {
            if (fanNoiseAudioSource == null)
            {
                fanNoiseAudioSource = GetComponent<AudioSource>();
                if (fanNoiseAudioSource == null) fanNoiseAudioSource = gameObject.AddComponent<AudioSource>();
                fanNoiseAudioSource.playOnAwake = false;
                fanNoiseAudioSource.loop = true;
                fanNoiseAudioSource.spatialBlend = 0.5f;

                GenerateProceduralFanHum();
            }
        }

        private void GenerateProceduralFanHum()
        {
            int sampleRate = 44100;
            int samples = sampleRate * 2; // 2s seamless loop
            float[] data = new float[samples];
            var rng = new System.Random(1337);

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.15f;
                float motorHarmonic1 = Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.12f;
                float motorHarmonic2 = Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.08f;
                data[i] = noise + motorHarmonic1 + motorHarmonic2;
            }

            fanHumClip = AudioClip.Create("ProceduralFanWindHum", samples, 1, sampleRate, false);
            fanHumClip.SetData(data, 0);
            fanNoiseAudioSource.clip = fanHumClip;
        }

        public void UpdateFanNoise(float volume, float pitch)
        {
            if (fanNoiseAudioSource == null) return;

            if (volume > 0.01f)
            {
                if (!fanNoiseAudioSource.isPlaying) fanNoiseAudioSource.Play();
                fanNoiseAudioSource.volume = Mathf.MoveTowards(fanNoiseAudioSource.volume, volume, 1.5f * Time.deltaTime);
                fanNoiseAudioSource.pitch = Mathf.MoveTowards(fanNoiseAudioSource.pitch, pitch, 1.5f * Time.deltaTime);
            }
            else
            {
                fanNoiseAudioSource.volume = Mathf.MoveTowards(fanNoiseAudioSource.volume, 0f, 2.0f * Time.deltaTime);
                if (fanNoiseAudioSource.volume <= 0.01f && fanNoiseAudioSource.isPlaying)
                {
                    fanNoiseAudioSource.Stop();
                }
            }
        }

        #endregion
    }
}

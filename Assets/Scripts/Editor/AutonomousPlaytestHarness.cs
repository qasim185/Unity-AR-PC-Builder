#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using Core;
using Building;
using UI;

namespace PCBuilder.Automation
{
    /// <summary>
    /// Autonomous visual playtest and screenshot harness.
    /// Runs automated assembly sequence (Motherboard -> CPU -> Cooler),
    /// captures staged and installed screenshots, measures physical alignments,
    /// logs telemetry to JSON, and stops play mode.
    /// </summary>
    [InitializeOnLoad]
    public static class AutonomousPlaytestHarness
    {
        private const string PrefKey_Active = "AutonomousPlaytest_Active";
        private const string PrefKey_OutputDir = "AutonomousPlaytest_OutputDir";

        static AutonomousPlaytestHarness()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        [MenuItem("Tools/PC Simulator/Run Visual Playtest Loop")]
        public static void RunVisualPlaytestLoop()
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            // ProjectSettings/../PlaytestReports/Run_[Timestamp]/
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string reportDir = Path.Combine(projectRoot, "PlaytestReports", $"Run_{timestamp}");
            Directory.CreateDirectory(reportDir);

            EditorPrefs.SetBool(PrefKey_Active, true);
            EditorPrefs.SetString(PrefKey_OutputDir, reportDir);

            Debug.Log($"<color=#00FFCC><b>[AutonomousPlaytestHarness]</b> Initialized Playtest Run. Output Directory: {reportDir}</color>");

            if (!EditorApplication.isPlaying)
            {
                Debug.Log("[AutonomousPlaytestHarness] Starting Play Mode...");
                EditorApplication.isPlaying = true;
            }
            else
            {
                Debug.Log("[AutonomousPlaytestHarness] Play Mode already running. Spawning runner directly...");
                StartHarnessRunner(reportDir);
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                if (EditorPrefs.GetBool(PrefKey_Active, false))
                {
                    string outputDir = EditorPrefs.GetString(PrefKey_OutputDir, "");
                    if (!string.IsNullOrEmpty(outputDir) && Directory.Exists(outputDir))
                    {
                        StartHarnessRunner(outputDir);
                    }
                    else
                    {
                        EditorPrefs.DeleteKey(PrefKey_Active);
                        EditorPrefs.DeleteKey(PrefKey_OutputDir);
                    }
                }
            }
        }

        private static void StartHarnessRunner(string outputDir)
        {
            GameObject runnerGo = new GameObject("[AutonomousPlaytestRunner]");
            GameObject.DontDestroyOnLoad(runnerGo);
            var runner = runnerGo.AddComponent<AutonomousPlaytestRunner>();
            runner.Execute(outputDir);
        }
    }

    /// <summary>
    /// Runtime coroutine runner that drives UI clicks, captures screenshots,
    /// measures physical gaps, and writes telemetry summary.
    /// </summary>
    public class AutonomousPlaytestRunner : MonoBehaviour
    {
        private string outputDir;

        public void Execute(string targetOutputDir)
        {
            outputDir = targetOutputDir;
            StartCoroutine(RunPlaytestSequence());
        }

        private IEnumerator RunPlaytestSequence()
        {
            Debug.Log("<color=#00FF88><b>[AutonomousPlaytestRunner]</b> Starting visual assembly loop sequence...</color>");

            // Wait briefly for scene, UI, and slots to fully initialize
            yield return new WaitForSeconds(1.0f);

            // =========================================================================
            // STEP 1: MOTHERBOARD
            // =========================================================================
            Debug.Log("[AutonomousPlaytestRunner] Step 1: Selecting Motherboard category...");
            yield return SimulateCategoryClick(PCPartCategory.Motherboard, "Motherboard", "Btn_Motherboard");
            yield return new WaitForSeconds(0.4f);

            Debug.Log("[AutonomousPlaytestRunner] Step 1: Selecting first Motherboard card...");
            yield return SimulateFirstCardClick();
            yield return new WaitForSeconds(0.5f);
            yield return new WaitForEndOfFrame();

            string moboStagedPath = Path.Combine(outputDir, "01_Mobo_Staged.png");
            ScreenCapture.CaptureScreenshot(moboStagedPath);
            Debug.Log($"[AutonomousPlaytestRunner] Captured: {moboStagedPath}");
            yield return new WaitForSeconds(0.4f);

            Debug.Log("[AutonomousPlaytestRunner] Step 1: Clicking INSTALL TO CASE...");
            SimulateInstallButtonClick();

            Debug.Log("[AutonomousPlaytestRunner] Step 1: Waiting 1.0s for fly-in animation...");
            yield return new WaitForSeconds(1.0f);
            yield return new WaitForEndOfFrame();

            string moboInstalledPath = Path.Combine(outputDir, "02_Mobo_Installed.png");
            ScreenCapture.CaptureScreenshot(moboInstalledPath);
            Debug.Log($"[AutonomousPlaytestRunner] Captured: {moboInstalledPath}");
            yield return new WaitForSeconds(0.4f);

            // =========================================================================
            // STEP 2: PROCESSOR
            // =========================================================================
            Debug.Log("[AutonomousPlaytestRunner] Step 2: Selecting PROCESSOR category...");
            yield return SimulateCategoryClick(PCPartCategory.CPU, "Processor", "Btn_CPU");
            yield return new WaitForSeconds(0.4f);

            Debug.Log("[AutonomousPlaytestRunner] Step 2: Selecting first Processor card...");
            yield return SimulateFirstCardClick();
            yield return new WaitForSeconds(0.5f);

            Debug.Log("[AutonomousPlaytestRunner] Step 2: Clicking INSTALL TO CASE...");
            SimulateInstallButtonClick();

            Debug.Log("[AutonomousPlaytestRunner] Step 2: Waiting 1.0s for fly-in animation...");
            yield return new WaitForSeconds(1.0f);

            // Ensure CPU socket retention arm is clamped down so cooler can install smoothly
            if (SocketMechanism.Instance != null && !SocketMechanism.Instance.IsCPULocked)
            {
                SocketMechanism.Instance.SetLeverState(false);
                yield return new WaitForSeconds(0.2f);
            }

            // Check physical alignment: cpuMoboDelta
            var cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            Transform installedCPU = (cpuSlot != null && cpuSlot.InstalledPartTransform != null) ? cpuSlot.InstalledPartTransform : null;
            Transform targetMotherboardSocket = cpuSlot != null ? cpuSlot.transform : null;

            float cpuMoboDelta = 0f;
            if (installedCPU != null && targetMotherboardSocket != null)
            {
                cpuMoboDelta = Vector3.Distance(installedCPU.position, targetMotherboardSocket.position);
            }
            Debug.Log($"[AutonomousPlaytestRunner] CPU-Motherboard Socket Delta: {cpuMoboDelta * 1000f:F3} mm");

            yield return new WaitForEndOfFrame();
            string cpuInstalledPath = Path.Combine(outputDir, "03_Processor_Installed.png");
            ScreenCapture.CaptureScreenshot(cpuInstalledPath);
            Debug.Log($"[AutonomousPlaytestRunner] Captured: {cpuInstalledPath}");
            yield return new WaitForSeconds(0.4f);

            // =========================================================================
            // STEP 3: COOLER / HEATSINK
            // =========================================================================
            Debug.Log("[AutonomousPlaytestRunner] Step 3: Selecting Cooling category...");
            yield return SimulateCategoryClick(PCPartCategory.Cooler, "Cooling", "Btn_CoolingFans");
            yield return new WaitForSeconds(0.4f);

            Debug.Log("[AutonomousPlaytestRunner] Step 3: Selecting first Cooler card...");
            yield return SimulateFirstCardClick("cooler", "heatsink");
            yield return new WaitForSeconds(0.5f);

            Debug.Log("[AutonomousPlaytestRunner] Step 3: Clicking INSTALL TO CASE...");
            SimulateInstallButtonClick();

            Debug.Log("[AutonomousPlaytestRunner] Step 3: Waiting 1.0s for fly-in animation...");
            yield return new WaitForSeconds(1.0f);

            // Check physical alignment: coolerCpuGap
            var coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);
            Transform coolerColdplate = (coolerSlot != null && coolerSlot.InstalledPartTransform != null) ? coolerSlot.InstalledPartTransform : null;
            Transform cpuHeatSpreader = installedCPU;

            float coolerCpuGap = 0f;
            if (coolerColdplate != null && cpuHeatSpreader != null)
            {
                coolerCpuGap = Vector3.Distance(coolerColdplate.position, cpuHeatSpreader.position);
            }
            Debug.Log($"[AutonomousPlaytestRunner] Cooler-CPU Gap: {coolerCpuGap * 1000f:F3} mm");

            yield return new WaitForEndOfFrame();
            string coolerInstalledPath = Path.Combine(outputDir, "04_Cooler_Installed.png");
            ScreenCapture.CaptureScreenshot(coolerInstalledPath);
            Debug.Log($"[AutonomousPlaytestRunner] Captured: {coolerInstalledPath}");
            yield return new WaitForSeconds(0.5f);

            // =========================================================================
            // STEP 4: SUMMARY TELEMETRY FILE & TEARDOWN
            // =========================================================================
            Debug.Log("[AutonomousPlaytestRunner] Step 4: Generating telemetry summary...");
            GenerateTelemetrySummary(cpuMoboDelta, coolerCpuGap);

            Debug.Log("<color=#00FF88><b>[AutonomousPlaytestRunner]</b> Playtest loop completed successfully! Exiting Play Mode...</color>");

            // Clear prefs before exiting
            EditorPrefs.DeleteKey("AutonomousPlaytest_Active");
            EditorPrefs.DeleteKey("AutonomousPlaytest_OutputDir");

            yield return new WaitForSeconds(0.5f);
            EditorApplication.isPlaying = false;
        }

        private IEnumerator SimulateCategoryClick(PCPartCategory category, string categoryName, string buttonObjectName)
        {
            Button categoryButton = null;

            if (PartSelectionUI.Instance != null && PartSelectionUI.Instance.CategoryButtons != null)
            {
                foreach (var binding in PartSelectionUI.Instance.CategoryButtons)
                {
                    if (binding.category == category && binding.button != null)
                    {
                        categoryButton = binding.button;
                        break;
                    }
                }
            }

            if (categoryButton == null)
            {
                var go = GameObject.Find(buttonObjectName);
                if (go != null) categoryButton = go.GetComponent<Button>();
            }

            if (categoryButton != null)
            {
                categoryButton.onClick.Invoke();
            }
            else if (PartSelectionUI.Instance != null)
            {
                PartSelectionUI.Instance.SelectCategory(category);
            }

            yield return null;
        }

        private IEnumerator SimulateFirstCardClick(params string[] preferredKeywords)
        {
            yield return null;
            PartCardUI firstCard = null;

            if (PartSelectionUI.Instance != null && PartSelectionUI.Instance.PartListContent != null)
            {
                var cards = PartSelectionUI.Instance.PartListContent.GetComponentsInChildren<PartCardUI>(false);
                if (cards != null && cards.Length > 0)
                {
                    if (preferredKeywords != null && preferredKeywords.Length > 0)
                    {
                        foreach (var card in cards)
                        {
                            string text = (card.NameText != null ? card.NameText.text : "") + " " + (card.SpecsText != null ? card.SpecsText.text : "");
                            foreach (var kw in preferredKeywords)
                            {
                                if (text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    firstCard = card;
                                    break;
                                }
                            }
                            if (firstCard != null) break;
                        }
                    }

                    if (firstCard == null)
                    {
                        firstCard = cards[0];
                    }
                }
            }

            if (firstCard == null)
            {
                firstCard = FindAnyObjectByType<PartCardUI>();
            }

            if (firstCard != null && firstCard.SelectButton != null)
            {
                firstCard.SelectButton.onClick.Invoke();
            }
            else
            {
                Debug.LogWarning("[AutonomousPlaytestRunner] No PartCardUI found to select!");
            }

            yield return null;
        }

        private void SimulateInstallButtonClick()
        {
            Button installButton = null;

            if (PartSelectionUI.Instance != null && PartSelectionUI.Instance.InstallToCaseButton != null)
            {
                installButton = PartSelectionUI.Instance.InstallToCaseButton;
            }

            if (installButton == null)
            {
                var go = GameObject.Find("InstallToCaseButton");
                if (go != null) installButton = go.GetComponent<Button>();
            }

            if (installButton != null && installButton.gameObject.activeInHierarchy && installButton.interactable)
            {
                installButton.onClick.Invoke();
            }
            else if (PartSelectionUI.Instance != null)
            {
                PartSelectionUI.Instance.InstallCurrentPart();
            }
            else
            {
                Debug.LogWarning("[AutonomousPlaytestRunner] Could not trigger InstallToCase!");
            }
        }

        private void GenerateTelemetrySummary(float cpuMoboDelta, float coolerCpuGap)
        {
            float cpu_mobo_gap_mm = cpuMoboDelta * 1000f;
            float cooler_cpu_gap_mm = coolerCpuGap * 1000f;

            string cpuStatus = cpu_mobo_gap_mm > 2.0f ? "MISALIGNED" : "ALIGNED";
            string coolerStatus = cooler_cpu_gap_mm > 2.0f ? "MISALIGNED" : "ALIGNED";
            string overallStatus = (cpu_mobo_gap_mm > 2.0f || cooler_cpu_gap_mm > 2.0f) ? "MISALIGNED" : "ALIGNED";

            // Scan all occupied MountSlots in the scene
            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            var partRecords = new List<string>();

            foreach (var slot in allSlots)
            {
                if (slot != null && slot.IsOccupied && slot.InstalledPartTransform != null)
                {
                    Transform t = slot.InstalledPartTransform;
                    Vector3 wp = t.position;
                    Vector3 lp = t.localPosition;
                    Vector3 wr = t.eulerAngles;
                    Vector3 lr = t.localEulerAngles;

                    string partJson = string.Format(
                        "    {{\n" +
                        "      \"category\": \"{0}\",\n" +
                        "      \"slot_name\": \"{1}\",\n" +
                        "      \"part_name\": \"{2}\",\n" +
                        "      \"world_position\": {{ \"x\": {3:F5}, \"y\": {4:F5}, \"z\": {5:F5} }},\n" +
                        "      \"local_position\": {{ \"x\": {6:F5}, \"y\": {7:F5}, \"z\": {8:F5} }},\n" +
                        "      \"world_rotation\": {{ \"x\": {9:F3}, \"y\": {10:F3}, \"z\": {11:F3} }},\n" +
                        "      \"local_rotation\": {{ \"x\": {12:F3}, \"y\": {13:F3}, \"z\": {14:F3} }}\n" +
                        "    }}",
                        slot.slotCategory,
                        slot.gameObject.name,
                        t.name,
                        wp.x, wp.y, wp.z,
                        lp.x, lp.y, lp.z,
                        wr.x, wr.y, wr.z,
                        lr.x, lr.y, lr.z
                    );
                    partRecords.Add(partJson);
                }
            }

            string telemetryJson = string.Format(
                "{{\n" +
                "  \"timestamp\": \"{0}\",\n" +
                "  \"status\": \"{1}\",\n" +
                "  \"metrics\": {{\n" +
                "    \"cpu_mobo_gap_mm\": {2:F3},\n" +
                "    \"cpu_mobo_status\": \"{3}\",\n" +
                "    \"cooler_cpu_gap_mm\": {4:F3},\n" +
                "    \"cooler_cpu_status\": \"{5}\"\n" +
                "  }},\n" +
                "  \"mounted_parts\": [\n{6}\n  ]\n" +
                "}}\n",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                overallStatus,
                cpu_mobo_gap_mm,
                cpuStatus,
                cooler_cpu_gap_mm,
                coolerStatus,
                string.Join(",\n", partRecords)
            );

            string summaryFilePath = Path.Combine(outputDir, "telemetry_summary.json");
            File.WriteAllText(summaryFilePath, telemetryJson);
            Debug.Log($"<color=#00FFCC><b>[AutonomousPlaytestRunner]</b> Telemetry summary written to: {summaryFilePath}</color>");
        }
    }
}
#endif

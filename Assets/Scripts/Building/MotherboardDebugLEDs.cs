using System;
using System.Collections;
using UnityEngine;
using Core;

namespace Building
{
    public enum DebugLEDType
    {
        CPU = 0,
        DRAM = 1,
        VGA = 2,
        BOOT = 3
    }

    public enum LEDColorState
    {
        Off,
        Amber,
        Green,
        Red
    }

    /// <summary>
    /// Implements real-world Motherboard EZ Debug LEDs (CPU, DRAM, VGA, BOOT) created as
    /// 4 small emissive quad markers on the installed Motherboard near the top-right corner.
    /// Runs RunPOSTCheck on system power-on with amber cycling, solid red freeze on missing parts,
    /// diagnostic error tones, fans power-on authorization, and successful POST chime.
    /// </summary>
    public class MotherboardDebugLEDs : MonoBehaviour
    {
        private static MotherboardDebugLEDs _instance;
        public static MotherboardDebugLEDs Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<MotherboardDebugLEDs>();
                    if (_instance == null)
                    {
                        EnsureAttachedToInstalledMotherboard();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("LED Marker Transforms")]
        [SerializeField] private GameObject clusterRoot;
        [SerializeField] private Renderer[] ledRenderers = new Renderer[4];

        [Header("Status & Diagnostic State")]
        [SerializeField] private bool isRunningPOST = false;
        [SerializeField] private bool postPassed = false;
        [SerializeField] private DebugLEDType activeErrorLED = DebugLEDType.CPU;

        public bool IsRunningPOST => isRunningPOST;
        public bool PostPassed => postPassed;
        public DebugLEDType ActiveErrorLED => activeErrorLED;

        // Procedural Materials
        private Material matOff;
        private Material matAmber;
        private Material matGreen;
        private Material matRed;

        // Audio
        private AudioSource audioSource;
        private AudioClip postChimeClip;
        private AudioClip errorToneClip;

        // Illumination
        private Light clusterGlowLight;

        private Coroutine activePostCoroutine;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;

            InitializeMaterials();
            InitializeAudio();
            BuildLEDMarkers();
        }

        private void Start()
        {
            // Subscribe to static power events to run POST when POWER ON is clicked
            BuildSummaryManager.OnPowerStateChanged += HandlePowerStateChanged;
        }

        private void OnDestroy()
        {
            BuildSummaryManager.OnPowerStateChanged -= HandlePowerStateChanged;
        }

        private void HandlePowerStateChanged(bool poweredOn)
        {
            if (poweredOn)
            {
                StartPOST();
            }
            else
            {
                ResetLEDs();
            }
        }

        /// <summary>
        /// Locates the installed motherboard in the scene and attaches this component if missing.
        /// </summary>
        public static MotherboardDebugLEDs EnsureAttachedToInstalledMotherboard()
        {
            if (_instance != null) return _instance;

            var moboSlot = MountSlot.FindSlotForCategory(PCPartCategory.Motherboard);
            Transform targetTransform = null;

            if (moboSlot != null && moboSlot.InstalledPartTransform != null)
            {
                targetTransform = moboSlot.InstalledPartTransform;
            }
            else if (moboSlot != null)
            {
                targetTransform = moboSlot.transform;
            }
            else
            {
                var casing = CasingManager.GetActiveCasingOrFallback();
                if (casing != null) targetTransform = casing.transform;
            }

            if (targetTransform != null)
            {
                var existing = targetTransform.GetComponentInChildren<MotherboardDebugLEDs>(true);
                if (existing != null)
                {
                    _instance = existing;
                    return existing;
                }

                _instance = targetTransform.gameObject.AddComponent<MotherboardDebugLEDs>();
                Debug.Log($"[MotherboardDebugLEDs] Attached to {targetTransform.name}.");
                return _instance;
            }

            var fallbackGo = new GameObject("MotherboardDebugLEDs");
            _instance = fallbackGo.AddComponent<MotherboardDebugLEDs>();
            return _instance;
        }

        private void InitializeMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");

            // Off (Unlit grey)
            matOff = new Material(shader) { name = "LED_Mat_Off" };
            matOff.color = new Color(0.20f, 0.20f, 0.22f, 1f);
            if (matOff.HasProperty("_EmissionColor"))
            {
                matOff.DisableKeyword("_EMISSION");
                matOff.SetColor("_EmissionColor", Color.black);
            }

            // Amber (testing)
            matAmber = new Material(shader) { name = "LED_Mat_Amber" };
            matAmber.color = new Color(1.0f, 0.65f, 0.0f, 1f);
            if (matAmber.HasProperty("_EmissionColor"))
            {
                matAmber.EnableKeyword("_EMISSION");
                matAmber.SetColor("_EmissionColor", new Color(1.0f, 0.65f, 0.0f) * 2.5f);
            }

            // Green (passed)
            matGreen = new Material(shader) { name = "LED_Mat_Green" };
            matGreen.color = new Color(0.0f, 1.0f, 0.35f, 1f);
            if (matGreen.HasProperty("_EmissionColor"))
            {
                matGreen.EnableKeyword("_EMISSION");
                matGreen.SetColor("_EmissionColor", new Color(0.0f, 1.0f, 0.35f) * 2.8f);
            }

            // Red (error / freeze)
            matRed = new Material(shader) { name = "LED_Mat_Red" };
            matRed.color = new Color(1.0f, 0.08f, 0.08f, 1f);
            if (matRed.HasProperty("_EmissionColor"))
            {
                matRed.EnableKeyword("_EMISSION");
                matRed.SetColor("_EmissionColor", new Color(1.0f, 0.08f, 0.08f) * 3.2f);
            }
        }

        private void InitializeAudio()
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0.4f;
            audioSource.volume = 0.80f;

            postChimeClip = GeneratePostChimeTone(44100);
            errorToneClip = GenerateErrorTone(44100);
        }

        /// <summary>
        /// Generates an uplifting pleasant two-stage POST success chime (1050 Hz -> 1520 Hz).
        /// </summary>
        private static AudioClip GeneratePostChimeTone(int sampleRate)
        {
            float duration = 0.28f;
            int totalSamples = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float freq = t < 0.12f ? 1050f : 1520f;
                float env = 1f;

                if (t < 0.006f) env = t / 0.006f;
                else if (t > duration - 0.04f) env = (duration - t) / 0.04f;

                samples[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.75f;
            }

            AudioClip clip = AudioClip.Create("POST_Success_Chime", totalSamples, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Generates a diagnostic error tone (480 Hz square/sine warning tone).
        /// </summary>
        private static AudioClip GenerateErrorTone(int sampleRate)
        {
            float duration = 0.40f;
            int totalSamples = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = 1f;
                if (t < 0.008f) env = t / 0.008f;
                else if (t > duration - 0.02f) env = (duration - t) / 0.02f;

                float sine = Mathf.Sin(2f * Mathf.PI * 480f * t);
                float harmonic = Mathf.Sin(2f * Mathf.PI * 960f * t) * 0.35f;
                samples[i] = Mathf.Clamp((sine + harmonic) * env * 0.85f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("POST_Error_Tone", totalSamples, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>
        /// Creates 4 small emissive quad markers representing the POST LEDs [CPU, DRAM, VGA, BOOT]
        /// near the top-right corner of the installed Motherboard.
        /// </summary>
        public void BuildLEDMarkers()
        {
            if (clusterRoot != null)
            {
                DestroyImmediate(clusterRoot);
            }

            clusterRoot = new GameObject("EZ_Debug_LEDs_Cluster");
            clusterRoot.transform.SetParent(this.transform, false);

            // Compute top-right PCB front surface dynamically from this motherboard's mesh bounds
            // so LEDs align accurately across all ATX and Micro-ATX motherboard models.
            Vector3 clusterLocalPos = new Vector3(0.016f, 0.180f, 0.155f);
            var mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds mb = mf.sharedMesh.bounds;
                clusterLocalPos = new Vector3(
                    mb.min.x + 0.018f,
                    mb.max.y - 0.032f,
                    mb.max.z - 0.026f
                );
            }
            clusterRoot.transform.localPosition = clusterLocalPos;
            clusterRoot.transform.localRotation = Quaternion.identity;

            // Silkscreen backing quad (black PCB plate)
            var backingPlate = GameObject.CreatePrimitive(PrimitiveType.Quad);
            backingPlate.name = "LED_Backing_Quad";
            backingPlate.transform.SetParent(clusterRoot.transform, false);
            backingPlate.transform.localPosition = new Vector3(-0.0002f, -0.012f, 0f);
            // Default Quad normal is (0,0,-1). Rotate to face +X outward:
            backingPlate.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            backingPlate.transform.localScale = new Vector3(0.012f, 0.035f, 1f);

            var plateRend = backingPlate.GetComponent<Renderer>();
            if (plateRend != null && matOff != null) plateRend.material = matOff;

            var plateCol = backingPlate.GetComponent<Collider>();
            if (plateCol != null) DestroyImmediate(plateCol);

            // 4 small emissive quad markers: CPU, DRAM, VGA, BOOT
            string[] ledNames = { "Quad_LED_CPU", "Quad_LED_DRAM", "Quad_LED_VGA", "Quad_LED_BOOT" };
            ledRenderers = new Renderer[4];

            float startY = 0.000f;
            float stepY = -0.0075f;

            for (int i = 0; i < 4; i++)
            {
                var ledQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                ledQuad.name = ledNames[i];
                ledQuad.transform.SetParent(clusterRoot.transform, false);
                ledQuad.transform.localPosition = new Vector3(0.0003f, startY + (i * stepY), 0f);
                ledQuad.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                ledQuad.transform.localScale = new Vector3(0.0035f, 0.0035f, 1f);

                var rend = ledQuad.GetComponent<Renderer>();
                rend.material = matOff;
                ledRenderers[i] = rend;

                var col = ledQuad.GetComponent<Collider>();
                if (col != null) DestroyImmediate(col);
            }

            // Glow point light on motherboard PCB
            var lightGo = new GameObject("DebugLED_GlowLight");
            lightGo.transform.SetParent(clusterRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0.005f, -0.012f, 0f);
            clusterGlowLight = lightGo.AddComponent<Light>();
            clusterGlowLight.type = LightType.Point;
            clusterGlowLight.range = 0.06f;
            clusterGlowLight.intensity = 0f;
            clusterGlowLight.color = new Color(1f, 0.65f, 0f);
        }

        public void SetLED(DebugLEDType type, LEDColorState state)
        {
            int index = (int)type;
            if (index < 0 || index >= ledRenderers.Length || ledRenderers[index] == null) return;

            Material targetMat = matOff;
            Color lightCol = Color.black;
            float lightIntensity = 0f;

            switch (state)
            {
                case LEDColorState.Off:
                    targetMat = matOff;
                    break;
                case LEDColorState.Amber:
                    targetMat = matAmber;
                    lightCol = new Color(1f, 0.65f, 0f);
                    lightIntensity = 0.9f;
                    break;
                case LEDColorState.Green:
                    targetMat = matGreen;
                    lightCol = new Color(0f, 1f, 0.35f);
                    lightIntensity = 0.9f;
                    break;
                case LEDColorState.Red:
                    targetMat = matRed;
                    lightCol = new Color(1f, 0.08f, 0.08f);
                    lightIntensity = 1.3f;
                    break;
            }

            ledRenderers[index].material = targetMat;

            if (clusterGlowLight != null)
            {
                clusterGlowLight.color = lightCol;
                clusterGlowLight.intensity = lightIntensity;
            }
        }

        public void ResetLEDs()
        {
            for (int i = 0; i < 4; i++)
            {
                SetLED((DebugLEDType)i, LEDColorState.Off);
            }
            if (clusterGlowLight != null) clusterGlowLight.intensity = 0f;
            isRunningPOST = false;
        }

        /// <summary>
        /// Triggers the POST check using current hardware and cable connection state.
        /// </summary>
        public Coroutine StartPOST()
        {
            bool hasCPU = false;
            bool hasRAM = false;
            bool hasGPU = false;
            bool hasCables = CableManager.Instance != null && CableManager.Instance.AreCablesConnected;

            if (BuildSummaryManager.Instance != null)
            {
                var summary = BuildSummaryManager.Instance.CurrentSummary;
                hasCPU = summary.hasCPU;
                hasRAM = summary.hasRAM;
                hasGPU = summary.hasGPU;
            }
            else
            {
                var cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
                hasCPU = cpuSlot != null && cpuSlot.IsOccupied;

                var ramSlot = MountSlot.FindSlotForCategory(PCPartCategory.RAM);
                hasRAM = ramSlot != null && ramSlot.IsOccupied;

                var gpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.GPU);
                hasGPU = gpuSlot != null && gpuSlot.IsOccupied;
            }

            if (activePostCoroutine != null) StopCoroutine(activePostCoroutine);
            activePostCoroutine = StartCoroutine(RunPOSTCheck(hasCPU, hasRAM, hasGPU, hasCables));
            return activePostCoroutine;
        }

        /// <summary>
        /// Cycles through CPU -> DRAM -> VGA -> BOOT with amber lights.
        /// If any component or power cable is missing, freezes that specific LED in solid RED, halts boot, and triggers an error tone.
        /// If all valid, turns BOOT green, allows the system fans to spin, and emits a successful POST chime.
        /// </summary>
        public IEnumerator RunPOSTCheck(bool hasCPU, bool hasRAM, bool hasGPU, bool hasCables)
        {
            isRunningPOST = true;
            postPassed = false;
            ResetLEDs();

            yield return new WaitForSeconds(0.12f);

            // =============================================================
            // 1. CPU Check
            // =============================================================
            SetLED(DebugLEDType.CPU, LEDColorState.Amber);
            yield return new WaitForSeconds(0.38f);

            if (!hasCPU)
            {
                SetLED(DebugLEDType.CPU, LEDColorState.Red);
                activeErrorLED = DebugLEDType.CPU;
                HaltBootAndPlayError("CPU missing or unseated!");
                yield break;
            }
            SetLED(DebugLEDType.CPU, LEDColorState.Off);

            // =============================================================
            // 2. DRAM Check
            // =============================================================
            SetLED(DebugLEDType.DRAM, LEDColorState.Amber);
            yield return new WaitForSeconds(0.38f);

            if (!hasRAM)
            {
                SetLED(DebugLEDType.DRAM, LEDColorState.Red);
                activeErrorLED = DebugLEDType.DRAM;
                HaltBootAndPlayError("DRAM (Memory) missing or unseated!");
                yield break;
            }
            SetLED(DebugLEDType.DRAM, LEDColorState.Off);

            // =============================================================
            // 3. VGA Check
            // =============================================================
            SetLED(DebugLEDType.VGA, LEDColorState.Amber);
            yield return new WaitForSeconds(0.38f);

            if (!hasGPU)
            {
                SetLED(DebugLEDType.VGA, LEDColorState.Red);
                activeErrorLED = DebugLEDType.VGA;
                HaltBootAndPlayError("VGA (Graphics Card) missing or unseated!");
                yield break;
            }
            SetLED(DebugLEDType.VGA, LEDColorState.Off);

            // =============================================================
            // 4. BOOT & Power Cables Check
            // =============================================================
            SetLED(DebugLEDType.BOOT, LEDColorState.Amber);
            yield return new WaitForSeconds(0.38f);

            if (!hasCables)
            {
                SetLED(DebugLEDType.BOOT, LEDColorState.Red);
                activeErrorLED = DebugLEDType.BOOT;
                HaltBootAndPlayError("Power Cables disconnected!");
                yield break;
            }

            // =============================================================
            // SUCCESS: All components and cables valid!
            // =============================================================
            SetLED(DebugLEDType.BOOT, LEDColorState.Green);
            postPassed = true;
            isRunningPOST = false;

            // Emit successful POST chime
            if (audioSource != null && postChimeClip != null)
            {
                audioSource.PlayOneShot(postChimeClip);
            }

            // Allow system fans to spin
            SpinningFan.SetupAllFansInScene();
            var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in fans)
            {
                fan.PowerOn();
            }

            Debug.Log("<color=green>[MotherboardDebugLEDs] POST SUCCESS: All hardware & power cables verified! System booted.</color>");
            if (VirtualMonitorBIOS.Instance == null && Core.BuildSummaryManager.Instance == null)
            {
                UI.FeedbackToastUI.Show("POST Passed: System Booted Successfully", false);
            }

            yield return new WaitForSeconds(1.5f);
            SetLED(DebugLEDType.BOOT, LEDColorState.Off);
        }

        // Backward compatibility alias
        public IEnumerator RunPOSTSequence(bool hasCPU, bool hasRAM, bool hasGPU, bool hasCables)
        {
            return RunPOSTCheck(hasCPU, hasRAM, hasGPU, hasCables);
        }

        private void HaltBootAndPlayError(string reason)
        {
            isRunningPOST = false;
            postPassed = false;

            // Halt fans
            var fans = FindObjectsByType<SpinningFan>(FindObjectsInactive.Exclude);
            foreach (var fan in fans)
            {
                fan.PowerOff();
            }

            Debug.LogWarning($"[MotherboardDebugLEDs] POST HALT: {reason}");

            // Suppress duplicate beep and toast if master boot sequence handles it
            if (VirtualMonitorBIOS.Instance == null && Core.BuildSummaryManager.Instance == null)
            {
                if (audioSource != null && errorToneClip != null)
                {
                    audioSource.PlayOneShot(errorToneClip);
                }
                UI.FeedbackToastUI.Show($"POST Error: {reason}", true);
            }
        }
    }
}

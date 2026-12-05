using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;
using Core;

namespace Building
{
    /// <summary>
    /// Thermal Paste Syringe Mechanic:
    /// - Tracks whether thermal paste has been applied to the installed CPU.
    /// - Activates a Syringe tool icon on the workspace HUD when a Processor is seated.
    /// - Allows applying paste either by clicking the Processor IHS in 3D or clicking the Syringe HUD button.
    /// - Instantiates/enables a paste decal or blob mesh on the center of the CPU heat spreader.
    /// - Hides the paste blob when a CPU cooler is installed (squished under cooler coldplate).
    /// - Affects thermal conductivity in ThermalBenchmarkEngine.
    /// </summary>
    public class ThermalPasteManager : MonoBehaviour
    {
        private static ThermalPasteManager _instance;
        public static ThermalPasteManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<ThermalPasteManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("ThermalPasteManager");
                        _instance = go.AddComponent<ThermalPasteManager>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("State")]
        [SerializeField] private bool isPasteApplied = false;
        [SerializeField] private GameObject activePasteBlob;

        [Header("HUD Syringe Button")]
        [SerializeField] private Button syringeButton;
        [SerializeField] private TextMeshProUGUI syringeButtonText;
        [SerializeField] private Image syringeButtonImage;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;

        public bool IsPasteApplied => isPasteApplied;
        public GameObject ActivePasteBlob => activePasteBlob;

        public static event Action<bool> OnThermalPasteChanged;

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
            RemoveAllViewportPasteDecals();
            EnsureHUDButton();
            UpdatePasteStateFromScene();
        }

        private void OnEnable()
        {
            BuildSummaryManager.OnBuildSummaryChanged += HandleBuildSummaryChanged;
        }

        private void OnDisable()
        {
            BuildSummaryManager.OnBuildSummaryChanged -= HandleBuildSummaryChanged;
        }

        private void Update()
        {
            // Ensure button references and visuals remain up to date
            UpdateHUDButtonVisuals();

            // Check for direct 3D mouse click on the CPU IHS
            HandleDirectIHSClick();
        }

        private void HandleBuildSummaryChanged(BuildSummaryInfo summary)
        {
            MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            MountSlot coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);

            bool hasCPU = cpuSlot != null && cpuSlot.IsOccupied && cpuSlot.InstalledPartTransform != null;
            bool hasCooler = coolerSlot != null && coolerSlot.IsOccupied && coolerSlot.InstalledPartTransform != null;

            if (!hasCPU)
            {
                // CPU removed - reset paste
                ResetPaste();
            }
            else
            {
                // Cooler installed - squish / hide the blob mesh
                if (hasCooler && activePasteBlob != null)
                {
                    activePasteBlob.SetActive(false);
                }
                else if (!hasCooler && activePasteBlob != null && isPasteApplied)
                {
                    activePasteBlob.SetActive(true);
                }
            }

            UpdateHUDButtonVisuals();
        }

        public void UpdatePasteStateFromScene()
        {
            MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            MountSlot coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);

            bool hasCPU = cpuSlot != null && cpuSlot.IsOccupied && cpuSlot.InstalledPartTransform != null;
            bool hasCooler = coolerSlot != null && coolerSlot.IsOccupied && coolerSlot.InstalledPartTransform != null;

            if (!hasCPU)
            {
                ResetPaste();
            }
            else if (hasCooler && activePasteBlob != null)
            {
                activePasteBlob.SetActive(false);
            }
        }

        /// <summary>
        /// Allows direct mouse clicking on the CPU IHS to apply thermal paste.
        /// </summary>
        private void HandleDirectIHSClick()
        {
            if (isPasteApplied) return;

            MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            if (cpuSlot == null || !cpuSlot.IsOccupied || cpuSlot.InstalledPartTransform == null) return;

            MountSlot coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);
            if (coolerSlot != null && coolerSlot.IsOccupied) return; // Cooler in the way

            if (Core.UnifiedPointerInput.WasPrimaryPressedOutsideUI(out Vector2 pointerPos))
            {
                Camera cam = Camera.main;
                if (cam == null) return;

                Ray ray = cam.ScreenPointToRay(pointerPos);

                if (Physics.Raycast(ray, out RaycastHit hit, 10f))
                {
                    // Check if clicked/tapped the CPU part or its children
                    Transform hitT = hit.transform;
                    if (hitT == cpuSlot.InstalledPartTransform || hitT.IsChildOf(cpuSlot.InstalledPartTransform))
                    {
                        ApplyThermalPaste();
                    }
                }
            }
        }

        /// <summary>
        /// Applies thermal compound onto the center of the seated CPU heat spreader.
        /// </summary>
        public void ApplyThermalPaste()
        {
            MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            if (cpuSlot == null || !cpuSlot.IsOccupied || cpuSlot.InstalledPartTransform == null)
            {
                UI.FeedbackToastUI.Show("Cannot Apply Thermal Paste: No Processor Seated in Socket!", true);
                return;
            }

            MountSlot coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);
            if (coolerSlot != null && coolerSlot.IsOccupied)
            {
                UI.FeedbackToastUI.Show("Cannot Apply Paste: Cooler is already mounted! Remove cooler first.", true);
                return;
            }

            Transform cpuTransform = cpuSlot.InstalledPartTransform;

            // Destroy existing blob if any
            if (activePasteBlob != null)
            {
                SafeDestroy(activePasteBlob);
                activePasteBlob = null;
            }

            // Remove any existing viewport decal objects
            RemoveAllViewportPasteDecals();

            // Thermal paste installation logic is maintained without showing the mesh in the viewport
            activePasteBlob = null;
            isPasteApplied = true;

            PlaySquishSound();

            UI.FeedbackToastUI.Show("Thermal Paste Applied: Arctic Silver 5 spread evenly across CPU IHS.", false);
            Debug.Log("[ThermalPasteManager] Thermal paste successfully applied (viewport object hidden).");

            OnThermalPasteChanged?.Invoke(true);
            UpdateHUDButtonVisuals();
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void RemoveAllViewportPasteDecals()
        {
            var allDecals = GameObject.FindObjectsByType<Transform>(FindObjectsInactive.Include);
            foreach (var t in allDecals)
            {
                if (t != null && (t.name.Contains("ThermalPasteDecal") || t.name.Contains("PasteDot")))
                {
                    SafeDestroy(t.gameObject);
                }
            }
        }

        private GameObject CreatePasteBlobMesh(Transform parentCpu)
        {
            // Do not show thermal paste in viewport
            return null;
        }

        private void CreateSingleBlobDot(Transform parent, Vector3 localPos, Vector3 localScale)
        {
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "PasteDot";
            dot.transform.SetParent(parent, false);
            dot.transform.localPosition = localPos;
            dot.transform.localScale = localScale;

            // Remove collider so it doesn't block clicks
            var col = dot.GetComponent<Collider>();
            if (col != null) Destroy(col);

            // Silver-gray thermal paste compound material
            var mr = dot.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
                Material mat = new Material(s);
                mat.color = new Color(0.72f, 0.74f, 0.77f, 1f); // Metallic silver gray
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.65f);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.40f);
                mr.material = mat;
            }
        }

        private Bounds CalculateLocalBounds(Transform target)
        {
            var renderers = target.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) return new Bounds(Vector3.zero, new Vector3(0.04f, 0.006f, 0.04f));

            Bounds b = new Bounds(target.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
            foreach (var r in renderers)
            {
                b.Encapsulate(target.InverseTransformPoint(r.bounds.min));
                b.Encapsulate(target.InverseTransformPoint(r.bounds.max));
            }
            return b;
        }

        public void ResetPaste()
        {
            isPasteApplied = false;
            if (activePasteBlob != null)
            {
                SafeDestroy(activePasteBlob);
                activePasteBlob = null;
            }
            RemoveAllViewportPasteDecals();
            OnThermalPasteChanged?.Invoke(false);
            UpdateHUDButtonVisuals();
        }

        #region HUD UI Syringe Button Management

        public void EnsureHUDButton()
        {
            if (syringeButton != null) return;

            // Try to find or add into SystemControlsBar
            var bar = GameObject.Find("SystemControlsBar");
            if (bar != null)
            {
                var existing = bar.transform.Find("Btn_ThermalPaste");
                if (existing != null)
                {
                    syringeButton = existing.GetComponent<Button>();
                }
                else
                {
                    // Clone one of the existing buttons in SystemControlsBar
                    var templateBtn = bar.transform.Find("Btn_SidePanel") ?? bar.transform.Find("Btn_ConnectCables");
                    if (templateBtn != null)
                    {
                        var newBtnGo = Instantiate(templateBtn.gameObject, bar.transform, false);
                        newBtnGo.name = "Btn_ThermalPaste";
                        syringeButton = newBtnGo.GetComponent<Button>();
                    }
                    else
                    {
                        var newBtnGo = new GameObject("Btn_ThermalPaste");
                        newBtnGo.transform.SetParent(bar.transform, false);
                        var rt = newBtnGo.AddComponent<RectTransform>();
                        rt.sizeDelta = new Vector2(170f, 42f);
                        syringeButtonImage = newBtnGo.AddComponent<Image>();
                        syringeButton = newBtnGo.AddComponent<Button>();

                        var textGo = new GameObject("Text");
                        textGo.transform.SetParent(newBtnGo.transform, false);
                        var trt = textGo.AddComponent<RectTransform>();
                        trt.anchorMin = Vector2.zero;
                        trt.anchorMax = Vector2.one;
                        trt.sizeDelta = Vector2.zero;
                        syringeButtonText = textGo.AddComponent<TextMeshProUGUI>();
                        syringeButtonText.fontSize = 12f;
                        syringeButtonText.alignment = TextAlignmentOptions.Center;
                        syringeButtonText.raycastTarget = false;
                    }
                }
            }

            if (syringeButton != null)
            {
                syringeButtonImage = syringeButton.GetComponent<Image>();
                syringeButtonText = syringeButton.GetComponentInChildren<TextMeshProUGUI>();
                syringeButton.onClick.RemoveAllListeners();
                syringeButton.onClick.AddListener(OnSyringeButtonClicked);
            }
        }

        private void OnSyringeButtonClicked()
        {
            ApplyThermalPaste();
        }

        public void UpdateHUDButtonVisuals()
        {
            EnsureHUDButton();
            if (syringeButton == null) return;

            MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            bool hasCPU = cpuSlot != null && cpuSlot.IsOccupied && cpuSlot.InstalledPartTransform != null;

            MountSlot coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);
            bool hasCooler = coolerSlot != null && coolerSlot.IsOccupied;

            if (!hasCPU)
            {
                // No CPU seated
                syringeButton.interactable = false;
                if (syringeButtonText != null) syringeButtonText.text = "PASTE: NO CPU";
                if (syringeButtonImage != null) syringeButtonImage.color = new Color(0.20f, 0.22f, 0.26f, 0.70f);
            }
            else if (hasCooler)
            {
                // Cooler installed
                syringeButton.interactable = false;
                if (syringeButtonText != null) syringeButtonText.text = isPasteApplied ? "PASTE: APPLIED [✓]" : "PASTE: BLOCKED (COOLER)";
                if (syringeButtonImage != null) syringeButtonImage.color = isPasteApplied ? new Color(0.12f, 0.55f, 0.35f, 0.85f) : new Color(0.55f, 0.20f, 0.20f, 0.85f);
            }
            else if (isPasteApplied)
            {
                // Seated & Paste Applied
                syringeButton.interactable = true;
                if (syringeButtonText != null) syringeButtonText.text = "PASTE APPLIED [✓]";
                if (syringeButtonImage != null) syringeButtonImage.color = new Color(0.10f, 0.60f, 0.40f, 0.95f); // Rich green
            }
            else
            {
                // Seated & Paste Needed!
                syringeButton.interactable = true;
                if (syringeButtonText != null) syringeButtonText.text = "APPLY PASTE [SYRINGE]";
                // Subtle pulse to draw attention
                float pulse = (Mathf.Sin(Time.time * 4f) + 1f) * 0.5f;
                Color baseColor = new Color(0.20f, 0.55f, 0.85f, 0.95f);
                Color highlightColor = new Color(0.0f, 0.80f, 1.0f, 1f);
                if (syringeButtonImage != null) syringeButtonImage.color = Color.Lerp(baseColor, highlightColor, pulse);
            }
        }

        #endregion

        #region Audio

        private void PlaySquishSound()
        {
            if (audioSource == null) return;

            int sampleRate = 44100;
            float duration = 0.25f;
            int samples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(42);

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float freq = Mathf.Lerp(450f, 180f, t);
                float env = Mathf.Sin(t * Mathf.PI);
                float squishNoise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.15f * env;
                float tone = Mathf.Sin(2f * Mathf.PI * freq * (float)i / sampleRate) * 0.3f * env;
                data[i] = tone + squishNoise;
            }

            var clip = AudioClip.Create("PasteApplicationSquish", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            audioSource.PlayOneShot(clip, 0.75f);
        }

        #endregion
    }
}

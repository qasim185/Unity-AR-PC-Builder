using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

namespace Knowledge
{
    /// <summary>
    /// Interactive Knowledge View inspector with clean auto-sized part info HUD,
    /// open-side studio camera framing, and Windows TTS Voice Guide.
    /// </summary>
    public class KnowledgePartInspector : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private Camera inspectCamera;
        [SerializeField] private Transform overviewTarget;
        [SerializeField] private KnowledgeARModeController arModeController;
        [SerializeField] private SciFiCalloutLine calloutLine;
        [SerializeField] private WindowsVoiceAssistant voiceAssistant;

        [Header("Studio Camera Settings")]
        [SerializeField] private float overviewDistance = 2.4f;
        [SerializeField] private float overviewYaw = 200f; // Faces +Z open tempered-glass interior
        [SerializeField] private float overviewPitch = 14f;
        [SerializeField] private float minDistance = 0.45f;
        [SerializeField] private float maxDistance = 7.0f;
        [SerializeField] private float orbitSensitivity = 0.22f;
        [SerializeField] private float zoomSensitivity = 0.003f;
        [SerializeField] private float focusLerpSpeed = 6.5f;

        [Header("Holographic Scan Pulse")]
        [SerializeField] private Color pulseCyanColor = new Color(0.0f, 0.941f, 1.0f, 1.0f);
        [SerializeField] private Color pulseElectricBlue = new Color(0.10f, 0.45f, 1.0f, 1.0f);
        [SerializeField] private float pulseMinIntensity = 0.35f;
        [SerializeField] private float pulseMaxIntensity = 1.15f;
        [SerializeField] private float pulseSpeed = 2.6f;

        // UI references
        private Canvas hudCanvas;
        private GameObject popupCard;
        private RectTransform popupCardRect;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI categoryText;
        private TextMeshProUGUI whatItDoesText;
        private TextMeshProUGUI compatibilityText;
        private Button arModeButton;
        private TextMeshProUGUI arModeButtonText;
        private Button voiceButton;
        private TextMeshProUGUI voiceButtonText;
        private TextMeshProUGUI statusBannerText;

        // Procedural Sci-Fi Lock-On Audio
        private AudioSource sfxSource;
        private AudioClip lockOnChirpClip;

        // Orbit & focus state
        private Vector3 currentFocusPoint;
        private Vector3 targetFocusPoint;
        private float currentDistance;
        private float targetDistance;
        private float yaw;
        private float pitch;

        // Pointer drag detection
        private Vector2 pointerDownPos;
        private Vector2 lastPointerPos;
        private bool isDraggingOrbit;
        private bool wasTwoFingerPinching;

        // Highlight cache
        private KnowledgePartData selectedPart;
        private readonly List<MaterialHighlightBackup> highlightedMaterials = new List<MaterialHighlightBackup>();
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private struct MaterialHighlightBackup
        {
            public Material material;
            public Color originalEmission;
            public bool hadEmissionKeyword;
        }

        public KnowledgePartData SelectedPart => selectedPart;
        public bool IsPopupVisible => popupCard != null && popupCard.activeSelf;
        public SciFiCalloutLine CalloutLine => calloutLine;
        public WindowsVoiceAssistant VoiceAssistant => voiceAssistant;
        public float CurrentYaw => yaw;
        public float CurrentPitch => pitch;

        private void Awake()
        {
            EnsureEventSystem();
            if (inspectCamera == null) inspectCamera = Camera.main;
            if (arModeController == null) arModeController = FindAnyObjectByType<KnowledgeARModeController>();
            if (calloutLine == null) calloutLine = GetComponent<SciFiCalloutLine>() ?? gameObject.AddComponent<SciFiCalloutLine>();
            if (voiceAssistant == null) voiceAssistant = GetComponent<WindowsVoiceAssistant>() ?? gameObject.AddComponent<WindowsVoiceAssistant>();
            if (overviewTarget == null)
            {
                var root = GameObject.Find("Blender_PC_Root");
                if (root != null) overviewTarget = root.transform;
            }
            EnsureLockOnAudio();
        }

        private void Start()
        {
            EnsureEventSystem();
            EnsureUpdatedGLBPartsInspectable();
            EnsureUI();
            ComputeDefaultOverviewFocus();
            SnapCameraToTargets();

            if (arModeController != null)
            {
                arModeController.OnARModeChanged += HandleARModeChanged;
                HandleARModeChanged(arModeController.IsARModeActive);
            }

            if (voiceAssistant != null)
            {
                voiceAssistant.OnVoiceEnabledChanged += HandleVoiceToggled;
                HandleVoiceToggled(voiceAssistant.isVoiceEnabled);
            }
        }

        private void OnDestroy()
        {
            ClearHighlight();
            if (arModeController != null) arModeController.OnARModeChanged -= HandleARModeChanged;
            if (voiceAssistant != null) voiceAssistant.OnVoiceEnabledChanged -= HandleVoiceToggled;
        }

        private void Update()
        {
            if (statusBannerText != null && arModeController != null)
            {
                bool showBanner = arModeController.IsARModeActive && !string.IsNullOrEmpty(arModeController.StatusMessage);
                statusBannerText.gameObject.SetActive(showBanner);
                if (showBanner) statusBannerText.text = arModeController.StatusMessage;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                ClosePopupAndReset();
            }

            HandlePointerInput();
            UpdateStudioCamera();
            UpdateHolographicScanPulse();
        }

        private void UpdateHolographicScanPulse()
        {
            if (selectedPart == null || highlightedMaterials.Count == 0) return;

            float pulse = Mathf.PingPong(Time.time * pulseSpeed, 1f);
            Color tint = Color.Lerp(pulseElectricBlue, pulseCyanColor, pulse);
            float intensity = Mathf.Lerp(pulseMinIntensity, pulseMaxIntensity, pulse);
            Color finalEmission = tint * intensity;

            for (int i = 0; i < highlightedMaterials.Count; i++)
            {
                var mat = highlightedMaterials[i].material;
                if (mat != null)
                {
                    mat.SetColor(EmissionColorId, finalEmission);
                }
            }
        }

        private void ComputeDefaultOverviewFocus()
        {
            if (overviewTarget != null)
            {
                // Frame active hardware inside the chassis
                var parts = overviewTarget.GetComponentsInChildren<KnowledgePartData>(false);
                if (parts.Length > 0)
                {
                    Bounds b = parts[0].GetWorldBounds();
                    for (int i = 1; i < parts.Length; i++)
                    {
                        b.Encapsulate(parts[i].GetWorldBounds());
                    }
                    targetFocusPoint = b.center;
                    float radius = Mathf.Max(b.extents.magnitude, 0.55f);
                    overviewDistance = Mathf.Clamp(radius * 2.25f, 1.8f, 4.2f);
                }
                else
                {
                    targetFocusPoint = overviewTarget.position + Vector3.up * 0.52f;
                }
            }
            else
            {
                targetFocusPoint = new Vector3(0f, 0.52f, 0f);
            }

            targetDistance = overviewDistance;
            yaw = overviewYaw;
            pitch = overviewPitch;
        }

        private void SnapCameraToTargets()
        {
            currentFocusPoint = targetFocusPoint;
            currentDistance = targetDistance;
            ApplyStudioCameraTransform();
        }

        private void HandlePointerInput()
        {
            // 1. Two-finger Pinch-to-Zoom on mobile touchscreens
            if (Core.UnifiedPointerInput.GetTwoFingerPinchAndPan(out float pinchDeltaPx, out _))
            {
                pointerDownPos = new Vector2(-9999f, -9999f);
                isDraggingOrbit = false;
                wasTwoFingerPinching = true;

                if (!IsARActive() && Mathf.Abs(pinchDeltaPx) > 0.01f)
                {
                    targetDistance = Mathf.Clamp(targetDistance - pinchDeltaPx * 0.0055f, minDistance, maxDistance);
                }
                return;
            }

            if (wasTwoFingerPinching)
            {
                if (Core.UnifiedPointerInput.GetActiveTouchCount() == 0)
                {
                    wasTwoFingerPinching = false;
                }
                return;
            }

            // 2. Desktop Mouse right-drag orbit & scroll wheel zoom
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 mPos = mouse.position.ReadValue();
                bool mouseOverUI = Core.UnifiedPointerInput.IsScreenPointOverUI(mPos);

                if (!IsARActive() && !mouseOverUI && mouse.rightButton.isPressed)
                {
                    Vector2 mDelta = mouse.delta.ReadValue();
                    yaw += mDelta.x * orbitSensitivity;
                    pitch = Mathf.Clamp(pitch - mDelta.y * orbitSensitivity, -15f, 75f);
                }

                if (!IsARActive() && !mouseOverUI)
                {
                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f)
                    {
                        targetDistance = Mathf.Clamp(targetDistance - scroll * zoomSensitivity, minDistance, maxDistance);
                    }
                }
            }

            // 3. Unified Primary Pointer (1-Finger Touch on Android/iOS OR Left-Mouse on PC)
            if (!Core.UnifiedPointerInput.GetPrimaryPointer(
                out Vector2 pos,
                out Vector2 delta,
                out bool wasPressed,
                out bool isHeld,
                out bool wasReleased,
                out bool isTouch))
            {
                return;
            }

            bool overUI = Core.UnifiedPointerInput.IsScreenPointOverUI(pos);

            if (wasPressed)
            {
                if (!overUI)
                {
                    pointerDownPos = pos;
                    lastPointerPos = pos;
                    isDraggingOrbit = false;
                }
                else
                {
                    pointerDownPos = new Vector2(-9999f, -9999f);
                }
            }
            else if (isHeld && pointerDownPos.x > -9000f)
            {
                if (delta.sqrMagnitude < 0.0001f)
                {
                    delta = pos - lastPointerPos;
                }
                lastPointerPos = pos;

                float dragThresholdSq = isTouch ? 144f : 36f; // 12px for finger taps, 6px for mouse
                if ((pos - pointerDownPos).sqrMagnitude > dragThresholdSq)
                {
                    isDraggingOrbit = true;
                }

                if (isDraggingOrbit && !IsARActive())
                {
                    float sens = isTouch ? orbitSensitivity * 1.15f : orbitSensitivity;
                    yaw += delta.x * sens;
                    pitch = Mathf.Clamp(pitch - delta.y * sens, -15f, 75f);
                }
            }
            else if (wasReleased && pointerDownPos.x > -9000f)
            {
                if (!isDraggingOrbit && !overUI)
                {
                    TryInspectAtScreenPoint(pos);
                }
                pointerDownPos = new Vector2(-9999f, -9999f);
                isDraggingOrbit = false;
            }
        }

        private void UpdateStudioCamera()
        {
            if (IsARActive() || inspectCamera == null) return;

            float t = 1f - Mathf.Exp(-focusLerpSpeed * Time.deltaTime);
            currentFocusPoint = Vector3.Lerp(currentFocusPoint, targetFocusPoint, t);
            currentDistance = Mathf.Lerp(currentDistance, targetDistance, t);
            ApplyStudioCameraTransform();
        }

        private void ApplyStudioCameraTransform()
        {
            if (inspectCamera == null) return;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            inspectCamera.transform.position = currentFocusPoint + rot * new Vector3(0f, 0f, -currentDistance);
            inspectCamera.transform.LookAt(currentFocusPoint);
        }

        private bool IsARActive()
        {
            return arModeController != null && arModeController.IsARModeActive;
        }

        public Camera GetCurrentCamera()
        {
            return arModeController != null ? arModeController.ActiveCamera : inspectCamera;
        }

        public void TryInspectAtScreenPoint(Vector2 screenPoint)
        {
            Camera cam = GetCurrentCamera();
            if (cam == null) return;

            Ray ray = cam.ScreenPointToRay(screenPoint);
            int mask = ~(1 << LayerMask.NameToLayer("Ignore Raycast"));
            RaycastHit[] hits = Physics.RaycastAll(ray, 200f, mask);

            // In AR Mode (especially mid-air hand pinching), add a tight 2.8cm SphereCast fallback
            // so small components like SSD, RAM, CPU, and heatsink edges are effortless to select!
            if ((hits == null || hits.Length == 0) && IsARActive())
            {
                hits = Physics.SphereCastAll(ray, 0.028f, 200f, mask);
            }
            if (hits == null || hits.Length == 0) return;

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            KnowledgePartData bestInterior = null;
            KnowledgePartData bestMotherboard = null;
            KnowledgePartData bestChassis = null;

            foreach (var hit in hits)
            {
                var part = hit.collider.GetComponentInParent<KnowledgePartData>();
                if (part == null || !part.gameObject.activeInHierarchy) continue;

                string cat = (part.category ?? "").Trim();
                if (string.Equals(cat, "Chassis", StringComparison.OrdinalIgnoreCase))
                {
                    if (bestChassis == null) bestChassis = part;
                }
                else if (string.Equals(cat, "Motherboard", StringComparison.OrdinalIgnoreCase))
                {
                    if (bestMotherboard == null) bestMotherboard = part;
                }
                else
                {
                    if (bestInterior == null) bestInterior = part;
                    break; // Closest interior/specific component (e.g. SSD, CPU, RAM, GPU, Cooler, PSU, Fans)
                }
            }

            KnowledgePartData chosen = bestInterior ?? bestMotherboard ?? bestChassis;
            if (chosen != null)
            {
                InspectPart(chosen);
            }
        }

        public void InspectPart(KnowledgePartData part)
        {
            if (part == null) return;

            ClearHighlight();
            selectedPart = part;
            ApplyHighlight(part);

            // Smoothly dolly/zoom studio camera toward part's own MeshRenderer bounds center
            var mr = part.GetComponent<MeshRenderer>();
            Bounds b = mr != null ? mr.bounds : part.GetWorldBounds();
            targetFocusPoint = b.center;
            float partRadius = Mathf.Max(b.extents.magnitude, 0.14f);
            targetDistance = Mathf.Clamp(partRadius * 3.1f, minDistance, maxDistance * 0.55f);

            // Populate & show auto-sized KnowledgeInfoHUD (clean part info only, no target lock)
            EnsureUI();
            if (titleText != null) titleText.text = part.partName;
            if (categoryText != null) categoryText.text = string.IsNullOrEmpty(part.category) ? "Hardware" : part.category;
            if (whatItDoesText != null) whatItDoesText.text = part.whatItDoes;
            if (compatibilityText != null) compatibilityText.text = part.compatibilityInfo;

            if (popupCard != null)
            {
                popupCard.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(popupCardRect);
            }

            Camera cam = GetCurrentCamera();
            if (calloutLine != null) calloutLine.Attach(part, cam, popupCardRect, hudCanvas);

            PlayLockOnChirp();

            if (voiceAssistant != null && voiceAssistant.isVoiceEnabled)
            {
                voiceAssistant.SpeakPartSummary(part);
            }
        }

        public void ClosePopup()
        {
            ClearHighlight();
            selectedPart = null;
            if (calloutLine != null) calloutLine.Detach();
            if (voiceAssistant != null) voiceAssistant.StopSpeaking();
            if (popupCard != null) popupCard.SetActive(false);
        }

        public void ResetCamera()
        {
            if (IsARActive() && arModeController != null)
            {
                arModeController.ResetFloorPlacement();
                return;
            }
            ComputeDefaultOverviewFocus();
        }

        public void ClosePopupAndReset()
        {
            ClosePopup();
            ResetCamera();
        }

        private void ApplyHighlight(KnowledgePartData part)
        {
            if (part == null) return;
            var renderers = part.GetComponentsInChildren<Renderer>(true);
            foreach (var rend in renderers)
            {
                var mats = rend.materials;
                foreach (var mat in mats)
                {
                    if (mat == null || !mat.HasProperty(EmissionColorId)) continue;

                    highlightedMaterials.Add(new MaterialHighlightBackup
                    {
                        material = mat,
                        originalEmission = mat.GetColor(EmissionColorId),
                        hadEmissionKeyword = mat.IsKeywordEnabled("_EMISSION")
                    });

                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor(EmissionColorId, pulseCyanColor * pulseMaxIntensity);
                }
            }
        }

        private void ClearHighlight()
        {
            foreach (var backup in highlightedMaterials)
            {
                if (backup.material == null) continue;
                backup.material.SetColor(EmissionColorId, backup.originalEmission);
                if (!backup.hadEmissionKeyword)
                {
                    backup.material.DisableKeyword("_EMISSION");
                }
            }
            highlightedMaterials.Clear();
        }

        private void HandleARModeChanged(bool arActive)
        {
            Camera cam = GetCurrentCamera();
            if (calloutLine != null) calloutLine.SetActiveCamera(cam);

            if (arModeButtonText != null)
            {
                arModeButtonText.text = arActive ? "AR Mode: ON" : "AR Mode: OFF";
            }
            if (arModeButton != null)
            {
                var img = arModeButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = arActive
                        ? new Color(0.06f, 0.58f, 0.50f, 0.95f)
                        : new Color(0.10f, 0.34f, 0.62f, 0.95f);
                }
            }
        }

        private void HandleVoiceToggled(bool enabled)
        {
            if (voiceButtonText != null)
            {
                voiceButtonText.text = enabled ? "Voice Guide: ON" : "Voice Guide: OFF";
            }
            if (voiceButton != null)
            {
                var img = voiceButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = enabled
                        ? new Color(0.08f, 0.52f, 0.44f, 0.95f)
                        : new Color(0.24f, 0.26f, 0.32f, 0.92f);
                }
            }
        }

        private void EnsureLockOnAudio()
        {
            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0f;
                sfxSource.volume = 0.22f;
            }

            if (lockOnChirpClip == null)
            {
                int sampleRate = 44100;
                int sampleCount = Mathf.RoundToInt(sampleRate * 0.14f);
                float[] samples = new float[sampleCount];
                for (int i = 0; i < sampleCount; i++)
                {
                    float t = (float)i / sampleRate;
                    float progress = (float)i / sampleCount;
                    float freq = progress < 0.45f ? 1180f : 1760f;
                    float env = Mathf.Sin(progress * Mathf.PI);
                    samples[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.45f;
                }
                lockOnChirpClip = AudioClip.Create("SciFiLockOnChirp", sampleCount, 1, sampleRate, false);
                lockOnChirpClip.SetData(samples, 0);
            }
        }

        private void PlayLockOnChirp()
        {
            if (sfxSource != null && lockOnChirpClip != null)
            {
                sfxSource.PlayOneShot(lockOnChirpClip);
            }
        }

        /// <summary>
        /// Ensures any swapped/updated mesh nodes inside full pc.glb (such as replacing ASUS TUF with MSI B450 TOMAHAWK MAX)
        /// automatically have a Collider and KnowledgePartData so they remain clickable in both Studio and AR modes.
        /// </summary>
        private void EnsureUpdatedGLBPartsInspectable()
        {
            if (overviewTarget == null) return;

            // Grab an existing motherboard voice clip from anywhere in the scene so Android voice narration works too
            AudioClip moboVoiceClip = null;
            var existingKpds = FindObjectsByType<KnowledgePartData>(FindObjectsInactive.Include);
            for (int i = 0; i < existingKpds.Length; i++)
            {
                if (existingKpds[i] != null &&
                    string.Equals(existingKpds[i].category, "Motherboard", StringComparison.OrdinalIgnoreCase) &&
                    existingKpds[i].voiceClip != null)
                {
                    moboVoiceClip = existingKpds[i].voiceClip;
                    break;
                }
            }

            var renderers = overviewTarget.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (r.GetComponent<KnowledgePartData>() != null) continue;

                string n = r.name.ToLowerInvariant();
                if (n.Contains("msi") || n.Contains("b450") || n.Contains("tomahawk") ||
                    n.Contains("asus") || n.Contains("b660") || n.Contains("z490") || n.Contains("x570") || n.Contains("nzxt"))
                {
                    // Attach a tight BoxCollider matching mesh bounds if missing
                    if (r.GetComponent<Collider>() == null)
                    {
                        var bc = r.gameObject.AddComponent<BoxCollider>();
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            Bounds mb = mf.sharedMesh.bounds;
                            bc.center = mb.center;
                            // Pad thin PCB axis slightly so finger taps & raycasts hit reliably
                            bc.size = new Vector3(
                                Mathf.Max(mb.size.x, 0.06f),
                                Mathf.Max(mb.size.y, 0.06f),
                                Mathf.Max(mb.size.z, 0.06f));
                        }
                    }

                    var kpd = r.gameObject.AddComponent<KnowledgePartData>();
                    string cleanName = r.name.Replace(".001", "").Replace(".002", "").Trim();
                    kpd.partName = cleanName;
                    kpd.category = "Motherboard";
                    kpd.whatItDoes = "The central printed circuit board connecting the CPU, RAM, GPU, storage drives, VRM power delivery, and I/O ports into one unified PC system.";
                    kpd.compatibilityInfo = n.Contains("b450")
                        ? "ATX form factor with AM4 CPU socket, 4x DDR4 DIMM slots, M.2 NVMe slot, and PCIe x16 graphics slot."
                        : "Must match your case form factor (ATX / Micro-ATX), CPU socket, and DDR4/DDR5 memory generation.";
                    kpd.voiceClip = moboVoiceClip;

                    Debug.Log($"[KnowledgePartInspector] Auto-bound clickable KnowledgePartData + BoxCollider to updated board '{r.name}'.");
                }
            }
        }

        private void EnsureEventSystem()
        {
            var es = FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                var go = new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
                go.transform.SetParent(null);
            }
            else
            {
                // Ensure EventSystem uses InputSystemUIInputModule (not legacy StandaloneInputModule which throws on Android)
                var legacy = es.GetComponent<StandaloneInputModule>();
                if (legacy != null) Destroy(legacy);
                if (es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>() == null)
                {
                    es.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                }
            }
        }

        private void EnsureUI()
        {
            if (hudCanvas != null && popupCard != null) return;

            var existingCanvas = GameObject.Find("KnowledgeViewCanvas");
            if (existingCanvas != null)
            {
                hudCanvas = existingCanvas.GetComponent<Canvas>();
            }

            bool isMobile = Application.isMobilePlatform;

            if (hudCanvas == null)
            {
                var canvasGo = new GameObject("KnowledgeViewCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                hudCanvas = canvasGo.GetComponent<Canvas>();
                hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = isMobile ? new Vector2(1280f, 720f) : new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = isMobile ? 1.0f : 0.5f;
            }

            for (int i = hudCanvas.transform.childCount - 1; i >= 0; i--)
            {
                Destroy(hudCanvas.transform.GetChild(i).gameObject);
            }

            float btnH = isMobile ? 54f : 44f;
            float btnFont = isMobile ? 16.5f : 15f;
            float sidePad = isMobile ? 64f : 40f;

            // --- TOP HUD BAR ---
            var topBar = new GameObject("TopHUDBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            topBar.transform.SetParent(hudCanvas.transform, false);
            var topRt = topBar.GetComponent<RectTransform>();
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = new Vector2(0f, isMobile ? -12f : -18f);
            topRt.sizeDelta = new Vector2(-sidePad, btnH + 4f);

            var topLayout = topBar.GetComponent<HorizontalLayoutGroup>();
            topLayout.spacing = isMobile ? 12f : 12f;
            topLayout.childAlignment = TextAnchor.MiddleLeft;
            topLayout.childForceExpandWidth = false;
            topLayout.childForceExpandHeight = true;

            var backBtn = CreateButton(topBar.transform, "BtnBackToBuild", isMobile ? "Back to Build" : "Back to Interactive Build", new Color(0.08f, 0.16f, 0.28f, 0.94f), isMobile ? 185f : 240f, btnH, btnFont);
            backBtn.onClick.AddListener(KnowledgeSceneNavigation.LoadInteractiveBuild);

            arModeButton = CreateButton(topBar.transform, "BtnARMode", "AR Mode: OFF", new Color(0.10f, 0.34f, 0.62f, 0.95f), isMobile ? 175f : 165f, btnH, btnFont);
            arModeButtonText = arModeButton.GetComponentInChildren<TextMeshProUGUI>();
            arModeButton.onClick.AddListener(() => arModeController?.ToggleARMode());

            voiceButton = CreateButton(topBar.transform, "BtnVoiceGuide", isMobile ? "Voice: ON" : "Voice Guide: ON", new Color(0.08f, 0.52f, 0.44f, 0.95f), isMobile ? 155f : 180f, btnH, btnFont);
            voiceButtonText = voiceButton.GetComponentInChildren<TextMeshProUGUI>();
            voiceButton.onClick.AddListener(() => voiceAssistant?.ToggleVoice());

            var resetBtn = CreateButton(topBar.transform, "BtnResetCamera", isMobile ? "Reset" : "Reset Camera", new Color(0.06f, 0.42f, 0.52f, 0.95f), isMobile ? 130f : 155f, btnH, btnFont);
            resetBtn.onClick.AddListener(ClosePopupAndReset);

            if (!isMobile)
            {
                var hintGo = new GameObject("HintText", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                hintGo.transform.SetParent(topBar.transform, false);
                hintGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
                var hintTmp = hintGo.GetComponent<TextMeshProUGUI>();
                hintTmp.text = "Knowledge View  |  Click any PC part to inspect  •  Drag to orbit  •  Scroll to zoom";
                hintTmp.fontSize = 14f;
                hintTmp.alignment = TextAlignmentOptions.MidlineRight;
                hintTmp.color = new Color(0.45f, 0.92f, 1.0f, 0.92f);
            }

            // AR Status Banner
            var bannerGo = new GameObject("ARStatusBanner", typeof(RectTransform), typeof(TextMeshProUGUI));
            bannerGo.transform.SetParent(hudCanvas.transform, false);
            var bannerRt = bannerGo.GetComponent<RectTransform>();
            bannerRt.anchorMin = new Vector2(0.08f, 1f);
            bannerRt.anchorMax = new Vector2(0.92f, 1f);
            bannerRt.pivot = new Vector2(0.5f, 1f);
            bannerRt.anchoredPosition = new Vector2(0f, isMobile ? -76f : -74f);
            bannerRt.sizeDelta = new Vector2(0f, isMobile ? 42f : 34f);
            statusBannerText = bannerGo.GetComponent<TextMeshProUGUI>();
            statusBannerText.fontSize = isMobile ? 18f : 15f;
            statusBannerText.fontStyle = FontStyles.Bold;
            statusBannerText.alignment = TextAlignmentOptions.Center;
            statusBannerText.color = new Color(0.0f, 0.941f, 1.0f, 1f);
            bannerGo.SetActive(false);

            // --- AUTO-SIZED INFOGRAPHIC HUD (KnowledgeInfoHUD) ---
            popupCard = new GameObject("KnowledgeInfoHUD", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            popupCard.transform.SetParent(hudCanvas.transform, false);
            popupCardRect = popupCard.GetComponent<RectTransform>();
            popupCardRect.anchorMin = new Vector2(1f, 0.5f);
            popupCardRect.anchorMax = new Vector2(1f, 0.5f);
            popupCardRect.pivot = new Vector2(1f, 0.5f);
            popupCardRect.anchoredPosition = new Vector2(isMobile ? -24f : -32f, -14f);
            popupCardRect.sizeDelta = new Vector2(isMobile ? 450f : 430f, 100f); // Height controlled by ContentSizeFitter

            popupCard.GetComponent<Image>().color = new Color(8f / 255f, 18f / 255f, 32f / 255f, 0.92f);
            var outline = popupCard.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0.941f, 1f, 0.88f);
            outline.effectDistance = new Vector2(1.8f, -1.8f);

            var vLayout = popupCard.GetComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(22, 22, 20, 20);
            vLayout.spacing = 12f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            var fitter = popupCard.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            categoryText = CreateAutoText(popupCard.transform, "TechHeader", "Component Info", isMobile ? 15f : 12.5f, FontStyles.Bold, new Color(0f, 0.941f, 1f, 1f));
            titleText = CreateAutoText(popupCard.transform, "PartTitle", "Component Name", isMobile ? 24f : 21f, FontStyles.Bold, Color.white);

            CreateAutoText(popupCard.transform, "LblWhatItDoes", "What It Does", isMobile ? 14.5f : 12f, FontStyles.Bold, new Color(0.30f, 0.88f, 1.0f, 1f));
            whatItDoesText = CreateAutoText(popupCard.transform, "WhatItDoesBody", "", isMobile ? 17f : 14.5f, FontStyles.Normal, new Color(0.88f, 0.95f, 1.0f, 0.95f));

            CreateAutoText(popupCard.transform, "LblCompat", "Compatibility", isMobile ? 14.5f : 12f, FontStyles.Bold, new Color(0.20f, 0.95f, 0.72f, 1f));
            compatibilityText = CreateAutoText(popupCard.transform, "CompatBody", "", isMobile ? 17f : 14.5f, FontStyles.Normal, new Color(0.84f, 0.96f, 0.92f, 0.95f));

            var closeBtn = CreateButton(popupCard.transform, "BtnClose", "Close", new Color(0.10f, 0.25f, 0.38f, 0.95f), isMobile ? 406f : 390f, isMobile ? 50f : 42f, isMobile ? 16.5f : 14f);
            closeBtn.onClick.AddListener(ClosePopup);

            popupCard.SetActive(false);
        }

        private static TextMeshProUGUI CreateAutoText(Transform parent, string name, string text, float size, FontStyles style, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            return tmp;
        }

        private static Button CreateButton(Transform parent, string name, string label, Color bgColor, float width, float height, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement), typeof(Outline));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;
            le.minHeight = height;

            var img = go.GetComponent<Image>();
            img.color = bgColor;

            var btnOutline = go.GetComponent<Outline>();
            btnOutline.effectColor = new Color(0f, 0.941f, 1f, 0.55f);
            btnOutline.effectDistance = new Vector2(1f, -1f);

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = Color.Lerp(bgColor, new Color(0f, 0.941f, 1f, 1f), 0.25f);
            colors.pressedColor = Color.Lerp(bgColor, Color.black, 0.2f);
            btn.colors = colors;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var rt = txtGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8f, 2f);
            rt.offsetMax = new Vector2(-8f, -2f);

            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return btn;
        }
    }
}

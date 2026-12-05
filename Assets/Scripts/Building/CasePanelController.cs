using System;
using System.Collections;
using UnityEngine;
using Core;

namespace Building
{
    /// <summary>
    /// Controls opening and closing the side glass panel of Casing 5.
    /// Supports hotkey [C], UI button toggle, and smooth 0.5s animation (offset X: -0.45m).
    /// Exposes IsPanelOpen property.
    /// </summary>
    public class CasePanelController : MonoBehaviour
    {
        private static CasePanelController _instance;
        public static CasePanelController Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<CasePanelController>();
                    if (_instance == null)
                    {
                        var go = new GameObject("CasePanelController");
                        _instance = go.AddComponent<CasePanelController>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Target Mesh")]
        [Tooltip("The glass side panel mesh transform on Casing 5")]
        [SerializeField] private Transform glassSidePanel;

        [Header("Animation Settings")]
        [Tooltip("Offset applied when opening the panel outward (X: +0.45m)")]
        [SerializeField] private Vector3 openOffset = new Vector3(0.45f, 0f, 0f);

        [Tooltip("Animation duration in seconds")]
        [SerializeField] private float animationDuration = 0.5f;

        [Header("State")]
        [SerializeField] private bool isPanelOpen = false;
        public bool IsPanelOpen
        {
            get => isPanelOpen;
            private set => isPanelOpen = value;
        }

        public Vector3 OpenOffset
        {
            get => openOffset;
            set
            {
                openOffset = value;
                openLocalPosition = closedLocalPosition + openOffset;
            }
        }

        // Positions
        private Vector3 closedLocalPosition;
        private Vector3 openLocalPosition;
        private Quaternion closedLocalRotation;
        private bool isInitialized = false;
        private Coroutine activeAnimationCoroutine;

        // Audio
        private AudioSource audioSource;
        private AudioClip panelSlideClip;

        private void OnValidate()
        {
            // Panel is on positive X side of casing; opening offset must always be positive X outward
            if (openOffset.x < 0f)
            {
                openOffset.x = Mathf.Abs(openOffset.x);
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;

            InitializeAudio();
            InitializeTargetPanel();
        }

        private void Start()
        {
            InitializeTargetPanel();
        }

        private void Update()
        {
            HandleHotkeyInput();
        }

        /// <summary>
        /// Immediately snaps the currently bound glass side panel back to its closed position without animation.
        /// Called before swapping casings so inactive casings never retain shifted open glass bounds.
        /// </summary>
        public void ClosePanelImmediate()
        {
            if (activeAnimationCoroutine != null)
            {
                StopCoroutine(activeAnimationCoroutine);
                activeAnimationCoroutine = null;
            }
            if (isInitialized && glassSidePanel != null)
            {
                glassSidePanel.localPosition = closedLocalPosition;
                glassSidePanel.localRotation = closedLocalRotation;
            }
            isPanelOpen = false;
        }

        /// <summary>
        /// Re-binds this controller to the glass side panel of a newly swapped casing.
        /// </summary>
        public void BindToCasing(GameObject newCasing)
        {
            if (newCasing == null) return;
            ClosePanelImmediate();
            isInitialized = false;
            glassSidePanel = null;

            // Search for glass/panel child on the new casing (first non-MountSlot renderer child)
            Transform found = newCasing.transform.Find("glass_Material_003_0");
            if (found == null)
            {
                for (int i = 0; i < newCasing.transform.childCount; i++)
                {
                    var child = newCasing.transform.GetChild(i);
                    if (child.GetComponent<MountSlot>() != null) continue;
                    string n = child.name.ToLowerInvariant();
                    if (n.Contains("glass") || n.Contains("panel") || n.Contains("plane") || child.GetComponent<MeshRenderer>() != null)
                    {
                        found = child;
                        break;
                    }
                }
            }

            glassSidePanel = found;
            if (glassSidePanel != null)
            {
                closedLocalPosition = glassSidePanel.localPosition;
                closedLocalRotation = glassSidePanel.localRotation;
                // Slide outward away from the casing center along world X (handles glass on +X or -X side)
                float sideSign = (glassSidePanel.position.x < newCasing.transform.position.x - 0.005f) ? -1f : 1f;
                Vector3 localDir = newCasing.transform.InverseTransformDirection(Vector3.right * sideSign) * Mathf.Abs(openOffset.x);
                openLocalPosition = closedLocalPosition + localDir;
                isInitialized = true;
            }
        }

        public void InitializeTargetPanel()
        {
            // Enforce outward positive direction
            if (openOffset.x < 0f)
            {
                openOffset.x = Mathf.Abs(openOffset.x);
            }

            // Rebind automatically if the serialized glass panel belongs to an inactive casing
            if (glassSidePanel != null && !glassSidePanel.gameObject.activeInHierarchy)
            {
                glassSidePanel = null;
                isInitialized = false;
            }

            if (isInitialized && glassSidePanel != null) return;

            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            if (activeCasing != null)
            {
                BindToCasing(activeCasing);
            }
        }

        private void InitializeAudio()
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0.3f;
            audioSource.volume = 0.75f;

            panelSlideClip = GenerateSlideTone(44100);
        }

        private static AudioClip GenerateSlideTone(int sampleRate)
        {
            float duration = 0.25f;
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float decay = 1f - (float)i / totalSamples;
                float freq = Mathf.Lerp(450f, 220f, t / duration);
                samples[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * decay * 0.40f;
            }

            var clip = AudioClip.Create("CasePanelSlideAudio", totalSamples, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void HandleHotkeyInput()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.cKey.wasPressedThisFrame)
            {
                TogglePanel();
            }
        }

        /// <summary>
        /// Toggles the glass panel between open and closed positions.
        /// </summary>
        public bool TogglePanel()
        {
            return SetPanelOpen(!isPanelOpen);
        }

        /// <summary>
        /// Smoothly opens the glass panel (offset X: -0.45m over 0.5s).
        /// </summary>
        public void OpenPanel()
        {
            SetPanelOpen(true);
        }

        /// <summary>
        /// Smoothly slides the glass panel back to closed position.
        /// </summary>
        public void ClosePanel()
        {
            SetPanelOpen(false);
        }

        public bool SetPanelOpen(bool open)
        {
            InitializeTargetPanel();
            if (glassSidePanel == null) return isPanelOpen;

            isPanelOpen = open;

            if (audioSource != null && panelSlideClip != null)
            {
                audioSource.PlayOneShot(panelSlideClip);
            }

            if (activeAnimationCoroutine != null) StopCoroutine(activeAnimationCoroutine);
            activeAnimationCoroutine = StartCoroutine(AnimatePanelCoroutine(open));

            string msg = isPanelOpen ? "Case Glass Panel Opened [C]" : "Case Glass Panel Closed [C]";
            UI.FeedbackToastUI.Show(msg, false);

            return isPanelOpen;
        }

        private IEnumerator AnimatePanelCoroutine(bool targetOpen)
        {
            Vector3 startPos = glassSidePanel.localPosition;
            Vector3 endPos = targetOpen ? openLocalPosition : closedLocalPosition;

            float elapsed = 0f;
            while (elapsed < animationDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / animationDuration);
                // Ease out cubic
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                glassSidePanel.localPosition = Vector3.Lerp(startPos, endPos, ease);
                yield return null;
            }

            glassSidePanel.localPosition = endPos;
            activeAnimationCoroutine = null;
        }
    }
}

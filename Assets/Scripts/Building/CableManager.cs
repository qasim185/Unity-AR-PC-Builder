using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    [System.Serializable]
    public class CableRoute
    {
        public string cableName;
        public Vector3 defaultOrigin;
        public Vector3 defaultDestination;
        public float cableWidth = 0.009f;

        [System.NonSerialized] public LineRenderer lineRenderer;
        [System.NonSerialized] public GameObject socketMarker;
        [System.NonSerialized] public bool isConnected = false;
        [System.NonSerialized] public Coroutine connectCoroutine;
    }

    /// <summary>
    /// Handles interactive sleeved power cables using LineRenderer with curved Bezier paths
    /// and subtle natural gravity droop, interactive click-to-connect socket targets, and
    /// exposes AreCablesConnected state.
    /// </summary>
    public class CableManager : MonoBehaviour
    {
        private static CableManager _instance;
        public static CableManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<CableManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("CableManager");
                        _instance = go.AddComponent<CableManager>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("State")]
        [SerializeField] private bool areCablesConnected = false;
        public bool AreCablesConnected
        {
            get => areCablesConnected;
            private set => areCablesConnected = value;
        }

        // Aliases for compatibility
        public bool IsFullyWired() => AreCablesConnected;
        public bool AllCablesConnected => AreCablesConnected;

        [Header("Cable Configuration")]
        [SerializeField] private Material cableMaterial;
        [SerializeField] private Material socketGlowMaterial;
        [SerializeField] private Material socketConnectedMaterial;
        [SerializeField] private int curveResolution = 32;
        [SerializeField] private float drawDuration = 0.45f;

        [Header("Cable Routes")]
        [SerializeField] private List<CableRoute> cables = new List<CableRoute>();

        // Audio
        private AudioSource audioSource;
        private AudioClip plugClickClip;

        public int ConnectedCount
        {
            get
            {
                int count = 0;
                if (cables != null)
                {
                    foreach (var c in cables) if (c.isConnected) count++;
                }
                return count;
            }
        }

        public int TotalCables => cables != null ? cables.Count : 0;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            InitializeAudio();
        }

        private void Start()
        {
            InitializeDefaultMaterials();
            SetupCables();
            CleanupSocketMarkers();
            UpdateConnectedState();
        }

        private void Update()
        {
            // 3D part clicking for cables disabled: wiring is controlled exclusively via UI toggle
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
            audioSource.volume = 0.85f;

            plugClickClip = GeneratePlugClickTone(44100);
        }

        /// <summary>
        /// Generates a crisp mechanical plug latching/click sound with transient impact and quick decay.
        /// </summary>
        private static AudioClip GeneratePlugClickTone(int sampleRate)
        {
            float duration = 0.05f; // 50ms
            int totalSamples = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * 85f);
                float noise = (UnityEngine.Random.value * 2f - 1f) * 0.40f;
                float snapTone = Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.60f;
                float bodyTone = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.35f;
                samples[i] = Mathf.Clamp((snapTone + bodyTone + noise) * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("CablePlugClick", totalSamples, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void PlayPlugSound()
        {
            Audio.BuildAudioFeedback.Instance?.PlayCableClick();
            if (audioSource != null && plugClickClip != null)
            {
                audioSource.pitch = UnityEngine.Random.Range(0.96f, 1.04f);
                audioSource.PlayOneShot(plugClickClip);
            }
        }

        private void InitializeDefaultMaterials()
        {
            if (cableMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
                cableMaterial = new Material(shader)
                {
                    name = "SleevedBlackBraidedCableMat",
                    color = new Color(0.11f, 0.11f, 0.13f, 1f)
                };
                if (cableMaterial.HasProperty("_Smoothness")) cableMaterial.SetFloat("_Smoothness", 0.35f);
                if (cableMaterial.HasProperty("_Metallic")) cableMaterial.SetFloat("_Metallic", 0.12f);
            }

            if (socketGlowMaterial == null)
            {
                var unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                socketGlowMaterial = new Material(unlitShader)
                {
                    name = "SocketGlowMat",
                    color = new Color(0.0f, 0.85f, 1.0f, 0.85f)
                };
            }

            if (socketConnectedMaterial == null)
            {
                var unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                socketConnectedMaterial = new Material(unlitShader)
                {
                    name = "SocketConnectedMat",
                    color = new Color(0.1f, 0.9f, 0.3f, 0.4f)
                };
            }
        }

        public void SetupCables()
        {
            if (cables != null && cables.Count >= 3 && cables[0].lineRenderer != null) return;

            // Clean up any stale child objects before creating fresh line renderers
            var children = new List<GameObject>();
            foreach (Transform child in transform)
            {
                children.Add(child.gameObject);
            }
            foreach (var go in children)
            {
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }

            cables = new List<CableRoute>
            {
                // Cable 1: 24-Pin Main ATX (cable routing bar behind mobo right edge -> 24-pin header)
                new CableRoute
                {
                    cableName = "24-Pin Main ATX Power",
                    defaultOrigin = new Vector3(-0.105f, 0.770f, 0.085f),
                    defaultDestination = new Vector3(-0.078f, 0.810f, 0.045f),
                    cableWidth = 0.012f
                },
                // Cable 2: 8-Pin EPS CPU (top-rear cable cutout -> motherboard top-left EPS header)
                new CableRoute
                {
                    cableName = "8-Pin EPS CPU Power",
                    defaultOrigin = new Vector3(-0.108f, 0.942f, -0.185f),
                    defaultDestination = new Vector3(-0.078f, 0.910f, -0.178f),
                    cableWidth = 0.007f
                },
                // Cable 3: PCIe 6+2 Pin (PSU shroud front cutout -> GPU outer power header)
                new CableRoute
                {
                    cableName = "PCIe 6+2 Pin GPU Power",
                    defaultOrigin = new Vector3(0.030f, 0.570f, 0.060f),
                    defaultDestination = new Vector3(0.052f, 0.702f, 0.010f),
                    cableWidth = 0.008f
                },
                // Optional Cable 4: SATA Power (PSU modular output -> lower shroud SSD caddy)
                new CableRoute
                {
                    cableName = "SATA SSD Power",
                    defaultOrigin = new Vector3(-0.020f, 0.505f, -0.085f),
                    defaultDestination = new Vector3(-0.020f, 0.505f, 0.075f),
                    cableWidth = 0.006f
                }
            };

            for (int i = 0; i < cables.Count; i++)
            {
                var route = cables[i];
                var cableGo = new GameObject("Cable_" + route.cableName.Replace(" ", "_"));
                cableGo.transform.SetParent(this.transform, false);

                var lr = cableGo.AddComponent<LineRenderer>();
                lr.material = cableMaterial;
                lr.startWidth = route.cableWidth;
                lr.endWidth = route.cableWidth;
                lr.positionCount = 0;
                lr.enabled = false;
                lr.numCapVertices = 4;
                lr.numCornerVertices = 4;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                route.lineRenderer = lr;
                route.isConnected = false;
            }
        }

        public void CleanupSocketMarkers()
        {
            var toDestroy = new List<GameObject>();
            foreach (Transform child in transform)
            {
                if (child.name.StartsWith("SocketTarget_") || child.name.Contains("Socket"))
                {
                    toDestroy.Add(child.gameObject);
                }
            }
            var allSceneTargets = FindObjectsByType<GameObject>(FindObjectsInactive.Include);
            foreach (var go in allSceneTargets)
            {
                if (go != null && go.name.StartsWith("SocketTarget_"))
                {
                    if (!toDestroy.Contains(go)) toDestroy.Add(go);
                }
            }
            foreach (var go in toDestroy)
            {
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
            if (cables != null)
            {
                foreach (var c in cables) c.socketMarker = null;
            }
        }

        // Backward compatibility stub
        public void BuildSocketTargets()
        {
            CleanupSocketMarkers();
        }

        private bool TryGetInstalledWorldBounds(PCPartCategory cat, out Bounds bounds)
        {
            bounds = default;
            var slot = MountSlot.FindSlotForCategory(cat);
            if (slot == null || slot.InstalledPartTransform == null) return false;
            var rends = slot.InstalledPartTransform.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return false;
            bounds = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) bounds.Encapsulate(rends[i].bounds);
            return true;
        }

        private Vector3 GetResolvedDestination(int index)
        {
            if (index < 0 || index >= cables.Count) return Vector3.zero;
            var route = cables[index];

            if (index == 0) // 24-Pin ATX -> Motherboard right-middle edge header
            {
                if (TryGetInstalledWorldBounds(PCPartCategory.Motherboard, out Bounds mb))
                {
                    return new Vector3(mb.min.x + 0.018f, mb.max.y - 0.142f, mb.max.z - 0.012f);
                }
            }
            else if (index == 1) // 8-Pin CPU -> Motherboard top-left corner header
            {
                if (TryGetInstalledWorldBounds(PCPartCategory.Motherboard, out Bounds mb))
                {
                    return new Vector3(mb.min.x + 0.018f, mb.max.y - 0.022f, mb.min.z + 0.062f);
                }
            }
            else if (index == 2) // PCIe 8-Pin -> GPU outer +X side power connector
            {
                if (TryGetInstalledWorldBounds(PCPartCategory.GPU, out Bounds gb))
                {
                    return new Vector3(gb.max.x - 0.006f, gb.center.y + 0.002f, gb.min.z + gb.size.z * 0.65f);
                }
            }
            else if (index == 3) // SATA SSD inside lower shroud
            {
                var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.Storage && !s.name.ToLowerInvariant().Contains("nvme"))
                    {
                        return s.transform.position + new Vector3(-0.04f, 0f, -0.02f);
                    }
                }
            }

            return route.defaultDestination;
        }

        private Vector3 GetResolvedOrigin(int index)
        {
            if (index < 0 || index >= cables.Count) return Vector3.zero;

            if (index == 0 && TryGetInstalledWorldBounds(PCPartCategory.Motherboard, out Bounds mb0))
            {
                // Emerges from behind the vertical cable management bar on right side of motherboard tray
                return new Vector3(mb0.min.x - 0.016f, mb0.max.y - 0.150f, mb0.max.z + 0.052f);
            }
            if (index == 1 && TryGetInstalledWorldBounds(PCPartCategory.Motherboard, out Bounds mb1))
            {
                // Emerges from top-rear tray cutout directly behind top-left EPS header
                return new Vector3(mb1.min.x - 0.014f, mb1.max.y + 0.008f, mb1.min.z + 0.055f);
            }
            if (index == 2 && TryGetInstalledWorldBounds(PCPartCategory.GPU, out Bounds gb))
            {
                var activeCasingGo = CasingManager.GetActiveCasingOrFallback();
                string activeCasingName = activeCasingGo != null ? activeCasingGo.name : "Casing 5";
                var casingProfile = HardwareAlignmentProfiles.GetCasingProfile(activeCasingName);
                if (!casingProfile.hasPsuShroud)
                {
                    var psuSlot = MountSlot.FindSlotForCategory(PCPartCategory.PSU);
                    if (psuSlot != null)
                    {
                        // On open-bottom casings without a PSU shroud, plug GPU PCIe power directly into PSU front modular socket
                        return psuSlot.transform.position + new Vector3(0.032f, 0.008f, 0.080f);
                    }
                }
                // On shrouded casings, emerge cleanly from inside the PSU shroud pass-through
                float zExit = Mathf.Clamp(gb.min.z + gb.size.z * 0.72f, 0.02f, 0.14f);
                return new Vector3(Mathf.Min(gb.max.x - 0.015f, 0.055f), 0.562f, zExit);
            }
            if (index == 3)
            {
                var psuSlot = MountSlot.FindSlotForCategory(PCPartCategory.PSU);
                if (psuSlot != null)
                {
                    return psuSlot.transform.position + new Vector3(-0.01f, -0.005f, 0.082f);
                }
            }

            return cables[index].defaultOrigin;
        }

        /// <summary>
        /// Computes intermediate Bezier control points (p1, p2) creating natural sleeved cable curves without clipping.
        /// </summary>
        private void GetResolvedControlPoints(int index, Vector3 p0, Vector3 p3, out Vector3 p1, out Vector3 p2)
        {
            if (index == 0) // 24-Pin ATX: Tight 90° comb sweep from rear cable grommet into 24-pin header
            {
                p1 = p0 + new Vector3(0.045f, 0.005f, 0.005f);
                p2 = p3 + new Vector3(0.038f, 0.000f, 0.015f);
            }
            else if (index == 1) // 8-Pin CPU: Tight clean tuck from top grommet down into EPS header
            {
                p1 = p0 + new Vector3(0.032f, 0.005f, 0.000f);
                p2 = p3 + new Vector3(0.026f, 0.015f, 0.000f);
            }
            else if (index == 2) // PCIe 8-Pin: Clean vertical rise from shroud edge curving smoothly into GPU side header
            {
                p1 = p0 + new Vector3(0.015f, 0.065f, 0.010f);
                p2 = p3 + new Vector3(0.028f, -0.045f, 0.005f);
            }
            else // SATA SSD inside lower shroud
            {
                p1 = p0 + new Vector3(-0.02f, -0.008f, 0.05f);
                p2 = p3 + new Vector3(-0.02f, -0.008f, -0.04f);
            }
        }

        private void HandleMouseClickRaycast()
        {
            if (Core.UnifiedPointerInput.WasPrimaryPressedOutsideUI(out Vector2 pointerPos))
            {
                var cam = Camera.main;
                if (cam == null) return;

                Ray ray = cam.ScreenPointToRay(pointerPos);

                if (Physics.Raycast(ray, out RaycastHit hit, 15f))
                {
                    for (int i = 0; i < cables.Count; i++)
                    {
                        if (!cables[i].isConnected)
                        {
                            Vector3 dest = GetResolvedDestination(i);
                            if (Vector3.Distance(hit.point, dest) < 0.08f)
                            {
                                ConnectCable(i);
                                break;
                            }
                        }
                    }
                }
            }
        }

        public bool IsPSUInstalled()
        {
            var psuSlot = MountSlot.FindSlotForCategory(PCPartCategory.PSU);
            if (psuSlot != null && psuSlot.IsOccupied && psuSlot.InstalledPartTransform != null) return true;
            if (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.CurrentSummary.hasPSU) return true;
            return false;
        }

        public void ConnectCable(int index, bool instant = false)
        {
            if (index < 0 || index >= cables.Count) return;
            var route = cables[index];

            if (route.isConnected)
            {
                Debug.Log($"[CableManager] {route.cableName} is already connected.");
                return;
            }

            if (instant || !Application.isPlaying)
            {
                DrawCableImmediate(route, index);
                PlayPlugSound();
                UpdateConnectedState();
                return;
            }

            if (route.connectCoroutine != null) StopCoroutine(route.connectCoroutine);
            route.connectCoroutine = StartCoroutine(AnimateDrawCable(route, index));
        }

        public bool ToggleCables()
        {
            if (AreCablesConnected || ConnectedCount > 0)
            {
                bool isPowered = (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn) ||
                                 (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn);
                if (isPowered)
                {
                    Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                    UI.FeedbackToastUI.Show("Cannot disconnect cables while PC is powered on! Turn off PC first.", true);
                    return true;
                }
                DisconnectAllCables();
                return false;
            }
            else
            {
                ConnectAllCables();
                return true;
            }
        }

        public void ConnectAllCables(bool instant = false)
        {
            for (int i = 0; i < cables.Count; i++)
            {
                if (!cables[i].isConnected)
                {
                    if (instant || !Application.isPlaying)
                    {
                        DrawCableImmediate(cables[i], i);
                    }
                    else
                    {
                        if (cables[i].connectCoroutine != null) StopCoroutine(cables[i].connectCoroutine);
                        cables[i].connectCoroutine = StartCoroutine(AnimateDrawCable(cables[i], i));
                    }
                }
            }

            if (instant || !Application.isPlaying)
            {
                PlayPlugSound();
                UpdateConnectedState();
            }

            UI.FeedbackToastUI.Show("Connecting power cables...", false);
        }

        /// <summary>
        /// Immediately redraws any currently connected cables (e.g. after swapping casing or motherboard).
        /// </summary>
        public void RefreshConnectedCables()
        {
            if (cables == null) return;
            for (int i = 0; i < cables.Count; i++)
            {
                if (cables[i].isConnected)
                {
                    DrawCableImmediate(cables[i], i);
                }
            }
        }

        public void DrawCableImmediate(CableRoute route, int index)
        {
            route.isConnected = true;
            var lr = route.lineRenderer;
            if (lr == null) return;

            Vector3 p0 = GetResolvedOrigin(index);
            Vector3 p3 = GetResolvedDestination(index);
            GetResolvedControlPoints(index, p0, p3, out Vector3 p1, out Vector3 p2);

            lr.enabled = true;
            lr.positionCount = curveResolution;
            for (int i = 0; i < curveResolution; i++)
            {
                float t = (float)i / (curveResolution - 1);
                lr.SetPosition(i, CalculateCubicBezierPoint(t, p0, p1, p2, p3));
            }
        }

        public void DisconnectAllCables()
        {
            bool isPowered = (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn) ||
                             (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn);
            if (isPowered)
            {
                Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
                UI.FeedbackToastUI.Show("Cannot disconnect cables while PC is powered on! Turn off PC first.", true);
                return;
            }

            foreach (var route in cables)
            {
                if (route.connectCoroutine != null) StopCoroutine(route.connectCoroutine);
                route.isConnected = false;
                if (route.lineRenderer != null)
                {
                    route.lineRenderer.positionCount = 0;
                    route.lineRenderer.enabled = false;
                }
            }
            UpdateConnectedState();
            UI.FeedbackToastUI.Show("Power cables disconnected.", false);
        }

        private IEnumerator AnimateDrawCable(CableRoute route, int index)
        {
            route.isConnected = true;
            var lr = route.lineRenderer;
            if (lr == null) yield break;

            Vector3 p0 = GetResolvedOrigin(index);
            Vector3 p3 = GetResolvedDestination(index);
            GetResolvedControlPoints(index, p0, p3, out Vector3 p1, out Vector3 p2);

            lr.enabled = true;
            lr.positionCount = curveResolution;

            float elapsed = 0f;
            while (elapsed < drawDuration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / drawDuration);
                // Ease out cubic
                float tCur = 1f - Mathf.Pow(1f - progress, 3f);

                for (int i = 0; i < curveResolution; i++)
                {
                    float tStep = (float)i / (curveResolution - 1);
                    float actualT = tStep * tCur;
                    Vector3 pt = CalculateCubicBezierPoint(actualT, p0, p1, p2, p3);
                    lr.SetPosition(i, pt);
                }
                yield return null;
            }

            // Final snap into socket
            for (int i = 0; i < curveResolution; i++)
            {
                float t = (float)i / (curveResolution - 1);
                lr.SetPosition(i, CalculateCubicBezierPoint(t, p0, p1, p2, p3));
            }

            PlayPlugSound();
            route.connectCoroutine = null;
            UpdateConnectedState();

            UI.FeedbackToastUI.Show($"Connected {route.cableName}", false);

            if (AreCablesConnected)
            {
                UI.FeedbackToastUI.Show("All Power Cables Connected!", false);
            }
        }

        private void UpdateConnectedState()
        {
            if (cables == null || cables.Count == 0)
            {
                AreCablesConnected = false;
                return;
            }

            // Verify the 3 main power cables: 24-Pin ATX, 8-Pin CPU, PCIe 8-Pin
            int mainCount = Mathf.Min(3, cables.Count);
            bool allMainConnected = true;
            for (int i = 0; i < mainCount; i++)
            {
                if (!cables[i].isConnected)
                {
                    allMainConnected = false;
                    break;
                }
            }

            AreCablesConnected = allMainConnected;
        }

        /// <summary>
        /// Cubic Bezier: B(t) = (1-t)^3*p0 + 3(1-t)^2*t*p1 + 3(1-t)*t^2*p2 + t^3*p3
        /// </summary>
        public static Vector3 CalculateCubicBezierPoint(float t, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;

            return (uuu * p0) + (3f * uu * t * p1) + (3f * u * tt * p2) + (ttt * p3);
        }
    }
}

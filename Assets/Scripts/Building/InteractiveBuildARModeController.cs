using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using TMPro;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif
using Core;

namespace Building
{
    /// <summary>
    /// Real AR Foundation + Google ARCore 6-DoF Floor-Tracking AR Mode for Scene 1 (Interactive PC Build):
    /// - Hides only the studio environment (Desk & Floor) while keeping the entire PC build (Casing, MountSlots,
    ///   staged parts, cables, thermal paste, socket lever, and VirtualDeskMonitor) intact at its exact calibrated
    ///   world coordinates so 100% of interactive PC building works identically in AR!
    /// - Transforms XROrigin mathematically so the PC's bottom-center sits flush on the real ARCore-detected floor/desk
    ///   with the open tempered-glass interior facing the user.
    /// - Tags AR Camera as MainCamera while active so all 3D tap raycasts (re-adjust parts, cables, CPU lever, paste)
    ///   work seamlessly in AR space.
    /// - Supports walking around the PC in 6-DoF, 1-finger drag to spin the PC on the floor, 2-finger pinch to resize,
    ///   and "Move PC" to relocate to another real-world surface anytime.
    /// </summary>
    public class InteractiveBuildARModeController : MonoBehaviour
    {
        private static InteractiveBuildARModeController _instance;
        public static InteractiveBuildARModeController Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<InteractiveBuildARModeController>();
                    if (_instance == null)
                    {
                        var go = new GameObject("InteractiveBuildARModeController");
                        _instance = go.AddComponent<InteractiveBuildARModeController>();
                    }
                }
                return _instance;
            }
        }

        [Header("AR Scale & Framing")]
        [SerializeField] private float defaultArScale = 0.85f;
        [SerializeField] private float minArScale = 0.35f;
        [SerializeField] private float maxArScale = 2.0f;

        public static bool IsCurrentlyActive => _instance != null && _instance.IsARModeActive;

        public bool IsARModeActive { get; private set; }
        public bool IsPlacedOnFloor => isPlacedOnFloor;
        public Camera ActiveARCamera => arCamera;
        public ARCameraManager CameraManager => arCameraManager;
        public string StatusMessage { get; private set; } = string.Empty;

        public void RotatePlacedPC(float deltaYawDegrees)
        {
            if (!IsARModeActive || !isPlacedOnFloor) return;
            userSpinYaw += deltaYawDegrees;
            ApplyXROriginFloorAlignment();
        }

        public void ScalePlacedPC(float scaleDelta)
        {
            if (!IsARModeActive || !isPlacedOnFloor) return;
            currentArScale = Mathf.Clamp(currentArScale + scaleDelta, minArScale, maxArScale);
            ApplyXROriginFloorAlignment();
        }

        public bool TryPlaceAtScreenPoint(Vector2 screenPoint)
        {
            if (!IsARModeActive || isPlacedOnFloor) return false;
            if (arRaycastManager != null)
            {
                raycastHits.Clear();
                if (arRaycastManager.Raycast(screenPoint, raycastHits, TrackableType.PlaneWithinPolygon) && raycastHits.Count > 0)
                {
                    PlacePCAtFloorPose(raycastHits[0].pose);
                    return true;
                }
            }
            if (hasValidFloorHit)
            {
                PlacePCAtFloorPose(currentFloorPose);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Triggers a 3D hardware interaction raycast at an AR hand-tracking cursor screen point
        /// (selects installed parts for re-adjustment, toggles CPU socket lever, or applies thermal paste).
        /// </summary>
        public bool TryInteract3DAtScreenPoint(Vector2 screenPoint)
        {
            Camera cam = arCamera != null ? arCamera : Camera.main;
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(screenPoint);
            if (!Physics.Raycast(ray, out RaycastHit hit, 50f)) return false;

            // 1. Check installed MountSlot parts (enters Re-adjustment Mode / inspects part)
            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allSlots.Length; i++)
            {
                var slot = allSlots[i];
                if (slot.IsOccupied && slot.InstalledPartTransform != null &&
                    (hit.transform == slot.InstalledPartTransform || hit.transform.IsChildOf(slot.InstalledPartTransform)))
                {
                    // If CPU is clicked without cooler and without paste, apply thermal paste; otherwise re-adjust part
                    if (slot.slotCategory == PCPartCategory.CPU &&
                        ThermalPasteManager.Instance != null && !ThermalPasteManager.Instance.IsPasteApplied)
                    {
                        var coolerSlot = MountSlot.FindSlotForCategory(PCPartCategory.Cooler);
                        if (coolerSlot == null || !coolerSlot.IsOccupied)
                        {
                            ThermalPasteManager.Instance.ApplyThermalPaste();
                            return true;
                        }
                    }

                    if (PartStagingController.Instance != null)
                    {
                        PartStagingController.Instance.EnterReAdjustmentMode(slot.InstalledPartTransform.gameObject, slot);
                        return true;
                    }
                }
            }

            return false;
        }

        public event Action<bool> OnARModeChanged;

        // Scene references (auto-resolved)
        private Camera studioCamera;
        private readonly List<(GameObject go, bool wasActive)> hiddenEnvironmentObjects = new List<(GameObject, bool)>();
        private readonly List<(GameObject go, bool wasActive)> scanningHiddenRigObjects = new List<(GameObject, bool)>();

        // AR Foundation runtime rig
        private GameObject arSessionGo;
        private ARSession arSession;
        private GameObject xrOriginGo;
        private XROrigin xrOrigin;
        private Camera arCamera;
        private ARCameraManager arCameraManager;
        private ARCameraBackground arCameraBackground;
        private ARPlaneManager arPlaneManager;
        private ARRaycastManager arRaycastManager;

        // Minimal hollow cyan ring reticle while scanning floor (NO filled white plane!)
        private GameObject floorRingReticle;
        private Material floorRingMaterial;

        // Status banner overlay
        private GameObject statusBannerGo;
        private TextMeshProUGUI statusBannerText;

        // Floor anchor state (in ARCore's unscaled tracking frame)
        private readonly List<ARRaycastHit> raycastHits = new List<ARRaycastHit>(8);
        private bool isPlacedOnFloor;
        private bool hasValidFloorHit;
        private Pose currentFloorPose;
        private Vector3 anchoredLocalFloorPos;
        private float baseTrackFacingYaw;
        private float userSpinYaw;
        private float currentArScale = 0.85f;
        private Coroutine enableRoutine;

        // 1-finger spin gesture state
        private Vector2 arPressPos;
        private Vector2 arLastPos;
        private bool arDragging;

        // Exact desk surface height where Casing bottom rests in ExportsScene1
        private static readonly Vector3 DefaultPCBottomAnchor = new Vector3(-0.01f, 0.425f, 0f);

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            studioCamera = Camera.main;
            IsARModeActive = false;
        }

        private void OnDisable()
        {
            if (IsARModeActive)
            {
                SetARMode(false);
            }
        }

        private void OnDestroy()
        {
            if (floorRingMaterial != null)
            {
                Destroy(floorRingMaterial);
                floorRingMaterial = null;
            }
        }

        private void Update()
        {
            if (!IsARModeActive) return;

            if (!isPlacedOnFloor)
            {
                UpdateFloorScanningReticle();
                HandleTapToPlaceOnFloor();
            }
            else
            {
                HandlePlacedPCInteractions();
            }
        }

        public void ToggleARMode()
        {
            SetARMode(!IsARModeActive);
        }

        /// <summary>
        /// Re-enters ARCore floor scanning so the user can place the PC on a new real-world surface.
        /// </summary>
        public void RelocateOnFloor()
        {
            if (!IsARModeActive) return;

            isPlacedOnFloor = false;
            hasValidFloorHit = false;
            userSpinYaw = 0f;

            // Reset XROrigin to raw 1:1 tracking space so floor raycasts align cleanly
            if (xrOriginGo != null)
            {
                xrOriginGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                xrOriginGo.transform.localScale = Vector3.one;
            }

            if (Application.isEditor)
            {
                PlacePCAtFloorPose(new Pose(new Vector3(0f, 0f, 1.35f), Quaternion.identity));
                return;
            }

            SetRigVisibleDuringScan(false);
            if (floorRingReticle != null) floorRingReticle.SetActive(false);
            SetStatusBanner("Move phone slowly over the floor or desk to detect surface...");
            OnARModeChanged?.Invoke(IsARModeActive);
        }

        public void SetARMode(bool enable)
        {
            if (IsARModeActive == enable) return;

            if (studioCamera == null)
            {
                var camGo = GameObject.Find("Main Camera");
                if (camGo != null) studioCamera = camGo.GetComponent<Camera>();
                if (studioCamera == null) studioCamera = Camera.main;
            }

            IsARModeActive = enable;

            if (enable)
            {
                EnsureARFoundationRig();
                EnsureStatusBanner();
                HideStudioEnvironment();

                currentArScale = defaultArScale;
                userSpinYaw = 0f;
                isPlacedOnFloor = false;
                hasValidFloorHit = false;

                if (enableRoutine != null) StopCoroutine(enableRoutine);
                enableRoutine = StartCoroutine(EnableARSessionRoutine());
            }
            else
            {
                if (enableRoutine != null)
                {
                    StopCoroutine(enableRoutine);
                    enableRoutine = null;
                }

                SetRigVisibleDuringScan(true);

                if (arCamera != null) arCamera.tag = "Untagged";
                if (arSessionGo != null) arSessionGo.SetActive(false);
                if (xrOriginGo != null)
                {
                    xrOriginGo.SetActive(false);
                    xrOriginGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    xrOriginGo.transform.localScale = Vector3.one;
                }
                if (floorRingReticle != null) floorRingReticle.SetActive(false);

                if (studioCamera != null)
                {
                    studioCamera.tag = "MainCamera";
                    studioCamera.gameObject.SetActive(true);
                }

                RestoreStudioEnvironment();
                SetStatusBanner(string.Empty);
            }

            OnARModeChanged?.Invoke(IsARModeActive);
        }

        private IEnumerator EnableARSessionRoutine()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                SetStatusBanner("AR Mode: Requesting Camera Permission...");
                Permission.RequestUserPermission(Permission.Camera);

                float wait = 0f;
                while (!Permission.HasUserAuthorizedPermission(Permission.Camera) && wait < 10f)
                {
                    wait += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
                {
                    SetStatusBanner("Camera permission denied. Enable Camera in Android settings.");
                    UI.FeedbackToastUI.Show("Camera permission required for AR Mode.", true);
                    yield return new WaitForSecondsRealtime(2f);
                    SetARMode(false);
                    yield break;
                }
            }
#endif

            // Switch active MainCamera cleanly from Studio Orbit Camera to AR Camera
            if (studioCamera != null)
            {
                studioCamera.tag = "Untagged";
                studioCamera.gameObject.SetActive(false);
            }

            if (xrOriginGo != null)
            {
                xrOriginGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                xrOriginGo.transform.localScale = Vector3.one;
                xrOriginGo.SetActive(true);
            }
            if (arCamera != null)
            {
                arCamera.tag = "MainCamera";
            }

            if (arSessionGo != null) arSessionGo.SetActive(true);
            if (arSession != null) arSession.Reset();
            if (arPlaneManager != null)
            {
                arPlaneManager.enabled = true;
                arPlaneManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            }

            if (Application.isEditor)
            {
                // Editor preview: place immediately so Editor Play Mode can test Scene 1 AR cleanly
                SetRigVisibleDuringScan(true);
                PlacePCAtFloorPose(new Pose(new Vector3(0f, 0f, 1.35f), Quaternion.identity));
                SetStatusBanner("AR BUILD MODE (Editor Preview): Build parts as normal • Drag to spin");
            }
            else
            {
                // Real Android phone: wait for ARCore to detect real physical floor/table
                SetRigVisibleDuringScan(false);
                if (floorRingReticle != null) floorRingReticle.SetActive(false);
                SetStatusBanner("Move phone slowly over the floor or desk to track surface...");
            }

            OnARModeChanged?.Invoke(IsARModeActive);
            enableRoutine = null;
            yield break;
        }

        #region Studio Environment Visibility (Hide Desk & Floor in AR)

        private void HideStudioEnvironment()
        {
            hiddenEnvironmentObjects.Clear();
            string[] envNames = { "Desk", "Floor" };

            for (int i = 0; i < envNames.Length; i++)
            {
                var go = GameObject.Find(envNames[i]);
                if (go != null)
                {
                    hiddenEnvironmentObjects.Add((go, go.activeSelf));
                    go.SetActive(false);
                }
            }
        }

        private void RestoreStudioEnvironment()
        {
            for (int i = 0; i < hiddenEnvironmentObjects.Count; i++)
            {
                var (go, wasActive) = hiddenEnvironmentObjects[i];
                if (go != null) go.SetActive(wasActive);
            }
            hiddenEnvironmentObjects.Clear();
        }

        private void SetRigVisibleDuringScan(bool visible)
        {
            if (!visible)
            {
                if (scanningHiddenRigObjects.Count > 0) return;

                // Hide the PC casing root, staging point, and virtual desk monitor ONLY while scanning for the floor
                var activeCasing = CasingManager.GetActiveCasingOrFallback();
                Transform casingRoot = activeCasing != null && activeCasing.transform.parent != null
                    ? activeCasing.transform.parent
                    : (activeCasing != null ? activeCasing.transform : null);

                TryTrackAndHide(casingRoot != null ? casingRoot.gameObject : null);
                TryTrackAndHide(GameObject.Find("VirtualDeskMonitor"));
                TryTrackAndHide(GameObject.Find("AssemblyStagingPoint"));
            }
            else
            {
                for (int i = 0; i < scanningHiddenRigObjects.Count; i++)
                {
                    var (go, wasActive) = scanningHiddenRigObjects[i];
                    if (go != null) go.SetActive(wasActive);
                }
                scanningHiddenRigObjects.Clear();
            }
        }

        private void TryTrackAndHide(GameObject go)
        {
            if (go == null) return;
            scanningHiddenRigObjects.Add((go, go.activeSelf));
            go.SetActive(false);
        }

        #endregion

        #region AR Foundation Rig & Reticle Construction

        private void EnsureARFoundationRig()
        {
            bool useFullARCoreSubsystems = !Application.isEditor;

            if (useFullARCoreSubsystems && arSessionGo == null)
            {
                var existingSession = FindAnyObjectByType<ARSession>(FindObjectsInactive.Include);
                if (existingSession != null)
                {
                    arSession = existingSession;
                    arSessionGo = existingSession.gameObject;
                }
                else
                {
                    arSessionGo = new GameObject("AR Session (InteractiveBuild)");
                    arSessionGo.SetActive(false);
                    arSession = arSessionGo.AddComponent<ARSession>();
                    arSession.attemptUpdate = true;
                    arSession.matchFrameRateRequested = true;
                    arSessionGo.AddComponent<ARInputManager>();
                }
                arSessionGo.SetActive(false);
            }

            if (xrOriginGo == null)
            {
                if (!useFullARCoreSubsystems)
                {
                    xrOriginGo = new GameObject("XR Origin (InteractiveBuild Editor Preview)");
                    xrOriginGo.SetActive(false);

                    var camGo = new GameObject("AR Preview Camera");
                    camGo.transform.SetParent(xrOriginGo.transform, false);
                    camGo.transform.localPosition = new Vector3(0f, 0.52f, 0f);
                    camGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                    arCamera = camGo.AddComponent<Camera>();
                    arCamera.clearFlags = CameraClearFlags.SolidColor;
                    arCamera.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 1f);
                    arCamera.nearClipPlane = 0.05f;
                    arCamera.farClipPlane = 50f;
                    arCamera.fieldOfView = 58f;
                    var urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                    urpData.renderPostProcessing = false;
                    urpData.antialiasing = AntialiasingMode.None;
                    camGo.AddComponent<AudioListener>();
                    EnsureFloorRingReticle();
                    return;
                }

                // Create inactive first so CameraFloorOffsetObject, Camera, and TrackedPoseDriver
                // are completely wired BEFORE XROrigin.Awake() runs (zero setup warnings!).
                xrOriginGo = new GameObject("XR Origin (InteractiveBuild ARCore)");
                xrOriginGo.SetActive(false);

                var offsetGo = new GameObject("Camera Offset");
                offsetGo.transform.SetParent(xrOriginGo.transform, false);

                var camGoReal = new GameObject("AR Camera");
                camGoReal.transform.SetParent(offsetGo.transform, false);
                camGoReal.tag = "Untagged";

                arCamera = camGoReal.AddComponent<Camera>();
                arCamera.clearFlags = CameraClearFlags.SolidColor;
                arCamera.backgroundColor = Color.black;
                arCamera.nearClipPlane = 0.04f;
                arCamera.farClipPlane = 40f;
                arCamera.fieldOfView = 60f;

                var urpDataReal = camGoReal.AddComponent<UniversalAdditionalCameraData>();
                urpDataReal.renderPostProcessing = false;
                urpDataReal.antialiasing = AntialiasingMode.None;
                camGoReal.AddComponent<AudioListener>();

                arCameraManager = camGoReal.AddComponent<ARCameraManager>();
                arCameraManager.requestedFacingDirection = CameraFacingDirection.World;
                arCameraManager.autoFocusRequested = false;

                arCameraBackground = camGoReal.AddComponent<ARCameraBackground>();

                // 6-DoF ARCore Pose Driver
                var poseDriver = camGoReal.AddComponent<TrackedPoseDriver>();
                poseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
                poseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

                var posAction = new InputAction("ARBuildPosition", InputActionType.Value, expectedControlType: "Vector3");
                posAction.AddBinding("<XRHMD>/centerEyePosition");
                posAction.AddBinding("<HandheldARInputDevice>/devicePosition");
                poseDriver.positionInput = new InputActionProperty(posAction);

                var rotAction = new InputAction("ARBuildRotation", InputActionType.Value, expectedControlType: "Quaternion");
                rotAction.AddBinding("<XRHMD>/centerEyeRotation");
                rotAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
                poseDriver.rotationInput = new InputActionProperty(rotAction);

                var stateAction = new InputAction("ARBuildTrackingState", InputActionType.Value, expectedControlType: "Integer");
                stateAction.AddBinding("<XRHMD>/trackingState");
                stateAction.AddBinding("<HandheldARInputDevice>/trackingState");
                poseDriver.trackingStateInput = new InputActionProperty(stateAction);

                xrOrigin = xrOriginGo.AddComponent<XROrigin>();
                xrOrigin.CameraFloorOffsetObject = offsetGo;
                xrOrigin.Camera = arCamera;
                xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;

                // Horizontal floor/desk tracking ONLY — planePrefab = null so ZERO opaque planes clutter the floor
                arPlaneManager = xrOriginGo.AddComponent<ARPlaneManager>();
                arPlaneManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
                arPlaneManager.planePrefab = null;

                arRaycastManager = xrOriginGo.AddComponent<ARRaycastManager>();
            }

            EnsureFloorRingReticle();
        }

        private void EnsureFloorRingReticle()
        {
            if (floorRingReticle != null) return;

            floorRingReticle = new GameObject("AR_BuildFloorRingReticle");
            floorRingReticle.layer = LayerMask.NameToLayer("Ignore Raycast");

            var lr = floorRingReticle.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.startWidth = 0.012f;
            lr.endWidth = 0.012f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;

            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            floorRingMaterial = new Material(shader);
            floorRingMaterial.color = new Color(0.0f, 0.94f, 1.0f, 0.95f);
            lr.sharedMaterial = floorRingMaterial;

            const int segments = 48;
            const float radius = 0.20f;
            lr.positionCount = segments;
            for (int i = 0; i < segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0.004f, Mathf.Sin(angle) * radius));
            }

            floorRingReticle.SetActive(false);
        }

        private void EnsureStatusBanner()
        {
            if (statusBannerGo != null) return;

            Canvas targetCanvas = null;
            var canvasGo = GameObject.Find("PartSelectionCanvas");
            if (canvasGo != null) targetCanvas = canvasGo.GetComponent<Canvas>();
            if (targetCanvas == null) targetCanvas = FindAnyObjectByType<Canvas>();
            if (targetCanvas == null) return;

            statusBannerGo = new GameObject("ARBuildStatusBanner", typeof(RectTransform), typeof(Image));
            statusBannerGo.transform.SetParent(targetCanvas.transform, false);

            var rt = statusBannerGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.22f, 1f);
            rt.anchorMax = new Vector2(0.78f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -106f);
            rt.sizeDelta = new Vector2(0f, 34f);

            var bg = statusBannerGo.GetComponent<Image>();
            bg.color = new Color(0.04f, 0.12f, 0.18f, 0.85f);
            bg.raycastTarget = false;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(statusBannerGo.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(10f, 2f);
            txtRt.offsetMax = new Vector2(-10f, -2f);

            statusBannerText = txtGo.GetComponent<TextMeshProUGUI>();
            statusBannerText.fontSize = 14f;
            statusBannerText.fontStyle = FontStyles.Bold;
            statusBannerText.alignment = TextAlignmentOptions.Center;
            statusBannerText.color = new Color(0.15f, 0.96f, 1f, 1f);
            statusBannerText.raycastTarget = false;

            statusBannerGo.SetActive(false);
        }

        private void SetStatusBanner(string msg)
        {
            StatusMessage = msg ?? string.Empty;
            if (statusBannerGo != null && statusBannerText != null)
            {
                bool show = !string.IsNullOrEmpty(StatusMessage);
                statusBannerGo.SetActive(show);
                statusBannerText.text = StatusMessage;
            }
        }

        #endregion

        #region Real ARCore Floor Tracking & Exact XROrigin Alignment

        private void UpdateFloorScanningReticle()
        {
            if (arRaycastManager == null) return;

            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            raycastHits.Clear();

            bool hit = arRaycastManager.Raycast(screenCenter, raycastHits, TrackableType.PlaneWithinPolygon);
            if (!hit)
            {
                hit = arRaycastManager.Raycast(screenCenter, raycastHits, TrackableType.PlaneEstimated);
            }

            if (hit && raycastHits.Count > 0)
            {
                currentFloorPose = raycastHits[0].pose;
                if (!hasValidFloorHit)
                {
                    hasValidFloorHit = true;
                    SetStatusBanner("Surface tracked! Tap anywhere on the floor/desk to place your PC build.");
                }

                if (floorRingReticle != null)
                {
                    floorRingReticle.SetActive(true);
                    floorRingReticle.transform.SetPositionAndRotation(currentFloorPose.position, Quaternion.identity);
                }
            }
            else
            {
                hasValidFloorHit = false;
                if (floorRingReticle != null) floorRingReticle.SetActive(false);
            }
        }

        private void HandleTapToPlaceOnFloor()
        {
            if (!UnifiedPointerInput.WasPrimaryPressedOutsideUI(out Vector2 tapPos)) return;

            if (arRaycastManager != null)
            {
                raycastHits.Clear();
                if (arRaycastManager.Raycast(tapPos, raycastHits, TrackableType.PlaneWithinPolygon) && raycastHits.Count > 0)
                {
                    PlacePCAtFloorPose(raycastHits[0].pose);
                    return;
                }
            }

            if (hasValidFloorHit)
            {
                PlacePCAtFloorPose(currentFloorPose);
            }
        }

        private void PlacePCAtFloorPose(Pose floorPose)
        {
            if (xrOriginGo == null) return;

            isPlacedOnFloor = true;
            userSpinYaw = 0f;

            // Convert real-world floor hit and camera position into XROrigin's unscaled tracking space
            anchoredLocalFloorPos = xrOriginGo.transform.InverseTransformPoint(floorPose.position);
            Vector3 localCamPos = arCamera != null
                ? xrOriginGo.transform.InverseTransformPoint(arCamera.transform.position)
                : Vector3.zero;

            Vector3 trackToCam = localCamPos - anchoredLocalFloorPos;
            trackToCam.y = 0f;
            if (trackToCam.sqrMagnitude > 0.0001f)
            {
                baseTrackFacingYaw = Mathf.Atan2(trackToCam.x, trackToCam.z) * Mathf.Rad2Deg;
            }
            else
            {
                baseTrackFacingYaw = 180f;
            }

            SetRigVisibleDuringScan(true);
            if (floorRingReticle != null) floorRingReticle.SetActive(false);

            ApplyXROriginFloorAlignment();
            SetStatusBanner("AR BUILD LIVE: Install parts normally • Walk around • Drag to spin • Pinch to resize");
            OnARModeChanged?.Invoke(IsARModeActive);
        }

        /// <summary>
        /// Aligns XROrigin so the PC's calibrated world bottom-center stays untouched at (-0.01, 0.425, 0),
        /// while appearing flush on the real ARCore floor point facing the user with its open +X glass side!
        /// </summary>
        private void ApplyXROriginFloorAlignment()
        {
            if (xrOriginGo == null) return;

            Vector3 pcAnchor = GetCurrentPCBottomAnchor();
            float invScale = 1f / Mathf.Clamp(currentArScale, minArScale, maxArScale);

            // In ExportsScene1, every PC casing's open tempered-glass side faces +X (yaw = 90 deg).
            // Rotating XROrigin by (90 - (baseTrackFacingYaw + userSpinYaw)) makes the user's camera look right at +X!
            float desiredOriginYaw = 90f - (baseTrackFacingYaw + userSpinYaw);
            Quaternion originRot = Quaternion.Euler(0f, desiredOriginYaw, 0f);
            Vector3 originPos = pcAnchor - originRot * (anchoredLocalFloorPos * invScale);

            xrOriginGo.transform.localScale = Vector3.one * invScale;
            xrOriginGo.transform.SetPositionAndRotation(originPos, originRot);
        }

        private static Vector3 GetCurrentPCBottomAnchor()
        {
            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            if (activeCasing != null)
            {
                var rend = activeCasing.GetComponent<MeshRenderer>();
                if (rend != null)
                {
                    Bounds b = rend.bounds;
                    return new Vector3(b.center.x, b.min.y, b.center.z);
                }
                return new Vector3(activeCasing.transform.position.x, DefaultPCBottomAnchor.y, activeCasing.transform.position.z);
            }
            return DefaultPCBottomAnchor;
        }

        private void HandlePlacedPCInteractions()
        {
            // 1. Two-finger pinch to resize the PC smoothly on the real floor/desk
            if (UnifiedPointerInput.GetTwoFingerPinchAndPan(out float pinchDeltaPx, out _))
            {
                arDragging = false;
                if (Mathf.Abs(pinchDeltaPx) > 0.01f)
                {
                    currentArScale = Mathf.Clamp(
                        currentArScale + pinchDeltaPx * 0.0014f,
                        minArScale,
                        maxArScale);
                    ApplyXROriginFloorAlignment();
                }
                return;
            }

            // Don't spin the whole PC while the user is dragging a staged part on the desk
            if (PartDeskInspector.IsAnyPartDragging)
            {
                arDragging = false;
                return;
            }

            // 2. Single-finger drag outside UI to spin the PC in place on the real floor
            if (!UnifiedPointerInput.GetPrimaryPointer(
                out Vector2 pos,
                out Vector2 delta,
                out bool wasPressed,
                out bool isHeld,
                out bool wasReleased,
                out bool isTouch))
            {
                return;
            }

            if (wasPressed)
            {
                if (!UnifiedPointerInput.IsScreenPointOverUI(pos))
                {
                    arPressPos = pos;
                    arLastPos = pos;
                    arDragging = false;
                }
                else
                {
                    arPressPos = new Vector2(-9999f, -9999f);
                }
            }
            else if (isHeld && arPressPos.x > -9000f)
            {
                if (delta.sqrMagnitude < 0.0001f) delta = pos - arLastPos;
                arLastPos = pos;

                float thresholdSq = isTouch ? 144f : 36f;
                if ((pos - arPressPos).sqrMagnitude > thresholdSq)
                {
                    arDragging = true;
                }

                if (arDragging)
                {
                    userSpinYaw += delta.x * 0.35f;
                    ApplyXROriginFloorAlignment();
                }
            }
            else if (wasReleased)
            {
                arDragging = false;
                arPressPos = new Vector2(-9999f, -9999f);
            }
        }

        #endregion
    }
}

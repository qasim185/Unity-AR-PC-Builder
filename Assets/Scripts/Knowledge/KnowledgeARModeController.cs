using System;
using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif
using Core;

namespace Knowledge
{
    /// <summary>
    /// Real AR Foundation + Google ARCore 6-DoF Floor-Tracking AR Mode for Knowledge View:
    /// - Strips the 16m x 16m white studio floor plane baked inside capacitors_wires_details so NO fake plane appears in AR.
    /// - Runs ARSession + XROrigin + ARCameraManager + ARCameraBackground + ARPlaneManager (Horizontal) + ARRaycastManager
    ///   with TrackedPoseDriver so ARCore tracks the real physical floor in 6-DoF.
    /// - Shows a minimal hollow cyan ring reticle on the detected real floor; tap the floor to anchor the PC flush on its
    ///   rubber feet facing you with the open glass interior side.
    /// - Walk around the PC in real life, 1-finger drag to rotate it on the floor, 2-finger pinch to resize,
    ///   tap any hardware component to inspect it, or press Reset Camera to relocate it to a new floor spot.
    /// </summary>
    public class KnowledgeARModeController : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private Camera studioCamera;
        [SerializeField] private Transform pcRoot;

        [Header("AR Floor Placement")]
        [SerializeField] private float arPlacementScale = 0.28f;
        [SerializeField] private float minArScale = 0.12f;
        [SerializeField] private float maxArScale = 0.85f;

        public bool IsARModeActive { get; private set; }
        public bool IsPlacedOnFloor => isPlacedOnFloor;
        public Camera ActiveCamera => IsARModeActive && arCamera != null ? arCamera : studioCamera;
        public ARCameraManager CameraManager => arCameraManager;
        public string StatusMessage { get; private set; } = string.Empty;

        public void RotatePlacedPC(float deltaYawDegrees)
        {
            if (!IsARModeActive || !isPlacedOnFloor) return;
            placedYawDegrees += deltaYawDegrees;
            ApplyPlacedPCTransform();
        }

        public void ScalePlacedPC(float scaleDelta)
        {
            if (!IsARModeActive || !isPlacedOnFloor) return;
            currentArScaleMultiplier = Mathf.Clamp(currentArScaleMultiplier + scaleDelta, minArScale, maxArScale);
            ApplyPlacedPCTransform();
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

        public event Action<bool> OnARModeChanged;

        // Original Studio Transform backup
        private Vector3 originalPcPos;
        private Quaternion originalPcRot;
        private Vector3 originalPcScale;
        private bool savedOriginalTransform;

        // Runtime AR Foundation rig
        private GameObject arSessionGo;
        private ARSession arSession;
        private GameObject xrOriginGo;
        private XROrigin xrOrigin;
        private Camera arCamera;
        private ARCameraManager arCameraManager;
        private ARCameraBackground arCameraBackground;
        private ARPlaneManager arPlaneManager;
        private ARRaycastManager arRaycastManager;
        private ARAnchorManager arAnchorManager;
        private GameObject placedFloorAnchorGo;
        private ARAnchor placedFloorAnchor;

        // Minimal hollow ring reticle for floor scanning (NO filled plane!)
        private GameObject floorRingReticle;
        private Material floorRingMaterial;

        // Floor plane removal from capacitors_wires_details mesh
        private MeshFilter detailsMeshFilter;
        private Mesh originalDetailsMesh;
        private Mesh floorlessDetailsMesh;

        // AR Floor Placement & Interaction state
        private readonly List<ARRaycastHit> raycastHits = new List<ARRaycastHit>(8);
        private bool isPlacedOnFloor;
        private bool hasValidFloorHit;
        private Pose currentFloorPose;
        private Vector3 placedFloorPosition;
        private float placedYawDegrees;
        private float currentArScaleMultiplier = 0.28f;
        private Coroutine permissionCoroutine;

        // Pointer drag state for rotating placed PC on floor
        private Vector2 arPressPos;
        private Vector2 arLastPos;
        private bool arDragging;

        private void Awake()
        {
            if (studioCamera == null) studioCamera = Camera.main;
            if (pcRoot == null)
            {
                var found = GameObject.Find("Blender_PC_Root");
                if (found != null) pcRoot = found.transform;
            }
            // Do NOT instantiate ARSession/XROrigin in Awake while AR Mode is OFF (avoids unnecessary subsystem warnings).
            IsARModeActive = false;
        }

        private void OnDisable()
        {
            if (arSessionGo != null) arSessionGo.SetActive(false);
            RestoreStudioFloorMesh();
        }

        private void OnDestroy()
        {
            RestoreStudioFloorMesh();
            if (floorlessDetailsMesh != null)
            {
                Destroy(floorlessDetailsMesh);
                floorlessDetailsMesh = null;
            }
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
                SyncStableFloorAnchor();
                HandlePlacedPCInteractions();
            }
        }

        private void ClearFloorAnchor()
        {
            if (placedFloorAnchorGo != null)
            {
                Destroy(placedFloorAnchorGo);
                placedFloorAnchorGo = null;
                placedFloorAnchor = null;
            }
        }

        /// <summary>
        /// Keeps the PC locked to its native ARCore floor anchor while guarding against
        /// visual-inertial drift spikes whenever the user's hand occludes the rear camera.
        /// </summary>
        private void SyncStableFloorAnchor()
        {
            if (placedFloorAnchor == null || placedFloorAnchorGo == null) return;
            if (placedFloorAnchor.trackingState != TrackingState.Tracking) return;

            // Freeze anchor drift corrections while user's hand is in front of the camera lens
            if (ARHandTrackingController.IsHandCurrentlyVisible) return;

            Vector3 anchorPos = placedFloorAnchorGo.transform.position;
            float delta = Vector3.Distance(placedFloorPosition, anchorPos);
            // Ignore sudden SLAM relocalization glitches (> 25 cm jump), softly damp small legitimate corrections
            if (delta > 0.002f && delta < 0.25f)
            {
                placedFloorPosition = Vector3.MoveTowards(placedFloorPosition, anchorPos, Time.deltaTime * 0.08f);
                ApplyPlacedPCTransform();
            }
        }

        public void ToggleARMode()
        {
            SetARMode(!IsARModeActive);
        }

        /// <summary>
        /// Re-enters floor scanning so the user can move the PC to a new spot on the real floor.
        /// </summary>
        public void ResetFloorPlacement()
        {
            if (!IsARModeActive) return;
            isPlacedOnFloor = false;
            hasValidFloorHit = false;
            ClearFloorAnchor();
            if (arPlaneManager != null)
            {
                arPlaneManager.enabled = true;
                arPlaneManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            }
            if (pcRoot != null) pcRoot.gameObject.SetActive(false);
            if (floorRingReticle != null) floorRingReticle.SetActive(false);
            StatusMessage = "Point camera slowly at the floor to detect surface...";
            OnARModeChanged?.Invoke(IsARModeActive);
        }

        public void SetARMode(bool enable)
        {
            if (pcRoot != null && !savedOriginalTransform)
            {
                originalPcPos = pcRoot.position;
                originalPcRot = pcRoot.rotation;
                originalPcScale = pcRoot.localScale;
                savedOriginalTransform = true;
            }

            IsARModeActive = enable;

            if (studioCamera != null) studioCamera.gameObject.SetActive(!enable);

            if (enable)
            {
                EnsureARFoundationRig();
                RemoveStudioFloorPlaneInAR();
                currentArScaleMultiplier = arPlacementScale;
                isPlacedOnFloor = false;
                hasValidFloorHit = false;

                if (permissionCoroutine != null) StopCoroutine(permissionCoroutine);
                permissionCoroutine = StartCoroutine(EnableARSessionRoutine());
            }
            else
            {
                if (permissionCoroutine != null)
                {
                    StopCoroutine(permissionCoroutine);
                    permissionCoroutine = null;
                }

                ClearFloorAnchor();
                if (arSessionGo != null) arSessionGo.SetActive(false);
                if (xrOriginGo != null) xrOriginGo.SetActive(false);
                if (floorRingReticle != null) floorRingReticle.SetActive(false);

                RestoreStudioFloorMesh();
                StatusMessage = string.Empty;

                if (pcRoot != null && savedOriginalTransform)
                {
                    pcRoot.gameObject.SetActive(true);
                    pcRoot.position = originalPcPos;
                    pcRoot.rotation = originalPcRot;
                    pcRoot.localScale = originalPcScale;
                }
            }

            OnARModeChanged?.Invoke(IsARModeActive);
        }

        private IEnumerator EnableARSessionRoutine()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                StatusMessage = "AR Mode: Requesting Camera Permission...";
                OnARModeChanged?.Invoke(IsARModeActive);
                Permission.RequestUserPermission(Permission.Camera);

                float wait = 0f;
                while (!Permission.HasUserAuthorizedPermission(Permission.Camera) && wait < 10f)
                {
                    wait += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
                {
                    StatusMessage = "Camera permission required for AR Floor Tracking.";
                    OnARModeChanged?.Invoke(IsARModeActive);
                    yield break;
                }
            }
#endif

            if (xrOriginGo != null) xrOriginGo.SetActive(true);
            if (arSessionGo != null) arSessionGo.SetActive(true);
            if (arSession != null) arSession.Reset();
            if (arPlaneManager != null)
            {
                arPlaneManager.enabled = true;
                arPlaneManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            }

            if (Application.isEditor)
            {
                // Editor fallback: place PC on y=0 immediately so Editor Play Mode stays smooth
                if (pcRoot != null) pcRoot.gameObject.SetActive(true);
                PlacePCAtFloorPose(new Pose(new Vector3(0f, 0f, 2.0f), Quaternion.identity));
                StatusMessage = "AR Mode (Editor): Drag to rotate PC • Tap any part to inspect";
            }
            else
            {
                // On real Android phone: wait for ARCore to detect the real physical floor first
                if (pcRoot != null) pcRoot.gameObject.SetActive(false);
                if (floorRingReticle != null) floorRingReticle.SetActive(false);
                StatusMessage = "Move phone slowly over the floor to track surface...";
            }

            OnARModeChanged?.Invoke(IsARModeActive);
            permissionCoroutine = null;
            yield break;
        }

        #region Studio Floor Plane Stripping (Removes Giant White Plane in AR)

        private void RemoveStudioFloorPlaneInAR()
        {
            if (pcRoot == null) return;

            if (detailsMeshFilter == null)
            {
                // Find the baked capacitors_wires_details mesh which contains the 4-vertex 16m x 16m white floor quad
                var filters = pcRoot.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < filters.Length; i++)
                {
                    string n = filters[i].name.ToLowerInvariant();
                    if (n.Contains("capacitors_wires_details") || (filters[i].sharedMesh != null && filters[i].sharedMesh.bounds.size.x > 8f))
                    {
                        detailsMeshFilter = filters[i];
                        originalDetailsMesh = filters[i].sharedMesh;
                        break;
                    }
                }
            }

            if (detailsMeshFilter == null || originalDetailsMesh == null) return;

            if (floorlessDetailsMesh == null)
            {
                floorlessDetailsMesh = BuildFloorlessMesh(originalDetailsMesh);
            }

            if (floorlessDetailsMesh != null)
            {
                detailsMeshFilter.sharedMesh = floorlessDetailsMesh;
            }
            else
            {
                // Safe fallback if mesh is not readable: hide only the object if needed
                detailsMeshFilter.gameObject.SetActive(false);
            }
        }

        private void RestoreStudioFloorMesh()
        {
            if (detailsMeshFilter != null && originalDetailsMesh != null)
            {
                detailsMeshFilter.sharedMesh = originalDetailsMesh;
                detailsMeshFilter.gameObject.SetActive(true);
            }
        }

        private static Mesh BuildFloorlessMesh(Mesh source)
        {
            if (source == null || !source.isReadable) return null;

            Vector3[] verts = source.vertices;
            if (verts == null || verts.Length == 0) return null;

            Mesh copy = Instantiate(source);
            copy.name = source.name + "_ARFloorless";

            for (int sub = 0; sub < copy.subMeshCount; sub++)
            {
                int[] tris = copy.GetTriangles(sub);
                var kept = new List<int>(tris.Length);

                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    Vector3 v0 = verts[tris[i]];
                    Vector3 v1 = verts[tris[i + 1]];
                    Vector3 v2 = verts[tris[i + 2]];

                    // Filter out ONLY triangles belonging to the giant 16m x 16m white studio floor (|x| or |z| > 2.5m)
                    bool isGiantFloor =
                        Mathf.Abs(v0.x) > 2.5f || Mathf.Abs(v0.z) > 2.5f ||
                        Mathf.Abs(v1.x) > 2.5f || Mathf.Abs(v1.z) > 2.5f ||
                        Mathf.Abs(v2.x) > 2.5f || Mathf.Abs(v2.z) > 2.5f;

                    if (!isGiantFloor)
                    {
                        kept.Add(tris[i]);
                        kept.Add(tris[i + 1]);
                        kept.Add(tris[i + 2]);
                    }
                }

                copy.SetTriangles(kept, sub);
            }

            copy.RecalculateBounds();
            return copy;
        }

        #endregion

        #region AR Foundation Rig Construction

        private void EnsureARFoundationRig()
        {
            // In Unity Editor without an active XR loader, use a lightweight preview camera
            // so Unity does not spam "No active XRSessionSubsystem / XRCameraSubsystem" warnings.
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
                    arSessionGo = new GameObject("AR Session");
                    arSessionGo.SetActive(false); // Configure before Awake/OnEnable runs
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
                    xrOriginGo = new GameObject("XR Origin (Editor Preview)");
                    xrOriginGo.SetActive(false);
                    var camGo = new GameObject("AR Preview Camera");
                    camGo.transform.SetParent(xrOriginGo.transform, false);
                    camGo.transform.localPosition = new Vector3(0f, 1.15f, -0.4f);
                    camGo.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                    arCamera = camGo.AddComponent<Camera>();
                    arCamera.clearFlags = CameraClearFlags.SolidColor;
                    arCamera.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 1f);
                    arCamera.nearClipPlane = 0.05f;
                    arCamera.farClipPlane = 40f;
                    arCamera.fieldOfView = 60f;
                    var urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                    urpData.renderPostProcessing = false;
                    urpData.antialiasing = AntialiasingMode.None;
                    camGo.AddComponent<AudioListener>();
                    EnsureFloorRingReticle();
                    return;
                }

                var existingOrigin = FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
                if (existingOrigin != null)
                {
                    xrOrigin = existingOrigin;
                    xrOriginGo = existingOrigin.gameObject;
                    arCamera = existingOrigin.Camera;
                    arCameraManager = existingOrigin.GetComponentInChildren<ARCameraManager>(true);
                    arPlaneManager = existingOrigin.GetComponent<ARPlaneManager>();
                    arRaycastManager = existingOrigin.GetComponent<ARRaycastManager>();
                }
                else
                {
                    // Create inactive first so CameraFloorOffsetObject, Camera, and TrackedPoseDriver
                    // are completely assigned BEFORE XROrigin.Awake() runs (zero setup warnings!).
                    xrOriginGo = new GameObject("XR Origin (ARCore)");
                    xrOriginGo.SetActive(false);

                    var offsetGo = new GameObject("Camera Offset");
                    offsetGo.transform.SetParent(xrOriginGo.transform, false);

                    var camGo = new GameObject("AR Camera");
                    camGo.transform.SetParent(offsetGo.transform, false);
                    camGo.tag = "Untagged";

                    arCamera = camGo.AddComponent<Camera>();
                    arCamera.clearFlags = CameraClearFlags.SolidColor;
                    arCamera.backgroundColor = Color.black;
                    arCamera.nearClipPlane = 0.05f;
                    arCamera.farClipPlane = 40f;
                    arCamera.fieldOfView = 60f;

                    var urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                    urpData.renderPostProcessing = false;
                    urpData.antialiasing = AntialiasingMode.None;
                    camGo.AddComponent<AudioListener>();

                    arCameraManager = camGo.AddComponent<ARCameraManager>();
                    arCameraManager.requestedFacingDirection = CameraFacingDirection.World;
                    // CRITICAL for AR stability with Hand Tracking: keep FIXED focus (autoFocus = false) so putting a hand
                    // in front of the lens never triggers lens focus-breathing or breaks ARCore background floor tracking!
                    arCameraManager.autoFocusRequested = false;

                    arCameraBackground = camGo.AddComponent<ARCameraBackground>();

                    // Bind TrackedPoseDriver to HandheldARInputDevice + XRHMD for 6-DoF ARCore tracking
                    var poseDriver = camGo.AddComponent<TrackedPoseDriver>();
                    poseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
                    poseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

                    var posAction = new InputAction("ARPosition", InputActionType.Value, expectedControlType: "Vector3");
                    posAction.AddBinding("<XRHMD>/centerEyePosition");
                    posAction.AddBinding("<HandheldARInputDevice>/devicePosition");
                    poseDriver.positionInput = new InputActionProperty(posAction);

                    var rotAction = new InputAction("ARRotation", InputActionType.Value, expectedControlType: "Quaternion");
                    rotAction.AddBinding("<XRHMD>/centerEyeRotation");
                    rotAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
                    poseDriver.rotationInput = new InputActionProperty(rotAction);

                    var stateAction = new InputAction("ARTrackingState", InputActionType.Value, expectedControlType: "Integer");
                    stateAction.AddBinding("<XRHMD>/trackingState");
                    stateAction.AddBinding("<HandheldARInputDevice>/trackingState");
                    poseDriver.trackingStateInput = new InputActionProperty(stateAction);

                    xrOrigin = xrOriginGo.AddComponent<XROrigin>();
                    xrOrigin.CameraFloorOffsetObject = offsetGo;
                    xrOrigin.Camera = arCamera;
                    xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;

                    // Horizontal floor/surface tracking ONLY — planePrefab = null so NO opaque planes clutter the floor
                    arPlaneManager = xrOriginGo.AddComponent<ARPlaneManager>();
                    arPlaneManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
                    arPlaneManager.planePrefab = null;

                    arRaycastManager = xrOriginGo.AddComponent<ARRaycastManager>();
                    arAnchorManager = xrOriginGo.AddComponent<ARAnchorManager>();
                }
                xrOriginGo.SetActive(false);
            }

            EnsureFloorRingReticle();
        }

        private void EnsureFloorRingReticle()
        {
            if (floorRingReticle != null) return;

            floorRingReticle = new GameObject("AR_FloorRingReticle");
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
            const float radius = 0.18f;
            lr.positionCount = segments;
            for (int i = 0; i < segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0.004f, Mathf.Sin(angle) * radius));
            }

            floorRingReticle.SetActive(false);
        }

        #endregion

        #region Real ARCore Floor Tracking & Placement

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
                    StatusMessage = "Floor tracked! Tap anywhere on the floor to place the PC.";
                    OnARModeChanged?.Invoke(IsARModeActive);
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

            // Try direct raycast at tap point first, otherwise use the locked floor ring pose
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
            if (pcRoot == null) return;

            isPlacedOnFloor = true;
            placedFloorPosition = floorPose.position;

            // Attach a native ARCore ARAnchor at the exact placed floor pose so SLAM keeps the PC locked in space
            ClearFloorAnchor();
            if (!Application.isEditor && arAnchorManager != null)
            {
                placedFloorAnchorGo = new GameObject("AR_PCFloorAnchor");
                placedFloorAnchorGo.transform.SetPositionAndRotation(floorPose.position, Quaternion.identity);
                placedFloorAnchor = placedFloorAnchorGo.AddComponent<ARAnchor>();
            }

            // Freeze plane discovery after placement so moving hands in front of camera don't trigger plane re-merging jitter
            if (arPlaneManager != null)
            {
                arPlaneManager.requestedDetectionMode = PlaneDetectionMode.None;
            }

            // Orient the PC's open glass interior (+Z) toward the user's AR camera horizontally
            if (arCamera != null)
            {
                Vector3 toCam = arCamera.transform.position - placedFloorPosition;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.001f)
                {
                    placedYawDegrees = Quaternion.LookRotation(toCam.normalized, Vector3.up).eulerAngles.y;
                }
            }

            pcRoot.gameObject.SetActive(true);
            ApplyPlacedPCTransform();

            if (floorRingReticle != null) floorRingReticle.SetActive(false);

            StatusMessage = "PC anchored on floor! Walk around • Drag to spin • Pinch to resize • Tap part to inspect";
            OnARModeChanged?.Invoke(IsARModeActive);
        }

        private void ApplyPlacedPCTransform()
        {
            if (pcRoot == null) return;

            pcRoot.localScale = originalPcScale * currentArScaleMultiplier;
            pcRoot.rotation = Quaternion.Euler(0f, placedYawDegrees, 0f);

            // Compute actual casing bounds so the PC's rubber feet sit FLUSH on placedFloorPosition.y
            // and its XZ center sits directly over placedFloorPosition.xz
            Bounds casingBounds = GetCasingWorldBounds();
            Vector3 currentFeetCenter = new Vector3(casingBounds.center.x, casingBounds.min.y, casingBounds.center.z);
            Vector3 shift = placedFloorPosition - currentFeetCenter;
            pcRoot.position += shift;
        }

        private Bounds GetCasingWorldBounds()
        {
            var renderers = pcRoot.GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].name.Equals("casing", StringComparison.OrdinalIgnoreCase))
                {
                    return renderers[i].bounds;
                }
            }

            // Fallback: encapsulate all non-floor renderers
            Bounds combined = new Bounds(pcRoot.position, Vector3.one * 0.2f);
            bool init = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].bounds.size.x > 6f) continue;
                if (!init)
                {
                    combined = renderers[i].bounds;
                    init = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }
            return combined;
        }

        private void HandlePlacedPCInteractions()
        {
            if (pcRoot == null) return;

            // 1. Two-finger pinch to resize the PC while keeping rubber feet glued to the real floor
            if (UnifiedPointerInput.GetTwoFingerPinchAndPan(out float pinchDeltaPx, out _))
            {
                arDragging = false;
                if (Mathf.Abs(pinchDeltaPx) > 0.01f)
                {
                    currentArScaleMultiplier = Mathf.Clamp(
                        currentArScaleMultiplier + pinchDeltaPx * 0.0008f,
                        minArScale,
                        maxArScale);
                    ApplyPlacedPCTransform();
                }
                return;
            }

            // 2. Single-finger drag to spin the PC cleanly in place on the floor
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
                    placedYawDegrees -= delta.x * 0.35f;
                    ApplyPlacedPCTransform();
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

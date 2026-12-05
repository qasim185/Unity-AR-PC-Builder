using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Building
{
    /// <summary>
    /// Phase 1 Pre-Installation Staging Controller:
    /// - Positions candidate parts at 'AssemblyStagingPoint' directly outside the open chamber of Casing 5.
    /// - Supports snappy stepped rotations (Q/E for roll, R for yaw, F for 180° flip).
    /// - Smoothly slerps orientation and applies subtle floating hover bobbing.
    /// - Displays the Staging Action Bar HUD with rotation buttons and [INSTALL INTO CASE] trigger.
    /// - Seamlessly flies and snaps the staged part into the target chassis slot on installation.
    /// </summary>
    public class PartStagingController : MonoBehaviour
    {
        private static PartStagingController _instance;
        public static PartStagingController Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<PartStagingController>();
                    if (_instance == null)
                    {
                        var go = new GameObject("PartStagingController");
                        _instance = go.AddComponent<PartStagingController>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Staging Configuration")]
        [SerializeField] private Transform stagingAnchor;
        [SerializeField] private float rotationSpeed = 12f;
        [SerializeField] private float bobAmplitude = 0.005f;
        [SerializeField] private float bobFrequency = 2.0f;

        [Header("UI Action Bar")]
        [SerializeField] private GameObject stagingActionBar;

        [Header("Live Holographic Ghost")]
        [SerializeField] private GameObject activeGhostInstance;
        [SerializeField] private MountSlot activeGhostSlot;
        private Material ghostMaterial;
        private Vector3 defaultSlotLocalPos = Vector3.zero;
        private Vector3 defaultStagingLocalPos = Vector3.zero;

        [Header("Re-adjustment Mode")]
        [SerializeField] private bool isReAdjusting = false;
        [SerializeField] private GameObject selectedInstalledPart;
        [SerializeField] private MountSlot selectedInstalledSlot;

        [Header("Runtime State")]
        [SerializeField] private GameObject currentlyStagedPart;
        [SerializeField] private PCPartCategory stagedCategory = PCPartCategory.Motherboard;
        [SerializeField] private Quaternion targetRotation = Quaternion.identity;
        [SerializeField] private Vector3 baseLocalPosition = Vector3.zero;

        public Transform StagingAnchor
        {
            get => stagingAnchor;
            set => stagingAnchor = value;
        }

        public GameObject CurrentlyStagedPart => currentlyStagedPart;
        public PCPartCategory StagedCategory => stagedCategory;
        public GameObject ActiveGhostInstance => activeGhostInstance;
        public bool IsReAdjusting => isReAdjusting;
        public GameObject SelectedInstalledPart => selectedInstalledPart;
        public MountSlot SelectedInstalledSlot => selectedInstalledSlot;
        public GameObject StagingActionBar
        {
            get => stagingActionBar;
            set => stagingActionBar = value;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            EnsureStagingAnchor();
        }

        private void Start()
        {
            EnsureStagingAnchor();
            WireUpStagingActionBarButtons();
            if (stagingActionBar != null)
            {
                stagingActionBar.SetActive(currentlyStagedPart != null || isReAdjusting);
            }
        }

        public void WireUpStagingActionBarButtons()
        {
            if (stagingActionBar == null) return;

            var btnCCW = stagingActionBar.transform.Find("BtnRotateCCW")?.GetComponent<UnityEngine.UI.Button>();
            if (btnCCW != null)
            {
                btnCCW.onClick.RemoveAllListeners();
                btnCCW.onClick.AddListener(RotateCounterClockwise);
            }

            var btnFlip = stagingActionBar.transform.Find("BtnFlip")?.GetComponent<UnityEngine.UI.Button>();
            if (btnFlip != null)
            {
                btnFlip.onClick.RemoveAllListeners();
                btnFlip.onClick.AddListener(Flip180);
            }

            var btnFlip90 = stagingActionBar.transform.Find("Btn_Flip90")?.GetComponent<UnityEngine.UI.Button>();
            if (btnFlip90 == null)
            {
                btnFlip90 = stagingActionBar.transform.Find("BtnFlip90")?.GetComponent<UnityEngine.UI.Button>();
            }
            if (btnFlip90 != null)
            {
                btnFlip90.onClick.RemoveAllListeners();
                btnFlip90.onClick.AddListener(Flip90Pitch);
            }

            var btnCW = stagingActionBar.transform.Find("BtnRotateCW")?.GetComponent<UnityEngine.UI.Button>();
            if (btnCW != null)
            {
                btnCW.onClick.RemoveAllListeners();
                btnCW.onClick.AddListener(RotateClockwise);
            }

            // Directional Nudge Buttons
            var btnNudgeUp = stagingActionBar.transform.Find("BtnNudgeUp")?.GetComponent<UnityEngine.UI.Button>();
            if (btnNudgeUp != null)
            {
                btnNudgeUp.onClick.RemoveAllListeners();
                btnNudgeUp.onClick.AddListener(() => NudgePosition(Vector3.up * 0.02f));
            }

            var btnNudgeDown = stagingActionBar.transform.Find("BtnNudgeDown")?.GetComponent<UnityEngine.UI.Button>();
            if (btnNudgeDown != null)
            {
                btnNudgeDown.onClick.RemoveAllListeners();
                btnNudgeDown.onClick.AddListener(() => NudgePosition(Vector3.down * 0.02f));
            }

            var btnNudgeLeft = stagingActionBar.transform.Find("BtnNudgeLeft")?.GetComponent<UnityEngine.UI.Button>();
            if (btnNudgeLeft != null)
            {
                btnNudgeLeft.onClick.RemoveAllListeners();
                btnNudgeLeft.onClick.AddListener(() => NudgePosition(-Vector3.forward * 0.02f));
            }

            var btnNudgeRight = stagingActionBar.transform.Find("BtnNudgeRight")?.GetComponent<UnityEngine.UI.Button>();
            if (btnNudgeRight != null)
            {
                btnNudgeRight.onClick.RemoveAllListeners();
                btnNudgeRight.onClick.AddListener(() => NudgePosition(Vector3.forward * 0.02f));
            }

            var btnDepthIn = stagingActionBar.transform.Find("BtnDepthIn")?.GetComponent<UnityEngine.UI.Button>();
            if (btnDepthIn != null)
            {
                btnDepthIn.onClick.RemoveAllListeners();
                btnDepthIn.onClick.AddListener(() => NudgePosition(-Vector3.right * 0.02f));
            }

            var btnDepthOut = stagingActionBar.transform.Find("BtnDepthOut")?.GetComponent<UnityEngine.UI.Button>();
            if (btnDepthOut != null)
            {
                btnDepthOut.onClick.RemoveAllListeners();
                btnDepthOut.onClick.AddListener(() => NudgePosition(Vector3.right * 0.02f));
            }

            // Primary action button (Install or Done/Lock Position)
            var btnInstall = stagingActionBar.transform.Find("BtnInstall")?.GetComponent<UnityEngine.UI.Button>();
            if (btnInstall != null)
            {
                btnInstall.onClick.RemoveAllListeners();
                btnInstall.onClick.AddListener(OnPrimaryActionButtonClicked);
            }

            // Secondary Unmount button
            var btnUnmount = stagingActionBar.transform.Find("BtnUnmount")?.GetComponent<UnityEngine.UI.Button>();
            if (btnUnmount != null)
            {
                btnUnmount.onClick.RemoveAllListeners();
                btnUnmount.onClick.AddListener(UnmountToStaging);
            }
        }

        private void OnPrimaryActionButtonClicked()
        {
            if (isReAdjusting)
            {
                ExitReAdjustmentMode();
            }
            else
            {
                InstallStagedPart();
            }
        }

        /// <summary>
        /// Nudges the staged or re-adjusting part's position by delta (default 2cm = 0.02m).
        /// </summary>
        public void NudgePosition(Vector3 delta)
        {
            if (isReAdjusting && selectedInstalledPart != null)
            {
                selectedInstalledPart.transform.position += delta;
                Debug.Log($"[PartStagingController] Re-adjust Nudge {delta} -> {selectedInstalledPart.transform.position}");
                return;
            }

            if (currentlyStagedPart == null) return;
            baseLocalPosition += delta;
            float bobOffset = Mathf.Sin(Time.time * bobFrequency) * bobAmplitude;
            currentlyStagedPart.transform.position = (stagingAnchor != null ? stagingAnchor.position : Vector3.zero) + baseLocalPosition + new Vector3(0f, bobOffset, 0f);

            SyncGhost();
            Debug.Log($"[PartStagingController] NudgePosition {delta} -> baseLocalPosition: {baseLocalPosition}");
        }

        private void Update()
        {
            // 3D Touch Tap / Left-Click Raycast to select installed parts in chassis for re-adjustment
            if (Core.UnifiedPointerInput.WasPrimaryPressedOutsideUI(out Vector2 screenPos))
            {
                TryRaycastSelectInstalledPart(screenPos);
            }

            if (Keyboard.current != null && (currentlyStagedPart != null || isReAdjusting))
            {
                // Rotation shortcuts
                if (Keyboard.current.qKey.wasPressedThisFrame)
                {
                    RotateCounterClockwise();
                }
                if (Keyboard.current.eKey.wasPressedThisFrame)
                {
                    RotateClockwise();
                }
                if (Keyboard.current.rKey.wasPressedThisFrame)
                {
                    RotateYaw();
                }
                if (Keyboard.current.fKey.wasPressedThisFrame)
                {
                    Flip180();
                }
                if (Keyboard.current.gKey.wasPressedThisFrame)
                {
                    Flip90Pitch();
                }

                // Directional Nudge keyboard shortcuts (0.02m = 2cm step)
                if (Keyboard.current.upArrowKey.wasPressedThisFrame)
                {
                    NudgePosition(Vector3.up * 0.02f);
                }
                if (Keyboard.current.downArrowKey.wasPressedThisFrame)
                {
                    NudgePosition(Vector3.down * 0.02f);
                }
                if (Keyboard.current.leftArrowKey.wasPressedThisFrame)
                {
                    NudgePosition(-Vector3.forward * 0.02f);
                }
                if (Keyboard.current.rightArrowKey.wasPressedThisFrame)
                {
                    NudgePosition(Vector3.forward * 0.02f);
                }
                if (Keyboard.current.pageUpKey.wasPressedThisFrame || Keyboard.current.oKey.wasPressedThisFrame)
                {
                    NudgePosition(-Vector3.right * 0.02f);
                }
                if (Keyboard.current.pageDownKey.wasPressedThisFrame || Keyboard.current.uKey.wasPressedThisFrame)
                {
                    NudgePosition(Vector3.right * 0.02f);
                }

                if (Keyboard.current.spaceKey.wasPressedThisFrame)
                {
                    OnPrimaryActionButtonClicked();
                }
            }

            if (currentlyStagedPart != null)
            {
                // Smoothly slerp rotation toward targetRotation
                currentlyStagedPart.transform.rotation = Quaternion.Slerp(
                    currentlyStagedPart.transform.rotation,
                    targetRotation,
                    Time.deltaTime * rotationSpeed);

                // Subtle vertical floating bob: sin(Time.time * 2f) * 0.005m
                float bobOffset = Mathf.Sin(Time.time * bobFrequency) * bobAmplitude;
                currentlyStagedPart.transform.position = (stagingAnchor != null ? stagingAnchor.position : Vector3.zero) + baseLocalPosition + new Vector3(0f, bobOffset, 0f);

                // Real-time synchronization of ghost position and rotation inside the chassis MountSlot
                SyncGhost();
            }
        }

        public void EnsureStagingAnchor()
        {
            if (stagingAnchor == null)
            {
                var found = GameObject.Find("AssemblyStagingPoint");
                if (found != null)
                {
                    stagingAnchor = found.transform;
                }
                else
                {
                    var anchorGo = new GameObject("AssemblyStagingPoint");
                    // Position approx 0.35m out along open side axis (+X), eye-level with mobo tray (Y=0.74m)
                    anchorGo.transform.position = new Vector3(0.35f, 0.74f, -0.04f);
                    anchorGo.transform.rotation = Quaternion.identity;
                    stagingAnchor = anchorGo.transform;
                }
            }
        }

        /// <summary>
        /// Stages a part prefab at AssemblyStagingPoint.
        /// </summary>
        public void StagePart(GameObject partPrefab)
        {
            StagePart(partPrefab, null, PCPartCategory.Motherboard, partPrefab != null ? partPrefab.name : null, null);
        }

        public static bool IsSystemPoweredOn()
        {
            return (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn) ||
                   (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn);
        }

        public static bool BlockIfSystemPoweredOn(string actionDescription = "modify hardware")
        {
            if (!IsSystemPoweredOn()) return false;
            Audio.BuildAudioFeedback.Instance?.PlayErrorBeepTwice();
            UI.FeedbackToastUI.Show($"Turn OFF the PC first before you {actionDescription}!", true);
            Debug.LogWarning($"[PartStagingController] Blocked attempt to {actionDescription} while PC is powered ON.");
            return true;
        }

        /// <summary>
        /// Stages a part with category, isolation of sub-models (like Rams or Processors), and metadata.
        /// </summary>
        public void StagePart(GameObject partPrefab, string childName, PCPartCategory category, string partDisplayName = null, string specs = null)
        {
            if (BlockIfSystemPoweredOn("install or swap parts")) return;

            if (partPrefab == null)
            {
                Debug.LogError("[PartStagingController] Cannot stage: partPrefab is null!");
                return;
            }

            EnsureStagingAnchor();

            // Clear old staged part if present
            ClearStagedPart();

            stagedCategory = category;
            Vector3 targetPos = stagingAnchor.position;
            Quaternion targetRot = Quaternion.identity;

            // Handle multi-part collections (e.g. Rams.glb, Nvme.glb, Hardisk.glb, PSU.glb, Heatsink.glb).
            // Standalone calibrated prefabs (which already carry PartTransformOffset or have <= 1 child)
            // are instantiated directly so their root transform & calibrated offsets are preserved intact.
            bool isStandalonePrefab = partPrefab.GetComponent<PartTransformOffset>() != null ||
                                      partPrefab.GetComponent<MeshFilter>() != null ||
                                      partPrefab.transform.childCount <= 1;

            if (!string.IsNullOrEmpty(childName) && !isStandalonePrefab)
            {
                var container = new GameObject(childName.Trim());
                container.transform.SetParent(stagingAnchor, false);
                container.transform.position = targetPos;
                container.transform.rotation = targetRot;

                var tempInstance = Instantiate(partPrefab, container.transform);
                Transform foundChild = null;
                string trimmedTarget = childName.Trim();

                // Pass 1: Exact name match (prevents "DDR4" from matching "Kingston HyperX FURY DDR4")
                foreach (Transform child in tempInstance.transform)
                {
                    if (string.Equals(child.name.Trim(), trimmedTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        foundChild = child;
                        break;
                    }
                }

                // Pass 2: Substring fallback if no exact match exists
                if (foundChild == null)
                {
                    foreach (Transform child in tempInstance.transform)
                    {
                        if (child.name.IndexOf(trimmedTarget, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            foundChild = child;
                            break;
                        }
                    }
                }

                if (foundChild != null)
                {
                    foundChild.SetParent(container.transform, true);
                    foundChild.localRotation = Quaternion.identity;

                    tempInstance.transform.SetParent(null);
                    tempInstance.SetActive(false);
                    if (Application.isPlaying) Destroy(tempInstance);
                    else DestroyImmediate(tempInstance);

                    // Center child inside container
                    var renderers = foundChild.GetComponentsInChildren<Renderer>(false);
                    if (renderers.Length > 0)
                    {
                        Bounds b = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                        Vector3 centerOffset = b.center - targetPos;
                        foundChild.position -= centerOffset;
                    }
                    currentlyStagedPart = container;
                }
                else
                {
                    tempInstance.name = childName.Trim();
                    tempInstance.transform.SetParent(stagingAnchor, false);
                    tempInstance.transform.position = targetPos;
                    tempInstance.transform.rotation = targetRot;

                    if (Application.isPlaying) Destroy(container);
                    else DestroyImmediate(container);

                    currentlyStagedPart = tempInstance;
                }
            }
            else
            {
                currentlyStagedPart = Instantiate(partPrefab, stagingAnchor);
                currentlyStagedPart.name = !string.IsNullOrEmpty(childName) ? childName.Trim() : partPrefab.name;
                currentlyStagedPart.transform.position = targetPos;
                currentlyStagedPart.transform.rotation = targetRot;
            }

            // Ensure scale matches prefab and apply calibrated PartTransformOffset scaleMultiplier ONCE
            Vector3 prefabScale = partPrefab.transform.localScale;
            Vector3 baseScale = (prefabScale != Vector3.zero) ? prefabScale : Vector3.one;
            currentlyStagedPart.transform.localScale = baseScale;

            baseLocalPosition = Vector3.zero;
            // Attach or preserve PartTransformOffset for target slot snapping
            PartSpawner.EnsurePartTransformOffset(currentlyStagedPart, stagedCategory);

            // Apply calibrated scaleMultiplier once at staging time so preview, ghost, and installed part match 1:1
            var pto = currentlyStagedPart.GetComponent<PartTransformOffset>();
            if (pto != null && pto.scaleMultiplier != Vector3.zero)
            {
                currentlyStagedPart.transform.localScale = Vector3.Scale(baseScale, pto.scaleMultiplier);
            }

            // Find best matching MountSlot in scene to align base calibrated orientation and ghost
            MountSlot destSlot = MountSlot.FindBestSlotForPart(currentlyStagedPart, stagedCategory);
            Quaternion slotBaseRot = (destSlot != null) ? destSlot.transform.rotation : Quaternion.identity;

            // Initialize target rotation: slot base rotation multiplied by PartTransformOffset calibration
            Vector3 offsetEuler = (pto != null && pto.rotationOffset != Vector3.zero) ? pto.rotationOffset : Vector3.zero;
            targetRotation = slotBaseRot * Quaternion.Euler(offsetEuler);
            currentlyStagedPart.transform.rotation = targetRotation;

            // Attach metadata
            var meta = currentlyStagedPart.GetComponent<Core.PartMetadata>();
            if (meta == null) meta = currentlyStagedPart.AddComponent<Core.PartMetadata>();
            meta.partName = !string.IsNullOrEmpty(partDisplayName) ? partDisplayName : currentlyStagedPart.name;
            meta.category = stagedCategory;
            meta.specs = specs ?? "";
            meta.socket = !string.IsNullOrEmpty(specs) ? Core.CompatibilityEngine.ExtractSocket(specs) : Core.CompatibilityEngine.GetSocket(currentlyStagedPart);
            if (string.IsNullOrEmpty(meta.socket) || meta.socket == "Unknown")
            {
                meta.socket = Core.CompatibilityEngine.GetSocket(currentlyStagedPart);
            }
            meta.wattage = !string.IsNullOrEmpty(specs) ? Core.CompatibilityEngine.ExtractWattage(specs) : Core.CompatibilityEngine.GetWattage(currentlyStagedPart);

            // If fan or cooler, ensure frame is root and rotor is child
            if (stagedCategory == PCPartCategory.Fans || stagedCategory == PCPartCategory.Cooler)
            {
                PartSpawner.NormalizeFanHierarchy(currentlyStagedPart);
            }

            // Highlight target chassis mount slot
            MountSlot.UpdateAllSlotHighlights(stagedCategory, currentlyStagedPart);

            // Create live semi-transparent ghost silhouette inside the chassis mount slot
            CreateGhostForStagedPart(currentlyStagedPart, stagedCategory);

            // Show Action Bar UI
            if (stagingActionBar != null)
            {
                stagingActionBar.SetActive(true);
                WireUpStagingActionBarButtons();
            }

            // If a Motherboard was staged, refresh CPU selection if Processor is open
            if (stagedCategory == PCPartCategory.Motherboard && PartSelectionUI.Instance != null && PartSelectionUI.Instance.CurrentCategory == PCPartCategory.CPU)
            {
                PartSelectionUI.Instance.RefreshCurrentCategory();
            }

            Debug.Log($"[PartStagingController] Staged {currentlyStagedPart.name} ({stagedCategory}) at {currentlyStagedPart.transform.position}");
        }

        public void RotateClockwise()
        {
            if (isReAdjusting && selectedInstalledPart != null)
            {
                selectedInstalledPart.transform.rotation = Quaternion.Euler(0f, 0f, 90f) * selectedInstalledPart.transform.rotation;
                Debug.Log($"[PartStagingController] Re-adjust Rotate CW on {selectedInstalledPart.name} -> {selectedInstalledPart.transform.eulerAngles}");
                return;
            }

            if (currentlyStagedPart == null) return;
            targetRotation = Quaternion.Euler(0f, 0f, 90f) * targetRotation;
            SyncGhost();
            Debug.Log("[PartStagingController] Rotate Clockwise -> targetRotation: " + targetRotation.eulerAngles);
        }

        public void RotateCounterClockwise()
        {
            if (isReAdjusting && selectedInstalledPart != null)
            {
                selectedInstalledPart.transform.rotation = Quaternion.Euler(0f, 0f, -90f) * selectedInstalledPart.transform.rotation;
                Debug.Log($"[PartStagingController] Re-adjust Rotate CCW on {selectedInstalledPart.name} -> {selectedInstalledPart.transform.eulerAngles}");
                return;
            }

            if (currentlyStagedPart == null) return;
            targetRotation = Quaternion.Euler(0f, 0f, -90f) * targetRotation;
            SyncGhost();
            Debug.Log("[PartStagingController] Rotate Counter-Clockwise -> targetRotation: " + targetRotation.eulerAngles);
        }

        public void RotateYaw()
        {
            if (isReAdjusting && selectedInstalledPart != null)
            {
                selectedInstalledPart.transform.rotation = Quaternion.Euler(0f, 90f, 0f) * selectedInstalledPart.transform.rotation;
                Debug.Log($"[PartStagingController] Re-adjust Rotate Yaw on {selectedInstalledPart.name} -> {selectedInstalledPart.transform.eulerAngles}");
                return;
            }

            if (currentlyStagedPart == null) return;
            targetRotation = Quaternion.Euler(0f, 90f, 0f) * targetRotation;
            SyncGhost();
            Debug.Log("[PartStagingController] Rotate Yaw -> targetRotation: " + targetRotation.eulerAngles);
        }

        public void Flip180()
        {
            if (isReAdjusting && selectedInstalledPart != null)
            {
                selectedInstalledPart.transform.rotation = Quaternion.Euler(180f, 0f, 0f) * selectedInstalledPart.transform.rotation;
                Debug.Log($"[PartStagingController] Re-adjust Flip 180° on {selectedInstalledPart.name} -> {selectedInstalledPart.transform.eulerAngles}");
                return;
            }

            if (currentlyStagedPart == null) return;
            targetRotation = Quaternion.Euler(180f, 0f, 0f) * targetRotation;
            SyncGhost();
            Debug.Log("[PartStagingController] Flip 180° -> targetRotation: " + targetRotation.eulerAngles);
        }

        /// <summary>
        /// Flips the staged or re-adjusting part by 90 degrees around its local X-axis (pitch tilt).
        /// </summary>
        public void Flip90Pitch()
        {
            if (isReAdjusting && selectedInstalledPart != null)
            {
                selectedInstalledPart.transform.rotation = Quaternion.Euler(90f, 0f, 0f) * selectedInstalledPart.transform.rotation;
                Debug.Log($"[PartStagingController] Re-adjust Flip 90° on {selectedInstalledPart.name} -> {selectedInstalledPart.transform.eulerAngles}");
                return;
            }

            if (currentlyStagedPart == null) return;
            targetRotation = Quaternion.Euler(90f, 0f, 0f) * targetRotation;
            SyncGhost();
            Debug.Log("[PartStagingController] Flip 90° -> targetRotation: " + targetRotation.eulerAngles);
        }

        /// <summary>
        /// Triggers smooth fly-in installation of the currently staged part into its chassis MountSlot.
        /// Preserves the staged rotation and position relative to the slot transform.
        /// </summary>
        public bool InstallStagedPart()
        {
            if (BlockIfSystemPoweredOn("install parts")) return false;

            if (isReAdjusting)
            {
                ExitReAdjustmentMode();
                return true;
            }

            if (currentlyStagedPart == null)
            {
                Debug.LogWarning("[PartStagingController] No part currently staged to install.");
                return false;
            }

            // If part is a Casing, swap casing
            if (stagedCategory == PCPartCategory.Casing)
            {
                string casingName = currentlyStagedPart.name;
                ClearStagedPart();
                bool swapped = CasingManager.Instance.SwapCasing(casingName);
                if (swapped)
                {
                    UI.FeedbackToastUI.Show("Part Installed: " + casingName, false);
                }
                return swapped;
            }

            // Find best matching MountSlot in scene (distinguishing NVMe vs SATA and empty fan slots)
            MountSlot targetSlot = MountSlot.FindBestSlotForPart(currentlyStagedPart, stagedCategory);

            if (targetSlot == null)
            {
                Debug.LogWarning($"[PartStagingController] No mount slot found for category: {stagedCategory}!");
                UI.FeedbackToastUI.Show("Incompatible: No mount slot found for " + stagedCategory, true);
                return false;
            }

            // Validate compatibility
            if (!targetSlot.ValidateCompatibility(currentlyStagedPart, out string failureReason))
            {
                Debug.LogWarning($"[PartStagingController] Compatibility check failed: {failureReason}");
                UI.FeedbackToastUI.Show("Incompatible: " + failureReason, true);
                return false;
            }

            // Validate physical clearance before mounting
            if (HardwareClearanceEngine.Instance != null && !HardwareClearanceEngine.Instance.ValidateStagedPartClearance(currentlyStagedPart, stagedCategory, out string clearanceError))
            {
                Debug.LogWarning($"[PartStagingController] Clearance validation failed: {clearanceError}");
                UI.FeedbackToastUI.Show(clearanceError, true);
                FlashGhostHologramRed();
                return false;
            }

            // Validate CPU socket retention arm for cooler
            if (stagedCategory == PCPartCategory.Cooler && SocketMechanism.Instance != null && !SocketMechanism.Instance.IsCPULocked)
            {
                UI.FeedbackToastUI.Show("Close and lock the CPU retention arm first!", true);
                FlashGhostHologramRed();
                return false;
            }

            // Ensure staged rotation is locked to targetRotation
            currentlyStagedPart.transform.rotation = targetRotation;

            // Direct Ghost-Matching Finalization (Bulletproof Approach):
            // Record the ghost's exact world transform before destruction
            Vector3 finalWorldPos;
            Quaternion finalWorldRot;

            if (activeGhostInstance != null)
            {
                finalWorldPos = activeGhostInstance.transform.position;
                finalWorldRot = activeGhostInstance.transform.rotation;
            }
            else
            {
                Vector3 fallbackLocalPos = defaultSlotLocalPos;
                finalWorldPos = targetSlot.transform.TransformPoint(fallbackLocalPos) + baseLocalPosition;
                finalWorldRot = currentlyStagedPart.transform.rotation;
            }

            var partToInstall = currentlyStagedPart;
            currentlyStagedPart = null;

            // Destroy the live ghost duplicate
            ClearGhost();

            // Hide action bar
            if (stagingActionBar != null)
            {
                stagingActionBar.SetActive(false);
            }

            // Clear ghost highlights
            MountSlot.UpdateAllSlotHighlights(stagedCategory, null);

            // Execute installation coroutine with exact recorded ghost world transform
            targetSlot.InstallPart(partToInstall, finalWorldRot, finalWorldPos, isWorldTransform: true);

            Debug.Log($"[PartStagingController] Installed {partToInstall.name} into {targetSlot.slotCategory} slot at worldPos {finalWorldPos} and worldRot {finalWorldRot.eulerAngles}.");
            return true;
        }

        /// <summary>
        /// Cleans up and destroys the currently staged part and any live ghost silhouette.
        /// </summary>
        public void ClearStagedPart()
        {
            ClearGhost();

            if (currentlyStagedPart != null)
            {
                currentlyStagedPart.SetActive(false);
                if (Application.isPlaying) Destroy(currentlyStagedPart);
                else DestroyImmediate(currentlyStagedPart);
                currentlyStagedPart = null;
            }

            if (stagingActionBar != null)
            {
                stagingActionBar.SetActive(false);
            }

            MountSlot.UpdateAllSlotHighlights(stagedCategory, null);
        }

        #region Live Ghost Silhouette System

        private Material GetOrCreateGhostMaterial()
        {
            if (ghostMaterial != null) return ghostMaterial;

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");

            ghostMaterial = new Material(shader);
            ghostMaterial.name = "GhostHologramMaterial";
            ghostMaterial.SetFloat("_Surface", 1f); // 1 = Transparent
            ghostMaterial.SetFloat("_Blend", 0f);   // 0 = Alpha blend
            ghostMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            ghostMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghostMaterial.SetInt("_ZWrite", 0);
            ghostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            ghostMaterial.SetColor("_BaseColor", new Color(0.0f, 0.85f, 1.0f, 0.35f)); // Cyan holographic tint
            ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return ghostMaterial;
        }

        /// <summary>
        /// Instantiates a lightweight holographic silhouette duplicate inside the target MountSlot.
        /// </summary>
        private void CreateGhostForStagedPart(GameObject originalPart, PCPartCategory category)
        {
            ClearGhost();

            if (originalPart == null) return;

            // Find best matching MountSlot in scene (distinguishing NVMe vs SATA and empty fan slots)
            MountSlot targetSlot = MountSlot.FindBestSlotForPart(originalPart, category);

            if (targetSlot == null) return;

            activeGhostSlot = targetSlot;

            // Instantiate duplicate under target slot
            activeGhostInstance = Instantiate(originalPart, targetSlot.transform);
            activeGhostInstance.name = "GhostSilhouette_" + originalPart.name;

            // Position according to PartTransformOffset calibration (scaleMultiplier is already applied on originalPart)
            Vector3 targetLocalPos = Vector3.zero;
            Vector3 targetLocalScale = originalPart.transform.localScale;
            if (originalPart.TryGetComponent<PartTransformOffset>(out var offset))
            {
                targetLocalPos = offset.positionOffset;
            }

            defaultSlotLocalPos = targetLocalPos;
            defaultStagingLocalPos = Vector3.zero;

            activeGhostInstance.transform.localPosition = targetLocalPos;
            activeGhostInstance.transform.localScale = targetLocalScale;

            // Disable all colliders on the ghost
            var colliders = activeGhostInstance.GetComponentsInChildren<Collider>(true);
            foreach (var col in colliders)
            {
                col.enabled = false;
            }

            // Strip logic components to keep the ghost lightweight
            var scripts = activeGhostInstance.GetComponentsInChildren<MonoBehaviour>(true);
            foreach (var mb in scripts)
            {
                if (mb != null && mb != this)
                {
                    Destroy(mb);
                }
            }

            // Assign holographic transparent material to all renderers
            var mat = GetOrCreateGhostMaterial();
            var renderers = activeGhostInstance.GetComponentsInChildren<Renderer>(true);
            foreach (var rend in renderers)
            {
                var mats = new Material[rend.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    mats[i] = mat;
                }
                rend.materials = mats;
            }

            // Perform initial synchronization of position and rotation
            SyncGhost();

            // Validate physical clearance, chassis covers, and socket lock, then update hologram visual tint
            if (HardwareClearanceEngine.Instance != null && !HardwareClearanceEngine.Instance.ValidateStagedPartClearance(originalPart, category, out string clearanceReason))
            {
                UI.FeedbackToastUI.Show(clearanceReason, true);
                FlashGhostHologramRed();
            }
            else if (category == PCPartCategory.Cooler && SocketMechanism.Instance != null && !SocketMechanism.Instance.IsCPULocked)
            {
                UI.FeedbackToastUI.Show("Close and lock the CPU retention arm first!", true);
                FlashGhostHologramRed();
            }
            else
            {
                SetGhostHologramCyan();
            }

            Debug.Log($"[PartStagingController] Created live ghost silhouette under slot {targetSlot.name} for {originalPart.name}");
        }

        private Coroutine ghostFlashCoroutine;

        public void FlashGhostHologramRed()
        {
            if (ghostFlashCoroutine != null) StopCoroutine(ghostFlashCoroutine);
            ghostFlashCoroutine = StartCoroutine(AnimateGhostHologramColor(new Color(1.0f, 0.15f, 0.15f, 0.55f)));
        }

        public void SetGhostHologramCyan()
        {
            if (ghostFlashCoroutine != null)
            {
                StopCoroutine(ghostFlashCoroutine);
                ghostFlashCoroutine = null;
            }
            if (ghostMaterial != null)
            {
                ghostMaterial.SetColor("_BaseColor", new Color(0.0f, 0.85f, 1.0f, 0.35f));
            }
        }

        private IEnumerator AnimateGhostHologramColor(Color targetColor)
        {
            Color cyanColor = new Color(0.0f, 0.85f, 1.0f, 0.35f);
            float duration = 2.0f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float pingPong = Mathf.PingPong(elapsed * 5f, 1f);
                Color currentColor = Color.Lerp(cyanColor, targetColor, pingPong);
                if (ghostMaterial != null)
                {
                    ghostMaterial.SetColor("_BaseColor", currentColor);
                }
                yield return null;
            }

            if (ghostMaterial != null)
            {
                ghostMaterial.SetColor("_BaseColor", targetColor);
            }
            ghostFlashCoroutine = null;
        }

        /// <summary>
        /// Synchronizes both the inside-case ghost silhouette's position and rotation in real time.
        /// </summary>
        public void SyncGhost()
        {
            if (activeGhostInstance == null || activeGhostSlot == null || currentlyStagedPart == null) return;

            // Live position sync: defaultSlotLocalPos in slot world coords + user nudge offset (baseLocalPosition)
            Vector3 slotBaseWorldPos = activeGhostSlot.transform.TransformPoint(defaultSlotLocalPos);
            activeGhostInstance.transform.position = slotBaseWorldPos + baseLocalPosition;

            // Live rotation sync: ghost matches currently staged part orientation 1:1 in world space
            activeGhostInstance.transform.rotation = currentlyStagedPart.transform.rotation;
        }

        /// <summary>
        /// Cleans up and destroys the active ghost silhouette instance.
        /// </summary>
        public void ClearGhost()
        {
            if (activeGhostInstance != null)
            {
                activeGhostInstance.SetActive(false);
                if (Application.isPlaying) Destroy(activeGhostInstance);
                else DestroyImmediate(activeGhostInstance);
                activeGhostInstance = null;
            }
            activeGhostSlot = null;
        }

        #endregion

        #region Post-Installation Re-adjustment Mode

        private void TryRaycastSelectInstalledPart(Vector2 screenPos)
        {
            if (Camera.main == null) return;

            Ray ray = Camera.main.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 50f))
            {
                var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
                foreach (var slot in allSlots)
                {
                    if (slot.IsOccupied && slot.InstalledPartTransform != null)
                    {
                        if (hit.transform == slot.InstalledPartTransform || hit.transform.IsChildOf(slot.InstalledPartTransform))
                        {
                            EnterReAdjustmentMode(slot.InstalledPartTransform.gameObject, slot);
                            return;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Enters Re-adjustment Mode for an installed component, opening the action bar for in-place nudge/rotation.
        /// </summary>
        public void EnterReAdjustmentMode(GameObject installedPart, MountSlot slot)
        {
            if (installedPart == null || slot == null) return;
            if (BlockIfSystemPoweredOn("readjust or remove parts")) return;

            // Clear any active staging or ghost
            ClearGhost();
            if (currentlyStagedPart != null)
            {
                ClearStagedPart();
            }

            isReAdjusting = true;
            selectedInstalledPart = installedPart;
            selectedInstalledSlot = slot;

            if (stagingActionBar != null)
            {
                stagingActionBar.SetActive(true);
                WireUpStagingActionBarButtons();

                UpdateActionBarHeader("RE-ADJUSTING INSTALLED COMPONENT");
                SetInstallButtonMode(false); // false = "[ DONE / LOCK POSITION ]"
                SetUnmountButtonActive(true);
            }

            string displayName = Core.CompatibilityEngine.GetPartDisplayName(installedPart);
            UI.FeedbackToastUI.Show("Re-adjusting: " + displayName, false);
            Debug.Log($"[PartStagingController] Entered Re-adjustment Mode for {installedPart.name} in {slot.name}");
        }

        /// <summary>
        /// Exits Re-adjustment Mode, locks the component position, and closes the action bar.
        /// </summary>
        public void ExitReAdjustmentMode()
        {
            if (!isReAdjusting) return;

            if (selectedInstalledPart != null)
            {
                MountSlot.EnsureInstalledCollider(selectedInstalledPart);
                string displayName = Core.CompatibilityEngine.GetPartDisplayName(selectedInstalledPart);
                UI.FeedbackToastUI.Show("Position Locked: " + displayName, false);
                Debug.Log($"[PartStagingController] Exited Re-adjustment Mode, locked {selectedInstalledPart.name}");
            }

            isReAdjusting = false;
            selectedInstalledPart = null;
            selectedInstalledSlot = null;

            if (stagingActionBar != null)
            {
                SetUnmountButtonActive(false);
                SetInstallButtonMode(true);
                stagingActionBar.SetActive(false);
            }
        }

        /// <summary>
        /// Unmounts the re-adjusted component from its chassis slot and returns it to the floating staging anchor.
        /// </summary>
        public void UnmountToStaging()
        {
            if (BlockIfSystemPoweredOn("remove parts")) return;
            if (!isReAdjusting || selectedInstalledPart == null || selectedInstalledSlot == null) return;

            var partToUnmount = selectedInstalledPart;
            var slot = selectedInstalledSlot;
            var cat = slot.slotCategory;
            Quaternion currentWorldRot = partToUnmount.transform.rotation;

            // Detach from chassis slot
            slot.InstalledPartTransform = null;
            slot.IsOccupied = false;

            if (cat == PCPartCategory.Motherboard)
            {
                var childSlots = partToUnmount.GetComponentsInChildren<MountSlot>(true);
                foreach (var cs in childSlots)
                {
                    if (cs != slot)
                    {
                        cs.UninstallPart();
                        cs.transform.SetParent(slot.transform, true);
                    }
                }
            }

            // Reset re-adjusting state
            isReAdjusting = false;
            selectedInstalledPart = null;
            selectedInstalledSlot = null;

            // Reparent to staging anchor
            EnsureStagingAnchor();
            partToUnmount.transform.SetParent(stagingAnchor, false);
            partToUnmount.transform.localPosition = Vector3.zero;

            currentlyStagedPart = partToUnmount;
            stagedCategory = cat;
            baseLocalPosition = Vector3.zero;
            targetRotation = currentWorldRot;
            currentlyStagedPart.transform.rotation = targetRotation;

            // Reset UI for standard staging mode
            if (stagingActionBar != null)
            {
                SetInstallButtonMode(true); // true = "[ INSTALL INTO CASE ]"
                SetUnmountButtonActive(false);
                UpdateActionBarHeader($"STAGING COMPONENT: {partToUnmount.name.ToUpper()}");
                WireUpStagingActionBarButtons();
            }

            // Highlight target chassis mount slot and create live ghost silhouette
            MountSlot.UpdateAllSlotHighlights(stagedCategory, currentlyStagedPart);
            CreateGhostForStagedPart(currentlyStagedPart, stagedCategory);
            Core.BuildSummaryManager.Instance?.RefreshBuild();

            string displayName = Core.CompatibilityEngine.GetPartDisplayName(partToUnmount);
            UI.FeedbackToastUI.Show("Unmounted " + displayName + " to Workbench Staging", false);
            Debug.Log($"[PartStagingController] Unmounted {partToUnmount.name} to staging anchor.");
        }

        private void SetInstallButtonMode(bool isInstall)
        {
            if (stagingActionBar == null) return;
            var btnInstall = stagingActionBar.transform.Find("BtnInstall");
            if (btnInstall == null) return;

            var txt = btnInstall.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            if (txt != null)
            {
                txt.text = isInstall ? "[ INSTALL INTO CASE ]" : "[ DONE / LOCK POSITION ]";
            }

            var img = btnInstall.GetComponent<UnityEngine.UI.Image>();
            if (img != null)
            {
                img.color = isInstall 
                    ? new Color(0.0f, 0.65f, 0.92f, 1f) 
                    : new Color(0.0f, 0.78f, 0.35f, 1f); // Vibrant emerald green for Done
            }
        }

        private void SetUnmountButtonActive(bool active)
        {
            if (stagingActionBar == null) return;
            var btnUnmount = stagingActionBar.transform.Find("BtnUnmount");
            if (btnUnmount != null)
            {
                btnUnmount.gameObject.SetActive(active);
                var txt = btnUnmount.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                if (txt != null)
                {
                    txt.text = "[ UNMOUNT / RETURN TO STAGING ]";
                    txt.fontSize = 10.5f;
                }
                var unmountRt = btnUnmount.GetComponent<RectTransform>();
                if (unmountRt != null)
                {
                    unmountRt.sizeDelta = new Vector2(230f, 40f);
                }
            }

            var rt = stagingActionBar.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.sizeDelta = new Vector2(active ? 1250f : 1010f, 50f);
            }
        }

        private void UpdateActionBarHeader(string headerText)
        {
            if (stagingActionBar == null) return;
            var title = stagingActionBar.transform.Find("TitleText")?.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            if (title != null)
            {
                title.text = headerText;
            }
        }

        #endregion
    }
}

using UnityEngine;

public enum PCPartCategory
{
    Motherboard,
    CPU,
    GPU,
    RAM,
    Storage,
    PSU,
    Cooler,
    Fans,
    Casing,
    Cooling = Cooler,
    CoolingFans = Cooler,
    Processor = CPU
}


namespace Building
{
    public class MountSlot : MonoBehaviour
    {
        [Header("Mount Slot Configuration")]
        public PCPartCategory slotCategory = PCPartCategory.Motherboard;
        [SerializeField] private GameObject slotHighlightVisual;

        [Header("Transform Calibration Offsets")]
        public Vector3 positionOffset = Vector3.zero;
        public Vector3 rotationOffset = Vector3.zero;

        [Header("Runtime State")]
        [SerializeField] private bool isOccupied = false;
        [SerializeField] private Transform installedPartTransform;

        public PCPartCategory SlotCategory
        {
            get => slotCategory;
            set => slotCategory = value;
        }

        public PCPartCategory AcceptedCategory
        {
            get => slotCategory;
            set => slotCategory = value;
        }

        public bool IsOccupied
        {
            get => isOccupied;
            set => isOccupied = value;
        }

        public Transform InstalledPartTransform
        {
            get => installedPartTransform != null ? installedPartTransform : null;
            set => installedPartTransform = value;
        }

        public GameObject SlotHighlightVisual
        {
            get => slotHighlightVisual;
            set => slotHighlightVisual = value;
        }

        private void Awake()
        {
            EnsureMotherboardHierarchy();
        }

        private void Start()
        {
            EnsureMotherboardHierarchy();
        }

        /// <summary>
        /// Ensures CPU, Cooler, RAM, and NVMe slots are parented to the installed Motherboard so shifting the motherboard moves them in lockstep.
        /// </summary>
        public void EnsureMotherboardHierarchy()
        {
            if (slotCategory == PCPartCategory.CPU || slotCategory == PCPartCategory.Cooler || slotCategory == PCPartCategory.RAM ||
               (slotCategory == PCPartCategory.Storage && gameObject.name.ToLowerInvariant().Contains("nvme")))
            {
                MountSlot moboSlot = FindMotherboardSlot();
                if (moboSlot != null)
                {
                    Transform moboTarget = moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform : moboSlot.transform;
                    if (transform.parent != moboTarget && transform.parent != moboSlot.transform)
                    {
                        transform.SetParent(moboTarget, true);
                    }
                }
            }
        }


        /// <summary>
        /// Checks if this mount slot can accept the specified part.
        /// </summary>
        public bool CanAccept(GameObject part)
        {
            if (part == null) return false;
            return true;
        }

        /// <summary>
        /// Checks if this mount slot can accept a part of the given category.
        /// </summary>
        public bool CanAccept(GameObject part, PCPartCategory category)
        {
            if (part == null) return false;
            return category == slotCategory;
        }

        /// <summary>
        /// Validates motherboard presence and socket compatibility before installing a component.
        /// </summary>
        public bool ValidateCompatibility(GameObject part, out string failureReason)
        {
            failureReason = "";
            if (part == null)
            {
                failureReason = "No part provided";
                return false;
            }

            // 1. If installing a CPU: verify that a Motherboard is installed, and its socket matches the CPU's socket
            if (slotCategory == PCPartCategory.CPU)
            {
                MountSlot moboSlot = FindMotherboardSlot();
                if (moboSlot == null || !moboSlot.isOccupied || moboSlot.installedPartTransform == null)
                {
                    failureReason = "Motherboard must be installed first!";
                    return false;
                }

                string cpuSocket = Core.CompatibilityEngine.GetSocket(part);
                string moboSocket = Core.CompatibilityEngine.GetSocket(moboSlot.installedPartTransform.gameObject);

                if (!Core.CompatibilityEngine.ValidateCPUMotherboard(cpuSocket, moboSocket))
                {
                    failureReason = $"Socket mismatch (CPU: {cpuSocket}, Motherboard: {moboSocket})";
                    return false;
                }
            }
            // 2. If installing a GPU, RAM, Cooler, or NVMe Storage: verify a Motherboard is installed first
            else if (slotCategory == PCPartCategory.GPU || slotCategory == PCPartCategory.RAM || 
                     slotCategory == PCPartCategory.Cooler || 
                     (slotCategory == PCPartCategory.Storage && gameObject.name.ToLowerInvariant().Contains("nvme")))
            {
                MountSlot moboSlot = FindMotherboardSlot();
                if (moboSlot == null || !moboSlot.isOccupied || moboSlot.installedPartTransform == null)
                {
                    failureReason = $"Motherboard must be installed before installing {slotCategory}!";
                    return false;
                }

                // If installing a Cooler: verify that a Processor is seated and retention lever is locked
                if (slotCategory == PCPartCategory.Cooler)
                {
                    MountSlot cpuSlot = FindSlotForCategory(PCPartCategory.CPU);
                    if (cpuSlot == null || !cpuSlot.IsOccupied || cpuSlot.InstalledPartTransform == null)
                    {
                        failureReason = "Processor must be installed before installing Cooler!";
                        return false;
                    }

                    if (SocketMechanism.Instance != null && !SocketMechanism.Instance.IsCPULocked)
                    {
                        failureReason = "Close and lock the CPU retention arm first!";
                        return false;
                    }
                }
            }

            return true;
        }

        private MountSlot FindMotherboardSlot()
        {
            // Scope strictly to the casing that owns this slot so sibling casings never cross-parent slots
            Transform casingNode = FindOwningCasingTransform();
            if (casingNode != null)
            {
                var casingSlots = casingNode.GetComponentsInChildren<MountSlot>(true);
                foreach (var slot in casingSlots)
                {
                    if (slot != null && slot.slotCategory == PCPartCategory.Motherboard)
                    {
                        return slot;
                    }
                }
            }

            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in allSlots)
            {
                if (slot.slotCategory == PCPartCategory.Motherboard)
                {
                    return slot;
                }
            }
            return null;
        }

        private Transform FindOwningCasingTransform()
        {
            Transform cur = transform;
            while (cur != null)
            {
                if (cur.parent != null && string.Equals(cur.parent.name, "Casing", System.StringComparison.OrdinalIgnoreCase))
                {
                    return cur;
                }
                cur = cur.parent;
            }
            return null;
        }

        /// <summary>
        /// Moves and rotates newPart to match this slot transform with calibration offsets,
        /// parents it under this slot, and sets isOccupied = true.
        /// If THIS slot already holds a part, destroys that previous GameObject.
        /// Does NOT affect or reference any other slot.
        /// </summary>
        [Header("Installation Animation")]
        [SerializeField] private float animationDuration = 0.6f;
        private bool isAnimating = false;
        private Coroutine activeAnimationCoroutine;

        public bool IsAnimating => isAnimating;
        public float AnimationDuration
        {
            get => animationDuration;
            set => animationDuration = value;
        }

        public void SetHighlight(bool active)
        {
            if (slotHighlightVisual != null)
            {
                slotHighlightVisual.SetActive(active && !isOccupied && !isAnimating);
            }
        }

        /// <summary>
        /// Updates the ghost/hologram target visibility across all mount slots in the scene:
        /// Shows the ghost marker only on matching empty slots when a compatible preview part is active on the desk.
        /// </summary>
        public static void UpdateAllSlotHighlights(PCPartCategory activeCategory, GameObject previewPart)
        {
            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in slots)
            {
                bool shouldHighlight = previewPart != null &&
                                       !slot.isOccupied &&
                                       !slot.isAnimating &&
                                       slot.slotCategory == activeCategory;
                slot.SetHighlight(shouldHighlight);
            }
        }

        /// <summary>
        /// Moves and rotates newPart to match this slot transform with calibration offsets,
        /// performing a smooth fly-and-snap animation in Play mode, parents it under this slot,
        /// and sets isOccupied = true.
        /// If THIS slot already holds a part, destroys that previous GameObject cleanly.
        /// </summary>
        public void InstallPart(GameObject newPart, Quaternion? customTargetRot = null, Vector3? customTargetPos = null, bool isWorldTransform = false)
        {
            if (newPart == null)
            {
                Debug.LogWarning("[MountSlot] Cannot install: newPart is null.");
                return;
            }

            // Pre-installation compatibility validation
            if (!ValidateCompatibility(newPart, out string failureReason))
            {
                Debug.LogWarning($"[MountSlot] Validation failed for {newPart.name}: {failureReason}");
                UI.FeedbackToastUI.Show("Incompatible: " + failureReason, true);
                return;
            }

            // Disable desk inspection controls if attached to preview
            if (newPart.TryGetComponent<PartDeskInspector>(out var inspector))
            {
                inspector.StopInspection();
                if (Application.isPlaying) Destroy(inspector);
                else DestroyImmediate(inspector);
            }

            // Transfer or clear preview tracking in PartSpawner so no orphaned twin remains on desk or root
            if (PartSpawner.Instance != null)
            {
                PartSpawner.Instance.NotifyPartInstalled(newPart);
            }

            // Hide ghost marker immediately
            SetHighlight(false);
            UpdateAllSlotHighlights(slotCategory, null);

            // If THIS slot already holds a part, rescue any child MountSlots (CPU/Cooler/RAM/NVMe on Motherboard)
            // before destroying the old part so swapping Motherboards never deletes calibrated child slots.
            if (installedPartTransform != null)
            {
                var oldObj = installedPartTransform.gameObject;
                installedPartTransform = null;
                isOccupied = false;

                if (slotCategory == PCPartCategory.Motherboard && oldObj != null)
                {
                    var childSlots = oldObj.GetComponentsInChildren<MountSlot>(true);
                    foreach (var cs in childSlots)
                    {
                        if (cs != null && cs != this)
                        {
                            cs.transform.SetParent(this.transform, true);
                        }
                    }
                }

                if (Application.isPlaying)
                {
                    Destroy(oldObj);
                }
                else
                {
                    DestroyImmediate(oldObj);
                }
            }

            // Calculate calibrated target transforms
            Vector3 targetWorldPos;
            Quaternion targetWorldRot;
            Vector3 targetLocalScale = newPart.transform.localScale;

            newPart.TryGetComponent<PartTransformOffset>(out var offset);
            // When isWorldTransform is true (from PartStagingController), scaleMultiplier was already applied once at staging time.
            if (!isWorldTransform && offset != null && offset.scaleMultiplier != Vector3.zero)
            {
                targetLocalScale = Vector3.Scale(targetLocalScale, offset.scaleMultiplier);
            }

            if (isWorldTransform && customTargetPos.HasValue && customTargetRot.HasValue)
            {
                targetWorldPos = customTargetPos.Value;
                targetWorldRot = customTargetRot.Value;
            }
            else
            {
                Vector3 targetLocalPos = Vector3.zero;
                Quaternion targetLocalRot = Quaternion.identity;

                if (offset != null)
                {
                    targetLocalPos = offset.positionOffset;
                    targetLocalRot = Quaternion.Euler(offset.rotationOffset);
                }

                if (customTargetPos.HasValue)
                {
                    targetLocalPos = customTargetPos.Value;
                }

                if (customTargetRot.HasValue)
                {
                    targetLocalRot = customTargetRot.Value;
                }

                targetWorldPos = transform.TransformPoint(targetLocalPos);
                targetWorldRot = transform.rotation * targetLocalRot;
            }

            if (Application.isPlaying)
            {
                if (activeAnimationCoroutine != null)
                {
                    StopCoroutine(activeAnimationCoroutine);
                }
                activeAnimationCoroutine = StartCoroutine(AnimateSnapToSlot(newPart, targetWorldPos, targetWorldRot, targetLocalScale, animationDuration));
            }
            else
            {
                newPart.transform.SetParent(this.transform, true);
                newPart.transform.position = targetWorldPos;
                newPart.transform.rotation = targetWorldRot;
                newPart.transform.localScale = targetLocalScale;

                installedPartTransform = newPart.transform;
                isOccupied = true;
                FinalizeInstallation(newPart);

                // Explicitly re-assert target world transforms after finalization to guarantee no overwrite
                newPart.transform.position = targetWorldPos;
                newPart.transform.rotation = targetWorldRot;
            }
        }

        private System.Collections.IEnumerator AnimateSnapToSlot(GameObject part, Vector3 targetWorldPos, Quaternion targetWorldRot, Vector3 targetLocalScale, float duration)
        {
            isAnimating = true;
            isOccupied = true;
            installedPartTransform = part != null ? part.transform : null;

            Vector3 startWorldPos = part.transform.position;
            Quaternion startWorldRot = part.transform.rotation;
            Vector3 startScale = part.transform.localScale;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Smooth cubic ease-out: 1 - (1 - t)^3
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                if (part != null)
                {
                    part.transform.position = Vector3.Lerp(startWorldPos, targetWorldPos, ease);
                    part.transform.rotation = Quaternion.Slerp(startWorldRot, targetWorldRot, ease);
                    part.transform.localScale = Vector3.Lerp(startScale, targetLocalScale, ease);
                }
                yield return null;
            }

            if (part != null)
            {
                // Parent the installed part to targetSlot.transform with worldPositionStays = true
                part.transform.SetParent(transform, true);

                // Explicitly assign the exact target world transform
                part.transform.position = targetWorldPos;
                part.transform.rotation = targetWorldRot;
                part.transform.localScale = targetLocalScale;

                installedPartTransform = part.transform;
                isOccupied = true;
                isAnimating = false;
                activeAnimationCoroutine = null;

                FinalizeInstallation(part);

                // Guarantee nothing overwrote target world transform after finalization
                part.transform.position = targetWorldPos;
                part.transform.rotation = targetWorldRot;
            }
            else
            {
                installedPartTransform = null;
                isOccupied = false;
                isAnimating = false;
                activeAnimationCoroutine = null;
            }
        }

        private void FinalizeInstallation(GameObject installedPart)
        {
            if (slotHighlightVisual != null)
            {
                slotHighlightVisual.SetActive(false);
            }

            string partDisplayName = Core.CompatibilityEngine.GetPartDisplayName(installedPart);
            UI.FeedbackToastUI.Show("Part Installed: " + partDisplayName, false);
            Core.BuildSummaryManager.Instance?.RefreshBuild();
            Audio.BuildAudioFeedback.Instance?.PlaySnapSound();

            // Auto-wire fan blade spin animation on installation for GPUs, Coolers, and Fans
            if (slotCategory == PCPartCategory.GPU || slotCategory == PCPartCategory.Cooler || slotCategory == PCPartCategory.Fans)
            {
                PartSpawner.NormalizeFanHierarchy(installedPart);
                SpinningFan.SetupFansInHierarchy(installedPart);
                if (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn)
                {
                    var newFans = installedPart.GetComponentsInChildren<SpinningFan>(true);
                    foreach (var f in newFans)
                    {
                        f.PowerOn();
                    }
                }
            }

            // Thermal paste: When Cooler is installed, squish / hide the paste blob under cooler coldplate
            if (slotCategory == PCPartCategory.Cooler)
            {
                if (ThermalPasteManager.Instance != null && ThermalPasteManager.Instance.ActivePasteBlob != null)
                {
                    ThermalPasteManager.Instance.ActivePasteBlob.SetActive(false);
                }
            }

            // Ensure installed component has a valid collider for 3D selection and re-adjustment
            EnsureInstalledCollider(installedPart);

            // Lifecycle hooks for mechanical assembly mechanisms
            if (slotCategory == PCPartCategory.CPU)
            {
                SocketMechanism.Instance?.OnCPUInstalled();
            }

            // Auto-wire CPU, Cooler, RAM, and NVMe slots parenting and per-motherboard socket/DIMM/M.2 calibration
            if (slotCategory == PCPartCategory.Motherboard)
            {
                EnsureCPUSlot();
                EnsureCoolerSlot();
                SyncMotherboardSubSlots(installedPart);

                // Refresh CPU list in PartSelectionUI if Processor category is open
                if (PartSelectionUI.Instance != null && PartSelectionUI.Instance.CurrentCategory == PCPartCategory.CPU)
                {
                    PartSelectionUI.Instance.RefreshCurrentCategory();
                }

                // Redraw connected cables if any are active
                CableManager.Instance?.RefreshConnectedCables();
            }
            else if (slotCategory == PCPartCategory.CPU || slotCategory == PCPartCategory.Cooler || slotCategory == PCPartCategory.RAM ||
                    (slotCategory == PCPartCategory.Storage && gameObject.name.ToLowerInvariant().Contains("nvme")))
            {
                EnsureMotherboardHierarchy();
            }

            // Auto-wire manual adjustment for installed part
            PartManualAdjuster.Instance?.SetTarget(installedPart.transform, slotCategory);

            Debug.Log($"[MountSlot] Installed {installedPart.name} into {gameObject.name} ({slotCategory}).");
        }


        /// <summary>
        /// Aligns CPU, Cooler, RAM, and NVMe MountSlots to the exact calibrated socket/DIMM/M.2 positions
        /// of the newly installed Motherboard and parents them under it so they move in lockstep.
        /// </summary>
        public void SyncMotherboardSubSlots(GameObject installedMotherboard)
        {
            if (installedMotherboard == null) return;

            var profile = HardwareAlignmentProfiles.GetMotherboardProfile(installedMotherboard.name);
            // Only synchronize slots belonging to this casing (never reach into inactive casings)
            Transform casingTransform = transform.parent;
            var allSlots = casingTransform != null
                ? casingTransform.GetComponentsInChildren<MountSlot>(true)
                : FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);

            foreach (var s in allSlots)
            {
                if (s == null || s == this) continue;

                if (s.slotCategory == PCPartCategory.CPU)
                {
                    s.transform.SetParent(this.transform, true);
                    s.transform.position = transform.position + transform.rotation * profile.cpuLocalToMoboSlot;
                    s.transform.rotation = transform.rotation;
                    s.transform.localScale = Vector3.one;
                    s.transform.SetParent(installedMotherboard.transform, true);
                }
                else if (s.slotCategory == PCPartCategory.Cooler)
                {
                    s.transform.SetParent(this.transform, true);
                    s.transform.position = transform.position + transform.rotation * (profile.cpuLocalToMoboSlot + HardwareAlignmentProfiles.CoolerOffsetFromCpuSlot);
                    s.transform.rotation = transform.rotation * Quaternion.Euler(0f, 0f, 270f);
                    s.transform.localScale = Vector3.one;
                    s.transform.SetParent(installedMotherboard.transform, true);
                }
                else if (s.slotCategory == PCPartCategory.RAM)
                {
                    s.transform.SetParent(this.transform, true);
                    s.transform.position = transform.position + transform.rotation * profile.ramLocalToMoboSlot;
                    s.transform.rotation = transform.rotation;
                    s.transform.localScale = Vector3.one;
                    s.transform.SetParent(installedMotherboard.transform, true);
                }
                else if (s.slotCategory == PCPartCategory.Storage && s.gameObject.name.ToLowerInvariant().Contains("nvme"))
                {
                    s.transform.SetParent(this.transform, true);
                    s.transform.position = transform.position + transform.rotation * profile.nvmeLocalToMoboSlot;
                    s.transform.rotation = transform.rotation;
                    s.transform.localScale = Vector3.one;
                    s.transform.SetParent(installedMotherboard.transform, true);
                }
            }
        }

        /// <summary>
        /// Finds the active MountSlot for a specified part category.
        /// Automatically ensures CPU and Cooler slots exist if queried.
        /// </summary>
        public static MountSlot FindSlotForCategory(PCPartCategory cat)
        {
            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in allSlots)
            {
                if (slot.slotCategory == cat) return slot;
            }

            if (cat == PCPartCategory.CPU)
            {
                return EnsureCPUSlot();
            }
            if (cat == PCPartCategory.Cooler)
            {
                return EnsureCoolerSlot();
            }

            return null;
        }

        /// <summary>
        /// Finds the most appropriate MountSlot for a specified part and category,
        /// distinguishing NVMe vs SATA storage mounts and unoccupied fan mount points.
        /// </summary>
        public static MountSlot FindBestSlotForPart(GameObject part, PCPartCategory cat)
        {
            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            string partName = (part != null ? part.name : "").ToLowerInvariant();

            if (cat == PCPartCategory.Storage)
            {
                bool isNVMe = partName.Contains("nvme") || partName.Contains("m.2") || partName.Contains("m2");
                MountSlot nvmeSlot = null;
                MountSlot sataSlot = null;

                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.Storage)
                    {
                        if (s.gameObject.name.ToLowerInvariant().Contains("nvme"))
                        {
                            nvmeSlot = s;
                        }
                        else
                        {
                            sataSlot = s;
                        }
                    }
                }

                if (isNVMe)
                {
                    if (nvmeSlot != null && !nvmeSlot.IsOccupied) return nvmeSlot;
                    if (nvmeSlot != null) return nvmeSlot;
                    if (sataSlot != null && !sataSlot.IsOccupied) return sataSlot;
                    return EnsureNVMeSlot();
                }
                else
                {
                    if (sataSlot != null && !sataSlot.IsOccupied) return sataSlot;
                    if (sataSlot != null) return sataSlot;
                    if (nvmeSlot != null && !nvmeSlot.IsOccupied) return nvmeSlot;
                    return EnsureSataSSDSlot();
                }
            }
            else if (cat == PCPartCategory.Fans)
            {
                // First try to find an unoccupied fan slot
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.Fans && !s.IsOccupied) return s;
                }
                // Fallback to any fan slot
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.Fans) return s;
                }
            }
            else if (cat == PCPartCategory.CPU)
            {
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.CPU) return s;
                }
                return EnsureCPUSlot();
            }
            else if (cat == PCPartCategory.Cooler)
            {
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.Cooler) return s;
                }
                return EnsureCoolerSlot();
            }
            else
            {
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == cat) return s;
                }
            }

            return FindSlotForCategory(cat);
        }

        /// <summary>
        /// Ensures a CPUMountPoint exists in the scene, properly positioned at the motherboard CPU socket.
        /// </summary>
        public static MountSlot EnsureCPUSlot()
        {
            var existing = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.CPU)
                {
                    return s;
                }
            }

            // Find Motherboard Slot or active casing
            MountSlot moboSlot = null;
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.Motherboard)
                {
                    moboSlot = s;
                    break;
                }
            }

            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            var casingProfile = HardwareAlignmentProfiles.GetCasingProfile(activeCasing != null ? activeCasing.name : "Casing 5");
            var moboProfile = HardwareAlignmentProfiles.GetMotherboardProfile(
                moboSlot != null && moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform.name : "");

            Transform parentTarget = null;
            Vector3 worldPos = casingProfile.moboSlotWorldPos + moboProfile.cpuLocalToMoboSlot;

            if (moboSlot != null)
            {
                parentTarget = moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform : moboSlot.transform;
                worldPos = moboSlot.transform.position + moboSlot.transform.rotation * moboProfile.cpuLocalToMoboSlot;
            }
            else if (activeCasing != null)
            {
                parentTarget = activeCasing.transform;
            }

            var cpuSlotGo = new GameObject("CPUMountPoint");
            cpuSlotGo.transform.position = worldPos;
            cpuSlotGo.transform.rotation = Quaternion.identity;
            cpuSlotGo.transform.localScale = Vector3.one;
            if (parentTarget != null)
            {
                cpuSlotGo.transform.SetParent(parentTarget, true);
            }

            var newSlot = cpuSlotGo.AddComponent<MountSlot>();
            newSlot.slotCategory = PCPartCategory.CPU;
            newSlot.rotationOffset = Vector3.zero;

            Debug.Log($"[MountSlot] Automatically ensured CPUMountPoint at {cpuSlotGo.transform.position} under {(parentTarget != null ? parentTarget.name : "root")}");
            return newSlot;
        }

        /// <summary>
        /// Ensures a CoolerMountPoint exists in the scene, properly positioned over the motherboard CPU socket.
        /// </summary>
        public static MountSlot EnsureCoolerSlot()
        {
            var existing = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.Cooler)
                {
                    return s;
                }
            }

            MountSlot moboSlot = null;
            MountSlot cpuSlot = null;
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.Motherboard) moboSlot = s;
                else if (s.slotCategory == PCPartCategory.CPU) cpuSlot = s;
            }

            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            var casingProfile = HardwareAlignmentProfiles.GetCasingProfile(activeCasing != null ? activeCasing.name : "Casing 5");
            var moboProfile = HardwareAlignmentProfiles.GetMotherboardProfile(
                moboSlot != null && moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform.name : "");

            Transform parentTarget = null;
            Vector3 worldPos = casingProfile.moboSlotWorldPos + moboProfile.cpuLocalToMoboSlot + HardwareAlignmentProfiles.CoolerOffsetFromCpuSlot;
            Quaternion worldRot = Quaternion.Euler(0f, 0f, 270f);

            if (cpuSlot != null)
            {
                parentTarget = cpuSlot.transform.parent;
                worldPos = cpuSlot.transform.position + HardwareAlignmentProfiles.CoolerOffsetFromCpuSlot;
            }
            else if (moboSlot != null)
            {
                parentTarget = moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform : moboSlot.transform;
                worldPos = moboSlot.transform.position + moboSlot.transform.rotation * (moboProfile.cpuLocalToMoboSlot + HardwareAlignmentProfiles.CoolerOffsetFromCpuSlot);
            }
            else if (activeCasing != null)
            {
                parentTarget = activeCasing.transform;
            }

            var coolerSlotGo = new GameObject("CoolerMountPoint");
            coolerSlotGo.transform.position = worldPos;
            coolerSlotGo.transform.rotation = worldRot;
            coolerSlotGo.transform.localScale = Vector3.one;
            if (parentTarget != null)
            {
                coolerSlotGo.transform.SetParent(parentTarget, true);
            }

            var newSlot = coolerSlotGo.AddComponent<MountSlot>();
            newSlot.slotCategory = PCPartCategory.Cooler;
            newSlot.rotationOffset = Vector3.zero;

            Debug.Log($"[MountSlot] Automatically ensured CoolerMountPoint at {coolerSlotGo.transform.position} under {(parentTarget != null ? parentTarget.name : "root")}");
            return newSlot;
        }

        /// <summary>
        /// Ensures an NVMeMountPoint exists in the scene, properly positioned flush inside the primary motherboard M.2 slot.
        /// </summary>
        public static MountSlot EnsureNVMeSlot()
        {
            var existing = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.Storage && s.gameObject.name.ToLowerInvariant().Contains("nvme"))
                {
                    return s;
                }
            }

            MountSlot moboSlot = null;
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.Motherboard)
                {
                    moboSlot = s;
                    break;
                }
            }

            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            var casingProfile = HardwareAlignmentProfiles.GetCasingProfile(activeCasing != null ? activeCasing.name : "Casing 5");
            var moboProfile = HardwareAlignmentProfiles.GetMotherboardProfile(
                moboSlot != null && moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform.name : "");

            Transform parentTarget = null;
            Vector3 worldPos = casingProfile.moboSlotWorldPos + moboProfile.nvmeLocalToMoboSlot;
            Quaternion worldRot = Quaternion.identity;

            if (moboSlot != null)
            {
                parentTarget = moboSlot.installedPartTransform != null ? moboSlot.installedPartTransform : moboSlot.transform;
                worldPos = moboSlot.transform.position + moboSlot.transform.rotation * moboProfile.nvmeLocalToMoboSlot;
            }
            else if (activeCasing != null)
            {
                parentTarget = activeCasing.transform;
            }

            var nvmeSlotGo = new GameObject("NVMeMountSlot");
            nvmeSlotGo.transform.position = worldPos;
            nvmeSlotGo.transform.rotation = worldRot;
            nvmeSlotGo.transform.localScale = Vector3.one;
            if (parentTarget != null)
            {
                nvmeSlotGo.transform.SetParent(parentTarget, true);
            }

            var newSlot = nvmeSlotGo.AddComponent<MountSlot>();
            newSlot.slotCategory = PCPartCategory.Storage;
            newSlot.rotationOffset = Vector3.zero;

            Debug.Log($"[MountSlot] Automatically ensured NVMeMountPoint at {nvmeSlotGo.transform.position} under {(parentTarget != null ? parentTarget.name : "root")}");
            return newSlot;
        }

        /// <summary>
        /// Ensures a SataSSDMountPoint exists in the scene, properly positioned inside the active casing's 2.5" drive caddy.
        /// </summary>
        public static MountSlot EnsureSataSSDSlot()
        {
            var existing = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var s in existing)
            {
                if (s.slotCategory == PCPartCategory.Storage && !s.gameObject.name.ToLowerInvariant().Contains("nvme"))
                {
                    return s;
                }
            }

            var activeCasing = CasingManager.GetActiveCasingOrFallback();
            var casingProfile = HardwareAlignmentProfiles.GetCasingProfile(activeCasing != null ? activeCasing.name : "Casing 5");

            var sataSlotGo = new GameObject("SataSSDMountSlot");
            sataSlotGo.transform.position = casingProfile.sataSlotWorldPos;
            sataSlotGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            sataSlotGo.transform.localScale = Vector3.one;
            if (activeCasing != null)
            {
                sataSlotGo.transform.SetParent(activeCasing.transform, true);
            }

            var newSlot = sataSlotGo.AddComponent<MountSlot>();
            newSlot.slotCategory = PCPartCategory.Storage;
            newSlot.rotationOffset = Vector3.zero;

            Debug.Log($"[MountSlot] Automatically ensured SataSSDMountPoint at {sataSlotGo.transform.position} under {(activeCasing != null ? activeCasing.name : "root")}");
            return newSlot;
        }

        /// <summary>
        /// Ensures an installed component has at least one active BoxCollider or MeshCollider for 3D raycast selection.
        /// </summary>
        public static void EnsureInstalledCollider(GameObject part)
        {
            if (part == null) return;
            var existingCols = part.GetComponentsInChildren<Collider>(true);
            if (existingCols.Length > 0)
            {
                foreach (var c in existingCols) c.enabled = true;
                return;
            }

            var renderers = part.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds combined = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                combined.Encapsulate(renderers[i].bounds);
            }

            var box = part.AddComponent<BoxCollider>();
            box.center = part.transform.InverseTransformPoint(combined.center);
            Vector3 localExtents = part.transform.InverseTransformVector(combined.size);
            box.size = new Vector3(Mathf.Abs(localExtents.x), Mathf.Abs(localExtents.y), Mathf.Abs(localExtents.z));
            if (box.size == Vector3.zero) box.size = new Vector3(0.1f, 0.1f, 0.1f);
        }

        /// <summary>
        /// Detaches and marks this slot empty, destroying the uninstalled part cleanly without leaking to root.
        /// </summary>
        public void UninstallPart()
        {
            if (activeAnimationCoroutine != null)
            {
                StopCoroutine(activeAnimationCoroutine);
                activeAnimationCoroutine = null;
            }
            isAnimating = false;

            if (installedPartTransform == null)
            {
                isOccupied = false;
                return;
            }

            var detached = installedPartTransform.gameObject;
            installedPartTransform = null;
            isOccupied = false;

            if (slotCategory == PCPartCategory.Motherboard)
            {
                var childSlots = detached.GetComponentsInChildren<MountSlot>(true);
                foreach (var cs in childSlots)
                {
                    if (cs != this)
                    {
                        cs.UninstallPart();
                        cs.transform.SetParent(this.transform, true);
                    }
                }
            }

            PartManualAdjuster.Instance?.ClearTarget();

            if (Application.isPlaying)
            {
                Destroy(detached);
            }
            else
            {
                DestroyImmediate(detached);
            }

            Core.BuildSummaryManager.Instance?.RefreshBuild();
            if (slotCategory == PCPartCategory.CPU)
            {
                ThermalPasteManager.Instance?.ResetPaste();
                SocketMechanism.Instance?.OnCPUUninstalled();
            }
            else if (slotCategory == PCPartCategory.Cooler)
            {
                if (ThermalPasteManager.Instance != null && ThermalPasteManager.Instance.ActivePasteBlob != null && ThermalPasteManager.Instance.IsPasteApplied)
                {
                    ThermalPasteManager.Instance.ActivePasteBlob.SetActive(true);
                }
            }

            if (slotCategory == PCPartCategory.Motherboard && PartSelectionUI.Instance != null && PartSelectionUI.Instance.CurrentCategory == PCPartCategory.CPU)
            {
                PartSelectionUI.Instance.RefreshCurrentCategory();
            }
            Debug.Log($"[MountSlot] Uninstalled and cleaned up part from {gameObject.name}.");
        }
    }
}

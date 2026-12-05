using System;
using UnityEngine;

namespace Building
{
    public class CasingManager : MonoBehaviour
    {
        private static CasingManager _instance;
        public static CasingManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<CasingManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("CasingManager");
                        _instance = go.AddComponent<CasingManager>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Hierarchy References")]
        [SerializeField] private Transform casingRoot;
        [SerializeField] private GameObject activeCasing;

        [Header("Workbench Surface Alignment")]
        [SerializeField] private float deskSurfaceY = 0.425f;

        public Transform CasingRoot => casingRoot;
        public GameObject ActiveCasing => activeCasing;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            InitializeCasingReferences();
        }

        private void Start()
        {
            InitializeCasingReferences();
            if (activeCasing != null)
            {
                AlignCasingToWorkbench(activeCasing);
                ApplyCasingLayoutToSlots(activeCasing);
                CasePanelController.Instance?.BindToCasing(activeCasing);
                FastenerSystem.Instance?.BindToCasing(activeCasing);
                SocketMechanism.Instance?.RebindToActiveCPUSlot();
            }
        }

        /// <summary>
        /// Returns the currently active casing GameObject in the scene (works whether Casing 5 or any other casing is active).
        /// </summary>
        public static GameObject GetActiveCasingOrFallback()
        {
            if (_instance != null)
            {
                _instance.InitializeCasingReferences();
                if (_instance.activeCasing != null) return _instance.activeCasing;
            }

            var root = GameObject.Find("Casing");
            if (root != null)
            {
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    var child = root.transform.GetChild(i).gameObject;
                    if (child.activeSelf && child.name.StartsWith("Casing", StringComparison.OrdinalIgnoreCase))
                    {
                        return child;
                    }
                }
                var c5 = root.transform.Find("Casing 5");
                if (c5 != null) return c5.gameObject;
                if (root.transform.childCount > 0) return root.transform.GetChild(0).gameObject;
            }

            return GameObject.Find("Casing 5") ?? root;
        }

        public void InitializeCasingReferences()
        {
            if (casingRoot == null)
            {
                var found = GameObject.Find("Casing");
                if (found != null) casingRoot = found.transform;
            }

            if (casingRoot != null && (activeCasing == null || !activeCasing.activeSelf))
            {
                activeCasing = null;
                // Find whichever casing child is currently active in the scene hierarchy
                for (int i = 0; i < casingRoot.childCount; i++)
                {
                    var child = casingRoot.GetChild(i).gameObject;
                    if (child.activeSelf && child.name.StartsWith("Casing", StringComparison.OrdinalIgnoreCase))
                    {
                        activeCasing = child;
                        break;
                    }
                }

                // If none active, fallback to Casing 5 or first casing child
                if (activeCasing == null && casingRoot.childCount > 0)
                {
                    var c5 = casingRoot.Find("Casing 5");
                    activeCasing = c5 != null ? c5.gameObject : casingRoot.GetChild(0).gameObject;
                    activeCasing.SetActive(true);
                }
            }
        }

        /// <summary>
        /// Swaps the currently active casing variant for the requested casing name (e.g. "Casing 1", "Casing 2", etc.).
        /// Reparents all MountSlots under the newly active casing and aligns the casing to the workbench anchor.
        /// </summary>
        public bool SwapCasing(string casingName)
        {
            if (PartStagingController.BlockIfSystemPoweredOn("swap PC casings")) return false;

            InitializeCasingReferences();

            if (casingRoot == null)
            {
                Debug.LogError("[CasingManager] Cannot swap casing: 'Casing' root GameObject not found in scene!");
                return false;
            }

            string cleanTarget = CleanCasingName(casingName);
            Transform targetCasingTransform = null;

            for (int i = 0; i < casingRoot.childCount; i++)
            {
                var child = casingRoot.GetChild(i);
                if (string.Equals(CleanCasingName(child.name), cleanTarget, StringComparison.OrdinalIgnoreCase))
                {
                    targetCasingTransform = child;
                    break;
                }
            }

            if (targetCasingTransform == null)
            {
                Debug.LogWarning($"[CasingManager] Could not find casing matching '{casingName}' under Casing root.");
                return false;
            }

            GameObject newCasing = targetCasingTransform.gameObject;

            // Ensure current casing's glass panel is cleanly closed before measuring bounds or deactivating
            CasePanelController.Instance?.ClosePanelImmediate();

            // If already active, make sure it is aligned and active
            if (activeCasing == newCasing)
            {
                AlignCasingToWorkbench(newCasing);
                newCasing.SetActive(true);
                Debug.Log($"[CasingManager] '{newCasing.name}' is already active.");
                return true;
            }

            // 1. Deactivate oldCasing BEFORE activating newCasing so Awake/EnsureMotherboardHierarchy
            //    on newCasing's slots can never cross-reference oldCasing's MotherboardMountPoint.
            GameObject oldCasing = activeCasing;
            if (oldCasing != null && oldCasing != newCasing)
            {
                oldCasing.SetActive(false);
            }

            // 2. Activate and align newCasing to workbench desk anchor
            newCasing.SetActive(true);
            AlignCasingToWorkbench(newCasing);

            // 3. Transfer installed hardware into newCasing's own baked MountSlots (or reparent legacy slots if none baked)
            var targetSlots = newCasing.GetComponentsInChildren<MountSlot>(true);
            if (targetSlots.Length > 0)
            {
                ApplyCasingLayoutToSlots(newCasing);
                if (oldCasing != null && oldCasing != newCasing)
                {
                    TransferInstalledParts(oldCasing, newCasing);
                }
            }
            else if (oldCasing != null)
            {
                var mountSlots = oldCasing.GetComponentsInChildren<MountSlot>(true);
                foreach (var slot in mountSlots)
                {
                    if (slot.transform.parent == oldCasing.transform)
                    {
                        slot.transform.SetParent(newCasing.transform, true);
                    }
                }
                ApplyCasingLayoutToSlots(newCasing);
            }

            // 3. Activate the new casing, rebind controllers, and refresh cables/UI
            activeCasing = newCasing;
            CasePanelController.Instance?.BindToCasing(newCasing);
            FastenerSystem.Instance?.BindToCasing(newCasing);
            SocketMechanism.Instance?.RebindToActiveCPUSlot();
            CableManager.Instance?.RefreshConnectedCables();
            PCSystemLighting.Instance?.RefreshEmissiveTargets();

            Core.BuildSummaryManager.Instance?.RefreshBuild();
            if (PartSelectionUI.Instance != null && PartSelectionUI.Instance.CurrentCategory == PCPartCategory.Casing)
            {
                PartSelectionUI.Instance.RefreshCurrentCategory();
            }
            Debug.Log($"[PCBuilder] Swapped active casing to {newCasing.name} and recalibrated all mount slots.");
            return true;
        }

        private string GetSlotRoleKey(MountSlot slot)
        {
            if (slot == null) return "";
            string n = slot.gameObject.name.ToLowerInvariant();
            if (slot.slotCategory == PCPartCategory.Storage)
            {
                return n.Contains("nvme") ? "Storage_NVMe" : "Storage_SATA";
            }
            if (slot.slotCategory == PCPartCategory.Fans)
            {
                if (n.Contains("rear")) return "Fans_Rear";
                if (n.Contains("slot1") || n.Contains("1")) return "Fans_Front1";
                return "Fans_Front2";
            }
            return slot.slotCategory.ToString();
        }

        /// <summary>
        /// Transfers all installed hardware from oldCasing's MountSlots to the matching pre-calibrated MountSlots
        /// on newCasing, keeping each casing's own slot hierarchy clean and duplicate-free.
        /// </summary>
        private void TransferInstalledParts(GameObject oldCasing, GameObject newCasing)
        {
            var oldSlots = oldCasing.GetComponentsInChildren<MountSlot>(true);
            var newSlots = newCasing.GetComponentsInChildren<MountSlot>(true);

            var newSlotMap = new System.Collections.Generic.Dictionary<string, MountSlot>(StringComparer.OrdinalIgnoreCase);
            foreach (var ns in newSlots)
            {
                if (ns == null) continue;
                string key = GetSlotRoleKey(ns);
                if (!newSlotMap.ContainsKey(key)) newSlotMap[key] = ns;
            }

            // First transfer Motherboard so its sub-slots on newCasing can sync to the exact board profile
            MountSlot oldMoboSlot = null;
            MountSlot newMoboSlot = null;
            foreach (var os in oldSlots)
            {
                if (os != null && os.slotCategory == PCPartCategory.Motherboard)
                {
                    oldMoboSlot = os;
                    break;
                }
            }
            newSlotMap.TryGetValue(PCPartCategory.Motherboard.ToString(), out newMoboSlot);

            if (oldMoboSlot != null && newMoboSlot != null)
            {
                if (oldMoboSlot.InstalledPartTransform != null)
                {
                    Transform moboTr = oldMoboSlot.InstalledPartTransform;

                    // Rescue oldCasing's child sub-slots back under oldMoboSlot before moving the motherboard out
                    var oldSubSlots = moboTr.GetComponentsInChildren<MountSlot>(true);
                    foreach (var sub in oldSubSlots)
                    {
                        if (sub != null && sub != oldMoboSlot)
                        {
                            sub.transform.SetParent(oldMoboSlot.transform, true);
                        }
                    }

                    ClearSlotOccupant(newMoboSlot, moboTr);
                    MoveInstalledPartToSlot(moboTr, oldMoboSlot, newMoboSlot);
                    newMoboSlot.SyncMotherboardSubSlots(moboTr.gameObject);
                }
                else
                {
                    ClearSlotOccupant(newMoboSlot, null);
                }
            }

            // Next transfer all remaining installed parts (CPU, Cooler, RAM, NVMe, SATA, GPU, PSU, Fans)
            foreach (var os in oldSlots)
            {
                if (os == null || os == oldMoboSlot) continue;

                string key = GetSlotRoleKey(os);
                if (!newSlotMap.TryGetValue(key, out var ns) || ns == null) continue;

                if (os.InstalledPartTransform != null)
                {
                    ClearSlotOccupant(ns, os.InstalledPartTransform);
                    MoveInstalledPartToSlot(os.InstalledPartTransform, os, ns);
                }
                else
                {
                    ClearSlotOccupant(ns, null);
                }
            }
        }

        private void ClearSlotOccupant(MountSlot slot, Transform incomingPart)
        {
            if (slot == null || slot.InstalledPartTransform == null || slot.InstalledPartTransform == incomingPart) return;

            GameObject staleObj = slot.InstalledPartTransform.gameObject;
            if (slot.slotCategory == PCPartCategory.Motherboard)
            {
                foreach (var sub in staleObj.GetComponentsInChildren<MountSlot>(true))
                {
                    if (sub != null && sub != slot) sub.transform.SetParent(slot.transform, true);
                }
            }
            slot.InstalledPartTransform = null;
            slot.IsOccupied = false;
            staleObj.SetActive(false);
            if (Application.isPlaying) Destroy(staleObj);
            else DestroyImmediate(staleObj);
        }

        private void MoveInstalledPartToSlot(Transform part, MountSlot oldSlot, MountSlot newSlot)
        {
            if (part == null || oldSlot == null || newSlot == null) return;

            // Preserve calibrated local offset/rotation/scale relative to its MountSlot
            Vector3 localPos = oldSlot.transform.InverseTransformPoint(part.position);
            Quaternion localRot = Quaternion.Inverse(oldSlot.transform.rotation) * part.rotation;
            Vector3 localScale = part.localScale;

            part.SetParent(newSlot.transform, false);
            part.localPosition = localPos;
            part.localRotation = localRot;
            part.localScale = localScale;

            newSlot.InstalledPartTransform = part;
            newSlot.IsOccupied = true;
            if (newSlot.SlotHighlightVisual != null) newSlot.SlotHighlightVisual.SetActive(false);

            oldSlot.InstalledPartTransform = null;
            oldSlot.IsOccupied = false;
        }

        /// <summary>
        /// Repositions all chassis MountSlots (and their installed parts in lockstep) to match the active casing's exact interior geometry.
        /// </summary>
        public void ApplyCasingLayoutToSlots(GameObject casingGo)
        {
            if (casingGo == null) return;

            var profile = HardwareAlignmentProfiles.GetCasingProfile(casingGo.name);
            var allSlots = casingGo.GetComponentsInChildren<MountSlot>(true);

            MountSlot moboSlot = null;
            foreach (var slot in allSlots)
            {
                if (slot.slotCategory == PCPartCategory.Motherboard)
                {
                    moboSlot = slot;
                    break;
                }
            }

            // 1. Move MotherboardMountPoint first (child CPU, Cooler, RAM, NVMe slots follow automatically if parented to mobo!)
            Vector3 moboDelta = Vector3.zero;
            if (moboSlot != null)
            {
                moboDelta = profile.moboSlotWorldPos - moboSlot.transform.position;
                moboSlot.transform.position = profile.moboSlotWorldPos;
                moboSlot.transform.rotation = Quaternion.identity;
                moboSlot.transform.localScale = Vector3.one;

                // Ensure any unparented board sub-slots also move cleanly to match the active motherboard profile
                if (moboSlot.InstalledPartTransform != null)
                {
                    moboSlot.SyncMotherboardSubSlots(moboSlot.InstalledPartTransform.gameObject);
                }
                else
                {
                    var defaultMobo = HardwareAlignmentProfiles.GetMotherboardProfile("");
                    foreach (var s in allSlots)
                    {
                        if (s.slotCategory == PCPartCategory.CPU)
                        {
                            s.transform.position = profile.moboSlotWorldPos + defaultMobo.cpuLocalToMoboSlot;
                            s.transform.rotation = Quaternion.identity;
                            s.transform.localScale = Vector3.one;
                        }
                        else if (s.slotCategory == PCPartCategory.Cooler)
                        {
                            s.transform.position = profile.moboSlotWorldPos + defaultMobo.cpuLocalToMoboSlot + HardwareAlignmentProfiles.CoolerOffsetFromCpuSlot;
                            s.transform.rotation = Quaternion.Euler(0f, 0f, 270f);
                            s.transform.localScale = Vector3.one;
                        }
                        else if (s.slotCategory == PCPartCategory.RAM)
                        {
                            s.transform.position = profile.moboSlotWorldPos + defaultMobo.ramLocalToMoboSlot;
                            s.transform.rotation = Quaternion.identity;
                            s.transform.localScale = Vector3.one;
                        }
                        else if (s.slotCategory == PCPartCategory.Storage && s.gameObject.name.ToLowerInvariant().Contains("nvme"))
                        {
                            s.transform.position = profile.moboSlotWorldPos + defaultMobo.nvmeLocalToMoboSlot;
                            s.transform.rotation = Quaternion.identity;
                            s.transform.localScale = Vector3.one;
                        }
                    }
                }
            }

            // 2. Align GPU, PSU, SATA Storage, and Case Fan slots to the new casing's exact interior anchors
            foreach (var slot in allSlots)
            {
                if (slot == null) continue;
                string lowerName = slot.gameObject.name.ToLowerInvariant();

                if (slot.slotCategory == PCPartCategory.GPU)
                {
                    slot.transform.position = profile.moboSlotWorldPos + HardwareAlignmentProfiles.GpuOffsetFromMoboSlot;
                    slot.transform.rotation = Quaternion.identity;
                    slot.transform.localScale = Vector3.one;
                }
                else if (slot.slotCategory == PCPartCategory.PSU)
                {
                    slot.transform.position = profile.psuSlotWorldPos;
                    slot.transform.rotation = Quaternion.identity;
                    slot.transform.localScale = Vector3.one;
                }
                else if (slot.slotCategory == PCPartCategory.Storage && !lowerName.Contains("nvme"))
                {
                    slot.transform.position = profile.sataSlotWorldPos;
                    slot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                    slot.transform.localScale = Vector3.one;
                }
                else if (slot.slotCategory == PCPartCategory.Fans)
                {
                    if (lowerName.Contains("rear"))
                    {
                        slot.transform.position = profile.rearFanWorldPos;
                        slot.transform.rotation = Quaternion.identity;
                    }
                    else if (lowerName.Contains("slot1") || lowerName.Contains("1"))
                    {
                        slot.transform.position = profile.frontFan1WorldPos;
                        slot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                    }
                    else
                    {
                        slot.transform.position = profile.frontFan2WorldPos;
                        slot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                    }
                    slot.transform.localScale = Vector3.one;
                }
            }
        }

        /// <summary>
        /// Aligns a casing variant so its glass faces +X, front faces +Z, rear faces -Z,
        /// bounding box center matches the workbench anchor (X=-0.01, Z=0), and bottom sits flush on desk.
        /// </summary>
        public void AlignCasingToWorkbench(GameObject casingGo)
        {
            if (casingGo == null) return;

            var profile = HardwareAlignmentProfiles.GetCasingProfile(casingGo.name);
            casingGo.transform.localEulerAngles = profile.rotate180 ? new Vector3(0f, 180f, 0f) : Vector3.zero;

            // Measure ONLY the casing's own body & glass renderers (exclude any MountSlots/installed hardware)
            var allRenderers = casingGo.GetComponentsInChildren<Renderer>(true);
            Bounds b = default;
            bool hasBounds = false;
            foreach (var r in allRenderers)
            {
                if (r == null) continue;
                if (r.GetComponentInParent<MountSlot>() != null) continue;
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!hasBounds) return;

            const float anchorX = -0.010f;
            Vector3 shift = new Vector3(anchorX - b.center.x, deskSurfaceY - b.min.y, -b.center.z);
            casingGo.transform.position += shift;
        }

        private string CleanCasingName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Replace("(Active)", "").Trim();
        }
    }
}

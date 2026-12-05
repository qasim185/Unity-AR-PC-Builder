using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Building
{
    public class PartSpawner : MonoBehaviour
    {
        private static PartSpawner _instance;
        public static PartSpawner Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<PartSpawner>();
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Spawn Configuration")]
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private Vector3 defaultSpawnPosition = new Vector3(0.45f, 0.48f, 0.0f);

        [Header("Runtime State")]
        [NonSerialized] private GameObject currentPreviewPart;
        [NonSerialized] private PCPartCategory currentCategory = PCPartCategory.CPU;

        public Transform SpawnPoint
        {
            get => spawnPoint;
            set => spawnPoint = value;
        }

        public Vector3 DefaultSpawnPosition
        {
            get => defaultSpawnPosition;
            set => defaultSpawnPosition = value;
        }

        public GameObject CurrentPreviewPart => currentPreviewPart;
        public GameObject CurrentSpawnedPart => currentPreviewPart;
        public PCPartCategory CurrentCategory => currentCategory;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            EnsureSpawnPoint();
        }

        private void Start()
        {
            EnsureSpawnPoint();
            ClearCurrentPart();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                InstallCurrentPartToChassis();
            }
        }

        public void EnsureSpawnPoint()
        {
            if (spawnPoint == null)
            {
                var desk = GameObject.Find("Desk");
                if (desk != null)
                {
                    spawnPoint = desk.transform.Find("PartSpawnPoint");
                    if (spawnPoint == null)
                    {
                        var spGo = new GameObject("PartSpawnPoint");
                        spGo.transform.SetParent(desk.transform, false);
                        spawnPoint = spGo.transform;
                    }
                }
            }

            if (spawnPoint != null)
            {
                spawnPoint.position = defaultSpawnPosition;
                spawnPoint.rotation = Quaternion.identity;
                if (spawnPoint.parent != null)
                {
                    var pScale = spawnPoint.parent.lossyScale;
                    spawnPoint.localScale = new Vector3(
                        pScale.x != 0 ? 1f / pScale.x : 1f,
                        pScale.y != 0 ? 1f / pScale.y : 1f,
                        pScale.z != 0 ? 1f / pScale.z : 1f);
                }
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>
        /// Spawns a prefab or model directly at the spawn point.
        /// </summary>
        public void SpawnPart(GameObject partPrefab)
        {
            SpawnPart(partPrefab, null, PCPartCategory.Motherboard);
        }

        /// <summary>
        /// Spawns a model prefab at the spawn point, isolating the specified child part if part of a multi-part collection.
        /// </summary>
        public void SpawnPart(GameObject partPrefab, string childName)
        {
            SpawnPart(partPrefab, childName, PCPartCategory.Motherboard);
        }

        /// <summary>
        /// Spawns a model prefab at the spawn point with category tracking and optional metadata.
        /// </summary>
        public void SpawnPart(GameObject partPrefab, string childName, PCPartCategory category, string partDisplayName = null, string specs = null)
        {
            currentCategory = ResolveCategory(childName ?? (partPrefab != null ? partPrefab.name : ""), partPrefab != null ? partPrefab.name : "", category);

            // Forward to PartStagingController for Phase 1 Pre-Installation Staging System
            if (PartStagingController.Instance != null)
            {
                PartStagingController.Instance.StagePart(partPrefab, childName, currentCategory, partDisplayName, specs);
                return;
            }

            if (partPrefab == null)
            {
                Debug.LogError("[PartSpawner] Cannot spawn: prefab reference is null!");
                return;
            }

            if (spawnPoint == null)
            {
                var desk = GameObject.Find("Desk");
                if (desk != null)
                {
                    var foundSp = desk.transform.Find("PartSpawnPoint");
                    if (foundSp != null) spawnPoint = foundSp;
                }

                if (spawnPoint == null)
                {
                    Debug.LogWarning("[PartSpawner] Cannot spawn: spawnPoint is not assigned.");
                    return;
                }
            }

            // 1. If an existing preview part is currently spawned, immediately destroy it before instantiating
            if (currentPreviewPart != null)
            {
                if (Application.isPlaying) Destroy(currentPreviewPart);
                else DestroyImmediate(currentPreviewPart);
                currentPreviewPart = null;
            }
            ClearCurrentPart();

            EnsureSpawnPoint();
            Vector3 targetPos = spawnPoint.position;
            Quaternion targetRot = Quaternion.identity;

            // 2. If a specific child is requested from a multi-part collection model
            if (!string.IsNullOrEmpty(childName))
            {
                // Create container strictly under spawnPoint so nothing touches scene root
                var container = new GameObject(childName.Trim());
                container.transform.SetParent(spawnPoint, false);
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

                    // Re-center child inside container
                    var renderers = foundChild.GetComponentsInChildren<Renderer>(false);
                    if (renderers.Length > 0)
                    {
                        Bounds b = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                        Vector3 centerOffset = b.center - targetPos;
                        foundChild.position -= centerOffset;
                    }
                    currentPreviewPart = container;
                }
                else
                {
                    tempInstance.name = childName.Trim();
                    tempInstance.transform.SetParent(spawnPoint, false);
                    tempInstance.transform.position = targetPos;
                    tempInstance.transform.rotation = targetRot;

                    if (Application.isPlaying) Destroy(container);
                    else DestroyImmediate(container);

                    currentPreviewPart = tempInstance;
                }
            }
            else
            {
                // Instantiate directly under spawnPoint
                currentPreviewPart = Instantiate(partPrefab, spawnPoint);
                currentPreviewPart.name = partPrefab.name;
                currentPreviewPart.transform.position = targetPos;
                currentPreviewPart.transform.rotation = targetRot;
            }

            // Ensure instantiated part's scale matches the prefab (do not scale to 0)
            Vector3 prefabScale = partPrefab.transform.localScale;
            currentPreviewPart.transform.localScale = (prefabScale != Vector3.zero) ? prefabScale : Vector3.one;

            // 3. Align bottom of the spawned part with the desk surface
            AdjustHeightToSurface(targetPos.y);

            // Attach PartMetadata component for compatibility inspection
            var meta = currentPreviewPart.GetComponent<Core.PartMetadata>();
            if (meta == null) meta = currentPreviewPart.AddComponent<Core.PartMetadata>();
            meta.partName = !string.IsNullOrEmpty(partDisplayName) ? partDisplayName : currentPreviewPart.name;
            meta.category = currentCategory;
            meta.specs = specs ?? "";
            meta.socket = !string.IsNullOrEmpty(specs) ? Core.CompatibilityEngine.ExtractSocket(specs) : Core.CompatibilityEngine.GetSocket(currentPreviewPart);
            if (string.IsNullOrEmpty(meta.socket) || meta.socket == "Unknown")
            {
                meta.socket = Core.CompatibilityEngine.GetSocket(currentPreviewPart);
            }
            meta.wattage = !string.IsNullOrEmpty(specs) ? Core.CompatibilityEngine.ExtractWattage(specs) : Core.CompatibilityEngine.GetWattage(currentPreviewPart);

            // If this is a fan or cooler, ensure hierarchy is normalized (static frame root, rotating blade child)
            if (currentCategory == PCPartCategory.Fans || currentCategory == PCPartCategory.Cooler)
            {
                NormalizeFanHierarchy(currentPreviewPart);
            }

            // Ensure PartTransformOffset is attached and configured for proper chassis alignment
            EnsurePartTransformOffset(currentPreviewPart, currentCategory);

            // Attach and initialize PartDeskInspector for interactive 3D inspection on desk
            var inspector = currentPreviewPart.GetComponent<PartDeskInspector>();
            if (inspector == null) inspector = currentPreviewPart.AddComponent<PartDeskInspector>();
            inspector.Initialize(currentPreviewPart.transform.localPosition);

            // Highlight compatible target mount slots (e.g., Ghost hologram marker for Motherboard)
            MountSlot.UpdateAllSlotHighlights(currentCategory, currentPreviewPart);

            // Wire manual adjuster for spawned part
            PartManualAdjuster.Instance?.SetTarget(currentPreviewPart.transform, currentCategory);

            Debug.Log($"[PartSpawner] Spawned {currentPreviewPart.name} on desk at {currentPreviewPart.transform.position}");
        }

        /// <summary>
        /// Ensures component has calibrated PartTransformOffset values for snapping inside chassis.
        /// Preserves any existing calibrated PartTransformOffset authored on standalone prefabs.
        /// </summary>
        public static void EnsurePartTransformOffset(GameObject part, PCPartCategory category)
        {
            if (part == null) return;
            var offset = part.GetComponent<PartTransformOffset>();
            if (offset != null)
            {
                // Respect prefab-authored calibration values; only guard against invalid zero scale
                if (offset.scaleMultiplier == Vector3.zero) offset.scaleMultiplier = Vector3.one;
                return;
            }

            offset = part.AddComponent<PartTransformOffset>();
            offset.positionOffset = Vector3.zero;
            offset.rotationOffset = Vector3.zero;
            offset.scaleMultiplier = Vector3.one;

            string lower = part.name.ToLowerInvariant();

            if (category == PCPartCategory.Motherboard)
            {
                offset.rotationOffset = Vector3.zero;
                offset.scaleMultiplier = lower.Contains("b660m") ? Vector3.one * 0.86f : Vector3.one;
            }
            else if (category == PCPartCategory.GPU)
            {
                bool flipX180 = lower.Contains("3080") || lower.Contains("3060") || lower.Contains("580");
                offset.rotationOffset = flipX180 ? new Vector3(180f, 0f, 0f) : new Vector3(0f, 180f, 0f);
                offset.scaleMultiplier = Vector3.one;
            }
            else if (category == PCPartCategory.CPU)
            {
                offset.rotationOffset = new Vector3(0f, 90f, 0f);
                offset.scaleMultiplier = Vector3.one;
            }
            else if (category == PCPartCategory.Cooler)
            {
                // CoolerMountPoint is rotated Z=270 so local +Y faces +X outward from CPU IHS.
                // Offset by half cooler height along slot +Y so coldplate sits flush on CPU IHS.
                float coldplateOffset = 0.022f;
                if (lower.Contains("liquid")) coldplateOffset = 0.0220f;
                else if (lower.Contains("simple")) coldplateOffset = 0.0255f;
                else
                {
                    var rends = part.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length > 0)
                    {
                        Bounds b = rends[0].bounds;
                        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                        coldplateOffset = Mathf.Max(0.014f, b.extents.y + 0.0005f);
                    }
                }
                offset.positionOffset = new Vector3(0f, coldplateOffset, 0f);
                offset.rotationOffset = Vector3.zero;
                offset.scaleMultiplier = Vector3.one;
            }
            else if (category == PCPartCategory.RAM)
            {
                HardwareAlignmentProfiles.ApplyRamCalibration(part.name, offset);
            }
            else if (category == PCPartCategory.Storage)
            {
                bool isNVMe = lower.Contains("nvme") || lower.Contains("m.2") || lower.Contains("m2");
                if (isNVMe)
                {
                    offset.rotationOffset = Vector3.zero;
                    offset.scaleMultiplier = Vector3.one;
                }
                else
                {
                    // Hardisk.glb drives are authored at ~20cm x 14cm; scale to realistic 2.5" / 3.5" form factors
                    bool is25Inch = lower.Contains("ssd") || lower.Contains("2.5") || lower.Contains("seagate");
                    float driveScale = is25Inch ? 0.55f : 0.72f;
                    offset.rotationOffset = Vector3.zero;
                    offset.scaleMultiplier = new Vector3(driveScale, driveScale, driveScale);
                }
            }
            else if (category == PCPartCategory.PSU)
            {
                offset.rotationOffset = Vector3.zero;
                offset.scaleMultiplier = Vector3.one;
            }
            else if (category == PCPartCategory.Fans)
            {
                float fanScale = lower.Contains("fan 1") ? 0.78f : 1.05f;
                offset.rotationOffset = Vector3.zero;
                offset.scaleMultiplier = new Vector3(fanScale, fanScale, fanScale);
            }
        }

        /// <summary>
        /// Ensures fan hierarchy is non-inverted:
        /// 1. Outer static frame/casing is the root (or parent).
        /// 2. Fan fin/blade/rotor is the child object under the frame.
        /// 3. Fin's pivot remains centered and rotates strictly on its local axis.
        /// </summary>
        public static void NormalizeFanHierarchy(GameObject part)
        {
            if (part == null) return;

            // Check if root has mesh and child has mesh
            var rootMf = part.GetComponent<MeshFilter>();
            var rootMr = part.GetComponent<MeshRenderer>();

            // If the root has a blade mesh (e.g. Object_46, Object_102) and has a child with a frame mesh (e.g. Object_44, Object_100)
            if (rootMf != null && rootMf.sharedMesh != null && part.transform.childCount > 0)
            {
                string rootMeshName = rootMf.sharedMesh.name.ToLowerInvariant();
                bool rootIsBlade = rootMeshName.Contains("object_46") || rootMeshName.Contains("object_102") || rootMeshName.Contains("blade");

                for (int i = 0; i < part.transform.childCount; i++)
                {
                    var child = part.transform.GetChild(i);
                    var childMf = child.GetComponent<MeshFilter>();
                    var childMr = child.GetComponent<MeshRenderer>();
                    if (childMf != null && childMf.sharedMesh != null)
                    {
                        string childMeshName = childMf.sharedMesh.name.ToLowerInvariant();
                        bool childIsFrame = childMeshName.Contains("object_44") || childMeshName.Contains("object_100") || childMeshName.Contains("frame");

                        if (rootIsBlade && childIsFrame)
                        {
                            // Invert hierarchy: swap mesh and materials so root becomes frame, child becomes blade
                            var tempMesh = rootMf.sharedMesh;
                            var tempMats = rootMr.sharedMaterials;

                            rootMf.sharedMesh = childMf.sharedMesh;
                            rootMr.sharedMaterials = childMr.sharedMaterials;

                            childMf.sharedMesh = tempMesh;
                            childMr.sharedMaterials = tempMats;

                            child.name = "FanBlades";
                            child.localPosition = Vector3.zero;
                            child.localRotation = Quaternion.identity;
                            break;
                        }
                    }
                }
            }

            // Ensure SpinningFan component targets the blade child
            SpinningFan.SetupFansInHierarchy(part);
        }

        /// <summary>
        /// Adjusts Y position so the lowest vertex/bound sits directly at target surface Y.
        /// </summary>
        private void AdjustHeightToSurface(float surfaceY)
        {
            if (currentPreviewPart == null) return;

            var renderers = currentPreviewPart.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0) return;

            float minY = float.MaxValue;
            foreach (var r in renderers)
            {
                if (r.bounds.min.y < minY)
                {
                    minY = r.bounds.min.y;
                }
            }

            if (minY < float.MaxValue)
            {
                float deltaY = surfaceY - minY;
                currentPreviewPart.transform.position += new Vector3(0f, deltaY, 0f);
            }
        }

        /// <summary>
        /// Destroys or disables the currently spawned part and cleans up all preview children under spawnPoint.
        /// </summary>
        public void ClearCurrentPart()
        {
            MountSlot.UpdateAllSlotHighlights(currentCategory, null);

            if (PartManualAdjuster.Instance?.CurrentTarget == currentPreviewPart?.transform)
            {
                PartManualAdjuster.Instance?.ClearTarget();
            }

            if (currentPreviewPart != null)
            {
                currentPreviewPart.SetActive(false);
                if (Application.isPlaying)
                {
                    Destroy(currentPreviewPart);
                }
                else
                {
                    DestroyImmediate(currentPreviewPart);
                }
                currentPreviewPart = null;
            }

            // Ensure all preview children under spawnPoint are destroyed so parts never stack or float together
            if (spawnPoint != null)
            {
                for (int i = spawnPoint.childCount - 1; i >= 0; i--)
                {
                    var child = spawnPoint.GetChild(i).gameObject;
                    child.SetActive(false);
                    if (Application.isPlaying)
                    {
                        Destroy(child);
                    }
                    else
                    {
                        DestroyImmediate(child);
                    }
                }
            }
        }

        /// <summary>
        /// Resolves the specific PCPartCategory for a given model or child part name,
        /// ensuring Heatsinks route to Cooler, Fans to Fans, and SSD/NVMe/Hardisk to Storage.
        /// </summary>
        public static PCPartCategory ResolveCategory(string partName, string modelPath, PCPartCategory fallbackCategory)
        {
            string lower = ((partName ?? "") + " " + (modelPath ?? "")).ToLowerInvariant();

            if (lower.Contains("heatsink") || lower.Contains("cooler") || lower.Contains("liquid cooling") || lower.Contains("wraith"))
            {
                return PCPartCategory.Cooler;
            }
            if (lower.Contains("fan"))
            {
                return PCPartCategory.Fans;
            }
            if (lower.Contains("storage") || lower.Contains("ssd") || lower.Contains("nvme") || lower.Contains("hardisk") || lower.Contains("hdd") || lower.Contains("m.2") || lower.Contains("m2") || lower.Contains("sata"))
            {
                return PCPartCategory.Storage;
            }
            if (lower.Contains("casing") || lower.Contains("case"))
            {
                return PCPartCategory.Casing;
            }
            if (lower.Contains("motherboard") || lower.Contains("mb"))
            {
                return PCPartCategory.Motherboard;
            }
            if (lower.Contains("processor") || lower.Contains("cpu") || lower.Contains("ryzen") || lower.Contains("intel") || lower.Contains("celeron"))
            {
                return PCPartCategory.CPU;
            }
            if (lower.Contains("ram") || lower.Contains("fury") || lower.Contains("ddr4") || lower.Contains("ddr5") || lower.Contains("ballistix") || lower.Contains("hyperx") || lower.Contains("dimm"))
            {
                return PCPartCategory.RAM;
            }
            if (lower.Contains("graphic") || lower.Contains("gpu") || lower.Contains("rtx") || lower.Contains("gtx") || lower.Contains("radeon") || System.Text.RegularExpressions.Regex.IsMatch(lower, @"\brx\b|\brx\s*\d+"))
            {
                return PCPartCategory.GPU;
            }
            if (lower.Contains("psu") || lower.Contains("power supply") || lower.Contains("watt"))
            {
                return PCPartCategory.PSU;
            }

            if (fallbackCategory == PCPartCategory.CoolingFans)
            {
                return PCPartCategory.Cooler;
            }

            return fallbackCategory;
        }

        /// <summary>
        /// Clears or transfers preview tracking when a part is installed to a mount slot.
        /// Destroys any leftover preview model if an external part instance was installed.
        /// </summary>
        public void NotifyPartInstalled(GameObject installedPart)
        {
            MountSlot.UpdateAllSlotHighlights(currentCategory, null);

            if (currentPreviewPart == installedPart)
            {
                currentPreviewPart = null;
            }
            else if (currentPreviewPart != null)
            {
                if (Application.isPlaying) Destroy(currentPreviewPart);
                else DestroyImmediate(currentPreviewPart);
                currentPreviewPart = null;
            }
        }

        /// <summary>
        /// Attempts to mount the currently previewed part into its dedicated chassis MountSlot,
        /// or swaps the active casing if the part is a casing model.
        /// </summary>
        public bool InstallCurrentPartToChassis()
        {
            if (PartStagingController.Instance != null && PartStagingController.Instance.CurrentlyStagedPart != null)
            {
                return PartStagingController.Instance.InstallStagedPart();
            }

            if (currentPreviewPart == null)
            {
                Debug.LogWarning("[PartSpawner] No part currently on desk to install.");
                return false;
            }

            // Determine the part's category
            PCPartCategory targetCategory = ResolveCategory(
                currentPreviewPart.name,
                "",
                currentCategory);

            // If part is a Casing, perform casing swapping instead of mounting into an internal slot
            if (targetCategory == PCPartCategory.Casing)
            {
                string casingName = currentPreviewPart.name;
                ClearCurrentPart();
                bool swapped = CasingManager.Instance.SwapCasing(casingName);
                if (swapped)
                {
                    UI.FeedbackToastUI.Show("Part Installed: " + casingName, false);
                }
                return swapped;
            }

            // Find the specific MountSlot in the scene matching that category
            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            MountSlot targetSlot = null;

            foreach (var slot in allSlots)
            {
                if (slot.slotCategory == targetCategory)
                {
                    targetSlot = slot;
                    break;
                }
            }

            if (targetSlot == null)
            {
                Debug.LogWarning($"[PCBuilder] No mount slot found for category: {targetCategory}!");
                UI.FeedbackToastUI.Show("Incompatible: No mount slot found for " + targetCategory, true);
                return false;
            }

            // Pre-placement compatibility verification
            if (!targetSlot.ValidateCompatibility(currentPreviewPart, out string failureReason))
            {
                Debug.LogWarning($"[PartSpawner] Compatibility check failed: {failureReason}");
                UI.FeedbackToastUI.Show("Incompatible: " + failureReason, true);
                return false;
            }

            // Physical clearance check before mounting
            if (HardwareClearanceEngine.Instance != null && !HardwareClearanceEngine.Instance.ValidateStagedPartClearance(currentPreviewPart, targetCategory, out string clearanceError))
            {
                Debug.LogWarning($"[PartSpawner] Clearance check failed: {clearanceError}");
                UI.FeedbackToastUI.Show(clearanceError, true);
                return false;
            }

            var partToInstall = currentPreviewPart;
            // Detach from spawner preview tracking so desk cleanup won't destroy the installed component
            currentPreviewPart = null;

            targetSlot.InstallPart(partToInstall);

            Debug.Log($"[PCBuilder] Installed {partToInstall.name} into {targetSlot.slotCategory} slot.");
            return true;
        }
    }
}

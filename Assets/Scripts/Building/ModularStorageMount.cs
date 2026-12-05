using System;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    public enum StorageMountType
    {
        NVMe,
        SATA
    }

    public class InstalledDriveInfo
    {
        public string slotName;
        public string driveName;
        public StorageMountType storageType;
        public string interfaceBus;
        public string capacity;
        public bool isBootable;
    }

    /// <summary>
    /// Modular Storage Mount System:
    /// - Manages NVMe M.2 and SATA 2.5" drive installations.
    /// - Positioned flush inside M.2 slot (NVMe) and 2.5" drive caddy in lower shroud (SATA).
    /// - When SATA SSD is installed: draws a flat black SATA data cable connecting to Motherboard SATA ports.
    /// - Registers installed drives into VirtualMonitorBIOS under "Detected Boot Drives".
    /// </summary>
    [RequireComponent(typeof(MountSlot))]
    public class ModularStorageMount : MonoBehaviour
    {
        [Header("Storage Configuration")]
        public StorageMountType storageType = StorageMountType.NVMe;

        [Header("SATA Data Cable")]
        [SerializeField] private LineRenderer sataCableRenderer;
        [SerializeField] private Material sataCableMaterial;
        [SerializeField] private float cableWidth = 0.008f;
        [SerializeField] private int curveResolution = 24;

        [Header("Runtime State")]
        [SerializeField] private MountSlot mountSlot;

        public MountSlot AssociatedSlot => mountSlot != null ? mountSlot : (mountSlot = GetComponent<MountSlot>());
        public bool IsDriveInstalled => AssociatedSlot != null && AssociatedSlot.IsOccupied && AssociatedSlot.InstalledPartTransform != null;
        public Transform InstalledDriveTransform => AssociatedSlot != null ? AssociatedSlot.InstalledPartTransform : null;

        private void Awake()
        {
            if (mountSlot == null) mountSlot = GetComponent<MountSlot>();
            if (mountSlot != null)
            {
                mountSlot.slotCategory = PCPartCategory.Storage;
            }
            EnsureCableMaterial();
        }

        private void Start()
        {
            if (mountSlot == null) mountSlot = GetComponent<MountSlot>();
            UpdateCableState();
        }

        private void Update()
        {
            if (storageType == StorageMountType.SATA)
            {
                UpdateCableState();
            }
        }

        private void EnsureCableMaterial()
        {
            if (sataCableMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
                sataCableMaterial = new Material(shader)
                {
                    name = "FlatBlackSataCableMat",
                    color = new Color(0.10f, 0.10f, 0.12f, 1f)
                };
                if (sataCableMaterial.HasProperty("_Smoothness")) sataCableMaterial.SetFloat("_Smoothness", 0.3f);
                if (sataCableMaterial.HasProperty("_Metallic")) sataCableMaterial.SetFloat("_Metallic", 0.05f);
            }
        }

        public void UpdateCableState()
        {
            if (storageType != StorageMountType.SATA)
            {
                if (sataCableRenderer != null) sataCableRenderer.enabled = false;
                return;
            }

            if (IsDriveInstalled)
            {
                DrawSataDataCable();
            }
            else
            {
                if (sataCableRenderer != null)
                {
                    sataCableRenderer.positionCount = 0;
                    sataCableRenderer.enabled = false;
                }
            }
        }

        /// <summary>
        /// Draws a realistic flat black SATA data ribbon connecting the SATA drive to the Motherboard SATA ports.
        /// </summary>
        private void DrawSataDataCable()
        {
            if (sataCableRenderer == null)
            {
                var cableGo = transform.Find("SATA_Data_Cable")?.gameObject;
                if (cableGo == null)
                {
                    cableGo = new GameObject("SATA_Data_Cable");
                    cableGo.transform.SetParent(transform, false);
                }
                sataCableRenderer = cableGo.GetComponent<LineRenderer>();
                if (sataCableRenderer == null) sataCableRenderer = cableGo.AddComponent<LineRenderer>();

                EnsureCableMaterial();
                sataCableRenderer.material = sataCableMaterial;
                sataCableRenderer.startWidth = cableWidth;
                sataCableRenderer.endWidth = cableWidth;
                sataCableRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sataCableRenderer.receiveShadows = false;
            }

            sataCableRenderer.enabled = true;
            sataCableRenderer.positionCount = curveResolution;

            // Start: Drive rear SATA connector (-X side inside lower shroud)
            Vector3 p0 = transform.position + new Vector3(-0.04f, 0f, 0f);
            if (InstalledDriveTransform != null)
            {
                p0 = InstalledDriveTransform.position + new Vector3(-0.04f, 0f, 0f);
            }

            // End: Motherboard SATA ports (lower-right edge of Motherboard)
            Vector3 p3 = new Vector3(-0.078f, 0.630f, 0.045f);
            var moboSlot = MountSlot.FindSlotForCategory(PCPartCategory.Motherboard);
            if (moboSlot != null && moboSlot.InstalledPartTransform != null)
            {
                var rends = moboSlot.InstalledPartTransform.GetComponentsInChildren<Renderer>(true);
                if (rends.Length > 0)
                {
                    Bounds mb = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) mb.Encapsulate(rends[i].bounds);
                    p3 = new Vector3(mb.min.x + 0.018f, mb.min.y + 0.055f, mb.max.z - 0.012f);
                }
            }

            // Smooth natural cubic Bezier curve routing behind tray cable grommets
            Vector3 p1 = p0 + new Vector3(-0.05f, 0.03f, -0.02f);
            Vector3 p2 = p3 + new Vector3(-0.02f, -0.03f, 0.04f);

            for (int i = 0; i < curveResolution; i++)
            {
                float t = (float)i / (curveResolution - 1);
                Vector3 pt = CableManager.CalculateCubicBezierPoint(t, p0, p1, p2, p3);
                sataCableRenderer.SetPosition(i, pt);
            }
        }

        #region Static Helpers & BIOS Detection

        /// <summary>
        /// Scans all modular storage mounts and returns installed drives registered for BIOS display.
        /// </summary>
        public static List<InstalledDriveInfo> GetInstalledDrives()
        {
            var list = new List<InstalledDriveInfo>();
            var mounts = FindObjectsByType<ModularStorageMount>(FindObjectsInactive.Exclude);

            foreach (var m in mounts)
            {
                if (m.IsDriveInstalled)
                {
                    Transform t = m.InstalledDriveTransform;
                    string rawName = t != null ? t.name : "Storage Device";
                    string cleanName = rawName.Replace("(Clone)", "").Trim();

                    var info = new InstalledDriveInfo
                    {
                        slotName = m.gameObject.name,
                        driveName = cleanName,
                        storageType = m.storageType,
                        interfaceBus = m.storageType == StorageMountType.NVMe ? "PCIe 4.0 x4 NVMe" : "SATA 6.0 Gb/s",
                        capacity = cleanName.Contains("500") ? "500 GB" : (cleanName.Contains("250") ? "250 GB" : "1 TB"),
                        isBootable = true
                    };
                    list.Add(info);
                }
            }

            // Also check generic storage MountSlots if not yet tagged with ModularStorageMount
            if (list.Count == 0)
            {
                var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
                foreach (var s in allSlots)
                {
                    if (s.slotCategory == PCPartCategory.Storage && s.IsOccupied && s.InstalledPartTransform != null)
                    {
                        string sName = s.gameObject.name.ToLowerInvariant();
                        bool isNVMe = sName.Contains("nvme") || sName.Contains("m.2");
                        string cleanName = s.InstalledPartTransform.name.Replace("(Clone)", "").Trim();

                        list.Add(new InstalledDriveInfo
                        {
                            slotName = s.gameObject.name,
                            driveName = cleanName,
                            storageType = isNVMe ? StorageMountType.NVMe : StorageMountType.SATA,
                            interfaceBus = isNVMe ? "PCIe 4.0 x4 NVMe" : "SATA 6.0 Gb/s",
                            capacity = cleanName.Contains("500") ? "500 GB" : "1 TB",
                            isBootable = true
                        });
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// Configures NVMeMountSlot and SataSSDMountSlot under the target (or active) casing.
        /// </summary>
        public static void ConfigureStorageMounts(GameObject casingRoot)
        {
            if (casingRoot == null)
            {
                casingRoot = CasingManager.GetActiveCasingOrFallback();
            }
            if (casingRoot == null) return;

            var profile = HardwareAlignmentProfiles.GetCasingProfile(casingRoot.name);
            var defaultMobo = HardwareAlignmentProfiles.GetMotherboardProfile("");

            // 1. NVMe Mount Slot (Flush in M.2 slot between CPU and PCIe x16)
            var nvmeGo = casingRoot.transform.Find("NVMeMountSlot")?.gameObject ?? casingRoot.transform.Find("NVMeMountPoint")?.gameObject;
            if (nvmeGo == null)
            {
                nvmeGo = new GameObject("NVMeMountSlot");
                nvmeGo.transform.position = profile.moboSlotWorldPos + defaultMobo.nvmeLocalToMoboSlot;
                nvmeGo.transform.rotation = Quaternion.identity;
                nvmeGo.transform.localScale = Vector3.one;
                nvmeGo.transform.SetParent(casingRoot.transform, true);
            }
            nvmeGo.name = "NVMeMountSlot";
            EnsureMount(nvmeGo, StorageMountType.NVMe);

            // 2. SATA SSD Mount Slot (Inside 2.5" drive caddy in lower bay)
            var sataGo = casingRoot.transform.Find("SataSSDMountSlot")?.gameObject ?? casingRoot.transform.Find("SataSSDMountPoint")?.gameObject;
            if (sataGo == null)
            {
                sataGo = new GameObject("SataSSDMountSlot");
                sataGo.transform.position = profile.sataSlotWorldPos;
                sataGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                sataGo.transform.localScale = Vector3.one;
                sataGo.transform.SetParent(casingRoot.transform, true);
            }
            sataGo.name = "SataSSDMountSlot";
            EnsureMount(sataGo, StorageMountType.SATA);
        }

        private static void EnsureMount(GameObject go, StorageMountType type)
        {
            var slot = go.GetComponent<MountSlot>();
            if (slot == null) slot = go.AddComponent<MountSlot>();
            slot.slotCategory = PCPartCategory.Storage;

            var mount = go.GetComponent<ModularStorageMount>();
            if (mount == null) mount = go.AddComponent<ModularStorageMount>();
            mount.storageType = type;
            mount.mountSlot = slot;
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    public enum CaseFanRole
    {
        FrontIntake1,
        FrontIntake2,
        RearExhaust
    }

    /// <summary>
    /// Functional Case Fan Mount:
    /// Manages case fan docking, rotation, power synchronization, and thermal dissipation impact.
    /// - 2 Front Intake points and 1 Rear Exhaust point on Casing 5.
    /// - Blades ONLY rotate when isPoweredOn == true.
    /// - Feeds active fan count into ThermalBenchmarkEngine (-4°C per active fan under load).
    /// </summary>
    [RequireComponent(typeof(MountSlot))]
    public class CaseFanMount : MonoBehaviour
    {
        [Header("Mount Configuration")]
        public CaseFanRole fanRole = CaseFanRole.FrontIntake1;
        public float maxRpm = 1400f;
        public float acceleration = 3.0f;

        [Header("Runtime State")]
        [SerializeField] private MountSlot mountSlot;
        [SerializeField] private float currentRpm = 0f;
        [SerializeField] private Transform cachedBladeTransform;

        public MountSlot AssociatedSlot => mountSlot != null ? mountSlot : (mountSlot = GetComponent<MountSlot>());
        public bool IsFanInstalled => AssociatedSlot != null && AssociatedSlot.IsOccupied && AssociatedSlot.InstalledPartTransform != null;
        public Transform InstalledFanTransform => AssociatedSlot != null ? AssociatedSlot.InstalledPartTransform : null;
        public float CurrentRpm => currentRpm;

        private void Awake()
        {
            if (mountSlot == null) mountSlot = GetComponent<MountSlot>();
            if (mountSlot != null)
            {
                mountSlot.slotCategory = PCPartCategory.Fans;
            }
        }

        private void Start()
        {
            if (mountSlot == null) mountSlot = GetComponent<MountSlot>();
            EnsureBladeReference();
        }

        private void Update()
        {
            bool isPowered = (BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn) ||
                             (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn);

            if (IsFanInstalled)
            {
                EnsureBladeReference();

                // Target RPM only when powered on
                float targetRpm = isPowered ? maxRpm : 0f;

                // Fan profile factor from BIOS if available
                if (isPowered && BIOSFirmwareUI.Instance != null)
                {
                    targetRpm = BIOSFirmwareUI.Instance.CurrentFanProfile switch
                    {
                        FanProfileMode.Quiet => 850f,
                        FanProfileMode.Standard => 1400f,
                        FanProfileMode.FullSpeed => 2200f,
                        _ => 1400f
                    };
                }

                currentRpm = Mathf.MoveTowards(currentRpm, targetRpm, acceleration * 350f * Time.deltaTime);

                // Rotate fan blades around local forward axis (Z-axis in glTF fans)
                // If a SpinningFan component is present, it handles rotation smoothly without double-spinning
                Transform installed = InstalledFanTransform;
                bool handledBySpinningFan = installed != null && installed.GetComponentInChildren<SpinningFan>() != null;

                if (!handledBySpinningFan && currentRpm > 1f && cachedBladeTransform != null)
                {
                    float degPerSec = currentRpm * 6.0f; // 360 deg / 60 sec = 6 deg/sec per RPM
                    cachedBladeTransform.Rotate(Vector3.forward, degPerSec * Time.deltaTime, Space.Self);
                }
            }
            else
            {
                currentRpm = 0f;
                cachedBladeTransform = null;
            }
        }

        public void EnsureBladeReference()
        {
            if (cachedBladeTransform != null) return;
            if (!IsFanInstalled) return;

            Transform installed = InstalledFanTransform;
            if (installed == null) return;

            // Search for FanBlades or child containing blades
            var blades = installed.Find("FanBlades") ?? installed.Find("Blade") ?? installed.Find("blades");
            if (blades != null)
            {
                cachedBladeTransform = blades;
                return;
            }

            // Find child with mesh filter that is not the static frame
            for (int i = 0; i < installed.childCount; i++)
            {
                var child = installed.GetChild(i);
                string lower = child.name.ToLowerInvariant();
                if (lower.Contains("blade") || lower.Contains("rotor") || lower.Contains("fin") || lower.Contains("object_46") || lower.Contains("object_102"))
                {
                    cachedBladeTransform = child;
                    return;
                }
            }

            // Fallback to first child if has children
            if (installed.childCount > 0)
            {
                cachedBladeTransform = installed.GetChild(0);
            }
            else
            {
                cachedBladeTransform = installed;
            }
        }

        #region Static Helpers & Configuration

        /// <summary>
        /// Counts all currently installed and active case fans in the scene.
        /// </summary>
        public static int CountActiveFans()
        {
            int count = 0;
            var mounts = FindObjectsByType<CaseFanMount>(FindObjectsInactive.Exclude);
            foreach (var m in mounts)
            {
                if (m.IsFanInstalled) count++;
            }

            // Also check generic occupied fan slots if any exist without CaseFanMount
            if (count == 0)
            {
                var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
                foreach (var s in slots)
                {
                    if (s.slotCategory == PCPartCategory.Fans && s.IsOccupied) count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Configures the 2 Front Intake mount points and 1 Rear Exhaust mount point under the target (or active) casing.
        /// </summary>
        public static void ConfigureCaseFans(GameObject casingRoot)
        {
            if (casingRoot == null)
            {
                casingRoot = CasingManager.GetActiveCasingOrFallback();
            }
            if (casingRoot == null) return;

            var profile = HardwareAlignmentProfiles.GetCasingProfile(casingRoot.name);

            // 1. Front Intake 1 (Upper Front)
            var f1 = casingRoot.transform.Find("FrontIntakeFanSlot1")?.gameObject;
            if (f1 == null)
            {
                f1 = new GameObject("FrontIntakeFanSlot1");
                f1.transform.position = profile.frontFan1WorldPos;
                f1.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                f1.transform.localScale = Vector3.one;
                f1.transform.SetParent(casingRoot.transform, true);
            }
            EnsureMount(f1, CaseFanRole.FrontIntake1);

            // 2. Front Intake 2 (Lower Front)
            var f2 = casingRoot.transform.Find("FrontIntakeFanSlot2")?.gameObject;
            if (f2 == null)
            {
                f2 = new GameObject("FrontIntakeFanSlot2");
                f2.transform.position = profile.frontFan2WorldPos;
                f2.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                f2.transform.localScale = Vector3.one;
                f2.transform.SetParent(casingRoot.transform, true);
            }
            EnsureMount(f2, CaseFanRole.FrontIntake2);

            // 3. Rear Exhaust (Upper Rear)
            var r = casingRoot.transform.Find("RearExhaustFanMountPoint")?.gameObject;
            if (r == null)
            {
                r = new GameObject("RearExhaustFanMountPoint");
                r.transform.position = profile.rearFanWorldPos;
                r.transform.rotation = Quaternion.identity;
                r.transform.localScale = Vector3.one;
                r.transform.SetParent(casingRoot.transform, true);
            }
            EnsureMount(r, CaseFanRole.RearExhaust);
        }

        private static void EnsureMount(GameObject go, CaseFanRole role)
        {
            var slot = go.GetComponent<MountSlot>();
            if (slot == null) slot = go.AddComponent<MountSlot>();
            slot.slotCategory = PCPartCategory.Fans;

            var mount = go.GetComponent<CaseFanMount>();
            if (mount == null) mount = go.AddComponent<CaseFanMount>();
            mount.fanRole = role;
            mount.mountSlot = slot;
        }

        #endregion
    }
}

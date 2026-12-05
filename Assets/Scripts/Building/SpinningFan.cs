using System;
using System.Collections.Generic;
using UnityEngine;

namespace Building
{
    public enum FanSpinAxis
    {
        ZAxis_Forward, // Vector3.forward (glTF case fans)
        YAxis_Up,      // Vector3.up (glTF CPU coolers and GPU fans)
        XAxis_Right,   // Vector3.right
        Custom
    }

    /// <summary>
    /// Animates rotating fan blades for Case Fans, CPU Coolers, and Graphics Cards.
    /// Rotates ONLY the moving blade/fin sub-meshes while keeping the outer housing/frame and GPU PCB completely static.
    /// Smoothly accelerates to maxRpm on PowerOn and decelerates to zero on PowerOff.
    /// </summary>
    public class SpinningFan : MonoBehaviour
    {
        [Header("Spin Configuration")]
        [Tooltip("Local rotation axis enum setting (glTF case fans use Z, coolers/GPUs use Y)")]
        public FanSpinAxis axisSetting = FanSpinAxis.ZAxis_Forward;

        [Tooltip("Local rotation axis of the fan blades (e.g. forward for case fans, up for coolers/GPUs)")]
        public Vector3 spinAxis = Vector3.forward;

        [Tooltip("Maximum rotation speed in RPM")]
        public float maxRpm = 1200f;

        [Tooltip("Acceleration factor (higher = reaches max speed faster)")]
        public float acceleration = 2.0f;

        [Tooltip("Whether the fan is currently powered and spinning")]
        public bool isPoweredOn = false;

        [Header("Target Fan Blade Sub-Mesh")]
        [Tooltip("The moving blade/fin sub-mesh. Housing/frame and GPU PCB will remain completely static.")]
        public Transform fanBladeTransform;

        /// <summary>
        /// Public accessor/alias for fanBladeTransform to target specifically the rotating fin/blade sub-mesh.
        /// </summary>
        public Transform bladeTransform
        {
            get => fanBladeTransform;
            set => fanBladeTransform = value;
        }

        [Tooltip("Optional additional blade transforms for multi-fan GPUs or coolers")]
        public List<Transform> additionalBladeTransforms = new List<Transform>();

        [Header("Runtime State")]
        [SerializeField] private float currentSpeed = 0f; // Current speed in degrees per second

        public float CurrentSpeed => currentSpeed;
        public float CurrentRpm => currentSpeed / 6f; // 360 deg / 60 sec = 6 deg/sec per RPM
        public bool IsPoweredOn => isPoweredOn;

        private void Awake()
        {
            bool isSystemPowered = Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn;
            isPoweredOn = isSystemPowered;
            if (!isSystemPowered)
            {
                currentSpeed = 0f;
            }
            InitializeBladeTarget();
        }

        private void Start()
        {
            bool isSystemPowered = Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn;
            isPoweredOn = isSystemPowered;
            if (!isSystemPowered)
            {
                currentSpeed = 0f;
            }
            InitializeBladeTarget();
            UpdateSpinAxisVector();
        }

        public void InitializeBladeTarget()
        {
            if (fanBladeTransform == null)
            {
                var foundBlades = FindBladeTransformsRecursive(transform);
                if (foundBlades.Count > 0)
                {
                    fanBladeTransform = foundBlades[0];
                    additionalBladeTransforms.Clear();
                    for (int i = 1; i < foundBlades.Count; i++)
                    {
                        additionalBladeTransforms.Add(foundBlades[i]);
                    }
                }
                else
                {
                    // Fallback to transform only if genuinely a blade and not a GPU/casing root
                    string myName = transform.name.ToLowerInvariant();
                    bool isChassisOrGpuRoot = myName.Contains("gpu") || myName.Contains("graphic") ||
                                              myName.Contains("rtx") || myName.Contains("gtx") ||
                                              myName.Contains("rx ") || myName.Contains("casing") ||
                                              myName.Contains("case") || myName.Contains("motherboard");
                    if (!isChassisOrGpuRoot)
                    {
                        fanBladeTransform = transform;
                    }
                }
            }

            // Auto-configure axis from local blade mesh bounds if on default setting
            if (fanBladeTransform != null && axisSetting == FanSpinAxis.ZAxis_Forward)
            {
                var mf = fanBladeTransform.GetComponent<MeshFilter>();
                Vector3 size = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.size : (fanBladeTransform.GetComponent<Renderer>()?.bounds.size ?? Vector3.zero);
                if (size.y < size.z && size.y < size.x)
                {
                    axisSetting = FanSpinAxis.YAxis_Up;
                    spinAxis = Vector3.up;
                }
            }

            UpdateSpinAxisVector();
        }

        public void UpdateSpinAxisVector()
        {
            switch (axisSetting)
            {
                case FanSpinAxis.ZAxis_Forward:
                    spinAxis = Vector3.forward;
                    break;
                case FanSpinAxis.YAxis_Up:
                    spinAxis = Vector3.up;
                    break;
                case FanSpinAxis.XAxis_Right:
                    spinAxis = Vector3.right;
                    break;
                case FanSpinAxis.Custom:
                    if (spinAxis.sqrMagnitude < 0.001f) spinAxis = Vector3.forward;
                    else spinAxis.Normalize();
                    break;
            }
        }

        private void Update()
        {
            // Sync power state with system power
            bool isSystemPowered = (Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn) ||
                                   (VirtualMonitorBIOS.Instance != null && VirtualMonitorBIOS.Instance.IsPoweredOn);
            isPoweredOn = isSystemPowered;

            // Sync maxRpm with active BIOS profile when not under stress benchmark
            if (ThermalBenchmarkEngine.Instance == null || !ThermalBenchmarkEngine.Instance.isStressTesting)
            {
                if (BIOSFirmwareUI.Instance != null)
                {
                    maxRpm = BIOSFirmwareUI.Instance.CurrentFanProfile switch
                    {
                        FanProfileMode.Quiet => 850f,
                        FanProfileMode.Standard => 1400f,
                        FanProfileMode.FullSpeed => 2200f,
                        _ => 1400f
                    };
                }
            }

            float maxDegPerSec = maxRpm * 6f; // Convert RPM to deg/sec
            float targetSpeed = isPoweredOn ? maxDegPerSec : 0f;

            float rate = maxDegPerSec * acceleration;
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, rate * Time.deltaTime);

            if (currentSpeed > 0.01f)
            {
                float rotStep = currentSpeed * Time.deltaTime;
                Vector3 axis = GetEffectiveAxis();

                // Rotate ONLY the target blade submesh, never the GPU PCB or case frame
                if (fanBladeTransform != null && !IsStaticHousing(fanBladeTransform))
                {
                    fanBladeTransform.Rotate(axis * rotStep, Space.Self);
                }

                for (int i = 0; i < additionalBladeTransforms.Count; i++)
                {
                    var extraBlade = additionalBladeTransforms[i];
                    if (extraBlade != null && !IsStaticHousing(extraBlade))
                    {
                        extraBlade.Rotate(axis * rotStep, Space.Self);
                    }
                }
            }
        }

        private bool IsStaticHousing(Transform tr)
        {
            if (tr == null) return true;
            string l = tr.name.ToLowerInvariant();
            if (l.Contains("casing") || l.Contains("desk") || l.Contains("motherboard")) return true;
            // Root GPU or Casing object should never rotate
            if ((l.Contains("rtx") || l.Contains("gtx") || l.Contains("rx ") || l.Contains("graphic")) && tr.parent != null && tr.parent.name.Contains("MountPoint"))
            {
                return true;
            }
            return false;
        }

        public Vector3 GetEffectiveAxis()
        {
            switch (axisSetting)
            {
                case FanSpinAxis.ZAxis_Forward:
                    return Vector3.forward;
                case FanSpinAxis.YAxis_Up:
                    return Vector3.up;
                case FanSpinAxis.XAxis_Right:
                    return Vector3.right;
                case FanSpinAxis.Custom:
                    return spinAxis.sqrMagnitude > 0.001f ? spinAxis.normalized : Vector3.forward;
                default:
                    return spinAxis.sqrMagnitude > 0.001f ? spinAxis.normalized : Vector3.forward;
            }
        }

        /// <summary>
        /// Powers on the fan, accelerating it to maxRpm.
        /// </summary>
        public void PowerOn()
        {
            isPoweredOn = true;
        }

        /// <summary>
        /// Powers off the fan, decelerating it to zero.
        /// </summary>
        public void PowerOff()
        {
            isPoweredOn = false;
        }

        /// <summary>
        /// Sets the power state directly.
        /// </summary>
        public void SetPower(bool power)
        {
            isPoweredOn = power;
        }

        /// <summary>
        /// Recursively searches children for moving blade/fin leaf sub-meshes,
        /// strictly ignoring outer housings, frames, and PCB containers.
        /// </summary>
        public static List<Transform> FindBladeTransformsRecursive(Transform root)
        {
            var list = new List<Transform>();
            if (root == null) return list;

            string[] bladeKeywords = { "fin", "blade", "fanblades", "fan_blade", "rotor", "propeller", "object_46", "object_102", "object_40", "object_10", "object_25", "object_26", "fan+.013", "plastic_fan", "metal2_0", "material_002_0", "fan_mid", "fan" };

            var allTransforms = root.GetComponentsInChildren<Transform>(true);
            foreach (var tr in allTransforms)
            {
                if (tr == root) continue;
                // Exclude transforms matching the root part name (intermediate container)
                if (string.Equals(tr.name.Trim(), root.name.Trim(), StringComparison.OrdinalIgnoreCase)) continue;

                string l = tr.name.ToLowerInvariant();
                // Exclude static housing, frame, heatsink base blocks, casing, desk
                if (l.Contains("frame") || l.Contains("housing") || l.Contains("object_44") || l.Contains("object_100")) continue;
                if (l.Contains("heatsink") && !l.Contains("fan+.013")) continue;
                if (l.Contains("casing") || l.Contains("desk") || l.Contains("motherboard")) continue;

                // Also check MeshFilter mesh name to prevent mistaking static frame mesh as a blade
                var mf = tr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    string meshName = mf.sharedMesh.name.ToLowerInvariant();
                    if (meshName.Contains("object_44") || meshName.Contains("object_100") || meshName.Contains("frame") || meshName.Contains("housing"))
                    {
                        continue;
                    }
                }

                bool keywordMatch = false;
                foreach (var kw in bladeKeywords)
                {
                    if (l.Contains(kw))
                    {
                        keywordMatch = true;
                        break;
                    }
                }

                if (keywordMatch && tr.GetComponent<MeshFilter>() != null)
                {
                    // Check if this transform has child meshes that are also blades (intermediate housing)
                    bool hasBladeChildren = false;
                    foreach (Transform c in tr)
                    {
                        string cl = c.name.ToLowerInvariant();
                        foreach (var kw in bladeKeywords)
                        {
                            if (cl.Contains(kw) && c.GetComponent<MeshFilter>() != null)
                            {
                                hasBladeChildren = true;
                                break;
                            }
                        }
                    }

                    if (!hasBladeChildren)
                    {
                        list.Add(tr);
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// Scans all child GameObjects in the given root and attaches/configures SpinningFan components
        /// to target only the fan blade meshes.
        /// </summary>
        public static void SetupFansInHierarchy(GameObject root)
        {
            if (root == null) return;

            var blades = FindBladeTransformsRecursive(root.transform);
            if (blades.Count > 0)
            {
                // Attach a single SpinningFan to root, targeting all found blades
                var fan = root.GetComponent<SpinningFan>();
                if (fan == null) fan = root.AddComponent<SpinningFan>();

                fan.fanBladeTransform = blades[0];
                fan.additionalBladeTransforms.Clear();
                for (int i = 1; i < blades.Count; i++)
                {
                    fan.additionalBladeTransforms.Add(blades[i]);
                }

                // Auto-configure axis from local mesh bounds
                var mf = blades[0].GetComponent<MeshFilter>();
                Vector3 size = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.size : (blades[0].GetComponent<Renderer>()?.bounds.size ?? Vector3.zero);
                if (size.y < size.z && size.y < size.x)
                {
                    fan.axisSetting = FanSpinAxis.YAxis_Up;
                    fan.spinAxis = Vector3.up;
                }
                else
                {
                    fan.axisSetting = FanSpinAxis.ZAxis_Forward;
                    fan.spinAxis = Vector3.forward;
                }
                fan.maxRpm = 1200f;
                fan.acceleration = 2.0f;

                // Ensure newly initialized fan does not spin if system power is off
                bool isSystemPowered = Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn;
                fan.isPoweredOn = isSystemPowered;
                if (!isSystemPowered)
                {
                    fan.currentSpeed = 0f;
                }
            }
        }

        /// <summary>
        /// Scans all active MountSlots in the scene and ensures all installed fans/coolers/GPUs have SpinningFan configured.
        /// </summary>
        public static void SetupAllFansInScene()
        {
            var slots = UnityEngine.Object.FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in slots)
            {
                if (slot.IsOccupied && slot.InstalledPartTransform != null)
                {
                    SetupFansInHierarchy(slot.InstalledPartTransform.gameObject);
                }
            }
        }
    }
}

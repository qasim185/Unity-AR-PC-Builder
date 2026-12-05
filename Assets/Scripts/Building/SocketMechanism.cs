using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Core;

namespace Building
{
    /// <summary>
    /// CPU Socket Retention Lever Mechanism:
    /// - Manages the metal retention load arm on the CPU socket.
    /// - Clicking the retention arm pivots it up 45° to open.
    /// - Once the Processor is seated, clicking the arm pivots it down to 0°, locking the processor in place.
    /// - Blocks CPU Cooler installation until the lever is closed and locked.
    /// </summary>
    public class SocketMechanism : MonoBehaviour
    {
        private static SocketMechanism _instance;
        public static SocketMechanism Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<SocketMechanism>();
                    if (_instance == null)
                    {
                        var go = new GameObject("SocketMechanism");
                        _instance = go.AddComponent<SocketMechanism>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("State")]
        [SerializeField] private bool isArmOpen = false;
        [SerializeField] private bool isCPULocked = false;

        [Header("Lever Geometry")]
        [SerializeField] private Transform leverPivot;
        [SerializeField] private float animationSpeed = 8f;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;

        private Quaternion closedLocalRotation = Quaternion.identity;
        private Quaternion openLocalRotation = Quaternion.Euler(0f, 0f, 45f);
        private Coroutine activeLeverAnim;

        public bool IsArmOpen => isArmOpen;
        public bool IsCPULocked => isCPULocked;
        public Transform LeverPivot => leverPivot;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0.3f;
        }

        private void Start()
        {
            EnsureLeverHierarchy();
        }

        private void Update()
        {
            EnsureLeverHierarchy();
            HandleMouseClickRaycast();
        }

        public void RebindToActiveCPUSlot()
        {
            leverPivot = null;
            EnsureLeverHierarchy();
            if (leverPivot != null)
            {
                leverPivot.localRotation = isArmOpen ? openLocalRotation : closedLocalRotation;
            }
        }

        public void EnsureLeverHierarchy()
        {
            if (leverPivot != null && leverPivot.gameObject.activeInHierarchy) return;
            leverPivot = null;

            // Find CPU slot or Motherboard
            var cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            Transform targetParent = cpuSlot != null ? cpuSlot.transform : null;

            if (targetParent == null)
            {
                var moboSlot = MountSlot.FindSlotForCategory(PCPartCategory.Motherboard);
                if (moboSlot != null && moboSlot.InstalledPartTransform != null)
                {
                    targetParent = moboSlot.InstalledPartTransform;
                }
            }

            if (targetParent == null) return;

            var existing = targetParent.Find("CPUSocketRetentionArm");
            if (existing != null)
            {
                leverPivot = existing;
                return;
            }

            // Create lever pivot along the front-right edge (+X, +Z) of the CPU socket
            GameObject pivotGo = new GameObject("CPUSocketRetentionArm");
            pivotGo.transform.SetParent(targetParent, false);
            pivotGo.transform.localPosition = new Vector3(0.003f, 0.028f, 0.032f);
            pivotGo.transform.localRotation = isArmOpen ? openLocalRotation : closedLocalRotation;

            // Lever Arm bar (metal cylinder running vertically down the side of the CPU socket)
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bar.name = "LeverRod";
            bar.transform.SetParent(pivotGo.transform, false);
            bar.transform.localPosition = new Vector3(0f, -0.026f, 0f);
            bar.transform.localRotation = Quaternion.identity;
            bar.transform.localScale = new Vector3(0.0025f, 0.026f, 0.0025f);

            // Handle tab (hook end at bottom of rod)
            GameObject tab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tab.name = "LeverHandleTab";
            tab.transform.SetParent(pivotGo.transform, false);
            tab.transform.localPosition = new Vector3(0.004f, -0.052f, 0f);
            tab.transform.localRotation = Quaternion.identity;
            tab.transform.localScale = new Vector3(0.008f, 0.004f, 0.005f);

            // Metallic material
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
            Material metalMat = new Material(s);
            metalMat.name = "CPURetentionLeverMat";
            metalMat.color = new Color(0.85f, 0.88f, 0.92f, 1f);
            if (metalMat.HasProperty("_Metallic")) metalMat.SetFloat("_Metallic", 0.95f);
            if (metalMat.HasProperty("_Smoothness")) metalMat.SetFloat("_Smoothness", 0.75f);

            bar.GetComponent<MeshRenderer>().material = metalMat;
            tab.GetComponent<MeshRenderer>().material = metalMat;

            // Box collider on pivot for clicking
            var boxCol = pivotGo.AddComponent<BoxCollider>();
            boxCol.center = new Vector3(0.002f, -0.026f, 0f);
            boxCol.size = new Vector3(0.020f, 0.060f, 0.020f);

            leverPivot = pivotGo.transform;
        }

        private void HandleMouseClickRaycast()
        {
            if (Core.UnifiedPointerInput.WasPrimaryPressedOutsideUI(out Vector2 pointerPos))
            {
                Camera cam = Camera.main;
                if (cam == null) return;

                Ray ray = cam.ScreenPointToRay(pointerPos);
                if (Physics.Raycast(ray, out RaycastHit hit, 15f))
                {
                    if (leverPivot != null && (hit.transform == leverPivot || hit.transform.IsChildOf(leverPivot)))
                    {
                        ToggleLever();
                    }
                }
            }
        }

        public void ToggleLever()
        {
            if (PartStagingController.BlockIfSystemPoweredOn("open or close the CPU socket")) return;
            SetLeverState(!isArmOpen);
        }

        public void SetLeverState(bool open)
        {
            isArmOpen = open;
            EnsureLeverHierarchy();

            MountSlot cpuSlot = MountSlot.FindSlotForCategory(PCPartCategory.CPU);
            bool hasCPU = cpuSlot != null && cpuSlot.IsOccupied && cpuSlot.InstalledPartTransform != null;

            if (isArmOpen)
            {
                isCPULocked = false;
                PlayLeverSound(false);
                UI.FeedbackToastUI.Show("CPU Socket Lever Opened (45°): Ready for processor insertion.", false);
            }
            else
            {
                isCPULocked = hasCPU;
                PlayLeverSound(true);
                if (isCPULocked)
                {
                    UI.FeedbackToastUI.Show("CPU Retention Arm Locked: Processor securely clamped into socket.", false);
                }
                else
                {
                    UI.FeedbackToastUI.Show("CPU Socket Arm Closed (Socket Empty).", false);
                }
            }

            if (activeLeverAnim != null) StopCoroutine(activeLeverAnim);
            activeLeverAnim = StartCoroutine(AnimateLeverRotation(isArmOpen ? openLocalRotation : closedLocalRotation));
        }

        private IEnumerator AnimateLeverRotation(Quaternion targetRot)
        {
            if (leverPivot == null) yield break;

            while (Quaternion.Angle(leverPivot.localRotation, targetRot) > 0.5f)
            {
                leverPivot.localRotation = Quaternion.Slerp(leverPivot.localRotation, targetRot, Time.deltaTime * animationSpeed);
                yield return null;
            }
            leverPivot.localRotation = targetRot;
            activeLeverAnim = null;
        }

        public void OnCPUInstalled()
        {
            // If lever was open when CPU seated, prompt user to close it
            if (isArmOpen)
            {
                UI.FeedbackToastUI.Show("Processor seated! Click the CPU retention lever to lock it in place.", false);
            }
            else
            {
                isCPULocked = true;
            }
        }

        public void OnCPUUninstalled()
        {
            isCPULocked = false;
        }

        #region Audio Synthesis

        private void PlayLeverSound(bool locking)
        {
            if (audioSource == null) return;
            int sampleRate = 44100;
            float duration = locking ? 0.09f : 0.07f;
            int totalSamples = Mathf.FloorToInt(sampleRate * duration);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / sampleRate;
                float env = Mathf.Exp(-t * (locking ? 60f : 80f));
                float noise = (UnityEngine.Random.value * 2f - 1f) * 0.35f;
                float metallicClink = Mathf.Sin(2f * Mathf.PI * (locking ? 2400f : 1800f) * t) * 0.55f;
                float body = Mathf.Sin(2f * Mathf.PI * 450f * t) * 0.35f;
                data[i] = (metallicClink + body + noise) * env;
            }

            var clip = AudioClip.Create(locking ? "LeverClampClick" : "LeverLiftSound", totalSamples, 1, sampleRate, false);
            clip.SetData(data, 0);
            audioSource.PlayOneShot(clip, 0.8f);
        }

        #endregion
    }
}

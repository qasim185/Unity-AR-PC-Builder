using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Building
{
    /// <summary>
    /// Interactive runtime multi-part manual adjuster:
    /// - [Tab] key cycles active target among installed/previewed parts: Motherboard -> GPU -> CPU -> RAM -> Cooler.
    /// - Rotation:
    ///   - R: Rotate 90° around local Z-axis (roll/tilt)
    ///   - T: Rotate 90° around local Y-axis (yaw)
    ///   - F: Flip 180° around local X-axis (face forward/backward)
    /// - Nudge translation:
    ///   - Arrow Up / Down (or I / K): Move along local Y (+/- 1cm)
    ///   - Arrow Left / Right (or J / L): Move along local X (+/- 1cm)
    ///   - PageUp / PageDown (or U / O): Move along local Z (+/- 1cm depth)
    /// - Save / Bake:
    ///   - P key: Logs copy-pasteable calibration snippet to Console.
    /// </summary>
    public class PartManualAdjuster : MonoBehaviour
    {
        private static PartManualAdjuster _instance;
        public static PartManualAdjuster Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<PartManualAdjuster>(FindObjectsInactive.Include);
                    if (_instance == null)
                    {
                        var go = new GameObject("PartManualAdjuster");
                        go.SetActive(false);
                        _instance = go.AddComponent<PartManualAdjuster>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        // Legacy compatibility instance accessor
        private static MotherboardManualAdjuster _legacyInstance;
        public static MotherboardManualAdjuster LegacyInstance
        {
            get
            {
                if (_legacyInstance == null)
                {
                    _legacyInstance = FindAnyObjectByType<MotherboardManualAdjuster>();
                    if (_legacyInstance == null)
                    {
                        var targetGo = Instance.gameObject;
                        _legacyInstance = targetGo.GetComponent<MotherboardManualAdjuster>() ?? targetGo.AddComponent<MotherboardManualAdjuster>();
                    }
                }
                return _legacyInstance;
            }
        }

        private static readonly PCPartCategory[] CycleCategories = new PCPartCategory[]
        {
            PCPartCategory.Motherboard,
            PCPartCategory.GPU,
            PCPartCategory.CPU,
            PCPartCategory.RAM,
            PCPartCategory.Cooler
        };

        [Header("Target & Status")]
        [SerializeField] private Transform currentTarget;
        [SerializeField] private PCPartCategory activeCategory = PCPartCategory.Motherboard;
        [SerializeField] private int categoryIndex = 0;
        [SerializeField] private bool isAdjusting = false;

        [Header("Step Sizes")]
        [SerializeField] private float moveStep = 0.01f; // 1cm
        [SerializeField] private float rotateStep = 90f; // 90 degrees

        [Header("HUD Display")]
        [SerializeField] private bool showHudHint = false;

        public Transform CurrentTarget => currentTarget;
        public PCPartCategory ActiveCategory => activeCategory;
        public bool IsAdjusting => isAdjusting;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void Update()
        {
            if (Keyboard.current == null) return;

            // Yield keyboard shortcuts to PartStagingController whenever staging or re-adjusting is active
            if (PartStagingController.Instance != null &&
                (PartStagingController.Instance.CurrentlyStagedPart != null || PartStagingController.Instance.IsReAdjusting))
            {
                return;
            }

            // [Tab] to cycle target across installed/preview parts
            if (Keyboard.current.tabKey.wasPressedThisFrame)
            {
                CycleNextTarget();
            }

            if (!isAdjusting || currentTarget == null) return;

            HandleRotationInput();
            HandleTranslationInput();
            HandleSaveInput();
        }

        /// <summary>
        /// Explicitly sets the active adjustment target and category.
        /// </summary>
        public void SetTarget(Transform partTransform, PCPartCategory category)
        {
            currentTarget = partTransform;
            activeCategory = category;
            for (int i = 0; i < CycleCategories.Length; i++)
            {
                if (CycleCategories[i] == category)
                {
                    categoryIndex = i;
                    break;
                }
            }
            isAdjusting = (partTransform != null);

            if (isAdjusting)
            {
                Debug.Log($"[PartAdjuster] Active Target: [{activeCategory}] -> {partTransform.name} (Parent: {partTransform.parent?.name}).");
            }
        }

        public void ClearTarget()
        {
            currentTarget = null;
            isAdjusting = false;
        }

        /// <summary>
        /// Cycles to the next available part category: Motherboard -> GPU -> CPU -> RAM -> Cooler.
        /// </summary>
        public void CycleNextTarget()
        {
            int startIndex = categoryIndex;
            for (int step = 1; step <= CycleCategories.Length; step++)
            {
                int nextIdx = (startIndex + step) % CycleCategories.Length;
                var cat = CycleCategories[nextIdx];
                var found = FindPartForCategory(cat);
                if (found != null)
                {
                    categoryIndex = nextIdx;
                    SetTarget(found, cat);
                    UI.FeedbackToastUI.Show($"Target: [{cat}] {found.name}", false);
                    return;
                }
            }

            // If none found, advance index anyway to show category in HUD
            categoryIndex = (startIndex + 1) % CycleCategories.Length;
            activeCategory = CycleCategories[categoryIndex];
            currentTarget = null;
            isAdjusting = false;
            UI.FeedbackToastUI.Show($"Target: [{activeCategory}] (No part installed/spawned)", true);
        }

        /// <summary>
        /// Finds the active transform for a category, checking dedicated MountSlots first, then desk preview.
        /// </summary>
        private Transform FindPartForCategory(PCPartCategory cat)
        {
            // 1. Check MountSlots in scene
            var allSlots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in allSlots)
            {
                if (slot.slotCategory == cat && slot.IsOccupied && slot.InstalledPartTransform != null)
                {
                    return slot.InstalledPartTransform;
                }
            }

            // 2. Check PartStagingController staging part
            if (PartStagingController.Instance != null && PartStagingController.Instance.CurrentlyStagedPart != null)
            {
                if (PartStagingController.Instance.StagedCategory == cat)
                {
                    return PartStagingController.Instance.CurrentlyStagedPart.transform;
                }
            }

            // 3. Check PartSpawner desk preview
            if (PartSpawner.Instance != null && PartSpawner.Instance.CurrentPreviewPart != null)
            {
                if (PartSpawner.Instance.CurrentCategory == cat)
                {
                    return PartSpawner.Instance.CurrentPreviewPart.transform;
                }
            }

            return null;
        }

        private void HandleRotationInput()
        {
            var kb = Keyboard.current;
            bool isStagedPart = (PartStagingController.Instance != null && 
                                 PartStagingController.Instance.CurrentlyStagedPart != null && 
                                 currentTarget == PartStagingController.Instance.CurrentlyStagedPart.transform);

            // R: Rotate 90° around local Z-axis (roll/tilt)
            if (kb.rKey.wasPressedThisFrame)
            {
                if (isStagedPart)
                {
                    PartStagingController.Instance.RotateClockwise();
                }
                else
                {
                    currentTarget.localRotation *= Quaternion.Euler(0f, 0f, rotateStep);
                }
                LogCurrentTransform("Rotated Z +90°");
            }

            // T: Rotate 90° around local Y-axis (yaw)
            if (kb.tKey.wasPressedThisFrame)
            {
                if (isStagedPart)
                {
                    PartStagingController.Instance.RotateYaw();
                }
                else
                {
                    currentTarget.localRotation *= Quaternion.Euler(0f, rotateStep, 0f);
                }
                LogCurrentTransform("Rotated Y +90°");
            }

            // F: Flip 180° around local X-axis (face forward/backward)
            if (kb.fKey.wasPressedThisFrame)
            {
                if (isStagedPart)
                {
                    PartStagingController.Instance.Flip180();
                }
                else
                {
                    currentTarget.localRotation *= Quaternion.Euler(180f, 0f, 0f);
                }
                LogCurrentTransform("Flipped X 180°");
            }
        }

        private void HandleTranslationInput()
        {
            var kb = Keyboard.current;
            Vector3 delta = Vector3.zero;

            // Y axis (Up / Down)
            if (kb.upArrowKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                delta.y += moveStep;
            }
            if (kb.downArrowKey.wasPressedThisFrame || kb.kKey.wasPressedThisFrame)
            {
                delta.y -= moveStep;
            }

            // X axis (Left / Right)
            if (kb.rightArrowKey.wasPressedThisFrame || kb.lKey.wasPressedThisFrame)
            {
                delta.x += moveStep;
            }
            if (kb.leftArrowKey.wasPressedThisFrame || kb.jKey.wasPressedThisFrame)
            {
                delta.x -= moveStep;
            }

            // Z axis (Depth In / Out)
            if (kb.pageUpKey.wasPressedThisFrame || kb.oKey.wasPressedThisFrame)
            {
                delta.z += moveStep;
            }
            if (kb.pageDownKey.wasPressedThisFrame || kb.uKey.wasPressedThisFrame)
            {
                delta.z -= moveStep;
            }

            if (delta != Vector3.zero)
            {
                bool isStagedPart = (PartStagingController.Instance != null && 
                                     PartStagingController.Instance.CurrentlyStagedPart != null && 
                                     currentTarget == PartStagingController.Instance.CurrentlyStagedPart.transform);

                if (isStagedPart)
                {
                    PartStagingController.Instance.NudgePosition(delta);
                }
                else
                {
                    currentTarget.localPosition += delta;
                }
                LogCurrentTransform($"Nudged by {delta}");
            }
        }

        private void HandleSaveInput()
        {
            if (Keyboard.current.pKey.wasPressedThisFrame)
            {
                SaveCurrentOffset();
            }
        }

        /// <summary>
        /// Logs the exact calibrated localPosition and localEulerAngles to Console with a copy-pasteable snippet.
        /// </summary>
        public void SaveCurrentOffset()
        {
            if (currentTarget == null)
            {
                Debug.LogWarning($"[PartAdjuster] Cannot save: No part currently targeted for {activeCategory}.");
                return;
            }

            string logMsg = $"[PartAdjuster] === CALIBRATED DEFAULT COORDINATES FOR {activeCategory} ({currentTarget.name}) ===\n" +
                            $"Parent: {currentTarget.parent?.name}\n" +
                            $"localPosition = new Vector3({currentTarget.localPosition.x:F4}f, {currentTarget.localPosition.y:F4}f, {currentTarget.localPosition.z:F4}f);\n" +
                            $"localEulerAngles = new Vector3({currentTarget.localEulerAngles.x:F2}f, {currentTarget.localEulerAngles.y:F2}f, {currentTarget.localEulerAngles.z:F2}f);\n" +
                            $"localScale = new Vector3({currentTarget.localScale.x:F4}f, {currentTarget.localScale.y:F4}f, {currentTarget.localScale.z:F4}f);\n" +
                            $"worldPosition = new Vector3({currentTarget.position.x:F4}f, {currentTarget.position.y:F4}f, {currentTarget.position.z:F4}f);";

            Debug.Log(logMsg);
            UI.FeedbackToastUI.Show($"Saved {activeCategory} Offsets to Console!", false);
        }

        private void LogCurrentTransform(string action)
        {
            Debug.Log($"[PartAdjuster] {action} on {activeCategory} -> localPos: {currentTarget.localPosition:F3}, localRot: {currentTarget.localEulerAngles:F1}");
        }

        private void OnGUI()
        {
            if (!showHudHint) return;

            // Hide manual adjuster overlay while a part is actively being staged
            if (PartStagingController.Instance != null && PartStagingController.Instance.CurrentlyStagedPart != null)
            {
                return;
            }

            // Draw HUD hint overlay at bottom-center of screen, elevated above StagingActionBar
            int boxWidth = 620;
            int boxHeight = 78;
            int x = (Screen.width - boxWidth) / 2;
            int y = Screen.height - boxHeight - 110; // PosY = 110 so they never stack on top of each other

            GUI.color = new Color(0.10f, 0.12f, 0.16f, 0.94f);
            GUI.Box(new Rect(x, y, boxWidth, boxHeight), GUIContent.none);
            GUI.color = Color.white;

            var titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.2f, 0.85f, 1f) }
            };

            var bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.9f, 0.9f, 0.95f) }
            };

            string targetName = currentTarget != null ? currentTarget.name : "(None / Press TAB)";
            GUI.Label(new Rect(x, y + 5, boxWidth, 20), $"🛠️ PART MANUAL ADJUSTER | Active Target: [{activeCategory}] (Press TAB to switch)", titleStyle);
            GUI.Label(new Rect(x, y + 25, boxWidth, 20), "Controls: [R/T/F] Rotate 90° | [Arrows / IJKL] Nudge X/Y | [U/O] Depth | [P] Save Offset", bodyStyle);
            GUI.Label(new Rect(x, y + 45, boxWidth, 20), $"Target: {targetName} | Pos: {(currentTarget != null ? currentTarget.localPosition.ToString("F3") : "--")} | Rot: {(currentTarget != null ? currentTarget.localEulerAngles.ToString("F0") : "--")}", bodyStyle);
        }
    }

    /// <summary>
    /// Backwards compatibility facade for MotherboardManualAdjuster.
    /// </summary>
    public class MotherboardManualAdjuster : MonoBehaviour
    {
        public static MotherboardManualAdjuster Instance => PartManualAdjuster.LegacyInstance;
        public Transform CurrentMotherboard => PartManualAdjuster.Instance?.CurrentTarget;
        public bool IsAdjusting => PartManualAdjuster.Instance != null && PartManualAdjuster.Instance.IsAdjusting;

        public void SetTarget(Transform t) => PartManualAdjuster.Instance?.SetTarget(t, PCPartCategory.Motherboard);
        public void ClearTarget() => PartManualAdjuster.Instance?.ClearTarget();
        public void SaveCurrentOffset() => PartManualAdjuster.Instance?.SaveCurrentOffset();
    }
}

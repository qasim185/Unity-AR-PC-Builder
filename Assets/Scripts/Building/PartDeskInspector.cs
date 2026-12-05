using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Building
{
    /// <summary>
    /// Enables interactive 3D inspection on desk preview models:
    /// - Mouse left-click drag to freely rotate and inspect from all angles.
    /// - Q/E and A/D keys for smooth horizontal turntable rotation (W/S for vertical pitch).
    /// - Subtle floating idle hover (sine-wave vertical bobbing ~0.008-0.01m).
    /// - Stops and restores transform when installation begins.
    /// </summary>
    public class PartDeskInspector : MonoBehaviour
    {
        [Header("Inspection Settings")]
        [SerializeField] private float mouseSensitivity = 2.5f;
        [SerializeField] private float keyboardSpeed = 100f;
        [SerializeField] private float smoothTime = 14f;

        [Header("Floating Idle Hover")]
        [SerializeField] private bool enableHover = true;
        [SerializeField] private float bobAmplitude = 0.008f;
        [SerializeField] private float bobFrequency = 2.4f;

        [Header("Runtime State")]
        [SerializeField] private bool isInspecting = true;
        [SerializeField] private bool isDragging = false;
        [SerializeField] private Vector3 baseLocalPosition;
        [SerializeField] private float currentYaw;
        [SerializeField] private float currentPitch;
        [SerializeField] private float targetYaw;
        [SerializeField] private float targetPitch;

        public bool IsInspecting => isInspecting;
        public Vector3 BaseLocalPosition => baseLocalPosition;

        private void Awake()
        {
            baseLocalPosition = transform.localPosition;
            Vector3 euler = transform.localEulerAngles;
            currentYaw = euler.y;
            targetYaw = euler.y;
            currentPitch = euler.x;
            targetPitch = euler.x;
        }

        public void Initialize(Vector3 spawnBaseLocalPos)
        {
            baseLocalPosition = spawnBaseLocalPos;
            Vector3 euler = transform.localEulerAngles;
            currentYaw = euler.y;
            targetYaw = euler.y;
            currentPitch = euler.x;
            targetPitch = euler.x;
            isInspecting = true;
            isDragging = false;
            enabled = true;
        }

        public static bool IsAnyPartDragging { get; private set; }

        public void StopInspection()
        {
            isInspecting = false;
            isDragging = false;
            IsAnyPartDragging = false;
            enabled = false;
        }

        private void OnDisable()
        {
            isDragging = false;
            IsAnyPartDragging = false;
        }

        private void Update()
        {
            if (!isInspecting) return;

            HandleMouseDrag();
            HandleKeyboardInput();
            ApplyRotation();
            ApplyHoverBobbing();
        }

        private void HandleMouseDrag()
        {
            // Cancel single-finger part rotation when 2 fingers pinch to zoom the camera
            if (Core.UnifiedPointerInput.GetActiveTouchCount() >= 2)
            {
                isDragging = false;
                IsAnyPartDragging = false;
                return;
            }

            if (!Core.UnifiedPointerInput.GetPrimaryPointer(
                out Vector2 pos,
                out Vector2 delta,
                out bool wasPressedThisFrame,
                out bool isHeld,
                out _,
                out _))
            {
                isDragging = false;
                IsAnyPartDragging = false;
                return;
            }

            if (wasPressedThisFrame)
            {
                // Only begin dragging if pointer is not over a UI element
                if (!Core.UnifiedPointerInput.IsScreenPointOverUI(pos))
                {
                    isDragging = true;
                }
            }
            else if (!isHeld)
            {
                isDragging = false;
            }

            IsAnyPartDragging = isDragging;

            if (isDragging)
            {
                targetYaw -= delta.x * mouseSensitivity * 0.1f;
                targetPitch += delta.y * mouseSensitivity * 0.1f;
                targetPitch = Mathf.Clamp(targetPitch, -60f, 60f);
            }
        }

        private void HandleKeyboardInput()
        {
            if (Keyboard.current == null) return;

            float rotH = 0f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.qKey.isPressed || Keyboard.current.leftArrowKey.isPressed)
            {
                rotH -= 1f;
            }
            if (Keyboard.current.dKey.isPressed || Keyboard.current.eKey.isPressed || Keyboard.current.rightArrowKey.isPressed)
            {
                rotH += 1f;
            }

            if (rotH != 0f)
            {
                targetYaw += rotH * keyboardSpeed * Time.deltaTime;
            }

            float rotV = 0f;
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed)
            {
                rotV += 1f;
            }
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed)
            {
                rotV -= 1f;
            }

            if (rotV != 0f)
            {
                targetPitch += rotV * keyboardSpeed * Time.deltaTime;
                targetPitch = Mathf.Clamp(targetPitch, -60f, 60f);
            }
        }

        private void ApplyRotation()
        {
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, Time.deltaTime * smoothTime);
            currentPitch = Mathf.Lerp(currentPitch, targetPitch, Time.deltaTime * smoothTime);
            transform.localRotation = Quaternion.Euler(currentPitch, currentYaw, 0f);
        }

        private void ApplyHoverBobbing()
        {
            if (!enableHover || !isInspecting) return;

            // Small sine-wave vertical bobbing (~0.008m)
            float bobOffset = Mathf.Sin(Time.time * bobFrequency) * bobAmplitude;
            transform.localPosition = baseLocalPosition + new Vector3(0f, bobOffset, 0f);
        }
    }
}

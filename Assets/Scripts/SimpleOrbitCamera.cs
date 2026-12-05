using UnityEngine;
using UnityEngine.InputSystem;
using Core;

public class SimpleOrbitCamera : MonoBehaviour
{
    [Header("Target & Framing")]
    public Transform target;          // Active PC Casing (auto-resolved if null/inactive)
    public float distance = 1.15f;    // Orbit distance in meters
    public float minDistance = 0.35f;
    public float maxDistance = 4.5f;

    [Header("Mouse & Touch Controls")]
    public float sensitivity = 0.25f;      // Degrees per pixel
    public float zoomSpeed = 0.14f;        // Meters per scroll notch
    public float pinchZoomSpeed = 0.0032f; // Meters per pinch pixel
    public float panSpeed = 0.0012f;       // Meters per pixel
    public float minY = -25f, maxY = 80f;

    private float yaw;
    private float pitch;
    private Vector3 panOffset = Vector3.zero;

    private bool isOrbitingPrimary = false;
    private bool isOrbitingRight = false;
    private bool isPanning = false;
    private bool primaryDragConfirmed = false;
    private bool wasTwoFingerPinching = false;
    private Vector2 primaryPressPos;
    private Vector2 lastPrimaryPos;
    private bool hasLastPrimaryPos = false;

    void Start()
    {
        ResolveTarget();
        Vector3 focus = GetFocusPoint();
        Vector3 toCam = transform.position - focus;
        if (toCam.sqrMagnitude > 0.0001f)
        {
            distance = Mathf.Clamp(toCam.magnitude, minDistance, maxDistance);
            Vector3 dir = -toCam.normalized;
            yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg, minY, maxY);
        }
        else
        {
            Vector3 angles = transform.eulerAngles;
            yaw = angles.y;
            pitch = angles.x > 180f ? angles.x - 360f : angles.x;
            pitch = Mathf.Clamp(pitch, minY, maxY);
        }

        // Guard against excessively high legacy serialized sensitivity values
        if (sensitivity > 0.8f)
        {
            sensitivity = 0.25f;
        }
    }

    private void ResolveTarget()
    {
        if (target == null || !target.gameObject.activeInHierarchy)
        {
            var activeCasing = Building.CasingManager.GetActiveCasingOrFallback();
            if (activeCasing != null)
            {
                target = activeCasing.transform;
            }
        }
    }

    private Vector3 GetFocusPoint()
    {
        Vector3 baseCenter = target != null ? target.position : new Vector3(-0.01f, 0.70f, 0f);
        return baseCenter + panOffset;
    }

    void LateUpdate()
    {
        ResolveTarget();

        // 1. Two-finger touch gestures (Pinch to Zoom In/Out + Two-Finger Pan)
        if (UnifiedPointerInput.GetTwoFingerPinchAndPan(out float pinchDeltaPx, out Vector2 twoFingerPanPx))
        {
            // Cancel single-finger orbit cleanly while pinching
            isOrbitingPrimary = false;
            primaryDragConfirmed = false;
            wasTwoFingerPinching = true;

            if (Mathf.Abs(pinchDeltaPx) > 0.01f)
            {
                // Spread fingers apart (pinchDeltaPx > 0) => zoom in (decrease distance)
                distance -= pinchDeltaPx * pinchZoomSpeed * Mathf.Max(0.6f, distance * 0.8f);
                distance = Mathf.Clamp(distance, minDistance, maxDistance);
            }

            if (twoFingerPanPx.sqrMagnitude > 0.01f)
            {
                Vector3 right = transform.right;
                Vector3 up = transform.up;
                panOffset -= (right * twoFingerPanPx.x + up * twoFingerPanPx.y) * (panSpeed * 0.85f) * distance;
                panOffset = Vector3.ClampMagnitude(panOffset, 0.45f);
            }

            ApplyTransform();
            return;
        }

        // Wait until fingers lift completely after a 2-finger pinch so lifting 1 finger doesn't jump-orbit
        if (wasTwoFingerPinching)
        {
            if (UnifiedPointerInput.GetActiveTouchCount() == 0)
            {
                wasTwoFingerPinching = false;
                hasLastPrimaryPos = false;
            }
            ApplyTransform();
            return;
        }

        // 2. Primary Pointer (1-Finger Touch OR Left-Mouse)
        if (UnifiedPointerInput.GetPrimaryPointer(
            out Vector2 pointerPos,
            out Vector2 delta,
            out bool primaryDown,
            out bool primaryHeld,
            out _,
            out bool isTouch))
        {
            if (delta.sqrMagnitude < 0.0001f && hasLastPrimaryPos && primaryHeld)
            {
                delta = pointerPos - lastPrimaryPos;
            }
            lastPrimaryPos = pointerPos;
            hasLastPrimaryPos = primaryHeld;

            bool overUI = UnifiedPointerInput.IsScreenPointOverUI(pointerPos);

            // If user is currently dragging/rotating a staged part on the desk, let PartDeskInspector own the drag
            if (Building.PartDeskInspector.IsAnyPartDragging)
            {
                isOrbitingPrimary = false;
                primaryDragConfirmed = false;
            }
            else
            {
                if (primaryDown && !overUI)
                {
                    isOrbitingPrimary = true;
                    primaryDragConfirmed = false;
                    primaryPressPos = pointerPos;
                }
                if (!primaryHeld)
                {
                    isOrbitingPrimary = false;
                    primaryDragConfirmed = false;
                }

                float dragThresholdSq = isTouch ? 36f : 16f;
                if (isOrbitingPrimary && !primaryDragConfirmed && (pointerPos - primaryPressPos).sqrMagnitude > dragThresholdSq)
                {
                    primaryDragConfirmed = true;
                }

                if (primaryDragConfirmed)
                {
                    float touchScale = isTouch ? 1.15f : 1.0f;
                    yaw += delta.x * sensitivity * touchScale;
                    pitch -= delta.y * sensitivity * touchScale;
                    pitch = Mathf.Clamp(pitch, minY, maxY);
                }
            }
        }
        else
        {
            isOrbitingPrimary = false;
            primaryDragConfirmed = false;
            hasLastPrimaryPos = false;
        }

        // 3. Desktop Mouse-only extras (Right-Mouse Orbit, Middle-Mouse Pan, Scroll Wheel Zoom)
        var mouse = Mouse.current;
        if (mouse != null)
        {
            Vector2 mPos = mouse.position.ReadValue();
            Vector2 mDelta = mouse.delta.ReadValue();
            bool overUI = UnifiedPointerInput.IsScreenPointOverUI(mPos);

            if (mouse.rightButton.wasPressedThisFrame && !overUI) isOrbitingRight = true;
            if (!mouse.rightButton.isPressed) isOrbitingRight = false;

            if (mouse.middleButton.wasPressedThisFrame && !overUI) isPanning = true;
            if (!mouse.middleButton.isPressed) isPanning = false;

            if (isOrbitingRight)
            {
                yaw += mDelta.x * sensitivity;
                pitch -= mDelta.y * sensitivity;
                pitch = Mathf.Clamp(pitch, minY, maxY);
            }

            if (isPanning)
            {
                Vector3 right = transform.right;
                Vector3 up = transform.up;
                panOffset -= (right * mDelta.x + up * mDelta.y) * panSpeed * distance;
                panOffset = Vector3.ClampMagnitude(panOffset, 0.45f);
            }

            float rawScroll = mouse.scroll.ReadValue().y;
            float scrollNotches = Mathf.Abs(rawScroll) > 10f ? rawScroll / 120f : rawScroll;
            if (!overUI && Mathf.Abs(scrollNotches) > 0.001f)
            {
                distance -= scrollNotches * zoomSpeed;
                distance = Mathf.Clamp(distance, minDistance, maxDistance);
            }
        }

        ApplyTransform();
    }

    private void ApplyTransform()
    {
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 focus = GetFocusPoint();
        transform.position = focus + rotation * new Vector3(0f, 0f, -distance);
        transform.LookAt(focus);
    }
}

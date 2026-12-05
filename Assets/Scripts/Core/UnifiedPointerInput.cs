using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Core
{
    /// <summary>
    /// Unified Pointer & Multi-Touch input helper using ONLY Unity's New Input System (zero UnityEngine.Input calls).
    /// Supports 1-finger tap/drag, 2-finger pinch-to-zoom, 2-finger pan, and accurate EventSystem UI hit testing on both PC and Android.
    /// </summary>
    public static class UnifiedPointerInput
    {
        private static readonly List<TouchControl> _activeTouches = new List<TouchControl>(4);
        private static readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(8);

        private static bool _wasPinching;
        private static float _lastPinchDistance;
        private static Vector2 _lastTwoFingerCenter;
        private static int _lastPinchFrame = -1;
        private static float _cachedPinchDelta;
        private static Vector2 _cachedTwoFingerPan;

        public static int GetActiveTouchCount()
        {
            RefreshActiveTouches();
            return _activeTouches.Count;
        }

        private static void RefreshActiveTouches()
        {
            _activeTouches.Clear();
            var ts = Touchscreen.current;
            if (ts == null) return;

            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                var phase = t.phase.ReadValue();
                if (t.press.isPressed ||
                    phase == UnityEngine.InputSystem.TouchPhase.Began ||
                    phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                    phase == UnityEngine.InputSystem.TouchPhase.Stationary)
                {
                    _activeTouches.Add(t);
                }
            }
        }

        /// <summary>
        /// Accurate UI hit-test that works identically for Mouse and Touch under the New Input System.
        /// </summary>
        public static bool IsScreenPointOverUI(Vector2 screenPos)
        {
            if (EventSystem.current == null) return false;

            var eventData = new PointerEventData(EventSystem.current) { position = screenPos };
            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(eventData, _uiRaycastResults);
            return _uiRaycastResults.Count > 0;
        }

        /// <summary>
        /// Reads primary pointer state (Touchscreen primaryTouch if active/pressed/released, otherwise Mouse).
        /// </summary>
        public static bool GetPrimaryPointer(
            out Vector2 position,
            out Vector2 delta,
            out bool wasPressed,
            out bool isHeld,
            out bool wasReleased,
            out bool isTouch)
        {
            var ts = Touchscreen.current;
            if (ts != null)
            {
                var pt = ts.primaryTouch;
                bool pDown = pt.press.wasPressedThisFrame;
                bool pHeld = pt.press.isPressed;
                bool pUp = pt.press.wasReleasedThisFrame;

                if (pDown || pHeld || pUp)
                {
                    position = pt.position.ReadValue();
                    delta = pt.delta.ReadValue();
                    wasPressed = pDown;
                    isHeld = pHeld;
                    wasReleased = pUp;
                    isTouch = true;
                    return true;
                }
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                position = mouse.position.ReadValue();
                delta = mouse.delta.ReadValue();
                wasPressed = mouse.leftButton.wasPressedThisFrame;
                isHeld = mouse.leftButton.isPressed;
                wasReleased = mouse.leftButton.wasReleasedThisFrame;
                isTouch = false;
                return true;
            }

            position = Vector2.zero;
            delta = Vector2.zero;
            wasPressed = false;
            isHeld = false;
            wasReleased = false;
            isTouch = false;
            return false;
        }

        /// <summary>
        /// Returns true on the exact frame a single-finger tap or left-mouse click begins outside any UI element.
        /// </summary>
        public static bool WasPrimaryPressedOutsideUI(out Vector2 screenPos)
        {
            if (GetPrimaryPointer(out screenPos, out _, out bool down, out _, out _, out bool isTouch) && down)
            {
                if (isTouch && GetActiveTouchCount() >= 2) return false;
                if (!IsScreenPointOverUI(screenPos)) return true;
            }
            screenPos = Vector2.zero;
            return false;
        }

        /// <summary>
        /// Computes 2-finger pinch zoom delta in pixels (positive = spread / zoom in, negative = pinch / zoom out)
        /// and 2-finger midpoint pan delta in pixels. Safe to call multiple times per frame.
        /// </summary>
        public static bool GetTwoFingerPinchAndPan(out float pinchDeltaPixels, out Vector2 panDeltaPixels)
        {
            if (_lastPinchFrame == Time.frameCount)
            {
                pinchDeltaPixels = _cachedPinchDelta;
                panDeltaPixels = _cachedTwoFingerPan;
                return _wasPinching;
            }
            _lastPinchFrame = Time.frameCount;

            RefreshActiveTouches();
            if (_activeTouches.Count >= 2)
            {
                Vector2 p0 = _activeTouches[0].position.ReadValue();
                Vector2 p1 = _activeTouches[1].position.ReadValue();
                float dist = Vector2.Distance(p0, p1);
                Vector2 center = (p0 + p1) * 0.5f;

                if (_wasPinching)
                {
                    _cachedPinchDelta = dist - _lastPinchDistance;
                    _cachedTwoFingerPan = center - _lastTwoFingerCenter;
                }
                else
                {
                    _cachedPinchDelta = 0f;
                    _cachedTwoFingerPan = Vector2.zero;
                    _wasPinching = true;
                }

                _lastPinchDistance = dist;
                _lastTwoFingerCenter = center;
                pinchDeltaPixels = _cachedPinchDelta;
                panDeltaPixels = _cachedTwoFingerPan;
                return true;
            }

            _wasPinching = false;
            _cachedPinchDelta = 0f;
            _cachedTwoFingerPan = Vector2.zero;
            pinchDeltaPixels = 0f;
            panDeltaPixels = Vector2.zero;
            return false;
        }
    }
}

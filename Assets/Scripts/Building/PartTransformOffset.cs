using UnityEngine;

namespace Building
{
    /// <summary>
    /// Stores individual transform alignment offsets (position, rotation, scale)
    /// to ensure components snap correctly, right-side up and properly oriented inside the chassis.
    /// </summary>
    [DisallowMultipleComponent]
    public class PartTransformOffset : MonoBehaviour
    {
        [Header("Local Transform Calibration")]
        [Tooltip("Local position offset relative to the target mount slot")]
        public Vector3 positionOffset = Vector3.zero;

        [Tooltip("Local rotation offset (Euler angles) relative to the target mount slot")]
        public Vector3 rotationOffset = Vector3.zero;

        [Tooltip("Local scale multiplier applied to the component on installation")]
        public Vector3 scaleMultiplier = Vector3.one;
    }
}

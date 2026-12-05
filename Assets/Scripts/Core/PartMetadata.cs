using UnityEngine;

namespace Core
{
    /// <summary>
    /// Holds component metadata such as display name, category, socket type, and wattage.
    /// </summary>
    public class PartMetadata : MonoBehaviour
    {
        [Header("Part Identity")]
        public string partName;
        public PCPartCategory category;

        [Header("Compatibility Specs")]
        public string socket;
        public int wattage;
        public string specs;
    }
}

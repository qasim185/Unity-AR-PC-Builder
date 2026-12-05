using UnityEngine;

namespace Knowledge
{
    /// <summary>
    /// Stores educational metadata for an inspectable PC hardware component in Knowledge View.
    /// </summary>
    public class KnowledgePartData : MonoBehaviour
    {
        [Header("Part Identity")]
        public string partName;
        public string category;

        [Header("Educational Details")]
        [TextArea(2, 4)]
        public string whatItDoes;

        [TextArea(2, 4)]
        public string compatibilityInfo;

        [Header("Voice Narration (Optional Neural Clip)")]
        public AudioClip voiceClip;

        /// <summary>
        /// Computes the combined world-space bounds of this part (MeshRenderer first, then Collider fallback for dedicated zone hitboxes).
        /// </summary>
        public Bounds GetWorldBounds()
        {
            var ownMr = GetComponent<MeshRenderer>();
            if (ownMr != null)
            {
                return ownMr.bounds;
            }

            var renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    b.Encapsulate(renderers[i].bounds);
                }
                return b;
            }

            var col = GetComponent<Collider>();
            if (col != null)
            {
                return col.bounds;
            }

            return new Bounds(transform.position, Vector3.one * 0.25f);
        }
    }
}

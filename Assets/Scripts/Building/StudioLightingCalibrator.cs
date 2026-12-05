using UnityEngine;

namespace Building
{
    /// <summary>
    /// Calibrates glTF PBR materials on the PC casing and installed components at runtime so:
    /// 1) Matte black PC casings (imported as 0,0,0 albedo + 0.8 metallic) render as realistic dark powder-coated steel instead of pitch black.
    /// 2) Overly metallic/mirror GPU & motherboard materials (metallic=1.0, low roughness) render as crisp satin metal with zero blinding glare.
    /// </summary>
    public class StudioLightingCalibrator : MonoBehaviour
    {
        [Header("Casing Powder-Coat Calibration")]
        [SerializeField] private Color minCasingAlbedo = new Color(0.11f, 0.12f, 0.14f, 1f);
        [SerializeField] private float maxCasingMetallic = 0.28f;
        [SerializeField] private float minCasingRoughness = 0.58f;

        [Header("Hardware Anti-Glare Calibration")]
        [SerializeField] private float maxHardwareMetallic = 0.45f;
        [SerializeField] private float minHardwareRoughness = 0.45f;

        private static readonly int BaseColorFactorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MetallicFactorId = Shader.PropertyToID("metallicFactor");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int RoughnessFactorId = Shader.PropertyToID("roughnessFactor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private void Start()
        {
            CalibrateAll();
        }

        public void CalibrateAll()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var rend in renderers)
            {
                if (rend == null) continue;
                string lowerName = rend.gameObject.name.ToLowerInvariant();
                if (lowerName.Contains("glass")) continue; // Keep tempered glass transparent/glossy

                bool isCasingMesh = lowerName.Contains("casing") || rend.transform.parent == transform;
                var mats = Application.isPlaying ? rend.materials : rend.sharedMaterials;

                foreach (var mat in mats)
                {
                    if (mat == null) continue;
                    CalibrateMaterial(mat, isCasingMesh);
                }
            }
        }

        private void CalibrateMaterial(Material mat, bool isCasing)
        {
            // 1. Lift pure-black Vantablack casing albedo to realistic dark gunmetal
            if (isCasing)
            {
                if (mat.HasProperty(BaseColorFactorId))
                {
                    Color c = mat.GetColor(BaseColorFactorId);
                    if (c.r < 0.06f && c.g < 0.06f && c.b < 0.06f)
                    {
                        mat.SetColor(BaseColorFactorId, new Color(minCasingAlbedo.r, minCasingAlbedo.g, minCasingAlbedo.b, c.a));
                    }
                }
                else if (mat.HasProperty(BaseColorId))
                {
                    Color c = mat.GetColor(BaseColorId);
                    if (c.r < 0.06f && c.g < 0.06f && c.b < 0.06f)
                    {
                        mat.SetColor(BaseColorId, new Color(minCasingAlbedo.r, minCasingAlbedo.g, minCasingAlbedo.b, c.a));
                    }
                }
            }

            // 2. Cap extreme metallicFactor (1.0 metallic kills diffuse lighting and causes pitch-black PCBs + harsh glare)
            float maxMet = isCasing ? maxCasingMetallic : maxHardwareMetallic;
            if (mat.HasProperty(MetallicFactorId) && mat.GetFloat(MetallicFactorId) > maxMet)
            {
                mat.SetFloat(MetallicFactorId, maxMet);
            }
            if (mat.HasProperty(MetallicId) && mat.GetFloat(MetallicId) > maxMet)
            {
                mat.SetFloat(MetallicId, maxMet);
            }

            // 3. Enforce satin minimum roughness / cap mirror smoothness to eliminate blinding GPU glare
            float minRough = isCasing ? minCasingRoughness : minHardwareRoughness;
            if (mat.HasProperty(RoughnessFactorId) && mat.GetFloat(RoughnessFactorId) < minRough)
            {
                mat.SetFloat(RoughnessFactorId, minRough);
            }
            if (mat.HasProperty(SmoothnessId) && mat.GetFloat(SmoothnessId) > (1f - minRough))
            {
                mat.SetFloat(SmoothnessId, 1f - minRough);
            }
        }
    }
}

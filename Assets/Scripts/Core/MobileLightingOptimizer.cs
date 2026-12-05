using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Core
{
    /// <summary>
    /// Optimizes scene lighting, studio reflections, post-processing, and glTF PBR materials
    /// so PC parts stay bright, crisp, and clearly visible on Android / mobile GPUs
    /// without adding extra moving lights that cause per-object light popping/flickering.
    /// </summary>
    public class MobileLightingOptimizer : MonoBehaviour
    {
        private static MobileLightingOptimizer _instance;
        private static Cubemap _studioCubemap;

        private readonly HashSet<Material> _processedMaterials = new HashSet<Material>();
        private float _nextMaterialScanTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("MobileLightingOptimizer");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<MobileLightingOptimizer>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyForCurrentScene();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _processedMaterials.Clear();
            ApplyForCurrentScene();
        }

        private void Update()
        {
            if (!Application.isMobilePlatform) return;
            if (Time.unscaledTime >= _nextMaterialScanTime)
            {
                _nextMaterialScanTime = Time.unscaledTime + 1.0f;
                SoftenHarshMobileMaterials();
            }
        }

        private void ApplyForCurrentScene()
        {
            // 1. Install a bright studio softbox reflection cubemap so metallic glTF materials
            //    always reflect clean neutral studio lighting instead of black void on mobile GPUs.
            EnsureStudioReflectionCubemap();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = _studioCubemap;
            RenderSettings.reflectionIntensity = Application.isMobilePlatform ? 1.35f : 1.05f;

            // 2. Balanced bright Trilight ambient so dark casings & interior PCBs remain clearly readable
            RenderSettings.ambientMode = AmbientMode.Trilight;
            if (Application.isMobilePlatform)
            {
                RenderSettings.ambientSkyColor = new Color(0.92f, 0.95f, 1.0f, 1f);
                RenderSettings.ambientEquatorColor = new Color(0.78f, 0.82f, 0.88f, 1f);
                RenderSettings.ambientGroundColor = new Color(0.56f, 0.59f, 0.65f, 1f);
                RenderSettings.ambientIntensity = 1.55f;
            }
            else
            {
                RenderSettings.ambientSkyColor = new Color(0.72f, 0.78f, 0.88f, 1f);
                RenderSettings.ambientEquatorColor = new Color(0.54f, 0.58f, 0.65f, 1f);
                RenderSettings.ambientGroundColor = new Color(0.36f, 0.39f, 0.44f, 1f);
                RenderSettings.ambientIntensity = 1.25f;
            }
            DynamicGI.UpdateEnvironment();

            if (Application.isMobilePlatform)
            {
                DisableUnbakedRealtimeProbesOnMobile();
                StabilizeMobileCameraAndLights();
                TuneMobileVolumes();
                SoftenHarshMobileMaterials();
                _nextMaterialScanTime = Time.unscaledTime + 0.75f;
            }
        }

        private static void DisableUnbakedRealtimeProbesOnMobile()
        {
            // Mobile QualitySettings disables realtimeReflectionProbes, so Realtime ReflectionProbes
            // render empty black and override RenderSettings.customReflectionTexture inside their box!
            var probes = FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude);
            foreach (var p in probes)
            {
                if (p != null && p.mode == ReflectionProbeMode.Realtime)
                {
                    p.enabled = false;
                }
            }
        }

        private static void StabilizeMobileCameraAndLights()
        {
            // Ensure high depth-buffer precision on mobile to prevent Z-fighting / part flickering
            Camera cam = Camera.main;
            if (cam != null)
            {
                if (cam.nearClipPlane < 0.08f) cam.nearClipPlane = 0.08f;
                if (cam.farClipPlane > 100f) cam.farClipPlane = 80f;

                var urpData = cam.GetComponent<UniversalAdditionalCameraData>();
                if (urpData != null && urpData.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing)
                {
                    urpData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                }
            }

            // Boost existing static directional & interior lights on mobile so dark interiors stay bright
            var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            foreach (var l in lights)
            {
                if (l == null) continue;
                if (l.type == LightType.Directional && l.intensity < 1.8f)
                {
                    l.intensity = Mathf.Min(2.4f, l.intensity * 1.35f);
                }
            }
        }

        private static void EnsureStudioReflectionCubemap()
        {
            if (_studioCubemap != null) return;

            const int size = 32;
            _studioCubemap = new Cubemap(size, TextureFormat.RGBA32, false)
            {
                name = "RuntimeStudioSoftboxCubemap",
                wrapMode = TextureWrapMode.Clamp
            };

            Color[] pixels = new Color[size * size];
            for (int f = 0; f < 6; f++)
            {
                CubemapFace face = (CubemapFace)f;
                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) / size;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size;
                        Color c;
                        if (face == CubemapFace.PositiveY)
                        {
                            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                            c = Color.Lerp(new Color(0.98f, 0.99f, 1.0f, 1f), new Color(0.72f, 0.77f, 0.86f, 1f), Mathf.Clamp01(d * 1.5f));
                        }
                        else if (face == CubemapFace.NegativeY)
                        {
                            c = new Color(0.48f, 0.51f, 0.56f, 1f);
                        }
                        else
                        {
                            Color top = new Color(0.84f, 0.88f, 0.95f, 1f);
                            Color bot = new Color(0.50f, 0.54f, 0.60f, 1f);
                            c = Color.Lerp(top, bot, v);
                            if (u > 0.22f && u < 0.78f && v > 0.12f && v < 0.58f)
                            {
                                c = Color.Lerp(c, new Color(0.95f, 0.97f, 1.0f, 1f), 0.38f);
                            }
                        }
                        pixels[y * size + x] = c;
                    }
                }
                _studioCubemap.SetPixels(pixels, face);
            }
            _studioCubemap.Apply(false, true);
        }

        private static void TuneMobileVolumes()
        {
            var volumes = FindObjectsByType<Volume>(FindObjectsInactive.Include);
            foreach (var vol in volumes)
            {
                if (vol == null || vol.profile == null) continue;
                if (vol.profile.TryGet<Vignette>(out var vignette))
                {
                    vignette.intensity.Override(0.04f);
                }
                if (vol.profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.intensity.Override(0.08f);
                    bloom.threshold.Override(1.40f);
                }
            }
        }

        private void SoftenHarshMobileMaterials()
        {
            var renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null) continue;

                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (_processedMaterials.Contains(m)) continue;
                    _processedMaterials.Add(m);

                    // Skip transparent glass materials so side glass stays clear
                    if (m.renderQueue >= 2900) continue;

                    if (m.HasProperty("_Smoothness"))
                    {
                        float s = m.GetFloat("_Smoothness");
                        if (s > 0.60f) m.SetFloat("_Smoothness", 0.54f);
                    }
                    if (m.HasProperty("roughnessFactor"))
                    {
                        float rf = m.GetFloat("roughnessFactor");
                        if (rf < 0.42f) m.SetFloat("roughnessFactor", 0.46f);
                    }
                    if (m.HasProperty("_Metallic"))
                    {
                        float met = m.GetFloat("_Metallic");
                        if (met > 0.65f) m.SetFloat("_Metallic", 0.52f);
                    }
                    if (m.HasProperty("metallicFactor"))
                    {
                        float mf = m.GetFloat("metallicFactor");
                        if (mf > 0.65f) m.SetFloat("metallicFactor", 0.52f);
                    }
                    if (m.HasProperty("_BaseColor"))
                    {
                        Color bc = m.GetColor("_BaseColor");
                        float lum = bc.r * 0.299f + bc.g * 0.587f + bc.b * 0.114f;
                        if (lum < 0.09f && bc.a > 0.9f)
                        {
                            m.SetColor("_BaseColor", new Color(
                                Mathf.Max(bc.r, 0.11f),
                                Mathf.Max(bc.g, 0.12f),
                                Mathf.Max(bc.b, 0.14f),
                                bc.a));
                        }
                    }
                    else if (m.HasProperty("baseColorFactor"))
                    {
                        Color bc = m.GetColor("baseColorFactor");
                        float lum = bc.r * 0.299f + bc.g * 0.587f + bc.b * 0.114f;
                        if (lum < 0.09f && bc.a > 0.9f)
                        {
                            m.SetColor("baseColorFactor", new Color(
                                Mathf.Max(bc.r, 0.11f),
                                Mathf.Max(bc.g, 0.12f),
                                Mathf.Max(bc.b, 0.14f),
                                bc.a));
                        }
                    }
                }
            }
        }
    }
}

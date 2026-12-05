using System;
using System.Collections.Generic;
using UnityEngine;

namespace Building
{
    /// <summary>
    /// Controls dynamic emissive chassis lighting and interior point lights for the PC build.
    /// Smoothly illuminates chassis and installed components on PowerOn and dims to off on PowerOff.
    /// Supports solid accent color (e.g. Cyan #00E5FF) and smooth dynamic RGB color cycling.
    /// </summary>
    public class PCSystemLighting : MonoBehaviour
    {
        private static PCSystemLighting _instance;
        public static PCSystemLighting Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<PCSystemLighting>();
                    if (_instance == null)
                    {
                        var go = new GameObject("PCSystemLighting");
                        _instance = go.AddComponent<PCSystemLighting>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("Lighting Targets")]
        [SerializeField] private List<Light> systemLights = new List<Light>();
        [SerializeField] private List<Renderer> emissiveRenderers = new List<Renderer>();

        [Header("Lighting Configuration")]
        [SerializeField] private Color accentColor = new Color(0.0f, 0.9f, 1.0f, 1.0f); // Cyan #00E5FF
        [SerializeField] private bool useRgbCycle = true;
        [SerializeField] private float rgbCycleSpeed = 0.4f;
        [SerializeField] private float maxLightIntensity = 2.0f;
        [SerializeField] private float transitionSpeed = 3.0f;

        [Header("Runtime State")]
        [SerializeField] private bool isPoweredOn = false;
        [SerializeField] private float currentIntensity = 0f;

        public bool IsPoweredOn => isPoweredOn;
        public Color CurrentAccentColor => accentColor;
        public List<Light> SystemLights => systemLights;
        public List<Renderer> EmissiveRenderers => emissiveRenderers;

        private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");
        private static readonly int EmissiveFactorProp = Shader.PropertyToID("emissiveFactor");

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            InitializeLightingTargets();
        }

        private void Start()
        {
            InitializeLightingTargets();
            ApplyLightingState(0f, Color.black);
        }

        private void Update()
        {
            // Lights only work when system power is strictly on
            bool isSystemPowered = Core.BuildSummaryManager.Instance != null && Core.BuildSummaryManager.Instance.IsPoweredOn;
            bool isLit = isPoweredOn && isSystemPowered;

            if (RGBLightingController.Instance != null)
            {
                if (RGBLightingController.Instance.CurrentMode == RGBMode.StealthOff)
                {
                    ApplyLightingState(0f, Color.black);
                    return;
                }
                if (RGBLightingController.Instance.CurrentMode == RGBMode.StaticColor)
                {
                    useRgbCycle = false;
                    accentColor = RGBLightingController.Instance.CurrentStaticColor;
                }
                else if (RGBLightingController.Instance.CurrentMode == RGBMode.RainbowWave)
                {
                    useRgbCycle = true;
                }
            }

            float targetIntensity = isLit ? maxLightIntensity : 0f;
            currentIntensity = Mathf.MoveTowards(currentIntensity, targetIntensity, transitionSpeed * Time.deltaTime);

            Color activeColor = Color.black;
            if (currentIntensity > 0.001f)
            {
                if (useRgbCycle)
                {
                    float hue = (Time.time * rgbCycleSpeed) % 1.0f;
                    activeColor = Color.HSVToRGB(hue, 0.95f, 1.0f);
                }
                else
                {
                    activeColor = accentColor;
                }
            }

            ApplyLightingState(currentIntensity, activeColor);
        }

        public void PowerOn()
        {
            isPoweredOn = true;
            RefreshEmissiveTargets();
            foreach (var l in systemLights)
            {
                if (l != null) l.gameObject.SetActive(true);
            }
        }

        public void PowerOff()
        {
            isPoweredOn = false;
        }

        public void SetAccentColor(Color color)
        {
            accentColor = color;
            useRgbCycle = false;
        }

        public void SetRgbCycle(bool enabled)
        {
            useRgbCycle = enabled;
        }

        /// <summary>
        /// Locates or creates interior case point lights if none are assigned.
        /// </summary>
        public void InitializeLightingTargets()
        {
            // Remove null references and ensure workspace inspection light is never hijacked
            systemLights.RemoveAll(l => l == null || l.name == "CaseInteriorLight");

            if (systemLights.Count == 0)
            {
                // Look for existing dynamic RGB / boot lights
                var foundLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
                foreach (var l in foundLights)
                {
                    if (l.type == LightType.Point && (l.name.Contains("RGB") || l.name.Contains("BootLight") || l.name.Contains("DynamicLight")))
                    {
                        systemLights.Add(l);
                    }
                }

                // If still none, create an RGB chassis accent point light
                if (systemLights.Count == 0)
                {
                    var lightGo = new GameObject("RGBChassisLight");
                    lightGo.transform.position = new Vector3(0.00f, 0.72f, -0.02f);
                    var pointLight = lightGo.AddComponent<Light>();
                    pointLight.type = LightType.Point;
                    pointLight.range = 0.65f;
                    pointLight.color = accentColor;
                    pointLight.intensity = 0f;
                    pointLight.shadows = LightShadows.None;
                    systemLights.Add(pointLight);

                    // Parent under Casing root or Casing 5 if available
                    var casingRoot = GameObject.Find("Casing");
                    if (casingRoot != null)
                    {
                        lightGo.transform.SetParent(casingRoot.transform, true);
                    }
                }
            }

            RefreshEmissiveTargets();
        }

        /// <summary>
        /// Collects renderers from all currently installed components in the scene.
        /// </summary>
        public void RefreshEmissiveTargets()
        {
            emissiveRenderers.RemoveAll(r => r == null);

            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in slots)
            {
                if (!slot.IsOccupied || slot.InstalledPartTransform == null) continue;

                var rends = slot.InstalledPartTransform.GetComponentsInChildren<Renderer>(true);
                foreach (var r in rends)
                {
                    if (!emissiveRenderers.Contains(r))
                    {
                        emissiveRenderers.Add(r);
                    }
                }
            }
        }

        private void ApplyLightingState(float intensity, Color color)
        {
            // 1. Update point lights
            foreach (var l in systemLights)
            {
                if (l != null)
                {
                    l.intensity = intensity;
                    l.color = color;
                    if (intensity <= 0.001f && !isPoweredOn)
                    {
                        l.gameObject.SetActive(false);
                    }
                    else if (!l.gameObject.activeSelf && isPoweredOn)
                    {
                        l.gameObject.SetActive(true);
                    }
                }
            }

            // 2. Update emissive materials
            float emissiveIntensity = Mathf.Clamp01(intensity / Mathf.Max(0.1f, maxLightIntensity));
            Color hdrColor = color * (emissiveIntensity * 1.8f);

            foreach (var r in emissiveRenderers)
            {
                if (r == null) continue;

                var mats = r.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null) continue;

                    if (emissiveIntensity > 0.01f)
                    {
                        mat.EnableKeyword("_EMISSION");
                        if (mat.HasProperty(EmissionColorProp))
                        {
                            mat.SetColor(EmissionColorProp, hdrColor);
                        }
                        if (mat.HasProperty(EmissiveFactorProp))
                        {
                            mat.SetColor(EmissiveFactorProp, hdrColor);
                        }
                    }
                    else
                    {
                        mat.DisableKeyword("_EMISSION");
                        if (mat.HasProperty(EmissionColorProp))
                        {
                            mat.SetColor(EmissionColorProp, Color.black);
                        }
                        if (mat.HasProperty(EmissiveFactorProp))
                        {
                            mat.SetColor(EmissiveFactorProp, Color.black);
                        }
                    }
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace Building
{
    public enum RGBMode
    {
        RainbowWave,
        Breathing,
        StaticColor,
        StealthOff
    }

    /// <summary>
    /// Interactive RGB Sync Controller:
    /// Registers all emissive materials, component LEDs, and interior chassis lights on installed hardware.
    /// Drives dynamic lighting modes: RainbowWave, Breathing, StaticColor, and StealthOff.
    /// </summary>
    public class RGBLightingController : MonoBehaviour
    {
        private static RGBLightingController _instance;
        public static RGBLightingController Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<RGBLightingController>();
                    if (_instance == null)
                    {
                        var go = new GameObject("RGBLightingController");
                        _instance = go.AddComponent<RGBLightingController>();
                    }
                }
                return _instance;
            }
            private set => _instance = value;
        }

        [Header("RGB Sync Mode")]
        [SerializeField] private RGBMode currentMode = RGBMode.RainbowWave;
        [SerializeField] private Color userSelectedStaticColor = new Color(0.0f, 0.9f, 1.0f, 1.0f); // Cyan default

        [Header("Animation Tuning")]
        [SerializeField] private float rainbowSpeed = 0.4f;
        [SerializeField] private float breathingSpeed = 3.0f;
        [SerializeField] private float maxLightIntensity = 2.2f;

        [Header("Registered Targets")]
        [SerializeField] private List<Material> registeredMaterials = new List<Material>();
        [SerializeField] private List<Light> registeredPointLights = new List<Light>();

        public RGBMode CurrentMode => currentMode;
        public Color CurrentStaticColor => userSelectedStaticColor;

        private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorProp = Shader.PropertyToID("_Color");

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        private void Start()
        {
            RegisterAllComponents();
            ApplyCurrentModeState();
        }

        private void Update()
        {
            // Lights ONLY illuminate when the system power is strictly ON
            bool isPowered = BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn;
            if (!isPowered || currentMode == RGBMode.StealthOff)
            {
                SetEmissionColor(Color.black, 0f);
                SetPointLights(Color.black, false);
                return;
            }

            switch (currentMode)
            {
                case RGBMode.RainbowWave:
                    // RainbowWave: Interpolate emission color using Color.HSVToRGB((Time.time * 0.4f) % 1f, 0.95f, 1f)
                    float hue = (Time.time * rainbowSpeed) % 1.0f;
                    Color rainbowColor = Color.HSVToRGB(hue, 0.95f, 1.0f);
                    SetEmissionColor(rainbowColor, maxLightIntensity);
                    SetPointLights(rainbowColor, true);
                    break;

                case RGBMode.Breathing:
                    // Breathing: Sine-wave modulate emission intensity (Mathf.Sin(Time.time * 3f) + 1f) * 0.5f
                    float breatheFactor = (Mathf.Sin(Time.time * breathingSpeed) + 1.0f) * 0.5f;
                    Color breathingColor = userSelectedStaticColor * breatheFactor;
                    SetEmissionColor(breathingColor, maxLightIntensity * breatheFactor);
                    SetPointLights(breathingColor, breatheFactor > 0.05f);
                    break;

                case RGBMode.StaticColor:
                    // StaticColor: Apply user-selected Color to all registered material _EmissionColor properties
                    SetEmissionColor(userSelectedStaticColor, maxLightIntensity);
                    SetPointLights(userSelectedStaticColor, true);
                    break;

                case RGBMode.StealthOff:
                    SetEmissionColor(Color.black, 0f);
                    SetPointLights(Color.black, false);
                    break;
            }
        }

        /// <summary>
        /// Scans all installed parts on Motherboard, GPU, RAM, Fans, Cooler, and Case LEDs, registering their emissive materials.
        /// </summary>
        public void RegisterAllComponents()
        {
            registeredMaterials.Clear();
            registeredPointLights.Clear();

            // 1. Gather ONLY dedicated RGB/Boot point lights (never hijack workspace inspection or Debug LED lights)
            var allLights = FindObjectsByType<Light>(FindObjectsInactive.Include);
            foreach (var l in allLights)
            {
                if (l.type == LightType.Point && (l.name.Contains("RGB") || l.name.Contains("BootLight") || l.name.Contains("ChassisRGB")))
                {
                    if (!registeredPointLights.Contains(l)) registeredPointLights.Add(l);
                }
            }

            // 2. Gather renderers and emissive materials on installed components
            var slots = FindObjectsByType<MountSlot>(FindObjectsInactive.Exclude);
            foreach (var slot in slots)
            {
                if (!slot.IsOccupied || slot.InstalledPartTransform == null) continue;

                var renderers = slot.InstalledPartTransform.GetComponentsInChildren<Renderer>(true);
                foreach (var rend in renderers)
                {
                    var mats = Application.isPlaying ? rend.materials : rend.sharedMaterials;
                    foreach (var mat in mats)
                    {
                        if (mat == null) continue;
                        if (!registeredMaterials.Contains(mat))
                        {
                            registeredMaterials.Add(mat);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }
            }

            // 3. Check Casing LEDs (e.g. front RGB strips)
            var casingRoot = GameObject.Find("Casing");
            if (casingRoot != null)
            {
                var rends = casingRoot.GetComponentsInChildren<Renderer>(true);
                foreach (var rend in rends)
                {
                    string l = rend.name.ToLowerInvariant();
                    if (l.Contains("led") || l.Contains("rgb") || l.Contains("light") || l.Contains("strip"))
                    {
                        var mats = Application.isPlaying ? rend.materials : rend.sharedMaterials;
                        foreach (var mat in mats)
                        {
                            if (mat != null && !registeredMaterials.Contains(mat))
                            {
                                registeredMaterials.Add(mat);
                                mat.EnableKeyword("_EMISSION");
                            }
                        }
                    }
                }
            }
        }

        private void SetEmissionColor(Color color, float intensity)
        {
            registeredMaterials.RemoveAll(m => m == null);
            for (int i = 0; i < registeredMaterials.Count; i++)
            {
                var mat = registeredMaterials[i];
                if (mat.HasProperty(EmissionColorProp))
                {
                    mat.SetColor(EmissionColorProp, color * intensity);
                }
            }
        }

        private void SetPointLights(Color color, bool enabled)
        {
            registeredPointLights.RemoveAll(l => l == null);
            for (int i = 0; i < registeredPointLights.Count; i++)
            {
                var light = registeredPointLights[i];
                light.color = color;
                light.intensity = enabled ? maxLightIntensity : 0f;
                if (light.gameObject.activeSelf != enabled)
                {
                    light.gameObject.SetActive(enabled);
                }
            }
        }

        #region Public UI Control API

        public void SetMode(RGBMode mode)
        {
            currentMode = mode;
            RegisterAllComponents();
            ApplyCurrentModeState();

            if (PCSystemLighting.Instance != null)
            {
                if (mode == RGBMode.RainbowWave)
                {
                    PCSystemLighting.Instance.SetRgbCycle(true);
                }
                else if (mode == RGBMode.StaticColor)
                {
                    PCSystemLighting.Instance.SetRgbCycle(false);
                    PCSystemLighting.Instance.SetAccentColor(userSelectedStaticColor);
                }
                else if (mode == RGBMode.StealthOff)
                {
                    PCSystemLighting.Instance.SetRgbCycle(false);
                    PCSystemLighting.Instance.SetAccentColor(Color.black);
                }
            }

            string modeName = mode switch
            {
                RGBMode.RainbowWave => "Rainbow Wave",
                RGBMode.Breathing => "Breathing Sync",
                RGBMode.StaticColor => "Static Color",
                RGBMode.StealthOff => "Stealth Off",
                _ => mode.ToString()
            };

            bool isPowered = BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn;
            string feedbackSuffix = isPowered ? "" : " (Lights turn on when PC is powered on)";
            UI.FeedbackToastUI.Show("RGB Mode: " + modeName + feedbackSuffix, false);
        }

        public void SetStaticColor(Color color, string colorName = "")
        {
            userSelectedStaticColor = color;
            currentMode = RGBMode.StaticColor;
            RegisterAllComponents();
            ApplyCurrentModeState();

            if (PCSystemLighting.Instance != null)
            {
                PCSystemLighting.Instance.SetRgbCycle(false);
                PCSystemLighting.Instance.SetAccentColor(color);
            }

            string label = !string.IsNullOrEmpty(colorName) ? colorName : "Custom";
            bool isPowered = BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn;
            string feedbackSuffix = isPowered ? "" : " (Lights turn on when PC is powered on)";
            UI.FeedbackToastUI.Show("RGB Color: Static " + label + feedbackSuffix, false);
        }

        public void ApplyCurrentModeState()
        {
            bool isPowered = BuildSummaryManager.Instance != null && BuildSummaryManager.Instance.IsPoweredOn;
            if (!isPowered || currentMode == RGBMode.StealthOff)
            {
                SetEmissionColor(Color.black, 0f);
                SetPointLights(Color.black, false);
            }
        }

        public void OnPowerStateChanged(bool poweredOn)
        {
            if (poweredOn)
            {
                RegisterAllComponents();
            }
            ApplyCurrentModeState();
        }

        #endregion
    }
}

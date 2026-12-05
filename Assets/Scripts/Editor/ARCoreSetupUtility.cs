#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

namespace PCBuilder.Editor
{
    /// <summary>
    /// Ensures AR Foundation + Google ARCore XR Plug-in Management and URP ARBackgroundRendererFeature
    /// are properly configured for Android real-world floor tracking before every build.
    /// </summary>
    public class ARCoreSetupUtility : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.Android)
            {
                ConfigureARCoreAndURP();
            }
        }

        [MenuItem("Tools/PC Builder/Setup ARCore Floor Tracking")]
        public static void ConfigureARCoreAndURP()
        {
            ConfigureURPBackgroundFeature("Assets/Settings/Mobile_Renderer.asset");
            ConfigureURPBackgroundFeature("Assets/Settings/PC_Renderer.asset");
            ConfigureAndroidXRManagement();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ARCoreSetupUtility] ARCore XR Plugin & URP ARBackgroundRendererFeature configured cleanly!");
        }

        private static void ConfigureURPBackgroundFeature(string rendererAssetPath)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererAssetPath);
            if (rendererData == null)
            {
                Debug.LogWarning($"[ARCoreSetupUtility] Renderer asset not found: {rendererAssetPath}");
                return;
            }

            foreach (var feat in rendererData.rendererFeatures)
            {
                if (feat is ARBackgroundRendererFeature)
                {
                    feat.SetActive(true);
                    EditorUtility.SetDirty(rendererData);
                    return;
                }
            }

            var arBgFeature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
            arBgFeature.name = "ARBackgroundRendererFeature";
            arBgFeature.SetActive(true);

            AssetDatabase.AddObjectToAsset(arBgFeature, rendererData);
            rendererData.rendererFeatures.Add(arBgFeature);
            rendererData.SetDirty();
            EditorUtility.SetDirty(arBgFeature);
            EditorUtility.SetDirty(rendererData);
            Debug.Log($"[ARCoreSetupUtility] Added ARBackgroundRendererFeature to {rendererAssetPath}");
        }

        private static void ConfigureAndroidXRManagement()
        {
            // Ensure XRGeneralSettingsPerBuildTarget exists
            const string settingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
            var generalSettingsPerTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(settingsPath);
            if (generalSettingsPerTarget == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/XR"))
                {
                    AssetDatabase.CreateFolder("Assets", "XR");
                }
                generalSettingsPerTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(generalSettingsPerTarget, settingsPath);
            }

            // Register in EditorBuildSettings config objects so Unity loads XR management on Android
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, generalSettingsPerTarget, true);

            var androidGeneral = generalSettingsPerTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (androidGeneral == null)
            {
                androidGeneral = ScriptableObject.CreateInstance<XRGeneralSettings>();
                androidGeneral.name = "Android XR Settings";
                AssetDatabase.AddObjectToAsset(androidGeneral, generalSettingsPerTarget);
                generalSettingsPerTarget.SetSettingsForBuildTarget(BuildTargetGroup.Android, androidGeneral);
            }

            androidGeneral.InitManagerOnStart = true;

            if (androidGeneral.Manager == null)
            {
                var mgr = ScriptableObject.CreateInstance<XRManagerSettings>();
                mgr.name = "Android XR Manager Settings";
                AssetDatabase.AddObjectToAsset(mgr, androidGeneral);
                androidGeneral.Manager = mgr;
            }

            // Load or create ARCoreLoader
            const string loaderPath = "Assets/XR/Loaders/ARCoreLoader.asset";
            var arCoreLoader = AssetDatabase.LoadAssetAtPath<ARCoreLoader>(loaderPath);
            if (arCoreLoader == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/XR/Loaders"))
                {
                    AssetDatabase.CreateFolder("Assets/XR", "Loaders");
                }
                arCoreLoader = ScriptableObject.CreateInstance<ARCoreLoader>();
                AssetDatabase.CreateAsset(arCoreLoader, loaderPath);
            }

            // Ensure ARCoreLoader is registered in Android XRManagerSettings
            var existingLoaders = androidGeneral.Manager.activeLoaders;
            bool hasARCore = false;
            if (existingLoaders != null)
            {
                foreach (var l in existingLoaders)
                {
                    if (l is ARCoreLoader)
                    {
                        hasARCore = true;
                        break;
                    }
                }
            }

            if (!hasARCore)
            {
                androidGeneral.Manager.TryAddLoader(arCoreLoader);
            }

            // Configure ARCoreSettings as Optional (works on ARCore phones like Pixel 7a, still installable on others)
            var arCoreSettings = ARCoreSettings.GetOrCreateSettings();
            if (arCoreSettings != null)
            {
                arCoreSettings.requirement = ARCoreSettings.Requirement.Optional;
                EditorUtility.SetDirty(arCoreSettings);
            }

            EditorUtility.SetDirty(androidGeneral.Manager);
            EditorUtility.SetDirty(androidGeneral);
            EditorUtility.SetDirty(generalSettingsPerTarget);
            Debug.Log("[ARCoreSetupUtility] Enabled ARCoreLoader in Android XR Plug-in Management (InitManagerOnStart = true).");
        }
    }
}
#endif

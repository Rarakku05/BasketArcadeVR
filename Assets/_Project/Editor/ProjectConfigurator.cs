using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Project-level configuration: player settings, URP and OpenXR for Windows PC VR.
    /// Every step is idempotent so it can be re-run safely, and each step checks its own result.
    /// </summary>
    public static class ProjectConfigurator
    {
        public static void ConfigureAll()
        {
            ConfigurePlayer();
            ConfigureUrp();
            ConfigureOpenXR();
            ImportTextMeshProEssentials();
            AssetDatabase.SaveAssets();
        }

        public static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "VRclub";
            PlayerSettings.productName = "BEYOND HOOPS";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;

            // D3D11 is the most widely tested graphics API for OpenXR on Quest Link / Air Link.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);

            ApplyIcon();

            Check(PlayerSettings.colorSpace == ColorSpace.Linear, "Color space is Linear");
            Log("Player settings configured (Linear, D3D11, Windows x64).");
        }

        public const string IconPath = "Assets/_Project/Art/UI/Icon_BeyondHoops.png";

        /// <summary>The BEYOND HOOPS app icon (winged basketball through the hoop) as the default icon for every platform.</summary>
        public static void ApplyIcon()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                Debug.LogWarning($"[BasketArcade Setup] {IconPath} missing: the app keeps Unity's default icon.");
                return;
            }
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            Check(PlayerSettings.GetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, IconKind.Any).FirstOrDefault() == icon,
                "Default app icon is Icon_BeyondHoops");
        }

        /// <summary>Batch entry: -executeMethod BasketArcade.EditorTools.ProjectConfigurator.ApplyIconBatch</summary>
        public static void ApplyIconBatch()
        {
            try
            {
                AssetDatabase.Refresh();
                ApplyIcon();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[BasketArcade Setup] Icon FAILED: {exception}");
                EditorApplication.Exit(1);
            }
        }

        public static void ConfigureUrp()
        {
            EnsureFolder(Path.GetDirectoryName(ProjectPaths.UrpAsset));

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(ProjectPaths.UrpAsset);
            if (asset == null)
            {
                // URP's own creation path (the same one the Create menu uses) so the renderer gets its default resources.
                var createRenderer = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset",
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (createRenderer == null)
                    throw new InvalidOperationException("URP CreateRendererAsset not found; URP version changed?");

                var renderer = (ScriptableRendererData)createRenderer.Invoke(null,
                    new object[] { ProjectPaths.UrpRenderer, RendererType.UniversalRenderer, false, "Renderer" });
                asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, ProjectPaths.UrpAsset);
            }

            // PC VR defaults. A separate, lighter asset will be added for standalone Quest builds.
            asset.msaaSampleCount = 4;
            asset.renderScale = 1f;
            asset.supportsHDR = true;
            asset.shadowDistance = 20f;
            asset.supportsCameraDepthTexture = false;
            asset.supportsCameraOpaqueTexture = false;
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            var current = QualitySettings.GetQualityLevel();
            for (var i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
                QualitySettings.vSyncCount = 0; // the XR runtime paces frames
            }
            QualitySettings.SetQualityLevel(current, false);

            AssetDatabase.SaveAssets();
            Check(GraphicsSettings.defaultRenderPipeline == asset, "URP asset assigned in Graphics settings");
            Log($"URP configured: {ProjectPaths.UrpAsset} (MSAA 4x, HDR, 20 m shadows).");
        }

        public static void ConfigureOpenXR()
        {
            const BuildTargetGroup group = BuildTargetGroup.Standalone;
            const string settingsFolder = "Assets/XR";
            EnsureFolder(settingsFolder);

            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                var existing = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
                if (existing.Length > 0)
                {
                    perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(existing[0]));
                }
                else
                {
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, settingsFolder + "/XRGeneralSettingsPerBuildTarget.asset");
                }

                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            if (!perTarget.HasManagerSettingsForBuildTarget(group))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

            var general = perTarget.SettingsForBuildTarget(group);
            general.InitManagerOnStart = true;
            EditorUtility.SetDirty(general);

            var loaderName = typeof(OpenXRLoader).FullName;
            if (!XRPackageMetadataStore.IsLoaderAssigned(loaderName, group))
            {
                var assigned = XRPackageMetadataStore.AssignLoader(general.Manager, loaderName, group);
                Check(assigned, "OpenXR loader assigned for Standalone");
            }

            // OpenXR package settings are internal to the package; create them through its own factory.
            var packageSettingsType = Type.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings, Unity.XR.OpenXR.Editor");
            packageSettingsType?.GetMethod("GetOrCreateInstance", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, null);

            FeatureHelpers.RefreshFeatures(group);
            var openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (openXR == null)
                throw new InvalidOperationException("OpenXR settings for Standalone could not be created.");

            openXR.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            EnableFeature<OculusTouchControllerProfile>(openXR, "Oculus Touch Controller Profile (Quest Link)");
            EnableFeature<MetaQuestTouchPlusControllerProfile>(openXR, "Meta Quest Touch Plus Controller Profile (Quest 3 / 3S)");
            EditorUtility.SetDirty(openXR);
            AssetDatabase.SaveAssets();

            Check(XRPackageMetadataStore.IsLoaderAssigned(loaderName, group), "OpenXR loader is active for Standalone");
            Log("OpenXR configured for Standalone (Single Pass Instanced, Touch and Touch Plus profiles).");
        }

        static void EnableFeature<T>(OpenXRSettings settings, string label) where T : UnityEngine.XR.OpenXR.Features.OpenXRFeature
        {
            var feature = settings.GetFeature<T>();
            if (feature == null)
                throw new InvalidOperationException($"OpenXR feature not found: {label}");
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
            Check(feature.enabled, $"OpenXR feature enabled: {label}");
        }

        public static void ImportTextMeshProEssentials()
        {
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0)
            {
                Log("TextMeshPro essential resources already present.");
                return;
            }

            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui");
            if (info == null)
                throw new InvalidOperationException("com.unity.ugui package not found (needed for TextMeshPro).");

            var package = Path.Combine(info.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
            if (!File.Exists(package))
                throw new FileNotFoundException("TMP Essential Resources package missing", package);

            // Note: in batch mode ImportPackage can finish after the editor quits. If TMP Settings is still missing,
            // use Window > TextMeshPro > Import TMP Essential Resources once in the Editor.
            AssetDatabase.ImportPackage(package, false);
            AssetDatabase.Refresh();
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length == 0)
                Debug.LogWarning("[BasketArcade Setup] TextMeshPro essential resources import was requested but is not finished yet.");
            else
                Log("Imported TextMeshPro essential resources.");
        }

        internal static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path))
                return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        internal static void Check(bool condition, string what)
        {
            if (!condition)
                throw new InvalidOperationException($"Setup check failed: {what}");
            Log($"  OK  {what}");
        }

        internal static void Log(string message) => Debug.Log($"[BasketArcade Setup] {message}");
    }
}

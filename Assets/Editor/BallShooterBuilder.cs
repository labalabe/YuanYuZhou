using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;

/// <summary>
/// PICO 配置 + 一键构建（菜单 Tools > ZombieForest）。
/// </summary>
public static class BallShooterBuilder
{
    [MenuItem("Tools/ZombieForest/Configure PICO")]
    public static void ConfigureMenu() => ConfigurePico();

    [MenuItem("Tools/ZombieForest/Build Android APK")]
    public static void BuildMenu() => BuildAndroid();

    public static void ConfigurePico()
    {
        PlayerSettings.companyName = "PICODev";
        PlayerSettings.productName = "ZombieForestVR";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.picodev.zombieforest");
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
            new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.Android.forceInternetPermission = true;
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

        // XR Plug-in Management + PICO Loader
        var group = BuildTargetGroup.Android;
        XRGeneralSettingsPerBuildTarget perTarget;
        if (!EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(
                UnityEngine.XR.Management.XRGeneralSettings.k_SettingsKey, out perTarget))
        {
            perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
            if (!AssetDatabase.IsValidFolder("Assets/XR/Settings")) AssetDatabase.CreateFolder("Assets/XR", "Settings");
            AssetDatabase.CreateAsset(perTarget, "Assets/XR/Settings/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(UnityEngine.XR.Management.XRGeneralSettings.k_SettingsKey, perTarget, true);
        }
        if (!perTarget.HasSettingsForBuildTarget(group))
            perTarget.CreateDefaultSettingsForBuildTarget(group);
        if (!perTarget.HasManagerSettingsForBuildTarget(group))
            perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
        var general = perTarget.SettingsForBuildTarget(group);
        general.InitManagerOnStart = true;
        var manager = perTarget.ManagerSettingsForBuildTarget(group);
        bool loaderOk = XRPackageMetadataStore.AssignLoader(manager, "Unity.XR.PXR.PXR_Loader", group);

        // PXR_BuildProcessor.OnPreprocessBuild reads the "Unity.XR.PXR.Settings" config
        // object; without it PxrSettings is null and the build dies with a
        // NullReferenceException before APK generation. Register (or create) it.
        if (!EditorBuildSettings.TryGetConfigObject<Unity.XR.PXR.PXR_Settings>("Unity.XR.PXR.Settings", out var pxrSettings)
            || pxrSettings == null)
        {
            pxrSettings = AssetDatabase.LoadAssetAtPath<Unity.XR.PXR.PXR_Settings>("Assets/XR/Settings/PXR_Settings.asset");
            if (pxrSettings == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/XR/Settings")) AssetDatabase.CreateFolder("Assets", "XR/Settings");
                pxrSettings = ScriptableObject.CreateInstance<Unity.XR.PXR.PXR_Settings>();
                AssetDatabase.CreateAsset(pxrSettings, "Assets/XR/Settings/PXR_Settings.asset");
            }
            EditorBuildSettings.AddConfigObject("Unity.XR.PXR.Settings", pxrSettings, true);
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[ZombieForest] PICO configured. loader=" + loaderOk +
                  " pkg=" + PlayerSettings.GetApplicationIdentifier(group) +
                  " minSdk=" + PlayerSettings.Android.minSdkVersion +
                  " backend=" + PlayerSettings.GetScriptingBackend(group) +
                  " pxrSettings=" + (pxrSettings != null));
    }

    /// <summary>构建 APK。平台未切换时返回 "SWITCHING"，需等切换完成后再调用一次。</summary>
    public static string BuildAndroid()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            Debug.Log("[ZombieForest] switching to Android, call BuildAndroid again after recompile");
            return "SWITCHING";
        }

        var scenes = new[] { "Assets/Scenes/SampleScene.unity" };
        EditorBuildSettings.scenes = scenes.Select(s => new EditorBuildSettingsScene(s, true)).ToArray();

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = "Builds/Android/ZombieForestVR.apk",
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android
        });

        if (report.summary.result == BuildResult.Succeeded)
            Debug.Log("[BallShooter] Build result: Succeeded errors=" + report.summary.totalErrors +
                      " output=" + report.summary.outputPath);
        else
            Debug.LogError("[BallShooter] Build failed: " + report.summary.result);
        return report.summary.result.ToString();
    }
}

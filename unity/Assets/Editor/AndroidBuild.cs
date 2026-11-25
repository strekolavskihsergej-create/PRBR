using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Настройки Android и сборка APK. Запуск: -executeMethod AndroidBuilder.BuildApk</summary>
public static class AndroidBuilder
{
    const string ApkPath = "D:/ZaharRP-Client/builds/BlackRussia.apk";

    [MenuItem("Black Russia/2. Собрать APK")]
    public static void BuildApk()
    {
        Configure();
        Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/BlackRussia.unity" },
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log("[BlackRussia] Билд: " + summary.result + ", размер " + (summary.totalSize / 1048576f).ToString("0.0") + " МБ, ошибок " + summary.totalErrors);

        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[BlackRussia] Сборка APK не удалась");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        Debug.Log("[BlackRussia] APK готов: " + ApkPath);
        if (Application.isBatchMode) EditorApplication.Exit(0);
    }

    static void Configure()
    {
        PlayerSettings.companyName = "ZaharRP";
        PlayerSettings.productName = "Black Russia";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.zaharrp.blackrussia");
        PlayerSettings.bundleVersion = "1.0.0";
        PlayerSettings.Android.bundleVersionCode = 1;

        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Release);

        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.forceInternetPermission = false;
        PlayerSettings.Android.forceSDCardPermission = false;

        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ETC2;

        AssetDatabase.SaveAssets();
        Debug.Log("[BlackRussia] Android настроен: IL2CPP, ARM64, GLES3, minSdk 24");
    }
}

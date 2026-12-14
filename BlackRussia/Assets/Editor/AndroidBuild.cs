using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    // Сборка Android APK: настройки Player + сама сборка.
    // Запуск: меню «Black Russia/Собрать Android APK» или
    // unity build --target Android --execute-method BlackRussia.EditorTools.AndroidBuild.Build --output Builds/BlackRussia.apk
    public static class AndroidBuild
    {
        const string PackageId = "com.blackrussia.game";

        [MenuItem("Black Russia/Собрать Android APK")]
        public static void Build()
        {
            ApplySettings();

            var output = Path.GetFullPath("Builds/BlackRussia.apk");
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/SampleScene.unity" },
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.None,
            };

            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[AndroidBuild] {s.result}, {s.totalSize / (1024 * 1024)} МБ, {s.totalTime.TotalSeconds:F0} с, ошибок {s.totalErrors} -> {output}");
            if (Application.isBatchMode)
                EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        // Материалы-образцы для Palette.Mat: без них в APK шейдер вырезается и всё рисуется розовым.
        public static void EnsureMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) { Debug.LogError("[AndroidBuild] URP/Lit не найден"); return; }
            Directory.CreateDirectory("Assets/Resources/Palette");
            Make("Assets/Resources/Palette/BaseLit.mat", shader, false);
            Make("Assets/Resources/Palette/BaseLitEmissive.mat", shader, true);
            AssetDatabase.SaveAssets();
        }

        static void Make(string path, Shader shader, bool emissive)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0f);
            m.SetFloat("_Metallic", 0f);
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(m);
        }

        public static void ApplySettings()
        {
            EnsureMaterials();
            PlayerSettings.companyName = "BlackRussia";
            PlayerSettings.productName = "Black Russia";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, PackageId);
            PlayerSettings.bundleVersion = "0.1.0";

            // Альбомная ориентация: управление — два больших пальца
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            EditorUserBuildSettings.buildAppBundle = false; // APK для установки напрямую
            EditorUserBuildSettings.androidBuildType = AndroidBuildType.Development;
        }
    }
}

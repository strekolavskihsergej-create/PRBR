using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    /// <summary>
    /// Universal Base Characters и Universal Animation Library (Quaternius, CC0): настройка импорта.
    /// Тела и анимации читаются как Generic: у них один скелет, и клипы ложатся на кости по именам.
    /// </summary>
    public static class PeopleImport
    {
        const string Root = "Assets/Resources/People";

        static void Tex(string file, TextureImporterType type, bool srgb, int max, bool readable)
        {
            var ti = AssetImporter.GetAtPath(Root + "/Textures/" + file) as TextureImporter;
            if (ti == null) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = max;
            ti.isReadable = readable;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();
        }


        [MenuItem("Tools/Black Russia/Import people")]
        public static string Run()
        {
            foreach (var s in new[] { "Male_dark", "Male_light", "Female_dark", "Female_light" }) Tex(s + ".png", TextureImporterType.Default, true, 1024, false);
            foreach (var s in new[] { "Male_n", "Female_n", "Hair1_n", "Hair2_n" }) Tex(s + ".png", TextureImporterType.NormalMap, false, 1024, false);
            foreach (var s in new[] { "Hair1", "Hair2", "Eye" }) Tex(s + ".png", TextureImporterType.Default, true, 512, false);

            AssetDatabase.Refresh();
            var shader = Shader.Find("BlackRussia/Person");
            if (shader != null && AssetDatabase.LoadAssetAtPath<Material>(Root + "/Person.mat") == null)
                AssetDatabase.CreateAsset(new Material(shader), Root + "/Person.mat");

            var log = new List<string>();
            foreach (var path in new[] { Root + "/UBC_Male.fbx", Root + "/UBC_Female.fbx", Root + "/UAL.fbx" })
            {
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) { log.Add("нет " + path); continue; }
                mi.importCameras = false;
                mi.importLights = false;
                mi.bakeAxisConversion = true;
                // Generic: скелеты тел и анимаций одинаковые, кости совпадают по именам. Humanoid давал «W»-ноги из-за позы покоя тела.
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.motionNodeName = "";
                mi.isReadable = !path.EndsWith("UAL.fbx");
                mi.importAnimation = path.EndsWith("UAL.fbx");
                if (path.EndsWith("UAL.fbx"))
                {
                    var clips = mi.defaultClipAnimations;
                    foreach (var c in clips)
                    {
                        c.loopTime = c.name.EndsWith("_Loop");
                    }
                    mi.clipAnimations = clips;
                }
                mi.SaveAndReimport();
                log.Add(path);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root + "/Hair" }))
            {
                var mi = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                if (mi == null) continue;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.isReadable = false;
                mi.SaveAndReimport();
            }
            return "People: " + string.Join(", ", log);
        }
    }
}

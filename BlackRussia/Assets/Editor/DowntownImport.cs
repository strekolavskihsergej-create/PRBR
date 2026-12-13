using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    /// <summary>
    /// Downtown City MegaKit (Quaternius, CC0): создаёт материалы URP/Lit из уменьшенных текстур и подвешивает их к FBX.
    /// Вызывается один раз: DowntownImport.Run(). Повторный запуск безопасен.
    /// </summary>
    public static class DowntownImport
    {
        const string Root = "Assets/Resources/Downtown";
        const string Tex = Root + "/Textures/";
        const string Mats = Root + "/Models/Materials/";

        static Texture2D Load(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + file);

        static void SetupTexture(string file, TextureImporterType type, bool srgb, int max)
        {
            var path = Tex + file;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = max;
            ti.mipmapEnabled = true;
            ti.alphaIsTransparency = false;
            ti.SaveAndReimport();
        }

        static Material Make(string name, string bc, string n, string mg, Color tint, float smooth = 0.25f, bool clip = false)
        {
            Directory.CreateDirectory(Mats);
            var path = Mats + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", bc != null ? Load(bc) : null);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (n != null) { m.SetTexture("_BumpMap", Load(n)); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (mg != null)
            {
                var t = Load(mg);
                m.SetTexture("_MetallicGlossMap", t);
                m.SetTexture("_OcclusionMap", t);
                m.SetFloat("_OcclusionStrength", 0.8f);
                m.SetFloat("_Smoothness", 1f);
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            if (clip)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = 2450;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Процедурное небо Unity: материал лежит в Resources, чтобы шейдер попал в сборку.</summary>
        public static string MakeSky()
        {
            Directory.CreateDirectory("Assets/Resources/Sky");
            var path = "Assets/Resources/Sky/DaySky.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Skybox/Procedural");
            m.SetFloat("_SunSize", 0.06f);
            m.SetFloat("_SunSizeConvergence", 5f);
            m.SetFloat("_AtmosphereThickness", 1.1f);
            m.SetColor("_SkyTint", new Color(0.55f, 0.62f, 0.78f));
            m.SetColor("_GroundColor", new Color(0.42f, 0.42f, 0.44f));
            m.SetFloat("_Exposure", 1.25f);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return "sky ok";
        }

        [MenuItem("Tools/Black Russia/Import Downtown kit")]
        public static string Run()
        {
            foreach (var s in new[] { "Concrete", "MetalConcrete", "RedBrick", "Trim", "Ornaments", "RoofSlate", "Dirt", "MarbleFloor" })
            {
                SetupTexture(s + "_bc.jpg", TextureImporterType.Default, true, 1024);
                SetupTexture(s + "_n.png", TextureImporterType.NormalMap, false, 1024);
                SetupTexture(s + "_mg.png", TextureImporterType.Default, false, 512);
            }
            SetupTexture("Asphalt_bc.jpg", TextureImporterType.Default, true, 1024);
            SetupTexture("Decals.png", TextureImporterType.Default, true, 1024);
            foreach (var s in new[] { "Interior_lit1.jpg", "Interior_lit2.jpg", "Interior_dark.jpg" })
                SetupTexture(s, TextureImporterType.Default, true, 256);

            var white = Color.white;
            Make("MI_RedBrick", "RedBrick_bc.jpg", "RedBrick_n.png", "RedBrick_mg.png", white);
            Make("MI_RedBrick_Pale", "RedBrick_bc.jpg", "RedBrick_n.png", "RedBrick_mg.png", new Color(0.92f, 0.86f, 0.78f));
            Make("MI_Trim", "Trim_bc.jpg", "Trim_n.png", "Trim_mg.png", white);
            Make("MI_Trim_Dark", "Trim_bc.jpg", "Trim_n.png", "Trim_mg.png", new Color(0.32f, 0.32f, 0.34f));
            Make("MI_Trim_Green", "Trim_bc.jpg", "Trim_n.png", "Trim_mg.png", new Color(0.35f, 0.55f, 0.42f));
            Make("MI_Trim_MetalConcrete", "MetalConcrete_bc.jpg", "MetalConcrete_n.png", "MetalConcrete_mg.png", white);
            Make("MI_Concrete", "Concrete_bc.jpg", "Concrete_n.png", "Concrete_mg.png", white);
            Make("MI_Asphalt", "Asphalt_bc.jpg", "Concrete_n.png", null, new Color(1.7f, 1.7f, 1.7f), 0.12f);
            Make("MI_Ornaments", "Ornaments_bc.jpg", "Ornaments_n.png", "Ornaments_mg.png", white);
            Make("MI_Roof_Slate", "RoofSlate_bc.jpg", "RoofSlate_n.png", "RoofSlate_mg.png", white);
            Make("MI_Dirt", "Dirt_bc.jpg", "Dirt_n.png", "Dirt_mg.png", white);
            Make("MI_StreetDecals", "Decals.png", null, null, white, 0.1f, true);
            Make("MI_InteriorFloor", "MarbleFloor_bc.jpg", "MarbleFloor_n.png", "MarbleFloor_mg.png", white);
            Make("MI_InteriorWall", "Concrete_bc.jpg", null, null, new Color(0.7f, 0.66f, 0.6f), 0.1f);
            Make("MI_InteriorRoof", "Concrete_bc.jpg", null, null, new Color(0.5f, 0.5f, 0.5f), 0.1f);
            var glass = Make("MI_Glass", null, null, null, new Color(0.30f, 0.38f, 0.46f), 0.92f);
            glass.SetFloat("_Metallic", 0.55f);
            // Вместо шейдера «фальшивая комната» кладём тёмные и светлые картинки комнат.
            Make("MI_FakeInterior", "Interior_dark.jpg", null, null, new Color(0.85f, 0.85f, 0.85f), 0.05f);
            Make("MI_FakeInterior_1", "Interior_lit1.jpg", null, null, white, 0.05f);
            Make("MI_FakeInterior_2", "Interior_lit2.jpg", null, null, white, 0.05f);
            Make("MI_FakeInterior_3", "Interior_dark.jpg", null, null, white, 0.05f);
            Make("MI_FakeInterior_4", "Interior_lit1.jpg", null, null, new Color(0.8f, 0.8f, 0.8f), 0.05f);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) continue;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.isReadable = true; // здания склеиваются из модулей при старте игры
                mi.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName, ModelImporterMaterialSearch.Local);
                mi.SaveAndReimport();
                n++;
            }
            return "Downtown: материалы созданы, моделей настроено " + n;
        }
    }
}

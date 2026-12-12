using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    // Модели Kenney (CC0) красятся одной текстурой-палитрой Textures/colormap.png.
    // Импортёр заменяет встроенный шейдер на URP/Lit, иначе в URP всё будет розовым.
    public class KenneyImport : AssetPostprocessor
    {
        const string Root = "Assets/Resources/Kenney/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (ModelImporter)assetImporter;
            // Анимации нужны только персонажам
            if (!assetPath.Contains("/Characters/"))
                importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
        }

        void OnPostprocessMaterial(Material material)
        {
            if (!assetPath.StartsWith(Root)) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Path.GetDirectoryName(assetPath).Replace('\\', '/') + "/Textures/colormap.png");
            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            if (tex != null) material.SetTexture("_BaseMap", tex);
            material.SetFloat("_Smoothness", 0f);
            material.SetFloat("_Metallic", 0f);
        }
    }
}

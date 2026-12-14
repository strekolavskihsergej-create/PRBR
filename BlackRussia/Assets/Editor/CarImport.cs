using UnityEditor;

namespace BlackRussia.EditorTools
{
    /// <summary>
    /// Quaternius «Cars Pack» (CC0), Assets/Resources/Cars: сетки читаются из кода (CarModels режет задние колёса и сдвигает кузов),
    /// поэтому им нужен Read/Write; камеры, света и анимации в файлах не нужны.
    /// </summary>
    public sealed class CarImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Resources/Cars/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
        }
    }
}

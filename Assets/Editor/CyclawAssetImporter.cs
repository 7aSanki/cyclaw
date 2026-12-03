using UnityEditor;
using UnityEngine;

namespace Cyclaw.EditorTools
{
    /// <summary>
    /// Ensures KoganeiMap.fbx and Bicycle_Clean.fbx import at true 1:1 meter scale
    /// (since koganei.mb stores 1 meter as 1 Maya cm unit) with clean URP setup.
    /// </summary>
    public class CyclawAssetImporter : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            var importer = assetImporter as ModelImporter;
            if (importer == null) return;

            if (assetPath.EndsWith("KoganeiMap.fbx"))
            {
                importer.useFileScale = false;
                importer.globalScale = 1.0f;
                importer.addCollider = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importAnimation = false;
                importer.isReadable = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            }
            else if (assetPath.EndsWith("Bicycle_Clean.fbx"))
            {
                importer.useFileScale = false;
                importer.globalScale = 1.0f;
                importer.addCollider = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importAnimation = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            }
        }
    }
}

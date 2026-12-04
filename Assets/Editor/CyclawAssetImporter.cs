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
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Cyclaw/UI/") || assetImporter is not TextureImporter t) return;
            t.npotScale = TextureImporterNPOTScale.None;
            t.mipmapEnabled = assetPath.Contains("/ic_") || assetPath.Contains("/hud_") || assetPath.Contains("logo") || assetPath.Contains("stage_");
            t.alphaIsTransparency = true;
            t.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.Contains("plate")) t.textureCompression = TextureImporterCompression.Uncompressed;
        }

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

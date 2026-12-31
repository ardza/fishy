using UnityEditor;

namespace Fishy.EditorTools
{
    /// <summary>
    /// Keeps the Fishy character and fish models importing the way the game expects:
    /// Generic rig (so the animation clips play through Playables), no cameras or lights.
    /// </summary>
    public class FishyModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.Contains("Fishy/Resources/")) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = true;
        }

        /// <summary>Boss textures: "_Normal" files are normal maps, everything else is colour.</summary>
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("Fishy/Resources/")) return;
            var importer = (TextureImporter)assetImporter;
            if (assetPath.EndsWith("_Normal.png")) importer.textureType = TextureImporterType.NormalMap;
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true;
        }
    }
}

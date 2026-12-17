using UnityEditor;
using UnityEngine;

namespace ScrapCircuit.EditorTools
{
    /// <summary>Import settings for the generated art and audio, applied automatically on import.</summary>
    public class AssetImport : AssetPostprocessor
    {
        const string ModelDir = "Assets/Art/Resources/Models";
        const string SfxDir = "Assets/Audio/Resources/SFX";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ModelDir)) return;
            Apply((ModelImporter)assetImporter);
        }

        static bool Apply(ModelImporter mi)
        {
            bool changed = false;
            if (!mi.isReadable) { mi.isReadable = true; changed = true; }               // needed to bake outline normals
            if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
            if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; changed = true; }
            if (mi.importCameras) { mi.importCameras = false; changed = true; }
            if (mi.importLights) { mi.importLights = false; changed = true; }
            if (mi.importBlendShapes) { mi.importBlendShapes = false; changed = true; }
            if (mi.globalScale != 1f) { mi.globalScale = 1f; changed = true; }
            if (!mi.useFileScale) { mi.useFileScale = true; changed = true; }
            if (mi.meshCompression != ModelImporterMeshCompression.Off) { mi.meshCompression = ModelImporterMeshCompression.Off; changed = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.ImportStandard) { mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; changed = true; }
            return changed;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(SfxDir)) return;
            var ai = (AudioImporter)assetImporter;
            bool loop = assetPath.Contains("/amb_");
            ai.forceToMono = false;
            ai.loadInBackground = false;
            var s = ai.defaultSampleSettings;
            s.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
            s.quality = 0.8f;
            ai.defaultSampleSettings = s;
        }

        /// <summary>Called from project setup in case models were imported before this postprocessor compiled.</summary>
        public static void EnsureModelSettings()
        {
            if (!AssetDatabase.IsValidFolder(ModelDir)) return;
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelDir });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi != null && Apply(mi)) mi.SaveAndReimport();
            }
        }
    }
}

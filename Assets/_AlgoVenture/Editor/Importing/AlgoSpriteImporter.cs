using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AlgoVenture.Editor
{
    [Serializable]
    internal sealed class SpriteImportManifest
    {
        public SpriteImportRecord[] assets;
    }

    [Serializable]
    internal sealed class SpriteImportRecord
    {
        public string id;
        public string assetPath;
        public float[] borderPixels;
        public float exportScale;
        public float pixelsPerUnit;
        public string imageType;
    }

    public sealed class AlgoSpriteImporter : AssetPostprocessor
    {
        private static readonly Dictionary<string, SpriteImportRecord> Records = new Dictionary<string, SpriteImportRecord>();
        private static bool _loaded;

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            foreach (string manifestPath in new[]
            {
                "Assets/_AlgoVenture/Features/Entry/Art/ImportManifest.json",
                "Assets/_AlgoVenture/Features/WorldMap/Art/ImportManifest.json"
            })
            {
                if (!File.Exists(manifestPath)) continue;
                var manifest = JsonUtility.FromJson<SpriteImportManifest>(File.ReadAllText(manifestPath));
                if (manifest?.assets == null) continue;
                foreach (SpriteImportRecord record in manifest.assets) Records[record.assetPath] = record;
            }
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_AlgoVenture/Features/", StringComparison.Ordinal)) return;
            Load();
            if (!Records.TryGetValue(assetPath, out SpriteImportRecord record)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = record.pixelsPerUnit > 0 ? record.pixelsPerUnit : 100;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 4096;
            if (record.borderPixels?.Length == 4)
                importer.spriteBorder = new Vector4(record.borderPixels[0], record.borderPixels[1], record.borderPixels[2], record.borderPixels[3]);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
        }

        [MenuItem("AlgoVenture/Assets/Reapply prepared sprite settings")]
        public static void Reapply()
        {
            _loaded = false; Records.Clear(); Load();
            foreach (string file in Records.Keys) AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate);
            Debug.Log($"Reapplied settings for {Records.Count} prepared sprites.");
        }
    }
}

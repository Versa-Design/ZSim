#nullable enable
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Import settings for the CC0 packs under Assets/ZSim/ThirdParty (copied there by tools/import-cc0-assets.py):
    /// Poly Haven normal maps are typed as normal maps (their nor_gl convention is the one Unity expects), data maps
    /// stay linear, hero-model textures are capped at 1k and HDRIs at 4k, Poly Haven meshes get medium compression,
    /// Kenney meshes stay readable so the world builder can static-batch them.
    /// </summary>
    public sealed class AssetImportRules : AssetPostprocessor
    {
        private const string ThirdParty = "Assets/ZSim/ThirdParty/";
        private const string Brand = "Assets/ZSim/Art/Brand/";
        private const string Video = "Assets/ZSim/Art/Video/";

        /// <summary>
        /// The Home background video: the 1080p clip as it is on Windows, transcoded to 720p
        /// H.264 for Android (the size of the 720p copy of the menu loop). No sound track.
        /// </summary>
        private void OnPreprocessAsset()
        {
            if (!assetPath.StartsWith(Video) || assetImporter is not VideoClipImporter video)
            {
                return;
            }

            video.importAudio = false;
            VideoImporterTargetSettings android = video.GetTargetSettings("Android") ?? new VideoImporterTargetSettings();
            android.enableTranscoding = true;
            android.codec = VideoCodec.H264;
            android.resizeMode = VideoResizeMode.CustomSize;
            android.customWidth = 1280;
            android.customHeight = 720;
            android.bitrateMode = VideoBitrateMode.Medium;
            android.spatialQuality = VideoSpatialQuality.MediumSpatialQuality;
            video.SetTargetSettings("Android", android);
        }

        private void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(Brand))
            {
                var brand = (TextureImporter)assetImporter;
                brand.textureType = TextureImporterType.Sprite;
                brand.spriteImportMode = SpriteImportMode.Single;
                brand.alphaIsTransparency = true;
                brand.mipmapEnabled = true;
                brand.maxTextureSize = 2048;
                brand.textureCompression = TextureImporterCompression.Uncompressed;
                brand.filterMode = FilterMode.Trilinear;
                return;
            }

            if (!assetPath.StartsWith(ThirdParty))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            string name = Path.GetFileName(assetPath).ToLowerInvariant();
            bool normal = name.Contains("_nor_gl") || name.Contains("_nor_dx") || name.Contains("_normal");
            bool data = normal || name.Contains("_rough") || name.Contains("_ao_") || name.Contains("_alpha") || name.Contains("_disp") || name.Contains("_arm");
            bool hdri = name.EndsWith(".hdr");
            if (normal)
            {
                importer.textureType = TextureImporterType.NormalMap;
            }

            importer.sRGBTexture = !data;
            importer.mipmapEnabled = true;
            importer.streamingMipmaps = !hdri;
            importer.isReadable = hdri;
            importer.maxTextureSize = hdri ? 4096 : assetPath.Contains("/PolyHaven/Models/") ? 1024 : 2048;
            importer.textureCompression = TextureImporterCompression.Compressed;
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ThirdParty))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            bool heavy = assetPath.Contains("/PolyHaven/");
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.isReadable = !heavy;
            importer.meshCompression = heavy ? ModelImporterMeshCompression.Medium : ModelImporterMeshCompression.Off;
            importer.generateSecondaryUV = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }
    }
}

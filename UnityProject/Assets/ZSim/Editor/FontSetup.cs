#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Poppins as the app's only typeface. Makes a TMP font asset for each
    /// of the four weights from the OFL files in Art/Fonts/Poppins (once; later runs keep them and their GUIDs), maps
    /// Light, Medium and Bold into the Regular asset's weight table, so FontStyles.Bold, &lt;b&gt; and fontWeight pick the
    /// right file, keeps LiberationSans as the fallback for the symbols Poppins lacks (arrows, ●, ▲, ♥), and makes
    /// Poppins Regular TMP's default font, which every builder and run-time text takes.
    /// </summary>
    public static class FontSetup
    {
        private const string Folder = "Assets/ZSim/Art/Fonts/Poppins";
        private const string Liberation = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        // Latin with Spanish, and the punctuation and signs the app writes (minus, approximately, ellipsis, middle dot).
        private const string Prefill =
            " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
            " ¡¢£¤¥¦§¨©ª«¬®¯°±²³´µ¶·¸¹º»¼½¾¿ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖ×ØÙÚÛÜÝÞßàáâãäåæçèéêëìíîïðñòóôõö÷øùúûüýþÿ" +
            "–—‘’“”•…‰€−≈";

        /// <summary>The Regular asset, TMP's default after <see cref="Apply"/>.</summary>
        public static TMP_FontAsset Apply()
        {
            TMP_FontAsset regular = Asset("Regular");
            TMP_FontAsset light = Asset("Light");
            TMP_FontAsset medium = Asset("Medium");
            TMP_FontAsset bold = Asset("Bold");
            var fallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Liberation);
            foreach (TMP_FontAsset asset in new[] { regular, light, medium, bold })
            {
                asset.fallbackFontAssetTable = fallback != null ? new List<TMP_FontAsset> { fallback } : new List<TMP_FontAsset>();
                TMP_FontWeightPair[] weights = asset.fontWeightTable;
                weights[3].regularTypeface = light;
                weights[4].regularTypeface = regular;
                weights[5].regularTypeface = medium;
                weights[7].regularTypeface = bold;
                Tighten(asset);
                EditorUtility.SetDirty(asset);
            }

            var settings = new SerializedObject(TMP_Settings.instance);
            settings.FindProperty("m_defaultFontAsset").objectReferenceValue = regular;
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(TMP_Settings.instance);
            AssetDatabase.SaveAssets();
            Debug.Log("Poppins is TMP's default font (Light, Regular, Medium and Bold; LiberationSans fallback)");
            return regular;
        }

        /// <summary>
        /// Poppins' own line box is 1.4 em (ascender 1.05, descender 0.35), where LiberationSans, which every text box of the
        /// app was sized for, takes 1.117 (0.905 + 0.212). TMP measures a line from those two values, so they are set to the
        /// same box, 0.90 above and 0.22 below (Poppins' ink: capitals 0.70, accented ones 0.93, descenders 0.26, drawn a
        /// hair past the box where they occur), and the line height to 1.15 em: the boxes fit again and capitals sit
        /// centred in buttons.
        /// </summary>
        private static void Tighten(TMP_FontAsset asset)
        {
            FaceInfo face = asset.faceInfo;
            float size = face.pointSize;
            face.ascentLine = 0.90f * size;
            face.descentLine = -0.22f * size;
            face.lineHeight = 1.15f * size;
            asset.faceInfo = face;
        }

        private static TMP_FontAsset Asset(string weight)
        {
            string path = Folder + "/Poppins-" + weight + " SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing != null)
            {
                return existing;
            }

            var font = AssetDatabase.LoadAssetAtPath<Font>(Folder + "/Poppins-" + weight + ".ttf");
            if (font == null)
            {
                throw new System.InvalidOperationException("Poppins-" + weight + ".ttf is missing from " + Folder);
            }

            // Dynamic, so a glyph outside the prefill is still drawn; the source font ships with it.
            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            asset.name = "Poppins-" + weight + " SDF";
            AssetDatabase.CreateAsset(asset, path);
            asset.atlasTexture.name = asset.name + " Atlas";
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            asset.TryAddCharacters(Prefill, out string missing);
            if (missing.Length > 0)
            {
                Debug.Log("Poppins-" + weight + " has no glyph for: " + missing);
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return asset;
        }
    }
}

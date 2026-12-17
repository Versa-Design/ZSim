#nullable enable
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Unity.App;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Zycle brand in the app: the sprites under Assets/ZSim/Art/Brand,
    /// the splash overlay, the Home header logo, the HUD corner mark, the app icons, and no Unity splash.
    /// </summary>
    public static class BrandSetup
    {
        public const string Folder = "Assets/ZSim/Art/Brand";
        public const string HorizontalWhite = Folder + "/zycle-horizontal-white-1381.png";
        public const string Mark = Folder + "/zycle-mark-512.png";
        public const string MarkSmall = Folder + "/zycle-mark-192.png";
        public const string AppIcon = Folder + "/zycle-app-icon-1024.png";
        public static readonly Color Background = new Color32(0x0B, 0x0B, 0x0D, 0xFF);

        public static Sprite? Sprite(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null && AssetDatabase.LoadAssetAtPath<Texture2D>(path) != null)
            {
                // Imported before AssetImportRules knew the folder: bring it in again as a sprite.
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Debug.Log("brand asset reimported as a sprite: " + path + (sprite != null ? string.Empty : " (still no sprite)"));
            }

            return sprite;
        }

        /// <summary>The loading screen's pictures (point 9): an asset in Demo/Resources that refers to the mark and the wordmark.</summary>
        public static void CreateLoadingArt()
        {
            const string path = "Assets/ZSim/Demo/Resources/" + ZSim.Unity.App.LoadingScreenArt.ResourceName + ".asset";
            var art = AssetDatabase.LoadAssetAtPath<ZSim.Unity.App.LoadingScreenArt>(path);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<ZSim.Unity.App.LoadingScreenArt>();
                AssetDatabase.CreateAsset(art, path);
            }

            art.Set(Sprite(Mark), Sprite(HorizontalWhite));
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
        }

        /// <summary>No Unity splash; ZSim's own splash is a scene overlay.</summary>
        public static void DisableUnitySplash()
        {
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
        }

        /// <summary>The app icon on every platform from the 1024 px brand icon, and the Android adaptive icon with the mark in front of the brand background.</summary>
        public static void ApplyIcons()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIcon);
            var mark = AssetDatabase.LoadAssetAtPath<Texture2D>(Mark);
            if (icon == null)
            {
                Debug.LogWarning("app icon missing: " + AppIcon);
                return;
            }

            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            foreach (NamedBuildTarget target in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.Android, NamedBuildTarget.iOS })
            {
                PlatformIconKind[] kinds = PlayerSettings.GetSupportedIconKinds(target);
                foreach (PlatformIconKind kind in kinds)
                {
                    PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(target, kind);
                    bool adaptive = kind.ToString().ToLowerInvariant().Contains("adaptive");
                    foreach (PlatformIcon platformIcon in icons)
                    {
                        if (adaptive && mark != null && platformIcon.maxLayerCount >= 2)
                        {
                            platformIcon.SetTextures(icon, mark);
                        }
                        else
                        {
                            platformIcon.SetTexture(icon);
                        }
                    }

                    PlayerSettings.SetPlatformIcons(target, kind, icons);
                }
            }

            Debug.Log("app icons set from " + AppIcon + (mark != null ? " with the adaptive foreground from " + Mark : string.Empty));
        }

        /// <summary>The splash overlay on top of a canvas: brand background, the logo at 45 % of the width (70 % on phones), fades driven by SplashOverlay.</summary>
        public static void AddSplash(Transform canvasRoot)
        {
            Sprite? logo = Sprite(HorizontalWhite);
            var splash = new GameObject("SplashPanel", typeof(RectTransform));
            splash.transform.SetParent(canvasRoot, false);
            var rect = (RectTransform)splash.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image back = splash.AddComponent<Image>();
            back.color = Background;
            back.raycastTarget = true;
            CanvasGroup group = splash.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            if (logo != null)
            {
                float width = 0.45f * 1920f;
                float height = width * logo.rect.height / logo.rect.width;
                RectTransform image = UiBuilder.Icon(splash.transform, "Logo", logo, Color.white, UiBuilder.Middle, Vector2.zero, new Vector2(width, height));
                image.GetComponent<Image>().preserveAspect = true;
            }

            SplashOverlay overlay = splash.AddComponent<SplashOverlay>();
            var so = new SerializedObject(overlay);
            so.FindProperty("group").objectReferenceValue = group;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The horizontal logo as an Image of a given height (width from the sprite's aspect), or null without the asset.</summary>
        public static RectTransform? Logo(Transform parent, string name, Vector2 anchor, Vector2 position, float height)
        {
            Sprite? logo = Sprite(HorizontalWhite);
            if (logo == null)
            {
                return null;
            }

            float width = height * logo.rect.width / logo.rect.height;
            RectTransform rect = UiBuilder.Icon(parent, name, logo, Color.white, anchor, position, new Vector2(width, height));
            rect.GetComponent<Image>().preserveAspect = true;
            return rect;
        }

        /// <summary>The mark as a watermark: square of the given height at 55 % opacity.</summary>
        public static RectTransform? Watermark(Transform parent, Vector2 anchor, Vector2 position, float height)
        {
            Sprite? mark = Sprite(MarkSmall) ?? Sprite(Mark);
            if (mark == null)
            {
                return null;
            }

            float width = height * mark.rect.width / mark.rect.height;
            RectTransform rect = UiBuilder.Icon(parent, "Watermark", mark, new Color(1f, 1f, 1f, 0.55f), anchor, position, new Vector2(width, height));
            rect.GetComponent<Image>().preserveAspect = true;
            return rect;
        }
    }
}

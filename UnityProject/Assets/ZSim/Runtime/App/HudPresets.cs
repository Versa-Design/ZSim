#nullable enable
using System;
using UnityEngine;

namespace ZSim.Unity.App
{
    /// <summary>The HUD presets that the demo HUD builds (the TV preset is not built yet).</summary>
    public enum HudPreset
    {
        Minimal = 0,
        Standard = 1,
        DataRich = 2,
    }

    /// <summary>
    /// The chosen HUD preset, stored in PlayerPrefs under zsim.hud.preset as its display name (Minimal, Standard,
    /// Data-rich). Settings on Home and the pause menu write it; the ride HUD applies it when it starts.
    /// </summary>
    public static class HudPresets
    {
        public const string Key = "zsim.hud.preset";
        public static readonly string[] Names = { "Minimal", "Standard", "Data-rich" };
        public static readonly HudPreset[] All = { HudPreset.Minimal, HudPreset.Standard, HudPreset.DataRich };

        public static HudPreset Current
        {
            get => Parse(PlayerPrefs.GetString(Key, Names[(int)HudPreset.Standard]));
            set
            {
                PlayerPrefs.SetString(Key, Name(value));
                PlayerPrefs.Save();
            }
        }

        /// <summary>PlayerPrefs key of the minimap setting (1 shown, 0 hidden).</summary>
        public const string MapKey = "zsim.hud.map";

        /// <summary>
        /// True when the ride shows the minimap (Settings on Home). On by default; the
        /// Minimal preset and split screen never show it.
        /// </summary>
        public static bool MapShown
        {
            get => PlayerPrefs.GetInt(MapKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(MapKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static string Name(HudPreset preset)
        {
            return Names[Mathf.Clamp((int)preset, 0, Names.Length - 1)];
        }

        public static HudPreset Parse(string? name)
        {
            for (int i = 0; i < Names.Length; i++)
            {
                if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return (HudPreset)i;
                }
            }

            return HudPreset.Standard;
        }
    }
}

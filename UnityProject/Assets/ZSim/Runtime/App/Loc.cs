#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;

namespace ZSim.Unity.App
{
    /// <summary>The two languages of version 1.</summary>
    public enum AppLanguage
    {
        English,
        Spanish,
    }

    /// <summary>
    /// The app's texts and number format. Texts come from the Unity Localization string tables built from
    /// Assets/ZSim/Localization/strings.csv (keys) and content.csv (workout and route text keyed by its English source)
    /// by <c>LocalizationSetup</c>. The language is a device setting (PlayerPrefs <see cref="LanguageKey"/>); the first
    /// start follows the system language; <c>-zsimLang es|en</c> overrides both for scripted captures. The number format
    /// follows the app language, not the regional settings: the main thread's culture is es-ES or en-GB. Files for
    /// machines (profiles, routes, FIT) already write with the invariant culture.
    /// </summary>
    public static class Loc
    {
        public const string UiTable = "UI";
        public const string ContentTable = "Content";
        public const string LanguageKey = "zsim.language";

        private static readonly HashSet<string> Reported = new HashSet<string>();
        private static StringTable? ui;
        private static StringTable? content;
        private static bool ready;

        /// <summary>Raised after <see cref="SetLanguage"/>; Home reloads itself so every runtime-built text follows.</summary>
        public static event Action? Changed;

        public static AppLanguage Language { get; private set; } = AppLanguage.English;

        /// <summary>es-ES or en-GB: decimal comma or point, used by every ToString on the main thread.</summary>
        public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-GB");

        public static string Code => CodeOf(Language);

        public static string CodeOf(AppLanguage language) => language == AppLanguage.Spanish ? "es" : "en";

        /// <summary>The saved choice, null before the rider picks one.</summary>
        public static AppLanguage? StoredLanguage
        {
            get
            {
                string stored = PlayerPrefs.GetString(LanguageKey, "");
                return stored == "es" ? AppLanguage.Spanish : stored == "en" ? AppLanguage.English : (AppLanguage?)null;
            }
        }

        /// <summary>Spanish when the system speaks Spanish, Catalan or Basque; English otherwise.</summary>
        public static AppLanguage SystemDefault
        {
            get
            {
                SystemLanguage system = Application.systemLanguage;
                return system == SystemLanguage.Spanish || system == SystemLanguage.Catalan || system == SystemLanguage.Basque
                    ? AppLanguage.Spanish
                    : AppLanguage.English;
            }
        }

        /// <summary>-zsimLang, then the saved choice, then the system language.</summary>
        public static AppLanguage StartLanguage
        {
            get
            {
                string[] args = ZSim.Unity.App.AppFlow.Args;
                for (int i = 0; i < args.Length - 1; i++)
                {
                    if (args[i] == "-zsimLang")
                    {
                        return args[i + 1].StartsWith("es", StringComparison.OrdinalIgnoreCase) ? AppLanguage.Spanish : AppLanguage.English;
                    }
                }

                return StoredLanguage ?? SystemDefault;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            ready = false;
            Reported.Clear();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        /// <summary>Loads the settings and both tables of the start language (blocking; they are small and preloaded).</summary>
        public static void Ensure()
        {
            if (ready)
            {
                return;
            }

            ready = true;
            Select(StartLanguage);
        }

        /// <summary>Saves the choice and switches texts and number format; open screens must rebuild their runtime texts.</summary>
        public static void SetLanguage(AppLanguage language)
        {
            Ensure();
            PlayerPrefs.SetString(LanguageKey, CodeOf(language));
            PlayerPrefs.Save();
            Select(language);
            Changed?.Invoke();
        }

        /// <summary>The text for a key of strings.csv; the key itself (and one warning) when it is missing.</summary>
        public static string T(string key)
        {
            Ensure();
            string? value = ui?.GetEntry(key)?.Value;
            if (string.IsNullOrEmpty(value))
            {
                Report(key);
                return key;
            }

            return value!;
        }

        /// <summary>The text for a key with {0}, {1}... filled in, numbers in the app language's format.</summary>
        public static string T(string key, params object[] args)
        {
            string format = T(key);
            try
            {
                return string.Format(Culture, format, args);
            }
            catch (FormatException)
            {
                Report(key + " (format)");
                return format;
            }
        }

        /// <summary>A place in the app language: "1st", "2nd", "3rd", "11th" in English, "1.º" in Spanish.</summary>
        public static string Ordinal(int place)
        {
            if (Language == AppLanguage.Spanish)
            {
                return place + ".º";
            }

            int tens = place % 100;
            string suffix = tens >= 11 && tens <= 13 ? "th" : (place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return place + suffix;
        }

        /// <summary>Workout and route text by its English source: the translation when content.csv has one, else the source (imported .zwo files).</summary>
        public static string Text(string source)
        {
            if (string.IsNullOrEmpty(source))
            {
                return source;
            }

            Ensure();
            string? value = content?.GetEntry(source)?.Value;
            return string.IsNullOrEmpty(value) ? source : value!;
        }

        /// <summary>Applies every <see cref="LocalizedLabel"/> of a scene, inactive panels included.</summary>
        public static void ApplyLabels(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (LocalizedLabel label in root.GetComponentsInChildren<LocalizedLabel>(true))
                {
                    label.Apply();
                }
            }
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyLabels(scene);
        }

        private static void Select(AppLanguage language)
        {
            Language = language;
            Culture = CultureInfo.GetCultureInfo(language == AppLanguage.Spanish ? "es-ES" : "en-GB");
            CultureInfo.CurrentCulture = Culture;
            CultureInfo.CurrentUICulture = Culture;
            CultureInfo.DefaultThreadCurrentCulture = Culture;
            CultureInfo.DefaultThreadCurrentUICulture = Culture;

            ui = null;
            content = null;
            if (LocalizationSettings.GetInstanceDontCreateDefault() == null)
            {
                Debug.LogWarning("ZSim localisation: no Localization settings; texts show their keys (run LocalizationSetup)");
                return;
            }

            try
            {
                LocalizationSettings.InitializationOperation.WaitForCompletion();
                Locale? locale = LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(CodeOf(language)));
                if (locale == null)
                {
                    Debug.LogWarning("ZSim localisation: no locale '" + CodeOf(language) + "'");
                    return;
                }

                if (LocalizationSettings.SelectedLocale != locale)
                {
                    LocalizationSettings.SelectedLocale = locale;
                }

                ui = LocalizationSettings.StringDatabase.GetTable(UiTable, locale);
                content = LocalizationSettings.StringDatabase.GetTable(ContentTable, locale);
                Debug.Log("ZSim localisation: " + CodeOf(language) + ", " + (ui != null ? ui.Count : 0) + " texts, " + (content != null ? content.Count : 0) + " content texts");
            }
            catch (Exception e)
            {
                Debug.LogWarning("ZSim localisation: tables not loaded (" + e.Message + ")");
            }
        }

        private static void Report(string key)
        {
            if (Reported.Add(key))
            {
                Debug.LogWarning("ZSim localisation: missing text '" + key + "' (" + Code + ")");
            }
        }
    }

    /// <summary>Startup selector stored in the Localization settings: the same choice as <see cref="Loc.StartLanguage"/>.</summary>
    [Serializable]
    public sealed class ZSimLocaleSelector : UnityEngine.Localization.Settings.IStartupLocaleSelector
    {
        public Locale GetStartupLocale(ILocalesProvider availableLocales)
        {
            return availableLocales.GetLocale(new LocaleIdentifier(Loc.CodeOf(Loc.StartLanguage)));
        }
    }
}

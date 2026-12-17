#nullable enable
using System;
using System.IO;
using UnityEngine;
using ZSim.Core.Profiles;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The riders of this device (core <see cref="ProfileStore"/>) saved as persistentDataPath/profiles.json: name,
    /// FTP, weight, units and zones of the active rider for the rides, the HUD and the workouts. The first start
    /// takes the FTP the app kept before profiles existed (PlayerPrefs zsim.rider.ftp).
    /// </summary>
    public static class Riders
    {
        public const string FileName = "profiles.json";
        private const string LegacyFtpKey = "zsim.rider.ftp";

        private static ProfileStore? store;

        /// <summary>Raised after every save (a profile edited, added, removed or switched).</summary>
        public static event Action? Changed;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static ProfileStore Store
        {
            get
            {
                if (store == null)
                {
                    store = Load();
                }

                return store;
            }
        }

        public static RiderProfile Active => Store.Active;

        /// <summary>The active rider's FTP; setting it saves.</summary>
        public static int FtpW
        {
            get => Active.FtpW;
            set
            {
                Active.FtpW = value;
                Save();
            }
        }

        public static double WeightKg => Active.WeightKg;

        public static UnitSystem Units => Active.Units;

        public static ZoneScheme Zones => Active.Zones;

        /// <summary>
        /// The active rider's sex, height and weight (the Garage's Body tab), clamped by the profile. With
        /// <paramref name="save"/> false the change waits for the next <see cref="Save"/> (a slider being dragged).
        /// </summary>
        public static void SetBody(Sex sex, int heightCm, double weightKg, bool save = true)
        {
            RiderProfile rider = Active;
            rider.Sex = sex;
            rider.HeightCm = heightCm;
            rider.WeightKg = weightKg;
            if (save)
            {
                Save();
            }
        }

        /// <summary>A distance in the active rider's units: "2.0 km" or "1.2 mi".</summary>
        public static string Distance(double metres, string format = "0.0")
        {
            return ZSim.Core.Profiles.Units.Distance(metres, Active.Units).ToString(format) + " " + ZSim.Core.Profiles.Units.DistanceUnit(Active.Units);
        }

        /// <summary>A short distance: metres (feet) under 1 km (0.6 mi), else as <see cref="Distance"/> with one decimal.</summary>
        public static string ShortDistance(double metres)
        {
            ZSim.Core.Profiles.UnitSystem units = Active.Units;
            bool far = units == ZSim.Core.Profiles.UnitSystem.Imperial ? metres >= 1609.344 * 0.6 : metres >= 1000.0;
            return far
                ? Distance(metres, "0.0")
                : ZSim.Core.Profiles.Units.Height(metres, units).ToString("0") + " " + ZSim.Core.Profiles.Units.HeightUnit(units);
        }

        /// <summary>A climb in the active rider's units: "40 m up" or "131 ft up" (app.climb).</summary>
        public static string Climb(double metres)
        {
            return Loc.T("app.climb", ZSim.Core.Profiles.Units.Height(metres, Active.Units).ToString("0"), ZSim.Core.Profiles.Units.HeightUnit(Active.Units));
        }

        /// <summary>A rider's name for display: the default name "Rider" in the app language, any other name as typed.</summary>
        public static string DisplayName(RiderProfile rider)
        {
            return rider.Name == RiderProfile.DefaultName ? Loc.T("app.rider.default") : rider.Name;
        }

        /// <summary>Writes the store (through a temporary file, so a crash never leaves half a file) and tells the screens.</summary>
        public static void Save()
        {
            try
            {
                string path = FilePath;
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, Store.ToJson());
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("App", "profiles not saved: " + exception.Message);
            }

            Changed?.Invoke();
        }

        private static ProfileStore Load()
        {
            string path = FilePath;
            if (File.Exists(path))
            {
                try
                {
                    ProfileStore read = ProfileStore.Parse(File.ReadAllText(path));
                    ZSimRuntime.Log.Info("App", "profiles: " + read.Profiles.Count + ", active " + read.Active.Name);
                    return read;
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    ZSimRuntime.Log.Warning("App", "profiles not read: " + exception.Message);
                    return new ProfileStore();
                }
            }

            var created = new ProfileStore();
            if (PlayerPrefs.HasKey(LegacyFtpKey))
            {
                created.Active.FtpW = PlayerPrefs.GetInt(LegacyFtpKey, RiderProfile.DefaultFtpW);
            }

            store = created;
            Save();
            ZSimRuntime.Log.Info("App", "profiles: created " + path + " (FTP " + created.Active.FtpW + " W)");
            return created;
        }
    }
}

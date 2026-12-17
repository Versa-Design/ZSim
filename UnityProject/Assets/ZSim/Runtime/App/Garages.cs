#nullable enable
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Physics;
using ZSim.Core.Profiles;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The garages of this device (core <see cref="GarageStore"/>) saved as persistentDataPath/garage.json, next to the
    /// profiles: three presets per rider and the active one. A missing or unreadable file gives every
    /// rider the default presets, the first of them the reference bike every rider rode before the garage.
    /// </summary>
    public static class Garages
    {
        public const string FileName = "garage.json";

        private static GarageStore? store;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        public static GarageStore Store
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

        /// <summary>The active rider's garage.</summary>
        public static RiderGarage Active => Store.For(Riders.Active.Id);

        /// <summary>
        /// The player's physics for the next ride: the active rider's weight and height on the active preset's bike,
        /// or, on the Home DEMO ride, the reference bike (the profile's weight, the reference height).
        /// </summary>
        public static RiderSetup PlayerSetup(bool demoRide)
        {
            if (demoRide)
            {
                return new RiderSetup(Riders.WeightKg, RiderSetup.Reference.HeightM, RiderSetup.Reference.BikeMassKg);
            }

            return GarageSetup.ToRiderSetup(Active.Active, Riders.Active, Catalog);
        }

        /// <summary>A preset's name as the rider sees it: as renamed, or its default (Bike 1, Bike 2, Bike 3) in the app language.</summary>
        public static string PresetName(int index)
        {
            string? name = Active.Presets[Math.Max(0, Math.Min(RiderGarage.PresetCount - 1, index))].Name;
            return string.IsNullOrEmpty(name)
                ? Loc.T("garage.preset." + RiderGarage.DefaultNameKey(index).Substring("garage.preset.".Length))
                : name!;
        }

        /// <summary>"Road · Endurance": the active preset's name (as renamed, or its default) and its frame, for the Routes card and the pause menu.</summary>
        public static string BikeName(bool demoRide)
        {
            RiderGarage garage = Active;
            int index = demoRide ? 0 : garage.ActiveIndex;
            AvatarConfig config = demoRide ? AvatarConfig.Reference() : garage.Active;
            // The keys are core's (RiderGarage.DefaultNameKey, CatalogItem.NameKey), written here with their literal prefixes
            // so the localisation check sees them used.
            string preset = demoRide || string.IsNullOrEmpty(config.Name)
                ? Loc.T("garage.preset." + RiderGarage.DefaultNameKey(index).Substring("garage.preset.".Length))
                : config.Name!;
            CatalogItem? frame = Catalog.Find(config.Frame, ItemCategory.Frame);
            return Loc.T("ride.bike", preset, frame != null ? Loc.T("garage.item." + frame.Id) : config.Frame);
        }

        /// <summary>Writes the store through a temporary file, as <see cref="Riders.Save"/> does.</summary>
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
                ZSimRuntime.Log.Warning("App", "garage not saved: " + exception.Message);
            }
        }

        /// <summary>Forgets the loaded store so the next use reads the file again (tests).</summary>
        public static void Reload()
        {
            store = null;
        }

        private static GarageStore Load()
        {
            string path = FilePath;
            if (!File.Exists(path))
            {
                return new GarageStore(Catalog);
            }

            try
            {
                GarageStore read = GarageStore.Parse(File.ReadAllText(path), Catalog);
                ZSimRuntime.Log.Info("App", "garage: " + read.RiderIds.Count() + " riders");
                return read;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("App", "garage not read: " + exception.Message);
                return new GarageStore(Catalog);
            }
        }
    }
}

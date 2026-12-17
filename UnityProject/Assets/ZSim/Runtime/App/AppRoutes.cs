#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Import;
using ZSim.Core.Routes.Library;
using ZSim.Core.Workouts;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The app's routes, a core <see cref="RouteCatalog"/>: the built-in <see cref="RouteLibrary"/> (the authored
    /// city, mountain and sea routes and the Grand Tour profile approximations), the demo fixtures (the Coast Loop
    /// the demo rides, two synthetic GPX files) and the rider's drop folder, persistentDataPath/routes, whose GPX
    /// and route.json files <see cref="RouteFolderImporter"/> lists under Custom each time the Routes screen opens.
    /// </summary>
    public static class AppRoutes
    {
        public const string CustomFolderName = "routes";
        private static RouteCatalog? catalog;
        private static RouteLibrary? customLibrary;
        private static bool fixturesAdded;

        /// <summary>Where the rider drops GPX and route.json files; created on first use and shown on the Routes screen.</summary>
        public static string CustomFolder => Path.Combine(Application.persistentDataPath, CustomFolderName);

        /// <summary>The last import of the drop folder, failures included, for the Routes screen; null before the first one.</summary>
        public static RouteFolderImportReport? LastImport { get; private set; }

        /// <summary>The catalog, created on first use with the built-in library.</summary>
        public static RouteCatalog Catalog
        {
            get
            {
                if (catalog == null)
                {
                    catalog = new RouteCatalog();
                    catalog.AddLibrary(RouteLibrary.CreateBuiltIn());

                    // The single roads of every hero world, which a junction leads onto when the rider turns off a route:
                    // known to the ride, never listed on the Routes screen.
                    foreach (ZSim.Core.Routes.Worlds.HeroWorld world in ZSim.Core.Routes.Worlds.HeroWorlds.All)
                    {
                        foreach (RouteTrack road in world.Network.LinkTracks)
                        {
                            catalog.Add(road);
                        }

                        // The turn-ins of the forks, so riders on them are drawn on them.
                        foreach (RouteTrack turnIn in world.Network.TurnIns)
                        {
                            catalog.Add(turnIn);
                        }
                    }
                }

                return catalog;
            }
        }

        /// <summary>Registers the demo fixtures once: the Coast Loop (known to the ride, not listed) and the synthetic GPX files under Custom.</summary>
        public static void AddFixtures(TextAsset? coastLoopJson, IReadOnlyList<TextAsset> gpxAssets)
        {
            if (fixturesAdded)
            {
                return;
            }

            fixturesAdded = true;
            var fixtures = new RouteLibrary();
            if (coastLoopJson != null)
            {
                try
                {
                    RouteTrack coast = RouteJson.Parse(coastLoopJson.text);
                    // Known to the ride, never listed (point 4): the scripted runs still ride it.
                    Catalog.Add(coast);
                }
                catch (Exception e)
                {
                    ZSimRuntime.Log.Warning("Routes", "coast loop fixture skipped: " + e.Message);
                }
            }

            foreach (TextAsset asset in gpxAssets)
            {
                try
                {
                    string id = RouteFolderImporter.IdForFile(asset.name);
                    GpxImportResult imported = GpxImporter.Import(asset.text, new GpxImportOptions { Id = id, Name = Pretty(asset.name) });
                    RouteTrack route = imported.Route;
                    fixtures.Register(new RouteDescriptor(route.Id, route.Name, RouteCategory.Custom, RouteFolderImporter.GuessWorldTheme(route), route.LengthM, route.AscentM,
                        RouteDifficulty.Estimate(route), "A synthetic GPX fixture from the ZSim test data, imported at 5 m steps with smoothed elevation.", RouteSourceKind.GpxImport,
                        "Synthetic GPX fixture (ZSim testdata), not a recorded ride.", route.IsClosedLoop), route);
                }
                catch (Exception e)
                {
                    ZSimRuntime.Log.Warning("Routes", "GPX fixture " + asset.name + " skipped: " + e.Message);
                }
            }

            Catalog.AddLibrary(fixtures);
        }

        /// <summary>Re-reads the drop folder into a fresh Custom library (creating the folder), logging the files that could not be read.</summary>
        public static void RefreshCustomFolder()
        {
            RouteCatalog current = Catalog;
            if (customLibrary != null)
            {
                current.RemoveLibrary(customLibrary);
            }

            customLibrary = new RouteLibrary();
            try
            {
                Directory.CreateDirectory(CustomFolder);
                LastImport = new RouteFolderImporter().ImportFolder(CustomFolder, customLibrary);
                foreach (RouteFileImportResult failure in LastImport.Failures)
                {
                    ZSimRuntime.Log.Warning("Routes", "custom route " + failure.FileName + " skipped: " + failure.Error);
                }
            }
            catch (Exception e)
            {
                LastImport = null;
                ZSimRuntime.Log.Warning("Routes", "custom routes folder " + CustomFolder + ": " + e.Message);
            }

            current.AddLibrary(customLibrary);
        }

        /// <summary>The track of a listed route, built on first use (a synthetic road takes a moment); null when the id is unknown.</summary>
        public static RouteTrack? Load(RouteDescriptor descriptor)
        {
            return Catalog.TryGetRoute(descriptor.Id, out RouteTrack? route) ? route : null;
        }

        public static string Label(RouteCategory category)
        {
            switch (category)
            {
                case RouteCategory.CostaAzahar: return Loc.T("routes.category.w1");
                case RouteCategory.AltaMontana: return Loc.T("routes.category.w2");
                case RouteCategory.Others: return Loc.T("routes.category.others");
                case RouteCategory.GrandTours: return Loc.T("routes.category.grandtours");
                default: return Loc.T("routes.category.custom");
            }
        }

        public static string Label(RouteWorldTheme theme)
        {
            switch (theme)
            {
                case RouteWorldTheme.City: return Loc.T("routes.theme.city");
                case RouteWorldTheme.Mountain: return Loc.T("routes.theme.mountain");
                default: return Loc.T("routes.theme.coast");
            }
        }

        /// <summary>The source label every list row and detail card shows; Grand Tour entries are profile approximations and say so.</summary>
        public static string SourceLabel(RouteSourceKind source)
        {
            switch (source)
            {
                case RouteSourceKind.Authored: return Loc.T("routes.source.authored");
                case RouteSourceKind.ProfileApproximation: return Loc.T("routes.source.approximation");
                default: return Loc.T("routes.source.gpx");
            }
        }

        private static string Pretty(string fileName)
        {
            string name = fileName.Replace(".gpx", string.Empty).Replace('-', ' ').Replace('_', ' ');
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
        }
    }

    /// <summary>How a ride from the Routes screen is ridden; workouts and tests come from the Workouts panel.</summary>
    public enum RideStyle
    {
        /// <summary>Ride on: no finish on a loop, the end of the road on a point-to-point route.</summary>
        FreeRide,

        /// <summary>The route to its finish (its end, or <see cref="RideSession.Laps"/> laps of a loop): finish banner, route best.</summary>
        Route,

        /// <summary>Ride the route by the physics while the bike holds <see cref="RideSession.WattLockTargetW"/>.</summary>
        WattLock,

        /// <summary>Ride with a pacer at <see cref="RideSession.PacerWkg"/> and its group.</summary>
        PacePartner,

        /// <summary>An instant race against an NPC field: <see cref="RideSession.RaceCategory"/> and the race options.</summary>
        Race,

        /// <summary>Solo against the clock, no draft, splits; the ghost of the rider's best when there is one.</summary>
        TimeTrial,
    }

    /// <summary>What the next ride uses: the route the picker chose (null means the demo Coast Loop), how to ride it, and the workout, if any.</summary>
    public static class RideSession
    {
        public const int MaxLaps = 10;

        public static RouteDescriptor? SelectedRoute { get; set; }

        /// <summary>How the next route ride is ridden (the Routes card's mode row).</summary>
        public static RideStyle Style { get; set; } = RideStyle.FreeRide;

        /// <summary>True for Home's DEMO ride: the player keeps the reference bike, not the garage's active preset.</summary>
        public static bool DemoRide { get; set; }

        /// <summary>Laps of a loop in the Route style, 1 to <see cref="MaxLaps"/>.</summary>
        public static int Laps { get; set; } = 1;

        /// <summary>The Watt Lock target, W; 0 until chosen (then 65 % of FTP, rounded to 5 W).</summary>
        public static int WattLockTargetW { get; set; }

        /// <summary>The Watt Lock target to use: the chosen one, or 65 % of the rider's FTP.</summary>
        public static int WattLockOrDefaultW => WattLockTargetW > 0 ? WattLockTargetW : Math.Max(50, (int)Math.Round(Riders.FtpW * 0.65 / 5.0) * 5);

        /// <summary>Riders who ride with the pacer (6 to 15).</summary>
        public const int PacerCompanions = 6;

        /// <summary>The pace partner's W/kg: one of the catalogue's six pacers (1.5 to 4.0).</summary>
        public static double PacerWkg { get; set; } = 2.5;

        /// <summary>The pacer eases off or pushes to keep the rider within <see cref="RubberBandGapM"/>.</summary>
        public static bool RubberBand { get; set; } = true;

        /// <summary>The rubber band's largest gap, m (10 to 200, in steps of 10).</summary>
        public static int RubberBandGapM { get; set; } = 40;

        public const int MinRubberBandGapM = 10;
        public const int MaxRubberBandGapM = 200;

        /// <summary>A time trial or route ride is ridden against the ghost of the rider's best when one exists.</summary>
        public static bool AgainstBest { get; set; } = true;

        public const int MinRaceField = 20;
        public const int MaxRaceField = 60;

        /// <summary>The race category; null until chosen, then the rider's own (fixed W/kg bands) is suggested.</summary>
        public static ZSim.Core.Npc.RaceCategory? RaceCategoryChosen { get; set; }

        /// <summary>The category of the next race: the one chosen, or the rider's own by FTP and weight.</summary>
        public static ZSim.Core.Npc.RaceCategory RaceCategory => RaceCategoryChosen ?? RiderCategory;

        /// <summary>The rider's own category (its FTP in W/kg in the fixed bands).</summary>
        public static ZSim.Core.Npc.RaceCategory RiderCategory => ZSim.Core.Npc.RaceFieldGenerator.CategoryFor(Riders.FtpW / Math.Max(30.0, Riders.WeightKg));

        /// <summary>NPC riders in the race, 20 to 60.</summary>
        public static int RaceField { get; set; } = 40;

        /// <summary>No drafting for anyone.</summary>
        public static bool RaceOfTruth { get; set; }

        /// <summary>The split-screen boosts in the race, the field included; off by default.</summary>
        public static bool RaceBoosts { get; set; }

        /// <summary>The workout the next ride runs (ERG targets on a flat road); null for a free ride.</summary>
        public static Workout? SelectedWorkout { get; set; }
    }
}

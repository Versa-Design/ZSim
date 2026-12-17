#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>
    /// W1 "Costa d'Azahar": a fictional Mediterranean coast inspired by Valencia, sea to the east.
    /// A one-way town circuit with the start line on the Passeig; a coast road north to the cove of Cap Blanc over a headland;
    /// an inland road through orange groves to Creu de l'Horta, the climb to Alt de la Serra and the descent of hairpins down to
    /// Cap Blanc; a back road from Creu de l'Horta to Cap Blanc; a flat road south through rice fields to Marjal and a one-way loop
    /// round its lagoon. About 43 km of road, eight routes from 2.6 to 45 km, two KOMs, three sprints and the criterium lap.
    /// Coordinates: x east, z north, metres; the town circuit is centred on the origin.
    /// </summary>
    public static class W1CostaAzahar
    {
        public const string WorldId = "w1";

        public const string CircuitRouteId = "w1_vila_criterium";

        private static readonly Lazy<WorldNetwork> LazyNetwork = new Lazy<WorldNetwork>(() => WorldNetworkBuilder.Build(CreateMap()));

        private const string Attribution = "Original ZSim route by Zycle in the fictional world Mediterranean Coast (W1), not modelled on a real road.";

        /// <summary>What the Routes screen lists, in the map's order; length and ascent are the built tracks' (a core test keeps them so).</summary>
        public static readonly IReadOnlyList<RouteDescriptor> Descriptors = new[]
        {
            Describe(CircuitRouteId, "Vila Criterium", 2557, 1, 1, true, "A 2.6 km one-way circuit through the streets of Vila, start and finish on the seafront Passeig. Flat and fast, ridden lap after lap like a criterium, with the Passeig sprint to the line."),
            Describe("w1_serra_climb", "Serra Climb", 11518, 418, 2, false, "From the Passeig through the orange groves to Creu de l'Horta, then 6 km at 6 % with hairpins to Alt de la Serra, 420 m above the sea. It ends at the summit."),
            Describe("w1_marjal_loop", "Marjal Loop", 15769, 4, 1, true, "Flat and open: south through the rice fields to Marjal, once round the lagoon with the Marjal sprint, and back into town."),
            Describe("w1_horta_loop", "Horta Loop", 18507, 156, 1, true, "Inland through the orange groves, over the back road to the cove of Cap Blanc, up the headland KOM and home along the coast."),
            Describe("w1_cap_blanc_loop", "Cap Blanc Loop", 20186, 157, 1, true, "The Horta Loop the other way round: north along the beach and the cliffs to Cap Blanc, then back inland through the groves."),
            Describe("w1_serra_loop", "Serra Loop", 26537, 469, 2, true, "The big one: the groves, the 6 km climb to Alt de la Serra, the hairpins down to Cap Blanc, the headland and the coast road home."),
            Describe("w1_costa_marjal", "Costa i Marjal", 34276, 159, 1, true, "The Marjal Loop and then the Horta Loop: the lagoon and the rice fields, the groves and the coast in one ride."),
            Describe("w1_gran_fondo", "Mediterranean Coast Gran Fondo", 44863, 473, 2, true, "All of the Mediterranean Coast in one ride: a lap of the town, the Marjal Loop and the Serra Loop, with both KOMs and every sprint."),
        };

        /// <summary>The network, built on first use (deterministic, about a tenth of a second).</summary>
        public static WorldNetwork Network
        {
            get { return LazyNetwork.Value; }
        }

        public static WorldMap CreateMap()
        {
            var places = new[]
            {
                new WorldPlace("passeig", "Vila", 400, -60, 4, isVillage: true),
                new WorldPlace("vila_sud", "Vila", 100, -250, 4, isVillage: true),
                new WorldPlace("vila_oest", "Vila", -400, 0, 5, isVillage: true),
                new WorldPlace("vila_nord", "Vila", 200, 250, 4, isVillage: true),
                new WorldPlace("cap_blanc", "Cap Blanc", 900, 6200, 4),
                new WorldPlace("creu_horta", "Creu de l'Horta", -2220, 2960, 60),
                new WorldPlace("alt_serra", "Alt de la Serra", -3840, 5480, 420),
                new WorldPlace("marjal", "Marjal", 200, -2900, 2),
            };

            var links = new[]
            {
                // The town circuit, one-way and clockwise: south along the Passeig, west, north, east. Ridden as Vila Criterium.
                Town("town_pm", "Passeig", "passeig", "vila_sud", new WorldCorner(400, -250, 20)),
                Town("town_mg", "Carrer del Sud", "vila_sud", "vila_oest", new WorldCorner(-400, -250, 20)),
                Town("town_gc", "Carrer de l'Oest", "vila_oest", "vila_nord", new WorldCorner(-400, 250, 20)),
                Town("town_cp", "Carrer del Nord", "vila_nord", "passeig", new WorldCorner(400, 250, 20)),
                new WorldLink(
                    "coast",
                    "Carretera de la Costa",
                    "vila_nord",
                    "cap_blanc",
                    new[]
                    {
                        new WorldCorner(200, 600, 60), new WorldCorner(550, 1100, 150), new WorldCorner(780, 1900, 250),
                        new WorldCorner(500, 2700, 250), new WorldCorner(380, 3300, 250), new WorldCorner(700, 3950, 200),
                        new WorldCorner(860, 4600, 120), new WorldCorner(540, 5150, 100), new WorldCorner(1450, 5400, 90),
                        new WorldCorner(1560, 5900, 70), new WorldCorner(1300, 6050, 60),
                    },
                    new[]
                    {
                        new WorldHeight(300, 3), new WorldHeight(3300, 3), new WorldHeight(3950, 15), new WorldHeight(4550, 10),
                        new WorldHeight(5300, 18), new WorldHeight(-900, 49),
                    },
                    WorldBiome.Coast,
                    7.0),
                new WorldLink(
                    "grove",
                    "Camí de l'Horta",
                    "vila_oest",
                    "creu_horta",
                    new[]
                    {
                        new WorldCorner(-850, 0, 80), new WorldCorner(-1300, 700, 150), new WorldCorner(-950, 1250, 150),
                        new WorldCorner(-1700, 1500, 150), new WorldCorner(-1350, 2100, 150), new WorldCorner(-1920, 2580, 100),
                    },
                    new[] { new WorldHeight(800, 10), new WorldHeight(1700, 18), new WorldHeight(2300, 16), new WorldHeight(3300, 36) },
                    WorldBiome.Groves,
                    6.0),
                new WorldLink(
                    "climb",
                    "Carretera del Coll",
                    "creu_horta",
                    "alt_serra",
                    new[]
                    {
                        new WorldCorner(-2595, 3435, 90), new WorldCorner(-2150, 3800, 22), new WorldCorner(-3150, 3950, 22),
                        new WorldCorner(-2500, 4350, 22), new WorldCorner(-3450, 4500, 25), new WorldCorner(-2900, 4900, 25),
                        new WorldCorner(-4300, 5150, 60),
                    },
                    new[]
                    {
                        new WorldHeight(800, 100), new WorldHeight(1800, 170), new WorldHeight(2600, 210), new WorldHeight(3800, 290),
                        new WorldHeight(4800, 350),
                    },
                    WorldBiome.Hills,
                    6.0),
                new WorldLink(
                    "descent",
                    "Carretera de les Revoltes",
                    "alt_serra",
                    "cap_blanc",
                    new[]
                    {
                        new WorldCorner(-3380, 5810, 60), new WorldCorner(-3200, 5500, 25), new WorldCorner(-2700, 6450, 25),
                        new WorldCorner(-2400, 5750, 25), new WorldCorner(-1900, 6650, 30), new WorldCorner(-1500, 5950, 40),
                        new WorldCorner(-900, 6700, 80), new WorldCorner(-300, 6250, 120), new WorldCorner(500, 6350, 100),
                    },
                    new[]
                    {
                        new WorldHeight(700, 390), new WorldHeight(2000, 300), new WorldHeight(3200, 225), new WorldHeight(4600, 140),
                        new WorldHeight(6000, 60),
                    },
                    WorldBiome.Hills,
                    6.0),
                new WorldLink(
                    "back",
                    "Camí del Mig",
                    "creu_horta",
                    "cap_blanc",
                    new[]
                    {
                        new WorldCorner(-1600, 3350, 120), new WorldCorner(-1100, 3150, 120), new WorldCorner(-1000, 3900, 150),
                        new WorldCorner(-450, 4050, 150), new WorldCorner(-250, 4850, 150), new WorldCorner(300, 5000, 120),
                        new WorldCorner(500, 5800, 100),
                    },
                    new[]
                    {
                        new WorldHeight(900, 75), new WorldHeight(1800, 58), new WorldHeight(2700, 90), new WorldHeight(3600, 62),
                        new WorldHeight(4400, 40),
                    },
                    WorldBiome.Groves,
                    5.5),
                new WorldLink(
                    "marsh",
                    "Carretera del Marjal",
                    "vila_sud",
                    "marjal",
                    new[] { new WorldCorner(100, -700, 60), new WorldCorner(500, -1300, 200), new WorldCorner(50, -1950, 200), new WorldCorner(400, -2450, 150) },
                    new[] { new WorldHeight(1500, 2.5) },
                    WorldBiome.Marsh,
                    6.0),
                new WorldLink(
                    "lagoon",
                    "Volta a l'Estany",
                    "marjal",
                    "marjal",
                    new[]
                    {
                        new WorldCorner(800, -2900, 120), new WorldCorner(1400, -3450, 300), new WorldCorner(1350, -4600, 300),
                        new WorldCorner(400, -5250, 300), new WorldCorner(-650, -4750, 300), new WorldCorner(-800, -3600, 300),
                        new WorldCorner(-400, -2900, 120),
                    },
                    new[] { new WorldHeight(2500, 1.5), new WorldHeight(5000, 1.5) },
                    WorldBiome.Marsh,
                    5.5,
                    oneWay: true,
                    sign: "Estany"),
            };

            var segments = new[]
            {
                new WorldSegment("kom_serra", "Alt de la Serra", SegmentType.Kom, "climb", true, 0, double.PositiveInfinity),
                new WorldSegment("kom_cap_blanc", "Cap Blanc", SegmentType.Kom, "coast", false, -900, double.PositiveInfinity),
                new WorldSegment("sprint_passeig", "Passeig", SegmentType.Sprint, "town_cp", true, -250, double.PositiveInfinity),
                new WorldSegment("sprint_platja", "Platja", SegmentType.Sprint, "coast", true, 2400, 2800),
                new WorldSegment("sprint_marjal", "Marjal", SegmentType.Sprint, "lagoon", true, 1700, 2100),
            };

            WorldStep[] circuit = { Fwd("town_pm"), Fwd("town_mg"), Fwd("town_gc"), Fwd("town_cp") };
            WorldStep[] marjal = { Fwd("town_pm"), Fwd("marsh"), Fwd("lagoon"), Rev("marsh"), Fwd("town_mg"), Fwd("town_gc"), Fwd("town_cp") };
            WorldStep[] horta = { Fwd("town_pm"), Fwd("town_mg"), Fwd("grove"), Fwd("back"), Rev("coast"), Fwd("town_cp") };
            WorldStep[] serra = { Fwd("town_pm"), Fwd("town_mg"), Fwd("grove"), Fwd("climb"), Fwd("descent"), Rev("coast"), Fwd("town_cp") };
            var routes = new[]
            {
                new WorldRoute(CircuitRouteId, "Vila Criterium", circuit),
                new WorldRoute("w1_serra_climb", "Serra Climb", new[] { Fwd("town_pm"), Fwd("town_mg"), Fwd("grove"), Fwd("climb") }),
                new WorldRoute("w1_marjal_loop", "Marjal Loop", marjal),
                new WorldRoute("w1_horta_loop", "Horta Loop", horta),
                new WorldRoute(
                    "w1_cap_blanc_loop",
                    "Cap Blanc Loop",
                    new[] { Fwd("town_pm"), Fwd("town_mg"), Fwd("town_gc"), Fwd("coast"), Rev("back"), Rev("grove"), Fwd("town_gc"), Fwd("town_cp") }),
                new WorldRoute("w1_serra_loop", "Serra Loop", serra),
                new WorldRoute("w1_costa_marjal", "Costa i Marjal", Join(marjal, horta)),
                new WorldRoute("w1_gran_fondo", "Mediterranean Coast Gran Fondo", Join(circuit, marjal, serra)),
            };

            return new WorldMap(WorldId, "Mediterranean Coast", 1, places, links, segments, routes);
        }

        private static RouteDescriptor Describe(string id, string name, double lengthM, double ascentM, int difficulty, bool loop, string description)
        {
            return new RouteDescriptor(id, name, RouteCategory.CostaAzahar, RouteWorldTheme.Coast, lengthM, ascentM, difficulty, description, RouteSourceKind.Authored, Attribution, loop);
        }

        private static WorldLink Town(string id, string name, string from, string to, WorldCorner corner)
        {
            return new WorldLink(id, name, from, to, new[] { corner }, Array.Empty<WorldHeight>(), WorldBiome.Town, 8.0, oneWay: true, joinRoute: CircuitRouteId, sign: "Vila");
        }

        private static WorldStep Fwd(string link)
        {
            return new WorldStep(link, true);
        }

        private static WorldStep Rev(string link)
        {
            return new WorldStep(link, false);
        }

        private static WorldStep[] Join(params WorldStep[][] parts)
        {
            var all = new List<WorldStep>();
            foreach (WorldStep[] part in parts)
            {
                all.AddRange(part);
            }

            return all.ToArray();
        }
    }
}

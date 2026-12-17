#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>
    /// W2 "Alta Montaña": a fictional Asturian valley and pass. The village
    /// of Soto (the start line) lies on the Ríu Mayor at the south end of a valley that runs north; a road up each bank to the
    /// bridge at La Ponte, the west bank on to El Molín. From Soto the Carretera de la Braña climbs west through beech and chestnut
    /// woods and eleven hairpins to the high pastures, runs along the shore of the mountain lake Llagu la Braña (1,130 m) and ramps up
    /// to Collada la Braña (1,210 m); the steeper Carretera del Molín comes down the other flank to El Molín. About 31 km of road, bending with the land,
    /// four routes from 6.2 to 28.1 km, two HC climbs and the Soto sprint.
    /// Coordinates: x east, z north, metres; Soto is the origin.
    /// </summary>
    public static class W2AltaMontana
    {
        public const string WorldId = "w2";

        public const string RiverLoopRouteId = "w2_river_loop";

        /// <summary>Where the climb from Soto starts (the foot of the pass), metres along the Carretera de la Braña.</summary>
        public const double FootOfThePassM = 964.0;

        /// <summary>The surface of the mountain lake, metres.</summary>
        public const double LakeElevationM = 1130.0;

        private static readonly Lazy<WorldNetwork> LazyNetwork = new Lazy<WorldNetwork>(() => WorldNetworkBuilder.Build(CreateMap()));

        private const string Attribution = "Original ZSim route by Zycle in the fictional world Northern Valleys (W2), not modelled on a real road.";

        /// <summary>What the Routes screen lists, in the map's order; length and ascent are the built tracks' (a core test keeps them so).</summary>
        public static readonly IReadOnlyList<RouteDescriptor> Descriptors = new[]
        {
            Describe(RiverLoopRouteId, "River Loop", 6196, 12, 1, true, "A 6.2 km lap of the valley floor: up the west bank of the Ríu Mayor to the bridge at La Ponte, back down the other bank and over the old bridge into Soto, with the Soto sprint to the line. Flat, ridden lap after lap."),
            Describe("w2_the_pass", "The Pass", 12964, 960, 4, false, "From Soto to Collada la Braña: 12 km at 8 % through beech and chestnut woods and eleven numbered hairpins, then the high pastures and the shore of Llagu la Braña before the last ramp to the summit at 1,210 m. It ends at the summit."),
            Describe("w2_alta_montana_loop", "Northern Valleys Loop", 28112, 960, 3, true, "The whole mountain: the climb to Collada la Braña past the lake, the steep descent to El Molín and the river road home to Soto, with the Soto sprint at the end."),
            Describe("w2_hard_side", "The Hard Side", 27476, 960, 3, true, "The loop the other way round: up the valley to El Molín, 9 km at 10 % to Collada la Braña, then down past the lake and through the hairpins to Soto."),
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
                new WorldPlace("soto", "Soto", 0, 0, 250, isVillage: true),
                new WorldPlace("ponte", "La Ponte", 220, 2650, 262),
                new WorldPlace("molin", "El Molín", 250, 4700, 272),
                new WorldPlace("collada", "Collada la Braña", -3500, 3330, 1210),
            };

            var links = new[]
            {
                new WorldLink(
                    "rio",
                    "Carretera del Ríu",
                    "soto",
                    "ponte",
                    new[]
                    {
                        new WorldCorner(-15, 330, 120), new WorldCorner(-20, 600, 150), new WorldCorner(-81, 846, 91), new WorldCorner(51, 1042, 92),
                        new WorldCorner(-38, 1256, 118), new WorldCorner(20, 1500, 200), new WorldCorner(129, 1686, 98), new WorldCorner(47, 1900, 74),
                        new WorldCorner(199, 2053, 91), new WorldCorner(180, 2300, 150),
                    },
                    new[]
                    {
                        new WorldHeight(1300, 255),
                    },
                    WorldBiome.Valley,
                    6.0),
                new WorldLink(
                    "rio_norte",
                    "Carretera del Ríu",
                    "ponte",
                    "molin",
                    new[]
                    {
                        new WorldCorner(190, 3040, 135), new WorldCorner(150, 3300, 200), new WorldCorner(127, 3551, 150), new WorldCorner(262, 3746, 117),
                        new WorldCorner(260, 4000, 200), new WorldCorner(186, 4291, 143),
                    },
                    new[]
                    {
                        new WorldHeight(1000, 266),
                    },
                    WorldBiome.Valley,
                    6.0),
                new WorldLink(
                    "ribera",
                    "Camín de la Ribera",
                    "ponte",
                    "soto",
                    new[]
                    {
                        new WorldCorner(520, 2660, 60), new WorldCorner(571, 2422, 86), new WorldCorner(458, 2279, 89), new WorldCorner(500, 2050, 200),
                        new WorldCorner(512, 1816, 149), new WorldCorner(407, 1594, 98), new WorldCorner(420, 1350, 200), new WorldCorner(479, 1106, 135),
                        new WorldCorner(385, 881, 128), new WorldCorner(440, 650, 200), new WorldCorner(491, 415, 118), new WorldCorner(387, 232, 98),
                        new WorldCorner(420, 0, 64),
                    },
                    new[]
                    {
                        new WorldHeight(1400, 256),
                    },
                    WorldBiome.Valley,
                    5.5),
                new WorldLink(
                    "puertu",
                    "Carretera de la Braña",
                    "soto",
                    "collada",
                    new[]
                    {
                        new WorldCorner(-430, -40, 40), new WorldCorner(-880, 110, 80), new WorldCorner(-1085, 276, 88), new WorldCorner(-1250, 520, 150),
                        new WorldCorner(-1143, 773, 79), new WorldCorner(-1120, 1020, 140), new WorldCorner(-1161, 1235, 76), new WorldCorner(-1156, 1654, 22),
                        new WorldCorner(-1419, 1438, 106), new WorldCorner(-1538, 1244, 92), new WorldCorner(-1937, 912, 20), new WorldCorner(-1677, 1340, 92),
                        new WorldCorner(-1653, 1582, 100), new WorldCorner(-1443, 1924, 22), new WorldCorner(-1857, 1584, 115), new WorldCorner(-1962, 1382, 109),
                        new WorldCorner(-2236, 1166, 18), new WorldCorner(-1965, 1630, 116), new WorldCorner(-1945, 1833, 89), new WorldCorner(-1771, 2138, 20),
                        new WorldCorner(-2136, 1825, 111), new WorldCorner(-2267, 1617, 92), new WorldCorner(-2587, 1348, 22), new WorldCorner(-2332, 1805, 100),
                        new WorldCorner(-2291, 2015, 105), new WorldCorner(-2098, 2352, 18), new WorldCorner(-2387, 2127, 96), new WorldCorner(-2510, 1902, 74),
                        new WorldCorner(-2891, 1594, 20), new WorldCorner(-2675, 1965, 89), new WorldCorner(-2627, 2201, 94), new WorldCorner(-2408, 2590, 22),
                        new WorldCorner(-2738, 2336, 93), new WorldCorner(-2823, 2164, 78), new WorldCorner(-3152, 1900, 24), new WorldCorner(-3046, 2314, 72),
                        new WorldCorner(-3050, 2520, 90), new WorldCorner(-3330, 2720, 300), new WorldCorner(-3700, 3010, 200), new WorldCorner(-3930, 3190, 20),
                    },
                    new[]
                    {
                        new WorldHeight(482, 251), new WorldHeight(964, 252), new WorldHeight(1412, 286.5), new WorldHeight(1512, 289.5),
                        new WorldHeight(1960, 324), new WorldHeight(2534, 384.9), new WorldHeight(2634, 390.4), new WorldHeight(2956, 410),
                        new WorldHeight(3486, 471.6), new WorldHeight(3586, 477.1), new WorldHeight(3951, 500), new WorldHeight(4397, 549.2),
                        new WorldHeight(4497, 554.7), new WorldHeight(4947, 586), new WorldHeight(5300, 606.9), new WorldHeight(5400, 612.4),
                        new WorldHeight(5943, 656), new WorldHeight(6202, 686.6), new WorldHeight(6302, 692.1), new WorldHeight(6939, 757),
                        new WorldHeight(7135, 775.3), new WorldHeight(7235, 780.8), new WorldHeight(7935, 862), new WorldHeight(8072, 876.5),
                        new WorldHeight(8172, 882), new WorldHeight(8930, 947), new WorldHeight(9378, 990.5), new WorldHeight(9478, 993.5),
                        new WorldHeight(9926, 1037), new WorldHeight(10922, 1110), new WorldHeight(11221, 1133), new WorldHeight(12216, 1137),
                    },
                    WorldBiome.Mountain,
                    5.5),
                new WorldLink(
                    "baxada",
                    "Carretera del Molín",
                    "collada",
                    "molin",
                    new[]
                    {
                        new WorldCorner(-3250, 3560, 50), new WorldCorner(-3116, 3749, 105), new WorldCorner(-2977, 4135, 20), new WorldCorner(-2773, 3868, 98),
                        new WorldCorner(-2749, 3691, 83), new WorldCorner(-2424, 3265, 18), new WorldCorner(-2548, 3758, 118), new WorldCorner(-2521, 4003, 84),
                        new WorldCorner(-2608, 4329, 20), new WorldCorner(-2291, 3916, 91), new WorldCorner(-2245, 3689, 85), new WorldCorner(-2040, 3421, 22),
                        new WorldCorner(-2129, 3791, 119), new WorldCorner(-2108, 4015, 82), new WorldCorner(-2217, 4467, 18), new WorldCorner(-1924, 4052, 116),
                        new WorldCorner(-1858, 3839, 120), new WorldCorner(-1642, 3541, 20), new WorldCorner(-1767, 3996, 84), new WorldCorner(-1719, 4235, 86),
                        new WorldCorner(-1818, 4587, 22), new WorldCorner(-1550, 4237, 106), new WorldCorner(-1535, 4085, 90), new WorldCorner(-1276, 3745, 25),
                        new WorldCorner(-1166, 4171, 96), new WorldCorner(-992, 4410, 97), new WorldCorner(-950, 4650, 150), new WorldCorner(-711, 4790, 94),
                        new WorldCorner(-446, 4814, 87), new WorldCorner(-200, 4950, 150), new WorldCorner(-5, 4882, 98),
                    },
                    new[]
                    {
                        new WorldHeight(404, 1192), new WorldHeight(917, 1136.7), new WorldHeight(1017, 1128.7), new WorldHeight(1413, 1082),
                        new WorldHeight(2422, 966), new WorldHeight(2804, 931), new WorldHeight(2904, 923), new WorldHeight(3431, 862),
                        new WorldHeight(4440, 744), new WorldHeight(4618, 729.4), new WorldHeight(4718, 721.4), new WorldHeight(5449, 644),
                        new WorldHeight(5534, 633.9), new WorldHeight(5634, 625.4), new WorldHeight(6458, 530), new WorldHeight(7467, 424),
                        new WorldHeight(8476, 316), new WorldHeight(9081, 288),
                    },
                    WorldBiome.Mountain,
                    5.5),
            };

            var segments = new[]
            {
                new WorldSegment("kom_brana", "Collada la Braña", SegmentType.Kom, "puertu", true, FootOfThePassM, double.PositiveInfinity),
                new WorldSegment("kom_molin", "Collada la Braña from El Molín", SegmentType.Kom, "baxada", false, 0, -350),
                new WorldSegment("sprint_soto", "Soto", SegmentType.Sprint, "ribera", true, -260, double.PositiveInfinity),
            };

            var routes = new[]
            {
                new WorldRoute(RiverLoopRouteId, "River Loop", new[] { Fwd("rio"), Fwd("ribera") }),
                new WorldRoute("w2_the_pass", "The Pass", new[] { Fwd("puertu") }),
                new WorldRoute("w2_alta_montana_loop", "Northern Valleys Loop", new[] { Fwd("puertu"), Fwd("baxada"), Rev("rio_norte"), Fwd("ribera") }),
                new WorldRoute("w2_hard_side", "The Hard Side", new[] { Fwd("rio"), Fwd("rio_norte"), Rev("baxada"), Rev("puertu") }),
            };

            return new WorldMap(WorldId, "Northern Valleys", 2, places, links, segments, routes);
        }

        private static RouteDescriptor Describe(string id, string name, double lengthM, double ascentM, int difficulty, bool loop, string description)
        {
            return new RouteDescriptor(id, name, RouteCategory.AltaMontana, RouteWorldTheme.Mountain, lengthM, ascentM, difficulty, description, RouteSourceKind.Authored, Attribution, loop);
        }

        private static WorldStep Fwd(string link)
        {
            return new WorldStep(link, true);
        }

        private static WorldStep Rev(string link)
        {
            return new WorldStep(link, false);
        }
    }
}

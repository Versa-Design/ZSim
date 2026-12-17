#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Routes.Library
{
    /// <summary>
    /// The Grand Tours starter set: <b>profile approximations, not the official routes</b>. Each climb is a kilometre-by-kilometre
    /// gradient sequence written by Zycle from commonly published figures (the kilometre signs and profile charts of the climbs),
    /// adjusted so its totals match the headline figures in <see cref="ProfileRoute.Published"/>; where the steepest published
    /// gradient is a short ramp, it is a pitch inside its kilometre whose average is kept. The road under the profile is synthetic
    /// (<see cref="SyntheticPathGenerator"/>, mountain theme), so bends and hairpins do not follow the real road. The two
    /// finishing circuits are fictional layouts in the style of the Paris and Madrid finales. No GPS track of any race was used.
    /// Grades above 20 % (Zoncolan, Angliru) are ridden at 20 %, the simulator's limit (plan section 5.3.1), although the profile
    /// keeps the published ramp. The figures were written without access to the sources; see docs/design/route-library.md
    /// section 7 for the confidence of each entry.
    /// </summary>
    public static class GrandTourRoutes
    {
        private static readonly IReadOnlyList<ProfileRoute> Routes = Array.AsReadOnly(new[]
        {
            Climb(
                "gt_alpe_dhuez",
                "Alpe d'Huez",
                "Alpe d'Huez from Le Bourg-d'Oisans: 13.8 km at 8.1 % through 21 numbered hairpins, steepest in the first three kilometres.",
                new PublishedClimbFigures(13.8, 1120.0, 8.1, 11.5),
                740.0,
                new[] { 10.1, 10.4, 9.6, 7.8, 8.9, 7.4, 8.1, 7.5, 8.9, 7.9, 7.9, 6.3, 6.6 },
                (800.0, 5.0),
                (2, 300.0, 11.5),
                4,
                3101,
                6.5,
                7.0),
            Climb(
                "gt_tourmalet_sainte_marie",
                "Col du Tourmalet (Sainte-Marie-de-Campan)",
                "Col du Tourmalet from Sainte-Marie-de-Campan, the eastern side: 17.2 km at 7.4 %, gentle to Gripp, then a steady 8 to 10 % past La Mongie to 2,115 m.",
                new PublishedClimbFigures(17.2, 1268.0, 7.4, 10.2),
                850.0,
                new[] { 3.5, 4.0, 4.8, 5.0, 6.5, 8.7, 9.0, 8.5, 9.0, 9.5, 8.5, 8.6, 7.0, 7.5, 8.0, 8.5, 9.0 },
                (200.0, 8.0),
                (10, 300.0, 10.2),
                4,
                3102,
                6.0,
                8.8),
            Climb(
                "gt_ventoux_bedoin",
                "Mont Ventoux (Bédoin)",
                "Mont Ventoux from Bédoin: 21.5 km at 7.5 %, gentle through the vineyards to Saint-Estève, about 9 % through the forest to Chalet Reynard, then the bare slopes to the summit.",
                new PublishedClimbFigures(21.5, 1617.0, 7.5, 10.5),
                296.0,
                new[] { 3.0, 4.0, 4.4, 4.5, 4.8, 6.5, 9.0, 9.4, 9.5, 10.0, 10.5, 9.2, 9.0, 9.3, 8.8, 6.5, 6.8, 7.3, 7.0, 7.8, 8.2 },
                (500.0, 9.5),
                null,
                5,
                3103,
                6.0,
                9.8),
            Climb(
                "gt_galibier_valloire",
                "Col du Galibier (Valloire)",
                "Col du Galibier from Valloire: 18.1 km at 6.9 %, steady up the valley to Plan Lachat, then about 8 km of hairpins at 8 % to 2,642 m.",
                new PublishedClimbFigures(18.1, 1245.0, 6.9, 10.1),
                1401.0,
                new[] { 5.0, 3.5, 4.5, 5.5, 6.5, 6.0, 6.6, 6.5, 6.4, 7.0, 8.0, 8.5, 7.8, 8.4, 8.2, 7.0, 8.8, 9.5 },
                (100.0, 10.1),
                null,
                4,
                3104,
                5.5,
                7.5),
            Climb(
                "gt_stelvio_bormio",
                "Passo dello Stelvio (Bormio)",
                "Passo dello Stelvio from Bormio: 21.5 km at 7.1 % through tunnels and the hairpins of the Braulio valley to 2,758 m.",
                new PublishedClimbFigures(21.5, 1533.0, 7.1, 12.0),
                1225.0,
                new[] { 7.0, 7.2, 7.8, 7.7, 7.6, 7.0, 7.4, 6.5, 6.9, 5.5, 6.0, 8.2, 8.5, 8.0, 7.5, 6.2, 6.5, 6.0, 7.3, 7.2, 7.5 },
                (500.0, 8.4),
                (13, 200.0, 12.0),
                5,
                3105,
                5.5,
                6.5),
            Climb(
                "gt_mortirolo_mazzo",
                "Mortirolo (Mazzo di Valtellina)",
                "Mortirolo from Mazzo di Valtellina: 12.4 km at 10.5 %, nine kilometres above 10 % with ramps of 18 %.",
                new PublishedClimbFigures(12.4, 1300.0, 10.5, 18.0),
                552.0,
                new[] { 7.5, 10.6, 12.2, 12.4, 11.6, 11.9, 10.5, 12.1, 11.7, 10.3, 8.5, 8.0 },
                (400.0, 6.5),
                (4, 150.0, 18.0),
                5,
                3106,
                4.0,
                9.0),
            Climb(
                "gt_gavia_ponte_di_legno",
                "Passo di Gavia (Ponte di Legno)",
                "Passo di Gavia from Ponte di Legno: 17.3 km at 7.9 %, a narrow road with ramps of 16 % after Sant'Apollonia, to 2,621 m.",
                new PublishedClimbFigures(17.3, 1363.0, 7.9, 16.0),
                1258.0,
                new[] { 5.5, 6.5, 7.8, 7.6, 5.0, 10.2, 11.5, 10.8, 9.6, 9.0, 8.0, 8.2, 7.8, 8.0, 7.4, 6.8, 5.0 },
                (300.0, 4.0),
                (7, 200.0, 16.0),
                5,
                3107,
                4.0,
                8.0),
            Climb(
                "gt_zoncolan_ovaro",
                "Monte Zoncolan (Ovaro)",
                "Monte Zoncolan from Ovaro: 10.1 km at 11.9 %, easier for the first two kilometres, then six kilometres around 14 % with ramps of 22 % (ridden at the simulator's 20 % limit).",
                new PublishedClimbFigures(10.1, 1210.0, 11.9, 22.0),
                525.0,
                new[] { 5.5, 7.0, 11.5, 14.0, 14.5, 14.0, 16.0, 13.5, 13.5, 11.0 },
                (100.0, 6.0),
                (7, 120.0, 22.0),
                5,
                3108,
                4.0,
                13.0),
            Climb(
                "gt_angliru_la_vega",
                "Alto de l'Angliru (La Vega de Riosa)",
                "Alto de l'Angliru from La Vega de Riosa: 12.5 km at 10.1 %, moderate for six kilometres, then six at about 13 % with the 23.5 % Cueña les Cabres (ridden at the simulator's 20 % limit).",
                new PublishedClimbFigures(12.5, 1266.0, 10.1, 23.5),
                310.0,
                new[] { 7.0, 8.0, 8.0, 9.5, 7.0, 2.5, 13.0, 14.0, 13.5, 16.5, 12.0, 10.5 },
                (500.0, 10.0),
                (10, 150.0, 23.5),
                5,
                3109,
                4.0,
                12.0),
            Climb(
                "gt_lagos_covadonga",
                "Lagos de Covadonga",
                "Lagos de Covadonga from Covadonga: 12.6 km at 7.2 %, with the 15 % ramps of La Huesera and a short descent before the final rise to the lakes.",
                new PublishedClimbFigures(12.6, 905.0, 7.2, 15.0),
                240.0,
                new[] { 7.0, 9.0, 8.5, 8.6, 9.5, 8.2, 7.8, 6.5, 11.5, 9.8, 3.3, -3.5 },
                (600.0, 7.5),
                (9, 200.0, 15.0),
                4,
                3110,
                5.5,
                8.0),
            Climb(
                "gt_velefique",
                "Alto de Velefique",
                "Alto de Velefique from Velefique: 13.2 km at 7.4 %, a regular climb up a mountainside of hairpins in the Sierra de los Filabres.",
                new PublishedClimbFigures(13.2, 980.0, 7.4, 11.0),
                820.0,
                new[] { 6.5, 7.0, 7.6, 7.8, 8.0, 7.6, 7.8, 8.2, 7.5, 7.0, 7.4, 7.2, 6.6 },
                (200.0, 5.0),
                (8, 150.0, 11.0),
                4,
                3111,
                5.5,
                7.0),
            Climb(
                "gt_ancares",
                "Puerto de Ancares",
                "Puerto de Ancares: 11.6 km at 8.2 %, an irregular climb with ramps of 15 % to about 1,670 m.",
                new PublishedClimbFigures(11.6, 950.0, 8.2, 15.0),
                720.0,
                new[] { 6.0, 7.5, 9.0, 10.5, 6.5, 8.0, 9.8, 7.0, 9.5, 8.5, 8.2 },
                (600.0, 7.0),
                (4, 200.0, 15.0),
                4,
                3112,
                5.0,
                8.0),
            Circuit(
                "gt_finale_champs_style",
                "Champs-Élysées Style Finale",
                "the Tour de France's final laps on the Champs-Élysées",
                "A 7 km finishing circuit in the style of the Paris finale: a long avenue climbed at 1.5 %, a U-turn at the top, the descent and a flat loop along the river.",
                new PublishedClimbFigures(7.0, 28.0, 0.0, 1.5),
                ElevationProfile.FromGradeSteps(39.8, new[] { (320.0, -1.5), (3200.0, 0.0), (1860.0, 1.5), (80.0, 0.0), (1540.0, -1.5) }),
                new[] { (0.0, 0.0), (-1900.0, 0.0), (-1900.0, 80.0), (1250.0, 80.0), (1250.0, -350.0), (0.0, -350.0) },
                3201),
            Circuit(
                "gt_finale_madrid_style",
                "Madrid Style Finale",
                "the Vuelta a España's final laps in Madrid",
                "A 6 km finishing circuit in the style of the Madrid finale: a long boulevard climbed at 1.25 %, a U-turn at the top, the descent and a flat loop round a square.",
                new PublishedClimbFigures(6.0, 31.0, 0.0, 1.25),
                ElevationProfile.FromGradeSteps(
                    651.0,
                    new[] { (1230.0, -1.25), (550.0, 0.0), (375.0, 1.25), (475.0, 0.0), (2075.0, 1.25), (75.0, 0.0), (1220.0, -1.25) }),
                new[] { (0.0, 0.0), (0.0, 2200.0), (80.0, 2200.0), (80.0, -400.0), (-500.0, -400.0), (-500.0, 0.0) },
                3202),
        });

        /// <summary>The twelve climbs, then the two finishing circuits.</summary>
        public static IReadOnlyList<ProfileRoute> All
        {
            get { return Routes; }
        }

        public static bool TryGet(string id, [NotNullWhen(true)] out ProfileRoute? route)
        {
            foreach (ProfileRoute candidate in Routes)
            {
                if (string.Equals(candidate.Descriptor.Id, id, StringComparison.Ordinal))
                {
                    route = candidate;
                    return true;
                }
            }

            route = null;
            return false;
        }

        public static ProfileRoute Get(string id)
        {
            if (!TryGet(id, out ProfileRoute? route))
            {
                throw new KeyNotFoundException("No Grand Tours route with id '" + id + "'.");
            }

            return route;
        }

        /// <summary>
        /// A climb from its kilometre gradients (each kilometre at its average), a shorter last stretch, and optionally the steepest
        /// ramp as a pitch centred in one kilometre (1 = the first) with the rest of that kilometre eased so its average holds.
        /// </summary>
        private static ProfileRoute Climb(
            string id,
            string name,
            string description,
            PublishedClimbFigures published,
            double startElevationM,
            double[] kilometreGrades,
            (double LengthM, double GradePercent) last,
            (int Kilometre, double LengthM, double GradePercent)? pitch,
            int difficulty,
            int seed,
            double widthM,
            double hairpinGradePercent)
        {
            var steps = new List<(double LengthM, double GradePercent)>();
            for (int k = 0; k < kilometreGrades.Length; k++)
            {
                double grade = kilometreGrades[k];
                if (pitch.HasValue && pitch.Value.Kilometre == k + 1)
                {
                    double rest = 1000.0 - pitch.Value.LengthM;
                    double eased = ((1000.0 * grade) - (pitch.Value.LengthM * pitch.Value.GradePercent)) / rest;
                    steps.Add((0.5 * rest, eased));
                    steps.Add((pitch.Value.LengthM, pitch.Value.GradePercent));
                    steps.Add((0.5 * rest, eased));
                }
                else
                {
                    steps.Add((1000.0, grade));
                }
            }

            steps.Add(last);
            ElevationProfile profile = ElevationProfile.FromGradeSteps(startElevationM, steps);
            var descriptor = new RouteDescriptor(
                id,
                name,
                RouteCategory.GrandTours,
                RouteWorldTheme.Mountain,
                Math.Round(profile.LengthM, 1),
                Math.Round(profile.AscentM, 1),
                difficulty,
                description,
                RouteSourceKind.ProfileApproximation,
                "Profile approximation, not the official route: gradients approximated by Zycle from commonly published kilometre-by-kilometre figures for "
                + name + "; the road layout is synthetic.");
            var options = new SyntheticPathOptions
            {
                Theme = SyntheticPathTheme.Mountain(),
                Seed = seed,
                HairpinGradePercent = hairpinGradePercent,
                WidthM = widthM,
                LaneCount = 2,
                KomSegmentName = name,
            };
            return new ProfileRoute(descriptor, profile, options, null, published);
        }

        /// <summary>A flat finishing circuit: a fictional outline in the city theme, ridden lap after lap.</summary>
        private static ProfileRoute Circuit(
            string id,
            string name,
            string styleOf,
            string description,
            PublishedClimbFigures reference,
            ElevationProfile profile,
            (double X, double Z)[] outline,
            int seed)
        {
            var descriptor = new RouteDescriptor(
                id,
                name,
                RouteCategory.GrandTours,
                RouteWorldTheme.City,
                Math.Round(profile.LengthM, 1),
                Math.Round(profile.AscentM, 1),
                1,
                description,
                RouteSourceKind.ProfileApproximation,
                "Profile approximation, not the official route: a fictional circuit in the style of " + styleOf
                + "; layout and gradients by Zycle.",
                isLoop: true);
            var options = new SyntheticPathOptions
            {
                Theme = SyntheticPathTheme.City(),
                Outline = Array.AsReadOnly(outline),
                Seed = seed,
                WidthM = 10.0,
                LaneCount = 2,
                BankDegPerCurvature = 30.0,
                MaxBankDeg = 3.0,
            };
            return new ProfileRoute(descriptor, profile, options, null, reference);
        }
    }
}

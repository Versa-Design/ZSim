#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using ZSim.Core.Npc;
using ZSim.Core.Physics;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Builds the NPCs of a ride from the NPC package: race fields from <see cref="RaceFieldGenerator"/>, traffic and
    /// companions as generated riders given another role, pacers from <see cref="NpcCatalog"/>, and the physics setup of
    /// every personality (bike type to riding position, tyres and bike mass).
    /// </summary>
    internal static class RideNpcFactory
    {
        /// <summary>The share of FTP companions ride at (NpcBrainTuning.CompanionPaceFraction), used to size them to a pacer.</summary>
        private const double CompanionPaceFraction = 0.62;

        /// <summary>The physics view of an NPC: its body (weight, height) on its bike (every NPC runs the same physics).</summary>
        public static RiderSetup SetupFor(NpcPersonality personality)
        {
            RidingPosition position;
            double bikeKg;
            TyreClass tyres = TyreClass.Road;
            switch (personality.BikeType)
            {
                case NpcBikeType.Aero:
                    position = RidingPosition.AeroRoad;
                    bikeKg = 8.0;
                    break;
                case NpcBikeType.TimeTrial:
                    position = RidingPosition.TimeTrial;
                    bikeKg = 9.0;
                    break;
                case NpcBikeType.Gravel:
                    position = RidingPosition.Gravel;
                    bikeKg = 9.5;
                    tyres = TyreClass.Gravel;
                    break;
                case NpcBikeType.Mtb:
                    position = RidingPosition.Mountain;
                    bikeKg = 12.0;
                    tyres = TyreClass.Gravel;
                    break;
                case NpcBikeType.Classic:
                    position = RidingPosition.RoadHoods;
                    bikeKg = 10.0;
                    break;
                default:
                    position = RidingPosition.RoadHoods;
                    bikeKg = 8.0;
                    break;
            }

            return new RiderSetup(personality.WeightKg, personality.HeightCm / 100.0, bikeKg, position, WheelSet.Standard, false, tyres);
        }

        /// <summary>A race field in the category's fixed W/kg band.</summary>
        public static IReadOnlyList<NpcPersonality> RaceField(RaceCategory category, double playerWkg, int count, ulong seed)
        {
            return RaceFieldGenerator.Generate(new RaceFieldOptions
            {
                Category = category,
                ReferenceFtpWkg = ClampReference(playerWkg),
                RiderCount = count,
                Seed = seed,
                IdPrefix = "racer",
                FixedBands = true,
            });
        }

        /// <summary>Traffic riders: generated riders around the player's level with the traffic role.</summary>
        public static List<NpcPersonality> Traffic(int count, double playerWkg, ulong seed)
        {
            return Generated(count, ClampReference(playerWkg), RaceCategory.C, seed, "traffic", NpcRole.Traffic);
        }

        /// <summary>Companions of a pacer: generated riders whose easy pace (0.62 x FTP) is about the pacer's target.</summary>
        public static List<NpcPersonality> Companions(int count, double pacerTargetWkg, ulong seed)
        {
            return Generated(count, ClampReference(pacerTargetWkg / CompanionPaceFraction), RaceCategory.C, seed, "companion", NpcRole.Companion);
        }

        /// <summary>The pacer of a pace-partner ride, with the rubber band options applied.</summary>
        public static NpcPersonality Pacer(RideNpcOptions options)
        {
            NpcPersonality pacer = options.Pacer ?? NpcCatalog.PacerFor(options.PacerTargetWkg);
            NpcRubberBand band = pacer.RubberBand;
            if (options.RubberBand.HasValue)
            {
                double gap = options.RubberBandMaxGapM ?? (band.Enabled ? band.MaxGapM : 40.0);
                band = options.RubberBand.Value ? NpcRubberBand.WithMaxGap(gap) : NpcRubberBand.Disabled;
            }
            else if (options.RubberBandMaxGapM.HasValue && band.Enabled)
            {
                band = NpcRubberBand.WithMaxGap(options.RubberBandMaxGapM.Value);
            }

            if (band == pacer.RubberBand)
            {
                return pacer;
            }

            return new NpcPersonality(
                pacer.Id,
                pacer.Name,
                pacer.Country,
                pacer.Kit,
                pacer.BikeType,
                pacer.FtpWkg,
                pacer.WeightKg,
                pacer.HeightCm,
                pacer.WPrimeKj,
                pacer.Traits,
                NpcRole.Pacer,
                pacer.TargetWkg,
                band);
        }

        private static List<NpcPersonality> Generated(int count, double referenceWkg, RaceCategory category, ulong seed, string prefix, NpcRole role)
        {
            var riders = new List<NpcPersonality>(count);
            int batch = 0;
            while (riders.Count < count)
            {
                int size = Math.Min(RaceFieldGenerator.MaxRiders, Math.Max(RaceFieldGenerator.MinRiders, count - riders.Count));
                string batchPrefix = batch == 0 ? prefix : prefix + batch.ToString(CultureInfo.InvariantCulture);
                IReadOnlyList<NpcPersonality> field = RaceFieldGenerator.Generate(new RaceFieldOptions
                {
                    Category = category,
                    ReferenceFtpWkg = referenceWkg,
                    RiderCount = size,
                    Seed = seed + (ulong)batch,
                    IdPrefix = batchPrefix,
                });
                for (int i = 0; i < field.Count && riders.Count < count; i++)
                {
                    riders.Add(WithRole(field[i], role));
                }

                batch++;
            }

            return riders;
        }

        private static NpcPersonality WithRole(NpcPersonality p, NpcRole role)
        {
            return new NpcPersonality(p.Id, p.Name, p.Country, p.Kit, p.BikeType, p.FtpWkg, p.WeightKg, p.HeightCm, p.WPrimeKj, p.Traits, role);
        }

        private static double ClampReference(double wkg)
        {
            if (double.IsNaN(wkg))
            {
                return 3.0;
            }

            return Math.Max(RaceFieldGenerator.MinReferenceFtpWkg, Math.Min(RaceFieldGenerator.MaxReferenceFtpWkg, wkg));
        }
    }
}

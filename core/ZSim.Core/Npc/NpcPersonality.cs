#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// Everything that makes one NPC rider who it is (<c>npc_personality.json</c>):
    /// identity and looks, physiology, equipment, role and personality scalars. Immutable. Built in code, by the
    /// race-field generator, or from CSV with <see cref="NpcPersonalityCsv"/> (the core has no JSON package).
    /// </summary>
    public sealed class NpcPersonality
    {
        /// <summary>Peak (sprint) power is FTP times this plus <see cref="PeakPowerSprinterGain"/> times the sprinter scalar.</summary>
        public const double PeakPowerBaseFtpMultiple = 3.0;

        /// <summary>See <see cref="PeakPowerBaseFtpMultiple"/>: a pure sprinter peaks at 4.5 x FTP, a pure climber at 3 x FTP.</summary>
        public const double PeakPowerSprinterGain = 1.5;

        public NpcPersonality(
            string id,
            string name,
            string country,
            string kit,
            NpcBikeType bikeType,
            double ftpWkg,
            double weightKg,
            double heightCm,
            double wPrimeKj,
            NpcTraits traits,
            NpcRole role,
            double targetWkg = 0.0,
            NpcRubberBand rubberBand = default)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("An NPC needs an id.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("An NPC needs a name.", nameof(name));
            }

            Id = id;
            Name = name;
            Country = country ?? throw new ArgumentNullException(nameof(country));
            Kit = kit ?? throw new ArgumentNullException(nameof(kit));
            BikeType = bikeType;
            FtpWkg = Range(ftpWkg, 0.5, 8.0, nameof(ftpWkg));
            WeightKg = Range(weightKg, 30.0, 150.0, nameof(weightKg));
            HeightCm = Range(heightCm, 120.0, 220.0, nameof(heightCm));
            WPrimeKj = Range(wPrimeKj, 1.0, 60.0, nameof(wPrimeKj));
            Traits = traits;
            Role = role;
            TargetWkg = Range(targetWkg, 0.0, 8.0, nameof(targetWkg));
            if (role == NpcRole.Pacer && !(targetWkg > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(targetWkg), targetWkg, "A pacer needs a target W/kg.");
            }

            RubberBand = rubberBand;
        }

        /// <summary>Stable id, unique in a session (also the snapshot rider id and the random stream name).</summary>
        public string Id { get; }

        /// <summary>Display name, e.g. "Carmen V." (fictional).</summary>
        public string Name { get; }

        /// <summary>ISO 3166-1 alpha-2 country code for the flag.</summary>
        public string Country { get; }

        /// <summary>Kit item id in the garage catalogue.</summary>
        public string Kit { get; }

        public NpcBikeType BikeType { get; }

        /// <summary>Functional threshold power in W/kg; also the critical power of the W' model.</summary>
        public double FtpWkg { get; }

        public double WeightKg { get; }

        public double HeightCm { get; }

        /// <summary>Anaerobic work capacity W' in kJ.</summary>
        public double WPrimeKj { get; }

        public NpcTraits Traits { get; }

        public NpcRole Role { get; }

        /// <summary>A pacer's target in W/kg; 0 for the other roles.</summary>
        public double TargetWkg { get; }

        public NpcRubberBand RubberBand { get; }

        /// <summary>FTP in watts.</summary>
        public double FtpW
        {
            get { return FtpWkg * WeightKg; }
        }

        /// <summary>Critical power of the W'-balance model in watts: the FTP.</summary>
        public double CriticalPowerW
        {
            get { return FtpW; }
        }

        /// <summary>W' in joules.</summary>
        public double WPrimeJ
        {
            get { return WPrimeKj * 1000.0; }
        }

        /// <summary>A pacer's target in watts; 0 for the other roles.</summary>
        public double TargetPowerW
        {
            get { return TargetWkg * WeightKg; }
        }

        /// <summary>Highest power the rider can produce (a sprint peak), in watts; no tick of the brain exceeds it.</summary>
        public double PeakPowerW
        {
            get { return FtpW * (PeakPowerBaseFtpMultiple + (PeakPowerSprinterGain * Traits.Sprinter)); }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} \"{1}\" ({2}) {3}, FTP {4:0.0#} W/kg x {5:0.#} kg, W' {6:0.#} kJ{7}",
                Id,
                Name,
                Country,
                Role,
                FtpWkg,
                WeightKg,
                WPrimeKj,
                Role == NpcRole.Pacer ? string.Format(CultureInfo.InvariantCulture, ", target {0:0.0#} W/kg", TargetWkg) : string.Empty);
        }

        private static double Range(double value, double min, double max, string name)
        {
            if (!(value >= min && value <= max))
            {
                throw new ArgumentOutOfRangeException(name, value, string.Format(CultureInfo.InvariantCulture, "{0} must be in [{1}, {2}].", name, min, max));
            }

            return value;
        }
    }
}

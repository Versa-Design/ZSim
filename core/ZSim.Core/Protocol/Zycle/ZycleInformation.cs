#nullable enable
using System.Globalization;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// One decoded Zycle Information notification (characteristic 0x0001 of the Zycle service, 15 octets,
    /// big-endian except the ERG target): power, cadence, lifetime odometer, bike mode with its two
    /// mode-dependent parameters, stroke balance and smoothness.
    /// Sent once per second, or five times per second in race mode, and immediately after an FTMS
    /// Set Target Resistance write.
    /// </summary>
    public readonly struct ZycleInformation
    {
        internal ZycleInformation(
            int powerW,
            int cadenceRpm,
            uint odometerM,
            ZycleBikeMode mode,
            byte parameter1,
            byte parameter2,
            double balanceLeftPercent,
            double smoothnessPercent)
        {
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            OdometerM = odometerM;
            Mode = mode;
            Parameter1 = parameter1;
            Parameter2 = parameter2;
            BalanceLeftPercent = balanceLeftPercent;
            SmoothnessPercent = smoothnessPercent;
        }

        public int PowerW { get; }

        public int CadenceRpm { get; }

        /// <summary>Lifetime odometer in metres (the FTMS Total Distance is only the partial odometer since power-on).</summary>
        public uint OdometerM { get; }

        public ZycleBikeMode Mode { get; }

        /// <summary>Raw mode parameter 1; use the mode-specific accessors below.</summary>
        public byte Parameter1 { get; }

        /// <summary>Raw mode parameter 2; use the mode-specific accessors below.</summary>
        public byte Parameter2 { get; }

        /// <summary>Share of the stroke's power from the left half, in percent (50.0 is even; resets to 50.0 when the rider stops).</summary>
        public double BalanceLeftPercent { get; }

        /// <summary>Proprietary pedalling-regularity score in percent (higher is smoother; resets to 0 when the rider stops).</summary>
        public double SmoothnessPercent { get; }

        /// <summary>True in basic resistance, power and simulation mode; false in every other mode (start-up, error, calibration, ...).</summary>
        public bool IsRidable
        {
            get
            {
                return Mode == ZycleBikeMode.BasicResistance
                    || Mode == ZycleBikeMode.Power
                    || Mode == ZycleBikeMode.Simulation;
            }
        }

        /// <summary>Simulation mode: the engaged chainring, 1-based (1 is the smallest). Null in other modes.</summary>
        public int? ChainringIndex
        {
            get { return Mode == ZycleBikeMode.Simulation ? (int?)Parameter1 : null; }
        }

        /// <summary>Simulation mode: the engaged sprocket, 1-based (1 is the largest). Null in other modes.</summary>
        public int? SprocketIndex
        {
            get { return Mode == ZycleBikeMode.Simulation ? (int?)Parameter2 : null; }
        }

        /// <summary>
        /// Power (ERG) mode: the requested target in watts, parameter 1 low octet and parameter 2 high octet;
        /// the one little-endian field of the service. Null in other modes.
        /// </summary>
        public int? TargetPowerW
        {
            get { return Mode == ZycleBikeMode.Power ? (int?)(Parameter1 | (Parameter2 << 8)) : null; }
        }

        /// <summary>
        /// Basic resistance mode: the internal 0-200 resistance value last set (the Zycle app divides it by 10 for its 0-20
        /// display level; deliberately not the FTMS 0-20 level).
        /// Null in other modes.
        /// </summary>
        public int? BasicResistance
        {
            get { return Mode == ZycleBikeMode.BasicResistance ? (int?)Parameter1 : null; }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} W, {1} rpm, {2} m, mode {3} ({4}, {5}), balance {6:0.0} %, smoothness {7:0.0} %",
                PowerW,
                CadenceRpm,
                OdometerM,
                Mode,
                Parameter1,
                Parameter2,
                BalanceLeftPercent,
                SmoothnessPercent);
        }
    }
}

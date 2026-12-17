#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// The gear the bike is in, reconciled from both channels: an instant BTP report sets
    /// it at once, the periodic Zycle Information report confirms it (<see cref="Source"/> becomes
    /// <see cref="GearEventSource.Periodic"/>) or, when the two disagree, replaces it; the disagreement goes to the
    /// diagnostic log only. For an instant report the chainring and sprocket are those of the table entry it resolves to.
    /// </summary>
    public readonly struct GearState
    {
        internal GearState(int chainring, int sprocket, int? tableIndex, double? ratio, GearEventSource source, TimeSpan arrivalTime)
        {
            Chainring = chainring;
            Sprocket = sprocket;
            TableIndex = tableIndex;
            Ratio = ratio;
            Source = source;
            ArrivalTime = arrivalTime;
        }

        /// <summary>Engaged chainring, 1-based (1 is the smallest; always 1 on a ZBike 2.0).</summary>
        public int Chainring { get; }

        /// <summary>Engaged sprocket, 1-based (1 is the largest; the gear number on a ZBike 2.0).</summary>
        public int Sprocket { get; }

        /// <summary>Position in the gear table, 1 (easiest) to its count; null when the bike reports a pair the table does not have.</summary>
        public int? TableIndex { get; }

        /// <summary>The table ratio of <see cref="TableIndex"/> (wheel turns per crank turn); null with it.</summary>
        public double? Ratio { get; }

        /// <summary>The channel that set the state last: Periodic once Zycle Information has confirmed it.</summary>
        public GearEventSource Source { get; }

        /// <summary>Arrival time of the report that set the state.</summary>
        public TimeSpan ArrivalTime { get; }

        /// <summary>True once Zycle Information reported this gear (never on a ZBike 2.0, which has no periodic readout).</summary>
        public bool IsConfirmed
        {
            get { return Source == GearEventSource.Periodic; }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "gear {0} (ring {1}, sprocket {2}, ratio {3:0.00}), {4}",
                TableIndex.HasValue ? TableIndex.Value.ToString(CultureInfo.InvariantCulture) : "?",
                Chainring,
                Sprocket,
                Ratio,
                IsConfirmed ? "confirmed" : "instant");
        }

        internal bool IsSameGear(GearState other)
        {
            return TableIndex == other.TableIndex && Chainring == other.Chainring && Sprocket == other.Sprocket;
        }
    }
}

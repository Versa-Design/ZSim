#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// One pedal stroke for the pedal-stroke panel (<c>RoseFrame</c>): the 24 power points of the Zycle
    /// Power Diagram, 0 to 345 degrees in steps of 15, with the stroke balance and smoothness of the latest Zycle
    /// Information. The bike sends one diagram per crank revolution, and only while its motor is still.
    /// Kept inline: building one allocates nothing.
    /// </summary>
    public readonly struct RoseFrame
    {
        /// <summary>Power points per stroke.</summary>
        public const int BinCount = ZyclePowerDiagram.BinCount;

        internal RoseFrame(ZyclePowerDiagram diagram, double? balanceLeftPercent, double? smoothnessPercent, TimeSpan arrivalTime)
        {
            Diagram = diagram;
            BalanceLeftPercent = balanceLeftPercent;
            SmoothnessPercent = smoothnessPercent;
            ArrivalTime = arrivalTime;
        }

        /// <summary>The decoded Power Diagram, powers as sent (0.1 W).</summary>
        public ZyclePowerDiagram Diagram { get; }

        /// <summary>Share of the stroke's power from the left half, in percent, from the latest Zycle Information; null when none is fresh.</summary>
        public double? BalanceLeftPercent { get; }

        /// <summary>Pedalling smoothness in percent from the latest Zycle Information; null when none is fresh.</summary>
        public double? SmoothnessPercent { get; }

        /// <summary>Clock time at which the diagram reached the device layer.</summary>
        public TimeSpan ArrivalTime { get; }

        /// <summary>Crank angle of point <paramref name="bin"/> (0 to 23) in degrees: 15 × bin.</summary>
        public static int AngleDegrees(int bin)
        {
            return ZyclePowerDiagram.AngleDegrees(bin);
        }

        /// <summary>Power at point <paramref name="bin"/> (0 to 23) in watts.</summary>
        public double PowerW(int bin)
        {
            return Diagram.PowerW(bin);
        }

        /// <summary>Copies the 24 powers, in watts, into <paramref name="destination"/> (at least 24 entries).</summary>
        public void CopyPowersWTo(Span<double> destination)
        {
            Diagram.CopyPowersWTo(destination);
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}, balance {1:0.0} %, smoothness {2:0.0} %",
                Diagram,
                BalanceLeftPercent,
                SmoothnessPercent);
        }
    }
}

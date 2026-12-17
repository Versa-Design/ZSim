#nullable enable
using System;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// One Indoor Bike Data notification as the ride engine consumes it (<c>BikeTelemetry</c>):
    /// time-stamped on arrival, with the ZBike 2.0 speed scale corrected. Power and cadence are the inputs of the
    /// physics; the speed is diagnostic only (the avatar speed comes from power through the physics model).
    /// </summary>
    public readonly struct BikeTelemetry
    {
        /// <summary>Factor that corrects the ZBike 2.0 speed field up to V1.15 (m/s × 36 written into a 0.01 km/h field).</summary>
        public const double ZBike20SpeedCorrection = 10.0;

        private BikeTelemetry(TimeSpan arrivalTime, IndoorBikeData data, double? speedKmh)
        {
            ArrivalTime = arrivalTime;
            Data = data;
            SpeedKmh = speedKmh;
        }

        /// <summary>Clock time at which the notification reached the device layer.</summary>
        public TimeSpan ArrivalTime { get; }

        /// <summary>The decoded frame, every field as sent.</summary>
        public IndoorBikeData Data { get; }

        public int? PowerW
        {
            get { return Data.InstantaneousPowerW; }
        }

        public double? CadenceRpm
        {
            get { return Data.InstantaneousCadenceRpm; }
        }

        /// <summary>The bike's own virtual speed in km/h, corrected for the ZBike 2.0 scale bug. Diagnostic only.</summary>
        public double? SpeedKmh { get; }

        /// <summary>The speed as the frame carries it (one tenth of the truth on a ZBike 2.0).</summary>
        public double? ReportedSpeedKmh
        {
            get { return Data.InstantaneousSpeedKmh; }
        }

        /// <summary>Resistance level on the scale of the bike's Supported Resistance Level Range.</summary>
        public int? ResistanceLevel
        {
            get { return Data.ResistanceLevel; }
        }

        public int? TotalDistanceM
        {
            get { return Data.TotalDistanceM; }
        }

        public int? ElapsedTimeS
        {
            get { return Data.ElapsedTimeS; }
        }

        /// <summary>Builds the sample; <paramref name="speedScaleBug"/> multiplies the speed by <see cref="ZBike20SpeedCorrection"/>.</summary>
        public static BikeTelemetry FromIndoorBikeData(IndoorBikeData data, TimeSpan arrivalTime, bool speedScaleBug)
        {
            double? speed = data.InstantaneousSpeedKmh;
            if (speed.HasValue && speedScaleBug)
            {
                speed = speed.Value * ZBike20SpeedCorrection;
            }

            return new BikeTelemetry(arrivalTime, data, speed);
        }
    }
}

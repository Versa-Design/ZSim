#nullable enable
using System.Globalization;
using ZSim.Core.Session;

namespace ZSim.Core.Ride
{
    /// <summary>The player's state after the last tick (HUD values, diagnostics, tests), as a value.</summary>
    public readonly struct RidePlayerState
    {
        internal RidePlayerState(
            string routeId,
            double positionS,
            double routeDistanceM,
            double distanceM,
            double laneM,
            double speedMps,
            double powerW,
            double cadenceRpm,
            int heartRateBpm,
            bool noPowerData,
            double gradePercent,
            double altitudeM,
            double draftSaving,
            bool inSupertuck,
            int lapIndex,
            int gearIndex,
            double gearRatio,
            RiderPose pose)
        {
            RouteId = routeId;
            PositionS = positionS;
            RouteDistanceM = routeDistanceM;
            DistanceM = distanceM;
            LaneM = laneM;
            SpeedMps = speedMps;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            HeartRateBpm = heartRateBpm;
            NoPowerData = noPowerData;
            GradePercent = gradePercent;
            AltitudeM = altitudeM;
            DraftSaving = draftSaving;
            InSupertuck = inSupertuck;
            LapIndex = lapIndex;
            GearIndex = gearIndex;
            GearRatio = gearRatio;
            Pose = pose;
        }

        public string RouteId { get; }

        /// <summary>Position on the route, m (wrapped every lap of a circuit).</summary>
        public double PositionS { get; }

        /// <summary>Unwrapped route distance, m (grows lap after lap).</summary>
        public double RouteDistanceM { get; }

        /// <summary>Distance ridden since go, m (the FIT distance).</summary>
        public double DistanceM { get; }

        public double LaneM { get; }

        /// <summary>Avatar speed from the physics, m/s.</summary>
        public double SpeedMps { get; }

        public double SpeedKmh
        {
            get { return SpeedMps * 3.6; }
        }

        /// <summary>Power from the bike through the sample-and-hold, W (0 without fresh data).</summary>
        public double PowerW { get; }

        public double CadenceRpm { get; }

        /// <summary>0 without a heart-rate source.</summary>
        public int HeartRateBpm { get; }

        /// <summary>The bike's power channel is stale: the physics rides with 0 W.</summary>
        public bool NoPowerData { get; }

        /// <summary>The grade the physics rides (0 on the flat road of a workout), %.</summary>
        public double GradePercent { get; }

        public double AltitudeM { get; }

        public double DraftSaving { get; }

        public bool InSupertuck { get; }

        /// <summary>Lap of the route (RouteTrack.LapAt; -1 on a lead-in).</summary>
        public int LapIndex { get; }

        /// <summary>-1 when the bike reports no gear.</summary>
        public int GearIndex { get; }

        public double GearRatio { get; }

        public RiderPose Pose { get; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} s={1:0.0} m d={2:0.0} m {3:0.00} km/h {4:0} W {5:0} rpm grade {6:0.0} % draft {7:0.00}",
                RouteId,
                PositionS,
                DistanceM,
                SpeedKmh,
                PowerW,
                CadenceRpm,
                GradePercent,
                DraftSaving);
        }
    }
}

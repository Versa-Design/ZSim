#nullable enable
using System;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Demo
{
    /// <summary>What the virtual rider feels of the bike: mode, road speed, gear, resistance and the power it is giving.</summary>
    public readonly struct VirtualRiderObservation
    {
        public VirtualRiderObservation(
            ZycleBikeMode mode,
            double roadSpeedMps,
            double gearRatio,
            int gearIndex,
            int gearCount,
            double basicTorqueNm,
            double measuredPowerW)
        {
            Mode = mode;
            RoadSpeedMps = roadSpeedMps;
            GearRatio = gearRatio;
            GearIndex = gearIndex;
            GearCount = gearCount;
            BasicTorqueNm = basicTorqueNm;
            MeasuredPowerW = measuredPowerW;
        }

        public ZycleBikeMode Mode { get; }

        /// <summary>The speed the rider's legs follow through the gear (the bike-side speed for the demo bike), m/s.</summary>
        public double RoadSpeedMps { get; }

        public double GearRatio { get; }

        public int GearIndex { get; }

        public int GearCount { get; }

        /// <summary>Crank torque of the basic-mode resistance, N m.</summary>
        public double BasicTorqueNm { get; }

        /// <summary>The power the bike measures from the rider, W (drives the heart rate).</summary>
        public double MeasuredPowerW { get; }

        /// <summary>Reads the observation off a demo bike model.</summary>
        public static VirtualRiderObservation From(SimulatedBikeModel bike)
        {
            if (bike is null)
            {
                throw new ArgumentNullException(nameof(bike));
            }

            return new VirtualRiderObservation(
                bike.Mode,
                bike.SpeedMps,
                bike.GearRatio,
                bike.GearIndex,
                bike.GearTable.Count,
                bike.ResistanceTorqueForLevel(bike.BasicResistanceLevel),
                bike.PowerW);
        }
    }

    /// <summary>What the virtual rider does in one update.</summary>
    public readonly struct VirtualRiderOutput
    {
        public VirtualRiderOutput(double cadenceRpm, double powerW, int shiftSteps, double heartRateBpm)
        {
            CadenceRpm = cadenceRpm;
            PowerW = powerW;
            ShiftSteps = shiftSteps;
            HeartRateBpm = heartRateBpm;
        }

        public double CadenceRpm { get; }

        /// <summary>Power going into the pedals, W.</summary>
        public double PowerW { get; }

        /// <summary>Gear steps the rider asks for (positive is harder); 0 for none.</summary>
        public int ShiftSteps { get; }

        public double HeartRateBpm { get; }
    }
}

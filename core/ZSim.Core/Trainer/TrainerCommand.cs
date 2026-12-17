#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Trainer
{
    /// <summary>Which FTMS control-point procedure a <see cref="TrainerCommand"/> carries.</summary>
    public enum TrainerCommandKind
    {
        /// <summary>Nothing to send this tick.</summary>
        None = 0,

        /// <summary>Set Indoor Bike Simulation Parameters (0x11).</summary>
        Simulation = 1,

        /// <summary>Set Target Power (0x05).</summary>
        TargetPower = 2,

        /// <summary>Set Target Resistance Level (0x04).</summary>
        ResistanceLevel = 3,
    }

    /// <summary>
    /// What the trainer controller asks the device layer to write, as a value (no allocation): a simulation
    /// command, a target power or a resistance level, or nothing. The device layer serialises the writes (one in
    /// flight, 2 s timeout, matched to the indication) and, if a newer command arrives while one is in flight, keeps
    /// only the newest (latest wins).
    /// </summary>
    public readonly struct TrainerCommand : IEquatable<TrainerCommand>
    {
        private readonly SimulationCommand simulation;
        private readonly int value;

        private TrainerCommand(TrainerCommandKind kind, SimulationCommand simulation, int value)
        {
            Kind = kind;
            this.simulation = simulation;
            this.value = value;
        }

        /// <summary>Nothing to send.</summary>
        public static TrainerCommand None
        {
            get { return default; }
        }

        public TrainerCommandKind Kind { get; }

        public bool IsNone
        {
            get { return Kind == TrainerCommandKind.None; }
        }

        /// <summary>The simulation operands; throws unless <see cref="Kind"/> is <see cref="TrainerCommandKind.Simulation"/>.</summary>
        public SimulationCommand Simulation
        {
            get
            {
                Require(TrainerCommandKind.Simulation);
                return simulation;
            }
        }

        /// <summary>Target power in W; throws unless <see cref="Kind"/> is <see cref="TrainerCommandKind.TargetPower"/>.</summary>
        public int TargetPowerW
        {
            get
            {
                Require(TrainerCommandKind.TargetPower);
                return value;
            }
        }

        /// <summary>Resistance level on the bike's 0x2AD6 scale; throws unless <see cref="Kind"/> is <see cref="TrainerCommandKind.ResistanceLevel"/>.</summary>
        public int ResistanceLevel
        {
            get
            {
                Require(TrainerCommandKind.ResistanceLevel);
                return value;
            }
        }

        public static TrainerCommand ForSimulation(SimulationCommand simulation)
        {
            return new TrainerCommand(TrainerCommandKind.Simulation, simulation, 0);
        }

        public static TrainerCommand ForTargetPower(int watts)
        {
            return new TrainerCommand(TrainerCommandKind.TargetPower, default, watts);
        }

        public static TrainerCommand ForResistanceLevel(int level)
        {
            return new TrainerCommand(TrainerCommandKind.ResistanceLevel, default, level);
        }

        /// <summary>The control-point write for this command (allocates; for the device layer, not the ride step).</summary>
        public byte[] ToControlPointWrite()
        {
            switch (Kind)
            {
                case TrainerCommandKind.Simulation:
                    return FtmsControlPointCodec.EncodeSetIndoorBikeSimulation(simulation.ToParameters());
                case TrainerCommandKind.TargetPower:
                    return FtmsControlPointCodec.EncodeSetTargetPower(value);
                case TrainerCommandKind.ResistanceLevel:
                    return FtmsControlPointCodec.EncodeSetTargetResistanceLevel(value);
                default:
                    throw new InvalidOperationException("There is nothing to write for a None command.");
            }
        }

        public bool Equals(TrainerCommand other)
        {
            return Kind == other.Kind && simulation.Equals(other.simulation) && value == other.value;
        }

        public override bool Equals(object? obj)
        {
            return obj is TrainerCommand other && Equals(other);
        }

        public override int GetHashCode()
        {
            return ((int)Kind * 397) ^ simulation.GetHashCode() ^ (value * 31);
        }

        public static bool operator ==(TrainerCommand left, TrainerCommand right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(TrainerCommand left, TrainerCommand right)
        {
            return !left.Equals(right);
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case TrainerCommandKind.Simulation:
                    return "SIM " + simulation;
                case TrainerCommandKind.TargetPower:
                    return "ERG " + value.ToString(CultureInfo.InvariantCulture) + " W";
                case TrainerCommandKind.ResistanceLevel:
                    return "resistance " + value.ToString(CultureInfo.InvariantCulture);
                default:
                    return "none";
            }
        }

        private void Require(TrainerCommandKind kind)
        {
            if (Kind != kind)
            {
                throw new InvalidOperationException("This is a " + Kind + " command, not " + kind + ".");
            }
        }
    }
}

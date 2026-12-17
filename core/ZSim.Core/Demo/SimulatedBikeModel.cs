#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// The demo bike's inside: a generic smart-bike model for development without hardware. It accepts the commands
    /// a ZBike accepts (FTMS simulation, target power and resistance level, gear changes, rider mass) and produces
    /// what a ZBike notifies, at the same rates. Deterministic and allocation-free per tick; time advances only
    /// through <see cref="Advance"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>The simulated bike model is simplified. Zycle devices internally use a more complex and realistic
    /// model.</b> Nothing here is taken from a Zycle device: it is the textbook point-mass model of a bicycle, with
    /// round constants, and it is not meant to match how a real bike feels or what it reports second by second.</para>
    /// <para><b>Simulation mode.</b></para>
    /// <list type="bullet">
    /// <item>pedal speed v_p = C x cadence x ratio / 60: the speed the engaged gear would give at this cadence, on a
    /// wheel of circumference C = 2.1 m;</item>
    /// <item>road force F(v) = m g sin(atan(G/100)) + K (v + w)^2 sgn(v + w) + Crr m g cos(atan(G/100)), with
    /// m = rider + bike, g = 9.80665 m/s^2, and K (kg/m) and Crr from the FTMS operands;</item>
    /// <item>speed: m dv/dt = P / max(v, 2 m/s) - F(v), P the power the rider puts in, v never below 0, integrated
    /// with one explicit step per control tick;</item>
    /// <item>without cadence the bike coasts under F(v) and stops for good once below 0.5 m/s;</item>
    /// <item>target power = F(v) x v_p, never negative: the road force at the bike's speed, felt through the gear.
    /// At a steady speed v_p = v and the target is the rider's own power.</item>
    /// </list>
    /// <para>The reported power in simulation mode is the rider's power; the target power positions the brake, which
    /// the resistance level reports. <b>Power (ERG) mode</b> holds the target whatever the cadence: the brake torque
    /// follows target / crank speed. <b>Basic mode</b> maps level 0-20 to a crank torque, a straight line. The brake
    /// follows its command with a first-order lag.</para>
    /// <para><b>Timing.</b> The model steps every 100 ms; notifications go out every 200 ms in race mode and every
    /// 1000 ms otherwise. Outside simulation mode the speed is the pedal speed.</para>
    /// </remarks>
    public sealed class SimulatedBikeModel
    {
        /// <summary>Standard gravity, m/s^2.</summary>
        public const double Gravity = 9.80665;

        /// <summary>Wheel circumference, m: about a 700C road wheel.</summary>
        public const double WheelCircumferenceM = 2.1;

        /// <summary>The drive force is P / v, with v taken as at least this, so that a standing start is finite.</summary>
        public const double LaunchSpeedMps = 2.0;

        /// <summary>A bike that is not pedalled stops once it rolls slower than this.</summary>
        public const double StopSpeedMps = 0.5;

        /// <summary>Time between two steps of the model.</summary>
        public const int ControlPeriodMs = 100;

        public const int RaceModePeriodMs = 200;
        public const int NormalNotificationPeriodMs = 1000;

        /// <summary>FTMS resistance level range.</summary>
        public const int ResistanceLevelMax = 20;

        /// <summary>FTMS target power range.</summary>
        public const int TargetPowerMaxW = 2000;

        /// <summary>Rolling resistance before any simulation command.</summary>
        public const double DefaultCrr = 0.004;

        /// <summary>Aero constant before any simulation command: 0.5 x 1.225 kg/m^3 x 0.32 m^2.</summary>
        public const double DefaultAeroK = 0.196;

        private readonly Queue<SimulatedBikeTelemetry> _notifications = new Queue<SimulatedBikeTelemetry>();
        private readonly DemoGearTable _gears;
        private readonly double _torqueMinNm;
        private readonly double _torquePerLevelNm;
        private readonly double _brakeResponseS;

        private long _lastTickMs;
        private long _lastNotificationMs;
        private bool _simulationActive;
        private double _accumulatedElapsedS;

        public SimulatedBikeModel(SimulatedBikeOptions? options = null)
        {
            SimulatedBikeOptions o = options ?? new SimulatedBikeOptions();
            _gears = o.GearTable ?? throw new ArgumentException("A gear table is required.", nameof(options));
            if (o.InitialGearIndex < 0 || o.InitialGearIndex >= _gears.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(options), o.InitialGearIndex, "The initial gear is outside the table.");
            }

            if (o.InitialResistanceLevel < 0 || o.InitialResistanceLevel > ResistanceLevelMax)
            {
                throw new ArgumentOutOfRangeException(nameof(options), o.InitialResistanceLevel, "The initial level must be in [0, 20].");
            }

            if (!(o.BasicTorqueMinNm >= 0.0 && o.BasicTorquePerLevelNm > 0.0 && o.BrakeResponseS > 0.0))
            {
                throw new ArgumentException("Brake torques and response must be positive.", nameof(options));
            }

            _torqueMinNm = o.BasicTorqueMinNm;
            _torquePerLevelNm = o.BasicTorquePerLevelNm;
            _brakeResponseS = o.BrakeResponseS;
            SetRiderMass(o.RiderMassKg, o.BikeMassKg);
            GearIndex = o.InitialGearIndex;
            RaceMode = o.RaceMode;
            BasicResistanceLevel = o.InitialResistanceLevel;
            Mode = ZycleBikeMode.BasicResistance;
            RollingResistance = DefaultCrr;
            AeroK = DefaultAeroK;
            BrakeTorqueNm = _torqueMinNm;
            IsStopped = true;
        }

        public ZycleBikeMode Mode { get; private set; }

        /// <summary>Bike time in milliseconds since construction.</summary>
        public long TimeMs { get; private set; }

        public bool RaceMode { get; private set; }

        public int NotificationPeriodMs
        {
            get { return RaceMode ? RaceModePeriodMs : NormalNotificationPeriodMs; }
        }

        public double GradePercent { get; private set; }

        /// <summary>Wind along the road in m/s, positive is a head wind.</summary>
        public double WindSpeedMps { get; private set; }

        public double RollingResistance { get; private set; }

        /// <summary>Aero constant K of F = K v^2, in kg/m.</summary>
        public double AeroK { get; private set; }

        public double RiderMassKg { get; private set; }

        public double BikeMassKg { get; private set; }

        public double TotalMassKg
        {
            get { return RiderMassKg + BikeMassKg; }
        }

        /// <summary>The ERG target last written (power mode).</summary>
        public int ErgTargetPowerW { get; private set; }

        /// <summary>The level last written (basic mode).</summary>
        public int BasicResistanceLevel { get; private set; }

        public DemoGearTable GearTable
        {
            get { return _gears; }
        }

        public int GearIndex { get; private set; }

        public double GearRatio
        {
            get { return _gears[GearIndex].Ratio; }
        }

        /// <summary>Cadence input, rpm.</summary>
        public double CadenceRpm { get; private set; }

        /// <summary>Power the rider puts into the pedals (input), W.</summary>
        public double EffortPowerW { get; private set; }

        /// <summary>Power the bike measures and reports, W.</summary>
        public double PowerW { get; private set; }

        /// <summary>Simulation mode: the road-model target; power mode: the ERG target; basic mode: 0.</summary>
        public double TargetPowerW { get; private set; }

        /// <summary>The bike-side speed the bike reports: the model speed in simulation mode, the pedal speed otherwise.</summary>
        public double SpeedMps
        {
            get { return Mode == ZycleBikeMode.Simulation ? ModelSpeedMps : PedalSpeedMps; }
        }

        /// <summary>The speed state v of the point-mass model, m/s.</summary>
        public double ModelSpeedMps { get; private set; }

        /// <summary>The pedal speed v_p, m/s.</summary>
        public double PedalSpeedMps { get; private set; }

        /// <summary>The road force of the last step, N.</summary>
        public double RoadForceN { get; private set; }

        /// <summary>The acceleration of the last step, m/s^2.</summary>
        public double AccelerationMps2 { get; private set; }

        /// <summary>Crank torque of the brake, N m.</summary>
        public double BrakeTorqueNm { get; private set; }

        /// <summary>FTMS resistance level 0-20 as the bike reports it.</summary>
        public int ResistanceLevel
        {
            get
            {
                if (Mode == ZycleBikeMode.BasicResistance)
                {
                    return BasicResistanceLevel;
                }

                double maxTorque = ResistanceTorqueForLevel(ResistanceLevelMax);
                double position = (BrakeTorqueNm - _torqueMinNm) / (maxTorque - _torqueMinNm);
                position = position < 0.0 ? 0.0 : (position > 1.0 ? 1.0 : position);
                return (int)Math.Round(position * ResistanceLevelMax, MidpointRounding.AwayFromZero);
            }
        }

        /// <summary>Seconds spent pedalling or coasting.</summary>
        public double ElapsedTimeS
        {
            get { return _accumulatedElapsedS; }
        }

        /// <summary>Metres ridden since construction.</summary>
        public double DistanceM { get; private set; }

        /// <summary>Simulation mode, no cadence, still rolling.</summary>
        public bool IsCoasting { get; private set; }

        /// <summary>Not pedalling and not rolling.</summary>
        public bool IsStopped { get; private set; }

        /// <summary>Notifications generated and not yet taken.</summary>
        public int PendingTelemetryCount
        {
            get { return _notifications.Count; }
        }

        /// <summary>Pedal speed for a cadence and a ratio: C x cadence x ratio / 60.</summary>
        public static double PedalSpeedFor(double cadenceRpm, double ratio)
        {
            double wheelRpm = cadenceRpm * ratio;
            return WheelCircumferenceM * (wheelRpm < 0.0 ? 0.0 : wheelRpm) / 60.0;
        }

        /// <summary>Crank torque of a basic-mode level, N m.</summary>
        public double ResistanceTorqueForLevel(int level)
        {
            return _torqueMinNm + (_torquePerLevelNm * level);
        }

        /// <summary>The road force F(v) under the current simulation parameters, N.</summary>
        public double RoadForceAt(double speedMps)
        {
            double mass = TotalMassKg;
            double angle = Math.Atan(GradePercent / 100.0);
            double relative = speedMps + WindSpeedMps;
            double gravity = mass * Gravity * Math.Sin(angle);
            double aero = AeroK * relative * relative;
            if (relative < 0.0)
            {
                aero = -aero;
            }

            double rolling = Math.Cos(angle) * RollingResistance * mass * Gravity;
            return gravity + aero + rolling;
        }

        /// <summary>Sets what the rider is doing: cadence in rpm and the power going into the pedals in W.</summary>
        public void SetPedalInput(double cadenceRpm, double powerW)
        {
            if (!(cadenceRpm >= 0.0 && cadenceRpm <= 250.0))
            {
                throw new ArgumentOutOfRangeException(nameof(cadenceRpm), cadenceRpm, "Cadence must be in [0, 250] rpm.");
            }

            if (!(powerW >= 0.0 && powerW <= 5000.0))
            {
                throw new ArgumentOutOfRangeException(nameof(powerW), powerW, "Power must be in [0, 5000] W.");
            }

            CadenceRpm = cadenceRpm;
            EffortPowerW = powerW;
        }

        /// <summary>
        /// FTMS Set Indoor Bike Simulation Parameters with the raw operands: wind (0.001 m/s), grade (0.01 %), Crr
        /// (0.0001), Cw (0.01 kg/m). The aero constant is K = 0.5 x Cw, the reading of the operand the app expects of a
        /// ZBike Infinity. Switches to simulation mode.
        /// </summary>
        public void SetSimulation(short windRaw, short gradeRaw, byte crrRaw, byte cwRaw)
        {
            WindSpeedMps = windRaw * 0.001;
            GradePercent = gradeRaw * 0.01;
            RollingResistance = crrRaw * 0.0001;
            AeroK = 0.5 * cwRaw * 0.01;
            EnterMode(ZycleBikeMode.Simulation);
        }

        /// <summary>As <see cref="SetSimulation(short, short, byte, byte)"/>, quantised through the wire encoding first.</summary>
        public void SetSimulation(IndoorBikeSimulationParameters parameters)
        {
            Span<byte> raw = stackalloc byte[IndoorBikeSimulationParameters.WireLength];
            parameters.WriteTo(raw);
            SetSimulation(
                BinaryPrimitives.ReadInt16LittleEndian(raw),
                BinaryPrimitives.ReadInt16LittleEndian(raw.Slice(2)),
                raw[4],
                raw[5]);
        }

        /// <summary>FTMS Set Target Power: 0-2000 W enters power mode; anything else is refused (result 0x03).</summary>
        public bool SetTargetPower(int watts)
        {
            if (watts < 0 || watts > TargetPowerMaxW)
            {
                return false;
            }

            ErgTargetPowerW = watts;
            EnterMode(ZycleBikeMode.Power);
            return true;
        }

        /// <summary>FTMS Set Target Resistance Level: 0-20 enters basic mode; anything else is refused.</summary>
        public bool SetResistanceLevel(int level)
        {
            if (level < 0 || level > ResistanceLevelMax)
            {
                return false;
            }

            BasicResistanceLevel = level;
            EnterMode(ZycleBikeMode.BasicResistance);
            return true;
        }

        /// <summary>
        /// Moves <paramref name="steps"/> gears along the table (positive is harder), stopping at its ends, and returns
        /// the new index. In simulation mode the new pedal speed takes effect at once.
        /// </summary>
        public int Shift(int steps)
        {
            long target = (long)GearIndex + steps;
            int index = (int)(target < 0 ? 0 : (target >= _gears.Count ? _gears.Count - 1 : target));
            ApplyGear(index);
            return GearIndex;
        }

        /// <summary>Engages a gear by table index; false when it is outside the table.</summary>
        public bool SetGearIndex(int index)
        {
            if (index < 0 || index >= _gears.Count)
            {
                return false;
            }

            ApplyGear(index);
            return true;
        }

        /// <summary>Race mode, as if the rider had set it on the bike: 5 Hz notifications when on, 1 Hz otherwise.</summary>
        public void SetRaceMode(bool enabled)
        {
            RaceMode = enabled;
        }

        /// <summary>Rider and bike mass the road model uses.</summary>
        public void SetRiderMass(double riderKg, double bikeKg)
        {
            if (!(riderKg >= 20.0 && riderKg <= 250.0) || !(bikeKg >= 0.0 && bikeKg <= 50.0))
            {
                throw new ArgumentOutOfRangeException(nameof(riderKg), "Rider mass must be in [20, 250] kg and bike mass in [0, 50] kg.");
            }

            RiderMassKg = riderKg;
            BikeMassKg = bikeKg;
        }

        /// <summary>Advances bike time by <paramref name="deltaMs"/>, running the model steps and notifications that fall due.</summary>
        public void Advance(long deltaMs)
        {
            if (deltaMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaMs), deltaMs, "Time only moves forward.");
            }

            long end = TimeMs + deltaMs;
            while (true)
            {
                long nextTick = _lastTickMs + ControlPeriodMs;
                long nextNotification = _lastNotificationMs + NotificationPeriodMs;
                long next = Math.Min(nextTick, nextNotification);
                if (next > end)
                {
                    break;
                }

                TimeMs = next;
                if (next == nextTick)
                {
                    ControlTick((next - _lastTickMs) / 1000.0);
                    _lastTickMs = next;
                }

                if (next == nextNotification)
                {
                    _notifications.Enqueue(Snapshot());
                    _lastNotificationMs = next;
                }
            }

            TimeMs = end;
        }

        /// <summary>Takes the oldest pending notification.</summary>
        public bool TryDequeueTelemetry(out SimulatedBikeTelemetry telemetry)
        {
            if (_notifications.Count > 0)
            {
                telemetry = _notifications.Dequeue();
                return true;
            }

            telemetry = default;
            return false;
        }

        /// <summary>The notification the bike would send now.</summary>
        public SimulatedBikeTelemetry Snapshot()
        {
            DemoGear gear = _gears[GearIndex];
            return new SimulatedBikeTelemetry(
                TimeMs,
                (int)Math.Round(PowerW, MidpointRounding.AwayFromZero),
                (int)CadenceRpm,
                SpeedMps,
                ResistanceLevel,
                (int)ElapsedTimeS,
                (int)DistanceM,
                Mode,
                GearIndex,
                gear.RingIndex,
                gear.SprocketIndex,
                gear.Ratio,
                (int)Math.Round(TargetPowerW, MidpointRounding.AwayFromZero));
        }

        private void ApplyGear(int index)
        {
            if (index == GearIndex)
            {
                return;
            }

            GearIndex = index;
            if (Mode == ZycleBikeMode.Simulation)
            {
                // The rider feels the new gear at once: same road force, another pedal speed.
                PedalSpeedMps = PedalSpeedFor(CadenceRpm, GearRatio);
                TargetPowerW = SimulationTargetPower(CadenceRpm > 0.0);
            }
        }

        private void EnterMode(ZycleBikeMode mode)
        {
            if (mode == ZycleBikeMode.Simulation)
            {
                if (!_simulationActive)
                {
                    // Start from the speed the pedals are giving, so that the change of mode has no jump.
                    ModelSpeedMps = PedalSpeedMps;
                    IsCoasting = false;
                    AccelerationMps2 = 0.0;
                    _simulationActive = true;
                }
            }
            else
            {
                _simulationActive = false;
                IsCoasting = false;
            }

            Mode = mode;
        }

        private void ControlTick(double dtS)
        {
            double cadence = CadenceRpm;
            bool pedalling = cadence > 0.0;
            PedalSpeedMps = PedalSpeedFor(cadence, GearRatio);
            double crankSpeed = cadence * 2.0 * Math.PI / 60.0;

            switch (Mode)
            {
                case ZycleBikeMode.Simulation:
                    SimulationTick(dtS, pedalling, crankSpeed);
                    break;
                case ZycleBikeMode.Power:
                    TargetPowerW = ErgTargetPowerW;
                    MoveBrake(pedalling ? ErgTargetPowerW / crankSpeed : _torqueMinNm, dtS);
                    PowerW = pedalling ? BrakeTorqueNm * crankSpeed : 0.0;
                    break;
                default:
                    TargetPowerW = 0.0;
                    MoveBrake(ResistanceTorqueForLevel(BasicResistanceLevel), dtS);
                    PowerW = pedalling ? BrakeTorqueNm * crankSpeed : 0.0;
                    break;
            }

            bool moving = pedalling || IsCoasting;
            IsStopped = !moving;
            if (moving && dtS > 0.0)
            {
                _accumulatedElapsedS += dtS;
                DistanceM += SpeedMps * dtS;
            }
        }

        private void SimulationTick(double dtS, bool pedalling, double crankSpeed)
        {
            // Newton's second law for a point mass: the rider's power pushes, the road force holds back.
            double force = RoadForceAt(ModelSpeedMps);
            double drive = pedalling ? EffortPowerW / Math.Max(ModelSpeedMps, LaunchSpeedMps) : 0.0;
            AccelerationMps2 = (drive - force) / TotalMassKg;
            ModelSpeedMps = Math.Max(0.0, ModelSpeedMps + (AccelerationMps2 * dtS));
            if (!pedalling && ModelSpeedMps < StopSpeedMps)
            {
                ModelSpeedMps = 0.0;
            }

            IsCoasting = !pedalling && ModelSpeedMps > 0.0;
            RoadForceN = RoadForceAt(ModelSpeedMps);
            TargetPowerW = SimulationTargetPower(pedalling);
            PowerW = pedalling ? EffortPowerW : 0.0;
            MoveBrake(pedalling ? TargetPowerW / crankSpeed : _torqueMinNm, dtS);
        }

        // The road force at the bike's speed, felt through the gear; nothing to hold while the pedals are still.
        private double SimulationTargetPower(bool pedalling)
        {
            double target = pedalling ? RoadForceAt(ModelSpeedMps) * PedalSpeedMps : 0.0;
            return target > 0.0 ? target : 0.0;
        }

        private void MoveBrake(double commandNm, double dtS)
        {
            double max = ResistanceTorqueForLevel(ResistanceLevelMax);
            double command = commandNm < _torqueMinNm ? _torqueMinNm : (commandNm > max ? max : commandNm);
            if (dtS > 0.0)
            {
                BrakeTorqueNm += (command - BrakeTorqueNm) * (1.0 - Math.Exp(-dtS / _brakeResponseS));
            }
        }
    }
}

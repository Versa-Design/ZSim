#nullable enable
using System;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Trainer
{
    /// <summary>
    /// Decides what the app writes to the bike, and when. Pure policy: the caller passes the
    /// time from the ride's injected clock and the current situation every tick (normally every 20 ms), and gets
    /// back at most one <see cref="TrainerCommand"/> to hand to the device layer. No I/O, no wall clock, no
    /// allocations in <see cref="Update"/>.
    /// </summary>
    /// <remarks>
    /// <para>SIM mode: grade_sent = G(s + v t_la) x difficulty (negative grades are sent as they are, scaled the
    /// same way: the Infinity floors its target power at 0). wind_sent = sqrt(1 - s) (v + w_env) - v, clamped to
    /// +-10 m/s: the tail wind that makes the bike's K (v + w)^2 equal the app's drafted 0.5 rho CdA (1 - s) (v + w_env)^2
    /// (with no environmental wind this is w_env + v (sqrt(1 - s) - 1)); without the DraftFeel flag it is
    /// w_env. Crr in 0.0001 units; Cw byte per <see cref="BikeGeneration"/>.</para>
    /// <para>Send policy: a SIM command is due when the grade sent moved by &gt;= 0.1 %, the wind sent by &gt;= 0.3 m/s,
    /// the Crr or Cw byte changed (a surface, tyre, wet or position change), or 1 s passed since the last command
    /// (keep-alive). ERG and Watt Lock send the target on every interval change (<see cref="SetErgTarget"/>) and
    /// whenever the effective target changes (+-1 W edits, the guard, the bike's range); resistance mode sends the
    /// level when it changes. A mode change, <see cref="ForceResend"/> or the first tick always makes a command
    /// due. Commands of any kind are at least 200 ms apart (5 Hz); a change that arrives inside that window is
    /// coalesced and goes out at the end of it with the values of that tick (latest wins).</para>
    /// <para>The device layer keeps one write in flight and, when a newer command arrives meanwhile, only the newest.
    /// The time must not go backwards; call <see cref="Reset"/> when a new ride or connection starts.</para>
    /// </remarks>
    public sealed class TrainerController
    {
        private const double TimeEpsilonS = 1e-6;

        private readonly TrainerPolicyConfig config;
        private readonly ErgCadenceGuard guard;

        private TrainerMode mode;
        private BikeGeneration generation;
        private double difficultyPercent;
        private double lookaheadS;
        private int ergTargetW;
        private int requestedResistanceLevel;
        private bool resendRequested;
        private bool hasPowerRange;
        private FtmsSupportedRange powerRange;
        private bool hasResistanceRange;
        private FtmsSupportedRange resistanceRange;

        private TrainerCommand lastCommand;
        private double lastCommandTimeS;

        public TrainerController(TrainerPolicyConfig config, BikeGeneration generation)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            config.Validate();
            this.config = config;
            Generation = generation;
            mode = TrainerMode.Simulation;
            difficultyPercent = config.DefaultDifficultyPercent;
            lookaheadS = config.DefaultLookaheadS;
            DraftFeel = config.DefaultDraftFeel;
            guard = new ErgCadenceGuard(config, config.DefaultErgGuardEnabled);
            lastCommandTimeS = double.NegativeInfinity;
        }

        public TrainerPolicyConfig Config
        {
            get { return config; }
        }

        public TrainerMode Mode
        {
            get { return mode; }
        }

        /// <summary>The bike generation the Cw byte is computed for (see <see cref="BikeGeneration"/>).</summary>
        public BikeGeneration Generation
        {
            get
            {
                return generation;
            }

            set
            {
                if (value != BikeGeneration.Infinity && value != BikeGeneration.ZBike20)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown bike generation.");
                }

                generation = value;
            }
        }

        /// <summary>Trainer difficulty, 0-100 % of the route grade sent in SIM mode (the avatar always uses the real grade). Clamped.</summary>
        public double DifficultyPercent
        {
            get
            {
                return difficultyPercent;
            }

            set
            {
                RequireFinite(value, nameof(value));
                difficultyPercent = Math.Max(0.0, Math.Min(100.0, value));
            }
        }

        /// <summary>Grade lookahead t_la, s, clamped to 0 - <see cref="TrainerPolicyConfig.MaxLookaheadS"/> (1 s).</summary>
        public double LookaheadSeconds
        {
            get
            {
                return lookaheadS;
            }

            set
            {
                RequireFinite(value, nameof(value));
                lookaheadS = Math.Max(0.0, Math.Min(config.MaxLookaheadS, value));
            }
        }

        /// <summary>DraftFeel feature flag: send the draft saving as a tail wind (default on).</summary>
        public bool DraftFeel { get; set; }

        /// <summary>The ERG spiral-of-death guard (default from the config; off for advanced riders).</summary>
        public bool ErgGuardEnabled
        {
            get { return guard.Enabled; }
            set { guard.Enabled = value; }
        }

        /// <summary>True while the guard holds the ERG target at 70 %.</summary>
        public bool ErgGuardEngaged
        {
            get { return guard.Engaged; }
        }

        /// <summary>The ERG / Watt Lock target as set (interval value plus edits), W.</summary>
        public int ErgTargetW
        {
            get { return ergTargetW; }
        }

        /// <summary>The target actually sent: the guard factor applied, clamped to the bike's power range, W.</summary>
        public int EffectiveErgTargetW
        {
            get
            {
                double target = ergTargetW * guard.TargetFactor;
                return ClampPower((long)Math.Round(target, MidpointRounding.AwayFromZero));
            }
        }

        /// <summary>The resistance level sent in resistance mode: the requested level clamped to the bike's range.</summary>
        public int ResistanceLevel
        {
            get { return ClampResistance(requestedResistanceLevel); }
        }

        /// <summary>The last command returned by <see cref="Update"/> (None before the first).</summary>
        public TrainerCommand LastCommand
        {
            get { return lastCommand; }
        }

        /// <summary>When <see cref="LastCommand"/> was returned, s (negative infinity before the first).</summary>
        public double LastCommandTimeS
        {
            get { return lastCommandTimeS; }
        }

        /// <summary>How far ahead of the avatar to sample the lookahead grade: v x t_la, m.</summary>
        public double LookaheadDistanceM(double speedMps)
        {
            if (!(speedMps > 0.0) || double.IsInfinity(speedMps))
            {
                return 0.0;
            }

            return speedMps * lookaheadS;
        }

        /// <summary>
        /// The tail (negative) wind that reproduces a draft saving <paramref name="draftSaving"/> in the bike's
        /// K (v + w)^2 term, environmental wind included, before the clamp: sqrt(1 - s) (v + w_env) - v, m/s.
        /// </summary>
        public static double DraftFeelWindMps(double speedMps, double environmentWindMps, double draftSaving)
        {
            double s = Math.Max(0.0, Math.Min(1.0, draftSaving));
            return environmentWindMps + ((Math.Sqrt(1.0 - s) - 1.0) * (speedMps + environmentWindMps));
        }

        /// <summary>SIM mode (free ride, routes, races, pace rides).</summary>
        public void SelectSimulation()
        {
            ChangeMode(TrainerMode.Simulation);
        }

        /// <summary>ERG mode with a first target (workouts).</summary>
        public void SelectErg(int targetW)
        {
            ergTargetW = Math.Max(0, targetW);
            ChangeMode(TrainerMode.Erg);
        }

        /// <summary>Watt Lock with a target: ERG on the bike while the avatar moves by the physics.</summary>
        public void SelectWattLock(int targetW)
        {
            ergTargetW = Math.Max(0, targetW);
            ChangeMode(TrainerMode.WattLock);
        }

        /// <summary>Manual resistance mode at a level of the bike's 0x2AD6 scale.</summary>
        public void SelectResistance(int level)
        {
            requestedResistanceLevel = level;
            ChangeMode(TrainerMode.Resistance);
        }

        /// <summary>
        /// A new ERG / Watt Lock target (an interval change): sent at the next opportunity even when the value is the
        /// same as before. Stored but not sent in the other modes.
        /// </summary>
        public void SetErgTarget(int targetW)
        {
            ergTargetW = Math.Max(0, targetW);
            if (IsErgLike(mode))
            {
                resendRequested = true;
            }
        }

        /// <summary>Edits the ERG / Watt Lock target by <paramref name="deltaW"/> (the +-1 W keys); never below 0.</summary>
        public void AdjustErgTarget(int deltaW)
        {
            long target = (long)ergTargetW + deltaW;
            ergTargetW = (int)Math.Max(0L, Math.Min(int.MaxValue, target));
        }

        /// <summary>Changes the level used in resistance mode; sent when the clamped level changes.</summary>
        public void SetResistanceLevel(int level)
        {
            requestedResistanceLevel = level;
        }

        /// <summary>The bike's Supported Power Range (0x2AD8, read at connect): ERG targets are clamped into it.</summary>
        public void SetPowerRange(FtmsSupportedRange range)
        {
            RequireOrdered(range, nameof(range));
            powerRange = range;
            hasPowerRange = true;
        }

        /// <summary>The bike's Supported Resistance Level Range (0x2AD6, read at connect): levels are clamped into it.</summary>
        public void SetResistanceRange(FtmsSupportedRange range)
        {
            RequireOrdered(range, nameof(range));
            resistanceRange = range;
            hasResistanceRange = true;
        }

        /// <summary>Forgets the bike's ranges (another bike): targets are then only clamped to their wire fields.</summary>
        public void ClearRanges()
        {
            hasPowerRange = false;
            hasResistanceRange = false;
        }

        /// <summary>Makes the next <see cref="Update"/> send the current command even if nothing changed (after a reconnect or a failed write).</summary>
        public void ForceResend()
        {
            resendRequested = true;
        }

        /// <summary>Forgets what was sent and when (new ride or connection); the next <see cref="Update"/> sends at once.</summary>
        public void Reset()
        {
            lastCommand = TrainerCommand.None;
            lastCommandTimeS = double.NegativeInfinity;
            resendRequested = false;
            guard.Reset();
        }

        /// <summary>
        /// One tick at <paramref name="nowS"/> (seconds on the ride clock, never decreasing): returns the command to
        /// write now, or <see cref="TrainerCommand.None"/>.
        /// </summary>
        public TrainerCommand Update(double nowS, in TrainerInputs inputs)
        {
            if (double.IsNaN(nowS) || double.IsInfinity(nowS))
            {
                throw new ArgumentOutOfRangeException(nameof(nowS), nowS, "The time must be a finite number of seconds.");
            }

            guard.Update(nowS, inputs.CadenceRpm, IsErgLike(mode) && ergTargetW > 0);

            TrainerCommand candidate = Candidate(inputs);
            if (!IsDue(nowS, candidate))
            {
                return TrainerCommand.None;
            }

            if (nowS - lastCommandTimeS < config.MinCommandIntervalS() - TimeEpsilonS)
            {
                return TrainerCommand.None;
            }

            lastCommand = candidate;
            lastCommandTimeS = nowS;
            resendRequested = false;
            return candidate;
        }

        /// <summary>
        /// The command that leaves the bike neutral before the app disconnects (the bike keeps mode, target and slope after a
        /// disconnect): SIM with grade 0 and no wind, ERG / Watt Lock at 0 W, or
        /// resistance at the lowest level. Not rate-limited and not recorded as sent.
        /// </summary>
        public TrainerCommand ReleaseCommand(in TrainerInputs inputs)
        {
            switch (mode)
            {
                case TrainerMode.Erg:
                case TrainerMode.WattLock:
                    return TrainerCommand.ForTargetPower(ClampPower(0));
                case TrainerMode.Resistance:
                    return TrainerCommand.ForResistanceLevel(ClampResistance(int.MinValue));
                default:
                    return TrainerCommand.ForSimulation(SimulationCommand.Create(
                        0.0,
                        0.0,
                        NonNegativeOrZero(inputs.Crr),
                        NonNegativeOrZero(inputs.CdaM2),
                        AirDensity(inputs),
                        generation));
            }
        }

        private static bool IsErgLike(TrainerMode value)
        {
            return value == TrainerMode.Erg || value == TrainerMode.WattLock;
        }

        private static double FiniteOrZero(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value) ? 0.0 : value;
        }

        private static double NonNegativeOrZero(double value)
        {
            return value > 0.0 && !double.IsInfinity(value) ? value : 0.0;
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be a finite number.");
            }
        }

        private static void RequireOrdered(FtmsSupportedRange range, string name)
        {
            if (range.Minimum > range.Maximum)
            {
                throw new ArgumentException("The range minimum exceeds its maximum: " + range + ".", name);
            }
        }

        private void ChangeMode(TrainerMode newMode)
        {
            if (newMode != mode)
            {
                guard.Reset();
            }

            mode = newMode;
            resendRequested = true;
        }

        private TrainerCommand Candidate(in TrainerInputs inputs)
        {
            switch (mode)
            {
                case TrainerMode.Erg:
                case TrainerMode.WattLock:
                    return TrainerCommand.ForTargetPower(EffectiveErgTargetW);
                case TrainerMode.Resistance:
                    return TrainerCommand.ForResistanceLevel(ResistanceLevel);
                default:
                    return TrainerCommand.ForSimulation(BuildSimulation(inputs));
            }
        }

        private SimulationCommand BuildSimulation(in TrainerInputs inputs)
        {
            double? ahead = inputs.LookaheadGradePercent;
            double aheadValue = ahead.GetValueOrDefault();
            bool aheadKnown = ahead.HasValue && !double.IsNaN(aheadValue) && !double.IsInfinity(aheadValue);
            double grade = lookaheadS > 0.0 && aheadKnown ? aheadValue : inputs.RouteGradePercent;
            grade = FiniteOrZero(grade) * (difficultyPercent / 100.0);

            double environmentWind = FiniteOrZero(inputs.EnvironmentWindMps);
            double wind = environmentWind;
            if (DraftFeel)
            {
                wind = DraftFeelWindMps(
                    Math.Max(0.0, FiniteOrZero(inputs.SpeedMps)),
                    environmentWind,
                    FiniteOrZero(inputs.DraftSaving));
            }

            wind = Math.Max(-config.WindClampMps, Math.Min(config.WindClampMps, wind));
            return SimulationCommand.Create(
                grade,
                wind,
                NonNegativeOrZero(inputs.Crr),
                NonNegativeOrZero(inputs.CdaM2),
                AirDensity(inputs),
                generation);
        }

        private double AirDensity(in TrainerInputs inputs)
        {
            double rho = inputs.AirDensityKgM3;
            return rho > 0.0 && !double.IsInfinity(rho) ? rho : config.FallbackAirDensityKgM3;
        }

        private bool IsDue(double nowS, in TrainerCommand candidate)
        {
            if (resendRequested || lastCommand.Kind != candidate.Kind)
            {
                return true;
            }

            switch (candidate.Kind)
            {
                case TrainerCommandKind.Simulation:
                    SimulationCommand next = candidate.Simulation;
                    SimulationCommand sent = lastCommand.Simulation;
                    if (Math.Abs(next.GradeRaw - sent.GradeRaw) >= GradeThresholdRaw())
                    {
                        return true;
                    }

                    if (Math.Abs(next.WindRaw - sent.WindRaw) >= WindThresholdRaw())
                    {
                        return true;
                    }

                    if (next.CrrRaw != sent.CrrRaw || next.CwRaw != sent.CwRaw)
                    {
                        return true;
                    }

                    return nowS - lastCommandTimeS >= config.KeepAlivePeriodS - TimeEpsilonS;
                case TrainerCommandKind.TargetPower:
                    return candidate.TargetPowerW != lastCommand.TargetPowerW;
                case TrainerCommandKind.ResistanceLevel:
                    return candidate.ResistanceLevel != lastCommand.ResistanceLevel;
                default:
                    return false;
            }
        }

        private int GradeThresholdRaw()
        {
            return (int)Math.Round(config.GradeChangeThresholdPercent * SimulationCommand.GradeUnitsPerPercent, MidpointRounding.AwayFromZero);
        }

        private int WindThresholdRaw()
        {
            return (int)Math.Round(config.WindChangeThresholdMps * SimulationCommand.WindUnitsPerMps, MidpointRounding.AwayFromZero);
        }

        private int ClampPower(long watts)
        {
            long min = hasPowerRange ? powerRange.Minimum : 0;
            long max = hasPowerRange ? powerRange.Maximum : short.MaxValue;
            return (int)Math.Max(min, Math.Min(max, watts));
        }

        private int ClampResistance(int level)
        {
            int min = hasResistanceRange ? resistanceRange.Minimum : byte.MinValue;
            int max = hasResistanceRange ? resistanceRange.Maximum : byte.MaxValue;
            return Math.Max(min, Math.Min(max, level));
        }
    }
}

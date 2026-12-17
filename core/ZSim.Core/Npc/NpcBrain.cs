#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Session;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// The decision-maker of one NPC: every tick (20 ms) it turns an <see cref="NpcContext"/> into a
    /// target power and a lane intent. Deterministic: everything random comes from the injected source (one stream
    /// per NPC) and from seeded value noise, so the same seed and the same contexts give the same decisions.
    /// No allocation per tick.
    /// </summary>
    /// <remarks>
    /// <para><b>Power.</b> A role baseline (pacer: its target W/kg; companion and traffic: a fraction of FTP; racer:
    /// set by its tactic) times smooth value noise of amplitude proportional to 1 - steadiness, times terrain terms
    /// (effort rises on climbs, more for climbers and in KOMs; everyone eases on descents), times a group term (a
    /// companion's cohesion band, a pacer's rubber band). A rider holding a wheel replaces the baseline by a speed
    /// controller that keeps it about a metre behind (capped at 1.6 x the baseline), because the power a wheel needs
    /// in the draft is far below the rider's own pace; a rider without a wheel eases before running into the rider
    /// in front. Racers run a tactic machine (sit-in, attack, chase, lead-out, sprint) whose transitions are seeded
    /// draws: attacks are likelier on gradients and for aggressive climbers, sprints launch at 150-400 m from the
    /// line depending on aggression. The ridden power follows the desired power with a first-order lag (faster
    /// during launches).</para>
    /// <para><b>Physiology.</b> The result is bounded by the rider's peak power and by its W' balance: the ceiling
    /// falls linearly from peak power to critical power as W' drains from 32 % to 2 %, and never allows a tick to
    /// overdraw the balance (P &lt;= CP + W'bal / dt). An attack therefore always ends, by plan or by fatigue.</para>
    /// <para><b>Lane.</b> Draft-seekers tuck in behind the nearest wheel ahead within 10 m; riders who do not want a
    /// wheel overtake a slower rider in their lane; sociable companions and traffic ride alongside a neighbour;
    /// everyone else holds a preferred lane drawn at creation, right of the centre line (pacers: the mean lane). Overtakes
    /// pass on the left.</para>
    /// </remarks>
    public sealed class NpcBrain
    {
        private const NpcSegmentFlags SprintSegments = NpcSegmentFlags.Sprint | NpcSegmentFlags.Finish;
        private const double FastOctaveOffset = 7919.5;
        private const double BlockerRangeM = 6.0;
        private const double InLineLateralM = 0.8;
        private const double MaxWheelLateralM = 2.5;
        private const double AlongsideRangeM = 3.0;
        private const double AlongsideOffsetM = 0.9;
        private const double CohesionRangeM = 60.0;
        private const double OverlapM = 0.5;

        private static readonly NpcNeighbour[] NoNeighbours = new NpcNeighbour[0];

        private readonly NpcPersonality _personality;
        private readonly IRandomSource _random;
        private readonly NpcBrainTuning _tuning;
        private readonly ValueNoise1D _noise;
        private readonly double _homeLaneM;
        private readonly double _cruiseFraction;
        private readonly double _launchDistanceM;

        private double _timeS;
        private double _powerW;
        private RacerTactic _tactic;
        private double _tacticTimeS;
        private double _attackDurationS;
        private double _attackCooldownS;
        private bool _wantsDraft;
        private double _draftDecisionTimerS;
        private NpcSegmentFlags _previousSegment;
        private bool _contestSprint;
        private bool _sprintSurge;
        private bool _approachArmed = true;
        private bool _leadOutPlanned;
        private bool _following;
        private double _followPowerW;

        public NpcBrain(NpcPersonality personality, IRandomSource random, NpcBrainTuning? tuning = null)
        {
            _personality = personality ?? throw new ArgumentNullException(nameof(personality));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _tuning = tuning ?? new NpcBrainTuning();
            if (!(_tuning.RubberBandComfortFraction > 0.0 && _tuning.RubberBandComfortFraction < 1.0))
            {
                throw new ArgumentException("The rubber band comfort fraction must be in (0, 1).", nameof(tuning));
            }

            if (!(_tuning.WPrimeFullAccessFraction > _tuning.WPrimeReserveFraction && _tuning.WPrimeReserveFraction >= 0.0))
            {
                throw new ArgumentException("W' full access must lie above the reserve.", nameof(tuning));
            }

            _noise = new ValueNoise1D(random.NextUInt64());
            // Riders keep right: lanes around a mean right of the centre; traffic stays spread over the road.
            bool traffic = personality.Role == NpcRole.Traffic;
            double spread = traffic ? _tuning.TrafficHomeLaneSpreadM : _tuning.HomeLaneSpreadM;
            double mean = traffic ? 0.0 : _tuning.HomeLaneMeanM;
            double homeLane = mean + random.NextRange(-spread, spread);
            _homeLaneM = personality.Role == NpcRole.Pacer ? _tuning.HomeLaneMeanM : homeLane;
            _cruiseFraction = random.NextRange(_tuning.TrafficPaceMinFraction, _tuning.TrafficPaceMaxFraction);
            _launchDistanceM = _tuning.SprintLaunchBaseM + (_tuning.SprintLaunchPerAggressionM * personality.Traits.Aggression);
            _attackCooldownS = 0.5 * _tuning.AttackCooldownS;
            _wantsDraft = DrawDraftWish();
            _draftDecisionTimerS = _tuning.DraftDecisionPeriodS;
        }

        public NpcPersonality Personality
        {
            get { return _personality; }
        }

        public RacerTactic Tactic
        {
            get { return _tactic; }
        }

        /// <summary>The lane the rider returns to when nothing else draws it, in metres.</summary>
        public double HomeLaneM
        {
            get { return _homeLaneM; }
        }

        /// <summary>Distance before the end of a sprint segment at which this rider launches, in metres.</summary>
        public double SprintLaunchDistanceM
        {
            get { return _launchDistanceM; }
        }

        /// <summary>The power decided at the last tick, in watts.</summary>
        public double LastPowerW
        {
            get { return _powerW; }
        }

        /// <summary>Seconds of decisions taken so far.</summary>
        public double TimeS
        {
            get { return _timeS; }
        }

        /// <summary>Decides this tick's power and lane.</summary>
        public NpcDecision Tick(in NpcContext context)
        {
            double dt = context.DeltaTimeS > 0.0 ? context.DeltaTimeS : NpcBrainTuning.DefaultTickS;
            _timeS += dt;
            IReadOnlyList<NpcNeighbour> neighbours = context.Neighbours ?? NoNeighbours;
            double capacity = _personality.WPrimeJ;
            double balance = Clamp(context.WPrimeBalanceJ, 0.0, capacity);
            double fraction = balance / capacity;

            UpdateDraftWish(dt);
            UpdateSegmentDecisions(context, fraction);

            int wheel = FindWheel(neighbours);
            int blocker = FindBlocker(neighbours);
            double gapAhead = GapToRiderAhead(neighbours);

            if (_personality.Role == NpcRole.Racer)
            {
                UpdateTactic(context, dt, fraction, gapAhead);
            }

            bool effort = _tactic != RacerTactic.SitIn || _sprintSurge;
            bool seeking = SeeksDraft(effort);
            double baseline = Baseline(context, neighbours);
            double desired;
            if (seeking && wheel >= 0)
            {
                desired = FollowWheel(context, neighbours[wheel], baseline, dt);
            }
            else
            {
                _following = false;
                desired = baseline * BlockerFactor(context, neighbours, blocker, effort);
            }

            NpcLaneIntent lane = ChooseLane(context, neighbours, wheel, blocker, seeking, effort);

            double response = effort ? _tuning.LaunchResponseS : _tuning.PowerResponseS;
            double power = _powerW + ((desired - _powerW) * (1.0 - Math.Exp(-dt / response)));

            double cp = _personality.CriticalPowerW;
            double peak = _personality.PeakPowerW;
            double access = Clamp((fraction - _tuning.WPrimeReserveFraction) / (_tuning.WPrimeFullAccessFraction - _tuning.WPrimeReserveFraction), 0.0, 1.0);
            double ceiling = Math.Min(peak, cp + ((peak - cp) * access));
            double overdraw = cp + (balance / dt);
            power = Math.Min(power, Math.Min(ceiling, overdraw));
            if (!(power > 0.0))
            {
                power = 0.0;
            }

            _powerW = power;
            _previousSegment = context.Segment;
            return new NpcDecision(power, lane, _tactic, desired);
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value))
            {
                return min;
            }

            return value < min ? min : (value > max ? max : value);
        }

        private static int FindWheel(IReadOnlyList<NpcNeighbour> neighbours, double rangeM)
        {
            int best = -1;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < neighbours.Count; i++)
            {
                NpcNeighbour n = neighbours[i];
                if (n.GapM > 0.0 && n.GapM <= rangeM && Math.Abs(n.LateralM) <= MaxWheelLateralM)
                {
                    double distance = (n.GapM * n.GapM) + (n.LateralM * n.LateralM);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = i;
                    }
                }
            }

            return best;
        }

        private static int FindBlocker(IReadOnlyList<NpcNeighbour> neighbours)
        {
            int best = -1;
            double bestGap = double.MaxValue;
            for (int i = 0; i < neighbours.Count; i++)
            {
                NpcNeighbour n = neighbours[i];
                if (n.GapM > 0.0 && n.GapM <= BlockerRangeM && Math.Abs(n.LateralM) < InLineLateralM && n.GapM < bestGap)
                {
                    bestGap = n.GapM;
                    best = i;
                }
            }

            return best;
        }

        private static double GapToRiderAhead(IReadOnlyList<NpcNeighbour> neighbours)
        {
            double gap = double.PositiveInfinity;
            for (int i = 0; i < neighbours.Count; i++)
            {
                double g = neighbours[i].GapM;
                if (g > 0.0 && g < gap)
                {
                    gap = g;
                }
            }

            return gap;
        }

        private int FindWheel(IReadOnlyList<NpcNeighbour> neighbours)
        {
            return FindWheel(neighbours, _tuning.DraftRangeM);
        }

        private bool DrawDraftWish()
        {
            return _random.NextDouble() < _personality.Traits.DraftSeeking;
        }

        private void UpdateDraftWish(double dt)
        {
            _draftDecisionTimerS -= dt;
            if (_draftDecisionTimerS <= 0.0)
            {
                _wantsDraft = DrawDraftWish();
                _draftDecisionTimerS += _tuning.DraftDecisionPeriodS;
            }
        }

        private bool SeeksDraft(bool effort)
        {
            return _wantsDraft
                && !effort
                && _personality.Role != NpcRole.Pacer
                && _personality.BikeType != NpcBikeType.TimeTrial;
        }

        private void UpdateSegmentDecisions(in NpcContext context, double fraction)
        {
            bool inSprint = (context.Segment & SprintSegments) != 0;
            bool wasInSprint = (_previousSegment & SprintSegments) != 0;
            if (inSprint && !wasInSprint)
            {
                _contestSprint = DrawSprintContest((context.Segment & NpcSegmentFlags.Finish) != 0);
                _leadOutPlanned = false;
            }

            if (!inSprint)
            {
                _contestSprint = false;
                _sprintSurge = false;
            }

            NpcRole role = _personality.Role;
            if ((role == NpcRole.Companion || role == NpcRole.Traffic) && inSprint && _contestSprint)
            {
                if (context.SegmentRemainingM <= _launchDistanceM && fraction > 0.05)
                {
                    _sprintSurge = true;
                }
                else if (fraction <= 0.05)
                {
                    _sprintSurge = false;
                }
            }

            bool approaching = !inSprint && context.NextSprintDistanceM > 0.0 && context.NextSprintDistanceM <= _tuning.LeadOutStartM;
            if (approaching && _approachArmed)
            {
                _approachArmed = false;
                NpcTraits t = _personality.Traits;
                double chance = role == NpcRole.Racer && t.Sprinter < 0.5 ? t.Aggression * (1.0 - t.Sprinter) * 0.5 : 0.0;
                _leadOutPlanned = _random.NextDouble() < chance;
            }
            else if (!approaching && !inSprint)
            {
                _approachArmed = true;
                _leadOutPlanned = false;
            }
        }

        private bool DrawSprintContest(bool finish)
        {
            NpcTraits t = _personality.Traits;
            switch (_personality.Role)
            {
                case NpcRole.Pacer:
                    return false;
                case NpcRole.Racer:
                    double racerChance = finish ? 1.0 : 0.25 + (0.75 * Math.Max(t.Sprinter, 0.5 * t.Aggression));
                    return _random.NextDouble() < racerChance;
                default:
                    double chance = 0.6 * t.Sprinter * (0.5 + (0.5 * t.Aggression));
                    return _random.NextDouble() < chance;
            }
        }

        private void UpdateTactic(in NpcContext context, double dt, double fraction, double gapAhead)
        {
            _tacticTimeS += dt;
            if (_attackCooldownS > 0.0)
            {
                _attackCooldownS -= dt;
            }

            NpcTraits t = _personality.Traits;
            bool inSprint = (context.Segment & SprintSegments) != 0;
            bool launch = inSprint && _contestSprint && context.SegmentRemainingM <= _launchDistanceM;
            switch (_tactic)
            {
                case RacerTactic.Sprint:
                    if (!inSprint || fraction < 0.03)
                    {
                        Enter(RacerTactic.SitIn);
                    }

                    return;

                case RacerTactic.Attack:
                    if (launch)
                    {
                        Enter(RacerTactic.Sprint);
                    }
                    else if (_tacticTimeS >= _attackDurationS || fraction < 0.35 - (0.15 * t.FatigueResistance))
                    {
                        Enter(RacerTactic.SitIn);
                        _attackCooldownS = _tuning.AttackCooldownS;
                    }

                    return;

                case RacerTactic.Chase:
                    if (launch)
                    {
                        Enter(RacerTactic.Sprint);
                    }
                    else if (gapAhead <= 3.0 || gapAhead > 250.0 || fraction < 0.3 || _tacticTimeS > 90.0)
                    {
                        Enter(RacerTactic.SitIn);
                    }

                    return;

                case RacerTactic.LeadOut:
                    if (launch)
                    {
                        Enter(RacerTactic.Sprint);
                    }
                    else if (inSprint || !(context.NextSprintDistanceM > 0.0) || fraction < 0.3 || _tacticTimeS > 90.0)
                    {
                        Enter(RacerTactic.SitIn);
                    }

                    return;

                default:
                    if (launch)
                    {
                        Enter(RacerTactic.Sprint);
                        return;
                    }

                    if (_leadOutPlanned && !inSprint && context.NextSprintDistanceM > 0.0 && context.NextSprintDistanceM <= _tuning.LeadOutStartM && fraction > 0.6)
                    {
                        _leadOutPlanned = false;
                        Enter(RacerTactic.LeadOut);
                        return;
                    }

                    if (gapAhead > _tuning.ChaseTriggerGapM && gapAhead < 200.0 && fraction > 0.5
                        && Hazard(_tuning.ChaseHazardPerS * (0.3 + t.Aggression), dt))
                    {
                        Enter(RacerTactic.Chase);
                        return;
                    }

                    if (_attackCooldownS <= 0.0 && fraction > 0.7)
                    {
                        double grade = context.GradePercent;
                        double rate = grade >= 3.0
                            ? _tuning.AttackHazardClimbPerS * t.Aggression * (0.5 + t.Climber) * Math.Min(grade / 6.0, 1.5)
                                * ((context.Segment & NpcSegmentFlags.Kom) != 0 ? 1.5 : 1.0)
                            : _tuning.AttackHazardFlatPerS * t.Aggression;
                        if (Hazard(rate, dt))
                        {
                            Enter(RacerTactic.Attack);
                            _attackDurationS = _random.NextRange(15.0, 45.0) * (0.7 + (0.6 * t.FatigueResistance));
                        }
                    }

                    return;
            }
        }

        private bool Hazard(double ratePerS, double dt)
        {
            return ratePerS > 0.0 && _random.NextDouble() < 1.0 - Math.Exp(-ratePerS * dt);
        }

        private void Enter(RacerTactic tactic)
        {
            _tactic = tactic;
            _tacticTimeS = 0.0;
        }

        private double Baseline(in NpcContext context, IReadOnlyList<NpcNeighbour> neighbours)
        {
            double ftp = _personality.FtpW;
            NpcTraits t = _personality.Traits;
            double noise = NoiseFactor();
            switch (_personality.Role)
            {
                case NpcRole.Pacer:
                    return _personality.TargetPowerW * DescentFactor(context.GradePercent) * noise * RubberBandFactor(context);

                case NpcRole.Racer:
                    switch (_tactic)
                    {
                        case RacerTactic.Attack:
                            return ftp * (1.25 + (0.35 * t.Aggression)) * noise;
                        case RacerTactic.Chase:
                            return ftp * (1.05 + (0.15 * t.Aggression)) * noise;
                        case RacerTactic.LeadOut:
                            return ftp * (1.15 + (0.15 * t.Aggression)) * noise;
                        case RacerTactic.Sprint:
                            return _personality.PeakPowerW * (0.85 + (0.15 * t.Sprinter));
                        default:
                            return ftp * (_tuning.RacerSitInFraction + (0.12 * t.Aggression)) * TerrainFactor(context) * noise;
                    }

                case NpcRole.Companion:
                    if (_sprintSurge)
                    {
                        return ftp * (1.5 + t.Sprinter);
                    }

                    return ftp * _tuning.CompanionPaceFraction * TerrainFactor(context) * noise * CohesionFactor(context, neighbours);

                default:
                    if (_sprintSurge)
                    {
                        return ftp * (1.5 + t.Sprinter);
                    }

                    return ftp * _cruiseFraction * TerrainFactor(context) * noise;
            }
        }

        /// <summary>
        /// Holds a wheel: a speed controller (integral and proportional, in watts) chasing a target speed that closes
        /// the gap error x at min(k |x|, sqrt(2 a |x|)): far away, the closing speed the rider can still shed in the
        /// draft without brakes; near the set gap, a linear approach that does not hunt. It starts from the power being
        /// ridden when the wheel is acquired, so there is no step.
        /// </summary>
        private double FollowWheel(in NpcContext context, in NpcNeighbour wheel, double baseline, double dt)
        {
            if (!_following)
            {
                _following = true;
                _followPowerW = _powerW;
            }

            double error = wheel.GapM - _tuning.DraftGapM;
            double magnitude = Math.Abs(error);
            double allowed = Math.Min(2.0, Math.Min(_tuning.FollowGapGainPerS * magnitude, Math.Sqrt(2.0 * _tuning.FollowApproachDecelerationMps2 * magnitude)));
            double targetSpeed = wheel.SpeedMps + (error > 0.0 ? allowed : -allowed);
            double speedError = targetSpeed - context.SpeedMps;
            double ftp = _personality.FtpW;
            double ceiling = Math.Max(0.0, baseline * _tuning.FollowCeilingFactor);
            _followPowerW = Clamp(_followPowerW + (dt * _tuning.FollowIntegralGain * ftp * speedError), 0.0, ceiling);
            return Clamp(_followPowerW + (_tuning.FollowProportionalGain * ftp * speedError), 0.0, ceiling);
        }

        private double NoiseFactor()
        {
            double amplitude = _tuning.NoiseAmplitude * (1.0 - _personality.Traits.Steadiness);
            if (amplitude <= 0.0)
            {
                return 1.0;
            }

            double slow = _noise.Sample(_timeS / _tuning.NoiseSlowPeriodS);
            double fast = _noise.Sample((_timeS / _tuning.NoiseFastPeriodS) + FastOctaveOffset);
            return 1.0 + (amplitude * ((0.7 * slow) + (0.3 * fast)));
        }

        private double TerrainFactor(in NpcContext context)
        {
            double grade = context.GradePercent;
            double factor = 1.0;
            if (grade > 1.0)
            {
                double steepness = Math.Min(grade, 10.0) / 10.0;
                double kom = (context.Segment & NpcSegmentFlags.Kom) != 0 ? 1.3 : 1.0;
                factor *= 1.0 + (steepness * (_tuning.ClimbBoostBase + (_tuning.ClimbBoostClimber * _personality.Traits.Climber)) * kom);
            }

            return factor * DescentFactor(grade);
        }

        private double DescentFactor(double grade)
        {
            if (grade >= -1.0)
            {
                return 1.0;
            }

            double depth = Math.Min(-grade - 1.0, 7.0) / 7.0;
            return Math.Max(_tuning.DescentMinFactor, 1.0 - (depth * (1.0 - _tuning.DescentMinFactor)));
        }

        /// <summary>
        /// A rider without a wheel to hold eases when it is about to run into the rider in front of it. A pacer does not: it
        /// keeps its steady power and goes round (with every rider keeping right, companions often ride on its line).
        /// </summary>
        private double BlockerFactor(in NpcContext context, IReadOnlyList<NpcNeighbour> neighbours, int blocker, bool effort)
        {
            if (blocker < 0 || effort || _personality.Role == NpcRole.Pacer)
            {
                return 1.0;
            }

            NpcNeighbour b = neighbours[blocker];
            double closing = b.SpeedMps - context.SpeedMps;
            if (b.GapM < _tuning.FollowGapM && closing < 0.0)
            {
                return Clamp(1.0 + (0.15 * (b.GapM - _tuning.FollowGapM)) + (0.25 * closing), 0.35, 1.0);
            }

            return 1.0;
        }

        private double CohesionFactor(in NpcContext context, IReadOnlyList<NpcNeighbour> neighbours)
        {
            double gapSum = 0.0;
            double speedSum = 0.0;
            int count = 0;
            for (int i = 0; i < neighbours.Count; i++)
            {
                NpcNeighbour n = neighbours[i];
                if (Math.Abs(n.GapM) <= CohesionRangeM)
                {
                    gapSum += n.GapM;
                    speedSum += n.SpeedMps;
                    count++;
                }
            }

            if (count == 0)
            {
                return 1.0;
            }

            double centre = gapSum / count;
            double band = _tuning.CohesionBandM * (1.5 - _personality.Traits.Sociability);
            double factor = 1.0;
            if (centre > band)
            {
                factor += 0.25 * Clamp((centre - band) / band, 0.0, 1.0);
            }
            else if (centre < -band)
            {
                factor -= 0.4 * Clamp((-centre - band) / band, 0.0, 1.0);
            }

            factor += 0.1 * Clamp((speedSum / count) - context.SpeedMps, -2.0, 2.0);
            return Clamp(factor, 0.3, 1.4);
        }

        private double RubberBandFactor(in NpcContext context)
        {
            NpcRubberBand band = _personality.RubberBand;
            if (!band.Enabled || !context.HasPlayer)
            {
                return 1.0;
            }

            double max = band.MaxGapM;
            double comfort = max * _tuning.RubberBandComfortFraction;
            double gap = context.PlayerGapM;
            if (gap < -comfort)
            {
                double x = Clamp((-gap - comfort) / (max - comfort), 0.0, 1.0);
                return 1.0 - ((1.0 - _tuning.RubberBandMinFactor) * x);
            }

            if (gap > comfort)
            {
                double x = Clamp((gap - comfort) / (max - comfort), 0.0, 1.0);
                return 1.0 + ((_tuning.RubberBandMaxFactor - 1.0) * x);
            }

            return 1.0;
        }

        private NpcLaneIntent ChooseLane(in NpcContext context, IReadOnlyList<NpcNeighbour> neighbours, int wheel, int blocker, bool seeking, bool effort)
        {
            double half = context.LaneHalfWidthM > 0.0 ? context.LaneHalfWidthM : 2.5;
            if (blocker >= 0 && (!seeking || effort))
            {
                NpcNeighbour b = neighbours[blocker];
                if (b.SpeedMps <= context.SpeedMps + 0.3)
                {
                    double blockerLane = context.LaneM + b.LateralM;
                    return new NpcLaneIntent(LeftOf(blockerLane, _tuning.OvertakeOffsetM, half), NpcLaneIntentKind.Overtake);
                }
            }

            if (seeking && wheel >= 0)
            {
                NpcNeighbour w = neighbours[wheel];
                double wheelLane = context.LaneM + w.LateralM;
                if (w.GapM > OverlapM)
                {
                    return new NpcLaneIntent(Clamp(wheelLane, -half, half), NpcLaneIntentKind.Draft);
                }

                // Wheels overlapping: stay beside it, never into it, while dropping back behind it.
                double beside = Math.Abs(w.LateralM) < InLineLateralM ? SideOf(wheelLane, context.LaneM, AlongsideOffsetM, half) : context.LaneM;
                return new NpcLaneIntent(Clamp(beside, -half, half), NpcLaneIntentKind.Draft);
            }

            NpcRole role = _personality.Role;
            if ((role == NpcRole.Companion || role == NpcRole.Traffic) && _personality.Traits.Sociability > 0.6 && !effort)
            {
                int mate = -1;
                double mateGap = double.MaxValue;
                for (int i = 0; i < neighbours.Count; i++)
                {
                    double gap = Math.Abs(neighbours[i].GapM);
                    if (gap <= AlongsideRangeM && gap < mateGap)
                    {
                        mateGap = gap;
                        mate = i;
                    }
                }

                if (mate >= 0)
                {
                    double mateLane = context.LaneM + neighbours[mate].LateralM;
                    return new NpcLaneIntent(SideOf(mateLane, context.LaneM, AlongsideOffsetM, half), NpcLaneIntentKind.Alongside);
                }
            }

            return new NpcLaneIntent(Clamp(_homeLaneM, -half, half), NpcLaneIntentKind.Hold);
        }

        /// <summary>The lane to pass a rider on its left, or on its right where the road has no room on the left.</summary>
        private static double LeftOf(double otherLane, double offset, double half)
        {
            double target = otherLane - offset;
            if (target < -half)
            {
                target = otherLane + offset;
            }

            return Clamp(target, -half, half);
        }

        private static double SideOf(double otherLane, double ownLane, double offset, double half)
        {
            double side = ownLane >= otherLane ? 1.0 : -1.0;
            double target = otherLane + (side * offset);
            if (target > half || target < -half)
            {
                target = otherLane - (side * offset);
            }

            return Clamp(target, -half, half);
        }
    }
}

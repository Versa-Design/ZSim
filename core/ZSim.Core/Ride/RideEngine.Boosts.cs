#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ZSim.Core.Physics;
using ZSim.Core.Routes;
using ZSim.Core.Session;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The race goal (a finish line by distance or time, the cut-off after the first finisher) and the boosts of the
    /// local split screen (gates, pickups, the effects on each rider's physics).
    /// </summary>
    public sealed partial class RideEngine
    {
        private const double BallastScanStepM = 25.0;

        private static readonly ReadOnlyCollection<double> NoGates = Array.AsReadOnly(Array.Empty<double>());

        private RaceGoal raceGoal;
        private double raceRunInM;
        private double raceCutOffS;
        private double raceLineProgressM = double.NaN;
        private bool raceTimeUp;
        private double firstFinishTimeS = double.NaN;

        private BoostConfig? boosts;

        private RideBody[] boostRiders = Array.Empty<RideBody>();
        private IRandomSource? boostRandom;
        private RouteContext? gateRoute;
        private double[] gatePositions = Array.Empty<double>();
        private ReadOnlyCollection<double> gateView = NoGates;
        private BoostKind[] heldBoost = Array.Empty<BoostKind>();
        private double[] boostLeftS = Array.Empty<double>();
        private int[] gatesPassed = Array.Empty<int>();
        private int[] boostPickups = Array.Empty<int>();
        private bool[] boostModified = Array.Empty<bool>();
        private bool[] autoBoost = Array.Empty<bool>();
        private readonly double[] drawWeights = new double[BoostConfig.KindCount];

        /// <summary>The race goal of the ride (<see cref="RaceGoal.None"/> without one).</summary>
        public RaceGoal RaceGoal
        {
            get { return raceGoal; }
        }

        /// <summary>The time of a time race is up: the finish line is set.</summary>
        public bool RaceTimeUp
        {
            get { return raceTimeUp; }
        }

        /// <summary>Seconds left of a time race (0 once it is up); NaN without a time goal.</summary>
        public double RaceTimeLeftS
        {
            get
            {
                if (raceGoal.Kind != RaceGoalKind.Time)
                {
                    return double.NaN;
                }

                return raceTimeUp ? 0.0 : Math.Max(0.0, raceGoal.DurationS - ElapsedS);
            }
        }

        /// <summary>
        /// The race distance from the start line to the finish line, m: the goal's distance, or in a time race the line
        /// set when the time was up; NaN while it is not known. A point-to-point road may end before it.
        /// </summary>
        public double RaceLineDistanceM
        {
            get { return raceLineProgressM; }
        }

        /// <summary>
        /// Seconds until the ride is cut off after the first human finished a race with a goal; NaN while nobody has
        /// finished, without a goal or in a single-rider ride.
        /// </summary>
        public double RaceCutOffLeftS
        {
            get
            {
                if (double.IsNaN(firstFinishTimeS) || state == RideState.Finished)
                {
                    return double.NaN;
                }

                return Math.Max(0.0, firstFinishTimeS + raceCutOffS - ElapsedS);
            }
        }

        /// <summary>Distance ridden from the start line by human rider <paramref name="index"/>, m.</summary>
        public double HumanRaceDistanceM(int index)
        {
            return humans[index].RouteDistanceM - humans[index].StartLineRouteDistanceM;
        }

        /// <summary>Distance from human rider <paramref name="index"/> to its finish line, m (0 once finished); NaN while there is no line.</summary>
        public double HumanDistanceToFinishM(int index)
        {
            RideBody body = humans[index];
            if (double.IsPositiveInfinity(body.FinishRouteDistanceM))
            {
                return double.NaN;
            }

            return body.Finished ? 0.0 : Math.Max(0.0, body.FinishRouteDistanceM - body.RouteDistanceM);
        }

        /// <summary>
        /// Where the finish line of human rider <paramref name="index"/> stands: its route and the position on it. False
        /// while there is no line (a loop without a goal, a time race before the time is up).
        /// </summary>
        public bool TryGetFinishLine(int index, out RouteTrack route, out double positionS)
        {
            RideBody body = humans[index];
            route = body.Route.Track;
            if (double.IsPositiveInfinity(body.FinishRouteDistanceM))
            {
                positionS = 0.0;
                return false;
            }

            positionS = body.Route.Locate(body.FinishRouteDistanceM, wrapRoad, out _);
            return true;
        }

        /// <summary>True when the ride has boosts (<see cref="RideSetup.Boosts"/>).</summary>
        public bool BoostsEnabled
        {
            get { return boosts != null; }
        }

        /// <summary>The boost numbers of the ride; null without boosts.</summary>
        public BoostConfig? BoostConfig
        {
            get { return boosts; }
        }

        /// <summary>Route positions of the boost gates on <see cref="BoostGateRoute"/>, ascending (on a loop they count every lap).</summary>
        public IReadOnlyList<double> BoostGates
        {
            get { return gateView; }
        }

        /// <summary>The route the gates stand on (the start route); null without boosts.</summary>
        public RouteTrack? BoostGateRoute
        {
            get { return gateRoute?.Track; }
        }

        /// <summary>The boosts of human rider <paramref name="index"/> (0: the player) after the last tick.</summary>
        public RideBoostState HumanBoost(int index)
        {
            if (boosts == null)
            {
                return default;
            }

            int at = index * BoostConfig.KindCount;
            return new RideBoostState(
                heldBoost[index],
                boostLeftS[at],
                boostLeftS[at + 1],
                boostLeftS[at + 2],
                boostLeftS[at + 3],
                boostLeftS[at + 4],
                boostPickups[index]);
        }

        /// <summary>
        /// Human rider <paramref name="index"/> pressed the boost button: the held boost starts (the same kind running
        /// already starts over). The Ballast is refused, and kept, off a descent.
        /// </summary>
        public BoostUse ActivateBoost(int index)
        {
            if (boosts == null || index < 0 || index >= humans.Length || heldBoost[index] == BoostKind.None)
            {
                return BoostUse.NothingHeld;
            }

            return StartHeldBoost(index, false);
        }

        /// <summary>
        /// Starts the boost a human holds. <paramref name="whereverItIs"/>: the automatic start of a bike without a
        /// boost button, which does not wait for the Ballast's descent (its time then runs out without effect).
        /// </summary>
        private BoostUse StartHeldBoost(int index, bool whereverItIs)
        {
            BoostConfig config = boosts!;
            RideBody body = boostRiders[index];
            if ((state != RideState.Riding && state != RideState.AutoPaused) || body.Finished || body.AtRouteEnd)
            {
                return BoostUse.Refused;
            }

            BoostKind kind = heldBoost[index];
            if (!whereverItIs && kind == BoostKind.Ballast && !(PhysicsGrade(body) <= config.BallastGradePercent))
            {
                return BoostUse.Refused;
            }

            boostLeftS[(index * BoostConfig.KindCount) + ((int)kind - 1)] = config.DurationS(kind);
            heldBoost[index] = BoostKind.None;
            events |= RideEvents.BoostStarted;
            return BoostUse.Used;
        }

        /// <summary>
        /// After the pickups of a step: a human whose bike has no boost button (<see cref="RideSetup.AutoBoost"/>)
        /// starts what it holds at once, so that it never has anything to press for.
        /// </summary>
        private void StartAutomaticBoosts()
        {
            if (boosts == null)
            {
                return;
            }

            for (int h = 0; h < boostRiders.Length; h++)
            {
                if (autoBoost[h] && heldBoost[h] != BoostKind.None)
                {
                    StartHeldBoost(h, true);
                }
            }
        }

        /// <summary>
        /// Puts <paramref name="kind"/> in the slot of human rider <paramref name="index"/> (scripted rides, tests);
        /// <see cref="BoostKind.None"/> empties it. False without boosts.
        /// </summary>
        public bool GrantBoost(int index, BoostKind kind)
        {
            if (boosts == null || index < 0 || index >= humans.Length || !Enum.IsDefined(typeof(BoostKind), kind))
            {
                return false;
            }

            heldBoost[index] = kind;
            if (kind != BoostKind.None)
            {
                boostPickups[index]++;
                events |= RideEvents.BoostPickedUp;
            }

            return true;
        }

        private void SetUpRaceAndBoosts(RideSetup setup, RouteContext startRoute, double playerStart)
        {
            raceGoal = setup.RaceGoal;
            raceRunInM = setup.RaceRunInM;
            raceCutOffS = setup.RaceCutOffS;
            if (raceGoal.Kind == RaceGoalKind.Distance)
            {
                raceLineProgressM = raceGoal.DistanceM;
                for (int i = 0; i < humans.Length; i++)
                {
                    ApplyRaceLine(humans[i]);
                }
            }
            else if (raceGoal.Kind == RaceGoalKind.Time)
            {
                for (int i = 0; i < humans.Length; i++)
                {
                    humans[i].FinishRouteDistanceM = TimeRaceOpenFinish(humans[i].Route);
                }
            }

            if (setup.Boosts == null)
            {
                return;
            }

            boosts = setup.Boosts.Clone();
            boostRandom = XorShiftRandom.ForStream(setup.Seed, "ride-boosts");
            gateRoute = startRoute;
            gatePositions = BuildGates(startRoute, startRoute.Locate(playerStart, wrapRoad, out _), boosts, boostRandom);
            gateView = Array.AsReadOnly(gatePositions);
            // The boost riders: the humans (indices as in HumanBoost), then in a race every NPC of the field, which uses its boost
            // at once like a bike without a button.
            boostRiders = mode == RideMode.Race ? RaceBoostRiders() : humans;
            heldBoost = new BoostKind[boostRiders.Length];
            boostLeftS = new double[boostRiders.Length * BoostConfig.KindCount];
            gatesPassed = new int[boostRiders.Length];
            boostPickups = new int[boostRiders.Length];
            boostModified = new bool[boostRiders.Length];
            autoBoost = new bool[boostRiders.Length];
            autoBoost[0] = setup.AutoBoost;
            for (int i = 1; i < humans.Length; i++)
            {
                autoBoost[i] = setup.Guests[i - 1].AutoBoost;
            }

            for (int i = humans.Length; i < boostRiders.Length; i++)
            {
                autoBoost[i] = true;
            }
        }

        /// <summary>The humans followed by the race field's NPCs (bodies 1 to npcEnd - 1).</summary>
        private RideBody[] RaceBoostRiders()
        {
            var riders = new RideBody[humans.Length + (npcEnd - 1)];
            Array.Copy(humans, riders, humans.Length);
            for (int i = 1; i < npcEnd; i++)
            {
                riders[humans.Length + i - 1] = bodies[i];
            }

            return riders;
        }

        /// <summary>A boost rider's gap to the leading boost rider, m (the draw's catch-up weighting).</summary>
        private double BoostGapToLeaderM(int index)
        {
            double mine = boostRiders[index].RouteDistanceM - boostRiders[index].StartLineRouteDistanceM;
            double best = mine;
            for (int i = 0; i < boostRiders.Length; i++)
            {
                best = Math.Max(best, boostRiders[i].RouteDistanceM - boostRiders[i].StartLineRouteDistanceM);
            }

            return best - mine;
        }

        /// <summary>Before the time of a time race is up there is no line on a loop; a point-to-point road still ends.</summary>
        private double TimeRaceOpenFinish(RouteContext route)
        {
            return route.HasLaps || wrapRoad ? double.PositiveInfinity : route.EndS;
        }

        /// <summary>Puts a human's finish line at the race distance from its start line, or at the end of a shorter point-to-point road.</summary>
        private void ApplyRaceLine(RideBody body)
        {
            double finish = body.StartLineRouteDistanceM + raceLineProgressM;
            if (!body.Route.HasLaps && !wrapRoad)
            {
                finish = Math.Min(finish, body.Route.EndS);
            }

            body.FinishRouteDistanceM = finish;
        }

        /// <summary>
        /// A human joining another route keeps its race: the start line moves so that the distance ridden is unchanged,
        /// and the finish line follows it.
        /// </summary>
        private void KeepRaceAcrossRoutes(RideBody body, double riddenM, double newDistanceM)
        {
            body.StartLineRouteDistanceM = newDistanceM - riddenM;
            if (!double.IsNaN(raceLineProgressM))
            {
                ApplyRaceLine(body);
            }
            else
            {
                body.FinishRouteDistanceM = TimeRaceOpenFinish(body.Route);
            }
        }

        /// <summary>The time-up of a time race, and the cut-off after the first finisher of any race with a goal.</summary>
        private void UpdateRace(long tickMs)
        {
            if (raceGoal.Kind == RaceGoalKind.None || state == RideState.Finished)
            {
                return;
            }

            double nowS = RideTimeS(tickMs);
            if (raceGoal.Kind == RaceGoalKind.Time && !raceTimeUp && nowS >= raceGoal.DurationS - TimeEpsilonS)
            {
                raceTimeUp = true;
                double lead = 0.0;
                for (int i = 0; i < humans.Length; i++)
                {
                    lead = Math.Max(lead, humans[i].RouteDistanceM - humans[i].StartLineRouteDistanceM);
                }

                raceLineProgressM = lead + raceRunInM;
                for (int i = 0; i < humans.Length; i++)
                {
                    if (!humans[i].Finished)
                    {
                        ApplyRaceLine(humans[i]);
                    }
                }

                events |= RideEvents.RaceTimeUp;
            }

            if (humans.Length < 2)
            {
                return;
            }

            if (double.IsNaN(firstFinishTimeS))
            {
                for (int i = 0; i < humans.Length; i++)
                {
                    if (humans[i].Finished && (double.IsNaN(firstFinishTimeS) || humans[i].FinishTimeS < firstFinishTimeS))
                    {
                        firstFinishTimeS = humans[i].FinishTimeS;
                    }
                }
            }

            if (!double.IsNaN(firstFinishTimeS) && nowS >= firstFinishTimeS + raceCutOffS - TimeEpsilonS)
            {
                FinishRide(RideFinishReason.CutOff, nowS);
            }
        }

        /// <summary>
        /// The gates of the ride, as route positions in ascending order: from the start, one after a seeded first
        /// distance and then one every seeded spacing, to the end of a point-to-point road or once round a loop.
        /// </summary>
        private static double[] BuildGates(RouteContext route, double startS, BoostConfig config, IRandomSource random)
        {
            var gates = new List<double>();
            double d = random.NextRange(config.FirstGateMinM, config.FirstGateMaxM);
            if (route.HasLaps && route.LapLengthM > 0.0)
            {
                double lap = route.LapLengthM;
                double from = Math.Max(startS, route.LapStartS) - route.LapStartS;
                double last = lap - (0.5 * config.GateSpacingMinM);
                if (d >= last)
                {
                    gates.Add(route.LapStartS + ((from + (d % lap)) % lap));
                }

                while (d < last)
                {
                    gates.Add(route.LapStartS + ((from + d) % lap));
                    d += random.NextRange(config.GateSpacingMinM, config.GateSpacingMaxM);
                }
            }
            else
            {
                double last = route.EndS - config.NoPickupBeforeFinishM;
                while (startS + d < last)
                {
                    gates.Add(startS + d);
                    d += random.NextRange(config.GateSpacingMinM, config.GateSpacingMaxM);
                }
            }

            gates.Sort();
            return gates.ToArray();
        }

        /// <summary>
        /// Before the physics of a tick: every running boost shapes its rider's modifiers for this tick, then its
        /// clock runs down. The tick after the last one ends, the rider is back on the plain model.
        /// </summary>
        private void ApplyBoosts()
        {
            BoostConfig? config = boosts;
            if (config == null)
            {
                return;
            }

            for (int h = 0; h < boostRiders.Length; h++)
            {
                int at = h * BoostConfig.KindCount;
                bool lightweight = boostLeftS[at] > 0.0;
                bool slipstream = boostLeftS[at + 1] > 0.0;
                bool drs = boostLeftS[at + 2] > 0.0;
                bool ballast = boostLeftS[at + 3] > 0.0;
                bool turbo = boostLeftS[at + 4] > 0.0;
                RideBody body = boostRiders[h];
                if (lightweight || slipstream || drs || ballast || turbo)
                {
                    bool descending = ballast && PhysicsGrade(body) <= config.BallastGradePercent;
                    body.Dynamics.SetModifiers(new RiderModifiers(
                        lightweight ? config.LightweightRiderMassFactor : 1.0,
                        descending ? (config.BallastMassFactor - 1.0) * body.Dynamics.TotalMassKg : 0.0,
                        drs ? config.DrsCdaFactor : 1.0,
                        slipstream ? config.SlipstreamDraftFactor : 1.0,
                        slipstream ? config.SlipstreamDraftCapBonus : 0.0,
                        // The Turbo' speed at the middle of this tick: ramps in, holds, ramps out to nothing.
                        turbo ? config.TurboBonusMps(boostLeftS[at + 4] - (0.5 * StepS)) : 0.0));
                    boostModified[h] = true;
                    for (int k = 0; k < BoostConfig.KindCount; k++)
                    {
                        if (boostLeftS[at + k] > 0.0)
                        {
                            boostLeftS[at + k] -= StepS;
                            if (boostLeftS[at + k] <= TimeEpsilonS)
                            {
                                boostLeftS[at + k] = 0.0;
                                events |= RideEvents.BoostEnded;
                            }
                        }
                    }
                }
                else if (boostModified[h])
                {
                    body.Dynamics.SetModifiers(RiderModifiers.None);
                    boostModified[h] = false;
                }
            }
        }

        /// <summary>After the riders moved: who passed a gate in this tick, in which order, and what it got.</summary>
        private void UpdateBoostPickups()
        {
            if (boosts == null || gatePositions.Length == 0)
            {
                return;
            }

            for (int h = 0; h < boostRiders.Length; h++)
            {
                RideBody body = boostRiders[h];
                if (body.Finished || body.AtRouteEnd || body.Route != gateRoute)
                {
                    continue;
                }

                for (int g = 0; g < gatePositions.Length; g++)
                {
                    if (Crossed(body, gatePositions[g], out double crossing))
                    {
                        PassGate(h, body, crossing);
                        break;
                    }
                }
            }
        }

        private void PassGate(int h, RideBody body, double crossingDistanceM)
        {
            BoostConfig config = boosts!;
            int mine = ++gatesPassed[h];
            int ahead = 0;
            for (int j = 0; j < boostRiders.Length; j++)
            {
                if (j != h && gatesPassed[j] >= mine)
                {
                    ahead++;
                }
            }

            if (heldBoost[h] != BoostKind.None)
            {
                return;
            }

            if (body.FinishRouteDistanceM - crossingDistanceM < config.NoPickupBeforeFinishM)
            {
                return;
            }

            double chance = config.PickupChance[Math.Min(ahead, config.PickupChance.Length - 1)];
            if (boostRandom!.NextDouble() >= chance)
            {
                return;
            }

            heldBoost[h] = DrawBoost(h, body, config);
            boostPickups[h]++;
            events |= RideEvents.BoostPickedUp;
        }

        /// <summary>
        /// The draw: the weights slide from "at the front" to "behind" with the gap to the leading human. A kind that
        /// cannot work where the rider is gives its weight to the others: the Ballast needs a descent ahead,
        /// Lightweight a climb under way or close ahead, DRS a road that does not climb over the next kilometre.
        /// </summary>
        private BoostKind DrawBoost(int h, RideBody body, BoostConfig config)
        {
            double t = BoostGapToLeaderM(h) / config.CatchUpGapM;
            t = t < 0.0 ? 0.0 : (t > 1.0 ? 1.0 : t);
            double total = 0.0;
            for (int k = 0; k < BoostConfig.KindCount; k++)
            {
                double weight = config.WeightsAtFront[k] + (t * (config.WeightsBehind[k] - config.WeightsAtFront[k]));
                if (k == (int)BoostKind.Ballast - 1 && weight > 0.0 && !DescentAhead(body, config))
                {
                    weight = 0.0;
                }

                if (k == (int)BoostKind.Lightweight - 1 && weight > 0.0 && !ClimbAhead(body, config))
                {
                    weight = 0.0;
                }

                if (k == (int)BoostKind.Drs - 1 && weight > 0.0 && !NoClimbAhead(body, config))
                {
                    weight = 0.0;
                }

                drawWeights[k] = weight;
                total += weight;
            }

            double roll = boostRandom!.NextDouble() * total;
            for (int k = 0; k < BoostConfig.KindCount; k++)
            {
                if (drawWeights[k] <= 0.0)
                {
                    continue;
                }

                if (roll < drawWeights[k])
                {
                    return (BoostKind)(k + 1);
                }

                roll -= drawWeights[k];
            }

            // Rounding at the top of the range, or no weight left: the last kind with a weight, else the Turbo.
            for (int k = BoostConfig.KindCount - 1; k >= 0; k--)
            {
                if (drawWeights[k] > 0.0)
                {
                    return (BoostKind)(k + 1);
                }
            }

            return BoostKind.Turbo;
        }

        /// <summary>
        /// True when the road climbs <see cref="BoostConfig.LightweightClimbGradePercent"/> or more on average over
        /// <see cref="BoostConfig.ClimbWindowM"/> from some point within <see cref="BoostConfig.LightweightLookaheadM"/> ahead.
        /// </summary>
        private bool ClimbAhead(RideBody body, BoostConfig config)
        {
            if (flatRoad)
            {
                return false;
            }

            double window = config.ClimbWindowM;
            for (double d = 0.0; d <= config.LightweightLookaheadM; d += BallastScanStepM)
            {
                if (!TryElevationAhead(body, d + window, out double top) || !TryElevationAhead(body, d, out double foot))
                {
                    break;
                }

                if ((top - foot) / window * 100.0 >= config.LightweightClimbGradePercent)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when the next <see cref="BoostConfig.DrsLookaheadM"/> (or what is left of the road) average less than <see cref="BoostConfig.DrsMaxGradePercent"/>.</summary>
        private bool NoClimbAhead(RideBody body, BoostConfig config)
        {
            if (flatRoad)
            {
                return true;
            }

            RouteContext route = body.Route;
            double length = config.DrsLookaheadM;
            if (!route.HasLaps && !wrapRoad)
            {
                length = Math.Min(length, route.EndS - body.RouteDistanceM);
            }

            if (length < BallastScanStepM || !TryElevationAhead(body, 0.0, out double here) || !TryElevationAhead(body, length, out double there))
            {
                return true;
            }

            return (there - here) / length * 100.0 < config.DrsMaxGradePercent;
        }

        /// <summary>The road's elevation <paramref name="aheadM"/> in front of a rider, m; false past the end of a point-to-point road.</summary>
        private bool TryElevationAhead(RideBody body, double aheadM, out double elevationM)
        {
            RouteContext route = body.Route;
            double distance = body.RouteDistanceM + aheadM;
            if (!route.HasLaps && !wrapRoad && distance > route.EndS)
            {
                elevationM = 0.0;
                return false;
            }

            elevationM = route.Track.ElevationAt(route.Locate(distance, wrapRoad, out _));
            return true;
        }

        private bool DescentAhead(RideBody body, BoostConfig config)
        {
            if (flatRoad)
            {
                return false;
            }

            RouteContext route = body.Route;
            for (double d = 0.0; d <= config.BallastLookaheadM; d += BallastScanStepM)
            {
                double distance = body.RouteDistanceM + d;
                if (!route.HasLaps && !wrapRoad && distance > route.EndS)
                {
                    break;
                }

                if (route.Track.GradeAt(route.Locate(distance, wrapRoad, out _)) <= config.BallastGradePercent)
                {
                    return true;
                }
            }

            return false;
        }
    }
}

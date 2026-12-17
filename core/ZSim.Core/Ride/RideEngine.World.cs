#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Npc;
using ZSim.Core.Physics;
using ZSim.Core.Routes;
using ZSim.Core.Session;

namespace ZSim.Core.Ride
{
    /// <summary>The world: placing riders, draft, NPC brains, physics, positions and lanes, traffic streaming.</summary>
    public sealed partial class RideEngine
    {
        private RouteContext ContextFor(RouteTrack track)
        {
            if (!routeContexts.TryGetValue(track, out RouteContext? context))
            {
                context = new RouteContext(track);
                routeContexts.Add(track, context);
            }

            return context;
        }

        /// <summary>
        /// Unwrapped distances must not go below the lap start on a circuit (RouteTrack.LapAt clamps there), so riders placed
        /// behind a start on a loop are put a whole number of laps further on; gaps are unchanged.
        /// </summary>
        private static double LoopBasis(RouteContext route, double spawn, double behindM)
        {
            if (!route.HasLaps || spawn < route.LapStartS || behindM <= 0.0 || route.LapLengthM <= 0.0)
            {
                return 0.0;
            }

            return route.LapLengthM * Math.Ceiling(behindM / route.LapLengthM);
        }

        /// <summary>Creates the NPCs of the mode around <paramref name="spawn"/>; returns the player's start (unwrapped).</summary>
        private double CreateNpcs(RideSetup setup, RouteContext route, double spawn, List<RideBody> npcs)
        {
            switch (mode)
            {
                case RideMode.Race:
                    return CreateRaceField(setup, route, spawn, npcs);
                case RideMode.PacePartner:
                    return CreatePacerGroup(setup, route, spawn, npcs);
                default:
                    return setup.Npc.TrafficCount > 0 && TrafficModes(mode) ? CreateTraffic(setup, route, spawn, npcs) : spawn;
            }
        }

        /// <summary>
        /// The start pen of a race: rows of four, 2 m apart, the front row on the start line; the player
        /// starts in the middle row (in the front row the whole field was behind the rear camera), the generated
        /// field around it; everyone shares the start line (<see cref="raceStartLineM"/>) and the finish line.
        /// </summary>
        private double CreateRaceField(RideSetup setup, RouteContext route, double spawn, List<RideBody> npcs)
        {
            RideNpcOptions options = setup.Npc;
            IReadOnlyList<NpcPersonality> field = RideNpcFactory.RaceField(options.RaceCategory, setup.FtpWkg, options.RaceFieldSize, setup.Seed);
            int rows = (field.Count + PenRidersPerRow) / PenRidersPerRow;
            int playerRow = rows / 2;
            // The player's own place in its row is the pen lane nearest its line, so no one starts on top of it.
            int playerSlot = (playerRow * PenRidersPerRow) + NearestPenLane(setup.PlayerLaneM);
            double line = spawn + ((rows - 1) * PenRowSpacingM);
            if (!route.HasLaps)
            {
                line = Math.Min(line, Math.Max(spawn, route.EndS - 1.0));
            }

            double finish = FinishDistanceFor(route, line);
            for (int i = 0; i < field.Count; i++)
            {
                int slot = i < playerSlot ? i : i + 1;
                int row = slot / PenRidersPerRow;
                RideBody body = CreateNpc(npcs.Count + 1, field[i], setup, false);
                Place(body, route, Math.Max(route.FirstS, line - (row * PenRowSpacingM)), PenLanesM[slot % PenRidersPerRow], 0.0);
                body.FinishRouteDistanceM = finish;
                body.StartLineRouteDistanceM = line;
                npcs.Add(body);
            }

            raceStartLineM = line;
            return Math.Max(route.FirstS, line - (playerRow * PenRowSpacingM));
        }

        private static int NearestPenLane(double laneM)
        {
            int best = 0;
            for (int i = 1; i < PenLanesM.Length; i++)
            {
                if (Math.Abs(PenLanesM[i] - laneM) < Math.Abs(PenLanesM[best] - laneM))
                {
                    best = i;
                }
            }

            return best;
        }

        /// <summary>A pace partner 3 m ahead on its lane right of the centre line, its companions in pairs either side of that lane.</summary>
        private double CreatePacerGroup(RideSetup setup, RouteContext route, double spawn, List<RideBody> npcs)
        {
            RideNpcOptions options = setup.Npc;
            int companionRows = (options.CompanionCount + 1) / 2;
            double start = spawn + LoopBasis(route, spawn, (companionRows * PenRowSpacingM) + 1.0);
            NpcPersonality pacer = RideNpcFactory.Pacer(options);
            RideBody pacerBody = CreateNpc(npcs.Count + 1, pacer, setup, false);
            double pacerLane = (setup.NpcTuning ?? DefaultNpcTuning).HomeLaneMeanM;
            Place(pacerBody, route, ClampOnRoad(route, start + PacerLeadM), pacerLane, 0.0);
            npcs.Add(pacerBody);
            List<NpcPersonality> companions = RideNpcFactory.Companions(options.CompanionCount, pacer.TargetWkg, setup.Seed);
            for (int i = 0; i < companions.Count; i++)
            {
                int row = (i / 2) + 1;
                RideBody body = CreateNpc(npcs.Count + 1, companions[i], setup, false);
                Place(body, route, ClampOnRoad(route, start + PacerLeadM - (row * PenRowSpacingM)), pacerLane + (i % 2 == 0 ? -1.0 : 1.0), 0.0);
                npcs.Add(body);
            }

            return start;
        }

        /// <summary>Traffic spread over the window around the player (seeded), already rolling at an easy cruising speed.</summary>
        private double CreateTraffic(RideSetup setup, RouteContext route, double spawn, List<RideBody> npcs)
        {
            RideNpcOptions options = setup.Npc;
            double window = options.TrafficWindowM;
            double start = spawn + LoopBasis(route, spawn, window + 20.0);
            IRandomSource random = XorShiftRandom.ForStream(setup.Seed, "ride-traffic");
            List<NpcPersonality> traffic = RideNpcFactory.Traffic(options.TrafficCount, setup.FtpWkg, setup.Seed);
            for (int i = 0; i < traffic.Count; i++)
            {
                double offset = random.NextRange(-window, window);
                if (Math.Abs(offset) < 15.0)
                {
                    offset = offset < 0.0 ? offset - 15.0 : offset + 15.0;
                }

                double lane = random.NextRange(-1.5, 1.5);
                RideBody body = CreateNpc(npcs.Count + 1, traffic[i], setup, true);
                double cruise = RideForceModel.SteadyStateSpeed(
                    physics,
                    0.6 * traffic[i].FtpW,
                    body.Dynamics.TotalMassKg,
                    0.0,
                    physics.RollingResistance(SurfaceType.Asphalt, body.Dynamics.Setup.Tyres, false),
                    body.Dynamics.RiderCdaM2);
                Place(body, route, ClampOnRoad(route, start + offset), lane, cruise);
                npcs.Add(body);
            }

            return start;
        }

        private RideBody CreateNpc(int index, NpcPersonality personality, RideSetup setup, bool traffic)
        {
            NpcRider rider = NpcRider.Create(personality, setup.Seed, setup.NpcTuning);
            var dynamics = new RiderDynamics(physics, RideNpcFactory.SetupFor(personality));
            var body = new RideBody(index, personality.Id, personality.Name, false, dynamics, rider, traffic);
            body.View = new RideNpc(body);
            return body;
        }

        private static double ClampOnRoad(RouteContext route, double routeDistance)
        {
            if (route.HasLaps)
            {
                return Math.Max(route.FirstS, routeDistance);
            }

            return Math.Max(route.FirstS, Math.Min(Math.Max(route.FirstS, route.EndS - 20.0), routeDistance));
        }

        /// <summary>Puts a rider on a route at an unwrapped distance, lane and speed, with its dynamics restarted.</summary>
        private void Place(RideBody body, RouteContext route, double routeDistance, double laneM, double speedMps)
        {
            body.Route = route;
            body.Dynamics.Reset(speedMps, 0.0);
            body.RouteBaseM = routeDistance;
            body.RouteDistanceM = routeDistance;
            body.PrevRouteDistanceM = routeDistance;
            body.PositionS = route.Locate(routeDistance, wrapRoad, out int lap);
            body.PrevPositionS = body.PositionS;
            body.LapIndex = lap;
            body.PrevLapIndex = lap;
            double limit = route.Track.LateralLimitAt(body.PositionS);
            body.LaneM = Math.Max(-limit, Math.Min(limit, laneM));
            body.TargetLaneM = body.LaneM;
            body.AtRouteEnd = false;
        }

        /// <summary>
        /// The test tools' jump: puts the player at <paramref name="positionS"/> on its current road, without
        /// crossing events and without adding distance, at the steady speed of its current power on the new grade. A pace
        /// group jumps with it, the traffic streams round it at the next step, a race field stays where it is. On a circuit
        /// the jump stays in the current lap (it never goes back into the lead-in); on a point-to-point road it stops 20 m
        /// short of the end. The ride becomes a test ride (<see cref="IsTestRide"/>). False, and nothing moved, before the
        /// countdown, after the finish, or in a split-screen ride.
        /// </summary>
        public bool MovePlayer(double positionS)
        {
            if (state == RideState.WaitingForRider || state == RideState.Countdown || state == RideState.Finished
                || guests.Length > 0 || player.AtRouteEnd || double.IsNaN(positionS) || double.IsInfinity(positionS))
            {
                return false;
            }

            RouteContext route = player.Route;
            double low = route.HasLaps && player.PositionS >= route.LapStartS ? route.LapStartS : route.FirstS;
            double high = route.HasLaps ? route.EndS : Math.Max(low, route.EndS - 20.0);
            double target = Math.Max(low, Math.Min(high, positionS));
            double delta = target - player.PositionS;
            Shift(player, delta);
            player.PositionS = target;
            player.PrevPositionS = target;

            double grade = route.Track.GradeAt(target);
            double speed = RideForceModel.SteadyStateSpeed(
                physics,
                Math.Max(0.0, player.PowerW),
                player.Dynamics.TotalMassKg,
                grade,
                physics.RollingResistance(route.SurfaceAt(target), player.Dynamics.Setup.Tyres, false),
                player.Dynamics.RiderCdaM2);
            player.Dynamics.Reset(double.IsNaN(speed) || speed < 0.0 ? 0.0 : speed, player.Dynamics.DistanceM);
            player.RouteBaseM = player.RouteDistanceM - player.Dynamics.DistanceM;

            if (mode == RideMode.PacePartner)
            {
                for (int i = 1; i < npcEnd; i++)
                {
                    RideBody body = bodies[i];
                    if (!body.IsTraffic && body.Route == route)
                    {
                        Shift(body, delta);
                    }
                }
            }

            testRide = true;
            return true;
        }

        /// <summary>
        /// Moves a traffic rider along its route by <paramref name="deltaM"/> (streaming in and out), without crossing events; a
        /// rider stopped at the end of the road rides again.
        /// </summary>
        private void Shift(RideBody body, double deltaM)
        {
            body.AtRouteEnd = false;
            body.RouteBaseM += deltaM;
            body.RouteDistanceM += deltaM;
            body.PrevRouteDistanceM = body.RouteDistanceM;
            body.PositionS = body.Route.Locate(body.RouteDistanceM, wrapRoad, out int lap);
            body.PrevPositionS = body.PositionS;
            body.LapIndex = lap;
            body.PrevLapIndex = lap;
        }

        /// <summary>
        /// The unwrapped finish line for a rider starting at <paramref name="start"/> on <paramref name="route"/>: the end of a
        /// point-to-point road (every mode but the workouts, which ride on); on a circuit, <see cref="laps"/> laps from the start
        /// (from the lap line after a lead-in) in the Route, Race, Time trial and Ghost modes, never in the others.
        /// </summary>
        private double FinishDistanceFor(RouteContext route, double start)
        {
            if (wrapRoad)
            {
                return double.PositiveInfinity;
            }

            if (!route.HasLaps)
            {
                return route.EndS;
            }

            if (mode != RideMode.Route && mode != RideMode.Race && mode != RideMode.TimeTrial && mode != RideMode.Ghost)
            {
                return double.PositiveInfinity;
            }

            double from = start < route.LapStartS ? route.LapStartS : start;
            return from + (laps * route.LapLengthM);
        }

        private void RunWorld(long tickMs)
        {
            SortOrder();
            for (int i = 0; i < bodies.Length; i++)
            {
                bodies[i].DraftSaving = ComputeDraft(bodies[i]);
            }

            for (int i = 1; i < npcEnd; i++)
            {
                DecideNpc(bodies[i]);
            }

            if (guests.Length > 0)
            {
                SteerHumans();
            }

            ApplyBoosts();
            StepPlayer();
            for (int i = 0; i < guests.Length; i++)
            {
                StepGuest(guests[i]);
            }

            for (int i = 1; i < npcEnd; i++)
            {
                StepNpc(bodies[i]);
            }

            for (int i = 0; i < bodies.Length; i++)
            {
                Advance(bodies[i]);
                bodies[i].Power3s.Add(bodies[i].PowerW);
            }

            UpdatePlayerProgress(tickMs);
            UpdateSplits();
            for (int i = 0; i < guests.Length; i++)
            {
                UpdateGuestProgress(guests[i].Body, tickMs);
            }

            UpdateBoostPickups();
            StartAutomaticBoosts();
            if (guests.Length > 0 && state != RideState.Finished)
            {
                FinishWhenEveryHumanHas(tickMs);
            }

            UpdateRace(tickMs);
            UpdateRaceLines(tickMs);

            for (int i = 1; i < npcEnd; i++)
            {
                UpdateNpcProgress(bodies[i], tickMs);
            }

            if (hasTraffic)
            {
                StreamTraffic();
            }
        }

        /// <summary>Insertion sort, leader first: the order barely changes between ticks, so this is linear and allocation-free.</summary>
        private void SortOrder()
        {
            for (int i = 1; i < order.Length; i++)
            {
                RideBody current = order[i];
                int j = i - 1;
                while (j >= 0 && order[j].RouteDistanceM < current.RouteDistanceM)
                {
                    order[j + 1] = order[j];
                    j--;
                }

                order[j + 1] = current;
            }

            for (int k = 0; k < order.Length; k++)
            {
                order[k].OrderIndex = k;
            }
        }

        /// <summary>The draft saving of a rider from the riders ahead of it on its route.</summary>
        private double ComputeDraft(RideBody body)
        {
            if (body.AtRouteEnd)
            {
                return 0.0;
            }

            if (!draftEnabled || body.Dynamics.Setup.IsTimeTrialBike)
            {
                return 0.0;
            }

            DraftAccumulator accumulator = draftModel.Begin(false);
            double maxGap = physics.DraftMaxGapM;
            for (int j = body.OrderIndex - 1; j >= 0; j--)
            {
                RideBody other = order[j];
                double gap = other.RouteDistanceM - body.RouteDistanceM;
                if (gap > maxGap)
                {
                    break;
                }

                if (other.Route != body.Route || other.AtRouteEnd)
                {
                    continue;
                }

                accumulator.Add(gap, other.LaneM - body.LaneM);
            }

            return accumulator.Saving;
        }

        /// <summary>
        /// The riders an NPC brain sees, as a spatial query would give them: up to 8 ahead within 60 m and 4 behind within 40 m on
        /// its route, plus the first rider ahead up to 250 m when nobody is within 60 m (for chases).
        /// </summary>
        private void BuildNeighbours(RideBody body)
        {
            neighbours.Clear();
            int ahead = 0;
            for (int j = body.OrderIndex - 1; j >= 0 && ahead < MaxNeighboursAhead; j--)
            {
                RideBody other = order[j];
                if (other.Route != body.Route)
                {
                    continue;
                }

                double gap = other.RouteDistanceM - body.RouteDistanceM;
                if (gap > NeighbourAheadM)
                {
                    if (ahead == 0 && gap <= NeighbourLookAheadM)
                    {
                        neighbours.Add(new NpcNeighbour(gap, other.LaneM - body.LaneM, other.Dynamics.SpeedMps, other.IsHuman));
                    }

                    break;
                }

                neighbours.Add(new NpcNeighbour(gap, other.LaneM - body.LaneM, other.Dynamics.SpeedMps, other.IsHuman));
                ahead++;
            }

            int behind = 0;
            for (int j = body.OrderIndex + 1; j < order.Length && behind < MaxNeighboursBehind; j++)
            {
                RideBody other = order[j];
                if (other.Route != body.Route)
                {
                    continue;
                }

                double gap = other.RouteDistanceM - body.RouteDistanceM;
                if (gap < -NeighbourBehindM)
                {
                    break;
                }

                neighbours.Add(new NpcNeighbour(gap, other.LaneM - body.LaneM, other.Dynamics.SpeedMps, other.IsHuman));
                behind++;
            }
        }

        private void DecideNpc(RideBody body)
        {
            if (body.AtRouteEnd)
            {
                body.PowerW = 0.0;
                return;
            }

            BuildNeighbours(body);
            RouteContext route = body.Route;
            double s = body.PositionS;
            DescribeSegments(body, out NpcSegmentFlags flags, out double remaining, out double nextSprint);
            bool withPlayer = player.Route == body.Route && state != RideState.Finished;
            var context = new NpcContext
            {
                DeltaTimeS = StepS,
                SpeedMps = body.Dynamics.SpeedMps,
                DistanceM = body.RouteDistanceM,
                LaneM = body.LaneM,
                LaneHalfWidthM = route.Track.LateralLimitAt(s),
                GradePercent = route.Track.GradeAt(s),
                Segment = flags,
                SegmentRemainingM = remaining,
                NextSprintDistanceM = nextSprint,
                HasPlayer = withPlayer,
                PlayerGapM = withPlayer ? player.RouteDistanceM - body.RouteDistanceM : 0.0,
                Neighbours = neighbours,
            };
            NpcDecision decision = body.Npc!.Tick(context);
            body.PowerW = decision.TargetPowerW;
            body.TargetLaneM = decision.Lane.TargetLaneM;
            body.Tactic = decision.Tactic;
        }

        /// <summary>
        /// The segments an NPC is in (sprint, KOM, the run-in to a race finish), the distance to the end of the one it is in,
        /// and the distance to the next sprint or finish run-in ahead (0 when none).
        /// </summary>
        private void DescribeSegments(RideBody body, out NpcSegmentFlags flags, out double remaining, out double nextSprint)
        {
            RouteContext route = body.Route;
            double s = body.PositionS;
            flags = NpcSegmentFlags.None;
            remaining = 0.0;
            nextSprint = 0.0;
            RouteSegment[] segments = route.TimedSegments;
            for (int i = 0; i < segments.Length; i++)
            {
                RouteSegment segment = segments[i];
                if (!segment.Contains(s))
                {
                    continue;
                }

                flags |= segment.Type == SegmentType.Kom ? NpcSegmentFlags.Kom : NpcSegmentFlags.Sprint;
                double left = segment.EndS - s;
                remaining = remaining > 0.0 ? Math.Min(remaining, left) : left;
            }

            if (route.Track.TryGetNextSegment(s, SegmentType.Sprint, route.HasLaps, out _, out double ahead))
            {
                nextSprint = ahead;
            }

            if (mode == RideMode.Race && !double.IsPositiveInfinity(body.FinishRouteDistanceM) && !body.Finished)
            {
                double toFinish = body.FinishRouteDistanceM - body.RouteDistanceM;
                if (toFinish >= 0.0 && toFinish <= finishRunInM)
                {
                    flags |= NpcSegmentFlags.Finish;
                    remaining = remaining > 0.0 ? Math.Min(remaining, toFinish) : toFinish;
                }
                else if (toFinish > finishRunInM)
                {
                    double toRunIn = toFinish - finishRunInM;
                    nextSprint = nextSprint > 0.0 ? Math.Min(nextSprint, toRunIn) : toRunIn;
                }
            }
        }

        /// <summary>The grade the physics rides for a rider: the route's, or 0 on the flat road of a workout.</summary>
        private double PhysicsGrade(RideBody body)
        {
            return flatRoad ? 0.0 : body.Route.Track.GradeAt(body.PositionS);
        }

        private void StepPlayer()
        {
            RideBody body = player;
            if (body.AtRouteEnd)
            {
                // Only in a split-screen ride: the player waits at the end of the road for the others.
                body.PowerW = 0.0;
                return;
            }

            RouteContext route = body.Route;
            double s = body.PositionS;
            var inputs = new RiderInputs
            {
                PedalPowerW = playerPowerW,
                NoPowerData = playerNoData,
                GradePercent = PhysicsGrade(body),
                Surface = route.SurfaceAt(s),
                AltitudeM = route.Track.ElevationAt(s),
                DraftSaving = body.DraftSaving,
                Braking = braking,
            };
            body.Dynamics.Step(StepS, inputs);
            body.PowerW = body.Dynamics.PedalPowerW;
            body.DraftSaving = body.Dynamics.DraftSaving;
        }

        private void StepGuest(RideGuestRider guest)
        {
            RideBody body = guest.Body;
            if (body.AtRouteEnd)
            {
                body.PowerW = 0.0;
                return;
            }

            RouteContext route = body.Route;
            double s = body.PositionS;
            var inputs = new RiderInputs
            {
                PedalPowerW = guest.PowerW,
                NoPowerData = guest.NoData,
                GradePercent = PhysicsGrade(body),
                Surface = route.SurfaceAt(s),
                AltitudeM = route.Track.ElevationAt(s),
                DraftSaving = body.DraftSaving,
            };
            body.Dynamics.Step(StepS, inputs);
            body.PowerW = body.Dynamics.PedalPowerW;
            body.DraftSaving = body.Dynamics.DraftSaving;
        }

        /// <summary>
        /// Split-screen rides have no steering, so the humans' lines follow one rule: a rider 3 to 10 m behind another
        /// rider moves onto that wheel (the draft cone is 0.8 m wide), and goes back to its own line when it closes
        /// to 2 m (to come past) or the wheel is gone; in between it holds its line.
        /// </summary>
        private void SteerHumans()
        {
            for (int i = 0; i < humans.Length; i++)
            {
                RideBody body = humans[i];
                if (body.AtRouteEnd)
                {
                    continue;
                }

                double target = body.IsPlayer ? playerTargetLaneM : body.TargetLaneM;
                bool decided = false;
                for (int j = body.OrderIndex - 1; j >= 0; j--)
                {
                    RideBody other = order[j];
                    if (other.Route != body.Route || other.AtRouteEnd)
                    {
                        continue;
                    }

                    double gap = other.RouteDistanceM - body.RouteDistanceM;
                    if (gap >= WheelNearM && gap <= WheelFarM)
                    {
                        target = other.LaneM;
                    }
                    else if (gap < WheelPassM || gap > WheelLostM)
                    {
                        target = body.HomeLaneM;
                    }

                    decided = true;
                    break;
                }

                if (!decided)
                {
                    target = body.HomeLaneM;
                }

                if (body.IsPlayer)
                {
                    playerTargetLaneM = target;
                }
                else
                {
                    body.TargetLaneM = target;
                }
            }
        }

        /// <summary>A guest's finish, junctions (the default turn, like an NPC) and the end of a point-to-point road.</summary>
        private void UpdateGuestProgress(RideBody body, long tickMs)
        {
            if (body.AtRouteEnd)
            {
                return;
            }

            MarkHumanFinish(body, tickMs);
            if (body.Route.Junctions.Length > 0)
            {
                CrossJunctions(body, null, tickMs);
            }

            StopAtRoadEnd(body);
        }

        /// <summary>In a split-screen ride nobody's finish ends the ride: the rider is timed and rides on (or waits at the end of the road).</summary>
        private void MarkHumanFinish(RideBody body, long tickMs)
        {
            double before = body.PrevRouteDistanceM;
            double after = body.RouteDistanceM;
            if (!body.Finished && before < body.FinishRouteDistanceM && after >= body.FinishRouteDistanceM)
            {
                body.Finished = true;
                body.FinishTimeS = CrossingTime(tickMs, before, after, body.FinishRouteDistanceM);
                events |= RideEvents.RiderFinished;
            }
        }

        private void StopAtRoadEnd(RideBody body)
        {
            RouteContext route = body.Route;
            if (route.HasLaps || wrapRoad || body.RouteDistanceM < route.EndS)
            {
                return;
            }

            body.AtRouteEnd = true;
            body.Dynamics.Reset(0.0, body.Dynamics.DistanceM);
            body.RouteBaseM = route.EndS - body.Dynamics.DistanceM;
            body.RouteDistanceM = route.EndS;
            body.PositionS = route.EndS;
            body.PowerW = 0.0;
        }

        /// <summary>The split-screen ride ends by distance once every human has crossed the finish line, at the last one's time.</summary>
        private void FinishWhenEveryHumanHas(long tickMs)
        {
            double last = 0.0;
            for (int i = 0; i < humans.Length; i++)
            {
                if (!humans[i].Finished)
                {
                    return;
                }

                last = Math.Max(last, humans[i].FinishTimeS);
            }

            FinishRide(RideFinishReason.RouteEnd, last > 0.0 ? last : RideTimeS(tickMs));
        }

        /// <summary>The human a traffic rider streams around: the player, or in a split-screen ride one of the humans in turn.</summary>
        private RideBody TrafficAnchor(RideBody traffic)
        {
            return guests.Length == 0 ? player : humans[traffic.Index % humans.Length];
        }

        private void StepNpc(RideBody body)
        {
            if (body.AtRouteEnd)
            {
                return;
            }

            RouteContext route = body.Route;
            double s = body.PositionS;
            var inputs = new RiderInputs
            {
                PedalPowerW = body.PowerW,
                GradePercent = route.Track.GradeAt(s),
                Surface = route.SurfaceAt(s),
                AltitudeM = route.Track.ElevationAt(s),
                DraftSaving = body.DraftSaving,
            };
            body.Dynamics.Step(StepS, inputs);
        }

        /// <summary>New route distance and position from the dynamics, and the lateral move toward the target lane.</summary>
        private void Advance(RideBody body)
        {
            body.PrevRouteDistanceM = body.RouteDistanceM;
            body.PrevPositionS = body.PositionS;
            body.PrevLapIndex = body.LapIndex;
            if (!body.AtRouteEnd)
            {
                body.RouteDistanceM = body.RouteBaseM + body.Dynamics.DistanceM;
            }

            body.PositionS = body.Route.Locate(body.RouteDistanceM, wrapRoad, out int lap);
            body.LapIndex = lap;

            double limit = body.Route.Track.LateralLimitAt(body.PositionS);
            double target = body.IsPlayer ? playerTargetLaneM : body.TargetLaneM;
            target = Math.Max(-limit, Math.Min(limit, target));
            double maxMove = lateralSpeedMps * StepS;
            double move = Math.Max(-maxMove, Math.Min(maxMove, target - body.LaneM));
            // After a switch at a place's turn a rider may start outside the band: they steer in, never snap.
            double lane = body.LaneM + move;
            body.LaneM = Math.Abs(body.LaneM) > limit ? lane : Math.Max(-limit, Math.Min(limit, lane));
        }

        private void UpdateNpcProgress(RideBody body, long tickMs)
        {
            if (body.AtRouteEnd)
            {
                return;
            }

            double before = body.PrevRouteDistanceM;
            double after = body.RouteDistanceM;
            if (!body.Finished && before < body.FinishRouteDistanceM && after >= body.FinishRouteDistanceM)
            {
                body.Finished = true;
                body.FinishTimeS = CrossingTime(tickMs, before, after, body.FinishRouteDistanceM);
                events |= RideEvents.RiderFinished;
            }

            if (body.Route.Junctions.Length > 0)
            {
                CrossJunctions(body, null, tickMs, body.IsTraffic);
            }

            RouteContext route = body.Route;
            if (!route.HasLaps && !wrapRoad && body.RouteDistanceM >= route.EndS)
            {
                RideBody anchor = TrafficAnchor(body);
                if (body.IsTraffic && anchor.Route == route && anchor.RouteDistanceM < route.EndS - trafficWindowM)
                {
                    Shift(body, Math.Max(route.FirstS, anchor.RouteDistanceM - trafficWindowM) - body.RouteDistanceM);
                    return;
                }

                body.AtRouteEnd = true;
                body.Dynamics.Reset(0.0, body.Dynamics.DistanceM);
                body.RouteBaseM = route.EndS - body.Dynamics.DistanceM;
                body.RouteDistanceM = route.EndS;
                body.PositionS = route.EndS;
                body.PowerW = 0.0;
            }
        }

        /// <summary>
        /// Traffic streams in and out of a window around the player: a rider that falls further than the window
        /// behind reappears that far ahead and vice versa; riders left on another route rejoin the player's.
        /// </summary>
        private void StreamTraffic()
        {
            double window = trafficWindowM;
            for (int i = 1; i < npcEnd; i++)
            {
                RideBody body = bodies[i];
                if (!body.IsTraffic)
                {
                    continue;
                }

                RideBody anchor = TrafficAnchor(body);
                RouteContext route = anchor.Route;
                if (body.Route != route)
                {
                    // On another road (it turned, or its anchor did): it rides on out of sight, then rejoins the anchor's
                    // road at the edge of the window, ahead or behind.
                    if (double.IsNaN(body.OffRoadFromM))
                    {
                        body.OffRoadFromM = body.Dynamics.DistanceM;
                    }

                    if (!body.AtRouteEnd && body.Dynamics.DistanceM - body.OffRoadFromM < TrafficRejoinAfterM)
                    {
                        continue;
                    }

                    double target = ClampOnRoad(route, anchor.RouteDistanceM + ((i & 1) == 0 ? window : -window));
                    body.Route = route;
                    body.AtRouteEnd = false;
                    body.OffRoadFromM = double.NaN;
                    body.RouteBaseM = target - body.Dynamics.DistanceM;
                    body.RouteDistanceM = target;
                    Shift(body, 0.0);
                    continue;
                }

                body.OffRoadFromM = double.NaN;

                double gap = body.RouteDistanceM - anchor.RouteDistanceM;
                if (gap < -window)
                {
                    double target = anchor.RouteDistanceM + window;
                    if (route.HasLaps || target <= route.EndS - 20.0)
                    {
                        Shift(body, target - body.RouteDistanceM);
                    }
                }
                else if (gap > window)
                {
                    double target = anchor.RouteDistanceM - window;
                    if (route.HasLaps ? target >= route.LapStartS : target >= route.FirstS)
                    {
                        Shift(body, target - body.RouteDistanceM);
                    }
                }
            }
        }

        private double CrossingTime(long tickMs, double before, double after, double crossing)
        {
            double t0 = RideTimeS(tickMs - StepMs);
            double span = after - before;
            double fraction = span > 0.0 ? (crossing - before) / span : 1.0;
            fraction = fraction < 0.0 ? 0.0 : (fraction > 1.0 ? 1.0 : fraction);
            return t0 + (fraction * StepS);
        }
    }
}

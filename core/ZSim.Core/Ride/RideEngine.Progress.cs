#nullable enable
using System;
using ZSim.Core.Routes;

namespace ZSim.Core.Ride
{
    /// <summary>The player's progress: laps, segment timing and personal bests, junctions, the finish, race standings.</summary>
    public sealed partial class RideEngine
    {
        private RideBody[]? standingsOrder;
        private bool routeChanged;

        // Segments carried across a switch (CarrySegments), grown on demand.
        private int[] carryTo = new int[4];
        private double[] carryStartS = new double[4];
        private double[] carryEnergyJ = new double[4];
        private int[] carryLap = new int[4];

        private void UpdatePlayerProgress(long tickMs)
        {
            RideBody body = player;
            double energy = body.PowerW * StepS;
            lapEnergyJ += energy;
            for (int i = 0; i < segmentActive.Length; i++)
            {
                if (segmentActive[i])
                {
                    segmentEnergyJ[i] += energy;
                }
            }

            UpdateLaps(tickMs);
            UpdateSegments(tickMs);

            double before = body.PrevRouteDistanceM;
            double after = body.RouteDistanceM;
            if (guests.Length > 0)
            {
                // Split screen: the player's finish does not end the ride (FinishWhenEveryHumanHas does).
                if (body.AtRouteEnd)
                {
                    return;
                }

                MarkHumanFinish(body, tickMs);
                StopAtRoadEnd(body);
                if (body.AtRouteEnd)
                {
                    return;
                }
            }
            else
            {
                // A junction is resolved before the finish, so a fork at the very end of a road (a world's link) is taken
                // instead of ending the ride there.
                bool switched = body.Route.Junctions.Length > 0 && CrossJunctions(body, pendingChoice, tickMs);
                if (!switched && before < body.FinishRouteDistanceM && after >= body.FinishRouteDistanceM)
                {
                    double time = CrossingTime(tickMs, before, after, body.FinishRouteDistanceM);
                    body.Finished = true;
                    body.FinishTimeS = time;
                    FinishRide(RideFinishReason.RouteEnd, time);
                    return;
                }

                if (body.Route.Junctions.Length > 0)
                {
                    UpdateJunctionPrompt();
                }

                return;
            }

            if (body.Route.Junctions.Length > 0)
            {
                CrossJunctions(body, pendingChoice, tickMs);
                UpdateJunctionPrompt();
            }
        }

        private void UpdateLaps(long tickMs)
        {
            RideBody body = player;
            RouteContext route = body.Route;
            if (!route.HasLaps || body.LapIndex <= body.PrevLapIndex)
            {
                return;
            }

            // The lap line in unwrapped distance: the current distance minus how far into the new lap the rider already is.
            double line = body.RouteDistanceM - (body.PositionS - route.LapStartS);
            double time = CrossingTime(tickMs, body.PrevRouteDistanceM, body.RouteDistanceM, line);
            if (body.PrevLapIndex >= 0)
            {
                double elapsed = time - lapLineTimeS;
                double average = elapsed > 0.0 ? lapEnergyJ / elapsed : 0.0;
                lapsCompleted++;
                lapResults.Add(new LapResult(route.Id, lapsCompleted, lapLineTimeS, elapsed, line - lapLineDistanceM, lapIsFull, average));
                events |= RideEvents.LapCompleted;
                if (workout == null && recorder.IsRecording && body.RouteDistanceM < body.FinishRouteDistanceM)
                {
                    recorder.MarkLap(LapName(lapsCompleted + 1));
                }
            }

            lapLineTimeS = time;
            lapLineDistanceM = line;
            lapIsFull = true;
            lapEnergyJ = 0.0;
        }

        private string LapName(int lapNumber)
        {
            return lapNumber >= 1 && lapNumber <= lapNames.Length
                ? lapNames[lapNumber - 1]
                : "Lap " + lapNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void UpdateSegments(long tickMs)
        {
            RideBody body = player;
            RouteSegment[] segments = body.Route.TimedSegments;
            if (segments.Length == 0)
            {
                return;
            }

            // Exits before entries: a segment can start where another ends.
            for (int i = 0; i < segments.Length; i++)
            {
                if (segmentActive[i] && Crossed(body, segments[i].EndS, out double crossing))
                {
                    CompleteSegment(i, CrossingTime(tickMs, body.PrevRouteDistanceM, body.RouteDistanceM, crossing));
                }
            }

            for (int i = 0; i < segments.Length; i++)
            {
                if (!segmentActive[i] && Crossed(body, segments[i].StartS, out double crossing))
                {
                    EnterSegment(i, CrossingTime(tickMs, body.PrevRouteDistanceM, body.RouteDistanceM, crossing), body.LapIndex);
                }
            }
        }

        /// <summary>A segment that starts where the player stands at go is entered at time 0.</summary>
        private void EnterSegmentsAtStart()
        {
            RouteSegment[] segments = player.Route.TimedSegments;
            for (int i = 0; i < segments.Length; i++)
            {
                if (!segmentActive[i] && Math.Abs(player.PositionS - segments[i].StartS) < 0.01)
                {
                    EnterSegment(i, 0.0, player.LapIndex);
                }
            }
        }

        /// <summary>
        /// True when the rider passed route position <paramref name="x"/> in the last tick (wrapping across the lap line of a
        /// circuit or of a workout's road), with the unwrapped distance at which it did.
        /// </summary>
        private static bool Crossed(RideBody body, double x, out double crossingDistance)
        {
            RouteContext route = body.Route;
            double from = body.PrevPositionS;
            double to = body.PositionS;
            bool wrapped = body.LapIndex > body.PrevLapIndex && body.PrevLapIndex >= 0;
            if (!wrapped)
            {
                if (from < x && x <= to)
                {
                    crossingDistance = body.PrevRouteDistanceM + (x - from);
                    return true;
                }
            }
            else
            {
                if (from < x && x <= route.LapEndS)
                {
                    crossingDistance = body.PrevRouteDistanceM + (x - from);
                    return true;
                }

                if (route.LapStartS <= x && x <= to)
                {
                    crossingDistance = body.PrevRouteDistanceM + (route.LapEndS - from) + (x - route.LapStartS);
                    return true;
                }
            }

            crossingDistance = 0.0;
            return false;
        }

        private void EnterSegment(int index, double timeS, int lapIndex)
        {
            segmentActive[index] = true;
            segmentStartTimeS[index] = timeS;
            segmentEnergyJ[index] = 0.0;
            segmentLap[index] = lapIndex;
            events |= RideEvents.SegmentEntered;
            if (recorderSegment < 0 && recorder.IsRecording)
            {
                RouteSegment segment = player.Route.TimedSegments[index];
                recorder.BeginSegment(segment.Id, segment.Name);
                recorderSegment = index;
            }
        }

        private void CompleteSegment(int index, double timeS)
        {
            segmentActive[index] = false;
            RouteContext route = player.Route;
            double elapsed = timeS - segmentStartTimeS[index];
            if (recorderSegment == index)
            {
                if (recorder.IsRecording)
                {
                    recorder.EndSegment();
                }

                recorderSegment = -1;
            }

            if (!(elapsed > 0.0))
            {
                return;
            }

            bool counts = !isDemo && !testRide;
            bool best = bests.Offer(route.SegmentKeys[index], elapsed, counts, out double? previous) && counts;
            segmentResults.Add(new SegmentResult(
                route.Id,
                route.TimedSegments[index],
                segmentLap[index],
                segmentStartTimeS[index],
                elapsed,
                segmentEnergyJ[index] / elapsed,
                best,
                previous,
                counts));
            events |= RideEvents.SegmentCompleted;
            if (best)
            {
                events |= RideEvents.PersonalBest;
            }
        }

        private void ResetSegmentState(RouteContext route)
        {
            int count = route.TimedSegments.Length;
            if (segmentActive.Length != count)
            {
                segmentActive = new bool[count];
                segmentStartTimeS = new double[count];
                segmentEnergyJ = new double[count];
                segmentLap = new int[count];
            }
            else
            {
                Array.Clear(segmentActive, 0, count);
            }

            recorderSegment = -1;
        }

        /// <summary>How far either side of a branch's entry the rider's nearest point on it is looked for, in metres.</summary>
        private const double SwitchSearchM = 25.0;

        /// <summary>The branch counts as meeting the rider's road when it passes this close to the rider, in metres.</summary>
        private const double SwitchMeetM = 10.0;

        /// <summary>
        /// The distance on <paramref name="track"/> within <see cref="SwitchSearchM"/> of <paramref name="s"/> nearest to the point
        /// (<paramref name="x"/>, <paramref name="z"/>), the point's sideways offset from the centre line there (positive right) and
        /// its horizontal distance from it.
        /// </summary>
        private static double NearestS(RouteTrack track, double s, double x, double z, out double lateral, out double gap)
        {
            double from = Math.Max(track.FirstS, s - SwitchSearchM);
            double to = Math.Min(track.LastS, s + SwitchSearchM);
            double best = s;
            double bestD = double.MaxValue;
            for (double probe = from; probe <= to; probe += 0.5)
            {
                RoutePose pose = track.PoseAt(probe);
                double d = ((pose.X - x) * (pose.X - x)) + ((pose.Z - z) * (pose.Z - z));
                if (d < bestD)
                {
                    bestD = d;
                    best = probe;
                }
            }

            // Refine to a centimetre around the best half-metre step.
            for (double step = 0.25; step >= 0.01; step *= 0.5)
            {
                double centre = best;
                for (int side = -1; side <= 1; side += 2)
                {
                    double probe = centre + (side * step);
                    if (probe < from || probe > to)
                    {
                        continue;
                    }

                    RoutePose pose = track.PoseAt(probe);
                    double d = ((pose.X - x) * (pose.X - x)) + ((pose.Z - z) * (pose.Z - z));
                    if (d < bestD)
                    {
                        bestD = d;
                        best = probe;
                    }
                }
            }

            RoutePose at = track.PoseAt(best);
            lateral = ((x - at.X) * at.ForwardZ) - ((z - at.Z) * at.ForwardX);
            gap = Math.Sqrt(bestD);
            return best;
        }

        /// <summary>
        /// Resolves the junction the rider passed in the last tick, if any: the player's choice or the default; a traffic rider
        /// (<paramref name="drawTurn"/>) draws its own way. A junction is passed at its
        /// <see cref="RouteJunction.SwitchS"/>; a branch with a turn-in track moves the rider onto that track there,
        /// and the turn-in's single-way junction hands them on to the branch's route. True when the rider was moved onto another
        /// route.
        /// </summary>
        private bool CrossJunctions(RideBody body, string? choice, long tickMs, bool drawTurn = false)
        {
            RouteJunction[] junctions = body.Route.Junctions;
            for (int i = 0; i < junctions.Length; i++)
            {
                RouteJunction junction = junctions[i];
                if (!Crossed(body, junction.SwitchS, out double crossing))
                {
                    continue;
                }

                // The end of a turn-in is no fork: no choice, no draw, and for the player nothing to report.
                bool handOver = junction.IsSingleWay;
                JunctionResolution resolution = junction.Resolve(handOver ? null : drawTurn ? DrawTurn(junction) : choice);
                if (body.IsPlayer && !handOver)
                {
                    lastResolution = resolution;
                    hasResolution = true;
                    pendingChoice = null;
                    junctionTargetMissing = false;
                    promptedJunction = null;
                    events |= RideEvents.JunctionPassed;
                }

                if (!resolution.Continues)
                {
                    if (routes != null && routes.TryGetRoute(resolution.RouteId!, out RouteTrack? target))
                    {
                        // Through the turn-in when there is one (its end needs the target, known to be there).
                        RouteTrack road = resolution.TurnIn ?? target;
                        double toS = resolution.TurnIn != null ? resolution.TurnInToS : resolution.ToS;
                        SwitchRoute(body, ContextFor(road), toS, body.RouteDistanceM - crossing, resolution.Lane, tickMs);
                        return true;
                    }

                    if (body.IsPlayer)
                    {
                        junctionTargetMissing = true;
                    }
                }

                return false;
            }

            return false;
        }

        /// <summary>
        /// Puts a rider on the branch route, <paramref name="overshootM"/> past its entry point <paramref name="toS"/> (metres from its
        /// start), steering for the branch's lane. Where the two tracks part at a place's turn (a route's curve cuts inside the
        /// corner the branch starts from), the rider joins the branch at its point nearest to where they are, with
        /// their sideways offset kept, so nothing jumps; the lane steering then brings them over.
        /// </summary>
        private void SwitchRoute(RideBody body, RouteContext route, double toS, double overshootM, int laneIndex, long tickMs)
        {
            RouteContext from = body.Route;
            RoutePose was = from.Track.PoseAt(body.PositionS, body.LaneM);
            double entry = route.FirstS + Math.Max(0.0, Math.Min(route.EndS - route.FirstS, toS));
            double distance = entry + Math.Max(0.0, overshootM);
            double riddenM = body.RouteDistanceM - body.StartLineRouteDistanceM;
            body.Route = route;
            body.AtRouteEnd = false;
            double s = route.Locate(distance, wrapRoad, out _);
            double nearest = NearestS(route.Track, s, was.X, was.Z, out double lateral, out double gap);
            bool meets = gap <= SwitchMeetM;
            if (meets)
            {
                distance = Math.Max(route.FirstS, distance + (nearest - s));
            }
            body.RouteBaseM = distance - body.Dynamics.DistanceM;
            body.RouteDistanceM = distance;
            body.PrevRouteDistanceM = distance;
            body.PositionS = route.Locate(distance, wrapRoad, out int lap);
            body.PrevPositionS = body.PositionS;
            body.LapIndex = lap;
            body.PrevLapIndex = lap;
            if (meets)
            {
                // Kept even outside the road's band (it is on the asphalt of the turn); the lane steering brings the rider in.
                body.LaneM = lateral;
            }

            body.TargetLaneM = route.Track.LaneCentreOffsetM(body.PositionS, laneIndex);
            body.HomeLaneM = body.TargetLaneM;
            body.FinishRouteDistanceM = body.IsHuman || mode == RideMode.Race ? FinishDistanceFor(route, distance) : double.PositiveInfinity;
            if (body.IsHuman && raceGoal.Kind != RaceGoalKind.None)
            {
                KeepRaceAcrossRoutes(body, riddenM, distance);
            }

            if (!body.IsPlayer)
            {
                return;
            }

            playerTargetLaneM = body.TargetLaneM;
            CarrySegments(from, route, body.PositionS);
            lapsCompleted = 0;
            lapLineTimeS = RideTimeS(tickMs);
            lapLineDistanceM = distance;
            lapIsFull = false;
            lapEnergyJ = 0.0;
            upcomingJunction = null;
            routeChanged = true;
            events |= RideEvents.RouteChanged;
        }

        /// <summary>
        /// Resets the segment timing for <paramref name="to"/>, keeping a segment the rider is inside that the new route also has
        /// at <paramref name="positionS"/> (the same world segment): a turn-in track carries a sprint or a climb
        /// that ends at the fork, or starts just after it, across the two switches. Allocation-free once the scratch has grown.
        /// </summary>
        private void CarrySegments(RouteContext from, RouteContext to, double positionS)
        {
            int carried = 0;
            int recorderTo = -1;
            for (int i = 0; i < segmentActive.Length && i < from.SegmentKeys.Length; i++)
            {
                if (!segmentActive[i])
                {
                    continue;
                }

                int j = SegmentAt(to, from.SegmentKeys[i], positionS);
                if (j < 0)
                {
                    continue;
                }

                if (carried == carryTo.Length)
                {
                    Array.Resize(ref carryTo, carried * 2);
                    Array.Resize(ref carryStartS, carried * 2);
                    Array.Resize(ref carryEnergyJ, carried * 2);
                    Array.Resize(ref carryLap, carried * 2);
                }

                carryTo[carried] = j;
                carryStartS[carried] = segmentStartTimeS[i];
                carryEnergyJ[carried] = segmentEnergyJ[i];
                carryLap[carried] = segmentLap[i];
                if (recorderSegment == i)
                {
                    recorderTo = j;
                }

                carried++;
            }

            if (recorderSegment >= 0 && recorderTo < 0 && recorder.IsRecording)
            {
                recorder.EndSegment();
            }

            ResetSegmentState(to);
            for (int k = 0; k < carried; k++)
            {
                int j = carryTo[k];
                segmentActive[j] = true;
                segmentStartTimeS[j] = carryStartS[k];
                segmentEnergyJ[j] = carryEnergyJ[k];
                segmentLap[j] = carryLap[k];
            }

            recorderSegment = recorderTo;
        }

        /// <summary>The timed segment of <paramref name="route"/> with this key that holds <paramref name="s"/>, or -1.</summary>
        private static int SegmentAt(RouteContext route, string key, double s)
        {
            for (int j = 0; j < route.TimedSegments.Length; j++)
            {
                RouteSegment segment = route.TimedSegments[j];
                if (string.Equals(route.SegmentKeys[j], key, StringComparison.Ordinal) && segment.StartS <= s && s < segment.EndS)
                {
                    return j;
                }
            }

            return -1;
        }

        private void UpdateJunctionPrompt()
        {
            RouteContext route = player.Route;
            if (route.Junctions.Length > 0
                && route.Track.TryGetNextJunction(player.PositionS, route.HasLaps, out RouteJunction? next, out double ahead)
                && ahead <= RouteJunction.PromptDistanceM
                && !next.IsSingleWay)
            {
                upcomingJunction = next;
                upcomingJunctionDistanceM = ahead;
                if (!ReferenceEquals(promptedJunction, next))
                {
                    promptedJunction = next;
                    events |= RideEvents.JunctionAhead;
                }
            }
            else
            {
                upcomingJunction = null;
            }
        }

        /// <summary>The route time of a finish by distance, compared with (and, outside demo rides, stored as) the route's best.</summary>
        private void OfferRouteBest(double timeS)
        {
            if (mode != RideMode.Route && mode != RideMode.Race && mode != RideMode.TimeTrial && mode != RideMode.Ghost)
            {
                return;
            }

            routeTimeS = timeS;
            if (routeChanged || !(timeS > 0.0))
            {
                return;
            }

            RouteContext route = player.Route;
            bool counts = !isDemo && !testRide;
            routePersonalBest = bests.Offer(PersonalBestStore.RouteKey(route.Id, route.HasLaps ? laps : 1), timeS, counts, out double? previous) && counts;
            previousRouteBestS = previous;
            if (routePersonalBest)
            {
                events |= RideEvents.PersonalBest;
            }
        }

        /// <summary>The results board: finishers by time, then the riders still racing by distance (ties by start order).</summary>
        private void BuildStandings()
        {
            standings.Clear();
            if (standingsOrder == null)
            {
                standingsOrder = new RideBody[bodies.Length];
            }

            RideBody[] ranked = standingsOrder;
            Array.Copy(bodies, ranked, bodies.Length);
            for (int i = 1; i < ranked.Length; i++)
            {
                RideBody current = ranked[i];
                int j = i - 1;
                while (j >= 0 && RanksBefore(current, ranked[j]))
                {
                    ranked[j + 1] = ranked[j];
                    j--;
                }

                ranked[j + 1] = current;
            }

            double winner = ranked.Length > 0 && ranked[0].Finished ? ranked[0].FinishTimeS : double.NaN;
            for (int i = 0; i < ranked.Length; i++)
            {
                RideBody body = ranked[i];
                standings.Add(new RaceStanding(
                    i + 1,
                    body.Id,
                    body.Name,
                    body.IsPlayer,
                    body.Finished,
                    body.Finished ? body.FinishTimeS : double.NaN,
                    body.Finished ? body.FinishTimeS - winner : double.NaN,
                    body.RouteDistanceM - body.StartLineRouteDistanceM,
                    CountryOf(body),
                    SprintPointsOf(body),
                    KomPointsOf(body)));
            }
        }

        private static bool RanksBefore(RideBody a, RideBody b)
        {
            if (a.Finished != b.Finished)
            {
                return a.Finished;
            }

            if (a.Finished)
            {
                if (a.FinishTimeS != b.FinishTimeS)
                {
                    return a.FinishTimeS < b.FinishTimeS;
                }

                return a.Index < b.Index;
            }

            double da = a.RouteDistanceM - a.StartLineRouteDistanceM;
            double db = b.RouteDistanceM - b.StartLineRouteDistanceM;
            if (da != db)
            {
                return da > db;
            }

            return a.Index < b.Index;
        }
    }
}

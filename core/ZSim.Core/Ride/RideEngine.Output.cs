#nullable enable
using System;
using ZSim.Core.Npc;
using ZSim.Core.Physics;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes;
using ZSim.Core.Session;
using ZSim.Core.Trainer;
using ZSim.Core.Workouts;

namespace ZSim.Core.Ride
{
    /// <summary>What leaves the engine: workout-driven trainer modes, trainer commands, 1 Hz recorder samples, snapshots, the result.</summary>
    public sealed partial class RideEngine
    {
        /// <summary>The ghost at the current riding time; null without a ghost.</summary>
        public GhostSample? GhostState
        {
            get { return ghostTrace?.Sample(movingTimeS); }
        }

        /// <summary>
        /// Ends the ride if it is still running (<see cref="Stop"/>) and builds the result once: the recorder's FIT file and
        /// summary, segments, laps, race standings and the FTP test result. Later calls return the same object.
        /// </summary>
        public RideResult BuildResult()
        {
            if (result != null)
            {
                return result;
            }

            if (state != RideState.Finished)
            {
                Stop();
            }

            RideRecording? recording = recorder.IsRecording && recorder.HasSamples ? recorder.Stop() : null;
            FtpTestResult? ftp = null;
            if (testKind != FtpTestKind.None && powerHistory.Count > 0)
            {
                ftp = FtpTestProtocols.Analyze(testKind, powerHistory);
            }

            if (mode == RideMode.Race)
            {
                BuildStandings();
            }

            if (recording != null)
            {
                Describe(recording.Summary, ftp);
                recording.RewriteSummaryJson();
            }

            result = new RideResult(
                mode,
                finishReason,
                recording,
                segmentResults.ToArray(),
                lapResults.ToArray(),
                standings.ToArray(),
                ftp,
                ElapsedS,
                movingTimeS,
                player.Dynamics.DistanceM,
                routeTimeS,
                routePersonalBest,
                previousRouteBestS,
                isDemo);
            return result;
        }

        /// <summary>The race for summary.json: category, the player's place, the board and the jerseys (taken at the finish).</summary>
        private RaceSummaryDto DescribeRace()
        {
            var race = new RaceSummaryDto { Category = raceCategory, Riders = npcEnd, Position = RacePosition };
            foreach (RaceStanding row in RaceStandings)
            {
                race.Standings.Add(new RaceStandingDto
                {
                    Position = row.Position,
                    Name = row.IsPlayer ? string.Empty : row.Name,
                    Country = row.Country,
                    IsPlayer = row.IsPlayer,
                    Finished = row.HasFinished,
                    TimeS = row.HasFinished ? row.FinishTimeS : (double?)null,
                    GapS = row.HasFinished ? row.GapS : (double?)null,
                    DistanceM = row.RaceDistanceM,
                    SprintPoints = row.SprintPoints,
                    KomPoints = row.KomPoints,
                });
                if (row.IsPlayer)
                {
                    race.Position = row.Position;
                }
            }

            race.SprintJersey = JerseyDto(SegmentType.Sprint);
            race.KomJersey = JerseyDto(SegmentType.Kom);
            return race;
        }

        private RaceJerseyDto? JerseyDto(SegmentType type)
        {
            if (!TryGetJersey(type, out RaceJersey jersey))
            {
                return null;
            }

            return new RaceJerseyDto { Name = jersey.IsPlayer ? string.Empty : jersey.Name, Country = jersey.Country, IsPlayer = jersey.IsPlayer, Points = jersey.Points };
        }

        /// <summary>What the ride was, for the summary screen and the history: rider, mode, route, workout, results.</summary>
        private void Describe(RideSummaryDto summary, FtpTestResult? ftp)
        {
            summary.RiderId = riderId;
            summary.Mode = RideModeIds.ToId(mode);
            summary.IsDemo = isDemo;
            summary.RouteId = routeId;
            summary.RouteName = routeName;
            summary.WorkoutId = workout?.Workout.Id;
            summary.WorkoutName = workout?.Workout.Name;
            summary.RouteTimeS = routeTimeS;
            summary.RoutePersonalBest = routeTimeS.HasValue ? routePersonalBest : (bool?)null;
            summary.PreviousRouteBestS = previousRouteBestS;
            summary.FtpEstimateW = ftp.HasValue && ftp.Value.IsValid ? ftp.Value.RoundedFtpW : (int?)null;
            summary.Race = mode == RideMode.Race ? DescribeRace() : null;
            summary.SegmentTimes = new System.Collections.Generic.List<SegmentTimeDto>(segmentResults.Count);
            foreach (SegmentResult segment in segmentResults)
            {
                summary.SegmentTimes.Add(new SegmentTimeDto
                {
                    Id = segment.SegmentId,
                    Name = segment.Segment.Name,
                    Type = ZSim.Core.Routes.SegmentTypeIds.ToId(segment.Type),
                    LapIndex = segment.LapIndex,
                    ElapsedS = segment.ElapsedS,
                    AveragePowerW = segment.AveragePowerW,
                    PersonalBest = segment.IsPersonalBest,
                    PreviousBestS = segment.PreviousBestS,
                    Counts = segment.CountsForPersonalBest,
                });
            }
        }

        // ---- workout ---------------------------------------------------------------------------------------------------

        private void OnWorkoutEvent(WorkoutSessionEvent e)
        {
            switch (e.Kind)
            {
                case WorkoutSessionEventKind.IntervalStarted:
                    intervalIndex = e.IntervalIndex;
                    rampFailS = 0.0;
                    ApplyInterval(e.IntervalIndex);
                    if (recorder.IsRecording && e.IntervalIndex >= 0 && e.IntervalIndex < intervalNames.Length)
                    {
                        recorder.MarkLap(intervalNames[e.IntervalIndex]);
                    }

                    events |= RideEvents.IntervalStarted;
                    break;
                case WorkoutSessionEventKind.TextCue:
                    lastCue = e.Cue;
                    events |= RideEvents.WorkoutCue;
                    break;
                case WorkoutSessionEventKind.Finished:
                    workoutEnded = true;
                    workoutCompleted = e.Completed;
                    break;
            }
        }

        /// <summary>
        /// The trainer mode of an interval (ERG or SIM per interval): ERG at the interval's target unless the
        /// block is SIM, has no target (free ride, max effort) or ERG is off; SIM rides the workout's flat road.
        /// </summary>
        private void ApplyInterval(int index)
        {
            if (workout == null || index < 0 || index >= workout.Timeline.Intervals.Count)
            {
                return;
            }

            TimelineInterval interval = workout.Timeline.Intervals[index];
            bool erg = !ergOff && interval.Mode == WorkoutControlMode.Erg && interval.HasPowerTarget;
            if (erg)
            {
                int target = RoundWatts(interval.TargetPowerW(interval.StartS, ftpW) ?? 0.0);
                if (trainer.Mode == TrainerMode.Erg)
                {
                    trainer.SetErgTarget(target);
                }
                else
                {
                    trainer.SelectErg(target);
                }
            }
            else if (trainer.Mode != TrainerMode.Simulation)
            {
                trainer.SelectSimulation();
            }
        }

        private void AdvanceWorkout(long tickMs)
        {
            if (workout == null || workout.State != WorkoutSessionState.Running)
            {
                return;
            }

            workout.Advance(StepS);
            if (workout.State == WorkoutSessionState.Running)
            {
                double? target = workout.TargetPowerW;
                if (trainer.Mode == TrainerMode.Erg && target.HasValue)
                {
                    int watts = RoundWatts(target.Value);
                    if (watts != trainer.ErgTargetW)
                    {
                        trainer.AdjustErgTarget(watts - trainer.ErgTargetW);
                    }
                }

                if (mode == RideMode.RampTest && intervalIndex >= 1)
                {
                    bool failing = target.HasValue && target.Value > 0.0 && playerPowerW < RampTestFailurePowerFraction * target.Value;
                    rampFailS = failing ? rampFailS + StepS : 0.0;
                    if (rampFailS >= RampTestFailureHoldS - TimeEpsilonS)
                    {
                        rampFailed = true;
                        workout.Stop();
                    }
                }
            }

            if (workoutEnded)
            {
                RideFinishReason reason = workoutCompleted
                    ? RideFinishReason.WorkoutComplete
                    : (rampFailed ? RideFinishReason.TestEnded : RideFinishReason.UserStop);
                FinishRide(reason, RideTimeS(tickMs));
            }
        }

        private static int RoundWatts(double watts)
        {
            if (double.IsNaN(watts) || watts <= 0.0)
            {
                return 0;
            }

            return watts >= int.MaxValue ? int.MaxValue : (int)Math.Round(watts, MidpointRounding.AwayFromZero);
        }

        // ---- trainer ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// What the trainer feels: the grade under the avatar (and at s + v t_la for the lookahead), the player's draft, Crr, CdA
        /// and air density from its last physics step, and the cadence for the ERG guard.
        /// </summary>
        private TrainerInputs CurrentTrainerInputs()
        {
            return TrainerInputsFor(player, trainer, playerCadenceRpm);
        }

        private TrainerInputs TrainerInputsFor(RideBody body, TrainerController trainer, double cadenceRpm)
        {
            double grade = PhysicsGrade(body);
            double? ahead = null;
            if (!flatRoad)
            {
                double lookahead = trainer.LookaheadDistanceM(body.Dynamics.SpeedMps);
                if (lookahead > 0.0)
                {
                    RouteContext route = body.Route;
                    double target = body.RouteDistanceM + lookahead;
                    if (route.HasLaps || wrapRoad || target <= route.EndS)
                    {
                        ahead = route.Track.GradeAt(route.Locate(target, wrapRoad, out _));
                    }
                }
            }

            return TrainerInputs.FromRider(body.Dynamics, grade, ahead, 0.0, cadenceRpm);
        }

        private void UpdateTrainer(long tickMs)
        {
            if (state == RideState.Finished)
            {
                return;
            }

            TrainerCommand command = trainer.Update(tickMs / 1000.0, CurrentTrainerInputs());
            if (!command.IsNone)
            {
                commands.Enqueue(command);
                events |= RideEvents.TrainerCommand;
            }

            for (int i = 0; i < guests.Length; i++)
            {
                RideGuestRider guest = guests[i];
                TrainerCommand guestCommand = guest.Trainer.Update(tickMs / 1000.0, TrainerInputsFor(guest.Body, guest.Trainer, guest.CadenceRpm));
                if (!guestCommand.IsNone)
                {
                    guest.Commands.Enqueue(guestCommand);
                    events |= RideEvents.TrainerCommand;
                }
            }
        }

        /// <summary>Leaves the bike neutral at the end of the ride (TrainerController.ReleaseCommand), once.</summary>
        private void QueueRelease()
        {
            if (releaseQueued)
            {
                return;
            }

            releaseQueued = true;
            commands.Enqueue(trainer.ReleaseCommand(CurrentTrainerInputs()));
            for (int i = 0; i < guests.Length; i++)
            {
                RideGuestRider guest = guests[i];
                if (!guest.ReleaseQueued)
                {
                    guest.ReleaseQueued = true;
                    guest.Commands.Enqueue(guest.Trainer.ReleaseCommand(TrainerInputsFor(guest.Body, guest.Trainer, guest.CadenceRpm)));
                }
            }

            events |= RideEvents.TrainerCommand;
        }

        // ---- recorder (1 Hz) -------------------------------------------------------------------------------------------

        /// <summary>Starts the second of riding that the next sample will stand for, with the values at its start.</summary>
        private void OpenSample(long timeMs)
        {
            sampleOpen = true;
            sampleStartMs = timeMs;
            sampleDistanceM = player.Dynamics.DistanceM;
            sampleAltitudeM = player.Route.Track.ElevationAt(player.PositionS);
            sampleGradePercent = PhysicsGrade(player);
            sampleGearIndex = gearIndex;
            sampleGearRatio = gearRatio;
            sampleAccumS = 0.0;
            sampleEnergyJ = 0.0;
            sampleCadenceSum = 0.0;
            sampleSpeedSum = 0.0;
        }

        private void AccumulateSample(long tickMs)
        {
            if (!sampleOpen)
            {
                OpenSample(tickMs - StepMs);
            }

            sampleAccumS += StepS;
            sampleEnergyJ += player.PowerW * StepS;
            sampleCadenceSum += playerCadenceRpm * StepS;
            sampleSpeedSum += player.Dynamics.SpeedMps * StepS;
            if (sampleAccumS >= 1.0 - TimeEpsilonS)
            {
                EmitSample();
                OpenSample(tickMs);
            }
        }

        private void FlushSample()
        {
            if (sampleOpen && sampleAccumS > TimeEpsilonS)
            {
                EmitSample();
            }

            sampleOpen = false;
        }

        /// <summary>
        /// One second of riding into the recorder: power, cadence and speed averaged over the second, distance, altitude, grade and
        /// gear at its start, the latest heart rate; time stamped at its start on the ride clock (pauses leave gaps).
        /// </summary>
        private void EmitSample()
        {
            double span = sampleAccumS;
            sampleOpen = false;
            if (!recorder.IsRecording || !(span > 0.0))
            {
                return;
            }

            long second = (sampleStartMs - rideStartMs) / 1000;
            if (second <= lastSampleSecond)
            {
                second = lastSampleSecond + 1;
            }

            lastSampleSecond = second;
            int power = RoundWatts(sampleEnergyJ / span);
            int cadence = RoundWatts(sampleCadenceSum / span);
            var sample = new RideSample(
                startTimeUtc.AddSeconds(second),
                power,
                cadence,
                playerHeartRateBpm > 0 ? playerHeartRateBpm : (int?)null,
                sampleSpeedSum / span,
                sampleDistanceM,
                sampleAltitudeM,
                sampleGradePercent,
                sampleGearIndex >= 0 ? sampleGearIndex : (int?)null,
                sampleGearRatio > 0.0 ? sampleGearRatio : (double?)null);
            recorder.AddSample(sample);
            powerHistory.Add(power);
            events |= RideEvents.Sampled;
        }

        // ---- snapshots (10 Hz through the session host) ---------------------------------------------------------------

        private void Publish(long nowMs)
        {
            if (nowMs >= session.NextTickMs)
            {
                FillSnapshots();
            }

            if (session.Update())
            {
                events |= RideEvents.SnapshotsPublished;
            }
        }

        private void FillSnapshots()
        {
            RiderSnapshotFlags paused = state == RideState.Paused || state == RideState.AutoPaused ? RiderSnapshotFlags.Paused : RiderSnapshotFlags.None;
            RiderSnapshotFlags flags = paused;
            if (player.DraftSaving > 0.0)
            {
                flags |= RiderSnapshotFlags.Drafting;
            }

            if (isDemo)
            {
                flags |= RiderSnapshotFlags.Demo;
            }

            if (playerNoData)
            {
                flags |= RiderSnapshotFlags.NoData;
            }

            if (state == RideState.Finished)
            {
                flags |= RiderSnapshotFlags.Finished;
            }

            playerSource.Clear();
            playerSource.Add(new RiderSnapshot(
                player.Id,
                player.Route.Id,
                (float)player.PositionS,
                (float)player.LaneM,
                (float)player.Dynamics.SpeedMps,
                ToUInt16(playerPowerW),
                ToByte(playerCadenceRpm),
                ToByte(playerHeartRateBpm),
                ToByte(gearIndex),
                PlayerPose(),
                0,
                flags));

            if (guestSource != null)
            {
                guestSource.Clear();
                for (int i = 0; i < guests.Length; i++)
                {
                    RideGuestRider guest = guests[i];
                    RideBody body = guest.Body;
                    RiderSnapshotFlags guestFlags = paused;
                    if (body.DraftSaving > 0.0)
                    {
                        guestFlags |= RiderSnapshotFlags.Drafting;
                    }

                    if (guest.NoData)
                    {
                        guestFlags |= RiderSnapshotFlags.NoData;
                    }

                    if (body.Finished || state == RideState.Finished)
                    {
                        guestFlags |= RiderSnapshotFlags.Finished;
                    }

                    guestSource.Add(new RiderSnapshot(
                        body.Id,
                        body.Route.Id,
                        (float)body.PositionS,
                        (float)body.LaneM,
                        (float)body.Dynamics.SpeedMps,
                        ToUInt16(guest.PowerW),
                        ToByte(guest.CadenceRpm),
                        0,
                        ToByte(guest.GearIndex),
                        HumanPose(body, guest.PowerW, false),
                        0,
                        guestFlags));
                }
            }

            if (npcEnd > 1)
            {
                npcSource.Clear();
                for (int i = 1; i < npcEnd; i++)
                {
                    RideBody body = bodies[i];
                    RiderSnapshotFlags npcFlags = paused;
                    if (body.DraftSaving > 0.0)
                    {
                        npcFlags |= RiderSnapshotFlags.Drafting;
                    }

                    if (body.Finished)
                    {
                        npcFlags |= RiderSnapshotFlags.Finished;
                    }

                    bool pedalling = body.PowerW > PedallingPowerW;
                    double cadence = !pedalling ? 0.0 : (body.Tactic == RacerTactic.Sprint ? NpcSprintCadenceRpm : NpcPedallingCadenceRpm);
                    npcSource.Add(new RiderSnapshot(
                        body.Id,
                        body.Route.Id,
                        (float)body.PositionS,
                        (float)body.LaneM,
                        (float)body.Dynamics.SpeedMps,
                        ToUInt16(body.PowerW),
                        ToByte(cadence),
                        0,
                        0,
                        NpcPose(body, pedalling),
                        0,
                        npcFlags));
                }
            }

            if (ghostSource != null && ghostTrace != null)
            {
                GhostSample ghost = ghostTrace.Sample(movingTimeS);
                double s = ghostRoute.Locate(ghostStartRouteDistanceM + ghost.DistanceM, wrapRoad, out _);
                RiderSnapshotFlags ghostFlags = paused | (ghost.Finished ? RiderSnapshotFlags.Finished : RiderSnapshotFlags.None);
                ghostSource.Clear();
                ghostSource.Add(new RiderSnapshot(
                    ghostTrace.RiderId,
                    ghostRoute.Id,
                    (float)s,
                    (float)ghostLaneM,
                    (float)ghost.SpeedMps,
                    ToUInt16(ghost.PowerW),
                    ToByte(ghost.CadenceRpm),
                    ToByte(ghost.HeartRateBpm),
                    0,
                    ghost.PowerW > 0 || ghost.SpeedMps <= 0.5 ? RiderPose.Hoods : RiderPose.Coasting,
                    0,
                    ghostFlags));
            }
        }

        private RiderPose PlayerPose()
        {
            return HumanPose(player, playerPowerW, braking);
        }

        private static RiderPose HumanPose(RideBody body, double powerW, bool braking)
        {
            RiderDynamics dynamics = body.Dynamics;
            if (dynamics.InSupertuck)
            {
                return RiderPose.Supertuck;
            }

            if (braking && dynamics.SpeedMps > 0.1)
            {
                return RiderPose.Braking;
            }

            if (powerW <= PedallingPowerW && dynamics.SpeedMps > 0.5)
            {
                return RiderPose.Coasting;
            }

            RidingPosition position = dynamics.Setup.Position;
            return position == RidingPosition.RoadDrops || position == RidingPosition.TimeTrial ? RiderPose.Drops : RiderPose.Hoods;
        }

        private static RiderPose NpcPose(RideBody body, bool pedalling)
        {
            if (body.Dynamics.InSupertuck)
            {
                return RiderPose.Supertuck;
            }

            if (!pedalling && body.Dynamics.SpeedMps > 0.5)
            {
                return RiderPose.Coasting;
            }

            if (body.Tactic == RacerTactic.Sprint)
            {
                return RiderPose.Standing;
            }

            RidingPosition position = body.Dynamics.Setup.Position;
            return position == RidingPosition.TimeTrial ? RiderPose.Drops : RiderPose.Hoods;
        }

        private static ushort ToUInt16(double value)
        {
            if (!(value > 0.0))
            {
                return 0;
            }

            return value >= ushort.MaxValue ? ushort.MaxValue : (ushort)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        private static byte ToByte(double value)
        {
            if (!(value > 0.0))
            {
                return 0;
            }

            return value >= byte.MaxValue ? byte.MaxValue : (byte)Math.Round(value, MidpointRounding.AwayFromZero);
        }
    }
}

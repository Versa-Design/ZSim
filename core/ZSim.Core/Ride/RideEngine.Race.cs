#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Npc;
using ZSim.Core.Routes;

namespace ZSim.Core.Ride
{
    /// <summary>The player over a sprint or KOM line of a race: where it came and the points it earned.</summary>
    public readonly struct RaceLineResult
    {
        public RaceLineResult(string segmentName, SegmentType type, int place, int points)
        {
            SegmentName = segmentName;
            Type = type;
            Place = place;
            Points = points;
        }

        public string SegmentName { get; }

        /// <summary><see cref="SegmentType.Sprint"/> or <see cref="SegmentType.Kom"/>.</summary>
        public SegmentType Type { get; }

        /// <summary>1 for the first rider over the line.</summary>
        public int Place { get; }

        /// <summary>5-4-3-2-1 for the first five, 0 after them.</summary>
        public int Points { get; }
    }

    /// <summary>A jersey's holder: the rider with the most points of its kind (a tie goes to whoever scored first).</summary>
    public readonly struct RaceJersey
    {
        public RaceJersey(string name, string country, bool isPlayer, int points)
        {
            Name = name;
            Country = country;
            IsPlayer = isPlayer;
            Points = points;
        }

        public string Name { get; }

        /// <summary>Country of an NPC; empty for the player.</summary>
        public string Country { get; }

        public bool IsPlayer { get; }

        public int Points { get; }
    }

    /// <summary>The rider just ahead of or behind the player in a race, by race distance.</summary>
    public readonly struct RaceRival
    {
        public RaceRival(string name, double gapM, double gapS)
        {
            Name = name;
            GapM = gapM;
            GapS = gapS;
        }

        public string Name { get; }

        /// <summary>Distance between them, m (positive: the rival is ahead).</summary>
        public double GapM { get; }

        /// <summary>The gap at the player's speed (at least 1 m/s), s, signed like <see cref="GapM"/>.</summary>
        public double GapS { get; }
    }

    /// <summary>
    /// Races: sprint and KOM points (5-4-3-2-1 for the first five over each sprint or KOM line, every lap a new edition; the
    /// jersey to the most points, a tie to whoever scored first), and what the race card of the HUD reads: position, distance to
    /// go, the riders just ahead and behind.
    /// </summary>
    public sealed partial class RideEngine
    {
        /// <summary>Points for the first five over a sprint or KOM line.</summary>
        public static readonly int[] LinePoints = { 5, 4, 3, 2, 1 };

        private int[] sprintPoints = Array.Empty<int>();
        private int[] komPoints = Array.Empty<int>();
        private long[] firstSprintTick = Array.Empty<long>();
        private long[] firstKomTick = Array.Empty<long>();
        private readonly Dictionary<long, int> lineCrossings = new Dictionary<long, int>(64);
        private RaceLineResult lastPlayerLine;
        private int playerLines;
        private string raceCategory = string.Empty;

        /// <summary>Laps of a loop the ride's finish is set for (1 on a point-to-point road).</summary>
        public int Laps
        {
            get { return laps; }
        }

        /// <summary>The race's category letter ("A" to "E"); empty outside races.</summary>
        public string RaceCategoryId
        {
            get { return raceCategory; }
        }

        /// <summary>How many sprint and KOM lines the player has crossed in this race (the HUD shows each one once).</summary>
        public int PlayerRaceLines
        {
            get { return playerLines; }
        }

        /// <summary>The player's last sprint or KOM line (valid once <see cref="PlayerRaceLines"/> is above 0).</summary>
        public RaceLineResult LastPlayerRaceLine
        {
            get { return lastPlayerLine; }
        }

        /// <summary>The player's place among the racers: finishers by time first, then by race distance (1 is the leader).</summary>
        public int RacePosition
        {
            get
            {
                int position = 1;
                for (int i = 1; i < npcEnd; i++)
                {
                    if (RanksBefore(bodies[i], player))
                    {
                        position++;
                    }
                }

                return position;
            }
        }

        /// <summary>Riders in the race, the player included.</summary>
        public int RaceRiders
        {
            get { return mode == RideMode.Race ? npcEnd : 0; }
        }

        /// <summary>Distance from the player to the finish line, m (0 once over it; +infinity without a finish).</summary>
        public double RaceToGoM
        {
            get { return Math.Max(0.0, player.FinishRouteDistanceM - player.RouteDistanceM); }
        }

        /// <summary>
        /// The racer nearest ahead of (<paramref name="ahead"/> true) or behind the player by race distance, among those still
        /// racing on the player's route. False when there is none.
        /// </summary>
        public bool TryGetRaceRival(bool ahead, out RaceRival rival)
        {
            double mine = player.RouteDistanceM - player.StartLineRouteDistanceM;
            double best = double.PositiveInfinity;
            RideBody? found = null;
            for (int i = 1; i < npcEnd; i++)
            {
                RideBody body = bodies[i];
                if (body.Finished || body.Route != player.Route)
                {
                    continue;
                }

                double gap = body.RouteDistanceM - body.StartLineRouteDistanceM - mine;
                if ((ahead && gap > 0.0 && gap < best) || (!ahead && gap <= 0.0 && -gap < best))
                {
                    best = Math.Abs(gap);
                    found = body;
                }
            }

            if (found == null)
            {
                rival = default;
                return false;
            }

            double gapM = found.RouteDistanceM - found.StartLineRouteDistanceM - mine;
            rival = new RaceRival(found.Name, gapM, gapM / Math.Max(NearbyMinSpeedMps, player.Dynamics.SpeedMps));
            return true;
        }

        /// <summary>The holder of the sprint (<see cref="SegmentType.Sprint"/>) or KOM jersey; false until somebody scores.</summary>
        public bool TryGetJersey(SegmentType type, out RaceJersey jersey)
        {
            int[] points = type == SegmentType.Kom ? komPoints : sprintPoints;
            long[] first = type == SegmentType.Kom ? firstKomTick : firstSprintTick;
            int holder = -1;
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i] <= 0)
                {
                    continue;
                }

                if (holder < 0 || points[i] > points[holder] || (points[i] == points[holder] && first[i] < first[holder]))
                {
                    holder = i;
                }
            }

            if (holder < 0)
            {
                jersey = default;
                return false;
            }

            RideBody body = bodies[holder];
            jersey = new RaceJersey(body.Name, CountryOf(body), body.IsPlayer, points[holder]);
            return true;
        }

        /// <summary>Sprint points of a rider (body index), for the standings.</summary>
        private int SprintPointsOf(RideBody body)
        {
            return body.Index < sprintPoints.Length ? sprintPoints[body.Index] : 0;
        }

        private int KomPointsOf(RideBody body)
        {
            return body.Index < komPoints.Length ? komPoints[body.Index] : 0;
        }

        private static string CountryOf(RideBody body)
        {
            return body.Npc != null ? body.Npc.Personality.Country : string.Empty;
        }

        private void SetUpRace(RideSetup setup)
        {
            if (mode != RideMode.Race)
            {
                return;
            }

            raceCategory = setup.Npc.RaceCategory.ToString();
            sprintPoints = new int[bodies.Length];
            komPoints = new int[bodies.Length];
            firstSprintTick = new long[bodies.Length];
            firstKomTick = new long[bodies.Length];
        }

        /// <summary>After the riders moved: who crossed the end of a sprint or KOM segment in this tick, and its place.</summary>
        private void UpdateRaceLines(long tickMs)
        {
            if (sprintPoints.Length == 0 || state != RideState.Riding)
            {
                return;
            }

            for (int i = 0; i < npcEnd; i++)
            {
                RideBody body = bodies[i];
                RouteSegment[] segments = body.Route.TimedSegments;
                if (segments.Length == 0
                    || body.RouteDistanceM <= body.StartLineRouteDistanceM
                    || body.PrevRouteDistanceM > body.FinishRouteDistanceM)
                {
                    continue;
                }

                for (int k = 0; k < segments.Length; k++)
                {
                    RouteSegment segment = segments[k];
                    if (segment.Type != SegmentType.Sprint && segment.Type != SegmentType.Kom)
                    {
                        continue;
                    }

                    int edition = CrossingEdition(body, segment.EndS);
                    if (edition < 0)
                    {
                        continue;
                    }

                    long key = (k * 100000L) + edition;
                    lineCrossings.TryGetValue(key, out int before);
                    int place = before + 1;
                    lineCrossings[key] = place;
                    int points = place <= LinePoints.Length ? LinePoints[place - 1] : 0;
                    if (points > 0)
                    {
                        if (segment.Type == SegmentType.Kom)
                        {
                            if (komPoints[body.Index] == 0)
                            {
                                firstKomTick[body.Index] = tickMs;
                            }

                            komPoints[body.Index] += points;
                        }
                        else
                        {
                            if (sprintPoints[body.Index] == 0)
                            {
                                firstSprintTick[body.Index] = tickMs;
                            }

                            sprintPoints[body.Index] += points;
                        }
                    }

                    if (body.IsPlayer)
                    {
                        lastPlayerLine = new RaceLineResult(segment.Name, segment.Type, place, points);
                        playerLines++;
                        events |= RideEvents.RaceLine;
                    }
                }
            }
        }

        /// <summary>The lap whose line at <paramref name="endS"/> the rider crossed in this tick, or -1.</summary>
        private static int CrossingEdition(RideBody body, double endS)
        {
            if (body.LapIndex == body.PrevLapIndex)
            {
                return body.PrevPositionS < endS && body.PositionS >= endS ? body.LapIndex : -1;
            }

            if (body.LapIndex > body.PrevLapIndex)
            {
                if (body.PrevPositionS < endS)
                {
                    return body.PrevLapIndex;
                }

                return body.PositionS >= endS ? body.LapIndex : -1;
            }

            return -1;
        }
    }
}

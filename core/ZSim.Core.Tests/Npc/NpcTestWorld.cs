#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Npc;

namespace ZSim.Core.Tests.Npc
{
    /// <summary>A looping test route: grade as a function of the position on the loop, plus flagged segments.</summary>
    internal sealed class TestRoute
    {
        private readonly Func<double, double> _gradeAt;
        private readonly List<(double Start, double End, NpcSegmentFlags Flags)> _segments = new List<(double, double, NpcSegmentFlags)>();

        public TestRoute(double lengthM, Func<double, double> gradeAt)
        {
            LengthM = lengthM;
            _gradeAt = gradeAt;
        }

        public double LengthM { get; }

        /// <summary>Flat road, no segments.</summary>
        public static TestRoute Flat()
        {
            return new TestRoute(100000.0, _ => 0.0);
        }

        /// <summary>
        /// A 6 km loop: flat to 1500 m, a 1.2 km climb at 6 % (KOM), a 1.2 km descent at -6 %, flat again, with a
        /// sprint from 5200 to 5500 m.
        /// </summary>
        public static TestRoute HillyLoop()
        {
            var route = new TestRoute(6000.0, p => p >= 1500.0 && p < 2700.0 ? 6.0 : (p >= 2700.0 && p < 3900.0 ? -6.0 : 0.0));
            route.AddSegment(1500.0, 2700.0, NpcSegmentFlags.Kom);
            route.AddSegment(5200.0, 5500.0, NpcSegmentFlags.Sprint);
            return route;
        }

        public void AddSegment(double start, double end, NpcSegmentFlags flags)
        {
            _segments.Add((start, end, flags));
        }

        public double GradeAt(double s)
        {
            return _gradeAt(Position(s));
        }

        public void Describe(double s, out NpcSegmentFlags flags, out double remainingM, out double nextSprintM)
        {
            double p = Position(s);
            flags = NpcSegmentFlags.None;
            remainingM = 0.0;
            nextSprintM = double.PositiveInfinity;
            foreach ((double start, double end, NpcSegmentFlags segmentFlags) in _segments)
            {
                if (p >= start && p < end)
                {
                    flags |= segmentFlags;
                    remainingM = remainingM > 0.0 ? Math.Min(remainingM, end - p) : end - p;
                }

                if ((segmentFlags & (NpcSegmentFlags.Sprint | NpcSegmentFlags.Finish)) != 0)
                {
                    double ahead = start - p;
                    if (ahead <= 0.0)
                    {
                        ahead += LengthM;
                    }

                    nextSprintM = Math.Min(nextSprintM, ahead);
                }
            }

            if (double.IsPositiveInfinity(nextSprintM))
            {
                nextSprintM = 0.0;
            }
        }

        private double Position(double s)
        {
            double p = s % LengthM;
            return p < 0.0 ? p + LengthM : p;
        }
    }

    /// <summary>A rider in the test world: an NPC or a scripted player.</summary>
    internal sealed class WorldRider
    {
        public WorldRider(string id, double massKg, double cdA)
        {
            Id = id;
            MassKg = massKg;
            CdA = cdA;
        }

        public string Id { get; }

        public NpcRider? Npc { get; set; }

        public Func<double, double>? Script { get; set; }

        public bool IsPlayer { get; set; }

        public double MassKg { get; }

        public double CdA { get; }

        public double S { get; set; }

        public double Lane { get; set; }

        public double TargetLane { get; set; }

        public double Speed { get; set; }

        public double Power { get; set; }

        public double MaxPower { get; set; }

        public double EnergyJ { get; set; }

        public ulong PowerHash { get; set; } = 0xCBF29CE484222325UL;

        public NpcDecision LastDecision { get; set; }

        /// <summary>Position in the world's leader-first order, refreshed every step.</summary>
        public int OrderIndex { get; set; }
    }

    /// <summary>
    /// A small headless world for NPC tests: a simple power-speed model (gravity, rolling, aero with draft, a 1 m/s
    /// lateral speed), neighbour lists built like the ride engine will, and a 20 ms step. It stands in for the
    /// physics and route modules, which the NPC layer does not depend on.
    /// </summary>
    internal sealed class NpcTestWorld
    {
        public const double DtS = 0.02;
        private const double Gravity = 9.81;
        private const double AirDensity = 1.225;
        private const double NeighbourBehindM = 40.0;
        private const double NeighbourAheadM = 60.0;
        private const double LookAheadM = 250.0;
        private const int MaxNeighboursAhead = 8;
        private const int MaxNeighboursBehind = 4;

        private readonly List<WorldRider> _riders = new List<WorldRider>();
        private readonly List<WorldRider> _order = new List<WorldRider>();
        private readonly List<NpcNeighbour> _neighbours = new List<NpcNeighbour>();

        public NpcTestWorld(TestRoute route)
        {
            Route = route;
        }

        public TestRoute Route { get; }

        public double TimeS { get; private set; }

        public IReadOnlyList<WorldRider> Riders
        {
            get { return _riders; }
        }

        public WorldRider? Player { get; private set; }

        public static double CdAFor(double weightKg, double heightCm)
        {
            return 0.32 * Math.Pow(heightCm / 180.0, 0.725) * Math.Pow(weightKg / 75.0, 0.425);
        }

        public WorldRider AddNpc(NpcRider npc, double s, double lane)
        {
            var rider = new WorldRider(npc.Personality.Id, npc.Personality.WeightKg + 8.0, CdAFor(npc.Personality.WeightKg, npc.Personality.HeightCm))
            {
                Npc = npc,
                S = s,
                Lane = lane,
                TargetLane = lane,
            };
            Add(rider);
            return rider;
        }

        public WorldRider AddPlayer(string id, double weightKg, Func<double, double> powerAt, double s, double lane)
        {
            var rider = new WorldRider(id, weightKg + 8.0, CdAFor(weightKg, 178.0))
            {
                Script = powerAt,
                IsPlayer = true,
                S = s,
                Lane = lane,
                TargetLane = lane,
            };
            Player = rider;
            Add(rider);
            return rider;
        }

        public void Run(double seconds, Action<NpcTestWorld>? afterStep = null)
        {
            int steps = (int)Math.Round(seconds / DtS);
            for (int i = 0; i < steps; i++)
            {
                Step();
                afterStep?.Invoke(this);
            }
        }

        public void Step()
        {
            TimeS += DtS;
            SortByDistance();

            foreach (WorldRider rider in _riders)
            {
                if (rider.Npc != null)
                {
                    BuildNeighbours(rider);
                    Route.Describe(rider.S, out NpcSegmentFlags flags, out double remaining, out double nextSprint);
                    var context = new NpcContext
                    {
                        DeltaTimeS = DtS,
                        SpeedMps = rider.Speed,
                        DistanceM = rider.S,
                        LaneM = rider.Lane,
                        GradePercent = Route.GradeAt(rider.S),
                        Segment = flags,
                        SegmentRemainingM = remaining,
                        NextSprintDistanceM = nextSprint,
                        HasPlayer = Player != null,
                        PlayerGapM = Player != null ? Player.S - rider.S : 0.0,
                        Neighbours = _neighbours,
                    };
                    NpcDecision decision = rider.Npc.Tick(context);
                    rider.LastDecision = decision;
                    rider.Power = decision.TargetPowerW;
                    rider.TargetLane = decision.Lane.TargetLaneM;
                }
                else if (rider.Script != null)
                {
                    rider.Power = rider.Script(TimeS);
                }
            }

            for (int k = 0; k < _order.Count; k++)
            {
                Integrate(_order[k], k);
            }

            foreach (WorldRider rider in _riders)
            {
                rider.S += rider.Speed * DtS;
                double lateral = rider.TargetLane - rider.Lane;
                double maxMove = 1.0 * DtS;
                rider.Lane += Math.Max(-maxMove, Math.Min(maxMove, lateral));
                rider.MaxPower = Math.Max(rider.MaxPower, rider.Power);
                rider.EnergyJ += rider.Power * DtS;
                ulong hash = rider.PowerHash ^ (ulong)BitConverter.DoubleToInt64Bits(rider.Power);
                rider.PowerHash = hash * 0x00000100000001B3UL;
            }
        }

        private void Add(WorldRider rider)
        {
            _riders.Add(rider);
            _order.Add(rider);
        }

        private void SortByDistance()
        {
            // Insertion sort, leader first: the order barely changes between steps.
            for (int i = 1; i < _order.Count; i++)
            {
                WorldRider current = _order[i];
                int j = i - 1;
                while (j >= 0 && _order[j].S < current.S)
                {
                    _order[j + 1] = _order[j];
                    j--;
                }

                _order[j + 1] = current;
            }

            for (int k = 0; k < _order.Count; k++)
            {
                _order[k].OrderIndex = k;
            }
        }

        /// <summary>
        /// The nearest riders, as a ride engine's spatial query would give them: up to 8 ahead within 60 m and 4 behind
        /// within 40 m, plus the first rider ahead up to 250 m when nobody is within 60 m (for chases).
        /// </summary>
        private void BuildNeighbours(WorldRider self)
        {
            _neighbours.Clear();
            int index = self.OrderIndex;
            int ahead = 0;
            for (int k = index - 1; k >= 0 && ahead < MaxNeighboursAhead; k--)
            {
                WorldRider other = _order[k];
                double gap = other.S - self.S;
                if (gap > NeighbourAheadM)
                {
                    if (ahead == 0 && gap <= LookAheadM)
                    {
                        _neighbours.Add(new NpcNeighbour(gap, other.Lane - self.Lane, other.Speed, other.IsPlayer));
                    }

                    break;
                }

                _neighbours.Add(new NpcNeighbour(gap, other.Lane - self.Lane, other.Speed, other.IsPlayer));
                ahead++;
            }

            int behind = 0;
            for (int k = index + 1; k < _order.Count && behind < MaxNeighboursBehind; k++)
            {
                WorldRider other = _order[k];
                double gap = other.S - self.S;
                if (gap < -NeighbourBehindM)
                {
                    break;
                }

                _neighbours.Add(new NpcNeighbour(gap, other.Lane - self.Lane, other.Speed, other.IsPlayer));
                behind++;
            }
        }

        private void Integrate(WorldRider rider, int orderIndex)
        {
            double keep = 1.0;
            for (int k = orderIndex - 1; k >= 0; k--)
            {
                WorldRider ahead = _order[k];
                double gap = ahead.S - rider.S;
                if (gap > 8.0)
                {
                    break;
                }

                if (gap >= 0.6 && Math.Abs(ahead.Lane - rider.Lane) <= 0.8)
                {
                    double saving = 0.33 * Math.Max(0.0, Math.Min(1.0, 1.0 - ((gap - 0.6) / 7.4)));
                    keep *= 1.0 - saving;
                }
            }

            double draft = Math.Min(0.5, 1.0 - keep);
            double grade = Route.GradeAt(rider.S);
            double angle = Math.Atan(grade / 100.0);
            double m = rider.MassKg;
            double force = (m * Gravity * Math.Sin(angle))
                + (0.004 * m * Gravity * Math.Cos(angle))
                + (0.5 * AirDensity * rider.CdA * (1.0 - draft) * rider.Speed * Math.Abs(rider.Speed));
            double acceleration = ((0.975 * rider.Power / Math.Max(rider.Speed, 1.0)) - force) / m;
            acceleration = Math.Max(-3.0, Math.Min(3.0, acceleration));
            rider.Speed = Math.Max(0.0, rider.Speed + (acceleration * DtS));
        }
    }
}

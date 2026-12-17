#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Npc;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Npc
{
    [TestFixture]
    public class NpcBrainTests
    {
        [Test]
        public void ADraftSeekerTucksInBehindTheNearestWheelWithin10Metres()
        {
            var brain = new NpcBrain(Racer(draftSeeking: 1.0), new XorShiftRandom(3));
            var neighbours = new List<NpcNeighbour>
            {
                new NpcNeighbour(8.0, 0.0, 10.0, false),
                new NpcNeighbour(4.0, -1.2, 10.0, false),
                new NpcNeighbour(-3.0, 0.5, 10.0, false),
            };

            NpcDecision decision = brain.Tick(Context(neighbours, lane: 0.4));

            Assert.That(decision.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Draft));
            Assert.That(decision.Lane.TargetLaneM, Is.EqualTo(0.4 - 1.2).Within(1e-9), "the wheel 4 m ahead and 1.2 m to the side is nearer than the one 8 m ahead");
        }

        [Test]
        public void NoWheelWithin10MetresMeansNoDraftLane()
        {
            var brain = new NpcBrain(Racer(draftSeeking: 1.0), new XorShiftRandom(3));
            var neighbours = new List<NpcNeighbour> { new NpcNeighbour(12.0, 1.0, 10.0, false) };

            NpcDecision decision = brain.Tick(Context(neighbours, lane: 0.0));

            Assert.That(decision.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Hold));
            Assert.That(decision.Lane.TargetLaneM, Is.EqualTo(brain.HomeLaneM));
        }

        [Test]
        public void ARiderWhoDoesNotSeekTheDraftHoldsItsLaneOrOvertakes()
        {
            var brain = new NpcBrain(Racer(draftSeeking: 0.0), new XorShiftRandom(3));
            var beside = new List<NpcNeighbour> { new NpcNeighbour(6.0, 1.0, 10.0, false) };
            var blocking = new List<NpcNeighbour> { new NpcNeighbour(3.0, 0.2, 9.0, false) };

            NpcDecision free = brain.Tick(Context(beside, lane: 0.0, speed: 10.0));
            NpcDecision blocked = brain.Tick(Context(blocking, lane: 0.0, speed: 10.0));

            Assert.That(free.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Hold));
            Assert.That(blocked.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Overtake));
            Assert.That(Math.Abs(blocked.Lane.TargetLaneM - 0.2), Is.EqualTo(1.1).Within(1e-9), "passes 1.1 m beside the slower rider");
        }

        [Test]
        public void PacersNeverSeekTheDraft()
        {
            var brain = new NpcBrain(NpcCatalog.PacerFor(2.5), new XorShiftRandom(3));
            var neighbours = new List<NpcNeighbour> { new NpcNeighbour(5.0, 1.0, 10.0, false) };

            NpcDecision decision = brain.Tick(Context(neighbours, lane: 0.0));

            Assert.That(decision.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Hold));
            Assert.That(decision.Lane.TargetLaneM, Is.EqualTo(new NpcBrainTuning().HomeLaneMeanM), "pacers ride the mean lane, right of the centre line");
        }

        [Test]
        public void ADraftSeekerEndsUpOnTheWheelInTheWorld()
        {
            var world = new NpcTestWorld(TestRoute.Flat());
            WorldRider wheel = world.AddPlayer("wheel", 75.0, t => 200.0, s: 6.0, lane: 1.0);
            WorldRider seeker = world.AddNpc(new NpcRider(Racer(draftSeeking: 1.0, ftpWkg: 4.0, aggression: 0.2), new XorShiftRandom(11)), s: 0.0, lane: -1.0);
            world.Run(45.0);

            double minGap = double.MaxValue;
            double maxGap = double.MinValue;
            double laneError = 0.0;
            double minPower = double.MaxValue;
            double maxPower = double.MinValue;
            world.Run(60.0, w =>
            {
                double gap = wheel.S - seeker.S;
                minGap = Math.Min(minGap, gap);
                maxGap = Math.Max(maxGap, gap);
                laneError = Math.Max(laneError, Math.Abs(wheel.Lane - seeker.Lane));
                minPower = Math.Min(minPower, seeker.Power);
                maxPower = Math.Max(maxPower, seeker.Power);
            });

            Assert.Multiple(() =>
            {
                Assert.That(seeker.LastDecision.Lane.Kind, Is.EqualTo(NpcLaneIntentKind.Draft));
                Assert.That(laneError, Is.LessThan(0.1), "in line with the wheel");
                Assert.That(minGap, Is.GreaterThan(0.8), "about a metre behind, never overlapping");
                Assert.That(maxGap, Is.LessThan(1.3));
                Assert.That(maxPower - minPower, Is.LessThan(10.0), "holding a steady wheel takes a steady effort (no hunting)");
                Assert.That(seeker.Power, Is.LessThan(0.8 * 200.0), "the draft makes it cheaper than the wheel's 200 W");
            });
        }

        [Test]
        public void TheRubberBandEasesOrPushesWithThePlayerGap()
        {
            NpcPersonality carmen = NpcCatalog.PacerFor(2.5);

            double Desired(double playerGap)
            {
                var brain = new NpcBrain(carmen, new XorShiftRandom(1), new NpcBrainTuning { NoiseAmplitude = 0.0 });
                NpcContext context = Context(null, lane: 0.0);
                context.HasPlayer = true;
                context.PlayerGapM = playerGap;
                return brain.Tick(context).DesiredPowerW;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Desired(0.0), Is.EqualTo(145.0).Within(1e-9), "inside the comfort zone: the target");
                Assert.That(Desired(-19.0), Is.EqualTo(145.0).Within(1e-9));
                Assert.That(Desired(-35.0), Is.EqualTo(145.0 * (1.0 - (0.9 * 0.75))).Within(1e-9), "player 35 m behind a 40 m band: ease");
                Assert.That(Desired(-80.0), Is.EqualTo(145.0 * 0.1).Within(1e-9), "beyond the band: nearly stop");
                Assert.That(Desired(30.0), Is.EqualTo(145.0 * 1.25).Within(1e-9), "player 30 m ahead: push");
            });
        }

        [Test]
        public void AnEmptyWPrimeHoldsPowerAtCriticalPowerWhateverTheBehaviourWants()
        {
            NpcPersonality sprinter = Racer(draftSeeking: 0.5, sprinter: 1.0, aggression: 1.0);
            var brain = new NpcBrain(sprinter, new XorShiftRandom(8));
            NpcContext context = Context(null, lane: 0.0, speed: 12.0);
            context.Segment = NpcSegmentFlags.Finish;
            context.SegmentRemainingM = 100.0;
            context.WPrimeBalanceJ = 0.0;

            double max = 0.0;
            for (int i = 0; i < 500; i++)
            {
                max = Math.Max(max, brain.Tick(context).TargetPowerW);
            }

            Assert.That(max, Is.LessThanOrEqualTo(sprinter.CriticalPowerW + 1e-9));
        }

        [Test]
        public void SprintersLaunchAtADistanceSetByAggression()
        {
            NpcPersonality bold = Racer(draftSeeking: 0.5, sprinter: 0.9, aggression: 0.8);
            var brain = new NpcBrain(bold, new XorShiftRandom(4));
            NpcContext context = Context(null, lane: 0.0, speed: 12.0);
            context.WPrimeBalanceJ = bold.WPrimeJ;
            brain.Tick(context);

            context.Segment = NpcSegmentFlags.Finish;
            context.SegmentRemainingM = 360.0;
            NpcDecision early = brain.Tick(context);
            context.SegmentRemainingM = 340.0;
            NpcDecision launched = brain.Tick(context);

            Assert.Multiple(() =>
            {
                Assert.That(brain.SprintLaunchDistanceM, Is.EqualTo(150.0 + (250.0 * 0.8)).Within(1e-9));
                Assert.That(early.Tactic, Is.EqualTo(RacerTactic.SitIn));
                Assert.That(launched.Tactic, Is.EqualTo(RacerTactic.Sprint));
                Assert.That(launched.DesiredPowerW, Is.EqualTo(bold.PeakPowerW * (0.85 + (0.15 * 0.9))).Within(1e-9));
            });
        }

        [Test]
        public void AggressiveClimbersAttackMoreOnGradientsAndEveryAttackEnds()
        {
            int Attacks(double aggression, out int unfinished)
            {
                int attacks = 0;
                unfinished = 0;
                for (int rider = 0; rider < 12; rider++)
                {
                    var npc = new NpcRider(Racer(draftSeeking: 0.5, climber: 0.8, aggression: aggression), XorShiftRandom.ForStream(99, (ulong)rider));
                    NpcContext context = Context(null, lane: 0.0, speed: 4.0);
                    context.GradePercent = 8.0;
                    context.Segment = NpcSegmentFlags.Kom;
                    context.SegmentRemainingM = 5000.0;
                    RacerTactic previous = RacerTactic.SitIn;
                    for (int tick = 0; tick < 30000; tick++)
                    {
                        RacerTactic tactic = npc.Tick(context).Tactic;
                        if (tactic == RacerTactic.Attack && previous != RacerTactic.Attack)
                        {
                            attacks++;
                        }

                        previous = tactic;
                    }

                    if (previous == RacerTactic.Attack)
                    {
                        unfinished++;
                    }
                }

                return attacks;
            }

            int bold = Attacks(0.9, out int boldUnfinished);
            int timid = Attacks(0.1, out _);

            Assert.That(bold, Is.GreaterThan(timid * 2), "aggression drives attacks on gradients");
            Assert.That(bold, Is.GreaterThan(5));
            Assert.That(boldUnfinished, Is.LessThanOrEqualTo(3), "attacks end by plan or by fatigue");
        }

        [Test]
        public void EveryoneEasesOnDescents()
        {
            NpcPersonality companion = new NpcPersonality("c", "C", "ES", "k", NpcBikeType.Road, 3.0, 70, 175, 18, NpcTraits.Neutral, NpcRole.Companion);

            double Mean(double grade)
            {
                var brain = new NpcBrain(companion, new XorShiftRandom(2));
                NpcContext context = Context(null, lane: 0.0, speed: 10.0);
                context.GradePercent = grade;
                context.WPrimeBalanceJ = companion.WPrimeJ;
                return Ticks(brain, context, 3000).Skip(1000).Average();
            }

            double flat = Mean(0.0);
            Assert.That(Mean(-4.0), Is.LessThan(flat * 0.7));
            Assert.That(Mean(-10.0), Is.LessThan(flat * 0.2));
            Assert.That(Mean(6.0), Is.GreaterThan(flat));
        }

        [Test]
        public void SteadinessScalesThePowerNoise()
        {
            double Spread(double steadiness)
            {
                var traits = new NpcTraits(steadiness, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);
                var traffic = new NpcPersonality("t", "T", "ES", "k", NpcBikeType.Road, 3.0, 70, 175, 18, traits, NpcRole.Traffic);
                var brain = new NpcBrain(traffic, new XorShiftRandom(21));
                NpcContext context = Context(null, lane: 0.0, speed: 9.0);
                context.WPrimeBalanceJ = traffic.WPrimeJ;
                double[] powers = Ticks(brain, context, 30000).Skip(500).ToArray();
                double mean = powers.Average();
                return Math.Sqrt(powers.Select(p => (p - mean) * (p - mean)).Average()) / mean;
            }

            double erratic = Spread(0.0);
            double steady = Spread(0.9);
            Assert.That(erratic, Is.GreaterThan(0.02));
            Assert.That(steady, Is.LessThan(erratic / 5.0));
        }

        internal static NpcPersonality Racer(double draftSeeking, double ftpWkg = 3.5, double sprinter = 0.5, double aggression = 0.5, double climber = 0.5)
        {
            var traits = new NpcTraits(0.7, aggression, draftSeeking, climber, sprinter, 0.3, 0.6);
            return new NpcPersonality("racer_test", "Test R.", "ES", "zycle_red", NpcBikeType.Road, ftpWkg, 70.0, 176.0, 20.0, traits, NpcRole.Racer);
        }

        /// <summary>Runs the brain for <paramref name="count"/> ticks, eagerly (LINQ may skip a lazy selector's calls).</summary>
        private static double[] Ticks(NpcBrain brain, NpcContext context, int count)
        {
            double[] powers = new double[count];
            for (int i = 0; i < count; i++)
            {
                powers[i] = brain.Tick(context).TargetPowerW;
            }

            return powers;
        }

        private static NpcContext Context(IReadOnlyList<NpcNeighbour>? neighbours, double lane, double speed = 10.0)
        {
            return new NpcContext
            {
                DeltaTimeS = 0.02,
                SpeedMps = speed,
                DistanceM = 1000.0,
                LaneM = lane,
                WPrimeBalanceJ = 20000.0,
                Neighbours = neighbours,
            };
        }
    }
}

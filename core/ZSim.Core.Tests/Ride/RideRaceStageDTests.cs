#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Npc;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// Races: fixed W/kg category bands, the player in the middle of the pen, sprint and KOM points and jerseys,
    /// the race card's queries, the race in summary.json (schema 3), boosts with the field, results that follow FTP.
    /// </summary>
    [TestFixture]
    public class RideRaceStageDTests
    {
        private static RouteTrack SprintLoop()
        {
            // A 1.2 km loop: a sprint ending at 600 m and a KOM line (flat, but a KOM by type) ending at 1000 m.
            return HeadlessRide.FlatLoop(1200.0, "sprint_loop", new[]
            {
                new RouteSegment("sprint_a", SegmentType.Sprint, 400.0, 600.0, "Sprint A"),
                new RouteSegment("kom_b", SegmentType.Kom, 800.0, 1000.0, "KOM B"),
            });
        }

        private static RideSetup Race(RouteTrack route, int field, ulong seed, RaceCategory category = RaceCategory.C)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, route, ftpW: 250.0, seed: seed);
            setup.Npc.RaceFieldSize = field;
            setup.Npc.RaceCategory = category;
            return setup;
        }

        [TestCase(RaceCategory.A)]
        [TestCase(RaceCategory.B)]
        [TestCase(RaceCategory.C)]
        [TestCase(RaceCategory.D)]
        [TestCase(RaceCategory.E)]
        public void ARaceFieldIsInTheCategorysFixedBandWhateverThePlayersLevel(RaceCategory category)
        {
            RaceCategoryBand band = RaceFieldGenerator.WkgBandFor(category);
            foreach (double playerWkg in new[] { 2.0, 3.3, 4.5 })
            {
                IReadOnlyList<NpcPersonality> field = RaceFieldGenerator.Generate(new RaceFieldOptions { Category = category, ReferenceFtpWkg = playerWkg, RiderCount = 60, Seed = 5, FixedBands = true });
                Assert.That(field.Min(p => p.FtpWkg), Is.GreaterThanOrEqualTo(band.MinFactor - 1e-12), category + " at " + playerWkg);
                Assert.That(field.Max(p => p.FtpWkg), Is.LessThanOrEqualTo(band.MaxFactor + 1e-12), category + " at " + playerWkg);
            }
        }

        [Test]
        public void TheSuggestedCategoryIsTheBandHoldingTheRidersWkg()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RaceFieldGenerator.CategoryFor(4.6), Is.EqualTo(RaceCategory.A));
                Assert.That(RaceFieldGenerator.CategoryFor(4.0), Is.EqualTo(RaceCategory.A));
                Assert.That(RaceFieldGenerator.CategoryFor(3.33), Is.EqualTo(RaceCategory.B));
                Assert.That(RaceFieldGenerator.CategoryFor(2.5), Is.EqualTo(RaceCategory.C));
                Assert.That(RaceFieldGenerator.CategoryFor(2.2), Is.EqualTo(RaceCategory.D));
                Assert.That(RaceFieldGenerator.CategoryFor(1.4), Is.EqualTo(RaceCategory.E));
            });
        }

        [Test]
        public void ThePlayerStartsInTheMiddleOfThePenBehindTheSharedStartLine()
        {
            var ride = new HeadlessRide(Race(HeadlessRide.FlatRoute(5000.0), 40, 3), new SteadyPowerProfile(200.0));
            double player = ride.Engine.Player.RouteDistanceM;
            int ahead = ride.Engine.Npcs.Count(n => n.RouteDistanceM > player + 0.1);
            int behind = ride.Engine.Npcs.Count(n => n.RouteDistanceM < player - 0.1);
            double line = ride.Engine.Npcs.Max(n => n.RouteDistanceM);

            Assert.Multiple(() =>
            {
                Assert.That(ahead, Is.InRange(15, 25), "about half the field in front");
                Assert.That(behind, Is.InRange(15, 25), "about half behind");
                Assert.That(ride.Engine.RaceToGoM, Is.EqualTo(5000.0 - player).Within(1e-6), "a point-to-point race ends at the road's end");
                Assert.That(line - player, Is.EqualTo(RideEngine.PenRowSpacingM * 5).Within(1e-6), "five rows behind the line");
            });

            RideResult result = ride.RunToFinish(900.0);
            Assert.That(result.RaceStandings.Single(s => s.IsPlayer).RaceDistanceM, Is.EqualTo(5000.0 - line).Within(5.0), "race distance counts from the shared line");
        }

        [Test]
        public void TheFirstFiveOverEachLineScore54321AndTheJerseysGoToTheMostPoints()
        {
            RideSetup setup = Race(SprintLoop(), 30, 8);
            setup.Laps = 3;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0));
            int lineEvents = 0;
            var places = new List<RaceLineResult>();
            for (int i = 0; i < 900 * 50 && ride.Engine.State != RideState.Finished; i++)
            {
                if ((ride.Step().Events & RideEvents.RaceLine) != 0)
                {
                    lineEvents++;
                    places.Add(ride.Engine.LastPlayerRaceLine);
                }
            }

            IReadOnlyList<RaceStanding> standings = ride.Engine.RaceStandings;
            int sprintTotal = standings.Sum(s => s.SprintPoints);
            int komTotal = standings.Sum(s => s.KomPoints);
            Assert.That(ride.Engine.TryGetJersey(SegmentType.Sprint, out RaceJersey sprint), Is.True);
            Assert.That(ride.Engine.TryGetJersey(SegmentType.Kom, out RaceJersey kom), Is.True);
            TestContext.Out.WriteLine("sprint " + sprint.Name + " " + sprint.Points + ", KOM " + kom.Name + " " + kom.Points);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Finished));
                Assert.That(lineEvents, Is.EqualTo(6), "the player crossed 2 lines on each of 3 laps");
                Assert.That(ride.Engine.PlayerRaceLines, Is.EqualTo(6));
                Assert.That(places.All(p => p.Place >= 1 && p.Points == (p.Place <= 5 ? 6 - p.Place : 0)), Is.True);
                Assert.That(places.Count(p => p.Type == SegmentType.Kom), Is.EqualTo(3));
                Assert.That(sprintTotal, Is.InRange(15 * 2, 15 * 3), "15 points per edition; the last may be after the player's finish");
                Assert.That(komTotal, Is.InRange(15 * 2, 15 * 3));
                Assert.That(sprint.Points, Is.EqualTo(standings.Max(s => s.SprintPoints)));
                Assert.That(kom.Points, Is.EqualTo(standings.Max(s => s.KomPoints)));
            });
        }

        [Test]
        public void TheRaceCardKnowsThePositionTheRivalsAndTheDistanceToGo()
        {
            var ride = new HeadlessRide(Race(HeadlessRide.FlatRoute(8000.0), 30, 12), new SteadyPowerProfile(230.0));
            ride.Run(120.0);
            RideEngine engine = ride.Engine;
            IReadOnlyList<RaceStanding> standings = engine.RaceStandings;
            int position = standings.Single(s => s.IsPlayer).Position;
            double mine = standings.Single(s => s.IsPlayer).RaceDistanceM;

            Assert.Multiple(() =>
            {
                Assert.That(engine.RacePosition, Is.EqualTo(position));
                Assert.That(engine.RaceRiders, Is.EqualTo(31));
                Assert.That(engine.RaceToGoM, Is.EqualTo(8000.0 - engine.Player.RouteDistanceM).Within(1e-6));
                if (engine.TryGetRaceRival(true, out RaceRival ahead))
                {
                    double next = standings.Where(s => !s.HasFinished && s.RaceDistanceM > mine).Min(s => s.RaceDistanceM);
                    Assert.That(ahead.GapM, Is.EqualTo(next - mine).Within(1e-6));
                    Assert.That(ahead.GapS, Is.GreaterThan(0.0));
                }

                if (engine.TryGetRaceRival(false, out RaceRival behind))
                {
                    Assert.That(behind.GapM, Is.LessThanOrEqualTo(0.0));
                }
            });
        }

        [Test]
        public void TheRaceIsInSummaryJsonAndReadsBack()
        {
            RideSetup setup = Race(SprintLoop(), 20, 4);
            setup.Laps = 2;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            RideResult result = ride.RunToFinish(900.0);
            RideSummaryDto summary = result.Summary!;
            RideSummaryDto? back = RideSummaryReader.Parse(RideSummaryJson.Write(summary));

            Assert.Multiple(() =>
            {
                Assert.That(summary.SchemaVersion, Is.EqualTo(3));
                Assert.That(summary.Race, Is.Not.Null);
                Assert.That(back, Is.Not.Null);
                Assert.That(back!.Race, Is.Not.Null);
                Assert.That(back.Race!.Category, Is.EqualTo("C"));
                Assert.That(back.Race.Riders, Is.EqualTo(21));
                Assert.That(back.Race.Position, Is.EqualTo(result.RaceStandings.Single(s => s.IsPlayer).Position));
                Assert.That(back.Race.Standings, Has.Count.EqualTo(21));
                Assert.That(back.Race.Standings.Count(s => s.IsPlayer), Is.EqualTo(1));
                Assert.That(back.Race.Standings.Select(s => s.Position), Is.EqualTo(Enumerable.Range(1, 21)));
                Assert.That(back.Race.Standings.Where(s => !s.IsPlayer).All(s => s.Name.Length > 0 && s.Country.Length == 2), Is.True);
                Assert.That(back.Race.SprintJersey, Is.Not.Null);
                Assert.That(back.Race.SprintJersey!.Points, Is.EqualTo(summary.Race!.SprintJersey!.Points));
                Assert.That(back.Race.Standings.Where(s => s.Finished).All(s => s.TimeS.HasValue && s.GapS.HasValue), Is.True);
            });

            // A file without a race (schema 2) still reads, without one.
            RideSummaryDto? plain = RideSummaryReader.Parse(RideSummaryJson.Write(new RideSummaryDto { SchemaVersion = 2 }));
            Assert.That(plain?.Race, Is.Null);
        }

        [Test]
        public void WithBoostsTheFieldPicksUpAndUsesBoostsAndATickAllocatesNothing()
        {
            RideSetup setup = Race(HeadlessRide.FlatRoute(20000.0), 40, 9);
            setup.Boosts = new BoostConfig();
            Assert.That(() => setup.Validate(), Throws.Nothing, "boosts are allowed in a race");
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(240.0), new HeadlessRideOptions { KeepCommandLog = false });
            int started = 0;
            for (int i = 0; i < 300 * 50; i++)
            {
                if ((ride.Step().Events & RideEvents.BoostStarted) != 0)
                {
                    started++;
                }
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30 * 50; i++)
            {
                ride.Step();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.BoostsEnabled, Is.True);
                Assert.That(started, Is.GreaterThan(3), "NPCs of the field started boosts");
                Assert.That(allocated, Is.EqualTo(0), "no per-step allocation");
            });
        }

        [Test]
        public void OnAClimbTheFinishingOrderFollowsTheFieldsFtp()
        {
            var correlations = new List<double>();
            // Ten seeds: one race's order moves a lot with small changes at the start (0.14 to 0.75 per seed). Mean over 20
            // seeds: 0.615 with the old symmetric lanes, 0.555 since riders keep right (a narrower band).
            foreach (ulong seed in new ulong[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 })
            {
                RideSetup setup = Race(HeadlessRide.ClimbRoute(6.0, 3000.0), 30, seed, RaceCategory.B);
                var ride = new HeadlessRide(setup, new SteadyPowerProfile(120.0), new HeadlessRideOptions { KeepCommandLog = false });
                ride.Run(1500.0, r => r.Engine.Npcs.All(n => n.HasFinished));
                List<RideNpc> npcs = ride.Engine.Npcs.ToList();
                double[] arrival = npcs.Select(n => n.HasFinished ? n.FinishTimeS : 1e9 - n.RouteDistanceM).ToArray();
                double[] wkg = npcs.Select(n => -n.Personality.FtpWkg).ToArray();
                correlations.Add(Spearman(arrival, wkg));
            }

            TestContext.Out.WriteLine("Spearman (finish order vs FTP W/kg) per seed: " + string.Join(", ", correlations.Select(c => c.ToString("0.00"))));
            Assert.That(correlations.Average(), Is.GreaterThan(0.45), "the stronger riders finish first on a climb");
        }

        private static double Spearman(double[] a, double[] b)
        {
            double[] ra = Ranks(a);
            double[] rb = Ranks(b);
            double ma = ra.Average();
            double mb = rb.Average();
            double cov = 0.0;
            double va = 0.0;
            double vb = 0.0;
            for (int i = 0; i < ra.Length; i++)
            {
                cov += (ra[i] - ma) * (rb[i] - mb);
                va += (ra[i] - ma) * (ra[i] - ma);
                vb += (rb[i] - mb) * (rb[i] - mb);
            }

            return cov / Math.Sqrt(va * vb);
        }

        private static double[] Ranks(double[] values)
        {
            int[] order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
            var ranks = new double[values.Length];
            for (int r = 0; r < order.Length; r++)
            {
                ranks[order[r]] = r;
            }

            return ranks;
        }
    }
}

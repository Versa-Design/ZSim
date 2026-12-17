#nullable enable
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Junctions in a free ride: prompt 150 m ahead, the rider's turn, or the default.</summary>
    [TestFixture]
    public class RideJunctionTests
    {
        private const double JunctionS = 300.0;

        private static HeadlessRide Ride(string defaultChoice, bool withCatalog = true)
        {
            var junction = new RouteJunction(JunctionS, new[] { new RouteBranch("side_road", 0) }, defaultChoice);
            RouteTrack main = RideTestSupport.Straight("main_road", 2000.0, junctions: new[] { junction });
            RouteTrack side = RideTestSupport.Straight("side_road", 1500.0, gradePercent: 3.0);
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, main);
            if (withCatalog)
            {
                setup.Routes = new RouteCatalog(new[] { main, side });
            }

            return new HeadlessRide(setup, new SteadyPowerProfile(220.0));
        }

        private static void PassTheJunction(HeadlessRide ride)
        {
            RideTestSupport.RunUntil(ride, r => r.Engine.HasPassedJunction, 120.0);
            ride.Run(5.0);
        }

        [Test]
        public void TheDefaultContinuesWhenTheRiderMakesNoChoice()
        {
            HeadlessRide ride = Ride(RouteJunction.ContinueId);
            PassTheJunction(ride);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("main_road"));
                Assert.That(ride.Engine.LastJunctionResolution.Continues, Is.True);
                Assert.That(ride.Engine.LastJunctionResolution.UsedDefault, Is.True);
                Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(JunctionS));
            });
        }

        [Test]
        public void AnExplicitChoiceTakesTheBranch()
        {
            HeadlessRide ride = Ride(RouteJunction.ContinueId);
            ride.Engine.ChooseJunction("side_road");
            bool routeChanged = false;
            RideTestSupport.RunUntil(
                ride,
                r =>
                {
                    routeChanged |= r.Engine.CurrentRoute.Id == "side_road";
                    return r.Engine.HasPassedJunction;
                },
                120.0);
            double justAfter = ride.Engine.Player.PositionS;
            double distanceAtJunction = ride.Engine.Player.DistanceM;
            ride.Run(5.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("side_road"));
                Assert.That(ride.Engine.LastJunctionResolution.Continues, Is.False);
                Assert.That(ride.Engine.LastJunctionResolution.UsedDefault, Is.False);
                Assert.That(justAfter, Is.LessThan(1.0), "placed at the start of the branch with the overshoot of the tick");
                Assert.That(distanceAtJunction, Is.EqualTo(JunctionS).Within(1.0), "the distance ridden carries on");
                Assert.That(ride.Engine.Player.GradePercent, Is.EqualTo(3.0).Within(1e-9), "the branch's own road");
                Assert.That(ride.Engine.Player.LaneM, Is.LessThan(0.0), "steering for the branch's lane 0, the left one");
                Assert.That(ride.Engine.PendingJunctionChoice, Is.Null, "a choice is used once");
                Assert.That(ride.Engine.Session.LastTickSnapshots[0].RouteId, Is.EqualTo("side_road"));
            });
        }

        [Test]
        public void ATurnInputAppliesToTheNextJunction()
        {
            HeadlessRide ride = Ride(RouteJunction.ContinueId);
            ride.Controls = new RideControlInputs { TurnChoice = "side_road" };
            ride.Step();
            ride.Controls = default;
            PassTheJunction(ride);

            Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("side_road"));
        }

        [Test]
        public void AJunctionWhoseDefaultIsTheBranchTakesItWithoutAChoice()
        {
            HeadlessRide ride = Ride("side_road");
            PassTheJunction(ride);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("side_road"));
                Assert.That(ride.Engine.LastJunctionResolution.UsedDefault, Is.True);
            });
        }

        [Test]
        public void AChoiceForARouteThatIsNotLoadedKeepsTheRiderOnTheRoad()
        {
            HeadlessRide ride = Ride(RouteJunction.ContinueId, withCatalog: false);
            ride.Engine.ChooseJunction("side_road");
            PassTheJunction(ride);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("main_road"));
                Assert.That(ride.Engine.JunctionTargetMissing, Is.True);
            });
        }

        [Test]
        public void TheRiderIsPromptedOnce150MetresBeforeTheJunction()
        {
            HeadlessRide ride = Ride(RouteJunction.ContinueId);
            double promptedAt = double.NaN;
            int prompts = 0;
            for (int i = 0; i < 120 * 50 && !ride.Engine.HasPassedJunction; i++)
            {
                if (ride.Step().Has(RideEvents.JunctionAhead))
                {
                    prompts++;
                    promptedAt = ride.Engine.Player.PositionS;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(prompts, Is.EqualTo(1));
                Assert.That(promptedAt, Is.EqualTo(JunctionS - RouteJunction.PromptDistanceM).Within(1.0));
            });
        }

        [Test]
        public void ABranchWithAnEntryPointJoinsTheTargetPartWayAlong()
        {
            var junction = new RouteJunction(JunctionS, new[] { new RouteBranch("side_road", 1, 500.0, RouteTurn.Right, "Side") });
            RouteTrack main = RideTestSupport.Straight("main_road", 2000.0, junctions: new[] { junction });
            RouteTrack side = RideTestSupport.Straight("side_road", 1500.0);
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, main);
            setup.Routes = new RouteCatalog(new[] { main, side });
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(220.0));
            ride.Engine.ChooseJunction("side_road");
            RideTestSupport.RunUntil(ride, r => r.Engine.HasPassedJunction, 120.0);
            double joinedAt = ride.Engine.Player.PositionS;
            double distanceAtJunction = ride.Engine.Player.DistanceM;
            ride.Run(5.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("side_road"));
                Assert.That(ride.Engine.LastJunctionResolution.ToS, Is.EqualTo(500.0));
                Assert.That(joinedAt, Is.InRange(500.0, 501.0), "joined at toS plus the overshoot of the tick");
                Assert.That(distanceAtJunction, Is.EqualTo(JunctionS).Within(1.0), "the distance ridden carries on");
                Assert.That(ride.Engine.Player.LaneM, Is.GreaterThan(0.0), "steering for the branch's lane 1, the right one");
            });
        }

        [Test]
        public void AJunctionAtTheVeryEndOfAPointToPointRoadIsTakenInsteadOfFinishing()
        {
            RouteTrack side = RideTestSupport.Straight("side_road", 1500.0);
            RouteTrack probe = RideTestSupport.Straight("link_road", 600.0);
            var junction = new RouteJunction(probe.LastS, new[] { new RouteBranch("side_road", 0) }, "side_road");
            RouteTrack link = RideTestSupport.Straight("link_road", 600.0, junctions: new[] { junction });
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, link);
            setup.Routes = new RouteCatalog(new[] { link, side });
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(220.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.HasPassedJunction, 120.0);
            ride.Run(5.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("side_road"));
                Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "the end of the link is not the end of the ride");
                Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(10.0));
            });
        }

        [Test]
        public void TheEndOfAPointToPointRoadWithoutAJunctionStillFinishesTheRide()
        {
            RouteTrack road = RideTestSupport.Straight("short_road", 400.0);
            var ride = new HeadlessRide(RideTestSupport.Setup(RideMode.FreeRide, road), new SteadyPowerProfile(220.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.State == RideState.Finished, 120.0);

            Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("short_road"));
        }

        [Test]
        public void ASegmentInARoadNetworkWorldHasOneBestForTheWholeWorld()
        {
            RouteTrack straight = RideTestSupport.Straight("w1_test_road", 1500.0);
            var segments = new[]
            {
                new RouteSegment("sprint_test", SegmentType.Sprint, 200.0, 400.0, "Test Sprint"),
                new RouteSegment("sprint_test#2", SegmentType.Sprint, 800.0, 1000.0, "Test Sprint"),
            };
            var road = new RouteTrack("w1_test_road", "Test road", "w1", 1, RouteDirection.Forward, straight.Samples, segments: segments, spawns: new[] { 0.0 });
            var bests = new PersonalBestStore();
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, road);
            setup.PersonalBests = bests;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(220.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.Player.PositionS > 1100.0, 300.0);

            Assert.Multiple(() =>
            {
                Assert.That(bests.Entries.Select(e => e.Key), Is.EquivalentTo(new[] { PersonalBestStore.WorldSegmentKey("w1", "sprint_test") }));
                Assert.That(bests.TryGetSegmentBest("w1_test_road", "sprint_test", out _), Is.False, "not kept per route");
            });
        }

        [Test]
        public void TheFixtureLoopJunctionContinuesByDefaultWithoutItsBranchRoute()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, RideTestSupport.FixtureLoop());
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.HasPassedJunction, 300.0);

            Assert.Multiple(() =>
            {
                Assert.That(ride.Engine.LastJunctionResolution.Continues, Is.True);
                Assert.That(ride.Engine.CurrentRoute.Id, Is.EqualTo("fixture_coast_loop"));
            });
        }
    }
}

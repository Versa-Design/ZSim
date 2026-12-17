#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Physics;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The test tools' jump: <see cref="RideEngine.MovePlayer"/> and the test ride it makes.</summary>
    [TestFixture]
    public sealed class RideJumpTests
    {
        /// <summary>1 km flat, then 2 km at 8 %.</summary>
        private static RouteTrack FlatThenClimb()
        {
            return SyntheticPathGenerator.Generate(
                ElevationProfile.FromGradeSteps(100.0, new[] { (1000.0, 0.0), (2000.0, 8.0) }),
                new SyntheticPathOptions { Id = "flat_then_climb", Name = "Flat then climb", Seed = 3 });
        }

        [Test]
        public void TheJumpPutsThePlayerThereAtItsSteadySpeedWithoutAddingDistance()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, FlatThenClimb());
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(250.0));
            ride.Run(60.0);
            double distance = ride.Engine.Player.DistanceM;
            double flatSpeed = ride.Engine.Player.SpeedMps;
            Assert.That(ride.Engine.Player.PositionS, Is.LessThan(900.0), "still on the flat");
            Assert.That(ride.Engine.IsTestRide, Is.False);

            Assert.That(ride.Engine.MovePlayer(2000.0), Is.True);
            RidePlayerState jumped = ride.Engine.Player;
            Assert.That(jumped.PositionS, Is.EqualTo(2000.0).Within(0.01));
            Assert.That(jumped.DistanceM, Is.EqualTo(distance).Within(0.001), "a jump adds no distance");
            Assert.That(ride.Engine.IsTestRide, Is.True);

            ride.Run(1.0);
            RiderDynamics model = new RiderDynamics(new RidePhysicsConfig(), RiderSetup.Reference);
            double steady = RideForceModel.SteadyStateSpeed(new RidePhysicsConfig(), 250.0, model.TotalMassKg, 8.0, new RidePhysicsConfig().RollingResistance(SurfaceType.Asphalt, TyreClass.Road, false), model.RiderCdaM2);
            Assert.That(ride.Engine.Player.SpeedMps, Is.EqualTo(steady).Within(0.1 * steady), "rides on at the steady speed of 8 %");
            Assert.That(ride.Engine.Player.SpeedMps, Is.LessThan(0.5 * flatSpeed));
            Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(2000.0).And.LessThan(2010.0), "and moves on from there");
            Assert.That(ride.Engine.Player.DistanceM - distance, Is.LessThan(10.0));
        }

        [Test]
        public void AJumpIsHeldShortOfTheEndOfAPointToPointRoad()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(3000.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(20.0);
            Assert.That(ride.Engine.MovePlayer(1e6), Is.True);
            Assert.That(ride.Engine.Player.PositionS, Is.EqualTo(setup.Route!.LastS - 20.0).Within(0.5));
            Assert.That(ride.Engine.MovePlayer(-50.0), Is.True);
            Assert.That(ride.Engine.Player.PositionS, Is.EqualTo(setup.Route.FirstS).Within(0.01));
        }

        [Test]
        public void ATestRideOffersNoBests()
        {
            var bests = new PersonalBestStore();
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.ClimbRoute(6.0, 800.0, "short_climb", "Short climb"));
            setup.PersonalBests = bests;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            ride.Run(10.0);
            Assert.That(ride.Engine.MovePlayer(ride.Engine.Player.PositionS + 50.0), Is.True);
            RideResult result = ride.RunToFinish(400.0);

            Assert.That(result.Segments, Has.Count.EqualTo(1), "still timed");
            Assert.That(result.Segments.All(s => !s.IsPersonalBest && !s.CountsForPersonalBest), Is.True);
            Assert.That(result.RoutePersonalBest, Is.False);
            Assert.That(bests.Count, Is.EqualTo(0));
        }

        [Test]
        public void MarkingATestRideAlsoStopsTheBests()
        {
            var bests = new PersonalBestStore();
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.ClimbRoute(6.0, 600.0, "short_climb", "Short climb"));
            setup.PersonalBests = bests;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(300.0));
            ride.Engine.MarkTestRide();
            RideResult result = ride.RunToFinish(300.0);

            Assert.That(ride.Engine.IsTestRide, Is.True);
            Assert.That(result.RoutePersonalBest, Is.False);
            Assert.That(bests.Count, Is.EqualTo(0));
        }

        [Test]
        public void ThePaceGroupJumpsWithThePlayer()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(30000.0), seed: 11);
            setup.Npc.PacerTargetWkg = 2.5;
            setup.Npc.CompanionCount = 4;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(180.0));
            ride.Run(60.0);
            double[] gaps = ride.Engine.Npcs.Select(n => n.PositionS - ride.Engine.Player.PositionS).ToArray();

            Assert.That(ride.Engine.MovePlayer(ride.Engine.Player.PositionS + 5000.0), Is.True);
            double[] after = ride.Engine.Npcs.Select(n => n.PositionS - ride.Engine.Player.PositionS).ToArray();
            for (int i = 0; i < gaps.Length; i++)
            {
                Assert.That(after[i], Is.EqualTo(gaps[i]).Within(0.01), "rider " + i + " keeps its place in the group");
            }
        }

        [Test]
        public void ARaceFieldStaysWhereItIs()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, HeadlessRide.FlatRoute(30000.0), seed: 7);
            setup.Npc.RaceFieldSize = ZSim.Core.Npc.RaceFieldGenerator.MinRiders;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(220.0));
            RideTestSupport.RunUntil(ride, r => r.Engine.State == RideState.Riding, 60.0);
            ride.Run(30.0);
            double[] field = ride.Engine.Npcs.Select(n => n.PositionS).ToArray();

            Assert.That(ride.Engine.MovePlayer(ride.Engine.Player.PositionS + 3000.0), Is.True);
            Assert.That(ride.Engine.Npcs.Select(n => n.PositionS).ToArray(), Is.EqualTo(field));
        }

        [Test]
        public void TheTrafficStreamsRoundThePlayerAfterAJump()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatRoute(30000.0));
            setup.Npc.TrafficCount = 12;
            setup.Npc.TrafficWindowM = 400.0;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(200.0));
            ride.Run(30.0);

            Assert.That(ride.Engine.MovePlayer(ride.Engine.Player.PositionS + 8000.0), Is.True);
            ride.Run(1.0);
            double player = ride.Engine.Player.PositionS;
            Assert.That(ride.Engine.Npcs.Where(n => n.IsTraffic).All(n => Math.Abs(n.PositionS - player) <= 420.0), Is.True, "every traffic rider within its window");
        }

        [Test]
        public void NoJumpBeforeTheStartNorAfterTheFinish()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Route, HeadlessRide.FlatRoute(1500.0));
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(0.0));
            Assert.That(ride.Engine.State, Is.EqualTo(RideState.WaitingForRider));
            Assert.That(ride.Engine.MovePlayer(500.0), Is.False);
            Assert.That(ride.Engine.IsTestRide, Is.False);

            var finished = new HeadlessRide(RideTestSupport.Setup(RideMode.Route, HeadlessRide.FlatRoute(1500.0)), new SteadyPowerProfile(250.0));
            finished.RunToFinish(300.0);
            Assert.That(finished.Engine.MovePlayer(500.0), Is.False);
        }
    }
}

#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Npc;
using ZSim.Core.Ride;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>Pace-partner rides: a pacer at a chosen W/kg with companions; the rubber band holds the player.</summary>
    [TestFixture]
    public class RidePacePartnerTests
    {
        /// <summary>Contract section 11: a pacer of steadiness 0.9 holds its power within a 3 % coefficient of variation on the flat.</summary>
        [Test]
        public void ThePacerRidesASteadyPowerOnTheFlat()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(40000.0), seed: 11);
            setup.Npc.PacerTargetWkg = 2.5;
            setup.Npc.CompanionCount = 6;
            setup.Npc.RubberBand = false;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(150.0));
            RideNpc pacer = ride.Engine.Npcs[0];
            ride.Run(60.0);
            double sum = 0.0;
            double sumSquares = 0.0;
            int n = 0;
            for (int i = 0; i < 600 * 50; i++)
            {
                ride.Step();
                sum += pacer.PowerW;
                sumSquares += pacer.PowerW * pacer.PowerW;
                n++;
            }

            double mean = sum / n;
            double cov = Math.Sqrt(Math.Max(0.0, (sumSquares / n) - (mean * mean))) / mean;
            TestContext.Out.WriteLine("pacer " + pacer.Personality.Name + ": mean " + mean.ToString("0.0") + " W, CoV " + (cov * 100.0).ToString("0.00") + " %");
            Assert.Multiple(() =>
            {
                Assert.That(pacer.Personality.Traits.Steadiness, Is.EqualTo(0.9).Within(1e-9));
                Assert.That(mean, Is.EqualTo(pacer.Personality.TargetPowerW).Within(pacer.Personality.TargetPowerW * 0.05), "at its target");
                Assert.That(cov, Is.LessThanOrEqualTo(0.03));
            });
        }

        [TestCase(230.0)]
        [TestCase(160.0)]
        public void ThePacerKeepsThePlayerWithinItsRubberBand(double playerPowerW)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(30000.0));
            setup.Npc.PacerTargetWkg = 2.5;
            setup.Npc.CompanionCount = 6;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(playerPowerW));
            RideNpc pacer = ride.Engine.Npcs[0];
            double band = pacer.Personality.RubberBand.MaxGapM;
            double worst = 0.0;
            for (int i = 0; i < 600 * 50; i++)
            {
                ride.Step();
                if (ride.Engine.State == RideState.Riding && ride.Engine.MovingTimeS > 30.0)
                {
                    worst = Math.Max(worst, Math.Abs(ride.Engine.Player.RouteDistanceM - pacer.RouteDistanceM));
                }
            }

            TestContext.Out.WriteLine("player " + playerPowerW + " W: worst gap to the pacer " + worst.ToString("0.0") + " m (band " + band + " m)");
            Assert.Multiple(() =>
            {
                Assert.That(pacer.Personality.Role, Is.EqualTo(NpcRole.Pacer));
                Assert.That(pacer.Personality.Id, Is.EqualTo("pacer_carmen"), "the catalogue pacer at 2.5 W/kg");
                Assert.That(ride.Engine.Npcs.Skip(1).All(n => n.Personality.Role == NpcRole.Companion), Is.True);
                Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(7));
                Assert.That(worst, Is.LessThanOrEqualTo(band));
            });
        }

        [Test]
        public void WithoutTheRubberBandAStrongerPlayerRidesAway()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.PacePartner, HeadlessRide.FlatRoute(30000.0));
            setup.Npc.PacerTargetWkg = 2.5;
            setup.Npc.RubberBand = false;
            setup.Npc.CompanionCount = 0;
            setup.PlayerLaneM = 1.5;
            var ride = new HeadlessRide(setup, new SteadyPowerProfile(260.0));
            ride.Run(600.0);

            Assert.That(ride.Engine.Player.RouteDistanceM - ride.Engine.Npcs[0].RouteDistanceM, Is.GreaterThan(100.0));
        }
    }
}

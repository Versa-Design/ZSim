#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Npc;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Npc
{
    [TestFixture]
    public class PacerRubberBandTests
    {
        private const double PlayerKg = 75.0;

        [Test]
        public void ThePacerWaitsForAWeakerPlayer()
        {
            NpcPersonality carmen = NpcCatalog.PacerFor(2.5);
            double worstGap = Ride(carmen, t => 2.0 * PlayerKg, out double meanPacerPower);

            Assert.That(worstGap, Is.LessThanOrEqualTo(carmen.RubberBand.MaxGapM));
            Assert.That(meanPacerPower, Is.LessThan(carmen.TargetPowerW), "the pacer eased");
        }

        [Test]
        public void ThePacerKeepsUpWithAStrongerPlayer()
        {
            NpcPersonality carmen = NpcCatalog.PacerFor(2.5);
            double worstGap = Ride(carmen, t => 2.8 * PlayerKg, out double meanPacerPower);

            Assert.That(worstGap, Is.LessThanOrEqualTo(carmen.RubberBand.MaxGapM));
            Assert.That(meanPacerPower, Is.GreaterThan(carmen.TargetPowerW), "the pacer pushed");
        }

        [Test]
        public void TheBandHoldsWhenThePlayerChangesPace()
        {
            NpcPersonality lukas = NpcCatalog.PacerFor(2.0);
            double worstGap = Ride(lukas, t => (t % 240.0 < 120.0 ? 1.5 : 2.4) * PlayerKg, out _);

            Assert.That(worstGap, Is.LessThanOrEqualTo(lukas.RubberBand.MaxGapM));
        }

        [Test]
        public void WithoutTheBandAStrongerPacerRidesAway()
        {
            NpcPersonality carmen = NpcCatalog.PacerFor(2.5);
            var unbanded = new NpcPersonality(
                carmen.Id, carmen.Name, carmen.Country, carmen.Kit, carmen.BikeType, carmen.FtpWkg, carmen.WeightKg, carmen.HeightCm,
                carmen.WPrimeKj, carmen.Traits, carmen.Role, carmen.TargetWkg, NpcRubberBand.Disabled);

            double worstGap = Ride(unbanded, t => 2.0 * PlayerKg, out _);

            Assert.That(worstGap, Is.GreaterThan(carmen.RubberBand.MaxGapM), "the test would catch a broken band");
        }

        /// <summary>Rides 10 minutes on the flat; returns the largest |gap| after the first minute.</summary>
        private static double Ride(NpcPersonality pacer, Func<double, double> playerPower, out double meanPacerPower)
        {
            var world = new NpcTestWorld(TestRoute.Flat());
            WorldRider player = world.AddPlayer("player", PlayerKg, playerPower, s: 0.0, lane: 1.5);
            WorldRider npc = world.AddNpc(NpcRider.Create(pacer, 77), s: 0.0, lane: 0.0);
            double worst = 0.0;
            world.Run(600.0, w =>
            {
                if (w.TimeS > 60.0)
                {
                    worst = Math.Max(worst, Math.Abs(player.S - npc.S));
                }
            });

            meanPacerPower = npc.EnergyJ / 600.0;
            return worst;
        }
    }
}

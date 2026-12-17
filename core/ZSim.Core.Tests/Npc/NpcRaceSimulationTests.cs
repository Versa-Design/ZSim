#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Npc;

namespace ZSim.Core.Tests.Npc
{
    [TestFixture]
    public class NpcRaceSimulationTests
    {
        private const double RaceSeconds = 1200.0;

        private readonly Dictionary<string, HashSet<RacerTactic>> _tactics = new Dictionary<string, HashSet<RacerTactic>>();
        private NpcTestWorld _race = null!;

        /// <summary>One 20-minute race of 40 NPCs on the hilly loop (two climbs, two sprints), shared by the race tests.</summary>
        [OneTimeSetUp]
        public void RunTheRace()
        {
            _race = RunRace(seed: 2026, riders: 40, seconds: RaceSeconds, w =>
            {
                foreach (WorldRider rider in w.Riders)
                {
                    if (!_tactics.TryGetValue(rider.Id, out HashSet<RacerTactic>? seen))
                    {
                        seen = new HashSet<RacerTactic>();
                        _tactics.Add(rider.Id, seen);
                    }

                    seen.Add(rider.LastDecision.Tactic);
                }
            });
        }

        [Test]
        public void TheSameSeedReplaysTheSamePowerSequences()
        {
            ulong[] first = Hashes(RunRace(seed: 42, riders: 30, seconds: 120.0));
            ulong[] again = Hashes(RunRace(seed: 42, riders: 30, seconds: 120.0));
            ulong[] other = Hashes(RunRace(seed: 43, riders: 30, seconds: 120.0));

            Assert.That(again, Is.EqualTo(first), "bit-identical power sequences for every NPC");
            Assert.That(other, Is.Not.EqualTo(first));
        }

        [Test]
        public void NoNpcExceedsItsPhysiologyOverA20MinuteRace()
        {
            Assert.Multiple(() =>
            {
                foreach (WorldRider rider in _race.Riders)
                {
                    NpcRider npc = rider.Npc!;
                    NpcPersonality p = npc.Personality;
                    double mean = rider.EnergyJ / RaceSeconds;
                    Assert.That(double.IsNaN(rider.EnergyJ), Is.False, p.Id);
                    Assert.That(npc.Fatigue.MinimumBalanceJ, Is.GreaterThanOrEqualTo(-1e-6), p.Id + ": W' balance never below zero");
                    Assert.That(rider.MaxPower, Is.LessThanOrEqualTo(p.PeakPowerW + 1e-9), p.Id + ": never above peak power");
                    Assert.That(mean, Is.LessThanOrEqualTo(p.CriticalPowerW + (p.WPrimeJ / RaceSeconds) + 1e-6), p.Id + ": 20-minute mean within CP + W'/T");
                    Assert.That(rider.S, Is.InRange(6000.0, 18000.0), p.Id + ": a plausible distance for 20 minutes");
                }
            });
        }

        [Test]
        public void ARaceProducesAttacksChasesSprintsAndASpreadOfResults()
        {
            var all = new HashSet<RacerTactic>(_tactics.Values.SelectMany(t => t));
            double[] distances = _race.Riders.Select(r => r.S).OrderByDescending(s => s).ToArray();
            foreach (WorldRider rider in _race.Riders.OrderByDescending(r => r.S))
            {
                NpcPersonality p = rider.Npc!.Personality;
                TestContext.Out.WriteLine(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "{0,-10} {1,-12} FTP {2:0.00} W/kg  {3,8:0.0} m  avg {4,5:0} W ({5:0.00} x FTP)  W'min {6,5:0} J  tactics {7}",
                    p.Id,
                    p.Name,
                    p.FtpWkg,
                    rider.S,
                    rider.EnergyJ / RaceSeconds,
                    rider.EnergyJ / RaceSeconds / p.FtpW,
                    rider.Npc.Fatigue.MinimumBalanceJ,
                    string.Join("/", _tactics[rider.Id].OrderBy(t => t))));
            }

            Assert.That(all, Does.Contain(RacerTactic.Attack).And.Contain(RacerTactic.Sprint).And.Contain(RacerTactic.Chase));
            Assert.That(_tactics.Values.Count(t => t.Contains(RacerTactic.Sprint)), Is.GreaterThan(5), "several riders contest the sprints");
            Assert.That(distances[0] - distances[distances.Length - 1], Is.GreaterThan(50.0), "the field does not finish as one block");
        }

        internal static NpcTestWorld RunRace(ulong seed, int riders, double seconds, Action<NpcTestWorld>? afterStep = null)
        {
            IReadOnlyList<NpcPersonality> field = RaceFieldGenerator.Generate(new RaceFieldOptions
            {
                Category = RaceCategory.B,
                ReferenceFtpWkg = 3.2,
                RiderCount = riders,
                Seed = seed,
            });

            var world = new NpcTestWorld(TestRoute.HillyLoop());
            for (int i = 0; i < field.Count; i++)
            {
                int row = i / 5;
                int column = i % 5;
                world.AddNpc(NpcRider.Create(field[i], seed), s: -2.0 * row, lane: -2.0 + column);
            }

            world.Run(seconds, afterStep);
            return world;
        }

        private static ulong[] Hashes(NpcTestWorld world)
        {
            return world.Riders.Select(r => r.PowerHash).ToArray();
        }
    }
}

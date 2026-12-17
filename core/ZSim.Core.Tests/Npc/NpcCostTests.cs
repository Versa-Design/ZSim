#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Npc;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Session;
using ZSim.Core.Tests.Ride;
using ZSim.Core.Tests.Routes;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Npc
{
    /// <summary>
    /// What NPC riders cost the ride engine ("NPC physics at most 2 ms for 60 riders on PC"). The allocation checks run with the
    /// suite; the timings are explicit, run with
    /// <c>dotnet test core/ -c Release --filter "FullyQualifiedName~NpcCostTests"</c>.
    /// </summary>
    [TestFixture]
    public class NpcCostTests
    {
        private const int StepsPerSecond = 1000 / RideEngine.StepMs;

        [Test]
        public void ATickAllocatesNothingInARaceWith60Npcs()
        {
            var ride = new TimedRide(Race(HeadlessRide.FlatRoute(20000.0), 60));
            ride.Run(20.0);
            Assert.That(ride.Engine.State, Is.EqualTo(RideState.Riding), "warmed up past go");

            long before = GC.GetAllocatedBytesForCurrentThread();
            ride.Run(60.0);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0), "no per-step allocation");
                Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(60));
            });
        }

        [Test]
        public void ATickAllocatesNothingWith100TrafficRiders()
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.FreeRide, HeadlessRide.FlatLoop(4000.0), seed: 5);
            setup.Npc.TrafficCount = 100;
            var ride = new TimedRide(setup);
            ride.Run(20.0);

            long before = GC.GetAllocatedBytesForCurrentThread();
            ride.Run(60.0);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0), "no per-step allocation");
                Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(100));
            });
        }

        /// <summary>
        /// Mean and 99th-percentile engine step time against the number of NPCs, on a flat road (the field stays packed:
        /// the most neighbours) and on W1's Serra Climb (the field spreads). The time of a step without NPCs is subtracted.
        /// </summary>
        [Test]
        [Explicit("timing; run on demand in Release")]
        public void StepTimeByNumberOfNpcs()
        {
            RouteTrack flat = HeadlessRide.FlatRoute(30000.0);
            RouteTrack climb = RouteJson.LoadFile(TestRoutes.TestDataPath("routes", "w1", "w1_serra_climb.route.json"));
            var report = new StringBuilder();
            report.AppendLine("route        riders  mean ms  p99 ms  mean-minus-empty ms  per NPC us");

            foreach (RouteTrack route in new[] { flat, climb })
            {
                double empty = Measure(RideTestSupport.Setup(RideMode.Route, route, seed: 3), out double emptyP99);
                report.AppendLine(Row(route, 0, empty, emptyP99, 0.0, 0));
                foreach (int count in new[] { 20, 40, 60 })
                {
                    double mean = Measure(Race(route, count), out double p99);
                    report.AppendLine(Row(route, count, mean, p99, mean - empty, count));
                }

                RideSetup traffic = RideTestSupport.Setup(RideMode.FreeRide, route, seed: 3);
                traffic.Npc.TrafficCount = 100;
                double trafficMean = Measure(traffic, out double trafficP99);
                report.AppendLine(Row(route, 100, trafficMean, trafficP99, trafficMean - empty, 100) + "  (traffic)");
            }

            TestContext.Out.WriteLine(report.ToString());
            Assert.Pass(report.ToString());
        }

        private static string Row(RouteTrack route, int riders, double mean, double p99, double net, int count)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0,-12} {1,6} {2,8:0.000} {3,7:0.000} {4,20:0.000} {5,11:0.0}",
                route.Id.Length > 12 ? route.Id.Substring(0, 12) : route.Id,
                riders,
                mean,
                p99,
                net,
                count > 0 ? net * 1000.0 / count : 0.0);
        }

        /// <summary>Mean step time in ms over two minutes of racing after a 20 s warm-up; the 99th percentile out.</summary>
        private static double Measure(RideSetup setup, out double p99Ms)
        {
            var ride = new TimedRide(setup);
            ride.Run(20.0);
            int steps = 120 * StepsPerSecond;
            var times = new double[steps];
            double tickToMs = 1000.0 / Stopwatch.Frequency;
            for (int i = 0; i < steps; i++)
            {
                long start = Stopwatch.GetTimestamp();
                ride.Step();
                times[i] = (Stopwatch.GetTimestamp() - start) * tickToMs;
            }

            double sum = 0.0;
            foreach (double t in times)
            {
                sum += t;
            }

            Array.Sort(times);
            p99Ms = times[(int)(0.99 * (steps - 1))];
            return sum / steps;
        }

        private static RideSetup Race(RouteTrack route, int field)
        {
            RideSetup setup = RideTestSupport.Setup(RideMode.Race, route, ftpW: 250.0, seed: 3);
            setup.Npc.RaceFieldSize = field;
            setup.Npc.RaceCategory = RaceCategory.C;
            return setup;
        }

        /// <summary>The engine on a manual clock fed a steady 5 Hz player stream (240 W, 90 rpm); commands are drained.</summary>
        private sealed class TimedRide
        {
            private readonly ManualClock clock = new ManualClock();
            private readonly PlayerTelemetryBuffer telemetry = new PlayerTelemetryBuffer();

            public TimedRide(RideSetup setup)
            {
                Engine = new RideEngine(setup, clock, telemetry, telemetry);
            }

            public RideEngine Engine { get; }

            public void Run(double seconds)
            {
                int steps = (int)(seconds * StepsPerSecond);
                for (int i = 0; i < steps; i++)
                {
                    Step();
                }
            }

            public void Step()
            {
                clock.Advance(RideEngine.StepMs);
                if (clock.NowMs % 200 == 0)
                {
                    telemetry.PushBike(clock.NowMs, 240.0, 90.0, 9, 2.26);
                }

                Engine.Step(default);
                while (Engine.TryDequeueTrainerCommand(out TrainerCommand _))
                {
                }
            }
        }
    }
}

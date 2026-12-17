#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Demo;
using ZSim.Core.Physics;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Tests.Routes;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>A virtual-rider profile from a function of time (desired power in W at t seconds of riding).</summary>
    internal sealed class ScriptedProfile : IVirtualRiderProfile
    {
        private readonly Func<double, double> powerAt;

        public ScriptedProfile(Func<double, double> powerAt)
        {
            this.powerAt = powerAt;
        }

        public bool IsExact
        {
            get { return true; }
        }

        public double PowerAt(double timeS, double dtS)
        {
            return powerAt(timeS);
        }
    }

    /// <summary>Setups, routes and helpers shared by the ride tests.</summary>
    internal static class RideTestSupport
    {
        public static RideSetup Setup(RideMode mode, RouteTrack route, double ftpW = 250.0, ulong seed = 42)
        {
            return new RideSetup
            {
                Mode = mode,
                Route = route,
                Rider = RiderSetup.Reference,
                FtpW = ftpW,
                Seed = seed,
            };
        }

        public static RouteTrack FixtureLoop()
        {
            return RouteJson.LoadFile(TestRoutes.TestDataPath("routes", "fixture-coast-loop.route.json"));
        }

        /// <summary>
        /// A flat straight road going north, a sample every 5 m, with an id and optional segments, junctions and spawns
        /// (the junction tests need several routes with their own ids).
        /// </summary>
        public static RouteTrack Straight(
            string id,
            double lengthM,
            IEnumerable<RouteSegment>? segments = null,
            IEnumerable<RouteJunction>? junctions = null,
            double gradePercent = 0.0)
        {
            int count = (int)Math.Round(lengthM / 5.0) + 1;
            var samples = new RouteSample[count];
            double rise = gradePercent / 100.0;
            double step = 5.0 * Math.Sqrt(1.0 + (rise * rise));
            for (int i = 0; i < count; i++)
            {
                samples[i] = new RouteSample(i * step, 0.0, 5.0 * i * rise, 5.0 * i, gradePercent, RouteSurface.Asphalt, 6.0, 0.0, 2);
            }

            return new RouteTrack(id, id, "test", 1, RouteDirection.Forward, samples, null, null, segments, junctions, new[] { 0.0 });
        }

        /// <summary>Steps the ride until <paramref name="condition"/> holds; fails after <paramref name="maxSeconds"/>.</summary>
        public static void RunUntil(HeadlessRide ride, Func<HeadlessRide, bool> condition, double maxSeconds)
        {
            int steps = (int)Math.Round(maxSeconds / RideEngine.StepS);
            for (int i = 0; i < steps; i++)
            {
                if (condition(ride))
                {
                    return;
                }

                ride.Step();
            }

            if (!condition(ride))
            {
                throw new TimeoutException("The condition did not hold within " + maxSeconds + " s of ride (state " + ride.Engine.State + ").");
            }
        }

        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>Average of the player's speed over the next <paramref name="seconds"/> of ride, km/h.</summary>
        public static double AverageSpeedKmh(HeadlessRide ride, double seconds)
        {
            int steps = (int)Math.Round(seconds / RideEngine.StepS);
            double sum = 0.0;
            for (int i = 0; i < steps; i++)
            {
                ride.Step();
                sum += ride.Engine.Player.SpeedKmh;
            }

            return sum / steps;
        }
    }
}

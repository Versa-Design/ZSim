#nullable enable
using System;

namespace ZSim.Core.Quality
{
    /// <summary>
    /// Holds the frame rate as a device warms: the ride's frame times are judged a second at a time;
    /// when the 95th percentile stays over the tier's frame budget for <see cref="OverSeconds"/> seconds the 3-D view's
    /// render scale steps down by <see cref="StepDown"/> (not below the floor), and after <see cref="ClimbSeconds"/> steady
    /// seconds it climbs back by <see cref="StepUp"/> (not above where it started). A climb that is undone within its own
    /// wait doubles the next wait (up to <see cref="MaxClimbSeconds"/>), so a device on the edge does not see-saw.
    /// Fed only frame times, so it is deterministic; no allocation per frame.
    /// </summary>
    public sealed class AdaptiveRenderScale
    {
        public const float StepDown = 0.1f;
        public const float StepUp = 0.05f;

        /// <summary>A second counts as over budget when its 95th-percentile frame is this much longer than the budget.</summary>
        public const float OverFactor = 1.2f;

        /// <summary>A second counts as steady when its 95th-percentile frame is within this factor of the budget.</summary>
        public const float SteadyFactor = 1.05f;

        public const int OverSeconds = 5;
        public const int ClimbSeconds = 30;
        public const int MaxClimbSeconds = 240;

        private const float Epsilon = 0.001f;

        private readonly FrameStats second = new FrameStats(512);
        private float budgetMs = 1000f / 30f;
        private float top = 1f;
        private float floor = DeviceQuality.MinRenderScale;
        private int overRun;
        private int steadyRun;
        private int climbWait = ClimbSeconds;
        private int sinceClimb = -1;

        /// <summary>The render scale to use now.</summary>
        public float Scale { get; private set; } = 1f;

        /// <summary>The 95th-percentile frame time of the last whole second, in milliseconds.</summary>
        public float LastP95Ms { get; private set; }

        /// <summary>The steady seconds the next climb waits for.</summary>
        public int ClimbWaitSeconds => climbWait;

        /// <summary>Starts afresh (a ride, a tier change) at <paramref name="startScale"/>, the most it climbs back to.</summary>
        public void Reset(int targetFps, float startScale, float floorScale)
        {
            budgetMs = 1000f / Math.Max(1, targetFps);
            top = startScale;
            floor = Math.Min(floorScale, startScale);
            Scale = startScale;
            second.Clear();
            overRun = 0;
            steadyRun = 0;
            climbWait = ClimbSeconds;
            sinceClimb = -1;
            LastP95Ms = 0f;
        }

        /// <summary>Adds one frame's time in milliseconds; true when <see cref="Scale"/> changed.</summary>
        public bool Add(float frameMs)
        {
            second.Add(frameMs);
            if (second.SpanS < 1.0)
            {
                return false;
            }

            float p95 = second.PercentileMs(0.95f);
            second.Clear();
            LastP95Ms = p95;
            if (sinceClimb >= 0)
            {
                sinceClimb++;
            }

            if (p95 > budgetMs * OverFactor)
            {
                steadyRun = 0;
                overRun++;
                if (overRun < OverSeconds || Scale <= floor + Epsilon)
                {
                    return false;
                }

                if (sinceClimb >= 0 && sinceClimb <= climbWait)
                {
                    climbWait = Math.Min(climbWait * 2, MaxClimbSeconds);
                }

                Scale = Math.Max(floor, Scale - StepDown);
                overRun = 0;
                sinceClimb = -1;
                return true;
            }

            overRun = 0;
            if (p95 > budgetMs * SteadyFactor)
            {
                steadyRun = 0;
                return false;
            }

            steadyRun++;
            if (steadyRun < climbWait || Scale >= top - Epsilon)
            {
                return false;
            }

            Scale = Math.Min(top, Scale + StepUp);
            steadyRun = 0;
            sinceClimb = 0;
            return true;
        }
    }
}

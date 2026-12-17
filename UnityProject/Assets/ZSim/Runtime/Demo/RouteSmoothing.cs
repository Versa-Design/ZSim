#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;

namespace ZSim.Unity.Demo
{
    /// <summary>A pose on the route with continuous position and heading.</summary>
    public readonly struct SmoothPose
    {
        public SmoothPose(Vector3 position, Vector3 forward, float gradePercent, float widthM)
        {
            Position = position;
            Forward = forward;
            GradePercent = gradePercent;
            WidthM = widthM;
        }

        public Vector3 Position { get; }

        /// <summary>Horizontal unit heading.</summary>
        public Vector3 Forward { get; }

        public float GradePercent { get; }

        public float WidthM { get; }
    }

    /// <summary>
    /// Poses from a Catmull-Rom spline through the route samples: position and heading change smoothly across the
    /// 5 m samples, so the rider root (and with it the cameras) never kinks at a sample boundary. The core track's
    /// linear <see cref="RouteTrack.PoseAt"/> stays the engine's truth for distances and grades; this is presentation.
    /// </summary>
    public static class RouteSmoothing
    {
        public static SmoothPose PoseAt(RouteTrack track, double s, double lateralOffsetM)
        {
            IReadOnlyList<RouteSample> samples = track.Samples;
            int n = samples.Count;
            if (n < 4)
            {
                RoutePose pose = track.PoseAt(s, lateralOffsetM);
                var linearForward = new Vector3((float)pose.ForwardX, 0f, (float)pose.ForwardZ);
                return new SmoothPose(RoadRibbonBuilder.ToUnity(pose), linearForward.sqrMagnitude > 1e-8f ? linearForward.normalized : Vector3.forward, (float)pose.GradePercent, (float)pose.WidthM);
            }

            double clamped = s < track.FirstS ? track.FirstS : s > track.LastS ? track.LastS : s;
            int lo = 0;
            int hi = n - 2;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (samples[mid].S <= clamped)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            int i = lo;
            double span = samples[i + 1].S - samples[i].S;
            float t = span > 1e-6 ? (float)((clamped - samples[i].S) / span) : 0f;
            bool closed = Vector3.Distance(Point(samples, 0), Point(samples, n - 1)) < (float)RouteTrack.ClosedLoopToleranceM;
            Vector3 p0 = Point(samples, Wrap(i - 1, n, closed));
            Vector3 p1 = Point(samples, i);
            Vector3 p2 = Point(samples, i + 1);
            Vector3 p3 = Point(samples, Wrap(i + 2, n, closed));

            Vector3 a = 2f * p1;
            Vector3 b = p2 - p0;
            Vector3 c = 2f * p0 - 5f * p1 + 4f * p2 - p3;
            Vector3 d = -p0 + 3f * p1 - 3f * p2 + p3;
            Vector3 position = 0.5f * (a + b * t + c * (t * t) + d * (t * t * t));
            Vector3 tangent = 0.5f * (b + 2f * c * t + 3f * d * (t * t));
            var horizontal = new Vector3(tangent.x, 0f, tangent.z);
            float run = horizontal.magnitude;
            Vector3 forward = run > 1e-6f ? horizontal / run : new Vector3((float)samples[i + 1].X - (float)samples[i].X, 0f, (float)samples[i + 1].Z - (float)samples[i].Z).normalized;
            float grade = run > 1e-6f ? tangent.y / run * 100f : (float)samples[i].GradePercent;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            position += right * (float)lateralOffsetM;
            float width = Mathf.Lerp((float)samples[i].WidthM, (float)samples[i + 1].WidthM, t);
            return new SmoothPose(position, forward, grade, width);
        }

        private static Vector3 Point(IReadOnlyList<RouteSample> samples, int index)
        {
            RouteSample sample = samples[index];
            return new Vector3((float)sample.X, (float)sample.Y, (float)sample.Z);
        }

        /// <summary>Neighbour index: wraps on a closed loop (the last sample repeats the first), clamps otherwise.</summary>
        private static int Wrap(int index, int count, bool closed)
        {
            if (closed)
            {
                int period = count - 1;
                int wrapped = index % period;
                return wrapped < 0 ? wrapped + period : wrapped;
            }

            return index < 0 ? 0 : index > count - 1 ? count - 1 : index;
        }
    }
}

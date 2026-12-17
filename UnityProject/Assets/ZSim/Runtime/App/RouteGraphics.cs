#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.Demo;

namespace ZSim.Unity.App
{
    /// <summary>
    /// A route drawn for the menus: the Routes detail's elevation profile in gradient colours, and Home's route preview:
    /// the whole route on a map, the network's other roads faint, the start and the finish marked.
    /// </summary>
    public static class RouteGraphics
    {
        private const float RouteWidth = 3.5f;
        private const float RoadWidth = 2.5f;
        private const float ThinPx = 0.6f;
        private static readonly Color RouteColour = Color.white;
        private static readonly Color RoadColour = new Color(1f, 1f, 1f, 0.16f);

        /// <summary>Altitude bars over the route, coloured by the gradient band of each stretch.</summary>
        public static void FillProfileBars(RouteTrack track, RectTransform[] rects, Image[] images, float minHeight, float maxHeight)
        {
            int n = rects.Length;
            var altitude = new float[n + 1];
            var grade = new float[n];
            double length = track.LastS - track.FirstS;
            float min = float.MaxValue;
            float max = float.MinValue;
            for (int k = 0; k <= n; k++)
            {
                double s = track.FirstS + length * k / n;
                RoutePose pose = track.PoseAt(Math.Min(s, track.LastS));
                altitude[k] = (float)pose.Y;
                if (k < n)
                {
                    grade[k] = (float)pose.GradePercent;
                }

                min = Mathf.Min(min, altitude[k]);
                max = Mathf.Max(max, altitude[k]);
            }

            bool flat = max - min < 3f;
            for (int k = 0; k < n; k++)
            {
                float a = 0.5f * (altitude[k] + altitude[k + 1]);
                float height = flat ? minHeight + (maxHeight - minHeight) * 0.25f : Mathf.Lerp(minHeight, maxHeight, Mathf.InverseLerp(min, max, a));
                Vector2 size = rects[k].sizeDelta;
                rects[k].sizeDelta = new Vector2(size.x, height);
                if (k < images.Length && images[k] != null)
                {
                    images[k].color = DemoHud.BandColour(grade[k]);
                }
            }
        }

        /// <summary>
        /// Draws <paramref name="track"/> whole into a panel of <paramref name="size"/> px (origin bottom-left):
        /// <paramref name="roads"/> gets the other roads of its world's network (none off a network), <paramref name="route"/>
        /// the route in white, <paramref name="marks"/> a white start and a red finish (one red-and-white mark on a loop).
        /// </summary>
        public static void DrawMap(RouteTrack track, Vector2 size, float margin, MinimapLines roads, MinimapLines route, MinimapLines marks)
        {
            roads.Clear();
            route.Clear();
            marks.Clear();
            if (size.x < 2f * margin + 1f || size.y < 2f * margin + 1f)
            {
                roads.Apply();
                route.Apply();
                marks.Apply();
                return;
            }

            MinimapProjection projection = MinimapProjection.Whole(track, size.x, size.y, margin);
            var xs = new List<double>(1024);
            var zs = new List<double>(1024);
            var keep = new List<int>(512);
            var points = new List<Vector2>(512);
            if (HeroWorlds.TryGetWorldOf(track, out HeroWorld? world))
            {
                foreach (LinkGeometry link in world.Network.Links)
                {
                    xs.Clear();
                    zs.Clear();
                    for (int i = 0; i < link.Count; i++)
                    {
                        xs.Add(link.X[i]);
                        zs.Add(link.Z[i]);
                    }

                    Line(projection, xs, zs, keep, points);
                    roads.AddLine(points, points.Count, RoadWidth, RoadColour);
                }
            }

            IReadOnlyList<RouteSample> samples = track.Samples;
            xs.Clear();
            zs.Clear();
            for (int i = 0; i < samples.Count; i++)
            {
                xs.Add(samples[i].X);
                zs.Add(samples[i].Z);
            }

            Line(projection, xs, zs, keep, points);
            route.AddLine(points, points.Count, RouteWidth, RouteColour);

            Vector2 start = Panel(projection, samples[0].X, samples[0].Z);
            Vector2 finish = Panel(projection, samples[samples.Count - 1].X, samples[samples.Count - 1].Z);
            if (Vector2.Distance(start, finish) < 10f)
            {
                marks.AddDisc(start, 8f, Color.white);
                marks.AddDisc(start, 5.5f, UiRuntime.ZycleRed);
            }
            else
            {
                marks.AddDisc(start, 7f, UiRuntime.Ink);
                marks.AddDisc(start, 5f, Color.white);
                marks.AddDisc(finish, 7f, Color.white);
                marks.AddDisc(finish, 5f, UiRuntime.ZycleRed);
            }

            roads.Apply();
            route.Apply();
            marks.Apply();
        }

        private static void Line(MinimapProjection projection, List<double> xs, List<double> zs, List<int> keep, List<Vector2> points)
        {
            keep.Clear();
            projection.Thin(xs, zs, ThinPx, keep);
            points.Clear();
            foreach (int k in keep)
            {
                points.Add(Panel(projection, xs[k], zs[k]));
            }
        }

        private static Vector2 Panel(MinimapProjection projection, double x, double z)
        {
            projection.ToPanel(x, z, out double px, out double py);
            return new Vector2((float)px, (float)py);
        }
    }
}

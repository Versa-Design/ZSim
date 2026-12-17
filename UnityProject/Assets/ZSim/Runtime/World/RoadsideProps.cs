#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>A place on the route where something happens: an arch across the road and a crowd around it.</summary>
    public readonly struct RoadsideEvent
    {
        public RoadsideEvent(double s, string label, Color colour, float crowdBeforeM, float crowdAfterM, float crowdPerMetre)
        {
            S = s;
            Label = label;
            Colour = colour;
            CrowdBeforeM = crowdBeforeM;
            CrowdAfterM = crowdAfterM;
            CrowdPerMetre = crowdPerMetre;
        }

        public double S { get; }

        public string Label { get; }

        public Color Colour { get; }

        public float CrowdBeforeM { get; }

        public float CrowdAfterM { get; }

        /// <summary>People per metre of road on each side.</summary>
        public float CrowdPerMetre { get; }
    }

    /// <summary>
    /// The static things beside the road: arches with banners at the lap line and at
    /// the end of every sprint and KOM segment, crowd barriers around them, bunting, kilometre stones, guard rails
    /// where the ground drops or the road bends hard, and the lighthouse on the coast. Everything is generated
    /// geometry in the world shader, merged into a few meshes.
    /// </summary>
    public static class RoadsideProps
    {
        private static readonly Color Metal = new Color(0.62f, 0.64f, 0.66f);
        private static readonly Color DarkMetal = new Color(0.2f, 0.21f, 0.23f);
        private static readonly Color Stone = new Color(0.86f, 0.84f, 0.78f);
        private static readonly Color Green = new Color(0.1f, 0.55f, 0.3f);
        private static readonly Color DarkPanel = new Color(0.06f, 0.06f, 0.07f);
        private static readonly Color[] BuntingColours =
        {
            new Color(0.96f, 0.8f, 0.2f), new Color(0.16f, 0.45f, 0.78f), new Color(0.93f, 0.92f, 0.88f), new Color(0.15f, 0.62f, 0.4f), new Color(0.95f, 0.5f, 0.14f),
        };

        /// <summary>The events of a route: the lap or start line, every sprint and KOM finish and, without a KOM, the highest point of a real climb.</summary>
        public static List<RoadsideEvent> EventsOf(WorldContext context)
        {
            RouteTrack track = context.Track;
            var events = new List<RoadsideEvent>();
            double length = track.LastS - track.FirstS;
            events.Add(new RoadsideEvent(track.FirstS + Math.Min(12.0, length * 0.01), track.IsClosedLoop ? "ZYCLE" : "START", WorldContext.ZycleRed, 35f, 20f, 0.55f));
            if (!track.IsClosedLoop && length > 400.0)
            {
                events.Add(new RoadsideEvent(track.LastS - 15.0, "FINISH", WorldContext.ZycleRed, 60f, 10f, 0.8f));
            }

            bool hasKom = false;
            foreach (RouteSegment segment in track.Segments)
            {
                if (context.Repeated(segment.EndS))
                {
                    // The same arch on a later pass of the same road would stand inside the first one.
                    hasKom |= segment.Type == SegmentType.Kom;
                    continue;
                }

                if (segment.Type == SegmentType.Kom)
                {
                    hasKom = true;
                    events.Add(new RoadsideEvent(segment.EndS, "KOM", WorldContext.ZycleRed, 45f, 12f, 0.6f));
                }
                else if (segment.Type == SegmentType.Sprint)
                {
                    events.Add(new RoadsideEvent(segment.EndS, "SPRINT", Green, 30f, 10f, 0.45f));
                }
            }

            if (!hasKom && track.AscentM > 120.0)
            {
                IReadOnlyList<RouteSample> samples = track.Samples;
                int top = 0;
                for (int i = 1; i < samples.Count; i++)
                {
                    if (samples[i].Y > samples[top].Y)
                    {
                        top = i;
                    }
                }

                double s = samples[top].S;
                if (s > track.FirstS + 200.0 && s < track.LastS - 200.0)
                {
                    events.Add(new RoadsideEvent(s, "SUMMIT", WorldContext.ZycleRed, 60f, 12f, 0.6f));
                }
            }

            for (int i = 0; i < events.Count; i++)
            {
                events[i] = OffTheTurns(context, events[i], i == 0);
            }

            return events;
        }

        /// <summary>
        /// No arch on a place's turn: the start or lap arch moves on to the straight after the curve, any other
        /// to the nearer end of it.
        /// </summary>
        private static RoadsideEvent OffTheTurns(WorldContext context, RoadsideEvent roadsideEvent, bool line)
        {
            RouteTrack track = context.Track;
            double s = roadsideEvent.S;
            if (!context.OnPlaceTurn(context.RoadPoint(s, 0f, out _, out _, out _)))
            {
                return roadsideEvent;
            }

            double moved = double.NaN;
            for (double step = 2.0; step <= 80.0 && double.IsNaN(moved); step += 2.0)
            {
                double ahead = s + step;
                double back = s - step;
                if (ahead < track.LastS - 2.0 && !context.OnPlaceTurn(context.RoadPoint(ahead, 0f, out _, out _, out _)))
                {
                    moved = ahead;
                }
                else if (!line && back > track.FirstS + 2.0 && !context.OnPlaceTurn(context.RoadPoint(back, 0f, out _, out _, out _)))
                {
                    moved = back;
                }
            }

            return double.IsNaN(moved)
                ? roadsideEvent
                : new RoadsideEvent(moved, roadsideEvent.Label, roadsideEvent.Colour, roadsideEvent.CrowdBeforeM, roadsideEvent.CrowdAfterM, roadsideEvent.CrowdPerMetre);
        }

        /// <summary>For the EditMode tests: when set, every guard rail span's two ends are added to it.</summary>
        public static List<Vector3>? RailEndsForTests;

        /// <summary>The start or lap line (always the first event) or the finish: its barriers are a Zycle fence and flags stand before it.</summary>
        public static bool IsLine(in RoadsideEvent roadsideEvent, int index)
        {
            return index == 0 || roadsideEvent.Label == "FINISH";
        }

        /// <summary>Builds everything; returns the number of objects made. With <paramref name="logos"/>, the arch banners and barrier panels carry the Zycle logo.</summary>
        public static int Build(WorldContext context, Transform parent, IReadOnlyList<RoadsideEvent> events, BrandLogos? logos = null)
        {
            var random = new System.Random(context.Seed + 101);
            int count = 0;
            var near = new WorldMeshBuilder();
            var far = new WorldMeshBuilder();
            var cloth = new WorldMeshBuilder();
            var fenced = new List<RoadsideEvent>();
            for (int i = 0; i < events.Count; i++)
            {
                RoadsideEvent roadsideEvent = events[i];
                Arch(context, parent, far, roadsideEvent, logos);
                Barriers(context, near, roadsideEvent, random, logos, fenced);
                fenced.Add(roadsideEvent);
                Bunting(context, near, cloth, roadsideEvent.S - 14.0, random);
                Bunting(context, near, cloth, roadsideEvent.S - 26.0, random);
                count++;
            }

            if (!float.IsNaN(context.VillageCentreS))
            {
                for (float offset = -context.VillageLengthM * 0.4f; offset <= context.VillageLengthM * 0.4f; offset += 22f)
                {
                    Bunting(context, near, cloth, context.VillageCentreS + offset, random);
                }
            }

            count += KilometreStones(context, parent, near);
            count += GuardRails(context, near, events);
            if (context.HasSea)
            {
                count += Lighthouse(context, parent);
            }

            if (far.VertexCount > 0)
            {
                context.AddMesh(parent, "Arches", far.ToMesh("Arches"), context.Solid, context.FarLayer);
            }

            if (near.VertexCount > 0)
            {
                context.AddMesh(parent, "Roadside", near.ToMesh("Roadside"), context.Solid, context.NearLayer);
            }

            if (cloth.VertexCount > 0)
            {
                context.AddMesh(parent, "Bunting", cloth.ToMesh("Bunting"), context.Cloth, context.NearLayer, false);
            }

            return count;
        }

        /// <summary>
        /// One more arch, raised after the world was built (the finish line of a race decided during the ride): its
        /// own object under <paramref name="parent"/>, on the far layer like the others.
        /// </summary>
        public static GameObject RaiseArch(WorldContext context, Transform parent, in RoadsideEvent roadsideEvent)
        {
            var holder = new GameObject("Arch " + roadsideEvent.Label);
            holder.transform.SetParent(parent, false);
            var builder = new WorldMeshBuilder();
            BrandLogos? logos = BrandLogos.Ready() ? new BrandLogos() : null;
            Arch(context, holder.transform, builder, roadsideEvent, logos);
            context.AddMesh(holder.transform, "Arch", builder.ToMesh("Arch " + roadsideEvent.Label), context.Solid, context.FarLayer);
            logos?.Finish(context, holder.transform);
            return holder;
        }

        /// <summary>
        /// An inflatable arch over the road with a dark banner and the label on both sides; with logos, the Zycle logo
        /// (version 4, for dark grounds) stands left of the label, or alone and larger on a ZYCLE arch.
        /// </summary>
        private static void Arch(WorldContext context, Transform parent, WorldMeshBuilder builder, in RoadsideEvent roadsideEvent, BrandLogos? logos)
        {
            Vector3 centre = context.RoadPoint(roadsideEvent.S, 0f, out Vector3 forward, out Vector3 right, out float width);
            float half = width * 0.5f + 1.1f;
            const float height = 5.4f;
            const float radius = 0.42f;
            builder.Matrix = Matrix4x4.TRS(centre, Quaternion.LookRotation(forward, Vector3.up), Vector3.one);
            builder.Phase = 0f;

            // Legs and a rounded top as one pipe, banded in the event colour and white.
            var points = new List<Vector3>();
            var radii = new List<float>();
            const int cornerSteps = 6;
            const float corner = 1.3f;
            points.Add(new Vector3(-half, -0.3f, 0f));
            points.Add(new Vector3(-half, height - corner, 0f));
            for (int i = 1; i <= cornerSteps; i++)
            {
                float a = i / (float)cornerSteps * Mathf.PI * 0.5f;
                points.Add(new Vector3(-half + corner * (1f - Mathf.Cos(a)), height - corner + corner * Mathf.Sin(a), 0f));
            }

            for (int i = cornerSteps - 1; i >= 0; i--)
            {
                float a = i / (float)cornerSteps * Mathf.PI * 0.5f;
                points.Add(new Vector3(half - corner * (1f - Mathf.Cos(a)), height - corner + corner * Mathf.Sin(a), 0f));
            }

            points.Add(new Vector3(half, -0.3f, 0f));
            for (int i = 0; i < points.Count; i++)
            {
                radii.Add(radius);
            }

            builder.Pipe(points, radii, 12, roadsideEvent.Colour, roadsideEvent.Colour);
            foreach (int side in new[] { -1, 1 })
            {
                builder.Tube(new Vector3(side * half, 1.1f, 0f), new Vector3(side * half, 1.9f, 0f), radius + 0.02f, radius + 0.02f, 12, WorldContext.OffWhite, WorldContext.OffWhite, 0f, 0f, false, false);
                builder.Tube(new Vector3(side * half, -0.3f, 0f), new Vector3(side * half, 0.25f, 0f), radius + 0.16f, radius + 0.1f, 12, DarkMetal, DarkMetal);
            }

            // Banner under the top beam.
            float bannerWidth = width * 0.78f;
            // A ZYCLE arch carries the logo alone: a taller banner gives it room with its clear space.
            float bannerHeight = logos != null && roadsideEvent.Label == BrandProps.ZycleArchLabel ? 1.3f : 0.95f;
            float bannerY = height - radius - bannerHeight * 0.5f - 0.05f;
            builder.Box(new Vector3(0f, bannerY, 0f), new Vector3(bannerWidth, bannerHeight, 0.08f), Quaternion.identity, new Color(0.09f, 0.09f, 0.1f));
            builder.Box(new Vector3(0f, bannerY - bannerHeight * 0.5f - 0.04f, 0f), new Vector3(bannerWidth, 0.08f, 0.1f), Quaternion.identity, roadsideEvent.Colour);
            builder.Matrix = Matrix4x4.identity;

            // On a slope the arch leans with the road: the banner, its text and logo follow the arch's own up.
            Vector3 archUp = Quaternion.LookRotation(forward, Vector3.up) * Vector3.up;
            Vector3 bannerCentre = centre + archUp * bannerY;
            Vector2 logo = BrandLogos.ZycleOn(bannerWidth, bannerHeight);
            float clear = logo.y * BrandLogos.ZycleClearShare;
            float textWidth = bannerWidth - logo.x - (2f * clear) - 0.15f;
            bool logoAlone = roadsideEvent.Label == BrandProps.ZycleArchLabel;
            if (logos == null || (!logoAlone && textWidth < 1.6f))
            {
                context.AddText(parent, roadsideEvent.Label, bannerCentre - forward * 0.06f, -forward, bannerHeight * 0.7f, bannerWidth * 0.9f, WorldContext.OffWhite);
                context.AddText(parent, roadsideEvent.Label, bannerCentre + forward * 0.06f, forward, bannerHeight * 0.7f, bannerWidth * 0.9f, WorldContext.OffWhite);
                return;
            }

            foreach (int face in new[] { -1, 1 })
            {
                // The reader of face -1 rides towards the arch: their right is the road's right.
                Vector3 facing = forward * face;
                Vector3 readerRight = right * -face;
                if (logoAlone)
                {
                    logos.Add(BrandLogos.Logo.ZycleOnDark, context.FarLayer, bannerCentre + facing * 0.05f, facing, archUp, logo.x, logo.y);
                    continue;
                }

                float logoOffset = (-bannerWidth * 0.5f) + clear + (logo.x * 0.5f);
                float textOffset = (logo.x + (2f * clear) - 0.15f) * 0.5f;
                logos.Add(BrandLogos.Logo.ZycleOnDark, context.FarLayer, bannerCentre + facing * 0.05f + readerRight * logoOffset, facing, archUp, logo.x, logo.y);
                context.AddText(parent, roadsideEvent.Label, bannerCentre + facing * 0.06f + readerRight * textOffset, facing, bannerHeight * 0.7f, textWidth, WorldContext.OffWhite);
            }
        }

        /// <summary>
        /// Crowd barriers on both sides around an event. With logos every barrier is a Zycle fence panel: the
        /// logo on white and on black by turns, at every arch (no plain red panels). Without the logo
        /// textures some barriers get a white or black panel.
        /// </summary>
        private static void Barriers(WorldContext context, WorldMeshBuilder builder, in RoadsideEvent roadsideEvent, System.Random random, BrandLogos? logos, IReadOnlyList<RoadsideEvent> fenced)
        {
            const float unit = 2.3f;
            const float top = 1.05f;
            const float bottom = 0.2f;
            Vector2 logo = BrandLogos.ZycleOn(unit - 0.1f, top - bottom - 0.06f);
            int panelIndex = 0;
            for (float offset = -roadsideEvent.CrowdBeforeM; offset < roadsideEvent.CrowdAfterM; offset += unit + 0.08f)
            {
                double s = roadsideEvent.S + offset;
                if (!context.Track.IsClosedLoop && (s < context.Track.FirstS + 1.0 || s > context.Track.LastS - 1.0))
                {
                    continue;
                }

                if (Fenced(context.Track, fenced, s, unit))
                {
                    // An earlier event (the line first) already has barriers here: two in one place show through each other.
                    continue;
                }

                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 a = context.RoadPoint(s, 0f, out _, out Vector3 right, out float width);
                    float lateral = side * (width * 0.5f + 0.75f);
                    a += right * lateral;
                    Vector3 b = context.RoadPoint(s + unit, lateral, out _, out _, out _);
                    Vector3 along = b - a;
                    if (along.sqrMagnitude < 0.01f)
                    {
                        continue;
                    }

                    Quaternion rotation = Quaternion.LookRotation(along.normalized, Vector3.up);
                    builder.Matrix = Matrix4x4.TRS(a, rotation, Vector3.one);
                    if (logos == null)
                    {
                        bool panel = random.NextDouble() < 0.4;
                        Barrier(builder, unit, panel ? (random.NextDouble() < 0.5 ? DarkPanel : WorldContext.OffWhite) : (Color?)null);
                        continue;
                    }

                    // White and black by turns along each side, the two sides staggered; the logo on the face towards the road.
                    bool dark = (panelIndex + (side > 0 ? 1 : 0)) % 2 == 1;
                    Barrier(builder, unit, dark ? DarkPanel : WorldContext.OffWhite);
                    Vector3 facing = rotation * Vector3.right * -side;
                    Vector3 centre = a + rotation * new Vector3(0f, (top + bottom) * 0.5f, unit * 0.5f) + facing * 0.025f;
                    logos.Add(dark ? BrandLogos.Logo.ZycleOnDark : BrandLogos.Logo.ZycleOnLight, context.NearLayer, centre, facing, rotation * Vector3.up, logo.x, logo.y);
                }

                panelIndex++;
            }

            builder.Matrix = Matrix4x4.identity;
        }

        /// <summary>True when a barrier starting at <paramref name="s"/> would stand inside the barriers of one of <paramref name="fenced"/>.</summary>
        private static bool Fenced(RouteTrack track, IReadOnlyList<RoadsideEvent> fenced, double s, float unit)
        {
            double lap = track.LastS - track.FirstS;
            foreach (RoadsideEvent other in fenced)
            {
                double d = s - other.S;
                if (track.IsClosedLoop)
                {
                    d -= lap * Math.Round(d / lap);
                }

                if (d > -other.CrowdBeforeM - unit && d < other.CrowdAfterM + 0.1)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>One barrier along +z from the origin: a frame of tubes, bars and two feet, or a covered panel.</summary>
        private static void Barrier(WorldMeshBuilder builder, float length, Color? panel)
        {
            const float top = 1.05f;
            const float bottom = 0.2f;
            const float tube = 0.018f;
            builder.Tube(new Vector3(0f, top, 0f), new Vector3(0f, top, length), tube, tube, 5, Metal, Metal, 0f, 0f, true, true);
            builder.Tube(new Vector3(0f, bottom, 0f), new Vector3(0f, bottom, length), tube, tube, 5, Metal, Metal, 0f, 0f, true, true);
            builder.Tube(new Vector3(0f, 0f, 0.02f), new Vector3(0f, top, 0.02f), tube, tube, 5, Metal, Metal, 0f, 0f, false, false);
            builder.Tube(new Vector3(0f, 0f, length - 0.02f), new Vector3(0f, top, length - 0.02f), tube, tube, 5, Metal, Metal, 0f, 0f, false, false);
            builder.Box(new Vector3(0f, 0.015f, 0.02f), new Vector3(0.5f, 0.03f, 0.05f), Quaternion.identity, Metal);
            builder.Box(new Vector3(0f, 0.015f, length - 0.02f), new Vector3(0.5f, 0.03f, 0.05f), Quaternion.identity, Metal);
            if (panel.HasValue)
            {
                builder.Box(new Vector3(0f, (top + bottom) * 0.5f, length * 0.5f), new Vector3(0.03f, top - bottom - 0.06f, length - 0.1f), Quaternion.identity, panel.Value);
                return;
            }

            const int bars = 9;
            for (int i = 1; i <= bars; i++)
            {
                float z = i / (float)(bars + 1) * length;
                builder.Tube(new Vector3(0f, bottom, z), new Vector3(0f, top, z), 0.008f, 0.008f, 4, Metal, Metal, 0f, 0f, false, false);
            }
        }

        /// <summary>A line of pennants across the road between two poles.</summary>
        private static void Bunting(WorldContext context, WorldMeshBuilder solid, WorldMeshBuilder cloth, double s, System.Random random)
        {
            if (!context.Track.IsClosedLoop && (s < context.Track.FirstS + 2.0 || s > context.Track.LastS - 2.0))
            {
                return;
            }

            Vector3 centre = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
            float half = width * 0.5f + 1.6f;
            const float poleHeight = 5.6f;
            Vector3 left = centre - right * half;
            Vector3 rightEnd = centre + right * half;
            left.y = Mathf.Min(left.y, context.Ground(left.x, left.z));
            rightEnd.y = Mathf.Min(rightEnd.y, context.Ground(rightEnd.x, rightEnd.z));
            solid.Matrix = Matrix4x4.identity;
            solid.Tube(left, new Vector3(left.x, centre.y + poleHeight, left.z), 0.05f, 0.035f, 6, DarkMetal, DarkMetal);
            solid.Tube(rightEnd, new Vector3(rightEnd.x, centre.y + poleHeight, rightEnd.z), 0.05f, 0.035f, 6, DarkMetal, DarkMetal);

            // The string sags in the middle; one pennant every 45 cm.
            Vector3 from = new Vector3(left.x, centre.y + poleHeight - 0.05f, left.z);
            Vector3 to = new Vector3(rightEnd.x, centre.y + poleHeight - 0.05f, rightEnd.z);
            float span = Vector3.Distance(from, to);
            int pennants = Mathf.Max(4, Mathf.FloorToInt(span / 0.45f));
            Vector3 step = (to - from) / pennants;
            Vector3 stepDirection = step.normalized;
            var previous = from;
            int colourOffset = random.Next(BuntingColours.Length);
            for (int i = 0; i < pennants; i++)
            {
                float f0 = i / (float)pennants;
                float f1 = (i + 1) / (float)pennants;
                Vector3 p0 = from + (to - from) * f0 + Vector3.down * (Sag(f0) * 0.9f);
                Vector3 p1 = from + (to - from) * f1 + Vector3.down * (Sag(f1) * 0.9f);
                solid.Tube(previous, p1, 0.006f, 0.006f, 3, DarkMetal, DarkMetal, 0f, 0f, false, false);
                previous = p1;
                cloth.Phase = (float)random.NextDouble() * 6.28f;
                cloth.Cloth(p0, Vector3.down * 0.42f, stepDirection * (span / pennants) * 0.92f, 2, BuntingColours[(i + colourOffset) % BuntingColours.Length], BuntingColours[(i + colourOffset) % BuntingColours.Length], 1f);
            }

            _ = forward;
        }

        private static float Sag(float f)
        {
            return 4f * f * (1f - f);
        }

        /// <summary>A white stone with a red cap and the kilometre on the face the rider sees, every kilometre (every 500 m on short routes).</summary>
        private static int KilometreStones(WorldContext context, Transform parent, WorldMeshBuilder builder)
        {
            RouteTrack track = context.Track;
            double length = track.LastS - track.FirstS;
            double spacing = length < 4000.0 ? 500.0 : 1000.0;
            int count = 0;
            for (double s = track.FirstS + spacing; s < track.LastS - 30.0; s += spacing)
            {
                Vector3 p = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
                p += right * (width * 0.5f + 1.15f);
                if (context.Repeated(s) || context.NearFork(p, 30f))
                {
                    continue;
                }

                p.y = Mathf.Min(p.y, context.Ground(p.x, p.z) + 0.05f);
                builder.Matrix = Matrix4x4.TRS(p, Quaternion.LookRotation(forward, Vector3.up), Vector3.one);
                builder.Box(new Vector3(0f, 0.3f, 0f), new Vector3(0.42f, 0.6f, 0.2f), Quaternion.identity, Stone);
                builder.Blob(new Vector3(0f, 0.6f, 0f), new Vector3(0.21f, 0.14f, 0.1f), 10, 6, WorldContext.ZycleRed, WorldContext.ZycleRed);
                builder.Matrix = Matrix4x4.identity;
                double km = (s - track.FirstS) / 1000.0;
                string text = spacing < 1000.0 ? km.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : km.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                context.AddText(parent, "KM\n" + text, p + Vector3.up * 0.3f - forward * 0.105f, -forward, 0.17f, 0.4f, new Color(0.1f, 0.1f, 0.12f));
                count++;
            }

            return count;
        }

        /// <summary>Steel guard rails along stretches where the ground falls away beside the road or the road bends hard (outer side).</summary>
        private static int GuardRails(WorldContext context, WorldMeshBuilder builder, IReadOnlyList<RoadsideEvent> events)
        {
            RouteTrack track = context.Track;
            const float step = 4f;
            int spans = 0;
            int budget = Mathf.RoundToInt(6000 * context.Density);
            builder.Matrix = Matrix4x4.identity;
            foreach (int side in new[] { -1, 1 })
            {
                int run = 0;
                for (double s = track.FirstS + 8.0; s < track.LastS - 8.0 && spans < budget; s += step)
                {
                    Vector3 road = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
                    float lateral = side * (width * 0.5f + 0.85f);
                    Vector3 probe = road + right * (side * (width * 0.5f + 9f));
                    float drop = road.y - context.Ground(probe.x, probe.z);
                    context.RoadPoint(s + 12.0, 0f, out Vector3 ahead, out _, out _);
                    float turn = Vector3.SignedAngle(forward, ahead, Vector3.up);
                    bool outerOfBend = Mathf.Abs(turn) > 9f && Mathf.Sign(turn) != side;
                    if (drop > 1.6f || outerOfBend)
                    {
                        // A rail runs on for three spans past the need, so it never appears as a lone piece.
                        run = 3;
                    }

                    if (run <= 0)
                    {
                        continue;
                    }

                    run--;
                    if (context.Repeated(s) || Fenced(track, events, s, step))
                    {
                        // Around an arch the crowd barriers stand on the rail's line and keep the riders in.
                        continue;
                    }

                    Vector3 a = road + right * lateral;
                    Vector3 outside = a + right * (side * 4f);
                    context.Probe(a.x, a.z, out float toRoad);
                    context.Probe(outside.x, outside.z, out float outsideToRoad);
                    if (toRoad < Mathf.Abs(lateral) - 0.3f || outsideToRoad < Mathf.Abs(lateral) + 3.7f || context.NearFork(a, 30f) || context.NearPlaceTurn(a))
                    {
                        // Another road meets this one here (a fork, a hairpin's other leg, a turn at a place): no rail across it.
                        continue;
                    }

                    Vector3 b = context.RoadPoint(s + step, lateral, out _, out _, out _);
                    if (context.NearFork(b, 30f) || context.NearPlaceTurn(b))
                    {
                        // Both ends of a span are tested, so no span reaches into a junction.
                        continue;
                    }

                    Vector3 along = b - a;
                    float spanLength = along.magnitude;
                    if (spanLength < 0.5f)
                    {
                        continue;
                    }

                    Quaternion rotation = Quaternion.LookRotation(along / spanLength, Vector3.up);
                    builder.Box(a + Vector3.up * 0.3f, new Vector3(0.09f, 0.75f, 0.09f), rotation, Metal);
                    builder.Box((a + b) * 0.5f + Vector3.up * 0.56f - (rotation * Vector3.right) * (side * 0.07f), new Vector3(0.04f, 0.3f, spanLength + 0.02f), rotation, Metal);
                    RailEndsForTests?.Add(a);
                    RailEndsForTests?.Add(b);
                    spans++;
                }
            }

            return spans;
        }

        /// <summary>A white lighthouse with red bands where the land meets the sea, at the most seaward point of the route.</summary>
        private static int Lighthouse(WorldContext context, Transform parent)
        {
            IReadOnlyList<RouteSample> samples = context.Track.Samples;
            int best = 0;
            float bestReach = float.MinValue;
            for (int i = 0; i < samples.Count; i += 4)
            {
                float reach = ((float)samples[i].X - context.Centre.x) * context.SeaDirection.x + ((float)samples[i].Z - context.Centre.z) * context.SeaDirection.y;
                if (reach > bestReach)
                {
                    bestReach = reach;
                    best = i;
                }
            }

            var p = new Vector3((float)samples[best].X, 0f, (float)samples[best].Z);
            var seaward = new Vector3(context.SeaDirection.x, 0f, context.SeaDirection.y);
            var along = new Vector3(-seaward.z, 0f, seaward.x);
            p += along * 70f;
            Vector3 spot = p;
            bool found = false;
            for (float d = 20f; d < 400f; d += 5f)
            {
                Vector3 q = p + seaward * d;
                if (context.Ground(q.x, q.z) < context.ShoreY)
                {
                    spot = p + seaward * Mathf.Max(20f, d - 12f);
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return 0;
            }

            spot.y = context.Ground(spot.x, spot.z) - 0.4f;
            var builder = new WorldMeshBuilder();
            var white = new Color(0.94f, 0.93f, 0.9f);
            var rock = new Color(0.55f, 0.52f, 0.47f);
            builder.Blob(new Vector3(0f, 0.2f, 0f), new Vector3(7f, 2.2f, 6f), 14, 8, rock * 0.8f, rock, 0.25f, 3.1f);
            builder.Tube(new Vector3(0f, 1.2f, 0f), new Vector3(0f, 3.2f, 0f), 3.3f, 3.1f, 20, white * 0.92f, white);
            builder.Tube(new Vector3(0f, 3.2f, 0f), new Vector3(0f, 21f, 0f), 2.5f, 1.7f, 20, white, white);
            builder.Tube(new Vector3(0f, 8.5f, 0f), new Vector3(0f, 11.5f, 0f), 2.23f, 2.1f, 20, WorldContext.ZycleRed, WorldContext.ZycleRed, 0f, 0f, false, false);
            builder.Tube(new Vector3(0f, 15.5f, 0f), new Vector3(0f, 18.5f, 0f), 1.97f, 1.84f, 20, WorldContext.ZycleRed, WorldContext.ZycleRed, 0f, 0f, false, false);
            builder.Tube(new Vector3(0f, 21f, 0f), new Vector3(0f, 21.3f, 0f), 2.4f, 2.4f, 20, DarkMetal, DarkMetal, 0f, 0f, true, true);
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                var post = new Vector3(Mathf.Cos(a) * 2.3f, 21.3f, Mathf.Sin(a) * 2.3f);
                builder.Tube(post, post + Vector3.up * 1f, 0.03f, 0.03f, 4, DarkMetal, DarkMetal, 0f, 0f, false, false);
            }

            builder.Cone(new Vector3(0f, 23.6f, 0f), Vector3.up, 1.7f, 1.5f, 16, WorldContext.ZycleRed, WorldContext.ZycleRed * 0.8f);
            builder.Blob(new Vector3(0f, 25.2f, 0f), new Vector3(0.22f, 0.22f, 0.22f), 8, 6, DarkMetal, DarkMetal);
            GameObject tower = context.AddMesh(parent, "Lighthouse", builder.ToMesh("Lighthouse"), context.Solid, context.FarLayer);
            tower.transform.position = spot;

            var lantern = new WorldMeshBuilder();
            lantern.Tube(new Vector3(0f, 21.3f, 0f), new Vector3(0f, 23.6f, 0f), 1.35f, 1.35f, 16, new Color(1f, 0.93f, 0.7f), new Color(1f, 0.97f, 0.85f), 0f, 0f, false, false);
            context.AddMesh(tower.transform, "Lantern", lantern.ToMesh("Lantern"), context.Glow, context.FarLayer, false);
            return 1;
        }
    }
}

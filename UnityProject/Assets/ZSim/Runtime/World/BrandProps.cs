#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The logo quads of the ride world, gathered while the props are built and merged into one mesh per logo
    /// and layer: the textures come from the original brand files (tools/brand-textures.ps1), drawn by the run-time
    /// shader WorldBrand on a quad a little in front of their board, banner or flag. One material per logo version, shared
    /// by every ride.
    /// </summary>
    public sealed class BrandLogos
    {
        public const string ShaderResource = "WorldBrand";

        /// <summary>The Zycle logo's clear space, M (the letter height of ZYCLE), as a share of the logo's height.</summary>
        public const float ZycleClearShare = 0.45f;

        public enum Logo
        {
            /// <summary>Version 3: red symbol, ZYCLE in black; on white or light grey.</summary>
            ZycleOnLight = 0,

            /// <summary>Version 4: red symbol, ZYCLE in white; on black or dark grey.</summary>
            ZycleOnDark = 1,

            /// <summary>RooDol in white, on black.</summary>
            RoodolWhite = 2,

            /// <summary>RooDol in black, on white.</summary>
            RoodolBlack = 3,
        }

        private static readonly string[] Textures = { "BrandZycleOnLight", "BrandZycleOnDark", "BrandRoodol", "BrandRoodol" };
        private static readonly Material?[] Materials = new Material?[4];

        private readonly Dictionary<(Logo, int), Quads> quads = new Dictionary<(Logo, int), Quads>();

        private sealed class Quads
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
        }

        /// <summary>The number of logos added.</summary>
        public int Count { get; private set; }

        /// <summary>Width over height of a logo's texture.</summary>
        public static float Aspect(Logo logo)
        {
            return logo == Logo.ZycleOnLight || logo == Logo.ZycleOnDark ? 4f : 2f;
        }

        /// <summary>The largest Zycle logo a board of this size holds with its clear space on every side.</summary>
        public static Vector2 ZycleOn(float boardWidthM, float boardHeightM)
        {
            float height = Mathf.Min(boardHeightM / (1f + (2f * ZycleClearShare)), boardWidthM / (4f + (2f * ZycleClearShare)));
            return new Vector2(height * 4f, height);
        }

        /// <summary>The materials, made once and shared; false when the shader or a texture is not in the build.</summary>
        public static bool Ready()
        {
            for (int i = 0; i < Materials.Length; i++)
            {
                if (Materials[i] != null)
                {
                    continue;
                }

                Shader? shader = Resources.Load<Shader>(ShaderResource);
                Texture2D? texture = Resources.Load<Texture2D>(Textures[i]);
                if (shader == null || !shader.isSupported || texture == null)
                {
                    return false;
                }

                texture.wrapMode = TextureWrapMode.Clamp;
                texture.anisoLevel = 4;
                var material = new Material(shader) { name = "Brand " + (Logo)i, mainTexture = texture };
                material.SetTexture("_BaseMap", texture);
                bool black = (Logo)i == Logo.RoodolBlack;
                material.SetColor("_BaseColor", black ? new Color(0.06f, 0.06f, 0.07f) : Color.white);
                material.SetFloat("_Solid", black ? 1f : 0f);
                Materials[i] = material;
            }

            return true;
        }

        /// <summary>
        /// A logo on a board: centred on <paramref name="centre"/>, read from the side <paramref name="facing"/> points to,
        /// upright along <paramref name="up"/>.
        /// </summary>
        public void Add(Logo logo, int layer, Vector3 centre, Vector3 facing, Vector3 up, float widthM, float heightM)
        {
            if (!quads.TryGetValue((logo, layer), out Quads? q))
            {
                q = new Quads();
                quads.Add((logo, layer), q);
            }

            // The reader looks along -facing; their right is facing x up (Unity is left-handed).
            Vector3 right = Vector3.Cross(facing, up).normalized * (widthM * 0.5f);
            Vector3 top = up.normalized * (heightM * 0.5f);
            int first = q.Vertices.Count;
            q.Vertices.Add(centre - right - top);
            q.Vertices.Add(centre - right + top);
            q.Vertices.Add(centre + right + top);
            q.Vertices.Add(centre + right - top);
            for (int k = 0; k < 4; k++)
            {
                q.Normals.Add(facing);
            }

            q.Uvs.Add(new Vector2(0f, 0f));
            q.Uvs.Add(new Vector2(0f, 1f));
            q.Uvs.Add(new Vector2(1f, 1f));
            q.Uvs.Add(new Vector2(1f, 0f));
            q.Triangles.Add(first);
            q.Triangles.Add(first + 1);
            q.Triangles.Add(first + 2);
            q.Triangles.Add(first);
            q.Triangles.Add(first + 2);
            q.Triangles.Add(first + 3);
            Count++;
        }

        /// <summary>Makes one mesh object per logo and layer under <paramref name="parent"/>; returns how many.</summary>
        public int Finish(WorldContext context, Transform parent)
        {
            int made = 0;
            foreach (KeyValuePair<(Logo Logo, int Layer), Quads> entry in quads)
            {
                Material? material = Materials[(int)entry.Key.Logo];
                if (material == null || entry.Value.Vertices.Count == 0)
                {
                    continue;
                }

                var mesh = new Mesh { name = "Logos " + entry.Key.Logo };
                mesh.indexFormat = entry.Value.Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(entry.Value.Vertices);
                mesh.SetNormals(entry.Value.Normals);
                mesh.SetUVs(0, entry.Value.Uvs);
                mesh.SetTriangles(entry.Value.Triangles, 0);
                mesh.RecalculateBounds();
                context.AddMesh(parent, mesh.name, mesh, material, entry.Key.Layer, false);
                made++;
            }

            quads.Clear();
            return made;
        }
    }

    /// <summary>
    /// The Zycle and RooDol branding of the ridden route: where it goes comes from the core
    /// rules (<see cref="BrandPlacement"/>); here the extra ZYCLE arches join the route's events (the roadside builds them,
    /// their barriers and crowds), and the flags at the start and finish and the RooDol boards are built.
    /// </summary>
    public static class BrandProps
    {
        private static readonly Color Black = new Color(0.06f, 0.06f, 0.07f);
        private static readonly Color DarkMetal = new Color(0.2f, 0.21f, 0.23f);
        private static readonly Color BoardBack = new Color(0.42f, 0.43f, 0.45f);

        /// <summary>The label of an extra arch: the logo alone on its banner.</summary>
        public const string ZycleArchLabel = "ZYCLE";

        /// <summary>The brand pieces of the route, placed by the core rules from the route's events, villages, forks and repeats.</summary>
        public static List<BrandItem> Plan(WorldContext context, IReadOnlyList<RoadsideEvent> events)
        {
            RouteTrack track = context.Track;
            var arches = new List<double>();
            var summits = new List<double>();
            foreach (RoadsideEvent roadsideEvent in events)
            {
                arches.Add(roadsideEvent.S);
                if (roadsideEvent.Label == "KOM" || roadsideEvent.Label == "SUMMIT")
                {
                    summits.Add(roadsideEvent.S);
                }
            }

            var villages = new List<(double, double)>(context.Villages);
            if (!float.IsNaN(context.VillageCentreS))
            {
                villages.Add((context.VillageCentreS - (context.VillageLengthM * 0.5), context.VillageCentreS + (context.VillageLengthM * 0.5)));
            }
            else if (villages.Count == 0 && context.Theme == RouteWorldTheme.City)
            {
                // A town route is a village end to end.
                villages.Add((track.FirstS, track.LastS));
            }

            var forks = new List<(double, double)>(context.Forks.Count);
            foreach (Vector3 fork in context.Forks)
            {
                forks.Add((fork.x, fork.z));
            }

            return BrandPlacement.Place(new BrandPlacementInput(track, context.Seed)
            {
                Arches = arches,
                Summits = summits,
                Villages = villages,
                Forks = forks,
                Repeated = context.Repeated,
            });
        }

        /// <summary>The extra ZYCLE arches as roadside events, with a small crowd and barriers.</summary>
        public static void AddArches(List<RoadsideEvent> events, IReadOnlyList<BrandItem> items)
        {
            foreach (BrandItem item in items)
            {
                if (item.Kind == BrandKind.ZycleArch)
                {
                    events.Add(new RoadsideEvent(item.S, ZycleArchLabel, WorldContext.ZycleRed, 20f, 10f, 0.3f));
                }
            }
        }

        /// <summary>Builds the flags at the start and finish and the RooDol boards; returns the number of pieces.</summary>
        public static int Build(WorldContext context, Transform parent, IReadOnlyList<RoadsideEvent> events, IReadOnlyList<BrandItem> items, BrandLogos logos)
        {
            var near = new WorldMeshBuilder();
            var far = new WorldMeshBuilder();
            int count = 0;
            for (int i = 0; i < events.Count; i++)
            {
                if (RoadsideProps.IsLine(events[i], i))
                {
                    count += Flags(context, near, logos, events[i]);
                }
            }

            int board = 0;
            foreach (BrandItem item in items)
            {
                if (!item.IsRoodol)
                {
                    continue;
                }

                // White on black and black on white by turns.
                bool dark = board++ % 2 == 0;
                bool built = item.Kind == BrandKind.RoodolAFrame
                    ? AFrame(context, near, logos, item, dark)
                    : LargeBoard(context, far, logos, item, dark);
                count += built ? 1 : 0;
            }

            if (near.VertexCount > 0)
            {
                context.AddMesh(parent, "Brand", near.ToMesh("Brand"), context.Solid, context.NearLayer);
            }

            if (far.VertexCount > 0)
            {
                context.AddMesh(parent, "BrandFar", far.ToMesh("BrandFar"), context.Solid, context.FarLayer);
            }

            return count;
        }

        /// <summary>Two flags on poles each side of the road before the start or finish line, white with the logo on both faces.</summary>
        private static int Flags(WorldContext context, WorldMeshBuilder builder, BrandLogos logos, in RoadsideEvent line)
        {
            RouteTrack track = context.Track;
            const float poleHeight = 4.8f;
            const float flagWidth = 2.3f;
            const float flagHeight = 0.95f;
            Vector2 logo = BrandLogos.ZycleOn(flagWidth, flagHeight);
            int count = 0;
            foreach (float before in new[] { 6f, 16f })
            {
                double s = line.S - line.CrowdBeforeM - before;
                if (!track.IsClosedLoop && s < track.FirstS + 2.0)
                {
                    continue;
                }

                s = context.WrapS(s);
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 road = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
                    Vector3 foot = road + right * (side * (width * 0.5f + 1.0f));
                    context.Probe(foot.x, foot.z, out float toRoad);
                    if (toRoad < width * 0.5f + 0.6f || context.NearFork(foot, 25f))
                    {
                        continue;
                    }

                    foot.y = Mathf.Min(road.y, context.Ground(foot.x, foot.z));
                    builder.Matrix = Matrix4x4.identity;
                    builder.Tube(foot, foot + Vector3.up * (road.y - foot.y + poleHeight), 0.045f, 0.035f, 6, DarkMetal, DarkMetal);

                    // The flag turns towards the riders coming and towards the road, and hangs out from the pole away from it.
                    // Flags and poles stand plumb on a slope: the facing is levelled.
                    Vector3 facing = Vector3.ProjectOnPlane((-forward * 0.8f) - (right * (side * 0.6f)), Vector3.up).normalized;
                    Vector3 along = Vector3.Cross(Vector3.up, facing).normalized;
                    if (Vector3.Dot(along, right * side) < 0f)
                    {
                        along = -along;
                    }

                    Vector3 centre = new Vector3(foot.x, road.y + poleHeight - 0.1f - (flagHeight * 0.5f), foot.z) + along * (0.06f + (flagWidth * 0.5f));
                    Quaternion rotation = Quaternion.LookRotation(facing, Vector3.up);
                    builder.Box(centre, new Vector3(flagWidth, flagHeight, 0.02f), rotation, WorldContext.OffWhite);
                    builder.Tube(centre + Vector3.up * (flagHeight * 0.5f + 0.02f) - along * (flagWidth * 0.5f + 0.06f), centre + Vector3.up * (flagHeight * 0.5f + 0.02f) + along * (flagWidth * 0.5f), 0.015f, 0.015f, 4, DarkMetal, DarkMetal, 0f, 0f, false, false);
                    logos.Add(BrandLogos.Logo.ZycleOnLight, context.NearLayer, centre + facing * 0.012f, facing, Vector3.up, logo.x, logo.y);
                    logos.Add(BrandLogos.Logo.ZycleOnLight, context.NearLayer, centre - facing * 0.012f, -facing, Vector3.up, logo.x, logo.y);
                    count++;
                }
            }

            builder.Matrix = Matrix4x4.identity;
            return count;
        }

        /// <summary>A RooDol A-frame board on the verge or the pavement, one face to each direction of travel.</summary>
        private static bool AFrame(WorldContext context, WorldMeshBuilder builder, BrandLogos logos, in BrandItem item, bool dark)
        {
            const float panelWidth = 0.9f;
            const float panelHeight = 0.85f;
            const float tilt = 12f;
            foreach (int side in new[] { item.Side, -item.Side })
            {
                Vector3 road = context.RoadPoint(item.S, 0f, out Vector3 forward, out Vector3 right, out float width);
                Vector3 p = road + right * (side * (width * 0.5f + 0.9f));
                if (!Free(context, p, width * 0.5f + 0.6f, 0.7f, Footprint.Building | Footprint.Street))
                {
                    continue;
                }

                p.y = Mathf.Min(road.y, context.Ground(p.x, p.z) + 0.02f);
                Quaternion frame = Quaternion.LookRotation(forward, Vector3.up);
                foreach (int face in new[] { -1, 1 })
                {
                    // Face -1 meets the riders coming, face +1 those going the other way; each leans back from its readers.
                    Quaternion rotation = frame * Quaternion.Euler(face * -tilt, 0f, 0f);
                    Vector3 normal = rotation * new Vector3(0f, 0f, face);
                    Vector3 up = rotation * Vector3.up;
                    Vector3 centre = p + frame * new Vector3(0f, 0.08f + (panelHeight * 0.5f * Mathf.Cos(tilt * Mathf.Deg2Rad)), face * 0.1f);
                    builder.Box(centre, new Vector3(panelWidth, panelHeight, 0.03f), rotation, dark ? Black : WorldContext.OffWhite);
                    float logoWidth = panelWidth * 0.86f;
                    logos.Add(dark ? BrandLogos.Logo.RoodolWhite : BrandLogos.Logo.RoodolBlack, context.NearLayer, centre + normal * 0.017f, normal, up, logoWidth, logoWidth * 0.5f);
                }

                return true;
            }

            return false;
        }

        /// <summary>A large RooDol board on two legs set back from the road, turned towards the riders coming.</summary>
        private static bool LargeBoard(WorldContext context, WorldMeshBuilder builder, BrandLogos logos, in BrandItem item, bool dark)
        {
            const float boardWidth = 4f;
            const float boardHeight = 2f;
            const float clearance = 1.1f;
            foreach (int side in new[] { item.Side, -item.Side })
            {
                Vector3 road = context.RoadPoint(item.S, 0f, out Vector3 forward, out Vector3 right, out float width);
                float lateral = width * 0.5f + 3.4f;
                Vector3 p = road + right * (side * lateral);
                if (!Free(context, p, lateral - 1.2f, 2.4f, Footprint.All & ~Footprint.Road))
                {
                    continue;
                }

                float ground = context.Ground(p.x, p.z);
                if (Mathf.Abs(ground - road.y) > 2.2f)
                {
                    // A cutting or a drop: no room for the legs.
                    continue;
                }

                Vector3 facing = Vector3.ProjectOnPlane((-forward * 0.9f) - (right * (side * 0.44f)), Vector3.up).normalized;
                Quaternion rotation = Quaternion.LookRotation(-facing, Vector3.up);
                Vector3 along = rotation * Vector3.right;
                float baseY = Mathf.Max(ground, road.y - 0.4f);
                Vector3 centre = new Vector3(p.x, baseY + clearance + (boardHeight * 0.5f), p.z);
                foreach (int leg in new[] { -1, 1 })
                {
                    // The legs stand behind the board, out of its face.
                    Vector3 foot = new Vector3(p.x, ground - 0.2f, p.z) + along * (leg * boardWidth * 0.32f) - facing * 0.11f;
                    builder.Box((foot + new Vector3(foot.x, centre.y, foot.z)) * 0.5f, new Vector3(0.12f, centre.y - foot.y, 0.12f), rotation, DarkMetal);
                }

                builder.Box(centre, new Vector3(boardWidth + 0.12f, boardHeight + 0.12f, 0.08f), rotation, BoardBack);
                builder.Box(centre + facing * 0.045f, new Vector3(boardWidth, boardHeight, 0.02f), rotation, dark ? Black : WorldContext.OffWhite);
                float logoWidth = boardWidth * 0.86f;
                logos.Add(dark ? BrandLogos.Logo.RoodolWhite : BrandLogos.Logo.RoodolBlack, context.FarLayer, centre + facing * 0.06f, facing, Vector3.up, logoWidth, logoWidth * 0.5f);
                return true;
            }

            return false;
        }

        /// <summary>True when nothing is built at the spot and no other road passes closer than <paramref name="minToRoadM"/>.</summary>
        private static bool Free(WorldContext context, Vector3 p, float minToRoadM, float radiusM, Footprint mask)
        {
            context.Probe(p.x, p.z, out float toRoad);
            if (toRoad < minToRoadM || context.NearFork(p, 25f))
            {
                return false;
            }

            return (context.Footprints?.IsFree(p.x, p.z, radiusM, mask) ?? true)
                && (context.Blocked?.IsFree(p.x, p.z, radiusM, mask) ?? true);
        }
    }
}

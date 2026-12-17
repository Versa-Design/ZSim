#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The boost gates of a split-screen ride: at every gate of the ride engine two flagpoles
    /// stand at the edges of the road, each with a striped flag, and a painted line crosses the road between them.
    /// Built once from the engine's gate list; presentation only (the engine decides who passed and what they got).
    /// </summary>
    public static class BoostGates
    {
        /// <summary>The colour that says "boost" in the world and in the HUD.</summary>
        public static readonly Color Colour = new Color(0.1f, 0.78f, 0.86f);

        private static readonly Color Pole = new Color(0.9f, 0.9f, 0.88f);
        private static readonly Color Foot = new Color(0.2f, 0.21f, 0.23f);

        private const float PoleHeightM = 6.2f;
        private const float FlagLengthM = 2.6f;
        private const float FlagHeightM = 1.5f;

        /// <summary>Builds the gates at the route positions <paramref name="gates"/>; returns how many were made.</summary>
        public static int Build(WorldContext context, Transform parent, IReadOnlyList<double> gates)
        {
            if (gates.Count == 0 || context.Solid == null)
            {
                return 0;
            }

            var solid = new WorldMeshBuilder();
            var cloth = new WorldMeshBuilder();
            var random = new System.Random(context.Seed + 811);
            for (int i = 0; i < gates.Count; i++)
            {
                Gate(context, solid, cloth, gates[i], random);
            }

            // On the far layer, like the arches: a rider sees the next gate from a long way off and can race for it.
            context.AddMesh(parent, "Boost gates", solid.ToMesh("Boost gates"), context.Solid, context.FarLayer);
            if (cloth.VertexCount > 0)
            {
                context.AddMesh(parent, "Boost flags", cloth.ToMesh("Boost flags"), context.Cloth ?? context.Solid, context.FarLayer, false);
            }

            return gates.Count;
        }

        private static void Gate(WorldContext context, WorldMeshBuilder solid, WorldMeshBuilder cloth, double s, System.Random random)
        {
            Vector3 centre = context.RoadPoint(s, 0f, out Vector3 forward, out Vector3 right, out float width);
            float half = width * 0.5f + 0.55f;
            solid.Matrix = Matrix4x4.identity;
            solid.Phase = 0f;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 foot = centre + right * (side * half);
                float groundY = Mathf.Min(foot.y, context.Ground(foot.x, foot.z));
                var bottom = new Vector3(foot.x, groundY - 0.2f, foot.z);
                var top = new Vector3(foot.x, centre.y + PoleHeightM, foot.z);
                solid.Tube(bottom, new Vector3(foot.x, centre.y + 0.45f, foot.z), 0.22f, 0.14f, 8, Foot, Foot);
                solid.Tube(new Vector3(foot.x, centre.y + 0.4f, foot.z), top, 0.09f, 0.065f, 8, Pole, Pole);
                solid.Blob(top + Vector3.up * 0.1f, new Vector3(0.15f, 0.15f, 0.15f), 8, 5, Colour, Colour);

                // The flag stands out from the pole away from the road, across the riders' line of sight (flying along
                // the road it was edge-on to everybody who rode towards it), striped in the boost colour and white.
                cloth.Matrix = Matrix4x4.identity;
                cloth.Phase = (float)random.NextDouble() * 6.28f;
                Vector3 hoist = top - Vector3.up * (FlagHeightM + 0.08f);
                cloth.Cloth(hoist, right * (side * FlagLengthM), Vector3.up * FlagHeightM, 6, Colour, WorldContext.OffWhite, 0f, 5);
            }

            // The line on the road, a hand above the surface so it never fights the asphalt.
            const float depth = 0.9f;
            Vector3 a = context.RoadPoint(s - depth, -width * 0.5f, out _, out _, out _) + Vector3.up * 0.03f;
            Vector3 b = context.RoadPoint(s - depth, width * 0.5f, out _, out _, out _) + Vector3.up * 0.03f;
            Vector3 c = context.RoadPoint(s + depth, width * 0.5f, out _, out _, out _) + Vector3.up * 0.03f;
            Vector3 d = context.RoadPoint(s + depth, -width * 0.5f, out _, out _, out _) + Vector3.up * 0.03f;
            solid.Quad(a, d, c, b, Colour);
        }
    }
}

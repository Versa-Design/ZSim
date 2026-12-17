#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// A uGUI graphic for the minimap: polylines with mitred joins, filled discs, triangles and diamonds
    /// in vertex colours, in the parent's coordinates (px). Shapes are collected with the Add methods and drawn on
    /// <see cref="Apply"/>, which also fits the graphic's rectangle around them so a clip mask culls it correctly. The
    /// buffers are kept between rebuilds, so drawing the same amount again allocates nothing.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MinimapLines : MaskableGraphic
    {
        /// <summary>uGUI meshes hold at most 65,000 vertices; shapes past this are dropped.</summary>
        public const int MaxVertices = 64000;

        private readonly List<Vector2> positions = new List<Vector2>(256);
        private readonly List<Color32> colours = new List<Color32>(256);
        private readonly List<int> triangles = new List<int>(768);
        private readonly Vector3[] corners = new Vector3[4];
        private Vector2 origin;

        /// <summary>Vertices collected so far (tests and the log).</summary>
        public int VertexCount => positions.Count;

        /// <summary>True when a shape was dropped for want of room.</summary>
        public bool Overflowed { get; private set; }

        /// <summary>Starts a new drawing.</summary>
        public void Clear()
        {
            positions.Clear();
            colours.Clear();
            triangles.Clear();
            Overflowed = false;
        }

        /// <summary>A polyline through the first <paramref name="count"/> points, <paramref name="width"/> px wide.</summary>
        public void AddLine(IReadOnlyList<Vector2> points, int count, float width, Color colour)
        {
            if (count < 2)
            {
                return;
            }

            if (positions.Count + (2 * count) > MaxVertices)
            {
                Overflowed = true;
                return;
            }

            float half = width * 0.5f;
            Color32 c = colour;
            int start = positions.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = points[i];
                Vector2 before = i > 0 ? (p - points[i - 1]) : (points[1] - points[0]);
                Vector2 after = i < count - 1 ? (points[i + 1] - p) : before;
                Vector2 d0 = Direction(before);
                Vector2 d1 = Direction(after);
                Vector2 n0 = new Vector2(-d0.y, d0.x);
                Vector2 n1 = new Vector2(-d1.y, d1.x);
                Vector2 miter = n0 + n1;
                float length = miter.magnitude;
                Vector2 offset;
                if (length < 1e-4f)
                {
                    offset = n0 * half;
                }
                else
                {
                    miter /= length;
                    float cos = Vector2.Dot(miter, n0);
                    offset = miter * Mathf.Min(half / Mathf.Max(cos, 0.25f), half * 2f);
                }

                positions.Add(p + offset);
                positions.Add(p - offset);
                colours.Add(c);
                colours.Add(c);
                if (i > 0)
                {
                    int a = start + (2 * (i - 1));
                    triangles.Add(a);
                    triangles.Add(a + 2);
                    triangles.Add(a + 1);
                    triangles.Add(a + 1);
                    triangles.Add(a + 2);
                    triangles.Add(a + 3);
                }
            }
        }

        /// <summary>A filled disc.</summary>
        public void AddDisc(Vector2 centre, float radius, Color colour, int sides = 20)
        {
            if (positions.Count + sides + 1 > MaxVertices)
            {
                Overflowed = true;
                return;
            }

            Color32 c = colour;
            int middle = positions.Count;
            positions.Add(centre);
            colours.Add(c);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                positions.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                colours.Add(c);
                triangles.Add(middle);
                triangles.Add(middle + 1 + ((i + 1) % sides));
                triangles.Add(middle + 1 + i);
            }
        }

        /// <summary>A filled triangle.</summary>
        public void AddTriangle(Vector2 a, Vector2 b, Vector2 c, Color colour)
        {
            if (positions.Count + 3 > MaxVertices)
            {
                Overflowed = true;
                return;
            }

            Color32 k = colour;
            int first = positions.Count;
            positions.Add(a);
            positions.Add(b);
            positions.Add(c);
            colours.Add(k);
            colours.Add(k);
            colours.Add(k);
            triangles.Add(first);
            triangles.Add(first + 1);
            triangles.Add(first + 2);
        }

        /// <summary>A diamond (a square turned 45°) with the given half diagonal.</summary>
        public void AddDiamond(Vector2 centre, float radius, Color colour)
        {
            AddTriangle(centre + new Vector2(0f, radius), centre + new Vector2(radius, 0f), centre + new Vector2(0f, -radius), colour);
            AddTriangle(centre + new Vector2(0f, radius), centre + new Vector2(0f, -radius), centre + new Vector2(-radius, 0f), colour);
        }

        /// <summary>
        /// Draws what was collected. With <paramref name="fit"/>, the graphic's rectangle (bottom-left pivot) is moved and
        /// sized around the shapes, so a clip mask culls it only when it is really out of view.
        /// </summary>
        public void Apply(bool fit = true)
        {
            if (fit)
            {
                Vector2 min = Vector2.zero;
                Vector2 max = Vector2.zero;
                if (positions.Count > 0)
                {
                    min = positions[0];
                    max = positions[0];
                    for (int i = 1; i < positions.Count; i++)
                    {
                        min = Vector2.Min(min, positions[i]);
                        max = Vector2.Max(max, positions[i]);
                    }
                }

                RectTransform rect = rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.zero;
                rect.pivot = Vector2.zero;
                rect.anchoredPosition = min;
                rect.sizeDelta = Vector2.Max(max - min, Vector2.one);
                origin = min;
            }

            SetVerticesDirty();
        }

        /// <summary>
        /// Culls against the clip mask using all four corners: uGUI's own test spans only two opposite corners, which on a
        /// turned graphic (the heading-up minimap) can be a thin sliver and cull a line that is in view.
        /// </summary>
        public override void Cull(Rect clipRect, bool validRect)
        {
            bool cull = !validRect || !clipRect.Overlaps(CanvasBounds(), true);
            if (canvasRenderer.cull != cull)
            {
                canvasRenderer.cull = cull;
                onCullStateChanged.Invoke(cull);
                OnCullingChanged();
            }
        }

        private Rect CanvasBounds()
        {
            rectTransform.GetWorldCorners(corners);
            Canvas? root = canvas != null ? canvas.rootCanvas : null;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = root != null ? root.transform.worldToLocalMatrix.MultiplyPoint(corners[i]) : corners[i];
                min = Vector2.Min(min, corner);
                max = Vector2.Max(max, corner);
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            UIVertex vertex = UIVertex.simpleVert;
            for (int i = 0; i < positions.Count; i++)
            {
                vertex.position = positions[i] - origin;
                vertex.color = colours[i];
                vh.AddVert(vertex);
            }

            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                vh.AddTriangle(triangles[i], triangles[i + 1], triangles[i + 2]);
            }
        }

        private static Vector2 Direction(Vector2 v)
        {
            float m = v.magnitude;
            return m > 1e-5f ? v / m : Vector2.right;
        }
    }
}

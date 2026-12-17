#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>What covers a cell of the <see cref="WorldFootprints"/> map; a cell can carry several.</summary>
    [System.Flags]
    public enum Footprint : byte
    {
        None = 0,

        /// <summary>The route and the sidewalks along it.</summary>
        Road = 1,

        /// <summary>A generated street (asphalt and its sidewalks).</summary>
        Street = 2,

        /// <summary>A building.</summary>
        Building = 4,

        /// <summary>A paved square, a park or a fountain: no random trees or verge plants.</summary>
        Open = 8,

        All = Road | Street | Building | Open,
    }

    /// <summary>A tree the city asks for at a fixed place (street trees, courtyards, squares, parks).</summary>
    public readonly struct Planting
    {
        public Planting(Vector3 position, PlantKind kind, float scale)
        {
            Position = position;
            Kind = kind;
            Scale = scale;
        }

        public Vector3 Position { get; }

        public PlantKind Kind { get; }

        public float Scale { get; }
    }

    /// <summary>
    /// A 1 m map of the ground the generated city covers (trees once grew through houses), in
    /// tiles of 64 × 64 cells that only exist near the route. The city marks its road band, streets and buildings and
    /// tests each new piece against what is there; the vegetation then only plants where the whole crown has room.
    /// Built once at ride start; nothing here runs per frame.
    /// </summary>
    public sealed class WorldFootprints
    {
        private const float CellM = 1f;
        private const int TileCells = 64;

        private readonly Dictionary<long, byte[]> tiles = new Dictionary<long, byte[]>();
        private readonly List<Planting> plantings = new List<Planting>();

        /// <summary>Trees the city placed itself; the vegetation plants them without the footprint test.</summary>
        public IReadOnlyList<Planting> Plantings => plantings;

        public int TileCount => tiles.Count;

        public void Plant(Vector3 position, PlantKind kind, float scale)
        {
            plantings.Add(new Planting(position, kind, scale));
        }

        /// <summary>
        /// Marks a rectangle on the ground: <paramref name="centre"/>, a unit axis <paramref name="along"/> in the ground
        /// plane with half length <paramref name="halfAlongM"/>, and the half width across it. Cells whose centre lies
        /// inside are marked.
        /// </summary>
        public void Mark(Vector3 centre, Vector3 along, float halfAlongM, float halfAcrossM, Footprint kind)
        {
            Visit(centre, along, halfAlongM, halfAcrossM, (byte)kind, true);
        }

        /// <summary>True when any cell inside the rectangle, shrunk by <paramref name="insetM"/>, carries one of <paramref name="mask"/>.</summary>
        public bool Overlaps(Vector3 centre, Vector3 along, float halfAlongM, float halfAcrossM, Footprint mask, float insetM = 0.5f)
        {
            return Visit(centre, along, halfAlongM - insetM, halfAcrossM - insetM, (byte)mask, false);
        }

        /// <summary>True when no cell within <paramref name="radiusM"/> of the point carries one of <paramref name="mask"/>.</summary>
        public bool IsFree(float x, float z, float radiusM, Footprint mask = Footprint.All)
        {
            int x0 = Cell(x - radiusM);
            int x1 = Cell(x + radiusM);
            int z0 = Cell(z - radiusM);
            int z1 = Cell(z + radiusM);
            float r2 = (radiusM + CellM * 0.5f) * (radiusM + CellM * 0.5f);
            for (int cz = z0; cz <= z1; cz++)
            {
                float dz = (cz + 0.5f) * CellM - z;
                for (int cx = x0; cx <= x1; cx++)
                {
                    float dx = (cx + 0.5f) * CellM - x;
                    if (dx * dx + dz * dz <= r2 && (Get(cx, cz) & (byte)mask) != 0)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>What covers the cell under a point.</summary>
        public Footprint At(float x, float z)
        {
            return (Footprint)Get(Cell(x), Cell(z));
        }

        private bool Visit(Vector3 centre, Vector3 along, float halfAlong, float halfAcross, byte bits, bool mark)
        {
            if (halfAlong <= 0f || halfAcross <= 0f)
            {
                return false;
            }

            var u = new Vector2(along.x, along.z);
            u = u.sqrMagnitude > 1e-8f ? u.normalized : Vector2.right;
            var v = new Vector2(-u.y, u.x);
            float extentX = Mathf.Abs(u.x) * halfAlong + Mathf.Abs(v.x) * halfAcross;
            float extentZ = Mathf.Abs(u.y) * halfAlong + Mathf.Abs(v.y) * halfAcross;
            int x0 = Cell(centre.x - extentX);
            int x1 = Cell(centre.x + extentX);
            int z0 = Cell(centre.z - extentZ);
            int z1 = Cell(centre.z + extentZ);
            for (int cz = z0; cz <= z1; cz++)
            {
                float dz = (cz + 0.5f) * CellM - centre.z;
                for (int cx = x0; cx <= x1; cx++)
                {
                    float dx = (cx + 0.5f) * CellM - centre.x;
                    if (Mathf.Abs(dx * u.x + dz * u.y) > halfAlong || Mathf.Abs(dx * v.x + dz * v.y) > halfAcross)
                    {
                        continue;
                    }

                    if (mark)
                    {
                        Set(cx, cz, bits);
                    }
                    else if ((Get(cx, cz) & bits) != 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static int Cell(float metres)
        {
            return Mathf.FloorToInt(metres / CellM);
        }

        private static long Key(int tileX, int tileZ)
        {
            return ((long)tileX << 32) ^ (uint)tileZ;
        }

        private byte Get(int cx, int cz)
        {
            int tx = cx >> 6;
            int tz = cz >> 6;
            return tiles.TryGetValue(Key(tx, tz), out byte[] tile) ? tile[((cz & (TileCells - 1)) * TileCells) + (cx & (TileCells - 1))] : (byte)0;
        }

        private void Set(int cx, int cz, byte bits)
        {
            int tx = cx >> 6;
            int tz = cz >> 6;
            long key = Key(tx, tz);
            if (!tiles.TryGetValue(key, out byte[] tile))
            {
                tile = new byte[TileCells * TileCells];
                tiles[key] = tile;
            }

            tile[((cz & (TileCells - 1)) * TileCells) + (cx & (TileCells - 1))] |= bits;
        }
    }
}

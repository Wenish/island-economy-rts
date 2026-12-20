using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-057: green (fertile) and brown (poor) soil per tile. Derived from the immutable <see cref="TileMap"/>
/// once and cached per map, never saved: every map (generated or hand-authored) gets the same soil on every machine.
/// Only grass and forest can be brown, never beach, rock or water.
/// <para>Per island: the island's tiles are read in a canonical orientation (the lexicographically smallest of its
/// four quarter-turn images), a two-octave integer value noise seeded by the island's shape is sampled in that frame,
/// and the lowest-noise share of the eligible tiles turns brown (35 % on small islands down to 25 % on large ones).
/// Rotated copies of an island (DD-016/DD-019 fair start islands) therefore get the same soil, rotated with it.</para></summary>
public sealed class SoilMap
{
    private static readonly ConditionalWeakTable<TileMap, SoilMap> Cache = new();

    /// <summary>Brown share of the eligible tiles on islands up to <see cref="SmallIslandTiles"/> tiles.</summary>
    public const double SmallIslandBrownShare = 0.35;
    /// <summary>Brown share of the eligible tiles on islands from <see cref="LargeIslandTiles"/> tiles.</summary>
    public const double LargeIslandBrownShare = 0.25;
    public const int SmallIslandTiles = 400;
    public const int LargeIslandTiles = 4000;
    private const int CoarseCell = 7;
    private const int FineCell = 3;

    private readonly bool[] _brown;

    public int BrownCount { get; }

    private SoilMap(TileMap map)
    {
        _brown = new bool[map.TileCount];
        var count = 0;
        for (var i = 0; i < map.Islands.Count; i++) count += BuildIsland(map, i);
        BrownCount = count;
    }

    public static SoilMap For(TileMap map) => Cache.GetValue(map, m => new SoilMap(m));

    /// <summary>Terrain that can carry brown soil (grass and forest).</summary>
    public static bool CanBeBrown(TerrainType t) => t is TerrainType.Grass or TerrainType.Forest;

    public bool IsBrown(int index) => (uint)index < (uint)_brown.Length && _brown[index];

    public bool IsBrown(TilePos p, TileMap map) => map.InBounds(p) && _brown[map.Index(p)];

    /// <summary>Brown share of the eligible tiles for an island of <paramref name="tiles"/> tiles.</summary>
    public static double BrownShare(int tiles)
    {
        if (tiles <= SmallIslandTiles) return SmallIslandBrownShare;
        if (tiles >= LargeIslandTiles) return LargeIslandBrownShare;
        var f = (double)(tiles - SmallIslandTiles) / (LargeIslandTiles - SmallIslandTiles);
        return SmallIslandBrownShare + (LargeIslandBrownShare - SmallIslandBrownShare) * f;
    }

    private int BuildIsland(TileMap map, int island)
    {
        var tiles = map.IslandTileIndices(island);
        if (tiles.Length == 0) return 0;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        foreach (var idx in tiles)
        {
            var p = map.PosOf(idx);
            x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y);
            x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y);
        }
        var frame = new Frame(x0, y0, x1 - x0 + 1, y1 - y0 + 1, 0);
        var rotation = CanonicalRotation(map, island, frame);
        frame = frame with { Rotation = rotation };
        var (cw, ch) = frame.Size;

        // Shape seed: identical for rotated copies (size in the canonical frame, tile count, eligible count).
        var eligible = new List<(long Noise, int Canonical, int Index)>();
        var eligibleCount = 0;
        foreach (var idx in tiles)
            if (CanBeBrown(map.GetTerrain(idx))) eligibleCount++;
        if (eligibleCount == 0) return 0;
        var seed = Mix((uint)cw, (uint)ch, (uint)tiles.Length, (uint)eligibleCount);

        for (var v = 0; v < ch; v++)
        for (var u = 0; u < cw; u++)
        {
            var (x, y) = frame.ToWorld(u, v);
            var idx = map.Index(x, y);
            if (map.GetIslandIndex(idx) != island || !CanBeBrown(map.GetTerrain(idx))) continue;
            var noise = 2 * ValueNoise(u, v, CoarseCell, seed) + ValueNoise(u, v, FineCell, seed ^ 0x9E3779B9u);
            eligible.Add((noise, v * cw + u, idx));
        }
        eligible.Sort(static (a, b) =>
        {
            var c = a.Noise.CompareTo(b.Noise);
            return c != 0 ? c : a.Canonical.CompareTo(b.Canonical);
        });
        var brown = (int)Math.Round(eligible.Count * BrownShare(tiles.Length), MidpointRounding.AwayFromZero);
        for (var i = 0; i < brown; i++) _brown[eligible[i].Index] = true;
        return brown;
    }

    /// <summary>Quarter turn (0–3) whose image of the island (terrain, 255 outside the island) is lexicographically
    /// smallest; ties keep the lowest turn.</summary>
    private static int CanonicalRotation(TileMap map, int island, Frame baseFrame)
    {
        var best = 0;
        for (var r = 1; r < 4; r++)
            if (Compare(map, island, baseFrame with { Rotation = r }, baseFrame with { Rotation = best }) < 0) best = r;
        return best;
    }

    private static int Compare(TileMap map, int island, Frame a, Frame b)
    {
        var (aw, ah) = a.Size;
        var (bw, _) = b.Size;
        if (aw != bw) return aw.CompareTo(bw);
        for (var v = 0; v < ah; v++)
        for (var u = 0; u < aw; u++)
        {
            var c = Cell(map, island, a, u, v).CompareTo(Cell(map, island, b, u, v));
            if (c != 0) return c;
        }
        return 0;
    }

    private static int Cell(TileMap map, int island, Frame f, int u, int v)
    {
        var (x, y) = f.ToWorld(u, v);
        var idx = map.Index(x, y);
        return map.GetIslandIndex(idx) == island ? (int)map.GetTerrain(idx) : 255;
    }

    /// <summary>Bilinear integer value noise (0 .. 65535 × cell²) on a lattice of <paramref name="cell"/> tiles.</summary>
    private static long ValueNoise(int u, int v, int cell, uint seed)
    {
        var cx = u / cell;
        var cy = v / cell;
        long tx = u % cell, ty = v % cell;
        long c00 = Lattice(cx, cy, seed), c10 = Lattice(cx + 1, cy, seed);
        long c01 = Lattice(cx, cy + 1, seed), c11 = Lattice(cx + 1, cy + 1, seed);
        var value = c00 * (cell - tx) * (cell - ty) + c10 * tx * (cell - ty) + c01 * (cell - tx) * ty + c11 * tx * ty;
        // Normalise to a cell-independent scale so octaves weigh as intended.
        return value * (CoarseCell * CoarseCell) / (cell * cell);
    }

    private static long Lattice(int x, int y, uint seed) => Mix((uint)x, (uint)y, seed, 0x51ED27u) & 0xFFFF;

    private static uint Mix(uint a, uint b, uint c, uint d)
    {
        unchecked
        {
            var h = 2166136261u;
            foreach (var k in (ReadOnlySpan<uint>)[a, b, c, d])
            {
                h ^= k;
                h *= 16777619u;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
            }
            return h;
        }
    }

    /// <summary>Island bounding box (world origin and size) viewed after <see cref="Rotation"/> quarter turns.</summary>
    private readonly record struct Frame(int X0, int Y0, int W, int H, int Rotation)
    {
        public (int W, int H) Size => (Rotation & 1) == 0 ? (W, H) : (H, W);

        public (int X, int Y) ToWorld(int u, int v) => Rotation switch
        {
            0 => (X0 + u, Y0 + v),
            1 => (X0 + v, Y0 + H - 1 - u),
            2 => (X0 + W - 1 - u, Y0 + H - 1 - v),
            _ => (X0 + W - 1 - v, Y0 + u),
        };
    }
}

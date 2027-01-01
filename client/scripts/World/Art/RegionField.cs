using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>How much of each region's palette shows at a place (DD-167), 0 to 1 each and never more than 1 together.</summary>
/// <param name="Tone">Small deviation of a single island, -1 to 1.</param>
public readonly record struct RegionWeights(float North, float East, float South, float West, float Tone = 0f)
{
    public float Total => North + East + South + West;
}

/// <summary>Geography of the regional colours (DD-167): where on the map lies an island or a piece of sea? Knows nothing but the size of the map and the
/// tiles of its islands. Climate mode, fertilities and ore must never get in here. Free of Godot, so that the tests can use it. Colours and
/// tuning: <see cref="RegionStyle"/>.</summary>
public static class RegionField
{
    /// <summary>Islands: up to this distance from the middle of the map (1 = its edge) there is only the default palette, from the second one
    /// on the region shows fully.</summary>
    public const float IslandFrom = 0.10f, IslandTo = 0.85f;

    /// <summary>An island may look as if it lay this much (share of half the map) beside its real place, so that neighbours differ a little.</summary>
    public const float IslandVariation = 0.05f;

    /// <summary>Weights at a place, -1 to 1 from west to east and from north to south. The direction is split into squares that add up to 1, so
    /// diagonals mix by themselves and no mixture is stronger than one region alone.</summary>
    private static RegionWeights At(float u, float v, float strength, float tone = 0f)
    {
        var far = u * u + v * v;
        if (far < 1e-8f || strength <= 0f) return new RegionWeights(0f, 0f, 0f, 0f, tone);
        var (x, y) = (u * u / far * strength, v * v / far * strength);
        return new RegionWeights(v < 0f ? y : 0f, u > 0f ? x : 0f, v > 0f ? y : 0f, u < 0f ? x : 0f, tone);
    }

    /// <summary>The sea: one slope from the middle of the map to its edge, without a threshold. It starts and ends level, so nobody sees where it
    /// begins, and beyond the edge it goes on without a bend.</summary>
    public static RegionWeights Sea(float u, float v)
    {
        var t = Math.Clamp(MathF.Sqrt(u * u + v * v), 0f, 1f);
        return At(u, v, t * t * t * (t * (t * 6f - 15f) + 10f));
    }

    /// <summary>Land at a place without the deviation of a single island.</summary>
    public static RegionWeights Land(float u, float v, float tone = 0f)
    {
        var t = Math.Clamp((MathF.Sqrt(u * u + v * v) - IslandFrom) / (IslandTo - IslandFrom), 0f, 1f);
        return At(u, v, t * t * (3f - 2f * t), tone);
    }

    /// <summary>One value for the whole island, from the middle of its tiles.</summary>
    public static RegionWeights Island(int width, int height, ReadOnlySpan<int> tiles)
    {
        if (tiles.IsEmpty) return default;
        long sx = 0, sy = 0;
        foreach (var i in tiles) (sx, sy) = (sx + i % width, sy + i / width);
        var (x, y) = ((int)(sx / tiles.Length), (int)(sy / tiles.Length));
        var (u, v) = ((x + 0.5f) / width * 2f - 1f, (y + 0.5f) / height * 2f - 1f);
        var h = Bits(x, y);
        float Signed(int shift) => (h >> shift & 0x3ff) / 1023f * 2f - 1f;
        return Land(u + Signed(0) * IslandVariation, v + Signed(10) * IslandVariation, Signed(20));
    }

    /// <summary>Integers only: every player has to see the same.</summary>
    private static uint Bits(int x, int y)
    {
        var h = unchecked((uint)x * 73856093u ^ (uint)y * 19349663u);
        h = unchecked((h ^ h >> 16) * 0x7feb352du);
        h = unchecked((h ^ h >> 15) * 0x846ca68bu);
        return h ^ h >> 16;
    }

    /// <summary>Tiles per texel of <see cref="Rows"/>.</summary>
    public const int RowTiles = 2;

    /// <summary>Which island colours the ground: its number + 1 for every <see cref="RowTiles"/>² tiles, 0 on a map without islands. Every island spreads
    /// over the water to its neighbours, so a coast never reads the colours of nobody.</summary>
    public static (byte[] Rows, int Width, int Height) Rows(TileMap map)
    {
        var (w, h) = ((map.Width + RowTiles - 1) / RowTiles, (map.Height + RowTiles - 1) / RowTiles);
        var rows = new byte[w * h];
        var queue = new Queue<int>();
        for (var i = 0; i < map.TileCount; i++)
        {
            if (map.GetIslandIndex(i) is not (>= 0 and < 255 and var island)) continue;
            var k = i / map.Width / RowTiles * w + i % map.Width / RowTiles;
            if (rows[k] != 0) continue;
            rows[k] = (byte)(island + 1);
            queue.Enqueue(k);
        }
        while (queue.TryDequeue(out var k))
        {
            var (x, y) = (k % w, k / w);
            Spread(x - 1, y); Spread(x + 1, y); Spread(x, y - 1); Spread(x, y + 1);
            void Spread(int nx, int ny)
            {
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || rows[ny * w + nx] != 0) return;
                rows[ny * w + nx] = rows[k];
                queue.Enqueue(ny * w + nx);
            }
        }
        return (rows, w, h);
    }
}

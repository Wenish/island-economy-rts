using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-166 basic shapes of lakes. <see cref="Step"/> is for lakes too small for a bay.</summary>
public enum LakeShape
{
    /// <summary>Two short pieces set off against each other.</summary>
    Step,
    Long,
    Bean,
    /// <summary>Two unequal basins with a wide passage.</summary>
    Basins,
    /// <summary>Two arms around a bay.</summary>
    Angle,
}

/// <summary>DD-166: draws the tiles of a lake. A basic shape is turned to where the ground has room, along a mountain or the coast, then
/// filled from its middle to its ragged shore, so it runs around whatever is in the way. Trigonometry-free and in row-major order
/// like everything in the generator.</summary>
internal static class LakeOutline
{
    /// <summary>From this size on lakes get bays.</summary>
    public const int BayFrom = 18;
    private const int Turns = 6, Shores = 4;
    private const double Ragged = 0.42, MountainPull = 0.30;

    /// <summary>Line with a radius, in units of the radius of a round lake of the same size.</summary>
    private readonly record struct Piece(double Ax, double Ay, double Bx, double By, double R);

    private static Piece[] Pieces(LakeShape shape) => shape switch
    {
        LakeShape.Step => [new(-0.75, -0.32, 0.10, -0.32, 0.60), new(-0.05, 0.38, 0.75, 0.38, 0.60)],
        LakeShape.Long => [new(-0.95, -0.08, 0.20, -0.08, 0.68), new(-0.10, 0.14, 0.90, 0.14, 0.58)],
        LakeShape.Bean => [new(-0.95, 0.42, -0.25, -0.12, 0.62), new(-0.25, -0.12, 0.85, 0.36, 0.54)],
        LakeShape.Basins => [new(-0.65, 0, -0.60, 0, 0.84), new(0.92, 0.24, 0.98, 0.24, 0.60), new(-0.6, 0, 0.92, 0.24, 0.42)],
        _ => [new(-0.65, -0.60, 0.85, -0.60, 0.50), new(-0.65, -0.60, -0.65, 0.75, 0.54)],
    };

    /// <summary>Directions of the long side (half a turn, 8 steps) as integer vectors.</summary>
    private static readonly (int X, int Y)[] Axes = [(1, 0), (2, 1), (1, 1), (1, 2), (0, 1), (-1, 2), (-1, 1), (-2, 1)];

    /// <summary>Lake of <paramref name="min"/> to <paramref name="max"/> tiles around <paramref name="centre"/>, or null if none fits.
    /// <paramref name="free"/>: tiles that may become lake.</summary>
    public static HashSet<int>? Draw(char[] grid, int w, int h, int centre, int min, int max, int[] seaDistance, Func<int, bool> free, SimRandom rng, out LakeShape shape)
    {
        var target = rng.Next(min, max + 1);
        shape = target < BayFrom ? rng.Chance(0.7) ? LakeShape.Step : LakeShape.Bean : (LakeShape)rng.Next((int)LakeShape.Long, (int)LakeShape.Angle + 1);
        var pieces = Pieces(shape);
        var unit = Math.Sqrt(target / Math.PI);
        var reach = (int)Math.Ceiling(unit * 1.9) + 1;
        var (cx, cy) = (centre % w, centre / w);
        var (x0, y0) = (Math.Max(1, cx - reach), Math.Max(1, cy - reach));
        var (x1, y1) = (Math.Min(w - 2, cx + reach), Math.Min(h - 2, cy + reach));

        // The turn with the most room, preferably at a mountain and level with the coast.
        double c = 1, s = 0, flip = 1, best = double.MinValue;
        for (var turn = 0; turn < Turns; turn++)
        {
            var (ax, ay) = Axes[rng.Next(Axes.Length)];
            var length = Math.Sqrt(ax * ax + ay * ay);
            var (tc, ts, tf) = (ax / length, ay / length, rng.Chance(0.5) ? 1.0 : -1.0);
            double score = 0;
            int nearest = int.MaxValue, farthest = 0;
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                if (Key(x - cx, y - cy, tc, ts, tf) >= 1) continue;
                var i = y * w + x;
                if (!free(i)) { score -= 1; continue; }
                if (BesideRock(grid, w, i)) score += 0.8;
                nearest = Math.Min(nearest, seaDistance[i]);
                farthest = Math.Max(farthest, seaDistance[i]);
            }
            score -= 0.5 * Math.Max(0, farthest - nearest);
            if (score > best) (best, c, s, flip) = (score, tc, ts, tf);
        }

        var tiles = new List<(double Key, int Index)>();
        const int cells = 16;
        Span<double> shore = stackalloc double[cells * cells];
        for (var attempt = 0; attempt < Shores; attempt++)
        {
            for (var i = 0; i < shore.Length; i++) shore[i] = rng.NextDouble();
            tiles.Clear();
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                var i = y * w + x;
                if (!free(i)) continue;
                // Noise with cells of two tiles.
                var (nx, ny) = ((x - x0) / 2, (y - y0) / 2);
                var (fx, fy) = ((x - x0) % 2 * 0.5, (y - y0) % 2 * 0.5);
                double At(ReadOnlySpan<double> n, int px, int py) => n[py % cells * cells + px % cells];
                var noise = (At(shore, nx, ny) * (1 - fx) + At(shore, nx + 1, ny) * fx) * (1 - fy) + (At(shore, nx, ny + 1) * (1 - fx) + At(shore, nx + 1, ny + 1) * fx) * fy;
                tiles.Add((Key(x - cx, y - cy, c, s, flip) + Ragged * (noise - 0.5) - (BesideRock(grid, w, i) ? MountainPull : 0), i));
            }
            tiles.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Index.CompareTo(b.Index));
            for (var n = target; n <= Math.Min(tiles.Count, target + 10); n++)
            {
                var lake = Wide(tiles, n, w);
                if (lake.Count < target) continue;
                if (lake.Count > max) break;
                if (IsNatural(lake, w) && LeavesRoom(grid, w, lake)) return lake;
            }
        }
        return null;

        double Key(double dx, double dy, double tc, double ts, double tf)
        {
            var px = (dx * tc + dy * ts) / unit;
            var py = (dy * tc - dx * ts) / unit * tf;
            var key = double.MaxValue;
            foreach (var p in pieces)
            {
                var (bx, by) = (p.Bx - p.Ax, p.By - p.Ay);
                var t = Math.Clamp(((px - p.Ax) * bx + (py - p.Ay) * by) / (bx * bx + by * by), 0, 1);
                var (qx, qy) = (px - p.Ax - t * bx, py - p.Ay - t * by);
                key = Math.Min(key, Math.Sqrt(qx * qx + qy * qy) / p.R);
            }
            return key;
        }
    }

    private static bool BesideRock(char[] grid, int w, int i)
    {
        foreach (var d in TilePos.Orthogonal)
            if (grid[i + d.Y * w + d.X] == 'r') return true;
        return false;
    }

    /// <summary>The first <paramref name="count"/> tiles without everything that is only one tile wide.</summary>
    private static HashSet<int> Wide(List<(double Key, int Index)> tiles, int count, int w)
    {
        var all = new HashSet<int>(count);
        for (var i = 0; i < count; i++) all.Add(tiles[i].Index);
        var wide = new HashSet<int>(count);
        for (var i = 0; i < count; i++)
        {
            var t = tiles[i].Index;
            if (InBlock(all, t, w)) wide.Add(t);
        }
        return wide;
    }

    /// <summary>Part of a 2×2 block of the lake.</summary>
    private static bool InBlock(HashSet<int> lake, int t, int w)
    {
        for (var k = 0; k < 4; k++)
        {
            var (dx, dy) = ((k & 1) == 0 ? 1 : -1, (k >> 1) == 0 ? w : -w);
            if (lake.Contains(t + dx) && lake.Contains(t + dy) && lake.Contains(t + dx + dy)) return true;
        }
        return false;
    }

    /// <summary>DD-166 rules for the shape: one piece, nowhere one tile wide, at most 2.5 times as long as wide, neither a rectangle nor
    /// nearly round, no strip of land one tile wide in a bay.</summary>
    internal static bool IsNatural(HashSet<int> lake, int w)
    {
        int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue, first = int.MaxValue;
        long sumX = 0, sumY = 0;
        foreach (var t in lake)
        {
            if (!InBlock(lake, t, w)) return false;
            var (x, y) = (t % w, t / w);
            (minX, maxX, minY, maxY) = (Math.Min(minX, x), Math.Max(maxX, x), Math.Min(minY, y), Math.Max(maxY, y));
            (sumX, sumY, first) = (sumX + x, sumY + y, Math.Min(first, t));
            foreach (var step in new[] { 1, w })
                if (!lake.Contains(t + step) && lake.Contains(t + 2 * step)) return false;
        }
        var (bw, bh, n) = (maxX - minX + 1, maxY - minY + 1, lake.Count);
        if (2 * Math.Max(bw, bh) > 5 * Math.Min(bw, bh)) return false;
        if (100 * n > 85 * bw * bh) return false;

        // Share inside a circle of the same size around the middle.
        var (mx, my) = (sumX / (double)n, sumY / (double)n);
        var round = 0;
        foreach (var t in lake)
        {
            var (dx, dy) = (t % w - mx, t / w - my);
            if (dx * dx + dy * dy <= n / Math.PI) round++;
        }
        if (100 * round > 88 * n) return false;

        var seen = new HashSet<int> { first };
        var stack = new Stack<int>();
        stack.Push(first);
        while (stack.TryPop(out var i))
            foreach (var d in TilePos.Orthogonal)
                if (lake.Contains(i + d.Y * w + d.X) && seen.Add(i + d.Y * w + d.X)) stack.Push(i + d.Y * w + d.X);
        return seen.Count == n;
    }

    /// <summary>A lake at a mountain lies right at its foot: hardly any strip of land one tile wide stays between them.</summary>
    private static bool LeavesRoom(char[] grid, int w, HashSet<int> lake)
    {
        var strips = 0;
        foreach (var t in lake)
            foreach (var d in TilePos.Orthogonal)
            {
                var step = d.Y * w + d.X;
                if (!lake.Contains(t + step) && grid[t + step] != 'r' && grid[t + 2 * step] == 'r') strips++;
            }
        return strips <= 1;
    }
}

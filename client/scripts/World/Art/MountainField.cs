using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Shape of all mountains (DD-090) as one continuous function: height above the building land at any position. Every
/// connected group of rock tiles gets a main peak and side peaks, ribs and gullies that run down from them, and a steep wall
/// at the foot. It is 0 on the outline, so roads and entrances beside a mountain stay level. Drawing, picking and everything
/// that stands on rock use this one function.</summary>
public sealed class MountainField
{
    /// <summary>Height of the largest massifs above the land, and of the smallest reefs in the sea.</summary>
    public const float MaxRise = 6.2f, ReefRise = 1.1f;
    private const int ReefTiles = 6;
    /// <summary>How far ribs stand out from the slope and gullies cut into it.</summary>
    private const float RibDepth = 0.52f;

    private readonly record struct Peak(float X, float Z, float Rise);
    private sealed record Massif(Peak[] Peaks, float Rise, int Ribs, int Seed);

    private readonly TileMap _map;
    private readonly int _w, _h;
    /// <summary>Massif number + 1 per tile, 0 off the rock.</summary>
    private readonly int[] _massif;
    /// <summary>Whole tiles to the nearest tile without rock (1 = edge tile): bounds the search for the exact distance.</summary>
    private readonly byte[] _depth;
    private readonly List<Massif> _massifs = new();

    /// <summary>Upper bound of <see cref="Rise"/> on this map.</summary>
    public float Highest { get; }

    public MountainField(TileMap map)
    {
        _map = map;
        (_w, _h) = (map.Width, map.Height);
        _massif = new int[map.TileCount];
        _depth = new byte[map.TileCount];
        var groups = new List<List<int>>();
        var stack = new Stack<int>();
        for (var start = 0; start < _massif.Length; start++)
        {
            if (map.GetTerrain(start) != TerrainType.Rock || _massif[start] != 0) continue;
            var tiles = new List<int>();
            groups.Add(tiles);
            _massif[start] = groups.Count;
            stack.Push(start);
            while (stack.TryPop(out var i))
            {
                tiles.Add(i);
                var (x, y) = (i % _w, i / _w);
                Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
            }
        }
        foreach (var tiles in groups)
        foreach (var i in tiles)
        {
            var depth = 1;
            while (depth < 12 && Ring(i % _w, i / _w, depth)) depth++;
            _depth[i] = (byte)depth;
        }
        foreach (var tiles in groups) _massifs.Add(Shape(tiles));
        Highest = _massifs.Count == 0 ? 0f : _massifs.Max(m => m.Rise) + 0.5f;

        void Visit(int x, int y)
        {
            if (!Rock(x, y) || _massif[y * _w + x] != 0) return;
            _massif[y * _w + x] = groups.Count;
            stack.Push(y * _w + x);
        }

        // All tiles at this distance are rock.
        bool Ring(int x, int y, int r)
        {
            for (var k = -r; k <= r; k++)
                if (!Rock(x + k, y - r) || !Rock(x + k, y + r) || !Rock(x - r, y + k) || !Rock(x + r, y + k)) return false;
            return true;
        }
    }

    private bool Rock(int x, int y) => _map.InBounds(x, y) && _map.GetTerrain(x, y) == TerrainType.Rock;

    /// <summary>Main peak at the widest place, side peaks well apart from it.</summary>
    private Massif Shape(List<int> tiles)
    {
        tiles.Sort();
        var seed = tiles[0];
        var spots = new List<(float X, float Z, float Edge)>();
        foreach (var i in tiles)
        {
            var (x, y) = (i % _w, i / _w);
            foreach (var (px, pz) in (ReadOnlySpan<(float, float)>)[(x + 0.5f, y + 0.5f), (x + 0.98f, y + 0.98f)])
                if (Rock(Mathf.FloorToInt(px), Mathf.FloorToInt(pz))) spots.Add((px, pz, EdgeDistance(px, pz)));
        }
        float Luck((float X, float Z, float Edge) s, int salt) => TerrainHeights.Hash01((int)(s.X * 4), (int)(s.Z * 4), salt);
        var main = spots.MaxBy(s => s.Edge + 0.35f * Luck(s, 71));
        var rise = tiles.Count <= ReefTiles ? ReefRise : Mathf.Min(1.7f + 1.1f * main.Edge + 0.018f * tiles.Count, MaxRise);
        var peaks = new List<Peak> { new(main.X, main.Z, rise) };
        var more = tiles.Count <= ReefTiles ? 0 : tiles.Count < 30 ? 1 : tiles.Count < 65 ? 2 : 4;
        for (var k = 0; k < more; k++)
        {
            float Gap((float X, float Z, float Edge) s) => peaks.Min(p => new Vector2(p.X - s.X, p.Z - s.Z).Length());
            var free = spots.Where(s => s.Edge >= 1f && Gap(s) >= 2.1f).ToList();
            if (free.Count == 0) break;
            var side = free.MaxBy(s => s.Edge + 0.30f * Mathf.Min(Gap(s), 4f) + 0.7f * Luck(s, 72 + k));
            var share = 0.50f + 0.32f * Luck(side, 77);
            peaks.Add(new Peak(side.X, side.Z, Mathf.Min(rise * share, 1.2f + 1.5f * side.Edge)));
        }
        return new Massif(peaks.ToArray(), rise, tiles.Count < 30 ? 4 : tiles.Count < 65 ? 6 : 7, seed);
    }

    /// <summary>Exact distance from a position on rock to the outline of its mountain, in tiles.</summary>
    private float EdgeDistance(float x, float z)
    {
        var (tx, tz) = (Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        if (!Rock(tx, tz)) return 0f;
        int reach = _depth[tz * _w + tx];
        var best = (reach + 1f) * (reach + 1f);
        for (var j = tz - reach; j <= tz + reach; j++)
        {
            var dz = Mathf.Max(Mathf.Max(j - z, z - j - 1f), 0f);
            for (var i = tx - reach; i <= tx + reach; i++)
            {
                if (Rock(i, j)) continue;
                var dx = Mathf.Max(Mathf.Max(i - x, x - i - 1f), 0f);
                best = Mathf.Min(best, dx * dx + dz * dz);
            }
        }
        return Mathf.Sqrt(best);
    }

    /// <summary>Height above the building land at a position in tiles, 0 off the rock.</summary>
    public float Rise(float x, float z) => Slope(x, z, EdgeDistance(x, z));

    private float Slope(float x, float z, float edge)
    {
        if (edge <= 0f) return 0f;
        var massif = _massifs[_massif[Mathf.FloorToInt(z) * _w + Mathf.FloorToInt(x)] - 1];
        var body = 0f;
        for (var k = 0; k < massif.Peaks.Length; k++)
        {
            var peak = massif.Peaks[k];
            var (dx, dz) = (x - peak.X, z - peak.Z);
            var far = Mathf.Sqrt(dx * dx + dz * dz);
            // 0 on the outline, 1 on the peak, even on every straight line between them.
            var u = edge / (edge + far + 1e-4f);
            if (far > 1e-3f)
            {
                // Ribs run from the peak to the foot, bent a little on the way.
                var turn = Mathf.Atan2(dz, dx) + (ScatterRenderer.Patch(x, z, 1.9f, 91 + k) - 0.5f) * 0.50f;
                u *= 1f + Rib(turn, massif.Seed + k * 17, k == 0 ? massif.Ribs : 4) * RibDepth * Mathf.Clamp(5f * u * (1f - u), 0f, 1f);
            }
            body = Mathf.Max(body, peak.Rise * Profile(u));
        }
        // Wall at the foot, in blocks of different height.
        var foot = massif.Rise <= ReefRise ? 0f : (0.55f + 0.65f * ScatterRenderer.Patch(x, z, 1.3f, 95)) * Mathf.Clamp(edge / 0.55f, 0f, 1f);
        return Mathf.Max(body, foot);
    }

    /// <summary>Folds around a peak, -1 (gully) to 1 (rib). Straight between them, so every side of a rib is one large plane: one
    /// in the sun, one in the shade.</summary>
    private static float Rib(float turn, int seed, int ribs)
    {
        var knots = ribs * 2;
        var at = Mathf.PosMod(turn / Mathf.Tau, 1f) * knots;
        var k = Mathf.FloorToInt(at);
        // The folds lie at irregular angles: look for the pair around this direction.
        float Knot(int i) => i + 0.62f * (TerrainHeights.Hash01(Mathf.PosMod(i, knots), seed, 84) - 0.5f);
        if (at < Knot(k)) k--;
        else if (at >= Knot(k + 1)) k++;
        float Value(int i) => (i & 1) == 0 ? 0.45f + 0.55f * TerrainHeights.Hash01(Mathf.PosMod(i, knots), seed, 85) : -0.45f - 0.55f * TerrainHeights.Hash01(Mathf.PosMod(i, knots), seed, 86);
        return Mathf.Lerp(Value(k), Value(k + 1), Mathf.Clamp((at - Knot(k)) / (Knot(k + 1) - Knot(k)), 0f, 1f));
    }

    /// <summary>Slopes get steeper towards the top.</summary>
    private static float Profile(float u) => 0.62f * u + 0.38f * u * u;
}

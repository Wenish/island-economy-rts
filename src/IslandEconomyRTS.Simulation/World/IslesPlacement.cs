using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-019 placement grid of the archipelago generator: bounding discs (doubled, half-tile exact centres)
/// plus a coarse grid of 4×4-tile cells holding a conservative clearance per cell, so free spots for an island of
/// bound b are found without probing every disc (1000×1000 maps with 80 islands). A cell with clearance ≥ b admits
/// a disc of radius b (+ the gap to every placed disc, the map margin) centred on any of its tiles. Integer maths
/// and row-major cell lists only: deterministic on every peer.</summary>
internal sealed class PlacementGrid
{
    public const int Cell = 4;

    /// <summary>Largest bound ever queried (shared mainlands of 4 players ≈ 81): cells farther than
    /// r + gap + MaxQuery from a disc can never be blocked by it for a query.</summary>
    public const int MaxQuery = 96;

    public readonly record struct Disc(long X2, long Y2, int R);

    private readonly int _side;
    private readonly int _margin;
    private readonly int _gap;
    private readonly int _cells;
    private readonly int[] _clear;
    private readonly List<Disc> _discs = [];

    public PlacementGrid(int side, int margin, int gap)
    {
        _side = side;
        _margin = margin;
        _gap = gap;
        _cells = (side + Cell - 1) / Cell;
        _clear = new int[_cells * _cells];
        for (var cy = 0; cy < _cells; cy++)
        for (var cx = 0; cx < _cells; cx++)
        {
            int x0 = cx * Cell, y0 = cy * Cell, x1 = x0 + Cell - 1, y1 = y0 + Cell - 1;
            // Every tile of the cell keeps the margin for a disc of this radius.
            var c = Math.Min(Math.Min(x0 - margin, y0 - margin), Math.Min(side - 1 - margin - x1, side - 1 - margin - y1));
            _clear[cy * _cells + cx] = c;
        }
    }

    public IReadOnlyList<Disc> Discs => _discs;

    /// <summary>Adds a disc of radius <paramref name="r"/> around the doubled centre (x2, y2).</summary>
    public void Add(long x2, long y2, int r)
    {
        _discs.Add(new Disc(x2, y2, r));
        var reach = r + _gap + MaxQuery + Cell;
        var cx0 = Math.Max(0, (int)((x2 / 2 - reach) / Cell));
        var cy0 = Math.Max(0, (int)((y2 / 2 - reach) / Cell));
        var cx1 = Math.Min(_cells - 1, (int)((x2 / 2 + reach) / Cell));
        var cy1 = Math.Min(_cells - 1, (int)((y2 / 2 + reach) / Cell));
        for (var cy = cy0; cy <= cy1; cy++)
        for (var cx = cx0; cx <= cx1; cx++)
        {
            // Nearest point of the cell rectangle (doubled coordinates) to the centre.
            long rx0 = 2L * cx * Cell, ry0 = 2L * cy * Cell, rx1 = rx0 + 2 * (Cell - 1), ry1 = ry0 + 2 * (Cell - 1);
            var dx = x2 < rx0 ? rx0 - x2 : x2 > rx1 ? x2 - rx1 : 0;
            var dy = y2 < ry0 ? ry0 - y2 : y2 > ry1 ? y2 - ry1 : 0;
            // floor(|d| / 2) in tiles: b ≤ floor(d) − r − gap ⇔ d ≥ b + r + gap for integer b.
            var d = ISqrt(dx * dx + dy * dy) / 2;
            var c = (int)Math.Min(int.MaxValue, d - r - _gap);
            var i = cy * _cells + cx;
            if (c < _clear[i]) _clear[i] = c;
        }
    }

    /// <summary>Exact test: the disc of radius <paramref name="b"/> at (x, y) keeps the margin and the gap to every
    /// disc (same rule as the cells, without the cell rounding).</summary>
    public bool Free(int x, int y, int b)
    {
        if (x - b < _margin || y - b < _margin || x + b > _side - 1 - _margin || y + b > _side - 1 - _margin) return false;
        foreach (var disc in _discs)
        {
            long tx = 2L * x - disc.X2, ty = 2L * y - disc.Y2;
            long tr = 2L * (b + disc.R + _gap);
            if (tx * tx + ty * ty < tr * tr) return false;
        }
        return true;
    }

    /// <summary>Whether any cell admits bound <paramref name="b"/>.</summary>
    public bool Any(int b)
    {
        foreach (var c in _clear)
            if (c >= b) return true;
        return false;
    }

    /// <summary>Uniform pick among the cells admitting <paramref name="b"/> (uniform tile inside the cell) that also
    /// pass <paramref name="extra"/> (fair maps: the candidate's own rotation images). Null if none.</summary>
    public TilePos? Pick(int b, SimRandom rng, Func<int, int, bool>? extra = null)
    {
        var cand = new List<int>();
        for (var i = 0; i < _clear.Length; i++)
            if (_clear[i] >= b) cand.Add(i);
        if (cand.Count == 0) return null;
        for (var tries = 0; tries < 8; tries++)
        {
            var c = cand[rng.Next(cand.Count)];
            var x = c % _cells * Cell + rng.Next(Cell);
            var y = c / _cells * Cell + rng.Next(Cell);
            if (x < _side && y < _side && (extra is null || extra(x, y))) return new TilePos(x, y);
        }
        if (extra is null) return null;
        // Rare (fair maps near the rotation centre): scan the candidate cells from a random start.
        var first = rng.Next(cand.Count);
        for (var k = 0; k < cand.Count; k++)
        {
            var c = cand[(first + k) % cand.Count];
            for (var ty = 0; ty < Cell; ty++)
            for (var tx = 0; tx < Cell; tx++)
            {
                var x = c % _cells * Cell + tx;
                var y = c / _cells * Cell + ty;
                if (x < _side && y < _side && extra(x, y)) return new TilePos(x, y);
            }
        }
        return null;
    }

    /// <summary>Best-candidate sampling: <paramref name="k"/> uniform picks, keeps the one farthest (minimum squared
    /// distance) from <paramref name="sites"/>; ties keep the earlier pick. Null if no cell admits the bound.</summary>
    public TilePos? Spread(int b, SimRandom rng, int k, IReadOnlyList<TilePos> sites, Func<int, int, bool>? extra = null)
    {
        TilePos? best = null;
        var bestD = long.MinValue;
        for (var i = 0; i < k; i++)
        {
            if (Pick(b, rng, extra) is not { } p) return best;
            if (sites.Count == 0) return p;
            var d = long.MaxValue;
            foreach (var s in sites) d = Math.Min(d, (long)s.DistanceSquared(p));
            if (d > bestD) { bestD = d; best = p; }
        }
        return best;
    }

    private static long ISqrt(long v)
    {
        if (v <= 0) return 0;
        var r = (long)Math.Sqrt(v);
        while (r * r > v) r--;
        while ((r + 1) * (r + 1) <= v) r++;
        return r;
    }
}

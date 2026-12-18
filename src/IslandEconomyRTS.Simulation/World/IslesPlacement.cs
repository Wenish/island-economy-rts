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

/// <summary>DD-019 fair 5–10 player ring: one rigid cluster (start island or shared continent, its kit islands, the
/// ship spawns) copied onto <c>n</c> ring slots, each copy turned by the quarter turn that best points the
/// cluster's outward vector away from the map centre (tile-identical copies; harbours face the centre within ±45°).
/// Offsets are in the cluster's base frame relative to its ring reference point (the spawn, or the continent
/// pivot), which sits on a regular polygon around the map centre. Literal unit vectors, integer quarter turns and
/// integer distance checks only: deterministic on every peer.</summary>
internal sealed class RingCluster
{
    /// <summary>Islands: pivot offset and bounding radius.</summary>
    public required List<(int Dx, int Dy, int R)> Discs { get; init; }
    /// <summary>Ship spawns (start index order within the cluster).</summary>
    public required List<(int Dx, int Dy)> Spawns { get; init; }
    /// <summary>Base-frame vector that should point away from the map centre.</summary>
    public required (int X, int Y) Out { get; init; }
    /// <summary>Personal zone: no island of another cluster within this distance of a spawn.</summary>
    public required int Near { get; init; }
}

internal static class RingLayout
{
    // Outward slot directions (screen coordinates, y down). Player rings start at the top; 8 players turn by 22.5°
    // so no slot sits exactly between two quarter turns. Shared rings (p / 2 continents) put the continent axes as
    // tangential as the quarter turns allow (3 slots from 15°, 4 from 45°, 5 from 9°).
    private static readonly (double X, double Y)[][] PlayerSlots =
    [
        [(0, -1), (0.95105651629515353, -0.3090169943749474), (0.58778525229247314, 0.80901699437494745), (-0.58778525229247314, 0.80901699437494745), (-0.95105651629515353, -0.3090169943749474)],
        [(0, -1), (0.86602540378443871, -0.5), (0.86602540378443871, 0.5), (0, 1), (-0.86602540378443871, 0.5), (-0.86602540378443871, -0.5)],
        [(0, -1), (0.7818314824680298, -0.62348980185873348), (0.97492791218182362, 0.22252093395631448), (0.43388373911755834, 0.90096886790241903), (-0.43388373911755834, 0.90096886790241903), (-0.97492791218182362, 0.22252093395631448), (-0.7818314824680298, -0.62348980185873348)],
        [(0.38268343236508984, -0.92387953251128674), (0.92387953251128674, -0.38268343236508984), (0.92387953251128674, 0.38268343236508984), (0.38268343236508984, 0.92387953251128674), (-0.38268343236508984, 0.92387953251128674), (-0.92387953251128674, 0.38268343236508984), (-0.92387953251128674, -0.38268343236508984), (-0.38268343236508984, -0.92387953251128674)],
        [(0, -1), (0.64278760968653936, -0.76604444311897801), (0.98480775301220802, -0.17364817766693033), (0.86602540378443871, 0.5), (0.34202014332566882, 0.93969262078590832), (-0.34202014332566882, 0.93969262078590832), (-0.86602540378443871, 0.5), (-0.98480775301220802, -0.17364817766693033), (-0.64278760968653936, -0.76604444311897801)],
        [(0, -1), (0.58778525229247314, -0.80901699437494745), (0.95105651629515353, -0.3090169943749474), (0.95105651629515353, 0.3090169943749474), (0.58778525229247314, 0.80901699437494745), (0, 1), (-0.58778525229247314, 0.80901699437494745), (-0.95105651629515353, 0.3090169943749474), (-0.95105651629515353, -0.3090169943749474), (-0.58778525229247314, -0.80901699437494745)],
    ];

    private static readonly (double X, double Y)[][] SharedSlots =
    [
        [(0.96592582628906831, 0.25881904510252074), (-0.70710678118654746, 0.70710678118654757), (-0.25881904510252074, -0.96592582628906831)],
        [(0.70710678118654757, 0.70710678118654757), (-0.70710678118654757, 0.70710678118654757), (-0.70710678118654757, -0.70710678118654757), (0.70710678118654757, -0.70710678118654757)],
        [(0.98768834059513777, 0.15643446504023087), (0.15643446504023087, 0.98768834059513777), (-0.89100652418836779, 0.45399049973954686), (-0.70710678118654757, -0.70710678118654757), (0.45399049973954686, -0.89100652418836779)],
    ];

    /// <summary>Slot directions: 5–10 player starts, or 3–5 shared continents.</summary>
    public static IReadOnlyList<(double X, double Y)> Slots(int count, bool shared) =>
        shared ? SharedSlots[count - 3] : PlayerSlots[count - 5];

    /// <summary>Quarter turn k (0–3, clockwise on screen like the fair 4-fold map rotation) of an offset.</summary>
    public static (int X, int Y) Turn(int k, int dx, int dy) => k switch
    {
        1 => (-dy, dx),
        2 => (-dx, -dy),
        3 => (dy, -dx),
        _ => (dx, dy),
    };

    public static (double X, double Y) TurnDir(int k, double x, double y) => k switch
    {
        1 => (-y, x),
        2 => (-x, -y),
        3 => (y, -x),
        _ => (x, y),
    };

    /// <summary>The quarter turn whose image of <paramref name="out"/> points most along <paramref name="v"/> (ties:
    /// lowest k).</summary>
    public static int TurnFor((int X, int Y) @out, (double X, double Y) v)
    {
        var best = 0;
        var bestDot = double.NegativeInfinity;
        for (var k = 0; k < 4; k++)
        {
            var (x, y) = Turn(k, @out.X, @out.Y);
            var dot = x * v.X + y * v.Y;
            if (dot > bestDot + 1e-9) { bestDot = dot; best = k; }
        }
        return best;
    }

    /// <summary>Ring reference tile of a slot at radius <paramref name="r"/> around the integer map centre.</summary>
    public static TilePos Ref(int side, (double X, double Y) v, int r)
    {
        var c = (side - 1) / 2;
        return new TilePos(c + (int)Math.Round(r * v.X), c + (int)Math.Round(r * v.Y));
    }

    /// <summary>Largest ring radius at which every island of every copy keeps the map margin, if the copies then keep
    /// the gap between their islands and every spawn its personal zone; −1 otherwise. <paramref name="slack"/>
    /// widens radii and zones (map side estimate before the real islands exist).</summary>
    public static int Radius(int side, int margin, int gap, RingCluster c, IReadOnlyList<(double X, double Y)> slots, int slack = 0)
    {
        var turns = new int[slots.Count];
        for (var i = 0; i < slots.Count; i++) turns[i] = TurnFor(c.Out, slots[i]);
        for (var r = side / 2; r > 0; r--)
        {
            if (!Fits(side, margin, c, slots, turns, r, slack)) continue;
            return Separated(gap, c, slots, turns, r, side, slack) ? r : -1;
        }
        return -1;
    }

    private static bool Fits(int side, int margin, RingCluster c, IReadOnlyList<(double X, double Y)> slots, int[] turns, int r, int slack)
    {
        for (var i = 0; i < slots.Count; i++)
        {
            var o = Ref(side, slots[i], r);
            foreach (var (dx, dy, rad) in c.Discs)
            {
                var (tx, ty) = Turn(turns[i], dx, dy);
                int x = o.X + tx, y = o.Y + ty, b = rad + slack;
                if (x - b < margin || y - b < margin || x + b > side - 1 - margin || y + b > side - 1 - margin) return false;
            }
        }
        return true;
    }

    private static bool Separated(int gap, RingCluster c, IReadOnlyList<(double X, double Y)> slots, int[] turns, int r, int side, int slack)
    {
        var discs = new List<(int Slot, int X, int Y, int R)>();
        var spawns = new List<(int Slot, int X, int Y)>();
        for (var i = 0; i < slots.Count; i++)
        {
            var o = Ref(side, slots[i], r);
            foreach (var (dx, dy, rad) in c.Discs)
            {
                var (tx, ty) = Turn(turns[i], dx, dy);
                discs.Add((i, o.X + tx, o.Y + ty, rad + slack));
            }
            foreach (var (dx, dy) in c.Spawns)
            {
                var (tx, ty) = Turn(turns[i], dx, dy);
                spawns.Add((i, o.X + tx, o.Y + ty));
            }
        }
        for (var a = 0; a < discs.Count; a++)
        for (var b = a + 1; b < discs.Count; b++)
        {
            if (discs[a].Slot == discs[b].Slot) continue;
            long dx = discs[a].X - discs[b].X, dy = discs[a].Y - discs[b].Y, min = discs[a].R + discs[b].R + gap;
            if (dx * dx + dy * dy < min * min) return false;
        }
        foreach (var s in spawns)
        foreach (var d in discs)
        {
            if (d.Slot == s.Slot) continue;
            long dx = s.X - d.X, dy = s.Y - d.Y, min = c.Near + slack + d.R;
            if (dx * dx + dy * dy < min * min) return false;
        }
        return true;
    }
}

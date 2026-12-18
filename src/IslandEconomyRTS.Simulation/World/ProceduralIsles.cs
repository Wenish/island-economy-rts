using System.Globalization;
using System.Text;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-016 generated archipelago: <see cref="Fair"/> copies one sector (islands, rivers, reefs) by exact
/// 180° (2 players) or 90° (3–4 players) rotation, <see cref="Random"/> generates every island on its own.</summary>
public enum IslesMode
{
    Fair,
    Random,
}

public static partial class ProceduralMaps
{
    /// <summary>Generator version 2 (DD-017 river sources: mountain, lake, coast to coast). Bump (g3) whenever the
    /// algorithm or its constants change: old ids then resolve to "unknown map" instead of a different map.</summary>
    public const string IslesPrefix = "proc_isles_g2_";
    public const int IslesMinPlayers = 2;
    public const int IslesMaxPlayers = 4;
    public const int IslesMinSeed = 1;
    public const int IslesMaxSeed = 999999;

    /// <summary>Self-describing map id <c>proc_isles_g2_&lt;fair|rand&gt;_&lt;players&gt;_&lt;seed&gt;</c> for
    /// <see cref="Content.ContentDatabase.FindMap"/>. Saves and multiplayer guests regenerate the map from it.</summary>
    public static string IslesMapId(IslesMode mode, int players, int seed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(players, IslesMinPlayers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(players, IslesMaxPlayers);
        ArgumentOutOfRangeException.ThrowIfLessThan(seed, IslesMinSeed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seed, IslesMaxSeed);
        var m = mode == IslesMode.Fair ? "fair" : "rand";
        return string.Create(CultureInfo.InvariantCulture, $"{IslesPrefix}{m}_{players}_{seed}");
    }

    /// <summary>Display name, e.g. "Generated Isles (fair, 2 players, seed 1234)".</summary>
    public static string IslesMapName(IslesMode mode, int players, int seed) =>
        string.Create(CultureInfo.InvariantCulture, $"Generated Isles ({(mode == IslesMode.Fair ? "fair" : "random")}, {players} players, seed {seed})");

    /// <summary>Strict canonical parse of <see cref="IslesMapId"/> (no leading zeros, no signs, no spaces).</summary>
    public static bool TryParseIslesMapId(string id, out IslesMode mode, out int players, out int seed)
    {
        mode = IslesMode.Fair;
        players = 0;
        seed = 0;
        if (id is null || !id.StartsWith(IslesPrefix, StringComparison.Ordinal)) return false;
        var rest = id.AsSpan(IslesPrefix.Length);
        if (rest.StartsWith("fair_", StringComparison.Ordinal)) mode = IslesMode.Fair;
        else if (rest.StartsWith("rand_", StringComparison.Ordinal)) mode = IslesMode.Random;
        else return false;
        rest = rest[5..];
        if (rest.Length < 3 || rest[1] != '_' || rest[0] < '0' + IslesMinPlayers || rest[0] > '0' + IslesMaxPlayers) return false;
        var digits = rest[2..];
        if (digits.Length is 0 or > 6 || digits[0] == '0') return false;
        var value = 0;
        foreach (var c in digits)
        {
            if (c is < '0' or > '9') return false;
            value = value * 10 + (c - '0');
        }
        players = rest[0] - '0';
        seed = value;
        return true;
    }

    /// <summary>Null for malformed ids and for the (not observed in sweeps) case that no layout fits; the lobby
    /// should resolve the id through FindMap before starting and offer another seed then.</summary>
    private static MapDefinition? TryCreateIsles(string id)
    {
        if (!TryParseIslesMapId(id, out var mode, out var players, out var seed)) return null;
        try
        {
            return new IslesGenerator(mode, players, seed).Generate();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>Runtime generator behind <see cref="ProceduralMaps.IslesMapId"/> (design: 2026-12-17-rivers-design §B).
/// Order: start islands (shape, layout, harbour, ridges, forest, rivers, guarantees), other islands, trader islet,
/// beach, spawns, reefs, shallows, navigation check. Fair maps generate the base sector and copy it by integer
/// rotation, so mirrored islands are tile-identical including rivers. Everything runs on <see cref="SimRandom"/>
/// streams, integer grids, row-major scans and trig-free arithmetic: bit-identical on every peer.</summary>
internal sealed class IslesGenerator
{
    private const char Sea = '~', Shallow = ':', Beach = '.', Grass = 'g', Forest = 'f', Rock = 'r', River = RiverCarver.RiverChar, Lake = RiverCarver.LakeChar;
    private const int Margin = 6;
    private const int Gap = 7;
    private const int TraderRadius = 4;
    private const int MapAttempts = 12;
    private const int IslandAttempts = 6;
    private const int SpotTries = 100;

    // Seed stages (SimRandom stream = ((mapAttempt * 8 + islandAttempt) * 8 + stage) * 64 + slot).
    private const int StageLayout = 0, StageShape = 1, StageRidge = 2, StageForest = 3, StageRiver = 4, StageReef = 5;

    private enum Kind { Start, Agri, Res, Islet }

    private sealed class Placed
    {
        public required Kind Kind { get; init; }
        public required IslandSketch S { get; init; }
        public required int X { get; init; }
        public required int Y { get; init; }
    }

    private sealed class Instance
    {
        public required Placed Base { get; init; }
        public required int K { get; init; }
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required IslandRole Role { get; init; }
        public required TilePos Centre { get; init; }
        public required double Hx { get; init; }
        public required double Hy { get; init; }
        public required List<TilePos> Iron { get; init; }
        public int StartIndex { get; init; } = -1;
        public TilePos Spawn { get; set; }
    }

    private static readonly string[] StartNames = ["Westerholm", "Osterholm", "Nordholm", "Suderholm"];
    private static readonly string[] AgriNames = ["Cane Key", "Sugar Reach", "Palm Cay", "Sweetwater", "Molasses Key", "Honey Isle", "Reed Cay", "Amber Key"];
    private static readonly string[] ResNames = ["Timberfall", "Ironwood", "Stonehaven", "Pinecrest", "Oakridge", "Cragmoor", "Ashfell", "Elmstead"];
    private static readonly string[] IsletNames = ["Gull Rock", "Seal Islet", "Tern Islet", "Puffin Islet", "Shell Islet", "Crab Islet", "Heron Islet", "Kelp Islet"];

    private readonly IslesMode _mode;
    private readonly int _players;
    private readonly int _seed;
    private readonly int _w;
    private readonly int _h;
    private readonly int _fold;
    private readonly ulong _master;

    private int _attempt;
    /// <summary>Why the last map attempt was rejected (diagnostics in the exception message).</summary>
    private string _failure = "";
    private string _islandFailure = "";
    private char[] _t = [];
    private readonly List<Placed> _bases = [];

    public IslesGenerator(IslesMode mode, int players, int seed)
    {
        _mode = mode;
        _players = players;
        _seed = seed;
        _w = _h = players == 2 ? 176 : 208;
        _fold = mode == IslesMode.Random ? 1 : players == 2 ? 2 : 4;
        _master = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL) ^ ((ulong)players << 8) ^ (mode == IslesMode.Random ? 1UL : 0UL);
    }

    public MapDefinition Generate()
    {
        for (_attempt = 0; _attempt < MapAttempts; _attempt++)
        {
            var map = TryGenerate();
            if (map is not null) return map;
        }
        throw new InvalidOperationException($"No valid map for {ProceduralMaps.IslesMapId(_mode, _players, _seed)} after {MapAttempts} attempts (last: {_failure}).");
    }

    private SimRandom Rng(int islandAttempt, int stage, int slot) =>
        new(_master, stream: (ulong)((((_attempt * 8L) + islandAttempt) * 8 + stage) * 64 + slot));

    /// <summary>Rotation image k of a tile (fold 2: 180°, fold 4: 90° steps; square maps).</summary>
    private TilePos Rot(int k, int x, int y) => (_fold, k) switch
    {
        (_, 0) => new TilePos(x, y),
        (2, _) or (4, 2) => new TilePos(_w - 1 - x, _h - 1 - y),
        (4, 1) => new TilePos(_w - 1 - y, x),
        _ => new TilePos(y, _h - 1 - x),
    };

    private (double X, double Y) RotDir(int k, double x, double y) => (_fold, k) switch
    {
        (_, 0) => (x, y),
        (2, _) or (4, 2) => (-x, -y),
        (4, 1) => (-y, x),
        _ => (y, -x),
    };

    private MapDefinition? TryGenerate()
    {
        _t = new char[_w * _h];
        Array.Fill(_t, Sea);
        _bases.Clear();
        var slot = 0;

        // Start islands: fair = one base start island (copied by rotation), random = one per player.
        var nominal = _players == 2 ? new TilePos(_w / 4, _h / 2) : new TilePos(_w * 27 / 100, _h * 27 / 100);
        var starts = _mode == IslesMode.Fair ? 1 : _players;
        for (var k = 0; k < starts; k++)
        {
            var n = _players == 2 ? Rot4(2 * k, nominal.X, nominal.Y) : Rot4(k, nominal.X, nominal.Y);
            if (!PlaceIsland(Kind.Start, slot++, n)) return Fail($"start island {k}: {_islandFailure}");
        }

        // Other islands. Fair: per sector one resource, one agricultural (sugarcane) island and an optional islet.
        var others = new List<(Kind Kind, bool Required)>();
        if (_mode == IslesMode.Fair)
        {
            others.Add((Kind.Res, true));
            others.Add((Kind.Agri, true));
            if (Rng(0, StageLayout, 63).Chance(0.5)) others.Add((Kind.Islet, false));
        }
        else
        {
            var plan = Rng(0, StageLayout, 62);
            for (var i = 0; i < _players; i++) others.Add((Kind.Agri, true));
            for (var i = 0; i < _players; i++) others.Add((Kind.Res, false));
            for (var i = 0; i < 2; i++) others.Add((plan.Chance(0.5) ? Kind.Agri : Kind.Res, false));
            var islets = plan.Next(1, 3);
            for (var i = 0; i < islets; i++) others.Add((Kind.Islet, false));
        }
        foreach (var (kind, required) in others)
            if (!PlaceIsland(kind, slot++, null) && required) return Fail($"{kind} island: {_islandFailure}");

        var instances = BuildInstances();
        foreach (var inst in instances) Paint(inst);

        // Neutral trader islet in the exact centre (a diamond symmetric under both rotations).
        var traderAnchor = new TilePos(_w / 2 - 1, _h / 2 - 1);
        for (var y = 0; y < _h; y++)
        for (var x = 0; x < _w; x++)
            if (Math.Abs(2 * x - (_w - 1)) + Math.Abs(2 * y - (_h - 1)) <= 7) _t[y * _w + x] = Grass;

        BeachPass();

        // Ship spawns: fair maps rotate the base spawn, so every start is identical.
        TilePos? baseSpawn = null;
        foreach (var inst in instances.Where(i => i.StartIndex >= 0))
        {
            TilePos? spawn;
            if (_mode == IslesMode.Fair && baseSpawn is { } b) spawn = Rot(inst.K, b.X, b.Y);
            else spawn = FindSpawn(inst.Centre, inst.Hx, inst.Hy);
            if (spawn is null) return Fail("spawn");
            if (_mode == IslesMode.Fair && inst.K == 0) baseSpawn = spawn;
            inst.Spawn = spawn.Value;
        }
        var dock = FindSpawnStraight(traderAnchor, 0, 1, 2);
        if (dock is null) return Fail("trader dock");

        var spawns = instances.Where(i => i.StartIndex >= 0).Select(i => i.Spawn).Append(dock.Value).ToList();
        PlaceReefs(spawns);
        ShallowPass();
        if (!Navigable(spawns)) return Fail("navigation");

        var def = BuildDefinition(instances, traderAnchor, dock.Value);
        try
        {
            TileMap.FromDefinition(def);
        }
        catch (FormatException ex)
        {
            return Fail(ex.Message);
        }
        return def;
    }

    private MapDefinition? Fail(string reason)
    {
        _failure = reason;
        return null;
    }

    /// <summary>90° rotation independent of the map's fold (random 3–4 player maps place start anchors with it).</summary>
    private TilePos Rot4(int k, int x, int y) => k switch
    {
        0 => new TilePos(x, y),
        1 => new TilePos(_w - 1 - y, x),
        2 => new TilePos(_w - 1 - x, _h - 1 - y),
        _ => new TilePos(y, _h - 1 - x),
    };

    // ------------------------------------------------------------------ islands

    private static (double Min, double Max, double Forest) Params(Kind kind) => kind switch
    {
        Kind.Start => (21, 23, 0.40),
        Kind.Agri => (12, 15, 0.15),
        Kind.Res => (14, 17, 0.65),
        _ => (6, 9, 0.30),
    };

    private bool PlaceIsland(Kind kind, int slot, TilePos? nominal)
    {
        var (rMin, rMax, forest) = Params(kind);
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var shapeRng = Rng(ia, StageShape, slot);
            var radius = rMin + shapeRng.NextDouble() * (rMax - rMin);
            // Crowded layouts: later attempts of secondary islands shrink (up to 25 %).
            if (kind != Kind.Start) radius *= 1 - 0.05 * ia;
            var s = IslandPainter.Shape(radius, shapeRng);
            var layout = Rng(ia, StageLayout, slot);
            if (FindSpot(s.BoundRadius, nominal, layout) is not { } spot) { _islandFailure = "no free spot"; continue; }

            // Harbour: start islands face the map centre (±30° fair, ±60° random); others any direction.
            if (kind == Kind.Start)
            {
                var vx = (_w - 1) / 2.0 - spot.X;
                var vy = (_h - 1) / 2.0 - spot.Y;
                var len = Math.Sqrt(vx * vx + vy * vy);
                if (len < 1) (vx, vy, len) = (1, 0, 1);
                vx /= len;
                vy /= len;
                var u = (layout.NextDouble() * 2 - 1) * (_mode == IslesMode.Fair ? 0.577 : 1.732);
                var hx = vx - vy * u;
                var hy = vy + vx * u;
                var hl = Math.Sqrt(hx * hx + hy * hy);
                s.Hx = hx / hl;
                s.Hy = hy / hl;
            }
            else
            {
                (s.Hx, s.Hy) = IslandPainter.RandomUnit(layout);
            }

            var dist = IslandPainter.SeaDistance(s);
            var ridges = Rng(ia, StageRidge, slot);
            var ok = kind switch
            {
                Kind.Start => IslandPainter.AddRidge(s, dist, iron: true, ridges) && IslandPainter.AddRidge(s, dist, iron: false, ridges),
                Kind.Res => IslandPainter.AddRidge(s, dist, iron: true, ridges, maxRows: 6),
                Kind.Agri => IslandPainter.AddRidge(s, dist, iron: false, ridges, maxRows: 5) || true,
                _ => true,
            };
            if (!ok) { _islandFailure = "no mountain fits"; continue; }
            if (kind is Kind.Start or Kind.Res && ridges.Chance(0.5)) IslandPainter.AddRidge(s, dist, iron: false, ridges, maxRows: 5);
            IslandPainter.PaintForest(s, forest, Rng(ia, StageForest, slot));
            if (kind != Kind.Islet) IslandPainter.CarveRivers(s, Rng(ia, StageRiver, slot));
            if (kind == Kind.Start && IslesGuarantees.Check(s) is { } broken) { _islandFailure = broken; continue; }

            _bases.Add(new Placed { Kind = kind, S = s, X = spot.X, Y = spot.Y });
            return true;
        }
        return false;
    }

    private TilePos? FindSpot(int bound, TilePos? nominal, SimRandom rng)
    {
        var lo = Margin + bound;
        var hi = _w - 1 - Margin - bound;
        if (hi < lo) return null;
        for (var i = 0; i < SpotTries; i++)
        {
            var x = nominal is { } n ? n.X + rng.Next(-10, 11) : rng.Next(lo, hi + 1);
            var y = nominal is { } m ? m.Y + rng.Next(-10, 11) : rng.Next(lo, hi + 1);
            if (Free(x, y, bound)) return new TilePos(x, y);
        }
        return null;
    }

    /// <summary>Bounding discs (+ <see cref="Gap"/>) clear of the margin, the trader islet, all placed islands and
    /// all rotation images (including the candidate's own).</summary>
    private bool Free(int x, int y, int bound)
    {
        if (x - bound < Margin || y - bound < Margin || x + bound > _w - 1 - Margin || y + bound > _h - 1 - Margin) return false;
        long tx = 2L * x - (_w - 1), ty = 2L * y - (_h - 1);
        long tr = 2L * (bound + TraderRadius + Gap);
        if (tx * tx + ty * ty < tr * tr) return false;
        for (var k = 1; k < _fold; k++)
        {
            var img = Rot(k, x, y);
            if (Dist2(img.X - x, img.Y - y) < Sq(2 * bound + Gap)) return false;
        }
        foreach (var p in _bases)
        for (var k = 0; k < _fold; k++)
        {
            var img = Rot(k, p.X, p.Y);
            if (Dist2(img.X - x, img.Y - y) < Sq(bound + p.S.BoundRadius + Gap)) return false;
        }
        return true;
    }

    private static long Dist2(long dx, long dy) => dx * dx + dy * dy;
    private static long Sq(long v) => v * v;

    private List<Instance> BuildInstances()
    {
        var list = new List<Instance>();
        var counters = new Dictionary<Kind, int>();
        var startIndex = 0;
        // Start islands first (start index order), then the rest; images follow their base in rotation order.
        foreach (var start in new[] { true, false })
        foreach (var b in _bases)
        {
            if ((b.Kind == Kind.Start) != start) continue;
            for (var k = 0; k < _fold; k++)
            {
                var kind = b.Kind;
                var isStart = kind == Kind.Start && startIndex < _players;
                var n = counters.GetValueOrDefault(kind) + 1;
                counters[kind] = n;
                var (id, name, role) = kind switch
                {
                    Kind.Start when isStart => ($"start_{n}", Pick(StartNames, n), IslandRole.Start),
                    Kind.Start => ("free_holm", "Free Holm", IslandRole.Resource),
                    Kind.Agri => ($"agri_{n}", Pick(AgriNames, n), IslandRole.Agricultural),
                    Kind.Res => ($"res_{n}", Pick(ResNames, n), IslandRole.Resource),
                    _ => ($"islet_{n}", Pick(IsletNames, n), IslandRole.Resource),
                };
                var (hx, hy) = RotDir(k, b.S.Hx, b.S.Hy);
                list.Add(new Instance
                {
                    Base = b,
                    K = k,
                    Id = id,
                    Name = name,
                    Role = role,
                    Centre = Rot(k, b.X, b.Y),
                    Hx = hx,
                    Hy = hy,
                    Iron = b.S.Iron.Select(p => Rot(k, b.X + p.X - b.S.Cx, b.Y + p.Y - b.S.Cy)).ToList(),
                    StartIndex = isStart ? startIndex++ : -1,
                });
            }
        }
        return list;
    }

    private static string Pick(string[] pool, int n) =>
        n <= pool.Length ? pool[n - 1] : string.Create(CultureInfo.InvariantCulture, $"{pool[(n - 1) % pool.Length]} {n}");

    private void Paint(Instance inst)
    {
        var s = inst.Base.S;
        for (var ly = 0; ly < s.H; ly++)
        for (var lx = 0; lx < s.W; lx++)
        {
            var c = s.T[ly * s.W + lx];
            if (c == Sea) continue;
            var p = Rot(inst.K, inst.Base.X + lx - s.Cx, inst.Base.Y + ly - s.Cy);
            _t[p.Y * _w + p.X] = c;
        }
    }

    // ------------------------------------------------------------------ map passes

    /// <summary>Land 8-adjacent to the sea becomes beach; river mouths stay river (lakes lie inland anyway).</summary>
    private void BeachPass()
    {
        var beach = new List<int>();
        for (var y = 0; y < _h; y++)
        for (var x = 0; x < _w; x++)
        {
            var c = _t[y * _w + x];
            if (c is Sea or River or Lake) continue;
            var near = false;
            for (var dy = -1; dy <= 1 && !near; dy++)
            for (var dx = -1; dx <= 1; dx++)
            {
                var nx = x + dx;
                var ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= _w || ny >= _h || _t[ny * _w + nx] == Sea) { near = true; break; }
            }
            if (near) beach.Add(y * _w + x);
        }
        foreach (var i in beach) _t[i] = Beach;
    }

    private bool IsOpenSea(int x, int y, int clearance)
    {
        for (var dy = -clearance; dy <= clearance; dy++)
        for (var dx = -clearance; dx <= clearance; dx++)
        {
            var nx = x + dx;
            var ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= _w || ny >= _h || _t[ny * _w + nx] != Sea) return false;
        }
        return true;
    }

    /// <summary>Walks from the island centre along the harbour direction off the coast, then 5+ tiles out to a
    /// water tile with 2 tiles of open sea around.</summary>
    private TilePos? FindSpawn(TilePos centre, double hx, double hy)
    {
        var first = -1;
        for (var i = 1; i < 80; i++)
        {
            var x = centre.X + (int)Math.Round(i * hx);
            var y = centre.Y + (int)Math.Round(i * hy);
            if (x < 0 || y < 0 || x >= _w || y >= _h) return null;
            if (first < 0)
            {
                if (_t[y * _w + x] == Sea) first = i;
                continue;
            }
            if (i >= first + 5 && IsOpenSea(x, y, 2)) return new TilePos(x, y);
            if (i > first + 25) return null;
        }
        return null;
    }

    private TilePos? FindSpawnStraight(TilePos from, int dx, int dy, int extra)
    {
        var x = from.X;
        var y = from.Y;
        while (x >= 0 && y >= 0 && x < _w && y < _h && _t[y * _w + x] != Sea) { x += dx; y += dy; }
        x += dx * extra;
        y += dy * extra;
        return x >= 0 && y >= 0 && x < _w && y < _h && _t[y * _w + x] == Sea ? new TilePos(x, y) : null;
    }

    private static readonly TilePos[] ReefShape = [new(0, 0), new(1, 0), new(0, 1), new(1, 1), new(-1, 0)];

    /// <summary>Small rock reefs in open water (2 per sector), ≥ 4 tiles from land, ≥ 6 from spawns and the dock.</summary>
    private void PlaceReefs(List<TilePos> keepAway)
    {
        var rng = Rng(0, StageReef, 0);
        var count = _mode == IslesMode.Fair ? 2 : 2 * _players;
        var tiles = new List<TilePos>(ReefShape.Length * 4);
        for (var r = 0; r < count; r++)
        {
            for (var tries = 0; tries < 40; tries++)
            {
                var cx = rng.Next(6, _w - 6);
                var cy = rng.Next(6, _h - 6);
                tiles.Clear();
                for (var k = 0; k < _fold; k++)
                foreach (var d in ReefShape)
                    tiles.Add(Rot(k, cx + d.X, cy + d.Y));
                if (tiles.Any(t => !IsOpenSea(t.X, t.Y, 4) || keepAway.Any(s => s.ChebyshevDistance(t) < 6))) continue;
                // Images must stay apart from each other too.
                if (tiles.Distinct().Count() != tiles.Count) continue;
                foreach (var t in tiles) _t[t.Y * _w + t.X] = Rock;
                break;
            }
        }
    }

    /// <summary>Ocean within 2 tiles (Euclidean) of anything that is not sea becomes shallow water.</summary>
    private void ShallowPass()
    {
        var shallow = new List<int>();
        for (var y = 0; y < _h; y++)
        for (var x = 0; x < _w; x++)
        {
            if (_t[y * _w + x] != Sea) continue;
            var near = false;
            for (var dy = -2; dy <= 2 && !near; dy++)
            for (var dx = -2; dx <= 2; dx++)
            {
                if (dx * dx + dy * dy > 4) continue;
                var nx = x + dx;
                var ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                var c = _t[ny * _w + nx];
                if (c != Sea && c != Shallow) { near = true; break; }
            }
            if (near) shallow.Add(y * _w + x);
        }
        foreach (var i in shallow) _t[i] = Shallow;
    }

    /// <summary>Every spawn and the trader dock lie in one navigable water body.</summary>
    private bool Navigable(List<TilePos> points)
    {
        var seen = new bool[_w * _h];
        var stack = new Stack<int>();
        var s = points[0].Y * _w + points[0].X;
        seen[s] = true;
        stack.Push(s);
        while (stack.TryPop(out var i))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % _w + d.X;
                var ny = i / _w + d.Y;
                if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                var j = ny * _w + nx;
                if (seen[j] || _t[j] is not (Sea or Shallow)) continue;
                seen[j] = true;
                stack.Push(j);
            }
        }
        return points.All(p => seen[p.Y * _w + p.X]);
    }

    // ------------------------------------------------------------------ definition

    private static readonly (double X, double Y)[] Octants =
    [
        (1, 0), (0.7071067811865476, 0.7071067811865476), (0, 1), (-0.7071067811865476, 0.7071067811865476),
        (-1, 0), (-0.7071067811865476, -0.7071067811865476), (0, -1), (0.7071067811865476, -0.7071067811865476),
    ];

    /// <summary>Ship heading for a harbour direction, snapped to 45° (archipelago_01 convention: east → 180°).</summary>
    private static double ShipRotation(double hx, double hy)
    {
        var best = 0;
        var bestDot = double.MinValue;
        for (var k = 0; k < Octants.Length; k++)
        {
            var dot = Octants[k].X * hx + Octants[k].Y * hy;
            if (dot > bestDot) { bestDot = dot; best = k; }
        }
        return (180 + 45 * best) % 360;
    }

    private MapDefinition BuildDefinition(List<Instance> instances, TilePos traderAnchor, TilePos dock)
    {
        var islands = new List<IslandDefinition>();
        foreach (var inst in instances)
        {
            var s = inst.Base.S;
            var forest = s.T.Count(c => c == Forest);
            var rock = s.Iron.Count > 0 || s.PlainRidges > 0;
            var resources = new List<IslandResourceDefinition>();
            if (rock) resources.Add(new IslandResourceDefinition { Id = "rock" });
            if (forest >= 30)
                resources.Add(new IslandResourceDefinition { Id = "forest", Richness = inst.Base.Kind == Kind.Res ? 1.5 : 1.0 });
            resources.Add(new IslandResourceDefinition { Id = "fish", Richness = inst.Base.Kind == Kind.Res ? 1.5 : 1.0 });
            islands.Add(new IslandDefinition
            {
                Id = inst.Id,
                Name = inst.Name,
                Anchor = inst.Centre,
                Role = inst.Role,
                Settleable = true,
                Fertilities = inst.Base.Kind == Kind.Agri ? ["grain", "sugarcane"] : ["grain"],
                IronDeposits = inst.Iron,
                Resources = resources,
            });
        }
        islands.Add(new IslandDefinition
        {
            Id = "trader_islet",
            Name = "Free Harbour",
            Anchor = traderAnchor,
            Role = IslandRole.Neutral,
            Settleable = false,
            Fertilities = [],
            Resources = [],
        });

        var starts = instances.Where(i => i.StartIndex >= 0).OrderBy(i => i.StartIndex).Select(i => new StartPositionDefinition
        {
            Index = i.StartIndex,
            ShipSpawn = i.Spawn,
            ShipRotationDegrees = ShipRotation(i.Hx, i.Hy),
            HomeIslandId = i.Id,
        }).ToList();

        var rows = new List<string>(_h);
        var sb = new StringBuilder(_w);
        for (var y = 0; y < _h; y++)
        {
            sb.Clear();
            sb.Append(_t, y * _w, _w);
            rows.Add(sb.ToString());
        }

        return new MapDefinition
        {
            Id = ProceduralMaps.IslesMapId(_mode, _players, _seed),
            Name = ProceduralMaps.IslesMapName(_mode, _players, _seed),
            Width = _w,
            Height = _h,
            Legend = new Dictionary<string, TerrainType>
            {
                ["~"] = TerrainType.Ocean,
                [":"] = TerrainType.ShallowWater,
                ["."] = TerrainType.Beach,
                ["g"] = TerrainType.Grass,
                ["f"] = TerrainType.Forest,
                ["r"] = TerrainType.Rock,
                ["w"] = TerrainType.River,
                ["l"] = TerrainType.Lake,
            },
            Islands = islands,
            StartPositions = starts,
            Traders = [new TraderPlacementDefinition { TraderId = "neutral_trader", Dock = dock, IslandId = "trader_islet" }],
            Rows = rows,
        };
    }
}

/// <summary>Per start island promises of the generator (pre-beach, on the sketch): land 1100–1800, inland forest ≥ 150,
/// an iron mountain with ≥ 3 mine faces and a plain mountain with a quarry face in the harbour's building region,
/// which holds ≥ 700 inland building tiles. DD-018: Medium start islands (max class m) and regions of a shared
/// continent use their own <see cref="StartPromise"/>.</summary>
internal static class IslesGuarantees
{
    public const int MinLand = 1100, MaxLand = 1800, MinForest = 150, MinHarbourLand = 700, MinIronFaces = 3;

    public static bool StartIsland(IslandSketch s) => Check(s) is null;

    /// <summary>Null if all guarantees of the Large start promise hold, else the first failed one.</summary>
    public static string? Check(IslandSketch s) => Check(s, StartPromise.Large);

    /// <summary>Null if all guarantees of <paramref name="promise"/> hold, else the first failed one. With a
    /// <paramref name="region"/> only its domain counts (land, forest, building region) and its harbour point is
    /// used; iron markers must lie in the domain.</summary>
    public static string? Check(IslandSketch s, StartPromise promise, RegionFrame? region = null)
    {
        bool InDomain(int i) => region?.Domain is not { } dom || dom[i];

        var land = 0;
        if (region?.Domain is null) land = s.Land;
        else
            for (var i = 0; i < s.T.Length; i++)
                if (s.IsLand(i) && InDomain(i)) land++;
        if (land < promise.MinLand || land > promise.MaxLand) return $"land {land}";
        var ironMarkers = s.Iron.Where(m => InDomain(m.Y * s.W + m.X)).ToList();
        if (ironMarkers.Count == 0 || (region is null && s.PlainRidges == 0)) return "mountains";

        var n = s.T.Length;
        var iron = new bool[n];
        var stack = new Stack<int>();
        foreach (var m in ironMarkers)
        {
            var i0 = m.Y * s.W + m.X;
            if (s.T[i0] != 'r' || iron[i0]) continue;
            iron[i0] = true;
            stack.Push(i0);
            while (stack.TryPop(out var i))
            foreach (var d in TilePos.Orthogonal)
            {
                var j = i + d.Y * s.W + d.X;
                if (iron[j] || s.T[j] != 'r') continue;
                iron[j] = true;
                stack.Push(j);
            }
        }

        // Inland building tiles: grass/forest not 8-adjacent to the sea (those turn into reserved beach).
        var core = new bool[n];
        for (var y = 1; y < s.H - 1; y++)
        for (var x = 1; x < s.W - 1; x++)
        {
            var i = y * s.W + x;
            if (s.T[i] is not ('g' or 'f') || !InDomain(i)) continue;
            var inland = true;
            foreach (var d in TilePos.AllNeighbours)
                if (s.T[i + d.Y * s.W + d.X] == '~') { inland = false; break; }
            core[i] = inland;
        }
        var forest = 0;
        for (var i = 0; i < n; i++)
            if (core[i] && s.T[i] == 'f') forest++;
        if (forest < promise.MinForest) return $"forest {forest}";

        var harbour = region?.HarbourPoint ?? s.Harbour;
        var start = -1;
        var best = int.MaxValue;
        for (var i = 0; i < n; i++)
        {
            if (!core[i]) continue;
            var d2 = new TilePos(i % s.W, i / s.W).DistanceSquared(harbour);
            if (d2 < best) { best = d2; start = i; }
        }
        if (start < 0) return "no harbour";

        var comp = new bool[n];
        comp[start] = true;
        stack.Push(start);
        var size = 0;
        var ironFaces = 0;
        var plainFaces = 0;
        while (stack.TryPop(out var i))
        {
            size++;
            bool ironFace = false, plainFace = false;
            foreach (var d in TilePos.Orthogonal)
            {
                var j = i + d.Y * s.W + d.X;
                if (s.T[j] == 'r') { if (iron[j]) ironFace = true; else plainFace = true; }
                if (comp[j] || !core[j]) continue;
                comp[j] = true;
                stack.Push(j);
            }
            if (ironFace) ironFaces++;
            if (plainFace) plainFaces++;
        }
        if (size < promise.MinHarbourLand) return $"harbour land {size}";
        if (ironFaces < MinIronFaces) return $"iron faces {ironFaces}";
        if (plainFaces < 1) return "quarry face";
        return null;
    }
}

/// <summary>DD-018 start promise: building land range, inland forest and harbour building region minimums (iron
/// faces ≥ 3 and a quarry face always).</summary>
internal sealed record StartPromise(int MinLand, int MaxLand, int MinForest, int MinHarbourLand)
{
    public static readonly StartPromise Large = new(IslesGuarantees.MinLand, IslesGuarantees.MaxLand, IslesGuarantees.MinForest, IslesGuarantees.MinHarbourLand);
    public static readonly StartPromise Medium = new(800, 1099, 110, 500);
    public static readonly StartPromise Region = new(1100, int.MaxValue, 150, 700);
}

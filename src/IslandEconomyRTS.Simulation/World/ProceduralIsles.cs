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
    /// <summary>Generator version 3 (DD-018 island shapes, size classes, round lakes). Bump (g4) whenever the
    /// algorithm or its constants change: old ids then resolve to "unknown map" instead of a different map.</summary>
    public const string IslesPrefix = "proc_isles_g3_";
    public const int IslesMinPlayers = 2;
    public const int IslesMaxPlayers = 4;
    public const int IslesMinSeed = 1;
    public const int IslesMaxSeed = 999999;
    /// <summary>Lobby default island classes: smallest Small, largest Large (id suffix <c>sl</c>).</summary>
    public const IslandSizeClass IslesDefaultMinClass = IslandSizeClass.Small;
    public const IslandSizeClass IslesDefaultMaxClass = IslandSizeClass.Large;

    /// <summary>Allowed lobby combination: smallest ∈ {Small, Medium, Large}, largest ∈ {Medium, Large, Huge},
    /// smallest ≤ largest; a shared (joint) start needs largest = Huge.</summary>
    public static bool IsValidIslesClasses(IslandSizeClass min, IslandSizeClass max, bool shared = false) =>
        min is >= IslandSizeClass.Small and <= IslandSizeClass.Large
        && max is >= IslandSizeClass.Medium and <= IslandSizeClass.Huge
        && min <= max
        && (!shared || max == IslandSizeClass.Huge);

    /// <summary>Self-describing map id <c>proc_isles_g3_&lt;fair|rand&gt;_&lt;players&gt;_&lt;seed&gt;_&lt;min&gt;&lt;max&gt;[j]</c>
    /// (class letters s/m/l/h, <c>j</c> = all players start on the shared huge continent) for
    /// <see cref="Content.ContentDatabase.FindMap"/>. Saves and multiplayer guests regenerate the map from it.</summary>
    public static string IslesMapId(IslesMode mode, int players, int seed,
        IslandSizeClass min = IslesDefaultMinClass, IslandSizeClass max = IslesDefaultMaxClass, bool shared = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(players, IslesMinPlayers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(players, IslesMaxPlayers);
        ArgumentOutOfRangeException.ThrowIfLessThan(seed, IslesMinSeed);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seed, IslesMaxSeed);
        if (!IsValidIslesClasses(min, max, shared))
            throw new ArgumentException($"Invalid island classes {min}–{max}{(shared ? " (shared start)" : "")}.", nameof(max));
        var m = mode == IslesMode.Fair ? "fair" : "rand";
        return string.Create(CultureInfo.InvariantCulture, $"{IslesPrefix}{m}_{players}_{seed}_{ClassLetter(min)}{ClassLetter(max)}{(shared ? "j" : "")}");
    }

    /// <summary>Display name, e.g. "Generated Isles (fair, 2 players, seed 1234, small–large islands)".</summary>
    public static string IslesMapName(IslesMode mode, int players, int seed,
        IslandSizeClass min = IslesDefaultMinClass, IslandSizeClass max = IslesDefaultMaxClass, bool shared = false) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Generated Isles ({(mode == IslesMode.Fair ? "fair" : "random")}, {players} players, seed {seed}, {ClassWord(min)}–{ClassWord(max)} islands{(shared ? ", shared start" : "")})");

    private static char ClassLetter(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Small => 's',
        IslandSizeClass.Medium => 'm',
        IslandSizeClass.Large => 'l',
        _ => 'h',
    };

    private static string ClassWord(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Small => "small",
        IslandSizeClass.Medium => "medium",
        IslandSizeClass.Large => "large",
        _ => "huge",
    };

    private static IslandSizeClass? ClassOfLetter(char c) => c switch
    {
        's' => IslandSizeClass.Small,
        'm' => IslandSizeClass.Medium,
        'l' => IslandSizeClass.Large,
        'h' => IslandSizeClass.Huge,
        _ => null,
    };

    /// <summary>Strict canonical parse of <see cref="IslesMapId"/> ignoring the island classes.</summary>
    public static bool TryParseIslesMapId(string id, out IslesMode mode, out int players, out int seed) =>
        TryParseIslesMapId(id, out mode, out players, out seed, out _, out _, out _);

    /// <summary>Strict canonical parse of <see cref="IslesMapId"/> (no leading zeros, no signs, no spaces, lowercase
    /// class letters forming a valid <see cref="IsValidIslesClasses"/> combination, nothing after).</summary>
    public static bool TryParseIslesMapId(string id, out IslesMode mode, out int players, out int seed,
        out IslandSizeClass min, out IslandSizeClass max, out bool shared)
    {
        mode = IslesMode.Fair;
        players = 0;
        seed = 0;
        min = IslesDefaultMinClass;
        max = IslesDefaultMaxClass;
        shared = false;
        if (id is null || !id.StartsWith(IslesPrefix, StringComparison.Ordinal)) return false;
        var rest = id.AsSpan(IslesPrefix.Length);
        if (rest.StartsWith("fair_", StringComparison.Ordinal)) mode = IslesMode.Fair;
        else if (rest.StartsWith("rand_", StringComparison.Ordinal)) mode = IslesMode.Random;
        else return false;
        rest = rest[5..];
        if (rest.Length < 3 || rest[1] != '_' || rest[0] < '0' + IslesMinPlayers || rest[0] > '0' + IslesMaxPlayers) return false;
        var tail = rest[2..];
        var underscore = tail.IndexOf('_');
        if (underscore < 0) return false;
        var digits = tail[..underscore];
        var classes = tail[(underscore + 1)..];
        if (digits.Length is 0 or > 6 || digits[0] == '0') return false;
        var value = 0;
        foreach (var c in digits)
        {
            if (c is < '0' or > '9') return false;
            value = value * 10 + (c - '0');
        }
        if (classes.Length is not (2 or 3)) return false;
        if (ClassOfLetter(classes[0]) is not { } lo || ClassOfLetter(classes[1]) is not { } hi) return false;
        var joint = classes.Length == 3;
        if (joint && classes[2] != 'j') return false;
        if (!IsValidIslesClasses(lo, hi, joint)) return false;
        players = rest[0] - '0';
        seed = value;
        min = lo;
        max = hi;
        shared = joint;
        return true;
    }

    /// <summary>Null for malformed ids and for the (not observed in sweeps) case that no layout fits; the lobby
    /// should resolve the id through FindMap before starting and offer another seed then.</summary>
    private static MapDefinition? TryCreateIsles(string id) => TryCreateIsles(id, out _);

    private static MapDefinition? TryCreateIsles(string id, out string? failure)
    {
        failure = null;
        if (!TryParseIslesMapId(id, out var mode, out var players, out var seed, out var min, out var max, out var shared))
        {
            failure = "malformed id";
            return null;
        }
        try
        {
            return new IslesGenerator(mode, players, seed, min, max, shared).Generate();
        }
        catch (InvalidOperationException ex)
        {
            failure = ex.Message;
            return null;
        }
    }

    /// <summary>Diagnostics (benchmark, tools): why <paramref name="id"/> generates no map, null if it does.</summary>
    public static string? IslesFailure(string id)
    {
        TryCreateIsles(id, out var failure);
        return failure;
    }
}

/// <summary>Runtime generator behind <see cref="ProceduralMaps.IslesMapId"/> (design: 2026-12-17-rivers-design §B,
/// 2026-12-18-island-shapes-design §4–§5). Order: huge continent (largest class Huge) at the centre, trader islet
/// reserved, start islands (archetype shape, harbour, ridges, forest, rivers, guarantees), other islands, beach,
/// spawns, reefs, shallows, navigation check. Fair maps generate the base sector and copy it by integer rotation, so
/// mirrored islands are tile-identical including rivers. Everything runs on <see cref="SimRandom"/> streams, integer
/// grids, row-major scans and trig-free arithmetic: bit-identical on every peer.</summary>
internal sealed class IslesGenerator
{
    private const char Sea = '~', Shallow = ':', Beach = '.', Grass = 'g', Forest = 'f', Rock = 'r', River = RiverCarver.RiverChar, Lake = RiverCarver.LakeChar;
    private const int Margin = 6;
    private const int Gap = 7;
    private const int TraderRadius = 4;
    private const int MapAttempts = 12;
    private const int IslandAttempts = 6;
    private const int SpotTries = 100;
    private const int ContinentSlot = 48;
    /// <summary>Seed slots 56–63: features of the continent regions.</summary>
    private const int RegionSlot = 56;
    /// <summary>Shared continents: harbour points of different regions at least this far apart.</summary>
    public const int MinRegionHarbourDistance = 48;
    /// <summary>Ship spawns of different players at least this far apart.</summary>
    public const int MinSpawnDistance = 30;

    // Seed stages (SimRandom stream = ((mapAttempt * 8 + islandAttempt) * 8 + stage) * 64 + slot).
    private const int StageLayout = 0, StageShape = 1, StageRidge = 2, StageForest = 3, StageRiver = 4, StageReef = 5, StageClass = 6, StageContinent = 7;

    private enum Kind { Start, Agri, Res, Islet, Huge }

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
        /// <summary>Flood-fill anchor (a building tile, never the bay/lagoon water at the geometric centre).</summary>
        public required TilePos Anchor { get; init; }
        public required TilePos Harbour { get; init; }
        public required double Hx { get; init; }
        public required double Hy { get; init; }
        public required List<TilePos> Iron { get; init; }
        public int StartIndex { get; init; } = -1;
    }

    /// <summary>Area kept clear of islands: disc around the doubled centre (X2, Y2) (half-tile exact) with radius R.</summary>
    private readonly record struct Reserved(long X2, long Y2, int R);

    /// <summary>Neutral trader islet: diamond around the doubled centre, dock direction (fair: rotation index K).</summary>
    private readonly record struct TraderSpot(long X2, long Y2, int Dx, int Dy, int K);

    /// <summary>One player start: home island, harbour point and direction, rotation index (fair copies).</summary>
    private sealed class StartSlot
    {
        public required int Index { get; init; }
        public required string Home { get; init; }
        public required TilePos Harbour { get; init; }
        public required double Hx { get; init; }
        public required double Hy { get; init; }
        public required int K { get; init; }
        public TilePos Spawn { get; set; }
    }

    private static readonly string[] StartNames = ["Westerholm", "Osterholm", "Nordholm", "Suderholm"];
    private static readonly string[] AgriNames = ["Cane Key", "Sugar Reach", "Palm Cay", "Sweetwater", "Molasses Key", "Honey Isle", "Reed Cay", "Amber Key"];
    private static readonly string[] ResNames = ["Timberfall", "Ironwood", "Stonehaven", "Pinecrest", "Oakridge", "Cragmoor", "Ashfell", "Elmstead"];
    private static readonly string[] IsletNames = ["Gull Rock", "Seal Islet", "Tern Islet", "Puffin Islet", "Shell Islet", "Crab Islet", "Heron Islet", "Kelp Islet"];
    private static readonly (int X, int Y)[] Diagonals = [(-1, -1), (1, -1), (1, 1), (-1, 1)];
    private static readonly (int X, int Y)[] Axes = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private readonly IslesMode _mode;
    private readonly int _players;
    private readonly int _seed;
    private readonly IslandSizeClass _min;
    private readonly IslandSizeClass _max;
    private readonly bool _shared;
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
    private readonly List<Reserved> _reserved = [];
    private Placed? _continent;
    private bool _continentSugar;

    public IslesGenerator(IslesMode mode, int players, int seed,
        IslandSizeClass min = ProceduralMaps.IslesDefaultMinClass, IslandSizeClass max = ProceduralMaps.IslesDefaultMaxClass,
        bool shared = false)
    {
        _mode = mode;
        _players = players;
        _seed = seed;
        _min = min;
        _max = max;
        _shared = shared && max == IslandSizeClass.Huge;
        _w = _h = MapSize(players, min, max);
        _fold = mode == IslesMode.Random ? 1 : players == 2 ? 2 : 4;
        _master = unchecked((ulong)seed * 0x9E3779B97F4A7C15UL) ^ ((ulong)players << 8) ^ (mode == IslesMode.Random ? 1UL : 0UL)
            ^ ((ulong)min << 12) ^ ((ulong)max << 16) ^ (_shared ? 1UL << 20 : 0UL);
    }

    /// <summary>Square map side (even) per lobby class combination, 2 / 3–4 players: sm 160/192, sl 176/208,
    /// sh 256/288, mm 176/208, ml 192/224, mh 272/304, ll 208/272, lh 288/320 (without small islands nothing fills
    /// the gaps between the bounding discs).</summary>
    public static int MapSize(int players, IslandSizeClass min, IslandSizeClass max)
    {
        var two = players == 2;
        var size = max switch
        {
            IslandSizeClass.Medium => two ? 160 : 192,
            IslandSizeClass.Large => two ? 176 : 208,
            _ => two ? 256 : 288,
        };
        return size + min switch
        {
            IslandSizeClass.Small => 0,
            IslandSizeClass.Medium => 16,
            _ => two || max == IslandSizeClass.Huge ? 32 : 64,
        };
    }

    private string Id => ProceduralMaps.IslesMapId(_mode, _players, _seed, _min, _max, _shared);

    public MapDefinition Generate()
    {
        for (_attempt = 0; _attempt < MapAttempts; _attempt++)
        {
            var map = TryGenerate();
            if (map is not null) return map;
        }
        throw new InvalidOperationException($"No valid map for {Id} after {MapAttempts} attempts (last: {_failure}).");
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
        _reserved.Clear();
        _continent = null;
        var slot = 0;

        // Largest class Huge: a continent at the centre. Shared (joint) start: every player starts on it; fair
        // continents are exactly rotation-symmetric.
        if (_max == IslandSizeClass.Huge && !PlaceContinent()) return Fail($"continent: {_islandFailure}");

        // Trader islets: the exact centre without a continent; fair continents get one per sector (rotation images
        // in the bays between the lobes), random continents one beside the continent on a random axis.
        var traders = new List<TraderSpot>();
        if (_continent is not { } cont)
        {
            traders.Add(new TraderSpot(_w - 1, _h - 1, 0, 1, 0));
        }
        else if (_mode == IslesMode.Fair)
        {
            var r = cont.S.BoundRadius + Gap + TraderRadius + 2;
            var (dx, dy, off) = _fold == 4 ? (0, -1, r) : (1, -1, (int)Math.Round(r * 0.7071067811865476));
            var x2 = _w - 1 + 2L * dx * off;
            var y2 = _h - 1 + 2L * dy * off;
            var ax = (int)((x2 - 1) / 2);
            var ay = (int)((y2 - 1) / 2);
            if (ax - TraderRadius - 2 < Margin || ay - TraderRadius - 2 < Margin
                || ax + TraderRadius + 3 > _w - 1 - Margin || ay + TraderRadius + 3 > _h - 1 - Margin) return Fail("trader islet");
            for (var k = 0; k < _fold; k++)
            {
                var (kx2, ky2) = RotDoubled(k, x2, y2);
                var (kdx, kdy) = RotDir(k, dx, dy);
                traders.Add(new TraderSpot(kx2, ky2, (int)kdx, (int)kdy, k));
            }
        }
        else
        {
            var pick = Rng(0, StageContinent, 1);
            var first = pick.Next(Axes.Length);
            var r = cont.S.BoundRadius + Gap + TraderRadius + 2;
            for (var i = 0; i < Axes.Length; i++)
            {
                var a = Axes[(first + i) % Axes.Length];
                var ax = cont.X + a.X * r;
                var ay = cont.Y + a.Y * r;
                if (ax - TraderRadius - 2 < Margin || ay - TraderRadius - 2 < Margin
                    || ax + TraderRadius + 2 > _w - 1 - Margin || ay + TraderRadius + 2 > _h - 1 - Margin) continue;
                traders.Add(new TraderSpot(2L * ax + 1, 2L * ay + 1, a.X, a.Y, 0));
                break;
            }
            if (traders.Count == 0) return Fail("trader islet");
        }
        foreach (var t in traders) _reserved.Add(new Reserved(t.X2, t.Y2, TraderRadius));

        // Start islands: fair = one base start island (copied by rotation), random = one per player; none when
        // all players share the continent.
        var starts = _shared ? 0 : _mode == IslesMode.Fair ? 1 : _players;
        for (var k = 0; k < starts; k++)
        {
            var dk = _players == 2 ? 2 * k : k;
            Func<int, TilePos> nominal;
            if (_continent is { } c)
            {
                var d = Diagonals[dk];
                nominal = bound =>
                {
                    var r = c.S.BoundRadius + bound + Gap + 4;
                    var off = (int)Math.Round(r * 0.7071067811865476);
                    return new TilePos(c.X + d.X * off, c.Y + d.Y * off);
                };
            }
            else
            {
                var n0 = _players == 2 ? new TilePos(_w / 4, _h / 2) : new TilePos(_w * 27 / 100, _h * 27 / 100);
                var n = Rot4(dk, n0.X, n0.Y);
                nominal = _ => n;
            }
            if (!PlaceIsland(Kind.Start, slot++, nominal)) return Fail($"start island {k}: {_islandFailure}");
        }

        // Other islands. Fair: per sector one resource, one agricultural (sugarcane) island and an optional islet.
        // Islets are Small; they are dropped when the smallest class is above Small.
        var islets = _min == IslandSizeClass.Small;
        var others = new List<(Kind Kind, bool Required)>();
        if (_mode == IslesMode.Fair)
        {
            others.Add((Kind.Res, true));
            others.Add((Kind.Agri, true));
            if (Rng(0, StageLayout, 63).Chance(0.5) && islets) others.Add((Kind.Islet, false));
        }
        else
        {
            var plan = Rng(0, StageLayout, 62);
            for (var i = 0; i < _players; i++) others.Add((Kind.Agri, true));
            for (var i = 0; i < _players; i++) others.Add((Kind.Res, false));
            for (var i = 0; i < 2; i++) others.Add((plan.Chance(0.5) ? Kind.Agri : Kind.Res, false));
            var count = plan.Next(1, 3);
            for (var i = 0; i < count && islets; i++) others.Add((Kind.Islet, false));
        }
        foreach (var (kind, required) in others)
            if (!PlaceIsland(kind, slot++, null, required) && required) return Fail($"{kind} island: {_islandFailure}");

        var instances = BuildInstances();
        foreach (var inst in instances) Paint(inst);

        // Neutral trader islets: diamonds around doubled centres (rotation images stay tile-exact).
        var traderAnchors = new List<TilePos>();
        foreach (var t in traders)
        {
            var cx = (int)(t.X2 / 2);
            var cy = (int)(t.Y2 / 2);
            for (var y = Math.Max(0, cy - 5); y <= Math.Min(_h - 1, cy + 5); y++)
            for (var x = Math.Max(0, cx - 5); x <= Math.Min(_w - 1, cx + 5); x++)
                if (Math.Abs(2 * x - t.X2) + Math.Abs(2 * y - t.Y2) <= 7) _t[y * _w + x] = Grass;
            traderAnchors.Add(new TilePos((int)((t.X2 - 1) / 2), (int)((t.Y2 - 1) / 2)));
        }

        BeachPass();

        // Ship spawns from the harbour point: fair maps rotate the base spawn, so every start is identical.
        var slots = StartSlots(instances);
        TilePos? baseSpawn = null;
        foreach (var start in slots)
        {
            TilePos? spawn;
            if (_mode == IslesMode.Fair && baseSpawn is { } b) spawn = Rot(start.K, b.X, b.Y);
            else spawn = FindSpawn(start.Harbour, start.Hx, start.Hy);
            if (spawn is null) return Fail("spawn");
            if (_mode == IslesMode.Fair && start.K == 0) baseSpawn = spawn;
            start.Spawn = spawn.Value;
        }
        for (var a = 0; a < slots.Count; a++)
        for (var b = a + 1; b < slots.Count; b++)
            if (slots[a].Spawn.DistanceSquared(slots[b].Spawn) < MinSpawnDistance * MinSpawnDistance) return Fail("spawn spacing");

        var docks = new List<TilePos>();
        foreach (var (t, i) in traders.Select((t, i) => (t, i)))
        {
            TilePos? dock = _mode == IslesMode.Fair && t.K > 0
                ? Rot(t.K, docks[0].X, docks[0].Y)
                : FindSpawnStraight(traderAnchors[i], t.Dx, t.Dy, 2);
            if (dock is null) return Fail("trader dock");
            docks.Add(dock.Value);
        }

        var spawns = slots.Select(sl => sl.Spawn).Concat(docks).ToList();
        PlaceReefs(spawns);
        ShallowPass();
        if (!Navigable(spawns)) return Fail("navigation");

        var def = BuildDefinition(instances, slots, traderAnchors, docks);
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

    /// <summary>Rotation image k of a doubled (half-tile) position.</summary>
    private (long X2, long Y2) RotDoubled(int k, long x2, long y2) => (_fold, k) switch
    {
        (_, 0) => (x2, y2),
        (2, _) or (4, 2) => (2L * (_w - 1) - x2, 2L * (_h - 1) - y2),
        (4, 1) => (2L * (_w - 1) - y2, x2),
        _ => (y2, 2L * (_h - 1) - x2),
    };

    /// <summary>Player starts in start index order: start islands, or the regions of a shared continent (fair 3
    /// players: the fourth region stays a free shore).</summary>
    private List<StartSlot> StartSlots(List<Instance> instances)
    {
        var slots = new List<StartSlot>();
        foreach (var inst in instances.Where(i => i.StartIndex >= 0))
            slots.Add(new StartSlot { Index = inst.StartIndex, Home = inst.Id, Harbour = inst.Harbour, Hx = inst.Hx, Hy = inst.Hy, K = inst.K });
        if (_shared && _continent is { } c)
        {
            var home = instances.First(i => i.Base == c).Id;
            for (var r = 0; r < Math.Min(_players, c.S.Regions.Count); r++)
            {
                var f = c.S.Regions[r];
                slots.Add(new StartSlot
                {
                    Index = r,
                    Home = home,
                    Harbour = new TilePos(c.X + f.HarbourPoint.X - c.S.Cx, c.Y + f.HarbourPoint.Y - c.S.Cy),
                    Hx = f.Hx,
                    Hy = f.Hy,
                    K = r,
                });
            }
        }
        slots.Sort((a, b) => a.Index.CompareTo(b.Index));
        return slots;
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

    private static double ForestShare(Kind kind) => kind switch
    {
        Kind.Start => 0.40,
        Kind.Agri => 0.15,
        Kind.Res => 0.65,
        Kind.Huge => 0.45,
        _ => 0.30,
    };

    /// <summary>Start islands: Large promise (1100–1800), Medium promise (800–1099) when the largest class is
    /// Medium. Islets stay small (150–260).</summary>
    private StartPromise Promise => _max == IslandSizeClass.Medium ? StartPromise.Medium : StartPromise.Large;

    private (int Min, int Max)? LandRange(Kind kind, IslandSizeClass cls, int ia)
    {
        if (kind == Kind.Start) return (Promise.MinLand, Promise.MaxLand);
        if (kind == Kind.Islet) return (150, 260);
        if (kind == Kind.Huge || ia < IslandAttempts / 2) return null;
        // Crowded layouts: later attempts use the lower third of the class range.
        var spec = IslandShapes.Spec(cls);
        return (spec.MinLand, spec.MinLand + (spec.MaxLand - spec.MinLand) / 3);
    }

    /// <summary>Class per island (DD-018 §1): start by the promise, islets Small, agricultural s .25 / m .55 / l .20,
    /// resource s .10 / m .50 / l .40, renormalised over [smallest, min(largest, Large)]. Crowded layouts (later
    /// island attempts) fall back to the smallest allowed class.</summary>
    private IslandSizeClass ClassFor(Kind kind, int ia, int slot)
    {
        switch (kind)
        {
            case Kind.Start: return _max == IslandSizeClass.Medium ? IslandSizeClass.Medium : IslandSizeClass.Large;
            case Kind.Islet: return IslandSizeClass.Small;
            case Kind.Huge: return IslandSizeClass.Huge;
        }
        var top = _max < IslandSizeClass.Large ? _max : IslandSizeClass.Large;
        if (ia >= IslandAttempts / 2) return _min;
        double[] weights = kind == Kind.Agri ? [0.25, 0.55, 0.20] : [0.10, 0.50, 0.40];
        var sum = 0.0;
        for (var c = _min; c <= top; c++) sum += weights[(int)c];
        var roll = Rng(ia, StageClass, slot).NextDouble() * sum;
        for (var c = _min; c <= top; c++)
        {
            roll -= weights[(int)c];
            if (roll < 0) return c;
        }
        return top;
    }

    private bool PlaceIsland(Kind kind, int slot, Func<int, TilePos>? nominal, bool required = true)
    {
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var cls = ClassFor(kind, ia, slot);
            var layout = Rng(ia, StageLayout, slot);

            // Harbour: start islands face the map centre (±30° fair, ±60° random); others any direction. Bays and
            // crescents open towards the harbour.
            double hx, hy;
            if (kind == Kind.Start)
            {
                var n = nominal!(0);
                var vx = (_w - 1) / 2.0 - n.X;
                var vy = (_h - 1) / 2.0 - n.Y;
                var len = Math.Sqrt(vx * vx + vy * vy);
                if (len < 1) (vx, vy, len) = (1, 0, 1);
                vx /= len;
                vy /= len;
                var u = (layout.NextDouble() * 2 - 1) * (_mode == IslesMode.Fair ? 0.577 : 1.732);
                var ux = vx - vy * u;
                var uy = vy + vx * u;
                var ul = Math.Sqrt(ux * ux + uy * uy);
                (hx, hy) = (ux / ul, uy / ul);
            }
            else
            {
                (hx, hy) = IslandPainter.RandomUnit(layout);
            }

            // Shapes are the expensive part: skip attempts where not even the smallest outline of the range fits.
            var range = LandRange(kind, cls, ia) ?? (IslandShapes.Spec(cls).MinLand, IslandShapes.Spec(cls).MaxLand);
            var minBound = (int)Math.Floor(Math.Sqrt(range.Min / Math.PI)) + 4;
            if (!AnySpot(minBound, nominal?.Invoke(minBound), 10)) { _islandFailure = "no free spot"; continue; }

            var shapeRng = Rng(ia, StageShape, slot);
            var archetype = IslandShapes.Pick(cls, kind == Kind.Start, shapeRng);
            if (IslandShapes.Generate(archetype, cls, shapeRng, (hx, hy), LandRange(kind, cls, ia), out var shapeFailure) is not { } s)
            {
                _islandFailure = $"shape {archetype} {cls}: {shapeFailure}";
                continue;
            }
            if (FindSpot(s.BoundRadius, nominal?.Invoke(s.BoundRadius), layout, 10) is not { } spot)
            {
                _islandFailure = "no free spot";
                // Optional free-placed islands: the lattice scan found no room for this bound, and the map only
                // fills up. Jump to the small-class attempts once, then give up (shapes are the expensive part).
                if (nominal is not null || required) continue;
                if (ia >= IslandAttempts / 2) return false;
                ia = IslandAttempts / 2 - 1;
                continue;
            }

            if (!Decorate(s, kind, cls, hx, hy, ia, slot)) continue;
            _bases.Add(new Placed { Kind = kind, S = s, X = spot.X, Y = spot.Y });
            return true;
        }
        return false;
    }

    /// <summary>Harbour point, ridges, forest, rivers and the final anchor of a shaped island; start islands must
    /// keep their promise.</summary>
    private bool Decorate(IslandSketch s, Kind kind, IslandSizeClass cls, double hx, double hy, int ia, int slot)
    {
        IslandShapes.SetHarbour(s, hx, hy);
        var dist = IslandPainter.SeaDistance(s);
        var frame = RegionFrame.WholeIsland(s);
        var ridges = Rng(ia, StageRidge, slot);
        var ok = kind switch
        {
            Kind.Start or Kind.Huge => IslandPainter.AddRidge(s, dist, iron: true, ridges, frame) && IslandPainter.AddRidge(s, dist, iron: false, ridges, frame),
            // Small resource islands rarely hold an iron mountain; they stay forest islands then.
            Kind.Res => IslandPainter.AddRidge(s, dist, iron: true, ridges, frame, maxRows: 6) || cls == IslandSizeClass.Small,
            Kind.Agri => IslandPainter.AddRidge(s, dist, iron: false, ridges, frame, maxRows: 5) || true,
            _ => true,
        };
        if (!ok) { _islandFailure = "no mountain fits"; return false; }
        if (kind is Kind.Start or Kind.Res or Kind.Huge && ridges.Chance(0.5)) IslandPainter.AddRidge(s, dist, iron: false, ridges, frame, maxRows: 5);
        if (kind == Kind.Huge && ridges.Chance(0.5)) IslandPainter.AddRidge(s, dist, iron: true, ridges, frame);
        IslandPainter.PaintForest(s, ForestShare(kind), Rng(ia, StageForest, slot));
        if (kind != Kind.Islet) IslandPainter.CarveRivers(s, Rng(ia, StageRiver, slot));
        // The flood-fill anchor must stay a building tile (never rock, river or lake).
        IslandShapes.PickAnchor(s);
        if (kind == Kind.Start && IslesGuarantees.Check(s, Promise) is { } broken) { _islandFailure = broken; return false; }
        return true;
    }

    /// <summary>Huge continent at the map centre: random maps without a shared start keep the neutral single-region
    /// Great Holm (centre ± 6); fair maps and shared starts build a lobed continent with one region per sector
    /// (fair: exactly rotation-symmetric, region 0 decorated and copied) or per player (random shared).</summary>
    private bool PlaceContinent()
    {
        if (_mode == IslesMode.Random && !_shared) return PlaceNeutralContinent();
        var lobes = _mode == IslesMode.Fair ? _fold : _players;
        var fold = _mode == IslesMode.Fair ? _fold : 1;
        // Regions of 4 (3) players get ≥ 1300 tiles, 2 regions 2200–3200.
        (int Min, int Max) range = !_shared ? (4400, 7000) : lobes >= 3 ? (5200, 7000) : (4400, 6400);
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var layout = Rng(ia, StageContinent, 0);
            if (IslandShapes.Continent(lobes, fold, Rng(ia, StageShape, ContinentSlot), range, out var failure) is not { } s)
            {
                _islandFailure = $"continent shape: {failure}";
                continue;
            }
            if (s.BoundRadius + Margin + 1 > _w / 2) { _islandFailure = "continent too large"; continue; }
            if (!DecorateContinent(s, ia, fold)) continue;
            _continentSugar = !_shared && layout.Chance(0.3);
            _continent = new Placed { Kind = Kind.Huge, S = s, X = _w / 2, Y = _h / 2 };
            _bases.Add(_continent);
            return true;
        }
        return false;
    }

    /// <summary>Ridges, forest and rivers per region (fair: region 0, then copied onto the rotation images so the
    /// continent stays exactly symmetric), anchor, and the shared-start region promises and harbour spacing.</summary>
    private bool DecorateContinent(IslandSketch s, int ia, int fold)
    {
        var dist = IslandPainter.SeaDistance(s);
        var decorated = fold > 1 ? 1 : s.Regions.Count;
        for (var r = 0; r < decorated; r++)
        {
            var frame = s.Regions[r];
            var ridges = Rng(ia, StageRidge, RegionSlot + r);
            var ok = IslandPainter.AddRidge(s, dist, iron: true, ridges, frame) && IslandPainter.AddRidge(s, dist, iron: false, ridges, frame);
            if (!ok && _shared) { _islandFailure = $"region {r}: no mountain fits"; return false; }
            if (ridges.Chance(0.5)) IslandPainter.AddRidge(s, dist, iron: false, ridges, frame, maxRows: 5);
            IslandPainter.PaintForest(s, ForestShare(_shared ? Kind.Start : Kind.Huge), Rng(ia, StageForest, RegionSlot + r), frame);
            s.Rivers += IslandPainter.CarveRivers(s, Rng(ia, StageRiver, RegionSlot + r), frame);
        }
        if (fold > 1)
        {
            var dom = s.Regions[0].Domain!;
            for (var i = 0; i < s.T.Length; i++)
            {
                if (!dom[i]) continue;
                for (var k = 1; k < fold; k++) s.T[IslandShapes.RotIndex(s.W, fold, k, i)] = s.T[i];
            }
            var iron = s.Iron.ToList();
            for (var k = 1; k < fold; k++)
            foreach (var m in iron)
            {
                var j = IslandShapes.RotIndex(s.W, fold, k, m.Y * s.W + m.X);
                s.Iron.Add(new TilePos(j % s.W, j / s.W));
            }
            s.PlainRidges *= fold;
            s.Rivers *= fold;
        }
        IslandShapes.PickAnchor(s);
        if (!_shared) return true;

        var checkedRegions = fold > 1 ? 1 : s.Regions.Count;
        for (var r = 0; r < checkedRegions; r++)
            if (IslesGuarantees.Check(s, StartPromise.Region, s.Regions[r]) is { } broken) { _islandFailure = $"region {r}: {broken}"; return false; }
        var starts = Math.Min(_players, s.Regions.Count);
        for (var a = 0; a < starts; a++)
        for (var b = a + 1; b < starts; b++)
            if (s.Regions[a].HarbourPoint.DistanceSquared(s.Regions[b].HarbourPoint) < MinRegionHarbourDistance * MinRegionHarbourDistance)
            {
                _islandFailure = "region harbours too close";
                return false;
            }
        return true;
    }

    /// <summary>Neutral huge continent (Great Holm) at the map centre ± 6 tiles, a single-region Huge shape.</summary>
    private bool PlaceNeutralContinent()
    {
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var layout = Rng(ia, StageContinent, 0);
            var (hx, hy) = IslandPainter.RandomUnit(layout);
            var shapeRng = Rng(ia, StageShape, ContinentSlot);
            var archetype = IslandShapes.Pick(IslandSizeClass.Huge, false, shapeRng);
            if (IslandShapes.Generate(archetype, IslandSizeClass.Huge, shapeRng, (hx, hy), null, out var failure) is not { } s)
            {
                _islandFailure = $"shape {archetype}: {failure}";
                continue;
            }
            var centre = new TilePos(_w / 2, _h / 2);
            if (FindSpot(s.BoundRadius, centre, layout, 6) is not { } spot) { _islandFailure = "no free spot"; continue; }
            if (!Decorate(s, Kind.Huge, IslandSizeClass.Huge, hx, hy, ia, ContinentSlot)) continue;
            _continentSugar = layout.Chance(0.3);
            _continent = new Placed { Kind = Kind.Huge, S = s, X = spot.X, Y = spot.Y };
            _bases.Add(_continent);
            return true;
        }
        return false;
    }

    /// <summary>Whether any position (jitter window around <paramref name="nominal"/>, else the map on a 2-tile
    /// lattice) is <see cref="Free"/> for <paramref name="bound"/>.</summary>
    private bool AnySpot(int bound, TilePos? nominal, int jitter)
    {
        if (nominal is { } n)
        {
            for (var y = n.Y - jitter; y <= n.Y + jitter; y++)
            for (var x = n.X - jitter; x <= n.X + jitter; x++)
                if (Free(x, y, bound)) return true;
            return false;
        }
        for (var y = Margin + bound; y < _h - Margin - bound; y += 2)
        for (var x = Margin + bound; x < _w - Margin - bound; x += 2)
            if (Free(x, y, bound)) return true;
        return false;
    }

    private TilePos? FindSpot(int bound, TilePos? nominal, SimRandom rng, int jitter)
    {
        var lo = Margin + bound;
        var hi = _w - 1 - Margin - bound;
        if (hi < lo) return null;
        for (var i = 0; i < SpotTries; i++)
        {
            var x = nominal is { } n ? n.X + rng.Next(-jitter, jitter + 1) : rng.Next(lo, hi + 1);
            var y = nominal is { } m ? m.Y + rng.Next(-jitter, jitter + 1) : rng.Next(lo, hi + 1);
            if (Free(x, y, bound)) return new TilePos(x, y);
        }
        if (nominal is not null) return null;
        // Crowded map: a uniform pick among all free lattice positions (cheaper than another island shape).
        var free = new List<TilePos>();
        for (var y = lo; y <= hi; y += 2)
        for (var x = lo; x <= hi; x += 2)
            if (Free(x, y, bound)) free.Add(new TilePos(x, y));
        return free.Count == 0 ? null : free[rng.Next(free.Count)];
    }

    /// <summary>Bounding discs (+ <see cref="Gap"/>) clear of the margin, the reserved areas (trader islets), all
    /// placed islands and all rotation images (including the candidate's own).</summary>
    private bool Free(int x, int y, int bound)
    {
        if (x - bound < Margin || y - bound < Margin || x + bound > _w - 1 - Margin || y + bound > _h - 1 - Margin) return false;
        foreach (var r in _reserved)
        {
            long tx = 2L * x - r.X2, ty = 2L * y - r.Y2;
            long tr = 2L * (bound + r.R + Gap);
            if (tx * tx + ty * ty < tr * tr) return false;
        }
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
            // The continent sits on the rotation centre (fair continents are symmetric), so it has a single instance.
            var images = b.Kind == Kind.Huge ? 1 : _fold;
            for (var k = 0; k < images; k++)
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
                    Kind.Huge when _shared => ("mainland_1", "Mainland", IslandRole.Start),
                    Kind.Huge => ("great_holm", "Great Holm", IslandRole.Resource),
                    _ => ($"islet_{n}", Pick(IsletNames, n), IslandRole.Resource),
                };
                var (hx, hy) = RotDir(k, b.S.Hx, b.S.Hy);
                TilePos Local(TilePos p) => Rot(k, b.X + p.X - b.S.Cx, b.Y + p.Y - b.S.Cy);
                list.Add(new Instance
                {
                    Base = b,
                    K = k,
                    Id = id,
                    Name = name,
                    Role = role,
                    Anchor = Local(new TilePos(b.S.AnchorX, b.S.AnchorY)),
                    Harbour = Local(b.S.Harbour),
                    Hx = hx,
                    Hy = hy,
                    Iron = b.S.Iron.Select(Local).ToList(),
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

    /// <summary>Walks from the harbour point along the harbour direction off the coast, then 5+ tiles out to a
    /// water tile with 2 tiles of open sea around (inside a bay the ship starts in the bay; the navigation check
    /// makes sure the bay connects to every other spawn and the trader).</summary>
    private TilePos? FindSpawn(TilePos harbour, double hx, double hy)
    {
        var first = -1;
        for (var i = 1; i < 80; i++)
        {
            var x = harbour.X + (int)Math.Round(i * hx);
            var y = harbour.Y + (int)Math.Round(i * hy);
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

    private MapDefinition BuildDefinition(List<Instance> instances, List<StartSlot> slots, List<TilePos> traderAnchors, List<TilePos> docks)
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
                Anchor = inst.Anchor,
                Role = inst.Role,
                Settleable = true,
                Fertilities = inst.Base.Kind == Kind.Agri || (inst.Base.Kind == Kind.Huge && _continentSugar) ? ["grain", "sugarcane"] : ["grain"],
                IronDeposits = inst.Iron,
                Resources = resources,
            });
        }
        var traderIds = new List<string>();
        for (var t = 0; t < traderAnchors.Count; t++)
        {
            var id = t == 0 ? "trader_islet" : string.Create(CultureInfo.InvariantCulture, $"trader_islet_{t + 1}");
            traderIds.Add(id);
            islands.Add(new IslandDefinition
            {
                Id = id,
                Name = t == 0 ? "Free Harbour" : string.Create(CultureInfo.InvariantCulture, $"Free Harbour {t + 1}"),
                Anchor = traderAnchors[t],
                Role = IslandRole.Neutral,
                Settleable = false,
                Fertilities = [],
                Resources = [],
            });
        }

        var starts = slots.Select(sl => new StartPositionDefinition
        {
            Index = sl.Index,
            ShipSpawn = sl.Spawn,
            ShipRotationDegrees = ShipRotation(sl.Hx, sl.Hy),
            HomeIslandId = sl.Home,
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
            Id = Id,
            Name = ProceduralMaps.IslesMapName(_mode, _players, _seed, _min, _max, _shared),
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
            Traders = docks.Select((d, t) => new TraderPlacementDefinition { TraderId = "neutral_trader", Dock = d, IslandId = traderIds[t] }).ToList(),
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

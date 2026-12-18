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

/// <summary>DD-019 lobby settings of a generated archipelago: mode, players 1–10, seed, island count
/// (<see cref="ProceduralMaps.IslesAutoIslands"/> = auto from the player count, else 6–80), smallest and largest
/// island class, shared start on huge mainlands.</summary>
public readonly record struct IslesMapSpec(
    IslesMode Mode,
    int Players,
    int Seed,
    int Islands = ProceduralMaps.IslesAutoIslands,
    IslandSizeClass Min = ProceduralMaps.IslesDefaultMinClass,
    IslandSizeClass Max = ProceduralMaps.IslesDefaultMaxClass,
    bool Shared = false);

public static partial class ProceduralMaps
{
    /// <summary>Generator version 4 (DD-019 Anno classes, 1–10 players, world size by island count). Bump (g5)
    /// whenever the algorithm or its constants change: old ids then resolve to "unknown map" instead of a different
    /// map.</summary>
    public const string IslesPrefix = "proc_isles_g4_";
    public const int IslesMinPlayers = 1;
    public const int IslesMaxPlayers = 10;
    public const int IslesMinSeed = 1;
    public const int IslesMaxSeed = 999999;
    /// <summary>Island count 0 = auto (<see cref="AutoIslands"/>).</summary>
    public const int IslesAutoIslands = 0;
    public const int IslesMinIslands = 6;
    public const int IslesMaxIslands = 80;
    /// <summary>Largest generated map side (tiles).</summary>
    public const int IslesMaxSide = 1000;
    /// <summary>Lobby default island classes: smallest Tiny, largest Large (id suffix <c>tl</c>).</summary>
    public const IslandSizeClass IslesDefaultMinClass = IslandSizeClass.Tiny;
    public const IslandSizeClass IslesDefaultMaxClass = IslandSizeClass.Large;

    /// <summary>Allowed lobby combination (13): smallest ∈ {Tiny, Small, Medium, Large}, largest ∈ {Small, Medium,
    /// Large, Huge}, smallest ≤ largest; a shared (joint) start needs largest = Huge.</summary>
    public static bool IsValidIslesClasses(IslandSizeClass min, IslandSizeClass max, bool shared = false) =>
        min is >= IslandSizeClass.Tiny and <= IslandSizeClass.Large
        && max is >= IslandSizeClass.Small and <= IslandSizeClass.Huge
        && min <= max
        && (!shared || max == IslandSizeClass.Huge);

    /// <summary>Auto island count: solo 60 (DD-019), else max(12, 5 per player) (4 players 20 like Anno).</summary>
    public static int AutoIslands(int players) => players <= 1 ? 60 : Math.Max(12, 5 * players);

    /// <summary>Rotation fold: random 1, fair 2 players 2, fair 3–4 players 4, fair 5–10 players a ring of p.</summary>
    public static int IslesFold(in IslesMapSpec spec) =>
        spec.Mode == IslesMode.Random ? 1 : spec.Players == 2 ? 2 : spec.Players <= 4 ? 4 : spec.Players;

    /// <summary>Shared mainlands (random maps): ⌈players / 4⌉, players split evenly (10 → 4, 3, 3).</summary>
    public static int MainlandGroups(int players) => (players + 3) / 4;

    /// <summary>Island count after resolving auto; fair 2–4 player maps round auto up to the fold.</summary>
    public static int ResolvedIslands(in IslesMapSpec spec)
    {
        if (spec.Islands != IslesAutoIslands) return spec.Islands;
        var n = AutoIslands(spec.Players);
        var fold = IslesFold(spec);
        if (spec.Mode == IslesMode.Fair && fold <= 4) n = (n + fold - 1) / fold * fold;
        return n;
    }

    /// <summary>Smallest island count: random 3 per player (start, agricultural, resource island; + 1 huge island
    /// when the largest class is Huge), shared random mainlands + 2 per player, fair 2–4 three per sector; at least
    /// <see cref="IslesMinIslands"/>.</summary>
    public static int MinIslands(in IslesMapSpec spec)
    {
        var p = spec.Players;
        var fold = IslesFold(spec);
        var n = spec.Mode == IslesMode.Fair && fold <= 4 ? 3 * fold
            : spec.Shared ? (spec.Mode == IslesMode.Fair ? p / 2 : MainlandGroups(p)) + 2 * p
            // Random maps with huge islands always hold at least one.
            : 3 * p + (spec.Max == IslandSizeClass.Huge ? 1 : 0);
        return Math.Max(IslesMinIslands, n);
    }

    /// <summary>Square map side for the spec (0 = too large): area of the planned bounding discs at 36 % packing,
    /// see <see cref="IslesGenerator.Side"/>.</summary>
    public static int EstimatedSide(in IslesMapSpec spec) => IslesGenerator.Side(spec);

    /// <summary>Whether <paramref name="spec"/> describes a generatable map (null reason) or why not.</summary>
    public static bool IsValidIsles(in IslesMapSpec spec, out string? reason)
    {
        reason = null;
        if (spec.Mode is not (IslesMode.Fair or IslesMode.Random)) reason = "unknown mode";
        else if (spec.Players is < IslesMinPlayers or > IslesMaxPlayers) reason = $"players {spec.Players}";
        else if (spec.Seed is < IslesMinSeed or > IslesMaxSeed) reason = $"seed {spec.Seed}";
        else if (spec.Islands != IslesAutoIslands && spec.Islands is < IslesMinIslands or > IslesMaxIslands) reason = $"islands {spec.Islands}";
        else if (!IsValidIslesClasses(spec.Min, spec.Max, spec.Shared)) reason = $"island classes {spec.Min}–{spec.Max}{(spec.Shared ? " shared" : "")}";
        else if (spec.Mode == IslesMode.Fair && spec.Players < 2) reason = "fair maps need 2+ players (solo maps are random)";
        else if (spec.Shared && spec.Players < 2) reason = "a shared start needs 2+ players";
        else if (spec.Mode == IslesMode.Fair && spec.Shared && spec.Players > 4 && spec.Players % 2 == 1) reason = "fair shared start needs an even player count above 4";
        else if (spec.Mode == IslesMode.Fair && spec.Islands != IslesAutoIslands && IslesFold(spec) <= 4 && spec.Islands % IslesFold(spec) != 0)
            reason = $"fair {spec.Players}-player island count must be a multiple of {IslesFold(spec)}";
        else if (ResolvedIslands(spec) < MinIslands(spec)) reason = $"at least {MinIslands(spec)} islands";
        else if (EstimatedSide(spec) == 0) reason = $"map larger than {IslesMaxSide} tiles";
        return reason is null;
    }

    /// <summary>Self-describing map id <c>proc_isles_g4_&lt;fair|rand&gt;_&lt;players&gt;_&lt;seed&gt;_&lt;islands&gt;_&lt;min&gt;&lt;max&gt;[j]</c>
    /// (islands <c>a</c> = auto or 6–80, class letters t/s/m/l/h, <c>j</c> = shared start on huge mainlands) for
    /// <see cref="Content.ContentDatabase.FindMap"/>. Saves and multiplayer guests regenerate the map from it.
    /// Throws for specs that are not <see cref="IsValidIsles"/>.</summary>
    public static string IslesMapId(in IslesMapSpec spec)
    {
        if (!IsValidIsles(spec, out var reason)) throw new ArgumentException($"Invalid generated map: {reason}.", nameof(spec));
        var m = spec.Mode == IslesMode.Fair ? "fair" : "rand";
        var islands = spec.Islands == IslesAutoIslands ? "a" : spec.Islands.ToString(CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture,
            $"{IslesPrefix}{m}_{spec.Players}_{spec.Seed}_{islands}_{ClassLetter(spec.Min)}{ClassLetter(spec.Max)}{(spec.Shared ? "j" : "")}");
    }

    /// <summary>Id with auto island count (lobby before DD-019 island counts).</summary>
    public static string IslesMapId(IslesMode mode, int players, int seed,
        IslandSizeClass min = IslesDefaultMinClass, IslandSizeClass max = IslesDefaultMaxClass, bool shared = false) =>
        IslesMapId(new IslesMapSpec(mode, players, seed, IslesAutoIslands, min, max, shared));

    /// <summary>Display name, e.g. "Generated Isles (fair, 4 players, seed 1234, 20 islands, tiny–large)".</summary>
    public static string IslesMapName(in IslesMapSpec spec) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Generated Isles ({(spec.Mode == IslesMode.Fair ? "fair" : "random")}, {spec.Players} player{(spec.Players == 1 ? "" : "s")}, seed {spec.Seed}, {ResolvedIslands(spec)}{(spec.Islands == IslesAutoIslands ? " (auto)" : "")} islands, {ClassWord(spec.Min)}–{ClassWord(spec.Max)}{(spec.Shared ? ", shared start" : "")})");

    public static string IslesMapName(IslesMode mode, int players, int seed,
        IslandSizeClass min = IslesDefaultMinClass, IslandSizeClass max = IslesDefaultMaxClass, bool shared = false) =>
        IslesMapName(new IslesMapSpec(mode, players, seed, IslesAutoIslands, min, max, shared));

    private static char ClassLetter(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => 't',
        IslandSizeClass.Small => 's',
        IslandSizeClass.Medium => 'm',
        IslandSizeClass.Large => 'l',
        _ => 'h',
    };

    private static string ClassWord(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => "tiny",
        IslandSizeClass.Small => "small",
        IslandSizeClass.Medium => "medium",
        IslandSizeClass.Large => "large",
        _ => "huge",
    };

    private static IslandSizeClass? ClassOfLetter(char c) => c switch
    {
        't' => IslandSizeClass.Tiny,
        's' => IslandSizeClass.Small,
        'm' => IslandSizeClass.Medium,
        'l' => IslandSizeClass.Large,
        'h' => IslandSizeClass.Huge,
        _ => null,
    };

    /// <summary>Strict canonical parse of <see cref="IslesMapId(in IslesMapSpec)"/>: no leading zeros, signs or
    /// spaces, players 1–10, seed 1–999999, islands <c>a</c> or 6–80, lowercase class letters, optional <c>j</c>,
    /// nothing after; the spec must be <see cref="IsValidIsles"/>. Older generator ids (g3) do not parse.</summary>
    public static bool TryParseIslesMapId(string id, out IslesMapSpec spec)
    {
        spec = default;
        if (id is null || !id.StartsWith(IslesPrefix, StringComparison.Ordinal)) return false;
        var rest = id.AsSpan(IslesPrefix.Length);
        IslesMode mode;
        if (rest.StartsWith("fair_", StringComparison.Ordinal)) mode = IslesMode.Fair;
        else if (rest.StartsWith("rand_", StringComparison.Ordinal)) mode = IslesMode.Random;
        else return false;
        rest = rest[5..];
        if (!NextNumber(ref rest, 2, out var players) || !NextNumber(ref rest, 6, out var seed)) return false;
        int islands;
        if (rest.StartsWith("a_", StringComparison.Ordinal))
        {
            islands = IslesAutoIslands;
            rest = rest[2..];
        }
        else if (!NextNumber(ref rest, 2, out islands)) return false;
        if (rest.Length is not (2 or 3)) return false;
        if (ClassOfLetter(rest[0]) is not { } lo || ClassOfLetter(rest[1]) is not { } hi) return false;
        var joint = rest.Length == 3;
        if (joint && rest[2] != 'j') return false;
        var parsed = new IslesMapSpec(mode, players, seed, islands, lo, hi, joint);
        if (!IsValidIsles(parsed, out _)) return false;
        spec = parsed;
        return true;
    }

    /// <summary>Digits (1..<paramref name="maxDigits"/>, no leading zero) followed by '_'.</summary>
    private static bool NextNumber(ref ReadOnlySpan<char> rest, int maxDigits, out int value)
    {
        value = 0;
        var underscore = rest.IndexOf('_');
        if (underscore <= 0 || underscore > maxDigits || rest[0] == '0') return false;
        foreach (var c in rest[..underscore])
        {
            if (c is < '0' or > '9') return false;
            value = value * 10 + (c - '0');
        }
        rest = rest[(underscore + 1)..];
        return true;
    }

    /// <summary>Strict parse returning mode, players and seed only.</summary>
    public static bool TryParseIslesMapId(string id, out IslesMode mode, out int players, out int seed) =>
        TryParseIslesMapId(id, out mode, out players, out seed, out _, out _, out _);

    /// <summary>Strict parse returning the classic fields (island count dropped).</summary>
    public static bool TryParseIslesMapId(string id, out IslesMode mode, out int players, out int seed,
        out IslandSizeClass min, out IslandSizeClass max, out bool shared)
    {
        var ok = TryParseIslesMapId(id, out IslesMapSpec spec);
        (mode, players, seed, min, max, shared) = (spec.Mode, spec.Players, spec.Seed, spec.Min, spec.Max, spec.Shared);
        return ok;
    }

    /// <summary>Null for malformed ids and for the (rare) case that no layout fits; the lobby should resolve the id
    /// through FindMap before starting and offer another seed then.</summary>
    private static MapDefinition? TryCreateIsles(string id) => TryCreateIsles(id, out _);

    private static MapDefinition? TryCreateIsles(string id, out string? failure)
    {
        failure = null;
        if (!TryParseIslesMapId(id, out IslesMapSpec spec))
        {
            failure = "malformed id";
            return null;
        }
        try
        {
            return new IslesGenerator(spec).Generate();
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

/// <summary>Runtime generator behind <see cref="ProceduralMaps.IslesMapId(in IslesMapSpec)"/> (designs:
/// 2026-12-18-island-shapes-design §4–§6, 2026-12-18-world-size-design §1–§5). The plan (start, agricultural,
/// resource, huge and filler islands with their classes) and the map side follow from the spec alone; placement
/// uses a <see cref="PlacementGrid"/>. Random maps: trader islets spread over the map, start islands (or shared
/// mainlands) by best-candidate spreading, huge islands spread, the rest largest first. Fair 2–4 player maps
/// generate one sector and copy it by integer rotation (tile-identical including rivers). Everything runs on
/// <see cref="SimRandom"/> streams, integer grids, row-major scans and trig-free arithmetic: bit-identical on every
/// peer.</summary>
internal sealed class IslesGenerator
{
    private const char Sea = '~', Shallow = ':', Beach = '.', Grass = 'g', Forest = 'f', Rock = 'r', River = RiverCarver.RiverChar, Lake = RiverCarver.LakeChar;
    private const int Margin = 6;
    private const int Gap = 7;
    private const int TraderRadius = 4;
    private const int IslandAttempts = 6;
    private const int SpotTries = 100;
    /// <summary>Seed slots: islands use their plan index (&lt; 128); continents 128 + mainland index; continent
    /// regions 160 + 4 · mainland + region; traders 240+.</summary>
    private const int ContinentSlot = 128, RegionSlot = 160, TraderSlot = 240;
    /// <summary>Shared continents: harbour points of different regions at least this far apart.</summary>
    public const int MinRegionHarbourDistance = 48;
    /// <summary>Ship spawns of different players at least this far apart.</summary>
    public const int MinSpawnDistance = 30;
    /// <summary>Packing of the planned bounding discs (+ half gap) on the map (DD-019 design §3).</summary>
    private const double Packing = 0.36, MaxPacking = 0.45;
    /// <summary>Shared mainland land per player (DD-019: ~2300).</summary>
    private const int MainlandLandMin = 2350, MainlandLandMax = 2750;

    // Seed stages (SimRandom stream = ((mapAttempt * 8 + islandAttempt) * 16 + stage) * 256 + slot).
    private const int StageLayout = 0, StageShape = 1, StageRidge = 2, StageForest = 3, StageRiver = 4, StageReef = 5, StageClass = 6, StageContinent = 7, StagePlan = 8;

    private enum Kind { Start, Agri, Res, Islet, Huge, Mainland }

    private sealed class Placed
    {
        public required Kind Kind { get; init; }
        public required IslandSketch S { get; init; }
        public required int X { get; init; }
        public required int Y { get; init; }
        /// <summary>Mainlands: players starting on it and the first start index.</summary>
        public int Players { get; init; }
        public int FirstStart { get; init; }
        /// <summary>Neutral huge islands: sugarcane fertility (30 %).</summary>
        public bool Sugar { get; init; }
        /// <summary>Fair maps: the centre continent has a single instance (it is rotation-symmetric itself).</summary>
        public bool Centre { get; init; }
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

    /// <summary>One planned island: kind, class, required (the map fails without it).</summary>
    private readonly record struct PlanItem(Kind Kind, IslandSizeClass Class, bool Required);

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

    private static readonly string[] StartNames = ["Westerholm", "Osterholm", "Nordholm", "Suderholm", "Eastmere", "Saltholm", "Gullhaven", "Brightwater", "Stormholm", "Kingsreach"];
    private static readonly string[] AgriNames = ["Cane Key", "Sugar Reach", "Palm Cay", "Sweetwater", "Molasses Key", "Honey Isle", "Reed Cay", "Amber Key"];
    private static readonly string[] ResNames = ["Timberfall", "Ironwood", "Stonehaven", "Pinecrest", "Oakridge", "Cragmoor", "Ashfell", "Elmstead"];
    private static readonly string[] IsletNames = ["Gull Rock", "Seal Islet", "Tern Islet", "Puffin Islet", "Shell Islet", "Crab Islet", "Heron Islet", "Kelp Islet"];
    private static readonly string[] HugeNames = ["Great Holm", "Highmoor", "Broadmere", "Greywold", "Longstrand", "Thornmark"];
    private static readonly (int X, int Y)[] Diagonals = [(-1, -1), (1, -1), (1, 1), (-1, 1)];
    private static readonly (int X, int Y)[] Axes = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private readonly IslesMapSpec _spec;
    private readonly IslesMode _mode;
    private readonly int _players;
    private readonly IslandSizeClass _min;
    private readonly IslandSizeClass _max;
    private readonly bool _shared;
    private readonly int _w;
    private readonly int _h;
    private readonly int _fold;
    private readonly ulong _master;
    private readonly IslandSizeClass _startClass;
    private readonly StartPromise _promise;
    private readonly int _mapAttempts;

    private int _attempt;
    /// <summary>Why the last map attempt was rejected (diagnostics in the exception message).</summary>
    private string _failure = "";
    private string _islandFailure = "";
    private char[] _t = [];
    private PlacementGrid _grid = null!;
    private readonly List<Placed> _bases = [];
    private readonly List<(int X0, int Y0, int X1, int Y1)> _windows = [];
    private Placed? _continent;

    public IslesGenerator(in IslesMapSpec spec)
    {
        _spec = spec;
        _mode = spec.Mode;
        _players = spec.Players;
        _min = spec.Min;
        _max = spec.Max;
        _shared = spec.Shared && spec.Max == IslandSizeClass.Huge;
        _w = _h = Side(spec);
        _fold = ProceduralMaps.IslesFold(spec);
        _master = unchecked((ulong)spec.Seed * 0x9E3779B97F4A7C15UL) ^ ((ulong)spec.Players << 8) ^ (spec.Mode == IslesMode.Random ? 1UL : 0UL)
            ^ ((ulong)spec.Min << 12) ^ ((ulong)spec.Max << 16) ^ (_shared ? 1UL << 20 : 0UL) ^ ((ulong)spec.Islands << 24) ^ (4UL << 40);
        _startClass = StartClass(spec.Max);
        _promise = StartPromise.For(_startClass);
        // DD-019 budget: whole-map retries stay few on the largest maps (optional islands are skipped instead).
        _mapAttempts = _w >= 600 ? 3 : _w >= 400 ? 6 : 12;
    }

    /// <summary>Start islands are Large, or the largest class when that is below Large (DD-019).</summary>
    private static IslandSizeClass StartClass(IslandSizeClass max) => max < IslandSizeClass.Large ? max : IslandSizeClass.Large;

    private string Id => ProceduralMaps.IslesMapId(_spec);

    public MapDefinition Generate()
    {
        if (_w == 0) throw new InvalidOperationException($"Map {Id} larger than {ProceduralMaps.IslesMaxSide} tiles.");
        if (_mode == IslesMode.Fair && _fold > 4) throw new InvalidOperationException($"No valid map for {Id}: fair maps for 5–10 players are not generated yet.");
        for (_attempt = 0; _attempt < _mapAttempts; _attempt++)
        {
            var map = TryGenerate();
            if (map is not null) return map;
        }
        throw new InvalidOperationException($"No valid map for {Id} after {_mapAttempts} attempts (last: {_failure}).");
    }

    private SimRandom Rng(int islandAttempt, int stage, int slot) =>
        new(_master, stream: (ulong)((((_attempt * 8L) + islandAttempt) * 16 + stage) * 256 + slot));

    // ------------------------------------------------------------------ plan and side

    /// <summary>Nominal bounding radius per class for the map area (DD-019 design §3).</summary>
    private static int NominalBound(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => 15,
        IslandSizeClass.Small => 19,
        IslandSizeClass.Medium => 24,
        IslandSizeClass.Large => 31,
        _ => 46,
    };

    private static int MainlandNominalBound(int players) => (int)Math.Round(50 * Math.Sqrt(players / 2.0));

    private static double DiscArea(double bound) => Math.PI * (bound + Gap / 2.0) * (bound + Gap / 2.0);

    /// <summary>Class weights Tiny/Small/Medium/Large per kind (DD-019 design §1), renormalised over the allowed
    /// classes [smallest, min(largest, Large)].</summary>
    private static double[] KindWeights(Kind kind) => kind switch
    {
        Kind.Agri => [0.15, 0.30, 0.35, 0.15],
        Kind.Res => [0.10, 0.20, 0.30, 0.30],
        _ => [0.60, 0.30, 0.10, 0.0],
    };

    private static IslandSizeClass Top(IslandSizeClass max) => max < IslandSizeClass.Large ? max : IslandSizeClass.Large;

    private static double ExpectedArea(Kind kind, IslandSizeClass min, IslandSizeClass max)
    {
        var w = KindWeights(kind);
        double sum = 0, area = 0;
        for (var c = min; c <= Top(max); c++)
        {
            sum += w[(int)c];
            area += w[(int)c] * DiscArea(NominalBound(c));
        }
        return sum > 0 ? area / sum : DiscArea(NominalBound(min));
    }

    /// <summary>Huge islands among <paramref name="neutral"/> islands when the largest class is Huge: 7 %.</summary>
    private static int HugeCount(int neutral) => (int)Math.Round(0.07 * neutral, MidpointRounding.AwayFromZero);

    /// <summary>Map side of a spec (0 = larger than <see cref="ProceduralMaps.IslesMaxSide"/>): the expected area of
    /// all planned bounding discs (+ half gap) at <see cref="Packing"/>, rounded up to 16, at least 160 and room for
    /// the fair start nominals; above 1000 the packing may rise to 45 %.</summary>
    internal static int Side(in IslesMapSpec spec)
    {
        var p = spec.Players;
        var n = ProceduralMaps.ResolvedIslands(spec);
        var fold = ProceduralMaps.IslesFold(spec);
        var shared = spec.Shared && spec.Max == IslandSizeClass.Huge;
        var huge = spec.Max == IslandSizeClass.Huge;
        var start = DiscArea(NominalBound(StartClass(spec.Max)));
        var agri = ExpectedArea(Kind.Agri, spec.Min, spec.Max);
        var res = ExpectedArea(Kind.Res, spec.Min, spec.Max);
        var mix = 0.35 * agri + 0.35 * res + 0.30 * ExpectedArea(Kind.Islet, spec.Min, spec.Max);
        var hugeArea = DiscArea(NominalBound(IslandSizeClass.Huge));
        double area;
        var minSide = 160;
        var startBound = IslandShapes.Spec(StartClass(spec.Max)).MaxBound;
        if (spec.Mode == IslesMode.Random)
        {
            var groups = shared ? ProceduralMaps.MainlandGroups(p) : 0;
            area = shared ? 0 : p * start;
            for (var g = 0; g < groups; g++) area += DiscArea(MainlandNominalBound(GroupSize(p, g)));
            area += p * (agri + res);
            var rest = n - (shared ? groups : p) - 2 * p;
            var h = huge ? Math.Min(rest, shared ? HugeCount(n - groups) : Math.Max(1, HugeCount(n - p))) : 0;
            area += h * hugeArea + (rest - h) * mix;
            if (shared) minSide = Math.Max(minSide, 2 * (MainlandBound(4) + Margin + 2));
        }
        else
        {
            // Fair: per sector one start (or a continent region), one agricultural, one resource island and the rest.
            var sector = n / fold;
            var h = huge ? HugeCount(sector) : 0;
            var rest = sector - 3;
            h = Math.Min(h, Math.Max(0, rest));
            area = fold * ((shared ? 0 : start) + agri + res + h * hugeArea + (rest - h) * mix);
            var centre = shared || (huge && h == 0);
            if (shared) area += DiscArea(MainlandNominalBound(fold));
            else if (centre) area += DiscArea(NominalBound(IslandSizeClass.Huge) + 6);
            if (centre)
            {
                var contBound = shared ? MainlandBound(fold) : IslandShapes.Spec(IslandSizeClass.Huge).MaxBound;
                var reach = shared
                    ? contBound + Gap + 2 * TraderRadius + 8
                    : (int)Math.Ceiling((contBound + startBound + Gap + 4) * 0.7072) + startBound + 2;
                minSide = Math.Max(minSide, 2 * (reach + Margin + 2));
            }
            else
            {
                // Start nominals: 2 players (w/4, h/2), 3–4 players (0.27 w, 0.27 h) with a 10-tile jitter.
                minSide = Math.Max(minSide, fold == 2 ? 4 * (startBound + Margin + 12) : (int)Math.Ceiling((startBound + Margin + 12) / 0.27));
            }
        }
        var side = RoundUp16(Math.Sqrt(area / Packing) + 2 * Margin);
        side = Math.Max(side, RoundUp16(minSide));
        if (side <= ProceduralMaps.IslesMaxSide) return side;
        var inner = ProceduralMaps.IslesMaxSide - 2 * Margin;
        return area / ((double)inner * inner) <= MaxPacking ? ProceduralMaps.IslesMaxSide : 0;
    }

    private static int RoundUp16(double v) => ((int)Math.Ceiling(v) + 15) / 16 * 16;

    /// <summary>Players on shared mainland <paramref name="g"/> (even split, larger groups first).</summary>
    private static int GroupSize(int players, int g)
    {
        var groups = ProceduralMaps.MainlandGroups(players);
        return players / groups + (g < players % groups ? 1 : 0);
    }

    private static (int Min, int Max) MainlandLand(int players) => (players * MainlandLandMin, players * MainlandLandMax);

    private static int MainlandBound(int players)
    {
        var huge = IslandShapes.Spec(IslandSizeClass.Huge);
        return Math.Max(huge.MaxBound, (int)Math.Ceiling(huge.MaxBound * Math.Sqrt(MainlandLand(players).Max / 6200.0))) + 1;
    }

    /// <summary>Neutral islands of the map (random) or of one sector (fair), rolled on an attempt-independent
    /// stream: required agricultural and resource islands first, then huge islands (largest class Huge), then
    /// 35 % resource, 35 % agricultural and 30 % filler islands.</summary>
    private List<PlanItem> Plan(out bool centreContinent)
    {
        var rng = new SimRandom(_master, stream: (ulong)StagePlan * 256);
        var n = ProceduralMaps.ResolvedIslands(_spec);
        var huge = _max == IslandSizeClass.Huge;
        var items = new List<PlanItem>();
        int own, rest, h;
        if (_mode == IslesMode.Random)
        {
            own = _players;
            var groups = _shared ? ProceduralMaps.MainlandGroups(_players) : 0;
            rest = n - (_shared ? groups : _players) - 2 * _players;
            h = huge ? Math.Min(rest, _shared ? HugeCount(n - groups) : Math.Max(1, HugeCount(n - _players))) : 0;
            centreContinent = false;
        }
        else
        {
            own = 1;
            var sector = n / _fold;
            rest = sector - 3;
            h = Math.Min(huge ? HugeCount(sector) : 0, Math.Max(0, rest));
            centreContinent = _shared || (huge && h == 0);
        }
        for (var i = 0; i < own; i++) items.Add(new PlanItem(Kind.Agri, RollClass(Kind.Agri, rng), true));
        for (var i = 0; i < own; i++) items.Add(new PlanItem(Kind.Res, RollClass(Kind.Res, rng), true));
        for (var i = 0; i < h; i++) items.Add(new PlanItem(Kind.Huge, IslandSizeClass.Huge, i == 0 && _mode == IslesMode.Random && !_shared));
        for (var i = h; i < rest; i++)
        {
            var roll = rng.NextDouble();
            var kind = roll < 0.35 ? Kind.Res : roll < 0.70 ? Kind.Agri : Kind.Islet;
            items.Add(new PlanItem(kind, RollClass(kind, rng), false));
        }
        return items;
    }

    private IslandSizeClass RollClass(Kind kind, SimRandom rng)
    {
        var w = KindWeights(kind);
        var top = Top(_max);
        var sum = 0.0;
        for (var c = _min; c <= top; c++) sum += w[(int)c];
        if (sum <= 0) return _min;
        var roll = rng.NextDouble() * sum;
        for (var c = _min; c <= top; c++)
        {
            roll -= w[(int)c];
            if (roll < 0 && w[(int)c] > 0) return c;
        }
        return top;
    }

    // ------------------------------------------------------------------ rotation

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

    /// <summary>Rotation image k of a doubled (half-tile) position.</summary>
    private (long X2, long Y2) RotDoubled(int k, long x2, long y2) => (_fold, k) switch
    {
        (_, 0) => (x2, y2),
        (2, _) or (4, 2) => (2L * (_w - 1) - x2, 2L * (_h - 1) - y2),
        (4, 1) => (2L * (_w - 1) - y2, x2),
        _ => (y2, 2L * (_h - 1) - x2),
    };

    // ------------------------------------------------------------------ attempt

    private MapDefinition? TryGenerate()
    {
        _t = new char[_w * _h];
        Array.Fill(_t, Sea);
        _bases.Clear();
        _windows.Clear();
        _continent = null;
        _grid = new PlacementGrid(_w, Margin, Gap);
        var plan = Plan(out var centreContinent);

        var traders = new List<TraderSpot>();
        if (_mode == IslesMode.Fair)
        {
            if (centreContinent && !PlaceFairContinent()) return Fail($"continent: {_islandFailure}");
            if (!FairTraders(traders)) return Fail("trader islet");
        }
        else if (!RandomTraders(traders)) return Fail("trader islet");
        // Random traders are reserved while they are spread; fair traders (all rotation images) here.
        if (_mode == IslesMode.Fair)
            foreach (var t in traders) _grid.Add(t.X2, t.Y2, TraderRadius);

        if (_mode == IslesMode.Fair)
        {
            if (!_shared && !PlaceFairStart()) return Fail($"start island: {_islandFailure}");
        }
        else if (_shared)
        {
            if (!PlaceMainlands()) return Fail($"mainland: {_islandFailure}");
        }
        else if (!PlaceRandomStarts()) return Fail(_islandFailure);

        // Required islands first, then the optional ones; each group largest class first (stable).
        var order = Enumerable.Range(0, plan.Count)
            .OrderBy(i => plan[i].Required ? 0 : 1).ThenByDescending(i => (int)plan[i].Class).ThenBy(i => i).ToList();
        var hugeSites = _bases.Where(b => b.Kind is Kind.Huge or Kind.Mainland).Select(b => new TilePos(b.X, b.Y)).ToList();
        foreach (var i in order)
        {
            var item = plan[i];
            var slot = 16 + i;
            if (!PlaceIsland(item.Kind, item.Class, slot, item.Required, item.Kind == Kind.Huge ? hugeSites : null) && item.Required)
                return Fail($"{item.Kind} island: {_islandFailure}");
            if (item.Kind == Kind.Huge && _bases[^1].Kind == Kind.Huge) hugeSites.Add(new TilePos(_bases[^1].X, _bases[^1].Y));
        }

        var instances = BuildInstances();
        foreach (var inst in instances) Paint(inst);

        // Neutral trader islets: diamonds around doubled centres (rotation images stay tile-exact).
        var traderAnchors = new List<TilePos>();
        foreach (var t in traders)
        {
            var cx = (int)(t.X2 / 2);
            var cy = (int)(t.Y2 / 2);
            var x0 = Math.Max(0, cx - 5);
            var y0 = Math.Max(0, cy - 5);
            var x1 = Math.Min(_w - 1, cx + 5);
            var y1 = Math.Min(_h - 1, cy + 5);
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
                if (Math.Abs(2 * x - t.X2) + Math.Abs(2 * y - t.Y2) <= 7) _t[y * _w + x] = Grass;
            _windows.Add((x0, y0, x1, y1));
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

    // ------------------------------------------------------------------ traders

    /// <summary>Fair maps: the exact centre without a continent; with a continent one per sector (rotation images
    /// in the bays between the lobes).</summary>
    private bool FairTraders(List<TraderSpot> traders)
    {
        if (_continent is not { } cont)
        {
            traders.Add(new TraderSpot(_w - 1, _h - 1, 0, 1, 0));
            return true;
        }
        var r = cont.S.BoundRadius + Gap + TraderRadius + 2;
        var (dx, dy, off) = _fold == 4 ? (0, -1, r) : (1, -1, (int)Math.Round(r * 0.7071067811865476));
        var x2 = _w - 1 + 2L * dx * off;
        var y2 = _h - 1 + 2L * dy * off;
        var ax = (int)((x2 - 1) / 2);
        var ay = (int)((y2 - 1) / 2);
        if (ax - TraderRadius - 2 < Margin || ay - TraderRadius - 2 < Margin
            || ax + TraderRadius + 3 > _w - 1 - Margin || ay + TraderRadius + 3 > _h - 1 - Margin) return false;
        for (var k = 0; k < _fold; k++)
        {
            var (kx2, ky2) = RotDoubled(k, x2, y2);
            var (kdx, kdy) = RotDir(k, dx, dy);
            traders.Add(new TraderSpot(kx2, ky2, (int)kdx, (int)kdy, k));
        }
        return true;
    }

    /// <summary>Random maps: round(side² / 120000) traders (1–6); the first near the centre (± side/6), the others
    /// by best-candidate spreading, ≥ side/3 apart where possible. The dock faces the map centre.</summary>
    private bool RandomTraders(List<TraderSpot> traders)
    {
        var count = Math.Clamp((int)Math.Round(_w * (double)_w / 120000, MidpointRounding.AwayFromZero), 1, 6);
        var sites = new List<TilePos>();
        var c = (_w - 1) / 2;
        var box = _w / 6;
        // Islet diamond (radius 4) + dock lane: the trader keeps the gap to the islands like an island of bound 6.
        const int bound = TraderRadius + 2;
        for (var i = 0; i < count; i++)
        {
            var rng = Rng(0, StageLayout, TraderSlot + i);
            TilePos? site = i == 0
                ? _grid.Pick(bound, rng, (x, y) => Math.Abs(x - c) <= box && Math.Abs(y - c) <= box)
                : _grid.Spread(bound, rng, 16, sites, (x, y) => sites.All(s => s.DistanceSquared(new TilePos(x, y)) * 9L >= (long)_w * _w));
            if (site is not { } p)
            {
                if (i == 0) return false;
                break;
            }
            sites.Add(p);
            int dx, dy;
            var vx = c - p.X;
            var vy = c - p.Y;
            if (vx == 0 && vy == 0) (dx, dy) = Axes[rng.Next(Axes.Length)];
            else if (Math.Abs(vx) >= Math.Abs(vy)) (dx, dy) = (Math.Sign(vx), 0);
            else (dx, dy) = (0, Math.Sign(vy));
            traders.Add(new TraderSpot(2L * p.X + 1, 2L * p.Y + 1, dx, dy, 0));
            // Islet tiles reach 4 tiles from the doubled centre: reserve them before the next trader.
            _grid.Add(2L * p.X + 1, 2L * p.Y + 1, TraderRadius);
        }
        return true;
    }

    // ------------------------------------------------------------------ starts

    /// <summary>Random maps: one start island per player at best-candidate sites (32 candidates, bound = the
    /// class's largest bound so any outline fits), harbour facing the map centre ± 60°. The site set is drawn first
    /// (up to 8 sets) until the starts are pairwise ≥ 0.75 · side / √players apart.</summary>
    private bool PlaceRandomStarts()
    {
        var bound = IslandShapes.Spec(_startClass).MaxBound;
        var min = 0.75 * _w / Math.Sqrt(_players);
        var minD2 = (long)Math.Ceiling(min * min);
        List<TilePos>? chosen = null;
        for (var set = 0; set < 8 && chosen is null; set++)
        {
            var sites = new List<TilePos>();
            var rng = Rng(0, StageContinent, set);
            for (var k = 0; k < _players; k++)
            {
                var site = _grid.Spread(bound, rng, 32, sites,
                    (x, y) => sites.All(s => s.DistanceSquared(new TilePos(x, y)) >= Sq(2 * bound + Gap)));
                if (site is not { } p) break;
                sites.Add(p);
            }
            if (sites.Count < _players) continue;
            var ok = true;
            for (var a = 0; a < sites.Count && ok; a++)
            for (var b = a + 1; b < sites.Count && ok; b++)
                ok = sites[a].DistanceSquared(sites[b]) >= minD2;
            if (ok) chosen = sites;
        }
        if (chosen is null) { _islandFailure = "start spread"; return false; }
        for (var k = 0; k < _players; k++)
            if (!PlaceStartAt(k, chosen[k])) { _islandFailure = $"start island {k}: {_islandFailure}"; return false; }
        return true;
    }

    private bool PlaceStartAt(int slot, TilePos site)
    {
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var layout = Rng(ia, StageLayout, slot);
            var (hx, hy) = TowardsCentre(site, layout, 1.732);
            var shapeRng = Rng(ia, StageShape, slot);
            var archetype = IslandShapes.Pick(_startClass, true, shapeRng);
            if (IslandShapes.Generate(archetype, _startClass, shapeRng, (hx, hy), (_promise.MinLand, _promise.MaxLand), out var failure) is not { } s)
            {
                _islandFailure = $"shape {archetype} {_startClass}: {failure}";
                continue;
            }
            if (!_grid.Free(site.X, site.Y, s.BoundRadius)) { _islandFailure = "no free spot"; continue; }
            if (!Decorate(s, Kind.Start, _startClass, hx, hy, ia, slot)) continue;
            Add(new Placed { Kind = Kind.Start, S = s, X = site.X, Y = site.Y });
            return true;
        }
        return false;
    }

    /// <summary>Harbour direction from <paramref name="from"/> towards the map centre, turned by a random tangent
    /// up to <paramref name="spread"/> (0.577 ≈ ±30°, 1.732 ≈ ±60°).</summary>
    private (double X, double Y) TowardsCentre(TilePos from, SimRandom layout, double spread)
    {
        var vx = (_w - 1) / 2.0 - from.X;
        var vy = (_h - 1) / 2.0 - from.Y;
        var len = Math.Sqrt(vx * vx + vy * vy);
        if (len < 1) (vx, vy, len) = (1, 0, 1);
        vx /= len;
        vy /= len;
        var u = (layout.NextDouble() * 2 - 1) * spread;
        var ux = vx - vy * u;
        var uy = vy + vx * u;
        var ul = Math.Sqrt(ux * ux + uy * uy);
        return (ux / ul, uy / ul);
    }

    /// <summary>Fair maps: the base start island near its nominal (2 players (w/4, h/2), 3–4 players (0.27 w,
    /// 0.27 h), around a centre continent on the diagonal), harbour facing the centre ± 30°.</summary>
    private bool PlaceFairStart()
    {
        Func<int, TilePos> nominal;
        if (_continent is { } c)
        {
            var d = Diagonals[0];
            nominal = bound =>
            {
                var r = c.S.BoundRadius + bound + Gap + 4;
                var off = (int)Math.Round(r * 0.7071067811865476);
                return new TilePos(c.X + d.X * off, c.Y + d.Y * off);
            };
        }
        else
        {
            var n0 = _fold == 2 ? new TilePos(_w / 4, _h / 2) : new TilePos(_w * 27 / 100, _h * 27 / 100);
            nominal = _ => n0;
        }
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var layout = Rng(ia, StageLayout, 0);
            var (hx, hy) = TowardsCentre(nominal(0), layout, 0.577);
            var minBound = (int)Math.Floor(Math.Sqrt(_promise.MinLand / Math.PI)) + 4;
            if (!AnySpotNear(minBound, nominal(minBound), 10)) { _islandFailure = "no free spot"; continue; }
            var shapeRng = Rng(ia, StageShape, 0);
            var archetype = IslandShapes.Pick(_startClass, true, shapeRng);
            if (IslandShapes.Generate(archetype, _startClass, shapeRng, (hx, hy), (_promise.MinLand, _promise.MaxLand), out var failure) is not { } s)
            {
                _islandFailure = $"shape {archetype} {_startClass}: {failure}";
                continue;
            }
            if (FindSpotNear(s.BoundRadius, nominal(s.BoundRadius), layout, 10) is not { } spot) { _islandFailure = "no free spot"; continue; }
            if (!Decorate(s, Kind.Start, _startClass, hx, hy, ia, 0)) continue;
            Add(new Placed { Kind = Kind.Start, S = s, X = spot.X, Y = spot.Y });
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ islands

    private static double ForestShare(Kind kind) => kind switch
    {
        Kind.Start or Kind.Mainland => 0.40,
        Kind.Agri => 0.15,
        Kind.Res => 0.65,
        Kind.Huge => 0.45,
        _ => 0.30,
    };

    /// <summary>Land target range: the class range; later attempts (crowded layouts) the lower third.</summary>
    private static (int Min, int Max)? LandRange(Kind kind, IslandSizeClass cls, int ia)
    {
        if (kind == Kind.Huge || ia < IslandAttempts / 2) return null;
        var spec = IslandShapes.Spec(cls);
        return (spec.MinLand, spec.MinLand + (spec.MaxLand - spec.MinLand) / 3);
    }

    /// <summary>Planned class; crowded layouts (later island attempts) fall back to the smallest allowed class
    /// (huge islands stay huge).</summary>
    private IslandSizeClass ClassFor(Kind kind, IslandSizeClass planned, int ia) =>
        kind == Kind.Huge || ia < IslandAttempts / 2 ? planned : _min;

    /// <summary>A free-placed neutral island (fair: with all rotation images clear). Huge islands use
    /// best-candidate spreading against <paramref name="spread"/> (other huge islands and mainlands).</summary>
    private bool PlaceIsland(Kind kind, IslandSizeClass planned, int slot, bool required, List<TilePos>? spread)
    {
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var cls = ClassFor(kind, planned, ia);
            var layout = Rng(ia, StageLayout, slot);
            var (hx, hy) = IslandPainter.RandomUnit(layout);

            // Shapes are the expensive part: skip attempts where not even the smallest outline of the range fits.
            var range = LandRange(kind, cls, ia) ?? (IslandShapes.Spec(cls).MinLand, IslandShapes.Spec(cls).MaxLand);
            var minBound = (int)Math.Floor(Math.Sqrt(range.Min / Math.PI)) + 2;
            if (!_grid.Any(minBound))
            {
                _islandFailure = "no free spot";
                if (kind == Kind.Huge) return false;
                if (ia >= IslandAttempts / 2) return false;
                ia = IslandAttempts / 2 - 1;
                continue;
            }

            var shapeRng = Rng(ia, StageShape, slot);
            var archetype = IslandShapes.Pick(cls, false, shapeRng);
            if (IslandShapes.Generate(archetype, cls, shapeRng, (hx, hy), LandRange(kind, cls, ia), out var shapeFailure) is not { } s)
            {
                _islandFailure = $"shape {archetype} {cls}: {shapeFailure}";
                continue;
            }
            var bound = s.BoundRadius;
            Func<int, int, bool>? own = _fold > 1 ? (x, y) => ImagesFree(x, y, bound) : null;
            var spot = spread is not null ? _grid.Spread(bound, layout, 16, spread, own) : _grid.Pick(bound, layout, own);
            if (spot is not { } p)
            {
                _islandFailure = "no free spot";
                // The map only fills up: jump to the small-class attempts once, then give up.
                if (required && kind != Kind.Huge) continue;
                if (kind == Kind.Huge || ia >= IslandAttempts / 2) return false;
                ia = IslandAttempts / 2 - 1;
                continue;
            }
            if (!Decorate(s, kind, cls, hx, hy, ia, slot)) continue;
            Add(new Placed { Kind = kind, S = s, X = p.X, Y = p.Y, Sugar = kind == Kind.Huge && Rng(ia, StageContinent, slot).Chance(0.3) });
            return true;
        }
        return false;
    }

    /// <summary>Registers a placed island and its rotation images in the placement grid.</summary>
    private void Add(Placed p)
    {
        _bases.Add(p);
        for (var k = 0; k < _fold; k++)
        {
            var img = Rot(k, p.X, p.Y);
            _grid.Add(2L * img.X, 2L * img.Y, p.S.BoundRadius);
        }
    }

    /// <summary>Fair maps: the candidate's own rotation images keep 2·bound + gap apart.</summary>
    private bool ImagesFree(int x, int y, int bound)
    {
        for (var k = 1; k < _fold; k++)
        {
            var img = Rot(k, x, y);
            if (Dist2(img.X - x, img.Y - y) < Sq(2 * bound + Gap)) return false;
        }
        return true;
    }

    private bool FreeWithImages(int x, int y, int bound) => _grid.Free(x, y, bound) && ImagesFree(x, y, bound);

    private bool AnySpotNear(int bound, TilePos n, int jitter)
    {
        for (var y = n.Y - jitter; y <= n.Y + jitter; y++)
        for (var x = n.X - jitter; x <= n.X + jitter; x++)
            if (FreeWithImages(x, y, bound)) return true;
        return false;
    }

    private TilePos? FindSpotNear(int bound, TilePos n, SimRandom rng, int jitter)
    {
        for (var i = 0; i < SpotTries; i++)
        {
            var x = n.X + rng.Next(-jitter, jitter + 1);
            var y = n.Y + rng.Next(-jitter, jitter + 1);
            if (FreeWithImages(x, y, bound)) return new TilePos(x, y);
        }
        return null;
    }

    private static long Dist2(long dx, long dy) => dx * dx + dy * dy;
    private static long Sq(long v) => v * v;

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
            // Tiny and Small resource islands rarely hold an iron mountain; they stay forest islands then.
            Kind.Res => IslandPainter.AddRidge(s, dist, iron: true, ridges, frame, maxRows: 6) || cls <= IslandSizeClass.Small,
            Kind.Agri => IslandPainter.AddRidge(s, dist, iron: false, ridges, frame, maxRows: 5) || true,
            _ => true,
        };
        if (!ok) { _islandFailure = "no mountain fits"; return false; }
        if (kind is Kind.Start or Kind.Res or Kind.Huge && cls >= IslandSizeClass.Small && ridges.Chance(0.5))
            IslandPainter.AddRidge(s, dist, iron: false, ridges, frame, maxRows: 5);
        if (kind == Kind.Huge && ridges.Chance(0.5)) IslandPainter.AddRidge(s, dist, iron: true, ridges, frame);
        IslandPainter.PaintForest(s, ForestShare(kind), Rng(ia, StageForest, slot));
        IslandPainter.CarveRivers(s, Rng(ia, StageRiver, slot));
        // The flood-fill anchor must stay a building tile (never rock, river or lake).
        IslandShapes.PickAnchor(s);
        if (kind == Kind.Start && IslesGuarantees.Check(s, _promise) is { } broken) { _islandFailure = broken; return false; }
        return true;
    }

    // ------------------------------------------------------------------ continents

    /// <summary>Fair maps: a centre continent, exactly rotation-symmetric (region 0 decorated and copied). Shared
    /// start: one region per sector and player (fair 3 players: the fourth region stays a free shore), ~2300 land
    /// per region; otherwise the neutral Great Holm (Huge class).</summary>
    private bool PlaceFairContinent()
    {
        var range = _shared ? MainlandLand(_fold) : (IslandShapes.Spec(IslandSizeClass.Huge).MinLand, IslandShapes.Spec(IslandSizeClass.Huge).MaxLand);
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var layout = Rng(ia, StageContinent, ContinentSlot);
            if (IslandShapes.Continent(_fold, _fold, Rng(ia, StageShape, ContinentSlot), range, out var failure) is not { } s)
            {
                _islandFailure = $"continent shape: {failure}";
                continue;
            }
            if (s.BoundRadius + Margin + 1 > _w / 2) { _islandFailure = "continent too large"; continue; }
            if (!DecorateContinent(s, ia, _fold, 0, Math.Min(_players, s.Regions.Count))) continue;
            _continent = new Placed
            {
                Kind = _shared ? Kind.Mainland : Kind.Huge, S = s, X = _w / 2, Y = _h / 2, Centre = true,
                Players = _shared ? Math.Min(_players, s.Regions.Count) : 0, Sugar = !_shared && layout.Chance(0.3),
            };
            Add(_continent);
            return true;
        }
        return false;
    }

    /// <summary>Random shared start: ⌈players / 4⌉ mainlands (players split evenly, ~2300 land per player), each a
    /// lobed continent with one region per player, placed by best-candidate spreading.</summary>
    private bool PlaceMainlands()
    {
        var groups = ProceduralMaps.MainlandGroups(_players);
        var sites = new List<TilePos>();
        var first = 0;
        for (var g = 0; g < groups; g++)
        {
            var k = GroupSize(_players, g);
            var placed = false;
            for (var ia = 0; ia < IslandAttempts && !placed; ia++)
            {
                if (IslandShapes.Continent(k, 1, Rng(ia, StageShape, ContinentSlot + g), MainlandLand(k), out var failure) is not { } s)
                {
                    _islandFailure = $"continent shape: {failure}";
                    continue;
                }
                if (_grid.Spread(s.BoundRadius, Rng(ia, StageContinent, ContinentSlot + g), 32, sites) is not { } p)
                {
                    _islandFailure = "no free spot";
                    continue;
                }
                if (!DecorateContinent(s, ia, 1, g, k)) continue;
                Add(new Placed { Kind = Kind.Mainland, S = s, X = p.X, Y = p.Y, Players = k, FirstStart = first });
                sites.Add(p);
                placed = true;
            }
            if (!placed) return false;
            first += k;
        }
        return true;
    }

    /// <summary>Ridges, forest and rivers per region (fair: region 0, then copied onto the rotation images so the
    /// continent stays exactly symmetric), anchor, and for shared starts the Large start promise per player region
    /// and the harbour spacing.</summary>
    private bool DecorateContinent(IslandSketch s, int ia, int fold, int mainland, int starts)
    {
        var dist = IslandPainter.SeaDistance(s);
        var decorated = fold > 1 ? 1 : s.Regions.Count;
        for (var r = 0; r < decorated; r++)
        {
            var frame = s.Regions[r];
            var slot = RegionSlot + 4 * mainland + r;
            var ridges = Rng(ia, StageRidge, slot);
            var ok = IslandPainter.AddRidge(s, dist, iron: true, ridges, frame) && IslandPainter.AddRidge(s, dist, iron: false, ridges, frame);
            if (!ok && _shared) { _islandFailure = $"region {r}: no mountain fits"; return false; }
            if (ridges.Chance(0.5)) IslandPainter.AddRidge(s, dist, iron: false, ridges, frame, maxRows: 5);
            IslandPainter.PaintForest(s, ForestShare(_shared ? Kind.Mainland : Kind.Huge), Rng(ia, StageForest, slot), frame);
            s.Rivers += IslandPainter.CarveRivers(s, Rng(ia, StageRiver, slot), frame);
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
        for (var a = 0; a < starts; a++)
        for (var b = a + 1; b < starts; b++)
            if (s.Regions[a].HarbourPoint.DistanceSquared(s.Regions[b].HarbourPoint) < MinRegionHarbourDistance * MinRegionHarbourDistance)
            {
                _islandFailure = "region harbours too close";
                return false;
            }
        return true;
    }

    // ------------------------------------------------------------------ instances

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
            // The centre continent of fair maps is symmetric itself, so it has a single instance.
            var images = b.Centre ? 1 : _fold;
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
                    Kind.Mainland => ($"mainland_{n}", n == 1 ? "Mainland" : string.Create(CultureInfo.InvariantCulture, $"Mainland {n}"), IslandRole.Start),
                    Kind.Huge => (n == 1 ? "great_holm" : string.Create(CultureInfo.InvariantCulture, $"great_holm_{n}"), Pick(HugeNames, n), IslandRole.Resource),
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

    /// <summary>Player starts in start index order: start islands, or the regions of the shared mainlands (fair 3
    /// players: the fourth region stays a free shore).</summary>
    private List<StartSlot> StartSlots(List<Instance> instances)
    {
        var slots = new List<StartSlot>();
        foreach (var inst in instances.Where(i => i.StartIndex >= 0))
            slots.Add(new StartSlot { Index = inst.StartIndex, Home = inst.Id, Harbour = inst.Harbour, Hx = inst.Hx, Hy = inst.Hy, K = inst.K });
        foreach (var inst in instances.Where(i => i.Base.Kind == Kind.Mainland))
        {
            var c = inst.Base;
            for (var r = 0; r < c.Players; r++)
            {
                var f = c.S.Regions[r];
                slots.Add(new StartSlot
                {
                    Index = c.FirstStart + r,
                    Home = inst.Id,
                    Harbour = new TilePos(c.X + f.HarbourPoint.X - c.S.Cx, c.Y + f.HarbourPoint.Y - c.S.Cy),
                    Hx = f.Hx,
                    Hy = f.Hy,
                    K = c.Centre ? r : 0,
                });
            }
        }
        slots.Sort((a, b) => a.Index.CompareTo(b.Index));
        return slots;
    }

    private static string Pick(string[] pool, int n) =>
        n <= pool.Length ? pool[n - 1] : string.Create(CultureInfo.InvariantCulture, $"{pool[(n - 1) % pool.Length]} {n}");

    private void Paint(Instance inst)
    {
        var s = inst.Base.S;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (var ly = 0; ly < s.H; ly++)
        for (var lx = 0; lx < s.W; lx++)
        {
            var c = s.T[ly * s.W + lx];
            if (c == Sea) continue;
            var p = Rot(inst.K, inst.Base.X + lx - s.Cx, inst.Base.Y + ly - s.Cy);
            _t[p.Y * _w + p.X] = c;
            x0 = Math.Min(x0, p.X);
            y0 = Math.Min(y0, p.Y);
            x1 = Math.Max(x1, p.X);
            y1 = Math.Max(y1, p.Y);
        }
        if (x1 >= 0) _windows.Add((x0, y0, x1, y1));
    }

    // ------------------------------------------------------------------ map passes

    /// <summary>Land 8-adjacent to the sea becomes beach; river mouths stay river (lakes lie inland anyway). Land
    /// exists only inside the painted windows, so only those are scanned (same result as a full scan).</summary>
    private void BeachPass()
    {
        var beach = new List<int>();
        foreach (var (x0, y0, x1, y1) in _windows)
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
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

    /// <summary>Small rock reefs in open water (2 per 40 000 tiles of the map or sector, at least 2), ≥ 4 tiles from
    /// land, ≥ 6 from spawns and docks.</summary>
    private void PlaceReefs(List<TilePos> keepAway)
    {
        var rng = Rng(0, StageReef, 0);
        var count = Math.Max(2, (int)((long)_w * _h / _fold / 20000));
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
                foreach (var t in tiles)
                {
                    _t[t.Y * _w + t.X] = Rock;
                    _windows.Add((t.X, t.Y, t.X, t.Y));
                }
                break;
            }
        }
    }

    /// <summary>Ocean within 2 tiles (Euclidean) of anything that is not sea becomes shallow water (only the
    /// painted windows grown by 2 can hold such tiles).</summary>
    private void ShallowPass()
    {
        var shallow = new List<int>();
        foreach (var (wx0, wy0, wx1, wy1) in _windows)
        for (var y = Math.Max(0, wy0 - 2); y <= Math.Min(_h - 1, wy1 + 2); y++)
        for (var x = Math.Max(0, wx0 - 2); x <= Math.Min(_w - 1, wx1 + 2); x++)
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

    /// <summary>Every spawn and the trader docks lie in one navigable water body (breadth-first, int queue).</summary>
    private bool Navigable(List<TilePos> points)
    {
        var seen = new bool[_w * _h];
        var queue = new int[_w * _h];
        int head = 0, tail = 0;
        var s = points[0].Y * _w + points[0].X;
        seen[s] = true;
        queue[tail++] = s;
        while (head < tail)
        {
            var i = queue[head++];
            var x = i % _w;
            var y = i / _w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                var j = ny * _w + nx;
                if (seen[j] || _t[j] is not (Sea or Shallow)) continue;
                seen[j] = true;
                queue[tail++] = j;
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
                Fertilities = inst.Base.Kind == Kind.Agri || inst.Base.Sugar ? ["grain", "sugarcane"] : ["grain"],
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
        for (var y = 0; y < _h; y++) rows.Add(new string(_t, y * _w, _w));

        return new MapDefinition
        {
            Id = Id,
            Name = ProceduralMaps.IslesMapName(_spec),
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

/// <summary>Per start island promises of the generator (pre-beach, on the sketch): DD-019 Large start island land
/// 2100–2900, inland forest ≥ 260, an iron mountain with ≥ 3 mine faces and a plain mountain with a quarry face in
/// the harbour's building region, which holds ≥ 1250 inland building tiles. Smaller start classes (largest class
/// below Large) and regions of shared mainlands use their own <see cref="StartPromise"/>.</summary>
internal static class IslesGuarantees
{
    public const int MinLand = 2100, MaxLand = 2900, MinForest = 260, MinHarbourLand = 1250, MinIronFaces = 3;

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

/// <summary>DD-019 start promise: building land range, inland forest and harbour building region minimums (iron
/// faces ≥ 3 and a quarry face always). Large is explicit; smaller start classes scale with their land (forest
/// ≈ 12 %, harbour region ≈ 45 % of the smallest land; Tiny start islands use the top of the Tiny range).</summary>
internal sealed record StartPromise(int MinLand, int MaxLand, int MinForest, int MinHarbourLand)
{
    public static readonly StartPromise Large = new(IslesGuarantees.MinLand, IslesGuarantees.MaxLand, IslesGuarantees.MinForest, IslesGuarantees.MinHarbourLand);
    /// <summary>Player region of a shared mainland: the Large promise without an upper land bound.</summary>
    public static readonly StartPromise Region = Large with { MaxLand = int.MaxValue };

    public static StartPromise For(IslandSizeClass c)
    {
        if (c >= IslandSizeClass.Large) return Large;
        var spec = IslandShapes.Spec(c);
        var (min, max) = c == IslandSizeClass.Tiny ? (480, spec.MaxLand) : (spec.MinLand, spec.MaxLand);
        return new StartPromise(min, max, (int)Math.Round(0.12 * min), (int)Math.Round(0.45 * min));
    }
}

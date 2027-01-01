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

/// <summary>DD-039 lobby climate mode for the plantation fertilities (tobacco, grapes, sugarcane, cocoa, cotton,
/// spices): <see cref="NorthSouth"/> like Anno 1602 (northern half tobacco/grapes/sugarcane, southern half
/// cocoa/cotton/spices), <see cref="Random"/> (any island any crop), <see cref="Fair"/> (every player reaches every
/// crop at comparable distance). Grain is independent of the climate (DD-025).</summary>
public enum ClimateMode
{
    NorthSouth,
    Random,
    Fair,
}

/// <summary>DD-019 lobby settings of a generated archipelago: mode, players 1–10, seed, island count
/// (<see cref="ProceduralMaps.IslesAutoIslands"/> = auto from the player count, else 6–80), smallest and largest
/// island class, shared start on huge mainlands, DD-039 climate mode.</summary>
public readonly record struct IslesMapSpec(
    IslesMode Mode,
    int Players,
    int Seed,
    int Islands = ProceduralMaps.IslesAutoIslands,
    IslandSizeClass Min = ProceduralMaps.IslesDefaultMinClass,
    IslandSizeClass Max = ProceduralMaps.IslesDefaultMaxClass,
    bool Shared = false,
    ClimateMode Climate = ClimateMode.NorthSouth);

public static partial class ProceduralMaps
{
    /// <summary>Generator version 7 (DD-019 Anno classes, 1–10 players, world size by island count; DD-039 climate
    /// mode; DD-090 massifs with straight work faces; DD-166 rivers from lakes and springs). Bump (g8) whenever the algorithm or its constants change: old ids then
    /// resolve to "unknown map" instead of a different map, so their saves no longer load.</summary>
    public const string IslesPrefix = "proc_isles_g7_";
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
        else if (spec.Climate is not (ClimateMode.NorthSouth or ClimateMode.Random or ClimateMode.Fair)) reason = "unknown climate";
        else if (spec.Players is < IslesMinPlayers or > IslesMaxPlayers) reason = $"players {spec.Players}";
        else if (spec.Seed is < IslesMinSeed or > IslesMaxSeed) reason = $"seed {spec.Seed}";
        else if (spec.Islands != IslesAutoIslands && spec.Islands is < IslesMinIslands or > IslesMaxIslands) reason = $"islands {spec.Islands}";
        else if (!IsValidIslesClasses(spec.Min, spec.Max, spec.Shared)) reason = $"island classes {spec.Min} to {spec.Max}{(spec.Shared ? " shared" : "")}";
        else if (spec.Mode == IslesMode.Fair && spec.Players < 2) reason = "fair maps need 2+ players (solo maps are random)";
        else if (spec.Shared && spec.Players < 2) reason = "a shared start needs 2+ players";
        else if (spec.Mode == IslesMode.Fair && spec.Shared && spec.Players > 4 && spec.Players % 2 == 1) reason = "fair shared start needs an even player count above 4";
        else if (spec.Mode == IslesMode.Fair && spec.Islands != IslesAutoIslands && IslesFold(spec) <= 4 && spec.Islands % IslesFold(spec) != 0)
            reason = $"fair {spec.Players}-player island count must be a multiple of {IslesFold(spec)}";
        else if (ResolvedIslands(spec) < MinIslands(spec)) reason = $"at least {MinIslands(spec)} islands";
        else if (EstimatedSide(spec) == 0) reason = $"map larger than {IslesMaxSide} tiles";
        return reason is null;
    }

    /// <summary>Self-describing map id <c>proc_isles_g7_&lt;fair|rand&gt;_&lt;ns|rc|fc&gt;_&lt;players&gt;_&lt;seed&gt;_&lt;islands&gt;_&lt;min&gt;&lt;max&gt;[j]</c>
    /// (climate <c>ns</c> north/south, <c>rc</c> random, <c>fc</c> fair (DD-039), islands <c>a</c> = auto or 6–80,
    /// class letters t/s/m/l/h, <c>j</c> = shared start on huge mainlands), e.g. <c>proc_isles_g7_fair_ns_4_1234_a_tl</c>, for
    /// <see cref="Content.ContentDatabase.FindMap"/>. Saves and multiplayer guests regenerate the map from it.
    /// Throws for specs that are not <see cref="IsValidIsles"/>.</summary>
    public static string IslesMapId(in IslesMapSpec spec)
    {
        if (!IsValidIsles(spec, out var reason)) throw new ArgumentException($"Invalid generated map: {reason}.", nameof(spec));
        var m = spec.Mode == IslesMode.Fair ? "fair" : "rand";
        var islands = spec.Islands == IslesAutoIslands ? "a" : spec.Islands.ToString(CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture,
            $"{IslesPrefix}{m}_{ClimateToken(spec.Climate)}_{spec.Players}_{spec.Seed}_{islands}_{ClassLetter(spec.Min)}{ClassLetter(spec.Max)}{(spec.Shared ? "j" : "")}");
    }

    /// <summary>Id with auto island count (lobby before DD-019 island counts).</summary>
    public static string IslesMapId(IslesMode mode, int players, int seed,
        IslandSizeClass min = IslesDefaultMinClass, IslandSizeClass max = IslesDefaultMaxClass, bool shared = false) =>
        IslesMapId(new IslesMapSpec(mode, players, seed, IslesAutoIslands, min, max, shared));

    /// <summary>Display name, e.g. "Generated Isles (fair, 4 players, seed 1234, 20 (auto) islands, tiny–large,
    /// north/south climate)".</summary>
    public static string IslesMapName(in IslesMapSpec spec) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Generated Isles ({(spec.Mode == IslesMode.Fair ? "fair" : "random")}, {spec.Players} player{(spec.Players == 1 ? "" : "s")}, seed {spec.Seed}, {ResolvedIslands(spec)}{(spec.Islands == IslesAutoIslands ? " (auto)" : "")} islands, {ClassWord(spec.Min)} to {ClassWord(spec.Max)}{(spec.Shared ? ", shared start" : "")}, {ClimateWord(spec.Climate)} climate)");

    /// <summary>Id token of a climate mode: <c>ns</c>, <c>rc</c>, <c>fc</c>.</summary>
    public static string ClimateToken(ClimateMode c) => c switch
    {
        ClimateMode.Random => "rc",
        ClimateMode.Fair => "fc",
        _ => "ns",
    };

    private static string ClimateWord(ClimateMode c) => c switch
    {
        ClimateMode.Random => "random",
        ClimateMode.Fair => "fair",
        _ => "north/south",
    };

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

    /// <summary>DD-039 plantation crops of the northern zone (Anno 1602: tobacco, wine, sugarcane).</summary>
    public static IReadOnlyList<string> NorthCrops { get; } = ["tobacco", "grapes", "sugarcane"];
    /// <summary>DD-039 plantation crops of the southern zone (Anno 1602: cocoa, cotton, spices).</summary>
    public static IReadOnlyList<string> SouthCrops { get; } = ["cocoa", "cotton", "spices"];
    /// <summary>All plantation crops in canonical order (north, then south); grain is not a plantation crop.</summary>
    public static IReadOnlyList<string> PlantationCrops { get; } = [.. NorthCrops, .. SouthCrops];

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
    /// spaces, climate <c>ns|rc|fc</c>, players 1–10, seed 1–999999, islands <c>a</c> or 6–80, lowercase class
    /// letters, optional <c>j</c>, nothing after; the spec must be <see cref="IsValidIsles"/>. Older generator ids
    /// (g3, g4) do not parse.</summary>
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
        ClimateMode climate;
        if (rest.StartsWith("ns_", StringComparison.Ordinal)) climate = ClimateMode.NorthSouth;
        else if (rest.StartsWith("rc_", StringComparison.Ordinal)) climate = ClimateMode.Random;
        else if (rest.StartsWith("fc_", StringComparison.Ordinal)) climate = ClimateMode.Fair;
        else return false;
        rest = rest[3..];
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
        var parsed = new IslesMapSpec(mode, players, seed, islands, lo, hi, joint, climate);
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
/// generate one sector and copy it by integer rotation (tile-identical including rivers). Fair 5–10 player maps
/// copy one rigid start cluster (start island + kits, or a two-player continent + kits) onto a ring by quarter turns
/// (<see cref="RingLayout"/>); the rest of the world is random. Everything runs on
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
    /// <summary>Packing of the planned bounding discs (+ half gap, measured nominal bounds) on the map (DD-019 design
    /// §3); above 1000 tiles the packing may rise to <see cref="MaxPacking"/>.</summary>
    private const double Packing = 0.46, MaxPacking = 0.55;
    /// <summary>Shared mainland land per player (DD-019: ~2300).</summary>
    private const int MainlandLandMin = 2350, MainlandLandMax = 2750;
    /// <summary>Fair 5–10 ring (DD-019 design §4): personal zone around every spawn (no island of another player's
    /// cluster or neutral island within), spawn distance slack beyond the start bound, cluster attempts.</summary>
    public const int RingNear = 56;
    private const int RingSpawnSlack = 22, RingAttempts = 10, RingSideSlack = 4;

    // Seed stages (SimRandom stream = ((mapAttempt * 8 + islandAttempt) * 16 + stage) * 256 + slot).
    private const int StageLayout = 0, StageShape = 1, StageRidge = 2, StageForest = 3, StageRiver = 4, StageReef = 5, StageClass = 6, StageContinent = 7, StagePlan = 8, StageClimate = 9, StageGold = 10;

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
        /// <summary>Neutral huge islands: rich in plantation crops (30 %, three instead of two, DD-039).</summary>
        public bool Sugar { get; init; }
        /// <summary>Fair ring: index of the part inside the rigid start cluster (its copies share the climate), else -1.</summary>
        public int Part { get; init; } = -1;
        /// <summary>Fair maps: the centre continent has a single instance (it is rotation-symmetric itself).</summary>
        public bool Centre { get; init; }
        /// <summary>Fair ring copies: quarter turns of the sketch around its pivot (Cx, Cy).</summary>
        public int Turn { get; init; }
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
        /// <summary>Gold markers on plain mountains (DD-044), set by <see cref="AssignGold"/>.</summary>
        public List<TilePos> Gold { get; } = [];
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
    /// <summary>Map rotation fold of the copies (fair 2–4: 2 or 4; random and fair rings: 1).</summary>
    private readonly int _fold;
    /// <summary>Fair 5–10 players: rigid start clusters on a ring (DD-019 design §4).</summary>
    private readonly bool _ring;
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
    /// <summary>Fair ring: ship spawn per start index (fixed by the rigid cluster).</summary>
    private TilePos[]? _ringSpawns;

    public IslesGenerator(in IslesMapSpec spec)
    {
        _spec = spec;
        _mode = spec.Mode;
        _players = spec.Players;
        _min = spec.Min;
        _max = spec.Max;
        _shared = spec.Shared && spec.Max == IslandSizeClass.Huge;
        _w = _h = Side(spec);
        _ring = IsRing(spec);
        _fold = _ring ? 1 : ProceduralMaps.IslesFold(spec);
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

    private static bool IsRing(in IslesMapSpec spec) => spec.Mode == IslesMode.Fair && spec.Players >= 5;

    public MapDefinition Generate()
    {
        if (_w == 0) throw new InvalidOperationException($"Map {Id} larger than {ProceduralMaps.IslesMaxSide} tiles.");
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

    /// <summary>Nominal bounding radius per class for the map area (DD-019 design §3): the measured root mean square
    /// of (bound + half gap) over 300 generated shapes per class, minus the half gap (Large start islands 38.9, so
    /// starts use Large too).</summary>
    private static int NominalBound(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => 17,
        IslandSizeClass.Small => 23,
        IslandSizeClass.Medium => 30,
        IslandSizeClass.Large => 39,
        _ => 55,
    };

    /// <summary>Shared mainland of <paramref name="players"/> regions, measured like <see cref="NominalBound"/>
    /// (k = 2: 58.3, 3: 69.7, 4: 75.7).</summary>
    private static int MainlandNominalBound(int players) => players <= 2 ? 58 : players == 3 ? 70 : 76;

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
    /// the fair start nominals; above 1000 the packing may rise to 55 %.</summary>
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
        var ring = IsRing(spec);
        if (spec.Mode == IslesMode.Random || ring)
        {
            // Fair rings: p start clusters (or p / 2 two-player continents) with one kit pair per player.
            var groups = shared ? ring ? p / 2 : ProceduralMaps.MainlandGroups(p) : 0;
            area = shared ? 0 : p * start;
            for (var g = 0; g < groups; g++) area += DiscArea(MainlandNominalBound(ring ? 2 : GroupSize(p, g)));
            area += ring ? 2 * p * DiscArea(NominalBound(KitClass(spec.Min, spec.Max))) : p * (agri + res);
            var rest = n - (shared ? groups : p) - 2 * p;
            var h = huge ? Math.Min(rest, shared ? HugeCount(n - groups) : Math.Max(1, HugeCount(n - p))) : 0;
            area += h * hugeArea + (rest - h) * mix;
            if (shared && !ring) minSide = Math.Max(minSide, 2 * (MainlandBound(4) + Margin + 2));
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
        if (side > ProceduralMaps.IslesMaxSide)
        {
            var inner = ProceduralMaps.IslesMaxSide - 2 * Margin;
            if (area / ((double)inner * inner) > MaxPacking) return 0;
            side = ProceduralMaps.IslesMaxSide;
        }
        if (!ring) return side;
        // Fair rings: the smallest side (steps of 16, at most 1000) whose ring holds the budget clusters with slack.
        var cluster = BudgetCluster(spec);
        var slots = RingLayout.Slots(shared ? p / 2 : p, shared);
        while (RingLayout.Radius(side, Margin, Gap, cluster, slots, RingSideSlack) < 0)
        {
            if (side >= ProceduralMaps.IslesMaxSide) return 0;
            side = Math.Min(ProceduralMaps.IslesMaxSide, side + 16);
        }
        return side;
    }

    /// <summary>Kit islands of fair rings: Medium within the allowed classes (one agricultural and one resource island
    /// per player, identical copies).</summary>
    private static IslandSizeClass KitClass(IslandSizeClass min, IslandSizeClass max) =>
        min > IslandSizeClass.Medium ? min : Top(max) < IslandSizeClass.Medium ? Top(max) : IslandSizeClass.Medium;

    /// <summary>Largest bound of ring start and kit islands (shapes beyond are re-rolled): the ring and the map side
    /// are planned with it.</summary>
    private static int RingBudget(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => 19,
        IslandSizeClass.Small => 25,
        IslandSizeClass.Medium => 32,
        _ => 40,
    };

    /// <summary>Kits behind the start island (base frame: harbour north, kits south-west and south-east): lateral
    /// offset B and depth A from the start pivot, from the budgets.</summary>
    private static (int A, int B) KitOffsets(int startBound, int kitBound)
    {
        var b = kitBound + 4;
        var d = startBound + Gap + kitBound + 2;
        return ((int)Math.Ceiling(Math.Sqrt(Math.Max(0, d * d - b * b))), b);
    }

    /// <summary>Shared ring: region 0's kit centres around the two-player continent (base frame: lobe 0 north-west,
    /// outward north-east) at 25° (agricultural) and 65° (resource) from the outward axis towards lobe 0; region 1's
    /// kits are their 180° images (the whole cluster is fold-2 symmetric, both players start identically).</summary>
    private static ((int X, int Y) Agri, (int X, int Y) Res) SharedKitOffsets(int contBound, int kitBound)
    {
        // The four kits are ≥ 40° apart: chord 2 · D · sin 20° keeps two kit bounds and the gap.
        var d = Math.Max(contBound + Gap + kitBound + 2, (int)Math.Ceiling((2 * kitBound + Gap + 4) / (2 * 0.34202014332566871)));
        static (int, int) At(int d, double c, double s) =>
            ((int)Math.Round(d * (c - s) * 0.7071067811865476), (int)Math.Round(d * (-c - s) * 0.7071067811865476));
        return (At(d, 0.90630778703665, 0.42261826174069944), At(d, 0.42261826174069944, 0.90630778703665));
    }

    /// <summary>180° image of a pivot offset around the continent's true centre (half a tile up-left of the pivot):
    /// region 1's spawn and kit pivots.</summary>
    private static (int X, int Y) Opposite((int X, int Y) o) => (-1 - o.X, -1 - o.Y);

    /// <summary>The ring cluster planned from the budgets alone (map side estimate).</summary>
    private static RingCluster BudgetCluster(in IslesMapSpec spec)
    {
        var b = RingBudget(KitClass(spec.Min, spec.Max));
        if (spec.Shared && spec.Max == IslandSizeClass.Huge)
        {
            var c = MainlandBound(2);
            var (agri, res) = SharedKitOffsets(c, b);
            var q = (int)Math.Round((c + 12) * 0.7071067811865476);
            return SharedCluster(c, b, b, agri, res, (-q, -q));
        }
        var a = RingBudget(StartClass(spec.Max));
        return StartCluster(a, b, b, KitOffsets(a, b), (0, -(a + 12)));
    }

    /// <summary>Start cluster relative to the spawn: start island (pivot −spawn), agricultural kit south-west, resource
    /// kit south-east of the start pivot.</summary>
    private static RingCluster StartCluster(int startBound, int agriBound, int resBound, (int A, int B) kit, (int X, int Y) spawn) => new()
    {
        Discs = [(-spawn.X, -spawn.Y, startBound), (-kit.B - spawn.X, kit.A - spawn.Y, agriBound), (kit.B - spawn.X, kit.A - spawn.Y, resBound)],
        Spawns = [(0, 0)],
        Out = (0, 1),
        Near = RingNear,
    };

    /// <summary>Shared cluster relative to the continent pivot: continent, region 0 kits, region 1 kits (180° images),
    /// both region spawns.</summary>
    private static RingCluster SharedCluster(int contBound, int agriBound, int resBound, (int X, int Y) agri, (int X, int Y) res, (int X, int Y) spawn0)
    {
        var a1 = Opposite(agri);
        var r1 = Opposite(res);
        return new RingCluster
        {
            Discs = [(0, 0, contBound), (agri.X, agri.Y, agriBound), (res.X, res.Y, resBound), (a1.X, a1.Y, agriBound), (r1.X, r1.Y, resBound)],
            Spawns = [spawn0, Opposite(spawn0)],
            Out = (1, -1),
            Near = RingNear,
        };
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
        if (_ring)
        {
            // Kits travel with the ring clusters; the rest of the world is not mirrored.
            own = 0;
            var groups = _shared ? _players / 2 : 0;
            rest = n - (_shared ? groups : _players) - 2 * _players;
            h = huge ? Math.Min(rest, _shared ? HugeCount(n - groups) : Math.Max(1, HugeCount(n - _players))) : 0;
            centreContinent = false;
        }
        else if (_mode == IslesMode.Random)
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
        for (var i = 0; i < h; i++) items.Add(new PlanItem(Kind.Huge, IslandSizeClass.Huge, i == 0 && (_mode == IslesMode.Random || _ring) && !_shared));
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
        _ringSpawns = null;
        if (_ring)
        {
            // Rigid clusters first, then the traders inside the ring (reserved while they are placed).
            if (!PlaceRing()) return Fail($"ring: {_islandFailure}");
            if (!RingTraders(traders)) return Fail("trader islet");
        }
        else if (_mode == IslesMode.Fair)
        {
            if (centreContinent && !PlaceFairContinent()) return Fail($"continent: {_islandFailure}");
            if (!FairTraders(traders)) return Fail("trader islet");
        }
        else if (!RandomTraders(traders)) return Fail("trader islet");
        // Random traders are reserved while they are spread; fair traders (all rotation images) here.
        if (_mode == IslesMode.Fair && !_ring)
            foreach (var t in traders) _grid.Add(t.X2, t.Y2, TraderRadius);

        if (_mode == IslesMode.Fair)
        {
            // Fair rings placed their clusters above.
            if (!_ring && !_shared && !PlaceFairStart()) return Fail($"start island: {_islandFailure}");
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
            if (_ringSpawns is { } ring) spawn = IsOpenSea(ring[start.Index].X, ring[start.Index].Y, 2) ? ring[start.Index] : null;
            else if (_mode == IslesMode.Fair && baseSpawn is { } b) spawn = Rot(start.K, b.X, b.Y);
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
        var crops = AssignClimate(instances, slots);
        AssignGold(instances, slots);
        var def = BuildDefinition(instances, crops, slots, traderAnchors, docks);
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

    // ------------------------------------------------------------------ fair ring (DD-019 design §4)

    /// <summary>Fair 5–10 players: one rigid cluster (a start island with its agricultural and resource kit islands, or
    /// a two-player continent with four kits) decorated once and copied onto the ring slots by quarter turns, spawns on
    /// a regular polygon, ring as large as the map allows. Personal zones (<see cref="RingNear"/> around every spawn)
    /// are reserved, so later islands keep out.</summary>
    private bool PlaceRing()
    {
        var slots = RingLayout.Slots(_shared ? _players / 2 : _players, _shared);
        var kitClass = KitClass(_min, _max);
        for (var ia = 0; ia < IslandAttempts; ia++)
        {
            var parts = new List<(Kind Kind, IslandSketch S, int Dx, int Dy, int Turn)>();
            var cluster = _shared ? SharedRing(ia, kitClass, parts) : StartRing(ia, kitClass, parts);
            if (cluster is null) continue;
            var r = RingLayout.Radius(_w, Margin, Gap, cluster, slots);
            if (r < 0) { _islandFailure = "clusters do not fit the ring"; continue; }
            _ringRadius = r;
            _ringSpawns = new TilePos[_players];
            var perSlot = cluster.Spawns.Count;
            for (var i = 0; i < slots.Count; i++)
            {
                var k = RingLayout.TurnFor(cluster.Out, slots[i]);
                var o = RingLayout.Ref(_w, slots[i], r);
                for (var part = 0; part < parts.Count; part++)
                {
                    var (kind, sketch, dx, dy, turn) = parts[part];
                    var (tx, ty) = RingLayout.Turn(k, dx, dy);
                    var mainland = kind == Kind.Mainland;
                    Add(new Placed { Kind = kind, S = sketch, X = o.X + tx, Y = o.Y + ty, Turn = (k + turn) % 4, Players = mainland ? perSlot : 0, FirstStart = mainland ? perSlot * i : 0, Part = part });
                }
                for (var j = 0; j < perSlot; j++)
                {
                    var (tx, ty) = RingLayout.Turn(k, cluster.Spawns[j].Dx, cluster.Spawns[j].Dy);
                    _ringSpawns[perSlot * i + j] = new TilePos(o.X + tx, o.Y + ty);
                }
            }
            foreach (var sp in _ringSpawns) _grid.Add(2L * sp.X, 2L * sp.Y, RingNear - Gap);
            return true;
        }
        return false;
    }

    private int _ringRadius;

    /// <summary>Ring start cluster: the start island with its harbour north (pivot behind the spawn), kits south-west
    /// (agricultural) and south-east (resource) of it.</summary>
    private RingCluster? StartRing(int ia, IslandSizeClass kitClass, List<(Kind, IslandSketch, int, int, int)> parts)
    {
        var a = RingBudget(_startClass);
        var b = RingBudget(kitClass);
        IslandSketch? start = null;
        (int X, int Y) spawn = default;
        for (var t = 0; t < 6 && start is null; t++)
        {
            var shapeRng = Rng(ia, StageShape, t);
            var archetype = IslandShapes.Pick(_startClass, true, shapeRng);
            if (IslandShapes.Generate(archetype, _startClass, shapeRng, (0, -1), (_promise.MinLand, _promise.MaxLand), out var failure) is not { } s)
            {
                _islandFailure = $"shape {archetype} {_startClass}: {failure}";
                continue;
            }
            if (s.BoundRadius > a) { _islandFailure = $"start bound {s.BoundRadius} > {a}"; continue; }
            if (!Decorate(s, Kind.Start, _startClass, 0, -1, ia, t)) continue;
            if (SketchSpawn(s, s.Harbour, s.Hx, s.Hy) is not { } sp) { _islandFailure = "start spawn"; continue; }
            spawn = (sp.X - s.Cx, sp.Y - s.Cy);
            if (spawn.X * spawn.X + spawn.Y * spawn.Y > Sq(a + RingSpawnSlack)) { _islandFailure = "start spawn too far out"; continue; }
            start = s;
        }
        if (start is null) return null;
        if (RingKit(Kind.Agri, kitClass, b, ia, 6) is not { } agri || RingKit(Kind.Res, kitClass, b, ia, 11) is not { } res) return null;
        var kit = KitOffsets(a, b);
        parts.Add((Kind.Start, start, -spawn.X, -spawn.Y, 0));
        parts.Add((Kind.Agri, agri, -kit.B - spawn.X, kit.A - spawn.Y, 0));
        parts.Add((Kind.Res, res, kit.B - spawn.X, kit.A - spawn.Y, 0));
        return StartCluster(start.BoundRadius, agri.BoundRadius, res.BoundRadius, kit, spawn);
    }

    /// <summary>Shared ring cluster: a fold-2 two-region continent (region 1 the exact 180° image of region 0) with two
    /// kits per region, region 1's the 180° images of region 0's: both players of a continent start identically.</summary>
    private RingCluster? SharedRing(int ia, IslandSizeClass kitClass, List<(Kind, IslandSketch, int, int, int)> parts)
    {
        var c = MainlandBound(2);
        var b = RingBudget(kitClass);
        if (IslandShapes.Continent(2, 2, Rng(ia, StageShape, ContinentSlot), MainlandLand(2), out var failure) is not { } s)
        {
            _islandFailure = $"continent shape: {failure}";
            return null;
        }
        if (s.BoundRadius > c) { _islandFailure = $"continent bound {s.BoundRadius}"; return null; }
        if (!DecorateContinent(s, ia, 2, 0, 2)) return null;
        var f = s.Regions[0];
        if (SketchSpawn(s, f.HarbourPoint, f.Hx, f.Hy) is not { } sp) { _islandFailure = "region spawn"; return null; }
        if (RingKit(Kind.Agri, kitClass, b, ia, 6) is not { } agri || RingKit(Kind.Res, kitClass, b, ia, 11) is not { } res) return null;
        var (ao, ro) = SharedKitOffsets(c, b);
        parts.Add((Kind.Mainland, s, 0, 0, 0));
        parts.Add((Kind.Agri, agri, ao.X, ao.Y, 0));
        parts.Add((Kind.Res, res, ro.X, ro.Y, 0));
        var a1 = Opposite(ao);
        var r1 = Opposite(ro);
        parts.Add((Kind.Agri, agri, a1.X, a1.Y, 2));
        parts.Add((Kind.Res, res, r1.X, r1.Y, 2));
        return SharedCluster(s.BoundRadius, agri.BoundRadius, res.BoundRadius, ao, ro, (sp.X - s.Cx, sp.Y - s.Cy));
    }

    /// <summary>A decorated ring kit island within the bound budget (up to 5 shapes, seed slots
    /// <paramref name="firstSlot"/> + try).</summary>
    private IslandSketch? RingKit(Kind kind, IslandSizeClass cls, int budget, int ia, int firstSlot)
    {
        for (var t = 0; t < 5; t++)
        {
            var slot = firstSlot + t;
            var (hx, hy) = IslandPainter.RandomUnit(Rng(ia, StageLayout, slot));
            var shapeRng = Rng(ia, StageShape, slot);
            var archetype = IslandShapes.Pick(cls, false, shapeRng);
            if (IslandShapes.Generate(archetype, cls, shapeRng, (hx, hy), null, out var failure) is not { } s)
            {
                _islandFailure = $"shape {archetype} {cls}: {failure}";
                continue;
            }
            if (s.BoundRadius > budget) { _islandFailure = $"{kind} bound {s.BoundRadius} > {budget}"; continue; }
            if (!Decorate(s, kind, cls, hx, hy, ia, slot)) continue;
            return s;
        }
        return null;
    }

    /// <summary><see cref="FindSpawn"/> on a sketch alone (everything outside the sketch is sea): the ring spawn is
    /// part of the rigid cluster.</summary>
    private static TilePos? SketchSpawn(IslandSketch s, TilePos harbour, double hx, double hy)
    {
        bool IsSea(int x, int y) => !s.In(x, y) || s.T[y * s.W + x] == Sea;
        bool Open(int x, int y)
        {
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                if (!IsSea(x + dx, y + dy)) return false;
            return true;
        }
        var first = -1;
        for (var i = 1; i < 80; i++)
        {
            var x = harbour.X + (int)Math.Round(i * hx);
            var y = harbour.Y + (int)Math.Round(i * hy);
            if (first < 0)
            {
                if (IsSea(x, y)) first = i;
                continue;
            }
            if (i >= first + 5 && Open(x, y)) return new TilePos(x, y);
            if (i > first + 25) return null;
        }
        return null;
    }

    /// <summary>Fair rings: a trader islet at the map centre (dock south) and, on maps of 560+ tiles, one per gap
    /// between neighbouring slots at 0.6 · ring radius (all or none, docks towards the centre).</summary>
    private bool RingTraders(List<TraderSpot> traders)
    {
        const int bound = TraderRadius + 2;
        var c = (_w - 1) / 2;
        if (!_grid.Free(c, c, bound)) return false;
        traders.Add(new TraderSpot(_w - 1, _h - 1, 0, 1, 0));
        _grid.Add(_w - 1, _h - 1, TraderRadius);
        if (_w < 560) return true;
        var slots = RingLayout.Slots(_shared ? _players / 2 : _players, _shared);
        var mids = new List<TilePos>();
        for (var i = 0; i < slots.Count; i++)
        {
            var (ax, ay) = slots[i];
            var (bx, by) = slots[(i + 1) % slots.Count];
            var mx = ax + bx;
            var my = ay + by;
            var len = Math.Sqrt(mx * mx + my * my);
            var p = RingLayout.Ref(_w, (mx / len, my / len), (int)Math.Round(0.6 * _ringRadius));
            if (!_grid.Free(p.X, p.Y, bound) || mids.Any(m => m.DistanceSquared(p) < Sq(2 * bound + Gap))) return true;
            mids.Add(p);
        }
        foreach (var p in mids)
        {
            var vx = c - p.X;
            var vy = c - p.Y;
            var (dx, dy) = Math.Abs(vx) >= Math.Abs(vy) ? (Math.Sign(vx), 0) : (0, Math.Sign(vy));
            traders.Add(new TraderSpot(2L * p.X + 1, 2L * p.Y + 1, dx, dy, 0));
            _grid.Add(2L * p.X + 1, 2L * p.Y + 1, TraderRadius);
        }
        return true;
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
        // DD-090: one massif sized for the island, further mountains one size smaller.
        var (main, side) = cls switch
        {
            >= IslandSizeClass.Large => (MountainSize.Large, MountainSize.Medium),
            IslandSizeClass.Medium => (MountainSize.Medium, MountainSize.Small),
            _ => (MountainSize.Small, MountainSize.Small),
        };
        bool Mountain(bool iron, MountainSize size) => IslandPainter.AddMountain(s, dist, iron, ridges, frame, size);
        var ok = kind switch
        {
            Kind.Start or Kind.Huge => Mountain(iron: true, main) && Mountain(iron: false, side),
            // Tiny and Small resource islands rarely hold an iron mountain; they stay forest islands then.
            Kind.Res => Mountain(iron: true, main) || cls <= IslandSizeClass.Small,
            Kind.Agri => Mountain(iron: false, main) || true,
            _ => true,
        };
        if (!ok) { _islandFailure = "no mountain fits"; return false; }
        if (kind is Kind.Start or Kind.Res or Kind.Huge && cls >= IslandSizeClass.Small && ridges.Chance(0.5)) Mountain(iron: false, side);
        if (kind == Kind.Huge && ridges.Chance(0.5)) Mountain(iron: true, main);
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
            var ok = IslandPainter.AddMountain(s, dist, iron: true, ridges, frame, MountainSize.Large)
                && IslandPainter.AddMountain(s, dist, iron: false, ridges, frame, MountainSize.Medium);
            if (!ok && _shared) { _islandFailure = $"region {r}: no mountain fits"; return false; }
            if (ridges.Chance(0.5)) IslandPainter.AddMountain(s, dist, iron: false, ridges, frame, MountainSize.Medium);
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
                var (thx, thy) = RingLayout.TurnDir(b.Turn, b.S.Hx, b.S.Hy);
                var (hx, hy) = RotDir(k, thx, thy);
                TilePos Local(TilePos p) => MapPos(b, k, p.X, p.Y);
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
                var (hx, hy) = RingLayout.TurnDir(c.Turn, f.Hx, f.Hy);
                slots.Add(new StartSlot
                {
                    Index = c.FirstStart + r,
                    Home = inst.Id,
                    Harbour = MapPos(c, 0, f.HarbourPoint.X, f.HarbourPoint.Y),
                    Hx = hx,
                    Hy = hy,
                    K = c.Centre ? r : 0,
                });
            }
        }
        slots.Sort((a, b) => a.Index.CompareTo(b.Index));
        return slots;
    }

    /// <summary>Map tile of sketch tile (lx, ly) of a placed island: its quarter turns around the pivot, then the
    /// fair map rotation image k.</summary>
    private TilePos MapPos(Placed b, int k, int lx, int ly)
    {
        var (dx, dy) = RingLayout.Turn(b.Turn, lx - b.S.Cx, ly - b.S.Cy);
        return Rot(k, b.X + dx, b.Y + dy);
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
            var p = MapPos(inst.Base, inst.K, lx, ly);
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
                // Fair rings: the personal zones around the spawns stay identical (no reefs).
                if (_ringSpawns is { } ring && tiles.Any(t => ring.Any(s => s.DistanceSquared(t) <= (RingNear + 2) * (RingNear + 2)))) continue;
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

    // ------------------------------------------------------------------ climate (DD-039)

    private enum Zone { North, South, Mixed }

    /// <summary>Plantation fertilities per island (instance order, canonical crop order, grain excluded). Runs on its
    /// own stream (<see cref="StageClimate"/>), so shapes, rivers and placement do not depend on the climate mode.
    /// NorthSouth: crops from the island's zone (centre above or below the map centre; the fair centre continent is
    /// mixed). Random: any crops. Fair: one shared crop on every start island and all six crops on each player's
    /// nearest islands (fair layouts: on whole rotation/cluster groups, so every player gets the same crops at the
    /// same distances). Every map: tobacco and spices on ⌈players / 2⌉ islands each, sugarcane on ≥ players islands
    /// (zone-limited on NorthSouth maps).</summary>
    private List<List<string>> AssignClimate(List<Instance> instances, List<StartSlot> slots)
    {
        var rng = Rng(0, StageClimate, 0);
        var n = instances.Count;
        var sets = new HashSet<string>[n];
        for (var i = 0; i < n; i++) sets[i] = [];
        var climate = _spec.Climate;
        var zones = instances.Select(ZoneOf).ToArray();
        IReadOnlyList<string> Pool(int i) => climate != ClimateMode.NorthSouth ? ProceduralMaps.PlantationCrops
            : zones[i] switch { Zone.North => ProceduralMaps.NorthCrops, Zone.South => ProceduralMaps.SouthCrops, _ => ProceduralMaps.PlantationCrops };

        if (climate == ClimateMode.Fair) FairClimate(instances, slots, sets, rng);
        else
            for (var i = 0; i < n; i++)
                foreach (var c in PickCrops(Pool(i), CropCount(instances[i], rng), rng)) sets[i].Add(c);

        var tobaccoSpices = (_players + 1) / 2;
        Ensure("tobacco", tobaccoSpices);
        Ensure("spices", tobaccoSpices);
        Ensure("sugarcane", _players);
        return sets.Select(set => ProceduralMaps.PlantationCrops.Where(set.Contains).ToList()).ToList();

        // Top-up: the crop on at least min islands; non-start islands in the crop's zone, fewest crops first, then
        // agricultural before huge, resource and islets, then instance order. Outside the zone only if no island of
        // the zone is left (degenerate layouts).
        void Ensure(string crop, int min)
        {
            var have = sets.Count(s => s.Contains(crop));
            foreach (var anyZone in new[] { false, true })
            {
                var candidates = Enumerable.Range(0, n)
                    .Where(i => instances[i].Role != IslandRole.Start && !sets[i].Contains(crop)
                        && (anyZone || Pool(i).Contains(crop)))
                    .OrderBy(i => sets[i].Count).ThenBy(i => KindRank(instances[i].Base.Kind)).ThenBy(i => i).ToList();
                foreach (var i in candidates)
                {
                    if (have >= min) return;
                    sets[i].Add(crop);
                    have++;
                }
                // NorthSouth: a crop already on the map stays in its zone even if there are fewer islands than min.
                if (have > 0) return;
            }
        }
    }

    private static int KindRank(Kind k) => k switch { Kind.Agri => 0, Kind.Huge => 1, Kind.Res => 2, Kind.Islet => 3, _ => 4 };

    /// <summary>Island centre on the map (sketch centre through turns and the fair rotation image).</summary>
    private TilePos CentreOf(Instance inst) => MapPos(inst.Base, inst.K, inst.Base.S.Cx, inst.Base.S.Cy);

    private Zone ZoneOf(Instance inst)
    {
        if (inst.Base.Centre) return Zone.Mixed;
        var y2 = 2 * CentreOf(inst).Y;
        return y2 < _h - 1 ? Zone.North : y2 > _h - 1 ? Zone.South : Zone.Mixed;
    }

    /// <summary>Plantation crops per island: start islands 1, agricultural 2–3, huge 2 (rich ones 3), mainlands 2,
    /// resource islands 1, islets 0–1.</summary>
    private static int CropCount(Instance inst, SimRandom rng) => inst.Base.Kind switch
    {
        Kind.Start => 1,
        Kind.Agri => rng.Chance(0.5) ? 3 : 2,
        Kind.Huge => inst.Base.Sugar ? 3 : 2,
        Kind.Mainland => 2,
        Kind.Res => 1,
        _ => rng.Chance(0.5) ? 1 : 0,
    };

    /// <summary>count distinct crops of the pool (partial Fisher–Yates, pool order otherwise kept).</summary>
    private static List<string> PickCrops(IReadOnlyList<string> pool, int count, SimRandom rng)
    {
        var a = pool.ToArray();
        count = Math.Min(count, a.Length);
        for (var i = 0; i < count; i++)
        {
            var j = i + rng.Next(a.Length - i);
            (a[i], a[j]) = (a[j], a[i]);
        }
        return a.Take(count).ToList();
    }

    /// <summary>Fair climate (DD-039): a shuffled crop order; every start island and mainland gets the first crop; the
    /// six crops go round-robin onto each player's (up to) three nearest islands. Fair 2–4 layouts and the fair ring
    /// work on groups (all rotation images of a base, all ring copies of a cluster part), so each player has the same
    /// crops at the same distances; random layouts give every player the nearest islands of its own Voronoi cell.
    /// Other islands get random extra crops (whole groups alike).</summary>
    private void FairClimate(List<Instance> instances, List<StartSlot> slots, HashSet<string>[] sets, SimRandom rng)
    {
        var n = instances.Count;
        var order = PickCrops(ProceduralMaps.PlantationCrops, ProceduralMaps.PlantationCrops.Count, rng);
        var centres = instances.Select(CentreOf).ToArray();
        var home = slots.Select(sl => sl.Harbour).ToArray();
        var guaranteed = new bool[n];
        for (var i = 0; i < n; i++)
            if (instances[i].Base.Kind is Kind.Start or Kind.Mainland)
            {
                sets[i].Add(order[0]);
                guaranteed[i] = true;
            }

        // Group key: fair 2–4 the base, fair ring the cluster part, random layouts none.
        int Key(int i) => _mode != IslesMode.Fair ? -1 : _ring ? instances[i].Base.Part : _bases.IndexOf(instances[i].Base);
        var groups = Enumerable.Range(0, n).Where(i => Key(i) >= 0).GroupBy(Key).OrderBy(g => g.Key)
            .Select(g => g.ToList()).ToList();
        var copies = groups.Count == 0 ? 0 : groups.Max(g => g.Count);
        var candidates = groups
            .Where(g => g.Count == copies && copies > 1 && g.All(i => !guaranteed[i]))
            .OrderBy(g => g.Min(i => centres[i].DistanceSquared(home[0]))).ThenBy(g => g[0]).ToList();
        if (candidates.Count > 0)
        {
            var m = Math.Min(3, candidates.Count);
            for (var j = 0; j < order.Count; j++)
                foreach (var i in candidates[j % m])
                {
                    sets[i].Add(order[j]);
                    guaranteed[i] = true;
                }
        }
        else
        {
            // Voronoi: every non-start island belongs to the nearest player harbour (ties: lower start index).
            var free = Enumerable.Range(0, n).Where(i => instances[i].Role != IslandRole.Start).ToList();
            int Owner(int i)
            {
                var best = 0;
                for (var p = 1; p < home.Length; p++)
                    if (centres[i].DistanceSquared(home[p]) < centres[i].DistanceSquared(home[best])) best = p;
                return best;
            }
            var owners = free.ToDictionary(i => i, Owner);
            for (var p = 0; p < home.Length; p++)
            {
                var own = free.Where(i => owners[i] == p).OrderBy(i => centres[i].DistanceSquared(home[p])).ThenBy(i => i).Take(3).ToList();
                if (own.Count == 0)
                    own = free.OrderBy(i => centres[i].DistanceSquared(home[p])).ThenBy(i => i).Take(1).ToList();
                if (own.Count == 0) break;
                for (var j = 0; j < order.Count; j++)
                {
                    sets[own[j % own.Count]].Add(order[j]);
                    guaranteed[own[j % own.Count]] = true;
                }
            }
        }

        // Extras: one roll per group (applied to all copies) or per ungrouped island.
        var done = new bool[n];
        for (var i = 0; i < n; i++)
        {
            if (done[i]) continue;
            var members = Key(i) >= 0 ? groups.First(g => g.Contains(i)) : [i];
            foreach (var mbr in members) done[mbr] = true;
            if (members.Any(mbr => guaranteed[mbr])) continue;
            var extra = PickCrops(ProceduralMaps.PlantationCrops, CropCount(instances[i], rng), rng);
            foreach (var mbr in members)
            foreach (var c in extra) sets[mbr].Add(c);
        }
    }

    // ------------------------------------------------------------------ gold (DD-044)

    /// <summary>Rare gold (Anno 1602): one plain mountain (no iron) per player turns into a gold mountain. Runs on its
    /// own stream (<see cref="StageGold"/>) after the terrain is final and never changes a tile, so shapes, rivers and
    /// the climate do not depend on it. Fair layouts pick one whole rotation/cluster group (non-start islands first,
    /// then nearest to player 0, random among the three nearest; rings: all copies of one cluster sketch), so every
    /// player has gold at the same distance;
    /// random layouts give every player one gold mountain on the nearest islands of its own Voronoi cell (else the
    /// nearest free island, last its own home).</summary>
    private void AssignGold(List<Instance> instances, List<StartSlot> slots)
    {
        var rng = Rng(0, StageGold, 0);
        var n = instances.Count;
        var plain = new Dictionary<IslandSketch, List<TilePos>>();
        List<TilePos> Plain(int i)
        {
            var s = instances[i].Base.S;
            if (!plain.TryGetValue(s, out var list)) plain[s] = list = PlainMountains(s);
            return list;
        }
        var centres = instances.Select(CentreOf).ToArray();
        var home = slots.Select(sl => sl.Harbour).ToArray();
        if (home.Length == 0) return;
        bool IsHome(int i) => instances[i].Base.Kind is Kind.Start or Kind.Mainland;

        if (_mode == IslesMode.Fair)
        {
            // Group key: fair 2–4 the base; fair ring the cluster part's sketch (shared rings reuse each kit sketch for
            // the second region as a 180° image, so both players of a continent get the same gold).
            var sketchIndex = new Dictionary<IslandSketch, int>();
            foreach (var inst in instances)
                if (inst.Base.Part >= 0 && !sketchIndex.ContainsKey(inst.Base.S)) sketchIndex[inst.Base.S] = sketchIndex.Count;
            int Key(int i) => _ring ? instances[i].Base.Part < 0 ? -1 : sketchIndex[instances[i].Base.S] : _bases.IndexOf(instances[i].Base);
            var groups = Enumerable.Range(0, n).Where(i => Key(i) >= 0 && !instances[i].Base.Centre).GroupBy(Key)
                .OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
            var copies = groups.Count == 0 ? 0 : groups.Max(g => g.Count);
            var candidates = groups.Where(g => g.Count == copies && copies > 1 && Plain(g[0]).Count > 0)
                .OrderBy(g => IsHome(g[0]) ? 1 : 0).ThenBy(g => g.Min(i => centres[i].DistanceSquared(home[0]))).ThenBy(g => g[0]).ToList();
            if (candidates.Count > 0)
            {
                var away = candidates.Count(g => !IsHome(g[0]));
                var group = candidates[rng.Next(Math.Min(3, away > 0 ? away : candidates.Count))];
                var mountains = Plain(group[0]);
                var m = mountains[rng.Next(mountains.Count)];
                foreach (var i in group) instances[i].Gold.Add(MapPos(instances[i].Base, instances[i].K, m.X, m.Y));
                return;
            }
        }

        // Voronoi: every non-home island belongs to the nearest player harbour (ties: lower start index).
        int Owner(int i)
        {
            var best = 0;
            for (var p = 1; p < home.Length; p++)
                if (centres[i].DistanceSquared(home[p]) < centres[i].DistanceSquared(home[best])) best = p;
            return best;
        }
        var used = new HashSet<(int Island, TilePos Marker)>();
        List<TilePos> Free(int i) => Plain(i).Where(m => !used.Contains((i, m))).ToList();
        for (var p = 0; p < home.Length; p++)
        {
            var near = Enumerable.Range(0, n).Where(i => !IsHome(i) && Free(i).Count > 0)
                .OrderBy(i => centres[i].DistanceSquared(home[p])).ThenBy(i => i).ToList();
            var own = near.Where(i => Owner(i) == p).Take(2).ToList();
            if (own.Count == 0) own = near.Take(1).ToList();
            if (own.Count == 0)
                own = Enumerable.Range(0, n).Where(i => instances[i].Id == slots[p].Home && Free(i).Count > 0).Take(1).ToList();
            if (own.Count == 0) continue;
            var island = own[rng.Next(own.Count)];
            var free = Free(island);
            var marker = free[rng.Next(free.Count)];
            used.Add((island, marker));
            instances[island].Gold.Add(MapPos(instances[island].Base, instances[island].K, marker.X, marker.Y));
        }
    }

    /// <summary>Plain mountains of a sketch (orthogonally connected rock without an iron marker and with at least
    /// one face onto grass or forest), one marker each: the middle tile in row-major order. Row-major order.</summary>
    private static List<TilePos> PlainMountains(IslandSketch s)
    {
        var result = new List<TilePos>();
        var seen = new bool[s.T.Length];
        var iron = new HashSet<int>(s.Iron.Select(m => m.Y * s.W + m.X));
        var tiles = new List<int>();
        var stack = new Stack<int>();
        for (var start = 0; start < s.T.Length; start++)
        {
            if (s.T[start] != Rock || seen[start]) continue;
            tiles.Clear();
            seen[start] = true;
            stack.Push(start);
            var hasIron = false;
            var face = false;
            while (stack.TryPop(out var i))
            {
                tiles.Add(i);
                hasIron |= iron.Contains(i);
                var x = i % s.W;
                var y = i / s.W;
                foreach (var (dx, dy) in Axes)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (!s.In(nx, ny)) continue;
                    var j = ny * s.W + nx;
                    if (s.T[j] is Grass or Forest) face = true;
                    if (s.T[j] != Rock || seen[j]) continue;
                    seen[j] = true;
                    stack.Push(j);
                }
            }
            if (hasIron || !face) continue;
            tiles.Sort();
            var m = tiles[tiles.Count / 2];
            result.Add(new TilePos(m % s.W, m / s.W));
        }
        return result;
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

    private MapDefinition BuildDefinition(List<Instance> instances, List<List<string>> crops, List<StartSlot> slots, List<TilePos> traderAnchors, List<TilePos> docks)
    {
        var islands = new List<IslandDefinition>();
        for (var n = 0; n < instances.Count; n++)
        {
            var inst = instances[n];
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
                Fertilities = ["grain", .. crops[n]],
                IronDeposits = inst.Iron,
                GoldDeposits = inst.Gold,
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
/// 2100–2900, inland forest ≥ 260, iron mountains with ≥ 3 mine sites and plain mountains with ≥ 2 quarry sites (2×1,
/// <see cref="MountainSites"/>, DD-090) on the harbour's building region, which holds ≥ 1250 inland building tiles. Smaller start classes (largest class
/// below Large) and regions of shared mainlands use their own <see cref="StartPromise"/>.</summary>
internal static class IslesGuarantees
{
    public const int MinLand = 2100, MaxLand = 2900, MinForest = 260, MinHarbourLand = 1250, MinIronSites = 3, MinQuarrySites = 2;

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
        while (stack.TryPop(out var i))
        {
            size++;
            foreach (var d in TilePos.Orthogonal)
            {
                var j = i + d.Y * s.W + d.X;
                if (comp[j] || !core[j]) continue;
                comp[j] = true;
                stack.Push(j);
            }
        }
        if (size < promise.MinHarbourLand) return $"harbour land {size}";
        // Sites whose working tiles lie in the harbour's building region, so a road reaches them without a bridge.
        int Sites(bool ore)
        {
            var rock = new List<TilePos>();
            for (var i = 0; i < n; i++)
                if (s.T[i] == 'r' && iron[i] == ore && InDomain(i)) rock.Add(new TilePos(i % s.W, i / s.W));
            return MountainSites.Count(rock, t => s.In(t.X, t.Y) && s.T[t.Y * s.W + t.X] == 'r' && iron[t.Y * s.W + t.X] == ore,
                t => s.In(t.X, t.Y) && comp[t.Y * s.W + t.X]).Total;
        }
        var ironSites = Sites(ore: true);
        if (ironSites < MinIronSites) return $"iron sites {ironSites}";
        var quarrySites = Sites(ore: false);
        if (quarrySites < MinQuarrySites) return $"quarry sites {quarrySites}";
        return null;
    }
}

/// <summary>DD-019 start promise: building land range, inland forest and harbour building region minimums (iron
/// sites ≥ 3 and quarry sites ≥ 2 always). Large is explicit; smaller start classes scale with their land (forest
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

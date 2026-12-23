// Deterministic generator for the handmade-feeling 0.0.1 map ("archipelago_01").
// Usage: dotnet run --project tools/MapGen -- <output.json>
// The output JSON is committed and is the source of truth; re-running with the same code gives the same file.

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

const int W = 160;
const int H = 160;

var output = args.Length > 0 ? args[0] : "src/IslandEconomyRTS.Simulation/Content/Maps/archipelago_01.json";

// Terrain codes
const char Ocean = '~', Shallow = ':', Beach = '.', Grass = 'g', Forest = 'f', Rock = 'r', River = RiverCarver.RiverChar, Lake = RiverCarver.LakeChar;

var t = new char[W * H];
Array.Fill(t, Ocean);
var owner = new int[W * H]; // island number (1-based) for generation bookkeeping
int Idx(int x, int y) => y * W + x;
bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;

// --- island shapes ------------------------------------------------------------------------------
// Each island: blob with radial harmonics; "harbour" = coastal direction kept free of forest/rocks.
var islands = new List<IslandSpec>
{
    new(1, "west_isle", "Westerholm", 38, 42, 22, 1001, 0.42, HarbourAngle: 0.0),          // start island A (harbour east)
    new(3, "sugar_isle", "Cane Key", 120, 38, 14, 3003, 0.22, HarbourAngle: Math.PI * 0.75), // agricultural / sugarcane
    new(4, "timber_isle", "Timberfall", 38, 120, 18, 4004, 0.68, HarbourAngle: -Math.PI / 4),  // resource-rich
    new(5, "trader_islet", "Free Harbour", 80, 80, 3.2, 5005, 0.0, HarbourAngle: Math.PI / 2), // neutral trader islet
};

foreach (var isl in islands) Paint(isl);
var ground = (char[])t.Clone(); // grass and forest below the mountains
// Hand-shaped ridges: the rivers spring from them. WorkFaces gives them their final outline.
Ridge(31, (39, 41), (38, 43), (37, 44), (38, 44), (40, 45), (41, 45), (43, 45));
Ridge(47, (35, 37), (34, 39), (34, 40), (36, 43), (38, 45), (41, 45), (42, 44));
Ridge(33, (26, 29), (25, 30), (24, 30), (24, 29), (25, 27));
Ridge(35, (122, 124), (121, 125), (120, 126), (121, 127), (123, 127), (125, 126));
Ridge(111, (29, 33), (28, 34), (28, 35), (29, 36), (31, 36), (34, 37));
Ridge(118, (43, 45), (41, 46), (40, 47), (41, 47), (43, 48), (43, 46), (44, 45));
Ridge(124, (30, 32), (29, 33), (28, 34), (28, 33), (29, 31));

// Drop land not 4-connected to its island's centre (no diagonal-only specks). Once before carving (rivers see
// the final coast) and once after the mirror.
var centres = new Dictionary<int, (int X, int Y)>
{
    [1] = (38, 42), [2] = (W - 1 - 38, H - 1 - 42), [3] = (120, 38), [4] = (38, 120), [5] = (80, 80),
};
Prune();

// DD-016/DD-017 rivers: carved before the mirror so start island B gets the exact same rivers and lakes. The
// showcase forces kinds: the start islands get a mountain and a lake river, Timberfall a coast-to-coast river,
// Cane Key rolls freely. Forced islands retry further streams until every forced kind fits (deterministic).
// Only the start islands' lake differs from the pre-DD-018 map (round lake, 18–30 tiles); other islands keep the
// grown-pond defaults, so their rivers are unchanged.
var ironMarkers = new Dictionary<int, (int X, int Y)[]> { [1] = [(42, 35)], [3] = [], [4] = [(32, 113), (44, 121)] };
var forcedKinds = new Dictionary<int, RiverKind[]>
{
    [1] = [RiverKind.Mountain, RiverKind.Lake],
    [4] = [RiverKind.Through],
};
var riverInfo = new List<string>();
foreach (var isl in islands.Where(i => ironMarkers.ContainsKey(i.Number)))
{
    var land = 0;
    for (var i = 0; i < t.Length; i++)
        if (owner[i] == isl.Number && t[i] != Ocean) land++;
    var harbour = new TilePos(
        (int)Math.Round(isl.Cx + Math.Cos(isl.HarbourAngle) * isl.Radius * 0.75),
        (int)Math.Round(isl.Cy + Math.Sin(isl.HarbourAngle) * isl.Radius * 0.75));
    var kinds = forcedKinds.GetValueOrDefault(isl.Number);
    var options = new RiverCarveOptions
    {
        MaxRivers = RiverCarver.MaxRiversFor(land, settleable: true),
        Kinds = kinds,
        // DD-018: the start islands (Large class) get a round organic lake of 18–30 tiles.
        RoundLakes = isl.Number == 1,
        LakeMinSize = isl.Number == 1 ? 18 : 6,
        LakeMaxSize = isl.Number == 1 ? 30 : 9,
        IronMarkers = ironMarkers[isl.Number].Select(m => new TilePos(m.X, m.Y)).ToArray(),
        // Start islands keep a wider harbour disc: Quick Play's first Trading Post area stays free of rivers.
        KeepClear = [(harbour, isl.Number == 1 ? 12 : 8)],
    };
    var number = isl.Number;
    IReadOnlyList<CarvedRiver>? carved = null;
    for (var attempt = 0; attempt < 64; attempt++)
    {
        var copy = (char[])t.Clone();
        var result = RiverCarver.Carve(copy, W, H, i => owner[i] == number && copy[i] != Ocean, options,
            new SimRandom(0xA1C4, stream: (ulong)(number + 16 * attempt)));
        if (kinds is not null && result.Count < kinds.Length) continue;
        Array.Copy(copy, t, t.Length);
        carved = result;
        break;
    }
    if (carved is null) throw new InvalidOperationException($"{isl.Id}: forced rivers could not be carved.");
    riverInfo.Add($"{isl.Id} land={land} max={options.MaxRivers} rivers=[{string.Join(",", carved.Select(r => $"{r.Kind}:{r.Path.Length}{(r.Lake.Length > 0 ? $"+lake{r.Lake.Length}" : "")}"))}]");
}

var carvedTerrain = (char[])t.Clone();
// DD-090: the final outlines have straight faces of 2 and more tiles, so every side offers sites for mines and quarries (2x1).
// Applied after the rivers, which therefore keep their course. Every row: y, first and last rock tile.
// The soil (SoilMap) is seeded by the number of grass and forest tiles: every island keeps its number of rock tiles, else its
// fertile ground moves.
WorkFaces((42, 35), (31, 38, 42), (32, 38, 42), (33, 37, 44), (34, 37, 44), (35, 42, 45), (36, 42, 45), (37, 43, 45));
WorkFaces((35, 48), (47, 34, 37), (48, 34, 37), (49, 35, 41), (50, 35, 41), (51, 38, 45), (52, 38, 45), (53, 41, 44));
WorkFaces((27, 35), (32, 27, 29), (33, 27, 29), (34, 25, 31), (35, 25, 31), (36, 25, 29));
WorkFaces((126, 37), (35, 121, 124), (36, 121, 124), (37, 120, 126), (38, 120, 126), (39, 123, 126), (40, 124, 126));
WorkFaces((32, 113), (111, 29, 33), (112, 29, 33), (113, 28, 35), (114, 28, 35), (115, 31, 36), (116, 31, 36));
WorkFaces((44, 121), (118, 42, 45), (119, 42, 45), (120, 40, 47), (121, 40, 47), (122, 43, 48), (123, 43, 48));
WorkFaces((31, 126), (125, 28, 33), (126, 28, 33), (127, 29, 34), (128, 29, 34));

foreach (var g in Enumerable.Range(0, t.Length).Where(i => owner[i] != 0 && (t[i] == Rock) != (carvedTerrain[i] == Rock)).GroupBy(i => owner[i]))
    if (g.Sum(i => t[i] == Rock ? 1 : -1) is var more and not 0) throw new InvalidOperationException($"Island {g.Key}: {more} rock tiles too many.");

// Start island B = point mirror of A through the map centre (fair starts).
for (var y = 0; y < H; y++)
for (var x = 0; x < W; x++)
{
    if (owner[Idx(x, y)] != 1) continue;
    var mx = W - 1 - x;
    var my = H - 1 - y;
    t[Idx(mx, my)] = t[Idx(x, y)];
    owner[Idx(mx, my)] = 2;
}

// Mirror invariant: start island B is an exact point mirror of A (rivers included).
for (var y = 0; y < H; y++)
for (var x = 0; x < W; x++)
    if (owner[Idx(x, y)] == 1 && t[Idx(x, y)] != t[Idx(W - 1 - x, H - 1 - y)])
        throw new InvalidOperationException($"Mirror mismatch at {x},{y}.");

Prune();

// Beaches: land tiles 8-adjacent to water (forest/rock on the shore become beach too).
var beach = new List<int>();
for (var y = 0; y < H; y++)
for (var x = 0; x < W; x++)
{
    if (t[Idx(x, y)] is Ocean or River or Lake) continue; // river mouths stay river, lakes lie inland
    var nearWater = false;
    for (var dy = -1; dy <= 1 && !nearWater; dy++)
    for (var dx = -1; dx <= 1; dx++)
        if (!In(x + dx, y + dy) || t[Idx(x + dx, y + dy)] == Ocean) { nearWater = true; break; }
    if (nearWater) beach.Add(Idx(x, y));
}
foreach (var i in beach) t[i] = Beach;

// Small rock reefs in open water (navigation obstacles, not islands).
foreach (var (rx, ry) in new[] { (78, 30), (81, 130), (20, 85), (139, 74), (100, 96), (59, 63) })
{
    foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (0, 1), (1, 1), (-1, 0) })
    {
        var x = rx + dx;
        var y = ry + dy;
        if (In(x, y) && t[Idx(x, y)] == Ocean && !NearIsland(x, y, 4)) t[Idx(x, y)] = Rock;
    }
}

// Shallow water: within 2 tiles of any non-ocean tile.
var shallow = new List<int>();
for (var y = 0; y < H; y++)
for (var x = 0; x < W; x++)
    if (t[Idx(x, y)] == Ocean && NearLand(x, y, 2)) shallow.Add(Idx(x, y));
foreach (var i in shallow) t[i] = Shallow;

// --- start positions / trader ------------------------------------------------------------------
var spawnA = FirstWaterFrom(38, 42, 1, 0, extra: 5);
var spawnB = (X: W - 1 - spawnA.X, Y: H - 1 - spawnA.Y);
var spawnC = FirstWaterFrom(38, 120, 1, -1, extra: 2);
var traderDock = FirstWaterFrom(80, 80, 0, 1, extra: 2);

// --- write JSON ------------------------------------------------------------------------------------
var rows = new List<string>();
for (var y = 0; y < H; y++)
{
    var sb = new StringBuilder(W);
    for (var x = 0; x < W; x++) sb.Append(t[Idx(x, y)]);
    rows.Add(sb.ToString());
}

var doc = new Dictionary<string, object?>
{
    ["id"] = "archipelago_01",
    ["name"] = "Four Isles",
    ["width"] = W,
    ["height"] = H,
    ["legend"] = new Dictionary<string, string>
    {
        ["~"] = "ocean", [":"] = "shallowWater", ["."] = "beach", ["g"] = "grass", ["f"] = "forest", ["r"] = "rock", ["w"] = "river", ["l"] = "lake",
    },
    ["islands"] = new object[]
    {
        Island("west_isle", "Westerholm", 38, 42, "start", true, ["grain"], [("rock", 1.0), ("forest", 1.0), ("fish", 1.0)], (42, 35)),
        Island("east_isle", "Osterholm", W - 1 - 38, H - 1 - 42, "start", true, ["grain"], [("rock", 1.0), ("forest", 1.0), ("fish", 1.0)], (W - 1 - 42, H - 1 - 35)),
        Island("sugar_isle", "Cane Key", 120, 38, "agricultural", true, ["grain", "sugarcane"], [("rock", 1.0), ("fish", 1.0)]),
        Island("timber_isle", "Timberfall", 38, 120, "resource", true, ["grain"], [("rock", 1.0), ("forest", 1.5), ("fish", 1.5)], (32, 113), (44, 121)),
        Island("trader_islet", "Free Harbour", 80, 80, "neutral", false, [], []),
    },
    ["startPositions"] = new object[]
    {
        new Dictionary<string, object> { ["index"] = 0, ["shipSpawn"] = Pos(spawnA.X, spawnA.Y), ["shipRotationDegrees"] = 180.0, ["homeIslandId"] = "west_isle" },
        new Dictionary<string, object> { ["index"] = 1, ["shipSpawn"] = Pos(spawnB.X, spawnB.Y), ["shipRotationDegrees"] = 0.0, ["homeIslandId"] = "east_isle" },
        new Dictionary<string, object> { ["index"] = 2, ["shipSpawn"] = Pos(spawnC.X, spawnC.Y), ["shipRotationDegrees"] = 135.0, ["homeIslandId"] = "timber_isle" },
    },
    ["traders"] = new object[]
    {
        new Dictionary<string, object> { ["traderId"] = "neutral_trader", ["dock"] = Pos(traderDock.X, traderDock.Y), ["islandId"] = "trader_islet" },
    },
    ["rows"] = rows,
};

var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
File.WriteAllText(output, json.Replace("\r\n", "\n") + "\n");
Console.WriteLine($"Wrote {output}: spawnA={spawnA} spawnB={spawnB} trader={traderDock}");
foreach (var line in riverInfo) Console.WriteLine(line);
return;

// --- helpers -----------------------------------------------------------------------------------------
void Prune()
{
    var keep = new bool[W * H];
    foreach (var (id, c) in centres)
    {
        var stack = new Stack<(int, int)>();
        stack.Push(c);
        keep[Idx(c.X, c.Y)] = true;
        while (stack.Count > 0)
        {
            var (x, y) = stack.Pop();
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var nx = x + dx;
                var ny = y + dy;
                if (!In(nx, ny) || keep[Idx(nx, ny)] || t[Idx(nx, ny)] == Ocean || owner[Idx(nx, ny)] != id) continue;
                keep[Idx(nx, ny)] = true;
                stack.Push((nx, ny));
            }
        }
    }
    for (var i = 0; i < t.Length; i++)
        if (t[i] != Ocean && !keep[i]) { t[i] = Ocean; owner[i] = 0; }
}

void Ridge(int y, params (int Left, int Right)[] rows)
{
    foreach (var (left, right) in rows)
    {
        for (var x = left; x <= right; x++)
        {
            if (owner[Idx(x, y)] == 0) throw new InvalidOperationException($"Mountain outside island at {x},{y}");
            t[Idx(x, y)] = Rock;
        }
        y++;
    }
}

// Replaces the outline of the mountain at a tile and keeps everything around it.
void WorkFaces((int X, int Y) at, params (int Y, int Left, int Right)[] rows)
{
    var island = owner[Idx(at.X, at.Y)];
    var stack = new Stack<(int X, int Y)>([at]);
    while (stack.TryPop(out var p))
    {
        if (t[Idx(p.X, p.Y)] != Rock) continue;
        t[Idx(p.X, p.Y)] = ground[Idx(p.X, p.Y)];
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) stack.Push((p.X + dx, p.Y + dy));
    }
    foreach (var (y, left, right) in rows)
        for (var x = left; x <= right; x++)
        {
            if (owner[Idx(x, y)] != island || t[Idx(x, y)] is not (Grass or Forest)) throw new InvalidOperationException($"Mountain cannot stand at {x},{y}");
            t[Idx(x, y)] = Rock;
        }
}

void Paint(IslandSpec s)
{
    var rng = new Rng(s.Seed);
    var amps = new double[7];
    var phases = new double[7];
    for (var k = 2; k <= 6; k++)
    {
        amps[k] = rng.NextDouble() * 0.16 / (k - 1);
        phases[k] = rng.NextDouble() * Math.PI * 2;
    }
    var noise = new ValueNoise(s.Seed * 7 + 1, 6);
    var reach = (int)Math.Ceiling(s.Radius * 1.5) + 2;
    var hx = s.Cx + Math.Cos(s.HarbourAngle) * s.Radius * 0.75;
    var hy = s.Cy + Math.Sin(s.HarbourAngle) * s.Radius * 0.75;

    for (var y = (int)s.Cy - reach; y <= s.Cy + reach; y++)
    for (var x = (int)s.Cx - reach; x <= s.Cx + reach; x++)
    {
        if (!In(x, y)) continue;
        var dx = x - s.Cx;
        var dy = y - s.Cy;
        var d = Math.Sqrt(dx * dx + dy * dy);
        var theta = Math.Atan2(dy, dx);
        var r = s.Radius;
        for (var k = 2; k <= 6; k++) r += s.Radius * amps[k] * Math.Sin(k * theta + phases[k]);
        if (d >= r) continue;

        var i = Idx(x, y);
        owner[i] = s.Number;
        var distHarbour = Math.Sqrt((x - hx) * (x - hx) + (y - hy) * (y - hy));
        var c = Grass;
        if (s.ForestShare > 0 && distHarbour > 9 && noise.At(x, y) < s.ForestShare) c = Forest;
        t[i] = c;
    }
}

bool NearIsland(int x, int y, int dist)
{
    for (var dy = -dist; dy <= dist; dy++)
    for (var dx = -dist; dx <= dist; dx++)
        if (In(x + dx, y + dy) && owner[Idx(x + dx, y + dy)] > 0) return true;
    return false;
}

bool NearLand(int x, int y, int dist)
{
    for (var dy = -dist; dy <= dist; dy++)
    for (var dx = -dist; dx <= dist; dx++)
    {
        if (dx * dx + dy * dy > dist * dist) continue;
        var nx = x + dx;
        var ny = y + dy;
        if (In(nx, ny) && t[Idx(nx, ny)] != Ocean && t[Idx(nx, ny)] != Shallow) return true;
    }
    return false;
}

(int X, int Y) FirstWaterFrom(int x, int y, int dx, int dy, int extra)
{
    while (In(x, y) && t[Idx(x, y)] != Ocean && t[Idx(x, y)] != Shallow) { x += dx; y += dy; }
    return (x + dx * extra, y + dy * extra);
}

static Dictionary<string, int> Pos(int x, int y) => new() { ["x"] = x, ["y"] = y };

static Dictionary<string, object> Island(string id, string name, int ax, int ay, string role, bool settleable,
    string[] fertilities, (string Id, double Richness)[] resources, params (int X, int Y)[] iron) => new()
{
    ["id"] = id,
    ["name"] = name,
    ["anchor"] = Pos(ax, ay),
    ["role"] = role,
    ["settleable"] = settleable,
    ["fertilities"] = fertilities,
    ["ironDeposits"] = iron.Select(p => Pos(p.X, p.Y)).ToArray(),
    ["resources"] = resources.Select(r => new Dictionary<string, object> { ["id"] = r.Id, ["richness"] = r.Richness }).ToArray(),
};

record IslandSpec(int Number, string Id, string Name, double Cx, double Cy, double Radius, ulong Seed, double ForestShare, double HarbourAngle);

sealed class Rng(ulong seed)
{
    private ulong _s = seed * 0x9E3779B97F4A7C15UL + 1;

    public ulong Next()
    {
        _s ^= _s << 13;
        _s ^= _s >> 7;
        _s ^= _s << 17;
        return _s;
    }

    public double NextDouble() => (Next() >> 11) * (1.0 / (1UL << 53));
}

/// <summary>Smooth lattice value noise in [0,1).</summary>
sealed class ValueNoise
{
    private readonly double[] _grid;
    private readonly int _cell;
    private const int N = 64;

    public ValueNoise(ulong seed, int cell)
    {
        _cell = cell;
        var rng = new Rng(seed);
        _grid = new double[N * N];
        for (var i = 0; i < _grid.Length; i++) _grid[i] = rng.NextDouble();
    }

    private double G(int x, int y) => _grid[((y % N + N) % N) * N + ((x % N + N) % N)];

    public double At(int x, int y)
    {
        var fx = (double)x / _cell;
        var fy = (double)y / _cell;
        var x0 = (int)Math.Floor(fx);
        var y0 = (int)Math.Floor(fy);
        var tx = Smooth(fx - x0);
        var ty = Smooth(fy - y0);
        var a = Lerp(G(x0, y0), G(x0 + 1, y0), tx);
        var b = Lerp(G(x0, y0 + 1), G(x0 + 1, y0 + 1), tx);
        return Lerp(a, b, ty);
    }

    private static double Smooth(double v) => v * v * (3 - 2 * v);
    private static double Lerp(double a, double b, double v) => a + (b - a) * v;
}

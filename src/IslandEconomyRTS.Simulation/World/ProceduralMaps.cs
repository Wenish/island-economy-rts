using System.Globalization;
using System.Text;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Deterministic, code-generated maps that are not part of the embedded content (benchmarks, the
/// Performance Sandbox). Ids are self-describing, so saves of such matches load again without extra files.
/// <para><c>proc_perf_N</c> (N = 1..16): an N×N grid of identical square islands. Each island is
/// <see cref="IslandLand"/> tiles of grass with a one-tile beach ring, a forest strip along its south edge, all
/// fertilities and forest/fish/rock resources, an iron ridge (the first island's second ridge holds the map's only gold); islands are <see cref="IslandPitch"/> tiles apart. Start positions on
/// the west side of the first islands, one neutral trader east of island (0,0).</para>
/// <para><c>proc_isles_g5_&lt;fair|rand&gt;_&lt;ns|rc|fc&gt;_&lt;players&gt;_&lt;seed&gt;_&lt;islands&gt;_&lt;min&gt;&lt;max&gt;[j]</c>: DD-016–DD-019
/// generated archipelago for 1–10 players with the DD-039 climate mode, island shape archetypes, Anno-like size classes (smallest/largest class
/// letters t/s/m/l/h, <c>j</c> = shared start on huge mainlands), the island count (<c>a</c> = auto or 6–80) setting
/// the map size, rivers (mountain, round lake or coast-to-coast sources), see
/// <see cref="IslesMapId(in IslesMapSpec)"/> and ProceduralIsles.cs.</para></summary>
public static partial class ProceduralMaps
{
    public const string PerfPrefix = "proc_perf_";
    public const int IslandLand = 24;
    public const int IslandPitch = 34;
    public const int Margin = 6;
    public const int MaxPerfIslandsPerSide = 16;

    public static bool IsProcedural(string id) => id.StartsWith("proc_", StringComparison.Ordinal);

    public static string PerfMapId(int islandsPerSide) => PerfPrefix + islandsPerSide.ToString(CultureInfo.InvariantCulture);

    /// <summary>Top-left tile of island (i, j) including its beach ring.</summary>
    public static TilePos PerfIslandCorner(int i, int j) => new(Margin + i * IslandPitch, Margin + j * IslandPitch);

    public static string PerfIslandId(int i, int j) => $"isle_{i}_{j}";

    /// <summary>Generates the map for a procedural id (<c>proc_perf_N</c> or <see cref="IslesMapId(in IslesMapSpec)"/>), null if the
    /// id is unknown or malformed.</summary>
    public static MapDefinition? TryCreate(string id)
    {
        if (id.StartsWith(IslesPrefix, StringComparison.Ordinal)) return TryCreateIsles(id);
        if (!id.StartsWith(PerfPrefix, StringComparison.Ordinal)) return null;
        if (!int.TryParse(id.AsSpan(PerfPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        if (n < 1 || n > MaxPerfIslandsPerSide) return null;
        return CreatePerf(n);
    }

    private static MapDefinition CreatePerf(int n)
    {
        var size = 2 * Margin + n * IslandPitch;
        var grid = new char[size, size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
            grid[x, y] = '~';

        var islands = new List<IslandDefinition>();
        var full = IslandLand + 2;
        for (var j = 0; j < n; j++)
        for (var i = 0; i < n; i++)
        {
            var c = PerfIslandCorner(i, j);
            // shallow ring around the beach
            for (var y = -1; y <= full; y++)
            for (var x = -1; x <= full; x++)
            {
                var px = c.X + x;
                var py = c.Y + y;
                if (x < 0 || y < 0 || x >= full || y >= full) { grid[px, py] = ':'; continue; }
                var beach = x == 0 || y == 0 || x == full - 1 || y == full - 1;
                grid[px, py] = beach ? '.' : y >= full - 4 ? 'f' : 'g';
            }
            // Two separate ridges leave the central road corridor clear.
            var ore = c.Offset(8, 6);
            var gold = c.Offset(18, 17);
            foreach (var peak in new[] { ore, gold })
            for (var y = -2; y <= 2; y++)
            for (var x = -3; x <= 3; x++)
                if (Math.Abs(x) + Math.Abs(y) <= 3)
                    grid[peak.X + x, peak.Y + y] = 'r';
            islands.Add(new IslandDefinition
            {
                Id = PerfIslandId(i, j),
                Name = $"Isle {i}-{j}",
                Anchor = new TilePos(c.X + 2, c.Y + 2),
                Role = i + j == 0 ? IslandRole.Start : IslandRole.Resource,
                Settleable = true,
                IronDeposits = [ore],
                // One gold deposit on the whole map (rare, DD-044): the second ridge of the first island.
                GoldDeposits = i + j == 0 ? [gold] : [],
                Fertilities = ["grain", .. PlantationCrops],
                Resources = [new IslandResourceDefinition { Id = "forest" }, new IslandResourceDefinition { Id = "fish" }, new IslandResourceDefinition { Id = "rock" }],
            });
        }

        var starts = new List<StartPositionDefinition>();
        var startCount = Math.Min(4, n * n);
        for (var k = 0; k < Math.Max(2, startCount); k++)
        {
            var idx = k % (n * n);
            var (i, j) = (idx % n, idx / n);
            var c = PerfIslandCorner(i, j);
            starts.Add(new StartPositionDefinition
            {
                Index = k,
                ShipSpawn = new TilePos(c.X - 3, c.Y + 2 + 4 * (k / (n * n))),
                ShipRotationDegrees = 0,
                HomeIslandId = PerfIslandId(i, j),
            });
        }

        var rows = new List<string>(size);
        var sb = new StringBuilder(size);
        for (var y = 0; y < size; y++)
        {
            sb.Clear();
            for (var x = 0; x < size; x++) sb.Append(grid[x, y]);
            rows.Add(sb.ToString());
        }

        var c0 = PerfIslandCorner(0, 0);
        return new MapDefinition
        {
            Id = PerfMapId(n),
            Name = $"Performance grid {n}x{n}",
            Width = size,
            Height = size,
            Legend = new Dictionary<string, TerrainType>
            {
                ["~"] = TerrainType.Ocean,
                [":"] = TerrainType.ShallowWater,
                ["."] = TerrainType.Beach,
                ["g"] = TerrainType.Grass,
                ["f"] = TerrainType.Forest,
                ["r"] = TerrainType.Rock,
            },
            Islands = islands,
            StartPositions = starts,
            Traders = [new TraderPlacementDefinition { TraderId = "neutral_trader", Dock = new TilePos(c0.X + full + 3, c0.Y + full / 2) }],
            Rows = rows,
        };
    }
}

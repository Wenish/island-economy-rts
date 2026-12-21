using System.Diagnostics;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-070 WP-1: sea zones (docs/design/PirateRevier.md, "Seezonen").</summary>
[Collection(TimingCollection.Name)]
public class SeaZonesTests(ITestOutputHelper output)
{
    private const string MidMap = "proc_isles_g5_rand_ns_2_5_a_tl";
    private const string BigMap = "proc_isles_g5_rand_ns_10_1_80_lh";

    private static TileMap Small(params string[] rows)
    {
        var islands = new List<IslandDefinition>();
        for (var y = 0; y < rows.Length; y++)
        for (var x = 0; x < rows[y].Length; x++)
        {
            if (!char.IsDigit(rows[y][x])) continue;
            var id = $"i{rows[y][x]}";
            if (islands.Any(i => i.Id == id)) continue;
            islands.Add(new IslandDefinition
            {
                Id = id, Name = id, Anchor = new TilePos(x, y), Role = IslandRole.Neutral, Settleable = true, Fertilities = [], Resources = [],
            });
        }
        islands.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        var legend = new Dictionary<string, TerrainType> { ["."] = TerrainType.Ocean, ["L"] = TerrainType.Grass };
        for (var c = '0'; c <= '9'; c++) legend[c.ToString()] = TerrainType.Grass;
        return TileMap.FromDefinition(new MapDefinition
        {
            Id = "seazones_test", Name = "t", Width = rows[0].Length, Height = rows.Length, Legend = legend, Islands = islands,
            StartPositions = [], Traders = [], Rows = rows,
        });
    }

    /// <summary>Reference: per island an independent BFS (8 neighbours over navigable water from its tiles).</summary>
    private static void AssertMatchesReference(TileMap map, SeaZones zones)
    {
        var n = map.TileCount;
        var best = new int[n];
        var bestIsland = new int[n];
        Array.Fill(best, int.MaxValue);
        Array.Fill(bestIsland, -1);
        var dist = new int[n];
        var queue = new Queue<int>();
        for (var island = 0; island < map.Islands.Count; island++)
        {
            Array.Fill(dist, -1);
            foreach (var t in map.IslandTileIndices(island))
            {
                dist[t] = 0;
                queue.Enqueue(t);
            }
            while (queue.TryDequeue(out var i))
            {
                if (dist[i] >= zones.MaxDistance) continue;
                var p = map.PosOf(i);
                foreach (var d in TilePos.AllNeighbours)
                {
                    var q = p.Offset(d.X, d.Y);
                    if (!map.IsNavigable(q.X, q.Y) || dist[map.Index(q)] >= 0) continue;
                    dist[map.Index(q)] = dist[i] + 1;
                    queue.Enqueue(map.Index(q));
                }
            }
            for (var i = 0; i < n; i++)
            {
                if (dist[i] <= 0 || dist[i] >= best[i]) continue;
                best[i] = dist[i];
                bestIsland[i] = island;
            }
        }
        for (var i = 0; i < n; i++)
        {
            var island = map.GetIslandIndex(i);
            if (island >= 0)
            {
                Assert.Equal((island, 0), (zones.ZoneAt(i), zones.DistanceAt(i)));
                continue;
            }
            var expected = bestIsland[i] >= 0 ? (bestIsland[i], best[i]) : (-1, -1);
            Assert.True(expected == (zones.ZoneAt(i), zones.DistanceAt(i)), $"tile {map.PosOf(i)}: expected {expected}, got ({zones.ZoneAt(i)}, {zones.DistanceAt(i)})");
        }
    }

    [Fact]
    public void Every_water_tile_within_reach_belongs_to_the_nearest_island_ties_to_the_lower_index()
    {
        var map = Small(
            "..........",
            ".0......1.",
            "..........",
            "..........",
            ".....2....",
            "..........");
        var zones = new SeaZones(map, 30);
        AssertMatchesReference(map, zones);
        Assert.Equal((0, 3), (zones.ZoneAt(new TilePos(4, 1)), zones.DistanceAt(new TilePos(4, 1)))); // 3 steps to 0 and 2
        Assert.Equal((1, 3), (zones.ZoneAt(new TilePos(5, 1)), zones.DistanceAt(new TilePos(5, 1)))); // 3 steps to 1 and 2
        Assert.Equal((2, 2), (zones.ZoneAt(new TilePos(4, 2)), zones.DistanceAt(new TilePos(4, 2))));
        Assert.Equal([1, 2], zones.Neighbours(0).ToArray());
        Assert.Equal([0, 2], zones.Neighbours(1).ToArray());
        Assert.Equal((1.5, 1.5), zones.IslandCentre(0));
    }

    [Fact]
    public void Water_beyond_the_max_distance_is_open_sea_and_separates_zones()
    {
        var map = Small(
            "............",
            ".0........1.",
            "............");
        var zones = new SeaZones(map, 3);
        AssertMatchesReference(map, zones);
        Assert.Equal(-1, zones.ZoneAt(new TilePos(5, 1)));
        Assert.Equal(-1, zones.DistanceAt(new TilePos(5, 1)));
        Assert.Equal((0, 3), (zones.ZoneAt(new TilePos(4, 1)), zones.DistanceAt(new TilePos(4, 1))));
        Assert.True(zones.Neighbours(0).IsEmpty);
        Assert.Equal(-1, zones.ZoneAt(new TilePos(-1, 0)));
    }

    [Fact]
    public void Generated_map_zones_match_the_reference_and_lists_are_consistent()
    {
        var map = TestUtil.Content.GetTileMap(MidMap);
        var zones = SeaZones.For(map);
        Assert.Same(zones, SeaZones.For(map));
        Assert.Equal(SeaZones.DefaultMaxDistance, zones.MaxDistance);
        AssertMatchesReference(map, zones);

        var touching = new HashSet<(int, int)>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            var a = zones.ZoneAt(new TilePos(x, y));
            foreach (var (nx, ny) in new[] { (x + 1, y), (x, y + 1) })
            {
                var b = zones.ZoneAt(new TilePos(nx, ny));
                if (a >= 0 && b >= 0 && a != b) touching.Add((Math.Min(a, b), Math.Max(a, b)));
            }
        }
        var total = 0;
        for (var i = 0; i < zones.IslandCount; i++)
        {
            var neighbours = zones.Neighbours(i).ToArray();
            Assert.Equal(neighbours.Order(), neighbours);
            Assert.Equal(touching.Where(t => t.Item1 == i || t.Item2 == i).Select(t => t.Item1 == i ? t.Item2 : t.Item1).Order(), neighbours);
            var water = zones.WaterTiles(i).ToArray();
            Assert.Equal(water.Length, zones.WaterTileCount(i));
            Assert.Equal(water.Order(), water);
            Assert.All(water, t => Assert.True(map.IsNavigable(t % map.Width, t / map.Width) && zones.ZoneAt(t) == i));
            total += water.Length;
        }
        Assert.Equal(Enumerable.Range(0, map.TileCount).Count(t => zones.DistanceAt(t) > 0), total);
        Assert.Contains(Enumerable.Range(0, zones.IslandCount), i => zones.Neighbours(i).Length > 0);
    }

    [Fact]
    public void Zones_are_identical_for_the_same_map()
    {
        var def = TestUtil.Content.GetTileMap(MidMap).Definition;
        var a = new SeaZones(TileMap.FromDefinition(def), 30);
        var b = new SeaZones(TileMap.FromDefinition(def), 30);
        var map = TestUtil.Content.GetTileMap(MidMap);
        for (var i = 0; i < map.TileCount; i++) Assert.Equal((a.ZoneAt(i), a.DistanceAt(i)), (b.ZoneAt(i), b.DistanceAt(i)));
        for (var k = 0; k < a.IslandCount; k++)
        {
            Assert.Equal(a.Neighbours(k).ToArray(), b.Neighbours(k).ToArray());
            Assert.Equal(a.WaterTiles(k).ToArray(), b.WaterTiles(k).ToArray());
            Assert.Equal(a.IslandCentre(k), b.IslandCentre(k));
        }
    }

    [Fact]
    public void Computing_zones_on_a_1000_map_stays_within_100_ms()
    {
        var map = TestUtil.Content.GetTileMap(BigMap);
        Assert.Equal(1000, map.Width);
        _ = map.IslandTileIndices(0);
        var best = double.MaxValue;
        // Best of several runs: the full suite runs test classes in parallel, which slows single runs down.
        for (var run = 0; run < 8; run++)
        {
            var watch = Stopwatch.StartNew();
            _ = new SeaZones(map, SeaZones.DefaultMaxDistance);
            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
        }
        output.WriteLine($"sea zones on {map.Width}x{map.Height}, {map.Islands.Count} islands: {best:0.0} ms");
#if DEBUG
        const double budget = 250; // unoptimized JIT: about 2.5x the Release time (measured 75 vs 30 ms locally)
#else
        const double budget = 100;
#endif
        Assert.True(best < budget, $"sea zones took {best:0.0} ms");
    }
}

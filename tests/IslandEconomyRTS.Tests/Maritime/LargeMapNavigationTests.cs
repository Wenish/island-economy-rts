using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-019 WP-4: navigation cost bounds on a 1000×1000 generated map (weighted A* for long searches,
/// per-tick request distance budget).</summary>
public class LargeMapNavigationTests
{
    private const string BigMap = "proc_isles_g5_rand_ns_10_1_80_lh";

    private static (TilePos A, TilePos B) FarthestSpawns(TileMap map)
    {
        var spawns = map.Definition.StartPositions.Select(p => p.ShipSpawn).ToList();
        var best = (spawns[0], spawns[1]);
        var bestCost = -1;
        for (var a = 0; a < spawns.Count; a++)
        for (var b = a + 1; b < spawns.Count; b++)
        {
            var c = WaterNavigation.RequestCost(spawns[a], spawns[b]);
            if (c > bestCost) { bestCost = c; best = (spawns[a], spawns[b]); }
        }
        return best;
    }

    [Fact]
    public void Request_cost_is_the_chebyshev_distance()
    {
        Assert.Equal(7, WaterNavigation.RequestCost(new TilePos(3, 4), new TilePos(10, 1)));
        Assert.Equal(0, WaterNavigation.RequestCost(new TilePos(5, 5), new TilePos(5, 5)));
    }

    [Fact]
    public void Long_crossing_is_valid_deterministic_and_bounded()
    {
        var map = TestUtil.Content.GetTileMap(BigMap);
        Assert.Equal(1000, map.Width);
        var (a, b) = FarthestSpawns(map);
        Assert.True(WaterNavigation.RequestCost(a, b) > WaterNavigation.LongPathTiles);
        var nav = new WaterNavigation(map);
        var path = nav.FindPath(a, b);
        Assert.NotEmpty(path);
        Assert.Equal(a, path[0]);
        Assert.Equal(b, path[^1]);
        Assert.All(path, p => Assert.True(nav.IsNavigable(p)));
        // Weighted search: well below the ~82k expansions of the optimal search on this map.
        Assert.InRange(nav.Stats.ExpansionsTotal, 1, 40_000);
        Assert.Equal(path, new WaterNavigation(map).FindPath(a, b));
        Assert.Equal(path, nav.FindPath(a, b));
    }

    [Fact]
    public void Long_requests_are_spread_over_ticks_by_the_distance_budget()
    {
        var config = MatchConfigs.Singleplayer("P", aiCount: 0).Calm();
        config.MapId = BigMap;
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var (a, b) = FarthestSpawns(sim.Map);
        var cost = WaterNavigation.RequestCost(a, b);
        Assert.True(2 * cost > WaterNavigation.RequestDistancePerTick, $"crossing {cost} tiles");
        var ids = new List<int>();
        for (var i = 0; i < 3; i++) ids.Add(Sea.Spawn(sim, 1, a.X + 0.5, a.Y + 0.5).Id);
        Sea.Ok(sim, 1, new MoveShipCommand(ids, b.X + 0.5, b.Y + 0.5));
        sim.Tick();
        var stats = WaterNavigation.For(sim).Stats;
        Assert.Equal(1, stats.RequestsLastTick);
        Assert.True(stats.PendingRequests >= 2);
        for (var t = 0; t < 4; t++) sim.Tick();
        Assert.All(ids, id => Assert.NotEmpty(sim.State.Ships[id].Path));
    }
}

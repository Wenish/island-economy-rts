using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-015: AI and scenario layouts keep the beach for coastal buildings and use Kai tiles there.</summary>
public class CoastLayoutTests
{
    /// <summary>No non-coastal building covers a beach tile and every road tile on beach is a Kai.</summary>
    private static void AssertCoastRules(GameSimulation sim)
    {
        var map = sim.Map;
        foreach (var b in sim.State.Buildings.Values)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            if (def.RequiresCoast) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                Assert.True(map.GetTerrain(b.Origin.Offset(x, y)) != TerrainType.Beach, $"{b.DefId} {b.Id} at {b.Origin} covers beach");
        }
        foreach (var road in sim.State.Roads.Values)
        {
            var beach = map.GetTerrain(road.Tile) == TerrainType.Beach;
            Assert.True(beach == (road.Kind == RoadKind.Quay), $"{road.Kind} at {road.Tile} on {map.GetTerrain(road.Tile)}");
        }
    }

    [Fact]
    public void Ai_settlements_keep_the_beach_for_coastal_buildings_and_quays()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(2, seed: 3).Calm());
        for (var m = 0; m < 15; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            sim.DrainEvents();
        }
        Assert.Contains(sim.State.Buildings.Values, b => b.DefId == AiContentIds.Fisherman);
        AssertCoastRules(sim);
    }

    [Fact]
    public void Chains_scenario_keeps_the_beach_for_coastal_buildings_and_quays()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "chains");
        AssertCoastRules(sim);
        sim.RunTicks(SimTime.SecondsToTicks(60));
        AssertCoastRules(sim);
    }

    [Fact]
    public void Planner_routes_over_beach_as_quays_and_skips_quays_it_cannot_pay()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var planner = SettlementPlanner.For(sim);
        var request = new SiteRequest(AiContentIds.Fisherman);

        // Setup code funding the Kai itself: beach part of the route is Kai, the rest road.
        var funded = planner.FindSite(1, s, request, ignoreQuayCost: true);
        Assert.NotNull(funded);
        Assert.True(funded.IsValid);
        Assert.All(funded.Quays, t => Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(t)));
        Assert.All(funded.Roads, t => Assert.NotEqual(TerrainType.Beach, sim.Map.GetTerrain(t)));

        // Without bricks no plan may need a Kai.
        s.Inventory["bricks"] = 0;
        var plan = planner.FindSite(1, s, request);
        Assert.NotNull(plan);
        if (plan.IsValid) Assert.Empty(plan.Quays);

        // With bricks a Kai route is allowed and fully paid.
        s.Inventory["bricks"] = 50;
        var paid = planner.FindSite(1, s, request);
        Assert.NotNull(paid);
        Assert.True(paid.IsValid);
        Assert.All(paid.Quays, t => Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(t)));
    }

    [Fact]
    public void Reconnecting_a_fisherman_on_a_wide_beach_uses_quays()
    {
        // (58,34): outer tile of a two-tile beach band, every land neighbour is beach.
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var hut = ConstructionRules.CreateBuilding(sim, sim.Content.GetBuilding(AiContentIds.Fisherman), 1, s.Id, new TilePos(58, 34), 0);
        Sites.CompleteAll(sim);
        sim.Tick();
        Assert.False(hut.IsRoadConnected);

        var route = SettlementPlanner.For(sim).RoadToBuilding(1, s, hut);
        Assert.NotNull(route);
        var (roads, quays, _) = route.Value;
        Assert.NotEmpty(quays);
        Assert.All(quays, t => Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(t)));
        Assert.All(roads, t => Assert.NotEqual(TerrainType.Beach, sim.Map.GetTerrain(t)));

        s.Inventory["bricks"] = 2 * quays.Count;
        if (roads.Count > 0) Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(roads)).Success);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(quays, RoadKind.Quay)).Success);
        sim.Tick();
        Assert.True(hut.IsRoadConnected);
    }
}

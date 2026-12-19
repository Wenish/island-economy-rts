using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.World;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-016: the planner, the AI and the scenario builder cross rivers with bridges (on the
/// <see cref="Rivers"/> fixture map).</summary>
public class RiverLayoutTests
{
    /// <summary>Building site south of the south river, inside the territory of the Trading Post at <see cref="Sites.TradingPost"/>.</summary>
    private static readonly TilePos SouthSite = new(54, 50);

    /// <summary>No building covers a river tile and every road tile on a river is a bridge (and vice versa).</summary>
    private static void AssertRiverRules(GameSimulation sim)
    {
        var map = sim.Map;
        foreach (var b in sim.State.Buildings.Values)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                Assert.False(TerrainInfo.IsRiver(map.GetTerrain(b.Origin.Offset(x, y))), $"{b.DefId} {b.Id} at {b.Origin} covers a river");
        }
        foreach (var road in sim.State.Roads.Values)
        {
            var river = TerrainInfo.IsRiver(map.GetTerrain(road.Tile));
            Assert.True(river == (road.Kind == RoadKind.Bridge), $"{road.Kind} at {road.Tile} on {map.GetTerrain(road.Tile)}");
        }
    }

    /// <summary>Fills the territory north of the south river with residences except the corridor x=56 west of the
    /// Trading Post, so the only free building land left lies south of the river.</summary>
    private static void FillNorth(GameSimulation sim, SettlementState s)
    {
        var def = sim.Content.GetBuilding(AiContentIds.PioneerResidence);
        bool Free(int x, int y)
        {
            if (x == 56 || y >= Rivers.SouthRow || !sim.Map.InBounds(x, y)) return false;
            var idx = sim.Map.Index(x, y);
            return sim.State.TerritorySettlement[idx] == s.Id && sim.Grid.IsFree(idx) && TerrainInfo.IsBuildable(sim.Map.GetTerrain(idx));
        }
        for (var y = 0; y < Rivers.SouthRow; y++)
        for (var x = 0; x < sim.Map.Width; x++)
            if (Free(x, y) && Free(x + 1, y) && Free(x, y + 1) && Free(x + 1, y + 1))
                ConstructionRules.CreateBuilding(sim, def, 1, s.Id, new TilePos(x, y), 0);
    }

    private static void AssertSplit(GameSimulation sim, List<TilePos> roads, List<TilePos> bridges)
    {
        Assert.All(bridges, t => Assert.True(TerrainInfo.IsRiver(sim.Map.GetTerrain(t)), $"bridge at {t} not on river"));
        Assert.All(roads, t => Assert.False(TerrainInfo.IsRiver(sim.Map.GetTerrain(t)), $"road at {t} on river"));
    }

    [Fact]
    public void Reconnecting_a_building_across_the_river_uses_a_bridge()
    {
        var sim = Rivers.Founded();
        var s = Sites.Settlement(sim);
        var house = ConstructionRules.CreateBuilding(sim, sim.Content.GetBuilding(AiContentIds.PioneerResidence), 1, s.Id, SouthSite, 0);
        Sites.CompleteAll(sim);
        sim.Tick();
        Assert.False(house.IsRoadConnected);

        var route = SettlementPlanner.For(sim).RoadToBuilding(1, s, house);
        Assert.NotNull(route);
        var (roads, quays, bridges) = route.Value;
        Assert.Single(bridges);
        Assert.Empty(quays);
        AssertSplit(sim, roads, bridges);

        if (roads.Count > 0) Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(roads)).Success);
        var r = sim.ExecuteNow(1, new PlaceRoadCommand(bridges, RoadKind.Bridge));
        Assert.True(r.Success, r.ToString());
        sim.Tick();
        Assert.True(house.IsRoadConnected);
        AssertRiverRules(sim);
    }

    [Fact]
    public void Planner_routes_across_the_river_with_a_bridge_and_skips_bridges_it_cannot_pay()
    {
        var sim = Rivers.Founded();
        var s = Sites.Settlement(sim);
        var planner = SettlementPlanner.For(sim);
        FillNorth(sim, s);
        var request = new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, SouthSite);

        // With wood the best site south of the river is reached over a bridge.
        s.Inventory["wood"] = 50;
        var paid = planner.FindSite(1, s, request);
        Assert.NotNull(paid);
        Assert.True(paid.IsValid);
        Assert.NotEmpty(paid.Bridges);
        AssertSplit(sim, paid.Roads, paid.Bridges);

        // Wood for the building only (none left for the bridge): no plan may need a bridge.
        var houseWood = sim.Content.GetBuilding(AiContentIds.PioneerResidence).BuildCost.Goods
            .Where(g => g.Resource == "wood").Sum(g => g.Amount);
        s.Inventory["wood"] = houseWood;
        var plan = planner.FindSite(1, s, request);
        Assert.NotNull(plan);
        if (plan.IsValid) Assert.Empty(plan.Bridges);

        // Setup code funding the bridge itself still gets the bridge route.
        var funded = planner.FindSite(1, s, request, ignoreQuayCost: true);
        Assert.NotNull(funded);
        Assert.True(funded.IsValid);
        Assert.Equal(paid.Origin, funded.Origin);
        Assert.Equal(paid.Bridges, funded.Bridges);
    }

    [Fact]
    public void Planner_bridge_plan_places_and_connects_through_commands()
    {
        var sim = Rivers.Founded();
        var s = Sites.Settlement(sim);
        FillNorth(sim, s);
        s.Inventory["wood"] = 50;
        var plan = SettlementPlanner.For(sim).FindSite(1, s, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, SouthSite));
        Assert.NotNull(plan);
        Assert.NotEmpty(plan.Bridges);
        if (plan.Roads.Count > 0) Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(plan.Roads)).Success);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(plan.Bridges, RoadKind.Bridge)).Success);
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand(plan.BuildingId, plan.Origin, plan.Rotation));
        Assert.True(r.Success, r.ToString());
        Sites.CompleteAll(sim);
        sim.Tick();
        var house = sim.State.Buildings.Values.Last();
        Assert.True(house.IsRoadConnected);
        AssertRiverRules(sim);
    }

    [Fact]
    public void Scenario_builder_funds_and_places_bridges()
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.DevMode = true;
        var sim = GameSimulation.CreateNew(Rivers.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        var s = Sites.Settlement(sim);
        FillNorth(sim, s);
        s.Inventory.Remove("wood");
        var b = new ScenarioBuilder(sim);
        var house = b.Place(1, s, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, SouthSite));
        Assert.NotNull(house);
        Assert.True(house.Origin.Y > Rivers.SouthRow);
        Assert.Contains(sim.State.Roads.Values, r => r.Kind == RoadKind.Bridge);
        Sites.CompleteAll(sim);
        sim.Tick();
        Assert.True(house.IsRoadConnected);
        AssertRiverRules(sim);
    }

    [Fact]
    public void Ai_on_the_river_map_bridges_the_river_without_rejected_commands()
    {
        // AI 1 develops a home on west_isle's east coast (the test site, DD-021: left to itself the AI now founds on
        // the north coast and grows around the river's spring); once its territory grows over the west river it has
        // to bridge it.
        var sim = MatchFactory.Create(Rivers.Content, MatchConfigs.AiOnly(2, seed: 3).Calm());
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        new ScenarioBuilder(sim).AdoptAiSettlements(1, Sites.Settlement(sim));
        var rejected = 0;
        var minutes = 0;
        while (minutes < 40 && (minutes < 15 || !sim.State.Roads.Values.Any(r => r.Kind == RoadKind.Bridge)))
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            rejected += sim.DrainEvents().Count(e => e.Type == SimEventType.CommandRejected);
            minutes++;
            AssertRiverRules(sim);
        }
        Assert.Equal(0, rejected);
        foreach (var ai in sim.State.AiStates.Values) Assert.Equal(0, ai.CommandsRejected);
        Assert.Contains(sim.State.Roads.Values, r => r.Kind == RoadKind.Bridge && r.OwnerId == 1);
    }
}

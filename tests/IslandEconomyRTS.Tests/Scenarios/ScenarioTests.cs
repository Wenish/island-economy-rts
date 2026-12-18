using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

public class ScenarioTests(ITestOutputHelper output)
{
    public static TheoryData<int> Numbers => new() { 1, 2, 3, 4, 5, 6, 7, 8, 9 };

    private static ScenarioOptions Small => new() { PerfBuildings = 150, PerfShips = 4, PerfRoutes = 2, WarmupSeconds = 20 };

    [Theory]
    [MemberData(nameof(Numbers))]
    public void Scenario_builds_and_runs_60_seconds(int number)
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, number.ToString(), Small);
        Assert.True(sim.State.Match.DevMode);
        Assert.Equal(ScenarioCatalog.Find(number.ToString())!.Id, sim.State.Match.ScenarioId);
        sim.RunTicks(SimTime.SecondsToTicks(60));
        var events = sim.DrainEvents();
        output.WriteLine($"scenario {number}: buildings {sim.State.Buildings.Count}, settlements {sim.State.Settlements.Count}, ships {sim.State.Ships.Count}, routes {sim.State.TradeRoutes.Count}, carts {sim.State.Carts.Count}, treasury {sim.State.Players[1].Treasury}");
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);
        Assert.Equal(sim.State.Tick, SimTime.SecondsToTicks(60) + (number == 8 ? SimTime.SecondsToTicks(20) : 0));
    }

    /// <summary>DD-033: goods reach residences only through a Marketplace, so the developed scenarios must start with
    /// every residence covered (otherwise their houses starve although the Trading Post holds food).</summary>
    [Theory]
    [InlineData("economy")]
    [InlineData("population")]
    [InlineData("maritime")]
    [InlineData("finance")]
    [InlineData("save_resume")]
    [InlineData("chains")]
    public void Developed_scenarios_cover_every_residence_with_a_marketplace(string id)
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, id, Small);
        var residences = sim.State.Buildings.Values
            .Where(b => b.Residence is not null && b.Construction == ConstructionState.Completed).ToList();
        Assert.NotEmpty(residences);
        Assert.All(residences, b => Assert.True(IslandEconomyRTS.Simulation.Systems.PopulationRules.IsGoodsSupplied(sim, b),
            $"{id}: residence {b.Id} of player {b.OwnerId} at {b.Origin} not covered by a Marketplace"));
    }

    [Fact]
    public void Catalog_lists_nine_scenarios_findable_by_number_or_id()
    {
        Assert.Equal(Enumerable.Range(1, 9), ScenarioCatalog.All.Select(s => s.Number));
        Assert.Equal(9, ScenarioCatalog.All.Select(s => s.Id).Distinct().Count());
        Assert.All(ScenarioCatalog.All, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
        Assert.Same(ScenarioCatalog.Find("3"), ScenarioCatalog.Find("POPULATION"));
        Assert.Same(ScenarioCatalog.Find("9"), ScenarioCatalog.Find("chains"));
        Assert.Null(ScenarioCatalog.Find("10"));
        Assert.Null(ScenarioCatalog.Find("nope"));
        Assert.Throws<ArgumentException>(() => ScenarioCatalog.Build(TestUtil.Content, "nope"));
    }

    [Fact]
    public void Economy_and_population_sandboxes_start_with_working_production()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "economy");
        var home = sim.State.Settlements.Values.Single();
        var defs = sim.State.Buildings.Values.Select(b => b.DefId).ToList();
        foreach (var id in new[] { "forester", "fishermans_hut", "marketplace", "pioneer_residence", "sheep_farm", "weaver", "chapel" }) Assert.Contains(id, defs);
        Assert.All(sim.State.Buildings.Values, b => Assert.Equal(ConstructionState.Completed, b.Construction));
        sim.RunTicks(SimTime.SecondsToTicks(90));
        Assert.Contains(sim.State.Buildings.Values, b => b.Status == ProductionStatus.Producing);
        Assert.True(sim.State.Carts.Values.Any(c => c.Activity != CartActivity.Idle) || sim.State.TransportJobs.Count > 0 || home.GetAmount("wool") + home.GetAmount("cloth") > 0);

        var pop = ScenarioCatalog.Build(TestUtil.Content, "population");
        Assert.True(pop.State.Buildings.Values.Count(b => b.Residence?.TierId == "settlers") >= 4);
        Assert.True(pop.State.Buildings.Values.Count(b => b.Residence is not null) >= 16);
    }

    [Fact]
    public void Financial_sandbox_starts_almost_broke_and_can_fall_into_recoverable_debt()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "finance");
        Assert.Equal(150, sim.State.Players[1].Treasury);
        sim.State.Players[1].TaxRates["pioneers"] = TestUtil.Content.Balance.TaxRate.MinPercent;
        sim.RunTicks(SimConstants.TicksPerMinute * 10);
        Assert.True(sim.State.Players[1].Treasury >= TestUtil.Content.Balance.DebtLimit);
    }

    [Fact]
    public void Performance_sandbox_places_requested_counts_on_a_generated_map()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "6", new ScenarioOptions { PerfBuildings = 300, PerfResidences = 200, PerfShips = 6, PerfRoutes = 3 });
        Assert.StartsWith(ProceduralMaps.PerfPrefix, sim.State.MapId);
        var placed = sim.State.Buildings.Values.Count(b => !sim.Content.GetBuilding(b.DefId).IsWarehouse);
        Assert.InRange(placed, 300, 310);
        Assert.Equal(200, sim.State.Buildings.Values.Count(b => b.Residence is not null));
        Assert.Equal(6, sim.State.Ships.Count);
        Assert.Equal(3, sim.State.TradeRoutes.Count);
        Assert.All(sim.State.Buildings.Values, b => Assert.True(b.IsRoadConnected || !sim.Content.GetBuilding(b.DefId).RequiresRoad, $"{b.DefId} {b.Id}"));

        // Saves of generated maps load again (map id is self-describing).
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        loaded.RunTicks(100);
        sim.RunTicks(100);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Procedural_maps_are_valid_and_deterministic()
    {
        foreach (var n in new[] { 1, 3, 10 })
        {
            var def = TestUtil.Content.FindMap(ProceduralMaps.PerfMapId(n))!;
            Assert.Empty(ContentValidator.ValidateMapDefinition(TestUtil.Content, def));
            Assert.Equal(n * n, def.Islands.Count);
            Assert.Same(def, TestUtil.Content.FindMap(ProceduralMaps.PerfMapId(n)));
            Assert.Equal(def.Rows, ProceduralMaps.TryCreate(def.Id)!.Rows);
        }
        Assert.Null(TestUtil.Content.FindMap("proc_perf_0"));
        Assert.Null(TestUtil.Content.FindMap("proc_perf_x"));
        Assert.Null(TestUtil.Content.FindMap("proc_unknown_3"));
    }
}

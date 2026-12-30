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
    public static TheoryData<int> Numbers => new() { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 16, 17 };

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
    [InlineData("disasters")]
    [InlineData("economy2")]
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
    public void Catalog_lists_seventeen_scenarios_findable_by_number_or_id()
    {
        Assert.Equal(Enumerable.Range(1, 17), ScenarioCatalog.All.Select(s => s.Number));
        Assert.Equal(17, ScenarioCatalog.All.Select(s => s.Id).Distinct().Count());
        Assert.Same(ScenarioCatalog.Find("10"), ScenarioCatalog.Find("disasters"));
        Assert.Same(ScenarioCatalog.Find("11"), ScenarioCatalog.Find("economy2"));
        Assert.Same(ScenarioCatalog.Find("12"), ScenarioCatalog.Find("pirates"));
        Assert.All(ScenarioCatalog.All, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
        Assert.Same(ScenarioCatalog.Find("3"), ScenarioCatalog.Find("POPULATION"));
        Assert.Same(ScenarioCatalog.Find("9"), ScenarioCatalog.Find("chains"));
        Assert.Same(ScenarioCatalog.Find("13"), ScenarioCatalog.Find("military"));
        Assert.Same(ScenarioCatalog.Find("14"), ScenarioCatalog.Find("lategame"));
        Assert.Same(ScenarioCatalog.Find("15"), ScenarioCatalog.Find("midgame"));
        Assert.Same(ScenarioCatalog.Find("16"), ScenarioCatalog.Find("battle"));
        Assert.Same(ScenarioCatalog.Find("17"), ScenarioCatalog.Find("sea_battle"));
        Assert.Null(ScenarioCatalog.Find("18"));
        Assert.Null(ScenarioCatalog.Find("nope"));
        Assert.Throws<ArgumentException>(() => ScenarioCatalog.Build(TestUtil.Content, "nope"));
    }

    [Fact]
    public void Economy_sandbox_starts_with_a_working_pioneer_town_and_hunter()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "economy");
        var home = sim.State.Settlements.Values.Single();
        var defs = sim.State.Buildings.Values.Select(b => b.DefId).ToList();
        foreach (var id in new[] { "forester", "fishermans_hut", "hunting_lodge", "marketplace", "pioneer_residence", "sheep_farm", "weaver", "chapel" }) Assert.Contains(id, defs);
        Assert.True(sim.State.Buildings.Values.Count(b => b.Residence is not null) >= 16, "DD-045: 2-resident pioneer houses, at least 16 for a town");
        Assert.All(sim.State.Buildings.Values, b => Assert.Equal(ConstructionState.Completed, b.Construction));
        sim.RunTicks(SimTime.SecondsToTicks(90));
        Assert.Contains(sim.State.Buildings.Values, b => b.DefId == "hunting_lodge" && b.Status == ProductionStatus.Producing);
        Assert.True(sim.State.Carts.Values.Any(c => c.Activity != CartActivity.Idle) || sim.State.TransportJobs.Count > 0 || home.GetAmount("wool") + home.GetAmount("cloth") > 0);
    }

    /// <summary>DD-046/047 showcase: every tier with its services and supply; pioneers upgrade on their own and
    /// exactly one citizen house, out of reach of an entry service, counts down and drops to settlers.</summary>
    [Fact]
    public void Population_sandbox_shows_every_tier_upgrades_and_one_deliberate_downgrade()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "population");
        var residences = sim.State.Buildings.Values.Where(b => b.Residence is not null).ToList();
        foreach (var tier in new[] { "pioneers", "settlers", "citizens", "merchants", "aristocrats" })
            Assert.Contains(residences, b => b.Residence!.TierId == tier);
        var defs = sim.State.Buildings.Values.Select(b => b.DefId).ToHashSet();
        foreach (var id in new[] { "marketplace", "chapel", "tavern", "school", "church", "public_bath", "college", "theatre" }) Assert.Contains(id, defs);
        Assert.Contains(residences, b => b.Residence!.AutoUpgrade && b.Residence.TierId == "pioneers");

        var events = RunMinutes(sim, 6);
        var downgrade = Assert.Single(events, e => e.Type == SimEventType.ResidenceDowngraded);
        Assert.Equal("settler_residence", downgrade.Message);
        Assert.Contains(events, e => e.Type == SimEventType.ResidenceUpgraded);
        Assert.Contains(sim.State.Buildings.Values, b => b.Residence?.TierId == "aristocrats");
        Assert.Equal(4, sim.State.Buildings.Values.Count(b => b.Residence?.TierId == "merchants"));
    }

    /// <summary>Per scenario 5+ game minutes: no rejected commands of the human and no downgrade except the intended
    /// ones (population: the showcase house; save &amp; resume: the citizen house with the running timer).</summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    [InlineData(5, 0)]
    [InlineData(6, 0)]
    [InlineData(7, 0)]
    [InlineData(8, 1)]
    public void Scenario_runs_six_minutes_without_unintended_downgrades(int number, int intendedDowngrades)
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, number.ToString(), Small);
        var events = RunMinutes(sim, 6);
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);
        Assert.Equal(intendedDowngrades, events.Count(e => e.Type == SimEventType.ResidenceDowngraded));
    }

    [Fact]
    public void Exploration_map_offers_iron_near_the_start_gold_and_every_crop_fertility()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "exploration");
        Assert.Empty(sim.State.Settlements);
        var start = sim.Map.Definition.StartPositions.First(p => p.Index == sim.State.Players[1].StartPositionIndex).HomeIslandId!;
        Assert.NotEmpty(sim.Map.IronDeposits(start));
        var settleable = sim.Map.Islands.Where(i => i.Settleable).ToList();
        Assert.Contains(settleable, i => sim.Map.GoldDeposits(i.Id).Count > 0);
        Assert.All(TestUtil.Content.Fertilities, f => Assert.Contains(settleable, i => i.Fertilities.Contains(f.Id)));
    }

    [Fact]
    public void Maritime_colony_distills_alcohol_and_the_route_ships_it_home()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "maritime");
        var home = sim.State.Settlements.Values.OrderBy(s => s.Id).First();
        var colony = sim.State.Settlements.Values.OrderBy(s => s.Id).Last();
        Assert.Contains(sim.State.Buildings.Values, b => b.SettlementId == colony.Id && b.DefId == "sugarcane_plantation");
        Assert.Contains(sim.State.Buildings.Values, b => b.SettlementId == colony.Id && b.DefId == "distillery");
        Assert.True(sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id && b.Residence is not null).Sum(b => b.Residence!.Residents) >= 40);
        var distilled = false;
        var shippedHome = false;
        for (var i = 0; i < 6 * 6; i++)
        {
            sim.RunTicks(SimTime.SecondsToTicks(10));
            distilled |= sim.State.Buildings.Values.Any(b => b.SettlementId == colony.Id && b.DefId == "distillery" && b.Status == ProductionStatus.Producing);
            shippedHome |= home.GetAmount("alcohol") > 0;
        }
        Assert.True(distilled, "colony distillery never produced");
        Assert.True(shippedHome, "no alcohol reached the home island");
    }

    [Fact]
    public void Financial_sandbox_slides_toward_debt_and_tax_sliders_of_both_tiers_decide_recovery()
    {
        int Run(int pioneers, int settlers)
        {
            var sim = ScenarioCatalog.Build(TestUtil.Content, "finance");
            Assert.Equal(150, sim.State.Players[1].Treasury);
            Assert.Contains(sim.State.Buildings.Values, b => b.Residence?.TierId == "settlers");
            sim.State.Players[1].TaxRates["pioneers"] = pioneers;
            sim.State.Players[1].TaxRates["settlers"] = settlers;
            sim.RunTicks(SimConstants.TicksPerMinute * 10);
            Assert.DoesNotContain(sim.DrainEvents(), e => e.Type == SimEventType.ResidenceDowngraded);
            return sim.State.Players[1].Treasury;
        }
        var tax = TestUtil.Content.Balance.TaxRate;
        var standard = Run(tax.DefaultPercent, tax.DefaultPercent);
        Assert.True(standard < 150, $"heavy upkeep: default taxes should lose money ({standard})");
        Assert.True(Run(tax.MaxPercent, tax.MaxPercent) > 150, "raised taxes recover");
        Assert.True(Run(tax.DefaultPercent, tax.MaxPercent) > standard, "settler tax slider matters");
        Assert.True(Run(tax.MaxPercent, tax.DefaultPercent) > standard, "pioneer tax slider matters");
        var broke = Run(tax.MinPercent, tax.MinPercent);
        Assert.True(broke < 0 && broke >= TestUtil.Content.Balance.DebtLimit, $"low taxes fall into recoverable debt ({broke})");
    }

    /// <summary>DD-047: the Save &amp; Resume citizen house is mid-countdown after the warmup; a save then load
    /// continues identically and the house drops on both sides.</summary>
    [Fact]
    public void Save_resume_saves_a_running_downgrade_timer_and_continues_identically()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "save_resume");
        var house = Assert.Single(sim.State.Buildings.Values, b => b.Residence?.TierId == "citizens");
        Assert.True(house.Residence!.UnmetEntryTicks > 0, "downgrade timer not running after the warmup");
        Assert.Contains(sim.State.Ships.Values, s => s.TradeRouteId != 0);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(house.Residence.UnmetEntryTicks, loaded.State.Buildings[house.Id].Residence!.UnmetEntryTicks);
        sim.RunTicks(SimConstants.TicksPerMinute * 4);
        loaded.RunTicks(SimConstants.TicksPerMinute * 4);
        Assert.Equal("settlers", sim.State.Buildings[house.Id].Residence!.TierId);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Skirmish_uses_the_default_settler_target()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "skirmish");
        Assert.Equal(TestUtil.Content.FindVictoryCondition("economic_skirmish")!.DefaultTarget, sim.State.Victory.Target);
        Assert.Equal(140, sim.State.Victory.Target);
    }

    private static List<SimEvent> RunMinutes(GameSimulation sim, int minutes)
    {
        var events = new List<SimEvent>();
        for (var m = 0; m < minutes; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            events.AddRange(sim.DrainEvents());
        }
        return events;
    }

    [Fact]
    public void Performance_sandbox_places_requested_counts_on_a_generated_map()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "6", new ScenarioOptions { PerfBuildings = 300, PerfResidences = 200, PerfShips = 6, PerfRoutes = 3 });
        Assert.StartsWith(ProceduralMaps.PerfPrefix, sim.State.MapId);
        var placed = sim.State.Buildings.Values.Count(b => !sim.Content.GetBuilding(b.DefId).IsWarehouse);
        Assert.InRange(placed, 300, 310);
        Assert.Equal(200, sim.State.Buildings.Values.Count(b => b.Residence is not null));
        Assert.Contains(sim.State.Buildings.Values, b => b.Residence?.TierId == "settlers");
        Assert.Contains(sim.State.Buildings.Values, b => b.Residence?.TierId == "pioneers");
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

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 11 "economy2": the DD-055..064 economy for the local player next to a Medium AI.</summary>
public class AnnoEconomyScenarioTests(ITestOutputHelper output)
{
    [Fact]
    public void Economy2_shows_the_new_systems_and_runs_two_minutes_without_rejections()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "economy2");
        var mine = sim.State.Buildings.Values.Where(b => b.OwnerId == 1).ToList();
        var defs = mine.Select(b => b.DefId).ToHashSet();
        output.WriteLine($"buildings {mine.Count}: {string.Join(", ", defs.Order())}");
        foreach (var id in new[] { "iron_mine", "grain_farm", "water_mill", "bakery", ScenarioCatalog.LargeShipyard, ScenarioCatalog.HarbourOffice, "school", "church" })
            Assert.Contains(id, defs);
        Assert.True(sim.State.Buildings.Values.Where(b => b.OwnerId == 1 && b.Residence is not null).Sum(b => b.Residence!.Residents) >= 500,
            "500 merchants unlock the large shipyard");
        Assert.True(sim.State.Players[1].MonumentUnlocked);

        var ships = sim.State.Ships.Values.Where(s => s.OwnerId == 1).ToList();
        Assert.Contains(ships, s => s.DefId == ScenarioCatalog.LargeShip && s.TradeRouteId != 0);
        Assert.True(ships.Count >= 2);
        Assert.Single(sim.State.MarketCarts.Values, c => c.OwnerId == 1);

        var aiHome = sim.State.Settlements.Values.Single(s => s.OwnerId == 2);
        Assert.Contains(aiHome.TradeOffers, o => o.Mode == TradeOfferMode.Sell);
        Assert.Contains(aiHome.TradeOffers, o => o.Mode == TradeOfferMode.Buy);

        var fast = Enumerable.Range(0, sim.Map.Width * sim.Map.Height).Count(i => sim.Grid.HasRoad(i) && sim.Grid.RoadSpeedPercent(i) > 100);
        Assert.True(fast > 0, "paved or plaza road tiles");
        var soil = SoilMap.For(sim.Map);
        var fields = sim.State.Vegetation.Values.Where(v => v.Kind == VegetationKind.Field).Select(v => soil.IsBrown(v.Tile, sim.Map)).ToList();
        Assert.Contains(true, fields);
        Assert.Contains(false, fields);

        var events = new List<SimEvent>();
        sim.RunTicks(SimTime.SecondsToTicks(120));
        events.AddRange(sim.DrainEvents());
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);

        // DD-056: the nearly exhausted mountain runs dry within a few minutes.
        sim.RunTicks(SimTime.SecondsToTicks(180));
        events.AddRange(sim.DrainEvents());
        Assert.Contains(events, e => e.Type == SimEventType.MineDepleted && e.PlayerId == 1);
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);
    }
}

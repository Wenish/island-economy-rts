using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 15 "midgame": a normal six-player match in the middle, with an economy of the player that
/// carries itself.</summary>
public class MidGameScenarioTests
{
    private static readonly string[] TownGoods = ["food", "cloth", "alcohol", "tobacco_products", "spices", "cocoa"];

    [Fact]
    public void Player_economy_carries_itself_for_twenty_minutes()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "midgame");
        var state = sim.State;
        AssertComplete(sim);
        var residents = Residents(state);
        var coins = state.Players[1].Treasury;
        var home = state.Settlements.Values.First(s => s.OwnerId == 1);

        var arrivals = 0;
        for (var minute = 0; minute < 20; minute++)
        {
            sim.RunTicks(SimTime.SecondsToTicks(60));
            arrivals += sim.DrainEvents().Count(e => e.Type == SimEventType.ShipArrived && e.PlayerId == 1);
            Assert.All(TownGoods, good => Assert.True(home.GetAmount(good) > 0, $"{good} ran out in minute {minute + 1}"));
        }

        Assert.True(arrivals >= 20, $"only {arrivals} arrivals on the trade routes");
        Assert.True(state.Players[1].Treasury > coins + 5000, $"treasury {coins} -> {state.Players[1].Treasury}");
        // A fire or the plague (default settings) may cost a house, a shortage would cost far more.
        Assert.True(Residents(state) >= residents * 0.9, $"residents {residents} -> {Residents(state)}");
    }

    [Fact]
    public void Uses_the_default_match_settings()
    {
        var match = ScenarioCatalog.Build(TestUtil.Content, "midgame").State.Match;
        var defaults = new MatchConfig();
        Assert.StartsWith("proc_isles_", match.MapId);
        Assert.Contains("_rand_", match.MapId);
        Assert.Equal(
            (defaults.StartingConditionsId, defaults.VictoryConditionId, defaults.DisastersEnabled, defaults.PeacefulMode),
            (match.StartingConditionsId, match.VictoryConditionId, match.DisastersEnabled, match.PeacefulMode));
        Assert.Equal((defaults.PirateMode, defaults.PirateReturns, defaults.PirateReturnLimit, defaults.NativeMode),
            (match.PirateMode, match.PirateReturns, match.PirateReturnLimit, match.NativeMode));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void Other_map_seeds_are_complete_too(int seed)
    {
        AssertComplete(ScenarioCatalog.Build(TestUtil.Content, "midgame", new ScenarioOptions { Seed = (ulong)seed }));
    }

    private static int Residents(GameState state) =>
        state.Buildings.Values.Where(b => b.OwnerId == 1).Sum(b => b.Residence?.Residents ?? 0);

    private static void AssertComplete(GameSimulation sim)
    {
        var state = sim.State;
        Assert.Equal(ScenarioCatalog.MidGamePlayers, state.Players.Count);
        Assert.Equal(ScenarioCatalog.MidGamePlayers - 1, state.AiStates.Count);
        Assert.All(state.AiStates.Values, ai => Assert.True(state.Settlements.ContainsKey(ai.HomeSettlementId)));

        var own = state.Settlements.Values.Where(s => s.OwnerId == 1).ToList();
        Assert.Equal(3, own.Select(s => s.IslandId).Distinct().Count());
        var routes = state.TradeRoutes.Values.Where(r => r.OwnerId == 1).ToList();
        Assert.Equal(2, routes.Count);
        Assert.All(routes, r => Assert.Contains(state.Ships.Values, s => s.TradeRouteId == r.Id));

        var defs = state.Buildings.Values.Where(b => b.OwnerId == 1).Select(b => b.DefId).ToHashSet();
        foreach (var id in new[] { "weaver", "butcher", "iron_mine", "tool_smith", "stonemason", "small_shipyard", "tobacco_workshop", "spice_plantation", "cocoa_plantation", "church" })
            Assert.Contains(id, defs);
        foreach (var tier in new[] { "pioneers", "settlers", "citizens", "merchants" })
            Assert.Contains(state.Buildings.Values, b => b.OwnerId == 1 && b.Residence?.TierId == tier);
        // Carts only reach plantations without a workshop over a road.
        Assert.All(state.Buildings.Values.Where(b => b.OwnerId == 1 && b.DefId is "spice_plantation" or "cocoa_plantation"),
            b => Assert.True(b.IsRoadConnected, $"{b.DefId} {b.Id} has no road"));
        Assert.True(SettlementPlanner.For(sim).FreeLand(own[0]) >= 250, "room to build on the main island");
        Assert.True(state.Players[1].Treasury >= 10000);
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-067: the Medium AI recovers after losing its whole fleet.</summary>
public class AiShipLossTests(ITestOutputHelper output)
{
    private static bool RouteManned(GameSimulation sim, AiState ai) =>
        ai.TradeRouteIds.Any(id => sim.State.Ships.Values.Any(s => s.OwnerId == ai.PlayerId && s.TradeRouteId == id));

    private static void SinkAll(GameSimulation sim, int playerId)
    {
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId == playerId).Select(s => s.Id).ToList())
            sim.State.Ships.Remove(id);
    }

    [Fact]
    public void Medium_ai_rebuilds_its_fleet_and_mans_its_route_again_after_losing_all_ships()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        for (var m = 0; m < 60 && !RouteManned(sim, ai); m++) sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.True(RouteManned(sim, ai), "AI never manned a trade route");
        var routes = ai.TradeRouteIds.ToList();

        SinkAll(sim, 1);
        for (var m = 0; m < 40 && !RouteManned(sim, ai); m++) sim.RunTicks(SimConstants.TicksPerMinute);
        foreach (var e in ai.Log.TakeLast(20)) output.WriteLine($"{e.Tick / 20}s {e.Text}");

        Assert.True(sim.State.Ships.Values.Count(s => s.OwnerId == 1) >= 2, "fleet not rebuilt");
        Assert.True(RouteManned(sim, ai), "existing route never got a new ship");
        Assert.All(routes, id => Assert.True(sim.State.TradeRoutes.ContainsKey(id)));
        Assert.True(ai.Memory.ContainsKey("attackedAt"), "loss not remembered");
    }

    [Fact]
    public void Medium_ai_without_ships_asks_the_free_trader_for_ship_goods_and_save_continues()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        for (var m = 0; m < 30 && ai.Phase != AiPhases.Develop; m++) sim.RunTicks(SimConstants.TicksPerMinute);
        sim.RunTicks(SimConstants.TicksPerMinute * 3);
        Assert.Equal(AiPhases.Develop, ai.Phase);

        var home = sim.State.Settlements[ai.HomeSettlementId];
        home.Inventory["cloth"] = 0;
        SinkAll(sim, 1);
        sim.DrainEvents();
        var asked = false;
        var delivered = false;
        for (var s = 0; s < 240 && !delivered; s++)
        {
            sim.RunTicks(SimConstants.TicksPerSecond);
            asked |= home.TradeOffers.Any(o => o.Mode == TradeOfferMode.Buy && o.Resource == "cloth");
            delivered |= sim.DrainEvents().Any(e => e.Type == SimEventType.SettlementTradeExecuted && e.PlayerId == 1
                && e.EntityId == home.Id && e.Message == "cloth" && e.Value < 0);
        }
        Assert.True(asked, "no Buy offer for cloth");
        Assert.True(delivered, "the Free Trader never delivered cloth");

        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        sim.RunTicks(SimConstants.TicksPerMinute * 3);
        loaded.RunTicks(SimConstants.TicksPerMinute * 3);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-100: the market rate per good comes from trades at Trading Post offers.</summary>
public class MarketRateTests
{
    [Fact]
    public void NoTrades_NoRate()
    {
        var sim = Sites.FoundedLargeStorage();
        Assert.Null(MarketRules.Rate(sim, "tools"));
        Assert.Empty(sim.State.Market);
    }

    [Fact]
    public void Rate_IsWeightedByAmount_AndRounded()
    {
        var sim = Sites.FoundedLargeStorage();
        MarketRules.Record(sim, "tools", 30, 12);
        MarketRules.Record(sim, "tools", 10, 25);
        // (30 * 12 + 10 * 25) / 40 = 15.25
        Assert.Equal(new MarketRate(15, 40, 25, sim.State.Tick), MarketRules.Rate(sim, "tools"));
        MarketRules.Record(sim, "wood", 1, 4);
        MarketRules.Record(sim, "wood", 1, 5);
        Assert.Equal(5, MarketRules.Rate(sim, "wood")!.Value.Price); // 4.5 rounds up
        Assert.Null(MarketRules.Rate(sim, "food"));
    }

    [Fact]
    public void Rate_CountsOnlyTheLastTons_AndKeepsTheListShort()
    {
        var sim = Sites.FoundedLargeStorage();
        var tons = sim.Content.Balance.MarketRateTons;
        MarketRules.Record(sim, "tools", tons * 5, 50);
        MarketRules.Record(sim, "tools", tons / 2, 20);
        Assert.Equal(new MarketRate(35, tons, 20, sim.State.Tick), MarketRules.Rate(sim, "tools")); // half old, half new
        for (var i = 0; i < 1000; i++) MarketRules.Record(sim, "tools", 1, 20 + i % 2);
        Assert.Equal(tons, MarketRules.Rate(sim, "tools")!.Value.Amount);
        Assert.True(sim.State.Market["tools"].Count <= tons, $"{sim.State.Market["tools"].Count} entries");
    }

    [Fact]
    public void SmallTradesAtOnePrice_WithinAMinute_AreOneEntry()
    {
        var sim = Sites.FoundedLargeStorage();
        for (var i = 0; i < 10; i++) MarketRules.Record(sim, "tools", 1, 20);
        Assert.Equal(10, Assert.Single(sim.State.Market["tools"]).Amount);
        sim.State.Tick += SimConstants.TicksPerMinute;
        MarketRules.Record(sim, "tools", 1, 20);
        Assert.Equal(2, sim.State.Market["tools"].Count);
    }

    [Fact]
    public void OldTrades_NoLongerCount()
    {
        var sim = Sites.FoundedLargeStorage();
        var window = SimTime.SecondsToTicks(sim.Content.Balance.MarketRateMinutes * 60);
        MarketRules.Record(sim, "tools", 10, 40);
        sim.State.Tick += window;
        Assert.Equal(40, MarketRules.Rate(sim, "tools")!.Value.Price);
        sim.State.Tick++;
        Assert.Null(MarketRules.Rate(sim, "tools"));
        MarketRules.Record(sim, "tools", 5, 20);
        Assert.Equal(20, MarketRules.Rate(sim, "tools")!.Value.Price);
        Assert.Single(sim.State.Market["tools"]);
    }

    [Fact]
    public void ShipTradeWithAPlayer_SetsTheRate_AndSurvivesSave()
    {
        var sim = Sites.FoundedLargeStorage();
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        var s = Sites.Settlement(sim);
        var dock = MaritimeRules.SettlementDockTile(sim, s)!.Value;
        var ship = Sea.Spawn(sim, 2, dock.X + 0.5, dock.Y + 0.5);
        s.Inventory["wood"] = 100;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Assert.Null(MarketRules.Rate(sim, "wood")); // an offer alone is no trade
        Sea.Dock(sim, 2, ship, s.Id);
        Assert.False(sim.ExecuteNow(2, new BuyFromSettlementCommand(ship.Id, "wood", 500)).Success);
        Assert.Null(MarketRules.Rate(sim, "wood")); // neither is a rejected one
        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 15));
        var rate = MarketRules.Rate(sim, "wood");
        Assert.Equal(new MarketRate(9, 15, 9, sim.State.Tick), rate);

        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(rate, MarketRules.Rate(loaded, "wood"));
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void FreeTraderShip_SetsTheRateAtTheOfferPrice()
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var price = TradeOfferRules.DefaultPrice(sim.Content, "tools", TradeOfferMode.Buy) + 3;
        var target = s.GetAmount("tools") + 5;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, target, price));
        Assert.True(Sea.RunUntil(sim, () => s.GetAmount("tools") >= target, SimTime.SecondsToTicks(240)), "the Free Trader never came");
        var rate = MarketRules.Rate(sim, "tools")!.Value;
        Assert.Equal((price, 5), (rate.Price, rate.Amount));
    }
}

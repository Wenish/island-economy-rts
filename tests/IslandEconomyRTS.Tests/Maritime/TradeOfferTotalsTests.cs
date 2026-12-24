using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-108: each trade offer counts the tons and coins traded through it.</summary>
public class TradeOfferTotalsTests
{
    /// <summary>Player 1's settlement with a wood Sell offer (keep 20, 9 coins) and a player 2 ship docked at it.</summary>
    private static (GameSimulation Sim, SettlementState S, ShipState Ship) SellingWood()
    {
        var sim = Sites.FoundedLargeStorage();
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        var s = Sites.Settlement(sim);
        var dock = MaritimeRules.SettlementDockTile(sim, s)!.Value;
        var ship = Sea.Spawn(sim, 2, dock.X + 0.5, dock.Y + 0.5);
        s.Inventory["wood"] = 100;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Sea.Dock(sim, 2, ship, s.Id);
        return (sim, s, ship);
    }

    private static TradeOfferTotals? Totals(SettlementState s, string resource) => TradeOfferRules.Find(s, resource)!.Totals;

    [Fact]
    public void SellOffer_AddsUpTrades_AndIgnoresRejectedOnes()
    {
        var (sim, s, ship) = SellingWood();
        Assert.Null(Totals(s, "wood"));
        Assert.False(sim.ExecuteNow(2, new BuyFromSettlementCommand(ship.Id, "wood", 500)).Success);
        Assert.Null(Totals(s, "wood"));

        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 15));
        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 5));
        var t = Totals(s, "wood")!;
        Assert.Equal((20L, 180L), (t.Amount, t.Coins));
        Assert.Equal((5, 2, sim.State.Tick), (t.LastAmount, t.LastPartnerId, t.LastTick));
    }

    [Fact]
    public void NewPriceOrLimit_KeepsTheTotals_AndCoinsUseThePriceOfEachTrade()
    {
        var (sim, s, ship) = SellingWood();
        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 10));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 30, 8));
        Assert.Equal(10, Totals(s, "wood")!.Amount);
        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 10));
        Assert.Equal((20L, 170L), (Totals(s, "wood")!.Amount, Totals(s, "wood")!.Coins));
    }

    [Fact]
    public void NewDirectionOrRemoval_StartsAgain()
    {
        var (sim, s, ship) = SellingWood();
        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 10));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Buy, 100, 8));
        Assert.Null(Totals(s, "wood"));
        Sea.Ok(sim, 2, new SellToSettlementCommand(ship.Id, "wood", 4));
        Assert.Equal((4L, 32L), (Totals(s, "wood")!.Amount, Totals(s, "wood")!.Coins));

        Sea.Ok(sim, 1, new ClearTradeOfferCommand(s.Id, "wood"));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Buy, 100, 8));
        Assert.Null(Totals(s, "wood"));
    }

    [Fact]
    public void Totals_SurviveSave_AndContinueIdentically()
    {
        var (sim, s, ship) = SellingWood();
        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 15));
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal((15L, 135L), (Totals(loaded.State.Settlements[s.Id], "wood")!.Amount, Totals(loaded.State.Settlements[s.Id], "wood")!.Coins));
        foreach (var x in new[] { sim, loaded })
        {
            Sea.Ok(x, 2, new BuyFromSettlementCommand(ship.Id, "wood", 5));
            x.RunTicks(200);
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void FreeTraderShip_CountsAsPartnerZero()
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var price = TradeOfferRules.DefaultPrice(sim.Content, "tools", TradeOfferMode.Buy);
        var target = s.GetAmount("tools") + 5;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, target, price));
        Assert.True(Sea.RunUntil(sim, () => s.GetAmount("tools") >= target, SimTime.SecondsToTicks(240)), "the Free Trader never came");
        var t = Totals(s, "tools")!;
        Assert.Equal((5L, 5L * price, 0), (t.Amount, t.Coins, t.LastPartnerId));
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

public sealed class FreeTraderShipTests
{
    private static (GameSimulation Sim, SettlementState Settlement, TraderState Trader, ShipState TraderShip) Setup()
    {
        var sim = Sites.FoundedLargeStorage();
        var settlement = Sites.Settlement(sim);
        var trader = sim.State.Traders.Values.First();
        var traderShip = Assert.Single(sim.State.Ships.Values, s => s.HomeTraderId == trader.Id);
        return (sim, settlement, trader, traderShip);
    }

    [Fact]
    public void Spawns_one_roaming_ship_per_trader_island()
    {
        var (sim, _, trader, traderShip) = Setup();
        Assert.Equal(0, traderShip.OwnerId);
        Assert.Equal(trader.Id, traderShip.HomeTraderId);
        Assert.Equal(0, traderShip.DockedAtId); // waits next to the dock, all slots stay free
        Assert.Equal(0, MaritimeRules.DockedCount(sim, trader.Id));
        Assert.Equal(sim.State.Traders.Count, sim.State.Ships.Values.Count(s => s.HomeTraderId > 0));
    }

    [Fact]
    public void Roaming_free_trader_serves_default_priced_buy_and_sell_offers()
    {
        var (sim, settlement, trader, _) = Setup();
        settlement.Inventory["wood"] = 25;
        trader.Stock["wood"] = 50;
        var startTools = settlement.GetAmount("tools");
        Assert.True(sim.ExecuteNow(1, new SetTradeOfferCommand(settlement.Id, "tools", TradeOfferMode.Buy, startTools + 5,
            TradeOfferRules.DefaultPrice(sim.Content, "tools", TradeOfferMode.Buy))).Success);
        Assert.True(sim.ExecuteNow(1, new SetTradeOfferCommand(settlement.Id, "wood", TradeOfferMode.Sell, 15,
            TradeOfferRules.DefaultPrice(sim.Content, "wood", TradeOfferMode.Sell))).Success);

        for (var i = 0; i < SimTime.SecondsToTicks(240) && (settlement.GetAmount("tools") < startTools + 5 || settlement.GetAmount("wood") > 15); i++)
            sim.Tick();

        Assert.Equal(startTools + 5, settlement.GetAmount("tools"));
        Assert.Equal(15, settlement.GetAmount("wood"));
    }

    /// <summary>The prices a new offer starts with are the best ones for the player that the ship still takes: selling one
    /// coin dearer or buying one coin cheaper finds no taker (DD-061, DD-066).</summary>
    [Theory]
    [InlineData(TradeOfferMode.Sell)]
    [InlineData(TradeOfferMode.Buy)]
    public void Default_offer_price_is_the_best_price_the_free_trader_takes_for_every_good(TradeOfferMode mode)
    {
        var (sim, settlement, trader, _) = Setup();
        var traderDef = sim.Content.FindTrader(trader.DefId)!;
        var sell = mode == TradeOfferMode.Sell;
        foreach (var good in traderDef.Goods)
        {
            settlement.Inventory[good.Resource] = sell ? 20 : 0;
            trader.Stock[good.Resource] = good.MaxStock / 2;
            var offer = new TradeOfferState
            {
                Resource = good.Resource, Mode = mode, LimitStock = sell ? 0 : 20,
                Price = TradeOfferRules.DefaultPrice(sim.Content, good.Resource, mode),
            };
            settlement.TradeOffers.Clear();
            settlement.TradeOffers.Add(offer);
            Assert.True(FreeTraderShipSystem.HasFairOffer(sim, trader, traderDef, settlement), $"{mode} {good.Resource} at {offer.Price}");
            offer.Price += sell ? 1 : -1;
            Assert.False(FreeTraderShipSystem.HasFairOffer(sim, trader, traderDef, settlement), $"{mode} {good.Resource} at {offer.Price}");
        }
    }

    [Fact]
    public void Player_with_no_ships_can_buy_goods_at_kontor_from_roaming_free_trader()
    {
        var (sim, settlement, trader, traderShip) = Setup();
        // Remove all player 1 ships to verify recovery without own ships.
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId == 1).Select(s => s.Id).ToList())
            sim.State.Ships.Remove(id);
        Assert.DoesNotContain(sim.State.Ships.Values, s => s.OwnerId == 1);

        var traderDef = sim.Content.FindTrader(trader.DefId)!;
        var toolsGood = traderDef.Goods.First(g => g.Resource == "tools");
        var startTools = settlement.GetAmount("tools");
        var targetStock = startTools + 10;
        var startTreasury = sim.State.Players[1].Treasury;
        var startTraderTools = trader.Stock["tools"];

        Assert.True(sim.ExecuteNow(1, new SetTradeOfferCommand(
            settlement.Id, "tools", TradeOfferMode.Buy, targetStock, toolsGood.BuyPrice)).Success);

        // Run until the Free Trader ship sails to the Kontor and fulfills the Buy offer.
        for (var i = 0; i < SimTime.SecondsToTicks(240) && settlement.GetAmount("tools") < targetStock; i++)
            sim.Tick();

        Assert.Equal(targetStock, settlement.GetAmount("tools"));
        Assert.True(trader.Stock["tools"] < startTraderTools);
        Assert.True(sim.State.Players[1].Treasury <= startTreasury - 10 * toolsGood.BuyPrice);
        Assert.Equal(settlement.Id, traderShip.TraderLastVisitedSettlementId);
    }

    [Fact]
    public void Roaming_free_trader_buys_from_fair_player_sell_offer()
    {
        var (sim, settlement, trader, _) = Setup();
        var traderDef = sim.Content.FindTrader(trader.DefId)!;
        var woodGood = traderDef.Goods.First(g => g.Resource == "wood");
        settlement.Inventory["wood"] = 25;
        trader.Stock["wood"] = 50; // room for +50 up to maxStock 100
        var startTreasury = sim.State.Players[1].Treasury;

        Assert.True(sim.ExecuteNow(1, new SetTradeOfferCommand(
            settlement.Id, "wood", TradeOfferMode.Sell, 15, woodGood.SellPrice)).Success);

        for (var i = 0; i < SimTime.SecondsToTicks(240) && settlement.GetAmount("wood") > 15; i++)
            sim.Tick();

        Assert.Equal(15, settlement.GetAmount("wood"));
        Assert.True(trader.Stock["wood"] >= 60);
        Assert.True(sim.State.Players[1].Treasury >= startTreasury + 10 * woodGood.SellPrice - 50);
    }

    [Fact]
    public void Roaming_free_trader_ignores_unfair_offer_prices()
    {
        var (sim, settlement, trader, traderShip) = Setup();
        var traderDef = sim.Content.FindTrader(trader.DefId)!;
        var toolsGood = traderDef.Goods.First(g => g.Resource == "tools");
        var startTools = settlement.GetAmount("tools");

        // Offer below the trader's own purchase price (sellPrice) -> unfair for the trader.
        Assert.True(sim.ExecuteNow(1, new SetTradeOfferCommand(
            settlement.Id, "tools", TradeOfferMode.Buy, startTools + 10, toolsGood.SellPrice - 1)).Success);

        // Even though the Free Trader still cruises past the harbour, it must not execute the unfair offer.
        for (var i = 0; i < SimTime.SecondsToTicks(240) && traderShip.TraderLastVisitedSettlementId != settlement.Id; i++)
            sim.Tick();

        Assert.Equal(settlement.Id, traderShip.TraderLastVisitedSettlementId);
        Assert.Equal(startTools, settlement.GetAmount("tools"));
    }

    [Fact]
    public void Roaming_free_trader_cruises_harbours_without_active_offers()
    {
        var (sim, settlement, _, traderShip) = Setup();
        Assert.Empty(settlement.TradeOffers);

        // With no active offers, the Free Trader still departs and visits the player's harbour.
        for (var i = 0; i < SimTime.SecondsToTicks(240) && traderShip.TraderLastVisitedSettlementId != settlement.Id; i++)
            sim.Tick();

        Assert.Equal(settlement.Id, traderShip.TraderLastVisitedSettlementId);

        // After its brief dock stay, it leaves the harbour instead of staying parked.
        sim.RunTicks(FreeTraderShipSystem.DockStayTicks + 5);
        Assert.Equal(0, traderShip.DockedAtId);
        Assert.NotEmpty(traderShip.Orders);
    }

    [Fact]
    public void Save_and_load_preserves_roaming_free_trader_ship()
    {
        var (sim, settlement, trader, traderShip) = Setup();
        var traderDef = sim.Content.FindTrader(trader.DefId)!;
        var toolsGood = traderDef.Goods.First(g => g.Resource == "tools");
        var targetStock = settlement.GetAmount("tools") + 5;

        Assert.True(sim.ExecuteNow(1, new SetTradeOfferCommand(
            settlement.Id, "tools", TradeOfferMode.Buy, targetStock, toolsGood.BuyPrice)).Success);

        // Let the ship depart.
        sim.RunTicks(SimTime.SecondsToTicks(5));
        Assert.NotEmpty(traderShip.Orders);

        var bytes = SaveGameSerializer.SerializeState(sim.State);
        var loadedState = SaveGameSerializer.DeserializeState(bytes);
        var loaded = GameSimulation.FromState(sim.Content, loadedState);
        var loadedTraderShip = Assert.Single(loaded.State.Ships.Values, s => s.HomeTraderId == trader.Id);
        Assert.Equal(traderShip.Id, loadedTraderShip.Id);

        var loadedSettlement = loaded.State.Settlements[settlement.Id];
        for (var i = 0; i < SimTime.SecondsToTicks(240) && loadedSettlement.GetAmount("tools") < targetStock; i++)
            loaded.Tick();

        Assert.Equal(targetStock, loadedSettlement.GetAmount("tools"));
    }
}

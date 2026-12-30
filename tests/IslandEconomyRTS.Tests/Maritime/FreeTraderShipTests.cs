using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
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
        Assert.NotEqual("Free Trader", traderShip.Name);
        Assert.Matches("^[A-Z][a-z]+ [A-Z][a-z]+$", traderShip.Name);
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
        sim.RunTicks(FreeTraderShipSystem.MaxDockStayTicks + 5);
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

        // Let the ship depart (its first departure is random, DD-125).
        sim.RunTicks(FreeTraderShipSystem.MaxFirstDepartureTicks + 5);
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

    // ---------------------------------------------------------------- DD-125: random routing

    private static readonly byte[] BigWorld = SaveGameSerializer.SerializeState(ScenarioCatalog.Build(TestUtil.Content, "lategame").State);

    /// <summary>Late Game world (several traders, many settlements) with only the ship systems running and no offers.</summary>
    private static GameSimulation ManyTraders(ulong seed = 1)
    {
        var state = SaveGameSerializer.DeserializeState(BigWorld);
        foreach (var settlement in state.Settlements.Values) settlement.TradeOffers.Clear();
        foreach (var id in state.Ships.Values.Where(s => s.HomeTraderId == 0).Select(s => s.Id).ToList()) state.Ships.Remove(id);
        state.TraderRng = GameSimulation.CreateTraderRng(seed);
        return ShipsOnly(state);
    }

    private static GameSimulation ShipsOnly(GameState state) => GameSimulation.FromState(TestUtil.Content, state,
        [new ShipMovementSystem(), new HarbourSystem(), new FreeTraderShipSystem()]);

    private static List<ShipState> Traders(GameSimulation sim) => sim.State.Ships.Values.Where(s => s.HomeTraderId > 0).ToList();

    private static int TargetOf(ShipState ship) => ship.DockedAtId != 0 ? ship.DockedAtId : ship.Orders.FirstOrDefault(o => o.IsDock)?.TargetId ?? 0;

    /// <summary>Settlement ids in the order each trader ship docked there.</summary>
    private static Dictionary<int, List<int>> Visits(GameSimulation sim, int seconds)
    {
        var ships = Traders(sim);
        var visits = ships.ToDictionary(s => s.Id, _ => new List<int>());
        var docked = visits.Keys.ToDictionary(id => id, _ => 0);
        for (var i = 0; i < SimTime.SecondsToTicks(seconds); i++)
        {
            sim.Tick();
            foreach (var ship in ships)
            {
                if (ship.DockedAtId != docked[ship.Id] && ship.DockedAtId != 0) visits[ship.Id].Add(ship.DockedAtId);
                docked[ship.Id] = ship.DockedAtId;
            }
        }
        return visits;
    }

    [Fact]
    public void Several_free_traders_spread_over_the_harbours_instead_of_sailing_in_a_convoy()
    {
        var sim = ManyTraders();
        Assert.True(Traders(sim).Count >= 3);
        int samples = 0, shared = 0;
        for (var s = 0; s < 1800; s++)
        {
            sim.RunTicks(SimConstants.TicksPerSecond);
            var targets = Traders(sim).Select(TargetOf).Where(t => t != 0).ToList();
            samples += targets.Count;
            shared += targets.Count - targets.Distinct().Count();
        }
        Assert.True(samples > 1000);
        Assert.True(shared < samples * 0.1, $"{shared} of {samples} ships shared a harbour");
    }

    [Fact]
    public void Free_traders_visit_every_settlement_in_no_fixed_order()
    {
        var sim = ManyTraders();
        var visits = Visits(sim, 3 * 3600);
        var reached = visits.Values.SelectMany(v => v).ToHashSet();
        Assert.Equal(sim.State.Settlements.Keys.Order(), reached.Order());
        Assert.All(visits.Values, list =>
        {
            Assert.True(list.Count > 5);
            Assert.DoesNotContain(list.Zip(list.Skip(1)), p => p.First == p.Second);
            // The old round robin only ever went down in id once per round.
            Assert.True(list.Zip(list.Skip(1)).Count(p => p.Second < p.First) > list.Count / 5);
        });
        var other = Visits(ManyTraders(seed: 2), 1200).Values.First();
        Assert.True(other.Count > 1);
        Assert.NotEqual(visits.Values.First().Take(other.Count), other);
    }

    [Fact]
    public void One_open_offer_attracts_a_single_free_trader_and_is_served()
    {
        var sim = ManyTraders();
        sim.RunTicks(SimTime.SecondsToTicks(60));
        var settlement = sim.State.Settlements.Values.First(s => s.OwnerId == 1);
        var good = sim.Content.FindTrader(sim.State.Traders.Values.First().DefId)!.Goods.First(g => g.Resource == "wood");
        settlement.Inventory["wood"] = 20;
        foreach (var trader in sim.State.Traders.Values) trader.Stock["wood"] = 0;
        settlement.TradeOffers.Add(new TradeOfferState { Resource = "wood", Mode = TradeOfferMode.Sell, LimitStock = 10, Price = good.BuyPrice });

        var most = 0;
        for (var i = 0; i < SimTime.SecondsToTicks(900) && settlement.GetAmount("wood") > 10; i++)
        {
            sim.Tick();
            most = Math.Max(most, Traders(sim).Count(s => s.Orders.Count == 1 && TargetOf(s) == settlement.Id));
        }
        Assert.Equal(10, settlement.GetAmount("wood"));
        Assert.Equal(1, most);
    }

    [Fact]
    public void Cruises_take_a_bow_over_open_water_without_stopping_on_the_way()
    {
        var sim = ManyTraders();
        var nav = WaterNavigation.For(sim);
        var ships = Traders(sim);
        var previous = ships.ToDictionary(s => s.Id, _ => (Orders: 0, Target: 0));
        var passed = 0;
        for (var i = 0; i < SimTime.SecondsToTicks(1800); i++)
        {
            sim.Tick();
            foreach (var ship in ships)
            {
                var before = previous[ship.Id];
                if (ship.Orders.Count == 2 && before.Orders != 2)
                {
                    var bow = WaterNavigation.TileAt(ship.Orders[0].TargetX, ship.Orders[0].TargetY);
                    Assert.True(nav.IsReachable(WaterNavigation.TileAt(ship.X, ship.Y), bow));
                }
                if (before.Orders == 2 && ship.Orders.Count == 1)
                {
                    passed++;
                    Assert.True(ship.Speed > 0.5, $"ship {ship.Id} stopped at its bow point");
                    Assert.Equal(before.Target, TargetOf(ship));
                }
                previous[ship.Id] = (ship.Orders.Count, TargetOf(ship));
            }
        }
        Assert.True(passed > 5, $"{passed} bows");
    }

    [Fact]
    public void Random_routing_is_deterministic_and_continues_the_same_after_loading()
    {
        var a = ManyTraders();
        var b = ManyTraders();
        a.RunTicks(SimTime.SecondsToTicks(200));
        b.RunTicks(SimTime.SecondsToTicks(200));
        Assert.Contains(Traders(a), s => s.Orders.Count > 0);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(b.State));

        var loaded = ShipsOnly(SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(a.State)));
        a.RunTicks(SimTime.SecondsToTicks(600));
        loaded.RunTicks(SimTime.SecondsToTicks(600));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(a.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void State_without_trader_stream_gets_it_on_load_and_other_streams_stay_untouched()
    {
        var (sim, _, _, _) = Setup();
        var (main, disaster, pirate) = (sim.State.Rng.State, sim.State.DisasterRng.State, sim.State.PirateRng.State);
        sim.State.TraderRng = new SimRandom();
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(GameSimulation.CreateTraderRng(sim.State.Match.Seed).State, loaded.State.TraderRng.State);

        loaded.RunTicks(SimTime.SecondsToTicks(120));
        Assert.NotEqual(GameSimulation.CreateTraderRng(sim.State.Match.Seed).State, loaded.State.TraderRng.State);
        Assert.Equal((main, disaster, pirate), (loaded.State.Rng.State, loaded.State.DisasterRng.State, loaded.State.PirateRng.State));
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-061 part B: trade routes to foreign settlements, ship sales and the AI's trade menu.</summary>
public class ForeignTradeTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    /// <summary>Player 1's settlement (large storage) and a fresh player 2 ship next to its dock.</summary>
    private static (GameSimulation Sim, SettlementState S, ShipState Ship) ForeignShip()
    {
        var sim = Sites.FoundedLargeStorage();
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        var s = Sites.Settlement(sim);
        var dock = MaritimeRules.SettlementDockTile(sim, s)!.Value;
        var ship = Sea.Spawn(sim, 2, dock.X + 0.5, dock.Y + 0.5);
        return (sim, s, ship);
    }

    private static RouteStopSpec Foreign(int id, params CargoInstructionSpec[] ins) => new(RouteStopKind.ForeignSettlement, id, ins);

    private static TradeRouteState Route(GameSimulation sim, int player, ShipState ship, params RouteStopSpec[] stops)
    {
        Sea.Ok(sim, player, new CreateTradeRouteCommand("Foreign", stops));
        var route = sim.State.TradeRoutes.Values.Last();
        Sea.Ok(sim, player, new AssignShipToRouteCommand(route.Id, ship.Id));
        return route;
    }

    // ---------------------------------------------------------------- routes

    [Fact]
    public void RouteValidation_AcceptsOnlyForeignSettlements_AndTradableGoods()
    {
        var (sim, s, _) = ForeignShip();
        var trader = Sea.TraderId(sim);
        var traderStop = new RouteStopSpec(RouteStopKind.Trader, trader, []);
        Assert.Equal(CommandRejectReason.InvalidTarget, Create(1, Foreign(s.Id), traderStop));  // own settlement
        Assert.Equal(CommandRejectReason.InvalidTarget, Create(2, Foreign(trader), traderStop)); // a trader
        Assert.Equal(CommandRejectReason.InvalidTarget, Create(2, new RouteStopSpec(RouteStopKind.Settlement, s.Id, []), traderStop));
        Assert.Equal(CommandRejectReason.InvalidArgument, Create(2, new RouteStopSpec((RouteStopKind)9, s.Id, []), traderStop));
        Assert.Equal(CommandRejectReason.InvalidArgument, Create(2, Foreign(s.Id, new CargoInstructionSpec("coins", CargoAction.Load)), traderStop));
        if (sim.Content.Goods.FirstOrDefault(g => !TradeOfferRules.TryPriceRange(sim.Content, g.Id, out _, out _)) is { } untradable)
            Assert.Equal(CommandRejectReason.InvalidArgument, Create(2, Foreign(s.Id, new CargoInstructionSpec(untradable.Id, CargoAction.Load)), traderStop));
        Assert.Empty(sim.State.TradeRoutes);

        // Offers are not needed to plan a stop; they are checked on each visit.
        Sea.Ok(sim, 2, new CreateTradeRouteCommand("ok", [Foreign(s.Id, new CargoInstructionSpec("wood", CargoAction.Load, 10)), traderStop]));
        Assert.Equal(RouteStopKind.ForeignSettlement, sim.State.TradeRoutes.Values.Single().Stops[0].Kind);

        CommandRejectReason Create(int player, params RouteStopSpec[] stops) => sim.ExecuteNow(player, new CreateTradeRouteCommand("x", stops)).Reason;
    }

    [Fact]
    public void Route_AtForeignSettlement_SellsIntoBuyOffers_AndBuysFromSellOffers()
    {
        var (sim, s, ship) = ForeignShip();
        var def = sim.Content.GetShip(ship.DefId);
        var p1 = sim.State.Players[1];
        var p2 = sim.State.Players[2];
        s.Inventory["wood"] = 100;
        s.Inventory["tools"] = 10;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, 40, 15));
        MaritimeRules.AddCargo(ship, def, "tools", 50);
        var (c1, c2) = (p1.Treasury, p2.Treasury);

        var route = Route(sim, 2, ship,
            Foreign(s.Id, new CargoInstructionSpec("tools", CargoAction.Unload), new CargoInstructionSpec("wood", CargoAction.Load, 30)),
            new RouteStopSpec(RouteStopKind.Trader, Sea.TraderId(sim), []));
        Assert.True(Sea.RunUntil(sim, () => ship.RouteStopIndex == 1, 3000), $"stop never finished: {ship.Activity} docked={ship.DockedAtId}");

        Assert.Equal(40, s.GetAmount("tools"));   // up to the Buy limit
        Assert.Equal(20, ship.CargoAmount("tools"));
        Assert.Equal(70, s.GetAmount("wood"));
        Assert.Equal(30, ship.CargoAmount("wood"));
        Assert.Equal(c1 - 30 * 15 + 30 * 9, p1.Treasury);
        Assert.Equal(c2 + 30 * 15 - 30 * 9, p2.Treasury);
        // Tools were cut by the offer limit (a destination limit, reported like a full destination).
        Assert.Equal([RouteWarning.DestinationFull], route.Stops[0].Warnings);
    }

    [Fact]
    public void Route_AtForeignSettlement_WarnsAndContinues_WhenOfferCoinsOrStockAreMissing()
    {
        var (sim, s, ship) = ForeignShip();
        s.Inventory["wood"] = 100;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        sim.State.Players[2].Treasury = 0;
        var route = Route(sim, 2, ship,
            Foreign(s.Id, new CargoInstructionSpec("food", CargoAction.Load, 10), new CargoInstructionSpec("wood", CargoAction.Load, 10),
                new CargoInstructionSpec("tools", CargoAction.Load, 10)),
            new RouteStopSpec(RouteStopKind.Trader, Sea.TraderId(sim), []));
        Assert.True(Sea.RunUntil(sim, () => ship.RouteStopIndex == 1, 3000), "route stalled at the foreign stop");
        Assert.Equal(0, MaritimeRules.CargoTotal(ship));
        Assert.Contains(RouteWarning.NoOffer, route.Stops[0].Warnings);           // food, tools: no offer
        Assert.Contains(RouteWarning.InsufficientFunds, route.Stops[0].Warnings); // wood: no coins
        sim.Tick();
        Assert.Contains(RouteWarning.NoOffer, route.Warnings);

        // Next visit with coins but the stock at the limit: missing goods instead.
        sim.State.Players[2].Treasury = 10000;
        s.Inventory["wood"] = 20;
        ship.RouteStopIndex = 0;
        ship.RouteTransferDone = false;
        Assert.True(Sea.RunUntil(sim, () => ship.RouteStopIndex == 0 && ship.RouteTransferDone, 3000));
        Assert.Contains(RouteWarning.MissingGoods, route.Stops[0].Warnings);
        Assert.DoesNotContain(RouteWarning.InsufficientFunds, route.Stops[0].Warnings);
        Assert.Equal(0, ship.CargoAmount("wood"));
    }

    [Fact]
    public void ForeignRoute_SurvivesSave_AndContinuesIdentically()
    {
        var (sim, s, ship) = ForeignShip();
        s.Inventory["wood"] = 100;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Route(sim, 2, ship, Foreign(s.Id, new CargoInstructionSpec("wood", CargoAction.Load, 30)),
            new RouteStopSpec(RouteStopKind.Trader, Sea.TraderId(sim), [new CargoInstructionSpec("wood", CargoAction.Unload)]));
        sim.RunTicks(5);
        var loaded = Reload(sim);
        Assert.Equal(RouteStopKind.ForeignSettlement, loaded.State.TradeRoutes.Values.Single().Stops[0].Kind);
        sim.RunTicks(1500);
        loaded.RunTicks(1500);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(sim.State.Players[1].Finance.Lifetime.TradeIncome > 0);
    }

    // ---------------------------------------------------------------- ship sale

    [Fact]
    public void ShipSaleCommands_RoundTripAsJson()
    {
        IGameCommand[] cmds = [new SetShipForSaleCommand(4, 900), new SetShipForSaleCommand(4, null), new BuyShipCommand(4)];
        foreach (var cmd in cmds) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
    }

    [Fact]
    public void SetShipForSale_IsOwnerOnly_AndNeedsAnIdleShip()
    {
        var (sim, s, ship) = ForeignShip();
        Assert.Equal(CommandRejectReason.NotOwner, Set(1, 500));
        Assert.Equal(CommandRejectReason.InvalidArgument, Set(2, 0));
        Assert.Equal(CommandRejectReason.InvalidArgument, Set(2, SetShipForSaleCommand.MaxPrice + 1));
        Assert.Equal(CommandRejectReason.InvalidState, Set(2, null)); // nothing to withdraw
        Sea.Ok(sim, 2, new MoveShipCommand([ship.Id], ship.X + 3, ship.Y));
        Assert.Equal(CommandRejectReason.InvalidState, Set(2, 500));    // under orders
        Sea.Ok(sim, 2, new StopShipCommand([ship.Id]));
        var route = Route(sim, 2, ship, Foreign(s.Id), new RouteStopSpec(RouteStopKind.Trader, Sea.TraderId(sim), []));
        Assert.Equal(CommandRejectReason.InvalidState, Set(2, 500));    // on a route
        Sea.Ok(sim, 2, new UnassignShipFromRouteCommand(ship.Id));
        Assert.Empty(route.ShipIds);

        Sea.Ok(sim, 2, new SetShipForSaleCommand(ship.Id, 500));
        Assert.Equal(500, ship.SalePrice);
        Sea.Ok(sim, 2, new SetShipForSaleCommand(ship.Id, null));
        Assert.Equal(0, ship.SalePrice);

        CommandRejectReason Set(int player, int? price) => sim.ExecuteNow(player, new SetShipForSaleCommand(ship.Id, price)).Reason;
    }

    [Fact]
    public void BuyShip_Rejections_LeaveStateUnchanged()
    {
        var (sim, _, ship) = ForeignShip();
        var buyer = sim.State.Players[1];
        Assert.Equal(CommandRejectReason.InvalidState, Buy(1)); // not for sale
        Sea.Ok(sim, 2, new SetShipForSaleCommand(ship.Id, 500));
        var before = SaveGameSerializer.SerializeStateJson(sim.State);

        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new BuyShipCommand(999999)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, Buy(2)); // own ship
        var coins = buyer.Treasury;
        buyer.Treasury = 499;
        Assert.Equal(CommandRejectReason.InsufficientFunds, Buy(1));
        buyer.Treasury = -10;
        Assert.Equal(CommandRejectReason.InsufficientFunds, Buy(1));
        buyer.Treasury = coins;

        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));

        var extra = new List<ShipState>();
        while (FleetRules.FleetCount(sim, 1) < FleetRules.FleetLimit(sim, 1)) extra.Add(Sea.Spawn(sim, 1, 10, 10));
        Assert.Equal(CommandRejectReason.LimitReached, Buy(1));
        foreach (var e in extra) sim.State.Ships.Remove(e.Id);

        // The owner sends the listed ship away: busy.
        Sea.Ok(sim, 2, new MoveShipCommand([ship.Id], ship.X + 3, ship.Y));
        Assert.Equal(CommandRejectReason.InvalidState, Buy(1));
        Sea.Ok(sim, 2, new StopShipCommand([ship.Id]));
        // Withdrawn.
        Sea.Ok(sim, 2, new SetShipForSaleCommand(ship.Id, null));
        Assert.Equal(CommandRejectReason.InvalidState, Buy(1));
        Assert.Equal(2, ship.OwnerId);

        CommandRejectReason Buy(int player) => sim.ExecuteNow(player, new BuyShipCommand(ship.Id)).Reason;
    }

    [Fact]
    public void BuyShip_TransfersOwnershipCargoAndCoins()
    {
        var (sim, s, ship) = ForeignShip();
        var def = sim.Content.GetShip(ship.DefId);
        MaritimeRules.AddCargo(ship, def, "wood", 20);
        var seller = sim.State.Players[2];
        var buyer = sim.State.Players[1];
        Sea.Ok(sim, 2, new SetShipForSaleCommand(ship.Id, 750));
        var (sc, bc) = (seller.Treasury, buyer.Treasury);
        var fleet = FleetRules.FleetCount(sim, 1);
        sim.DrainEvents();

        Sea.Ok(sim, 1, new BuyShipCommand(ship.Id));

        Assert.Equal(1, ship.OwnerId);
        Assert.Equal(0, ship.SalePrice);
        Assert.Equal(0, ship.TradeRouteId);
        Assert.Empty(ship.Orders);
        Assert.Equal(20, ship.CargoAmount("wood")); // cargo goes with the ship
        Assert.Equal(fleet + 1, FleetRules.FleetCount(sim, 1));
        Assert.Equal(sc + 750, seller.Treasury);
        Assert.Equal(bc - 750, buyer.Treasury);
        Assert.Equal(750, seller.Finance.Lifetime.TradeIncome);
        Assert.Equal(750, buyer.Finance.Lifetime.TradeExpense);
        var events = sim.DrainEvents();
        Assert.Contains(events, e => e.Type == SimEventType.ShipSold && e.PlayerId == 2 && e.EntityId == ship.Id && e.Value == 750);
        Assert.Contains(events, e => e.Type == SimEventType.ShipSold && e.PlayerId == 1 && e.EntityId == ship.Id && e.Value == -750);

        // Control moved with the ship.
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new MoveShipCommand([ship.Id], ship.X + 3, ship.Y)).Reason);
        Sea.Dock(sim, 1, ship, s.Id);
        Sea.Ok(sim, 1, new UnloadCargoCommand(ship.Id, "wood", 20));
        Sea.Ok(sim, 1, new CreateTradeRouteCommand("Mine", [new RouteStopSpec(RouteStopKind.Settlement, s.Id, []),
            new RouteStopSpec(RouteStopKind.Trader, Sea.TraderId(sim), [])]));
        Sea.Ok(sim, 1, new AssignShipToRouteCommand(sim.State.TradeRoutes.Values.Last().Id, ship.Id));
    }

    [Fact]
    public void ShipSale_SurvivesSave_AndContinuesIdentically()
    {
        var (sim, _, ship) = ForeignShip();
        Sea.Ok(sim, 2, new SetShipForSaleCommand(ship.Id, 640));
        var loaded = Reload(sim);
        Assert.Equal(640, loaded.State.Ships[ship.Id].SalePrice);
        Sea.Ok(sim, 1, new BuyShipCommand(ship.Id));
        Sea.Ok(loaded, 1, new BuyShipCommand(ship.Id));
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.DoesNotContain("SalePrice", System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeStateJson(sim.State)));
    }

    // ---------------------------------------------------------------- AI

    [Fact]
    public void MediumAi_PublishesSellOffersForLargeSurplus()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        Assert.True(Sea.RunUntil(sim, () => ai.HomeSettlementId != 0, SimConstants.TicksPerMinute * 10), "AI never founded its home");
        var home = sim.State.Settlements[ai.HomeSettlementId];
        sim.RunTicks(SimConstants.TicksPerMinute);
        for (var t = 0; t < MediumAiTradeInterval + 30; t++)
        {
            home.Inventory["jewelry"] = home.Capacity; // the capacity grows with new warehouses
            sim.RunTicks(SimConstants.TicksPerSecond);
        }
        var offer = TradeOfferRules.Find(home, "jewelry");
        Assert.True(offer is not null, $"phase {ai.Phase}, tick {sim.State.Tick}, jewelry {home.GetAmount("jewelry")}/{home.Capacity}, "
            + $"offers {string.Join(",", home.TradeOffers.Select(o => o.Resource))}, due {ai.Memory.GetValueOrDefault("tradeOffersAt")}: "
            + string.Join(" | ", ai.Log.TakeLast(8).Select(e => $"{e.Tick / 20}s {e.Text}")));
        Assert.Equal(TradeOfferMode.Sell, offer.Mode);
        Assert.Equal(TradeOfferRules.DefaultPrice(sim.Content, "jewelry", TradeOfferMode.Sell), offer.Price);
        Assert.True(offer.LimitStock > 0 && offer.LimitStock < home.Capacity, $"limit {offer.LimitStock} of {home.Capacity}");
        Assert.True(home.TradeOffers.Count <= TradeOfferRules.Slots(sim.Content, home));
    }

    private const int MediumAiTradeInterval = IslandEconomyRTS.Simulation.Ai.MediumAi.TradeOfferIntervalSeconds;
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-061 part A: settlement trade menus and trading at foreign Trading Posts.</summary>
public class SettlementTradeTests
{
    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static int Price(GameSimulation sim, string resource, TradeOfferMode mode) => TradeOfferRules.DefaultPrice(sim.Content, resource, mode);

    /// <summary>Player 1's settlement at tier IV and a player 2 ship docked at it.</summary>
    private static (GameSimulation Sim, SettlementState S, ShipState Ship) ForeignDocked()
    {
        var sim = Sites.FoundedLargeStorage();
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        var s = Sites.Settlement(sim);
        var dock = MaritimeRules.SettlementDockTile(sim, s)!.Value;
        var ship = Sea.Spawn(sim, 2, dock.X + 0.5, dock.Y + 0.5);
        Sea.Dock(sim, 2, ship, s.Id);
        return (sim, s, ship);
    }

    [Fact]
    public void Slots_FollowTradingPostTier()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var goods = sim.Content.Resources.Where(r => !r.IsCurrency).Select(r => r.Id).Take(11).ToList();
        int[] expected = [4, 6, 8, 10];
        for (var tier = 1; tier <= 4; tier++)
        {
            Sites.SetTradingPostTier(sim, s, tier);
            s.TradeOffers.Clear();
            var slots = expected[tier - 1];
            Assert.Equal(slots, TradeOfferRules.Slots(sim.Content, s));
            for (var i = 0; i < slots; i++)
                Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, goods[i], TradeOfferMode.Sell, 5, Price(sim, goods[i], TradeOfferMode.Sell)));
            var extra = goods[slots];
            Assert.Equal(CommandRejectReason.LimitReached,
                sim.ExecuteNow(1, new SetTradeOfferCommand(s.Id, extra, TradeOfferMode.Sell, 5, Price(sim, extra, TradeOfferMode.Sell))).Reason);
            // Editing a listed good needs no free slot.
            Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, goods[0], TradeOfferMode.Buy, 10, Price(sim, goods[0], TradeOfferMode.Buy)));
            Assert.Equal(slots, s.TradeOffers.Count);
        }
    }

    [Fact]
    public void SetAndClear_EditInPlace_AndAreOwnerOnly()
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, 40, 12));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Buy, 30, 5));
        Assert.Equal(["wood", "tools"], s.TradeOffers.Select(o => o.Resource));
        var wood = TradeOfferRules.Find(s, "wood")!;
        Assert.Equal((TradeOfferMode.Buy, 30, 5), (wood.Mode, wood.LimitStock, wood.Price));

        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new SetTradeOfferCommand(s.Id, "food", TradeOfferMode.Sell, 5, 10)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new ClearTradeOfferCommand(s.Id, "wood")).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new SetTradeOfferCommand(999999, "food", TradeOfferMode.Sell, 5, 10)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new ClearTradeOfferCommand(s.Id, "food")).Reason);

        Sea.Ok(sim, 1, new ClearTradeOfferCommand(s.Id, "wood"));
        Assert.Equal(["tools"], s.TradeOffers.Select(o => o.Resource));
    }

    [Fact]
    public void SetTradeOffer_ValidatesGoodLimitAndPriceRange()
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var good = sim.Content.Traders[0].Goods.First(g => g.Resource == "tools");
        Assert.True(TradeOfferRules.TryPriceRange(sim.Content, "tools", out var min, out var max));
        Assert.Equal(good.SellPrice / 2, min);
        Assert.Equal(good.BuyPrice * 2, max);
        Assert.Equal(good.BuyPrice, TradeOfferRules.DefaultPrice(sim.Content, "tools", TradeOfferMode.Sell));
        Assert.Equal(good.SellPrice, TradeOfferRules.DefaultPrice(sim.Content, "tools", TradeOfferMode.Buy));

        Reject(new SetTradeOfferCommand(s.Id, "coins", TradeOfferMode.Sell, 5, 10));
        Reject(new SetTradeOfferCommand(s.Id, "nope", TradeOfferMode.Sell, 5, 10));
        Reject(new SetTradeOfferCommand(s.Id, "tools", (TradeOfferMode)7, 5, 10));
        Reject(new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Sell, -1, 10));
        Reject(new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Sell, s.Capacity + 1, 10));
        Reject(new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Sell, 5, min - 1));
        Reject(new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Sell, 5, max + 1));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Sell, s.Capacity, max));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, 0, min));

        void Reject(IGameCommand cmd) => Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, cmd).Reason);
    }

    [Fact]
    public void TradeCommands_RoundTripAsJson()
    {
        IGameCommand[] cmds =
        [
            new SetTradeOfferCommand(3, "wood", TradeOfferMode.Buy, 20, 7), new ClearTradeOfferCommand(3, "wood"),
            new BuyFromSettlementCommand(4, "tools", 5), new SellToSettlementCommand(4, "tools", 5),
        ];
        foreach (var cmd in cmds) Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd)));
    }

    [Fact]
    public void ForeignShip_DocksAtTradingPost_ButCannotLoadOrUnload()
    {
        var (sim, s, ship) = ForeignDocked();
        Assert.Equal(s.Id, ship.DockedAtId);
        Assert.Equal(ShipActivity.Docked, ship.Activity);
        Assert.Same(s, TradeOfferRules.DockedForeignSettlement(sim, ship));
        Assert.Equal(CommandRejectReason.NotDocked, sim.ExecuteNow(2, new LoadCargoCommand(ship.Id, "wood", 1)).Reason);
        MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), "wood", 5);
        Assert.Equal(CommandRejectReason.NotDocked, sim.ExecuteNow(2, new UnloadCargoCommand(ship.Id, "wood", 1)).Reason);
    }

    [Fact]
    public void Buy_MovesGoodsAndCoinsBetweenPlayers()
    {
        var (sim, s, ship) = ForeignDocked();
        var seller = sim.State.Players[1];
        var buyer = sim.State.Players[2];
        s.Inventory["wood"] = 50;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        var (sellerCoins, buyerCoins) = (seller.Treasury, buyer.Treasury);
        Assert.Equal(30, TradeOfferRules.MaxAmount(sim, ship, sim.Content.GetShip(ship.DefId), s, s.TradeOffers[0]));
        sim.DrainEvents();

        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 30));

        Assert.Equal(20, s.GetAmount("wood"));
        Assert.Equal(30, ship.CargoAmount("wood"));
        Assert.Equal(sellerCoins + 270, seller.Treasury);
        Assert.Equal(buyerCoins - 270, buyer.Treasury);
        Assert.Equal(270, seller.Finance.Lifetime.TradeIncome);
        Assert.Equal(270, buyer.Finance.Lifetime.TradeExpense);
        var events = sim.DrainEvents();
        Assert.Contains(events, e => e.Type == SimEventType.TradeExecuted && e.PlayerId == 2 && e.EntityId == ship.Id && e.Value == -30 && e.Message == "wood");
        Assert.Contains(events, e => e.Type == SimEventType.SettlementTradeExecuted && e.PlayerId == 1 && e.EntityId == s.Id && e.Value == 30);
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(2, new BuyFromSettlementCommand(ship.Id, "wood", 1)).Reason);
    }

    [Fact]
    public void Sell_MovesGoodsAndCoinsBetweenPlayers()
    {
        var (sim, s, ship) = ForeignDocked();
        var owner = sim.State.Players[1];
        var trader = sim.State.Players[2];
        s.Inventory["tools"] = 10;
        MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), "tools", 40);
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, 35, 15));
        var (ownerCoins, traderCoins) = (owner.Treasury, trader.Treasury);
        Assert.Equal(25, TradeOfferRules.MaxAmount(sim, ship, sim.Content.GetShip(ship.DefId), s, s.TradeOffers[0]));
        sim.DrainEvents();

        Sea.Ok(sim, 2, new SellToSettlementCommand(ship.Id, "tools", 25));

        Assert.Equal(35, s.GetAmount("tools"));
        Assert.Equal(15, ship.CargoAmount("tools"));
        Assert.Equal(ownerCoins - 375, owner.Treasury);
        Assert.Equal(traderCoins + 375, trader.Treasury);
        Assert.Equal(375, owner.Finance.Lifetime.TradeExpense);
        Assert.Equal(375, trader.Finance.Lifetime.TradeIncome);
        var events = sim.DrainEvents();
        Assert.Contains(events, e => e.Type == SimEventType.TradeExecuted && e.PlayerId == 2 && e.Value == 25);
        Assert.Contains(events, e => e.Type == SimEventType.SettlementTradeExecuted && e.PlayerId == 1 && e.Value == -25);
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(2, new SellToSettlementCommand(ship.Id, "tools", 1)).Reason);
    }

    [Fact]
    public void Trade_Rejections_LeaveStateUnchanged()
    {
        var (sim, s, ship) = ForeignDocked();
        var def = sim.Content.GetShip(ship.DefId);
        var p1 = sim.State.Players[1];
        var p2 = sim.State.Players[2];
        s.Inventory["wood"] = 50;
        s.Inventory["tools"] = 10;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, 40, 15));
        MaritimeRules.AddCargo(ship, def, "tools", 40);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);

        Assert.Equal(CommandRejectReason.NotOwner, Buy(1, "wood", 1));
        Assert.Equal(CommandRejectReason.InvalidArgument, Buy(2, "wood", 0));
        Assert.Equal(CommandRejectReason.InvalidArgument, Buy(2, "coins", 1));
        Assert.Equal(CommandRejectReason.NotAuthorized, Buy(2, "food", 1));  // no offer
        Assert.Equal(CommandRejectReason.NotAuthorized, Buy(2, "tools", 1)); // settlement buys tools, does not sell
        Assert.Equal(CommandRejectReason.NotAuthorized, Sell(2, "wood", 1)); // settlement sells wood, does not buy
        Assert.Equal(CommandRejectReason.LimitReached, Buy(2, "wood", 31));
        Assert.Equal(CommandRejectReason.LimitReached, Sell(2, "tools", 31));
        Assert.Equal(CommandRejectReason.CargoEmpty, Sell(2, "tools", 41));

        s.ReservedOut["wood"] = 25;
        Assert.Equal(CommandRejectReason.InsufficientResources, Buy(2, "wood", 26));
        s.ReservedOut.Remove("wood");

        var treasury2 = p2.Treasury;
        p2.Treasury = 8;
        Assert.Equal(CommandRejectReason.InsufficientFunds, Buy(2, "wood", 1));
        p2.Treasury = treasury2;
        var treasury1 = p1.Treasury;
        p1.Treasury = 14;
        Assert.Equal(CommandRejectReason.InsufficientFunds, Sell(2, "tools", 1));
        p1.Treasury = treasury1;

        s.ReservedIn["tools"] = s.Capacity - 10;
        Assert.Equal(CommandRejectReason.StorageFull, Sell(2, "tools", 1));
        s.ReservedIn.Remove("tools");

        MaritimeRules.AddCargo(ship, def, "food", MaritimeRules.FreeCargoSpace(ship, def, "food"));
        Assert.Equal(CommandRejectReason.CargoFull, Buy(2, "wood", 1));
        MaritimeRules.RemoveCargo(ship, "food", ship.CargoAmount("food"));

        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));

        // Own settlement: load instead.
        var own = Sites.Ship(sim, 1);
        Sea.Dock(sim, 1, own, s.Id);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new BuyFromSettlementCommand(own.Id, "wood", 1)).Reason);
        // Not docked.
        Sea.Ok(sim, 2, new MoveShipCommand([ship.Id], ship.X, ship.Y));
        Assert.Equal(0, ship.DockedAtId);
        Assert.Equal(CommandRejectReason.NotDocked, Buy(2, "wood", 1));

        CommandRejectReason Buy(int player, string res, int n) => sim.ExecuteNow(player, new BuyFromSettlementCommand(ship.Id, res, n)).Reason;
        CommandRejectReason Sell(int player, string res, int n) => sim.ExecuteNow(player, new SellToSettlementCommand(ship.Id, res, n)).Reason;
    }

    [Fact]
    public void MaxAmount_IsCappedByCoinsAndCargo()
    {
        var (sim, s, ship) = ForeignDocked();
        var def = sim.Content.GetShip(ship.DefId);
        s.Inventory["wood"] = 100;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 0, 10));
        sim.State.Players[2].Treasury = 95;
        Assert.Equal(9, TradeOfferRules.MaxAmount(sim, ship, def, s, s.TradeOffers[0]));
        sim.State.Players[2].Treasury = 100000;
        Assert.Equal(Math.Min(100, MaritimeRules.FreeCargoSpace(ship, def, "wood")), TradeOfferRules.MaxAmount(sim, ship, def, s, s.TradeOffers[0]));
        sim.State.Players[2].Treasury = -50;
        Assert.Equal(0, TradeOfferRules.MaxAmount(sim, ship, def, s, s.TradeOffers[0]));
    }

    [Fact]
    public void OffersAndForeignDocking_SurviveSave_AndContinueIdentically()
    {
        var (sim, s, ship) = ForeignDocked();
        s.Inventory["wood"] = 50;
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "wood", TradeOfferMode.Sell, 20, 9));
        Sea.Ok(sim, 1, new SetTradeOfferCommand(s.Id, "tools", TradeOfferMode.Buy, 40, 15));
        var loaded = Reload(sim);
        var ls = loaded.State.Settlements[s.Id];
        Assert.Equal(2, ls.TradeOffers.Count);
        Assert.Equal((TradeOfferMode.Buy, 40, 15), (ls.TradeOffers[1].Mode, ls.TradeOffers[1].LimitStock, ls.TradeOffers[1].Price));
        Assert.Equal(s.Id, loaded.State.Ships[ship.Id].DockedAtId);

        Sea.Ok(sim, 2, new BuyFromSettlementCommand(ship.Id, "wood", 10));
        Sea.Ok(loaded, 2, new BuyFromSettlementCommand(ship.Id, "wood", 10));
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}

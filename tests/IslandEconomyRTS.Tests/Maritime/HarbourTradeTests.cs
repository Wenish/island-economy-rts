using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

public class DockingCargoTests
{
    [Fact]
    public void DockAtOwnTradingPost_DocksAndEmitsArrival()
    {
        var sim = Sites.Founded();
        var ship = Sites.Ship(sim, 1);
        var s = Sites.Settlement(sim);
        sim.DrainEvents();
        Sea.Dock(sim, 1, ship, s.Id);
        Assert.Equal(ShipActivity.Docked, ship.Activity);
        Assert.Equal(0, ship.Speed);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.ShipArrived && e.EntityId == ship.Id && e.Value == s.Id);
        Assert.True(MaritimeRules.TryGetHarbour(sim, s.Id, out var h));
        Assert.True(WaterNavigation.For(sim).IsNavigable(h.DockTile));
    }

    [Fact]
    public void DockingQueue_RespectsSlots_FifoThenDocksWhenFree()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var slots = sim.Content.Balance.HarbourDockSlots;
        var ships = new List<ShipState> { Sites.Ship(sim, 1) };
        for (var i = 0; i < slots; i++) ships.Add(Sea.Spawn(sim, 1, 64.5, 38.5 + i * 2));
        foreach (var sh in ships) Sea.Ok(sim, 1, new MoveShipCommand([sh.Id], 0, 0, s.Id));
        Assert.True(Sea.RunUntil(sim, () => ships.Count(x => x.DockedAtId == s.Id) == slots && ships.Any(x => x.Activity == ShipActivity.WaitingForDock), 3000));
        var waiting = ships.Single(x => x.Activity == ShipActivity.WaitingForDock);
        Assert.Equal(0, waiting.DockedAtId);
        sim.RunTicks(50);
        Assert.Equal(ShipActivity.WaitingForDock, waiting.Activity);
        // One docked ship leaves → the waiting ship docks.
        var leaving = ships.First(x => x.DockedAtId == s.Id);
        Sea.Ok(sim, 1, new MoveShipCommand([leaving.Id], 75.5, 42.5));
        Assert.True(Sea.RunUntil(sim, () => waiting.DockedAtId == s.Id, 200));
    }

    [Fact]
    public void LoadAndUnload_MoveGoodsWithoutLossOrDuplication()
    {
        var sim = Sites.FoundedLargeStorage();
        var ship = Sites.Ship(sim, 1);
        var s = Sites.Settlement(sim);
        Sea.Dock(sim, 1, ship, s.Id);
        var wood = s.GetAmount("wood");
        Sea.Ok(sim, 1, new LoadCargoCommand(ship.Id, "wood", 60));
        Assert.Equal(wood - 60, s.GetAmount("wood"));
        Assert.Equal(60, ship.CargoAmount("wood"));
        Assert.Equal(2, ship.Cargo.Count(c => c.Resource == "wood")); // 50 per slot
        Sea.Ok(sim, 1, new UnloadCargoCommand(ship.Id, "wood", 25));
        Assert.Equal(wood - 35, s.GetAmount("wood"));
        Assert.Equal(35, ship.CargoAmount("wood"));
        Assert.Equal(wood, s.GetAmount("wood") + ship.CargoAmount("wood"));
    }

    [Fact]
    public void Cargo_Rejections_LeaveStateUnchanged()
    {
        var sim = Sites.FoundedLargeStorage();
        var ship = Sites.Ship(sim, 1);
        var s = Sites.Settlement(sim);
        // Not docked yet.
        Assert.Equal(CommandRejectReason.NotDocked, sim.ExecuteNow(1, new LoadCargoCommand(ship.Id, "wood", 5)).Reason);
        Sea.Dock(sim, 1, ship, s.Id);
        var wood = s.GetAmount("wood");
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new LoadCargoCommand(ship.Id, "wood", wood + 1)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new LoadCargoCommand(ship.Id, "wood", 0)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new LoadCargoCommand(ship.Id, "coins", 5)).Reason);
        Assert.Equal(CommandRejectReason.CargoEmpty, sim.ExecuteNow(1, new UnloadCargoCommand(ship.Id, "wood", 1)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new LoadCargoCommand(ship.Id, "wood", 1)).Reason);

        // Cargo full: fill all 4 slots with 50 each.
        s.Inventory["wood"] = 100;
        s.Inventory["tools"] = 100;
        Sea.Ok(sim, 1, new LoadCargoCommand(ship.Id, "wood", 100));
        Sea.Ok(sim, 1, new LoadCargoCommand(ship.Id, "tools", 100));
        Assert.Equal(CommandRejectReason.CargoFull, sim.ExecuteNow(1, new LoadCargoCommand(ship.Id, "food", 1)).Reason);

        // Storage full: inventory at capacity.
        s.Inventory["wood"] = s.Capacity;
        Assert.Equal(CommandRejectReason.StorageFull, sim.ExecuteNow(1, new UnloadCargoCommand(ship.Id, "wood", 1)).Reason);
        Assert.Equal(100, ship.CargoAmount("wood"));
        Assert.Equal(s.Capacity, s.GetAmount("wood"));
    }

    [Fact]
    public void Load_RespectsReservations()
    {
        var sim = Sites.Founded();
        var ship = Sites.Ship(sim, 1);
        var s = Sites.Settlement(sim);
        Sea.Dock(sim, 1, ship, s.Id);
        s.Inventory["wood"] = 30;
        s.ReservedOut["wood"] = 20;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new LoadCargoCommand(ship.Id, "wood", 11)).Reason);
        Sea.Ok(sim, 1, new LoadCargoCommand(ship.Id, "wood", 10));
    }
}

public class TraderTests
{
    private static (GameSimulation Sim, ShipState Ship, TraderState Trader) Docked()
    {
        var sim = Sites.NewSim();
        var ship = Sites.Ship(sim, 1);
        var trader = sim.State.Traders.Values.First();
        Sea.Dock(sim, 1, ship, trader.Id);
        return (sim, ship, trader);
    }

    [Fact]
    public void Buy_PaysPrice_TakesStock_BooksExpense()
    {
        var (sim, ship, trader) = Docked();
        var player = sim.State.Players[1];
        var price = sim.Content.FindTrader(trader.DefId)!.Goods.First(g => g.Resource == "tools").BuyPrice;
        var stock = trader.Stock["tools"];
        var coins = player.Treasury;
        var cargo = ship.CargoAmount("tools");
        Sea.Ok(sim, 1, new BuyGoodsCommand(ship.Id, "tools", 10));
        Assert.Equal(coins - 10 * price, player.Treasury);
        Assert.Equal(stock - 10, trader.Stock["tools"]);
        Assert.Equal(cargo + 10, ship.CargoAmount("tools"));
        Assert.Equal(10 * price, player.Finance.Lifetime.TradeExpense);
    }

    [Fact]
    public void Sell_PaysPlayer_AddsStock_BooksIncome()
    {
        var (sim, ship, trader) = Docked();
        var player = sim.State.Players[1];
        var good = sim.Content.FindTrader(trader.DefId)!.Goods.First(g => g.Resource == "wood");
        var stock = trader.Stock["wood"];
        var coins = player.Treasury;
        Sea.Ok(sim, 1, new SellGoodsCommand(ship.Id, "wood", 20));
        Assert.Equal(coins + 20 * good.SellPrice, player.Treasury);
        Assert.Equal(stock + 20, trader.Stock["wood"]);
        Assert.Equal(20 * good.SellPrice, player.Finance.Lifetime.TradeIncome);
    }

    [Fact]
    public void Trade_Rejections_LeaveStateUnchanged()
    {
        var sim0 = Sites.NewSim();
        var far = Sites.Ship(sim0, 1);
        Assert.Equal(CommandRejectReason.NotDocked, sim0.ExecuteNow(1, new BuyGoodsCommand(far.Id, "tools", 1)).Reason);

        var (sim, ship, trader) = Docked();
        var player = sim.State.Players[1];
        var good = sim.Content.FindTrader(trader.DefId)!.Goods.First(g => g.Resource == "wood");
        var treasury = player.Treasury;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new BuyGoodsCommand(ship.Id, "tools", trader.Stock["tools"] + 1)).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new BuyGoodsCommand(ship.Id, "coins", 1)).Reason);
        player.Treasury = 5;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new BuyGoodsCommand(ship.Id, "tools", 1)).Reason);
        player.Treasury = treasury;
        // Cargo: 80 wood in 2 slots, tools 30, food 20 → no room for 100 more tools.
        Assert.Equal(CommandRejectReason.CargoFull, sim.ExecuteNow(1, new BuyGoodsCommand(ship.Id, "tools", 25)).Reason);
        Assert.Equal(CommandRejectReason.CargoEmpty, sim.ExecuteNow(1, new SellGoodsCommand(ship.Id, "cloth", 1)).Reason);
        trader.Stock["wood"] = good.MaxStock;
        Assert.Equal(CommandRejectReason.StorageFull, sim.ExecuteNow(1, new SellGoodsCommand(ship.Id, "wood", 1)).Reason);
        Assert.Equal(treasury, player.Treasury);
        Assert.Equal(0, player.Finance.Lifetime.TradeIncome);
        Assert.Equal(0, player.Finance.Lifetime.TradeExpense);
    }

    [Fact]
    public void Restock_AddsPerMinute_UpToTheRestTarget()
    {
        var sim = Sites.NewSim();
        var trader = sim.State.Traders.Values.First();
        var def = sim.Content.FindTrader(trader.DefId)!;
        var tools = def.Goods.First(g => g.Resource == "tools");
        trader.Stock["tools"] = 0;
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal((int)tools.RestockPerMinute, trader.Stock["tools"]);
        sim.RunTicks(SimConstants.TicksPerMinute * 30);
        Assert.Equal(tools.MaxStock / 2, trader.Stock["tools"]);
    }

    /// <summary>DD-104: goods sold to the trader on top drain slowly back to the rest target and never below it.</summary>
    [Fact]
    public void Surplus_DrainsSlowly_DownToTheRestTarget()
    {
        var sim = Sites.NewSim();
        var trader = sim.State.Traders.Values.First();
        var tools = sim.Content.FindTrader(trader.DefId)!.Goods.First(g => g.Resource == "tools");
        trader.Stock["tools"] = tools.MaxStock;
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(tools.MaxStock - (int)(tools.RestockPerMinute * sim.Content.Balance.TraderSurplusDrainFactor), trader.Stock["tools"]);
        sim.RunTicks(SimConstants.TicksPerMinute * 30);
        Assert.Equal(TraderRestockSystem.RestTarget(sim.Content, tools), trader.Stock["tools"]);
    }

    /// <summary>DD-104: left alone for a long time, the trader still has every good to sell and room to buy it.</summary>
    [Fact]
    public void Trader_AlwaysReturnsToGoodsAndRoom_ForEveryGood()
    {
        var sim = Sites.NewSim();
        var trader = sim.State.Traders.Values.First();
        var goods = sim.Content.FindTrader(trader.DefId)!.Goods;
        for (var i = 0; i < goods.Count; i++) trader.Stock[goods[i].Resource] = i % 2 == 0 ? 0 : goods[i].MaxStock;
        sim.RunTicks(SimConstants.TicksPerMinute * 30);
        foreach (var g in goods)
        {
            Assert.True(MaritimeRules.TraderSupply(trader, g) > 0, $"{g.Resource}: nothing to sell");
            Assert.True(MaritimeRules.TraderDemand(trader, g) > 0, $"{g.Resource}: no room to buy");
        }
    }
}

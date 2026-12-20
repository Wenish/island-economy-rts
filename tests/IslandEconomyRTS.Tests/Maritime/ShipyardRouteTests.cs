using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

public class ShipyardTests
{
    /// <summary>Founded settlement with a completed, road-connected Small Shipyard at (56,45) (test setup bypasses
    /// the population unlock).</summary>
    private static (GameSimulation Sim, BuildingState Yard, SettlementState S) WithShipyard()
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var def = sim.Content.GetBuilding("small_shipyard");
        var yard = ConstructionRules.CreateBuilding(sim, def, 1, s.Id, new TilePos(56, 45), 0);
        Sea.Ok(sim, 1, new PlaceRoadCommand([new TilePos(57, 43), new TilePos(57, 44)]));
        Sites.CompleteAll(sim);
        sim.Tick();
        Assert.Equal(ConstructionState.Completed, yard.Construction);
        Assert.True(yard.IsRoadConnected);
        s.Inventory["wood"] = 100;
        s.Inventory["tools"] = 100;
        s.Inventory["cloth"] = 50;
        return (sim, yard, s);
    }

    [Fact]
    public void BuildShip_PaysCosts_Progresses_SpawnsOnFreeWater()
    {
        var (sim, yard, s) = WithShipyard();
        var shipDef = sim.Content.GetShip("small_trading_ship");
        var player = sim.State.Players[1];
        var coins = player.Treasury;
        var ships = sim.State.Ships.Count;
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, shipDef.Id));
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, shipDef.Id));
        Assert.Equal(coins - 2 * shipDef.BuildCost.Coins, player.Treasury);
        Assert.Equal(100 - 2 * 25, s.GetAmount("wood"));
        Assert.Equal(50 - 2 * 5, s.GetAmount("cloth"));
        Assert.Equal(2 * shipDef.BuildCost.Coins, player.Finance.Lifetime.ShipConstruction);
        var total = SimTime.SecondsToTicks(shipDef.BuildTimeSeconds);
        sim.RunTicks(total / 2);
        Assert.Equal(total - total / 2, yard.Shipyard!.Queue[0].TicksRemaining);
        Assert.Equal(total, yard.Shipyard.Queue[1].TicksRemaining); // only the head progresses
        sim.DrainEvents();
        sim.RunTicks(total);
        Assert.Equal(ships + 1, sim.State.Ships.Count);
        var built = sim.State.Ships.Values.Last();
        Assert.Equal(1, built.OwnerId);
        Assert.True(WaterNavigation.For(sim).IsNavigable(WaterNavigation.TileAt(built.X, built.Y)));
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.ShipBuilt && e.EntityId == built.Id);
        sim.RunTicks(total);
        Assert.Equal(ships + 2, sim.State.Ships.Count);
        var second = sim.State.Ships.Values.Last();
        var dx = second.X - built.X;
        var dy = second.Y - built.Y;
        Assert.True(dx * dx + dy * dy >= 1.0, "second ship spawned on top of the first");
    }

    [Fact]
    public void CancelShipBuild_RefundsPaidCosts()
    {
        var (sim, yard, s) = WithShipyard();
        var player = sim.State.Players[1];
        Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        sim.RunTicks(100);
        var order = yard.Shipyard!.Queue[0];
        var coins = player.Treasury;
        Sea.Ok(sim, 1, new CancelShipBuildCommand(yard.Id, order.OrderId));
        Assert.Empty(yard.Shipyard.Queue);
        Assert.Equal(coins + order.PaidCoins, player.Treasury);
        Assert.Equal(100, s.GetAmount("wood"));
        Assert.Equal(100, s.GetAmount("tools"));
        Assert.Equal(50, s.GetAmount("cloth"));
        Assert.Equal(0, player.Finance.Lifetime.ShipConstruction);
    }

    [Fact]
    public void BuildShip_Rejections_LeaveStateUnchanged()
    {
        var (sim, yard, s) = WithShipyard();
        var player = sim.State.Players[1];
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new BuildShipCommand(yard.Id, "small_trading_ship")).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new BuildShipCommand(s.TradingPostBuildingId, "small_trading_ship")).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new BuildShipCommand(yard.Id, "galleon")).Reason);
        s.Inventory["cloth"] = 4;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new BuildShipCommand(yard.Id, "small_trading_ship")).Reason);
        s.Inventory["cloth"] = 50;
        var treasury = player.Treasury;
        player.Treasury = 100;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new BuildShipCommand(yard.Id, "small_trading_ship")).Reason);
        player.Treasury = treasury;
        Assert.Empty(yard.Shipyard!.Queue);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new CancelShipBuildCommand(yard.Id, 12345)).Reason);
        player.Treasury = 1_000_000;
        s.Inventory["wood"] = 100; s.Inventory["tools"] = 100; s.Inventory["cloth"] = 100;
        var office = sim.Content.GetBuilding("harbour_office"); // DD-060: room in the fleet for a full queue
        ConstructionRules.OnCompleted(sim, ConstructionRules.CreateBuilding(sim, office, 1, s.Id, new TilePos(50, 48), 0), office);
        for (var i = 0; i < sim.Content.Balance.ShipyardMaxQueue; i++)
        {
            s.Inventory["wood"] = 100; s.Inventory["tools"] = 100; s.Inventory["cloth"] = 100;
            Sea.Ok(sim, 1, new BuildShipCommand(yard.Id, "small_trading_ship"));
        }
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new BuildShipCommand(yard.Id, "small_trading_ship")).Reason);
    }
}

public class TradeRouteTests
{
    private static RouteStopSpec Stop(int id, params CargoInstructionSpec[] ins) => new(RouteStopKind.Settlement, id, ins);

    [Fact]
    public void RouteCommands_Validate_AndManageAssignment()
    {
        var sim = Sites.Founded();
        var a = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        var trader = Sea.TraderId(sim);
        // Needs ≥ 2 stops, own settlements, known goods.
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new CreateTradeRouteCommand("x", [Stop(a.Id)])).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(2, new CreateTradeRouteCommand("x", [Stop(a.Id), new RouteStopSpec(RouteStopKind.Trader, trader, [])])).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new CreateTradeRouteCommand("x",
            [Stop(a.Id, new CargoInstructionSpec("diamonds", CargoAction.Load)), new RouteStopSpec(RouteStopKind.Trader, trader, [])])).Reason);
        Assert.Empty(sim.State.TradeRoutes);

        Sea.Ok(sim, 1, new CreateTradeRouteCommand("Supply", [Stop(a.Id, new CargoInstructionSpec("wood", CargoAction.Load, 10)),
            new RouteStopSpec(RouteStopKind.Trader, trader, [new CargoInstructionSpec("wood", CargoAction.Unload)])]));
        var route = sim.State.TradeRoutes.Values.Single();
        Assert.Equal("Supply", route.Name);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new DeleteTradeRouteCommand(route.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new AssignShipToRouteCommand(route.Id, Sites.Ship(sim, 2).Id)).Reason);

        Sea.Ok(sim, 1, new AssignShipToRouteCommand(route.Id, ship.Id));
        Assert.Equal(route.Id, ship.TradeRouteId);
        Assert.Equal([ship.Id], route.ShipIds);
        sim.Tick();
        Assert.True(ship.Orders.Count == 1 && ship.Orders[0].FromRoute);

        // Reorder via update: trader first.
        Sea.Ok(sim, 1, new UpdateTradeRouteCommand(route.Id, null, [new RouteStopSpec(RouteStopKind.Trader, trader, []), Stop(a.Id)]));
        Assert.Equal(RouteStopKind.Trader, route.Stops[0].Kind);

        Sea.Ok(sim, 1, new UnassignShipFromRouteCommand(ship.Id));
        Assert.Equal(0, ship.TradeRouteId);
        Assert.Empty(route.ShipIds);
        Assert.Empty(ship.Orders);
        sim.Tick();
        Assert.Contains(RouteWarning.NoShips, route.Warnings);

        Sea.Ok(sim, 1, new AssignShipToRouteCommand(route.Id, ship.Id));
        Sea.Ok(sim, 1, new DeleteTradeRouteCommand(route.Id));
        Assert.Empty(sim.State.TradeRoutes);
        Assert.Equal(0, ship.TradeRouteId);
    }

    [Fact]
    public void ManualOrder_SuspendsRouteShip_UntilResume()
    {
        var sim = Sites.Founded();
        var a = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        var trader = Sea.TraderId(sim);
        Sea.Ok(sim, 1, new CreateTradeRouteCommand(null, [Stop(a.Id), new RouteStopSpec(RouteStopKind.Trader, trader, [])]));
        var route = sim.State.TradeRoutes.Values.Single();
        Sea.Ok(sim, 1, new AssignShipToRouteCommand(route.Id, ship.Id));
        sim.RunTicks(5);
        Sea.Ok(sim, 1, new StopShipCommand([ship.Id]));
        Assert.True(ship.RouteSuspendedByManualOrder);
        sim.RunTicks(100);
        Assert.Empty(ship.Orders);
        Assert.Equal(route.Id, ship.TradeRouteId);

        Sea.Ok(sim, 1, new ResumeTradeRouteCommand(route.Id));
        Assert.False(ship.RouteSuspendedByManualOrder);
        sim.Tick();
        Assert.Single(ship.Orders);
        Assert.True(ship.Orders[0].FromRoute);

        Sea.Ok(sim, 1, new PauseTradeRouteCommand(route.Id));
        Assert.True(Sea.RunUntil(sim, () => ship.Orders.Count == 0, 3000));
        sim.RunTicks(200);
        Assert.Empty(ship.Orders); // paused: no new legs
    }

    [Fact]
    public void Route_WithTraderStops_BuysAndSells()
    {
        var sim = Sites.Founded();
        var a = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        var trader = sim.State.Traders.Values.First();
        var player = sim.State.Players[1];
        a.Inventory["wood"] = 100;
        Sea.Ok(sim, 1, new CreateTradeRouteCommand("Trade", [
            Stop(a.Id, new CargoInstructionSpec("wood", CargoAction.Load, 30), new CargoInstructionSpec("tools", CargoAction.Unload)),
            new RouteStopSpec(RouteStopKind.Trader, trader.Id, [new CargoInstructionSpec("wood", CargoAction.Unload), new CargoInstructionSpec("tools", CargoAction.Load, 5)]),
        ]));
        Sea.Ok(sim, 1, new AssignShipToRouteCommand(sim.State.TradeRoutes.Keys.Single(), ship.Id));
        Assert.True(Sea.RunUntil(sim, () => a.GetAmount("tools") > 27, 6000),
            $"tools never arrived: ship at {ship.X:F1},{ship.Y:F1} {ship.Activity} docked={ship.DockedAtId} stop={ship.RouteStopIndex} orders={ship.Orders.Count} " +
            $"cargo={string.Join(",", ship.Cargo.Select(c => c.Resource + ":" + c.Amount))} tools={a.GetAmount("tools")} warnings={string.Join(",", sim.State.TradeRoutes.Values.Single().Warnings)}");
        Assert.True(player.Finance.Lifetime.TradeIncome > 0);
        Assert.True(player.Finance.Lifetime.TradeExpense > 0);
    }
}

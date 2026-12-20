using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-061: offers an own idle ship for sale at <see cref="Price"/> coins, or withdraws the offer (null).</summary>
[GameCommand("setShipForSale")]
public sealed record SetShipForSaleCommand(int ShipId, int? Price) : IGameCommand
{
    public const int MaxPrice = 1_000_000;

    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, ShipId, out var ship, out _);
        if (!r.Success) return r;
        if (Price is null) return ship.SalePrice > 0 ? CommandResult.Ok : CommandResult.Fail(CommandRejectReason.InvalidState, "ship is not for sale");
        if (Price <= 0 || Price > MaxPrice) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"price must be in [1,{MaxPrice}]");
        if (!FleetRules.IsIdleForSale(sim, ship)) return CommandResult.Fail(CommandRejectReason.InvalidState, "ship must be idle (no route, orders or repair)");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Ships[ShipId].SalePrice = Price ?? 0;
}

/// <summary>DD-061: buys another player's ship that is for sale and idle. The buyer pays the asking price without
/// going into debt and needs room in the fleet limit (DD-060). The ship keeps its cargo, health and position; its
/// orders, route state and sale offer are cleared.</summary>
[GameCommand("buyShip")]
public sealed record BuyShipCommand(int ShipId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Ships.TryGetValue(ShipId, out var ship)) return CommandResult.Fail(CommandRejectReason.NotFound, $"ship {ShipId}");
        if (ship.OwnerId == playerId) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "own ship");
        if (ship.SalePrice <= 0) return CommandResult.Fail(CommandRejectReason.InvalidState, "ship is not for sale");
        if (!FleetRules.IsIdleForSale(sim, ship)) return CommandResult.Fail(CommandRejectReason.InvalidState, "ship is busy");
        if (!sim.State.Players.TryGetValue(playerId, out var buyer)) return CommandResult.Fail(CommandRejectReason.UnknownPlayer);
        if (buyer.Treasury < ship.SalePrice) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        if (FleetRules.FleetCount(sim, playerId) >= FleetRules.FleetLimit(sim, playerId))
            return CommandResult.Fail(CommandRejectReason.LimitReached, $"fleet limit {FleetRules.FleetLimit(sim, playerId)} reached");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var ship = sim.State.Ships[ShipId];
        var seller = ship.OwnerId;
        var price = ship.SalePrice;
        TradeRouteValidation.Unassign(sim, ship);
        MaritimeRules.StopShip(ship, manual: false);
        ship.OwnerId = playerId;
        ship.SalePrice = 0;
        ship.UpkeepRemainder = 0;
        FinanceRules.Book(sim, playerId, FinanceCategory.TradeExpense, price);
        FinanceRules.Book(sim, seller, FinanceCategory.TradeIncome, price);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipSold, seller) { EntityId = ship.Id, Value = price });
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ShipSold, playerId) { EntityId = ship.Id, Value = -price });
    }
}

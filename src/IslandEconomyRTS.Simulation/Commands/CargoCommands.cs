using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

internal static class CargoValidation
{
    public static CommandResult DockedAtOwnSettlement(GameSimulation sim, int playerId, int shipId, string resource, int amount,
        out ShipState ship, out ShipDefinition def, out SettlementState settlement)
    {
        settlement = null!;
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, shipId, out ship, out def);
        if (!r.Success) return r;
        if (!MaritimeRules.IsGood(sim, resource)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"resource {resource}");
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        var s = MaritimeRules.DockedOwnSettlement(sim, ship, playerId);
        if (s is null) return CommandResult.Fail(CommandRejectReason.NotDocked, "ship is not docked at your Trading Post");
        settlement = s;
        return CommandResult.Ok;
    }

    public static CommandResult DockedAtTrader(GameSimulation sim, int playerId, int shipId, string resource, int amount,
        out ShipState ship, out ShipDefinition def, out TraderState trader, out TraderGoodDefinition good)
    {
        trader = null!;
        good = null!;
        var r = MaritimeRules.ValidateOwnShip(sim, playerId, shipId, out ship, out def);
        if (!r.Success) return r;
        if (amount <= 0) return CommandResult.Fail(CommandRejectReason.InvalidArgument, "amount must be > 0");
        if (ship.DockedAtId == 0 || !sim.State.Traders.TryGetValue(ship.DockedAtId, out var t))
            return CommandResult.Fail(CommandRejectReason.NotDocked, "ship is not docked at a trader");
        var g = MaritimeRules.TraderGood(sim, t, resource);
        if (g is null) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"trader does not trade {resource}");
        trader = t;
        good = g;
        return CommandResult.Ok;
    }
}

/// <summary>Moves goods from the island inventory into the ship (docked at the player's own Trading Post).
/// All or nothing: the unreserved stock and the free cargo space must cover <see cref="Amount"/>.</summary>
[GameCommand("loadCargo")]
public sealed record LoadCargoCommand(int ShipId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = CargoValidation.DockedAtOwnSettlement(sim, playerId, ShipId, Resource, Amount, out var ship, out var def, out var settlement);
        if (!r.Success) return r;
        if (ConstructionRules.Available(settlement, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, Resource);
        if (MaritimeRules.FreeCargoSpace(ship, def, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        CargoValidation.DockedAtOwnSettlement(sim, playerId, ShipId, Resource, Amount, out var ship, out var def, out var settlement);
        ConstructionRules.RemoveFromInventory(settlement, Resource, Amount);
        MaritimeRules.AddCargo(ship, def, Resource, Amount);
    }
}

/// <summary>Moves goods from the ship into the island inventory (docked at the player's own Trading Post).
/// All or nothing: the cargo and the free storage capacity must cover <see cref="Amount"/>.</summary>
[GameCommand("unloadCargo")]
public sealed record UnloadCargoCommand(int ShipId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = CargoValidation.DockedAtOwnSettlement(sim, playerId, ShipId, Resource, Amount, out var ship, out _, out var settlement);
        if (!r.Success) return r;
        if (ship.CargoAmount(Resource) < Amount) return CommandResult.Fail(CommandRejectReason.CargoEmpty, Resource);
        if (ConstructionRules.FreeCapacity(settlement, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.StorageFull, Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        CargoValidation.DockedAtOwnSettlement(sim, playerId, ShipId, Resource, Amount, out var ship, out _, out var settlement);
        MaritimeRules.RemoveCargo(ship, Resource, Amount);
        ConstructionRules.AddToInventory(settlement, Resource, Amount);
    }
}

/// <summary>Buys goods from the neutral trader the ship is docked at: trader stock, treasury (no debt for
/// purchases) and cargo space must cover the full amount. Booked as trade expense.</summary>
[GameCommand("buyGoods")]
public sealed record BuyGoodsCommand(int ShipId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = CargoValidation.DockedAtTrader(sim, playerId, ShipId, Resource, Amount, out var ship, out var def, out var trader, out var good);
        if (!r.Success) return r;
        if (trader.Stock.GetOrDefault(Resource) < Amount) return CommandResult.Fail(CommandRejectReason.InsufficientResources, "trader stock");
        if ((long)Amount * good.BuyPrice > sim.State.Players[playerId].Treasury) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        if (MaritimeRules.FreeCargoSpace(ship, def, Resource) < Amount) return CommandResult.Fail(CommandRejectReason.CargoFull);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        CargoValidation.DockedAtTrader(sim, playerId, ShipId, Resource, Amount, out var ship, out var def, out var trader, out var good);
        MaritimeRules.Buy(sim, sim.State.Players[playerId], ship, def, trader, good, Amount);
    }
}

/// <summary>Sells goods from the ship to the neutral trader it is docked at (good must be sellable; the trader
/// accepts up to its max stock). Booked as trade income.</summary>
[GameCommand("sellGoods")]
public sealed record SellGoodsCommand(int ShipId, string Resource, int Amount) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        var r = CargoValidation.DockedAtTrader(sim, playerId, ShipId, Resource, Amount, out var ship, out _, out var trader, out var good);
        if (!r.Success) return r;
        if (!good.PlayerCanSell) return CommandResult.Fail(CommandRejectReason.NotAuthorized, "trader does not buy this good");
        if (ship.CargoAmount(Resource) < Amount) return CommandResult.Fail(CommandRejectReason.CargoEmpty, Resource);
        if (trader.Stock.GetOrDefault(Resource) + Amount > good.MaxStock) return CommandResult.Fail(CommandRejectReason.StorageFull, "trader stock full");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        CargoValidation.DockedAtTrader(sim, playerId, ShipId, Resource, Amount, out var ship, out _, out var trader, out var good);
        MaritimeRules.Sell(sim, sim.State.Players[playerId], ship, trader, good, Amount);
    }
}

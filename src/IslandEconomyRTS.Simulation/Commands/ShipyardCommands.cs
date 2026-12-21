using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Queues a ship at a completed own shipyard. The full cost is paid on queueing: coins from the treasury
/// (no debt), goods from the shipyard's island inventory (unreserved stock). Queue length ≤ balance.shipyardMaxQueue.
/// Progress and spawn: <see cref="ShipyardSystem"/>.</summary>
[GameCommand("buildShip")]
public sealed record BuildShipCommand(int ShipyardId, string ShipDefId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out BuildingState yard, out ShipDefinition ship, out SettlementState settlement)
    {
        ship = null!;
        settlement = null!;
        if (!sim.State.Buildings.TryGetValue(ShipyardId, out yard!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {ShipyardId}");
        if (yard.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var yardDef = sim.Content.FindBuilding(yard.DefId);
        if (yard.Shipyard is null || yardDef is null) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a shipyard");
        if (yard.Construction != ConstructionState.Completed) return CommandResult.Fail(CommandRejectReason.InvalidState, "under construction");
        if (!yardDef.BuildableShips.Contains(ShipDefId)) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"cannot build {ShipDefId}");
        var def = sim.Content.FindShip(ShipDefId);
        if (def is null) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"unknown ship {ShipDefId}");
        ship = def;
        if (def.Unlock is { } unlock && ConstructionRules.PlayerResidentsAtOrAbove(sim, playerId, unlock.TierId) < unlock.MinResidents)
            return CommandResult.Fail(CommandRejectReason.NotUnlocked, $"{ShipDefId} needs {unlock.MinResidents} {unlock.TierId}");
        if (yard.Shipyard.Queue.Count >= sim.Content.Balance.ShipyardMaxQueue) return CommandResult.Fail(CommandRejectReason.LimitReached, "shipyard queue full");
        var limit = FleetRules.FleetLimit(sim, playerId);
        if (FleetRules.FleetCount(sim, playerId) >= limit)
            return CommandResult.Fail(CommandRejectReason.LimitReached, $"fleet limit {limit} reached (build a harbour office)");
        if (!sim.State.Settlements.TryGetValue(yard.SettlementId, out settlement!)) return CommandResult.Fail(CommandRejectReason.InvalidState, "no settlement");
        if (sim.State.Players[playerId].Treasury < def.BuildCost.Coins) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        foreach (var g in def.BuildCost.Goods)
            if (ConstructionRules.Available(settlement, g.Resource) < g.Amount)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var yard, out var def, out var settlement);
        FinanceRules.Book(sim, playerId, FinanceCategory.ShipConstruction, def.BuildCost.Coins);
        var order = new ShipBuildOrder
        {
            OrderId = sim.State.AllocateEntityId(),
            ShipDefId = def.Id,
            TotalTicks = FleetRules.BuildTicks(sim.Content.GetBuilding(yard.DefId), def),
            PaidCoins = def.BuildCost.Coins,
        };
        order.TicksRemaining = order.TotalTicks;
        foreach (var g in def.BuildCost.Goods)
        {
            ConstructionRules.RemoveFromInventory(settlement, g.Resource, g.Amount);
            order.PaidGoods.Add(new ResourceAmountState { Resource = g.Resource, Amount = g.Amount });
        }
        yard.Shipyard!.Queue.Add(order);
    }
}

/// <summary>DD-060: queues a repair of an own damaged ship at a completed own shipyard within the ship's docking
/// range. Pays the missing-health share of the ship's repair cost on queueing (coins from the treasury, goods from
/// the shipyard's island). The order progresses only while the ship stays in range; on completion health = max.
/// Repairs share the build queue and do not count towards the fleet limit.</summary>
[GameCommand("repairShip")]
public sealed record RepairShipCommand(int ShipId, int ShipyardId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out ShipState ship, out ShipDefinition shipDef,
        out BuildingState yard, out SettlementState settlement)
    {
        shipDef = null!;
        yard = null!;
        settlement = null!;
        if (!sim.State.Ships.TryGetValue(ShipId, out ship!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"ship {ShipId}");
        if (ship.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (!sim.State.Buildings.TryGetValue(ShipyardId, out yard!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {ShipyardId}");
        if (yard.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var yardDef = sim.Content.FindBuilding(yard.DefId);
        if (yard.Shipyard is null || yardDef is null || yard.IsRuin) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a shipyard");
        if (yard.Construction != ConstructionState.Completed) return CommandResult.Fail(CommandRejectReason.InvalidState, "under construction");
        if (sim.Content.FindShip(ship.DefId) is not { } def) return CommandResult.Fail(CommandRejectReason.InvalidState, "unknown ship type");
        shipDef = def;
        if (ship.Health >= def.MaxHealth) return CommandResult.Fail(CommandRejectReason.InvalidState, "ship is not damaged");
        if (FleetRules.RepairQueued(sim, ship.Id)) return CommandResult.Fail(CommandRejectReason.InvalidState, "repair already queued");
        if (!FleetRules.InRepairRange(ship, def, yard, yardDef)) return CommandResult.Fail(CommandRejectReason.OutOfRange, "ship is not at the shipyard");
        if (yard.Shipyard.Queue.Count >= sim.Content.Balance.ShipyardMaxQueue) return CommandResult.Fail(CommandRejectReason.LimitReached, "shipyard queue full");
        if (!sim.State.Settlements.TryGetValue(yard.SettlementId, out settlement!)) return CommandResult.Fail(CommandRejectReason.InvalidState, "no settlement");
        var (coins, goods) = FleetRules.RepairCost(ship, def);
        if (sim.State.Players[playerId].Treasury < coins) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        foreach (var g in goods)
            if (ConstructionRules.Available(settlement, g.Resource) < g.Amount)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var ship, out var def, out var yard, out var settlement);
        var (coins, goods) = FleetRules.RepairCost(ship, def);
        FinanceRules.Book(sim, playerId, FinanceCategory.ShipConstruction, coins);
        var order = new ShipBuildOrder
        {
            OrderId = sim.State.AllocateEntityId(),
            Kind = ShipyardOrderKind.Repair,
            ShipId = ship.Id,
            ShipDefId = def.Id,
            TotalTicks = FleetRules.RepairTicks(ship, def, sim.Content.GetBuilding(yard.DefId)),
            PaidCoins = coins,
        };
        order.TicksRemaining = order.TotalTicks;
        foreach (var g in goods)
        {
            ConstructionRules.RemoveFromInventory(settlement, g.Resource, g.Amount);
            order.PaidGoods.Add(new ResourceAmountState { Resource = g.Resource, Amount = g.Amount });
        }
        yard.Shipyard!.Queue.Add(order);
    }
}

/// <summary>Cancels a queued or in-progress ship order. Refund = floor(balance.shipBuildCancelRefundFraction × paid)
/// for coins and each good (goods back into the island inventory up to capacity; overflow is lost).</summary>
[GameCommand("cancelShipBuild")]
public sealed record CancelShipBuildCommand(int ShipyardId, int OrderId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(ShipyardId, out var yard)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {ShipyardId}");
        if (yard.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (yard.Shipyard is null) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a shipyard");
        if (yard.Shipyard.Queue.All(o => o.OrderId != OrderId)) return CommandResult.Fail(CommandRejectReason.NotFound, $"order {OrderId}");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var yard = sim.State.Buildings[ShipyardId];
        var index = yard.Shipyard!.Queue.FindIndex(o => o.OrderId == OrderId);
        var order = yard.Shipyard.Queue[index];
        yard.Shipyard.Queue.RemoveAt(index);
        var fraction = sim.Content.Balance.ShipBuildCancelRefundFraction;
        var player = sim.State.Players[playerId];
        var coins = (int)Math.Floor(order.PaidCoins * fraction);
        MaritimeRules.RefundShipConstruction(player, coins);
        if (sim.State.Settlements.TryGetValue(yard.SettlementId, out var settlement))
            foreach (var g in order.PaidGoods)
                ConstructionRules.AddToInventory(settlement, g.Resource, (int)Math.Floor(g.Amount * fraction));
    }
}

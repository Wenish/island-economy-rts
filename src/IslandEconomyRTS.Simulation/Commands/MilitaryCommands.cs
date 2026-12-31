using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-071: queues <see cref="Count"/> units (1..unitsPerOrder of the castle) at an own completed castle. The unit
/// must be unlocked, the unit limit holds with all queued training, the queue holds at most
/// units.trainingQueueMax orders, and the whole cost is paid at once: coins from the treasury, weapons from the
/// castle's island inventory. Progress and spawn: <see cref="TrainingSystem"/>.</summary>
[GameCommand("trainUnits")]
public sealed record TrainUnitsCommand(int BuildingId, string UnitDefId, int Count) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out BuildingState castle, out BuildingDefinition castleDef,
        out UnitDefinition unit, out SettlementState settlement)
    {
        castleDef = null!;
        unit = null!;
        settlement = null!;
        if (!sim.State.Buildings.TryGetValue(BuildingId, out castle!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (castle.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (sim.Content.FindBuilding(castle.DefId) is not { TrainsUnits: true } def || castle.IsRuin)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a castle");
        castleDef = def;
        if (castle.Construction != ConstructionState.Completed) return CommandResult.Fail(CommandRejectReason.InvalidState, "under construction");
        if (sim.Content.FindUnit(UnitDefId) is not { FactionOnly: null } u) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"unknown unit {UnitDefId}");
        unit = u;
        if (Count < 1 || Count > def.UnitsPerOrder) return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"count 1..{def.UnitsPerOrder}");
        if (!UnitRules.IsUnlocked(sim, playerId, u)) return CommandResult.Fail(CommandRejectReason.NotUnlocked, $"{u.Id} is not unlocked yet");
        var mil = UnitRules.Military(sim);
        if ((castle.Training?.Count ?? 0) >= mil.TrainingQueueMax) return CommandResult.Fail(CommandRejectReason.LimitReached, "training queue full");
        if (UnitRules.CountUnitsWithTraining(sim.State, playerId) + Count > mil.MaxUnitsPerPlayer)
            return CommandResult.Fail(CommandRejectReason.LimitReached, $"unit limit {mil.MaxUnitsPerPlayer} reached");
        if (!sim.State.Settlements.TryGetValue(castle.SettlementId, out settlement!)) return CommandResult.Fail(CommandRejectReason.InvalidState, "no settlement");
        if (sim.State.Players[playerId].Treasury < (long)u.Cost.Coins * Count) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        foreach (var g in u.Cost.Goods)
            if (ConstructionRules.Available(settlement, g.Resource) < g.Amount * Count)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var castle, out var castleDef, out var unit, out var settlement);
        FinanceRules.Book(sim, playerId, FinanceCategory.Construction, (double)unit.Cost.Coins * Count);
        var ticks = Math.Max(1, SimTime.SecondsToTicks(castleDef.TrainSecondsPerUnit));
        var order = new UnitTrainingOrder
        {
            UnitDefId = unit.Id,
            Remaining = Count,
            TicksRemaining = ticks,
            TicksPerUnit = ticks,
            CoinsPerUnit = unit.Cost.Coins,
        };
        foreach (var g in unit.Cost.Goods)
        {
            ConstructionRules.RemoveFromInventory(settlement, g.Resource, g.Amount * Count);
            order.GoodsPerUnit.Add(new ResourceAmountState { Resource = g.Resource, Amount = g.Amount });
        }
        (castle.Training ??= []).Add(order);
    }
}

/// <summary>DD-071: cancels the training order at <see cref="QueueIndex"/> of an own castle and refunds the coins and
/// weapons of its units not yet trained in full (weapons only as far as the island storage has room).</summary>
[GameCommand("cancelTraining")]
public sealed record CancelTrainingCommand(int BuildingId, int QueueIndex) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var castle)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (castle.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (castle.Training is null || QueueIndex < 0 || QueueIndex >= castle.Training.Count)
            return CommandResult.Fail(CommandRejectReason.NotFound, $"training order {QueueIndex}");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var castle = sim.State.Buildings[BuildingId];
        var order = castle.Training![QueueIndex];
        castle.Training.RemoveAt(QueueIndex);
        if (castle.Training.Count == 0) castle.Training = null;
        var player = sim.State.Players[playerId];
        var coins = order.CoinsPerUnit * order.Remaining;
        player.Treasury += coins;
        player.Finance.CurrentWindow.Construction -= coins;
        player.Finance.Lifetime.Construction -= coins;
        if (sim.State.Settlements.TryGetValue(castle.SettlementId, out var settlement))
            foreach (var g in order.GoodsPerUnit)
                ConstructionRules.AddToInventory(settlement, g.Resource, g.Amount * order.Remaining);
    }
}

/// <summary>DD-071: sends own wounded units on land to an own completed doctor or castle (<see cref="BuildingDefinition.Heals"/>)
/// in their land area; units at full health are left out. They walk to the free ground next to it and enter
/// (<see cref="HealingRules"/>).</summary>
[GameCommand("healUnits")]
public sealed record HealUnitsCommand(IReadOnlyList<int> UnitIds, int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Plan(sim, playerId, null);

    private CommandResult Plan(GameSimulation sim, int playerId, List<UnitState>? output)
    {
        var check = UnitRules.CheckUnits(sim, playerId, UnitIds);
        if (!check.Success) return check;
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var building)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (building.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (!HealingRules.IsHealingBuilding(sim, building, playerId, out var def))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a completed doctor or castle");
        var wounded = 0;
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            if (unit.Health >= UnitRules.Def(sim, unit).MaxHealth) continue;
            wounded++;
            if (HealingRules.Entry(sim, unit, building, def) is null)
                return CommandResult.Fail(CommandRejectReason.Unreachable, $"unit {id} cannot reach the building");
            output?.Add(unit);
        }
        return wounded == 0 ? CommandResult.Fail(CommandRejectReason.InvalidState, "no wounded units") : CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var plan = new List<UnitState>();
        Plan(sim, playerId, plan);
        var building = sim.State.Buildings[BuildingId];
        var def = sim.Content.GetBuilding(building.DefId);
        foreach (var unit in plan)
        {
            UnitRules.Stop(unit);
            HealingRules.Approach(sim, unit, building, def);
        }
    }
}

/// <summary>DD-071: own units on land disappear at once. A unit standing in the territory of an own settlement returns
/// units.dismissWeaponRefundFraction of its weapons (rounded down) to that island's storage, as far as there is room.
/// Coins are not refunded.</summary>
[GameCommand("dismissUnits")]
public sealed record DismissUnitsCommand(IReadOnlyList<int> UnitIds) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => UnitRules.CheckUnits(sim, playerId, UnitIds);

    public void Execute(GameSimulation sim, int playerId)
    {
        var fraction = UnitRules.Military(sim).DismissWeaponRefundFraction;
        foreach (var id in UnitIds.OrderBy(i => i))
        {
            var unit = sim.State.Units[id];
            var def = UnitRules.Def(sim, unit);
            var settlementId = sim.Grid.TerritoryAt(unit.Tile);
            if (settlementId != 0 && sim.State.Settlements.TryGetValue(settlementId, out var settlement) && settlement.OwnerId == playerId)
                foreach (var g in def.Cost.Goods)
                    ConstructionRules.AddToInventory(settlement, g.Resource, (int)Math.Floor(g.Amount * fraction));
            sim.State.Units.Remove(id);
        }
    }
}

/// <summary>DD-071: opens or closes an own gate. A closed gate blocks everyone, its owner included; own units standing
/// in it step out to the nearest passable tile. DD-161: it also cuts the road below it for carts and workers.</summary>
[GameCommand("setGateOpen")]
public sealed record SetGateOpenCommand(int BuildingId, bool Open) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var gate)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (gate.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (sim.Content.FindBuilding(gate.DefId) is not { Gate: true }) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a gate");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var gate = sim.State.Buildings[BuildingId];
        if (gate.GateClosed == !Open) return;
        gate.GateClosed = !Open;
        sim.Grid.BuildingStateChanged();
        if (Open) return;
        var nav = LandNavigation.For(sim);
        foreach (var unit in sim.State.Units.Values)
        {
            if (!unit.IsOnLand || sim.Grid.BuildingAt(unit.Tile) != gate.Id) continue;
            var island = UnitRules.IslandIndex(sim, unit);
            if (island < 0 || nav.NearestPassable(unit.X, unit.Y, LandNavigation.TargetSnapRadius, unit.OwnerId, island) is not { } free) continue;
            unit.X = free.X + 0.5;
            unit.Y = free.Y + 0.5;
            if (unit.Orders.Count > 0) UnitRules.RequestPath(sim, unit);
        }
    }
}

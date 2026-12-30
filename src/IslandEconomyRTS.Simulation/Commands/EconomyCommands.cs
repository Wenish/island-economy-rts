using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>Upgrades an own residence to the next tier in place (same entity id). Requirements:
/// <see cref="PopulationRules.GetUpgradeBlockers"/>; cost from the treasury (must cover it) and the island
/// inventory.</summary>
[GameCommand("upgradeResidence")]
public sealed record UpgradeResidenceCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var blockers = PopulationRules.GetUpgradeBlockers(sim, b);
        if ((blockers & (UpgradeBlockers.NotResidence | UpgradeBlockers.MaxTier)) != 0 || !PopulationRules.UpgradeKeepsFootprint(sim, b))
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, blockers.ToString());
        if ((blockers & (UpgradeBlockers.UnderConstruction | UpgradeBlockers.NotEnoughResidents | UpgradeBlockers.LowHappiness | UpgradeBlockers.NeedsUnmet)) != 0)
            return CommandResult.Fail(CommandRejectReason.InvalidState, blockers.ToString());
        if ((blockers & UpgradeBlockers.MaterialLocked) != 0) return CommandResult.Fail(CommandRejectReason.InvalidState, blockers.ToString());
        if ((blockers & UpgradeBlockers.InsufficientFunds) != 0) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        if ((blockers & UpgradeBlockers.MissingGoods) != 0) return CommandResult.Fail(CommandRejectReason.InsufficientResources);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        PopulationRules.Upgrade(sim, sim.State.Buildings[BuildingId]);
        ConstructionRules.RecordBuildingUnlocks(sim, sim.State.Players[playerId]);
    }
}

/// <summary>Turns automatic upgrading of an own residence on/off (applied in the population interval).</summary>
[GameCommand("setAutoUpgrade")]
public sealed record SetAutoUpgradeCommand(int BuildingId, bool Enabled) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (b.Residence is null) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a residence");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Buildings[BuildingId].Residence!.AutoUpgrade = Enabled;
}

/// <summary>Sets the tax rate (percent) of a population tier for the issuing player. Must lie within
/// balance.taxRate min..max on a step boundary (min + k × step). Affects happiness (PopulationRules).</summary>
[GameCommand("setTaxRate")]
public sealed record SetTaxRateCommand(string TierId, int Percent) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (sim.Content.FindTier(TierId) is null) return CommandResult.Fail(CommandRejectReason.NotFound, $"tier {TierId}");
        var tax = sim.Content.Balance.TaxRate;
        if (Percent < tax.MinPercent || Percent > tax.MaxPercent || (tax.StepPercent > 0 && (Percent - tax.MinPercent) % tax.StepPercent != 0))
            return CommandResult.Fail(CommandRejectReason.InvalidArgument, $"tax rate {Percent}%");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Players[playerId].TaxRates[TierId] = Percent;
}

/// <summary>Enables/disables an own production, public, storage or maritime building. Disabled buildings do
/// not produce, provide no service, get no input deliveries (stored output is still collected) and cost
/// balance.disabledUpkeepFraction of their upkeep. Residences and warehouses cannot be disabled.</summary>
[GameCommand("setBuildingEnabled")]
public sealed record SetBuildingEnabledCommand(int BuildingId, bool Enabled) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var def = sim.Content.FindBuilding(b.DefId);
        if (def is null) return CommandResult.Fail(CommandRejectReason.NotFound, b.DefId);
        if (def.IsResidence || def.IsWarehouse) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "cannot be disabled");
        if (b.IsRuin) return CommandResult.Fail(CommandRejectReason.InvalidState, "ruin"); // DD-049
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var b = sim.State.Buildings[BuildingId];
        b.Enabled = Enabled;
        if (!Enabled && b.Construction == ConstructionState.Completed) b.Status = ProductionStatus.Disabled;
    }
}

/// <summary>DD-055: blocks or allows cart pickup at an own production building (Anno "Abholung sperren").
/// Carts leave its output alone; processor carriers in reach (DD-009) still fetch from it, so a blocked
/// producer can feed a dedicated processor next to it.</summary>
[GameCommand("setPickupBlocked")]
public sealed record SetPickupBlockedCommand(int BuildingId, bool Blocked) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var def = sim.Content.FindBuilding(b.DefId);
        if (def is null) return CommandResult.Fail(CommandRejectReason.NotFound, b.DefId);
        if (def.Recipe is not { Outputs.Count: > 0 }) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "no production output");
        if (b.IsRuin) return CommandResult.Fail(CommandRejectReason.InvalidState, "ruin");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Buildings[BuildingId].PickupBlocked = Blocked;
}

/// <summary>DD-080: toggles automatic free tree planting on an own forester (default off). When enabled, the
/// forester plants saplings on empty tiles in its harvest radius whenever no grown tree is ready to fell.</summary>
[GameCommand("setAutoPlant")]
public sealed record SetAutoPlantCommand(int BuildingId, bool Enabled) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        var def = sim.Content.FindBuilding(b.DefId);
        if (def is null) return CommandResult.Fail(CommandRejectReason.NotFound, b.DefId);
        if (def.Harvest?.Target != Content.HarvestTarget.Tree) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a tree harvester");
        if (b.IsRuin) return CommandResult.Fail(CommandRejectReason.InvalidState, "ruin");
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Buildings[BuildingId].AutoPlant = Enabled;
}

/// <summary>DD-055: locks or unlocks the building material (goods of residence upgrade costs) of an own
/// settlement. While locked, no residence of the settlement upgrades if its upgrade costs goods
/// (<see cref="UpgradeBlockers.MaterialLocked"/>), so wood, bricks and tools stay available for construction.</summary>
[GameCommand("setBuildingMaterialLock")]
public sealed record SetBuildingMaterialLockCommand(int SettlementId, bool Locked) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Settlements.TryGetValue(SettlementId, out var s)) return CommandResult.Fail(CommandRejectReason.NotFound, $"settlement {SettlementId}");
        if (s.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => sim.State.Settlements[SettlementId].BuildingMaterialLocked = Locked;
}

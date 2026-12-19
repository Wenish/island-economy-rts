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
        if ((blockers & UpgradeBlockers.InsufficientFunds) != 0) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        if ((blockers & UpgradeBlockers.MissingGoods) != 0) return CommandResult.Fail(CommandRejectReason.InsufficientResources);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId) => PopulationRules.Upgrade(sim, sim.State.Buildings[BuildingId]);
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

using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-069: repairs an own damaged attackable building (watchtower). Pays the missing-health share of its
/// defense repair cost on issue (coins from the treasury, no debt; goods from the building's island inventory); the
/// health returns evenly over the missing-health share of the repair time (<see cref="BuildingCombatRules"/>).
/// Rejected while a repair is already running.</summary>
[GameCommand("repairBuilding")]
public sealed record RepairBuildingCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => Check(sim, playerId, out _, out _, out _);

    private CommandResult Check(GameSimulation sim, int playerId, out BuildingState building, out BuildingDefinition def,
        out SettlementState settlement)
    {
        def = null!;
        settlement = null!;
        if (!sim.State.Buildings.TryGetValue(BuildingId, out building!)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (building.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (!BuildingCombatRules.IsAttackable(sim, building, out def)) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "building cannot be repaired");
        if (building.Damage <= 0) return CommandResult.Fail(CommandRejectReason.InvalidState, "building is not damaged");
        if (BuildingCombatRules.IsRepairing(building)) return CommandResult.Fail(CommandRejectReason.InvalidState, "repair already running");
        if (!sim.State.Settlements.TryGetValue(building.SettlementId, out settlement!)) return CommandResult.Fail(CommandRejectReason.InvalidState, "no settlement");
        var (coins, goods) = BuildingCombatRules.RepairCost(def, building);
        if (sim.State.Players[playerId].Treasury < coins) return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        foreach (var g in goods)
            if (ConstructionRules.Available(settlement, g.Resource) < g.Amount)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        Check(sim, playerId, out var building, out var def, out var settlement);
        var (coins, goods) = BuildingCombatRules.RepairCost(def, building);
        FinanceRules.Book(sim, playerId, FinanceCategory.Construction, coins);
        foreach (var g in goods) ConstructionRules.RemoveFromInventory(settlement, g.Resource, g.Amount);
        BuildingCombatRules.StartRepair(def, building);
    }
}

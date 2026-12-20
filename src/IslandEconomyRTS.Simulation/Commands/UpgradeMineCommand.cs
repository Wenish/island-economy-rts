using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-056: upgrades an own mine in place (instant): iron mine → large iron mine → deep iron mine.
/// Requirements and cost: <see cref="MineRules.CheckUpgrade"/>.</summary>
[GameCommand("upgradeMine")]
public sealed record UpgradeMineCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (sim.Content.FindBuilding(b.DefId)?.Mining is null) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a mine");
        return MineRules.CheckUpgrade(sim, playerId, b);
    }

    public void Execute(GameSimulation sim, int playerId) => MineRules.Upgrade(sim, playerId, sim.State.Buildings[BuildingId]);
}

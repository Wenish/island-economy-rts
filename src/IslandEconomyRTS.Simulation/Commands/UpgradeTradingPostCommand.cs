using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Commands;

/// <summary>DD-034: upgrades an own Trading Post to the next tier in place (instant). Requirements and cost:
/// <see cref="TradingPostRules.CheckUpgrade"/>; the new tier raises the base storage capacity of the settlement.</summary>
[GameCommand("upgradeTradingPost")]
public sealed record UpgradeTradingPostCommand(int BuildingId) : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId)
    {
        if (!sim.State.Buildings.TryGetValue(BuildingId, out var b)) return CommandResult.Fail(CommandRejectReason.NotFound, $"building {BuildingId}");
        if (b.OwnerId != playerId) return CommandResult.Fail(CommandRejectReason.NotOwner);
        if (sim.Content.FindBuilding(b.DefId) is not { IsSettlementCore: true }
            || !sim.State.Settlements.TryGetValue(b.SettlementId, out var s) || s.TradingPostBuildingId != b.Id)
            return CommandResult.Fail(CommandRejectReason.InvalidTarget, "not a Trading Post");
        return TradingPostRules.CheckUpgrade(sim, playerId, s);
    }

    public void Execute(GameSimulation sim, int playerId)
    {
        var b = sim.State.Buildings[BuildingId];
        TradingPostRules.Upgrade(sim, playerId, sim.State.Settlements[b.SettlementId]);
    }
}

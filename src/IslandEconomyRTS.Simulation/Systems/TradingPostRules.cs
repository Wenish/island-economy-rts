using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-028/DD-034: Trading Post tiers I..IV (balance.tradingPostTiers). The tier of a settlement sets its base
/// storage capacity per good; an upgrade is instant, needs the unlock (residents of a tier or higher over all of the
/// player's islands) and pays coins from the treasury and goods from the island inventory.</summary>
public static class TradingPostRules
{
    /// <summary>Tier definition of the settlement (tier numbers are 1-based; out-of-range values are clamped).</summary>
    public static TradingPostTierDefinition CurrentTier(ContentDatabase content, SettlementState s)
    {
        var tiers = content.Balance.TradingPostTiers;
        return tiers[Math.Clamp(s.TradingPostTier, 1, tiers.Count) - 1];
    }

    /// <summary>Definition of the next tier, or null at the highest tier.</summary>
    public static TradingPostTierDefinition? NextTier(ContentDatabase content, SettlementState s)
    {
        var tiers = content.Balance.TradingPostTiers;
        return s.TradingPostTier >= 1 && s.TradingPostTier < tiers.Count ? tiers[s.TradingPostTier] : null;
    }

    /// <summary>Base storage capacity per good of the settlement's tier (storage extensions come on top). DD-069: a
    /// pirate nest's tier is its nest stage (1-based) with the pirates.json stage capacity.</summary>
    public static int BaseCapacity(ContentDatabase content, SettlementState s)
    {
        if (SimConstants.IsNative(s.OwnerId)) return content.Natives.Village.StorageCapacity;
        if (!SimConstants.IsPirate(s.OwnerId)) return CurrentTier(content, s).StorageCapacity;
        var stages = content.Pirates.NestStages;
        return stages[Math.Clamp(s.TradingPostTier, 1, stages.Count) - 1].StorageCapacity;
    }

    /// <summary>True if the player's residents meet the unlock requirement of <paramref name="tier"/>.</summary>
    public static bool IsUnlocked(GameSimulation sim, int playerId, TradingPostTierDefinition tier) =>
        tier.Unlock is not { } u || ConstructionRules.PlayerResidentsAtOrAbove(sim, playerId, u.TierId) >= u.MinResidents;

    /// <summary>Checks whether the settlement's Trading Post can be upgraded now (ownership is checked by the
    /// command). Order: max tier, unlock, coins, goods.</summary>
    public static CommandResult CheckUpgrade(GameSimulation sim, int playerId, SettlementState s)
    {
        if (NextTier(sim.Content, s) is not { } next) return CommandResult.Fail(CommandRejectReason.InvalidTarget, "Trading Post is at the highest tier");
        if (!IsUnlocked(sim, playerId, next))
            return CommandResult.Fail(CommandRejectReason.NotUnlocked, $"needs {next.Unlock!.MinResidents} {next.Unlock.TierId}");
        var cost = next.UpgradeCost ?? CostDefinition.Free;
        if (!sim.State.Players.TryGetValue(playerId, out var player) || player.Treasury < cost.Coins)
            return CommandResult.Fail(CommandRejectReason.InsufficientFunds);
        foreach (var g in cost.Goods)
            if (ConstructionRules.Available(s, g.Resource) < g.Amount)
                return CommandResult.Fail(CommandRejectReason.InsufficientResources, g.Resource);
        return CommandResult.Ok;
    }

    /// <summary>Pays the next tier's cost, raises the tier and recomputes the capacity (validated before).</summary>
    public static void Upgrade(GameSimulation sim, int playerId, SettlementState s)
    {
        var next = NextTier(sim.Content, s)!;
        ConstructionRules.PayCost(sim, playerId, s, next.UpgradeCost ?? CostDefinition.Free);
        s.TradingPostTier++;
        ConstructionRules.RecomputeCapacity(sim, s);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TradingPostUpgraded, playerId) { EntityId = s.TradingPostBuildingId, Value = s.TradingPostTier, Message = next.Name });
    }
}

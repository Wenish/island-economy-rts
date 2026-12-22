using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Natives;

namespace IslandEconomyRTS.Client.Core;

/// <summary>DD-083 presentation helpers for native tribes: names, colours, friendship and the local player's standing.
/// Read-only over the sim state.</summary>
public static class NativeView
{
    public static NativeTribeState? Tribe(GameSimulation sim, int ownerId) =>
        SimConstants.IsNative(ownerId) ? sim.State.FindNativeTribe(ownerId) : null;

    public static string TribeName(GameSimulation sim, int ownerId) => Tribe(sim, ownerId)?.Name is { Length: > 0 } n ? n : "Natives";

    public static string ColorHex(GameSimulation sim) => sim.Content.Natives.Color;

    public static Color TribeColor(GameSimulation sim) => Palette.FromHex(ColorHex(sim));

    /// <summary>Name of the friendship tier the player has reached (Stranger to Trusted in natives.json).</summary>
    public static string FriendshipTierName(GameSimulation sim, NativeTribeState tribe, int playerId)
    {
        var tiers = NativeTradeRules.Def(sim).FriendshipTiers;
        if (tiers.Count == 0) return "";
        return tiers[Math.Clamp(NativeTradeRules.FriendshipTier(sim, tribe.FindRelation(playerId)), 0, tiers.Count - 1)].Name;
    }

    /// <summary>Traded tons towards the next friendship tier, or null at the top tier.</summary>
    public static (double Tons, double Next)? NextTierProgress(GameSimulation sim, NativeTribeState tribe, int playerId)
    {
        var trade = NativeTradeRules.Def(sim);
        var tier = NativeTradeRules.FriendshipTier(sim, tribe.FindRelation(playerId));
        if (tier + 1 >= trade.FriendshipTiers.Count || trade.FriendshipPerTon <= 0) return null;
        var tons = (tribe.FindRelation(playerId)?.Friendship ?? 0) / trade.FriendshipPerTon;
        return (tons, trade.FriendshipTiers[tier + 1].MinTons);
    }

    /// <summary>Player-facing standing of the local player with the tribe.</summary>
    public static string RelationStatus(GameSimulation sim, NativeTribeState tribe, int playerId)
    {
        if (tribe.Status == NativeTribeStatus.Destroyed) return "Destroyed";
        if (tribe.Status == NativeTribeStatus.Relocating) return "Moving to a new site";
        var relation = tribe.FindRelation(playerId);
        if (relation?.AtWar == true) return "At war";
        if (relation?.Discovered != true) return "Not discovered";
        return FriendshipTierName(sim, tribe, playerId);
    }

    /// <summary>Remaining curse seconds of the player (0 = no curse).</summary>
    public static double CurseSecondsLeft(GameSimulation sim, int playerId)
    {
        var end = NativeConflictRules.CurseEndTick(sim, playerId);
        var left = end - sim.State.Tick;
        return left > 0 ? left / (double)SimConstants.TicksPerSecond : 0;
    }

    public static string GoodName(GameSimulation sim, string resource) =>
        sim.Content.FindResource(resource)?.Name ?? resource;
}

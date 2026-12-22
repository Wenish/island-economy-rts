using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

public static class ExplorationRules
{
    /// <summary>Distance from the ship's tile to the nearest island tile.</summary>
    public const int SurveyRadius = 8;

    /// <summary>DD-083: native tribes know every island (their fields need the island fertility).</summary>
    public static bool IsExplored(GameSimulation sim, int playerId, string islandId) =>
        sim.State.Players.TryGetValue(playerId, out var player) ? player.ExploredIslands.ContainsKey(islandId) : SimConstants.IsNative(playerId);

    /// <summary>Marks the islands near <paramref name="center"/> as explored by the player or (DD-069) pirate crew.</summary>
    internal static void Survey(GameSimulation sim, int playerId, TilePos center)
    {
        SortedStringMap<long> known;
        if (sim.State.Players.TryGetValue(playerId, out var player)) known = player.ExploredIslands;
        else if (SimConstants.IsPirate(playerId) && sim.State.FindPirateCrew(playerId) is { } crew) known = crew.ExploredIslands;
        else return;
        var map = sim.Map;
        for (var dy = -SurveyRadius; dy <= SurveyRadius; dy++)
        for (var dx = -SurveyRadius; dx <= SurveyRadius; dx++)
        {
            if (dx * dx + dy * dy > SurveyRadius * SurveyRadius) continue;
            var index = map.GetIslandIndex(center.Offset(dx, dy));
            if (index >= 0) known.TryAdd(map.Islands[index].Id, sim.State.Tick);
        }
        if (player is not null) Natives.NativeTradeRules.DiscoverNear(sim, playerId, center);
    }
}

/// <summary>Run after movement. Static islands only need another scan on entering a new ship tile.
/// The cache can be discarded on load because discovery is permanent and preserves its first tick.</summary>
public sealed class ExplorationSystem : ISimulationSystem
{
    public string Name => "Exploration";
    private readonly Dictionary<int, TilePos> _lastTile = new();

    public void Update(GameSimulation sim)
    {
        foreach (var ship in sim.State.Ships.Values)
        {
            var tile = WaterNavigation.TileAt(ship.X, ship.Y);
            if (_lastTile.TryGetValue(ship.Id, out var previous) && previous == tile) continue;
            _lastTile[ship.Id] = tile;
            ExplorationRules.Survey(sim, ship.OwnerId, tile);
        }
    }
}

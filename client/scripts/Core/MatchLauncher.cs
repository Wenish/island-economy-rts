using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Hands a prepared local match from the menu to the game scene. The game scene takes ownership.</summary>
public static class MatchLauncher
{
    public const string GameScenePath = "res://scenes/Game.tscn";
    public const string MenuScenePath = "res://scenes/MainMenu.tscn";

    private static GameSimulation? _pending;
    private static int _pendingPlayer;

    /// <summary>Creates a fresh local match from the Quick Play config (human vs. the default AI slot).</summary>
    public static void StartQuickPlay(SceneTree tree)
    {
        var content = ContentLoader.Default;
        var sim = GameSimulation.CreateNew(content, MatchConfigs.QuickPlay());
        var local = 0;
        foreach (var p in sim.State.Players.Values)
        {
            if (p.Kind != PlayerKind.Human) continue;
            local = p.Id;
            break;
        }
        _pending = sim;
        _pendingPlayer = local;
        tree.ChangeSceneToFile(GameScenePath);
    }

    /// <summary>Returns and clears the pending match (null if the game scene was opened directly).</summary>
    public static (GameSimulation? Sim, int LocalPlayerId) Take()
    {
        var result = (_pending, _pendingPlayer);
        _pending = null;
        _pendingPlayer = 0;
        return result;
    }

    public static void ReturnToMenu(SceneTree tree) => tree.ChangeSceneToFile(MenuScenePath);
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests;

internal static class TestUtil
{
    public static ContentDatabase Content => ContentLoader.Default;

    /// <summary>Quick Play match: player 1 = human, player 2 = Medium AI. The AI is paused (passive opponent) so
    /// rule tests are not disturbed; AI tests use <see cref="NewQuickPlayWithAi"/>.</summary>
    public static GameSimulation NewQuickPlay(ulong seed = 42)
    {
        var sim = NewQuickPlayWithAi(seed);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    /// <summary>Quick Play match with an active Medium AI as player 2.</summary>
    public static GameSimulation NewQuickPlayWithAi(ulong seed = 42) =>
        GameSimulation.CreateNew(Content, MatchConfigs.QuickPlay("Tester", seed));

    public static MatchConfig TwoHumans(bool multiplayer = false, ulong seed = 7) => new()
    {
        Seed = seed,
        IsMultiplayer = multiplayer,
        HostPlayerId = multiplayer ? 1 : 0,
        Slots =
        [
            new PlayerSlotConfig { SlotIndex = 0, Kind = SlotKind.Human, Name = "Host", SteamId = 1001 },
            new PlayerSlotConfig { SlotIndex = 1, Kind = SlotKind.Human, Name = "Guest", SteamId = 1002 },
        ],
    };
}

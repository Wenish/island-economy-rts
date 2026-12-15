namespace IslandEconomyRTS.Simulation.State;

public enum SlotKind
{
    Human,
    Ai,
    Open,
    Closed,
}

/// <summary>One lobby/match slot. Human and AI slots become players; Open/Closed slots do not.</summary>
public sealed class PlayerSlotConfig
{
    public int SlotIndex { get; set; }
    public SlotKind Kind { get; set; } = SlotKind.Human;
    public string Name { get; set; } = "";
    /// <summary>Colour as "#RRGGBB".</summary>
    public string Color { get; set; } = "#3070C0";
    public int Team { get; set; }
    public string AiDifficultyId { get; set; } = "medium";
    /// <summary>Steam id of the human in this slot (multiplayer saves map slots by it).</summary>
    public ulong? SteamId { get; set; }
    /// <summary>Start position index on the map; -1 = assign by slot order.</summary>
    public int StartPositionIndex { get; set; } = -1;
}

/// <summary>Match setup chosen in the lobby / quick play. Stored in the game state so saves restore it.</summary>
public sealed class MatchConfig
{
    public string MapId { get; set; } = "archipelago_01";
    public ulong Seed { get; set; } = 1;
    public List<PlayerSlotConfig> Slots { get; set; } = [];
    public string StartingConditionsId { get; set; } = "standard";
    /// <summary>Overrides the starting conditions' treasury when set.</summary>
    public int? StartingTreasuryOverride { get; set; }
    public int InitialSpeed { get; set; } = 1;
    public string VictoryConditionId { get; set; } = "continuous";
    /// <summary>Overrides the victory condition's default target when set.</summary>
    public int? VictoryTargetOverride { get; set; }
    /// <summary>True for networked matches: only <see cref="HostPlayerId"/> may change speed.</summary>
    public bool IsMultiplayer { get; set; }
    /// <summary>Player id of the host (0 = none / singleplayer).</summary>
    public int HostPlayerId { get; set; }
    /// <summary>Dev sessions allow debug commands (never from remote clients).</summary>
    public bool DevMode { get; set; }
    public string? ScenarioId { get; set; }
}

public static class MatchConfigs
{
    /// <summary>Quick Play: one human vs. one Medium AI on the default map.</summary>
    public static MatchConfig QuickPlay(string playerName = "Player", ulong seed = 1) => new()
    {
        Seed = seed,
        Slots =
        [
            new PlayerSlotConfig { SlotIndex = 0, Kind = SlotKind.Human, Name = playerName, Color = "#3070C0", Team = 0 },
            new PlayerSlotConfig { SlotIndex = 1, Kind = SlotKind.Ai, Name = "AI (Medium)", Color = "#C04030", Team = 1, AiDifficultyId = "medium" },
        ],
    };
}

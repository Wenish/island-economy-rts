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
    /// <summary>DD-049: lobby option "Katastrophen" (fire and plague). Default on; dev scenarios and tests turn it off.</summary>
    public bool DisastersEnabled { get; set; } = true;
    /// <summary>DD-068: lobby option "Friedensmodus" (no war declarations or AI wars). Default off.</summary>
    public bool PeacefulMode { get; set; }
    /// <summary>DD-069: lobby option "Piraten". Default Normal; dev scenarios and tests turn it off. Peaceful mode
    /// also disables pirates (see <see cref="PiratesEnabled"/>).</summary>
    public PirateMode PirateMode { get; set; } = PirateMode.Normal;
    /// <summary>DD-069: lobby option "Piraten kehren zurück". Default Limited.</summary>
    public PirateReturns PirateReturns { get; set; } = PirateReturns.Limited;
    /// <summary>DD-069: with <see cref="PirateReturns.Limited"/>, full defeats after which a crew stays defeated (1-10).</summary>
    public int PirateReturnLimit { get; set; } = DefaultPirateReturnLimit;
    /// <summary>DD-083: lobby option "Eingeborene" (tribe count scaled by map size). Default Normal; saves from before
    /// format 18 load with Off. Peaceful mode keeps natives (they never attack; attacking them is blocked).</summary>
    public NativeMode NativeMode { get; set; } = NativeMode.Normal;

    /// <summary>DD-078: lobby option "On disconnect". The host session applies it; the simulation never reads it.</summary>
    public DisconnectPolicy DisconnectPolicy { get; set; } = DisconnectPolicy.PauseAndWait;
    /// <summary>DD-078: countdown before the host decides whether to keep waiting for a dropped player.</summary>
    public int DisconnectWaitSeconds { get; set; } = DefaultDisconnectWaitSeconds;

    public const int DefaultPirateReturnLimit = 3;
    public const int MinPirateReturnLimit = 1;
    public const int MaxPirateReturnLimit = 10;
    public const int DefaultDisconnectWaitSeconds = 90;

    /// <summary>DD-069: pirates take part in this match (mode not Off and not peaceful).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool PiratesEnabled => PirateMode != PirateMode.Off && !PeacefulMode;

    /// <summary>DD-083: native tribes take part in this match.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NativesEnabled => NativeMode != NativeMode.Off;
}

/// <summary>DD-083: lobby option "Eingeborene" (append only: saved and sent). The count divisors are in natives.json.</summary>
public enum NativeMode
{
    Off,
    Few,
    Normal,
    Many,
}

/// <summary>DD-069: lobby option "Piraten". Plague adds one crew (max 4) and raises nest fleet caps.</summary>
public enum PirateMode
{
    Off,
    Normal,
    Plague,
}

/// <summary>DD-078: what the match does while a human player's connection is lost.</summary>
public enum DisconnectPolicy
{
    PauseAndWait,
    KeepRunning,
}

/// <summary>DD-069: lobby option "Piraten kehren zurück".</summary>
public enum PirateReturns
{
    Always,
    Limited,
}

public static class MatchConfigs
{
    /// <summary>Ten distinct player colours (DD-019: up to 10 players): Blue, Red, Green, Yellow, Purple, Teal, Orange,
    /// White, Pink, Brown.</summary>
    public static readonly string[] PlayerColors =
        ["#3070C0", "#C04030", "#40A050", "#D0A030", "#8050B0", "#30A0A0", "#D07020", "#D8D8D8", "#D060A0", "#8A5A30"];

    /// <summary>Colours assigned by slot order (= <see cref="PlayerColors"/>).</summary>
    public static readonly string[] DefaultColors = PlayerColors;

    /// <summary>Player id of every Human or AI slot: 1..N in slot index order, as <c>GameSimulation.CreateNew</c>
    /// assigns them.</summary>
    public static Dictionary<int, int> PlayerIdsBySlot(MatchConfig config)
    {
        var ids = new Dictionary<int, int>();
        var next = 0;
        foreach (var slot in config.Slots.Where(s => s.Kind is SlotKind.Human or SlotKind.Ai).OrderBy(s => s.SlotIndex))
            ids[slot.SlotIndex] = ++next;
        return ids;
    }

    /// <summary>Singleplayer: one human plus <paramref name="aiCount"/> AI opponents of the given difficulty.</summary>
    public static MatchConfig Singleplayer(string playerName = "Player", int aiCount = 1, string aiDifficultyId = "medium",
        string victoryConditionId = "continuous", int? victoryTarget = null, ulong seed = 1)
    {
        var config = new MatchConfig { Seed = seed, VictoryConditionId = victoryConditionId, VictoryTargetOverride = victoryTarget };
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 0, Kind = SlotKind.Human, Name = playerName, Color = DefaultColors[0], Team = 0 });
        for (var i = 0; i < aiCount; i++)
        {
            config.Slots.Add(new PlayerSlotConfig
            {
                SlotIndex = i + 1, Kind = SlotKind.Ai, Name = $"AI {i + 1}", Color = DefaultColors[(i + 1) % DefaultColors.Length],
                Team = i + 1, AiDifficultyId = aiDifficultyId,
            });
        }
        return config;
    }

    /// <summary>Economic Skirmish (human vs. Medium AI): first to <paramref name="target"/> Settler residents wins
    /// (null = the condition's default target).</summary>
    public static MatchConfig EconomicSkirmish(string playerName = "Player", int? target = null, ulong seed = 1) =>
        Singleplayer(playerName, 1, "medium", "economic_skirmish", target, seed);

    /// <summary>AI-only match (tests, spectating): <paramref name="aiCount"/> Medium AIs.</summary>
    public static MatchConfig AiOnly(int aiCount = 2, string victoryConditionId = "continuous", int? victoryTarget = null, ulong seed = 1)
    {
        var config = new MatchConfig { Seed = seed, VictoryConditionId = victoryConditionId, VictoryTargetOverride = victoryTarget };
        for (var i = 0; i < aiCount; i++)
        {
            config.Slots.Add(new PlayerSlotConfig
            {
                SlotIndex = i, Kind = SlotKind.Ai, Name = $"AI {i + 1}", Color = DefaultColors[i % DefaultColors.Length], Team = i,
            });
        }
        return config;
    }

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

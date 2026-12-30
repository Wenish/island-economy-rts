using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>Neutral trader at a fixed dock. Stock is finite and restocks over time.</summary>
public sealed class TraderState
{
    public int Id { get; set; }
    public string DefId { get; set; } = "";
    public TilePos Dock { get; set; }
    public SortedStringMap<int> Stock { get; set; } = new();
    public SortedStringMap<double> RestockRemainder { get; set; } = new();
}

/// <summary>DD-100: a trade at a Trading Post offer that counts for the market rate.</summary>
public sealed class MarketTradeState
{
    public long Tick { get; set; }
    public int Amount { get; set; }
    /// <summary>Coins per unit.</summary>
    public int Price { get; set; }
}

/// <summary>One entry of the AI decision log (debug panel).</summary>
public sealed class AiLogEntry
{
    public long Tick { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>Persistent AI controller state (restored from saves). The AI keeps no hidden in-memory state:
/// everything it needs to continue identically after a load lives here.</summary>
public sealed class AiState
{
    /// <summary>Max entries kept in <see cref="Log"/> (oldest dropped).</summary>
    public const int MaxLogEntries = 64;

    public int PlayerId { get; set; }
    /// <summary>Difficulty chosen in the match setup (may be a not-implemented one).</summary>
    public string DifficultyId { get; set; } = "medium";
    /// <summary>Difficulty whose behaviour/parameters actually run (Medium for not-implemented ones).</summary>
    public string EffectiveDifficultyId { get; set; } = "";
    public long NextDecisionTick { get; set; }
    /// <summary>Debug: a paused AI makes no decisions (dev command <c>dev.setAiPaused</c>; tests with a passive opponent).</summary>
    public bool Paused { get; set; }
    public string Phase { get; set; } = "Start";
    public string? TargetIslandId { get; set; }
    /// <summary>Planned Trading Post origin for the current founding attempt.</summary>
    public TilePos? FoundingSite { get; set; }
    public int HomeSettlementId { get; set; }
    /// <summary>Legacy first production settlement, retained for save compatibility.</summary>
    public int ColonySettlementId { get; set; }
    /// <summary>Economically selected production settlements after the home, in founding order.</summary>
    public List<int> ProductionSettlementIds { get; set; } = [];
    /// <summary>Legacy first colony route, retained for save compatibility.</summary>
    public int TradeRouteId { get; set; }
    /// <summary>AI-owned home/production-settlement trade routes, in production-settlement order.</summary>
    public List<int> TradeRouteIds { get; set; } = [];

    /// <summary>Current ship errand (none, buy tools, found colony) of the main ship.</summary>
    public string ShipTask { get; set; } = "";
    public int ShipTaskShipId { get; set; }
    public int ShipTaskStage { get; set; }
    public long ShipTaskStartedTick { get; set; }

    public int Decisions { get; set; }
    public int CommandsIssued { get; set; }
    public int CommandsRejected { get; set; }

    /// <summary>Free-form integer memory for AI heuristics (cooldowns, counters).</summary>
    public SortedStringMap<long> Memory { get; set; } = new();
    /// <summary>Recent decisions (bounded to <see cref="MaxLogEntries"/>) for the debug overlay.</summary>
    public List<AiLogEntry> Log { get; set; } = [];

    public void AddLog(long tick, string text)
    {
        Log.Add(new AiLogEntry { Tick = tick, Text = text });
        if (Log.Count > MaxLogEntries) Log.RemoveRange(0, Log.Count - MaxLogEntries);
    }
}

/// <summary>Match victory state. <see cref="Progress"/> is updated for every mode (UI), the match only ends for
/// conditions other than the Continuous Game.</summary>
public sealed class VictoryState
{
    public string ConditionId { get; set; } = "continuous";
    public int Target { get; set; }
    public bool IsEnded { get; set; }
    /// <summary>The match ended and the host chose Keep playing (<see cref="Commands.ContinueMatchCommand"/>): it runs on as
    /// a continuous game, the result fields below stay as they were at the end.</summary>
    public bool Continued { get; set; }
    /// <summary>Winning player id (0 = none / no winner yet).</summary>
    public int WinnerPlayerId { get; set; }
    /// <summary>DD-134: lobby team of the winner (0 = the winner has no team).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int WinnerTeam { get; set; }
    public long EndedTick { get; set; }
    /// <summary>Human-readable reason the match ended (e.g. "Player 1 reached 200 Settler residents").</summary>
    public string? EndReason { get; set; }
    /// <summary>Progress per player id (e.g. settler residents).</summary>
    public SortedDictionary<int, int> Progress { get; set; } = new();
    /// <summary>Tick the progress was last refreshed.</summary>
    public long ProgressTick { get; set; }

    /// <summary>True once a winner was decided, also while the match continues after it.</summary>
    public bool HasResult => IsEnded || Continued;

    /// <summary>DD-134: <paramref name="player"/> won the match, alone or with the winner's lobby team.</summary>
    public bool IsWinner(PlayerState player) =>
        WinnerPlayerId != 0 && (player.Id == WinnerPlayerId || (WinnerTeam != 0 && player.Team == WinnerTeam));

    /// <summary>Match duration in game seconds when it ended (0 while no result exists).</summary>
    public double DurationSeconds => HasResult ? Core.SimTime.TicksToSeconds(EndedTick) : 0;
}

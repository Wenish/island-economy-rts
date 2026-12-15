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

/// <summary>Persistent AI controller state (restored from saves).</summary>
public sealed class AiState
{
    public int PlayerId { get; set; }
    public string DifficultyId { get; set; } = "medium";
    public long NextDecisionTick { get; set; }
    public string Phase { get; set; } = "Start";
    public string? TargetIslandId { get; set; }
    public int HomeSettlementId { get; set; }
    /// <summary>Free-form integer memory for AI heuristics (cooldowns, counters).</summary>
    public SortedStringMap<long> Memory { get; set; } = new();
    /// <summary>Recent decisions (bounded) for the debug overlay.</summary>
    public List<string> Log { get; set; } = [];
}

public sealed class VictoryState
{
    public string ConditionId { get; set; } = "continuous";
    public int Target { get; set; }
    public bool IsEnded { get; set; }
    public int WinnerPlayerId { get; set; }
    public long EndedTick { get; set; }
    /// <summary>Progress per player id (e.g. settler residents).</summary>
    public SortedDictionary<int, int> Progress { get; set; } = new();
}

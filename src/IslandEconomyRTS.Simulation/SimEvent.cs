using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Simulation;

/// <summary>Kinds of feedback events for UI/network. Append new values at the end.</summary>
public enum SimEventType
{
    CommandRejected,
    GameSpeedChanged,
    SettlementFounded,
    BuildingPlaced,
    BuildingCompleted,
    BuildingDemolished,
    ResidenceUpgraded,
    ShipBuilt,
    ShipArrived,
    TradeExecuted,
    RouteWarning,
    MatchEnded,
    Notification,
    /// <summary>DD-034: EntityId = Trading Post building, Value = new tier (1-based), Message = tier name.</summary>
    TradingPostUpgraded,
    /// <summary>DD-047: EntityId = residence, Message = new residence building id.</summary>
    ResidenceDowngraded,
}

/// <summary>Transient per-tick feedback (not part of the saved state). <see cref="PlayerId"/> is the
/// player the event concerns (0 = everyone).</summary>
public sealed record SimEvent(long Tick, SimEventType Type, int PlayerId)
{
    public int EntityId { get; init; }
    public CommandRejectReason Reason { get; init; }
    public string? Message { get; init; }
    public string? CommandType { get; init; }
    public long CommandSequence { get; init; }
    public long Value { get; init; }
}

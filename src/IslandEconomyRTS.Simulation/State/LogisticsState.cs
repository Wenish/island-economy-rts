using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

public enum TransportJobStatus
{
    Pending,
    Assigned,
    PickingUp,
    Delivering,
    Completed,
    Cancelled,
}

/// <summary>Moves goods between a building and a warehouse (or building to building) along roads.
/// Source amount and destination capacity are reserved on creation.</summary>
public sealed class TransportJobState
{
    public int Id { get; set; }
    public int SettlementId { get; set; }
    public string Resource { get; set; } = "";
    public int Amount { get; set; }
    /// <summary>Source building id (warehouses represent the settlement inventory).</summary>
    public int SourceBuildingId { get; set; }
    public int DestinationBuildingId { get; set; }
    public int CartId { get; set; }
    public int Priority { get; set; }
    public TransportJobStatus Status { get; set; }
    public long CreatedTick { get; set; }
}

public enum CartActivity
{
    Idle,
    ToSource,
    ToDestination,
    Returning,
}

/// <summary>A cart based at a warehouse (Trading Post / Marketplace). Position in tile units.</summary>
public sealed class CartState
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public int SettlementId { get; set; }
    public int HomeBuildingId { get; set; }
    public int JobId { get; set; }
    public CartActivity Activity { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public List<TilePos> Path { get; set; } = [];
    public int PathIndex { get; set; }
    public string? CargoResource { get; set; }
    public int CargoAmount { get; set; }
}

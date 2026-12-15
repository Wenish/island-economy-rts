using System.Text.Json.Serialization;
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

public enum TransportJobKind
{
    /// <summary>Producer output → home warehouse (settlement inventory).</summary>
    Pickup,
    /// <summary>Settlement inventory (home warehouse) → processor input.</summary>
    Delivery,
}

/// <summary>Moves goods between a building and a warehouse along roads. Source amount and destination
/// capacity are reserved on creation (see <see cref="Systems.LogisticsSystem"/>). Only active jobs are kept
/// in state; completed/cancelled jobs are removed.</summary>
public sealed class TransportJobState
{
    public int Id { get; set; }
    public TransportJobKind Kind { get; set; }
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

/// <summary>A cart based at a warehouse (Trading Post / Marketplace). Moves tile by tile along
/// <see cref="Path"/>: it is between <see cref="CurrentTile"/> and <see cref="NextTile"/> at
/// <see cref="Progress"/> (0..1). <see cref="X"/>/<see cref="Y"/> = interpolated world position in tile units
/// (tile centre = tile + 0.5) for the client.</summary>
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
    /// <summary>Fraction of the way from <see cref="CurrentTile"/> to <see cref="NextTile"/>.</summary>
    public double Progress { get; set; }
    /// <summary>Tile the cart rests on when idle (centre tile of the home warehouse).</summary>
    public TilePos HomeTile { get; set; }
    public string? CargoResource { get; set; }
    public int CargoAmount { get; set; }

    [JsonIgnore]
    public TilePos CurrentTile => Path.Count == 0 ? HomeTile : Path[Math.Min(PathIndex, Path.Count - 1)];

    [JsonIgnore]
    public TilePos NextTile => Path.Count == 0 ? HomeTile : Path[Math.Min(PathIndex + 1, Path.Count - 1)];
}

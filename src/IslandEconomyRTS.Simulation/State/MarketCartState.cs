using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-062: what a market cart is doing. Append new values at the end.</summary>
public enum MarketCartActivity
{
    Idle,
    Moving,
}

/// <summary>DD-062: a player-steered market cart requested from a Marketplace or Trading Post. It drives over the
/// land of <see cref="IslandId"/> tile by tile along <see cref="Path"/>: between <see cref="CurrentTile"/> and
/// <see cref="NextTile"/> at <see cref="Progress"/> (0..1). <see cref="X"/>/<see cref="Y"/> = interpolated world
/// position in tile units (tile centre = tile + 0.5) for the client.</summary>
public sealed class MarketCartState
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    /// <summary>The Marketplace or Trading Post the cart belongs to; the cart is lost when it disappears.</summary>
    public int HomeBuildingId { get; set; }
    public int SettlementId { get; set; }
    public string IslandId { get; set; } = "";
    public string Name { get; set; } = "";
    public MarketCartActivity Activity { get; set; }
    /// <summary>Tile the cart stands on while idle (and the start of the current path).</summary>
    public TilePos Tile { get; set; }
    /// <summary>Tile the current move order drives to.</summary>
    public TilePos Target { get; set; }
    public List<TilePos> Path { get; set; } = [];
    public int PathIndex { get; set; }
    public double Progress { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public List<CargoSlot> Cargo { get; set; } = [];

    [JsonIgnore]
    public TilePos CurrentTile => Path.Count == 0 ? Tile : Path[Math.Min(PathIndex, Path.Count - 1)];

    [JsonIgnore]
    public TilePos NextTile => Path.Count == 0 ? Tile : Path[Math.Min(PathIndex + 1, Path.Count - 1)];

    public int CargoAmount(string resource)
    {
        var total = 0;
        foreach (var slot in Cargo)
            if (slot.Resource == resource) total += slot.Amount;
        return total;
    }
}

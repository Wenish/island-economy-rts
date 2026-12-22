using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-062: what a market cart is doing. Append new values at the end.</summary>
public enum MarketCartActivity
{
    Idle,
    Moving,
}

/// <summary>DD-074: a point of a continuous land path in tile units (tile centre = tile + 0.5).</summary>
public readonly record struct LandPoint(double X, double Y);

/// <summary>DD-062/DD-074: a player-steered market cart requested from a Marketplace or Trading Post. It drives freely
/// over the land of <see cref="IslandId"/> from its continuous position <see cref="X"/>/<see cref="Y"/> (tile units,
/// tile centre = tile + 0.5) along the smoothed <see cref="Waypoints"/> (the first one is where the current path
/// started, the last one is the move target), turning towards them at a limited rate (<see cref="Rotation"/>).
/// Save format 15 replaced the tile path of format ≤ 14 (<c>tile</c>, <c>path</c>, <c>pathIndex</c>,
/// <c>progress</c>, <c>target</c>); such carts load idle at their position.</summary>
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
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Heading in degrees (0 = +X, 90 = +Y), in [0, 360).</summary>
    public double Rotation { get; set; }
    /// <summary>Path while moving: start point, then waypoints up to the target (empty while idle).</summary>
    public List<LandPoint> Waypoints { get; set; } = [];
    /// <summary>Index of the waypoint the cart drives to (the segment from the waypoint before it is under way).</summary>
    public int WaypointIndex { get; set; }
    public List<CargoSlot> Cargo { get; set; } = [];

    /// <summary>DD-083: market cart route the cart drives (0 = none).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TradeRouteId { get; set; }
    /// <summary>Index of the route stop the cart drives to or trades at.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RouteStopIndex { get; set; }
    /// <summary>A manual move or stop suspended the route for this cart until the route is resumed or reassigned.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RouteSuspendedByManualOrder { get; set; }
    /// <summary>The instructions of the current stop were executed on this visit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RouteTransferDone { get; set; }
    /// <summary>Ticks left: loading time after a transfer, or the retry delay after an unreachable stop.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RouteWaitTicks { get; set; }

    /// <summary>Grid layout version the remaining path was last checked against (derived, re-checked after loading).</summary>
    [JsonIgnore]
    public int CheckedLayoutVersion { get; set; } = int.MinValue;

    /// <summary>Tile under the cart's position.</summary>
    [JsonIgnore]
    public TilePos Tile => LandNavigation.TileAt(X, Y);

    public int CargoAmount(string resource)
    {
        var total = 0;
        foreach (var slot in Cargo)
            if (slot.Resource == resource) total += slot.Amount;
        return total;
    }
}

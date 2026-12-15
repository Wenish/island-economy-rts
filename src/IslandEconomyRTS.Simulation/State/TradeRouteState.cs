namespace IslandEconomyRTS.Simulation.State;

public enum CargoAction
{
    Load,
    Unload,
}

public enum RouteStopKind
{
    Settlement,
    Trader,
}

/// <summary>Per-good instruction at a stop. Load keeps at least <see cref="MinSourceStock"/> at the
/// source; Unload fills the destination up to <see cref="MaxDestinationStock"/>.</summary>
public sealed class CargoInstruction
{
    public string Resource { get; set; } = "";
    public CargoAction Action { get; set; }
    public int Amount { get; set; }
    public int MinSourceStock { get; set; }
    public int MaxDestinationStock { get; set; }
}

public sealed class TradeRouteStop
{
    public RouteStopKind Kind { get; set; }
    /// <summary>Settlement id or trader id.</summary>
    public int TargetId { get; set; }
    public List<CargoInstruction> Instructions { get; set; } = [];
}

public enum RouteWarning
{
    MissingGoods,
    DestinationFull,
    Unreachable,
    StopDemolished,
    InvalidShip,
    NoShips,
}

public sealed class TradeRouteState
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public string Name { get; set; } = "";
    public List<TradeRouteStop> Stops { get; set; } = [];
    /// <summary>Assigned ship ids in assignment order.</summary>
    public List<int> ShipIds { get; set; } = [];
    public bool Paused { get; set; }
    public List<RouteWarning> Warnings { get; set; } = [];
}

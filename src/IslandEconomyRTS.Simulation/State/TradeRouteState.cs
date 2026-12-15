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

/// <summary>Load: load until the ship carries <see cref="Amount"/> of the good (0 = as much as fits), never taking
/// the source below <see cref="MinSourceStock"/>. Unload: unload up to <see cref="Amount"/> (0 = all), never
/// filling the destination above <see cref="MaxDestinationStock"/> (0 = up to capacity).</summary>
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
    /// <summary>Problems seen at the last visit/check of this stop (replaced on each visit).</summary>
    public List<RouteWarning> Warnings { get; set; } = [];
}

public enum RouteWarning
{
    MissingGoods,
    DestinationFull,
    Unreachable,
    StopDemolished,
    InvalidShip,
    NoShips,
    CargoFull,
    InsufficientFunds,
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

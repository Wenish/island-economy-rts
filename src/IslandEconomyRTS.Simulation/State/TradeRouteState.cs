using System.Text.Json.Serialization;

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
    /// <summary>DD-061: another player's Trading Post; Load buys from its Sell offers, Unload sells into its Buy offers.</summary>
    ForeignSettlement,
    /// <summary>DD-083: a native village (<see cref="TradeRouteStop.TargetId"/> = tribe id); Unload delivers cloth or
    /// alcohol for barter credit, Load picks up the tribe's good from the credit.</summary>
    NativeVillage,
}

/// <summary>Load: load until the ship carries <see cref="Amount"/> of the good (0 = as much as fits), never taking
/// the source below <see cref="MinSourceStock"/>. Unload: unload up to <see cref="Amount"/> (0 = all), never
/// filling the destination above <see cref="MaxDestinationStock"/> (0 = up to capacity). At trader and foreign
/// settlement stops Load buys and Unload sells; at native village stops Unload delivers and Load picks up.</summary>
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
    /// <summary>Settlement id, trader id or (native village) tribe id.</summary>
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
    /// <summary>DD-061: the foreign settlement has no matching offer for an instruction's good.</summary>
    NoOffer,
    /// <summary>DD-083: a native village stop could not barter as instructed (at war, no demand, no credit or no stock).</summary>
    NoBarter,
}

public sealed class TradeRouteState
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>DD-083: ships or market carts drive the route (fixed at creation). Market cart routes have all stops on
    /// one island.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TradeVehicle Vehicle { get; set; }
    public List<TradeRouteStop> Stops { get; set; } = [];
    /// <summary>Assigned ship ids in assignment order.</summary>
    public List<int> ShipIds { get; set; } = [];
    /// <summary>DD-083: assigned market cart ids in assignment order (market cart routes).</summary>
    public List<int> CartIds { get; set; } = [];
    public bool Paused { get; set; }
    public List<RouteWarning> Warnings { get; set; } = [];
}

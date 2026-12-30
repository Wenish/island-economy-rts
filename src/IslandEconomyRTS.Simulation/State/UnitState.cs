using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.State;

/// <summary>DD-071: kind of a queued land unit order. Append new values at the end.</summary>
public enum UnitOrderKind
{
    Move,
    /// <summary>Move, but engage hostiles met on the way (target selection: LandCombatSystem).</summary>
    AttackMove,
    /// <summary>Patrol leg: re-queued at the end of the orders when reached.</summary>
    Patrol,
    /// <summary>DD-071: walk towards the attack target (inserted in front by the land combat system, removed when the
    /// target is in range, lost or unreachable).</summary>
    Chase,
    /// <summary>DD-154: a defensive unit walks back to its post after a fight; it keeps looking for enemies like an idle unit.</summary>
    Return,
}

/// <summary>DD-071: formation of a commanded group. Append new values at the end.</summary>
public enum UnitFormation
{
    Block,
    Line,
}

/// <summary>DD-071/DD-154: what a unit or ship does about enemies on its own (idle, attack-move, patrol). Kept by every order. Saved
/// as text: append new values at the end.</summary>
public enum UnitStance
{
    /// <summary>Aggressive: chases what it sees and stays where the fight ends.</summary>
    Normal,
    /// <summary>Stand ground: only fights what is in range, never chases.</summary>
    Hold,
    /// <summary>Chases a limited distance from its post and returns there after the fight.</summary>
    Defensive,
    /// <summary>No attack: fights only on an explicit order.</summary>
    Passive,
}

/// <summary>A queued land unit order; the target is the unit's own formation slot (tile units).</summary>
public sealed class UnitOrder
{
    public UnitOrderKind Kind { get; set; }
    public double TargetX { get; set; }
    public double TargetY { get; set; }
    /// <summary>Group speed cap in tiles/s (slowest unit of the commanded group); 0 = the unit's own speed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double MaxSpeed { get; set; }
    /// <summary>Single-unit command: the owner is told when the target becomes unreachable.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotifyUnreachable { get; set; }
    /// <summary>DD-077: chase of a ship: the ship position the current shore point was planned for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ReturnX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ReturnY { get; set; }
}

/// <summary>DD-071/DD-074: a land unit. Continuous position <see cref="X"/>/<see cref="Y"/> in tile units (tile centre
/// = tile + 0.5), heading <see cref="Rotation"/> in degrees (0 = +X, 90 = +Y). While moving it follows
/// <see cref="Waypoints"/> (start point first, last = slot of the current order) planned by the unit movement system.</summary>
public sealed class UnitState
{
    public int Id { get; set; }
    public string DefId { get; set; } = "";
    public int OwnerId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Rotation { get; set; }
    /// <summary>DD-156: walking speed of the last step in tiles/s along <see cref="Rotation"/>, 0 while standing. Cannons lead by it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Speed { get; set; }
    public int Health { get; set; }
    public UnitFormation Formation { get; set; }
    public UnitStance Stance { get; set; }
    public List<UnitOrder> Orders { get; set; } = [];
    public List<LandPoint> Waypoints { get; set; } = [];
    public int WaypointIndex { get; set; }
    /// <summary>The current order needs a path (served within the per-tick budget, oldest request first).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PathRequested { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long PathRequestTick { get; set; }
    /// <summary>Ticks without getting closer to the target (arrival when blocked near it, replan otherwise).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int StuckTicks { get; set; }
    /// <summary>Closest distance to the current target reached so far (progress check).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double BestDistance { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Replans { get; set; }

    // ---- later work packages (transport, healing, combat) ----

    /// <summary>DD-072: ship the unit is aboard (0 = on land).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int EmbarkedShipId { get; set; }
    /// <summary>DD-072: own ship the unit walks to in order to board (0 = none; dropped by any new order).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int BoardShipId { get; set; }
    /// <summary>Doctor or castle the unit heals in (0 = none; invisible meanwhile).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HealingAtId { get; set; }
    /// <summary>Doctor or castle the unit walks to in order to heal (0 = none; dropped by any new order).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HealTargetId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackTargetUnitId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackTargetBuildingId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackTargetShipId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackCooldownTicks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastAttackedByOwnerId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastAttackedTick { get; set; }
    /// <summary>DD-154: land unit that hit this unit last (0 = none, or the last hit came from a tower or ship).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastAttackedByUnitId { get; set; }
    /// <summary>DD-154: where a defensive unit stood before it went for an enemy; it returns there.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasPost { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PostX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PostY { get; set; }
    /// <summary>DD-154: target without a way to it, left out until <see cref="IgnoredUntilTick"/> while out of reach
    /// (below 0: <see cref="Systems.Land.LandCombatRules.IgnoreUnits"/>, <see cref="Systems.Land.LandCombatRules.IgnoreAll"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int IgnoredTargetId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long IgnoredUntilTick { get; set; }
    /// <summary>The attack target was chosen automatically (dropped when it leaves sight; explicit targets are chased).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AttackTargetAuto { get; set; }
    /// <summary>DD-076: owner whose unit or building this unit last hit inside that owner's territory (tower priority).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastHitOwnerId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastHitTick { get; set; }

    /// <summary>The attack target is in range this tick: the unit stands and fights (set by the land combat system
    /// before movement every tick, so it needs no saving).</summary>
    [JsonIgnore]
    public bool Engaged { get; set; }

    /// <summary>Grid layout version the remaining path was last checked against (derived, re-checked after loading).</summary>
    [JsonIgnore]
    public int CheckedLayoutVersion { get; set; } = int.MinValue;

    /// <summary>On land and visible (not aboard a ship, not healing inside a building).</summary>
    [JsonIgnore]
    public bool IsOnLand => EmbarkedShipId == 0 && HealingAtId == 0;

    [JsonIgnore]
    public TilePos Tile => LandNavigation.TileAt(X, Y);

    [JsonIgnore]
    public bool IsMoving => Orders.Count > 0;
}

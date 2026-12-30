using System.Text.Json.Serialization;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.State;

public enum ShipActivity
{
    Idle,
    Moving,
    Docking,
    Docked,
    WaitingForDock,
    Loading,
    Unloading,
}

public enum ShipOrderKind
{
    Move,
    DockAtSettlement,
    DockAtTrader,
    AttackShip,
    Patrol,
    /// <summary>DD-069: sail into range of a hostile building (TargetId) and bombard it.</summary>
    AttackBuilding,
    /// <summary>DD-109: sail towards <see cref="ShipOrder.Site"/> and found a settlement there once in range.</summary>
    FoundSettlement,
    /// <summary>DD-155: like Move, but the ship fights hostile ships it sees on the way and then sails on.</summary>
    AttackMove,
    /// <summary>DD-155: automatic chase of a hostile ship (TargetId), in front of the orders of the player (ShipPursuitRules).</summary>
    Pursue,
    /// <summary>DD-155: automatic way back of an idle Defensive ship to its post after a fight.</summary>
    ReturnToPost,
}

/// <summary>DD-069: what a pirate crew ship is doing.</summary>
public enum PirateShipTask
{
    /// <summary>Sails between random points of the revier and looks for prey.</summary>
    Patrol,
    /// <summary>Chases a player ship (<see cref="ShipState.PirateTargetId"/>).</summary>
    Hunt,
    /// <summary>Sails to a player Kontor (<see cref="ShipState.PirateTargetId"/> = settlement) and plunders it.</summary>
    Raid,
    /// <summary>Sails to the nest to unload loot and get repaired.</summary>
    Return,
    /// <summary>Fence trip ("auf Hehlerfahrt"): loads surplus at the nest, sells it at the nearest trader
    /// (<see cref="ShipState.PirateTargetId"/> = trader), buys missing material and brings it home. Peaceful: returns
    /// fire only.</summary>
    FenceTrip,
}

/// <summary>DD-069: leg of a pirate fence trip.</summary>
public enum PirateFenceLeg
{
    /// <summary>Sails to the nest Kontor to load the surplus.</summary>
    Load,
    /// <summary>Sails to the trader to sell and buy.</summary>
    Sell,
    /// <summary>Brings the bought material (and unsold goods) back to the nest.</summary>
    Home,
}

/// <summary>A queued ship order (shift-queue appends). Positions in tile coordinates.</summary>
public sealed class ShipOrder
{
    public ShipOrderKind Kind { get; set; }
    public double TargetX { get; set; }
    public double TargetY { get; set; }
    /// <summary>Settlement, trader, or target ship entity id.</summary>
    public int TargetId { get; set; }
    /// <summary>Issued by trade route execution (not by the player).</summary>
    public bool FromRoute { get; set; }
    /// <summary>DD-109: Trading Post origin and rotation of a <see cref="ShipOrderKind.FoundSettlement"/> order.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TilePos? Site { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SiteRotation { get; set; }

    public bool IsDock => Kind is ShipOrderKind.DockAtSettlement or ShipOrderKind.DockAtTrader;

    /// <summary>DD-155: given by the ship itself, not by the player, the AI or a route.</summary>
    [JsonIgnore]
    public bool IsAutomatic => Kind is ShipOrderKind.Pursue or ShipOrderKind.ReturnToPost;
}

public sealed class CargoSlot
{
    /// <summary>Null when empty.</summary>
    public string? Resource { get; set; }
    public int Amount { get; set; }
}

/// <summary>A ship. Position/rotation are continuous in tile units (world X = X, world Z = Y; tile centre at
/// +0.5). Rotation in radians, 0 = +X, counter-clockwise towards +Y.</summary>
public sealed class ShipState
{
    public int Id { get; set; }
    public string DefId { get; set; } = "";
    public int OwnerId { get; set; }
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Rotation { get; set; }
    public double Speed { get; set; }
    public int Health { get; set; }
    public ShipActivity Activity { get; set; } = ShipActivity.Idle;
    public List<CargoSlot> Cargo { get; set; } = [];
    public List<ShipOrder> Orders { get; set; } = [];

    /// <summary>Current water path (tile waypoints, smoothed) and progress. Saved so movement resumes.</summary>
    public List<TilePos> Path { get; set; } = [];
    public int PathIndex { get; set; }
    public bool PathUnreachable { get; set; }
    /// <summary>A path for Orders[0] is requested; served in (PathRequestTick, Id) order within the per-tick budget.</summary>
    public bool PathRequested { get; set; }
    public long PathRequestTick { get; set; }

    /// <summary>Tick the ship started waiting for a free dock slot (FIFO docking queue).</summary>
    public long DockWaitSinceTick { get; set; }

    /// <summary>Fractional upkeep coins carried between upkeep intervals.</summary>
    public double UpkeepRemainder { get; set; }

    /// <summary>Settlement id or trader id the ship is docked at (0 = none).</summary>
    public int DockedAtId { get; set; }

    public int TradeRouteId { get; set; }
    public int RouteStopIndex { get; set; }
    /// <summary>True after a manual command paused route execution for this ship.</summary>
    public bool RouteSuspendedByManualOrder { get; set; }
    /// <summary>Progress of the current load/unload step at a route stop.</summary>
    public int RouteInstructionIndex { get; set; }
    /// <summary>Remaining loading/unloading time at the current route stop.</summary>
    public int WaitTicks { get; set; }
    /// <summary>Cargo of the current route stop was already transferred (ship waits <see cref="WaitTicks"/>, then leaves).</summary>
    public bool RouteTransferDone { get; set; }

    /// <summary>DD-061: asking price while the owner offers the ship for sale (0 = not for sale).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SalePrice { get; set; }

    /// <summary>DD-065: cannons mounted from ship cargo (0..ShipDefinition.MaxCannons).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int MountedCannons { get; set; }

    /// <summary>DD-065: remaining ticks before the next broadside can fire.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackCooldownTicks { get; set; }

    /// <summary>DD-065: explicit target ship id (0 = auto-acquire hostile ships in range).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackTargetShipId { get; set; }

    /// <summary>DD-069: explicit target building id (0 = none; hostile defensive buildings are still auto-acquired
    /// when no ship is in range).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AttackTargetBuildingId { get; set; }

    /// <summary>DD-066: home neutral trader id for roaming Free Trader ships (0 = normal player ship).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HomeTraderId { get; set; }

    /// <summary>DD-066: remaining ticks before a roaming Free Trader ship checks for its next Kontor trade visit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TraderCooldownTicks { get; set; }

    /// <summary>DD-066: last visited settlement id of a roaming Free Trader ship, which avoids going there again right away (DD-125).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TraderLastVisitedSettlementId { get; set; }

    /// <summary>DD-069: after surrendering (white flag) pirates leave the ship alone until this tick (exclusive).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long SurrenderedUntilTick { get; set; }

    /// <summary>DD-069: current task of a pirate crew ship (PirateShipSystem).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PirateShipTask PirateTask { get; set; }

    /// <summary>DD-069: hunted ship id (Hunt) or raided settlement id (Raid); 0 otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PirateTargetId { get; set; }

    /// <summary>DD-069: remaining plunder ticks (Raid, 0 = not plundering yet) or ticks waited for a repair (Return).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PirateTaskTicks { get; set; }

    /// <summary>DD-069: the raid warning for the current target was sent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PirateWarned { get; set; }

    /// <summary>DD-069: leg of a fence trip (<see cref="PirateShipTask.FenceTrip"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PirateFenceLeg PirateFenceLeg { get; set; }

    /// <summary>DD-069: owner of the last ship or building that hit this ship (0 = never hit).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastAttackedByOwnerId { get; set; }

    /// <summary>DD-069: tick of the last hit (see <see cref="LastAttackedByOwnerId"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long LastAttackedTick { get; set; }

    /// <summary>DD-155: ship that dealt the last hit (0 = a building or land unit).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastAttackedByShipId { get; set; }

    /// <summary>DD-155: stance chosen by the owner (null = default of the ship type, see ShipPursuitRules.StanceOf).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public UnitStance? Stance { get; set; }

    /// <summary>DD-155: where an idle Defensive ship left for a chase and returns to. Dropped by any new order.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasPost { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PostX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PostY { get; set; }

    /// <summary>DD-069: "Bei Piraten ergeben" set by the owner (null = default: on while no cannons are mounted).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AutoSurrender { get; set; }

    /// <summary>DD-072: land units aboard, in boarding order (hidden; they die when the ship sinks).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<int>? EmbarkedUnitIds { get; set; }

    /// <summary>DD-072: water tile the ship waits at so units can board (null = no boarding planned). Units with
    /// <see cref="UnitState.BoardShipId"/> walk to <see cref="EmbarkLand"/>. Dropped by any new ship order.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TilePos? EmbarkPoint { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TilePos? EmbarkLand { get; set; }

    /// <summary>DD-072: landing water tile for unloading (null = none). On arrival the units listed in
    /// <see cref="DisembarkUnitIds"/> (empty = all) exit onto <see cref="DisembarkLand"/> and walk to
    /// <see cref="DisembarkTargetX"/>/<see cref="DisembarkTargetY"/> in formation. Dropped by any new ship order.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TilePos? DisembarkPoint { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TilePos? DisembarkLand { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DisembarkTargetX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DisembarkTargetY { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public List<int>? DisembarkUnitIds { get; set; }

    /// <summary>Number of land units aboard.</summary>
    [JsonIgnore]
    public int EmbarkedCount => EmbarkedUnitIds?.Count ?? 0;

    public bool IsSurrendered(long tick) => SurrenderedUntilTick > tick;

    /// <summary>DD-069: the ship strikes its colours on its own when a pirate ship opens fire on it.</summary>
    [JsonIgnore]
    public bool AutoSurrenders => AutoSurrender ?? MountedCannons == 0;

    public int CargoAmount(string resource)
    {
        var total = 0;
        foreach (var slot in Cargo)
            if (slot.Resource == resource) total += slot.Amount;
        return total;
    }
}

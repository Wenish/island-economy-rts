using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-072: boarding, landing and passengers of troop transports.</summary>
public static class EmbarkRules
{
    /// <summary>The ship counts as waiting at its embark or landing point within this distance.</summary>
    public const double ShipAtPointRadius = 2.5;
    /// <summary>A walking unit boards within this distance of the ship.</summary>
    public const double BoardDistance = 1.5;
    /// <summary>A unit that has reached its slot near the embark point boards within this distance of the ship (slots
    /// of a larger group spread over a few tiles).</summary>
    public const double IdleBoardDistance = 4.0;
    /// <summary>One unit boards each ship every this many ticks (4 per second).</summary>
    public static readonly int BoardIntervalTicks = Math.Max(1, SimTime.SecondsToTicks(0.25));
    /// <summary>Idle boarding units farther away walk to the embark tile again every this many ticks.</summary>
    public static readonly int RewalkIntervalTicks = SimTime.SecondsToTicks(2.0);

    public static int UsedSlots(GameSimulation sim, ShipState ship)
    {
        if (ship.EmbarkedUnitIds is null) return 0;
        var used = 0;
        foreach (var id in ship.EmbarkedUnitIds)
            if (sim.State.Units.TryGetValue(id, out var u)) used += sim.Content.FindUnit(u.DefId)?.TransportSlots ?? 1;
        return used;
    }

    public static int Capacity(GameSimulation sim, ShipState ship) => sim.Content.FindShip(ship.DefId)?.UnitCapacity ?? 0;

    /// <summary>Puts the unit aboard: no orders, no target, hidden at the ship's position.</summary>
    public static void Board(GameSimulation sim, ShipState ship, UnitState unit)
    {
        UnitRules.Stop(unit);
        unit.Stance = UnitStance.Normal;
        unit.EmbarkedShipId = ship.Id;
        unit.X = ship.X;
        unit.Y = ship.Y;
        (ship.EmbarkedUnitIds ??= []).Add(unit.Id);
    }

    /// <summary>The ship sank: everybody aboard dies (one UnitKilled each, killer = the attacker).</summary>
    public static void KillPassengers(GameSimulation sim, ShipState ship, int killerId)
    {
        if (ship.EmbarkedUnitIds is not { } ids) return;
        ship.EmbarkedUnitIds = null;
        foreach (var id in ids)
            if (sim.State.Units.TryGetValue(id, out var unit)) LandCombatRules.KillUnit(sim, unit, killerId);
    }

    /// <summary>Puts the listed passengers (empty = all) onto land around <paramref name="landTile"/> and sends them in
    /// formation to (tx, ty).</summary>
    public static void Disembark(GameSimulation sim, ShipState ship, TilePos landTile, double tx, double ty, IReadOnlyCollection<int>? unitIds)
    {
        if (ship.EmbarkedUnitIds is not { Count: > 0 } aboard) return;
        var land = LandNavigation.For(sim);
        var component = land.IslandComponentOf(landTile);
        var leaving = aboard.Where(id => unitIds is not { Count: > 0 } || unitIds.Contains(id)).OrderBy(id => id).ToList();
        if (leaving.Count == 0) return;
        double lx = landTile.X + 0.5, ly = landTile.Y + 0.5;
        var slots = UnitRules.FormationSlots(leaving.Count, UnitFormation.Block, 0, UnitRules.Military(sim).FormationSpacing);
        var landed = new List<int>(leaving.Count);
        for (var k = 0; k < leaving.Count; k++)
        {
            aboard.Remove(leaving[k]);
            if (!sim.State.Units.TryGetValue(leaving[k], out var unit)) continue;
            var (lat, depth) = slots[k];
            double x = lx + depth, y = ly + lat;
            var tile = LandNavigation.TileAt(x, y);
            if (land.IslandComponentOf(tile) != component || !land.IsPassable(tile, ship.OwnerId))
                (x, y) = land.NearestPassable(x, y, UnitRules.SlotSnapRadius, ship.OwnerId, null, component) is { } free
                    ? (free.X + 0.5, free.Y + 0.5)
                    : (lx, ly);
            unit.EmbarkedShipId = 0;
            unit.X = x;
            unit.Y = y;
            UnitRules.ClearMovement(unit);
            landed.Add(unit.Id);
        }
        if (aboard.Count == 0) ship.EmbarkedUnitIds = null;
        if (landed.Count == 0) return;
        var plan = new List<UnitOrderPlanner.Slot>();
        if (UnitOrderPlanner.Plan(sim, ship.OwnerId, landed, tx, ty, formation: true, 0, 0, 0, append: false, plan).Success)
            UnitOrderPlanner.Issue(sim, plan, UnitOrderKind.Move, append: false);
        else
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.Notification, ship.OwnerId)
            {
                EntityId = ship.Id, Reason = CommandRejectReason.Unreachable, Message = "landed units cannot reach the target",
            });
    }

    public static bool AtPoint(ShipState ship, TilePos point) =>
        UnitRules.Distance(ship.X, ship.Y, point.X + 0.5, point.Y + 0.5) <= ShipAtPointRadius;
}

/// <summary>DD-072 transport step (pipeline: after healing, i.e. after ship and unit movement). Per tick:
/// <list type="number">
/// <item>Passengers move with their ship (hidden, no movement or combat; upkeep continues).</item>
/// <item>Landing: a ship with a landing point that has stopped there (no orders left, or within 1 tile) unloads its
/// passengers onto the land tile next to it; they walk on in formation to the target.</item>
/// <item>Boarding, units in ascending id: a unit stops when its ship is gone, no longer its owner's, or has no embark
/// point any more (re-ordered elsewhere), and when the ship has no slot left for it (<see cref="SimEventType.EmbarkShipFull"/>).
/// While the ship waits within <see cref="EmbarkRules.ShipAtPointRadius"/> of the embark point, a unit within
/// <see cref="EmbarkRules.BoardDistance"/> of the ship (or idle within <see cref="EmbarkRules.IdleBoardDistance"/>)
/// boards; one unit per ship every <see cref="EmbarkRules.BoardIntervalTicks"/> ticks.</item>
/// <item>A ship that stopped away from its embark or landing point (e.g. unreachable) forgets it; a ship nobody walks
/// to any more forgets its embark point.</item>
/// </list></summary>
public sealed class EmbarkSystem : ISimulationSystem
{
    private readonly HashSet<int> _boardedThisTick = [];
    private readonly Dictionary<int, int> _stoppedFull = [];
    private readonly HashSet<int> _awaited = [];

    public string Name => "Embark";

    public void Update(GameSimulation sim)
    {
        var tick = sim.State.Tick;
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.EmbarkedUnitIds is { Count: > 0 } aboard)
                foreach (var id in aboard)
                    if (sim.State.Units.TryGetValue(id, out var u)) { u.X = ship.X; u.Y = ship.Y; }
            if (ship.DisembarkPoint is { } landing && ship.DisembarkLand is { } landTile)
            {
                var dist = UnitRules.Distance(ship.X, ship.Y, landing.X + 0.5, landing.Y + 0.5);
                if (dist <= EmbarkRules.ShipAtPointRadius && (ship.Orders.Count == 0 || dist <= 1.0))
                {
                    var (tx, ty, ids) = (ship.DisembarkTargetX, ship.DisembarkTargetY, ship.DisembarkUnitIds);
                    ship.DisembarkPoint = null;
                    ship.DisembarkLand = null;
                    ship.DisembarkUnitIds = null;
                    if (ship.Orders.Count > 0) MaritimeRules.StopShip(ship, manual: false);
                    EmbarkRules.Disembark(sim, ship, landTile, tx, ty, ids);
                }
                else if (ship.Orders.Count == 0)
                {
                    MaritimeRules.ClearTransportPlan(ship);
                }
            }
        }

        _boardedThisTick.Clear();
        _stoppedFull.Clear();
        _awaited.Clear();
        var boardingTick = tick % EmbarkRules.BoardIntervalTicks == 0;
        foreach (var unit in sim.State.Units.Values)
        {
            if (unit.BoardShipId == 0) continue;
            if (!unit.IsOnLand) { unit.BoardShipId = 0; continue; }
            if (!sim.State.Ships.TryGetValue(unit.BoardShipId, out var ship) || ship.OwnerId != unit.OwnerId
                || ship.EmbarkPoint is not { } point || ship.EmbarkLand is not { } landTile)
            {
                UnitRules.ClearMovement(unit);
                continue;
            }
            var slots = sim.Content.GetUnit(unit.DefId).TransportSlots;
            if (EmbarkRules.UsedSlots(sim, ship) + slots > EmbarkRules.Capacity(sim, ship))
            {
                UnitRules.ClearMovement(unit);
                _stoppedFull[ship.Id] = _stoppedFull.GetValueOrDefault(ship.Id) + 1;
                continue;
            }
            _awaited.Add(ship.Id);
            if (!EmbarkRules.AtPoint(ship, point)) continue;
            var d = UnitRules.Distance(unit.X, unit.Y, ship.X, ship.Y);
            var idle = unit.Orders.Count == 0;
            if (d > EmbarkRules.BoardDistance && !(idle && d <= EmbarkRules.IdleBoardDistance))
            {
                if (idle && (tick + unit.Id) % EmbarkRules.RewalkIntervalTicks == 0)
                {
                    UnitRules.IssueOrder(sim, unit, new UnitOrder { Kind = UnitOrderKind.Move, TargetX = landTile.X + 0.5, TargetY = landTile.Y + 0.5 }, append: false);
                    unit.BoardShipId = ship.Id;
                }
                continue;
            }
            if (!boardingTick || !_boardedThisTick.Add(ship.Id)) continue;
            EmbarkRules.Board(sim, ship, unit);
        }
        foreach (var (shipId, count) in _stoppedFull)
            sim.Emit(new SimEvent(tick, SimEventType.EmbarkShipFull, sim.State.Ships[shipId].OwnerId) { EntityId = shipId, Value = count });

        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.EmbarkPoint is not { } point) continue;
            if (!_awaited.Contains(ship.Id) || (ship.Orders.Count == 0 && !EmbarkRules.AtPoint(ship, point)))
            {
                ship.EmbarkPoint = null;
                ship.EmbarkLand = null;
            }
        }
    }
}

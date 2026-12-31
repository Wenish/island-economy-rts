using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-071 land combat rules shared by the land combat system, the naval combat system and the cannonballs
/// (<see cref="CannonballSystem"/>).
/// <list type="bullet">
/// <item>Damage = base damage × multiplier of the target (rounded half away from zero, at least 1). No chance, no armour.</item>
/// <item>Reach is measured from the attacker's centre to the target's edge (unit: centre minus radius; building:
/// nearest footprint point; ship: centre minus <see cref="ShipHalfSize"/>). Melee units add their own radius.</item>
/// <item>Only units on land (not embarked, not healing) with health are targets.</item>
/// </list></summary>
public static class LandCombatRules
{
    /// <summary>A chase plans again when its target moved further than this from the chase point.</summary>
    public const double ChaseRepathDistance = 1.5;
    /// <summary>An automatic target is dropped beyond sight plus this margin.</summary>
    public const double AutoTargetDropMargin = 2.0;
    /// <summary>Units without a target look for one every this many ticks (staggered by id).</summary>
    public const int ScanIntervalTicks = 5;
    public const double ShipHalfSize = 0.5;
    /// <summary>"Who attacks me" counts for automatic target selection this long after the last hit.</summary>
    public const double AttackerMemorySeconds = 5.0;
    /// <summary>DD-154: units help comrades hit within this distance (tiles) against an attacker out of sight.</summary>
    public const double HelpRadius = 5.0;
    /// <summary>DD-154: a target that fights own units is kept this far away (tiles) even when it is out of sight.</summary>
    public const double HelpTargetDistance = 14.0;
    /// <summary>DD-154: tiles by which another target must be better before a chasing unit turns to it.</summary>
    public const double SwitchAdvantage = 1.5;
    /// <summary>DD-154: tiles the unit that hit me last counts as closer.</summary>
    public const double AttackerBonus = 1.0;
    /// <summary>DD-154: tiles a target counts as further away for a melee unit per other melee unit already on it.</summary>
    public const double CrowdPenalty = 0.5;
    /// <summary>DD-154: a chase without progress for this long looks for a less crowded target.</summary>
    public const int StuckTicks = 10;
    /// <summary>DD-154: a target without a way to it is left out this long.</summary>
    public const double IgnoreSeconds = 3.0;
    /// <summary>DD-154: <see cref="UnitState.IgnoredTargetId"/> for "all units out of reach" and "everything out of reach".</summary>
    public const int IgnoreUnits = -1, IgnoreAll = -2;
    /// <summary>DD-077: search radius (tiles) around a ship for the shore point of an explicit ship attack.</summary>
    public const int ShipShoreSearchRadius = 24;

    public static int Damage(int baseDamage, double multiplier) =>
        Math.Max(1, (int)Math.Round(baseDamage * multiplier, MidpointRounding.AwayFromZero));

    public static bool IsTargetable(UnitState u) => u.IsOnLand && u.Health > 0;

    public static void ClearTarget(UnitState unit)
    {
        unit.AttackTargetUnitId = 0;
        unit.AttackTargetBuildingId = 0;
        unit.AttackTargetShipId = 0;
        unit.AttackTargetAuto = false;
    }

    public static bool HasTarget(UnitState unit) =>
        unit.AttackTargetUnitId != 0 || unit.AttackTargetBuildingId != 0 || unit.AttackTargetShipId != 0;

    /// <summary>Drops the attack target and ends a running chase: the next order resumes, a unit without one stands where it is
    /// (DD-154; defensive units are sent back to their post by the land combat system).</summary>
    public static void DropTarget(GameSimulation sim, UnitState unit)
    {
        ClearTarget(unit);
        if (unit.Orders.Count > 0 && unit.Orders[0].Kind == UnitOrderKind.Chase) UnitRules.CompleteOrder(sim, unit);
    }

    /// <summary>DD-154: there is no way to the attack target. It is left out for a while; when that happens again meanwhile,
    /// all units out of reach are (enemies behind a wall), so the unit turns to the wall, and then everything out of reach.</summary>
    public static void IgnoreTarget(GameSimulation sim, UnitState unit)
    {
        var id = unit.AttackTargetUnitId != 0 ? unit.AttackTargetUnitId : unit.AttackTargetBuildingId;
        if (id == 0) return;
        var again = sim.State.Tick < unit.IgnoredUntilTick && unit.IgnoredTargetId != id;
        unit.IgnoredTargetId = !again ? id : unit.IgnoredTargetId < 0 || unit.AttackTargetBuildingId != 0 ? IgnoreAll : IgnoreUnits;
        unit.IgnoredUntilTick = sim.State.Tick + SimTime.SecondsToTicks(IgnoreSeconds);
    }

    /// <summary>Centre-to-edge distance from the attacker to a unit, minus the attacker's radius for melee units.</summary>
    public static double ReachDistance(UnitDefinition attacker, double x, double y, UnitState target, UnitDefinition targetDef) =>
        UnitRules.Distance(x, y, target.X, target.Y) - targetDef.Radius - MeleeBonus(attacker);

    public static double ReachDistance(UnitDefinition attacker, double x, double y, BuildingState b, BuildingDefinition def) =>
        UnitRules.DistanceToFootprint(x, y, b, def) - MeleeBonus(attacker);

    public static double ReachDistance(UnitDefinition attacker, double x, double y, ShipState ship) =>
        UnitRules.Distance(x, y, ship.X, ship.Y) - ShipHalfSize - MeleeBonus(attacker);

    private static double MeleeBonus(UnitDefinition def) => def.Role == UnitRole.Melee ? def.Radius : 0;

    /// <summary>DD-077: centre of the passable tile of the unit's land area nearest to the ship (within
    /// <see cref="ShipShoreSearchRadius"/>): in range of the ship when any tile is, otherwise the closest stretch of
    /// coast. Null when the ship is too far from the unit's island.</summary>
    public static (double X, double Y)? ShorePoint(GameSimulation sim, UnitState unit, ShipState ship)
    {
        var tile = unit.Tile;
        if (!sim.Map.InBounds(tile)) return null;
        var island = sim.Map.GetIslandIndex(tile);
        if (island < 0) return null;
        var nav = LandNavigation.For(sim);
        return nav.NearestPassable(ship.X, ship.Y, ShipShoreSearchRadius, unit.OwnerId, island, nav.IslandComponentOf(tile)) is { } t
            ? (t.X + 0.5, t.Y + 0.5)
            : null;
    }

    /// <summary>Nearest point of the footprint to (x, y).</summary>
    public static (double X, double Y) NearestFootprintPoint(double x, double y, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return (Math.Clamp(x, b.Origin.X, b.Origin.X + w), Math.Clamp(y, b.Origin.Y, b.Origin.Y + h));
    }

    /// <summary>One hit on a unit. Returns true when it has no health left (the caller removes it once all shots of
    /// the tick are resolved). <paramref name="byUnit"/>: the attacker is a land unit, so the target and its comrades can go for it (DD-154).</summary>
    public static bool DamageUnit(GameSimulation sim, UnitState target, int damage, int attackerOwnerId, int attackerId, bool byUnit = false)
    {
        target.LastAttackedByUnitId = byUnit ? attackerId : 0;
        target.Health = Math.Max(0, target.Health - damage);
        target.LastAttackedByOwnerId = attackerOwnerId;
        target.LastAttackedTick = sim.State.Tick;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.UnitAttacked, attackerOwnerId)
        {
            EntityId = attackerId,
            Value = target.Id,
            Message = damage.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        return target.Health <= 0;
    }

    /// <summary>Removes a dead unit and drops every unit's target on it. <paramref name="keepTargets"/>: they keep it, because the land
    /// combat system replaces it later in this tick (DD-156).</summary>
    public static void KillUnit(GameSimulation sim, UnitState unit, int killerId, bool keepTargets = false)
    {
        if (!sim.State.Units.Remove(unit.Id)) return;
        foreach (var other in sim.State.Units.Values)
            if (!keepTargets && other.AttackTargetUnitId == unit.Id) DropTarget(sim, other);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.UnitKilled, unit.OwnerId)
        {
            EntityId = unit.Id,
            Value = killerId,
            Message = unit.DefId,
        });
    }

    /// <summary>Resolves the dead units of a tick in the order they fell.</summary>
    public static void KillAll(GameSimulation sim, List<(UnitState Unit, int KillerId)>? dead)
    {
        if (dead is null) return;
        foreach (var (unit, killerId) in dead) KillUnit(sim, unit, killerId);
    }
}

/// <summary>DD-071/DD-154 land combat (pipeline: after naval combat, before unit movement, so <see cref="UnitState.Engaged"/>
/// is fresh when units move). Per tick, units in ascending id order:
/// <list type="number">
/// <item>What the unit may do on its own follows from its order and stance (<see cref="ModeOf"/>). Moving units (moveUnits, walking
/// to heal) ignore enemies. An explicit target is fought in every stance.</item>
/// <item>The current target is checked: it must exist, have health, be hostile (<see cref="DiplomacyRules.AreHostile"/>)
/// and be a valid kind (land unit on land, attackable building, ship for units that can attack ships). Automatic
/// targets are dropped beyond sight + <see cref="LandCombatRules.AutoTargetDropMargin"/> unless they fight own units (ships and Hold:
/// out of reach), and by idle defensive units beyond <see cref="MilitaryDefinition.IdleChaseDistance"/> from their post. A lost target
/// is replaced at once.</item>
/// <item>Without a target the unit looks for one every <see cref="LandCombatRules.ScanIntervalTicks"/> ticks (<see cref="Find"/>). A unit
/// that has no reach of its automatic target looks around just as often and turns to a clearly better one.</item>
/// <item>Target in reach: the unit stands (<see cref="UnitState.Engaged"/>), faces it and fires when its cooldown is
/// over. DD-156: cannoneers fire a ball that does its damage when it lands, everybody else hits at once. Out of reach: holding units wait, others chase it (a <see cref="UnitOrderKind.Chase"/> order in front,
/// planned again when the target moved more than <see cref="LandCombatRules.ChaseRepathDistance"/>). Automatic ship
/// targets out of reach are dropped; an explicit ship target (DD-077 <c>attackShipUnits</c>) is kept and the unit
/// walks to the shore point nearest to the ship (<see cref="ChaseShip"/>).</item>
/// <item>After all shots, whoever fought a fallen target takes the next one (<see cref="ReplaceFallenTargets"/>). Then dead units,
/// destroyed buildings and sunk ships are resolved.</item>
/// </list></summary>
public sealed class LandCombatSystem : ISimulationSystem
{
    /// <summary>Idle: fights what it sees. Auto: the same on the way of an order. Hold: only what is in reach. Passive: nothing.</summary>
    private enum Mode { Idle, Auto, Passive, Hold }

    private enum TargetKind { None, Unit, Ship, Building }

    /// <summary>A possible target. Lower <see cref="Rank"/>, then lower <see cref="Score"/> (tiles), then lower id is better.</summary>
    private readonly record struct Choice(TargetKind Kind, int Id, int Rank, double Score, int Crowd)
    {
        public static readonly Choice None = new(TargetKind.None, int.MaxValue, int.MaxValue, double.MaxValue, 0);
        public bool InReach => Rank % 2 == 0;
        public bool BetterThan(in Choice other) =>
            Rank != other.Rank ? Rank < other.Rank : Score != other.Score ? Score < other.Score : Id < other.Id;
    }

    // Classes of targets; within a class everything in reach comes first.
    private const int ClassSiege = 0, ClassUnit = 1, ClassShip = 2, ClassHelp = 3, ClassBuilding = 4;
    private const double CellSize = 8.0;

    private readonly Dictionary<long, List<UnitState>> _cells = new();
    private readonly Stack<List<UnitState>> _freeLists = new();
    private readonly List<(BuildingState Building, BuildingDefinition Def)> _buildings = [];
    private readonly HashSet<string> _defenseIds = [];
    /// <summary>Melee units per attacked unit id.</summary>
    private readonly Dictionary<int, int> _crowd = new();
    private ContentDatabase? _defenseContent;

    public string Name => "LandCombat";

    public void Update(GameSimulation sim)
    {
        if (sim.State.Units.Count == 0) return;
        BuildCells(sim);
        CollectBuildings(sim);
        List<(UnitState, int)>? dead = null;
        List<(BuildingState Target, int AttackerId)>? destroyed = null;
        List<(ShipState Target, int AttackerId, int AttackerOwnerId)>? sunk = null;

        foreach (var unit in sim.State.Units.Values)
        {
            unit.Engaged = false;
            if (unit.AttackCooldownTicks > 0) unit.AttackCooldownTicks--;
            if (!LandCombatRules.IsTargetable(unit)) continue;
            if (unit.HealTargetId != 0)
            {
                if (LandCombatRules.HasTarget(unit)) LandCombatRules.ClearTarget(unit);
                continue;
            }
            var def = UnitRules.Def(sim, unit);
            var mode = ModeOf(unit);
            if (mode != Mode.Idle || unit.Stance != UnitStance.Defensive) unit.HasPost = false;
            var looks = (sim.State.Tick + unit.Id) % LandCombatRules.ScanIntervalTicks == 0;
            if (LandCombatRules.HasTarget(unit))
            {
                if (!CheckTarget(sim, unit, def, mode)) Replace(sim, unit, def, mode);
                else if (looks && unit.AttackTargetAuto) Reconsider(sim, unit, def, mode);
            }
            else if (looks && Find(sim, unit, def, mode, 0, out _) is { Kind: not TargetKind.None } found) Take(sim, unit, def, found);
            if (!LandCombatRules.HasTarget(unit))
            {
                if (unit.HasPost && unit.Orders.Count == 0) ReturnToPost(sim, unit);
                continue;
            }
            Act(sim, unit, def, mode, ref dead, ref destroyed, ref sunk);
        }

        if (dead is not null || destroyed is not null || sunk is not null) ReplaceFallenTargets(sim);
        if (destroyed is not null)
            foreach (var (b, attackerId) in destroyed)
                if (!b.IsRuin) BuildingCombatRules.Destroy(sim, b, attackerId);
        if (sunk is not null)
        {
            var removed = new HashSet<int>();
            foreach (var (target, attackerId, ownerId) in sunk)
                if (removed.Add(target.Id)) NavalCombatSystem.DestroyShip(sim, target, attackerId, ownerId);
        }
        LandCombatRules.KillAll(sim, dead);
    }

    /// <summary>The first order that is not part of the fight decides, then the stance.</summary>
    private static Mode ModeOf(UnitState unit)
    {
        var free = Mode.Idle;
        foreach (var order in unit.Orders)
        {
            if (order.Kind is UnitOrderKind.Chase or UnitOrderKind.Return) continue;
            if (order.Kind == UnitOrderKind.Move) return Mode.Passive;
            free = Mode.Auto;
            break;
        }
        return unit.Stance switch
        {
            UnitStance.Hold => Mode.Hold,
            UnitStance.Passive => Mode.Passive,
            _ => free,
        };
    }

    // ---- target checks ----

    private static bool CheckTarget(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode)
    {
        var auto = unit.AttackTargetAuto;
        if (auto && mode == Mode.Passive) return false;
        var fightsUs = false;
        double reach, x, y;
        if (unit.AttackTargetUnitId != 0)
        {
            if (!sim.State.Units.TryGetValue(unit.AttackTargetUnitId, out var t) || !LandCombatRules.IsTargetable(t)
                || !DiplomacyRules.AreHostile(sim, unit.OwnerId, t.OwnerId)) return false;
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, t, sim.Content.GetUnit(t.DefId));
            (x, y) = (t.X, t.Y);
            fightsUs = t.AttackTargetUnitId != 0 && sim.State.Units.TryGetValue(t.AttackTargetUnitId, out var victim) && victim.OwnerId == unit.OwnerId;
        }
        else if (unit.AttackTargetBuildingId != 0)
        {
            if (!sim.State.Buildings.TryGetValue(unit.AttackTargetBuildingId, out var b) || !IsBuildingTarget(sim, unit, b, out var bdef)) return false;
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, b, bdef);
            (x, y) = LandCombatRules.NearestFootprintPoint(unit.X, unit.Y, b, bdef);
        }
        else
        {
            if (!def.CanAttackShips || !sim.State.Ships.TryGetValue(unit.AttackTargetShipId, out var s) || s.Health <= 0
                || !DiplomacyRules.CanAttackShip(sim, unit.OwnerId, s)) return false;
            return !auto || LandCombatRules.ReachDistance(def, unit.X, unit.Y, s) <= def.Range;
        }
        if (!auto || reach <= def.Range) return true;
        if (mode == Mode.Hold) return false;
        var limit = fightsUs ? LandCombatRules.HelpTargetDistance : def.Sight + LandCombatRules.AutoTargetDropMargin;
        return reach <= limit && NearPost(sim, unit, def, mode, x, y, 1.0);
    }

    /// <summary>An idle defensive unit can fight something at (x, y) without going too far from its post.</summary>
    private static bool NearPost(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode, double x, double y, double margin)
    {
        if (mode != Mode.Idle || unit.Stance != UnitStance.Defensive) return true;
        var (px, py) = unit.HasPost ? (unit.PostX, unit.PostY) : (unit.X, unit.Y);
        return UnitRules.Distance(px, py, x, y) <= UnitRules.Military(sim).IdleChaseDistance + def.Range + margin;
    }

    private static bool IsBuildingTarget(GameSimulation sim, UnitState unit, BuildingState b, out BuildingDefinition def) =>
        BuildingCombatRules.IsAttackable(sim, b, out def) && BuildingCombatRules.Health(def, b) > 0
        && DiplomacyRules.AreHostile(sim, unit.OwnerId, b.OwnerId);

    // ---- acquisition ----

    /// <summary>Best target in sight (Hold: in reach) apart from <paramref name="except"/>, or none. <paramref name="current"/> is the
    /// automatic target of the unit rated the same way, none when it is not among them.</summary>
    private Choice Find(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode, int except, out Choice current)
    {
        current = Choice.None;
        if (mode == Mode.Passive) return Choice.None;
        var best = Choice.None;
        var now = Choice.None;
        var tick = sim.State.Tick;
        var hold = mode == Mode.Hold;
        var radius = hold ? def.Range : def.Sight;
        var memory = SimTime.SecondsToTicks(LandCombatRules.AttackerMemorySeconds);
        bool Lately(UnitState u) => u.LastAttackedByUnitId != 0 && tick - u.LastAttackedTick <= memory;
        var attacker = Lately(unit) ? unit.LastAttackedByUnitId : 0;
        var melee = def.Role == UnitRole.Melee;
        var walledOff = false; // an enemy in sight stands on this island, but no way leads to it
        var ignored = tick < unit.IgnoredUntilTick ? unit.IgnoredTargetId : 0;
        var island = UnitRules.IslandIndex(sim, unit);
        var nav = LandNavigation.For(sim);
        var component = sim.Map.InBounds(unit.Tile) ? nav.IslandComponentOf(unit.Tile) : 0;

        void Offer(TargetKind kind, int id, int cls, double reach, double score, int crowd)
        {
            var choice = new Choice(kind, id, cls * 2 + (reach <= def.Range ? 0 : 1), score, crowd);
            var isCurrent = kind switch
            {
                TargetKind.Unit => unit.AttackTargetUnitId == id,
                TargetKind.Ship => unit.AttackTargetShipId == id,
                _ => unit.AttackTargetBuildingId == id,
            };
            if (isCurrent && !now.BetterThan(choice)) now = choice;
            if (id != except && choice.BetterThan(best)) best = choice;
        }

        void OfferUnit(UnitState t, int cls)
        {
            if (t.OwnerId == unit.OwnerId || !LandCombatRules.IsTargetable(t) || !DiplomacyRules.AreHostile(sim, unit.OwnerId, t.OwnerId)) return;
            var reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, t, sim.Content.GetUnit(t.DefId));
            if (reach > def.Range)
            {
                if (cls == ClassUnit && reach > radius) return;
                if (ignored < 0 || ignored == t.Id || !NearPost(sim, unit, def, mode, t.X, t.Y, 0)) return;
                // Nobody walks into the water after an enemy on another island or behind a river.
                var there = sim.Map.InBounds(t.Tile) ? nav.IslandComponentOf(t.Tile) : 0;
                if (component != 0 && there != 0 ? component != there : UnitRules.IslandIndex(sim, t) != island)
                {
                    walledOff |= UnitRules.IslandIndex(sim, t) == island;
                    return;
                }
            }
            var crowd = 0;
            if (melee)
            {
                _crowd.TryGetValue(t.Id, out crowd);
                if (unit.AttackTargetUnitId == t.Id) crowd--;
            }
            var score = reach + crowd * LandCombatRules.CrowdPenalty - (t.Id == attacker ? LandCombatRules.AttackerBonus : 0);
            Offer(TargetKind.Unit, t.Id, cls, reach, score, crowd);
        }

        var search = Math.Max(radius + 0.5, hold ? 0 : LandCombatRules.HelpRadius);
        var minCx = (long)Math.Floor((unit.X - search) / CellSize);
        var maxCx = (long)Math.Floor((unit.X + search) / CellSize);
        var minCy = (long)Math.Floor((unit.Y - search) / CellSize);
        var maxCy = (long)Math.Floor((unit.Y + search) / CellSize);
        for (var cy = minCy; cy <= maxCy; cy++)
        for (var cx = minCx; cx <= maxCx; cx++)
        {
            if (!_cells.TryGetValue(CellKey(cx, cy), out var list)) continue;
            foreach (var t in list)
            {
                if (t.OwnerId != unit.OwnerId) OfferUnit(t, ClassUnit);
                else if (!hold && best.Rank > ClassUnit * 2 + 1 && Lately(t) && UnitRules.Distance(unit.X, unit.Y, t.X, t.Y) <= LandCombatRules.HelpRadius
                    && sim.State.Units.TryGetValue(t.LastAttackedByUnitId, out var shooter)
                    && UnitRules.Distance(unit.X, unit.Y, shooter.X, shooter.Y) <= LandCombatRules.HelpTargetDistance)
                    OfferUnit(shooter, ClassHelp);
            }
        }

        if (def.CanAttackShips)
            foreach (var s in sim.State.Ships.Values)
            {
                if (s.Health <= 0) continue;
                var d = LandCombatRules.ReachDistance(def, unit.X, unit.Y, s); // distance first: cheaper than hostility
                if (d <= def.Range && DiplomacyRules.CanAttackShip(sim, unit.OwnerId, s)) Offer(TargetKind.Ship, s.Id, ClassShip, d, d, 0);
            }

        foreach (var (b, bdef) in _buildings)
        {
            if (b.OwnerId == unit.OwnerId) continue;
            // DD-159: nobody goes for walls without an order, only when there is no way to an enemy (behind them).
            if (ignored == 0 && !walledOff && bdef.RuinPassable) continue;
            var d = LandCombatRules.ReachDistance(def, unit.X, unit.Y, b, bdef);
            if (d > radius || BuildingCombatRules.Health(bdef, b) <= 0 || !DiplomacyRules.AreHostile(sim, unit.OwnerId, b.OwnerId)) continue;
            if (d > def.Range)
            {
                var (nx, ny) = LandCombatRules.NearestFootprintPoint(unit.X, unit.Y, b, bdef);
                if (ignored == LandCombatRules.IgnoreAll || ignored == b.Id
                    || sim.Map.GetIslandIndex(b.Origin) != island || !NearPost(sim, unit, def, mode, nx, ny, 0)) continue;
            }
            Offer(TargetKind.Building, b.Id, PrefersBuildings(def) && d <= def.Range ? ClassSiege : ClassBuilding, d, d, 0);
        }
        current = now;
        return best;
    }

    private static bool PrefersBuildings(UnitDefinition def) => def.VsBuilding > 1.0;

    /// <summary>A chasing unit turns to a target it can hit at once or one that is clearly closer, and to a less crowded one when it is
    /// stuck. A unit at a building or ship turns to enemy units (not a cannoneer that fires at a building).</summary>
    private void Reconsider(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode)
    {
        var chases = unit.Orders.Count > 0 && unit.Orders[0].Kind == UnitOrderKind.Chase;
        var best = Find(sim, unit, def, mode, 0, out var current);
        // A target known only from a comrade it no longer hits: anything in sight is better.
        if (current.Kind == TargetKind.None) current = current with { Rank = ClassHelp * 2 + 1 };
        if (best.Kind == TargetKind.None) return;
        if (current.InReach && current.Rank / 2 == best.Rank / 2) return;
        if (best.Rank < current.Rank || best.Rank == current.Rank && best.Score + LandCombatRules.SwitchAdvantage <= current.Score)
        {
            Take(sim, unit, def, best);
            return;
        }
        if (!chases || current.InReach || unit.StuckTicks < LandCombatRules.StuckTicks) return;
        var id = unit.AttackTargetUnitId;
        if (id == 0) return;
        var other = Find(sim, unit, def, mode, id, out _);
        if (other.Kind != TargetKind.None && other.Rank == current.Rank && other.Crowd < current.Crowd) Take(sim, unit, def, other);
    }

    /// <summary>The target is lost: takes the next one or drops the chase, so the order before it goes on.</summary>
    private void Replace(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode)
    {
        if (Find(sim, unit, def, mode, 0, out _) is { Kind: not TargetKind.None } next) Take(sim, unit, def, next);
        else
        {
            Count(unit, def, -1);
            LandCombatRules.DropTarget(sim, unit);
        }
    }

    /// <summary>DD-154: whoever fought something that fell in this tick goes for the next enemy before anybody moves.</summary>
    private void ReplaceFallenTargets(GameSimulation sim)
    {
        foreach (var unit in sim.State.Units.Values)
        {
            if (!LandCombatRules.IsTargetable(unit) || !LandCombatRules.HasTarget(unit)) continue;
            var fell = unit.AttackTargetUnitId != 0 ? sim.State.Units.TryGetValue(unit.AttackTargetUnitId, out var t) && t.Health <= 0
                : unit.AttackTargetBuildingId != 0 ? sim.State.Buildings.TryGetValue(unit.AttackTargetBuildingId, out var b)
                    && BuildingCombatRules.Health(sim.Content.GetBuilding(b.DefId), b) <= 0
                : sim.State.Ships.TryGetValue(unit.AttackTargetShipId, out var s) && s.Health <= 0;
            if (fell) Replace(sim, unit, UnitRules.Def(sim, unit), ModeOf(unit));
        }
    }

    /// <summary>Makes the choice the automatic target. A running chase turns to it.</summary>
    private void Take(GameSimulation sim, UnitState unit, UnitDefinition def, in Choice choice)
    {
        Count(unit, def, -1);
        LandCombatRules.ClearTarget(unit);
        unit.AttackTargetAuto = true;
        double x, y;
        switch (choice.Kind)
        {
            case TargetKind.Unit:
                unit.AttackTargetUnitId = choice.Id;
                var target = sim.State.Units[choice.Id];
                (x, y) = (target.X, target.Y);
                break;
            case TargetKind.Ship:
                unit.AttackTargetShipId = choice.Id;
                (x, y) = (unit.X, unit.Y); // only taken in reach
                break;
            default:
                unit.AttackTargetBuildingId = choice.Id;
                var b = sim.State.Buildings[choice.Id];
                (x, y) = LandCombatRules.NearestFootprintPoint(unit.X, unit.Y, b, sim.Content.GetBuilding(b.DefId));
                break;
        }
        Count(unit, def, 1);
        if (unit.Orders.Count == 0 || unit.Orders[0].Kind != UnitOrderKind.Chase) return;
        var chase = unit.Orders[0];
        (chase.TargetX, chase.TargetY, chase.ReturnX, chase.ReturnY, chase.NotifyUnreachable) = (x, y, 0, 0, false);
        unit.Replans = 0;
        UnitRules.RequestPath(sim, unit);
    }

    private void Count(UnitState unit, UnitDefinition def, int change)
    {
        if (unit.AttackTargetUnitId == 0 || def.Role != UnitRole.Melee) return;
        _crowd[unit.AttackTargetUnitId] = _crowd.GetValueOrDefault(unit.AttackTargetUnitId) + change;
    }

    private static void ReturnToPost(GameSimulation sim, UnitState unit)
    {
        if (UnitRules.Distance(unit.X, unit.Y, unit.PostX, unit.PostY) <= UnitRules.ArrivalRadius)
        {
            unit.HasPost = false;
            return;
        }
        unit.Orders.Add(new UnitOrder { Kind = UnitOrderKind.Return, TargetX = unit.PostX, TargetY = unit.PostY });
        unit.Replans = 0;
        UnitRules.RequestPath(sim, unit);
    }

    // ---- acting ----

    private static void Act(GameSimulation sim, UnitState unit, UnitDefinition def, Mode mode,
        ref List<(UnitState, int)>? dead, ref List<(BuildingState, int)>? destroyed, ref List<(ShipState, int, int)>? sunk)
    {
        UnitState? targetUnit = null;
        BuildingState? targetBuilding = null;
        BuildingDefinition? targetDef = null;
        ShipState? targetShip = null;
        double reach, tx, ty;
        if (unit.AttackTargetUnitId != 0)
        {
            targetUnit = sim.State.Units[unit.AttackTargetUnitId];
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, targetUnit, sim.Content.GetUnit(targetUnit.DefId));
            (tx, ty) = (targetUnit.X, targetUnit.Y);
        }
        else if (unit.AttackTargetBuildingId != 0)
        {
            targetBuilding = sim.State.Buildings[unit.AttackTargetBuildingId];
            targetDef = sim.Content.GetBuilding(targetBuilding.DefId);
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, targetBuilding, targetDef);
            (tx, ty) = LandCombatRules.NearestFootprintPoint(unit.X, unit.Y, targetBuilding, targetDef);
        }
        else
        {
            targetShip = sim.State.Ships[unit.AttackTargetShipId];
            reach = LandCombatRules.ReachDistance(def, unit.X, unit.Y, targetShip);
            (tx, ty) = (targetShip.X, targetShip.Y);
        }

        if (reach > def.Range)
        {
            if (unit.AttackTargetAuto && mode == Mode.Hold) return;
            if (targetShip is null) Chase(sim, unit, tx, ty, mode);
            else ChaseShip(sim, unit, targetShip, force: false);
            return;
        }

        unit.Engaged = true;
        if (UnitRules.Distance(unit.X, unit.Y, tx, ty) > 1e-9) unit.Rotation = MarketCartRules.HeadingDegrees(unit.X, unit.Y, tx, ty);
        if (unit.AttackCooldownTicks > 0) return;
        unit.AttackCooldownTicks = Math.Max(1, SimTime.SecondsToTicks(def.CooldownSeconds));
        var tick = sim.State.Tick;
        if (def.FiresCannonballs)
        {
            var shooter = new CannonballRules.Shooter(unit.OwnerId, CannonSource.Unit, unit.Id, unit.DefId, unit.X, unit.Y);
            var owner = targetBuilding?.OwnerId ?? targetShip?.OwnerId ?? 0;
            if (SimConstants.IsPirate(owner)) PirateVisitRules.VoidTribute(sim, unit.OwnerId, owner);
            if (targetUnit is not null) CannonballRules.FireAtUnit(sim, shooter, targetUnit, def.Damage);
            else if (targetBuilding is not null) CannonballRules.FireAtBuilding(sim, shooter, targetBuilding, targetDef!, def.Damage);
            else CannonballRules.FireAtShip(sim, shooter, targetShip!, def.Damage);
            return;
        }
        if (targetUnit is not null)
        {
            var damage = LandCombatRules.Damage(def.Damage, def.MultiplierAgainstUnit(targetUnit.DefId));
            if (sim.Grid.TerritoryOwnerAt(targetUnit.Tile) == targetUnit.OwnerId) (unit.LastHitOwnerId, unit.LastHitTick) = (targetUnit.OwnerId, tick);
            if (LandCombatRules.DamageUnit(sim, targetUnit, damage, unit.OwnerId, unit.Id, byUnit: true)) (dead ??= []).Add((targetUnit, unit.Id));
        }
        else if (targetBuilding is not null)
        {
            var damage = LandCombatRules.Damage(def.Damage, def.VsBuilding);
            if (SimConstants.IsPirate(targetBuilding.OwnerId)) PirateVisitRules.VoidTribute(sim, unit.OwnerId, targetBuilding.OwnerId);
            (unit.LastHitOwnerId, unit.LastHitTick) = (targetBuilding.OwnerId, tick);
            if (BuildingCombatRules.ApplyDamage(sim, targetDef!, targetBuilding, damage, unit.OwnerId, unit.Id))
                (destroyed ??= []).Add((targetBuilding, unit.Id));
        }
        else
        {
            var damage = LandCombatRules.Damage(def.Damage, def.VsShip);
            var ship = targetShip!;
            if (SimConstants.IsPirate(ship.OwnerId)) PirateVisitRules.VoidTribute(sim, unit.OwnerId, ship.OwnerId);
            ship.Health = Math.Max(0, ship.Health - damage);
            ship.LastAttackedByOwnerId = unit.OwnerId;
            ship.LastAttackedTick = tick;
            sim.Emit(new SimEvent(tick, SimEventType.ShipAttacked, unit.OwnerId)
            {
                EntityId = unit.Id,
                Value = ship.Id,
                Message = damage.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
            if (ship.Health <= 0) (sunk ??= []).Add((ship, unit.Id, unit.OwnerId));
        }
    }

    private static void Chase(GameSimulation sim, UnitState unit, double tx, double ty, Mode mode)
    {
        if (unit.AttackTargetAuto && mode == Mode.Idle && unit.Stance == UnitStance.Defensive && !unit.HasPost)
            (unit.HasPost, unit.PostX, unit.PostY) = (true, unit.X, unit.Y);
        if (unit.Orders.Count > 0 && unit.Orders[0].Kind == UnitOrderKind.Chase)
        {
            var o = unit.Orders[0];
            if (UnitRules.Distance(o.TargetX, o.TargetY, tx, ty) <= LandCombatRules.ChaseRepathDistance) return;
            (o.TargetX, o.TargetY) = (tx, ty);
            UnitRules.RequestPath(sim, unit);
            return;
        }
        unit.Orders.Insert(0, new UnitOrder
        {
            Kind = UnitOrderKind.Chase,
            TargetX = tx,
            TargetY = ty,
            NotifyUnreachable = !unit.AttackTargetAuto,
        });
        unit.Waypoints.Clear();
        unit.WaypointIndex = 0;
        unit.Replans = 0;
        UnitRules.RequestPath(sim, unit);
    }

    /// <summary>DD-077: walks a unit with an explicit ship target to the <see cref="LandCombatRules.ShorePoint"/>. The
    /// chase remembers the ship position in <see cref="UnitOrder.ReturnX"/>/<see cref="UnitOrder.ReturnY"/> and plans
    /// again once the ship moved more than <see cref="LandCombatRules.ChaseRepathDistance"/>. A unit waiting at the
    /// coast checks every <see cref="LandCombatRules.ScanIntervalTicks"/> ticks and walks on when the shore point is
    /// further away than that distance. <paramref name="force"/> plans at once (attack command).</summary>
    internal static void ChaseShip(GameSimulation sim, UnitState unit, ShipState ship, bool force)
    {
        if (unit.Orders.Count > 0 && unit.Orders[0].Kind == UnitOrderKind.Chase)
        {
            var o = unit.Orders[0];
            if (!force && UnitRules.Distance(o.ReturnX, o.ReturnY, ship.X, ship.Y) <= LandCombatRules.ChaseRepathDistance) return;
            if (LandCombatRules.ShorePoint(sim, unit, ship) is not { } p)
            {
                UnitRules.CompleteOrder(sim, unit);
                return;
            }
            (o.TargetX, o.TargetY, o.ReturnX, o.ReturnY) = (p.X, p.Y, ship.X, ship.Y);
            UnitRules.RequestPath(sim, unit);
            return;
        }
        if (unit.Orders.Count > 0) return;
        if (!force && (sim.State.Tick + unit.Id) % LandCombatRules.ScanIntervalTicks != 0) return;
        if (LandCombatRules.ShorePoint(sim, unit, ship) is not { } point) return;
        var minDistance = force ? UnitRules.ArrivalRadius : LandCombatRules.ChaseRepathDistance;
        if (UnitRules.Distance(unit.X, unit.Y, point.X, point.Y) <= minDistance) return;
        unit.Orders.Insert(0, new UnitOrder
        {
            Kind = UnitOrderKind.Chase,
            TargetX = point.X,
            TargetY = point.Y,
            NotifyUnreachable = true,
            ReturnX = ship.X,
            ReturnY = ship.Y,
        });
        unit.Waypoints.Clear();
        unit.WaypointIndex = 0;
        unit.Replans = 0;
        UnitRules.RequestPath(sim, unit);
    }

    // ---- caches ----

    private static long CellKey(long cx, long cy) => (cy << 32) ^ (cx & 0xFFFFFFFFL);

    private void BuildCells(GameSimulation sim)
    {
        foreach (var list in _cells.Values)
        {
            list.Clear();
            _freeLists.Push(list);
        }
        _cells.Clear();
        _crowd.Clear();
        foreach (var u in sim.State.Units.Values)
        {
            if (!LandCombatRules.IsTargetable(u)) continue;
            if (u.AttackTargetUnitId != 0) Count(u, UnitRules.Def(sim, u), 1);
            var key = CellKey((long)Math.Floor(u.X / CellSize), (long)Math.Floor(u.Y / CellSize));
            if (!_cells.TryGetValue(key, out var list))
            {
                list = _freeLists.Count > 0 ? _freeLists.Pop() : [];
                _cells[key] = list;
            }
            list.Add(u);
        }
    }

    private void CollectBuildings(GameSimulation sim)
    {
        _buildings.Clear();
        if (!ReferenceEquals(_defenseContent, sim.Content))
        {
            _defenseIds.Clear();
            foreach (var def in sim.Content.Buildings)
                if (def.Defense is not null) _defenseIds.Add(def.Id);
            _defenseContent = sim.Content;
        }
        foreach (var b in sim.State.Buildings.Values)
            if (_defenseIds.Contains(b.DefId) && BuildingCombatRules.IsAttackable(sim, b, out var def) && BuildingCombatRules.Health(def, b) > 0)
                _buildings.Add((b, def));
    }
}

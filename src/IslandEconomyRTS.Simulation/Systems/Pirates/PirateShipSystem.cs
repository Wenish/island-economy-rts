using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 pipeline step after the nests: behaviour of the crews' pirate ships (docs/design/PirateSystem.md,
/// "Kein Allwissen", "Festes Revier", "Verhalten", "Überfall", "Weiße Flagge"). Only ships of wave.pirateShipId of
/// active crews with a revier act; the founder ship belongs to the wave system. Each ship decides once per
/// behaviour.decisionSeconds (staggered by ship id); movement, combat and repairs use the normal ship systems.
/// <list type="bullet">
/// <item>Retreat: below behaviour.retreatHealthFraction a ship drops its task and returns to the nest (if any).</item>
/// <item>Patrol: a ship with full cargo that fits the nest returns; otherwise it hunts the best visible player ship
/// (within sightRadius of the ship, inside the revier, hostile, not under a white flag; contract target first, then
/// unarmed, then nearest, then id), else starts a raid (see <see cref="PirateRaidRules"/>), else sails to a random
/// water tile of the revier zones (<see cref="PirateRevier.RandomPatrolTile"/>, PirateRng).</item>
/// <item>Hunt: chases with an AttackShip order; ends when the target is gone, protected, out of sight
/// (1.5 × sightRadius) or either ship is more than leashMargin tiles from the revier (<see cref="InRevier"/>). A
/// surrendered target is boarded:
/// <see cref="PirateLootRules.TakeCargo"/>, then the ship returns with the loot.</item>
/// <item>Raid: warning event once within raid.warningDistance of the dock; aborted (event) when the Kontor is
/// defended there; after raid.plunderSeconds at the dock <see cref="PirateLootRules.Plunder"/>, then return.</item>
/// <item>Return: sails to the nest Kontor, unloads into the nest stock (the rest stays aboard), waits for the nest's
/// repair (below the retreat share until repaired, else at most repairWaitSeconds), then patrols.</item>
/// <item>Fence trip (<see cref="PirateFenceRules"/>, one ship per crew): a patrolling ship with a free slot starts it
/// when the surplus is worth fence.surplusValueThreshold (loads at the nest first) or buying completes the planned
/// build-list item (<see cref="PirateFenceRules.ShoppingNeed"/>); a full ship with surplus aboard
/// sails straight to the trader. It sells and buys at the nearest trader, brings the goods home and patrols again.
/// It may leave the revier, never hunts or raids and only returns fire (NavalCombatSystem).</item>
/// <item>Rival crews: ships of other crews inside the revier are hunted after player ships; the clash ends at the
/// damage floor (<see cref="PirateClashRules"/>).</item>
/// </list></summary>
public sealed class PirateShipSystem : ISimulationSystem
{
    /// <summary>A hunted ship farther than this many sight radii is lost from view.</summary>
    public const double LoseSightFactor = 1.5;
    private const int PatrolPointTries = 4;
    private const int SnapRadius = 6;

    public string Name => "PirateShips";

    public void Update(GameSimulation sim)
    {
        var state = sim.State;
        if (!state.Match.PiratesEnabled || state.PirateCrews.Count == 0) return;
        var p = sim.Content.Pirates;
        var interval = Math.Max(1, SimTime.SecondsToTicks(p.Behaviour.DecisionSeconds));
        List<ShipState>? due = null;
        foreach (var ship in state.Ships.Values)
        {
            if (!SimConstants.IsPirate(ship.OwnerId) || ship.DefId != p.Wave.PirateShipId || ship.Health <= 0) continue;
            if ((state.Tick + ship.Id) % interval != 0) continue;
            (due ??= []).Add(ship);
        }
        if (due is null) return;
        var raids = new PirateRaidRules.Context(sim);
        foreach (var ship in due)
        {
            if (!state.Ships.ContainsKey(ship.Id) || state.FindPirateCrew(ship.OwnerId) is not { } crew) continue;
            if (crew.Status != PirateCrewStatus.Active || !crew.HasRevier) continue;
            if (crew.NestBuildingId == 0 && crew.FounderShipId == ship.Id) continue;
            Decide(sim, crew, ship, interval, raids);
        }
    }

    private static void Decide(GameSimulation sim, PirateCrewState crew, ShipState ship, int interval, PirateRaidRules.Context raids)
    {
        var def = sim.Content.GetShip(ship.DefId);
        var behaviour = sim.Content.Pirates.Behaviour;
        if (ship.PirateTask != PirateShipTask.Return && ship.Health < def.MaxHealth * behaviour.RetreatHealthFraction
            && PirateNestRules.NestSettlement(sim.State, crew) is not null)
        {
            ClearTask(ship, stop: true);
            StartReturn(sim, crew, ship);
            return;
        }
        switch (ship.PirateTask)
        {
            case PirateShipTask.Hunt: StepHunt(sim, crew, ship, def); break;
            case PirateShipTask.Raid: StepRaid(sim, crew, ship, def, interval, raids); break;
            case PirateShipTask.Return: StepReturn(sim, crew, ship, def, interval); break;
            case PirateShipTask.FenceTrip: StepFence(sim, crew, ship, def); break;
            default: StepPatrol(sim, crew, ship, def, raids); break;
        }
    }

    // ---------------------------------------------------------------- patrol

    private static void StepPatrol(GameSimulation sim, PirateCrewState crew, ShipState ship, ShipDefinition def, PirateRaidRules.Context raids)
    {
        if (FreeSlots(ship) == 0)
        {
            if (TryStartFence(sim, crew, ship, direct: true)) return;
            if (PirateNestRules.NestSettlement(sim.State, crew) is { } nest && PirateLootRules.CanDeliver(ship, nest))
            {
                StartReturn(sim, crew, ship);
                return;
            }
        }
        if (ship.MountedCannons > 0 && FindHuntTarget(sim, crew, ship) is { } prey)
        {
            ship.PirateTask = PirateShipTask.Hunt;
            ship.PirateTargetId = prey.Id;
            MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.AttackShip, TargetId = prey.Id, TargetX = prey.X, TargetY = prey.Y }, append: false);
            return;
        }
        if (TryStartRaid(sim, crew, ship, raids)) return;
        if (FreeSlots(ship) > 0 && TryStartFence(sim, crew, ship, direct: false)) return;
        if (ship.Orders.Count == 0 || (!InRevier(sim, crew, ship.X, ship.Y, Leash(sim)) && !InRevier(sim, crew, ship.Orders[0].TargetX, ship.Orders[0].TargetY, 0)))
            SailToPatrolPoint(sim, crew, ship);
    }

    /// <summary>Best visible ship to hunt (see the class summary): player ships before rival crew ships, or null.
    /// A ship under a white flag does not hunt rival crews.</summary>
    public static ShipState? FindHuntTarget(GameSimulation sim, PirateCrewState crew, ShipState ship)
    {
        var sight = sim.Content.Pirates.Behaviour.SightRadius;
        var sightSq = sight * sight;
        var surrendered = ship.IsSurrendered(sim.State.Tick);
        ShipState? best = null;
        (int Contract, int Rival, int Armed, double Dist, int Id) bestKey = default;
        foreach (var s in sim.State.Ships.Values)
        {
            if (s.Health <= 0 || !DiplomacyRules.CanAttackShip(sim, crew.Id, s)) continue;
            var rival = PirateClashRules.IsClash(crew.Id, s.OwnerId);
            if (rival ? surrendered : !sim.State.Players.ContainsKey(s.OwnerId)) continue;
            var dSq = DistSq(ship.X, ship.Y, s.X, s.Y);
            if (dSq > sightSq || !InRevier(sim, crew, s.X, s.Y, 0)) continue;
            var key = (PirateRaidRules.HasContractAgainst(sim, crew, s.OwnerId) ? 0 : 1, rival ? 1 : 0, s.MountedCannons > 0 ? 1 : 0, dSq, s.Id);
            if (best is not null && key.CompareTo(bestKey) >= 0) continue;
            best = s;
            bestKey = key;
        }
        return best;
    }

    private static void SailToPatrolPoint(GameSimulation sim, PirateCrewState crew, ShipState ship)
    {
        var nav = WaterNavigation.For(sim);
        var here = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3);
        if (here is null) return;
        var component = nav.ComponentOf(here.Value);
        var rng = sim.State.PirateRng;
        if (crew.RevierIslands is not null)
        {
            for (var i = 0; i < PatrolPointTries; i++)
            {
                if (PirateRevier.RandomPatrolTile(sim, crew, rng) is not { } t) break;
                if (nav.NearestNavigable(t, SnapRadius, component) is not { } point || !PirateRevier.IsInRevier(sim, crew, point)) continue;
                MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = point.X + 0.5, TargetY = point.Y + 0.5 }, append: false);
                return;
            }
        }
        var radius = sim.Content.Pirates.RevierRadius * sim.Content.Pirates.Behaviour.PatrolRadiusFactor;
        TilePos? target = null;
        for (var i = 0; i < PatrolPointTries && target is null; i++)
        {
            var angle = rng.NextDouble() * 2 * Math.PI;
            var r = Math.Sqrt(rng.NextDouble()) * radius;
            var t = WaterNavigation.TileAt(crew.RevierX + Math.Cos(angle) * r, crew.RevierY + Math.Sin(angle) * r);
            if (!sim.Map.InBounds(t)) continue;
            target = nav.NearestNavigable(t, SnapRadius, component);
        }
        target ??= nav.NearestNavigable(WaterNavigation.TileAt(crew.RevierX, crew.RevierY), (int)radius, component);
        if (target is not { } goal) return;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = goal.X + 0.5, TargetY = goal.Y + 0.5 }, append: false);
    }

    // ---------------------------------------------------------------- hunt

    private static void StepHunt(GameSimulation sim, PirateCrewState crew, ShipState ship, ShipDefinition def)
    {
        var leash = Leash(sim);
        if (!sim.State.Ships.TryGetValue(ship.PirateTargetId, out var target) || target.Health <= 0
            || !InRevier(sim, crew, target.X, target.Y, leash) || !InRevier(sim, crew, ship.X, ship.Y, leash)
            || !DiplomacyRules.AreHostile(sim, crew.Id, target.OwnerId))
        {
            DropHunt(sim, crew, ship);
            return;
        }
        var distSq = DistSq(ship.X, ship.Y, target.X, target.Y);
        if (target.IsSurrendered(sim.State.Tick))
        {
            var reach = Math.Max(def.AttackRange, def.DockingRange);
            if (distSq <= reach * reach)
            {
                PirateLootRules.TakeCargo(sim, ship, target);
                ClearTask(ship, stop: true);
                AfterLoot(sim, crew, ship);
                return;
            }
            if (ship.Orders.Count == 0 || ship.Orders[0].Kind != ShipOrderKind.Move
                || DistSq(ship.Orders[0].TargetX, ship.Orders[0].TargetY, target.X, target.Y) > 4)
                MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = target.X, TargetY = target.Y }, append: false);
            return;
        }
        var lose = sim.Content.Pirates.Behaviour.SightRadius * LoseSightFactor;
        if (distSq > lose * lose)
        {
            DropHunt(sim, crew, ship);
            return;
        }
        if (ship.Orders.Count == 0 || ship.Orders[0].Kind != ShipOrderKind.AttackShip || ship.Orders[0].TargetId != target.Id)
            MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.AttackShip, TargetId = target.Id, TargetX = target.X, TargetY = target.Y }, append: false);
    }

    private static void DropHunt(GameSimulation sim, PirateCrewState crew, ShipState ship)
    {
        ClearTask(ship, stop: true);
        SailToPatrolPoint(sim, crew, ship);
    }

    // ---------------------------------------------------------------- raid

    private static bool TryStartRaid(GameSimulation sim, PirateCrewState crew, ShipState ship, PirateRaidRules.Context raids)
    {
        if (FreeSlots(ship) == 0 || sim.State.Tick < crew.NextRaidTick) return false;
        foreach (var other in sim.State.Ships.Values)
            if (other.OwnerId == crew.Id && other.PirateTask == PirateShipTask.Raid && other.Id != ship.Id) return false;
        if (PirateRaidRules.ChooseTarget(sim, crew, ship, raids) is not { } target) return false;
        if (!MaritimeRules.TryGetHarbour(sim, target.Id, out var harbour)) return false;
        ship.PirateTask = PirateShipTask.Raid;
        ship.PirateTargetId = target.Id;
        ship.PirateTaskTicks = 0;
        ship.PirateWarned = false;
        PirateRaidRules.NoteRaidStarted(sim, crew, target);
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = harbour.DockX, TargetY = harbour.DockY }, append: false);
        return true;
    }

    private static void StepRaid(GameSimulation sim, PirateCrewState crew, ShipState ship, ShipDefinition def, int interval, PirateRaidRules.Context raids)
    {
        var raid = sim.Content.Pirates.Raid;
        if (!sim.State.Settlements.TryGetValue(ship.PirateTargetId, out var target) || !DiplomacyRules.AreHostile(sim, crew.Id, target.OwnerId)
            || !MaritimeRules.TryGetHarbour(sim, target.Id, out var harbour) || ship.PathUnreachable)
        {
            ship.PathUnreachable = false;
            ClearTask(ship, stop: true);
            return;
        }
        var dist = Math.Sqrt(DistSq(ship.X, ship.Y, harbour.DockX, harbour.DockY));
        if (dist <= raid.WarningDistance)
        {
            if (!ship.PirateWarned)
            {
                ship.PirateWarned = true;
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateRaidWarning, target.OwnerId) { EntityId = target.Id, Value = crew.Id });
            }
            if (PirateRaidRules.IsDefended(sim, target, raids))
            {
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateRaidAborted, target.OwnerId) { EntityId = target.Id, Value = crew.Id });
                ClearTask(ship, stop: true);
                SailToPatrolPoint(sim, crew, ship);
                return;
            }
        }
        if (dist > def.DockingRange + MaritimeRules.DockArrivalRadius)
        {
            ship.PirateTaskTicks = 0;
            if (ship.Orders.Count == 0)
                MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = harbour.DockX, TargetY = harbour.DockY }, append: false);
            return;
        }
        if (ship.PirateTaskTicks == 0)
        {
            ship.PirateTaskTicks = Math.Max(1, SimTime.SecondsToTicks(raid.PlunderSeconds));
            return;
        }
        ship.PirateTaskTicks -= interval;
        if (ship.PirateTaskTicks > 0) return;

        var taken = PirateLootRules.Plunder(sim, ship, target, raid.PlunderShare);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateRaid, target.OwnerId)
        {
            EntityId = target.Id,
            Value = crew.Id,
            Message = PirateLootRules.Summary(taken),
        });
        PirateIntelRules.NoteSighting(sim, target.OwnerId, crew.Id);
        ClearTask(ship, stop: true);
        AfterLoot(sim, crew, ship);
    }

    /// <summary>A full ship with surplus aboard goes fencing, otherwise loot goes home.</summary>
    private static void AfterLoot(GameSimulation sim, PirateCrewState crew, ShipState ship)
    {
        if (FreeSlots(ship) == 0 && TryStartFence(sim, crew, ship, direct: true)) return;
        if (MaritimeRules.CargoTotal(ship) > 0) StartReturn(sim, crew, ship);
    }

    // ---------------------------------------------------------------- return

    private static void StartReturn(GameSimulation sim, PirateCrewState crew, ShipState ship)
    {
        if (PirateNestRules.NestSettlement(sim.State, crew) is not { } nest || !MaritimeRules.TryGetHarbour(sim, nest.Id, out var harbour))
        {
            ClearTask(ship, stop: false);
            return;
        }
        ship.PirateTask = PirateShipTask.Return;
        ship.PirateTargetId = 0;
        ship.PirateTaskTicks = 0;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = harbour.DockX, TargetY = harbour.DockY }, append: false);
    }

    private static void StepReturn(GameSimulation sim, PirateCrewState crew, ShipState ship, ShipDefinition def, int interval)
    {
        var state = sim.State;
        if (PirateNestRules.NestSettlement(state, crew) is not { } nest || !state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)
            || sim.Content.FindBuilding(kontor.DefId) is not { } kontorDef)
        {
            ClearTask(ship, stop: false);
            return;
        }
        if (!FleetRules.InRepairRange(ship, def, kontor, kontorDef))
        {
            if (ship.PathUnreachable)
            {
                ship.PathUnreachable = false;
                ClearTask(ship, stop: true);
            }
            else if (ship.Orders.Count == 0) StartReturn(sim, crew, ship);
            return;
        }
        PirateLootRules.Deliver(ship, nest);
        if (FleetRules.RepairQueued(sim, ship.Id))
        {
            ship.PirateTaskTicks = 0;
            return;
        }
        if (ship.Health >= def.MaxHealth)
        {
            ClearTask(ship, stop: false);
            return;
        }
        ship.PirateTaskTicks += interval;
        var behaviour = sim.Content.Pirates.Behaviour;
        if (ship.Health >= def.MaxHealth * behaviour.RetreatHealthFraction && ship.PirateTaskTicks >= SimTime.SecondsToTicks(behaviour.RepairWaitSeconds))
            ClearTask(ship, stop: false);
    }

    /// <summary>Drops the ship's task and sends it to its nest (a crew ship that lost a clash); without a nest it just
    /// stops.</summary>
    public static void SendHome(GameSimulation sim, ShipState ship)
    {
        ClearTask(ship, stop: true);
        if (sim.State.FindPirateCrew(ship.OwnerId) is { } crew) StartReturn(sim, crew, ship);
    }

    // ---------------------------------------------------------------- fence trip

    /// <summary>Starts a fence trip (see the class summary); <paramref name="direct"/> = sell the cargo surplus without
    /// loading at the nest first.</summary>
    private static bool TryStartFence(GameSimulation sim, PirateCrewState crew, ShipState ship, bool direct)
    {
        var state = sim.State;
        if (PirateNestRules.NestSettlement(state, crew) is not { } nest || !state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)) return false;
        foreach (var other in state.Ships.Values)
            if (other.OwnerId == crew.Id && other.PirateTask == PirateShipTask.FenceTrip && other.Id != ship.Id) return false;
        if (PirateFenceRules.NearestTrader(sim, ship) is not { } trader) return false;
        var reserve = PirateFenceRules.Reserve(sim, crew, nest, kontor);
        if (direct)
        {
            if (PirateFenceRules.SellableCargo(sim, nest, ship, trader, reserve) <= 0) return false;
        }
        else if (PirateFenceRules.SurplusValue(sim, nest, ship, trader, reserve) < sim.Content.Pirates.Fence.SurplusValueThreshold
                 && !PirateFenceRules.ShoppingNeed(sim, crew, nest, kontor, ship, trader)) return false;
        ClearTask(ship, stop: false);
        ship.PirateTask = PirateShipTask.FenceTrip;
        ship.PirateTargetId = trader.Id;
        ship.PirateFenceLeg = direct ? PirateFenceLeg.Sell : PirateFenceLeg.Load;
        if (direct) SailToTrader(sim, ship, trader);
        else SailToNest(sim, ship, nest);
        return true;
    }

    private static void StepFence(GameSimulation sim, PirateCrewState crew, ShipState ship, ShipDefinition def)
    {
        var state = sim.State;
        if (!state.Traders.TryGetValue(ship.PirateTargetId, out var trader) || PirateNestRules.NestSettlement(state, crew) is not { } nest
            || !state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor) || sim.Content.FindBuilding(kontor.DefId) is not { } kontorDef)
        {
            ClearTask(ship, stop: true);
            return;
        }
        if (ship.PirateFenceLeg == PirateFenceLeg.Sell)
        {
            if (!MaritimeRules.TryGetHarbour(sim, trader.Id, out var harbour)) { ClearTask(ship, stop: true); return; }
            var reach = MaritimeRules.DockingRange(harbour, def) + MaritimeRules.DockArrivalRadius;
            if (DistSq(ship.X, ship.Y, harbour.DockX, harbour.DockY) > reach * reach)
            {
                if (ship.PathUnreachable) NextFenceLeg(sim, ship, nest, PirateFenceLeg.Home);
                else if (ship.Orders.Count == 0) SailToTrader(sim, ship, trader);
                return;
            }
            PirateFenceRules.Trade(sim, crew, ship, trader, nest, kontor);
            NextFenceLeg(sim, ship, nest, PirateFenceLeg.Home);
            return;
        }
        if (!FleetRules.InRepairRange(ship, def, kontor, kontorDef))
        {
            if (ship.PathUnreachable) ClearTask(ship, stop: true);
            else if (ship.Orders.Count == 0) SailToNest(sim, ship, nest);
            return;
        }
        if (ship.PirateFenceLeg == PirateFenceLeg.Home)
        {
            PirateLootRules.Deliver(ship, nest);
            ClearTask(ship, stop: false);
            return;
        }
        var reserve = PirateFenceRules.Reserve(sim, crew, nest, kontor);
        PirateFenceRules.Load(sim, ship, nest, trader, reserve);
        if (PirateFenceRules.SellableCargo(sim, nest, ship, trader, reserve) <= 0 && !PirateFenceRules.ShoppingNeed(sim, crew, nest, kontor, ship, trader))
        {
            ClearTask(ship, stop: false);
            return;
        }
        ship.PirateFenceLeg = PirateFenceLeg.Sell;
        SailToTrader(sim, ship, trader);
    }

    private static void NextFenceLeg(GameSimulation sim, ShipState ship, SettlementState nest, PirateFenceLeg leg)
    {
        ship.PathUnreachable = false;
        ship.PirateFenceLeg = leg;
        SailToNest(sim, ship, nest);
    }

    private static void SailToTrader(GameSimulation sim, ShipState ship, TraderState trader)
    {
        if (!MaritimeRules.TryGetHarbour(sim, trader.Id, out var harbour)) return;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = harbour.DockX, TargetY = harbour.DockY }, append: false);
    }

    private static void SailToNest(GameSimulation sim, ShipState ship, SettlementState nest)
    {
        if (!MaritimeRules.TryGetHarbour(sim, nest.Id, out var harbour)) return;
        MaritimeRules.IssueOrder(sim, ship, new ShipOrder { Kind = ShipOrderKind.Move, TargetX = harbour.DockX, TargetY = harbour.DockY }, append: false);
    }

    // ---------------------------------------------------------------- helpers

    private static void ClearTask(ShipState ship, bool stop)
    {
        if (ship.PirateTask == PirateShipTask.Hunt && ship.AttackTargetShipId == ship.PirateTargetId) ship.AttackTargetShipId = 0;
        ship.PirateTask = PirateShipTask.Patrol;
        ship.PirateTargetId = 0;
        ship.PirateTaskTicks = 0;
        ship.PirateWarned = false;
        ship.PirateFenceLeg = PirateFenceLeg.Load;
        if (stop) MaritimeRules.StopShip(ship, manual: false);
    }

    private static double Leash(GameSimulation sim) => sim.Content.Pirates.Behaviour.LeashMargin;

    /// <summary>True if the point lies in the crew's revier or within <paramref name="margin"/> tiles of a revier tile
    /// (DD-070 leash; saves without an island list: within revier radius + margin of the revier centre).</summary>
    public static bool InRevier(GameSimulation sim, PirateCrewState crew, double x, double y, double margin)
    {
        if (crew.RevierIslands is null)
        {
            var r = sim.Content.Pirates.RevierRadius + margin;
            return DistSq(x, y, crew.RevierX, crew.RevierY) <= r * r;
        }
        var tile = WaterNavigation.TileAt(x, y);
        if (PirateRevier.IsInRevier(sim, crew, tile)) return true;
        var m = (int)Math.Floor(margin);
        var mSq = margin * margin;
        for (var dy = -m; dy <= m; dy++)
        for (var dx = -m; dx <= m; dx++)
            if (dx * dx + dy * dy <= mSq && PirateRevier.IsInRevier(sim, crew, tile.Offset(dx, dy))) return true;
        return false;
    }

    private static int FreeSlots(ShipState ship)
    {
        var n = 0;
        foreach (var slot in ship.Cargo)
            if (slot.Resource is null || slot.Amount == 0) n++;
        return n;
    }

    private static double DistSq(double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        return dx * dx + dy * dy;
    }
}

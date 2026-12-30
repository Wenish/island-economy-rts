using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-073: why a Trading Post's capture bar does not fill (client tooltip). Append new values at the end.</summary>
public enum CaptureBlock
{
    /// <summary>The capture bar fills.</summary>
    None,
    /// <summary>Foreign units stand near the Trading Post, but none of their owners is at war with its owner.</summary>
    NotAtWar,
    PeacefulMode,
    /// <summary>A land unit of the owner or an ally stands within <see cref="MilitaryDefinition.CaptureDefenderRadius"/>.</summary>
    DefendersNearby,
    /// <summary>An intact tower or castle of the owner stands within <see cref="MilitaryDefinition.CaptureDefenseBuildingRadius"/>.</summary>
    DefenseBuildingNearby,
    /// <summary>No foreign land unit within <see cref="MilitaryDefinition.CaptureRadius"/>.</summary>
    NoAttackers,
    /// <summary>Pirate Trading Posts and settlements without a player owner cannot be captured.</summary>
    NotCapturable,
}

/// <summary>DD-073: capture state of one Trading Post. <see cref="Capturer"/> is the player whose units would fill the
/// bar (0 = none), <see cref="Attackers"/> its unit count in range and <see cref="RatePerSecond"/> the fill rate while
/// <see cref="Block"/> is <see cref="CaptureBlock.None"/>. <see cref="Progress"/> and <see cref="ProgressOwnerId"/> are
/// the stored bar.</summary>
public readonly record struct CaptureStatus(double Progress, int ProgressOwnerId, int Capturer, int Attackers, double RatePerSecond, CaptureBlock Block);

/// <summary>DD-073 capture rules. Only land units on land count. Several attacking players: only the one with the
/// most units in range fills the bar (tie → lower player id); when that player changes the bar restarts at 0.</summary>
public static class ConquestRules
{
    /// <summary>Capture state of the Trading Post <paramref name="kontorId"/> (a building id), or null if it is not
    /// the Trading Post of a settlement.</summary>
    public static CaptureStatus? Status(GameSimulation sim, int kontorId)
    {
        if (!sim.State.Buildings.TryGetValue(kontorId, out var kontor)
            || !sim.State.Settlements.TryGetValue(kontor.SettlementId, out var settlement)
            || settlement.TradingPostBuildingId != kontorId) return null;
        return Evaluate(sim, settlement, kontor);
    }

    public static double FillRate(MilitaryDefinition mil, int attackers) =>
        attackers <= 0 ? 0 : Math.Min(mil.CaptureMaxRate, mil.CaptureBaseRate + mil.CaptureRatePerExtraUnit * (attackers - 1));

    internal static CaptureStatus Evaluate(GameSimulation sim, SettlementState settlement, BuildingState kontor)
    {
        var owner = settlement.OwnerId;
        CaptureStatus Result(int capturer, int count, CaptureBlock block) =>
            new(kontor.CaptureProgress, kontor.CaptureOwnerId, capturer, count, block == CaptureBlock.None ? FillRate(UnitRules.Military(sim), count) : 0, block);

        var def = sim.Content.FindBuilding(kontor.DefId);
        if (owner <= 0 || def is null) return Result(0, 0, CaptureBlock.NotCapturable);
        var mil = UnitRules.Military(sim);

        SortedDictionary<int, int>? counts = null;
        var defenders = false;
        foreach (var u in sim.State.Units.Values)
        {
            if (!u.IsOnLand) continue;
            var d = UnitRules.DistanceToFootprint(u.X, u.Y, kontor, def);
            if (u.OwnerId == owner || DiplomacyRules.GetStatus(sim, owner, u.OwnerId) == DiplomaticStatus.Alliance)
            {
                if (d <= mil.CaptureDefenderRadius) defenders = true;
                continue;
            }
            if (d > mil.CaptureRadius) continue;
            counts ??= new SortedDictionary<int, int>();
            counts[u.OwnerId] = counts.GetValueOrDefault(u.OwnerId) + 1;
        }
        if (counts is null) return Result(0, 0, CaptureBlock.NoAttackers);
        if (sim.State.Match.PeacefulMode) return Result(0, 0, CaptureBlock.PeacefulMode);

        var capturer = 0;
        var best = 0;
        foreach (var (player, n) in counts)
            if (n > best && DiplomacyRules.AreHostile(sim, player, owner))
            {
                best = n;
                capturer = player;
            }
        if (capturer == 0) return Result(0, 0, CaptureBlock.NotAtWar);
        if (defenders) return Result(capturer, best, CaptureBlock.DefendersNearby);
        if (HasDefenseBuildingNear(sim, owner, kontor, def, mil)) return Result(capturer, best, CaptureBlock.DefenseBuildingNearby);
        return Result(capturer, best, CaptureBlock.None);
    }

    /// <summary>An intact (completed, not ruined) tower or castle of <paramref name="owner"/> near the Trading Post.</summary>
    private static bool HasDefenseBuildingNear(GameSimulation sim, int owner, BuildingState kontor, BuildingDefinition kontorDef, MilitaryDefinition mil)
    {
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != owner || b.Construction != ConstructionState.Completed || b.IsRuin) continue;
            if (sim.Content.FindBuilding(b.DefId) is not { } def || !(def.TrainsUnits || def.Id == mil.TowerBuildingId)) continue;
            var (cx, cy) = UnitRules.FootprintCentre(b, def);
            if (UnitRules.DistanceToFootprint(cx, cy, kontor, kontorDef) <= mil.CaptureDefenseBuildingRadius) return true;
        }
        return false;
    }

    /// <summary>One second of capture for one settlement: fill, restart on a new capturer, decay, transfer at 100.</summary>
    internal static void Step(GameSimulation sim, SettlementState settlement)
    {
        if (!sim.State.Buildings.TryGetValue(settlement.TradingPostBuildingId, out var kontor)) return;
        var status = Evaluate(sim, settlement, kontor);
        if (status.Block != CaptureBlock.None)
        {
            if (kontor.CaptureProgress <= 0) return;
            kontor.CaptureProgress = Math.Max(0, kontor.CaptureProgress - UnitRules.Military(sim).CaptureDecayPerSecond);
            if (kontor.CaptureProgress == 0) kontor.CaptureOwnerId = 0;
            return;
        }
        if (kontor.CaptureOwnerId != status.Capturer)
        {
            kontor.CaptureOwnerId = status.Capturer;
            kontor.CaptureProgress = 0;
        }
        kontor.CaptureProgress = Math.Min(100, kontor.CaptureProgress + status.RatePerSecond);
        if (kontor.CaptureProgress >= 100) SettlementTransfer.Transfer(sim, settlement, status.Capturer);
    }
}

/// <summary>Pipeline step 7a (after troop transport): Trading Post capture once per second, settlements in id order.</summary>
public sealed class ConquestSystem : ISimulationSystem
{
    private readonly List<SettlementState> _settlements = [];

    public string Name => "Conquest";

    public void Update(GameSimulation sim)
    {
        if (!SimTime.IsDue(sim.State.Tick, SimConstants.TicksPerSecond)) return;
        _settlements.Clear();
        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId <= 0) continue;
            if (sim.State.Units.Count == 0
                && (!sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var k) || k.CaptureProgress <= 0)) continue;
            _settlements.Add(s);
        }
        foreach (var s in _settlements) ConquestRules.Step(sim, s);
    }
}

/// <summary>DD-073: hands a whole settlement to its conqueror.</summary>
public static class SettlementTransfer
{
    /// <summary>Points per conquered settlement (score component "Siege").</summary>
    public const int SiegePointsPerSettlement = 50;

    /// <summary>Moves the settlement with all its buildings (construction sites and ruins included), roads, fields,
    /// residents, island inventory, Marketplaces and market carts to <paramref name="newOwner"/>. Trade offers and
    /// the building material lock are cleared, training and shipyard queues lapse without refund, the old owner's
    /// units healing inside step out. Units, ships and trade routes keep their owners.</summary>
    public static void Transfer(GameSimulation sim, SettlementState settlement, int newOwner)
    {
        var state = sim.State;
        var oldOwner = settlement.OwnerId;
        if (oldOwner == newOwner || !state.Players.ContainsKey(newOwner)) return;
        // DD-134: a settlement lost before the next victory check still counts as once owned.
        if (!state.Victory.Continued && state.Players.TryGetValue(oldOwner, out var loser)
            && sim.Content.FindVictoryCondition(state.Victory.ConditionId)?.Type == VictoryType.Military)
            loser.HadSettlement = true;

        settlement.OwnerId = newOwner;
        settlement.TradeOffers.Clear();
        settlement.BuildingMaterialLocked = false;

        var buildings = new List<BuildingState>();
        foreach (var b in state.Buildings.Values)
        {
            if (b.SettlementId != settlement.Id) continue;
            buildings.Add(b);
            b.OwnerId = newOwner;
            b.Training = null;
            b.Shipyard?.Queue.Clear();
            b.CaptureProgress = 0;
            b.CaptureOwnerId = 0;
            b.PickupBlocked = false;
        }

        foreach (var u in state.Units.Values)
        {
            if (u.OwnerId == newOwner) continue;
            var inside = u.HealingAtId != 0 ? buildings.Find(b => b.Id == u.HealingAtId) : null;
            if (inside is not null) HealingRules.Release(sim, u, inside);
            if (u.HealTargetId != 0 && buildings.Exists(b => b.Id == u.HealTargetId)) u.HealTargetId = 0;
        }

        var territory = state.TerritorySettlement;
        foreach (var (idx, road) in state.Roads)
            if (road.SettlementId == settlement.Id
                || (road.OwnerId == oldOwner && idx >= 0 && idx < territory.Length && territory[idx] == settlement.Id))
                road.OwnerId = newOwner;
        foreach (var (idx, veg) in state.Vegetation)
            if (veg.OwnerId == oldOwner && idx >= 0 && idx < territory.Length && territory[idx] == settlement.Id)
                veg.OwnerId = newOwner;
        foreach (var cart in state.Carts.Values)
            if (cart.SettlementId == settlement.Id) cart.OwnerId = newOwner;
        foreach (var cart in state.MarketCarts.Values)
            if (cart.SettlementId == settlement.Id) cart.OwnerId = newOwner;
        foreach (var rel in state.Diplomacy.Values)
            if (rel.ActiveFavor is { } favor && favor.SettlementId == settlement.Id) rel.ActiveFavor = null;

        var conqueror = state.Players[newOwner];
        conqueror.ExploredIslands.TryAdd(settlement.IslandId, state.Tick);
        ConstructionRules.RecordBuildingUnlocks(sim, conqueror);
        conqueror.ConqueredSettlements++;
        var from = conqueror.ConqueredFrom ??= new SortedDictionary<int, int>();
        from[oldOwner] = from.GetValueOrDefault(oldOwner) + 1;

        sim.Grid.Rebuild();
        sim.Grid.BuildingStateChanged();

        sim.Emit(new SimEvent(state.Tick, SimEventType.SettlementConquered, newOwner) { EntityId = settlement.Id, Value = oldOwner, Message = settlement.Name });
        sim.Emit(new SimEvent(state.Tick, SimEventType.SettlementLost, oldOwner) { EntityId = settlement.Id, Value = newOwner, Message = settlement.Name });
    }
}

/// <summary>DD-073: a player without settlement, ship and land unit is defeated.</summary>
public static class DefeatRules
{
    /// <summary>Marks newly defeated players (ascending id) and emits <see cref="SimEventType.PlayerDefeated"/>.
    /// With <paramref name="military"/> (DD-134) a player who once owned a settlement and owns none is defeated too;
    /// their remaining ships and units are removed.</summary>
    public static void Check(GameSimulation sim, bool military = false)
    {
        var state = sim.State;
        HashSet<int>? alive = null;
        HashSet<int>? settled = null;
        if (military)
        {
            settled = [];
            foreach (var s in state.Settlements.Values) settled.Add(s.OwnerId);
        }
        foreach (var p in state.Players.Values)
        {
            if (p.IsDefeated) continue;
            if (settled is not null)
            {
                if (settled.Contains(p.Id))
                {
                    p.HadSettlement = true;
                    continue;
                }
                if (p.HadSettlement)
                {
                    RemoveForces(sim, p.Id);
                    alive?.Remove(p.Id);
                }
            }
            alive ??= AlivePlayers(state);
            if (alive.Contains(p.Id)) continue;
            p.IsDefeated = true;
            sim.Emit(new SimEvent(state.Tick, SimEventType.PlayerDefeated, p.Id) { EntityId = p.Id });
            GrantTriumphalArches(sim, p.Id);
        }
    }

    /// <summary>Removes every ship and unit of <paramref name="playerId"/> with the combat cleanup.</summary>
    private static void RemoveForces(GameSimulation sim, int playerId)
    {
        var state = sim.State;
        var ships = new List<ShipState>();
        foreach (var s in state.Ships.Values)
            if (s.OwnerId == playerId) ships.Add(s);
        foreach (var ship in ships)
        {
            Maritime.NavalCombatSystem.DestroyShip(sim, ship, 0, SimConstants.NoPlayer);
            foreach (var route in state.TradeRoutes.Values)
                if (route.Vehicle == TradeVehicle.Ship) route.ShipIds.Remove(ship.Id);
            foreach (var u in state.Units.Values)
            {
                if (u.AttackTargetShipId == ship.Id) LandCombatRules.DropTarget(sim, u);
                if (u.BoardShipId == ship.Id) u.BoardShipId = 0;
            }
        }

        var units = new List<UnitState>();
        foreach (var u in state.Units.Values)
            if (u.OwnerId == playerId) units.Add(u);
        foreach (var unit in units)
        {
            if (unit.EmbarkedShipId != 0 && state.Ships.TryGetValue(unit.EmbarkedShipId, out var carrier))
            {
                carrier.EmbarkedUnitIds?.Remove(unit.Id);
                carrier.DisembarkUnitIds?.Remove(unit.Id);
            }
            LandCombatRules.KillUnit(sim, unit, 0);
        }
    }

    /// <summary>DD-077: every player that conquered a settlement of the defeated player earns one triumphal arch.</summary>
    private static void GrantTriumphalArches(GameSimulation sim, int defeatedId)
    {
        foreach (var conqueror in sim.State.Players.Values)
        {
            if (conqueror.Id == defeatedId || conqueror.ConqueredFrom?.GetValueOrDefault(defeatedId) is not > 0) continue;
            conqueror.TriumphalArchCredits++;
            sim.Emit(new SimEvent(sim.State.Tick, SimEventType.TriumphalArchUnlocked, conqueror.Id)
                { EntityId = defeatedId, Value = conqueror.TriumphalArchCredits });
        }
    }

    private static HashSet<int> AlivePlayers(GameState state)
    {
        var alive = new HashSet<int>();
        foreach (var s in state.Settlements.Values) alive.Add(s.OwnerId);
        foreach (var s in state.Ships.Values) alive.Add(s.OwnerId);
        foreach (var u in state.Units.Values) alive.Add(u.OwnerId);
        return alive;
    }
}

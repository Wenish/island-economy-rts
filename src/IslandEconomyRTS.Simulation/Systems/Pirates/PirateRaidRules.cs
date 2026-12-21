using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 raid targets (docs/design/PirateSystem.md, "Überfall").
/// <list type="bullet">
/// <item>Candidates: player settlements with a harbour on an island of the crew's revier (<see cref="PirateRevier"/>;
/// old saves without an island list: Trading Post centre in the revier circle), on an island the crew has explored,
/// owned by a player the crew is hostile to (no tribute), reachable by the ship and not defended.</item>
/// <item>DD-070 home islands (the owner's start island): treated like any island while a contract against the owner is
/// active; otherwise only when no secondary island qualifies, the crew <see cref="NeedsResources"/> and the per-owner
/// home cooldown (raid.homeRaidCooldownSeconds, <see cref="PirateCrewState.NextHomeRaidTicks"/>) has run out.</item>
/// <item>Defended: an armed ship of the owner or an ally within raid.abortArmedShipRadius of the Trading Post, or an
/// intact, enabled firing tower of the owner or an ally whose range covers the dock tile.</item>
/// <item>Order: contract target first, then weakest defence (firing towers of the settlement + armed friendly ships
/// within twice the abort radius), then round robin over owners (the first owner id above
/// <see cref="PirateCrewState.RaidCursorPlayerId"/>, wrapping), then distance to the ship, then settlement id.</item>
/// </list></summary>
public static class PirateRaidRules
{
    /// <summary>Per-update cache of the intact firing defense buildings (built on first use).</summary>
    public sealed class Context(GameSimulation sim)
    {
        private List<(BuildingState Building, BuildingDefinition Def)>? _towers;

        public List<(BuildingState Building, BuildingDefinition Def)> Towers
        {
            get
            {
                if (_towers is not null) return _towers;
                _towers = [];
                foreach (var b in sim.State.Buildings.Values)
                {
                    if (!b.Enabled || !BuildingCombatRules.IsAttackable(sim, b, out var def) || def.Defense is not { CanFire: true }) continue;
                    if (BuildingCombatRules.Health(def, b) > 0) _towers.Add((b, def));
                }
                return _towers;
            }
        }
    }

    public static bool HasContractAgainst(GameSimulation sim, PirateCrewState crew, int playerId)
    {
        foreach (var c in crew.Contracts)
            if (c.TargetPlayerId == playerId && c.ExpiresTick > sim.State.Tick) return true;
        return false;
    }

    /// <summary>True if the settlement lies on its owner's start (home) island.</summary>
    public static bool IsHomeIsland(GameSimulation sim, SettlementState settlement)
    {
        if (!sim.State.Players.TryGetValue(settlement.OwnerId, out var owner)) return false;
        foreach (var sp in sim.Map.Definition.StartPositions)
            if (sp.Index == owner.StartPositionIndex) return sp.HomeIslandId == settlement.IslandId;
        return false;
    }

    /// <summary>A raid on the settlement counts as a home raid: its owner's home island without a contract against him.</summary>
    public static bool IsHomeRaid(GameSimulation sim, PirateCrewState crew, SettlementState settlement) =>
        !HasContractAgainst(sim, crew, settlement.OwnerId) && IsHomeIsland(sim, settlement);

    /// <summary>True while the crew's home-raid cooldown against the player runs.</summary>
    public static bool HomeRaidCoolingDown(GameSimulation sim, PirateCrewState crew, int playerId) =>
        crew.NextHomeRaidTicks is { } ticks && ticks.TryGetValue(playerId, out var next) && sim.State.Tick < next;

    /// <summary>Starts the crew's raid cooldown (and the per-owner home cooldown for a home raid).</summary>
    public static void NoteRaidStarted(GameSimulation sim, PirateCrewState crew, SettlementState target)
    {
        var raid = sim.Content.Pirates.Raid;
        crew.NextRaidTick = sim.State.Tick + SimTime.SecondsToTicks(raid.CooldownSeconds);
        crew.RaidCursorPlayerId = target.OwnerId;
        if (IsHomeRaid(sim, crew, target))
            (crew.NextHomeRaidTicks ??= new())[target.OwnerId] = sim.State.Tick + SimTime.SecondsToTicks(raid.HomeRaidCooldownSeconds);
    }

    /// <summary>DD-070: the crew lacks goods (docs/design/PirateRevier.md, "Heimatinsel bei Rohstoffbedarf"): a nest hut
    /// lacks rum or another need, or the nest stock misses goods of the planned build-list items (next building, ship or
    /// stage upgrade, <see cref="PirateNestSystem.NextPlannedCost"/>).</summary>
    public static bool NeedsResources(GameSimulation sim, PirateCrewState crew)
    {
        if (crew.RumShortage) return true;
        var state = sim.State;
        if (PirateNestRules.NestSettlement(state, crew) is not { } nest || !state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)) return false;
        var threshold = sim.Content.Balance.NeedMetThreshold;
        foreach (var b in state.Buildings.Values)
        {
            if (b.SettlementId != nest.Id || b.IsRuin || b.Residence is not { Residents: > 0 } r) continue;
            foreach (var (_, met) in r.NeedSatisfaction)
                if (met < threshold) return true;
        }
        if (PirateNestSystem.NextPlannedCost(sim, crew, nest, kontor) is not { } planned) return false;
        foreach (var g in planned.Goods)
            if (ConstructionRules.Available(nest, g.Resource) < g.Amount) return true;
        return false;
    }

    /// <summary>Best raid target for the ship (see the class summary), or null.</summary>
    public static SettlementState? ChooseTarget(GameSimulation sim, PirateCrewState crew, ShipState ship, Context ctx)
    {
        var state = sim.State;
        var nav = WaterNavigation.For(sim);
        var component = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3) is { } at ? nav.ComponentOf(at) : 0;
        if (component == 0) return null;
        SettlementState? best = null, bestHome = null;
        (int Contract, int Defence, int Turn, int Owner, double Dist, int Id) bestKey = default, bestHomeKey = default;
        foreach (var s in state.Settlements.Values)
        {
            if (!state.Players.ContainsKey(s.OwnerId) || !DiplomacyRules.AreHostile(sim, crew.Id, s.OwnerId)) continue;
            if (!crew.ExploredIslands.ContainsKey(s.IslandId)) continue;
            if (!state.Buildings.TryGetValue(s.TradingPostBuildingId, out var kontor) || sim.Content.FindBuilding(kontor.DefId) is not { } kontorDef) continue;
            if (!InRevier(sim, crew, s, kontor, kontorDef)) continue;
            var contract = HasContractAgainst(sim, crew, s.OwnerId);
            var home = !contract && IsHomeIsland(sim, s);
            if (home && HomeRaidCoolingDown(sim, crew, s.OwnerId)) continue;
            if (!MaritimeRules.TryGetHarbour(sim, s.Id, out var harbour) || nav.ComponentOf(harbour.DockTile) != component) continue;
            if (IsDefended(sim, s, ctx)) continue;
            var key = (contract ? 0 : 1, DefenceScore(sim, s, kontor, kontorDef, ctx), s.OwnerId > crew.RaidCursorPlayerId ? 0 : 1, s.OwnerId,
                DistSq(ship.X, ship.Y, harbour.DockX, harbour.DockY), s.Id);
            if (home)
            {
                if (bestHome is not null && key.CompareTo(bestHomeKey) >= 0) continue;
                (bestHome, bestHomeKey) = (s, key);
                continue;
            }
            if (best is not null && key.CompareTo(bestKey) >= 0) continue;
            best = s;
            bestKey = key;
        }
        if (best is not null || bestHome is null) return best;
        return NeedsResources(sim, crew) ? bestHome : null;
    }

    /// <summary>The settlement's island belongs to the crew's revier (without an island list: the Trading Post centre
    /// lies in the old revier circle).</summary>
    private static bool InRevier(GameSimulation sim, PirateCrewState crew, SettlementState s, BuildingState kontor, BuildingDefinition kontorDef)
    {
        if (crew.RevierIslands is not null) return PirateRevier.ContainsIsland(sim, crew, sim.Map.GetIslandIndex(s.IslandId));
        var (kx, ky) = Footprint.Center(kontor.Origin, kontorDef.Footprint.Width, kontorDef.Footprint.Height, kontor.Rotation);
        var r = sim.Content.Pirates.RevierRadius;
        return DistSq(kx, ky, crew.RevierX, crew.RevierY) <= r * r;
    }

    /// <summary>Abort condition of a raid (see the class summary).</summary>
    public static bool IsDefended(GameSimulation sim, SettlementState settlement, Context ctx)
    {
        if (!sim.State.Buildings.TryGetValue(settlement.TradingPostBuildingId, out var kontor) || sim.Content.FindBuilding(kontor.DefId) is not { } kontorDef)
            return false;
        var radius = sim.Content.Pirates.Raid.AbortArmedShipRadius;
        foreach (var s in sim.State.Ships.Values)
            if (s.Health > 0 && s.MountedCannons > 0 && IsFriendly(sim, s.OwnerId, settlement.OwnerId)
                && FleetRules.DistanceToFootprint(s, kontor, kontorDef) <= radius) return true;
        if (MaritimeRules.SettlementDockTile(sim, settlement) is not { } dock) return false;
        foreach (var (b, def) in ctx.Towers)
            if (IsFriendly(sim, b.OwnerId, settlement.OwnerId) && DistanceToFootprint(dock.X + 0.5, dock.Y + 0.5, b, def) <= def.Defense!.Range) return true;
        return false;
    }

    private static int DefenceScore(GameSimulation sim, SettlementState settlement, BuildingState kontor, BuildingDefinition kontorDef, Context ctx)
    {
        var score = 0;
        foreach (var (b, _) in ctx.Towers)
            if (b.SettlementId == settlement.Id) score++;
        var radius = 2 * sim.Content.Pirates.Raid.AbortArmedShipRadius;
        foreach (var s in sim.State.Ships.Values)
            if (s.Health > 0 && s.MountedCannons > 0 && IsFriendly(sim, s.OwnerId, settlement.OwnerId)
                && FleetRules.DistanceToFootprint(s, kontor, kontorDef) <= radius) score++;
        return score;
    }

    /// <summary>Same player, or players in an alliance / fixed team.</summary>
    private static bool IsFriendly(GameSimulation sim, int ownerId, int playerId) =>
        ownerId == playerId || (ownerId > 0 && DiplomacyRules.GetStatus(sim, ownerId, playerId) == DiplomaticStatus.Alliance);

    private static double DistanceToFootprint(double x, double y, BuildingState b, BuildingDefinition def)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var dx = Math.Max(Math.Max(b.Origin.X - x, 0), x - (b.Origin.X + w));
        var dy = Math.Max(Math.Max(b.Origin.Y - y, 0), y - (b.Origin.Y + h));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double DistSq(double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        return dx * dx + dy * dy;
    }
}

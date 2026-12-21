using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-069 raid targets (docs/design/PirateSystem.md, "Überfall").
/// <list type="bullet">
/// <item>Candidates: player settlements with a harbour whose Trading Post centre lies in the crew's revier, on an
/// island the crew has explored, owned by a player the crew is hostile to (no tribute), reachable by the ship and not
/// defended. Home islands (the owner's start island) only while a contract against the owner is active.</item>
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

    /// <summary>Best raid target for the ship (see the class summary), or null.</summary>
    public static SettlementState? ChooseTarget(GameSimulation sim, PirateCrewState crew, ShipState ship, Context ctx)
    {
        var state = sim.State;
        var nav = WaterNavigation.For(sim);
        var component = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3) is { } at ? nav.ComponentOf(at) : 0;
        if (component == 0) return null;
        var radiusSq = sim.Content.Pirates.RevierRadius * sim.Content.Pirates.RevierRadius;
        SettlementState? best = null;
        (int Contract, int Defence, int Turn, int Owner, double Dist, int Id) bestKey = default;
        foreach (var s in state.Settlements.Values)
        {
            if (!state.Players.ContainsKey(s.OwnerId) || !DiplomacyRules.AreHostile(sim, crew.Id, s.OwnerId)) continue;
            if (!crew.ExploredIslands.ContainsKey(s.IslandId)) continue;
            if (!state.Buildings.TryGetValue(s.TradingPostBuildingId, out var kontor) || sim.Content.FindBuilding(kontor.DefId) is not { } kontorDef) continue;
            var (kx, ky) = Footprint.Center(kontor.Origin, kontorDef.Footprint.Width, kontorDef.Footprint.Height, kontor.Rotation);
            if (DistSq(kx, ky, crew.RevierX, crew.RevierY) > radiusSq) continue;
            var contract = HasContractAgainst(sim, crew, s.OwnerId);
            if (!contract && IsHomeIsland(sim, s)) continue;
            if (!MaritimeRules.TryGetHarbour(sim, s.Id, out var harbour) || nav.ComponentOf(harbour.DockTile) != component) continue;
            if (IsDefended(sim, s, ctx)) continue;
            var key = (contract ? 0 : 1, DefenceScore(sim, s, kontor, kontorDef, ctx), s.OwnerId > crew.RaidCursorPlayerId ? 0 : 1, s.OwnerId,
                DistSq(ship.X, ship.Y, harbour.DockX, harbour.DockY), s.Id);
            if (best is not null && key.CompareTo(bestKey) >= 0) continue;
            best = s;
            bestKey = key;
        }
        return best;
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

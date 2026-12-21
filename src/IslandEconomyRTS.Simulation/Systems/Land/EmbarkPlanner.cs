using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Land;

/// <summary>DD-072: a place where a ship meets land units: a navigable water tile and a passable land tile among its
/// 8 neighbours.</summary>
public readonly record struct TransportPoint(TilePos Water, TilePos Land);

/// <summary>DD-072: finds embark and landing points for troop transports. Candidates are navigable water tiles in the
/// ship's water body with a passable land tile of the wanted land area among their 8 neighbours, within
/// <see cref="SearchRadius"/> of the units' centre (embark) or the target (landing). Scan order is row-major, so ties
/// keep the smaller tile index.</summary>
public static class EmbarkPlanner
{
    public const int SearchRadius = 40;
    /// <summary>Embark points next to an own Trading Post quay (dock tile within <see cref="OwnHarbourRange"/>) cost this share.</summary>
    public const double OwnHarbourFactor = 0.7;
    public const int OwnHarbourRange = 2;
    /// <summary>A ship already this close to an embark point boards there without moving far.</summary>
    public const double NearShipRadius = 2.5;
    /// <summary>A target on water snaps to land within this radius ("unload here").</summary>
    public const int LandingSnapRadius = 8;

    /// <summary>Water body of the ship (0 = stuck on land).</summary>
    public static int ShipComponent(WaterNavigation water, ShipState ship)
    {
        var tile = WaterNavigation.TileAt(ship.X, ship.Y);
        return water.ComponentOf(water.NearestNavigable(tile, 3) ?? tile);
    }

    /// <summary>Land area a unit stands in (a blocked tile uses the nearest passable tile nearby; 0 = none).</summary>
    public static int UnitComponent(GameSimulation sim, LandNavigation land, UnitState unit)
    {
        var tile = unit.Tile;
        if (!sim.Map.InBounds(tile)) return 0;
        if (land.IsPassable(tile, unit.OwnerId)) return land.IslandComponentOf(tile);
        var island = sim.Map.GetIslandIndex(tile);
        if (island < 0) return 0;
        return land.NearestPassable(unit.X, unit.Y, LandNavigation.StartSnapRadius, unit.OwnerId, island) is { } free ? land.IslandComponentOf(free) : 0;
    }

    /// <summary>Land area of the unit closest to the centre of the group (the group's island).</summary>
    public static int GroupComponent(GameSimulation sim, LandNavigation land, IReadOnlyList<UnitState> units)
    {
        if (units.Count == 0) return 0;
        double cx = 0, cy = 0;
        foreach (var u in units) { cx += u.X; cy += u.Y; }
        cx /= units.Count;
        cy /= units.Count;
        var best = units[0];
        foreach (var u in units)
            if (UnitRules.Distance(u.X, u.Y, cx, cy) < UnitRules.Distance(best.X, best.Y, cx, cy)) best = u;
        return UnitComponent(sim, land, best);
    }

    /// <summary>Best embark point for the units (all in <paramref name="landComponent"/>): score = sailing time of the
    /// ship (straight distance / max speed) + longest walking time of a unit, ×<see cref="OwnHarbourFactor"/> at an own
    /// quay. A point within <see cref="NearShipRadius"/> of the ship wins (the nearest such). Null = none.</summary>
    public static TransportPoint? FindEmbarkPoint(GameSimulation sim, ShipState ship, ShipDefinition shipDef, IReadOnlyList<UnitState> units, int landComponent)
    {
        if (units.Count == 0 || landComponent == 0) return null;
        var water = WaterNavigation.For(sim);
        var land = LandNavigation.For(sim);
        var shipComponent = ShipComponent(water, ship);
        if (shipComponent == 0) return null;
        double cx = 0, cy = 0;
        foreach (var u in units) { cx += u.X; cy += u.Y; }
        cx /= units.Count;
        cy /= units.Count;
        var speeds = units.Select(u => sim.Content.GetUnit(u.DefId).Speed).ToArray();
        var docks = OwnDockTiles(sim, ship.OwnerId);

        TransportPoint? best = null, near = null;
        var bestScore = double.MaxValue;
        var nearDist = double.MaxValue;
        var ctx = (int)Math.Floor(cx);
        var cty = (int)Math.Floor(cy);
        for (var y = cty - SearchRadius; y <= cty + SearchRadius; y++)
        for (var x = ctx - SearchRadius; x <= ctx + SearchRadius; x++)
        {
            var w = new TilePos(x, y);
            if (!water.IsNavigable(w) || water.ComponentOf(w) != shipComponent) continue;
            if (LandNeighbour(land, w, ship.OwnerId, landComponent, cx, cy) is not { } l) continue;
            var shipDist = UnitRules.Distance(ship.X, ship.Y, x + 0.5, y + 0.5);
            if (shipDist <= NearShipRadius && shipDist < nearDist)
            {
                nearDist = shipDist;
                near = new TransportPoint(w, l);
            }
            var walk = 0.0;
            for (var k = 0; k < units.Count; k++)
                walk = Math.Max(walk, UnitRules.Distance(units[k].X, units[k].Y, l.X + 0.5, l.Y + 0.5) / speeds[k]);
            var score = shipDist / shipDef.MaxSpeed + walk;
            if (NearDock(docks, w)) score *= OwnHarbourFactor;
            if (score < bestScore)
            {
                bestScore = score;
                best = new TransportPoint(w, l);
            }
        }
        return near ?? best;
    }

    /// <summary>Landing point nearest to the target (its land tile closest to the target centre) in the ship's water
    /// body; the target must be passable land (a water target snaps within <see cref="LandingSnapRadius"/>). Null =
    /// none. <paramref name="targetTile"/> is the snapped target.</summary>
    public static TransportPoint? FindLandingPoint(GameSimulation sim, ShipState ship, double x, double y, out TilePos targetTile)
    {
        var water = WaterNavigation.For(sim);
        var land = LandNavigation.For(sim);
        targetTile = LandNavigation.TileAt(x, y);
        if (!sim.Map.InBounds(targetTile)) return null;
        if (!land.IsPassable(targetTile, ship.OwnerId))
        {
            if (land.NearestPassable(x, y, LandingSnapRadius, ship.OwnerId) is not { } snapped) return null;
            targetTile = snapped;
        }
        var component = land.IslandComponentOf(targetTile);
        var shipComponent = ShipComponent(water, ship);
        if (component == 0 || shipComponent == 0) return null;
        double tx = targetTile.X + 0.5, ty = targetTile.Y + 0.5;
        TransportPoint? best = null;
        var bestScore = double.MaxValue;
        for (var wy = targetTile.Y - SearchRadius; wy <= targetTile.Y + SearchRadius; wy++)
        for (var wx = targetTile.X - SearchRadius; wx <= targetTile.X + SearchRadius; wx++)
        {
            var w = new TilePos(wx, wy);
            if (!water.IsNavigable(w) || water.ComponentOf(w) != shipComponent) continue;
            if (LandNeighbour(land, w, ship.OwnerId, component, tx, ty) is not { } l) continue;
            var score = UnitRules.Distance(l.X + 0.5, l.Y + 0.5, tx, ty);
            if (score < bestScore)
            {
                bestScore = score;
                best = new TransportPoint(w, l);
            }
        }
        return best;
    }

    /// <summary>Passable neighbour of a water tile in the land area, closest to (px, py) (neighbour order on ties).</summary>
    public static TilePos? LandNeighbour(LandNavigation land, TilePos water, int ownerId, int component, double px, double py)
    {
        TilePos? best = null;
        var bestDist = double.MaxValue;
        foreach (var d in TilePos.AllNeighbours)
        {
            var t = new TilePos(water.X + d.X, water.Y + d.Y);
            if (land.IslandComponentOf(t) != component || !land.IsPassable(t, ownerId)) continue;
            var dist = UnitRules.Distance(t.X + 0.5, t.Y + 0.5, px, py);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = t;
            }
        }
        return best;
    }

    private static List<TilePos> OwnDockTiles(GameSimulation sim, int ownerId)
    {
        var docks = new List<TilePos>();
        foreach (var s in sim.State.Settlements.Values)
            if (s.OwnerId == ownerId && MaritimeRules.SettlementDockTile(sim, s) is { } dock) docks.Add(dock);
        return docks;
    }

    private static bool NearDock(List<TilePos> docks, TilePos w)
    {
        foreach (var d in docks)
            if (Math.Max(Math.Abs(d.X - w.X), Math.Abs(d.Y - w.Y)) <= OwnHarbourRange) return true;
        return false;
    }
}

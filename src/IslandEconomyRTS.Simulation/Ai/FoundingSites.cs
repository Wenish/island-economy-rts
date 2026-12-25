using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>Where a new settlement stands best on an island. Shared by the AI and the beginner guide (DD-130). Reads the
/// state only.</summary>
public static class FoundingSites
{
    /// <summary>Best Trading Post origin and rotation on an island: free, unclaimed footprint whose quay faces water
    /// (DD-021) reachable by the ship, with the most open buildable land around. <paramref name="nearShip"/>: only sites the ship can found
    /// right now (full <see cref="PlacementCheck.CheckFoundSettlement"/>).</summary>
    /// <param name="bonus">Added to the score of a site, null for none.</param>
    public static (TilePos Origin, int Rotation)? Best(GameSimulation sim, int playerId, int islandIndex, ShipState ship, bool nearShip, PlacementPreview scratch,
        Func<TilePos, double>? bonus = null)
    {
        var map = sim.Map;
        var nav = WaterNavigation.For(sim);
        var shipTile = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3) ?? WaterNavigation.TileAt(ship.X, ship.Y);
        var core = sim.Content.SettlementCoreBuilding;
        TilePos? best = null;
        var bestRotation = 0;
        var bestScore = double.MinValue;
        // DD-018 shared home island: only sites clearly on the own side (distance to the own start spawn at most
        // 3/4 of the distance to any rival start on it), and staying near the own harbour weighs more.
        var startIndex = sim.State.Players[playerId].StartPositionIndex;
        var own = map.Definition.StartPositions.FirstOrDefault(p => p.Index == startIndex);
        var islandId = map.Islands[islandIndex].Id;
        var rivals = own is not null && own.HomeIslandId == islandId
            ? map.Definition.StartPositions.Where(p => p.Index != own.Index && p.HomeIslandId == islandId).Select(p => p.ShipSpawn).ToList()
            : [];
        int minX = 0, minY = 0, maxX = map.Width - 1, maxY = map.Height - 1;
        if (nearShip)
        {
            var r = (int)Math.Ceiling(sim.Content.Balance.FoundSettlementMaxShipDistance) + 1;
            minX = Math.Max(0, (int)ship.X - r);
            minY = Math.Max(0, (int)ship.Y - r);
            maxX = Math.Min(map.Width - 1, (int)ship.X + r);
            maxY = Math.Min(map.Height - 1, (int)ship.Y + r);
        }
        else
        {
            // Only the island's bounding box can hold a Trading Post origin (same row-major order, same result).
            var tiles = map.IslandTileIndices(islandIndex);
            if (tiles.Length == 0) return null;
            minY = tiles[0] / map.Width;
            maxY = tiles[^1] / map.Width;
            minX = map.Width - 1;
            maxX = 0;
            foreach (var i in tiles)
            {
                var x = i % map.Width;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
            // DD-022: a quay row over the sea puts the origin one tile west or north of the island.
            minX = Math.Max(0, minX - 1);
            minY = Math.Max(0, minY - 1);
        }
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        for (var rotation = 0; rotation < 4; rotation++)
        {
            var origin = new TilePos(x, y);
            if (!SiteTilesOk(sim, origin, rotation, islandIndex, out var waterTile)) continue;
            var (w, h) = Footprint.RotatedSize(core.Footprint.Width, core.Footprint.Height, rotation);
            if (rivals.Count > 0)
            {
                var centre = origin.Offset(w / 2, h / 2);
                var ownD2 = (long)centre.DistanceSquared(own!.ShipSpawn);
                if (rivals.Any(r => 16 * ownD2 > 9L * centre.DistanceSquared(r))) continue;
            }
            if (nearShip)
            {
                if (!PlacementCheck.CheckFoundSettlement(sim, playerId, ship.Id, origin, rotation, scratch)) continue;
            }
            else if (!nav.IsReachable(shipTile, waterTile)) continue;
            var open = OpenLand(sim, Hinterland(sim, origin, rotation), 9, islandIndex);
            var dx = origin.X + w / 2.0 - ship.X;
            var dy = origin.Y + h / 2.0 - ship.Y;
            var score = open - Math.Sqrt(dx * dx + dy * dy) * (nearShip || rivals.Count > 0 ? 1.0 : 0.3) + (bonus?.Invoke(origin.Offset(w / 2, h / 2)) ?? 0);
            if (score > bestScore)
            {
                bestScore = score;
                best = origin;
                bestRotation = rotation;
            }
        }
        return best is { } b ? (b, bestRotation) : null;
    }

    private static bool SiteTilesOk(GameSimulation sim, TilePos origin, int rotation, int islandIndex, out TilePos waterTile)
    {
        var map = sim.Map;
        var core = sim.Content.SettlementCoreBuilding;
        waterTile = default;
        var (w, h) = Footprint.RotatedSize(core.Footprint.Width, core.Footprint.Height, rotation);
        if (PlacementCheck.FoundingIslandIndex(sim, origin, rotation) != islandIndex) return false;
        var nav = WaterNavigation.For(sim);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = origin.Offset(x, y);
            // DD-022/DD-037: the pier row stands on beach or over free sea.
            var pier = Footprint.IsFrontRow(origin, core.Footprint.Width, core.Footprint.Height, rotation, p);
            if (pier && nav.IsNavigable(p)) continue;
            if (!map.IsBuildable(p) || map.GetIslandIndex(p) != islandIndex) return false;
            if (pier && map.GetTerrain(map.Index(p)) != TerrainType.Beach) return false;
            var idx = map.Index(p);
            if (!sim.Grid.IsFree(idx) || sim.State.TerritorySettlement[idx] != 0) return false;
        }
        if (!PlacementCheck.FacesWater(sim, origin, rotation)) return false;
        foreach (var t in Footprint.FrontTiles(origin, core.Footprint.Width, core.Footprint.Height, rotation))
        {
            if (!nav.IsNavigable(t)) continue;
            waterTile = t;
            return true;
        }
        return false;
    }

    /// <summary>DD-021: the quay faces the sea, so open land is measured around a point 4 tiles behind the Trading
    /// Post's centre (away from the quay), where the town will grow.</summary>
    private static TilePos Hinterland(GameSimulation sim, TilePos origin, int rotation)
    {
        var core = sim.Content.SettlementCoreBuilding.Footprint;
        var (w, h) = Footprint.RotatedSize(core.Width, core.Height, rotation);
        var centre = origin.Offset(w / 2, h / 2);
        return Footprint.NormalizeRotation(rotation) switch
        {
            0 => centre.Offset(0, -HinterlandDistance),
            1 => centre.Offset(HinterlandDistance, 0),
            2 => centre.Offset(0, HinterlandDistance),
            _ => centre.Offset(-HinterlandDistance, 0),
        };
    }

    private const int HinterlandDistance = 4;

    private static int OpenLand(GameSimulation sim, TilePos center, int radius, int islandIndex)
    {
        var map = sim.Map;
        var n = 0;
        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        for (var x = center.X - radius; x <= center.X + radius; x++)
        {
            var dx = x - center.X;
            var dy = y - center.Y;
            if (dx * dx + dy * dy > radius * radius || !map.InBounds(x, y)) continue;
            var idx = map.Index(x, y);
            if (map.GetIslandIndex(idx) != islandIndex || !TerrainInfo.IsBuildable(map.GetTerrain(idx))) continue;
            if (sim.State.TerritorySettlement[idx] != 0 || !sim.Grid.IsFree(idx)) continue;
            n++;
        }
        return n;
    }
}

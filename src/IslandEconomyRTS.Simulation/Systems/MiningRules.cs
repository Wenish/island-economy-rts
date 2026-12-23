using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Worker position in tile units and phase of one extraction run.</summary>
public readonly record struct MiningWorker(double X, double Y, TilePos Target, bool Extracting, bool Returning);

public static class MiningRules
{
    /// <summary>Access tiles directly outside the mountain site's front edge (local +Y at rotation 0).</summary>
    public static List<TilePos> Entrances(TilePos origin, int width, int height, int rotation) =>
        Footprint.FrontTiles(origin, width, height, rotation);

    public static List<TilePos> Entrances(TilePos origin, BuildingDefinition def, int rotation) =>
        Footprint.FrontTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation);

    /// <summary>First access tile outside the mountain site's front edge (for focus/targeting).</summary>
    public static TilePos Entrance(TilePos origin, BuildingDefinition def, int rotation) =>
        Entrances(origin, def, rotation)[0];

    public static bool IsEntrance(TilePos origin, BuildingDefinition def, int rotation, TilePos tile)
    {
        foreach (var mouth in Entrances(origin, def, rotation))
            if (mouth == tile) return true;
        return false;
    }

    public static bool IsEntranceValid(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin, int rotation)
    {
        var grid = sim.Grid;
        var settlement = grid.TerritoryAt(origin);
        foreach (var mouth in Entrances(origin, def, rotation))
        {
            if (!sim.Map.IsBuildable(mouth) || grid.BuildingAt(mouth) != 0
                || (grid.HasRoad(mouth) && grid.RoadOwner(mouth) != playerId)
                || grid.TerritoryAt(mouth) != settlement || grid.TerritoryOwnerAt(mouth) != playerId)
                return false;
        }
        return true;
    }

    /// <summary>Keep the access tiles open for workers or a collection road, even during construction.</summary>
    public static bool IsReservedEntrance(GameSimulation sim, TilePos tile)
    {
        foreach (var d in TilePos.Orthogonal)
        {
            var neighbour = tile.Offset(d.X, d.Y);
            if (!sim.Map.InBounds(neighbour) || sim.Map.GetTerrain(neighbour) != TerrainType.Rock) continue;
            var id = sim.Grid.BuildingAt(neighbour);
            if (id != 0 && sim.State.Buildings.TryGetValue(id, out var b))
            {
                var def = sim.Content.GetBuilding(b.DefId);
                if (def.IsMountainSite && IsEntrance(b.Origin, def, b.Rotation, tile)) return true;
            }
        }
        return false;
    }

    /// <summary>A mine extracts its surveyed rock tiles when every tile of the footprint holds the mine's deposit kind.
    /// DD-083: gold is gone from the island of a destroyed native tribe.</summary>
    public static TilePos? FindTarget(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin, int rotation)
    {
        if (def.Mining is not { } mining || sim.Map.GetIsland(origin) is not { } island) return null;
        if (!ExplorationRules.IsExplored(sim, playerId, island.Id) || mining.Deposit == DepositKind.None) return null;
        if (mining.Deposit == DepositKind.Gold && Natives.NativeConflictRules.GoldRemoved(sim, island.Id)) return null;
        foreach (var tile in Footprint.Tiles(origin, def.Footprint.Width, def.Footprint.Height, rotation))
            if (!sim.Map.InBounds(tile) || sim.Map.DepositAt(tile) != mining.Deposit) return null;
        return origin;
    }

    /// <summary>ProductionTicks tracks the entire trip. The ordinary recipe completes only on
    /// return, so interruptions, save games and network snapshots reuse the production clock.</summary>
    public static MiningWorker? GetWorker(GameSimulation sim, BuildingState b, double behind = 0)
    {
        if (b.Status != ProductionStatus.Producing) return null;
        var def = sim.Content.GetBuilding(b.DefId);
        if (def.Mining is not { } mining || FindTarget(sim, b.OwnerId, def, b.Origin, b.Rotation) is not { } face)
            return null;
        var walk = SimTime.SecondsToTicks(mining.WalkSeconds);
        var t = Math.Max(0, b.ProductionTicks - behind);
        var remaining = ProductionRules.CycleTicks(def, b) - t;
        var returning = remaining <= walk;
        var extracting = t >= walk && !returning;
        var distance = Math.Clamp((returning ? remaining : t) / walk, 0, 1);

        var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var mouths = Entrances(b.Origin, def, b.Rotation);
        double mx = 0, my = 0;
        foreach (var m in mouths) { mx += m.X + 0.5; my += m.Y + 0.5; }
        mx /= mouths.Count;
        my /= mouths.Count;
        var offset = 0.48 - 0.36 * distance;
        return new MiningWorker(cx + (mx - cx) * offset, cy + (my - cy) * offset, face, extracting, returning);
    }
}

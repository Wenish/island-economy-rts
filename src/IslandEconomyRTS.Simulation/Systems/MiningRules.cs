using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Worker position in tile units and phase of one extraction run.</summary>
public readonly record struct MiningWorker(double X, double Y, TilePos Target, bool Extracting, bool Returning);

public static class MiningRules
{
    /// <summary>Road tile directly outside the portal. Clockwise from east.</summary>
    public static TilePos Entrance(TilePos origin, int rotation) => Footprint.NormalizeRotation(rotation) switch
    {
        0 => origin.Offset(1, 0),
        1 => origin.Offset(0, 1),
        2 => origin.Offset(-1, 0),
        _ => origin.Offset(0, -1),
    };

    public static bool IsEntranceValid(GameSimulation sim, int playerId, TilePos origin, int rotation)
    {
        var mouth = Entrance(origin, rotation);
        var grid = sim.Grid;
        return sim.Map.IsBuildable(mouth) && grid.BuildingAt(mouth) == 0
            && (!grid.HasRoad(mouth) || grid.RoadOwner(mouth) == playerId)
            && grid.TerritoryAt(mouth) == grid.TerritoryAt(origin) && grid.TerritoryOwnerAt(mouth) == playerId;
    }

    /// <summary>Leave space to build or replace the collection road, even during construction.</summary>
    public static bool IsReservedEntrance(GameSimulation sim, TilePos tile)
    {
        foreach (var d in TilePos.Orthogonal)
        {
            var neighbour = tile.Offset(d.X, d.Y);
            if (!sim.Map.InBounds(neighbour) || sim.Map.GetTerrain(neighbour) != TerrainType.Rock) continue;
            var id = sim.Grid.BuildingAt(neighbour);
            if (id != 0 && sim.State.Buildings.TryGetValue(id, out var b)
                && sim.Content.GetBuilding(b.DefId).Mining is { RequiresIron: true }
                && Entrance(b.Origin, b.Rotation) == tile) return true;
        }
        return false;
    }

    /// <summary>Iron is extracted inside the occupied rock. A quarry works an adjacent face
    /// in stable north, west, east, south order.</summary>
    public static TilePos? FindTarget(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin, int rotation)
    {
        if (def.Mining is not { } mining || sim.Map.GetIsland(origin) is not { } island) return null;
        if (mining.RequiresIron)
            return ExplorationRules.IsExplored(sim, playerId, island.Id) && sim.Map.HasIron(origin) ? origin : null;
        foreach (var tile in Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation))
        {
            if (!sim.Map.InBounds(tile) || sim.Map.GetTerrain(tile) != TerrainType.Rock) continue;
            var owner = sim.Grid.TerritoryOwnerAt(tile);
            if (owner != 0 && owner != playerId) continue;
            return tile;
        }
        return null;
    }

    /// <summary>ProductionTicks tracks the entire trip. The ordinary recipe completes only on
    /// return, so interruptions, save games and network snapshots reuse the production clock.</summary>
    public static MiningWorker? GetWorker(GameSimulation sim, BuildingState b)
    {
        if (b.Status != ProductionStatus.Producing) return null;
        var def = sim.Content.GetBuilding(b.DefId);
        if (def.Mining is not { } mining || FindTarget(sim, b.OwnerId, def, b.Origin, b.Rotation) is not { } face)
            return null;
        var walk = SimTime.SecondsToTicks(mining.WalkSeconds);
        var remaining = ProductionRules.CycleTicks(def, b) - b.ProductionTicks;
        var returning = remaining <= walk;
        var extracting = b.ProductionTicks >= walk && !returning;
        var distance = Math.Clamp((returning ? remaining : b.ProductionTicks) / (double)walk, 0, 1);

        if (mining.RequiresIron)
        {
            var mouth = Entrance(b.Origin, b.Rotation);
            var offset = 0.48 - 0.36 * distance;
            return new MiningWorker(face.X + 0.5 + (mouth.X - face.X) * offset,
                face.Y + 0.5 + (mouth.Y - face.Y) * offset, face, extracting, returning);
        }

        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var (x, y) = Footprint.Center(b.Origin, w, h, 0);
        // Approach the selected face from inside the lot, never entering the mountain.
        var endX = Math.Clamp(face.X + 0.5, b.Origin.X + 0.15, b.Origin.X + w - 0.15);
        var endY = Math.Clamp(face.Y + 0.5, b.Origin.Y + 0.15, b.Origin.Y + h - 0.15);
        return new MiningWorker(x + (endX - x) * distance, y + (endY - y) * distance, face, extracting, returning);
    }
}

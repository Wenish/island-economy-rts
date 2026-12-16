using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Worker position in tile units and phase of one extraction run.</summary>
public readonly record struct MiningWorker(double X, double Y, TilePos Target, bool Extracting, bool Returning);

public static class MiningRules
{
    /// <summary>Choose one orthogonal face in stable north, west, east, south order.
    /// A quarry can work any mountain. Ore is only queried after the owner's survey.</summary>
    public static TilePos? FindTarget(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin, int rotation)
    {
        if (def.Mining is not { } mining || sim.Map.GetIsland(origin) is not { } island) return null;
        if (mining.RequiresIron && !ExplorationRules.IsExplored(sim, playerId, island.Id)) return null;
        foreach (var tile in Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation))
        {
            if (!sim.Map.InBounds(tile) || sim.Map.GetTerrain(tile) != TerrainType.Rock) continue;
            if (mining.RequiresIron && !sim.Map.HasIron(tile)) continue;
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

        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var (x, y) = Footprint.Center(b.Origin, w, h, 0);
        // Approach the selected face from inside the lot, never entering the mountain.
        var endX = Math.Clamp(face.X + 0.5, b.Origin.X + 0.15, b.Origin.X + w - 0.15);
        var endY = Math.Clamp(face.Y + 0.5, b.Origin.Y + 0.15, b.Origin.Y + h - 0.15);
        return new MiningWorker(x + (endX - x) * distance, y + (endY - y) * distance, face, extracting, returning);
    }
}

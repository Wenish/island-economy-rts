using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>One workshop sends one mason. Each tile takes one second in either direction.
/// The middle of the recipe cycle is spent at the rock. Only a completed return yields bricks.</summary>
public static class QuarryRules
{
    private const int StepTicks = SimConstants.TicksPerSecond;

    public static int Occupancy(GameSimulation sim, BuildingState quarry)
    {
        var count = 0;
        foreach (var b in sim.State.Buildings.Values)
            if (b.QuarryId == quarry.Id) count++;
        return count;
    }

    public static BuildingState? FindQuarry(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin,
        int rotation, bool requireFreeSlot = true) =>
        Search(sim, playerId, def, origin, rotation, requireFreeSlot, null, out _);

    private static bool Walkable(GameSimulation sim, int settlement, TilePos tile) =>
        sim.Map.IsBuildable(tile) && sim.Grid.TerritoryAt(tile) == settlement && sim.Grid.BuildingAt(tile) == 0;

    // Multi-source BFS. The proposed footprint is blocked even during a preview, before it
    // appears in the grid. Fixed seed and neighbour order break ties on equal-length routes.
    internal static BuildingState? Search(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin,
        int rotation, bool requireFreeSlot, Dictionary<int, int>? occupied, out List<TilePos>? path)
    {
        path = null;
        var settlement = sim.Grid.TerritoryAt(origin);
        if (def.QuarryRange <= 0 || settlement == 0 || sim.Grid.TerritoryOwnerAt(origin) != playerId) return null;
        var (width, height) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var previous = new Dictionary<TilePos, TilePos>();
        var queue = new Queue<(TilePos Tile, int Steps)>();
        foreach (var start in Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation))
            if (Walkable(sim, settlement, start) && previous.TryAdd(start, start)) queue.Enqueue((start, 1));

        while (queue.TryDequeue(out var node))
        {
            foreach (var delta in TilePos.Orthogonal)
            {
                var next = node.Tile.Offset(delta.X, delta.Y);
                if (next.X >= origin.X && next.X < origin.X + width && next.Y >= origin.Y && next.Y < origin.Y + height) continue;
                var id = sim.Grid.BuildingAt(next);
                if (id == 0)
                {
                    if (node.Steps < def.QuarryRange && Walkable(sim, settlement, next) && previous.TryAdd(next, node.Tile))
                        queue.Enqueue((next, node.Steps + 1));
                    continue;
                }
                var quarry = sim.State.Buildings[id];
                if (quarry.SettlementId != settlement || quarry.OwnerId != playerId || !quarry.Enabled ||
                    quarry.Construction != ConstructionState.Completed) continue;
                var slots = sim.Content.GetBuilding(quarry.DefId).QuarrySlots;
                if (slots <= 0 || MiningRules.Entrance(quarry.Origin, quarry.Rotation) != node.Tile) continue;
                if (requireFreeSlot && (occupied?.GetValueOrDefault(id) ?? Occupancy(sim, quarry)) >= slots) continue;
                if (occupied != null)
                {
                    path = new List<TilePos>(node.Steps);
                    for (var p = node.Tile; ; p = previous[p])
                    {
                        path.Add(p);
                        if (previous[p] == p) break;
                    }
                    path.Reverse();
                }
                return quarry;
            }
        }
        return null;
    }

    public static MiningWorker? GetWorker(GameSimulation sim, BuildingState workshop)
    {
        if (workshop.Status != ProductionStatus.Producing || workshop.QuarryPath is not { Count: > 0 } path ||
            workshop.QuarryTarget is not { } target) return null;
        var def = sim.Content.GetBuilding(workshop.DefId);
        var remaining = ProductionRules.CycleTicks(def, workshop) - workshop.ProductionTicks;
        var returning = remaining <= path.Count * StepTicks;
        var extracting = !returning && workshop.ProductionTicks >= path.Count * StepTicks;
        var steps = (returning ? remaining : workshop.ProductionTicks) / (double)StepTicks;
        var index = Math.Min((int)steps, path.Count - 1);
        var end = path[index];
        var (w, h) = EconomyUtil.Size(def, workshop);
        var start = index > 0 ? path[index - 1] : new TilePos(
            Math.Clamp(end.X, workshop.Origin.X, workshop.Origin.X + w - 1),
            Math.Clamp(end.Y, workshop.Origin.Y, workshop.Origin.Y + h - 1));
        var fraction = Math.Min(1, steps - index);
        return new MiningWorker(start.X + 0.5 + (end.X - start.X) * fraction,
            start.Y + 0.5 + (end.Y - start.Y) * fraction, target, extracting, returning);
    }

    internal static void Release(BuildingState workshop)
    {
        workshop.QuarryId = 0;
        workshop.QuarryPath = null;
        workshop.QuarryTarget = null;
        workshop.ProductionTicks = 0;
    }

    // Check only the remaining route on a loaded return. If it is obstructed, wait
    // with the load instead of destroying it or walking through a new building.
    internal static void CheckTrip(GameSimulation sim, BuildingDefinition def, BuildingState workshop)
    {
        if (workshop.QuarryPath is not { Count: > 0 } path) return;
        var remaining = ProductionRules.CycleTicks(def, workshop) - workshop.ProductionTicks;
        var loaded = remaining <= path.Count * StepTicks;
        var count = loaded ? (remaining + StepTicks - 1) / StepTicks : path.Count;
        var active = sim.State.Buildings.TryGetValue(workshop.QuarryId, out var quarry) && quarry.Enabled;
        if (!loaded && !active) Release(workshop);
        else
        {
            if (!active) workshop.QuarryId = 0;
            for (var i = 0; i < count && workshop.Status == ProductionStatus.Producing; i++)
                if (!Walkable(sim, workshop.SettlementId, path[i])) workshop.Status = ProductionStatus.MissingResource;
            if (workshop.Status != ProductionStatus.Producing)
            {
                if (loaded) workshop.QuarryId = 0;
                else Release(workshop);
            }
        }
    }
}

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

    /// <summary>Tiles a workshop's mason walks on to the closest quarry, null when he reaches none. Reads the state only.</summary>
    public static IReadOnlyList<TilePos>? Way(GameSimulation sim, BuildingState workshop) =>
        Search(sim, workshop.OwnerId, sim.Content.GetBuilding(workshop.DefId), workshop.Origin, workshop.Rotation, false, [], out var path) is null ? null : path;

    private static bool Walkable(GameSimulation sim, int settlement, TilePos tile) =>
        sim.Grid.IsWalkableGround(tile) && sim.Grid.TerritoryAt(tile) == settlement && !sim.Grid.BlocksWalker(tile, sim.Grid.TerritoryOwnerAt(tile));

    // DD-010: cheapest walk (8 directions, no corner cutting) within QuarryRange straight tiles. The proposed
    // footprint is blocked even during a preview, before it appears in the grid.
    internal static BuildingState? Search(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin,
        int rotation, bool requireFreeSlot, Dictionary<int, int>? occupied, out List<TilePos>? path)
    {
        path = null;
        var settlement = sim.Grid.TerritoryAt(origin);
        if (def.QuarryRange <= 0 || settlement == 0 || sim.Grid.TerritoryOwnerAt(origin) != playerId) return null;
        var (width, height) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        bool Inside(TilePos t) => t.X >= origin.X && t.X < origin.X + width && t.Y >= origin.Y && t.Y < origin.Y + height;
        bool Walk(TilePos t) => !Inside(t) && Walkable(sim, settlement, t);
        var maxCost = def.QuarryRange * FootPaths.Straight;
        BuildingState? found = null;
        TilePos end = default;
        var search = new FootPaths.Search(sim.Map);
        search.Run(Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, rotation), Walk,
            (_, cost) => cost <= maxCost, (node, _) =>
            {
                foreach (var delta in TilePos.Orthogonal)
                {
                    var id = sim.Grid.BuildingAt(node.Offset(delta.X, delta.Y));
                    if (id == 0 || !sim.State.Buildings.TryGetValue(id, out var quarry)) continue;
                    if (quarry.SettlementId != settlement || quarry.OwnerId != playerId || !quarry.Enabled ||
                        quarry.Construction != ConstructionState.Completed) continue;
                    var quarryDef = sim.Content.GetBuilding(quarry.DefId);
                    if (quarryDef.QuarrySlots <= 0 || !MiningRules.IsEntrance(quarry.Origin, quarryDef, quarry.Rotation, node)) continue;
                    if (requireFreeSlot && (occupied?.GetValueOrDefault(id) ?? Occupancy(sim, quarry)) >= quarryDef.QuarrySlots) continue;
                    found = quarry;
                    end = node;
                    return true;
                }
                return false;
            });
        if (found != null && occupied != null) path = search.PathTo(end);
        return found;
    }

    /// <summary>Ticks for one way of the trip.</summary>
    public static int WalkTicks(List<TilePos> path) => FootPaths.Ticks(FootPaths.Cost(path), StepTicks);

    public static MiningWorker? GetWorker(GameSimulation sim, BuildingState workshop, double behind = 0)
    {
        if (workshop.Status != ProductionStatus.Producing || workshop.QuarryPath is not { Count: > 0 } path ||
            workshop.QuarryTarget is not { } target) return null;
        var def = sim.Content.GetBuilding(workshop.DefId);
        var walk = WalkTicks(path);
        var t = Math.Max(0, workshop.ProductionTicks - behind);
        var remaining = ProductionRules.CycleTicks(def, workshop) - t;
        var returning = remaining <= walk;
        var extracting = !returning && t >= walk;
        var (w, h) = EconomyUtil.Size(def, workshop);
        var exit = FootPaths.Exit(workshop.Origin, w, h, path[0]);
        var (x, y) = FootPaths.Position(path, exit, returning ? remaining : Math.Min(t, walk), StepTicks);
        return new MiningWorker(x, y, target, extracting, returning);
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
        var walk = WalkTicks(path);
        var remaining = ProductionRules.CycleTicks(def, workshop) - workshop.ProductionTicks;
        var loaded = remaining <= walk;
        var count = loaded ? FootPaths.IndexAt(path, remaining, StepTicks) + 1 : path.Count;
        var active = sim.State.Buildings.TryGetValue(workshop.QuarryId, out var quarry) && quarry.Enabled;
        if (!loaded && !active) Release(workshop);
        else
        {
            if (!active) workshop.QuarryId = 0;
            if (workshop.Status == ProductionStatus.Producing &&
                !FootPaths.PrefixValid(path, count, t => Walkable(sim, workshop.SettlementId, t)))
                workshop.Status = ProductionStatus.MissingResource;
            if (workshop.Status != ProductionStatus.Producing)
            {
                if (loaded) workshop.QuarryId = 0;
                else Release(workshop);
            }
        }
    }
}

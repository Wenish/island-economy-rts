using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-011: a forester or crop farm sends one worker to the nearest grown tree / ripe field of its crop
/// within <see cref="HarvestDefinition.Radius"/> (DD-010 foot paths, one second per straight tile). Trip phases
/// in <see cref="BuildingState.ProductionTicks"/> with walk W and work K: [0, W) walking out, [W, W+K) working,
/// at W+K the plant is felled/harvested (DD-124: it stands until the work is done, its regrowth counts from the start of
/// the work), [W+K, 2W+K) carrying the goods back, then the worker
/// rests at home until the cycle ends (cycle = max(recipe, 2W+K)). Output is credited at the end of the cycle,
/// only after a completed return. No target → <see cref="ProductionStatus.MissingResource"/>.</summary>
public static class HarvestRules
{
    private const int StepTicks = SimConstants.TicksPerSecond;

    /// <summary>Distance rule of every harvest area for a tile <paramref name="dx"/>/<paramref name="dy"/> tiles off the
    /// footprint: Euclidean, but the closed ring of touching tiles (corners included) always counts, so radius 1 is
    /// that ring (DD-101).</summary>
    public static bool InReach(int dx, int dy, int radius) =>
        (dx != 0 || dy != 0) && (dx <= 1 && dy <= 1 && radius >= 1 || dx * dx + dy * dy <= radius * radius);

    /// <summary>Tile is in reach of the footprint (<see cref="InReach"/>), on the building's island, and
    /// unclaimed or claimed by the same player.</summary>
    public static bool InArea(GameSimulation sim, int playerId, TilePos origin, int width, int height, int radius, TilePos tile) =>
        sim.Map.IsBuildable(tile) && InRange(sim, playerId, origin, width, height, radius, tile);

    /// <summary>Range, island and claim rule of <see cref="InArea"/> without the terrain rule (walkers check
    /// their ground themselves, so bridges over rivers count, DD-016).</summary>
    internal static bool InRange(GameSimulation sim, int playerId, TilePos origin, int width, int height, int radius, TilePos tile)
    {
        var map = sim.Map;
        if (!map.InBounds(tile)) return false;
        var dx = Math.Max(0, Math.Max(origin.X - tile.X, tile.X - (origin.X + width - 1)));
        var dy = Math.Max(0, Math.Max(origin.Y - tile.Y, tile.Y - (origin.Y + height - 1)));
        if (!InReach(dx, dy, radius)) return false;
        if (map.GetIslandIndex(tile) != map.GetIslandIndex(origin)) return false;
        var owner = sim.Grid.TerritoryOwnerAt(tile);
        return owner == 0 && sim.Grid.TerritoryAt(tile) == 0 || owner == playerId;
    }

    /// <summary>True if the tile holds a plant of the harvest's kind (grown or growing).</summary>
    public static bool IsPlant(GameSimulation sim, HarvestDefinition harvest, int index) =>
        harvest.Target == HarvestTarget.Tree
            ? sim.Grid.HasTree(index)
            : sim.Grid.FieldAt(index) is { } f && string.Equals(f.Crop, harvest.Crop, StringComparison.Ordinal);

    /// <summary>True if the tile can be felled/harvested now.</summary>
    public static bool IsReady(GameSimulation sim, HarvestDefinition harvest, int index) =>
        harvest.Target == HarvestTarget.Tree
            ? sim.Grid.HasGrownTree(index, sim.State.Tick)
            : sim.Grid.IsRipeField(index, harvest.Crop!, sim.State.Tick);

    /// <summary>Plants in range for a (proposed) building: all of its kind, or only grown/ripe ones.</summary>
    public static int CountTargets(GameSimulation sim, int playerId, BuildingDefinition def, TilePos origin, int rotation,
        bool readyOnly)
    {
        if (def.Harvest is not { } harvest) return 0;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var r = harvest.Radius;
        var count = 0;
        for (var y = origin.Y - r; y < origin.Y + h + r; y++)
        for (var x = origin.X - r; x < origin.X + w + r; x++)
        {
            var tile = new TilePos(x, y);
            if (!InArea(sim, playerId, origin, w, h, r, tile) || sim.Grid.BuildingAt(tile) != 0) continue;
            var idx = sim.Map.Index(tile);
            if (readyOnly ? IsReady(sim, harvest, idx) : IsPlant(sim, harvest, idx)) count++;
        }
        return count;
    }

    internal static bool Walkable(GameSimulation sim, int playerId, TilePos tile)
    {
        if (!sim.Grid.IsWalkableGround(tile) || sim.Grid.BlocksWalker(tile, playerId)) return false;
        var owner = sim.Grid.TerritoryOwnerAt(tile);
        return owner == playerId || owner == 0 && sim.Grid.TerritoryAt(tile) == 0;
    }

    /// <summary>Cheapest walk (8 directions) inside the harvest area to the nearest ready plant that is not in
    /// <paramref name="reserved"/> (tile indices other workers already walk to).</summary>
    public static List<TilePos>? FindPath(GameSimulation sim, BuildingState b, ISet<int>? reserved = null)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        if (def.Harvest is not { } harvest) return null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var origin = b.Origin;
        var player = b.OwnerId;
        bool Walk(TilePos t) => Walkable(sim, player, t) && InRange(sim, player, origin, w, h, harvest.Radius, t);
        TilePos? end = null;
        var search = new FootPaths.Search(sim.Map);
        search.Run(Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, b.Rotation), Walk,
            (_, _) => true, (node, _) =>
            {
                var idx = sim.Map.Index(node);
                if (reserved?.Contains(idx) == true || !IsReady(sim, harvest, idx)) return false;
                end = node;
                return true;
            });
        return end is { } e ? search.PathTo(e) : null;
    }

    /// <summary>True if a forester can automatically plant a tree on <paramref name="tile"/> (empty buildable
    /// non-beach ground without buildings, roads, reserved mine entrances, or existing vegetation).</summary>
    public static bool CanPlantTree(GameSimulation sim, TilePos tile)
    {
        var map = sim.Map;
        if (!map.InBounds(tile)) return false;
        var idx = map.Index(tile);
        var terrain = map.GetTerrain(idx);
        if (!TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach) return false;
        if (sim.Grid.BuildingAt(idx) != 0 || MiningRules.IsReservedEntrance(sim, tile)) return false;
        if (sim.Grid.HasRoad(idx)) return false;
        return sim.Grid.VegetationAt(idx) is null && !sim.Grid.IsStandingForest(idx);
    }

    /// <summary>DD-083: true if a native field worker can plant a field of <paramref name="crop"/> on
    /// <paramref name="tile"/> (the player planting rules of <see cref="PlacementCheck.CheckPlanting"/> without cost:
    /// empty grass without building, road, reserved mine entrance or vegetation, on an island with the crop's
    /// fertility).</summary>
    public static bool CanPlantField(GameSimulation sim, TilePos tile, string crop)
    {
        var map = sim.Map;
        if (!map.InBounds(tile) || sim.Content.FindCrop(crop) is not { } cropDef) return false;
        var idx = map.Index(tile);
        if (sim.Grid.TerrainAt(idx) != TerrainType.Grass || map.GetIslandIndex(idx) < 0) return false;
        if (sim.Grid.BuildingAt(idx) != 0 || MiningRules.IsReservedEntrance(sim, tile) || sim.Grid.HasRoad(idx)) return false;
        if (sim.Grid.VegetationAt(idx) is not null || sim.Grid.IsStandingForest(idx)) return false;
        return map.IslandHasFertility(tile, cropDef.Fertility);
    }

    /// <summary>True if a planting trip of <paramref name="harvest"/> can plant on <paramref name="tile"/>.</summary>
    public static bool CanPlant(GameSimulation sim, HarvestDefinition harvest, TilePos tile) =>
        harvest.Target == HarvestTarget.Tree ? CanPlantTree(sim, tile) : harvest.Crop is { } crop && CanPlantField(sim, tile, crop);

    /// <summary>Cheapest walk (8 directions) inside the harvest area to the nearest empty plantable tile (a tree for a
    /// forester, a field of the crop for a native field building) that is not in <paramref name="reserved"/>. With
    /// <paramref name="unclaimedFirst"/> (DD-083 villages keep their territory for buildings) unclaimed tiles are
    /// tried before territory tiles.</summary>
    public static List<TilePos>? FindPlantPath(GameSimulation sim, BuildingState b, ISet<int>? reserved = null, bool unclaimedFirst = false)
    {
        if (unclaimedFirst && SearchPlantPath(sim, b, reserved, onlyUnclaimed: true) is { } outside) return outside;
        return SearchPlantPath(sim, b, reserved, onlyUnclaimed: false);
    }

    private static List<TilePos>? SearchPlantPath(GameSimulation sim, BuildingState b, ISet<int>? reserved, bool onlyUnclaimed)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        if (def.Harvest is not { } harvest) return null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var origin = b.Origin;
        var player = b.OwnerId;
        bool Walk(TilePos t) => Walkable(sim, player, t) && InRange(sim, player, origin, w, h, harvest.Radius, t);
        TilePos? end = null;
        var search = new FootPaths.Search(sim.Map);
        search.Run(Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, b.Rotation), Walk,
            (_, _) => true, (node, _) =>
            {
                var idx = sim.Map.Index(node);
                if (reserved?.Contains(idx) == true || onlyUnclaimed && sim.Grid.TerritoryAt(node) != 0 || !CanPlant(sim, harvest, node)) return false;
                end = node;
                return true;
            });
        return end is { } e ? search.PathTo(e) : null;
    }

    /// <summary>Ticks for one way of the trip.</summary>
    public static int WalkTicks(List<TilePos> path) => FootPaths.Ticks(FootPaths.Cost(path), StepTicks);

    public static int WorkTicks(HarvestDefinition harvest) => Math.Max(1, SimTime.SecondsToTicks(harvest.WorkSeconds));

    /// <summary>Cycle ticks of the current trip: the recipe cycle, or longer if the walk does not fit.
    /// Planting trips finish as soon as the worker returns (no recipe rest).</summary>
    public static int CycleTicks(BuildingDefinition def, BuildingState b, int recipeTicks) =>
        def.Harvest is { } harvest && b.HarvestPath is { Count: > 0 } path
            ? b.HarvestPlanting
                ? 2 * WalkTicks(path) + WorkTicks(harvest)
                : Math.Max(recipeTicks, 2 * WalkTicks(path) + WorkTicks(harvest))
            : recipeTicks;

    /// <summary>Render pose of the walking/working worker <paramref name="behind"/> ticks ago (0..1, for drawing between two
    /// ticks); null while at home.</summary>
    public static MiningWorker? GetWorker(GameSimulation sim, BuildingState b, double behind = 0)
    {
        if (b.Status != ProductionStatus.Producing || b.HarvestPath is not { Count: > 0 } path) return null;
        var def = sim.Content.GetBuilding(b.DefId);
        if (def.Harvest is not { } harvest) return null;
        var walk = WalkTicks(path);
        var work = WorkTicks(harvest);
        var t = Math.Max(0, b.ProductionTicks - behind);
        if (t >= 2 * walk + work) return null;
        var working = t >= walk && t < walk + work;
        var returning = t >= walk + work;
        var (w, h) = EconomyUtil.Size(def, b);
        var exit = FootPaths.Exit(b.Origin, w, h, path[0]);
        var elapsed = returning ? 2 * walk + work - t : Math.Min(t, walk);
        var (x, y) = FootPaths.Position(path, exit, elapsed, StepTicks);
        return new MiningWorker(x, y, path[^1], working, returning);
    }

    internal static void Release(BuildingState b)
    {
        b.HarvestPath = null;
        b.HarvestPlanting = false;
        b.ProductionTicks = 0;
    }

    /// <summary>Called each tick before advancing. An outbound worker whose plant vanished or whose route is
    /// blocked goes home (no output), so does a working one whose plant vanished. A worker on a blocked route back waits.</summary>
    internal static void CheckTrip(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        if (b.HarvestPath is not { Count: > 0 } path || def.Harvest is not { } harvest) return;
        var walk = WalkTicks(path);
        var work = WorkTicks(harvest);
        var t = b.ProductionTicks;
        bool TargetValid() => b.HarvestPlanting ? b.AutoPlant && CanPlant(sim, harvest, path[^1]) : IsReady(sim, harvest, sim.Map.Index(path[^1]));
        if (t < walk)
        {
            if (b.Status != ProductionStatus.Producing || !TargetValid() ||
                !FootPaths.PrefixValid(path, path.Count, tile => Walkable(sim, b.OwnerId, tile)))
                Release(b);
            return;
        }
        if (t >= 2 * walk + work || b.Status != ProductionStatus.Producing) return;
        if (t < walk + work && !TargetValid())
        {
            Release(b);
            return;
        }
        var remaining = 2 * walk + work - t;
        var count = t < walk + work ? path.Count : FootPaths.IndexAt(path, remaining, StepTicks) + 1;
        if (!FootPaths.PrefixValid(path, count, tile => Walkable(sim, b.OwnerId, tile)))
            b.Status = ProductionStatus.MissingResource;
    }

    /// <summary>Felling/harvesting at the end of the work: the plant regrows, counted from the start of the work. Returns
    /// false if it vanished.</summary>
    internal static bool Fell(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        var harvest = def.Harvest!;
        var idx = sim.Map.Index(b.HarvestPath![^1]);
        if (!IsReady(sim, harvest, idx)) return false;
        var seconds = SoilRules.GrowthSeconds(sim, idx, harvest.Target == HarvestTarget.Tree ? null : harvest.Crop);
        return sim.Grid.ResetGrowth(idx, GrownAt(sim, harvest, seconds));
    }

    /// <summary>Tick at which a plant is grown that was worked on until now.</summary>
    private static long GrownAt(GameSimulation sim, HarvestDefinition harvest, double growthSeconds) =>
        sim.State.Tick - WorkTicks(harvest) + SimTime.SecondsToTicks(growthSeconds);

    /// <summary>Planting a tree (or a native field of the building's crop) at the end of the work (free): it grows, counted
    /// from the start of the work. Returns false if the tile was blocked.</summary>
    internal static bool Plant(GameSimulation sim, BuildingDefinition def, BuildingState b)
    {
        var harvest = def.Harvest!;
        var tile = b.HarvestPath![^1];
        if (!CanPlant(sim, harvest, tile)) return false;
        var crop = harvest.Target == HarvestTarget.Tree ? null : harvest.Crop;
        var idx = sim.Map.Index(tile);
        var seconds = SoilRules.GrowthSeconds(sim, idx, crop);
        sim.Grid.Plant(tile, crop, b.OwnerId, GrownAt(sim, harvest, seconds));
        return true;
    }
}

using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>DD-083 village layout (docs/design/NativeSystem.md, "Dorf und Territorium", "Bauliste"): where a native
/// building goes and the footpath that connects it. Used for the start village and by the village's build list.
/// <list type="bullet">
/// <item>Sites: tiles of the village territory by distance to the chief hut centre (then tile index, rotation), never in
/// the ring around the chief hut (kept free for footpaths); natural-resource and harvest buildings first look for full
/// efficiency (field buildings: room for village.fieldsPerFieldBuilding fields). Placement follows the player rules
/// (<see cref="PlacementCheck.CheckFactionBuilding"/>).</item>
/// <item>Sites keep the village alive: never on tiles workers or carriers are walking; if possible off planted fields
/// and off the harvest range of the wood gatherers and field buildings, otherwise on fields (construction clears
/// them, their workers replant elsewhere).</item>
/// <item>Workshops (and buildings that need a road) get the shortest footpath (≤ village.maxPathTiles, off rivers;
/// beach allowed) to the chief hut's network, so its cart collects their goods. Footpaths cost nothing.</item>
/// <item>Harvest buildings replant on their own (AutoPlant): trees and crop fields cost the village only labour.</item>
/// <item>The start village is an endowment: its buildings cost nothing and stand completed at once. Later buildings
/// pay their build goods from the village stock and start as construction sites.</item>
/// </list></summary>
public static class NativeVillageLayout
{
    /// <summary>Grown or planted trees (or fields) a harvest site needs in the first (full efficiency) pass.</summary>
    public const int PreferredHarvestTiles = 6;

    /// <summary>Places <paramref name="def"/> in the village (see the class summary); null when no site fits.</summary>
    public static BuildingState? TryBuild(GameSimulation sim, NativeTribeState tribe, SettlementState village, BuildingState chiefHut,
        BuildingDefinition def, bool startVillage)
    {
        var preview = new PlacementPreview();
        var candidates = Candidates(sim, village, chiefHut, def);
        var walked = WalkedTiles(sim, village);
        var harvestArea = HarvestArea(sim, village);
        var picky = def.NaturalResource is not null || def.Harvest is not null;
        // Passes: full efficiency off the fields and harvest areas, off the fields and harvest areas, off the fields,
        // anywhere (construction clears own fields; their workers replant elsewhere).
        for (var pass = picky ? 0 : 1; pass < 4; pass++)
        {
            foreach (var (_, index, rotation) in candidates)
            {
                var origin = sim.Map.PosOf(index);
                if (CoversKeptTile(sim, def, origin, rotation, walked, keepFields: pass < 3, pass < 2 ? harvestArea : null)) continue;
                if (!PlacementCheck.CheckFactionBuilding(sim, tribe.Id, def, origin, rotation, preview, 0, free: startVillage)) continue;
                if (pass == 0 && !FullyEfficient(sim, tribe, def, origin, rotation, preview)) continue;
                List<TilePos>? path = null;
                if (NeedsPath(def) && !sim.Grid.IsFootprintConnected(origin, def.Footprint.Width, def.Footprint.Height, rotation, tribe.Id)
                    && (path = FindPath(sim, tribe, village, def, origin, rotation)) is null) continue;
                if (path is not null)
                    foreach (var tile in path) sim.Grid.AddRoad(tile, tribe.Id, village.Id);
                if (!startVillage)
                    foreach (var g in def.BuildCost.Goods) ConstructionRules.RemoveFromInventory(village, g.Resource, g.Amount);
                var b = ConstructionRules.CreateBuilding(sim, def, tribe.Id, village.Id, origin, rotation);
                // Wood gatherers replant the forest, field workers plant their fields (DD-083: free, only labour).
                b.AutoPlant = def.Harvest is not null;
                if (startVillage && b.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, b, def, emit: false);
                return b;
            }
        }
        return null;
    }

    /// <summary>Workshops need a footpath: road buildings by definition, and every producer, because the chief hut's
    /// cart only collects from buildings on its network.</summary>
    public static bool NeedsPath(BuildingDefinition def) => def.RequiresRoad || def.Recipe is not null;

    /// <summary>Tiles the village's workers and carriers are walking right now (a building there would strand them).</summary>
    private static HashSet<int> WalkedTiles(GameSimulation sim, SettlementState village)
    {
        var tiles = new HashSet<int>();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != village.Id) continue;
            foreach (var t in b.HarvestPath ?? []) tiles.Add(sim.Map.Index(t));
            foreach (var t in b.CarrierPath ?? []) tiles.Add(sim.Map.Index(t));
        }
        return tiles;
    }

    /// <summary>Tiles in the harvest range of the village's wood gatherers and field buildings (room for their trees,
    /// fields and walks).</summary>
    private static HashSet<int> HarvestArea(GameSimulation sim, SettlementState village)
    {
        var tiles = new HashSet<int>();
        var map = sim.Map;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != village.Id || b.IsRuin || sim.Content.FindBuilding(b.DefId) is not { Harvest: { } harvest } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var r = harvest.Radius;
            for (var y = b.Origin.Y - r; y < b.Origin.Y + h + r; y++)
            for (var x = b.Origin.X - r; x < b.Origin.X + w + r; x++)
            {
                if (!map.InBounds(x, y)) continue;
                var dx = Math.Max(0, Math.Max(b.Origin.X - x, x - (b.Origin.X + w - 1)));
                var dy = Math.Max(0, Math.Max(b.Origin.Y - y, y - (b.Origin.Y + h - 1)));
                if (dx == 0 && dy == 0 || HarvestRules.InReach(dx, dy, r)) tiles.Add(map.Index(x, y));
            }
        }
        return tiles;
    }

    /// <summary>True if the footprint would cover a walked tile, (with <paramref name="keepFields"/>) a planted field or
    /// a tile of <paramref name="area"/>.</summary>
    private static bool CoversKeptTile(GameSimulation sim, BuildingDefinition def, TilePos origin, int rotation, HashSet<int> walked,
        bool keepFields, HashSet<int>? area)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = origin.Offset(x, y);
            if (!sim.Map.InBounds(p)) return true;
            var idx = sim.Map.Index(p);
            if (walked.Contains(idx) || keepFields && sim.Grid.FieldAt(idx) is not null || area?.Contains(idx) == true) return true;
        }
        return false;
    }

    private static bool FullyEfficient(GameSimulation sim, NativeTribeState tribe, BuildingDefinition def, TilePos origin, int rotation,
        PlacementPreview preview)
    {
        if (def.NaturalResource is { } nr && preview.UsableResourceTiles < Math.Max(1, nr.MinTiles)) return false;
        if (def.Harvest is { Target: HarvestTarget.Field, Crop: { } crop })
            return PlantableFieldTiles(sim, tribe, def, origin, rotation, crop) >= sim.Content.Natives.Village.FieldsPerFieldBuilding;
        if (def.Harvest is not null && preview.HarvestTiles < PreferredHarvestTiles) return false;
        return true;
    }

    /// <summary>Tiles in the harvest range of a field building at <paramref name="origin"/> where its workers could plant
    /// (room for its fields), off the footprint.</summary>
    private static int PlantableFieldTiles(GameSimulation sim, NativeTribeState tribe, BuildingDefinition def, TilePos origin, int rotation, string crop)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var r = def.Harvest!.Radius;
        var count = 0;
        for (var y = origin.Y - r; y < origin.Y + h + r; y++)
        for (var x = origin.X - r; x < origin.X + w + r; x++)
        {
            var tile = new TilePos(x, y);
            if (HarvestRules.InArea(sim, tribe.Id, origin, w, h, r, tile) && HarvestRules.CanPlantField(sim, tile, crop)) count++;
        }
        return count;
    }

    /// <summary>Origins (and rotations) in the village territory outside the chief hut ring, nearest to the chief hut first.</summary>
    private static List<(int Key, int Index, int Rotation)> Candidates(GameSimulation sim, SettlementState village, BuildingState chiefHut,
        BuildingDefinition def)
    {
        var result = new List<(int Key, int Index, int Rotation)>();
        var map = sim.Map;
        var hutDef = sim.Content.GetBuilding(chiefHut.DefId);
        var (kw, kh) = Footprint.RotatedSize(hutDef.Footprint.Width, hutDef.Footprint.Height, chiefHut.Rotation);
        var (cx, cy) = Footprint.Center(chiefHut.Origin, hutDef.Footprint.Width, hutDef.Footprint.Height, chiefHut.Rotation);
        var radius = hutDef.TerritoryRadius + 1;
        var rotations = def.Footprint.Width == def.Footprint.Height ? 1 : 2;
        for (var y = (int)cy - radius; y <= (int)cy + radius; y++)
        for (var x = (int)cx - radius; x <= (int)cx + radius; x++)
        {
            if (!map.InBounds(x, y)) continue;
            var idx = map.Index(x, y);
            if (sim.State.TerritorySettlement[idx] != village.Id || !sim.Grid.IsFree(idx)) continue;
            for (var rotation = 0; rotation < rotations; rotation++)
            {
                var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
                // Keep a one-tile ring around the chief hut free for its footpaths.
                if (x + w > chiefHut.Origin.X - 1 && x < chiefHut.Origin.X + kw + 1 && y + h > chiefHut.Origin.Y - 1 && y < chiefHut.Origin.Y + kh + 1) continue;
                var dx = x + w / 2.0 - cx;
                var dy = y + h / 2.0 - cy;
                result.Add(((int)Math.Round((dx * dx + dy * dy) * 16), idx, rotation));
            }
        }
        result.Sort();
        return result;
    }

    /// <summary>Shortest footpath (breadth first, neighbours in <see cref="TilePos.Orthogonal"/> order, starts by tile
    /// index) from the footprint's side to a tile next to the tribe's warehouse network; null if none within reach.</summary>
    private static List<TilePos>? FindPath(GameSimulation sim, NativeTribeState tribe, SettlementState village, BuildingDefinition def,
        TilePos origin, int rotation)
    {
        var map = sim.Map;
        var maxTiles = sim.Content.Natives.Village.MaxPathTiles;
        if (maxTiles <= 0) return null;
        var island = map.GetIslandIndex(village.IslandId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var footprint = new HashSet<int>();
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            footprint.Add(map.Index(origin.X + x, origin.Y + y));

        var starts = new SortedSet<int>();
        foreach (var f in footprint)
        {
            var p = map.PosOf(f);
            foreach (var d in TilePos.Orthogonal)
            {
                var n = new TilePos(p.X + d.X, p.Y + d.Y);
                if (map.InBounds(n) && !footprint.Contains(map.Index(n)) && PathAllowed(sim, village, island, n)) starts.Add(map.Index(n));
            }
        }
        var parent = new Dictionary<int, int>();
        var depth = new Dictionary<int, int>();
        var queue = new Queue<int>();
        foreach (var s in starts)
        {
            parent[s] = -1;
            depth[s] = 1;
            queue.Enqueue(s);
        }
        while (queue.Count > 0)
        {
            var idx = queue.Dequeue();
            var p = map.PosOf(idx);
            if (TouchesNetwork(sim, tribe, p))
            {
                var path = new List<TilePos>();
                for (var i = idx; i >= 0; i = parent[i]) path.Add(map.PosOf(i));
                return path;
            }
            if (depth[idx] >= maxTiles) continue;
            foreach (var d in TilePos.Orthogonal)
            {
                var n = new TilePos(p.X + d.X, p.Y + d.Y);
                if (!map.InBounds(n)) continue;
                var ni = map.Index(n);
                if (parent.ContainsKey(ni) || footprint.Contains(ni) || !PathAllowed(sim, village, island, n)) continue;
                parent[ni] = idx;
                depth[ni] = depth[idx] + 1;
                queue.Enqueue(ni);
            }
        }
        return null;
    }

    private static bool PathAllowed(GameSimulation sim, SettlementState village, int island, TilePos p)
    {
        var map = sim.Map;
        var idx = map.Index(p);
        var terrain = map.GetTerrain(idx);
        // Footpaths run over the beach too (the fishing hut stands on the shore).
        if (!TerrainInfo.IsBuildable(terrain) || TerrainInfo.IsRiver(terrain)) return false;
        return map.GetIslandIndex(idx) == island && sim.Grid.IsFree(idx) && sim.State.TerritorySettlement[idx] == village.Id
            && !MiningRules.IsReservedEntrance(sim, p);
    }

    /// <summary>True if an orthogonal neighbour is a tribe footpath or warehouse tile in a network with a completed warehouse.</summary>
    private static bool TouchesNetwork(GameSimulation sim, NativeTribeState tribe, TilePos p)
    {
        foreach (var d in TilePos.Orthogonal)
        {
            var n = new TilePos(p.X + d.X, p.Y + d.Y);
            var net = sim.Grid.NetworkAt(n);
            if (net <= 0 || !sim.Grid.NetworkHasWarehouse(net)) continue;
            if (sim.Grid.RoadOwner(n) == tribe.Id) return true;
            if (sim.Grid.BuildingAt(n) is var id and not 0 && sim.State.Buildings.TryGetValue(id, out var b) && b.OwnerId == tribe.Id) return true;
        }
        return false;
    }
}

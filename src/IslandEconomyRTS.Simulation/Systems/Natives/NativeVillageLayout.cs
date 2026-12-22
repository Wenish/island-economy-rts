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
/// efficiency. Placement follows the player rules (<see cref="PlacementCheck.CheckFactionBuilding"/>).</item>
/// <item>Buildings that need a road get the shortest footpath (≤ village.maxPathTiles, off rivers; beach allowed) to
/// the chief hut's network. Footpaths cost nothing.</item>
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
        var picky = def.NaturalResource is not null || def.Harvest is not null;
        for (var pass = picky ? 0 : 1; pass < 2; pass++)
        {
            foreach (var (_, index, rotation) in candidates)
            {
                var origin = sim.Map.PosOf(index);
                if (!PlacementCheck.CheckFactionBuilding(sim, tribe.Id, def, origin, rotation, preview, 0, free: startVillage)) continue;
                if (pass == 0 && !FullyEfficient(def, preview)) continue;
                List<TilePos>? path = null;
                if (def.RequiresRoad && !sim.Grid.IsFootprintConnected(origin, def.Footprint.Width, def.Footprint.Height, rotation, tribe.Id)
                    && (path = FindPath(sim, tribe, village, def, origin, rotation)) is null) continue;
                if (path is not null)
                    foreach (var tile in path) sim.Grid.AddRoad(tile, tribe.Id, village.Id);
                if (!startVillage)
                    foreach (var g in def.BuildCost.Goods) ConstructionRules.RemoveFromInventory(village, g.Resource, g.Amount);
                var b = ConstructionRules.CreateBuilding(sim, def, tribe.Id, village.Id, origin, rotation);
                if (startVillage && b.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, b, def, emit: false);
                return b;
            }
        }
        return null;
    }

    private static bool FullyEfficient(BuildingDefinition def, PlacementPreview preview)
    {
        if (def.NaturalResource is { } nr && preview.UsableResourceTiles < Math.Max(1, nr.MinTiles)) return false;
        if (def.Harvest is not null && preview.HarvestTiles < PreferredHarvestTiles) return false;
        return true;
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

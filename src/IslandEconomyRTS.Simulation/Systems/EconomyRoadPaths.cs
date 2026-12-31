using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Small shared helpers for economy systems (footprints, road network membership).</summary>
public static class EconomyUtil
{
    public static (int Width, int Height) Size(BuildingDefinition def, BuildingState b) =>
        Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);

    /// <summary>Centre tile of the footprint (cart rest tile of a warehouse).</summary>
    public static TilePos CenterTile(BuildingDefinition def, BuildingState b)
    {
        // DD-022: the Trading Post's quay row may stand over the sea; its carts rest on the land side.
        if (def.IsSettlementCore) return Footprint.BackCenter(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var (w, h) = Size(def, b);
        return new TilePos(b.Origin.X + (w - 1) / 2, b.Origin.Y + (h - 1) / 2);
    }

    /// <summary>True if the building touches road network <paramref name="networkId"/>: one of its footprint
    /// tiles (warehouses) or an orthogonally adjacent tile belongs to that network.</summary>
    public static bool TouchesNetwork(GameSimulation sim, BuildingDefinition def, BuildingState b, int networkId)
    {
        if (networkId <= 0) return false;
        var grid = sim.Grid;
        if (def.Mining is not null)
            return grid.MineRoadNetwork(b.Origin, def, b.Rotation, b.OwnerId) == networkId;
        var (w, h) = Size(def, b);
        if (def.IsWarehouse && grid.NetworkAt(b.Origin) == networkId) return true;
        for (var x = 0; x < w; x++)
        {
            if (grid.NetworkAt(new TilePos(b.Origin.X + x, b.Origin.Y - 1)) == networkId) return true;
            if (grid.NetworkAt(new TilePos(b.Origin.X + x, b.Origin.Y + h)) == networkId) return true;
        }
        for (var y = 0; y < h; y++)
        {
            if (grid.NetworkAt(new TilePos(b.Origin.X - 1, b.Origin.Y + y)) == networkId) return true;
            if (grid.NetworkAt(new TilePos(b.Origin.X + w, b.Origin.Y + y)) == networkId) return true;
        }
        return false;
    }

    /// <summary>The road networks a building touches, each once. Two buildings with a common one share a network
    /// (<see cref="ShareNetwork"/>); for asking many pairs.</summary>
    public static void CollectNetworks(GameSimulation sim, BuildingDefinition def, BuildingState b, List<int> into)
    {
        var grid = sim.Grid;
        into.Clear();
        if (def.Mining is not null)
        {
            if (grid.MineRoadNetwork(b.Origin, def, b.Rotation, b.OwnerId) is > 0 and var mine) into.Add(mine);
            return;
        }
        var (w, h) = Size(def, b);
        if (def.IsWarehouse) Add(b.Origin.X, b.Origin.Y);
        for (var x = 0; x < w; x++)
        {
            Add(b.Origin.X + x, b.Origin.Y - 1);
            Add(b.Origin.X + x, b.Origin.Y + h);
        }
        for (var y = 0; y < h; y++)
        {
            Add(b.Origin.X - 1, b.Origin.Y + y);
            Add(b.Origin.X + w, b.Origin.Y + y);
        }

        void Add(int x, int y)
        {
            if (grid.NetworkAt(new TilePos(x, y)) is > 0 and var n && !into.Contains(n)) into.Add(n);
        }
    }

    /// <summary>True if both buildings touch a common road network (warehouse footprints count as network).</summary>
    public static bool ShareNetwork(GameSimulation sim, BuildingDefinition defA, BuildingState a, BuildingDefinition defB, BuildingState b)
    {
        var grid = sim.Grid;
        if (defA.Mining is not null)
            return TouchesNetwork(sim, defB, b, grid.MineRoadNetwork(a.Origin, defA, a.Rotation, a.OwnerId));
        var (w, h) = Size(defA, a);
        // Nearly all tiles around a building belong to the same network: test each one once, not once per tile.
        int tested = 0, testedBefore = 0;
        if (defA.IsWarehouse && Check(a.Origin)) return true;
        for (var x = 0; x < w; x++)
        {
            if (Check(new TilePos(a.Origin.X + x, a.Origin.Y - 1))) return true;
            if (Check(new TilePos(a.Origin.X + x, a.Origin.Y + h))) return true;
        }
        for (var y = 0; y < h; y++)
        {
            if (Check(new TilePos(a.Origin.X - 1, a.Origin.Y + y))) return true;
            if (Check(new TilePos(a.Origin.X + w, a.Origin.Y + y))) return true;
        }
        return false;

        bool Check(TilePos p)
        {
            var n = grid.NetworkAt(p);
            if (n <= 0 || n == tested || n == testedBefore) return false;
            (testedBefore, tested) = (tested, n);
            return TouchesNetwork(sim, defB, b, n);
        }
    }
}

/// <summary>Breadth-first search over a player's road network for carts. Nodes: own road tiles and own
/// warehouse footprint tiles (same node set as <see cref="GridIndex"/> networks); 4-neighbourhood, fixed
/// neighbour order → deterministic shortest paths. DD-058: once paved roads or plazas exist, a Dijkstra search
/// returns the fastest path instead (see <see cref="StepCost"/>). Results are cached per (start, goal) and the cache is
/// dropped whenever <see cref="GridIndex.LayoutVersion"/> changes. Not saved (carts store their own path).</summary>
public sealed class RoadPathfinder
{
    private const int MaxCacheEntries = 4096;

    private readonly Dictionary<(int Owner, int Start, int Goal), TilePos[]?> _cache = [];
    private int _cacheVersion = int.MinValue;
    private int[] _visited = [];
    private int[] _parent = [];
    private int[] _goal = [];
    private int[] _cost = [];
    private int _stamp;
    private readonly Queue<int> _queue = new();
    private readonly PriorityQueue<int, (int Cost, int Seq)> _heap = new();

    /// <summary>Path from <paramref name="start"/> to the exact tile <paramref name="goal"/> (inclusive both
    /// ends). Null if unreachable.</summary>
    public TilePos[]? ToTile(GameSimulation sim, int ownerId, TilePos start, TilePos goal)
    {
        if (!sim.Map.InBounds(start) || !sim.Map.InBounds(goal)) return null;
        var key = (ownerId, sim.Map.Index(start), -1 - sim.Map.Index(goal));
        if (TryCache(sim, key, out var cached)) return cached;
        Prepare(sim);
        _goal[sim.Map.Index(goal)] = _stamp;
        return Store(key, Search(sim, ownerId, start));
    }

    /// <summary>Path from <paramref name="start"/> to a network tile orthogonally adjacent to the building's
    /// footprint (the building's road access). Null if unreachable.</summary>
    public TilePos[]? ToBuilding(GameSimulation sim, int ownerId, TilePos start, BuildingState target)
    {
        if (!sim.Map.InBounds(start)) return null;
        var key = (ownerId, sim.Map.Index(start), target.Id);
        if (TryCache(sim, key, out var cached)) return cached;
        Prepare(sim);
        var def = sim.Content.GetBuilding(target.DefId);
        if (def.Mining is not null)
        {
            if (target.OwnerId != ownerId || !sim.Grid.IsMineConnected(target.Origin, def, target.Rotation, ownerId))
                return Store(key, null);
            foreach (var mouth in MiningRules.Entrances(target.Origin, def, target.Rotation))
                if (sim.Map.InBounds(mouth)) _goal[sim.Map.Index(mouth)] = _stamp;
        }
        else
        {
            foreach (var p in Footprint.AdjacentTiles(target.Origin, def.Footprint.Width, def.Footprint.Height, target.Rotation))
                if (sim.Map.InBounds(p)) _goal[sim.Map.Index(p)] = _stamp;
        }
        return Store(key, Search(sim, ownerId, start));
    }

    private bool TryCache(GameSimulation sim, (int, int, int) key, out TilePos[]? path)
    {
        if (_cacheVersion != sim.Grid.LayoutVersion)
        {
            _cache.Clear();
            _cacheVersion = sim.Grid.LayoutVersion;
        }
        return _cache.TryGetValue(key, out path);
    }

    private TilePos[]? Store((int, int, int) key, TilePos[]? path)
    {
        if (_cache.Count >= MaxCacheEntries) _cache.Clear();
        _cache[key] = path;
        return path;
    }

    private void Prepare(GameSimulation sim)
    {
        var n = sim.Map.TileCount;
        if (_visited.Length != n)
        {
            _visited = new int[n];
            _parent = new int[n];
            _goal = new int[n];
            _cost = new int[n];
            _stamp = 0;
        }
        _stamp++;
        if (_stamp == int.MaxValue)
        {
            Array.Clear(_visited);
            Array.Clear(_goal);
            _stamp = 1;
        }
    }

    private TilePos[]? Search(GameSimulation sim, int ownerId, TilePos start) =>
        sim.Grid.HasFastRoads ? SearchWeighted(sim, ownerId, start) : SearchUniform(sim, ownerId, start);

    /// <summary>DD-058: cost of a step between two network tiles, in 1/600 s per tile at plain-road speed; the slower of
    /// both tiles sets the speed (as in <see cref="LogisticsSystem"/>).</summary>
    public static int StepCost(GridIndex grid, int from, int to) =>
        60000 / Math.Min(grid.RoadSpeedPercent(from), grid.RoadSpeedPercent(to));

    // Dijkstra with (cost, insertion order) priority: the same fixed neighbour order and first-found tie-breaking as the
    // breadth-first search, so equal-cost routes resolve deterministically.
    private TilePos[]? SearchWeighted(GameSimulation sim, int ownerId, TilePos start)
    {
        var map = sim.Map;
        var grid = sim.Grid;
        var startIdx = map.Index(start);
        _heap.Clear();
        _cost[startIdx] = 0;
        _visited[startIdx] = _stamp;
        _parent[startIdx] = -1;
        var seq = 0;
        _heap.Enqueue(startIdx, (0, seq++));
        while (_heap.TryDequeue(out var idx, out var priority))
        {
            if (priority.Cost != _cost[idx]) continue;
            if (_goal[idx] == _stamp) return Build(map, idx);
            var x = idx % map.Width;
            var y = idx / map.Width;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (!map.InBounds(nx, ny)) continue;
                var n = map.Index(nx, ny);
                if (!IsNode(sim, n, ownerId)) continue;
                var cost = priority.Cost + StepCost(grid, idx, n);
                if (_visited[n] == _stamp && _cost[n] <= cost) continue;
                _visited[n] = _stamp;
                _cost[n] = cost;
                _parent[n] = idx;
                _heap.Enqueue(n, (cost, seq++));
            }
        }
        return null;
    }

    private TilePos[]? SearchUniform(GameSimulation sim, int ownerId, TilePos start)
    {
        var map = sim.Map;
        var startIdx = map.Index(start);
        _queue.Clear();
        _visited[startIdx] = _stamp;
        _parent[startIdx] = -1;
        _queue.Enqueue(startIdx);
        while (_queue.Count > 0)
        {
            var idx = _queue.Dequeue();
            if (_goal[idx] == _stamp) return Build(map, idx);
            var x = idx % map.Width;
            var y = idx / map.Width;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (!map.InBounds(nx, ny)) continue;
                var n = map.Index(nx, ny);
                if (_visited[n] == _stamp || !IsNode(sim, n, ownerId)) continue;
                _visited[n] = _stamp;
                _parent[n] = idx;
                _queue.Enqueue(n);
            }
        }
        return null;
    }

    private TilePos[] Build(TileMap map, int goalIdx)
    {
        var len = 0;
        for (var i = goalIdx; i != -1; i = _parent[i]) len++;
        var path = new TilePos[len];
        var k = len - 1;
        for (var i = goalIdx; i != -1; i = _parent[i]) path[k--] = map.PosOf(i);
        return path;
    }

    /// <summary>Own road tile (not below a closed gate, DD-161) or own warehouse footprint tile.</summary>
    public static bool IsNode(GameSimulation sim, int index, int ownerId)
    {
        var grid = sim.Grid;
        if (grid.HasRoad(index)) return grid.RoadOwner(sim.Map.PosOf(index)) == ownerId && !grid.IsClosedGate(index);
        var bid = grid.BuildingAt(index);
        if (bid == 0 || !sim.State.Buildings.TryGetValue(bid, out var b) || b.OwnerId != ownerId) return false;
        return sim.Content.FindBuilding(b.DefId) is { IsWarehouse: true };
    }
}

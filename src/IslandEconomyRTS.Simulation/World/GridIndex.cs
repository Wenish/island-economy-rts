using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Derived per-tile caches over <see cref="GameState"/> (DD-001 grid): building occupancy, road
/// tiles, standing forest and road networks. Not saved; rebuilt from state on creation/load
/// (<see cref="Rebuild"/>). All grid mutations (buildings, roads, territory) go through this class so state
/// and caches stay consistent. Territory itself lives in <see cref="GameState.TerritorySettlement"/> (saved)
/// and is recomputed by <see cref="RecomputeTerritory"/> whenever a territory building appears/disappears.</summary>
public sealed class GridIndex
{
    private readonly GameSimulation _sim;
    private readonly TileMap _map;
    private readonly int[] _buildingAt;
    private readonly int[] _roadOwner;
    private readonly bool[] _forestCleared;
    private readonly int[] _networkId;
    private readonly List<bool> _networkHasWarehouse = [];
    private readonly Stack<int> _stack = new();
    private bool _networksDirty = true;

    public GridIndex(GameSimulation sim)
    {
        _sim = sim;
        _map = sim.Map;
        _buildingAt = new int[_map.TileCount];
        _roadOwner = new int[_map.TileCount];
        _forestCleared = new bool[_map.TileCount];
        _networkId = new int[_map.TileCount];
        Rebuild();
    }

    private GameState State => _sim.State;

    /// <summary>Incremented on every grid change (buildings, roads, territory); lets the client cache visuals.</summary>
    public int Version { get; private set; }

    /// <summary>Rebuilds all caches from state. Does not mutate state.</summary>
    public void Rebuild()
    {
        Array.Clear(_buildingAt);
        Array.Clear(_roadOwner);
        Array.Clear(_forestCleared);
        foreach (var b in State.Buildings.Values) MarkBuilding(b, b.Id);
        foreach (var (idx, road) in State.Roads)
            if (idx >= 0 && idx < _roadOwner.Length) _roadOwner[idx] = road.OwnerId;
        foreach (var idx in State.ClearedForestTiles)
            if (idx >= 0 && idx < _forestCleared.Length) _forestCleared[idx] = true;
        _networksDirty = true;
        Version++;
    }

    // ---- queries ----

    /// <summary>Building id occupying the tile (0 = none).</summary>
    public int BuildingAt(TilePos p) => _map.InBounds(p) ? _buildingAt[_map.Index(p)] : 0;
    public int BuildingAt(int index) => _buildingAt[index];

    public bool HasRoad(TilePos p) => _map.InBounds(p) && _roadOwner[_map.Index(p)] != 0;
    public bool HasRoad(int index) => _roadOwner[index] != 0;

    /// <summary>Owner player of the road on the tile (0 = none).</summary>
    public int RoadOwner(TilePos p) => _map.InBounds(p) ? _roadOwner[_map.Index(p)] : 0;

    /// <summary>Settlement owning the tile's territory (0 = unclaimed).</summary>
    public int TerritoryAt(TilePos p) => _map.InBounds(p) ? State.TerritorySettlement[_map.Index(p)] : 0;

    /// <summary>Owning player of the tile's territory (0 = unclaimed).</summary>
    public int TerritoryOwnerAt(TilePos p)
    {
        var s = TerritoryAt(p);
        return s != 0 && State.Settlements.TryGetValue(s, out var st) ? st.OwnerId : 0;
    }

    /// <summary>True if the tile has neither building nor road.</summary>
    public bool IsFree(int index) => _buildingAt[index] == 0 && _roadOwner[index] == 0;

    /// <summary>Forest terrain whose trees are still standing (not cleared by construction).</summary>
    public bool IsStandingForest(int index) => _map.GetTerrain(index) == TerrainType.Forest && !_forestCleared[index];
    public bool IsStandingForest(TilePos p) => _map.InBounds(p) && IsStandingForest(_map.Index(p));

    /// <summary>Counts tiles of a natural resource within Euclidean <paramref name="radius"/> of the
    /// footprint rectangle (distance from tile centre to the nearest footprint tile centre), excluding the
    /// footprint itself. Forest only counts standing trees on free tiles. Allocation-free.</summary>
    public int CountNaturalResource(NaturalResourceDefinition resource, TilePos origin, int width, int height, int radius)
    {
        var x1 = origin.X + width - 1;
        var y1 = origin.Y + height - 1;
        var r2 = radius * radius;
        var count = 0;
        var terrains = resource.Terrains;
        for (var y = origin.Y - radius; y <= y1 + radius; y++)
        for (var x = origin.X - radius; x <= x1 + radius; x++)
        {
            if (!_map.InBounds(x, y)) continue;
            var dx = x < origin.X ? origin.X - x : x > x1 ? x - x1 : 0;
            var dy = y < origin.Y ? origin.Y - y : y > y1 ? y - y1 : 0;
            if (dx == 0 && dy == 0) continue;
            if (dx * dx + dy * dy > r2) continue;
            var idx = _map.Index(x, y);
            var t = _map.GetTerrain(idx);
            var match = false;
            for (var k = 0; k < terrains.Count; k++)
                if (terrains[k] == t) { match = true; break; }
            if (!match) continue;
            if (t == TerrainType.Forest && (_forestCleared[idx] || !IsFree(idx))) continue;
            count++;
        }
        return count;
    }

    /// <summary>Road network id of a road or warehouse-footprint tile (0 = not part of a network).</summary>
    public int NetworkAt(TilePos p)
    {
        if (!_map.InBounds(p)) return 0;
        EnsureNetworks();
        return _networkId[_map.Index(p)];
    }

    /// <summary>True if the network contains a completed warehouse (Trading Post / Marketplace).</summary>
    public bool NetworkHasWarehouse(int networkId)
    {
        EnsureNetworks();
        return networkId > 0 && networkId < _networkHasWarehouse.Count && _networkHasWarehouse[networkId];
    }

    /// <summary>Connectivity rule (handoff): a completed warehouse is always connected; any other building
    /// is connected when an orthogonally adjacent tile is an own road or warehouse tile in a network that
    /// contains a completed warehouse.</summary>
    public bool IsConnected(BuildingState b)
    {
        var def = _sim.Content.FindBuilding(b.DefId);
        if (def is null) return false;
        if (def.IsWarehouse && b.Construction == ConstructionState.Completed) return true;
        EnsureNetworks();
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        for (var x = 0; x < w; x++)
        {
            if (AdjacentConnected(b.Origin.X + x, b.Origin.Y - 1, b.OwnerId)) return true;
            if (AdjacentConnected(b.Origin.X + x, b.Origin.Y + h, b.OwnerId)) return true;
        }
        for (var y = 0; y < h; y++)
        {
            if (AdjacentConnected(b.Origin.X - 1, b.Origin.Y + y, b.OwnerId)) return true;
            if (AdjacentConnected(b.Origin.X + w, b.Origin.Y + y, b.OwnerId)) return true;
        }
        return false;
    }

    /// <summary>Same as <see cref="IsConnected(BuildingState)"/> for a hypothetical footprint (preview).</summary>
    public bool IsFootprintConnected(TilePos origin, int width, int height, int rotation, int ownerId)
    {
        EnsureNetworks();
        var (w, h) = Footprint.RotatedSize(width, height, rotation);
        for (var x = 0; x < w; x++)
            if (AdjacentConnected(origin.X + x, origin.Y - 1, ownerId) || AdjacentConnected(origin.X + x, origin.Y + h, ownerId)) return true;
        for (var y = 0; y < h; y++)
            if (AdjacentConnected(origin.X - 1, origin.Y + y, ownerId) || AdjacentConnected(origin.X + w, origin.Y + y, ownerId)) return true;
        return false;
    }

    private bool AdjacentConnected(int x, int y, int ownerId)
    {
        if (!_map.InBounds(x, y)) return false;
        var idx = _map.Index(x, y);
        var net = _networkId[idx];
        if (net == 0 || !_networkHasWarehouse[net]) return false;
        return NodeOwner(idx) == ownerId;
    }

    // ---- road networks ----

    public void MarkNetworksDirty()
    {
        _networksDirty = true;
        Version++;
        State.LogisticsResyncPending = true;
    }

    /// <summary>Recomputes road networks by flood fill if roads/buildings changed. Nodes are road tiles and
    /// warehouse footprint tiles; edges connect orthogonal nodes of the same owner. Deterministic ids
    /// (row-major scan order).</summary>
    public void EnsureNetworks()
    {
        if (!_networksDirty) return;
        _networksDirty = false;
        Array.Clear(_networkId);
        _networkHasWarehouse.Clear();
        _networkHasWarehouse.Add(false); // id 0 = none
        for (var i = 0; i < _networkId.Length; i++)
        {
            if (_networkId[i] != 0) continue;
            var owner = NodeOwner(i);
            if (owner == 0) continue;
            var id = _networkHasWarehouse.Count;
            var hasWarehouse = false;
            _networkId[i] = id;
            _stack.Push(i);
            while (_stack.Count > 0)
            {
                var idx = _stack.Pop();
                if (!hasWarehouse && IsCompletedWarehouseTile(idx)) hasWarehouse = true;
                var x = idx % _map.Width;
                var y = idx / _map.Width;
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = x + d.X;
                    var ny = y + d.Y;
                    if (!_map.InBounds(nx, ny)) continue;
                    var n = _map.Index(nx, ny);
                    if (_networkId[n] != 0 || NodeOwner(n) != owner) continue;
                    _networkId[n] = id;
                    _stack.Push(n);
                }
            }
            _networkHasWarehouse.Add(hasWarehouse);
        }
    }

    /// <summary>Owner of a network node (road or warehouse footprint tile), else 0.</summary>
    private int NodeOwner(int idx)
    {
        if (_roadOwner[idx] != 0) return _roadOwner[idx];
        var b = _buildingAt[idx];
        if (b == 0 || !State.Buildings.TryGetValue(b, out var bs)) return 0;
        var def = _sim.Content.FindBuilding(bs.DefId);
        return def is { IsWarehouse: true } ? bs.OwnerId : 0;
    }

    private bool IsCompletedWarehouseTile(int idx)
    {
        var b = _buildingAt[idx];
        if (b == 0 || !State.Buildings.TryGetValue(b, out var bs)) return false;
        return bs.Construction == ConstructionState.Completed && _sim.Content.FindBuilding(bs.DefId) is { IsWarehouse: true };
    }

    /// <summary>Writes <see cref="BuildingState.IsRoadConnected"/> for all buildings (ascending id). Called by
    /// <see cref="Systems.GridSystem"/> each tick; cheap when nothing changed.</summary>
    public void UpdateConnectivityFlags()
    {
        if (!_networksDirty && !_flagsDirty) return;
        EnsureNetworks();
        _flagsDirty = false;
        foreach (var b in State.Buildings.Values) b.IsRoadConnected = IsConnected(b);
    }

    private bool _flagsDirty = true;

    // ---- mutations (state + caches) ----

    /// <summary>Adds a building to state and occupancy, clearing trees under the footprint.</summary>
    public void AddBuilding(BuildingState b)
    {
        State.Buildings[b.Id] = b;
        MarkBuilding(b, b.Id);
        var def = _sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            ClearForest(_map.Index(b.Origin.X + x, b.Origin.Y + y));
        Changed();
    }

    public void RemoveBuilding(BuildingState b)
    {
        MarkBuilding(b, 0);
        State.Buildings.Remove(b.Id);
        Changed();
    }

    public void AddRoad(TilePos tile, int ownerId, int settlementId)
    {
        var idx = _map.Index(tile);
        State.Roads[idx] = new RoadState { Tile = tile, OwnerId = ownerId, SettlementId = settlementId };
        _roadOwner[idx] = ownerId;
        ClearForest(idx);
        Changed();
    }

    public void RemoveRoad(TilePos tile)
    {
        var idx = _map.Index(tile);
        State.Roads.Remove(idx);
        _roadOwner[idx] = 0;
        Changed();
    }

    /// <summary>Notify after a building's construction state changed (warehouses join networks on completion).</summary>
    public void BuildingStateChanged() => Changed();

    private void Changed()
    {
        _networksDirty = true;
        _flagsDirty = true;
        Version++;
        State.LogisticsResyncPending = true;
    }

    private void ClearForest(int idx)
    {
        if (_map.GetTerrain(idx) != TerrainType.Forest || _forestCleared[idx]) return;
        _forestCleared[idx] = true;
        State.ClearedForestTiles.Add(idx);
    }

    private void MarkBuilding(BuildingState b, int value)
    {
        var def = _sim.Content.FindBuilding(b.DefId);
        if (def is null) return;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            if (!_map.InBounds(b.Origin.X + x, b.Origin.Y + y)) continue;
            var idx = _map.Index(b.Origin.X + x, b.Origin.Y + y);
            if (value == 0 && _buildingAt[idx] != b.Id) continue;
            _buildingAt[idx] = value;
        }
    }

    // ---- territory ----

    /// <summary>Recomputes <see cref="GameState.TerritorySettlement"/> from scratch: completed buildings with a
    /// territory radius claim unclaimed tiles of their own island within the radius (Euclidean from the
    /// footprint centre to tile centres), in ascending building id order, so earlier claims win (first come).</summary>
    public void RecomputeTerritory()
    {
        var territory = State.TerritorySettlement;
        Array.Clear(territory);
        foreach (var b in State.Buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed) continue;
            var def = _sim.Content.FindBuilding(b.DefId);
            if (def is null || def.TerritoryRadius <= 0) continue;
            ClaimRadius(b.SettlementId, b.Origin, def, b.Rotation);
        }
        Version++;
        State.LogisticsResyncPending = true;
    }

    private void ClaimRadius(int settlementId, TilePos origin, BuildingDefinition def, int rotation)
    {
        var island = _map.GetIslandIndex(origin);
        if (island < 0) return;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var r = def.TerritoryRadius;
        // Doubled integer coordinates: centre*2 = 2*origin + size; tile centre*2 = 2*x + 1. Exact, deterministic.
        var cx2 = 2 * origin.X + w;
        var cy2 = 2 * origin.Y + h;
        var limit = 4 * r * r;
        var territory = State.TerritorySettlement;
        for (var y = origin.Y - r - 1; y <= origin.Y + h + r; y++)
        for (var x = origin.X - r - 1; x <= origin.X + w + r; x++)
        {
            if (!_map.InBounds(x, y)) continue;
            var dx = 2 * x + 1 - cx2;
            var dy = 2 * y + 1 - cy2;
            if (dx * dx + dy * dy > limit) continue;
            var idx = _map.Index(x, y);
            if (_map.GetIslandIndex(idx) != island || territory[idx] != 0) continue;
            territory[idx] = settlementId;
        }
    }
}

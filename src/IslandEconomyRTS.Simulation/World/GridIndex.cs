using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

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
    private readonly byte[] _roadSpeed;
    private int _fastRoadTiles;
    private readonly bool[] _forestCleared;
    private readonly VegetationState?[] _vegetationAt;
    private readonly int[] _networkId;
    private readonly int[] _resourceUsers;
    private int _resourceVersion = -1;
    private readonly List<bool> _networkHasWarehouse = [];
    private readonly Stack<int> _stack = new();
    /// <summary>Tiles with a network id (cleared on the next rebuild) and the sorted seed tiles of a rebuild.</summary>
    private readonly List<int> _networkTiles = [];
    private readonly List<int> _networkSeeds = [];
    private bool _networksDirty = true;
    /// <summary>Tiles whose building, road or vegetation changed since <see cref="TakeChangedTiles"/>, each once.</summary>
    private readonly List<int> _changedTiles = [];
    private readonly bool[] _tileChanged;
    private bool _allTilesChanged = true;

    public GridIndex(GameSimulation sim)
    {
        _sim = sim;
        _map = sim.Map;
        _buildingAt = new int[_map.TileCount];
        _roadOwner = new int[_map.TileCount];
        _roadSpeed = new byte[_map.TileCount];
        _forestCleared = new bool[_map.TileCount];
        _vegetationAt = new VegetationState?[_map.TileCount];
        _networkId = new int[_map.TileCount];
        _tileChanged = new bool[_map.TileCount];
        _resourceUsers = new int[_map.TileCount];
        Rebuild();
    }

    private GameState State => _sim.State;

    /// <summary>Incremented on every grid change (buildings, roads, territory); lets the client cache visuals.</summary>
    public int Version
    {
        get => _version;
        private set
        {
            _version = value;
            LayoutVersion++;
        }
    }
    private int _version;

    /// <summary>Like <see cref="Version"/>, but unchanged when only a plant's regrowth time changes (a tree felled or a
    /// field harvested, see <see cref="ResetGrowth"/>). Caches that depend on occupancy, roads, networks, territory or
    /// whether a tile has vegetation key on this; renderers of growth stages key on <see cref="Version"/>.</summary>
    public int LayoutVersion { get; private set; }

    /// <summary>Rebuilds all caches from state. Does not mutate state.</summary>
    public void Rebuild()
    {
        Array.Clear(_buildingAt);
        Array.Clear(_roadOwner);
        Array.Clear(_roadSpeed);
        _fastRoadTiles = 0;
        Array.Clear(_forestCleared);
        Array.Clear(_vegetationAt);
        foreach (var b in State.Buildings.Values) MarkBuilding(b, b.Id);
        foreach (var (idx, road) in State.Roads)
        {
            if (idx < 0 || idx >= _roadOwner.Length) continue;
            _roadOwner[idx] = road.OwnerId;
            SetRoadSpeed(idx, road.Kind);
        }
        foreach (var idx in State.ClearedForestTiles)
            if (idx >= 0 && idx < _forestCleared.Length) _forestCleared[idx] = true;
        foreach (var (idx, veg) in State.Vegetation)
            if (idx >= 0 && idx < _vegetationAt.Length) _vegetationAt[idx] = veg;
        _networksDirty = true;
        _allTilesChanged = true;
        Version++;
        _territoryVersion++;
        WaterNavigation.OnGridRebuilt(_sim);
    }

    private void TileChanged(int index)
    {
        if (_allTilesChanged || _tileChanged[index]) return;
        _tileChanged[index] = true;
        _changedTiles.Add(index);
    }

    /// <summary>Moves the tiles whose building, road or vegetation changed since the last call into <paramref name="into"/>.
    /// False when every tile may have changed (first call, <see cref="Rebuild"/>). Only for <see cref="LandNavigation"/>: a second
    /// reader would miss changes. Changes inside a building (ruin, upgrade, gate) are not listed.</summary>
    internal bool TakeChangedTiles(List<int> into)
    {
        into.Clear();
        into.AddRange(_changedTiles);
        foreach (var i in _changedTiles) _tileChanged[i] = false;
        _changedTiles.Clear();
        var listed = !_allTilesChanged;
        _allTilesChanged = false;
        return listed;
    }

    // ---- queries ----

    /// <summary>Building id occupying the tile (0 = none).</summary>
    public int BuildingAt(TilePos p) => _map.InBounds(p) ? _buildingAt[_map.Index(p)] : 0;
    public int BuildingAt(int index) => _buildingAt[index];

    /// <summary>DD-161: the gate whose passage covers the tile, open, closed or in ruins (null = none). Such a tile may carry a road
    /// at the same time; the flanks of a wide gate are solid and never do.</summary>
    public BuildingState? PassageGate(int index)
    {
        var id = _buildingAt[index];
        return id != 0 && State.Buildings.TryGetValue(id, out var b) && _sim.Content.FindBuilding(b.DefId) is { Gate: true } def
            && Footprint.IsPassage(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation, _map.PosOf(index)) ? b : null;
    }

    /// <summary>DD-161: a closed gate cuts the road below it: the tile belongs to no network until the gate opens or falls.</summary>
    public bool IsClosedGate(int index) => PassageGate(index) is { GateClosed: true, IsRuin: false };

    /// <summary>DD-159: ruin of a wall piece, passable for everyone.</summary>
    public bool IsBreach(int index)
    {
        var id = _buildingAt[index];
        return id != 0 && State.Buildings.TryGetValue(id, out var b) && b.IsRuin && _sim.Content.FindBuilding(b.DefId) is { RuinPassable: true };
    }

    /// <summary>The tile holds solid parts of a building, whoever walks there: no gate passage (open or closed) and no breach.</summary>
    public bool IsSolid(TilePos p) => BuildingAt(p) != 0 && PassageGate(_map.Index(p)) is null && !IsBreach(_map.Index(p));

    /// <summary>DD-161: a building stands in the way of a worker of <paramref name="ownerId"/>. Open gates of the owner or an ally and
    /// breaches (DD-159) do not.</summary>
    public bool BlocksWalker(TilePos p, int ownerId)
    {
        var id = BuildingAt(p);
        if (id == 0) return false;
        if (IsBreach(_map.Index(p))) return false;
        return PassageGate(_map.Index(p)) is not { IsRuin: false } gate || !LandNavigation.IsGateOpenFor(_sim, gate, ownerId);
    }

    public bool HasRoad(TilePos p) => _map.InBounds(p) && _roadOwner[_map.Index(p)] != 0;
    public bool HasRoad(int index) => _roadOwner[index] != 0;

    /// <summary>Ground a walker (carrier, harvester, stonemason) may step on, ignoring buildings and territory:
    /// buildable terrain, or a river tile with a bridge (DD-016; only bridges can stand on rivers).</summary>
    public bool IsWalkableGround(TilePos p)
    {
        if (!_map.InBounds(p)) return false;
        var idx = _map.Index(p);
        var terrain = _map.GetTerrain(idx);
        return TerrainInfo.IsBuildable(terrain) || TerrainInfo.IsRiver(terrain) && _roadOwner[idx] != 0;
    }

    /// <summary>DD-058: movement speed in percent on the tile's road (100 without road or on plain roads).</summary>
    public int RoadSpeedPercent(int index) => _roadSpeed[index] == 0 ? 100 : _roadSpeed[index];
    public int RoadSpeedPercent(TilePos p) => _map.InBounds(p) ? RoadSpeedPercent(_map.Index(p)) : 100;

    /// <summary>DD-058: true while any paved road or plaza exists (lets movement skip speed lookups otherwise).</summary>
    public bool HasFastRoads => _fastRoadTiles > 0;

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

    /// <summary>Effective terrain for gameplay (DD-014): a forest tile without trees (cleared by demolish, a building
    /// or a road) counts as grass; planting a tree there makes it forest again. Otherwise the map terrain.</summary>
    public TerrainType TerrainAt(int index)
    {
        var terrain = _map.GetTerrain(index);
        return terrain == TerrainType.Forest && _forestCleared[index] ? TerrainType.Grass : terrain;
    }

    public TerrainType TerrainAt(TilePos p) => TerrainAt(_map.Index(p));

    /// <summary>Forest terrain whose trees are still standing (not cleared by construction).</summary>
    public bool IsStandingForest(int index) => _map.GetTerrain(index) == TerrainType.Forest && !_forestCleared[index];
    public bool IsStandingForest(TilePos p) => _map.InBounds(p) && IsStandingForest(_map.Index(p));

    // ---- vegetation (DD-011) ----

    /// <summary>Planted tree, crop field or felled natural tree on the tile (null = none).</summary>
    public VegetationState? VegetationAt(int index) => _vegetationAt[index];
    public VegetationState? VegetationAt(TilePos p) => _map.InBounds(p) ? _vegetationAt[_map.Index(p)] : null;

    /// <summary>Tree entry on the tile (planted or felled natural tree), else null. Untouched natural forest has
    /// no entry; use <see cref="HasTree"/> / <see cref="HasGrownTree"/> for "is there a tree".</summary>
    public VegetationState? TreeAt(int index) => _vegetationAt[index] is { Kind: VegetationKind.Tree } v ? v : null;

    /// <summary>Crop field on the tile, else null.</summary>
    public VegetationState? FieldAt(int index) => _vegetationAt[index] is { Kind: VegetationKind.Field } v ? v : null;
    public VegetationState? FieldAt(TilePos p) => _map.InBounds(p) ? FieldAt(_map.Index(p)) : null;

    /// <summary>Any tree (grown or growing): a tree entry or standing natural forest.</summary>
    public bool HasTree(int index) => TreeAt(index) is not null || (_vegetationAt[index] is null && IsStandingForest(index));

    /// <summary>A tree that can be felled now: standing natural forest without entry, or a tree entry whose
    /// growth finished at <paramref name="tick"/>.</summary>
    public bool HasGrownTree(int index, long tick) => _vegetationAt[index] switch
    {
        null => IsStandingForest(index),
        { Kind: VegetationKind.Tree } v => v.IsReady(tick),
        _ => false,
    };

    /// <summary>A ripe field of <paramref name="crop"/> on the tile at <paramref name="tick"/>.</summary>
    public bool IsRipeField(int index, string crop, long tick) =>
        FieldAt(index) is { } f && f.IsReady(tick) && string.Equals(f.Crop, crop, StringComparison.Ordinal);

    /// <summary>Free tiles in Euclidean range of a footprint. A tile with a tree counts as forest, whether the tree is
    /// natural, planted or growing (DD-105); fields never count. Land must belong to the same island
    /// and be unclaimed or controlled by the same player. Water may be shared across islands.</summary>
    public bool IsUsableResourceTile(NaturalResourceDefinition resource, TilePos origin, int width, int height,
        int radius, TilePos tile)
    {
        if (!_map.InBounds(tile)) return false;
        var dx = Math.Max(0, Math.Max(origin.X - tile.X, tile.X - (origin.X + width - 1)));
        var dy = Math.Max(0, Math.Max(origin.Y - tile.Y, tile.Y - (origin.Y + height - 1)));
        if (dx == 0 && dy == 0 || dx * dx + dy * dy > radius * radius) return false;
        var idx = _map.Index(tile);
        if (!IsFree(idx)) return false;
        // DD-011: planted trees and fields take the tile (no free grazing). DD-105: any tree makes it forest, so game
        // lives in planted and felled woods too. Growth is ignored: cached shares only follow the layout.
        if (FieldAt(idx) is not null) return false;
        var terrain = TreeAt(idx) is not null ? TerrainType.Forest : TerrainAt(idx);
        if (!resource.Terrains.Contains(terrain)) return false;
        if (TerrainInfo.IsWater(terrain)) return true;
        if (_map.GetIslandIndex(idx) != _map.GetIslandIndex(origin)) return false;
        var territory = TerritoryAt(tile);
        return territory == 0 || territory == TerritoryAt(origin) || TerritoryOwnerAt(tile) == TerritoryOwnerAt(origin);
    }

    public int CountNaturalResource(NaturalResourceDefinition resource, TilePos origin, int width, int height, int radius)
        => ScanResource(resource, origin, width, height, radius, ScanMode.Count).Tiles;

    /// <summary>Effective tiles after competing uses. Pass zero for a proposed building, or the id
    /// of the existing building whose share is already included in the grid.</summary>
    public double CountUsableResource(NaturalResourceDefinition resource, TilePos origin, int width, int height,
        int radius, int buildingId = 0)
    {
        EnsureResourceUsers();
        return ScanResource(resource, origin, width, height, radius,
            buildingId == 0 ? ScanMode.Preview : ScanMode.Existing).Share;
    }

    // Buildings reserve their area from placement until demolition, even while paused or
    // under construction. The derived counts depend only on grid state and survive reload by rebuild.
    private void EnsureResourceUsers()
    {
        if (_resourceVersion == LayoutVersion) return;
        Array.Clear(_resourceUsers);
        foreach (var b in State.Buildings.Values)
        {
            var def = _sim.Content.GetBuilding(b.DefId);
            if (def.NaturalResource is not { } req || _sim.Content.FindNaturalResource(req.Resource) is not { } resource) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            ScanResource(resource, b.Origin, w, h, req.Radius, ScanMode.Reserve);
        }
        _resourceVersion = LayoutVersion;
    }

    private enum ScanMode { Count, Reserve, Preview, Existing }

    private (int Tiles, double Share) ScanResource(NaturalResourceDefinition resource, TilePos origin,
        int width, int height, int radius, ScanMode mode)
    {
        var count = 0;
        var share = 0.0;
        for (var y = origin.Y - radius; y < origin.Y + height + radius; y++)
        for (var x = origin.X - radius; x < origin.X + width + radius; x++)
        {
            var tile = new TilePos(x, y);
            if (!IsUsableResourceTile(resource, origin, width, height, radius, tile)) continue;
            count++;
            var idx = _map.Index(tile);
            if (mode == ScanMode.Reserve) _resourceUsers[idx]++;
            else if (mode != ScanMode.Count)
                share += 1.0 / Math.Max(1, _resourceUsers[idx] + (mode == ScanMode.Preview ? 1 : 0));
        }
        return (count, share);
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

    /// <summary>A road immediately outside any tile of the mine's front edge can serve an ore cart.</summary>
    public int MineRoadNetwork(TilePos origin, BuildingDefinition def, int rotation, int ownerId)
    {
        foreach (var road in MiningRules.Entrances(origin, def, rotation))
        {
            if (RoadOwner(road) != ownerId) continue;
            var net = NetworkAt(road);
            if (NetworkHasWarehouse(net)) return net;
        }
        return 0;
    }

    public bool IsMineConnected(TilePos origin, BuildingDefinition def, int rotation, int ownerId) =>
        NetworkHasWarehouse(MineRoadNetwork(origin, def, rotation, ownerId));

    /// <summary>A completed warehouse is always connected. An iron mine requires its portal road.
    /// Any other building
    /// is connected when an orthogonally adjacent tile is an own road or warehouse tile in a network that
    /// contains a completed warehouse.</summary>
    public bool IsConnected(BuildingState b)
    {
        var def = _sim.Content.FindBuilding(b.DefId);
        if (def is null) return false;
        if (def.Mining is not null) return IsMineConnected(b.Origin, def, b.Rotation, b.OwnerId);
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
    /// (row-major scan order). DD-019 WP-4: only node tiles are visited (seeds sorted by tile index, ids identical to
    /// a full row-major scan), so the cost no longer grows with the map (was ~5 ms per change on 1000×1000).</summary>
    public void EnsureNetworks()
    {
        if (!_networksDirty) return;
        _networksDirty = false;
        foreach (var i in _networkTiles) _networkId[i] = 0;
        _networkTiles.Clear();
        _networkSeeds.Clear();
        foreach (var idx in State.Roads.Keys)
            if (idx >= 0 && idx < _roadOwner.Length && _roadOwner[idx] != 0) _networkSeeds.Add(idx);
        foreach (var b in State.Buildings.Values)
        {
            if (_sim.Content.FindBuilding(b.DefId) is not { IsWarehouse: true } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (_map.InBounds(b.Origin.X + x, b.Origin.Y + y) && _buildingAt[_map.Index(b.Origin.X + x, b.Origin.Y + y)] == b.Id)
                    _networkSeeds.Add(_map.Index(b.Origin.X + x, b.Origin.Y + y));
        }
        _networkSeeds.Sort();
        _networkHasWarehouse.Clear();
        _networkHasWarehouse.Add(false); // id 0 = none
        foreach (var i in _networkSeeds)
        {
            if (_networkId[i] != 0) continue;
            var owner = NodeOwner(i);
            if (owner == 0) continue;
            var id = _networkHasWarehouse.Count;
            var hasWarehouse = false;
            _networkId[i] = id;
            _networkTiles.Add(i);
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
                    _networkTiles.Add(n);
                    _stack.Push(n);
                }
            }
            _networkHasWarehouse.Add(hasWarehouse);
        }
    }

    /// <summary>Owner of a network node (road or warehouse footprint tile), else 0.</summary>
    private int NodeOwner(int idx)
    {
        if (_roadOwner[idx] != 0) return IsClosedGate(idx) ? 0 : _roadOwner[idx];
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
        WaterNavigation.OnFootprintChanged(_sim, b.Origin, w, h); // DD-022: piers block ships
    }

    public void RemoveBuilding(BuildingState b)
    {
        MarkBuilding(b, 0);
        State.Buildings.Remove(b.Id);
        Changed();
        var def = _sim.Content.FindBuilding(b.DefId);
        if (def is null) return;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        WaterNavigation.OnFootprintChanged(_sim, b.Origin, w, h);
    }

    public void AddRoad(TilePos tile, int ownerId, int settlementId, RoadKind kind = RoadKind.Road)
    {
        var idx = _map.Index(tile);
        State.Roads[idx] = new RoadState { Tile = tile, OwnerId = ownerId, SettlementId = settlementId, Kind = kind };
        _roadOwner[idx] = ownerId;
        SetRoadSpeed(idx, kind);
        TileChanged(idx);
        ClearForest(idx);
        Changed();
    }

    public void RemoveRoad(TilePos tile)
    {
        var idx = _map.Index(tile);
        State.Roads.Remove(idx);
        _roadOwner[idx] = 0;
        SetRoadSpeed(idx, null);
        TileChanged(idx);
        Changed();
    }

    private void SetRoadSpeed(int idx, RoadKind? kind)
    {
        if (_roadSpeed[idx] > 100) _fastRoadTiles--;
        var speed = kind is { } k ? Math.Min(255, RoadTypes.SpeedPercent(_sim.Content.Balance, k)) : 0;
        _roadSpeed[idx] = (byte)(speed <= 100 ? 0 : speed);
        if (_roadSpeed[idx] > 100) _fastRoadTiles++;
    }

    /// <summary>Plants a tree (<paramref name="crop"/> null) or a crop field on a tile (validated before, see
    /// <see cref="PlacementCheck.CheckPlanting"/>). Planting a tree on a cleared forest tile restores the forest.
    /// Vegetation does not affect roads or networks, so only <see cref="Version"/> changes.</summary>
    public VegetationState Plant(TilePos tile, string? crop, int? ownerId, long readyTick)
    {
        var idx = _map.Index(tile);
        var veg = new VegetationState
        {
            Tile = tile,
            Kind = crop is null ? VegetationKind.Tree : VegetationKind.Field,
            Crop = crop,
            OwnerId = ownerId,
            ReadyTick = readyTick,
        };
        State.Vegetation[idx] = veg;
        _vegetationAt[idx] = veg;
        if (crop is null && _forestCleared[idx])
        {
            _forestCleared[idx] = false;
            State.ClearedForestTiles.Remove(idx);
        }
        TileChanged(idx);
        Version++;
        return veg;
    }

    /// <summary>Fells a grown tree or harvests a ripe field: the plant regrows until <paramref name="readyTick"/>.
    /// Felling untouched natural forest adds a natural (ownerless) tree entry. Returns false if the tile has no
    /// tree or field.</summary>
    public bool ResetGrowth(int index, long readyTick)
    {
        if (_vegetationAt[index] is { } veg)
        {
            veg.ReadyTick = readyTick;
            _version++;
            return true;
        }
        if (!IsStandingForest(index)) return false;
        veg = new VegetationState { Tile = _map.PosOf(index), Kind = VegetationKind.Tree, ReadyTick = readyTick };
        State.Vegetation[index] = veg;
        _vegetationAt[index] = veg;
        Version++;
        return true;
    }

    /// <summary>Removes a tree or field, including untouched natural forest (DD-012). A cleared forest tile stays
    /// cleared (no natural regrowth) until a tree is planted there.</summary>
    public void RemoveVegetation(int index)
    {
        var hadEntry = RemoveVegetationEntry(index);
        if (!hadEntry && !IsStandingForest(index)) return;
        ClearForest(index);
        Version++;
    }

    private bool RemoveVegetationEntry(int index)
    {
        if (_vegetationAt[index] is null) return false;
        _vegetationAt[index] = null;
        TileChanged(index);
        State.Vegetation.Remove(index);
        return true;
    }

    /// <summary>Notify after a building's construction state changed (warehouses join networks on completion).</summary>
    public void BuildingStateChanged() => Changed();

    /// <summary>A building changed its look or whether it works, but not its owner, footprint, construction or whether it is a
    /// warehouse: road networks stay as they are. Several houses change in one population interval, and each rebuild of the
    /// networks costs milliseconds in a long match.</summary>
    public void BuildingConditionChanged()
    {
        _flagsDirty = true;
        Version++;
        State.LogisticsResyncPending = true;
    }

    private void Changed()
    {
        _networksDirty = true;
        _flagsDirty = true;
        Version++;
        State.LogisticsResyncPending = true;
    }

    /// <summary>Construction on a tile removes trees and fields (DD-011).</summary>
    private void ClearForest(int idx)
    {
        RemoveVegetationEntry(idx);
        if (_map.GetTerrain(idx) != TerrainType.Forest || _forestCleared[idx]) return;
        _forestCleared[idx] = true;
        TileChanged(idx);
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
            TileChanged(idx);
        }
    }

    // ---- territory ----

    /// <summary>Recomputes <see cref="GameState.TerritorySettlement"/> from scratch: completed buildings with a
    /// territory radius claim unclaimed tiles of their own island within the radius (Euclidean from the
    /// footprint centre to tile centres, round as in Anno 1602, DD-036), in ascending building id order, so
    /// earlier claims win (first come).</summary>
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
        _territoryVersion++;
        State.LogisticsResyncPending = true;
    }

    private int _territoryVersion;
    private int _territoryCountVersion = -1;
    private readonly Dictionary<int, int> _territoryCounts = [];

    /// <summary>DD-063: territory tiles claimed by the settlement (cached until the territory changes).</summary>
    public int TerritoryTileCount(int settlementId)
    {
        if (_territoryCountVersion != _territoryVersion)
        {
            _territoryCounts.Clear();
            foreach (var s in State.TerritorySettlement)
                if (s != 0) _territoryCounts[s] = _territoryCounts.GetValueOrDefault(s) + 1;
            _territoryCountVersion = _territoryVersion;
        }
        return _territoryCounts.GetValueOrDefault(settlementId);
    }

    private void ClaimRadius(int settlementId, TilePos origin, BuildingDefinition def, int rotation)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        // DD-022: a Trading Post's origin may be a pier tile over the sea; take the first footprint tile on land.
        var island = -1;
        for (var i = 0; i < w * h && island < 0; i++) island = _map.GetIslandIndex(origin.Offset(i % w, i / w));
        if (island < 0) return;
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

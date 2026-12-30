using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Everything of the road network that is built rather than trodden: stone quays (DD-015, DD-095), bridges at island level (DD-016, DD-093, DD-096) and
/// plazas (DD-058), one MultiMesh per kind and part of the map. Earth and paved roads are painted by the terrain shader
/// (<see cref="TerrainMaps"/>). Looked at only when <see cref="Simulation.World.GridIndex.LayoutVersion"/>
/// changes, and only parts that differ are rebuilt.</summary>
public sealed partial class RoadRenderer : Node3D
{
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private int _version = -1;
    private Layer _quays = null!;
    private readonly Dictionary<(RoadKind Kind, bool Left, bool Right), Layer> _bridges = new();
    private Layer[] _plazas = [], _quayWalls = [];
    /// <summary>Common clearance for all built surfaces above the plateau.</summary>
    private const float SurfaceLift = 0.012f;
    /// <summary>Sides of a tile in the order of the wall layers: +Z, +X, -Z, -X.</summary>
    private static readonly (int Dx, int Dy)[] Sides = [(0, 1), (1, 0), (0, -1), (-1, 0)];

    private const int Chunk = 32;

    private sealed class Layer(Node3D parent, string name, Mesh mesh, bool shadows, int mapWidth, Func<RoadState, Transform3D> place)
    {
        private readonly InstanceChunks _chunks = new(parent, name, mesh, mapWidth, Chunk,
            node => node.CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off);
        private readonly SortedDictionary<int, (List<RoadState> Roads, int Signature, int Built)> _items = new();
        private readonly List<int> _keys = [];

        public void Clear()
        {
            _keys.Clear();
            _keys.AddRange(_items.Keys);
            foreach (var chunk in _keys)
            {
                var item = _items[chunk];
                item.Roads.Clear();
                _items[chunk] = item with { Signature = 0 };
            }
        }

        public void Add(RoadState road, int look = 0)
        {
            var chunk = _chunks.ChunkOf(road.Tile.X, road.Tile.Y);
            if (!_items.TryGetValue(chunk, out var item)) item = (new(), 0, 0);
            item.Roads.Add(road);
            _items[chunk] = item with { Signature = HashCode.Combine(item.Signature, road.Tile.X, road.Tile.Y, look) };
        }

        public void Fill()
        {
            _keys.Clear();
            foreach (var (chunk, item) in _items)
                if (item.Signature != item.Built) _keys.Add(chunk);
            foreach (var chunk in _keys)
            {
                var item = _items[chunk];
                _items[chunk] = item with { Built = item.Signature };
                if (_chunks.Resize(chunk, item.Roads.Count) is not { } mm) continue;
                for (var i = 0; i < item.Roads.Count; i++)
                {
                    mm.SetInstanceTransform(i, place(item.Roads[i]));
                    mm.SetInstanceCustomData(i, Colors.White);
                }
            }
        }
    }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var width = _sim.Map.Width;
        _quays = new Layer(this, "Quays", RoadMeshes.QuayTop, false, width, road => new Transform3D(Basis.Identity, DeckAt(road.Tile)));
        _quayWalls = new Layer[Sides.Length];
        _bridges.Clear();
        for (var s = 0; s < Sides.Length; s++)
        {
            var yaw = s * Mathf.Pi / 2f;
            _quayWalls[s] = new Layer(this, $"QuayWalls{s}", RoadMeshes.QuayWall, true, width, road => new Transform3D(new Basis(Vector3.Up, yaw), DeckAt(road.Tile)));
        }
        _plazas = new Layer[3];
        for (var i = 0; i < 3; i++) _plazas[i] = new Layer(this, $"Plaza{i + 1}", RoadMeshes.Plaza(i), false, width, road => new Transform3D(Basis.Identity, Top(road.Tile)));
        Rebuild();
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Roads", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is not null && _driver.LayoutVersion != _version) Rebuild();
    }

    private void Rebuild()
    {
        _version = _driver.LayoutVersion;
        _quays.Clear();
        foreach (var walls in _quayWalls) walls.Clear();
        foreach (var bridge in _bridges.Values) bridge.Clear();
        foreach (var plaza in _plazas) plaza.Clear();
        foreach (var road in _sim.State.Roads.Values)
        {
            switch (road.Kind)
            {
                case RoadKind.Bridge or RoadKind.PavedBridge or RoadKind.PlazaBridge:
                    AddBridge(road);
                    break;
                case RoadKind.Quay:
                    _quays.Add(road);
                    for (var s = 0; s < Sides.Length; s++)
                        if (OpenSide(road.Tile.X + Sides[s].Dx, road.Tile.Y + Sides[s].Dy)) _quayWalls[s].Add(road);
                    break;
                case RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3: _plazas[road.Kind - RoadKind.Plaza1].Add(road); break;
            }
        }
        _quays.Fill();
        foreach (var walls in _quayWalls) walls.Fill();
        foreach (var bridge in _bridges.Values) bridge.Fill();
        foreach (var plaza in _plazas) plaza.Fill();
    }

    private void AddBridge(RoadState road)
    {
        var p = road.Tile;
        var alongX = BridgeAlongX(p);
        // A quarter turn about Y maps local +Z to world +X.
        var (dx, dy) = alongX ? (0, 1) : (1, 0);
        var left = !_sim.Grid.HasRoad(new TilePos(p.X - dx, p.Y - dy));
        var right = !_sim.Grid.HasRoad(new TilePos(p.X + dx, p.Y + dy));
        var key = (road.Kind, left, right);
        if (!_bridges.TryGetValue(key, out var layer))
        {
            var mesh = RoadMeshes.Bridge(road.Kind, left, right);
            layer = new Layer(this, $"Bridge{road.Kind}{left}{right}", mesh, true, _sim.Map.Width, Bridge);
            _bridges.Add(key, layer);
        }
        layer.Add(road, alongX ? 1 : 2);
    }

    private Vector3 Top(TilePos p) => new(p.X + 0.5f, _heights.TileTop(p.X, p.Y) + SurfaceLift, p.Y + 0.5f);

    /// <summary>Bridges lie at island level (DD-096), like the road and plazas at their ends, whatever the river below does.</summary>
    private static Transform3D Bridge(RoadState road, bool alongX) =>
        new(new Basis(Vector3.Up, alongX ? 0f : Mathf.Pi / 2f), DeckAt(road.Tile));

    private Transform3D Bridge(RoadState road) => Bridge(road, BridgeAlongX(road.Tile));

    /// <summary>Quays lie flat at island level (DD-095), whatever the bank below them does.</summary>
    private static Vector3 DeckAt(TilePos p) => new(p.X + 0.5f, ArtStyle.LandLevel + SurfaceLift, p.Y + 0.5f);

    /// <summary>A quay gets a wall towards this tile: open bank, water, a river or the map border. Other quays, the plateau and
    /// harbour buildings lie at the same level and close the side.</summary>
    private bool OpenSide(int x, int y)
    {
        var map = _sim.Map;
        if (!map.InBounds(x, y)) return true;
        var n = new TilePos(x, y);
        if (_sim.Grid.HasRoad(n)) return false;
        if (_sim.State.Buildings.TryGetValue(_sim.Grid.BuildingAt(n), out var b) && _sim.Content.FindBuilding(b.DefId) is { RequiresCoast: true }) return false;
        var t = map.GetTerrain(x, y);
        return !TerrainInfo.IsLand(t) || t is TerrainType.Beach or TerrainType.River or TerrainType.Lake;
    }

    /// <summary>The deck runs across the river: along X when the river flows north-south through this tile, along Z
    /// when it flows east-west; at bends the road connections decide.</summary>
    private bool BridgeAlongX(TilePos p)
    {
        var riverNs = IsRiver(p.X, p.Y - 1) || IsRiver(p.X, p.Y + 1);
        var riverEw = IsRiver(p.X - 1, p.Y) || IsRiver(p.X + 1, p.Y);
        if (riverNs != riverEw) return riverNs;
        var linkX = Links(p.X - 1, p.Y) || Links(p.X + 1, p.Y);
        var linkZ = Links(p.X, p.Y - 1) || Links(p.X, p.Y + 1);
        return linkX || !linkZ;
    }

    private bool IsRiver(int x, int y) => _sim.Map.InBounds(x, y) && _sim.Map.GetTerrain(x, y) == TerrainType.River;

    private bool Links(int x, int y)
    {
        var n = new TilePos(x, y);
        return _sim.Grid.HasRoad(n) || _sim.Grid.BuildingAt(n) != 0;
    }
}

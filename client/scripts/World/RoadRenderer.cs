using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Everything of the road network that stands above the ground: stone quays (DD-015, DD-095) and bridges at island level (DD-016, DD-093,
/// DD-096), and the masonry below walls and towers at the edge of the island (DD-158), one MultiMesh per kind and part of the map. Earth roads, paved roads and plazas are painted by the terrain shader
/// (<see cref="TerrainMaps"/>). Looked at only when <see cref="Simulation.World.GridIndex.LayoutVersion"/>
/// changes, and only parts that differ are rebuilt.</summary>
public sealed partial class RoadRenderer : Node3D
{
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private int _version = -1;
    private Layer _quays = null!;
    /// <summary>DD-159: timber decks and piles below palisades and wooden gates.</summary>
    private Layer _timberDecks = null!;
    private Layer[] _timberWalls = [];
    private readonly Dictionary<(RoadKind Kind, bool Left, bool Right), Layer> _bridges = new();
    private Layer[] _quayWalls = [];
    /// <summary>DD-160: sides towards harbour buildings with a stone quay.</summary>
    private Layer[] _quaySides = [];
    /// <summary>Common clearance for all built surfaces above the plateau.</summary>
    private const float SurfaceLift = 0.012f;
    /// <summary>Sides of a tile in the order of the wall layers.</summary>
    private static (int Dx, int Dy)[] Sides => ShoreDocks.Sides;
    private readonly List<(TilePos Tile, int Open)> _foundation = [];

    private const int Chunk = 32;

    private sealed class Layer(Node3D parent, string name, Mesh mesh, bool shadows, int mapWidth, Func<TilePos, Transform3D> place)
    {
        private readonly InstanceChunks _chunks = new(parent, name, mesh, mapWidth, Chunk,
            node => node.CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off);
        private readonly SortedDictionary<int, (List<TilePos> Tiles, int Signature, int Built)> _items = new();
        private readonly List<int> _keys = [];

        public void Clear()
        {
            _keys.Clear();
            _keys.AddRange(_items.Keys);
            foreach (var chunk in _keys)
            {
                var item = _items[chunk];
                item.Tiles.Clear();
                _items[chunk] = item with { Signature = 0 };
            }
        }

        public void Add(TilePos tile, int look = 0)
        {
            var chunk = _chunks.ChunkOf(tile.X, tile.Y);
            if (!_items.TryGetValue(chunk, out var item)) item = (new(), 0, 0);
            item.Tiles.Add(tile);
            _items[chunk] = item with { Signature = HashCode.Combine(item.Signature, tile.X, tile.Y, look) };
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
                if (_chunks.Resize(chunk, item.Tiles.Count) is not { } mm) continue;
                for (var i = 0; i < item.Tiles.Count; i++)
                {
                    mm.SetInstanceTransform(i, place(item.Tiles[i]));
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
        _quays = new Layer(this, "Quays", RoadMeshes.QuayTop, false, width, tile => new Transform3D(Basis.Identity, DeckAt(tile)));
        _timberDecks = new Layer(this, "TimberDecks", RoadMeshes.TimberTop, false, width, tile => new Transform3D(Basis.Identity, DeckAt(tile)));
        _quayWalls = new Layer[Sides.Length];
        _quaySides = new Layer[Sides.Length];
        _timberWalls = new Layer[Sides.Length];
        _bridges.Clear();
        for (var s = 0; s < Sides.Length; s++)
        {
            var side = s;
            _quayWalls[s] = new Layer(this, $"QuayWalls{s}", RoadMeshes.QuayWall, true, width, tile => WallAt(tile, side));
            _quaySides[s] = new Layer(this, $"QuaySides{s}", RoadMeshes.QuaySide, false, width, tile => WallAt(tile, side));
            _timberWalls[s] = new Layer(this, $"TimberWalls{s}", RoadMeshes.TimberWall, true, width, tile => WallAt(tile, side));
        }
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
        _timberDecks.Clear();
        foreach (var walls in _quayWalls.Concat(_quaySides).Concat(_timberWalls)) walls.Clear();
        foreach (var bridge in _bridges.Values) bridge.Clear();
        foreach (var road in _sim.State.Roads.Values)
        {
            switch (road.Kind)
            {
                case RoadKind.Bridge or RoadKind.PavedBridge or RoadKind.PlazaBridge:
                    AddBridge(road);
                    break;
                case RoadKind.Quay:
                    _quays.Add(road.Tile);
                    for (var s = 0; s < Sides.Length; s++)
                    {
                        var edge = ShoreDocks.EdgeTowards(_sim, new TilePos(road.Tile.X + Sides[s].Dx, road.Tile.Y + Sides[s].Dy));
                        if (edge != ShoreDocks.QuayEdge.Joined) (edge == ShoreDocks.QuayEdge.Side ? _quaySides : _quayWalls)[s].Add(road.Tile);
                    }
                    break;
            }
        }
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (_sim.Content.FindBuilding(b.DefId) is not { } def || !ShoreDocks.HasFoundation(def)) continue;
            ShoreDocks.Foundation(_sim, def, b.Origin, b.Rotation, _foundation);
            var (deck, sides) = ShoreDocks.OnTimber(def) ? (_timberDecks, _timberWalls) : (_quays, _quayWalls);
            foreach (var (tile, open) in _foundation)
            {
                deck.Add(tile);
                for (var s = 0; s < Sides.Length; s++)
                    if ((open >> s & 1) != 0) sides[s].Add(tile);
            }
        }
        _quays.Fill();
        _timberDecks.Fill();
        foreach (var walls in _quayWalls.Concat(_quaySides).Concat(_timberWalls)) walls.Fill();
        foreach (var bridge in _bridges.Values) bridge.Fill();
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
        layer.Add(p, alongX ? 1 : 2);
    }

    /// <summary>Bridges lie at island level (DD-096), like the road and plazas at their ends, whatever the river below does.</summary>
    private Transform3D Bridge(TilePos tile) => new(new Basis(Vector3.Up, BridgeAlongX(tile) ? 0f : Mathf.Pi / 2f), DeckAt(tile));

    /// <summary>Quays lie flat at island level (DD-095), whatever the bank below them does.</summary>
    private static Vector3 DeckAt(TilePos p) => new(p.X + 0.5f, ArtStyle.LandLevel + SurfaceLift, p.Y + 0.5f);

    /// <summary>Place of a <see cref="RoadMeshes.QuayWall"/> on one side of a tile (index into <see cref="ShoreDocks.Sides"/>).</summary>
    public static Transform3D WallAt(TilePos tile, int side) => new(new Basis(Vector3.Up, side * Mathf.Pi / 2f), DeckAt(tile));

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

using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Everything of the road network that is built rather than trodden: quay decks (DD-015), bridges (DD-016, DD-093) and
/// plazas (DD-058), one MultiMesh each. Earth and paved roads are painted by the terrain shader
/// (<see cref="TerrainMaps"/>). Rebuilt only when <see cref="Simulation.World.GridIndex.LayoutVersion"/> changes.</summary>
public sealed partial class RoadRenderer : Node3D
{
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private int _version = -1;
    private Layer _quays = null!, _bridges = null!, _pavedBridges = null!, _plazaBridges = null!;
    private Layer[] _plazas = [];

    private sealed class Layer
    {
        private readonly MultiMeshInstance3D _node;
        private readonly List<(Transform3D, Color)> _items = new(64);

        public Layer(Node parent, string name, Mesh mesh, bool shadows)
        {
            _node = NatureRenderer.NewMultiMesh(name, mesh);
            _node.CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            parent.AddChild(_node);
        }

        public void Clear() => _items.Clear();
        public void Add(Vector3 at, float yaw = 0f) => _items.Add((new Transform3D(new Basis(Vector3.Up, yaw), at), Colors.White));
        public void Add(Transform3D at) => _items.Add((at, Colors.White));
        public void Fill() => NatureRenderer.Fill(_node.Multimesh, _items);
    }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _quays = new Layer(this, "Quays", RoadMeshes.Quay, true);
        _bridges = new Layer(this, "Bridges", RoadMeshes.Bridge, true);
        _pavedBridges = new Layer(this, "PavedBridges", RoadMeshes.PavedBridge, true);
        _plazaBridges = new Layer(this, "PlazaBridges", RoadMeshes.PlazaBridge, true);
        _plazas = new Layer[3];
        for (var i = 0; i < 3; i++) _plazas[i] = new Layer(this, $"Plaza{i + 1}", RoadMeshes.Plaza(i), false);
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
        _bridges.Clear();
        _pavedBridges.Clear();
        _plazaBridges.Clear();
        foreach (var plaza in _plazas) plaza.Clear();
        foreach (var road in _sim.State.Roads.Values)
        {
            var p = road.Tile;
            var at = new Vector3(p.X + 0.5f, _heights.TileTop(p.X, p.Y) + 0.03f, p.Y + 0.5f);
            switch (road.Kind)
            {
                case RoadKind.Bridge or RoadKind.PavedBridge or RoadKind.PlazaBridge:
                    var layer = road.Kind switch { RoadKind.PavedBridge => _pavedBridges, RoadKind.PlazaBridge => _plazaBridges, _ => _bridges };
                    layer.Add(at, BridgeAlongX(p) ? 0f : Mathf.Pi / 2f);
                    break;
                case RoadKind.Quay: _quays.Add(Ramp(p)); break;
                case RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3: _plazas[road.Kind - RoadKind.Plaza1].Add(at); break;
            }
        }
        _quays.Fill();
        _bridges.Fill();
        _pavedBridges.Fill();
        _plazaBridges.Fill();
        foreach (var plaza in _plazas) plaza.Fill();
    }

    /// <summary>Quay piece sheared along the beach slope: posts stay upright and the edges of neighbours meet.</summary>
    private Transform3D Ramp(TilePos p)
    {
        float w = _heights.QuayHeight(p.X, p.Y + 0.5f), e = _heights.QuayHeight(p.X + 1, p.Y + 0.5f);
        float n = _heights.QuayHeight(p.X + 0.5f, p.Y), s = _heights.QuayHeight(p.X + 0.5f, p.Y + 1);
        return new Transform3D(new Basis(new Vector3(1, e - w, 0), Vector3.Up, new Vector3(0, s - n, 1)), new Vector3(p.X + 0.5f, (w + e + n + s) / 4f, p.Y + 0.5f));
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

using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.World;

/// <summary>Road tiles as one MultiMesh: a centre patch per road tile plus connector strips towards
/// orthogonal road neighbours (and adjacent buildings), so networks read as continuous paths. Rebuilt only
/// when <see cref="Simulation.World.GridIndex.Version"/> changes.</summary>
public sealed partial class RoadRenderer : Node3D
{
    private const float Width = 0.7f;
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _mmi = null!;
    private int _version = -1;
    private readonly List<Transform3D> _transforms = new(1024);
    private readonly List<Color> _colors = new(1024);

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _mmi = new MultiMeshInstance3D
        {
            Name = "Roads",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = ScatterMeshes.RoadPatch },
        };
        AddChild(_mmi);
        Rebuild();
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is not null && _driver.GridVersion != _version) Rebuild();
    }

    private void Rebuild()
    {
        _version = _driver.GridVersion;
        _transforms.Clear();
        _colors.Clear();
        foreach (var road in _sim.State.Roads.Values)
        {
            var p = road.Tile;
            var y = _heights.TileTop(p.X, p.Y) + 0.02f;
            var shade = Colors.White.Darkened(0.08f * TerrainHeights.Hash01(p.X, p.Y, 3));
            Add(new Vector3(p.X + 0.5f, y, p.Y + 0.5f), new Vector3(Width, 1, Width), shade);
            var arm = (1f - Width) / 2f;
            foreach (var d in TilePos.Orthogonal)
            {
                var n = new TilePos(p.X + d.X, p.Y + d.Y);
                if (!_sim.Grid.HasRoad(n) && _sim.Grid.BuildingAt(n) == 0) continue;
                var offset = (0.5f - arm / 2f);
                var pos = new Vector3(p.X + 0.5f + d.X * offset, y, p.Y + 0.5f + d.Y * offset);
                var size = d.X != 0 ? new Vector3(arm, 1, Width) : new Vector3(Width, 1, arm);
                Add(pos, size, shade);
            }
        }
        var mm = _mmi.Multimesh;
        mm.InstanceCount = _transforms.Count;
        for (var i = 0; i < _transforms.Count; i++)
        {
            mm.SetInstanceTransform(i, _transforms[i]);
            mm.SetInstanceColor(i, _colors[i]);
        }
    }

    private void Add(Vector3 pos, Vector3 scale, Color c)
    {
        _transforms.Add(new Transform3D(Basis.Identity.Scaled(scale), pos));
        _colors.Add(c);
    }
}

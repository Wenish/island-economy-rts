using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using P = IslandEconomyRTS.Client.Core.Palette;

namespace IslandEconomyRTS.Client.World;

/// <summary>Road tiles as one MultiMesh: a centre patch per road tile plus connector strips towards
/// orthogonal road neighbours (and adjacent buildings), so networks read as continuous paths. Rebuilt only
/// when <see cref="Simulation.World.GridIndex.Version"/> changes. DD-015 Kai (quay) tiles use a second
/// MultiMesh with a timber plank patch so they read as a walkway distinct from earth roads.</summary>
public sealed partial class RoadRenderer : Node3D
{
    private const float Width = 0.7f;
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _mmi = null!, _quayMmi = null!;
    private int _version = -1;
    private readonly List<Transform3D> _transforms = new(1024);
    private readonly List<Color> _colors = new(1024);
    private readonly List<Transform3D> _quayTransforms = new(256);
    private readonly List<Color> _quayColors = new(256);
    private static ArrayMesh? _quayPatch;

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
        _quayMmi = new MultiMeshInstance3D
        {
            Name = "Quays",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = _quayPatch ??= BuildQuayPatch() },
        };
        AddChild(_quayMmi);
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
        _quayTransforms.Clear();
        _quayColors.Clear();
        foreach (var road in _sim.State.Roads.Values)
        {
            var quay = road.Kind == RoadKind.Quay;
            var p = road.Tile;
            var y = _heights.TileTop(p.X, p.Y) + 0.02f;
            var shade = Colors.White.Darkened(0.08f * TerrainHeights.Hash01(p.X, p.Y, 3));
            Add(quay, new Vector3(p.X + 0.5f, y, p.Y + 0.5f), new Vector3(Width, 1, Width), shade);
            var arm = (1f - Width) / 2f;
            foreach (var d in TilePos.Orthogonal)
            {
                var n = new TilePos(p.X + d.X, p.Y + d.Y);
                if (!_sim.Grid.HasRoad(n) && _sim.Grid.BuildingAt(n) == 0) continue;
                var offset = (0.5f - arm / 2f);
                var pos = new Vector3(p.X + 0.5f + d.X * offset, y, p.Y + 0.5f + d.Y * offset);
                var size = d.X != 0 ? new Vector3(arm, 1, Width) : new Vector3(Width, 1, arm);
                Add(quay, pos, size, shade);
            }
        }
        Fill(_mmi.Multimesh, _transforms, _colors);
        Fill(_quayMmi.Multimesh, _quayTransforms, _quayColors);
    }

    private static void Fill(MultiMesh mm, List<Transform3D> transforms, List<Color> colors)
    {
        mm.InstanceCount = transforms.Count;
        for (var i = 0; i < transforms.Count; i++)
        {
            mm.SetInstanceTransform(i, transforms[i]);
            mm.SetInstanceColor(i, colors[i]);
        }
    }

    private void Add(bool quay, Vector3 pos, Vector3 scale, Color c)
    {
        (quay ? _quayTransforms : _transforms).Add(new Transform3D(Basis.Identity.Scaled(scale), pos));
        (quay ? _quayColors : _colors).Add(c);
    }

    /// <summary>Unit quay patch: dark timber frame with four raised planks running along Z.</summary>
    private static ArrayMesh BuildQuayPatch()
    {
        var k = new MeshKit();
        k.Box(new Vector3(0, -0.08f, 0), new Vector3(1f, 0.08f, 1f), P.QuayEdge, P.QuayEdge);
        const int planks = 4;
        const float gap = 0.04f;
        var w = (1f - gap * (planks + 1)) / planks;
        for (var i = 0; i < planks; i++)
        {
            var x = -0.5f + gap + w / 2f + i * (w + gap);
            var tone = i % 2 == 0 ? P.Quay : P.Quay.Lightened(0.08f);
            k.Box(new Vector3(x, 0f, 0), new Vector3(w, 0.015f, 0.96f), P.QuayEdge, tone);
        }
        return k.ToMesh(Materials.VertexLit);
    }
}

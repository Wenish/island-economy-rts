using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using P = IslandEconomyRTS.Client.Core.Palette;

namespace IslandEconomyRTS.Client.World;

/// <summary>Road tiles as one MultiMesh: a centre patch per road tile plus connector strips towards
/// orthogonal road neighbours (and adjacent buildings), so networks read as continuous paths. Rebuilt only
/// when <see cref="Simulation.World.GridIndex.Version"/> changes. DD-015 Kai (quay) tiles use a second
/// MultiMesh with a timber plank patch so they read as a walkway distinct from earth roads. DD-016 bridge tiles
/// use a third MultiMesh: a raised plank deck on two beams with side rails, oriented across the river. DD-058 paved
/// roads are grey cobbled patches with connectors; plazas cover the whole tile in light patterned stone.</summary>
public sealed partial class RoadRenderer : Node3D
{
    private const float Width = 0.7f;
    private const float PavedWidth = 0.8f;
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _mmi = null!, _quayMmi = null!, _bridgeMmi = null!;
    private int _version = -1;
    private readonly List<Transform3D> _transforms = new(1024);
    private readonly List<Color> _colors = new(1024);
    private readonly List<Transform3D> _quayTransforms = new(256);
    private readonly List<Color> _quayColors = new(256);
    private readonly List<Transform3D> _bridgeTransforms = new(64);
    private readonly List<Color> _bridgeColors = new(64);
    private static ArrayMesh? _quayPatch, _bridgeDeck;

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
        _bridgeMmi = new MultiMeshInstance3D
        {
            Name = "Bridges",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = _bridgeDeck ??= BuildBridgeDeck() },
        };
        AddChild(_bridgeMmi);
        _pavedLayer = new Layer(this, "Paved", _pavedPatch ??= BuildPavedPatch());
        _cobbleLayer = new Layer(this, "PavedCobbles", _cobbles ??= BuildCobbles());
        _plazaLayers = new Layer[3];
        for (var i = 0; i < 3; i++) _plazaLayers[i] = new Layer(this, $"Plaza{i + 1}", _plazaPatches[i] ??= BuildPlazaPatch(i));
        Rebuild();
    }

    /// <summary>DD-058: one MultiMesh per extra road surface.</summary>
    private sealed class Layer
    {
        public readonly MultiMeshInstance3D Instance;
        public readonly List<Transform3D> Transforms = new(64);
        public readonly List<Color> Colors = new(64);

        public Layer(Node parent, string name, Mesh mesh)
        {
            Instance = new MultiMeshInstance3D
            {
                Name = name,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh },
            };
            parent.AddChild(Instance);
        }

        public void Add(Vector3 pos, Vector3 scale, Color c)
        {
            Transforms.Add(new Transform3D(Basis.Identity.Scaled(scale), pos));
            Colors.Add(c);
        }

        public void Clear()
        {
            Transforms.Clear();
            Colors.Clear();
        }

        public void Fill() => RoadRenderer.Fill(Instance.Multimesh, Transforms, Colors);
    }

    private Layer _pavedLayer = null!, _cobbleLayer = null!;
    private Layer[] _plazaLayers = null!;
    private static ArrayMesh? _pavedPatch, _cobbles;
    private static readonly ArrayMesh?[] _plazaPatches = new ArrayMesh?[3];

    /// <summary>Paved road: grey slab patch with connectors like an earth road, plus cobbles on the centre patch.</summary>
    private void AddPaved(TilePos p)
    {
        var y = _heights.TileTop(p.X, p.Y) + 0.025f;
        var shade = Colors.White.Darkened(0.06f * TerrainHeights.Hash01(p.X, p.Y, 3));
        _pavedLayer.Add(new Vector3(p.X + 0.5f, y, p.Y + 0.5f), new Vector3(PavedWidth, 1, PavedWidth), shade);
        _cobbleLayer.Add(new Vector3(p.X + 0.5f, y, p.Y + 0.5f), Vector3.One, shade);
        var arm = (1f - PavedWidth) / 2f;
        foreach (var d in TilePos.Orthogonal)
        {
            var n = new TilePos(p.X + d.X, p.Y + d.Y);
            if (!_sim.Grid.HasRoad(n) && _sim.Grid.BuildingAt(n) == 0) continue;
            var offset = 0.5f - arm / 2f;
            var pos = new Vector3(p.X + 0.5f + d.X * offset, y, p.Y + 0.5f + d.Y * offset);
            _pavedLayer.Add(pos, d.X != 0 ? new Vector3(arm, 1, PavedWidth) : new Vector3(PavedWidth, 1, arm), shade);
        }
    }

    /// <summary>Plazas cover the whole tile, so neighbouring plaza tiles form one square.</summary>
    private void AddPlaza(TilePos p, int index)
    {
        var y = _heights.TileTop(p.X, p.Y) + 0.03f;
        var shade = Colors.White.Darkened(0.05f * TerrainHeights.Hash01(p.X, p.Y, 7));
        _plazaLayers[index].Add(new Vector3(p.X + 0.5f, y, p.Y + 0.5f), Vector3.One, shade);
    }

    /// <summary>Unit paved slab (grey stone, darker joints at the sides).</summary>
    private static ArrayMesh BuildPavedPatch()
    {
        var k = new MeshKit();
        k.Box(new Vector3(0, -0.08f, 0), new Vector3(1f, 0.08f, 1f), P.PavedJoint, P.Paved);
        return k.ToMesh(Materials.VertexLit);
    }

    /// <summary>3×3 slightly raised cobbles in alternating tones, sized for the centre patch.</summary>
    private static ArrayMesh BuildCobbles()
    {
        var k = new MeshKit();
        const int n = 3;
        const float gap = 0.04f;
        var s = (PavedWidth - gap * (n + 1)) / n;
        for (var x = 0; x < n; x++)
        for (var z = 0; z < n; z++)
        {
            var cx = -PavedWidth / 2f + gap + s / 2f + x * (s + gap);
            var cz = -PavedWidth / 2f + gap + s / 2f + z * (s + gap);
            var tone = (x + z) % 2 == 0 ? P.Paved.Lightened(0.06f) : P.Paved.Darkened(0.05f);
            k.Box(new Vector3(cx, 0f, cz), new Vector3(s, 0.012f, s), P.PavedJoint, tone);
        }
        return k.ToMesh(Materials.VertexLit);
    }

    /// <summary>Full-tile plaza slab. I: 2×2 light flagstones; II: 3×3 checkerboard; III: checkerboard with a
    /// terracotta rosette in the middle.</summary>
    private static ArrayMesh BuildPlazaPatch(int index)
    {
        var k = new MeshKit();
        k.Box(new Vector3(0, -0.08f, 0), new Vector3(1f, 0.08f, 1f), P.PlazaAlt, P.PlazaAlt);
        var n = index == 0 ? 2 : 3;
        const float gap = 0.03f;
        var s = (1f - gap * n) / n;
        for (var x = 0; x < n; x++)
        for (var z = 0; z < n; z++)
        {
            var cx = -0.5f + gap / 2f + s / 2f + x * (s + gap);
            var cz = -0.5f + gap / 2f + s / 2f + z * (s + gap);
            var tone = index == 0 || (x + z) % 2 == 0 ? P.Plaza : P.PlazaAlt.Lightened(0.05f);
            k.Box(new Vector3(cx, 0f, cz), new Vector3(s, 0.012f, s), P.PlazaAlt, tone);
        }
        if (index == 2)
        {
            k.Box(new Vector3(0, 0.014f, 0), new Vector3(0.22f, 0.01f, 0.22f), P.PlazaAccent, P.PlazaAccent);
            k.Box(new Vector3(0, 0.018f, 0), new Vector3(0.1f, 0.01f, 0.1f), P.Plaza, P.Plaza);
        }
        return k.ToMesh(Materials.VertexLit);
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Roads", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is not null && _driver.LayoutVersion != _version) Rebuild();
    }

    private void Rebuild()
    {
        _version = _driver.LayoutVersion;
        _transforms.Clear();
        _colors.Clear();
        _quayTransforms.Clear();
        _quayColors.Clear();
        _bridgeTransforms.Clear();
        _bridgeColors.Clear();
        _pavedLayer.Clear();
        _cobbleLayer.Clear();
        foreach (var layer in _plazaLayers) layer.Clear();
        foreach (var road in _sim.State.Roads.Values)
        {
            switch (road.Kind)
            {
                case RoadKind.Bridge:
                    AddBridge(road.Tile);
                    continue;
                case RoadKind.Paved:
                    AddPaved(road.Tile);
                    continue;
                case RoadKind.Plaza1 or RoadKind.Plaza2 or RoadKind.Plaza3:
                    AddPlaza(road.Tile, road.Kind - RoadKind.Plaza1);
                    continue;
            }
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
        Fill(_bridgeMmi.Multimesh, _bridgeTransforms, _bridgeColors);
        _pavedLayer.Fill();
        _cobbleLayer.Fill();
        foreach (var layer in _plazaLayers) layer.Fill();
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

    /// <summary>One bridge deck per tile at bank height. The deck runs across the river: along X when the river
    /// flows north-south through this tile, along Z when it flows east-west; at bends the road connections decide.</summary>
    private void AddBridge(TilePos p)
    {
        var riverNs = IsRiver(p.X, p.Y - 1) || IsRiver(p.X, p.Y + 1);
        var riverEw = IsRiver(p.X - 1, p.Y) || IsRiver(p.X + 1, p.Y);
        bool alongX;
        if (riverNs != riverEw) alongX = riverNs;
        else
        {
            var linkX = Links(p.X - 1, p.Y) || Links(p.X + 1, p.Y);
            var linkZ = Links(p.X, p.Y - 1) || Links(p.X, p.Y + 1);
            alongX = linkX || !linkZ;
        }
        var y = _heights.TileTop(p.X, p.Y) + 0.03f;
        var basis = alongX ? Basis.Identity : new Basis(Vector3.Up, Mathf.Pi / 2f);
        _bridgeTransforms.Add(new Transform3D(basis, new Vector3(p.X + 0.5f, y, p.Y + 0.5f)));
        _bridgeColors.Add(Colors.White.Darkened(0.06f * TerrainHeights.Hash01(p.X, p.Y, 5)));
    }

    private bool IsRiver(int x, int y) => _sim.Map.InBounds(x, y) && _sim.Map.GetTerrain(x, y) == TerrainType.River;

    private bool Links(int x, int y)
    {
        var n = new TilePos(x, y);
        return _sim.Grid.HasRoad(n) || _sim.Grid.BuildingAt(n) != 0;
    }

    /// <summary>Unit bridge deck travelling along X: two dark stringer beams, crosswise planks with small gaps and
    /// a post-and-rail fence on both long sides. Deck top at y = 0.</summary>
    private static ArrayMesh BuildBridgeDeck()
    {
        var k = new MeshKit();
        foreach (var z in new[] { -0.3f, 0.3f })
            k.Box(new Vector3(0, -0.14f, z), new Vector3(1.04f, 0.1f, 0.12f), P.BridgeBeam);
        const int planks = 6;
        const float gap = 0.025f;
        var w = (1f - gap * planks) / planks;
        for (var i = 0; i < planks; i++)
        {
            var x = -0.5f + gap / 2f + w / 2f + i * (w + gap);
            var tone = i % 2 == 0 ? P.Bridge : P.Bridge.Darkened(0.1f);
            k.Box(new Vector3(x, -0.04f, 0), new Vector3(w, 0.04f, 0.9f), P.BridgeBeam, tone);
        }
        foreach (var z in new[] { -0.42f, 0.42f })
        {
            foreach (var x in new[] { -0.45f, 0f, 0.45f })
                k.Box(new Vector3(x, 0f, z), new Vector3(0.05f, 0.2f, 0.05f), P.BridgeBeam);
            k.Box(new Vector3(0, 0.17f, z), new Vector3(1.02f, 0.04f, 0.05f), P.BridgeBeam, P.Bridge.Darkened(0.2f));
        }
        return k.ToMesh(Materials.VertexLit);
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

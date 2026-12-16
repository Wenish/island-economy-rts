using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Trees on standing forest tiles and boulders on rock tiles via MultiMesh. Trees are rebuilt only
/// when forest tiles get cleared by construction.</summary>
public sealed partial class NatureRenderer : Node3D
{
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _conifers = null!, _broadleaf = null!;
    private readonly List<(string Island, MultiMeshInstance3D Veins)> _veins = new();
    private readonly List<(MultiMesh Mesh, int Index, Transform3D Transform)> _oreScatter = new();
    private long _scatterVersion = -1;
    private int _clearedCount = -1;
    private readonly List<Transform3D> _conT = new(4096), _broT = new(4096);
    private readonly List<Color> _conC = new(4096), _broC = new(4096);

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _conifers = NewMultiMesh("Conifers", ScatterMeshes.Conifer, true);
        _broadleaf = NewMultiMesh("Broadleaf", ScatterMeshes.Broadleaf, true);
        BuildRocks();
        RebuildTrees();
    }

    private MultiMeshInstance3D NewMultiMesh(string name, Mesh mesh, bool colors)
    {
        var mmi = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = colors, Mesh = mesh },
        };
        AddChild(mmi);
        return mmi;
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        if (_scatterVersion != _driver.GridVersion)
        {
            _scatterVersion = _driver.GridVersion;
            foreach (var (mesh, index, transform) in _oreScatter)
            {
                var tile = new IslandEconomyRTS.Simulation.Core.TilePos((int)transform.Origin.X, (int)transform.Origin.Z);
                var occupied = _sim.Grid.BuildingAt(tile) != 0;
                mesh.SetInstanceTransform(index, occupied ? transform.Translated(Vector3.Down * 10) : transform);
            }
        }
        foreach (var (island, veins) in _veins)
            veins.Visible = ExplorationRules.IsExplored(_sim, _driver.LocalPlayerId, island);
        if (_sim.State.ClearedForestTiles.Count != _clearedCount) RebuildTrees();
    }

    private void RebuildTrees()
    {
        _clearedCount = _sim.State.ClearedForestTiles.Count;
        _conT.Clear(); _broT.Clear(); _conC.Clear(); _broC.Clear();
        var map = _sim.Map;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            var idx = map.Index(x, y);
            if (!_sim.Grid.IsStandingForest(idx)) continue;
            var top = _heights.TileTop(x, y);
            for (var k = 0; k < 2; k++)
            {
                var jx = 0.2f + 0.6f * TerrainHeights.Hash01(x, y, 11 + k);
                var jz = (k == 0 ? 0.15f : 0.55f) + 0.3f * TerrainHeights.Hash01(x, y, 23 + k);
                var s = 0.75f + 0.5f * TerrainHeights.Hash01(x, y, 37 + k);
                var rot = Mathf.Tau * TerrainHeights.Hash01(x, y, 51 + k);
                var basis = Basis.FromEuler(new Vector3(0, rot, 0)).Scaled(new Vector3(s, s, s));
                var t = new Transform3D(basis, new Vector3(x + jx, top - 0.02f, y + jz));
                var shade = TerrainHeights.Hash01(x, y, 71 + k);
                if (TerrainHeights.Hash01(x, y, 91 + k) < 0.65f)
                {
                    _conT.Add(t);
                    _conC.Add(Palette.Leaf.Lerp(new Color(0.18f, 0.36f, 0.22f), shade));
                }
                else
                {
                    _broT.Add(t);
                    _broC.Add(new Color(0.36f, 0.52f, 0.22f).Lerp(new Color(0.48f, 0.55f, 0.20f), shade));
                }
            }
        }
        Fill(_conifers.Multimesh, _conT, _conC);
        Fill(_broadleaf.Multimesh, _broT, _broC);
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

    private void BuildRocks()
    {
        var ore = new Dictionary<string, List<Transform3D>>();
        var mmi = NewMultiMesh("Rocks", ScatterMeshes.Rock, true);
        var t = new List<Transform3D>();
        var c = new List<Color>();
        var map = _sim.Map;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (map.GetTerrain(x, y) != TerrainType.Rock) continue;
            var s = 0.9f + 0.6f * TerrainHeights.Hash01(x, y, 5);
            var rot = Mathf.Tau * TerrainHeights.Hash01(x, y, 7);
            var basis = Basis.FromEuler(new Vector3(0, rot, 0)).Scaled(new Vector3(s, s * (0.8f + 0.6f * TerrainHeights.Hash01(x, y, 9)), s));
            // Match the diagonal used by TerrainBuilder. A boulder placed at the highest
            // corner would float on steep slopes and hide workers along the foothills.
            var even = ((x + y) & 1) == 0;
            var ground = (_heights.Corner(x, even ? y : y + 1) + _heights.Corner(x + 1, even ? y + 1 : y)) * .5f;
            var center = new Vector3(x + .5f, ground - .08f, y + .5f);
            t.Add(new Transform3D(basis, center));
            var tile = new IslandEconomyRTS.Simulation.Core.TilePos(x, y);
            if (map.HasIron(tile) && map.GetIsland(tile) is { } island)
            {
                if (!ore.TryGetValue(island.Id, out var positions)) ore.Add(island.Id, positions = new());
                positions.Add(new Transform3D(basis, center));
                _oreScatter.Add((mmi.Multimesh, t.Count - 1, t[^1]));
            }
            c.Add(Colors.White.Darkened(0.15f * TerrainHeights.Hash01(x, y, 13)));
        }
        Fill(mmi.Multimesh, t, c);
        var k = new MeshKit();
        k.Cylinder(new Vector3(.15f, .3f, .12f), .15f, .23f, new Color(.89f, .42f, .14f), 5, .07f);
        k.Cylinder(new Vector3(-.1f, .22f, .02f), .12f, .18f, Palette.Copper, 5, .06f);
        var mesh = k.ToMesh(Materials.VertexLit);
        foreach (var (id, positions) in ore)
        {
            var veins = NewMultiMesh("Iron_" + _veins.Count, mesh, false);
            veins.Visible = ExplorationRules.IsExplored(_sim, _driver.LocalPlayerId, id);
            veins.Multimesh.InstanceCount = positions.Count;
            for (var i = 0; i < positions.Count; i++)
            {
                veins.Multimesh.SetInstanceTransform(i, positions[i]);
                _oreScatter.Add((veins.Multimesh, i, positions[i]));
            }
            _veins.Add((id, veins));
        }
    }
}

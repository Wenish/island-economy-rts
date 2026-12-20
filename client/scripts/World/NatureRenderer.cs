using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Trees and boulders via MultiMesh. Trees: untouched natural forest (grown) plus every tree entry of
/// <see cref="Simulation.State.GameState.Vegetation"/> (DD-011: planted or felled-and-regrowing), scaled from
/// sapling to grown by ReadyTick. Trees live in one conifer + one broadleaf MultiMesh per <see cref="TreeChunk"/>²
/// tile chunk (DD-019 WP-4: a full rebuild took ~120 ms per build action on 1000×1000 maps). When the grid version
/// changes (plant/fell/clear/build) or every ~2 s of game time (growth stages), a per-chunk signature over the
/// cleared forest tiles and vegetation entries is recomputed (cost ∝ changes, not map size) and only chunks whose
/// signature changed are rebuilt. Fields: <see cref="FieldRenderer"/>.</summary>
public sealed partial class NatureRenderer : Node3D
{
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    /// <summary>Tree chunk edge in tiles.</summary>
    private const int TreeChunk = 64;
    private int _chunksX, _chunksY;
    private MultiMeshInstance3D?[] _chunkConifers = [], _chunkBroadleaf = [];
    private int[] _builtSignature = [], _signature = [];
    private readonly List<(string Island, MultiMeshInstance3D Veins)> _veins = new();
    private readonly List<(MultiMesh Mesh, int Index, Transform3D Transform)> _rockScatter = new();
    private long _scatterVersion = -1;
    private int _treeVersion = -1;
    private long _stageCheckTick = long.MinValue;
    private const int GrowthStages = 10;
    private const long StageCheckTicks = 2 * SimConstants.TicksPerSecond;
    private readonly List<Transform3D> _conT = new(4096), _broT = new(4096);
    private readonly List<Color> _conC = new(4096), _broC = new(4096);

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var map = _sim.Map;
        _chunksX = (map.Width + TreeChunk - 1) / TreeChunk;
        _chunksY = (map.Height + TreeChunk - 1) / TreeChunk;
        var chunks = _chunksX * _chunksY;
        _chunkConifers = new MultiMeshInstance3D?[chunks];
        _chunkBroadleaf = new MultiMeshInstance3D?[chunks];
        _builtSignature = new int[chunks];
        _signature = new int[chunks];
        BuildRocks();
        UpdateTrees(all: true);
        var fields = new FieldRenderer { Name = "Fields" };
        AddChild(fields);
        fields.Initialize(driver, heights);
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

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Nature", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        if (_scatterVersion != _driver.LayoutVersion)
        {
            _scatterVersion = _driver.LayoutVersion;
            foreach (var (mesh, index, transform) in _rockScatter)
            {
                var tile = new IslandEconomyRTS.Simulation.Core.TilePos((int)transform.Origin.X, (int)transform.Origin.Z);
                var occupied = _sim.Grid.BuildingAt(tile) != 0;
                mesh.SetInstanceTransform(index, occupied ? transform.Translated(Vector3.Down * 10) : transform);
            }
        }
        foreach (var (island, veins) in _veins)
            veins.Visible = ExplorationRules.IsExplored(_sim, _driver.LocalPlayerId, island);
        if (_driver.GridVersion != _treeVersion || Math.Abs(_sim.State.Tick - _stageCheckTick) >= StageCheckTicks)
            UpdateTrees(all: false);
    }

    /// <summary>0 = sapling, 1 = grown.</summary>
    internal static float Growth(long readyTick, long tick, int growthTicks) =>
        growthTicks <= 0 ? 1f : Mathf.Clamp(1f - (float)(readyTick - tick) / growthTicks, 0f, 1f);

    private int TreeGrowthTicks => SimTime.SecondsToTicks(_sim.Content.Balance.TreeGrowthSeconds);

    /// <summary>Per-chunk signature of everything that decides the trees drawn in a chunk: cleared forest tiles and
    /// vegetation entries (kind, and the growth stage of trees). Cost ∝ cleared tiles + vegetation entries.</summary>
    private void ComputeSignatures()
    {
        var map = _sim.Map;
        var tick = _sim.State.Tick;
        var growth = TreeGrowthTicks;
        Array.Fill(_signature, 17);
        foreach (var idx in _sim.State.ClearedForestTiles)
        {
            if (idx < 0 || idx >= map.TileCount) continue;
            var k = ChunkOf(idx);
            _signature[k] = HashCode.Combine(_signature[k], idx);
        }
        foreach (var (idx, v) in _sim.State.Vegetation)
        {
            if (idx < 0 || idx >= map.TileCount) continue;
            var k = ChunkOf(idx);
            var stage = v.Kind == VegetationKind.Tree ? (int)(Growth(v.ReadyTick, tick, growth) * GrowthStages) : -1;
            _signature[k] = HashCode.Combine(_signature[k], idx, (int)v.Kind, stage);
        }
    }

    private int ChunkOf(int idx)
    {
        var w = _sim.Map.Width;
        return idx / w / TreeChunk * _chunksX + idx % w / TreeChunk;
    }

    /// <summary>Rebuilds every chunk (<paramref name="all"/>) or only chunks whose signature changed.</summary>
    private void UpdateTrees(bool all)
    {
        var started = ClientProfile.Now();
        _treeVersion = _driver.GridVersion;
        _stageCheckTick = _sim.State.Tick;
        ComputeSignatures();
        var rebuilt = 0;
        for (var k = 0; k < _signature.Length; k++)
        {
            if (!all && _signature[k] == _builtSignature[k]) continue;
            _builtSignature[k] = _signature[k];
            RebuildChunk(k);
            rebuilt++;
        }
        ClientProfile.Add(all ? "trees build (all chunks)" : rebuilt > 0 ? "trees update (changed chunks)" : "trees check (no change)", started);
    }

    private void RebuildChunk(int chunk)
    {
        var tick = _sim.State.Tick;
        var growthTicks = TreeGrowthTicks;
        _conT.Clear(); _broT.Clear(); _conC.Clear(); _broC.Clear();
        var map = _sim.Map;
        var x0 = chunk % _chunksX * TreeChunk;
        var y0 = chunk / _chunksX * TreeChunk;
        for (var y = y0; y < Math.Min(y0 + TreeChunk, map.Height); y++)
        for (var x = x0; x < Math.Min(x0 + TreeChunk, map.Width); x++)
        {
            var idx = map.Index(x, y);
            var veg = _sim.Grid.VegetationAt(idx);
            float growth;
            if (veg is null)
            {
                if (!_sim.Grid.IsStandingForest(idx)) continue;
                growth = 1f;
            }
            else if (veg.Kind == VegetationKind.Tree) growth = Growth(veg.ReadyTick, tick, growthTicks);
            else continue;
            // Stepped growth so a sapling reads as small, a half-grown tree as clearly smaller than the forest.
            var size = 0.22f + 0.78f * ((int)(growth * GrowthStages) / (float)GrowthStages);
            var young = 1f - growth;
            var top = _heights.TileTop(x, y);
            for (var k = 0; k < 2; k++)
            {
                var jx = 0.2f + 0.6f * TerrainHeights.Hash01(x, y, 11 + k);
                var jz = (k == 0 ? 0.15f : 0.55f) + 0.3f * TerrainHeights.Hash01(x, y, 23 + k);
                var s = (0.75f + 0.5f * TerrainHeights.Hash01(x, y, 37 + k)) * size;
                var rot = Mathf.Tau * TerrainHeights.Hash01(x, y, 51 + k);
                var basis = Basis.FromEuler(new Vector3(0, rot, 0)).Scaled(new Vector3(s, s, s));
                var t = new Transform3D(basis, new Vector3(x + jx, top - 0.02f, y + jz));
                var shade = TerrainHeights.Hash01(x, y, 71 + k);
                if (TerrainHeights.Hash01(x, y, 91 + k) < 0.65f)
                {
                    _conT.Add(t);
                    _conC.Add(Palette.Leaf.Lerp(new Color(0.18f, 0.36f, 0.22f), shade).Lerp(Sapling, young * .6f));
                }
                else
                {
                    _broT.Add(t);
                    _broC.Add(new Color(0.36f, 0.52f, 0.22f).Lerp(new Color(0.48f, 0.55f, 0.20f), shade).Lerp(Sapling, young * .6f));
                }
            }
        }
        FillChunk(_chunkConifers, chunk, "Conifers_", ScatterMeshes.Conifer, _conT, _conC);
        FillChunk(_chunkBroadleaf, chunk, "Broadleaf_", ScatterMeshes.Broadleaf, _broT, _broC);
    }

    /// <summary>Creates the chunk's MultiMesh on first use (chunks without trees get no node).</summary>
    private void FillChunk(MultiMeshInstance3D?[] chunks, int k, string name, Mesh mesh, List<Transform3D> transforms, List<Color> colors)
    {
        if (chunks[k] is null)
        {
            if (transforms.Count == 0) return;
            chunks[k] = NewMultiMesh(name + k, mesh, true);
        }
        Fill(chunks[k]!.Multimesh, transforms, colors);
    }

    private static readonly Color Sapling = new(0.55f, 0.78f, 0.32f);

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
        var gold = new Dictionary<string, List<Transform3D>>();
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
            _rockScatter.Add((mmi.Multimesh, t.Count - 1, t[^1]));
            var deposit = map.DepositAt(tile);
            if (deposit != IslandEconomyRTS.Simulation.World.DepositKind.None && map.GetIsland(tile) is { } island)
            {
                var byIsland = deposit == IslandEconomyRTS.Simulation.World.DepositKind.Gold ? gold : ore;
                if (!byIsland.TryGetValue(island.Id, out var positions)) byIsland.Add(island.Id, positions = new());
                positions.Add(new Transform3D(basis, center));
            }
            c.Add(Colors.White.Darkened(0.15f * TerrainHeights.Hash01(x, y, 13)));
        }
        Fill(mmi.Multimesh, t, c);
        var k = new MeshKit();
        k.Cylinder(new Vector3(.15f, .3f, .12f), .15f, .23f, new Color(.89f, .42f, .14f), 5, .07f);
        k.Cylinder(new Vector3(-.1f, .22f, .02f), .12f, .18f, Palette.Copper, 5, .06f);
        AddVeins("Iron_", k.ToMesh(Materials.VertexLit), ore);
        // Gold (DD-044): bright yellow crystals with a pale glint, clearly distinct from the orange iron veins.
        k = new MeshKit();
        k.Cylinder(new Vector3(.14f, .3f, .1f), .13f, .26f, BuildingMeshFactory.Gold, 4, .02f);
        k.Cylinder(new Vector3(-.12f, .24f, -.02f), .1f, .2f, BuildingMeshFactory.Gold.Lightened(.25f), 4, .02f);
        k.Cylinder(new Vector3(.02f, .34f, -.14f), .07f, .16f, new Color(1f, .95f, .7f), 4, .01f);
        AddVeins("Gold_", k.ToMesh(Materials.VertexLit), gold);
    }

    private void AddVeins(string prefix, ArrayMesh mesh, Dictionary<string, List<Transform3D>> byIsland)
    {
        foreach (var (id, positions) in byIsland)
        {
            var veins = NewMultiMesh(prefix + _veins.Count, mesh, false);
            veins.Visible = ExplorationRules.IsExplored(_sim, _driver.LocalPlayerId, id);
            veins.Multimesh.InstanceCount = positions.Count;
            for (var i = 0; i < positions.Count; i++)
            {
                veins.Multimesh.SetInstanceTransform(i, positions[i]);
                _rockScatter.Add((veins.Multimesh, i, positions[i]));
            }
            _veins.Add((id, veins));
        }
    }
}

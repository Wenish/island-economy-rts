using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Trees via MultiMesh: untouched natural forest (grown) plus every tree entry of
/// <see cref="Simulation.State.GameState.Vegetation"/> (DD-011: planted or felled-and-regrowing), scaled from
/// sapling to grown by ReadyTick. One MultiMesh per tree kind and <see cref="TreeChunk"/>² tile chunk (DD-019 WP-4:
/// a full rebuild took ~120 ms per build action on 1000×1000 maps). When the grid version changes
/// (plant/fell/clear/build) or every ~2 s of game time (growth stages), a per-chunk signature over the cleared forest
/// tiles and vegetation entries is recomputed (cost ∝ changes, not map size) and only chunks whose signature changed
/// are rebuilt. Zoomed out, all chunks switch to the simplified crowns. Stones and meadow: <see cref="ScatterRenderer"/>,
/// fields: <see cref="FieldRenderer"/>.</summary>
public sealed partial class NatureRenderer : Node3D
{
    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    /// <summary>Tree chunk edge in tiles.</summary>
    private const int TreeChunk = 64;
    private int _chunksX, _chunksY;
    private bool _far;
    private readonly MultiMeshInstance3D?[][] _chunks = new MultiMeshInstance3D?[NatureMeshes.TreeKinds][];
    private readonly List<(Transform3D At, Color Tint)>[] _batch = new List<(Transform3D, Color)>[NatureMeshes.TreeKinds];
    private int[] _builtSignature = [], _signature = [];
    private int _treeVersion = -1;
    private long _stageCheckTick = long.MinValue;
    private const int GrowthStages = 10;
    private const long StageCheckTicks = 2 * SimConstants.TicksPerSecond;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var map = _sim.Map;
        _chunksX = (map.Width + TreeChunk - 1) / TreeChunk;
        _chunksY = (map.Height + TreeChunk - 1) / TreeChunk;
        var chunks = _chunksX * _chunksY;
        for (var kind = 0; kind < NatureMeshes.TreeKinds; kind++)
        {
            _chunks[kind] = new MultiMeshInstance3D?[chunks];
            _batch[kind] = new List<(Transform3D, Color)>(2048);
        }
        _builtSignature = new int[chunks];
        _signature = new int[chunks];
        UpdateTrees(all: true);
        var scatter = new ScatterRenderer { Name = "Scatter" };
        AddChild(scatter);
        scatter.Initialize(driver, heights);
        var fields = new FieldRenderer { Name = "Fields" };
        AddChild(fields);
        fields.Initialize(driver, heights);
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Nature", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        var far = (GetViewport().GetCamera3D()?.Size ?? 0f) > ArtStyle.FarTreeZoom;
        if (far != _far)
        {
            _far = far;
            for (var kind = 0; kind < NatureMeshes.TreeKinds; kind++)
                foreach (var chunk in _chunks[kind])
                    if (chunk is not null) chunk.Multimesh.Mesh = NatureMeshes.TreeMesh((NatureMeshes.Tree)kind, _far);
        }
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
        foreach (var batch in _batch) batch.Clear();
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
            for (var k = 0; k < 2; k++) AddTree(x, y, k, size, 1f - growth);
        }
        for (var kind = 0; kind < NatureMeshes.TreeKinds; kind++) FillChunk(kind, chunk);
    }

    private void AddTree(int x, int y, int k, float size, float young)
    {
        var px = x + 0.2f + 0.6f * TerrainHeights.Hash01(x, y, 11 + k);
        var pz = y + (k == 0 ? 0.15f : 0.55f) + 0.3f * TerrainHeights.Hash01(x, y, 23 + k);
        var pick = TerrainHeights.Hash01(x, y, 91 + k);
        // Firs grow in loose groups inside the broadleaf forest.
        var firs = ScatterRenderer.Patch(px, pz, 7f, 3);
        var kind = pick < (firs > 0.62f ? 0.55f : 0.06f) ? NatureMeshes.Tree.Conifer
            : pick < 0.62f ? NatureMeshes.Tree.Round : pick < 0.84f ? NatureMeshes.Tree.Wide : NatureMeshes.Tree.Tall;
        var shade = TerrainHeights.Hash01(x, y, 71 + k);
        Color tint;
        if (kind == NatureMeshes.Tree.Conifer) tint = ArtStyle.FirTint.Lerp(ArtStyle.FirTintLight, shade);
        else
        {
            var tints = ArtStyle.TreeTints;
            var autumn = TerrainHeights.Hash01(x, y, 131 + k) < 0.012f;
            tint = autumn ? tints[^1] : tints[(int)(shade * (tints.Length - 1))].Lightened(0.06f * TerrainHeights.Hash01(x, y, 141 + k));
        }
        var s = (0.80f + 0.42f * TerrainHeights.Hash01(x, y, 37 + k)) * size;
        var basis = new Basis(Vector3.Up, Mathf.Tau * TerrainHeights.Hash01(x, y, 51 + k)).Scaled(new Vector3(s, s, s));
        _batch[(int)kind].Add((new Transform3D(basis, new Vector3(px, _heights.HeightAt(px, pz) - 0.02f, pz)), tint.Lerp(ArtStyle.YoungLeaf, young * 0.6f)));
    }

    /// <summary>Creates the chunk's MultiMesh on first use (chunks without trees get no node).</summary>
    private void FillChunk(int kind, int chunk)
    {
        var batch = _batch[kind];
        ref var node = ref _chunks[kind][chunk];
        if (node is null)
        {
            if (batch.Count == 0) return;
            AddChild(node = NewMultiMesh($"{(NatureMeshes.Tree)kind}_{chunk}", NatureMeshes.TreeMesh((NatureMeshes.Tree)kind, _far)));
        }
        Fill(node.Multimesh, batch);
    }

    /// <summary>MultiMesh node with a leaf tint per instance (INSTANCE_CUSTOM in the painted shader).</summary>
    internal static MultiMeshInstance3D NewMultiMesh(string name, Mesh mesh) => new()
    {
        Name = name,
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh },
    };

    internal static void Fill(MultiMesh mm, List<(Transform3D At, Color Tint)> batch)
    {
        mm.InstanceCount = batch.Count;
        for (var i = 0; i < batch.Count; i++)
        {
            mm.SetInstanceTransform(i, batch[i].At);
            mm.SetInstanceCustomData(i, batch[i].Tint);
        }
    }
}

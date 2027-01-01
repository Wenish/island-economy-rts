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
    private const int TreeChunk = 32;
    private int _chunksX, _chunksY;
    private readonly MultiMeshInstance3D?[][] _chunks = new MultiMeshInstance3D?[NatureMeshes.TreeKinds][];
    private readonly List<(Transform3D At, Color Tint)>[] _batch = new List<(Transform3D, Color)>[NatureMeshes.TreeKinds];
    private int[] _builtSignature = [], _signature = [];
    /// <summary>Tiles whose grown trees <see cref="FellingRenderer"/> draws at the moment.</summary>
    private readonly HashSet<int> _lifted = [];
    /// <summary>Place of the two trees of every tile in the MultiMesh of its chunk and kind, so one tile can change alone.</summary>
    private int[] _slots = [];
    private int _treeVersion = -1, _regions;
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
        _slots = new int[map.TileCount * 2];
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
        if (_regions != RegionLook.Version) UpdateTrees(all: true);
        else if (_driver.GridVersion != _treeVersion || Math.Abs(_sim.State.Tick - _stageCheckTick) >= StageCheckTicks)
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
        _regions = RegionLook.Version;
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
            var lifted = growth >= 1f && _lifted.Contains(idx);
            // Stepped growth so a sapling reads as small, a half-grown tree as clearly smaller than the forest.
            var size = 0.22f + 0.78f * ((int)(growth * GrowthStages) / (float)GrowthStages);
            for (var k = 0; k < 2; k++)
            {
                var (kind, at, tint) = TreeAt(x, y, k, size, 1f - growth);
                _slots[idx * 2 + k] = _batch[(int)kind].Count;
                _batch[(int)kind].Add((lifted ? Hidden(at) : at, tint));
            }
        }
        for (var kind = 0; kind < NatureMeshes.TreeKinds; kind++) FillChunk(kind, chunk);
    }

    /// <summary>Place of the first (0) and second (1) tree of a tile.</summary>
    internal static Vector2 Trunk(int x, int y, int k) =>
        new(x + 0.2f + 0.6f * TerrainHeights.Hash01(x, y, 11 + k), y + (k == 0 ? 0.15f : 0.55f) + 0.3f * TerrainHeights.Hash01(x, y, 23 + k));

    /// <summary>Takes the grown trees of a tile out of the forest, or puts them back.</summary>
    internal void Lift(int index, bool lifted)
    {
        if (!(lifted ? _lifted.Add(index) : _lifted.Remove(index))) return;
        // Felled in the meantime: the chunk has its sapling already.
        if (!_sim.Grid.HasGrownTree(index, _sim.State.Tick)) return;
        // Building the chunk again for two trees would be felt when many woodcutters work.
        for (var k = 0; k < 2; k++)
        {
            var (kind, at, _) = TreeAt(index % _sim.Map.Width, index / _sim.Map.Width, k);
            if (_chunks[(int)kind][ChunkOf(index)]?.Multimesh is { } trees && _slots[index * 2 + k] < trees.InstanceCount)
                trees.SetInstanceTransform(_slots[index * 2 + k], lifted ? Hidden(at) : at);
        }
    }

    private static Transform3D Hidden(Transform3D at) => new(Basis.FromScale(Vector3.One * 0.0001f), at.Origin);

    /// <summary>Look of one of the two trees of a tile. <paramref name="young"/>: 1 for a sapling, 0 for a grown tree.</summary>
    internal (NatureMeshes.Tree Kind, Transform3D At, Color Tint) TreeAt(int x, int y, int k, float size = 1f, float young = 0f)
    {
        var (px, pz) = Trunk(x, y, k);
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
        // The region colours the grown crown and its young leaves alike.
        tint = tint.Lerp(ArtStyle.YoungLeaf, young * 0.6f);
        var look = RegionLook.For(_sim.Map);
        tint *= kind == NatureMeshes.Tree.Conifer ? look.Fir(x, y) : look.Crown(x, y);
        var s = (0.80f + 0.42f * TerrainHeights.Hash01(x, y, 37 + k)) * size;
        var basis = new Basis(Vector3.Up, Mathf.Tau * TerrainHeights.Hash01(x, y, 51 + k)).Scaled(new Vector3(s, s, s));
        return (kind, new Transform3D(basis, new Vector3(px, _heights.HeightAt(px, pz) - 0.02f, pz)), tint);
    }

    /// <summary>Creates the chunk's MultiMesh on first use (chunks without trees get no node).</summary>
    private void FillChunk(int kind, int chunk)
    {
        var batch = _batch[kind];
        ref var node = ref _chunks[kind][chunk];
        if (node is null)
        {
            if (batch.Count == 0) return;
            AddChild(node = NewMultiMesh($"{(NatureMeshes.Tree)kind}_{chunk}", NatureMeshes.TreeMesh((NatureMeshes.Tree)kind)));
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

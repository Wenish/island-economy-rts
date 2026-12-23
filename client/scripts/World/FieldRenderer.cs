using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-011 crop fields: one crop stand per field tile whose height and colour follow the growth (green shoots
/// → ripe crop colour, fruits when ripe). The tilled soil is painted by the terrain shader (<see cref="TerrainMaps"/>).
/// One MultiMesh per crop, ripeness and <see cref="FieldChunk"/>² tile chunk. When the grid version changes
/// (plant/harvest/clear) or every ~2 s of game time (growth stages), a per-chunk signature over the field entries is
/// recomputed and only chunks whose signature changed are rebuilt.</summary>
public sealed partial class FieldRenderer : Node3D
{
    private const int GrowthStages = 8;
    private const long StageCheckTicks = 2 * SimConstants.TicksPerSecond;
    /// <summary>Field chunk edge in tiles.</summary>
    private const int FieldChunk = 32;

    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private int _chunksX;
    private readonly Dictionary<(int Chunk, string Crop, bool Ripe), MultiMeshInstance3D> _nodes = new();
    private readonly Dictionary<(string Crop, bool Ripe), List<(Transform3D At, Color Tint)>> _batches = new();
    private int[] _builtSignature = [], _signature = [];
    private List<VegetationState>[] _chunkFields = [];
    private int _version = -1;
    private long _stageCheckTick = long.MinValue;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var map = _sim.Map;
        _chunksX = (map.Width + FieldChunk - 1) / FieldChunk;
        var chunks = _chunksX * ((map.Height + FieldChunk - 1) / FieldChunk);
        _builtSignature = new int[chunks];
        _signature = new int[chunks];
        _chunkFields = new List<VegetationState>[chunks];
        for (var k = 0; k < chunks; k++) _chunkFields[k] = [];
        Update(all: true);
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Fields", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        if (_driver.GridVersion != _version || Math.Abs(_sim.State.Tick - _stageCheckTick) >= StageCheckTicks)
            Update(all: false);
    }

    /// <summary>Leaf colour of the ripe crop; fruits have their own paint in <see cref="NatureMeshes.Crop"/>.</summary>
    private static Color RipeTint(string crop) => (crop switch
    {
        "grain" => ArtStyle.Wheat,
        "sugarcane" => ArtStyle.Cane,
        "tobacco" => ArtStyle.TobaccoLeaf,
        "cotton" => ArtStyle.CottonBush,
        "spices" => ArtStyle.SpiceShrub,
        "grapes" => ArtStyle.Vine,
        "cocoa" => ArtStyle.CocoaLeaf,
        _ => ArtStyle.Leaf,
    }).Color;

    private int GrowthTicks(VegetationState v) =>
        v.Crop is null ? 0 : SimTime.SecondsToTicks(SoilRules.GrowthSeconds(_sim, _sim.Map.Index(v.Tile), v.Crop));

    private int Stage(VegetationState v, long tick) =>
        (int)(NatureRenderer.Growth(v.ReadyTick, tick, GrowthTicks(v)) * GrowthStages);

    /// <summary>Groups the field entries by chunk and hashes everything that decides their look (tile, crop, growth
    /// stage, ripe), then rebuilds every chunk (<paramref name="all"/>) or only chunks whose signature changed.</summary>
    private void Update(bool all)
    {
        _version = _driver.GridVersion;
        _stageCheckTick = _sim.State.Tick;
        var tick = _sim.State.Tick;
        var map = _sim.Map;
        Array.Fill(_signature, 17);
        foreach (var list in _chunkFields) list.Clear();
        foreach (var (idx, v) in _sim.State.Vegetation)
        {
            if (v.Kind != VegetationKind.Field || idx < 0 || idx >= map.TileCount) continue;
            var k = idx / map.Width / FieldChunk * _chunksX + idx % map.Width / FieldChunk;
            _chunkFields[k].Add(v);
            _signature[k] = HashCode.Combine(_signature[k], idx, v.Crop, Stage(v, tick), v.IsReady(tick));
        }
        for (var k = 0; k < _signature.Length; k++)
        {
            if (!all && _signature[k] == _builtSignature[k]) continue;
            _builtSignature[k] = _signature[k];
            RebuildChunk(k, tick);
        }
    }

    private void RebuildChunk(int chunk, long tick)
    {
        foreach (var batch in _batches.Values) batch.Clear();
        foreach (var v in _chunkFields[chunk])
        {
            var p = v.Tile;
            var crop = v.Crop ?? "";
            var ripe = v.IsReady(tick);
            var stage = ripe ? 1f : Stage(v, tick) / (float)GrowthStages;
            var tint = ArtStyle.YoungLeaf.Lerp(RipeTint(crop), ripe ? 1f : stage * 0.75f);
            // Turned by half a turn at random: rows stay aligned with the neighbours, plants do not repeat.
            var basis = new Basis(Vector3.Up, TerrainHeights.Hash01(p.X, p.Y, 17) < 0.5f ? 0f : Mathf.Pi).Scaled(new Vector3(1f, 0.18f + 0.82f * stage, 1f));
            if (!_batches.TryGetValue((crop, ripe), out var batch)) _batches.Add((crop, ripe), batch = new());
            batch.Add((new Transform3D(basis, new Vector3(p.X + 0.5f, _heights.TileTop(p.X, p.Y), p.Y + 0.5f)), tint.Darkened(0.10f * TerrainHeights.Hash01(p.X, p.Y, 53))));
        }
        foreach (var ((crop, ripe), batch) in _batches)
        {
            if (!_nodes.TryGetValue((chunk, crop, ripe), out var node))
            {
                if (batch.Count == 0) continue;
                _nodes.Add((chunk, crop, ripe), node = NatureRenderer.NewMultiMesh($"Crop_{crop}_{ripe}_{chunk}", NatureMeshes.Crop(crop, ripe)));
                AddChild(node);
            }
            NatureRenderer.Fill(node.Multimesh, batch);
        }
    }
}

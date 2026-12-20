using Godot;
using IslandEconomyRTS.Client.Sim;

namespace IslandEconomyRTS.Client.World;

/// <summary>Owns the terrain chunk meshes. Heights never change; only the ground colour of cleared forest tiles
/// (DD-014: a forest tile without a tree looks like grass) does. On a grid version change a cheap per-chunk
/// signature (count + order-independent hash of cleared tiles) is compared and only changed chunks are rebuilt.</summary>
public sealed partial class TerrainRenderer : Node3D
{
    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private readonly MeshKit _kit = new();
    private MeshInstance3D?[] _chunks = [];
    private ulong[] _signature = [], _scratch = [];
    private int _chunksX, _chunksY;
    private int _version = int.MinValue;

    /// <summary>Number of chunk meshes rebuilt after the initial build (diagnostics).</summary>
    public int RebuildCount { get; private set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var map = heights.Map;
        _chunksX = (map.Width + TerrainBuilder.ChunkSize - 1) / TerrainBuilder.ChunkSize;
        _chunksY = (map.Height + TerrainBuilder.ChunkSize - 1) / TerrainBuilder.ChunkSize;
        _chunks = new MeshInstance3D?[_chunksX * _chunksY];
        _signature = new ulong[_chunks.Length];
        _scratch = new ulong[_chunks.Length];
        _version = driver.LayoutVersion;
        ComputeSignatures(_signature);
        for (var i = 0; i < _chunks.Length; i++) BuildChunk(i);
        AddChild(TerrainBuilder.BuildSeabed(map, _kit));
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Terrain", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null || _driver.LayoutVersion == _version) return;
        _version = _driver.LayoutVersion;
        ComputeSignatures(_scratch);
        for (var i = 0; i < _chunks.Length; i++)
        {
            if (_scratch[i] == _signature[i]) continue;
            _signature[i] = _scratch[i];
            BuildChunk(i);
            RebuildCount++;
        }
    }

    private void ComputeSignatures(ulong[] into)
    {
        Array.Clear(into);
        var map = _heights.Map;
        foreach (var idx in _driver.Sim.State.ClearedForestTiles)
        {
            if (idx < 0 || idx >= map.TileCount) continue;
            var (x, y) = (idx % map.Width, idx / map.Width);
            var chunk = y / TerrainBuilder.ChunkSize * _chunksX + x / TerrainBuilder.ChunkSize;
            // Count in the high bits, a mixed tile hash summed (order independent) in the low bits.
            var h = (ulong)(idx + 1) * 0x9E3779B97F4A7C15UL;
            h ^= h >> 29;
            into[chunk] += (1UL << 40) + (h & 0xFF_FFFF_FFFFUL);
        }
    }

    private void BuildChunk(int i)
    {
        var cx0 = i % _chunksX * TerrainBuilder.ChunkSize;
        var cy0 = i / _chunksX * TerrainBuilder.ChunkSize;
        var cleared = _driver.Sim.State.ClearedForestTiles;
        var mesh = TerrainBuilder.BuildChunk(_heights, cx0, cy0, _kit, cleared.Count == 0 ? null : cleared.Contains);
        if (mesh is null)
        {
            _chunks[i]?.QueueFree();
            _chunks[i] = null;
            return;
        }
        if (_chunks[i] is { } existing)
        {
            existing.Mesh = mesh;
            return;
        }
        var node = new MeshInstance3D
        {
            Name = $"Chunk_{cx0}_{cy0}",
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(node);
        _chunks[i] = node;
    }
}

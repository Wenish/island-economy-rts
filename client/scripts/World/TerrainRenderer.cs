using Godot;
using IslandEconomyRTS.Client.Sim;

namespace IslandEconomyRTS.Client.World;

/// <summary>Owns the terrain chunk meshes and the water plane. Shapes never change; what the ground looks like (cleared
/// forest per DD-014, roads, fields, building yards) lives in the <see cref="TerrainMaps"/> textures, which are
/// refreshed when the grid version changes.</summary>
public sealed partial class TerrainRenderer : Node3D
{
    private SimDriver _driver = null!;
    private TerrainMaps _maps = null!;
    private int _version = int.MinValue;

    /// <summary>Number of forest ground updates after the initial build (diagnostics).</summary>
    public int RebuildCount { get; private set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _maps = new TerrainMaps(driver, heights.Field);
        _version = driver.GridVersion;
        var map = heights.Map;
        for (var cy = 0; cy < map.Height; cy += TerrainBuilder.ChunkSize)
        for (var cx = 0; cx < map.Width; cx += TerrainBuilder.ChunkSize)
        {
            if (TerrainBuilder.BuildChunk(heights, cx, cy, _maps.Terrain) is not { } mesh) continue;
            AddChild(new MeshInstance3D { Name = $"Chunk_{cx}_{cy}", Mesh = mesh });
        }
        AddChild(TerrainBuilder.BuildWater(map, _maps.Water));
        if (SpringMeshes.Build(heights) is { } springs) AddChild(new MeshInstance3D { Name = "Springs", Mesh = springs });
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(); Core.FrameProfile.Add("Terrain", t); }

    private void ProcessTimed()
    {
        if (_driver?.Sim is null || _driver.GridVersion == _version) return;
        _version = _driver.GridVersion;
        if (_maps.Update()) RebuildCount++;
    }
}

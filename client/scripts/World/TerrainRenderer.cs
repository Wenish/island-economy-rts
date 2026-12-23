using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Owns the terrain chunk meshes the sea plane and the surface of rivers and lakes. Shapes change only where a dock
/// opens the shore (<see cref="ShoreDocks"/>) or a mine the mountain (<see cref="MountainField.SetSites"/>); what the ground looks like (cleared
/// forest per DD-014, roads, fields, building yards) lives in the <see cref="TerrainMaps"/> textures, which are
/// refreshed when the grid version changes.</summary>
public sealed partial class TerrainRenderer : Node3D
{
    private SimDriver _driver = null!;
    private TerrainMaps _maps = null!;
    private TerrainBuilder _builder = null!;
    private TerrainField _field = null!;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<int, MountainField.Site> _sites = new();
    private readonly Dictionary<(int X, int Y), MeshInstance3D> _chunks = new();
    private readonly Dictionary<int, byte> _docks = new();
    private readonly HashSet<int> _pads = new(), _mills = new();
    private int _version = int.MinValue;
    private float _grid;
    private const float GridFadeSeconds = 0.15f;

    /// <summary>Number of forest ground updates after the initial build (diagnostics).</summary>
    public int RebuildCount { get; private set; }

    /// <summary>True while a build tool is active (set by the game root).</summary>
    public Func<bool>? Building { get; set; }

    /// <summary>DD-088: the painted tile grid shows while building, or always if the player wants that.</summary>
    public bool GridWanted => Core.AppSettings.AlwaysShowGrid || Core.LaunchOptions.Grid || Building?.Invoke() == true;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _field = heights.Field;
        _heights = heights;
        var map = heights.Map;
        ShoreDocks.Collect(driver, map, _docks, _pads, _mills);
        _field.SetDocks(_docks, _pads, _mills);
        heights.SetMountainSites(CollectSites());
        _maps = new TerrainMaps(driver, _field);
        _version = driver.GridVersion;
        _builder = new TerrainBuilder(heights);
        Show(_builder.All());
        AddChild(TerrainBuilder.BuildWater(map, _maps.Water));
        if (TerrainBuilder.BuildInlandWater(heights, _maps.InlandWater) is { } inland) AddChild(inland);
        if (SpringMeshes.Build(heights) is { } springs) AddChild(new MeshInstance3D { Name = "Springs", Mesh = springs });
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); FadeGrid((float)delta); ProcessTimed(); Core.FrameProfile.Add("Terrain", t); }

    private void FadeGrid(float delta)
    {
        var target = GridWanted ? 1f : 0f;
        if (_maps is null || _grid == target) return;
        _grid = Mathf.MoveToward(_grid, target, delta / GridFadeSeconds);
        _maps.Terrain.SetShaderParameter("grid_shown", _grid);
    }

    private void ProcessTimed()
    {
        if (_driver?.Sim is null) return;
        _maps.UpdateOre();
        if (_driver.GridVersion == _version) return;
        _version = _driver.GridVersion;
        if (_maps.Update()) RebuildCount++;
        ShoreDocks.Collect(_driver, _field.Map, _docks, _pads, _mills);
        var changed = _field.SetDocks(_docks, _pads, _mills);
        if (changed.Count > 0) _maps.UpdateDocks(changed);
        changed.AddRange(_heights.SetMountainSites(CollectSites()));
        if (changed.Count == 0) return;
        Show(_builder.Around(changed));
    }

    /// <summary>Tiles of all mines and quarries: the mountain opens for them.</summary>
    private Dictionary<int, MountainField.Site> CollectSites()
    {
        _sites.Clear();
        foreach (var b in _driver.Sim.State.Buildings.Values)
        {
            if (_driver.Sim.Content.FindBuilding(b.DefId) is not { IsMountainSite: true } def) continue;
            var (cx, cy) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
            foreach (var t in Footprint.Tiles(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation))
                if (_heights.SolidRock(t.X, t.Y)) _sites[_field.Map.Index(t)] = new MountainField.Site(new Vector2((float)cx, (float)cy), Footprint.NormalizeRotation(b.Rotation), def.QuarrySlots > 0);
        }
        return _sites;
    }

    private void Show(List<TerrainBuilder.ChunkShape> shapes)
    {
        foreach (var shape in shapes)
        {
            if (!_chunks.TryGetValue((shape.X, shape.Y), out var chunk))
            {
                _chunks[(shape.X, shape.Y)] = chunk = new MeshInstance3D { Name = $"Chunk_{shape.X}_{shape.Y}" };
                AddChild(chunk);
            }
            chunk.Mesh = TerrainBuilder.ToMesh(shape, _maps.Terrain);
        }
    }
}

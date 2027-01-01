using Godot;
using IslandEconomyRTS.Client.Core;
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
    private readonly HashSet<int> _pads = new(), _mills = new(), _bridges = new();
    private int _version = int.MinValue, _layout = int.MinValue;
    private Task<List<TerrainBuilder.ChunkShape>>? _shaping;
    private readonly List<MeshInstance3D> _mountains = new();
    private (int Number, MountainModel.Shape Shape)[] _reshaped = [];
    private float _grid;
    private const float GridFadeSeconds = 0.15f;

    /// <summary>Number of forest ground updates after the initial build (diagnostics).</summary>
    public int RebuildCount { get; private set; }

    /// <summary>True while a build tool is active (set by the game root).</summary>
    public Func<bool>? Building { get; set; }

    /// <summary>DD-088: the painted tile grid shows while building, or always if the player wants that.</summary>
    public bool GridWanted => !HideGrid && (Core.AppSettings.AlwaysShowGrid || Core.LaunchOptions.Grid || Building?.Invoke() == true);

    /// <summary>DD-131: no grid at all while the UI is hidden.</summary>
    public bool HideGrid { get; set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _field = heights.Field;
        _heights = heights;
        var map = heights.Map;
        ShoreDocks.Collect(driver, map, _docks, _pads, _mills);
        _field.SetDocks(_docks, _pads, _mills);
        heights.SetMountainSites(CollectSites());
        heights.SetBridges(CollectBridges());
        _maps = new TerrainMaps(driver, _field);
        (_version, _layout) = (driver.GridVersion, driver.LayoutVersion);
        _builder = new TerrainBuilder(heights);
        var started = ClientProfile.Now();
        Show(_builder.All());
        ClientProfile.Add("terrain shape (all chunks)", started);
        started = ClientProfile.Now();
        var models = heights.Mountains.Models;
        var mountains = new MountainModel.Shape[models.Count];
        Parallel.For(0, models.Count, i => mountains[i] = models[i].Build());
        for (var i = 0; i < mountains.Length; i++)
        {
            var node = new MeshInstance3D { Name = $"Mountain_{_mountains.Count}", Mesh = MountainModel.ToMesh(mountains[i], models[i].InSea ? _maps.SeaRock : _maps.Mountain) };
            _mountains.Add(node);
            AddChild(node);
        }
        ClientProfile.Add("mountains", started);
        AddChild(_sea = TerrainBuilder.BuildWater(map, _maps.Water));
        if (TerrainBuilder.BuildInlandWater(heights, _maps.InlandWater) is { } inland) AddChild(inland);
        var (falling, rocks, falls) = WaterfallMeshes.Build(heights, _maps.Waterfall);
        if (rocks is not null) AddChild(new MeshInstance3D { Name = "WaterfallRocks", Mesh = rocks });
        if (falling is null) return;
        AddChild(new MeshInstance3D { Name = "Waterfalls", Mesh = falling, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var mist = new WaterfallMist { Name = "WaterfallMist" };
        AddChild(mist);
        mist.Initialize(heights, falls);
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); FadeGrid((float)delta); ProcessTimed(); Core.FrameProfile.Add("Terrain", t); }

    private MeshInstance3D _sea = null!;
    private MeshInstance3D? _seaBed;

    /// <summary>Photo mode (DD-170): the sea reaches to the horizon. Below it lies a dark floor, because the transparent sea is not in the depth
    /// buffer and depth of field would take it for the far distance.</summary>
    public void ShowHorizon(bool on)
    {
        const float wide = 16000f;
        var size = ((PlaneMesh)_sea.Mesh).Size;
        _sea.Scale = on ? new Vector3(wide / size.X, 1f, wide / size.Y) : Vector3.One;
        if (on && _seaBed is null)
        {
            _seaBed = new MeshInstance3D
            {
                Name = "SeaBed", Mesh = new PlaneMesh { Size = new Vector2(wide, wide) }, Position = _sea.Position + Vector3.Down * 1.1f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D { AlbedoColor = ArtStyle.WaterMid, Roughness = 1f, MetallicSpecular = 0f },
            };
            AddChild(_seaBed);
        }
        if (_seaBed is not null) _seaBed.Visible = on;
    }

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
        if (_driver.GridVersion != _version)
        {
            _version = _driver.GridVersion;
            var started = ClientProfile.Now();
            if (_maps.Update()) RebuildCount++;
            ClientProfile.Add("terrain maps", started);
        }
        UpdateShape();
    }

    /// <summary>Docks and mines change the ground. The new shapes are computed in the background (up to 60 ms), which only reads the
    /// heights, so the next change waits until they are shown.</summary>
    private void UpdateShape()
    {
        if (_shaping is not null)
        {
            if (!_shaping.IsCompleted) return;
            var shapes = _shaping.GetAwaiter().GetResult();
            _shaping = null;
            var shown = ClientProfile.Now();
            Show(shapes);
            foreach (var (number, shape) in _reshaped) _mountains[number].Mesh = MountainModel.ToMesh(shape, _maps.Mountain);
            _reshaped = [];
            ClientProfile.Add("terrain shape (changed chunks)", shown);
        }
        if (_driver.LayoutVersion == _layout) return;
        _layout = _driver.LayoutVersion;
        var started = ClientProfile.Now();
        ShoreDocks.Collect(_driver, _field.Map, _docks, _pads, _mills);
        var changed = _field.SetDocks(_docks, _pads, _mills);
        if (changed.Count > 0) _maps.UpdateDocks(changed);
        var opened = _heights.SetMountainSites(CollectSites());
        changed.AddRange(opened);
        var mountains = opened.Select(_heights.Mountains.ModelAt).Distinct().ToArray();
        changed.AddRange(_heights.SetBridges(CollectBridges()));
        ClientProfile.Add("terrain sites", started);
        if (changed.Count > 0) _shaping = Task.Run(() =>
        {
            _reshaped = Array.ConvertAll(mountains, n => (n, _heights.Mountains.Models[n].Build()));
            return _builder.Around(changed);
        });
    }

    /// <summary>Tiles of all bridges: their ends keep the land at island level (DD-096).</summary>
    private HashSet<int> CollectBridges()
    {
        _bridges.Clear();
        foreach (var road in _driver.Sim.State.Roads.Values)
            if (RoadTypes.IsBridge(road.Kind)) _bridges.Add(_field.Map.Index(road.Tile));
        return _bridges;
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

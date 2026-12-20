using Godot;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-011 crop fields: one tilled-soil patch per field tile plus a 3×3 grid of crop tufts whose height
/// and colour follow the growth (green shoots → ripe crop colour). Two MultiMeshes per <see cref="FieldChunk"/>²
/// tile chunk. When the grid version changes (plant/harvest/clear) or every ~2 s of game time (growth stages), a
/// per-chunk signature over the field entries is recomputed and only chunks whose signature changed are rebuilt.</summary>
public sealed partial class FieldRenderer : Node3D
{
    private const int GrowthStages = 8;
    private const long StageCheckTicks = 2 * SimConstants.TicksPerSecond;
    private const int TuftsPerSide = 3;
    /// <summary>Field chunk edge in tiles.</summary>
    private const int FieldChunk = 64;

    private SimDriver _driver = null!;
    private GameSimulation _sim => _driver.Sim;
    private TerrainHeights _heights = null!;
    private Mesh _soilMesh = null!, _tuftMesh = null!;
    private int _chunksX;
    private MultiMeshInstance3D?[] _soil = [], _tufts = [];
    private int[] _builtSignature = [], _signature = [];
    private List<VegetationState>[] _chunkFields = [];
    private int _version = -1;
    private long _stageCheckTick = long.MinValue;
    private readonly List<Transform3D> _soilT = new(256), _tuftT = new(2048);
    private readonly List<Color> _soilC = new(256), _tuftC = new(2048);

    private static readonly Color Shoot = new(0.42f, 0.70f, 0.26f);
    private static readonly Color Soil = new(0.42f, 0.29f, 0.18f);

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        _soilMesh = BuildSoilMesh();
        _tuftMesh = BuildTuftMesh();
        var map = _sim.Map;
        _chunksX = (map.Width + FieldChunk - 1) / FieldChunk;
        var chunks = _chunksX * ((map.Height + FieldChunk - 1) / FieldChunk);
        _soil = new MultiMeshInstance3D?[chunks];
        _tufts = new MultiMeshInstance3D?[chunks];
        _builtSignature = new int[chunks];
        _signature = new int[chunks];
        _chunkFields = new List<VegetationState>[chunks];
        for (var k = 0; k < chunks; k++) _chunkFields[k] = [];
        Update(all: true);
    }

    private MultiMeshInstance3D NewMultiMesh(string name, Mesh mesh)
    {
        var mmi = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh },
        };
        AddChild(mmi);
        return mmi;
    }

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Fields", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        if (_driver.GridVersion != _version || Math.Abs(_sim.State.Tick - _stageCheckTick) >= StageCheckTicks)
            Update(all: false);
    }

    /// <summary>Ripe colour and height factor of a crop; data-free mapping with a neutral fallback.</summary>
    internal static (Color Ripe, float Height) CropLook(string? crop) => crop switch
    {
        "grain" => (new Color(0.90f, 0.74f, 0.30f), 1f),
        "sugarcane" => (new Color(0.62f, 0.80f, 0.36f), 1.9f),
        "tobacco" => (new Color(0.55f, 0.62f, 0.25f), 1.2f),
        "cotton" => (new Color(0.94f, 0.93f, 0.88f), 1.1f),
        "spices" => (new Color(0.70f, 0.30f, 0.18f), 1.4f),
        "grapes" => (new Color(0.40f, 0.22f, 0.45f), 1.5f),
        "cocoa" => (new Color(0.78f, 0.50f, 0.20f), 2.2f),
        _ => (new Color(0.80f, 0.70f, 0.40f), 1.2f),
    };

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
        _soilT.Clear(); _soilC.Clear(); _tuftT.Clear(); _tuftC.Clear();
        foreach (var v in _chunkFields[chunk])
        {
            var p = v.Tile;
            var top = _heights.TileTop(p.X, p.Y);
            var rotate = TerrainHeights.Hash01(p.X, p.Y, 17) < 0.5f; // furrow direction varies per tile
            var soilBasis = rotate ? new Basis(Vector3.Up, Mathf.Pi / 2f) : Basis.Identity;
            _soilT.Add(new Transform3D(soilBasis, new Vector3(p.X + 0.5f, top + 0.015f, p.Y + 0.5f)));
            _soilC.Add(Soil.Darkened(0.1f * TerrainHeights.Hash01(p.X, p.Y, 29)));

            var stage = Stage(v, tick) / (float)GrowthStages;
            var ripe = v.IsReady(tick);
            var (ripeColor, height) = CropLook(v.Crop);
            var color = ripe ? ripeColor : Shoot.Lerp(ripeColor, stage * 0.5f);
            var sy = height * (0.15f + 0.85f * stage);
            for (var j = 0; j < TuftsPerSide; j++)
            for (var i = 0; i < TuftsPerSide; i++)
            {
                var jx = (TerrainHeights.Hash01(p.X * 3 + i, p.Y * 3 + j, 41) - 0.5f) * 0.08f;
                var jz = (TerrainHeights.Hash01(p.X * 3 + i, p.Y * 3 + j, 43) - 0.5f) * 0.08f;
                var x = p.X + (i + 0.5f) / TuftsPerSide + jx;
                var z = p.Y + (j + 0.5f) / TuftsPerSide + jz;
                var rot = Mathf.Tau * TerrainHeights.Hash01(p.X * 3 + i, p.Y * 3 + j, 47);
                var basis = Basis.FromEuler(new Vector3(0, rot, 0)).Scaled(new Vector3(1, sy, 1));
                _tuftT.Add(new Transform3D(basis, new Vector3(x, top + 0.02f, z)));
                _tuftC.Add(color.Darkened(0.12f * TerrainHeights.Hash01(p.X * 3 + i, p.Y * 3 + j, 53)));
            }
        }
        FillChunk(_soil, chunk, "FieldSoil_", _soilMesh, _soilT, _soilC, shadows: false);
        FillChunk(_tufts, chunk, "FieldCrops_", _tuftMesh, _tuftT, _tuftC, shadows: true);
    }

    /// <summary>Creates the chunk's MultiMesh on first use (chunks without fields get no node).</summary>
    private void FillChunk(MultiMeshInstance3D?[] chunks, int k, string name, Mesh mesh, List<Transform3D> transforms,
        List<Color> colors, bool shadows)
    {
        if (chunks[k] is null)
        {
            if (transforms.Count == 0) return;
            chunks[k] = NewMultiMesh(name + k, mesh);
            if (!shadows) chunks[k]!.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        Fill(chunks[k]!.Multimesh, transforms, colors);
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

    /// <summary>Unit tilled patch (top at y = 0) with three raised furrow ridges along X; white = instance tint.</summary>
    private static ArrayMesh BuildSoilMesh()
    {
        var k = new MeshKit();
        k.Box(new Vector3(0, -0.08f, 0), new Vector3(0.94f, 0.08f, 0.94f), Colors.White.Darkened(0.15f), Colors.White);
        for (var r = 0; r < 3; r++)
            k.Box(new Vector3(0, 0, -0.3f + 0.3f * r), new Vector3(0.88f, 0.035f, 0.1f), Colors.White.Darkened(0.25f));
        return k.ToMesh(Materials.VertexLit);
    }

    /// <summary>Crop tuft of unit height (scaled per instance): a few thin blades; white = instance tint.</summary>
    private static ArrayMesh BuildTuftMesh()
    {
        var k = new MeshKit();
        k.Cylinder(new Vector3(0, 0, 0), 0.05f, 0.30f, Colors.White, 5, 0.01f);
        k.Cylinder(new Vector3(0.06f, 0, 0.03f), 0.04f, 0.24f, Colors.White.Darkened(0.08f), 5, 0.01f);
        k.Cylinder(new Vector3(-0.05f, 0, 0.04f), 0.04f, 0.26f, Colors.White.Darkened(0.04f), 5, 0.01f);
        k.Cylinder(new Vector3(0.01f, 0, -0.06f), 0.04f, 0.22f, Colors.White.Darkened(0.1f), 5, 0.01f);
        return k.ToMesh(Materials.VertexLit);
    }
}

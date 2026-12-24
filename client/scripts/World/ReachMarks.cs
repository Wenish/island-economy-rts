using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-099: marks the houses a service building serves (green tint and a thin line on the ground) while it is placed or selected.
/// Houses in reach that it does not serve yet, because the road between them is missing, are amber. The fire station
/// marks every building it protects. Which buildings count comes from <see cref="ServiceReach"/>.</summary>
public sealed partial class ReachMarks : Node3D
{
    private static readonly Color Served = new(0.25f, 0.95f, 0.32f);
    private static readonly Color NoRoad = new(UiTokens.Warning, 1f);
    private const float TintAlpha = 0.45f, SiteAlpha = 0.35f, FrameAlpha = 0.7f, FrameWidth = 0.05f, Margin = 0.03f;
    private static StandardMaterial3D? _servedTint, _noRoadTint;

    private TerrainHeights _heights = null!;
    private MeshInstance3D _frames = null!;
    private readonly List<MeshInstance3D> _tints = [];
    private readonly List<ReachedBuilding> _reached = [];

    /// <summary>Buildings marked green and amber.</summary>
    public int ServedCount { get; private set; }
    public int NoRoadCount { get; private set; }

    public void Initialize(TerrainHeights heights)
    {
        _heights = heights;
        _frames = new MeshInstance3D { Name = "Frames", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_frames);
    }

    /// <summary>Marks what <paramref name="service"/> reaches. Without <paramref name="works"/> (paused, no road to the
    /// Trading Post) nothing is served, so all of it is amber.</summary>
    public void Show(GameSimulation sim, BuildingState service, bool works)
    {
        var def = sim.Content.GetBuilding(service.DefId);
        ServiceReach.Collect(sim, def, service, _reached);
        ServedCount = NoRoadCount = 0;
        var kit = new MeshKit();
        var tints = 0;
        foreach (var r in _reached)
        {
            var served = works && r.SharesRoad;
            if (served) ServedCount++;
            else NoRoadCount++;
            var b = sim.State.Buildings[r.BuildingId];
            var target = sim.Content.GetBuilding(b.DefId);
            var (w, h) = Footprint.RotatedSize(target.Footprint.Width, target.Footprint.Height, b.Rotation);
            // A building site has no finished model to tint, its ground is filled instead.
            var site = b.Construction != ConstructionState.Completed;
            Frame(kit, b.Origin.X, b.Origin.Y, w, h, served ? Served : NoRoad, site);
            if (site) continue;
            var visual = BuildingMeshFactory.VisualIdFor(target);
            var tint = Tint(tints++);
            tint.Mesh = BuildingMeshFactory.Get(visual, target.Footprint.Width, target.Footprint.Height, BuildingMeshFactory.VariantAt(visual, b.Origin.X, b.Origin.Y));
            tint.Transform = BuildingRenderer.BuildingTransform(_heights, target, b.Origin, b.Rotation);
            tint.MaterialOverride = served ? _servedTint ??= TintMaterial(Served) : _noRoadTint ??= TintMaterial(NoRoad);
            tint.Visible = true;
        }
        for (var i = tints; i < _tints.Count; i++) _tints[i].Visible = false;
        _frames.Mesh = _reached.Count > 0 ? kit.ToMesh(Materials.Overlay) : null;
    }

    public void Clear()
    {
        if (ServedCount + NoRoadCount == 0) return;
        ServedCount = NoRoadCount = 0;
        _frames.Mesh = null;
        foreach (var t in _tints) t.Visible = false;
    }

    private MeshInstance3D Tint(int index)
    {
        if (index < _tints.Count) return _tints[index];
        var node = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(node);
        _tints.Add(node);
        return node;
    }

    /// <summary>Colour laid over the model of the house, a little larger so it does not flicker with it.</summary>
    private static StandardMaterial3D TintMaterial(Color color) => Materials.Readable(new()
    {
        AlbedoColor = new Color(color, TintAlpha),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
        Roughness = 1f,
        Grow = true,
        GrowAmount = 0.015f,
        RenderPriority = Materials.SeaMarkPriority, // above the fog
    });

    private void Frame(MeshKit kit, int x, int z, int w, int h, Color color, bool fill)
    {
        var y = _heights.FootprintBase(x, z, w, h) + 0.07f;
        float x0 = x - Margin, z0 = z - Margin, x1 = x + w + Margin, z1 = z + h + Margin;
        const float t = FrameWidth;
        void Quad(float ax, float az, float bx, float bz, float alpha) =>
            kit.QuadFacing(new Vector3(ax, y, az), new Vector3(bx, y, az), new Vector3(bx, y, bz), new Vector3(ax, y, bz), new Color(color, alpha), Vector3.Up);
        Quad(x0, z0, x1, z0 + t, FrameAlpha);
        Quad(x0, z1 - t, x1, z1, FrameAlpha);
        Quad(x0, z0 + t, x0 + t, z1 - t, FrameAlpha);
        Quad(x1 - t, z0 + t, x1, z1 - t, FrameAlpha);
        if (fill) Quad(x0 + t, z0 + t, x1 - t, z1 - t, SiteAlpha);
    }
}

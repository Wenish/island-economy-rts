using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Smoke over chimneys, forges and fires: one MultiMesh of puffs that the smoke shader moves, so a town costs one
/// draw call and no per-frame work. Residences always smoke, workshops only while they produce, burning buildings and
/// fresh ruins send up dark smoke. The list is refreshed twice a second.</summary>
public sealed partial class SmokeRenderer : Node3D
{
    private const int Puffs = 5;
    /// <summary>Beyond this camera zoom smoke is too small to see.</summary>
    private const float MaxZoom = 60f;

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private MultiMeshInstance3D _node = null!;
    private readonly List<(Transform3D, Color)> _puffs = new(256);
    private double _wait;
    private int _signature = -1;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var k = new MeshKit();
        k.Lump(Vector3.Zero, new Vector3(0.135f, 0.115f, 0.135f), Colors.White, 1, 0.10f, 4);
        _node = NatureRenderer.NewMultiMesh("Smoke", k.ToMesh(Materials.Smoke));
        _node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        // The shader moves the puffs away from their instance position.
        _node.ExtraCullMargin = 2f;
        AddChild(_node);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var t = FrameProfile.Now();
        _node.Visible = (GetViewport().GetCamera3D()?.Size ?? 0f) < MaxZoom;
        _wait -= delta;
        if (_node.Visible && _wait <= 0)
        {
            _wait = 0.5;
            Refresh();
        }
        FrameProfile.Add("Smoke", t);
    }

    private static bool Smokes(Simulation.Content.BuildingDefinition def, BuildingState b) =>
        b.Construction == ConstructionState.Completed && (def.Recipe is null || b.Status == ProductionStatus.Producing);

    private void Refresh()
    {
        var sim = _driver.Sim;
        var signature = new HashCode();
        signature.Add(_driver.LayoutVersion);
        _puffs.Clear();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var fire = Simulation.Systems.FireRules.IsBurning(b);
            if (!fire && (b.IsRuin || !Smokes(def, b))) continue;
            var visual = BuildingMeshFactory.VisualIdFor(def);
            var (w, h) = (def.Footprint.Width, def.Footprint.Height);
            var points = fire ? [new Vector3(0, 0.9f, 0), new Vector3(w * 0.25f, 0.7f, -h * 0.2f)] : BuildingMeshFactory.SmokeOf(BuildingMeshFactory.Get(visual, w, h, BuildingMeshFactory.VariantAt(visual, b.Origin.X, b.Origin.Y)));
            if (points.Count == 0) continue;
            signature.Add(b.Id);
            signature.Add(fire);
            var transform = BuildingRenderer.FootprintTransform(_heights, b.Origin, w, h, b.Rotation);
            for (var i = 0; i < points.Count; i++)
            {
                // Two of three house chimneys are lit, so a street does not look like a factory.
                if (!fire && def.Recipe is null && TerrainHeights.Hash01(b.Id, i, 5) > 0.66f) continue;
                var offset = TerrainHeights.Hash01(b.Id, i, 6);
                var size = fire ? 2.4f : def.Recipe is null ? 0.85f : 1.15f;
                for (var p = 0; p < Puffs; p++)
                    _puffs.Add((new Transform3D(Basis.Identity, transform * points[i]), new Color(offset + p / (float)Puffs, size * (0.85f + 0.3f * TerrainHeights.Hash01(b.Id, p, 7)), fire ? 1f : def.Recipe is null ? 0.05f : 0.25f, 0f)));
            }
        }
        var now = signature.ToHashCode();
        if (now == _signature) return;
        _signature = now;
        NatureRenderer.Fill(_node.Multimesh, _puffs);
    }
}

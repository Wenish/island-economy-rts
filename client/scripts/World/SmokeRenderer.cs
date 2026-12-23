using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Smoke over chimneys, forges and fires: puffs that the smoke shader moves, one MultiMesh per part of the map, so a
/// town costs a few draw calls and no per-frame work. Residences always smoke, workshops only while they produce, burning buildings and
/// fresh ruins send up dark smoke. Amount and shade follow the <see cref="SmokeKind"/> of the source, the seed gives every
/// chimney its own rhythm in the shader. What is in view is
/// refreshed twice a second. Zooming out, one chimney after the other stops (<see cref="ViewDetail.Smoke"/>).</summary>
public sealed partial class SmokeRenderer : Node3D
{
    /// <summary>Puffs and size are ranges: every building has its own value in between. Density (0..1) is opacity, dark
    /// underside and how steadily it smokes.</summary>
    private readonly record struct Look(int MinPuffs, int MaxPuffs, float MinSize, float MaxSize, float Density, Color Shade);

    private readonly record struct Puff(Vector3 At, Color Shade, Color Data);

    private static readonly Look Fire = new(5, 5, 2.4f, 2.4f, 1f, ArtStyle.SmokeFire);

    private static Look LookOf(SmokeKind kind) => kind switch
    {
        SmokeKind.SmallHearth => new(4, 4, 0.62f, 0.74f, 0.05f, ArtStyle.SmokeHearth),
        SmokeKind.WoodFire => new(4, 5, 0.68f, 0.84f, 0.10f, ArtStyle.SmokeWood),
        SmokeKind.Steam => new(4, 4, 0.70f, 0.85f, 0f, ArtStyle.SmokeSteam),
        SmokeKind.Boiler => new(6, 6, 1.10f, 1.28f, 0.10f, ArtStyle.SmokeBoiler),
        SmokeKind.Oven => new(6, 6, 1.12f, 1.30f, 0.15f, ArtStyle.SmokeOven),
        SmokeKind.Smokehouse => new(6, 6, 1.06f, 1.22f, 0.25f, ArtStyle.SmokeMeat),
        SmokeKind.Tobacco => new(4, 4, 0.72f, 0.86f, 0.10f, ArtStyle.SmokeTobacco),
        SmokeKind.Forge => new(6, 6, 1.20f, 1.38f, 0.40f, ArtStyle.SmokeCoal),
        SmokeKind.Vent => new(3, 3, 0.75f, 0.90f, 0.40f, ArtStyle.SmokeCoal),
        SmokeKind.Furnace => new(8, 8, 1.80f, 2.00f, 0.65f, ArtStyle.SmokeSoot),
        SmokeKind.Tar => new(3, 3, 0.55f, 0.65f, 0.70f, ArtStyle.SmokeTar),
        _ => new(4, 5, 0.80f, 1.00f, 0.05f, ArtStyle.SmokeHearth),
    };

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private const int Chunk = 32;
    private InstanceChunks _chunks = null!;
    private readonly List<Puff> _puffs = new(256);
    /// <summary>Burning and smoking buildings per chunk, and a hash of them.</summary>
    private readonly Dictionary<int, (List<(BuildingState Building, bool Fire)> Sources, int Signature)> _sources = new();
    private readonly Dictionary<int, int> _built = new();
    private double _wait;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        _heights = heights;
        var k = new MeshKit();
        k.Lump(Vector3.Zero, new Vector3(0.135f, 0.115f, 0.135f), Colors.White, 1, 0.10f, 4);
        _chunks = new InstanceChunks(this, "Smoke", k.ToMesh(Materials.Smoke), driver.Sim.Map.Width, Chunk, node =>
        {
            node.Multimesh.UseColors = true;
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            // The shader moves the puffs away from their instance position.
            node.ExtraCullMargin = 3f;
        });
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var t = FrameProfile.Now();
        ViewDetail.Update(this);
        Visible = !ViewDetail.Smoke.Gone;
        _wait -= delta;
        if (Visible && _wait <= 0)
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
        foreach (var chunk in _sources.Keys)
        {
            var (list, _) = _sources[chunk];
            list.Clear();
            _sources[chunk] = (list, 0);
        }
        foreach (var b in sim.State.Buildings.Values)
        {
            if (!ViewDetail.Sees(b.Origin.X, b.Origin.Y, 2f * Chunk + 4f) || sim.Content.FindBuilding(b.DefId) is not { } def) continue;
            var fire = Simulation.Systems.FireRules.IsBurning(b);
            if (!fire && (b.IsRuin || !Smokes(def, b))) continue;
            var chunk = _chunks.ChunkOf(b.Origin.X, b.Origin.Y);
            if (!_sources.TryGetValue(chunk, out var at)) at = (new(), 0);
            at.Sources.Add((b, fire));
            _sources[chunk] = (at.Sources, HashCode.Combine(at.Signature, b.Id, fire, b.DefId, b.Rotation));
        }
        foreach (var (chunk, (sources, signature)) in _sources)
        {
            // Chunks out of view are not complete; they are looked at again when they come into view.
            if (_built.GetValueOrDefault(chunk) == signature || !_chunks.Sees(chunk)) continue;
            _built[chunk] = signature;
            _puffs.Clear();
            foreach (var (b, fire) in sources) AddBuilding(b, fire);
            if (_chunks.Resize(chunk, _puffs.Count) is not { } mm) continue;
            for (var i = 0; i < _puffs.Count; i++)
            {
                mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, _puffs[i].At));
                mm.SetInstanceColor(i, _puffs[i].Shade);
                mm.SetInstanceCustomData(i, _puffs[i].Data);
            }
        }
    }

    private void AddBuilding(BuildingState b, bool fire)
    {
        var def = _driver.Sim.Content.GetBuilding(b.DefId);
        var visual = BuildingMeshFactory.VisualIdFor(def);
        var (w, h) = (def.Footprint.Width, def.Footprint.Height);
        var mesh = BuildingMeshFactory.Get(visual, w, h, BuildingMeshFactory.VariantAt(visual, b.Origin.X, b.Origin.Y));
        var transform = BuildingRenderer.BuildingTransform(_heights, def, b.Origin, b.Rotation);
        if (fire)
        {
            var seats = EffectMeshes.FireSmoke(mesh, w, h);
            for (var i = 0; i < seats.Count; i++) AddSource(b.Id, i, transform * seats[i], Fire);
            return;
        }
        var sources = BuildingMeshFactory.SmokeOf(mesh);
        for (var i = 0; i < sources.Count; i++)
        {
            var (at, kind) = sources[i];
            // Two of three house fires are lit, so a street does not look like a factory.
            if (def.Recipe is null && kind is (SmokeKind.Hearth or SmokeKind.WoodFire) && TerrainHeights.Hash01(b.Id, i, 5) > 0.66f) continue;
            AddSource(b.Id, i, transform * at, LookOf(kind));
        }
    }

    private void AddSource(int id, int source, Vector3 at, in Look look)
    {
        float Random(int salt) => TerrainHeights.Hash01(id, source, salt);
        var puffs = look.MinPuffs + (int)(Random(8) * (look.MaxPuffs - look.MinPuffs + 1));
        var size = Mathf.Lerp(look.MinSize, look.MaxSize, Random(9));
        var tone = 0.96f + 0.08f * Random(10);
        var shade = new Color(look.Shade.R * tone, look.Shade.G * tone, look.Shade.B * tone).SrgbToLinear();
        var (start, seed) = (Random(6), Random(11));
        for (var p = 0; p < puffs; p++)
        {
            // Uneven gaps: no regular beat.
            var phase = start + (p + 0.5f * TerrainHeights.Hash01(id, source * 16 + p, 7)) / puffs;
            _puffs.Add(new Puff(at, shade, new Color(phase % 1f, size, look.Density, seed)));
        }
    }
}

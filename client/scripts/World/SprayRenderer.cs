using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-129: jets of water from the fire carts onto burning houses. One MultiMesh for all drops, the shader moves them along
/// the arc. The carts add their jet in every frame with the time they have worked, so it follows the game speed, stands still
/// while paused and is right after loading.</summary>
public sealed partial class SprayRenderer : Node3D
{
    private const int MaxJets = 24, Drops = 30;
    /// <summary>Seconds of a drop from the nozzle until its splash is gone.</summary>
    private const float Life = 0.75f;

    private MultiMesh _mesh = null!;
    private int _drops;

    /// <summary>Jets drawn since the start (scenario test).</summary>
    internal int Count { get; private set; }

    public void Initialize(TerrainHeights heights)
    {
        var k = new MeshKit();
        k.Lump(Vector3.Zero, Vector3.One * 0.027f, Colors.White, 1, 0f);
        var node = NatureRenderer.NewMultiMesh("Drops", k.ToMesh(Materials.Spray));
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        node.CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(heights.Width, 14, heights.Height));
        _mesh = node.Multimesh;
        _mesh.InstanceCount = MaxJets * Drops;
        _mesh.VisibleInstanceCount = 0;
        AddChild(node);
    }

    /// <summary>A jet in this frame, <paramref name="seconds"/> after the pumping began. The last drops leave early enough to
    /// land before the fire is out at <paramref name="total"/>.</summary>
    public void Add(Vector3 from, Vector3 to, float seconds, float total)
    {
        if (ViewDetail.Smoke.Gone || !ViewDetail.Sees(from.X, from.Z, 2f)) return;
        Count++;
        var way = to - from;
        for (var i = 0; i < Drops && _drops < MaxJets * Drops; i++)
        {
            var age = Mathf.PosMod(seconds / Life + i / (float)Drops, 1f);
            var left = seconds - age * Life;
            if (left < 0f || left > total - Life) continue;
            _mesh.SetInstanceTransform(_drops, new Transform3D(Basis.Identity, from));
            _mesh.SetInstanceCustomData(_drops++, new Color(way.X, way.Y, way.Z, age));
        }
    }

    public override void _Process(double delta)
    {
        if (_mesh is null) return;
        if (_mesh.VisibleInstanceCount != _drops) _mesh.VisibleInstanceCount = _drops;
        _drops = 0;
    }
}

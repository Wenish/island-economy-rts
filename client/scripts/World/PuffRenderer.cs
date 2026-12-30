using Godot;
using IslandEconomyRTS.Client.Sim;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-122: small clouds of dust where a figure comes out of a building or goes in. One MultiMesh for all of them; the shader
/// spreads the lumps of a cloud. They follow the game speed and fade with the smoke while zooming out.</summary>
public sealed partial class PuffRenderer : Node3D
{
    private const int MaxPuffs = 128, Lumps = 5;
    private const float Seconds = 0.55f;

    private record struct Puff(Vector3 At, float Size, float Seed, float Age, bool Water);

    private SimDriver _driver = null!;
    private MultiMesh _mesh = null!;
    private readonly List<Puff> _puffs = new(MaxPuffs);

    /// <summary>Clouds since the start, in view or not (scenario test).</summary>
    internal int Count { get; private set; }

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        var k = new MeshKit();
        k.Lump(Vector3.Zero, new Vector3(0.125f, 0.105f, 0.125f), Colors.White, 1, 0.08f, 4);
        var node = NatureRenderer.NewMultiMesh("Puffs", k.ToMesh(Materials.Puff));
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        node.CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(heights.Width, 12, heights.Height));
        _mesh = node.Multimesh;
        _mesh.InstanceCount = MaxPuffs * Lumps;
        _mesh.VisibleInstanceCount = 0;
        AddChild(node);
    }

    /// <summary>A cloud on the ground at <paramref name="at"/>; size 1 fits a person. <paramref name="age"/> (0 to 1) is for
    /// the art lab, where time stands still. <paramref name="water"/>: a column of white water instead of dust (DD-156).</summary>
    public void Add(Vector3 at, float size = 1f, float age = 0f, bool water = false)
    {
        Count++;
        if (_puffs.Count >= MaxPuffs || ViewDetail.Smoke.Gone || !ViewDetail.Sees(at.X, at.Z, 1f)) return;
        _puffs.Add(new Puff(at, size, TerrainHeights.Hash01(Count, 17, 9), age, water));
    }

    public override void _Process(double delta)
    {
        if (_puffs.Count == 0 || _driver?.Sim is not { } sim) return;
        var step = sim.IsPaused ? 0f : Math.Min((float)delta, 0.1f) * sim.State.Speed / Seconds;
        var left = 0;
        for (var p = 0; p < _puffs.Count; p++)
        {
            var puff = _puffs[p];
            var age = puff.Age + step;
            if (age >= 1f) continue;
            for (var i = 0; i < Lumps; i++)
            {
                var n = left * Lumps + i;
                _mesh.SetInstanceTransform(n, new Transform3D(Basis.Identity.Scaled(Vector3.One * puff.Size), puff.At));
                _mesh.SetInstanceCustomData(n, new Color(age, puff.Seed, i / (float)Lumps, puff.Water ? 1f : 0f));
            }
            _puffs[left++] = puff with { Age = age };
        }
        _puffs.RemoveRange(left, _puffs.Count - left);
        _mesh.VisibleInstanceCount = left * Lumps;
    }
}

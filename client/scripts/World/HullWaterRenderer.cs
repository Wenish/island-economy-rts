using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Water around the hulls (DD-128): a dark edge at every ship, foam seam and rings at the resting ones. One MultiMesh per
/// ship type with <see cref="ShipModels.Model.Skirt"/>, level on the sea while the ship rolls. Fill it anew in every frame:
/// <see cref="Begin"/>, <see cref="Add"/> per ship in view, <see cref="End"/>. Foam behind sailing ships: <see cref="WakeRenderer"/>.</summary>
public sealed partial class HullWaterRenderer : Node3D
{
    /// <summary>Lift above the sea, just below the wakes.</summary>
    private const float Lift = 0.008f;
    /// <summary>Larger than any map: ships out of view are not added in the first place.</summary>
    private static readonly Aabb Everywhere = new(new Vector3(-4096, -4, -4096), new Vector3(8192, 8, 8192));

    /// <summary>Numbers per instance.</summary>
    private const int Stride = 16;

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        /// <summary>All instances as the engine keeps them: three rows of the transform, then the custom data. Written in one go, which
        /// costs far less than two calls per ship.</summary>
        public float[] Data = [];
        public int Ships;
    }

    private readonly Dictionary<Mesh, Batch> _batches = new();

    /// <summary>Ships with water around them in this frame (tests).</summary>
    internal int Count { get; private set; }

    public void Begin()
    {
        Count = 0;
        foreach (var batch in _batches.Values) batch.Ships = 0;
    }

    /// <param name="phase">Bobbing of the ship in radians (<see cref="ShipFigure.Bobbing"/>).</param>
    /// <param name="rest">1 = foam seam and rings of a resting ship, 0 = none.</param>
    /// <param name="contact">Strength of the dark edge.</param>
    public void Add(ShipModels.Model model, Vector2 at, float heading, double phase, float rest, float contact, int seed)
    {
        if (contact <= 0f && rest <= 0f) return;
        if (!_batches.TryGetValue(model.Skirt, out var batch))
        {
            var node = NatureRenderer.NewMultiMesh($"HullWater_{_batches.Count}", model.Skirt);
            node.MaterialOverride = Materials.HullWater;
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.CustomAabb = Everywhere;
            AddChild(node);
            _batches[model.Skirt] = batch = new Batch { Mesh = node.Multimesh };
        }
        // A ring leaves the hull when it is at its lowest.
        var turns = (float)Mathf.PosMod(phase / Math.Tau + 0.25, 1.0);
        if ((batch.Ships + 1) * Stride > batch.Data.Length) Array.Resize(ref batch.Data, Math.Max(8, batch.Ships * 2) * Stride);
        var (cos, sin) = (Mathf.Cos(heading), Mathf.Sin(heading));
        ReadOnlySpan<float> ship =
        [
            cos, 0f, -sin, at.X,
            0f, 1f, 0f, TerrainHeights.WaterLevel + Lift,
            sin, 0f, cos, at.Y,
            turns, rest, contact, TerrainHeights.Hash01(seed, 5, 23),
        ];
        ship.CopyTo(batch.Data.AsSpan(batch.Ships++ * Stride));
        Count++;
    }

    public void End()
    {
        foreach (var batch in _batches.Values)
        {
            var (mesh, room) = (batch.Mesh, batch.Data.Length / Stride);
            if (mesh.InstanceCount != room) mesh.InstanceCount = room;
            if (batch.Ships > 0) RenderingServer.MultimeshSetBuffer(mesh.GetRid(), batch.Data);
            if (mesh.VisibleInstanceCount != batch.Ships) mesh.VisibleInstanceCount = batch.Ships;
        }
    }
}

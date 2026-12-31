using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Draws many moving parts with one MultiMesh per mesh. The parts of a frame are collected and uploaded in one call per mesh, which
/// costs far less than a node or a call for every part.</summary>
internal sealed class UnitBatch(Node3D parent, Vector2 ground)
{
    private const int Stride = 12;

    private sealed class Part
    {
        public required MultiMesh Mesh;
        public required MultiMeshInstance3D Node;
        public float[] Buffer = [];
        public int Count, Shown;
    }

    private readonly Dictionary<ArrayMesh, Part> _parts = [];

    /// <summary>Makes room for a mesh. Small parts need no shadow.</summary>
    public void Register(ArrayMesh mesh, bool shadow)
    {
        if (_parts.ContainsKey(mesh)) return;
        var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh };
        var node = new MultiMeshInstance3D
        {
            Multimesh = batch,
            Visible = false, // until there is something to show: the renderer need not look at it at all
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            // Units move all the time: one box for the map is cheaper than measuring them every frame.
            CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(ground.X, 12, ground.Y)),
        };
        parent.AddChild(node);
        _parts.Add(mesh, new Part { Mesh = batch, Node = node });
    }

    public void Begin()
    {
        foreach (var part in _parts.Values) part.Count = 0;
    }

    public void Add(ArrayMesh mesh, in Transform3D at)
    {
        var part = _parts[mesh];
        var i = part.Count++ * Stride;
        if (i >= part.Buffer.Length) Array.Resize(ref part.Buffer, Math.Max(16 * Stride, part.Buffer.Length * 2));
        var row = part.Buffer.AsSpan(i, Stride);
        (row[0], row[1], row[2], row[3]) = (at.Basis.X.X, at.Basis.Y.X, at.Basis.Z.X, at.Origin.X);
        (row[4], row[5], row[6], row[7]) = (at.Basis.X.Y, at.Basis.Y.Y, at.Basis.Z.Y, at.Origin.Y);
        (row[8], row[9], row[10], row[11]) = (at.Basis.X.Z, at.Basis.Y.Z, at.Basis.Z.Z, at.Origin.Z);
    }

    public void End()
    {
        foreach (var part in _parts.Values)
        {
            if (part.Count == 0 && part.Shown == 0) continue;
            if (part.Mesh.InstanceCount * Stride != part.Buffer.Length) part.Mesh.InstanceCount = part.Buffer.Length / Stride;
            if (part.Count > 0) RenderingServer.MultimeshSetBuffer(part.Mesh.GetRid(), part.Buffer);
            if (part.Count != part.Shown || part.Mesh.VisibleInstanceCount != part.Count) part.Mesh.VisibleInstanceCount = part.Count;
            if (part.Count > 0 != part.Shown > 0) part.Node.Visible = part.Count > 0;
            part.Shown = part.Count;
        }
    }
}

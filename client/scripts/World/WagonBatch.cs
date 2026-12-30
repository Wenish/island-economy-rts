using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Motion in model space. Both cart types use the distance actually rendered, including interpolation.</summary>
internal struct WagonMotion
{
    private Vector2 _previous;
    private bool _started;
    public float Stride, Roll, Swing;

    public void Advance(Vector2 position, float seconds, float size = 1f)
    {
        var distance = _started ? position.DistanceTo(_previous) / size : 0f;
        _started = true;
        _previous = position;
        if (seconds <= 0f) return;
        Stride = (Stride + distance * (Mathf.Tau / 0.66f)) % Mathf.Tau;
        Roll = (Roll + distance / FigureKit.WheelRadius) % Mathf.Tau;
        Swing = Mathf.MoveToward(Swing, Mathf.Min(1f, distance / seconds), seconds * 6f);
    }
}

/// <summary>One instanced mesh per moving part, shared by all visible carts of a kind.</summary>
internal sealed class WagonBatch
{
    private readonly MultiMesh _bed, _axles, _pony, _head, _legs, _tail;
    private int[] _cartIds = [];
    private int _count, _visible = -1;

    public WagonBatch(Node3D parent, TerrainHeights heights)
    {
        MultiMesh Part(string name, Mesh mesh, bool shadow = true, bool coat = false)
        {
            var batch = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = coat, Mesh = mesh };
            parent.AddChild(new MultiMeshInstance3D
            {
                Name = name, Multimesh = batch,
                // The body and bed carry the silhouette. Tiny parts need no separate shadow passes.
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(heights.Width, 12, heights.Height)),
            });
            return batch;
        }
        _bed = Part("Wagons", FigureKit.Wagon());
        _axles = Part("Axles", FigureKit.WagonAxle(), false);
        _pony = Part("Ponies", FigureKit.Pony(), coat: true);
        _head = Part("Heads", FigureKit.PonyHead(), false, coat: true);
        _legs = Part("Legs", FigureKit.PonyLeg(), false, coat: true);
        _tail = Part("Tails", FigureKit.PonyTailMesh(), false);
    }

    public void Begin(int count)
    {
        _count = 0;
        if (_bed.InstanceCount >= count) return;
        var capacity = Math.Max(16, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)count));
        _cartIds = new int[capacity];
        _visible = -1;
        _bed.InstanceCount = _pony.InstanceCount = _head.InstanceCount = _tail.InstanceCount = capacity;
        _axles.InstanceCount = capacity * 2;
        _legs.InstanceCount = capacity * 4;
    }

    public void End()
    {
        if (_count == _visible) return;
        _visible = _count;
        _bed.VisibleInstanceCount = _pony.VisibleInstanceCount = _head.VisibleInstanceCount = _tail.VisibleInstanceCount = _count;
        _axles.VisibleInstanceCount = _count * 2;
        _legs.VisibleInstanceCount = _count * 4;
    }

    /// <returns>Local transform for the cargo or canvas cover.</returns>
    public Transform3D Draw(int cartId, Transform3D root, in WagonMotion motion)
    {
        var i = _count++;
        // Visibility can move a cart into another slot. Only upload tint when the occupant changes.
        if (_cartIds[i] != cartId)
        {
            _cartIds[i] = cartId;
            var coat = ArtStyle.PonyCoatFor(cartId);
            _pony.SetInstanceCustomData(i, coat);
            _head.SetInstanceCustomData(i, coat);
            for (var leg = 0; leg < 4; leg++) _legs.SetInstanceCustomData(4 * i + leg, coat);
        }
        var stride = motion.Stride;
        var swing = motion.Swing;
        var beat = Mathf.Cos(2f * stride) * swing;
        var bed = new Transform3D(new Basis(Vector3.Right, 0.013f * beat),
            Vector3.Up * (0.003f * Mathf.Sin(2f * stride) * swing));
        _bed.SetInstanceTransform(i, root * bed);
        var roll = new Basis(Vector3.Right, motion.Roll);
        _axles.SetInstanceTransform(2 * i, root * new Transform3D(roll, new(0, FigureKit.WheelRadius, -0.325f)));
        _axles.SetInstanceTransform(2 * i + 1, root * new Transform3D(roll, new(0, FigureKit.WheelRadius, -0.085f)));

        // Rise as the legs pass beneath the body. Keep the supporting diagonal on the ground.
        var angle = 0.50f * Mathf.Sin(stride) * swing;
        var pass = Mathf.Cos(stride) * swing;
        var drop = FigureKit.PonyHip * (1f - Mathf.Cos(angle));
        var pony = root.TranslatedLocal(Vector3.Down * drop);
        _pony.SetInstanceTransform(i, pony);
        _head.SetInstanceTransform(i, pony * new Transform3D(new Basis(Vector3.Right, -0.065f * beat), FigureKit.PonyNeck));
        _tail.SetInstanceTransform(i, pony * new Transform3D(new Basis(Vector3.Back, 0.26f * pass), FigureKit.PonyTail));
        for (var leg = 0; leg < 4; leg++)
        {
            var side = (leg & 1) == 0 ? -1 : 1;
            var front = leg < 2;
            var diagonal = front ? side : -side;
            // Ease the hoof into and out of ground contact.
            var lift = 0.035f * Mathf.Max(0f, -diagonal * pass) * Mathf.Abs(pass);
            var joint = new Vector3(side * 0.054f, FigureKit.PonyHip + lift, front ? 0.397f : 0.199f);
            _legs.SetInstanceTransform(4 * i + leg, pony * new Transform3D(new Basis(Vector3.Right, diagonal * angle), joint));
        }
        return bed;
    }
}

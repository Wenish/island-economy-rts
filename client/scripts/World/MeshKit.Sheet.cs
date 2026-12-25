using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Curved surfaces with smooth shading that still carry the painted pattern (hulls, decks, sails; DD-126).</summary>
public sealed partial class MeshKit
{
    /// <summary>While set, everything belongs to the yards of the mast at this x (-2.9 to 2.9) and turns with them
    /// (painted_ship.gdshader).</summary>
    public float? Pivot { get; set; }

    /// <summary>Value of <see cref="Pivot"/> for triangular sails and their yards: they change to the other side of the mast.</summary>
    public const float Tacks = -3f;

    /// <summary>Corner of a curved surface. <paramref name="Uv"/> is its place on the whole surface in tiles, v upwards.
    /// <paramref name="Lift"/> raises marks above a sail, up to 0.06.</summary>
    public readonly record struct Corner3(Vector3 At, Vector3 Normal, Vector2 Uv, float? Pivot = null, float Lift = 0f);

    private byte _lift;

    /// <summary>What moves the surface in the shader. A sail breathes along its normal, strongest in the middle of its UV range; the back
    /// side has to say so, or front and back would part.</summary>
    public enum Motion : byte { None = 0, SailFront = 3, SailBack = 4 }

    /// <summary>One face of a curved surface of the given <paramref name="size"/>. All faces of a board or sail share size and
    /// <paramref name="seed"/>, so the pattern runs through. Corners go around the face, in either direction.</summary>
    public void Sheet(Corner3 a, Corner3 b, Corner3 c, Corner3 d, Paint paint, Vector2 size, byte seed, Motion motion = Motion.None)
    {
        var part = Begin();
        _flags = (byte)motion;
        SheetTri(a, b, c, paint, size, seed);
        SheetTri(a, c, d, paint, size, seed);
        _flags = 0;
        End(part, free: true);
    }

    public void Sheet(Corner3 a, Corner3 b, Corner3 c, Paint paint, Vector2 size, byte seed, Motion motion = Motion.None)
    {
        var part = Begin();
        _flags = (byte)motion;
        SheetTri(a, b, c, paint, size, seed);
        _flags = 0;
        End(part, free: true);
    }

    private void SheetTri(Corner3 a, Corner3 b, Corner3 c, Paint paint, Vector2 size, byte seed)
    {
        var n = (b.At - a.At).Cross(c.At - a.At);
        if (n.LengthSquared() < 1e-13f) return;
        // Vertices go clockwise seen from outside, the front face order of Godot.
        if (n.Dot(a.Normal + b.Normal + c.Normal) > 0) (b, c) = (c, b);
        var pivot = Pivot;
        foreach (var p in (ReadOnlySpan<Corner3>)[a, b, c])
        {
            Pivot = p.Pivot ?? pivot;
            _lift = (byte)Mathf.RoundToInt(p.Lift * 1000f);
            Vertex(p.At, p.Normal, paint, p.Uv, size, seed);
        }
        Pivot = pivot;
        _lift = 0;
    }
}

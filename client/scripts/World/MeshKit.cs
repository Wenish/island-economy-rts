using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Low-poly mesh builder of the painted style. Every face carries a colour plus the data the painted shader
/// needs: position on the face (UV, v runs upwards), face size (UV2) and surface kind, seed and flags (CUSTOM0).
/// Primitives are convex, so each triangle is oriented away from the primitive's interior point; triangles are emitted
/// in Godot's clockwise front-face order.</summary>
public sealed partial class MeshKit
{
    private readonly List<Vector3> _v = new(1024);
    private readonly List<Vector3> _n = new(1024);
    private readonly List<Color> _c = new(1024);
    private readonly List<Vector2> _uv = new(1024);
    private readonly List<Vector2> _uv2 = new(1024);
    private readonly List<byte> _custom = new(4096);
    private readonly List<(Vector3 At, SmokeKind Kind)> _smoke = new();
    private int _faces;
    private byte _flags;
    private Transform3D _local = Transform3D.Identity;
    private bool _hasLocal;

    public int VertexCount => _v.Count;

    /// <summary>Points where smoke leaves the model (chimneys, fires), in model space.</summary>
    public IReadOnlyList<(Vector3 At, SmokeKind Kind)> Smoke => _smoke;

    /// <summary>Marks a smoke source at the top of a chimney or fire. <paramref name="kind"/> says what burns there.</summary>
    public void AddSmoke(Vector3 at, SmokeKind kind = SmokeKind.Hearth) => _smoke.Add((_hasLocal ? _local * at : at, kind));

    /// <summary>Resize a local model. Normals use the inverse transpose.</summary>
    public void Scale(Vector3 scale)
    {
        for (var i = 0; i < _v.Count; i++)
        {
            _v[i] *= scale;
            _n[i] = (_n[i] / scale).Normalized();
        }
        for (var i = 0; i < _smoke.Count; i++) _smoke[i] = (_smoke[i].At * scale, _smoke[i].Kind);
        _coarse?.Scale(scale);
    }

    public void Clear()
    {
        _v.Clear();
        _n.Clear();
        _c.Clear();
        _uv.Clear();
        _uv2.Clear();
        _custom.Clear();
        _smoke.Clear();
        ClearParts();
        _faces = 0;
        _flags = 0;
        _hasLocal = false;
    }

    /// <summary>Everything added inside <paramref name="build"/> is placed with <paramref name="at"/> and turned by
    /// <paramref name="yaw"/> (radians). Used to reuse one part at several places and angles.</summary>
    public void Placed(Vector3 at, float yaw, Action build) => Placed(new Transform3D(new Basis(Vector3.Up, yaw), at), build);

    public void Placed(Transform3D transform, Action build)
    {
        var (outer, had) = (_local, _hasLocal);
        _local = had ? outer * transform : transform;
        _hasLocal = true;
        build();
        (_local, _hasLocal) = (outer, had);
    }

    /// <summary>Waving cloth from the hoist (<paramref name="lower"/> to <paramref name="upper"/>) along
    /// <paramref name="fly"/>. Both sides are drawn; the shader moves the free end. <paramref name="swallow"/> &gt; 0
    /// cuts a notch into the free end (pennant).</summary>
    public void Flag(Vector3 lower, Vector3 upper, Vector3 fly, Paint paint, float swallow = 0f, int columns = 6)
    {
        var part = Begin();
        var length = fly.Length();
        var height = lower.DistanceTo(upper);
        var normal = fly.Cross(upper - lower).Normalized();
        var size = new Vector2(length, height);
        for (var side = 0; side < 2; side++)
        for (var i = 0; i < columns; i++)
        {
            float t0 = i / (float)columns, t1 = (i + 1) / (float)columns;
            float n0 = swallow * t0 * 0.5f, n1 = swallow * t1 * 0.5f;
            Vector3 a = (lower + fly * t0).Lerp(upper + fly * t0, n0), b = (lower + fly * t1).Lerp(upper + fly * t1, n1);
            Vector3 d = (upper + fly * t0).Lerp(lower + fly * t0, n0), c = (upper + fly * t1).Lerp(lower + fly * t1, n1);
            Vector2 ua = new(t0 * length, n0 * height), ub = new(t1 * length, n1 * height), uc = new(t1 * length, (1 - n1) * height), ud = new(t0 * length, (1 - n0) * height);
            _flags = side == 0 ? (byte)1 : (byte)2;
            var n = side == 0 ? normal : -normal;
            void V(Vector3 v, Vector2 uv) => Vertex(v, n, paint, uv, size, 90);
            if (side == 0) { V(a, ua); V(c, uc); V(b, ub); V(a, ua); V(d, ud); V(c, uc); }
            else { V(a, ua); V(b, ub); V(c, uc); V(a, ua); V(c, uc); V(d, ud); }
        }
        _flags = 0;
        End(part);
    }

    /// <summary>Adds a triangle facing away from <paramref name="interior"/>.</summary>
    public void Tri(Vector3 a, Vector3 b, Vector3 c, Paint paint, Vector3 interior)
    {
        var n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-12f) return;
        if (n.Dot((a + b + c) / 3f - interior) < 0)
        {
            (b, c) = (c, b);
            n = -n;
        }
        n = n.Normalized();
        AddFace([a, b, c], n, paint);
    }

    /// <summary>Adds a triangle whose normal points into the hemisphere of <paramref name="up"/>.</summary>
    public void TriFacing(Vector3 a, Vector3 b, Vector3 c, Paint paint, Vector3 up)
    {
        var n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-12f) return;
        if (n.Dot(up) < 0)
        {
            (b, c) = (c, b);
            n = -n;
        }
        AddFace([a, b, c], n.Normalized(), paint);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Paint paint, Vector3 interior)
    {
        var n = (c - a).Cross(d - b);
        if (n.LengthSquared() < 1e-12f) return;
        if (n.Dot((a + b + c + d) / 4f - interior) < 0)
        {
            (b, d) = (d, b);
            n = -n;
        }
        AddFace([a, b, c, d], n.Normalized(), paint);
    }

    public void QuadFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Paint paint, Vector3 up)
    {
        var n = (c - a).Cross(d - b);
        if (n.LengthSquared() < 1e-12f) return;
        if (n.Dot(up) < 0)
        {
            (b, d) = (d, b);
            n = -n;
        }
        AddFace([a, b, c, d], n.Normalized(), paint);
    }

    /// <summary>Counter-clockwise convex face seen from the normal side. The painted axes are the upward direction in
    /// the face (v) and the horizontal one (u); flat faces use X and Z.</summary>
    private void AddFace(ReadOnlySpan<Vector3> p, Vector3 n, Paint paint)
    {
        Vector3 u, v;
        if (Mathf.Abs(n.Y) > 0.985f)
        {
            u = Vector3.Right;
            v = Vector3.Forward;
        }
        else
        {
            v = (Vector3.Up - n * n.Y).Normalized();
            u = v.Cross(n);
        }
        float u0 = float.MaxValue, v0 = float.MaxValue, u1 = float.MinValue, v1 = float.MinValue;
        foreach (var q in p)
        {
            var (qu, qv) = (q.Dot(u), q.Dot(v));
            u0 = Mathf.Min(u0, qu); u1 = Mathf.Max(u1, qu);
            v0 = Mathf.Min(v0, qv); v1 = Mathf.Max(v1, qv);
        }
        // Triangles have no rectangular edges to paint; gables still need their extent for the pattern.
        var size = new Vector2(u1 - u0, v1 - v0);
        var seed = Seed(p[0]);
        _faces++;
        // Undersides never show: the camera and the sun always look down. Large ones do, as the floor of a building under construction.
        if (Underside(n) && Mathf.Min(size.X, size.Y) < 0.4f && paint.Surface != Surface.Rotor) return;
        var part = Begin();
        for (var i = 1; i + 1 < p.Length; i++)
        {
            Vertex(p[0], n, paint, new Vector2(p[0].Dot(u) - u0, p[0].Dot(v) - v0), size, seed);
            Vertex(p[i + 1], n, paint, new Vector2(p[i + 1].Dot(u) - u0, p[i + 1].Dot(v) - v0), size, seed);
            Vertex(p[i], n, paint, new Vector2(p[i].Dot(u) - u0, p[i].Dot(v) - v0), size, seed);
        }
        End(part, free: true);
    }

    /// <summary>The model only ever turns around the vertical axis (plants, stones), so every face that leans away from the camera
    /// (52 degrees) and the sun (50 degrees) can be left out. Others may tilt (ships, carts) and keep a margin.</summary>
    public bool Upright { get; init; }

    private bool Underside(Vector3 n) => (_hasLocal ? _local.Basis * n : n).Normalized().Y < (Upright ? -0.66f : -0.9f);

    private byte Seed(Vector3 at) =>
        (byte)(TerrainHeights.Hash01(Mathf.RoundToInt(at.X * 97), Mathf.RoundToInt(at.Z * 89), _faces) * 255);

    private void Vertex(Vector3 v, Vector3 n, Paint paint, Vector2 uv, Vector2 size, byte seed)
    {
        if (_hasLocal)
        {
            v = _local * v;
            n = (_local.Basis * n).Normalized();
        }
        _v.Add(v);
        _n.Add(n);
        _c.Add(Pivot is { } mast ? paint.Color with { A = mast / 6f + 0.5f } : paint.Color);
        _uv.Add(uv);
        _uv2.Add(size);
        _custom.Add((byte)paint.Surface);
        _custom.Add(seed);
        _custom.Add(_flags switch { 0 => 0, 1 or 2 => 255, _ => (byte)(64 + _lift) }); // flag, sail
        _custom.Add(_flags is 2 or 4 ? (byte)255 : (byte)0); // back side of a flag or sail
    }

    /// <summary>Smooth shaded triangle with its own vertex normals (counter-clockwise order is fixed up).</summary>
    public void TriSmooth(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Paint paint)
    {
        var n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-14f) return;
        if (n.Dot(na + nb + nc) < 0) (b, c, nb, nc) = (c, b, nc, nb);
        else n = -n;
        if (Underside(-n)) return;

        var part = Begin();
        Vertex(a, na, paint, new Vector2(a.X, a.Z), Vector2.Zero, 0);
        Vertex(c, nc, paint, new Vector2(c.X, c.Z), Vector2.Zero, 0);
        Vertex(b, nb, paint, new Vector2(b.X, b.Z), Vector2.Zero, 0);
        End(part, free: true);
    }

    /// <summary>Turning blade of a wheel or mill: rotates around <paramref name="hub"/> (X, Y) in the shader.</summary>
    public void RotorQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector3 hub)
    {
        foreach (var facing in new[] { Vector3.Back, Vector3.Forward })
        {
            var start = _v.Count;
            QuadFacing(a, b, c, d, new Paint(color, Surface.Rotor), facing);
            for (var i = start; i < _v.Count; i++)
            {
                _uv2[i] = new Vector2(hub.X, hub.Y);
                _custom[i * 4 + 1] = 0;
            }
        }
    }

    /// <summary>Turning box (spar, paddle) around <paramref name="hub"/>; <paramref name="corners"/> are the 4 front
    /// corners, extruded back by <paramref name="depth"/> along Z. It turns counter-clockwise as seen from +Z, or <paramref name="clockwise"/>.</summary>
    public void RotorBar(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float depth, Color color, Vector3 hub, bool clockwise = false)
    {
        var part = Begin();
        var start = _v.Count;
        var back = new Vector3(0, 0, -depth);
        var mid = (a + b + c + d) / 4f + back / 2f;
        var paint = new Paint(color, Surface.Rotor);
        Quad(a, b, c, d, paint, mid);
        Quad(a + back, b + back, c + back, d + back, paint, mid);
        Quad(a, b, b + back, a + back, paint, mid);
        Quad(b, c, c + back, b + back, paint, mid);
        Quad(c, d, d + back, c + back, paint, mid);
        Quad(d, a, a + back, d + back, paint, mid);
        for (var i = start; i < _v.Count; i++)
        {
            _uv2[i] = new Vector2(hub.X, hub.Y);
            _custom[i * 4 + 1] = clockwise ? (byte)255 : (byte)0;
        }
        End(part);
    }

    /// <summary>Axis-aligned box from its bottom centre.</summary>
    public void Box(Vector3 bottomCenter, Vector3 size, Paint color, Paint? top = null)
    {
        var part = Begin();
        var h = size / 2f;
        var c = bottomCenter + new Vector3(0, h.Y, 0);
        var x0 = c.X - h.X; var x1 = c.X + h.X;
        var y0 = c.Y - h.Y; var y1 = c.Y + h.Y;
        var z0 = c.Z - h.Z; var z1 = c.Z + h.Z;
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), top ?? color, c);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), color.Darkened(0.3f), c);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), color, c);
        Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), color, c);
        Quad(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), color, c);
        Quad(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), color, c);
        End(part);
    }

    /// <summary>Box that narrows (or widens) towards the top: tapered walls, plinths, hulls.</summary>
    public void TaperedBox(Vector3 bottomCenter, Vector2 bottom, Vector2 top, float height, Paint color, Paint? topPaint = null)
    {
        var part = Begin();
        var y0 = bottomCenter.Y;
        var y1 = y0 + height;
        var (x, z) = (bottomCenter.X, bottomCenter.Z);
        var c = bottomCenter + new Vector3(0, height / 2f, 0);
        Vector3 a0 = new(x - bottom.X / 2, y0, z - bottom.Y / 2), b0 = new(x + bottom.X / 2, y0, z - bottom.Y / 2),
            c0 = new(x + bottom.X / 2, y0, z + bottom.Y / 2), d0 = new(x - bottom.X / 2, y0, z + bottom.Y / 2);
        Vector3 a1 = new(x - top.X / 2, y1, z - top.Y / 2), b1 = new(x + top.X / 2, y1, z - top.Y / 2),
            c1 = new(x + top.X / 2, y1, z + top.Y / 2), d1 = new(x - top.X / 2, y1, z + top.Y / 2);
        Quad(a0, b0, b1, a1, color, c);
        Quad(b0, c0, c1, b1, color, c);
        Quad(c0, d0, d1, c1, color, c);
        Quad(d0, a0, a1, d1, color, c);
        Quad(a1, b1, c1, d1, topPaint ?? color, c);
        Quad(a0, b0, c0, d0, color.Darkened(0.3f), c);
        End(part);
    }

    /// <summary>Plain gable prism (small roofs, pediments). Houses use <see cref="BuildingKit"/> roofs with eaves.</summary>
    public void GableRoof(Vector3 baseCenter, float sx, float sz, float height, Paint color, bool ridgeAlongX = true, float overhang = 0.08f, Paint? gable = null)
    {
        var part = Begin();
        var hx = sx / 2f + overhang;
        var hz = sz / 2f + overhang;
        var y0 = baseCenter.Y;
        var y1 = y0 + height;
        var x = baseCenter.X;
        var z = baseCenter.Z;
        var interior = new Vector3(x, y0 + height * 0.3f, z);
        var g = gable ?? color.Darkened(0.15f);
        if (ridgeAlongX)
        {
            Vector3 a = new(x - hx, y0, z - hz), b = new(x + hx, y0, z - hz), c = new(x + hx, y0, z + hz), d = new(x - hx, y0, z + hz);
            Vector3 r0 = new(x - hx, y1, z), r1 = new(x + hx, y1, z);
            Quad(a, b, r1, r0, color, interior);
            Quad(d, c, r1, r0, color, interior);
            Tri(a, d, r0, g, interior);
            Tri(b, c, r1, g, interior);
            Quad(a, b, c, d, g.Darkened(0.3f), interior);
        }
        else
        {
            Vector3 a = new(x - hx, y0, z - hz), b = new(x - hx, y0, z + hz), c = new(x + hx, y0, z + hz), d = new(x + hx, y0, z - hz);
            Vector3 r0 = new(x, y1, z - hz), r1 = new(x, y1, z + hz);
            Quad(a, b, r1, r0, color, interior);
            Quad(d, c, r1, r0, color, interior);
            Tri(a, d, r0, g, interior);
            Tri(b, c, r1, g, interior);
            Quad(a, b, c, d, g.Darkened(0.3f), interior);
        }
        End(part);
    }

    /// <summary>Four-sided pyramid (hip roof / spire) from its base centre.</summary>
    public void Pyramid(Vector3 baseCenter, float sx, float sz, float height, Paint color)
    {
        var part = Begin();
        var hx = sx / 2f;
        var hz = sz / 2f;
        var apex = baseCenter + new Vector3(0, height, 0);
        Vector3 a = baseCenter + new Vector3(-hx, 0, -hz), b = baseCenter + new Vector3(hx, 0, -hz),
            c = baseCenter + new Vector3(hx, 0, hz), d = baseCenter + new Vector3(-hx, 0, hz);
        var interior = baseCenter + new Vector3(0, height * 0.25f, 0);
        Tri(a, b, apex, color, interior);
        Tri(b, c, apex, color, interior);
        Tri(c, d, apex, color, interior);
        Tri(d, a, apex, color, interior);
        Quad(a, b, c, d, color.Darkened(0.3f), interior);
        End(part);
    }

    /// <summary>Vertical cylinder / frustum / cone (topRadius 0) from its base centre.</summary>
    public void Cylinder(Vector3 baseCenter, float radius, float height, Paint color, int segments = 8, float topRadius = -1f, Paint? top = null)
    {
        var part = Begin();
        if (topRadius < 0) topRadius = radius;
        var interior = baseCenter + new Vector3(0, height * 0.5f, 0);
        var topCenter = baseCenter + new Vector3(0, height, 0);
        for (var i = 0; i < segments; i++)
        {
            var a0 = Mathf.Tau * i / segments;
            var a1 = Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            var b0 = baseCenter + d0 * radius;
            var b1 = baseCenter + d1 * radius;
            if (Mathf.Abs(topRadius) > 0.0001f)
            {
                var t0 = topCenter + d0 * topRadius;
                var t1 = topCenter + d1 * topRadius;
                Quad(b0, b1, t1, t0, color, interior);
                Tri(t0, t1, topCenter, top ?? color, interior);
            }
            else
            {
                Tri(b0, b1, topCenter, color, interior);
            }
            Tri(b0, b1, baseCenter, color.Darkened(0.3f), interior);
        }
        End(part);
        if (segments <= 4) return;
        // Same cross section with fewer sides, so the outline neither grows nor shrinks on average.
        var few = segments >= 8 ? segments / 2 : 3;
        var wider = Mathf.Sqrt(segments * Mathf.Sin(Mathf.Tau / segments) / (few * Mathf.Sin(Mathf.Tau / few)));
        Coarser(part, few >= 4 ? 0.10f : 0.17f, k => k.Cylinder(baseCenter, radius * wider, height, color, few, topRadius * wider, top));
    }

    /// <summary>Horizontal cylinder along X (barrels, logs).</summary>
    public void LogX(Vector3 center, float radius, float length, Paint color, int segments = 6)
    {
        var part = Begin();
        var hl = length / 2f;
        var e0 = center + new Vector3(-hl, 0, 0);
        var e1 = center + new Vector3(hl, 0, 0);
        var cut = new Paint(color.Color.Lightened(0.28f));
        for (var i = 0; i < segments; i++)
        {
            var a0 = Mathf.Tau * i / segments;
            var a1 = Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector3(0, Mathf.Sin(a0), Mathf.Cos(a0)) * radius;
            var d1 = new Vector3(0, Mathf.Sin(a1), Mathf.Cos(a1)) * radius;
            Quad(e0 + d0, e0 + d1, e1 + d1, e1 + d0, color, center);
            Tri(e0 + d0, e0 + d1, e0, cut, center);
            Tri(e1 + d0, e1 + d1, e1, cut, center);
        }
        End(part);
        if (segments > 4) Coarser(part, 0.12f, k => k.LogX(center, radius * 1.14f, length, color, 4));
    }

    // ---------------------------------------------------------------- organic shapes

    private static readonly (Vector3[] Points, int[] Tris)[] Spheres = [Icosphere(0), Icosphere(1), Octahedron()];

    /// <summary>Unit sphere for meshes that a shader moves: 0 = 20 triangles, 1 = 80, 2 = octahedron.</summary>
    internal static (Vector3[] Points, int[] Tris) Sphere(int detail) => Spheres[detail];

    private static (Vector3[], int[]) Octahedron() =>
        ([Vector3.Up, Vector3.Down, Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward], [0, 4, 2, 0, 2, 5, 0, 5, 3, 0, 3, 4, 1, 2, 4, 1, 5, 2, 1, 3, 5, 1, 4, 3]);

    private static (Vector3[], int[]) Icosphere(int subdivisions)
    {
        var t = (1f + Mathf.Sqrt(5f)) / 2f;
        var p = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (var i = 0; i < p.Count; i++) p[i] = p[i].Normalized();
        var tris = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (var s = 0; s < subdivisions; s++)
        {
            var next = new List<int>();
            var mids = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (mids.TryGetValue(key, out var m)) return m;
                p.Add(((p[a] + p[b]) / 2f).Normalized());
                return mids[key] = p.Count - 1;
            }
            for (var i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }
            tris = next;
        }
        return (p.ToArray(), tris.ToArray());
    }

    private static float Jitter(Vector3 p, int seed) =>
        TerrainHeights.Hash01(Mathf.RoundToInt(p.X * 1000), Mathf.RoundToInt(p.Y * 1000) * 31 + Mathf.RoundToInt(p.Z * 1000), seed) * 2f - 1f;

    /// <summary>Soft lump with rounded shading (tree crowns, bushes, sheep). <paramref name="detail"/> 0 = 20, 1 = 80
    /// triangles. Normals lean away from <paramref name="core"/>, so several lumps shade as one crown.</summary>
    public void Lump(Vector3 center, Vector3 radii, Paint paint, int detail = 1, float jitter = 0.10f, int seed = 1, Vector3? core = null)
    {
        var part = Begin();
        var (points, tris) = Spheres[detail];
        Span<Vector3> v = stackalloc Vector3[points.Length];
        Span<Vector3> n = stackalloc Vector3[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            v[i] = center + points[i] * radii * (1f + jitter * Jitter(points[i], seed));
            n[i] = points[i];
            if (core is { } k) n[i] = (points[i] * 0.55f + (v[i] - k).Normalized() * 0.45f).Normalized();
        }
        for (var i = 0; i < tris.Length; i += 3)
            TriSmooth(v[tris[i]], v[tris[i + 1]], v[tris[i + 2]], n[tris[i]], n[tris[i + 1]], n[tris[i + 2]], paint);
        End(part);
        // Fewer faces lie further inside the round shape: a little larger keeps the same outline on average.
        if (detail == 1) Coarser(part, 0.05f, k => k.Lump(center, radii * 1.088f, paint, 0, jitter, seed, core));
        if (detail < 2) Coarser(part, 0.13f, k => k.Lump(center, radii * (detail == 1 ? 1.28f : 1.175f), paint, 2, jitter * 0.5f, seed, core));
    }

    /// <summary>Chunky faceted stone, flat at the bottom.</summary>
    public void Stone(Vector3 center, Vector3 radii, Paint paint, int seed = 1, float jitter = 0.22f, int detail = 0)
    {
        var part = Begin();
        var (points, tris) = Spheres[detail];
        Span<Vector3> v = stackalloc Vector3[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var p = points[i] * (1f + jitter * Jitter(points[i], seed));
            p.Y = Mathf.Max(p.Y, -0.35f);
            v[i] = center + p * radii;
        }
        for (var i = 0; i < tris.Length; i += 3) Tri(v[tris[i]], v[tris[i + 1]], v[tris[i + 2]], paint, center);
        End(part);
        if (detail < 2) Coarser(part, 0.14f, k => k.Stone(center, radii * 1.175f, paint, seed, jitter * 0.5f, 2));
    }

    public ArrayMesh ToMesh(Material? material)
    {
        var mesh = new ArrayMesh();
        CommitTo(mesh, material);
        return mesh;
    }
}

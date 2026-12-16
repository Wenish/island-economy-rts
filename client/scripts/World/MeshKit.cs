using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Tiny flat-shaded low-poly mesh builder (vertex colours). Primitives are convex, so each triangle
/// is oriented away from the primitive's interior point; triangles are emitted in Godot's clockwise
/// front-face order.</summary>
public sealed class MeshKit
{
    private readonly List<Vector3> _v = new(1024);
    private readonly List<Vector3> _n = new(1024);
    private readonly List<Color> _c = new(1024);

    public int VertexCount => _v.Count;

    /// <summary>Resize a local model before adding its foundation. Normals use the inverse transpose.</summary>
    public void Scale(Vector3 scale)
    {
        for (var i = 0; i < _v.Count; i++)
        {
            _v[i] *= scale;
            _n[i] = (_n[i] / scale).Normalized();
        }
    }

    public void Clear()
    {
        _v.Clear();
        _n.Clear();
        _c.Clear();
    }

    /// <summary>Adds a triangle facing away from <paramref name="interior"/>.</summary>
    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 interior)
    {
        var n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-12f) return;
        var centroid = (a + b + c) / 3f;
        if (n.Dot(centroid - interior) < 0)
        {
            (b, c) = (c, b);
            n = -n;
        }
        AddOriented(a, b, c, n.Normalized(), color);
    }

    /// <summary>Adds a triangle whose normal points into the hemisphere of <paramref name="up"/>.</summary>
    public void TriFacing(Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 up)
    {
        var n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-12f) return;
        if (n.Dot(up) < 0)
        {
            (b, c) = (c, b);
            n = -n;
        }
        AddOriented(a, b, c, n.Normalized(), color);
    }

    /// <summary>a,b,c counter-clockwise seen from the normal side → emitted clockwise for Godot.</summary>
    private void AddOriented(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color color)
    {
        _v.Add(a); _v.Add(c); _v.Add(b);
        _n.Add(n); _n.Add(n); _n.Add(n);
        _c.Add(color); _c.Add(color); _c.Add(color);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector3 interior)
    {
        Tri(a, b, c, color, interior);
        Tri(a, c, d, color, interior);
    }

    public void QuadFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector3 up)
    {
        TriFacing(a, b, c, color, up);
        TriFacing(a, c, d, color, up);
    }

    /// <summary>Axis-aligned box from its bottom centre.</summary>
    public void Box(Vector3 bottomCenter, Vector3 size, Color color, Color? top = null)
    {
        var h = size / 2f;
        var c = bottomCenter + new Vector3(0, h.Y, 0);
        var x0 = c.X - h.X; var x1 = c.X + h.X;
        var y0 = c.Y - h.Y; var y1 = c.Y + h.Y;
        var z0 = c.Z - h.Z; var z1 = c.Z + h.Z;
        var t = top ?? color;
        Quad(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), t, c);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), color.Darkened(0.3f), c);
        var side = color;
        var shade = color.Darkened(0.08f);
        Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), side, c);
        Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), side, c);
        Quad(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), shade, c);
        Quad(new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), shade, c);
    }

    /// <summary>Gable roof prism on top of a box: base rectangle sx×sz at height <paramref name="baseCenter"/>.Y,
    /// ridge of height <paramref name="height"/> along X (or Z).</summary>
    public void GableRoof(Vector3 baseCenter, float sx, float sz, float height, Color color, bool ridgeAlongX = true, float overhang = 0.08f)
    {
        var hx = sx / 2f + overhang;
        var hz = sz / 2f + overhang;
        var y0 = baseCenter.Y;
        var y1 = y0 + height;
        var x = baseCenter.X;
        var z = baseCenter.Z;
        var interior = new Vector3(x, y0 + height * 0.3f, z);
        var gable = color.Darkened(0.15f);
        if (ridgeAlongX)
        {
            Vector3 a = new(x - hx, y0, z - hz), b = new(x + hx, y0, z - hz), c = new(x + hx, y0, z + hz), d = new(x - hx, y0, z + hz);
            Vector3 r0 = new(x - hx, y1, z), r1 = new(x + hx, y1, z);
            Quad(a, b, r1, r0, color, interior);
            Quad(d, c, r1, r0, color.Darkened(0.06f), interior);
            Tri(a, d, r0, gable, interior);
            Tri(b, c, r1, gable, interior);
            Quad(a, b, c, d, gable.Darkened(0.3f), interior);
        }
        else
        {
            Vector3 a = new(x - hx, y0, z - hz), b = new(x - hx, y0, z + hz), c = new(x + hx, y0, z + hz), d = new(x + hx, y0, z - hz);
            Vector3 r0 = new(x, y1, z - hz), r1 = new(x, y1, z + hz);
            Quad(a, b, r1, r0, color, interior);
            Quad(d, c, r1, r0, color.Darkened(0.06f), interior);
            Tri(a, d, r0, gable, interior);
            Tri(b, c, r1, gable, interior);
            Quad(a, b, c, d, gable.Darkened(0.3f), interior);
        }
    }

    /// <summary>Four-sided pyramid (hip roof / spire) from its base centre.</summary>
    public void Pyramid(Vector3 baseCenter, float sx, float sz, float height, Color color)
    {
        var hx = sx / 2f;
        var hz = sz / 2f;
        var apex = baseCenter + new Vector3(0, height, 0);
        Vector3 a = baseCenter + new Vector3(-hx, 0, -hz), b = baseCenter + new Vector3(hx, 0, -hz),
            c = baseCenter + new Vector3(hx, 0, hz), d = baseCenter + new Vector3(-hx, 0, hz);
        var interior = baseCenter + new Vector3(0, height * 0.25f, 0);
        Tri(a, b, apex, color, interior);
        Tri(b, c, apex, color.Darkened(0.08f), interior);
        Tri(c, d, apex, color, interior);
        Tri(d, a, apex, color.Darkened(0.08f), interior);
        Quad(a, b, c, d, color.Darkened(0.3f), interior);
    }

    /// <summary>Vertical cylinder / frustum / cone (topRadius 0) from its base centre.</summary>
    public void Cylinder(Vector3 baseCenter, float radius, float height, Color color, int segments = 8, float topRadius = -1f)
    {
        if (topRadius < 0) topRadius = radius;
        var interior = baseCenter + new Vector3(0, height * 0.5f, 0);
        var top = baseCenter + new Vector3(0, height, 0);
        for (var i = 0; i < segments; i++)
        {
            var a0 = Mathf.Tau * i / segments;
            var a1 = Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            var d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            var b0 = baseCenter + d0 * radius;
            var b1 = baseCenter + d1 * radius;
            var shade = (i % 2 == 0) ? color : color.Darkened(0.06f);
            if (topRadius > 0.0001f)
            {
                var t0 = top + d0 * topRadius;
                var t1 = top + d1 * topRadius;
                Quad(b0, b1, t1, t0, shade, interior);
                Tri(t0, t1, top, color.Lightened(0.05f), interior);
            }
            else
            {
                Tri(b0, b1, top, shade, interior);
            }
            Tri(b0, b1, baseCenter, color.Darkened(0.3f), interior);
        }
    }

    /// <summary>Horizontal cylinder along X (barrels, logs).</summary>
    public void LogX(Vector3 center, float radius, float length, Color color, int segments = 6)
    {
        var hl = length / 2f;
        var e0 = center + new Vector3(-hl, 0, 0);
        var e1 = center + new Vector3(hl, 0, 0);
        for (var i = 0; i < segments; i++)
        {
            var a0 = Mathf.Tau * i / segments;
            var a1 = Mathf.Tau * (i + 1) / segments;
            var d0 = new Vector3(0, Mathf.Sin(a0), Mathf.Cos(a0)) * radius;
            var d1 = new Vector3(0, Mathf.Sin(a1), Mathf.Cos(a1)) * radius;
            Quad(e0 + d0, e0 + d1, e1 + d1, e1 + d0, i % 2 == 0 ? color : color.Darkened(0.08f), center);
            Tri(e0 + d0, e0 + d1, e0, color.Lightened(0.15f), center);
            Tri(e1 + d0, e1 + d1, e1, color.Lightened(0.15f), center);
        }
    }

    /// <summary>Appends the collected triangles as a new surface of <paramref name="mesh"/>.</summary>
    public void CommitTo(ArrayMesh mesh, Material? material)
    {
        if (_v.Count == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _n.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        if (material is not null) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
    }

    public ArrayMesh ToMesh(Material? material)
    {
        var mesh = new ArrayMesh();
        CommitTo(mesh, material);
        return mesh;
    }
}

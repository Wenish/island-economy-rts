using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Meshes of the world effects: flames on burning buildings, the plague banner, gulls. Movement is in the
/// shaders.</summary>
public static class EffectMeshes
{
    private static readonly Dictionary<ArrayMesh, (ArrayMesh Flames, Vector3[] Points)> Fires = new();
    private static ArrayMesh? _plague, _gull;

    /// <summary>Flames that stand on the roofs of <paramref name="building"/>.</summary>
    public static ArrayMesh FlamesOn(ArrayMesh building, int width, int height) => Fire(building, width, height).Flames;

    /// <summary>The highest seats of the fire, where dark smoke rises.</summary>
    public static IReadOnlyList<Vector3> FireSmoke(ArrayMesh building, int width, int height) => Fire(building, width, height).Points;

    private static (ArrayMesh Flames, Vector3[] Points) Fire(ArrayMesh building, int width, int height)
    {
        if (Fires.TryGetValue(building, out var known)) return known;
        var faces = building.GetFaces();
        var seats = new List<Vector3>();
        var body = Body(building, width, height).Grow(-0.12f);
        var (nx, nz) = (width * 4, height * 4);
        for (var i = 0; i < nx; i++)
        for (var j = 0; j < nz; j++)
        {
            var x = (i + 0.2f + 0.6f * TerrainHeights.Hash01(i, j, 31)) / nx * width - width / 2f;
            var z = (j + 0.2f + 0.6f * TerrainHeights.Hash01(i, j, 32)) / nz * height - height / 2f;
            if (body.HasPoint(new Vector2(x, z)) && TopAt(faces, x, z) is var y and > 0.35f) seats.Add(new Vector3(x, y, z));
        }
        // Few large fires read as one blaze. The highest seats always burn, the others are spread over the whole roof.
        seats.Sort((a, b) => b.Y.CompareTo(a.Y));
        // Trees and sheds in the yard do not burn.
        if (seats.Count > 0 && seats[seats.Count / 2].Y * 0.62f is var roof) seats.RemoveAll(s => s.Y < roof);
        var fires = Math.Min(4 + width * height, MaxFires);
        var chosen = new List<Vector3>();
        foreach (var seat in seats.Take(2).Concat(seats.Skip(2).Select((s, i) => (Seat: s, Order: TerrainHeights.Hash01(i, width, 36))).OrderBy(s => s.Order).Select(s => s.Seat)))
            if (chosen.Count < fires && chosen.All(c => c.DistanceSquaredTo(seat) > 0.17f)) chosen.Add(seat);
        var burning = chosen.OrderByDescending(s => s.Y).ToArray();
        if (burning.Length == 0) burning = [new Vector3(0, 0.05f, 0)];
        var flames = Blazes(burning.Select((seat, i) => (seat - new Vector3(0, 0.05f, 0), 0.42f + 0.44f * TerrainHeights.Hash01(i, width, 33), TerrainHeights.Hash01(i, height, 34))));
        return Fires[building] = (flames, burning.Take(Math.Max(2, width * height / 2)).Take(6).ToArray());
    }

    /// <summary>Ground rectangle of the building itself, without yard, fences, trees and flag poles: the middle 94 % of the
    /// face area above 0.4.</summary>
    public static Rect2 Body(ArrayMesh building, int width, int height)
    {
        var faces = building.GetFaces().AsSpan();
        var (xs, zs, total) = (new List<(float At, float Area)>(), new List<(float At, float Area)>(), 0f);
        for (var i = 0; i + 2 < faces.Length; i += 3)
        {
            var (a, b, c) = (faces[i], faces[i + 1], faces[i + 2]);
            if ((a.Y + b.Y + c.Y) / 3f < 0.4f) continue;
            var area = (b - a).Cross(c - a).Length() / 6f;
            total += area * 3f;
            foreach (var p in new[] { a, b, c })
            {
                xs.Add((p.X, area));
                zs.Add((p.Z, area));
            }
        }
        if (total < 0.2f) return new Rect2(-width / 2f + 0.12f, -height / 2f + 0.12f, width - 0.24f, height - 0.24f);
        var (x0, x1) = Range(xs);
        var (z0, z1) = Range(zs);
        return new Rect2(x0, z0, x1 - x0, z1 - z0);

        (float From, float To) Range(List<(float At, float Area)> list)
        {
            list.Sort((p, q) => p.At.CompareTo(q.At));
            var (sum, from, to) = (0f, list[0].At, list[^1].At);
            foreach (var (at, area) in list)
            {
                if (sum < total * 0.03f) from = at;
                sum += area;
                if (sum > total * 0.97f)
                {
                    to = at;
                    break;
                }
            }
            return (from, to);
        }
    }

    /// <summary>Fires at free places, also for ships (DD-157) and camp fires. Size = about the height of the fire.</summary>
    public static ArrayMesh Blazes(IEnumerable<(Vector3 Foot, float Size, float Seed)> fires)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Aabb? bounds = null;
        foreach (var (foot, size, seed) in fires)
        {
            Blaze(tool, foot, size, seed);
            // The shader lifts the lumps far above the mesh.
            var reach = new Aabb(foot - new Vector3(1f, 0.5f, 1f) * size, new Vector3(2f, 2.8f, 2f) * size);
            bounds = bounds?.Merge(reach) ?? reach;
        }
        tool.SetMaterial(Materials.Flame);
        var mesh = tool.Commit();
        if (bounds is { } box) mesh.CustomAabb = box;
        return mesh;
    }

    /// <summary>Highest point of the model above (x, z), 0 without a face.</summary>
    private static float TopAt(Vector3[] faces, float x, float z)
    {
        var top = 0f;
        for (var i = 0; i + 2 < faces.Length; i += 3)
        {
            var (a, b, c) = (faces[i], faces[i + 1], faces[i + 2]);
            var d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Mathf.Abs(d) < 1e-6f) continue;
            var u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
            var v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            top = Mathf.Max(top, u * a.Y + v * b.Y + (1 - u - v) * c.Y);
        }
        return top;
    }

    /// <summary>Fires of one building, a limit for its triangles.</summary>
    private const int MaxFires = 14;
    private const int Embers = 2, Lumps = 6, Sparks = 2;

    /// <summary>One fire: embers that stay, lumps of flame that rise and a few sparks. <c>flame.gdshader</c> places and moves them, the mesh
    /// only says which lump a vertex belongs to.</summary>
    private static void Blaze(SurfaceTool tool, Vector3 foot, float size, float seed)
    {
        for (var i = 0; i < Embers; i++) Lump(1, i / (float)Embers, 0);
        for (var i = 0; i < Lumps; i++) Lump(1, i / (float)Lumps, 1);
        for (var i = 0; i < Sparks; i++) Lump(0, (i + 0.3f) / Sparks, 2);

        void Lump(int detail, float place, int kind)
        {
            var (points, tris) = MeshKit.Sphere(detail);
            // Godot draws clockwise faces.
            for (var i = 0; i < tris.Length; i += 3)
                foreach (var corner in new[] { tris[i], tris[i + 2], tris[i + 1] })
                {
                    tool.SetNormal(points[corner]);
                    tool.SetUV(new Vector2(place, seed));
                    tool.SetUV2(new Vector2(size, kind));
                    tool.AddVertex(foot + points[corner] * size);
                }
        }
    }

    /// <summary>Plague sign on the ridge of an infected house: black cloth with a skull on a tarred pole.</summary>
    public static ArrayMesh Plague()
    {
        if (_plague is not null) return _plague;
        var k = new MeshKit();
        k.Cylinder(new Vector3(0, -0.35f, 0), 0.026f, 1.15f, S.Tarred.On(Surface.Plain), 6);
        k.Lump(new Vector3(0, 0.83f, 0), new Vector3(0.045f, 0.045f, 0.045f), S.Bone);
        k.Box(new Vector3(0.20f, 0.71f, 0), new Vector3(0.46f, 0.03f, 0.03f), S.Tarred.On(Surface.Plain));
        k.Box(new Vector3(0.22f, 0.22f, 0), new Vector3(0.38f, 0.49f, 0.02f), S.PlagueCloth);
        foreach (var side in new[] { 1f, -1f }) // skull on both sides
        {
            k.Lump(new Vector3(0.22f, 0.52f, side * 0.012f), new Vector3(0.105f, 0.095f, 0.03f), S.Bone);
            k.Box(new Vector3(0.22f, 0.385f, side * 0.016f), new Vector3(0.10f, 0.07f, 0.03f), S.Bone);
            foreach (var x in new[] { -0.042f, 0.042f }) k.Lump(new Vector3(0.22f + x, 0.51f, side * 0.040f), new Vector3(0.026f, 0.028f, 0.012f), S.PlagueCloth.On(Surface.Plain));
        }
        return _plague = k.ToMesh(Materials.Painted);
    }

    /// <summary>Gull with spread wings, head towards +Z, span about 0.5.</summary>
    public static ArrayMesh Gull()
    {
        if (_gull is not null) return _gull;
        var k = new MeshKit();
        k.Lump(Vector3.Zero, new Vector3(0.042f, 0.036f, 0.105f), S.GullWhite, 0, 0f);
        k.Lump(new Vector3(0, 0.022f, 0.105f), new Vector3(0.028f, 0.028f, 0.034f), S.GullWhite, 0, 0f);
        k.TriFacing(new Vector3(-0.012f, 0.02f, 0.130f), new Vector3(0.012f, 0.02f, 0.130f), new Vector3(0, 0.012f, 0.172f), S.Ochre, Vector3.Up);
        k.TriFacing(new Vector3(0, 0.005f, -0.07f), new Vector3(-0.045f, 0.005f, -0.165f), new Vector3(0.045f, 0.005f, -0.165f), S.GullWhite, Vector3.Up);
        foreach (var s in new[] { -1f, 1f })
        {
            k.QuadFacing(new Vector3(s * 0.02f, 0.015f, 0.06f), new Vector3(s * 0.15f, 0.015f, 0.075f), new Vector3(s * 0.15f, 0.015f, -0.005f), new Vector3(s * 0.02f, 0.015f, -0.045f), S.GullWing, Vector3.Up);
            k.QuadFacing(new Vector3(s * 0.15f, 0.015f, 0.075f), new Vector3(s * 0.24f, 0.015f, 0.035f), new Vector3(s * 0.225f, 0.015f, -0.005f), new Vector3(s * 0.15f, 0.015f, -0.005f), S.GullWing, Vector3.Up);
            k.TriFacing(new Vector3(s * 0.24f, 0.015f, 0.035f), new Vector3(s * 0.30f, 0.015f, -0.035f), new Vector3(s * 0.225f, 0.015f, -0.005f), S.Tarred.On(Surface.Plain), Vector3.Up);
        }
        return _gull = k.ToMesh(Materials.Gull);
    }
}

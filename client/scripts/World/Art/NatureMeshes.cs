using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Trees, bushes, stones, meadow details and crops, drawn as MultiMeshes. Leaves use
/// <see cref="Surface.InstanceFoliage"/>: the mesh is white (or grey for shaded lumps) and the instance custom data
/// carries the leaf colour. Unit scale = grown size in tiles, ground at y = 0.</summary>
public static class NatureMeshes
{
    private static readonly Paint Leaves = new(Colors.White, Surface.InstanceFoliage);
    private static readonly Dictionary<string, ArrayMesh> Cache = new(StringComparer.Ordinal);

    private static ArrayMesh Get(string key, Action<MeshKit> build, bool detail = false, float shade = 0f)
    {
        if (Cache.TryGetValue(key, out var mesh)) return mesh;
        var k = new MeshKit { Upright = true };
        build(k);
        mesh = k.ToMesh(detail ? Materials.MeadowDetail : Materials.Painted);
        if (shade > 0f) AddShade(mesh, shade);
        return Cache[key] = mesh;
    }

    /// <summary>Soft dark spot on the ground (DD-177): two triangles in the same mesh, so it costs no instances and goes wherever the thing goes.</summary>
    private static void AddShade(ArrayMesh mesh, float radius)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-radius, 0, -radius), new(radius, 0, -radius), new(radius, 0, radius), new(-radius, 0, radius) };
        arrays[(int)Mesh.ArrayType.TexUV] = new Vector2[] { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, Materials.ContactShade);
    }

    public enum Tree { Round, Wide, Tall, Conifer }
    public const int TreeKinds = 4;

    /// <summary>Tree mesh. Its last level of detail is a simple crown of two lumps.</summary>
    public static ArrayMesh TreeMesh(Tree tree) => Get($"tree{tree}", k =>
    {
        Grow(k, tree, false);
        k.Simplified(0.035f, far => Grow(far, tree, true));
    });

    private static void Grow(MeshKit k, Tree tree, bool far)
    {
        switch (tree)
        {
            case Tree.Round: Crown(k, far, 0.70f, new Vector3(0.30f, 0.27f, 0.30f), 0.19f, 5, 3); break;
            case Tree.Wide: Crown(k, far, 0.60f, new Vector3(0.36f, 0.23f, 0.33f), 0.24f, 6, 11); break;
            case Tree.Tall: Crown(k, far, 0.86f, new Vector3(0.25f, 0.36f, 0.25f), 0.15f, 5, 23); break;
            default: Fir(k, far); break;
        }
    }

    /// <summary>One big lump, a ring of lower lumps and one on top; normals lean away from the crown's core.</summary>
    private static void Crown(MeshKit k, bool far, float height, Vector3 radii, float ring, int lumps, int seed)
    {
        var core = new Vector3(0, height - radii.Y * 0.45f, 0);
        if (far)
        {
            k.Lump(new Vector3(0, height, 0), radii * 1.22f, Leaves, 0, 0.12f, seed, core);
            k.Lump(new Vector3(ring * 0.5f, height + radii.Y * 0.55f, -ring * 0.2f), radii * 0.72f, Leaves, 0, 0.12f, seed + 1, core);
            return;
        }
        k.Cylinder(Vector3.Zero, 0.060f, height * 0.78f, S.Wood, 5, 0.042f);
        k.Lump(new Vector3(0, height, 0), radii, Leaves, 1, 0.13f, seed, core);
        for (var i = 0; i < lumps; i++)
        {
            var a = Mathf.Tau * (i + 0.35f * TerrainHeights.Hash01(i, seed, 1)) / lumps;
            var size = 0.60f + 0.16f * TerrainHeights.Hash01(i, seed, 2);
            var y = height - radii.Y * (0.42f - 0.55f * TerrainHeights.Hash01(i, seed, 3));
            k.Lump(new Vector3(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring), radii * size, Leaves.Darkened(0.10f * TerrainHeights.Hash01(i, seed, 4)), i % 2 == 0 ? 1 : 0, 0.12f, seed + i + 1, core);
        }
        k.Lump(new Vector3(-ring * 0.25f, height + radii.Y * 0.68f, ring * 0.15f), radii * 0.60f, Leaves, 1, 0.12f, seed + 9, core);
    }

    /// <summary>Stylised fir: three skirts of drooping branches with a jagged hem.</summary>
    private static void Fir(MeshKit k, bool far)
    {
        if (!far) k.Cylinder(Vector3.Zero, 0.055f, 0.24f, S.WoodDark, 5);
        var skirts = far ? 2 : 4;
        for (var s = 0; s < skirts; s++)
        {
            var t = s / (float)skirts;
            var y = 0.16f + t * 0.80f;
            var r = Mathf.Lerp(0.33f, 0.12f, t);
            var h = Mathf.Lerp(0.46f, 0.34f, t);
            Skirt(k, y, r, h, far ? 6 : 9, s, Leaves.Darkened(0.05f * (skirts - s)));
        }
    }

    private static void Skirt(MeshKit k, float y, float radius, float height, int segments, int seed, Paint paint)
    {
        var apex = new Vector3(0, y + height, 0);
        Vector3 Hem(int i, out Vector3 normal)
        {
            i %= segments;
            var a = Mathf.Tau * (i + seed * 0.37f) / segments;
            var r = radius * (i % 2 == 0 ? 1.06f : 0.82f);
            normal = new Vector3(Mathf.Cos(a), 0.55f, Mathf.Sin(a)).Normalized();
            return new Vector3(Mathf.Cos(a) * r, y - (i % 2 == 0 ? 0.035f : -0.015f), Mathf.Sin(a) * r);
        }
        for (var i = 0; i < segments; i++)
        {
            var a = Hem(i, out var na);
            var b = Hem(i + 1, out var nb);
            k.TriSmooth(a, b, apex, na, nb, (na + nb + Vector3.Up).Normalized(), paint);
            k.TriSmooth(a, b, new Vector3(0, y + 0.03f, 0), na with { Y = -0.7f }, nb with { Y = -0.7f }, Vector3.Down, paint.Darkened(0.25f));
        }
    }

    public static ArrayMesh Bush => Get("bush", k =>
    {
        var core = new Vector3(0, 0, 0);
        k.Lump(new Vector3(0, 0.09f, 0), new Vector3(0.15f, 0.13f, 0.14f), Leaves, 1, 0.12f, 5, core);
        k.Lump(new Vector3(0.12f, 0.06f, 0.05f), new Vector3(0.10f, 0.09f, 0.10f), Leaves.Darkened(0.06f), 0, 0.12f, 6, core);
        k.Lump(new Vector3(-0.09f, 0.06f, 0.09f), new Vector3(0.09f, 0.08f, 0.09f), Leaves.Darkened(0.04f), 0, 0.12f, 7, core);
    });

    /// <summary>Grass tuft of leaning blades.</summary>
    public static ArrayMesh Tuft => Get("tuft", k =>
    {
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Tau * (i + 0.5f * TerrainHeights.Hash01(i, 1, 1)) / 6f;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var side = new Vector3(-dir.Z, 0, dir.X) * 0.020f;
            var at = dir * 0.025f + Vector3.Down * 0.01f;
            var tip = at + dir * 0.065f + Vector3.Up * (0.12f + 0.05f * TerrainHeights.Hash01(i, 2, 1));
            var n = (dir * 0.25f + Vector3.Up).Normalized();
            k.TriSmooth(at - side, at + side, tip, n, n, n, Leaves);
            k.TriSmooth(at + side * 0.99f, at - side * 0.99f, tip + dir * 0.001f, -n, -n, -n, Leaves);
        }
    }, detail: true, shade: 0.12f);

    /// <summary>A few small blossoms on short stalks in one low cushion of leaves; the custom colour tints the leaves only.</summary>
    public static ArrayMesh Flowers(bool blue) => Get("flowers" + blue, k =>
    {
        k.Lump(new Vector3(0.01f, 0.004f, 0), new Vector3(0.085f, 0.030f, 0.070f), Leaves.Darkened(0.08f), 0, 0.16f, 9);
        for (var i = 0; i < 5; i++)
        {
            // Not in a ring: one in the middle, the others around it at different distances.
            var a = i * 2.4f + 0.9f * TerrainHeights.Hash01(i, 6, 1);
            var r = i == 0 ? 0.015f : 0.05f + 0.055f * TerrainHeights.Hash01(i, 5, 1);
            var at = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            var tall = 0.050f + 0.035f * TerrainHeights.Hash01(i, 7, 1);
            k.Lump(at + new Vector3(0, 0.008f, 0), new Vector3(0.036f, 0.032f, 0.036f), Leaves, 0, 0.1f, i);
            k.Cylinder(at, 0.007f, tall + 0.004f, Leaves.Darkened(0.05f), 3);
            k.Pyramid(at + new Vector3(0, tall, 0), 0.045f, 0.045f, 0.028f, i % 3 == 0 ? S.Canvas : blue ? S.FlowerBlue : S.Flower);
        }
    }, detail: true, shade: 0.17f);

    public const int BoulderKinds = 3;

    /// <summary>Chunky faceted boulder groups: one big stone with smaller ones leaning on it.</summary>
    public static ArrayMesh Boulders(int kind) => Get("boulders" + kind, k =>
    {
        switch (kind)
        {
            case 0:
                k.Stone(new Vector3(0, 0.12f, 0), new Vector3(0.36f, 0.34f, 0.30f), S.LooseStone, 3);
                k.Stone(new Vector3(0.30f, 0.06f, 0.16f), new Vector3(0.18f, 0.17f, 0.16f), S.LooseStone.Lightened(0.05f), 8);
                k.Stone(new Vector3(-0.24f, 0.04f, 0.22f), new Vector3(0.12f, 0.10f, 0.12f), S.LooseStone.Darkened(0.05f), 12);
                break;
            case 1:
                k.Stone(new Vector3(-0.08f, 0.18f, 0), new Vector3(0.26f, 0.48f, 0.25f), S.LooseStone, 21, 0.18f);
                k.Stone(new Vector3(0.18f, 0.12f, 0.12f), new Vector3(0.22f, 0.28f, 0.20f), S.LooseStone.Darkened(0.04f), 27);
                k.Stone(new Vector3(0.02f, 0.05f, 0.30f), new Vector3(0.14f, 0.11f, 0.12f), S.LooseStone.Lightened(0.06f), 33);
                break;
            default:
                k.Stone(new Vector3(0, 0.06f, 0), new Vector3(0.30f, 0.20f, 0.24f), S.LooseStone.Lightened(0.03f), 41);
                k.Stone(new Vector3(0.26f, 0.03f, -0.10f), new Vector3(0.12f, 0.10f, 0.12f), S.LooseStone, 47);
                break;
        }
    });

    public static ArrayMesh Pebbles => Get("pebbles", k =>
    {
        k.Stone(new Vector3(0, 0.002f, 0), new Vector3(0.080f, 0.055f, 0.065f), S.LooseStone.Lightened(0.08f), 2);
        k.Stone(new Vector3(0.10f, -0.002f, 0.06f), new Vector3(0.045f, 0.035f, 0.045f), S.LooseStone, 4);
        k.Stone(new Vector3(-0.07f, -0.002f, 0.08f), new Vector3(0.035f, 0.03f, 0.035f), S.LooseStone.Lightened(0.04f), 6);
    }, detail: true, shade: 0.17f);

    /// <summary>Flat stone in the current, washed smooth. Its foam comes from inland_water.gdshader.</summary>
    public static ArrayMesh RiverStone => Get("riverstone", k =>
    {
        k.Stone(new Vector3(0, 0, 0), new Vector3(0.125f, 0.075f, 0.105f), S.LooseStone.Darkened(0.04f), 52, 0.12f, 1);
        k.Stone(new Vector3(0.10f, -0.01f, 0.09f), new Vector3(0.060f, 0.045f, 0.055f), S.LooseStone.Lightened(0.03f), 57, 0.14f);
    });

    /// <summary>One round stone of the gravel at the water line, a third of it in the ground. Every stone is an instance of its own: a
    /// whole patch in one mesh cannot follow the bank and looks the same everywhere (DD-177).</summary>
    public static ArrayMesh Gravel => Get("gravel", k =>
        k.Stone(new Vector3(0, 0.002f, 0), new Vector3(0.050f, 0.038f, 0.044f), S.LooseStone.Lightened(0.06f), 61, 0.16f), detail: true, shade: 0.085f);

    /// <summary>Clump of reeds: tall leaning blades, in front of them stalks with brown heads.</summary>
    public static ArrayMesh Reeds => Get("reeds", k =>
    {
        for (var i = 0; i < 20; i++)
        {
            var a = i * 2.4f;
            var r = 0.034f * Mathf.Sqrt(i);
            var at = new Vector3(Mathf.Cos(a) * r * 1.3f, 0, Mathf.Sin(a) * r * 0.8f);
            var lean = new Vector3(Mathf.Cos(a + 0.5f), 0, Mathf.Sin(a + 0.5f)) * (0.045f + 0.055f * TerrainHeights.Hash01(i, 1, 3));
            var tall = 0.40f + 0.22f * TerrainHeights.Hash01(i, 2, 3);
            var side = new Vector3(Mathf.Cos(a * 1.7f), 0, Mathf.Sin(a * 1.7f)) * 0.022f;
            var knee = at + lean * 0.35f + Vector3.Up * tall * 0.62f;
            var tip = at + lean * 1.25f + Vector3.Up * tall;
            var n = (lean * 3f + Vector3.Up).Normalized();
            var green = Leaves.Darkened(0.10f * (i % 3));
            k.TriSmooth(at - side, at + side, knee + side, n, n, n, green);
            k.TriSmooth(at - side, knee + side, knee - side, n, n, n, green);
            k.TriSmooth(knee - side, knee + side, tip, n, n, n, green);
            k.TriSmooth(at + side, at - side, knee - side, n, n, n, green);
            k.TriSmooth(at + side, knee - side, knee + side, n, n, n, green);
            k.TriSmooth(knee + side, knee - side, tip, n, n, n, green);
        }
        foreach (var (x, z, h) in new[] { (0.045f, 0.030f, 0.52f), (-0.040f, -0.030f, 0.60f) })
        {
            k.Cylinder(new Vector3(x, 0, z), 0.007f, h, Leaves.Darkened(0.05f), 4);
            k.Cylinder(new Vector3(x, h - 0.02f, z), 0.021f, 0.105f, S.Cattail, 6, 0.018f);
            k.Cylinder(new Vector3(x, h + 0.08f, z), 0.005f, 0.045f, S.Cattail.Lightened(0.2f), 4, 0.002f);
        }
    }, detail: true);

    /// <summary>Ore outcrop: a few small pieces that stick out of the rock.</summary>
    public static ArrayMesh OreVein(bool gold) => Get("ore" + gold, k =>
    {
        var ore = gold ? S.Gold : S.OreIron;
        (float X, float Z, float H, float R)[] crystals = [(0.03f, 0.02f, 0.15f, 0.085f), (-0.12f, 0.06f, 0.10f, 0.060f), (0.09f, 0.14f, 0.07f, 0.045f)];
        for (var i = 0; i < crystals.Length; i++)
        {
            var (x, z, h, r) = crystals[i];
            k.Stone(new Vector3(x, h * 0.5f, z), new Vector3(r, h * 0.55f, r), gold && i % 2 == 1 ? ore.Lightened(0.25f) : ore, 70 + i, 0.20f);
        }
    });

    // ---------------------------------------------------------------- crops (one mesh per tile, unit height = ripe)

    /// <summary>Crop stand of one whole tile (centred, 1x1). Rows run along X so neighbouring tiles line up.
    /// Fruits are only on the <paramref name="ripe"/> version.</summary>
    public static ArrayMesh Crop(string? crop, bool ripe) => Get($"crop{crop}{ripe}", k =>
    {
        switch (crop)
        {
            case "grain": Rows(4, 6, 0.05f, (x, z, h) => Ears(k, x, z, h)); break;
            case "sugarcane": Rows(3, 4, 0.10f, (x, z, h) => Cane(k, x, z, h)); break;
            case "tobacco": Rows(3, 3, 0.05f, (x, z, h) => Rosette(k, x, z, h)); break;
            case "cotton": Rows(3, 4, 0.05f, (x, z, h) => Shrub(k, x, z, 0.24f * h, 0.10f, ripe ? S.Canvas.On(Surface.Plain) : null, 5)); break;
            case "spices": Rows(3, 3, 0.05f, (x, z, h) => Shrub(k, x, z, 0.34f * h, 0.12f, ripe ? S.SpicePod : null, 5)); break;
            case "grapes": Vines(k, ripe); break;
            case "cocoa": Rows(2, 2, 0.08f, (x, z, h) => CocoaTree(k, x, z, h, ripe)); break;
            default: Rows(3, 4, 0.05f, (x, z, h) => Shrub(k, x, z, 0.28f * h, 0.10f, null, 0)); break;
        }
    });

    private static void Rows(int rows, int plants, float jitter, Action<float, float, float> plant)
    {
        for (var r = 0; r < rows; r++)
        for (var i = 0; i < plants; i++)
        {
            var x = (i + 0.5f) / plants - 0.5f + (TerrainHeights.Hash01(i, r, 41) - 0.5f) * jitter;
            var z = (r + 0.5f) / rows - 0.5f + (TerrainHeights.Hash01(i, r, 43) - 0.5f) * jitter * 0.5f;
            plant(x, z, 0.86f + 0.28f * TerrainHeights.Hash01(i, r, 47));
        }
    }

    private static void Ears(MeshKit k, float x, float z, float h)
    {
        k.Cylinder(new Vector3(x, 0, z), 0.050f, 0.20f * h, Leaves.Darkened(0.16f), 5, 0.085f);
        k.Cylinder(new Vector3(x, 0.20f * h, z), 0.088f, 0.12f * h, Leaves, 5, 0.030f);
    }

    private static void Cane(MeshKit k, float x, float z, float h)
    {
        k.Cylinder(new Vector3(x, 0, z), 0.024f, 0.58f * h, Leaves.Darkened(0.12f), 4, 0.018f);
        for (var i = 0; i < 4; i++)
        {
            var a = Mathf.Tau * i / 4f + x * 9f;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var side = new Vector3(-d.Z, 0, d.X) * 0.030f;
            var from = new Vector3(x, (0.40f + 0.05f * i) * h, z);
            var tip = from + d * 0.15f + Vector3.Up * 0.12f;
            var n = (Vector3.Up + d * 0.3f).Normalized();
            k.TriSmooth(from - side, from + side, tip, n, n, n, Leaves);
            k.TriSmooth(from - side, from + side, tip + Vector3.Down * 0.002f, -n, -n, -n, Leaves.Darkened(0.2f));
        }
    }

    private static void Rosette(MeshKit k, float x, float z, float h)
    {
        for (var layer = 0; layer < 2; layer++)
        for (var i = 0; i < 5; i++)
        {
            var a = Mathf.Tau * (i + layer * 0.5f) / 5f;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var side = new Vector3(-d.Z, 0, d.X) * 0.050f;
            var root = new Vector3(x, (0.05f + 0.13f * layer) * h, z);
            var mid = root + d * 0.075f + Vector3.Up * 0.075f * h;
            var tip = root + d * (0.155f - 0.04f * layer) + Vector3.Up * 0.055f * h;
            var n = (Vector3.Up + d * 0.35f).Normalized();
            k.TriSmooth(root, mid - side, mid + side, n, n, n, Leaves.Darkened(0.10f));
            k.TriSmooth(mid - side, mid + side, tip, n, n, n, Leaves);
        }
        k.Lump(new Vector3(x, 0.26f * h, z), new Vector3(0.035f, 0.05f, 0.035f), Leaves.Lightened(0f), 0);
    }

    private static void Shrub(MeshKit k, float x, float z, float height, float radius, Paint? fruit, int fruits)
    {
        var core = new Vector3(x, 0, z);
        k.Lump(new Vector3(x, height * 0.55f, z), new Vector3(radius, height * 0.55f, radius), Leaves, 0, 0.14f, 1 + (int)(x * 40 + z * 90), core);
        if (fruit is not { } paint) return;
        for (var i = 0; i < fruits; i++)
        {
            var a = Mathf.Tau * i / fruits + x * 7f;
            var y = height * (i % 2 == 0 ? 0.95f : 0.62f);
            var r = radius * (i % 2 == 0 ? 0.45f : 0.98f);
            k.Lump(new Vector3(x + Mathf.Cos(a) * r, y, z + Mathf.Sin(a) * r), Vector3.One * 0.030f, paint, 0, 0f);
        }
    }

    private static void Vines(MeshKit k, bool ripe)
    {
        for (var r = 0; r < 2; r++)
        {
            var z = -0.25f + 0.5f * r;
            for (var p = 0; p < 2; p++) k.Box(new Vector3(-0.25f + 0.5f * p, 0, z), new Vector3(0.035f, 0.36f, 0.035f), S.WoodDark);
            k.Box(new Vector3(0, 0.31f, z), new Vector3(1f, 0.018f, 0.018f), S.Wood);
            for (var i = 0; i < 5; i++)
            {
                var x = -0.4f + 0.2f * i;
                k.Lump(new Vector3(x, 0.25f + 0.04f * (i % 2), z), new Vector3(0.115f, 0.115f, 0.085f), Leaves, 0, 0.16f, i + r * 7);
                if (!ripe) continue;
                foreach (var s in new[] { -1f, 1f })
                    k.Pyramid(new Vector3(x + 0.03f * s, 0.21f, z + 0.085f * s), 0.055f, 0.055f, -0.085f, S.Grape);
            }
        }
    }

    private static void CocoaTree(MeshKit k, float x, float z, float h, bool ripe)
    {
        k.Cylinder(new Vector3(x, 0, z), 0.030f, 0.34f * h, S.Wood, 5, 0.022f);
        var core = new Vector3(x, 0.34f * h, z);
        k.Lump(new Vector3(x, 0.48f * h, z), new Vector3(0.20f, 0.16f, 0.20f), Leaves, 1, 0.13f, 5, core);
        k.Lump(new Vector3(x + 0.05f, 0.62f * h, z - 0.03f), new Vector3(0.12f, 0.10f, 0.12f), Leaves, 0, 0.13f, 6, core);
        if (!ripe) return;
        for (var i = 0; i < 5; i++)
        {
            var a = Mathf.Tau * i / 5f;
            k.Lump(new Vector3(x + Mathf.Cos(a) * 0.17f, 0.37f * h, z + Mathf.Sin(a) * 0.17f), new Vector3(0.028f, 0.05f, 0.028f), S.CocoaPod, 0, 0f);
        }
    }
}

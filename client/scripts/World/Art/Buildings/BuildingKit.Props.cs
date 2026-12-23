using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Props and yard details shared by all buildings. A figure is about 0.62 high, a barrel reaches its hip.</summary>
public sealed partial class BuildingKit
{
    /// <summary>Flagpole with the owner's flag. <paramref name="fly"/> is a direction (default +X); the footprint needs
    /// <paramref name="size"/> of free space there.</summary>
    public void Flag(Vector3 at, float pole = 1.1f, float size = 0.34f, float swallow = 0f, Vector3? fly = null)
    {
        M.Cylinder(at + new Vector3(0, at.Y < 0.1f ? -Sink : 0, 0), 0.020f, pole + (at.Y < 0.1f ? Sink : 0), S.WoodLight, 5, 0.014f);
        M.Lump(at + new Vector3(0, pole + 0.015f, 0), Vector3.One * 0.030f, S.Gold, 0, 0f);
        var top = at + new Vector3(0, pole - 0.03f, 0);
        A.Flag(top + Vector3.Down * size * 0.62f, top, (fly ?? Vector3.Right) * size, S.Cloth, swallow);
    }

    /// <summary>Long banner hanging down a wall (use inside <see cref="On(House, Side, Action)"/>).</summary>
    public void Banner(float x, float y, float w = 0.16f, float h = 0.42f)
    {
        M.Box(new Vector3(x, y, 0.035f), new Vector3(w + 0.06f, 0.022f, 0.022f), S.WoodDark);
        Vector3 a = new(x - w / 2, y, 0.035f), b = new(x + w / 2, y, 0.035f), c = new(x + w / 2, y - h, 0.045f), d = new(x - w / 2, y - h, 0.045f), tip = new(x, y - h - w * 0.45f, 0.045f);
        A.QuadFacing(a, b, c, d, S.Cloth, Vector3.Back);
        A.TriFacing(d, c, tip, S.Cloth, Vector3.Back);
        A.QuadFacing(a, b, c, d, S.Cloth.Darkened(0.2f), Vector3.Forward);
        A.TriFacing(d, c, tip, S.Cloth.Darkened(0.2f), Vector3.Forward);
    }

    public void Barrel(float x, float z, float size = 1f, float y = 0f)
    {
        var at = new Vector3(x, y, z);
        M.Cylinder(at, 0.068f * size, 0.10f * size, S.Wood, 8, 0.085f * size);
        M.Cylinder(at + new Vector3(0, 0.10f * size, 0), 0.085f * size, 0.10f * size, S.Wood, 8, 0.068f * size, S.WoodLight);
        foreach (var r in new[] { 0.045f, 0.140f }) M.Cylinder(at + new Vector3(0, r * size, 0), 0.084f * size, 0.020f * size, S.Iron, 8);
    }

    public void Crate(float x, float z, float size = 0.20f, float yaw = 0.2f, float y = 0f) => At(new Vector3(x, y, z), yaw, () =>
    {
        M.Box(Vector3.Zero, new Vector3(size, size * 0.86f, size), S.WoodLight);
        foreach (var e in new[] { 0f, 0.72f })
            M.Box(new Vector3(0, size * e, 0), new Vector3(size * 1.07f, size * 0.16f, size * 1.07f), S.Wood);
    });

    public void Sack(float x, float z, float size = 1f, Paint? paint = null, float y = 0f)
    {
        var cloth = (paint ?? S.Canvas).Darkened(0.06f).On(Surface.Plain);
        M.Lump(new Vector3(x, y + 0.075f * size, z), new Vector3(0.080f, 0.090f, 0.070f) * size, cloth, 0, 0.08f);
        M.Lump(new Vector3(x + 0.01f, y + 0.165f * size, z), new Vector3(0.030f, 0.030f, 0.030f) * size, cloth.Darkened(0.12f), 0, 0.08f);
    }

    /// <summary>Pyramid stack of logs along X.</summary>
    public void Logs(float x, float z, float length = 0.5f, int rows = 2, float yaw = 0f, float radius = 0.055f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        for (var r = 0; r < rows; r++)
        for (var i = 0; i < rows + 1 - r; i++)
            M.LogX(new Vector3((i + r) % 2 * 0.02f, radius + r * radius * 1.75f, (i - (rows - r) / 2f) * radius * 2f), radius, length, S.Wood.Darkened(0.06f * ((i + r) % 2)), 7);
    });

    /// <summary>Stack of sawn boards.</summary>
    public void Planks(float x, float z, float length = 0.55f, int layers = 3, float yaw = 0f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        for (var i = 0; i < layers; i++)
        {
            M.Box(new Vector3(0, 0.02f + i * 0.055f, 0), new Vector3(length, 0.038f, 0.22f), S.WoodLight.Darkened(0.05f * (i % 2)));
            foreach (var s in new[] { -0.32f, 0.32f }) M.Box(new Vector3(s * length, i * 0.055f, 0), new Vector3(0.03f, 0.02f, 0.24f), S.WoodDark);
        }
    });

    public void Bush(float x, float z, float size = 1f, Paint? leaf = null)
    {
        var paint = leaf ?? S.Leaf;
        var core = new Vector3(x, 0, z);
        M.Lump(new Vector3(x, 0.09f * size, z), new Vector3(0.14f, 0.13f, 0.13f) * size, paint, 1, 0.12f, 5, core);
        M.Lump(new Vector3(x + 0.10f * size, 0.055f * size, z + 0.05f * size), new Vector3(0.09f, 0.08f, 0.09f) * size, paint.Darkened(0.06f), 0, 0.12f, 6, core);
    }

    /// <summary>Clipped hedge along X.</summary>
    public void Hedge(float x, float z, float length, float yaw = 0f, float height = 0.16f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        var n = Mathf.Max(1, Mathf.RoundToInt(length / 0.15f));
        for (var i = 0; i < n; i++)
            M.Lump(new Vector3(((i + 0.5f) / n - 0.5f) * length, height * 0.5f, 0), new Vector3(length / n * 0.72f, height * 0.58f, 0.075f), S.LeafDark, 0, 0.08f, i + 1);
    });

    public void Tree(float x, float z, float size = 1f, Paint? leaf = null)
    {
        var paint = leaf ?? S.Leaf;
        var core = new Vector3(x, 0.50f * size, z);
        M.Cylinder(new Vector3(x, -Sink, z), 0.050f * size, 0.52f * size + Sink, S.Wood, 5, 0.034f * size);
        M.Lump(new Vector3(x, 0.64f * size, z), new Vector3(0.25f, 0.23f, 0.25f) * size, paint, 1, 0.13f, 3, core);
        for (var i = 0; i < 4; i++)
        {
            var a = Mathf.Tau * (i + 0.2f) / 4f;
            M.Lump(new Vector3(x + Mathf.Cos(a) * 0.17f * size, (0.55f + 0.06f * (i % 2)) * size, z + Mathf.Sin(a) * 0.17f * size), new Vector3(0.16f, 0.15f, 0.16f) * size, paint.Darkened(0.05f * (i % 3)), 0, 0.12f, i + 4, core);
        }
        M.Lump(new Vector3(x - 0.05f * size, 0.82f * size, z), new Vector3(0.15f, 0.13f, 0.15f) * size, paint, 1, 0.12f, 9, core);
    }

    /// <summary>Slim cypress for gardens of rich houses.</summary>
    public void Cypress(float x, float z, float height = 0.8f)
    {
        M.Cylinder(new Vector3(x, -0.05f, z), 0.025f, 0.14f, S.WoodDark, 5);
        M.Lump(new Vector3(x, height * 0.52f, z), new Vector3(0.095f, height * 0.48f, 0.095f), S.LeafDark, 1, 0.06f, 2, new Vector3(x, 0, z));
    }

    /// <summary>Rail fence between two points on the ground.</summary>
    public void Fence(Vector2 from, Vector2 to, float height = 0.20f, Paint? paint = null)
    {
        var d = to - from;
        var length = d.Length();
        var wood = paint ?? S.WoodLight;
        At(new Vector3((from.X + to.X) / 2, 0, (from.Y + to.Y) / 2), -Mathf.Atan2(d.Y, d.X), () =>
        {
            var n = Mathf.Max(1, Mathf.RoundToInt(length / 0.30f));
            for (var i = 0; i <= n; i++)
                M.Box(new Vector3((i / (float)n - 0.5f) * (length - 0.05f), -Sink, 0), new Vector3(0.042f, height + Sink + 0.02f * (i % 2), 0.042f), wood);
            foreach (var y in new[] { 0.42f, 0.80f })
                M.Box(new Vector3(0, height * y, 0), new Vector3(length - 0.03f, 0.028f, 0.022f), wood.Darkened(0.06f));
        });
    }

    /// <summary>Low dry-stone wall.</summary>
    public void StoneWall(Vector2 from, Vector2 to, float height = 0.17f)
    {
        var d = to - from;
        At(new Vector3((from.X + to.X) / 2, 0, (from.Y + to.Y) / 2), -Mathf.Atan2(d.Y, d.X), () =>
        {
            M.Box(new Vector3(0, -Sink, 0), new Vector3(d.Length(), height + Sink, 0.09f), S.Stone);
            M.Box(new Vector3(0, height, 0), new Vector3(d.Length(), 0.03f, 0.12f), S.StoneLight.On(Surface.Plain));
        });
    }

    public void Well(float x, float z, Paint? roof = null)
    {
        M.Cylinder(new Vector3(x, -Sink, z), 0.17f, 0.17f + Sink, S.Stone, 9, 0.16f, S.StoneLight.On(Surface.Plain));
        M.Cylinder(new Vector3(x, 0.165f, z), 0.115f, 0.012f, S.Pool.Darkened(0.35f).On(Surface.Plain), 9);
        foreach (var s in new[] { -1f, 1f }) M.Box(new Vector3(x + s * 0.14f, 0, z), new Vector3(0.032f, 0.44f, 0.032f), S.Wood);
        M.LogX(new Vector3(x, 0.36f, z), 0.024f, 0.26f, S.WoodDark, 5);
        GableRoof(new Vector3(x, 0.42f, z), 0.30f, 0.22f, 0.15f, roof ?? S.RoofShingle, S.Wood, true, 0.03f, 0.03f);
    }

    public void Hay(float x, float z, float size = 1f)
    {
        M.Cylinder(new Vector3(x, 0, z), 0.17f * size, 0.16f * size, S.Straw, 9, 0.18f * size);
        M.Cylinder(new Vector3(x, 0.16f * size, z), 0.19f * size, 0.22f * size, S.Straw, 9, 0.02f);
        M.Cylinder(new Vector3(x, 0.32f * size, z), 0.012f, 0.12f * size, S.WoodDark, 4);
    }

    public void Bench(float x, float z, float length = 0.34f, float yaw = 0f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        M.Box(new Vector3(0, 0.085f, 0), new Vector3(length, 0.026f, 0.09f), S.WoodLight);
        foreach (var s in new[] { -0.36f, 0.36f }) M.Box(new Vector3(s * length, 0, 0), new Vector3(0.03f, 0.085f, 0.075f), S.WoodDark);
    });

    public void Table(float x, float z, float length = 0.34f, float yaw = 0f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        M.Box(new Vector3(0, 0.15f, 0), new Vector3(length, 0.030f, 0.17f), S.WoodLight);
        foreach (var s in new[] { -0.36f, 0.36f }) M.Box(new Vector3(s * length, 0, 0), new Vector3(0.032f, 0.15f, 0.13f), S.WoodDark);
    });

    /// <summary>Two-wheeled hand cart with an optional load.</summary>
    public void HandCart(float x, float z, float yaw = 0f, Action? load = null) => At(new Vector3(x, 0, z), yaw, () =>
    {
        M.Box(new Vector3(0, 0.095f, 0), new Vector3(0.36f, 0.035f, 0.22f), S.Wood);
        foreach (var s in new[] { -1f, 1f })
        {
            M.Box(new Vector3(0, 0.13f, s * 0.10f), new Vector3(0.36f, 0.065f, 0.018f), S.WoodLight);
            M.Box(new Vector3(-0.28f, 0.11f, s * 0.07f), new Vector3(0.24f, 0.020f, 0.020f), S.WoodDark);
            Wheel(new Vector3(0.05f, 0.085f, s * 0.13f), 0.085f);
        }
        load?.Invoke();
    });

    /// <summary>Spoked wheel standing in the XY plane.</summary>
    public void Wheel(Vector3 center, float radius)
    {
        const int n = 10;
        for (var i = 0; i < n; i++)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            Vector3 p = new(Mathf.Cos(a0), Mathf.Sin(a0), 0), q = new(Mathf.Cos(a1), Mathf.Sin(a1), 0);
            var t = new Vector3(0, 0, 0.014f);
            foreach (var s in new[] { -1f, 1f })
                M.QuadFacing(center + p * radius + t * s, center + q * radius + t * s, center + q * radius * 0.72f + t * s, center + p * radius * 0.72f + t * s, S.WoodDark, new Vector3(0, 0, s));
            M.Quad(center + p * radius - t, center + q * radius - t, center + q * radius + t, center + p * radius + t, S.WoodDark, center);
        }
        M.Box(center + new Vector3(0, -radius * 0.8f, 0), new Vector3(0.022f, radius * 1.6f, 0.016f), S.Wood);
        M.Box(center + new Vector3(0, -0.011f, 0), new Vector3(radius * 1.6f, 0.022f, 0.016f), S.Wood);
    }

    /// <summary>Anvil on a wooden block.</summary>
    public void Anvil(float x, float z)
    {
        M.Cylinder(new Vector3(x, 0, z), 0.065f, 0.11f, S.Wood, 7);
        M.Box(new Vector3(x, 0.11f, z), new Vector3(0.07f, 0.04f, 0.05f), S.Iron);
        M.Box(new Vector3(x + 0.015f, 0.15f, z), new Vector3(0.17f, 0.045f, 0.065f), S.Steel);
    }

    /// <summary>Loose stones in the grass (dresses corners of a building).</summary>
    public void Stones(float x, float z, float size = 1f, Paint? paint = null)
    {
        var p = paint ?? S.Boulder;
        M.Stone(new Vector3(x, 0.03f * size, z), new Vector3(0.10f, 0.08f, 0.09f) * size, p, 3);
        M.Stone(new Vector3(x + 0.12f * size, 0.02f * size, z + 0.05f * size), new Vector3(0.06f, 0.05f, 0.06f) * size, p.Lightened(0.06f), 5);
    }

    /// <summary>Vegetable bed: soil with rows of small plants.</summary>
    public void Bed(float x, float z, float sx, float sz, Paint? plant = null)
    {
        M.Box(new Vector3(x, -0.05f, z), new Vector3(sx, 0.085f, sz), S.WoodDark, S.SoilPatch);
        var nx = Mathf.Max(1, Mathf.RoundToInt(sx / 0.12f));
        var nz = Mathf.Max(1, Mathf.RoundToInt(sz / 0.12f));
        for (var j = 0; j < nz; j++)
        for (var i = 0; i < nx; i++)
            M.Lump(new Vector3(x + ((i + 0.5f) / nx - 0.5f) * sx * 0.92f, 0.055f, z + ((j + 0.5f) / nz - 0.5f) * sz * 0.92f), new Vector3(0.040f, 0.045f, 0.040f), plant ?? S.LeafSun, 0, 0.14f, i + j * 7);
    }

    /// <summary>Lantern on a post (streets, squares, docks).</summary>
    public void LampPost(float x, float z, float height = 0.52f)
    {
        M.Box(new Vector3(x, -Sink, z), new Vector3(0.034f, height + Sink, 0.034f), S.WoodDark);
        M.Box(new Vector3(x, height, z), new Vector3(0.060f, 0.080f, 0.060f), S.Lantern);
        M.Pyramid(new Vector3(x, height + 0.080f, z), 0.095f, 0.095f, 0.050f, S.Iron);
    }

    /// <summary>Square beam between two points (jibs, braces, masts, ropes).</summary>
    public void Strut(Vector3 from, Vector3 to, float thickness, Paint paint)
    {
        var d = (to - from).Normalized();
        var side = Mathf.Abs(d.Y) > 0.95f ? Vector3.Right : d.Cross(Vector3.Up).Normalized();
        var up = side.Cross(d).Normalized();
        var mid = (from + to) / 2f;
        Vector3 s = side * thickness / 2f, u = up * thickness / 2f;
        Vector3[] c = [s + u, -s + u, -s - u, s - u];
        for (var i = 0; i < 4; i++)
        {
            var j = (i + 1) % 4;
            M.Quad(from + c[i], from + c[j], to + c[j], to + c[i], paint, mid);
        }
        M.Quad(from + c[0], from + c[1], from + c[2], from + c[3], paint, mid);
        M.Quad(to + c[0], to + c[1], to + c[2], to + c[3], paint, mid);
    }

    // ---------------------------------------------------------------- workshops

    /// <summary>Open shed: posts, beams and a gable roof without walls. Work and goods below stay visible.</summary>
    public void OpenShed(Vector3 at, float sx, float sz, float post, float roof, Paint roofPaint, bool ridgeX = true, Paint? gable = null, int bays = 2, float eave = 0.07f)
    {
        for (var i = 0; i <= bays; i++)
        foreach (var s in new[] { -1f, 1f })
        {
            var along = (i / (float)bays - 0.5f) * ((ridgeX ? sx : sz) - 0.06f);
            var across = s * ((ridgeX ? sz : sx) / 2f - 0.03f);
            M.Box(at + new Vector3(ridgeX ? along : across, -Sink, ridgeX ? across : along), new Vector3(0.055f, post + Sink, 0.055f), S.TimberFrame);
        }
        foreach (var s in new[] { -1f, 1f })
        {
            M.Box(at + new Vector3(0, post - 0.055f, s * (sz / 2f - 0.03f)), new Vector3(sx, 0.055f, 0.050f), S.TimberFrame);
            M.Box(at + new Vector3(s * (sx / 2f - 0.03f), post - 0.055f, 0), new Vector3(0.050f, 0.055f, sz), S.TimberFrame);
        }
        GableRoof(at + new Vector3(0, post, 0), sx, sz, roof, roofPaint, gable ?? S.Wood, ridgeX, eave);
    }

    /// <summary>Two posts with a bar on top. <paramref name="load"/> hangs things on it: x along the bar, y above ground.</summary>
    public void Rack(float x, float z, float length, float height, float yaw = 0f, Action? load = null) => At(new Vector3(x, 0, z), yaw, () =>
    {
        foreach (var s in new[] { -1f, 1f })
            M.Box(new Vector3(s * (length / 2f - 0.02f), -Sink, 0), new Vector3(0.042f, height + Sink + 0.03f, 0.042f), S.WoodDark);
        M.Box(new Vector3(0, height - 0.03f, 0), new Vector3(length, 0.034f, 0.034f), S.Wood);
        load?.Invoke();
    });

    /// <summary>Length of cloth hanging in the local XY plane from <paramref name="top"/> down.
    /// <paramref name="owner"/> puts it on the accent mesh.</summary>
    public void Drape(float x, float top, float w, float h, Paint paint, bool owner = false, float z = 0f, float flare = 1f)
    {
        var mesh = owner ? A : M;
        Vector3 a = new(x - w / 2, top, z + 0.020f), b = new(x + w / 2, top, z + 0.020f), c = new(x + w / 2 * flare, top - h, z + 0.035f), d = new(x - w / 2 * flare, top - h, z + 0.035f);
        var back = new Vector3(0, 0, -0.040f);
        mesh.QuadFacing(a, b, c, d, paint, Vector3.Back);
        mesh.QuadFacing(a + back, b + back, c + back * 1.6f, d + back * 1.6f, paint.Darkened(0.12f), Vector3.Forward);
        mesh.QuadFacing(a, b, b + back, a + back, paint, Vector3.Up);
    }

    /// <summary>Barrel lying on its side along local X (stacks of spirits, powder kegs).</summary>
    public void Cask(Vector3 center, float size = 1f, float yaw = 0f) => At(center, yaw, () =>
    {
        var lying = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2f), new Vector3(0.13f * size, 0, 0));
        M.Placed(lying, () =>
        {
            M.Cylinder(Vector3.Zero, 0.080f * size, 0.13f * size, S.Wood, 9, 0.100f * size);
            M.Cylinder(new Vector3(0, 0.13f * size, 0), 0.100f * size, 0.13f * size, S.Wood, 9, 0.080f * size, S.WoodLight);
            foreach (var r in new[] { 0.055f, 0.180f }) M.Cylinder(new Vector3(0, r * size, 0), 0.099f * size, 0.025f * size, S.Iron, 9);
            M.Cylinder(new Vector3(0, -0.004f, 0), 0.066f * size, 0.01f, S.WoodLight, 9);
        });
    });

    /// <summary>Heap of loose lumps: coal, ore, rubble.</summary>
    public void Heap(float x, float z, float size, Paint paint, int seed = 1)
    {
        M.Stone(new Vector3(x, 0.05f * size, z), new Vector3(0.19f, 0.15f, 0.17f) * size, paint.Darkened(0.05f), seed);
        for (var i = 0; i < 7; i++)
        {
            var a = Mathf.Tau * (i + 0.3f * (seed % 3)) / 7f;
            var r = (0.15f + 0.05f * (i % 2)) * size;
            M.Stone(new Vector3(x + Mathf.Cos(a) * r, 0.035f * size, z + Mathf.Sin(a) * r), Vector3.One * (0.070f + 0.015f * (i % 3)) * size, paint.Lightened(0.05f * (i % 3)), seed + i);
        }
        for (var i = 0; i < 3; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 3f;
            M.Stone(new Vector3(x + Mathf.Cos(a) * 0.07f * size, 0.15f * size, z + Mathf.Sin(a) * 0.07f * size), Vector3.One * 0.075f * size, paint.Lightened(0.06f * i), seed + 9 + i);
        }
    }

    /// <summary>Grindstone in a wooden frame.</summary>
    public void Grindstone(float x, float z, float yaw = 0f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        foreach (var s in new[] { -1f, 1f })
        {
            M.Box(new Vector3(0, 0.105f, s * 0.065f), new Vector3(0.36f, 0.036f, 0.030f), S.WoodLight);
            foreach (var x in new[] { -0.15f, 0.15f }) M.Box(new Vector3(x, 0, s * 0.065f), new Vector3(0.034f, 0.11f, 0.032f), S.Wood);
        }
        M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0, 0.155f, -0.035f)), () => M.Cylinder(Vector3.Zero, 0.145f, 0.070f, S.Stone.On(Surface.Plain), 14));
        M.Box(new Vector3(0, 0.140f, 0), new Vector3(0.034f, 0.034f, 0.20f), S.Iron);
        M.Box(new Vector3(0, 0.075f, 0.10f), new Vector3(0.024f, 0.09f, 0.022f), S.Iron);
    });

    /// <summary>Cannon along +X on a wheeled carriage, about 0.62 long.</summary>
    public void Cannon(float x, float z, float yaw = 0f, float size = 1f, Paint? barrel = null) => At(new Vector3(x, 0, z), yaw, () =>
    {
        var metal = barrel ?? S.Bronze;
        foreach (var s in new[] { -1f, 1f })
        {
            M.Box(new Vector3(-0.04f, 0.075f, s * 0.075f) * size, new Vector3(0.36f, 0.095f, 0.035f) * size, S.Wood);
            Wheel(new Vector3(0.07f, 0.095f, s * 0.115f) * size, 0.095f * size);
            Wheel(new Vector3(-0.16f, 0.070f, s * 0.115f) * size, 0.070f * size);
        }
        M.Box(new Vector3(-0.04f, 0.070f, 0) * size, new Vector3(0.34f, 0.035f, 0.13f) * size, S.WoodDark);
        CannonBarrel(new Vector3(-0.24f, 0.195f, 0) * size, 0.58f * size, metal);
    });

    /// <summary>Cannon tube from <paramref name="from"/> (breech) along local +X, slightly raised.</summary>
    public void CannonBarrel(Vector3 from, float length, Paint metal) =>
        M.Placed(new Transform3D(new Basis(Vector3.Back, -Mathf.Pi / 2f + 0.07f), from), () =>
        {
            M.Lump(new Vector3(0, -0.02f, 0) * length, Vector3.One * 0.055f * length, metal, 0, 0f);
            M.Cylinder(Vector3.Zero, 0.125f * length, length * 0.40f, metal, 9, 0.105f * length);
            M.Cylinder(new Vector3(0, length * 0.38f, 0), 0.098f * length, length * 0.56f, metal, 9, 0.072f * length);
            foreach (var (y, r) in new[] { (0.02f, 0.140f), (0.37f, 0.122f), (0.90f, 0.100f) }) M.Cylinder(new Vector3(0, y, 0) * length, r * length, 0.055f * length, metal.Darkened(0.12f), 9);
            M.Cylinder(new Vector3(0, length * 0.956f, 0), 0.050f * length, 0.004f, S.Char.On(Surface.Plain), 7);
        });

    // ---------------------------------------------------------------- farms, mills and mines

    /// <summary>Round woven tray with a flat layer of goods. <paramref name="y"/> is the height of its underside.</summary>
    public void Tray(float x, float z, float radius, Paint goods, float y = 0f)
    {
        M.Cylinder(new Vector3(x, y, z), radius * 0.92f, 0.035f, S.Straw.Darkened(0.18f).On(Surface.Plain), 11, radius);
        M.Cylinder(new Vector3(x, y + 0.030f, z), radius * 0.84f, 0.024f, goods, 11, radius * 0.62f);
    }

    /// <summary>Woven basket heaped with goods.</summary>
    public void Basket(float x, float z, float size, Paint goods, float y = 0f)
    {
        M.Cylinder(new Vector3(x, y, z), 0.085f * size, 0.12f * size, S.Straw.Darkened(0.12f), 9, 0.115f * size);
        M.Lump(new Vector3(x, y + 0.13f * size, z), new Vector3(0.105f, 0.060f, 0.105f) * size, goods, 1, 0.10f);
    }

    /// <summary>Cow about 0.4 long, looking along local +X.</summary>
    public void Cow(float x, float z, float yaw, Paint coat, Paint? patches = null, bool grazing = false) => At(new Vector3(x, 0, z), yaw, () =>
    {
        foreach (var (lx, lz) in new[] { (-0.105f, -0.050f), (0.105f, -0.050f), (-0.105f, 0.050f), (0.105f, 0.050f) })
            M.Box(new Vector3(lx, -0.02f, lz), new Vector3(0.042f, 0.14f, 0.042f), coat.Darkened(0.18f));
        M.Box(new Vector3(0, 0.105f, 0), new Vector3(0.29f, 0.135f, 0.150f), coat);
        M.Lump(new Vector3(0, 0.185f, 0), new Vector3(0.185f, 0.085f, 0.100f), coat, 1, 0.04f);
        if (patches is { } patch)
        {
            M.Lump(new Vector3(-0.055f, 0.205f, 0.012f), new Vector3(0.080f, 0.075f, 0.098f), patch, 0, 0.10f, 2);
            M.Box(new Vector3(-0.045f, 0.125f, 0), new Vector3(0.090f, 0.085f, 0.158f), patch);
        }
        var head = grazing ? new Vector3(0.235f, 0.045f, 0) : new Vector3(0.225f, 0.200f, 0);
        Strut(new Vector3(0.12f, 0.19f, 0), head + new Vector3(-0.02f, 0.045f, 0), 0.085f, coat);
        M.Box(head, new Vector3(0.085f, 0.090f, 0.085f), coat);
        M.Box(head + new Vector3(0.055f, 0.005f, 0), new Vector3(0.055f, 0.055f, 0.070f), S.Hide.On(Surface.Plain).Darkened(0.05f));
        foreach (var s in new[] { -1f, 1f })
        {
            M.Box(head + new Vector3(-0.025f, 0.055f, s * 0.062f), new Vector3(0.026f, 0.026f, 0.050f), coat.Darkened(0.12f));
            M.Pyramid(head + new Vector3(0, 0.085f, s * 0.032f), 0.024f, 0.024f, 0.055f, S.Bone);
        }
        Strut(new Vector3(-0.175f, 0.20f, 0), new Vector3(-0.195f, 0.075f, 0), 0.022f, coat.Darkened(0.15f));
    });

    /// <summary>Turning paddle wheel with its axle along Z. <paramref name="hub"/> is the middle of the axle. Not inside
    /// <see cref="At(Vector3, float, Action)"/> or <see cref="On(House, Side, Action)"/>, the shader needs mesh coordinates.</summary>
    public void PaddleWheel(Vector3 hub, float radius, float width, int paddles = 12)
    {
        Color rim = S.WoodDark.Lightened(0.10f).Color, board = S.WoodLight.Color, spoke = S.Wood.Color;
        Vector3 P(float a, float r, float across, float z) => hub + new Vector3(Mathf.Cos(a) * r - Mathf.Sin(a) * across, Mathf.Sin(a) * r + Mathf.Cos(a) * across, z);
        void Bar(float a, float r0, float r1, float half, float z, float depth, Color color) =>
            M.RotorBar(P(a, r0, -half, z), P(a, r1, -half, z), P(a, r1, half, z), P(a, r0, half, z), depth, color, hub);
        for (var i = 0; i < paddles; i++)
        {
            float a0 = Mathf.Tau * i / paddles, a1 = Mathf.Tau * (i + 1) / paddles;
            foreach (var z in new[] { width / 2f, -width / 2f + 0.04f })
                M.RotorBar(P(a0, radius * 0.76f, 0, z), P(a1, radius * 0.76f, 0, z), P(a1, radius * 0.91f, 0, z), P(a0, radius * 0.91f, 0, z), 0.04f, i % 2 == 0 ? rim : rim.Lightened(0.06f), hub);
            Bar(a0, radius * 0.66f, radius, 0.017f, width / 2f + 0.012f, width + 0.024f, i % 2 == 0 ? board : board.Darkened(0.08f));
        }
        for (var i = 0; i < 6; i++)
            foreach (var z in new[] { width / 2f - 0.008f, -width / 2f + 0.032f })
                Bar(Mathf.Tau * i / 6f, 0f, radius * 0.80f, 0.022f, z, 0.026f, spoke);
        Bar(0, -0.075f, 0.075f, 0.075f, width / 2f + 0.030f, width + 0.06f, S.WoodDark.Color);
    }

    /// <summary>Mine cart along local X, heaped with ore.</summary>
    public void OreCart(float x, float z, float yaw, Paint ore, float y = 0f) => At(new Vector3(x, y, z), yaw, () =>
    {
        foreach (var s in new[] { -1f, 1f }) { Wheel(new Vector3(-0.09f, 0.050f, s * 0.095f), 0.050f); Wheel(new Vector3(0.09f, 0.050f, s * 0.095f), 0.050f); }
        M.TaperedBox(new Vector3(0, 0.065f, 0), new Vector2(0.26f, 0.15f), new Vector2(0.33f, 0.22f), 0.15f, S.Wood, S.WoodDark);
        M.Box(new Vector3(0, 0.195f, 0), new Vector3(0.35f, 0.030f, 0.24f), S.Iron);
        for (var i = 0; i < 5; i++)
            M.Stone(new Vector3(-0.10f + 0.05f * i, 0.225f + 0.025f * (i % 2), 0.045f * (i % 3 - 1)), new Vector3(0.080f, 0.070f, 0.075f), ore.Lightened(0.05f * (i % 3)), i + 2);
    });

    // ---------------------------------------------------------------- public buildings and monuments

    /// <summary>Round column with base and capital.</summary>
    public void Column(Vector3 at, float radius, float height, Paint? paint = null)
    {
        var stone = (paint ?? S.StoneLight).On(Surface.Plain);
        M.Box(at, new Vector3(radius * 2.7f, 0.035f, radius * 2.7f), stone.Darkened(0.06f));
        M.Cylinder(at + new Vector3(0, 0.035f, 0), radius, height - 0.080f, stone, 8, radius * 0.85f);
        M.Box(at + new Vector3(0, height - 0.045f, 0), new Vector3(radius * 2.7f, 0.045f, radius * 2.7f), stone.Lightened(0.05f));
    }

    /// <summary>Steps that descend along local +Z from a threshold of height <paramref name="top"/>.</summary>
    public void Steps(Vector3 at, float width, float top, int count = 3, float tread = 0.09f)
    {
        for (var i = 0; i < count; i++)
        {
            var depth = tread * (i + 1);
            var high = top * (count - i) / count;
            M.Box(at + new Vector3(0, -Sink, depth / 2f), new Vector3(width + 0.06f * i, high + Sink, depth), S.StoneLight.On(Surface.Plain).Darkened(0.04f * (i % 2)));
        }
    }

    /// <summary>Row of columns with entablature and pediment in front of a wall (z = 0), with steps before it.</summary>
    public void Portico(Vector3 at, float width, float depth, float height, float pediment, int columns, Paint roof, float floor = 0.10f, float radius = 0.050f)
    {
        var stone = S.StoneLight.On(Surface.Plain);
        M.Box(at + new Vector3(0, -Sink, depth / 2f), new Vector3(width + 0.04f, floor + Sink, depth), S.Stone, stone);
        Steps(at + new Vector3(0, 0, depth), width * 0.9f, floor * 0.7f, 2, 0.08f);
        for (var i = 0; i < columns; i++)
            Column(at + new Vector3((i / (columns - 1f) - 0.5f) * (width - radius * 2.7f), floor, depth - radius * 1.5f), radius, height - floor);
        M.Box(at + new Vector3(0, height, depth / 2f), new Vector3(width, 0.10f, depth), stone);
        M.Box(at + new Vector3(0, height + 0.095f, depth / 2f), new Vector3(width + 0.07f, 0.035f, depth + 0.05f), stone.Lightened(0.05f));
        GableRoof(at + new Vector3(0, height + 0.15f, depth / 2f - 0.02f), width - 0.02f, depth, pediment, roof, S.StoneLight.On(Surface.Plain), false, 0.05f, 0.03f);
    }

    /// <summary>Wall bay with a round arch, in the local XY plane: x centred, y from the ground, thickness along z.</summary>
    /// <param name="at">Middle of the bay on the ground.</param>
    /// <param name="open">Width of the opening.</param>
    /// <param name="spring">Height where the arch starts; its top is <paramref name="open"/> / 2 higher.</param>
    public void ArchBay(Vector3 at, float width, float height, float depth, float open, float spring, Paint paint, int segments = 6, float ring = 0.05f)
    {
        var pier = (width - open) / 2f;
        var sink = at.Y < 0.12f ? Sink : 0f;
        foreach (var s in new[] { -1f, 1f })
            M.Box(at + new Vector3(s * (open + pier) / 2f, -sink, 0), new Vector3(pier, height + sink, depth), paint);
        var r = open / 2f;
        var flat = paint.On(Surface.Plain);
        var core = at + new Vector3(0, height * 2f, 0);
        for (var i = 0; i < segments; i++)
        {
            float a0 = Mathf.Pi * i / segments, a1 = Mathf.Pi * (i + 1) / segments;
            Vector3 d0 = new(Mathf.Cos(a0), Mathf.Sin(a0), 0), d1 = new(Mathf.Cos(a1), Mathf.Sin(a1), 0);
            Vector3 c = at + new Vector3(0, spring, 0), p = c + d0 * r, q = c + d1 * r;
            Vector3 tp = new(p.X, at.Y + height, at.Z), tq = new(q.X, at.Y + height, at.Z);
            foreach (var s in new[] { -1f, 1f })
            {
                var z = new Vector3(0, 0, s * depth / 2f);
                M.QuadFacing(p + z, q + z, tq + z, tp + z, flat, z);
                if (ring <= 0) continue;
                var o = z + new Vector3(0, 0, s * 0.018f);
                var stone = S.StoneLight.On(Surface.Plain).Darkened(0.05f * (i % 2));
                M.QuadFacing(p + o, q + o, q + o + d1 * ring, p + o + d0 * ring, stone, z);
                M.QuadFacing(p + z + d0 * ring, q + z + d1 * ring, q + o + d1 * ring, p + o + d0 * ring, stone, d0 + d1);
            }
            var half = new Vector3(0, 0, depth / 2f + (ring > 0 ? 0.018f : 0f));
            M.QuadFacing(p - half, q - half, q + half, p + half, flat.Darkened(0.12f), -(d0 + d1));
        }
        M.QuadFacing(at + new Vector3(-r, height, -depth / 2f), at + new Vector3(r, height, -depth / 2f), at + new Vector3(r, height, depth / 2f), at + new Vector3(-r, height, depth / 2f), flat, Vector3.Up);
    }

    /// <summary>Dome with painted ribs and, on request, a small lantern with a gilded knob.</summary>
    public void Dome(Vector3 at, float radius, float height, Paint paint, int segments = 16, int rings = 5, bool lantern = true)
    {
        M.Cylinder(at + new Vector3(0, -0.035f, 0), radius * 1.05f, 0.050f, S.StoneLight.On(Surface.Plain), segments);
        for (var j = 0; j < rings; j++)
        {
            float t0 = Mathf.Pi / 2f * j / rings * 0.96f, t1 = Mathf.Pi / 2f * (j + 1) / rings * 0.96f;
            for (var i = 0; i < segments; i++)
            {
                float a0 = Mathf.Tau * i / segments, a1 = Mathf.Tau * (i + 1) / segments;
                Vector3 P(float a, float t) => at + new Vector3(Mathf.Cos(a) * Mathf.Cos(t) * radius, Mathf.Sin(t) * height, Mathf.Sin(a) * Mathf.Cos(t) * radius);
                M.Quad(P(a0, t0), P(a1, t0), P(a1, t1), P(a0, t1), i % 2 == 0 ? paint : paint.Lightened(0.08f), at);
            }
        }
        var top = at + new Vector3(0, height * 0.985f, 0);
        M.Cylinder(top, radius * 0.20f, 0.03f, S.StoneLight.On(Surface.Plain), 8);
        if (!lantern) return;
        var r = radius * 0.15f;
        M.Cylinder(top + new Vector3(0, 0.03f, 0), r, r * 1.8f, S.StoneLight.On(Surface.Plain), 8);
        M.Cylinder(top + new Vector3(0, 0.03f + r * 1.8f, 0), r * 1.35f, r * 1.5f, paint, 8, 0f);
        M.Cylinder(top + new Vector3(0, 0.02f + r * 3.2f, 0), 0.014f, 0.12f, S.Gold, 4);
        M.Lump(top + new Vector3(0, 0.13f + r * 3.2f, 0), Vector3.One * 0.034f, S.Gold, 0, 0f);
    }

    /// <summary>Stone railing with a flat handrail between two points of the same height.</summary>
    public void Balustrade(Vector3 from, Vector3 to, float height = 0.13f)
    {
        var d = to - from;
        var length = new Vector2(d.X, d.Z).Length();
        var stone = S.StoneLight.On(Surface.Plain);
        At((from + to) / 2f, -Mathf.Atan2(d.Z, d.X), () =>
        {
            var n = Mathf.Max(1, Mathf.RoundToInt(length / 0.13f));
            for (var i = 0; i <= n; i++)
            {
                var thick = i == 0 || i == n ? 0.065f : 0.038f;
                M.Box(new Vector3((i / (float)n - 0.5f) * (length - 0.05f), from.Y < 0.05f ? -Sink : 0, 0), new Vector3(thick, height + (from.Y < 0.05f ? Sink : 0), thick), stone.Darkened(0.05f));
            }
            M.Box(new Vector3(0, height - 0.005f, 0), new Vector3(length + 0.02f, 0.030f, 0.075f), stone);
        });
    }

    /// <summary>Round plate on a wall (local z = 0), facing +Z.</summary>
    public void Disc(float x, float y, float radius, float thickness, Paint paint, int segments = 14) =>
        M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(x, y, 0)), () => M.Cylinder(Vector3.Zero, radius, thickness, paint, segments));

    /// <summary>Tower clock on a wall.</summary>
    public void Clock(float x, float y, float radius)
    {
        Disc(x, y, radius * 1.22f, 0.030f, S.Gold.On(Surface.Plain).Darkened(0.18f));
        Disc(x, y, radius, 0.042f, S.Bone);
        for (var i = 0; i < 4; i++)
        {
            var a = Mathf.Tau * i / 4f;
            M.Box(new Vector3(x + Mathf.Cos(a) * radius * 0.78f, y + Mathf.Sin(a) * radius * 0.78f - radius * 0.07f, 0.044f), Vector3.One * radius * 0.15f, S.Iron.On(Surface.Plain));
        }
        Strut(new Vector3(x, y, 0.050f), new Vector3(x, y + radius * 0.72f, 0.050f), radius * 0.12f, S.Iron.On(Surface.Plain));
        Strut(new Vector3(x, y, 0.050f), new Vector3(x + radius * 0.46f, y - radius * 0.22f, 0.050f), radius * 0.15f, S.Iron.On(Surface.Plain));
    }

    /// <summary>Round church window: stone ring, coloured panes and spokes.</summary>
    public void RoseWindow(float x, float y, float radius, int petals = 8)
    {
        var stone = S.StoneLight.On(Surface.Plain);
        Disc(x, y, radius * 1.24f, 0.030f, stone, petals * 2);
        Paint[] glass = [S.ShutterBlue.On(Surface.Plain), S.FlowerBlue.On(Surface.Plain), S.ShutterBlue.On(Surface.Plain).Lightened(0.15f), S.SpicePod];
        var c = new Vector3(x, y, 0.040f);
        for (var i = 0; i < petals; i++)
        {
            float a0 = Mathf.Tau * i / petals, a1 = Mathf.Tau * (i + 1) / petals, am = (a0 + a1) / 2f;
            Vector3 D(float a) => new(Mathf.Cos(a), Mathf.Sin(a), 0);
            M.TriFacing(c, c + D(a0) * radius, c + D(am) * radius * 1.03f, glass[i % 4], Vector3.Back);
            M.TriFacing(c, c + D(am) * radius * 1.03f, c + D(a1) * radius, glass[i % 4].Lightened(0.06f), Vector3.Back);
            Strut(c, c + D(a0) * radius * 1.05f, radius * 0.11f, stone);
        }
        Disc(x, y, radius * 0.24f, 0.060f, S.Gold.On(Surface.Plain).Darkened(0.05f), 8);
    }

    /// <summary>Hanging bell; <paramref name="at"/> is its lower rim.</summary>
    public void Bell(Vector3 at, float size = 1f)
    {
        M.Cylinder(at, 0.080f * size, 0.035f * size, S.Gold.Darkened(0.12f), 9, 0.062f * size);
        M.Cylinder(at + new Vector3(0, 0.034f * size, 0), 0.060f * size, 0.085f * size, S.Gold, 9, 0.036f * size);
        M.Box(at + new Vector3(0, 0.115f * size, 0), new Vector3(0.030f, 0.045f, 0.030f) * size, S.Iron);
    }

    /// <summary>Round stone fountain with an upper bowl.</summary>
    public void Fountain(float x, float z, float radius, float y = 0f)
    {
        var stone = S.StoneLight.On(Surface.Plain);
        M.Cylinder(new Vector3(x, y - Sink, z), radius, 0.15f + Sink, S.Stone, 14, radius * 0.97f, stone);
        M.Cylinder(new Vector3(x, y + 0.147f, z), radius * 0.80f, 0.010f, S.Pool, 14);
        M.Cylinder(new Vector3(x, y + 0.10f, z), radius * 0.20f, radius * 0.62f, stone, 8, radius * 0.12f);
        M.Cylinder(new Vector3(x, y + 0.10f + radius * 0.60f, z), radius * 0.16f, 0.055f, stone, 12, radius * 0.46f, S.Pool);
        M.Cylinder(new Vector3(x, y + 0.14f + radius * 0.60f, z), radius * 0.09f, radius * 0.38f, stone, 6, radius * 0.05f);
        M.Cylinder(new Vector3(x, y + 0.13f + radius * 0.96f, z), radius * 0.08f, 0.040f, stone, 10, radius * 0.24f, S.Pool);
        for (var i = 0; i < 4; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 4f;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Strut(new Vector3(x, y + 0.15f + radius * 0.60f, z) + d * radius * 0.45f, new Vector3(x, y + 0.15f, z) + d * radius * 0.62f, 0.026f, S.Pool.On(Surface.Plain).Lightened(0.35f));
        }
    }

    /// <summary>Clipped box hedge along X for formal gardens.</summary>
    public void BoxHedge(float x, float z, float sx, float sz, float height = 0.13f) =>
        M.Box(new Vector3(x, -0.05f, z), new Vector3(sx, height + 0.05f, sz), S.LeafDark, S.Leaf);

    /// <summary>Ball tree in a stone pot.</summary>
    public void Topiary(float x, float z, float size = 1f, float y = 0f)
    {
        M.Cylinder(new Vector3(x, y - 0.04f, z), 0.060f * size, 0.10f * size + 0.04f, S.StoneLight.On(Surface.Plain), 8, 0.085f * size, S.SoilPatch);
        M.Cylinder(new Vector3(x, y + 0.09f * size, z), 0.020f * size, 0.16f * size, S.WoodDark, 5);
        M.Lump(new Vector3(x, y + 0.31f * size, z), Vector3.One * 0.115f * size, S.Leaf, 1, 0.05f);
    }

    // ---------------------------------------------------------------- fortifications

    /// <summary>Low parapet with chunky merlons and light caps between two points on top of a wall.</summary>
    public void Battlement(Vector3 from, Vector3 to, float merlon = 0.16f, float height = 0.17f, float thick = 0.10f, Paint? paint = null)
    {
        var d = to - from;
        var length = new Vector2(d.X, d.Z).Length();
        var stone = paint ?? S.Stone;
        At((from + to) / 2f, -Mathf.Atan2(d.Z, d.X), () =>
        {
            M.Box(new Vector3(0, -0.02f, 0), new Vector3(length, height * 0.36f + 0.02f, thick * 0.96f), stone.On(Surface.Plain).Darkened(0.04f));
            var n = Mathf.Max(2, Mathf.RoundToInt((length + merlon * 0.8f) / (merlon * 1.8f)));
            for (var i = 0; i < n; i++)
                Merlon(new Vector3((i / (n - 1f) - 0.5f) * (length - merlon), 0, 0), merlon, thick, height, stone);
        });
    }

    /// <summary>One merlon with a light cap.</summary>
    public void Merlon(Vector3 at, float sx, float sz, float height, Paint? paint = null)
    {
        M.Box(at + new Vector3(0, -0.02f, 0), new Vector3(sx, height - 0.01f, sz), (paint ?? S.Stone).On(Surface.Plain));
        M.Box(at + new Vector3(0, height - 0.03f, 0), new Vector3(sx + 0.02f, 0.035f, sz + 0.02f), S.StoneLight.On(Surface.Plain));
    }

    /// <summary>Round tower: dark battered base, light course, corbelled crown with merlons. <paramref name="roof"/> &gt; 0
    /// adds a slate cone on a smaller drum behind the merlons.</summary>
    public void RoundTower(Vector3 at, float radius, float height, float roof = 0f, Paint? roofPaint = null, int segments = 12, int merlons = 8)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        var sink = at.Y < 0.05f ? Sink : 0f;
        M.Cylinder(at + new Vector3(0, -sink, 0), radius * 1.15f, 0.15f + sink, S.StoneDark, segments, radius * 1.07f);
        M.Cylinder(at + new Vector3(0, 0.14f, 0), radius * 1.03f, height - 0.14f, S.Stone, segments, radius * 0.97f);
        M.Cylinder(at + new Vector3(0, height * 0.56f, 0), radius * 1.05f, 0.040f, trim, segments);
        M.Cylinder(at + new Vector3(0, height - 0.13f, 0), radius * 0.97f, 0.11f, S.StoneDark.On(Surface.Plain), segments, radius * 1.17f);
        M.Cylinder(at + new Vector3(0, height - 0.03f, 0), radius * 1.18f, 0.07f, S.Stone.On(Surface.Plain), segments, radius * 1.18f, S.Cobble);
        var step = Mathf.Tau / merlons;
        for (var i = 0; i < merlons; i++)
        {
            var a = step * (i + 0.5f);
            At(at + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius * 1.07f + new Vector3(0, height + 0.04f, 0), a, () => Merlon(Vector3.Zero, step * radius * 0.62f, radius * 0.20f, 0.15f));
        }
        if (roof <= 0) return;
        M.Cylinder(at + new Vector3(0, height, 0), radius * 0.78f, 0.24f, S.Stone, segments);
        Spire(at + new Vector3(0, height + 0.24f, 0), radius * 0.98f, roof, roofPaint ?? S.RoofSlate, segments);
    }

    /// <summary>Narrow loophole on a wall (inside <see cref="On(House, Side, Action)"/>).</summary>
    public void Loophole(float x, float y, float height = 0.17f)
    {
        M.Box(new Vector3(x, y - 0.02f, 0), new Vector3(0.10f, height + 0.04f, 0.024f), S.StoneLight.On(Surface.Plain));
        M.Box(new Vector3(x, y, 0), new Vector3(0.042f, height, 0.036f), S.Char.On(Surface.Plain));
    }

    /// <summary>Raised iron portcullis in the local XY plane; <paramref name="low"/> is the height of its spikes.</summary>
    public void Portcullis(float width, float top, float low, float z = 0f, Paint? paint = null)
    {
        var bar = paint ?? S.Iron;
        var n = Mathf.Max(3, Mathf.RoundToInt(width / 0.11f));
        for (var i = 0; i < n; i++)
            M.TaperedBox(new Vector3(((i + 0.5f) / n - 0.5f) * width, low, z), new Vector2(0.012f, 0.012f), new Vector2(0.034f, 0.030f), top - low, bar);
        for (var y = low + 0.07f; y < top - 0.02f; y += 0.11f) M.Box(new Vector3(0, y, z), new Vector3(width, 0.028f, 0.036f), bar.Darkened(0.1f));
    }

    /// <summary>Straw dummy with a painted shield for sword practice.</summary>
    public void StrawDummy(float x, float z, float yaw = 0f, float size = 1f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        M.Box(new Vector3(0, -Sink, 0), new Vector3(0.045f, 0.30f * size + Sink, 0.045f), S.WoodDark);
        M.Cylinder(new Vector3(0, 0.17f, 0) * size, 0.062f * size, 0.22f * size, S.Straw, 8, 0.090f * size);
        M.Box(new Vector3(0, 0.305f, 0) * size, new Vector3(0.38f, 0.042f, 0.042f) * size, S.Wood);
        M.Box(new Vector3(0, 0.235f, 0) * size, new Vector3(0.165f, 0.030f, 0.165f) * size, S.WoodDark.On(Surface.Plain));
        M.Lump(new Vector3(0, 0.46f, 0) * size, new Vector3(0.068f, 0.075f, 0.068f) * size, S.Straw.Darkened(0.05f).On(Surface.Plain), 0, 0.06f);
        At(new Vector3(0.15f, 0.27f, 0.035f) * size, 0, () => { Disc(0, 0, 0.080f * size, 0.022f, S.SignalRed, 9); Disc(0, 0, 0.030f * size, 0.034f, S.Gold.On(Surface.Plain), 7); });
    });

    /// <summary>Round straw target on a tripod, facing local +Z.</summary>
    public void ArcheryTarget(float x, float z, float yaw = 0f, float size = 1f) => At(new Vector3(x, 0, z), yaw, () =>
    {
        foreach (var s in new[] { -1f, 1f }) Strut(new Vector3(s * 0.15f, -0.03f, 0.05f) * size, new Vector3(s * 0.03f, 0.50f, -0.02f) * size, 0.034f, S.WoodDark);
        Strut(new Vector3(0, -0.03f, -0.20f) * size, new Vector3(0, 0.48f, -0.03f) * size, 0.034f, S.WoodDark);
        At(new Vector3(0, 0.29f, 0.015f) * size, 0, () =>
        {
            Disc(0, 0, 0.185f * size, 0.050f, S.Straw.On(Surface.Plain), 12);
            Disc(0, 0, 0.150f * size, 0.058f, S.Bone, 12);
            Disc(0, 0, 0.105f * size, 0.066f, S.SignalRed, 12);
            Disc(0, 0, 0.060f * size, 0.074f, S.Bone, 10);
            Disc(0, 0, 0.026f * size, 0.082f, S.SignalRed, 8);
            Strut(new Vector3(0.05f, 0.04f, 0.05f) * size, new Vector3(0.10f, 0.08f, 0.23f) * size, 0.016f, S.WoodLight);
        });
    });

    /// <summary>Rack with pikes, halberds and a shield in the owner's colour, facing local +Z.</summary>
    public void WeaponRack(float x, float z, float yaw = 0f, float length = 0.46f) => Rack(x, z, length, 0.30f, yaw, () =>
    {
        M.Box(new Vector3(0, 0.07f, 0.02f), new Vector3(length, 0.030f, 0.070f), S.Wood);
        var n = Mathf.Max(3, Mathf.RoundToInt(length / 0.10f));
        for (var i = 0; i < n; i++)
        {
            var at = ((i + 0.5f) / n - 0.5f) * (length - 0.08f);
            var top = 0.50f + 0.05f * (i % 2);
            Strut(new Vector3(at, 0.01f, 0.085f), new Vector3(at, top, 0.0f), 0.020f, S.WoodLight);
            M.Pyramid(new Vector3(at, top - 0.01f, 0), 0.040f, 0.026f, 0.10f, S.Steel);
            if (i % 2 == 1) M.Box(new Vector3(at + 0.025f, top - 0.10f, 0.012f), new Vector3(0.060f, 0.075f, 0.016f), S.Steel);
        }
        A.QuadFacing(new Vector3(-0.075f, 0.29f, 0.085f), new Vector3(0.075f, 0.29f, 0.085f), new Vector3(0.060f, 0.15f, 0.100f), new Vector3(-0.060f, 0.15f, 0.100f), S.Cloth.On(Surface.Plain), Vector3.Back);
        A.TriFacing(new Vector3(-0.060f, 0.15f, 0.100f), new Vector3(0.060f, 0.15f, 0.100f), new Vector3(0, 0.085f, 0.100f), S.Cloth.On(Surface.Plain), Vector3.Back);
        M.Box(new Vector3(0, 0.12f, 0.070f), new Vector3(0.115f, 0.165f, 0.018f), S.WoodDark);
    });

    /// <summary>Pyramid of cannon balls.</summary>
    public void CannonBalls(float x, float z, float size = 1f, float y = 0f)
    {
        var r = 0.046f * size;
        var iron = S.Iron.Lightened(0.05f);
        for (var layer = 0; layer < 3; layer++)
        for (var row = 0; row < 3 - layer; row++)
        for (var i = 0; i < 3 - layer - row; i++)
            M.Lump(new Vector3(x + (i + row * 0.5f + layer * 0.5f - 1f) * r * 1.9f, y + r * (0.9f + layer * 1.45f), z + (row * 0.87f + layer * 0.29f - 0.6f) * r * 1.9f), Vector3.One * r, iron, 0, 0f);
    }

    /// <summary>Field tent with its open front at local +Z and bands in the owner's colour. <paramref name="infirmary"/>
    /// adds a green cross and a stretcher: wounded soldiers heal here.</summary>
    public void Tent(float x, float z, float yaw, float width, float length, float height, bool infirmary = false) => At(new Vector3(x, 0, z), yaw, () =>
    {
        float w = width / 2f, l = length / 2f, low = height * 0.30f;
        Vector3 P(float side, float y, float d) => new(side, y, d);
        foreach (var s in new[] { -1f, 1f })
        {
            Vector3 e0 = P(s * w * 0.86f, low, -l), e1 = P(s * w * 0.86f, low, l), r0 = P(0, height, -l), r1 = P(0, height, l), g0 = P(s * w, -0.03f, -l), g1 = P(s * w, -0.03f, l);
            var outward = new Vector3(s, 0.6f, 0);
            M.QuadFacing(r0, r1, e1, e0, S.Canvas, outward);
            M.QuadFacing(r0, r1, e1, e0, S.Canvas.Darkened(0.30f), -outward);
            M.QuadFacing(e0, e1, g1, g0, S.Canvas.Darkened(0.05f), new Vector3(s, 0, 0));
            M.QuadFacing(e0, e1, g1, g0, S.Canvas.Darkened(0.32f), new Vector3(-s, 0, 0));
            // Valance and front flap.
            var o = new Vector3(s * 0.012f, 0.012f, 0);
            A.QuadFacing(e0 + o + new Vector3(0, 0.02f, 0), e1 + o + new Vector3(0, 0.02f, 0), e1 + o + new Vector3(s * 0.01f, -0.045f, 0), e0 + o + new Vector3(s * 0.01f, -0.045f, 0), S.Cloth, new Vector3(s, 0.1f, 0));
            M.QuadFacing(P(s * w * 0.30f, height * 0.66f, l - 0.005f), e1, g1, P(s * w * 0.62f, -0.03f, l + 0.03f), S.Canvas.Darkened(0.04f), Vector3.Back);
        }
        M.QuadFacing(P(-w * 0.86f, low, -l), P(w * 0.86f, low, -l), P(w, -0.03f, -l), P(-w, -0.03f, -l), S.Canvas.Darkened(0.05f), Vector3.Forward);
        M.TriFacing(P(-w * 0.86f, low, -l), P(w * 0.86f, low, -l), P(0, height, -l), S.Canvas.Darkened(0.03f), Vector3.Forward);
        M.QuadFacing(P(-w * 0.86f, low, -l + 0.01f), P(w * 0.86f, low, -l + 0.01f), P(w, -0.03f, -l + 0.01f), P(-w, -0.03f, -l + 0.01f), S.Canvas.Darkened(0.40f), Vector3.Back);
        M.TriFacing(P(-w * 0.86f, low, -l + 0.01f), P(w * 0.86f, low, -l + 0.01f), P(0, height, -l + 0.01f), S.Canvas.Darkened(0.40f), Vector3.Back);
        M.Box(new Vector3(0, height - 0.015f, 0), new Vector3(0.030f, 0.030f, length + 0.03f), S.Wood);
        M.Box(new Vector3(0, -0.03f, l - 0.02f), new Vector3(0.028f, height + 0.03f, 0.028f), S.Wood);
        if (!infirmary) return;
        // Cross on the slope that the camera sees best, and one above the entrance.
        var green = S.ShutterGreen.On(Surface.Plain);
        foreach (var s in new[] { -1f, 1f })
        {
            var slope = new Vector3(s * w * 0.86f, low - height, 0).Normalized();
            var normal = new Vector3(-slope.Y * s, slope.X * s, 0) * s;
            if (normal.Y < 0) normal = -normal;
            var c = new Vector3(s * w * 0.43f, (height + low) / 2f, 0) + normal * 0.012f;
            void Patch(float along, float across) => M.QuadFacing(c - slope * across - Vector3.Back * along, c - slope * across + Vector3.Back * along, c + slope * across + Vector3.Back * along, c + slope * across - Vector3.Back * along, green, normal);
            Patch(0.085f, 0.028f);
            c += normal * 0.002f;
            Patch(0.028f, 0.085f);
        }
    });

    // ---------------------------------------------------------------- shipyards

    /// <summary>Coil of rope lying on the ground.</summary>
    public void RopeCoil(float x, float z, float size = 1f, float y = 0f)
    {
        var rope = S.Straw.On(Surface.Plain).Darkened(0.12f);
        for (var i = 0; i < 3; i++) M.Cylinder(new Vector3(x, y + 0.032f * i * size, z), 0.105f * size, 0.028f * size, rope.Darkened(0.06f * (i % 2)), 11, 0.110f * size);
        M.Cylinder(new Vector3(x, y + 0.090f * size, z), 0.050f * size, 0.006f, S.WoodDark.On(Surface.Plain), 9);
    }

    /// <summary>Ship under construction on keel blocks, bow = local +X. Frames are visible above and ahead of the planking.</summary>
    /// <param name="planked">Share of the length, from the stern, that is planked up to the rail.</param>
    /// <param name="decked">Lays a deck over the planked part.</param>
    public void HullOnStocks(Vector3 at, float yaw, float length, float beam, float height, float planked, bool decked = false, bool gunPorts = false) => At(at, yaw, () =>
    {
        const int stations = 12;
        float[] ringY = [0f, 0.16f, 0.38f, 0.62f, 0.80f, 1f], ringW = [0.06f, 0.52f, 0.86f, 1f, 1.01f, 0.94f];
        const float keel = 0.13f;
        float Half(float t) => beam / 2f * (t > 0.55f ? Mathf.Max(0.03f, 1f - Mathf.Pow((t - 0.55f) / 0.45f, 2.1f)) : t < 0.35f ? 0.70f + 0.30f * Mathf.Sin(t / 0.35f * Mathf.Pi / 2f) : 1f);
        float Rail(float t) => height * (1f + 0.55f * (t - 0.42f) * (t - 0.42f) / 0.336f);
        Vector3 P(float t, int r, float s) => new((t - 0.5f) * length + (t > 0.9f ? ringY[r] * 0.05f * length : 0), keel + ringY[r] * Rail(t), s * Half(t) * ringW[r]);
        for (var i = 0; i < stations; i++)
        {
            var t = i / (stations - 1f);
            for (var r = 0; r + 1 < ringY.Length; r++)
            foreach (var s in new[] { -1f, 1f })
                Strut(P(t, r, s), P(t, r + 1, s), 0.042f, S.WoodLight);
            if (t <= planked || i % 2 != 0) continue;
            Strut(P(t, 3, -1), P(t, 3, 1), 0.034f, S.Wood);
        }
        for (var i = 0; i + 1 < stations; i++)
        {
            float t0 = i / (stations - 1f), t1 = (i + 1) / (stations - 1f), mid = (t0 + t1) / 2f;
            var upTo = mid < planked ? 5 : mid < planked + 0.16f ? 3 : mid < planked + 0.34f ? 2 : 1;
            foreach (var s in new[] { -1f, 1f })
            {
                for (var r = 0; r < upTo; r++)
                {
                    var paint = r < 2 ? S.Wood.Darkened(0.12f) : r == 3 ? S.ShutterRed.Lightened(0.04f) : S.Wood.Lightened(0.06f * (r % 2));
                    var o = new Vector3(0, 0, s * 0.024f);
                    M.QuadFacing(P(t0, r, s) + o, P(t1, r, s) + o, P(t1, r + 1, s) + o, P(t0, r + 1, s) + o, paint, new Vector3(0.05f, -0.1f, s));
                    M.QuadFacing(P(t0, r, s), P(t1, r, s), P(t1, r + 1, s), P(t0, r + 1, s), S.Wood.Darkened(0.28f), new Vector3(0, 0.1f, -s));
                }
                Strut(P(t0, 5, s), P(t1, 5, s), upTo == 5 ? 0.048f : 0.030f, upTo == 5 ? S.WoodLight : S.Wood);
                if (gunPorts && upTo == 5 && i % 2 == 1)
                {
                    var c = (P(t0, 2, s) + P(t1, 3, s)) / 2f + new Vector3(0, -0.035f, s * 0.040f);
                    M.Box(c, new Vector3(0.110f, 0.100f, 0.050f), S.Char.On(Surface.Plain));
                    M.Box(c + new Vector3(0, 0.100f, s * 0.022f), new Vector3(0.125f, 0.022f, 0.090f), S.SignalRed);
                }
            }
            if (!decked || mid > planked) continue;
            var y = new Vector3(0, -0.10f, 0);
            M.QuadFacing(P(t0, 5, -1) + y, P(t1, 5, -1) + y, P(t1, 5, 1) + y, P(t0, 5, 1) + y, S.WoodLight.Darkened(0.05f * (i % 2)), Vector3.Up);
        }
        // Transom, stem, keel and rudder post.
        for (var r = 0; r < 5; r++) M.QuadFacing(P(0, r, -1), P(0, r, 1), P(0, r + 1, 1), P(0, r + 1, -1), r == 3 ? S.ShutterRed : S.Wood.Lightened(0.03f), Vector3.Left);
        Strut(new Vector3(-length / 2f, keel - 0.01f, 0), new Vector3(length / 2f - 0.02f, keel - 0.01f, 0), 0.075f, S.WoodDark);
        Strut(P(1f, 0, 0), P(1f, 5, 0) + new Vector3(0.04f, 0.10f, 0), 0.070f, S.WoodDark);
        // Keel blocks and shores.
        for (var i = 0; i < 5; i++)
        {
            var x = (i / 4f - 0.5f) * length * 0.84f;
            M.Box(new Vector3(x, -Sink, 0), new Vector3(0.10f, keel - 0.04f + Sink, 0.24f), i % 2 == 0 ? S.WoodDark : S.Wood);
            if (i is 0 or 4) continue;
            var t = x / length + 0.5f;
            foreach (var s in new[] { -1f, 1f })
                Strut(new Vector3(x, -0.05f, s * (Half(t) + 0.15f)), new Vector3(x, keel + Rail(t) * 0.55f, s * (Half(t) + 0.015f)), 0.040f, S.WoodLight.Darkened(0.08f));
        }
    });

    /// <summary>Two-legged sheerlegs with a tackle: lifts masts and guns over a dock. The legs stand along local Z and lean
    /// towards +X.</summary>
    public void Sheerlegs(Vector3 at, float yaw, float spread, float height, float reach, Action? load = null) => At(at, yaw, () =>
    {
        var head = new Vector3(reach, height, 0);
        foreach (var s in new[] { -1f, 1f }) Strut(new Vector3(0, -0.02f, s * spread / 2f), head + new Vector3(0, 0, s * 0.02f), 0.060f, S.Wood);
        for (var i = 1; i <= 2; i++)
        {
            var k = i / 3f;
            Strut(new Vector3(reach * k, height * k, -spread / 2f * (1 - k)), new Vector3(reach * k, height * k, spread / 2f * (1 - k)), 0.036f, S.WoodDark);
        }
        M.Box(head + new Vector3(0, -0.02f, 0), new Vector3(0.09f, 0.06f, 0.11f), S.Iron);
        var rope = S.Canvas.On(Surface.Plain).Darkened(0.2f);
        Strut(head, new Vector3(-reach * 0.8f, 0, 0), 0.018f, rope);
        Strut(head, head + new Vector3(0.001f, -height * 0.42f, 0), 0.018f, rope);
        M.Box(head + new Vector3(0, -height * 0.42f - 0.05f, 0), new Vector3(0.05f, 0.06f, 0.05f), S.Iron);
        At(head + new Vector3(0, -height * 0.42f - 0.05f, 0), 0, () => load?.Invoke());
    });

    /// <summary>Iron anchor with a wooden stock, leaning on its flukes.</summary>
    public void Anchor(float x, float z, float yaw = 0f, float size = 1f, float y = 0f) => At(new Vector3(x, y, z), yaw, () =>
    {
        Vector3 P(float along, float up) => new Vector3(along, up, -up * 0.35f) * size;
        Strut(P(0, 0.05f), P(0, 0.46f), 0.042f * size, S.Iron);
        foreach (var s in new[] { -1f, 1f })
        {
            Strut(P(0, 0.05f), P(s * 0.13f, 0.10f), 0.042f * size, S.Iron);
            Strut(P(s * 0.13f, 0.10f), P(s * 0.19f, 0.22f), 0.036f * size, S.Iron);
            Strut(P(s * 0.13f, 0.185f), P(s * 0.23f, 0.165f), 0.030f * size, S.Iron);
        }
        Strut(P(-0.15f, 0.40f), P(0.15f, 0.40f), 0.050f * size, S.Wood);
        M.Lump(P(0, 0.49f), Vector3.One * 0.036f * size, S.Iron, 0, 0f);
    });

    /// <summary>Row of small signal flags on a line between two points; every third one has the owner's colour.</summary>
    public void SignalFlags(Vector3 from, Vector3 to, int count, float size = 0.11f)
    {
        Strut(from, to, 0.014f, S.Canvas.On(Surface.Plain).Darkened(0.2f));
        var d = to - from;
        var step = d / (count + 0.6f);
        Paint[] cloth = [S.SignalRed, S.Gold.On(Surface.Plain), S.Bone];
        Vector3 fly = Vector3.Right * size * 1.25f, low = Vector3.Down * size * 0.85f;
        for (var i = 0; i < count; i++)
        {
            var c = from + step * (i + 0.5f);
            foreach (var s in new[] { -1f, 1f })
                (i % 3 == 0 ? A : M).QuadFacing(c, c + fly + low * 0.12f, c + fly + low * 0.88f, c + low, i % 3 == 0 ? S.Cloth.On(Surface.Plain) : cloth[(i + i / 3) % 3], Vector3.Back * s);
        }
    }

    // ---------------------------------------------------------------- pirates and natives

    /// <summary>Builds with a sheared origin: the foot stays on the ground, the top leans by <paramref name="leanX"/> and
    /// <paramref name="leanZ"/> per unit of height. Makes shacks, posts and towers crooked without lifting a corner.</summary>
    public void Lean(Vector3 at, float yaw, float leanX, float leanZ, Action build) =>
        At(new Transform3D(new Basis(Vector3.Up, yaw), at) * new Transform3D(new Basis(Vector3.Right, new Vector3(leanX, 1, leanZ), Vector3.Back), Vector3.Zero), build);

    /// <summary>Bleached skull looking along local +Z; <paramref name="at"/> is its chin.</summary>
    public void Skull(Vector3 at, float size = 1f, float yaw = 0f) => At(at, yaw, () =>
    {
        M.Box(new Vector3(0, 0, 0.022f) * size, new Vector3(0.062f, 0.040f, 0.060f) * size, S.Bone.Darkened(0.06f));
        M.Lump(new Vector3(0, 0.080f, 0) * size, new Vector3(0.066f, 0.060f, 0.070f) * size, S.Bone, 0, 0f);
        foreach (var s in new[] { -1f, 1f }) M.Box(new Vector3(s * 0.027f, 0.052f, 0.050f) * size, new Vector3(0.028f, 0.030f, 0.028f) * size, S.Char.On(Surface.Plain));
    });

    /// <summary>Dark flag with skull and bones on both sides and a pennant in the crew's colour above it. The cloth is
    /// stiff, so the skull stays on it; it flies along local +X.</summary>
    public void SkullFlag(Vector3 at, float pole, float size = 0.40f, float yaw = 0f) => At(at, yaw, () =>
    {
        var foot = at.Y < 0.1f ? -Sink : -0.04f;
        M.Cylinder(new Vector3(0, foot, 0), 0.026f, pole - foot, S.Driftwood, 5, 0.017f);
        M.Lump(new Vector3(0, pole + 0.015f, 0), Vector3.One * 0.030f, S.Bone, 0, 0f);
        const int n = 5;
        var (h, low) = (size * 0.66f, pole - 0.16f - size * 0.66f);
        Vector3 P(int i, bool top) => new(0.015f + size * i / n, (top ? low + h : low) - 0.02f * i / n + (!top && i == n ? size * 0.10f : 0), Mathf.Sin(i * 1.5f) * 0.022f * i / n);
        for (var i = 0; i < n; i++)
            foreach (var s in new[] { -1f, 1f })
            {
                var cloth = S.Tarred.On(Surface.Cloth).Darkened(s > 0 ? 0 : 0.08f);
                var o = new Vector3(0, 0, s * 0.006f);
                M.QuadFacing(P(i, false) + o, P(i + 1, false) + o, P(i + 1, true) + o, P(i, true) + o, cloth, new Vector3(0, 0, s));
            }
        foreach (var s in new[] { -1f, 1f })
        {
            // Skull above, bones crossed below it with dark cloth between them.
            var c = new Vector3(size * 0.52f, low, s * 0.016f);
            M.Lump(c + new Vector3(0, h * 0.70f, 0), new Vector3(size * 0.175f, h * 0.235f, 0.014f), S.Bone, 0, 0f);
            M.Box(c + new Vector3(0, h * 0.40f, 0), new Vector3(size * 0.18f, h * 0.16f, 0.018f), S.Bone);
            foreach (var e in new[] { -1f, 1f }) M.Box(c + new Vector3(e * size * 0.070f, h * 0.60f, s * 0.010f), new Vector3(size * 0.075f, h * 0.12f, 0.016f), S.Char.On(Surface.Plain));
            Strut(c + new Vector3(-size * 0.30f, h * 0.11f, 0), c + new Vector3(size * 0.30f, h * 0.31f, 0), 0.020f, S.Bone);
            Strut(c + new Vector3(-size * 0.30f, h * 0.31f, 0), c + new Vector3(size * 0.30f, h * 0.11f, 0), 0.020f, S.Bone);
        }
        A.Flag(new Vector3(0, pole - 0.13f, 0), new Vector3(0, pole - 0.01f, 0), new Vector3(size * 0.95f, 0, 0), S.Cloth, 0.8f, 5);
    });

    /// <summary>Open fire in a ring of stones with smoke. <paramref name="pot"/> hangs a kettle over it on a tripod.</summary>
    public void Campfire(float x, float z, float size = 1f, bool pot = false, float y = 0f, bool smoke = true) => At(new Vector3(x, y, z), 0, () =>
    {
        for (var i = 0; i < 7; i++)
        {
            var a = Mathf.Tau * i / 7f;
            M.Stone(new Vector3(Mathf.Cos(a) * 0.125f, 0.012f, Mathf.Sin(a) * 0.125f) * size, new Vector3(0.048f, 0.046f, 0.044f) * size, S.Boulder.Darkened(0.05f * (i % 3)), i + 2);
        }
        M.Cylinder(new Vector3(0, -0.01f, 0), 0.10f * size, 0.022f, S.Ash.Darkened(0.2f), 7);
        for (var i = 0; i < 3; i++)
        {
            var a = Mathf.Tau * i / 3f + 0.4f;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * size;
            Strut(d * 0.10f + Vector3.Up * 0.02f, -d * 0.02f + Vector3.Up * 0.085f * size, 0.034f * size, S.WoodDark);
        }
        M.Cylinder(new Vector3(0, 0.02f, 0), 0.055f * size, 0.13f * size, S.Ember, 5, 0f);
        M.Cylinder(new Vector3(0.012f, 0.02f, 0.018f), 0.034f * size, 0.10f * size, S.Lantern, 4, 0f);
        if (smoke) M.AddSmoke(new Vector3(0, (pot ? 0.36f : 0.20f) * size, 0));
        if (!pot) return;
        var top = new Vector3(0, 0.40f, 0) * size;
        for (var i = 0; i < 3; i++)
        {
            var a = Mathf.Tau * i / 3f + 0.9f;
            Strut(new Vector3(Mathf.Cos(a) * 0.19f, -0.02f, Mathf.Sin(a) * 0.19f) * size, top + new Vector3(-Mathf.Cos(a), 1, -Mathf.Sin(a)) * 0.02f, 0.024f, S.Wood);
        }
        M.Cylinder(new Vector3(0, 0.16f, 0) * size, 0.055f * size, 0.055f * size, S.Iron, 8, 0.080f * size);
        M.Cylinder(new Vector3(0, 0.215f, 0) * size, 0.080f * size, 0.045f * size, S.Iron, 8, 0.066f * size, S.RoofOrange.On(Surface.Plain));
        M.Box(new Vector3(0, 0.255f, 0) * size, new Vector3(0.012f, 0.14f * size, 0.012f), S.Iron);
    });

    /// <summary>Iron-bound treasure chest, opening to local +Z; the open one is heaped with gold.</summary>
    public void Chest(float x, float z, float yaw = 0f, float size = 1f, bool open = true, float y = 0f) => At(new Vector3(x, y, z), yaw, () =>
    {
        M.Box(Vector3.Zero, new Vector3(0.28f, 0.13f, 0.18f) * size, S.Door);
        foreach (var s in new[] { -0.105f, 0.105f }) M.Box(new Vector3(s, -0.002f, 0) * size, new Vector3(0.032f, 0.137f, 0.192f) * size, S.Iron);
        M.Box(new Vector3(0, 0.075f, 0.092f) * size, new Vector3(0.045f, 0.05f, 0.02f) * size, S.Gold);
        var lid = open ? new Transform3D(new Basis(Vector3.Right, -1.15f), new Vector3(0, 0.13f, -0.09f) * size) : new Transform3D(Basis.Identity, new Vector3(0, 0.13f, -0.09f) * size);
        M.Placed(lid, () =>
        {
            M.Box(new Vector3(0, 0, 0.09f) * size, new Vector3(0.29f, 0.045f, 0.19f) * size, S.Door.Lightened(0.06f));
            M.Box(new Vector3(0, 0.045f, 0.09f) * size, new Vector3(0.29f, 0.030f, 0.12f) * size, S.Door.Lightened(0.06f));
            foreach (var s in new[] { -0.105f, 0.105f }) M.Box(new Vector3(s, 0.004f, 0.09f) * size, new Vector3(0.032f, 0.076f, 0.196f) * size, S.Iron);
        });
        if (!open) return;
        M.Lump(new Vector3(0, 0.125f, 0) * size, new Vector3(0.125f, 0.060f, 0.075f) * size, S.Gold, 0, 0.12f);
        M.Lump(new Vector3(-0.05f, 0.165f, 0.02f) * size, Vector3.One * 0.024f * size, S.SignalRed, 0, 0f);
        M.Lump(new Vector3(0.06f, 0.16f, 0.03f) * size, Vector3.One * 0.022f * size, S.ShutterBlue.On(Surface.Plain).Lightened(0.15f), 0, 0f);
        foreach (var (cx, cz) in new[] { (0.09f, 0.15f), (0.03f, 0.19f), (-0.10f, 0.14f) }) M.Cylinder(new Vector3(cx, -0.01f, cz) * size, 0.024f * size, 0.022f * size, S.Gold, 6);
    });

    /// <summary>Fence of sharpened stakes of uneven height between two points.</summary>
    public void Stakes(Vector3 from, Vector3 to, float height, float radius = 0.055f, Paint? paint = null)
    {
        var d = to - from;
        var n = Mathf.Max(1, Mathf.RoundToInt(d.Length() / (radius * 1.95f)));
        var below = from.Y < 0.1f ? Sink : 0.03f;
        for (var i = 0; i <= n; i++)
        {
            var rnd = TerrainHeights.Hash01(i, (int)(from.X * 31 + from.Z * 17), 23);
            var wood = (paint ?? (i % 4 == 1 ? S.Tarred.Lightened(0.08f) : S.Driftwood)).Lightened(0.08f * rnd);
            var h = height * (0.84f + 0.16f * rnd);
            var p = from + d * (i / (float)n);
            M.Cylinder(p + Vector3.Down * below, radius, h + below, wood, 5, radius * 0.92f);
            M.Cylinder(p + Vector3.Up * h, radius * 0.92f, radius * 1.9f, S.WoodLight.Darkened(0.12f), 5, 0f);
        }
    }

    /// <summary>Bulbous clay pot with a painted band.</summary>
    public void ClayPot(float x, float z, float size = 1f, Paint? clay = null, Paint? band = null, float y = 0f)
    {
        var paint = (clay ?? S.Mud.Lerp(S.RoofBrown.Color, 0.45f)).On(Surface.Plain);
        var at = new Vector3(x, y, z);
        M.Cylinder(at, 0.050f * size, 0.075f * size, paint, 9, 0.090f * size);
        M.Cylinder(at + new Vector3(0, 0.075f, 0) * size, 0.092f * size, 0.030f * size, band ?? S.Bone.Darkened(0.08f), 9, 0.088f * size);
        M.Cylinder(at + new Vector3(0, 0.105f, 0) * size, 0.088f * size, 0.055f * size, paint, 9, 0.046f * size);
        M.Cylinder(at + new Vector3(0, 0.155f, 0) * size, 0.046f * size, 0.030f * size, paint.Lightened(0.08f), 9, 0.062f * size, S.Char.On(Surface.Plain).Lightened(0.10f));
    }

    /// <summary>Hide laced into a frame of poles to dry, facing local +Z and leaning back.</summary>
    public void HideFrame(float x, float z, float yaw = 0f, float size = 1f, Paint? hide = null) => At(new Vector3(x, 0, z), yaw, () => Lean(Vector3.Zero, 0, 0, -0.22f, () =>
    {
        var skin = hide ?? S.Hide;
        float w = 0.17f * size, h = 0.44f * size;
        foreach (var s in new[] { -1f, 1f }) M.Box(new Vector3(s * w, -Sink, 0), new Vector3(0.028f, h + Sink + 0.05f, 0.028f), S.Wood);
        foreach (var y in new[] { 0.07f * size, h }) M.Box(new Vector3(0, y, 0), new Vector3(w * 2 + 0.09f, 0.026f, 0.030f), S.Wood);
        // Outline of a stretched hide: neck, legs and a waist.
        Vector2[] o = [new(-0.045f, 0.41f), new(0.045f, 0.41f), new(0.07f, 0.35f), new(0.145f, 0.37f), new(0.115f, 0.25f), new(0.145f, 0.12f), new(0.05f, 0.14f), new(0, 0.10f), new(-0.05f, 0.14f), new(-0.145f, 0.12f), new(-0.115f, 0.25f), new(-0.145f, 0.37f), new(-0.07f, 0.35f)];
        var c = new Vector3(0, 0.25f, 0.012f) * size;
        for (var i = 0; i < o.Length; i++)
        {
            Vector3 p = new Vector3(o[i].X, o[i].Y, 0.004f) * size, q = new Vector3(o[(i + 1) % o.Length].X, o[(i + 1) % o.Length].Y, 0.004f) * size;
            M.TriFacing(c, p, q, skin, Vector3.Back);
            M.TriFacing(c, p, q, skin.Darkened(0.16f), Vector3.Forward);
        }
        foreach (var (px, py) in new[] { (0.145f, 0.37f), (0.145f, 0.12f) })
            foreach (var s in new[] { -1f, 1f })
                Strut(new Vector3(s * px, py, 0) * size, new Vector3(s * w, (py + 0.03f) * size, 0), 0.010f, S.Bast.On(Surface.Plain));
    }));
}

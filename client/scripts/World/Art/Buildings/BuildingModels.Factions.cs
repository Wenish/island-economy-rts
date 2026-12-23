using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Buildings that no player can build: the pirate nest (<c>BuildingModels.Pirates.cs</c>), the native village
/// (<c>BuildingModels.Natives.cs</c>) and the burnt ruin every building of any owner leaves behind.</summary>
public static partial class BuildingModels
{
    private static void RegisterFactions()
    {
        RegisterPirates();
        RegisterNatives();
        Add("ruin", Ruin, 3);
    }

    // ---------------------------------------------------------------- ruin

    /// <summary>Burnt-down building for a footprint of any size: broken walls on the old stone base, charred posts, fallen
    /// beams, pieces of roof and ash. The number of parts grows with the area, their size does not.</summary>
    private static void Ruin(BuildingKit b)
    {
        var salt = b.Variant * 131 + b.W * 17 + b.H * 5;
        float R(int i, int k) => TerrainHeights.Hash01(i * 7 + salt, k * 13 + b.Variant, 71);
        var small = Mathf.Min(b.W, b.H) == 1;
        float hx = b.W / 2f - (small ? 0.12f : 0.24f), hz = b.H / 2f - (small ? 0.12f : 0.24f);
        var charred = S.Char.Lightened(0.09f);
        var soot = S.Plaster.Lerp(S.Char.Color, 0.30f);
        var top = small ? 0.38f : b.W * b.H >= 9 ? 0.78f : 0.62f;

        // Outer walls, one side after the other; every side breaks off at another place.
        Wall(new Vector2(-hx, -hz), new Vector2(hx, -hz), top, 1);
        Wall(new Vector2(-hx, hz), new Vector2(-hx, -hz), top * 0.92f, 2);
        Wall(new Vector2(hx, -hz), new Vector2(hx, hz), top * 0.60f, 3);
        Wall(new Vector2(hx, hz), new Vector2(-hx, hz), top * 0.40f, 4);
        // Inner walls of large buildings, about one per two tiles.
        for (var i = 1; i < Mathf.CeilToInt(b.W / 2.4f); i++)
        {
            var x = Mathf.Lerp(-hx, hx, i / (float)Mathf.CeilToInt(b.W / 2.4f)) + (R(i, 5) - 0.5f) * 0.4f;
            Wall(new Vector2(x, -hz), new Vector2(x, hz * (0.1f + 0.7f * R(i, 6))), top * 0.8f, 10 + i);
        }
        for (var i = 1; i < Mathf.CeilToInt(b.H / 2.4f); i++)
        {
            var z = Mathf.Lerp(-hz, hz, i / (float)Mathf.CeilToInt(b.H / 2.4f)) + (R(i, 7) - 0.5f) * 0.4f;
            Wall(new Vector2(-hx, z), new Vector2(hx * (0.7f * R(i, 8) - 0.1f), z), top * 0.75f, 20 + i);
        }
        // Corner posts burnt to points.
        var corner = 0;
        foreach (var (x, z, h) in new[] { (-hx, -hz, 1.45f), (hx, -hz, 1.05f), (-hx, hz, 0.85f), (hx, hz, 0.55f) })
            Post(x, z, top * h * (0.85f + 0.3f * R(corner, 9)) + 0.10f, corner++);

        // Debris on a loose grid: ash everywhere, on it roof pieces, fallen beams or rubble in turn.
        int nx = Mathf.Max(1, Mathf.RoundToInt(b.W * 0.8f)), nz = Mathf.Max(1, Mathf.RoundToInt(b.H * 0.8f));
        var size = small ? 0.62f : 1f;
        var part = (int)(R(0, 11) * 4);
        for (var j = 0; j < nz; j++)
        for (var i = 0; i < nx; i++, part++)
        {
            var n = i + j * 11;
            var cell = new Vector2(hx * 2 / nx, hz * 2 / nz);
            var x = -hx + (i + 0.5f + (R(n, 12) - 0.5f) * (nx > 1 ? 0.62f : 0.15f)) * cell.X;
            var z = -hz + (j + 0.5f + (R(n, 13) - 0.5f) * (nz > 1 ? 0.62f : 0.15f)) * cell.Y;
            // Roof pieces reach 0.55 from their middle.
            float rx = Mathf.Max(0f, b.W / 2f - 0.60f * size), rz = Mathf.Max(0f, b.H / 2f - 0.60f * size);
            (x, z) = (Mathf.Clamp(x, -rx, rx), Mathf.Clamp(z, -rz, rz));
            AshHeap(x, z, (small ? 0.30f : 0.50f) + 0.14f * R(n, 14), n);
            AshHeap(x + (R(n, 15) - 0.5f) * 0.7f * size, z + (R(n, 16) - 0.5f) * 0.7f * size, 0.30f * size, n + 3);
            var yaw = R(n, 18) * 3.1f;
            switch (part % 4)
            {
                case 0:
                    RoofPiece(x, z, (R(n, 19) - 0.5f) * 1.8f, size * (1.15f + 0.35f * R(n, 22)), n);
                    Beam(x + 0.20f * size, z + 0.22f * size, 0.75f * size, yaw, n);
                    break;
                case 2:
                    b.Heap(x, z, 0.72f * size, S.StoneDark.On(Surface.Rock).Lightened(0.08f), n % 7 + 1);
                    b.Stones(x + 0.24f * size, z + 0.14f * size, 0.9f * size, S.StoneDark.On(Surface.Rock).Lightened(0.12f));
                    Beam(x - 0.10f * size, z - 0.16f * size, 0.85f * size, yaw, n);
                    break;
                default:
                    // A few beams that fell the same way.
                    for (var k = 0; k < (part % 4 == 1 ? 3 : 2); k++)
                        Beam(x + (k - 1) * 0.15f * size * Mathf.Sin(yaw), z - (k - 1) * 0.15f * size * Mathf.Cos(yaw), (0.95f - 0.18f * k) * size, yaw + (R(n + k, 20) - 0.5f) * 0.55f, n + 40 * k);
                    break;
            }
        }
        // Rafters still leaning on the back wall.
        for (var i = 0; !small && i < b.W; i++)
        {
            var x = -hx + 0.35f + (i + 0.5f * R(i, 23)) * (hx * 2 - 0.6f) / b.W;
            b.Strut(new Vector3(x + 0.12f, 0.02f, -hz + 0.52f + 0.2f * R(i, 24)), new Vector3(x, top * (0.75f + 0.35f * R(i, 25)), -hz - 0.02f), 0.066f, charred.Lightened(0.04f * (i % 2)));
        }
        // The chimney is what stays: brick stack with its hearth.
        if (small) return;
        var cx = -hx + 0.30f + (hx - 0.3f) * 0.9f * R(3, 21);
        b.M.Box(new Vector3(cx, -BuildingKit.Sink, -hz + 0.20f), new Vector3(0.34f, 0.30f + BuildingKit.Sink, 0.26f), S.StoneDark, S.Stone);
        b.M.Box(new Vector3(cx, 0.04f, -hz + 0.325f), new Vector3(0.18f, 0.17f, 0.03f), charred.On(Surface.Plain));
        b.M.TaperedBox(new Vector3(cx, 0.28f, -hz + 0.19f), new Vector2(0.21f, 0.20f), new Vector2(0.17f, 0.17f), 0.62f, S.Brick.Lerp(S.Char.Color, 0.22f), charred.On(Surface.Plain));
        b.M.Box(new Vector3(cx - 0.045f, 0.88f, -hz + 0.18f), new Vector3(0.085f, 0.09f, 0.15f), S.Brick.Lerp(S.Char.Color, 0.35f));

        void Wall(Vector2 from, Vector2 to, float height, int seed)
        {
            var d = to - from;
            var length = d.Length();
            if (length < 0.2f) return;
            b.At(new Vector3((from.X + to.X) / 2f, 0, (from.Y + to.Y) / 2f), -Mathf.Atan2(d.Y, d.X), () =>
            {
                var thick = small ? 0.085f : 0.14f;
                b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(length + thick, 0.09f + BuildingKit.Sink, thick + 0.05f), S.StoneDark, S.Stone.Darkened(0.12f));
                var n = Mathf.Max(3, Mathf.RoundToInt(length / 0.20f));
                var w = length / n;
                float Top(int i)
                {
                    // High at the ends, broken in between, with one gap per 1.5 tiles.
                    var u = i / (float)n;
                    var edge = Mathf.Abs(u * 2f - 1f);
                    var wave = 0.5f + 0.5f * Mathf.Sin(u * length * 2.6f + R(seed, 30) * 6.28f);
                    return 0.09f + height * Mathf.Max(0f, 0.45f * edge * edge * edge + 0.95f * wave * wave + 0.40f * (R(seed * 9 + i, 31) - 0.5f) - 0.10f);
                }
                for (var i = 0; i < n; i++)
                {
                    float y0 = Top(i), y1 = Top(i + 1), x0 = -length / 2f + i * w, x1 = x0 + w;
                    if (Mathf.Max(y0, y1) < 0.13f) continue;
                    var burnt = y0 > height * 0.55f ? soot : soot.Lerp(S.Char.Color, 0.18f);
                    var z = thick / 2f;
                    foreach (var s in new[] { -1f, 1f }) b.M.QuadFacing(new Vector3(x0, 0.08f, s * z), new Vector3(x1, 0.08f, s * z), new Vector3(x1, y1, s * z), new Vector3(x0, y0, s * z), burnt, new Vector3(0, 0, s));
                    b.M.QuadFacing(new Vector3(x0, y0, -z), new Vector3(x1, y1, -z), new Vector3(x1, y1, z), new Vector3(x0, y0, z), charred.On(Surface.Plain).Lightened(0.05f), Vector3.Up);
                    b.M.QuadFacing(new Vector3(x0, 0.08f, -z), new Vector3(x0, 0.08f, z), new Vector3(x0, y0, z), new Vector3(x0, y0, -z), burnt, Vector3.Left);
                    b.M.QuadFacing(new Vector3(x1, 0.08f, -z), new Vector3(x1, 0.08f, z), new Vector3(x1, y1, z), new Vector3(x1, y1, -z), burnt, Vector3.Right);
                    if (i % 4 == 2 && Mathf.Min(y0, y1) > 0.2f) b.M.Box(new Vector3(x0, 0.06f, 0), new Vector3(0.055f, Mathf.Max(y0, y1) + 0.03f, thick + 0.03f), charred);
                }
            });
        }

        void Post(float x, float z, float height, int seed) => b.Lean(new Vector3(x, 0, z), 0, x < 0 ? 0.07f : -0.10f, z < 0 ? 0.05f + 0.06f * R(seed, 33) : -0.07f, () =>
        {
            var t = small ? 0.055f : 0.080f;
            b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(t, height + BuildingKit.Sink, t), charred);
            b.M.Pyramid(new Vector3(0, height, 0), t, t, t * 1.3f, charred.Lightened(0.06f));
        });

        // Low heap with an uneven rim and a darker middle, no plate.
        void AshHeap(float x, float z, float radius, int seed)
        {
            const int n = 10;
            Vector3 P(int i, float share, float y)
            {
                var a = Mathf.Tau * i / n;
                var r = radius * share * (0.70f + 0.45f * R(seed + i % n, 34));
                return new Vector3(Mathf.Clamp(x + Mathf.Cos(a) * r, -b.W / 2f + 0.05f, b.W / 2f - 0.05f), y, Mathf.Clamp(z + Mathf.Sin(a) * r, -b.H / 2f + 0.05f, b.H / 2f - 0.05f));
            }
            var ash = S.Ash.Darkened(0.10f * R(seed, 35));
            for (var i = 0; i < n; i++)
            {
                b.M.QuadFacing(P(i, 1f, -0.006f), P(i + 1, 1f, -0.006f), P(i + 1, 0.55f, 0.030f), P(i, 0.55f, 0.030f), ash.Lerp(S.Dirt, 0.22f), Vector3.Up);
                b.M.TriFacing(new Vector3(x, 0.045f, z), P(i, 0.55f, 0.030f), P(i + 1, 0.55f, 0.030f), ash.Lerp(S.Char.Color, 0.40f), Vector3.Up);
            }
        }

        void Beam(float x, float z, float length, float yaw, int seed)
        {
            // Stay inside: the clear distance to the edge limits the half length.
            float cos = Mathf.Abs(Mathf.Cos(yaw)), sin = Mathf.Abs(Mathf.Sin(yaw));
            var half = Mathf.Min(length / 2f, Mathf.Min((b.W / 2f - 0.10f - Mathf.Abs(x)) / Mathf.Max(cos, 0.05f), (b.H / 2f - 0.10f - Mathf.Abs(z)) / Mathf.Max(sin, 0.05f)));
            if (half < 0.10f) return;
            var d = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * half;
            var lift = 0.05f + (small ? 0.14f : 0.26f) * R(seed, 36);
            b.Strut(new Vector3(x, 0.035f, z) - d, new Vector3(x, 0.035f + lift, z) + d, small ? 0.050f : 0.072f, charred.Lightened(0.05f * R(seed, 37)));
        }

        // Slab of the old roof on its rafters, one edge on the ground.
        void RoofPiece(float x, float z, float yaw, float size, int seed) => b.At(new Vector3(x, 0.02f, z), yaw, () => b.M.Placed(new Transform3D(new Basis(Vector3.Right, 0.42f + 0.2f * R(seed, 38)), new Vector3(0, 0.10f * size, 0)), () =>
        {
            var tile = S.RoofBrown.Lerp(S.Char.Color, 0.30f);
            float w = 0.27f * size, l = 0.23f * size;
            for (var i = 0; i < 4; i++)
            {
                // Four strips of different length give the torn edge.
                float x0 = -w + i * w / 2f, a = l * (0.62f + 0.38f * R(seed + i, 39)), c = l * (0.70f + 0.30f * R(seed + i, 40));
                Vector3 p = new(x0, 0.02f, -a), q = new(x0 + w / 2f, 0.02f, -a), r = new(x0 + w / 2f, 0.02f, c), s = new(x0, 0.02f, c);
                b.M.QuadFacing(p, q, r, s, tile.Darkened(0.05f * (i % 2)), Vector3.Up);
                b.M.QuadFacing(p, q, r, s, charred, Vector3.Down);
                b.M.QuadFacing(s, r, r + Vector3.Down * 0.04f, s + Vector3.Down * 0.04f, charred, Vector3.Back);
                b.M.QuadFacing(p, q, q + Vector3.Down * 0.04f, p + Vector3.Down * 0.04f, charred, Vector3.Forward);
            }
            foreach (var k in new[] { -0.8f, 0f, 0.8f }) b.M.Box(new Vector3(k * w, -0.045f, 0.02f * size), new Vector3(0.045f, 0.055f, l * 2.25f), charred.Lightened(0.05f));
        }));
    }
}

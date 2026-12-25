using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>A billowing sail as a surface: marks drawn on it follow the curve. Places are given in tiles on the flat cloth, across and up
/// from its reference point.</summary>
public sealed class SailCloth
{
    public required Func<float, float, Vector3> At { get; init; }
    /// <summary>Share across and up (0 to 1) of a place, for the shader.</summary>
    public required Func<float, float, Vector2> Share { get; init; }
    /// <summary>Place of a share across (-1 to 1) and up (0 to 1); square sails only.</summary>
    public Func<float, float, Vector2> Place { get; init; } = (_, _) => Vector2.Zero;
    public required Vector2 Size { get; init; }
    public required byte Seed { get; init; }
    /// <summary>Mast whose yards carry the sail; none for sails that stay in line with the ship.</summary>
    public float? Mast { get; init; }

    public Vector3 Normal(float a, float b)
    {
        const float e = 0.015f;
        return (At(a + e, b) - At(a - e, b)).Cross(At(a, b + e) - At(a, b - e)).Normalized();
    }

    public MeshKit.Corner3 Corner(Vector2 p, float side, float lift)
    {
        var n = Normal(p.X, p.Y) * side;
        return new MeshKit.Corner3(At(p.X, p.Y), n, Share(p.X, p.Y) * Size, Mast, lift);
    }
}

public sealed partial class ShipKit
{
    /// <summary>How far the yards are hauled around, in radians. <see cref="ShipRenderer"/> picks the side on which the sails show
    /// their face; models are built with the yards square.</summary>
    public const float Brace = 0.60f;
    private static readonly Paint Rope = S.Rope;

    private static MeshKit.Motion Moves(float side) => side > 0 ? MeshKit.Motion.SailFront : MeshKit.Motion.SailBack;

    // ---------------------------------------------------------------- spars and ropes

    /// <summary>Round pole between two points.</summary>
    public void Spar(Vector3 from, Vector3 to, float r0, float r1, Paint paint, int n = 6)
    {
        if (!Rigged) return;
        var d = (to - from).Normalized();
        var u = (Mathf.Abs(d.Y) > 0.9f ? Vector3.Right : Vector3.Up).Cross(d).Normalized();
        var w = d.Cross(u);
        var (length, seed) = (from.DistanceTo(to), NextSeed());
        MeshKit.Corner3 C(int i, bool end)
        {
            var a = Mathf.Tau * i / n;
            var o = u * Mathf.Cos(a) + w * Mathf.Sin(a);
            return new((end ? to : from) + o * (end ? r1 : r0), o, new Vector2(end ? length : 0, 0.02f + 0.05f * i / n));
        }
        for (var i = 0; i < n; i++) M.Sheet(C(i, false), C(i, true), C(i + 1, true), C(i + 1, false), paint, new Vector2(length, 0.10f), seed);
    }

    /// <summary>Rope: three faces without ends. Thinner than 0.018 it only flickers.</summary>
    /// <param name="yard">Mast whose yard holds the end <paramref name="to"/>.</param>
    public void Line(Vector3 from, Vector3 to, float thick = 0.018f, float? yard = null)
    {
        if (!Rigged) return;
        var d = (to - from).Normalized();
        var u = (Mathf.Abs(d.Y) > 0.95f ? Vector3.Right : Vector3.Up).Cross(d).Normalized() * thick * 0.6f;
        var w = d.Cross(u.Normalized()) * thick * 0.6f;
        ReadOnlySpan<Vector3> c = [u + w * -0.5f, -u + w * -0.5f, w];
        var size = new Vector2(from.DistanceTo(to), thick);
        for (var i = 0; i < 3; i++)
        {
            var (p, q) = (c[i], c[(i + 1) % 3]);
            M.Sheet(new(from + p, p, Vector2.Zero), new(from + q, q, new(0, thick)), new(to + q, q, size, yard), new(to + p, p, new(size.X, 0), yard), Rope, size, 7);
        }
    }

    /// <summary>Mast from the deck; <paramref name="rake"/> moves its top aft. Returns the top.</summary>
    public Vector3 Mast(float x, float height, float radius, float rake = 0f, float? foot = null)
    {
        var top = new Vector3(x - rake, height, 0);
        Spar(new Vector3(x, (foot ?? Main.Deck(x).Y) - 0.02f, 0), top, radius, radius * 0.55f, S.Wood, 7);
        if (Rigged) M.Lump(top + new Vector3(0, 0.015f, 0), Vector3.One * radius * 0.95f, S.Gilt, 0, 0f);
        return top;
    }

    /// <summary>Climbing ropes from a mast to the edge of a deck, with a few rungs.</summary>
    public void Shrouds(Vector3 mast, Level level, float x, float spread, int ropes = 3, int rungs = 2)
    {
        foreach (var s in Sides)
        {
            Vector3 Foot(float k) => On(level.Top(x + (k - 0.5f) * spread), s);
            for (var i = 0; i < ropes; i++) Line(mast, Foot(i / (ropes - 1f)));
            for (var r = 1; r <= rungs; r++)
            {
                var t = r / (rungs + 1.6f);
                Line(Foot(0).Lerp(mast, t), Foot(1).Lerp(mast, t));
            }
        }
    }

    public void CrowsNest(Vector3 mast, float radius = 0.105f)
    {
        if (!Rigged) return;
        M.Cylinder(mast + new Vector3(0, -0.045f, 0), radius * 0.72f, 0.095f, S.Wood.Darkened(0.10f), 9, radius);
        M.Cylinder(mast + new Vector3(0, 0.045f, 0), radius * 1.06f, 0.026f, S.WoodDark, 9);
        M.Cylinder(mast + new Vector3(0, 0.059f, 0), radius * 0.86f, 0.008f, S.Wood, 9);
    }

    /// <summary>Long streamer that flies aft. Without <paramref name="paint"/> in the owner's colour.</summary>
    public void Pennant(Vector3 mast, float length, float height, Paint? paint = null)
    {
        if (!Rigged) return;
        var top = mast + new Vector3(0, 0.12f, 0);
        Spar(mast, top + new Vector3(0, 0.02f, 0), 0.013f, 0.010f, S.WoodDark, 4);
        (paint is null ? A : M).Flag(top - new Vector3(0, height, 0), top, new Vector3(-length, 0, length * 0.16f), paint ?? S.Cloth, 0.72f, 6);
    }

    // ---------------------------------------------------------------- sails

    /// <summary>Square sail below its yard, bellied towards the bow. <paramref name="foot"/> = middle of the lower edge,
    /// <paramref name="mast"/> = x around which it turns.</summary>
    public SailCloth SquareSail(Vector3 foot, float lower, float upper, float height, float belly, Paint canvas, float mast, bool footYard = false, float ragged = 0f)
    {
        M.Pivot = mast;
        var (across, ahead) = (Vector3.Back, Vector3.Right);
        float Width(float v) => Mathf.Lerp(lower, upper, v) * (1f - 0.08f * Mathf.Sin(v * Mathf.Pi));
        var cloth = new SailCloth
        {
            Size = new Vector2(lower, height),
            Mast = mast,
            Seed = NextSeed(),
            Place = (u, v) => new Vector2(u * Width(v) / 2f, v * height),
            Share = (a, b) => new Vector2(a / Width(b / height) + 0.5f, b / height),
            At = (a, b) =>
            {
                var v = Mathf.Clamp(b / height, 0f, 1f);
                var u = Mathf.Clamp(a / Width(v) * 2f, -1f, 1f);
                var bulge = belly * (1f - 0.62f * u * u) * Mathf.Sin(Mathf.Pi * (0.08f + 0.90f * Mathf.Pow(v, 0.80f)));
                return foot + across * a + ahead * bulge + new Vector3(0, b + 0.10f * height * (1f - u * u) * (1f - v) * (1f - v), 0);
            },
        };
        const int nu = 8, nv = 6;
        for (var i = 0; i < nu; i++)
        for (var j = 0; j < nv; j++)
        {
            Vector2 P(int k, int l) => cloth.Place(k / (float)nu * 2f - 1f, l / (float)nv + (l == 0 ? ragged * TerrainHeights.Hash01(k, _seed, 73) : 0f));
            Faces(cloth, M, [P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)], canvas.Darkened(i % 2 * 0.035f), 0f);
        }
        foreach (var (y, w, on) in new[] { (height, upper, true), (0f, lower, footYard) })
            if (on)
            {
                var c = foot + new Vector3(0, y, 0);
                Spar(c - across * (w / 2f + 0.07f), c + across * (w / 2f + 0.07f), 0.026f, 0.026f, S.WoodDark, 5);
                if (Rigged) foreach (var s in Sides) M.Lump(c + across * s * (w / 2f + 0.08f), Vector3.One * 0.030f, S.Gilt, 0, 0f);
            }
        M.Pivot = null;
        // Sheets hold the loose corners.
        if (!footYard)
            foreach (var s in Sides)
            {
                var corner = foot + across * s * lower / 2f;
                var x = Mathf.Clamp(corner.X - 0.25f, Hull.Stern + 0.05f, Hull.Bow - 0.05f);
                Line(On(Main.Top(x), s), corner, 0.018f, mast);
            }
        return cloth;
    }

    /// <summary>Distance of a lateen sail and its yard from the middle of the ship.</summary>
    public const float Beside = 0.06f;

    /// <summary>Yard of a lateen sail, on the same side of the mast as the sail.</summary>
    public void LateenYard(Vector3 tack, Vector3 peak, float r0, float r1)
    {
        M.Pivot = MeshKit.Tacks;
        var over = (peak - tack).Normalized() * 0.06f;
        Spar((tack - over) with { Z = Beside }, (peak + over) with { Z = Beside }, r0, r1, S.Wood);
        M.Pivot = null;
    }

    /// <summary>Triangular sail. <paramref name="tack"/> to <paramref name="peak"/> is its yard or stay, <paramref name="clew"/> the free
    /// corner. It bellies towards starboard; the shader mirrors it to port when the ship tacks.</summary>
    public SailCloth TriangleSail(Vector3 tack, Vector3 peak, Vector3 clew, float belly, Paint canvas, int n = 7)
    {
        var o = (tack + peak + clew) / 3f;
        var normal = (peak - tack).Cross(clew - tack).Normalized();
        if (normal.Z < 0) normal = -normal;
        var up = (Vector3.Up - normal * normal.Y).Normalized();
        var right = up.Cross(normal);
        Vector2 Flat(Vector3 p) => new((p - o).Dot(right), (p - o).Dot(up));
        var (a2, b2, c2) = (Flat(tack), Flat(peak), Flat(clew));
        var area = (b2 - a2).Cross(c2 - a2);
        (float A, float B, float C) Weights(float x, float y)
        {
            var p = new Vector2(x, y);
            var (a, b) = ((b2 - p).Cross(c2 - p) / area, (c2 - p).Cross(a2 - p) / area);
            return (Mathf.Max(a, 0f), Mathf.Max(b, 0f), Mathf.Max(1f - a - b, 0f));
        }
        var cloth = new SailCloth
        {
            Size = new Vector2(tack.DistanceTo(peak), clew.DistanceTo((tack + peak) / 2f)),
            Mast = MeshKit.Tacks,
            Seed = NextSeed(),
            Share = (x, y) => { var (a, b, c) = Weights(x, y); return new Vector2(b / Mathf.Max(a + b, 0.001f), c); },
            At = (x, y) =>
            {
                var (a, b, c) = Weights(x, y);
                return o + right * x + up * y + normal * belly * Mathf.Pow(27f * a * b * c, 0.72f);
            },
        };
        for (var j = 0; j < n; j++)
        for (var i = 0; i < n - j; i++)
        {
            Vector2 P(int k, int l) => a2 + (b2 - a2) * (k / (float)n) + (c2 - a2) * (l / (float)n);
            var tone = canvas.Darkened(i % 2 * 0.035f);
            Faces(cloth, M, [P(i, j), P(i + 1, j), P(i, j + 1)], tone, 0f);
            if (i < n - j - 1) Faces(cloth, M, [P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)], tone, 0f);
        }
        return cloth;
    }

    /// <summary>One face on both sides of a sail, <paramref name="lift"/> above the cloth.</summary>
    private static void Faces(SailCloth cloth, MeshKit kit, ReadOnlySpan<Vector2> p, Paint paint, float lift)
    {
        if (!Rigged) return;
        foreach (var s in Sides)
        {
            var tone = s < 0 ? paint.Darkened(0.07f) : paint;
            if (p.Length == 3) kit.Sheet(cloth.Corner(p[0], s, lift), cloth.Corner(p[1], s, lift), cloth.Corner(p[2], s, lift), tone, cloth.Size, cloth.Seed, Moves(s));
            else kit.Sheet(cloth.Corner(p[0], s, lift), cloth.Corner(p[1], s, lift), cloth.Corner(p[2], s, lift), cloth.Corner(p[3], s, lift), tone, cloth.Size, cloth.Seed, Moves(s));
        }
    }

    // ---------------------------------------------------------------- marks on sails

    /// <summary>Band across a square sail in the owner's colour, from height <paramref name="left"/> to <paramref name="right"/>
    /// (0 foot, 1 yard); the same height on both sides gives a straight band.</summary>
    public void SailBand(SailCloth cloth, float left, float right, float width)
    {
        const int n = 10;
        for (var i = 0; i < n; i++)
        {
            Vector2 P(int k, float edge)
            {
                var t = k / (float)n;
                return cloth.Place(t * 2f - 1f, Mathf.Clamp(Mathf.Lerp(left, right, t) + (edge - 0.5f) * width, 0f, 1f));
            }
            foreach (var e in new[] { 0f, 0.5f }) Faces(cloth, A, [P(i, e), P(i + 1, e), P(i + 1, e + 0.5f), P(i, e + 0.5f)], S.Cloth, 0.010f);
        }
    }

    /// <summary>Round spot.</summary>
    private void Spot(SailCloth cloth, Vector2 at, Vector2 radius, Paint paint, float lift, int n = 12)
    {
        const int rings = 2;
        for (var i = 0; i < n; i++)
        for (var r = 0; r < rings; r++)
        {
            Vector2 P(int k, int ring) => at + new Vector2(Mathf.Cos(Mathf.Tau * k / n), Mathf.Sin(Mathf.Tau * k / n)) * radius * (ring / (float)rings);
            if (r == 0) Faces(cloth, M, [at, P(i, 1), P(i + 1, 1)], paint, lift);
            else Faces(cloth, M, [P(i, r), P(i, r + 1), P(i + 1, r + 1), P(i + 1, r)], paint, lift);
        }
    }

    private void Bar(SailCloth cloth, Vector2 from, Vector2 to, float width, Paint paint, float lift)
    {
        var n = Math.Max(2, Mathf.CeilToInt(from.DistanceTo(to) / 0.09f));
        var side = (to - from).Orthogonal().Normalized() * width / 2f;
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (from.Lerp(to, i / (float)n), from.Lerp(to, (i + 1) / (float)n));
            Faces(cloth, M, [a - side, b - side, b + side, a + side], paint, lift);
        }
    }

    /// <summary>Skull over crossed bones, <paramref name="size"/> tiles high. Large and plain: it has to read at zoom 26.</summary>
    public void SkullMark(SailCloth cloth, Vector2 at, float size)
    {
        var (bone, dark) = (S.Bone.On(Surface.Cloth), S.TarredSail.Darkened(0.25f));
        Vector2 P(float x, float y) => at + new Vector2(x, y) * size;
        foreach (var s in Sides)
        {
            Bar(cloth, P(-s * 0.46f, -0.46f), P(s * 0.46f, -0.14f), size * 0.095f, bone, 0.012f);
            foreach (var e in Sides) Spot(cloth, P(e * 0.47f, -0.30f + e * s * 0.165f), Vector2.One * size * 0.085f, bone, 0.014f, 7);
        }
        Bar(cloth, P(0, -0.10f), P(0, 0.12f), size * 0.36f, bone, 0.017f);
        Spot(cloth, P(0, 0.24f), new Vector2(0.31f, 0.27f) * size, bone, 0.020f);
        foreach (var s in Sides)
        {
            Spot(cloth, P(s * 0.125f, 0.19f), new Vector2(0.090f, 0.095f) * size, dark, 0.027f, 8);
            Bar(cloth, P(s * 0.060f, -0.10f), P(s * 0.060f, -0.01f), size * 0.030f, dark, 0.025f);
        }
        Spot(cloth, P(0, 0.065f), new Vector2(0.034f, 0.045f) * size, dark, 0.027f, 5);
    }

    /// <summary>Sewn-on piece of other cloth with a few big stitches.</summary>
    public void Patch(SailCloth cloth, Vector2 at, Vector2 size, float turn, Paint paint)
    {
        var (x, y) = (Vector2.Right.Rotated(turn), Vector2.Down.Rotated(turn));
        Bar(cloth, at - x * size.X / 2f, at + x * size.X / 2f, size.Y, paint, 0.011f);
        foreach (var s in Sides)
            for (var i = -1; i <= 1; i++)
            {
                var c = at + x * i * size.X * 0.32f + y * s * size.Y / 2f;
                Bar(cloth, c - y * 0.028f, c + y * 0.028f, 0.018f, S.Bone.Darkened(0.25f), 0.016f);
            }
    }
}

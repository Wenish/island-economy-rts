using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ship models by content visual id: a lofted hull with coloured strakes, castles, masts with billowing sails.
/// Bow = +X, waterline y = 0. Surface 1 = owner colour (striped main sails, flags). Lengths are in tiles.</summary>
public static class OldShipModels
{
    /// <summary>A ship mesh, the top of its main mast (extra flags hang there) and the lantern at its stern (it shines at night).</summary>
    public sealed record Model(ArrayMesh Mesh, Vector3 MastTop, float Length, Vector3 Lantern);

    private static readonly Dictionary<string, Model> Cache = new(StringComparer.Ordinal);

    /// <summary>Measures of a hull. <paramref name="Height"/> is the rail amidships above water, <paramref name="Sheer"/>
    /// how far bow and stern rise above it.</summary>
    private sealed record Hull(float Length, float Beam, float Height, float Sheer, Paint Strakes, Paint Band, float Stern = 0.28f, float SternHeight = 0.16f, float Bow = 0f, float BowHeight = 0f);

    public static Model Get(string visualId)
    {
        if (Cache.TryGetValue(visualId, out var model)) return model;
        var b = new BuildingKit(0, 0, 0);
        var (length, top, lantern) = Build(b, visualId);
        var mesh = b.M.ToMesh(Materials.Painted);
        b.A.CommitTo(mesh, Materials.AccentDefault);
        return Cache[visualId] = new Model(mesh, top, length, lantern);
    }

    private static (float Length, Vector3 Top, Vector3 Lantern) Build(BuildingKit b, string id)
    {
        switch (id)
        {
            case "ship_large_trading":
            {
                var h = new Hull(2.9f, 0.86f, 0.36f, 0.20f, S.Wood, S.ShutterRed, 0.26f, 0.22f, 0.16f, 0.12f);
                var lantern = LoftHull(b, h);
                Cargo(b, h, 3);
                Mast(b, 0.78f, 1.35f, 0.84f, false, h);
                var top = Mast(b, -0.02f, 1.75f, 1.02f, true, h, true);
                Mast(b, -0.86f, 1.30f, 0.66f, false, h);
                Jib(b, h, 0.78f, 1.35f);
                return (h.Length, top, lantern);
            }
            case "ship_small_warship":
            {
                var h = new Hull(2.3f, 0.66f, 0.32f, 0.18f, S.WoodDark.Lightened(0.05f), S.Bronze.On(Surface.Wood), 0.26f, 0.18f, 0.14f, 0.09f);
                var lantern = LoftHull(b, h);
                Guns(b, h, 4, 1);
                var top = Mast(b, 0.30f, 1.55f, 0.82f, true, h, true);
                Mast(b, -0.46f, 1.30f, 0.66f, true, h);
                Jib(b, h, 0.30f, 1.55f);
                return (h.Length, top, lantern);
            }
            case "ship_large_warship":
            {
                var h = new Hull(3.3f, 0.92f, 0.44f, 0.24f, S.Wood.Darkened(0.12f), S.Gold.On(Surface.Wood).Darkened(0.1f), 0.27f, 0.28f, 0.17f, 0.15f);
                var lantern = LoftHull(b, h);
                Guns(b, h, 6, 2);
                Mast(b, 0.92f, 1.60f, 0.92f, true, h);
                var top = Mast(b, 0.02f, 2.05f, 1.14f, true, h, true);
                Mast(b, -0.92f, 1.50f, 0.76f, true, h);
                Jib(b, h, 0.92f, 1.60f);
                return (h.Length, top, lantern);
            }
            case "ship_troop_transport":
            {
                var h = new Hull(2.7f, 0.92f, 0.34f, 0.16f, S.WoodLight.Darkened(0.12f), S.ShutterGreen, 0.30f, 0.20f);
                var lantern = LoftHull(b, h);
                foreach (var x in new[] { 0.55f, 0.20f })
                {
                    b.M.Box(new Vector3(x, h.Height - 0.03f, 0), new Vector3(0.26f, 0.05f, 0.40f), S.WoodDark);
                    b.GableRoof(new Vector3(x, h.Height + 0.02f, 0), 0.24f, 0.36f, 0.13f, S.Canvas, S.Canvas, true, 0.02f, 0.02f);
                }
                Mast(b, 0.82f, 1.20f, 0.72f, false, h);
                var top = Mast(b, -0.12f, 1.55f, 1.00f, true, h, true);
                Jib(b, h, 0.82f, 1.20f);
                return (h.Length, top, lantern);
            }
            case "ship_pirate" or "ship_pirate_settler":
            {
                var settler = id.EndsWith("settler", StringComparison.Ordinal);
                var h = new Hull(settler ? 2.4f : 2.2f, settler ? 0.80f : 0.64f, 0.32f, 0.22f, S.Tarred.Lightened(0.06f), S.Driftwood, 0.26f, 0.18f, 0.12f, 0.08f);
                var lantern = LoftHull(b, h);
                // Bones at the bow and on the stern, sails black with tar.
                b.At(new Vector3(X(h, 1f) + 0.07f, RailAt(h, 1f) - 0.10f, 0), Mathf.Pi / 2f, () => b.Skull(Vector3.Zero, 1.35f));
                if (settler) Cargo(b, h, 2); else Guns(b, h, 3, 1);
                var top = Mast(b, 0.24f, 1.50f, 0.82f, true, h, true, true);
                Mast(b, -0.52f, 1.20f, 0.60f, false, h, false, true);
                Jib(b, h, 0.24f, 1.50f, TarredSail);
                return (h.Length, top, lantern);
            }
            default: // small trading ship
            {
                var h = new Hull(2.0f, 0.68f, 0.28f, 0.16f, S.Wood, S.ShutterGreen, 0.28f, 0.16f);
                var lantern = LoftHull(b, h);
                Cargo(b, h, 1);
                var top = Mast(b, 0.18f, 1.45f, 0.86f, true, h);
                Mast(b, -0.52f, 1.05f, 0.52f, false, h);
                Jib(b, h, 0.18f, 1.45f);
                return (h.Length, top, lantern);
            }
        }
    }

    // ---------------------------------------------------------------- hull

    private const int Stations = 11;

    /// <summary>Half width of the hull, 0 = stern, 1 = bow.</summary>
    private static float HalfWidth(Hull h, float t)
    {
        var bow = t > 0.55f ? 1f - Mathf.Pow((t - 0.55f) / 0.45f, 2.2f) : 1f;
        var stern = t < 0.35f ? 0.74f + 0.26f * Mathf.Sin(t / 0.35f * Mathf.Pi / 2f) : 1f;
        return h.Beam / 2f * Mathf.Max(bow, 0.02f) * stern;
    }

    private static float RailAt(Hull h, float t)
    {
        var d = t - 0.42f;
        return h.Height + h.Sheer * (d > 0 ? d * d / 0.336f : d * d / 0.176f * 0.7f);
    }

    private static float X(Hull h, float t) => (t - 0.5f) * h.Length;

    /// <summary>Builds the hull and returns the place of the stern lantern.</summary>
    private static Vector3 LoftHull(BuildingKit b, Hull h)
    {
        var m = b.M;
        // Strakes from the keel to the rail: share of the rail height and of the half width, paint of the strip below.
        (float Y, float W, Paint Paint)[] rings = [(-0.30f, 0.30f, S.Tarred), (0.05f, 0.84f, S.Tarred), (0.50f, 0.97f, h.Strakes), (0.68f, 1.00f, h.Band), (1.00f, 0.95f, h.Strakes.Lightened(0.10f))];
        Vector3 P(float t, int ring, float side)
        {
            var rail = RailAt(h, t);
            var y = rings[ring].Y < 0 ? rings[ring].Y : rings[ring].Y * rail;
            var rake = t > 0.9f ? rings[ring].Y * 0.10f * h.Length * 0.5f * (t - 0.9f) * 10f : 0f; // the stem leans forward
            return new Vector3(X(h, t) + rake, y, side * HalfWidth(h, t) * rings[ring].W);
        }
        for (var i = 0; i < Stations - 1; i++)
        {
            float t0 = i / (Stations - 1f), t1 = (i + 1) / (Stations - 1f);
            foreach (var side in new[] { -1f, 1f })
                for (var r = 0; r + 1 < rings.Length; r++)
                    m.QuadFacing(P(t0, r, side), P(t1, r, side), P(t1, r + 1, side), P(t0, r + 1, side), rings[r + 1].Paint, new Vector3(0.05f, 0.05f, side));
            Deck(t0, t1, -0.075f, 0.93f);
            Rail(t0, t1, 0f, S.WoodLight);
        }
        // Transom with stern windows.
        for (var r = 0; r + 1 < rings.Length; r++) m.QuadFacing(P(0, r, -1), P(0, r, 1), P(0, r + 1, 1), P(0, r + 1, -1), rings[r + 1].Paint, Vector3.Left);
        Castle(0f, h.Stern, h.SternHeight, true);
        if (h.Bow > 0) Castle(1f - h.Bow - 0.04f, 1f - 0.04f, h.BowHeight, false);
        b.Strut(new Vector3(X(h, 0.97f), RailAt(h, 0.95f) - 0.02f, 0), new Vector3(X(h, 1.0f) + h.Length * 0.17f, RailAt(h, 1f) + 0.20f, 0), 0.050f, S.Wood);
        b.M.Box(new Vector3(X(h, 0f) - 0.035f, -0.28f, 0), new Vector3(0.07f, 0.28f + h.Height * 0.8f, 0.045f), S.WoodDark);
        return new Vector3(X(h, 0f) + 0.06f, RailAt(h, 0f) + h.SternHeight + 0.07f, 0);

        void Deck(float t0, float t1, float drop, float share)
        {
            float w0 = HalfWidth(h, t0) * share, w1 = HalfWidth(h, t1) * share, y0 = RailAt(h, t0) + drop, y1 = RailAt(h, t1) + drop;
            m.QuadFacing(new Vector3(X(h, t0), y0, -w0), new Vector3(X(h, t1), y1, -w1), new Vector3(X(h, t1), y1, w1), new Vector3(X(h, t0), y0, w0), S.WoodLight, Vector3.Up);
            // Inside of the bulwark.
            foreach (var s in new[] { -1f, 1f })
                m.QuadFacing(new Vector3(X(h, t0), y0, s * w0), new Vector3(X(h, t1), y1, s * w1), new Vector3(X(h, t1), y1 - drop, s * w1), new Vector3(X(h, t0), y0 - drop, s * w0), h.Strakes.Darkened(0.10f), new Vector3(0, 0, -s));
        }

        void Rail(float t0, float t1, float lift, Paint paint)
        {
            foreach (var s in new[] { -1f, 1f })
                b.Strut(new Vector3(X(h, t0), RailAt(h, t0) + lift, s * HalfWidth(h, t0) * 0.94f), new Vector3(X(h, t1), RailAt(h, t1) + lift, s * HalfWidth(h, t1) * 0.94f), 0.038f, paint);
        }

        // Raised deck at the stern or bow, walls follow the hull line.
        void Castle(float from, float to, float height, bool stern)
        {
            const int n = 3;
            for (var i = 0; i < n; i++)
            {
                float t0 = Mathf.Lerp(from, to, i / (float)n), t1 = Mathf.Lerp(from, to, (i + 1) / (float)n);
                foreach (var s in new[] { -1f, 1f })
                    m.QuadFacing(new Vector3(X(h, t0), RailAt(h, t0), s * HalfWidth(h, t0) * 0.95f), new Vector3(X(h, t1), RailAt(h, t1), s * HalfWidth(h, t1) * 0.95f),
                        new Vector3(X(h, t1), RailAt(h, t1) + height, s * HalfWidth(h, t1) * 0.95f), new Vector3(X(h, t0), RailAt(h, t0) + height, s * HalfWidth(h, t0) * 0.95f), h.Strakes.Lightened(0.06f), new Vector3(0, 0, s));
                Deck(t0, t1, height - 0.045f, 0.95f);
                Rail(t0, t1, height, h.Band);
            }
            foreach (var t in new[] { from, to })
            {
                float w = HalfWidth(h, t) * 0.95f, y = RailAt(h, t);
                var facing = t == from ? Vector3.Left : Vector3.Right;
                m.QuadFacing(new Vector3(X(h, t), y - 0.08f, -w), new Vector3(X(h, t), y - 0.08f, w), new Vector3(X(h, t), y + height, w), new Vector3(X(h, t), y + height, -w), h.Strakes.Lightened(0.03f), facing);
            }
            if (!stern) return;
            var back = new Vector3(X(h, 0f), RailAt(h, 0f), 0);
            for (var i = -1; i <= 1; i++)
            {
                b.M.Box(back + new Vector3(-0.012f, height * 0.18f, i * h.Beam * 0.21f), new Vector3(0.03f, height * 0.62f, h.Beam * 0.15f), S.WindowFrame);
                b.M.Box(new Vector3(X(h, to) + 0.012f, RailAt(h, to) - 0.06f, i * h.Beam * 0.24f), new Vector3(0.03f, height * 0.85f, h.Beam * 0.13f), i == 0 ? S.Door : S.WindowFrame);
            }
            b.M.Box(back + new Vector3(0.06f, height + 0.02f, 0), new Vector3(0.045f, 0.10f, 0.045f), S.Lantern);
            b.Flag(back + new Vector3(0.03f, height, 0), 0.52f, 0.30f, 0f, new Vector3(-1f, 0, 0.15f));
        }
    }

    // ---------------------------------------------------------------- rig

    /// <summary>Mast with square sails. The striped main sail carries the owner's colour, others are plain canvas.</summary>
    /// <summary>Sailcloth of pirates: old canvas dark with tar.</summary>
    private static readonly Paint TarredSail = S.PatchCanvas.Lerp(S.Tarred.Color, 0.76f);

    private static Vector3 Mast(BuildingKit b, float x, float height, float width, bool accent, Hull h, bool topsail = false, bool patched = false)
    {
        var deck = RailAt(h, x / h.Length + 0.5f) - 0.10f;
        var top = new Vector3(x, height, 0);
        b.M.Cylinder(new Vector3(x, deck, 0), 0.032f, height - deck, S.Wood, 6, 0.018f);
        var yaw = 0.62f; // braced, so the sails show their face from every side
        var canvas = patched ? TarredSail : S.Canvas;
        if (topsail)
        {
            var split = height * 0.68f;
            Sail(b, new Vector3(x, split + 0.03f, 0), width * 0.74f, width * 0.56f, height - split - 0.12f, yaw, canvas, false, patched, patched);
            b.M.Cylinder(new Vector3(x, split - 0.05f, 0), 0.075f, 0.05f, S.WoodDark, 7, 0.09f);
            Sail(b, new Vector3(x, deck + 0.24f, 0), width * 1.02f, width * 0.92f, split - deck - 0.32f, yaw, canvas, accent, patched);
        }
        else Sail(b, new Vector3(x, deck + 0.24f, 0), width, width * 0.82f, height - deck - 0.40f, yaw, canvas, accent, patched);
        // Shrouds.
        foreach (var s in new[] { -1f, 1f })
            foreach (var dx in new[] { -0.13f, 0.0f })
            {
                var t = Mathf.Clamp((x + dx) / h.Length + 0.5f, 0.02f, 0.98f);
                b.Strut(new Vector3(x, height * 0.90f, 0), new Vector3(x + dx, RailAt(h, t), s * HalfWidth(h, t) * 0.96f), 0.012f, S.WoodDark.On(Surface.Plain));
            }
        b.A.Flag(top + new Vector3(0, -0.02f, 0), top + new Vector3(0, 0.10f, 0), new Vector3(-0.28f, 0, 0.05f), S.Cloth, 0.8f, 4);
        b.M.Cylinder(top + new Vector3(0, -0.02f, 0), 0.012f, 0.14f, S.Wood, 4);
        return top;
    }

    /// <summary>Square sail between two yards, billowing towards the bow; both sides are drawn.</summary>
    private static void Sail(BuildingKit b, Vector3 foot, float lower, float upper, float height, float yaw, Paint canvas, bool accent, bool torn = false, bool skull = false) => b.At(foot, yaw, () =>
    {
        const int nu = 6, nv = 4;
        Vector3 P(int i, int j)
        {
            float u = i / (float)nu * 2f - 1f, v = j / (float)nv;
            var belly = (1f - u * u * 0.75f) * Mathf.Sin((0.10f + 0.90f * v) * Mathf.Pi) * 0.21f + 0.03f;
            var rag = torn && j == 0 ? 0.075f * TerrainHeights.Hash01(i, (int)(lower * 100), 73) : 0f;
            return new Vector3(belly, v * height + rag + (1f - Mathf.Abs(u)) * 0.05f * (1 - v), u * Mathf.Lerp(lower, upper, v) / 2f);
        }
        Vector3 N(int i, int j)
        {
            var du = P(Math.Min(i + 1, nu), j) - P(Math.Max(i - 1, 0), j);
            var dv = P(i, Math.Min(j + 1, nv)) - P(i, Math.Max(j - 1, 0));
            var n = dv.Cross(du).Normalized();
            return n.X < 0 ? -n : n;
        }
        for (var i = 0; i < nu; i++)
        for (var j = 0; j < nv; j++)
        {
            Vector3 p00 = P(i, j), p10 = P(i + 1, j), p11 = P(i + 1, j + 1), p01 = P(i, j + 1);
            Vector3 n00 = N(i, j), n10 = N(i + 1, j), n11 = N(i + 1, j + 1), n01 = N(i, j + 1);
            // Owner's sails: canvas with vertical bands in the owner's colour.
            var band = accent && i % 2 == 1;
            var kit = band ? b.A : b.M;
            var paint = band ? S.Cloth : torn ? canvas.Lightened(0.09f * TerrainHeights.Hash01(i, (int)(lower * 100), 79)) : canvas;
            kit.TriSmooth(p00, p10, p11, n00, n10, n11, paint);
            kit.TriSmooth(p00, p11, p01, n00, n11, n01, paint);
            var back = paint.Darkened(0.10f);
            kit.TriSmooth(p00, p10, p11, -n00, -n10, -n11, back);
            kit.TriSmooth(p00, p11, p01, -n00, -n11, -n01, back);
        }
        if (skull)
            foreach (var s in new[] { -1f, 1f })
            {
                // On both sides of the topsail, just off the belly of the cloth.
                var c = P(nu / 2, nv / 2) + new Vector3(s * 0.012f, 0, 0);
                b.M.Lump(c + new Vector3(0, height * 0.12f, 0), new Vector3(0.016f, height * 0.17f, height * 0.19f), S.Bone, 0, 0f);
                b.M.Box(c + new Vector3(0, -height * 0.13f, 0), new Vector3(0.026f, height * 0.15f, height * 0.19f), S.Bone);
                foreach (var e in new[] { -1f, 1f }) b.M.Box(c + new Vector3(s * 0.012f, height * 0.04f, e * height * 0.075f), new Vector3(0.018f, height * 0.09f, height * 0.08f), S.Char.On(Surface.Plain));
                b.Strut(c + new Vector3(0, -height * 0.32f, -height * 0.21f), c + new Vector3(0, -height * 0.20f, height * 0.21f), 0.020f, S.Bone);
                b.Strut(c + new Vector3(0, -height * 0.20f, -height * 0.21f), c + new Vector3(0, -height * 0.32f, height * 0.21f), 0.020f, S.Bone);
            }
        foreach (var (y, w) in new[] { (0f, lower), (height, upper) })
            b.Strut(new Vector3(0.02f, y, -w / 2f - 0.05f), new Vector3(0.02f, y, w / 2f + 0.05f), 0.036f, S.WoodDark);
    });

    /// <summary>Triangular sail from the foremast to the bowsprit.</summary>
    private static void Jib(BuildingKit b, Hull h, float mastX, float mastHeight, Paint? canvas = null)
    {
        var tack = new Vector3(X(h, 1.0f) + h.Length * 0.15f, RailAt(h, 1f) + 0.20f, 0);
        var head = new Vector3(mastX + 0.05f, mastHeight * 0.86f, 0);
        var clew = new Vector3(mastX + 0.24f, RailAt(h, 0.85f) + 0.14f, 0.12f);
        foreach (var side in new[] { Vector3.Back, Vector3.Forward }) b.M.TriFacing(tack, head, clew, canvas ?? S.Canvas, side);
        b.Strut(tack, new Vector3(mastX, mastHeight * 0.92f, 0), 0.012f, S.WoodDark.On(Surface.Plain));
    }

    // ---------------------------------------------------------------- load

    private static void Cargo(BuildingKit b, Hull h, int rows)
    {
        for (var i = 0; i < rows; i++)
        {
            var x = h.Length * (0.30f - 0.20f * i) - 0.05f;
            var y = RailAt(h, x / h.Length + 0.5f) - 0.075f;
            b.Crate(x, 0.12f, 0.17f, 0.15f, y);
            b.Barrel(x + 0.03f, -0.14f, 0.85f, y);
            if (i > 0) b.Sack(x - 0.16f, -0.02f, 0.85f, null, y);
        }
    }

    /// <summary>Gun ports with red lids and barrels on both sides.</summary>
    private static void Guns(BuildingKit b, Hull h, int perSide, int decks)
    {
        for (var d = 0; d < decks; d++)
        for (var i = 0; i < perSide; i++)
        {
            var t = Mathf.Lerp(0.24f, 0.74f, (i + 0.5f * (d % 2)) / Mathf.Max(1, perSide - 1));
            var y = RailAt(h, t) * (decks == 1 ? 0.52f : 0.36f + 0.34f * d);
            foreach (var s in new[] { -1f, 1f })
            {
                var z = s * HalfWidth(h, t) * 0.97f;
                b.M.Box(new Vector3(X(h, t), y, z), new Vector3(0.085f, 0.075f, 0.03f), S.Char.On(Surface.Plain));
                b.M.Box(new Vector3(X(h, t), y + 0.078f, z + s * 0.030f), new Vector3(0.090f, 0.018f, 0.065f), S.SignalRed);
                b.M.Box(new Vector3(X(h, t), y + 0.022f, z + s * 0.045f), new Vector3(0.030f, 0.030f, 0.090f), S.Iron);
            }
        }
    }
}

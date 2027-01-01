using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Paints the heaped clouds of the photo mode (DD-170) out of a few large, soft dabs, the way one would with a broad brush: far
/// heads first, every lower one in front of the base of those above it. Only upper edges stand out, everything else melts into the cloud;
/// detail as fine as on the houses below would pull the eye to the sky. The picture holds no light: red and green are the slope (right and
/// up), blue the height within the cloud, alpha the shape. So <c>sky.gdshader</c> can light it from any side and in any colour. Half a turn
/// of the horizon wide and 45 degrees high, it repeats sideways. The deck of rain and storm is painted the same way, row over row down to
/// the horizon. <c>--paint-sky=&lt;dir&gt;</c> writes the files for <c>client/assets/sky</c>.</summary>
public static class SkyPainter
{
    public const int Width = 4096, Height = 1024;
    private const float PixelsPerDegree = Width / 180f;

    /// <param name="Lean">-1 the tower stands on the left and runs out to the right, 1 the other way round.</param>
    private readonly record struct Heap(float Azimuth, float Base, float Wide, float High, float Lean, int Seed);

    // From far to near: low banks on the horizon, then the towers.
    private static readonly Heap[] Heaps =
    [
        new(8f, 1.2f, 20f, 2.4f, -0.4f, 1), new(37f, 1.0f, 15f, 1.8f, 0.5f, 2), new(64f, 1.3f, 24f, 2.8f, 0.2f, 3), new(101f, 1.1f, 18f, 2.0f, -0.6f, 4),
        new(128f, 1.2f, 22f, 2.6f, 0.4f, 5), new(160f, 1.0f, 17f, 2.0f, -0.2f, 6),
        new(50f, 4.2f, 16f, 4.0f, 0.5f, 7), new(108f, 3.8f, 19f, 4.6f, -0.5f, 8), new(171f, 4.4f, 14f, 3.6f, 0.6f, 9),
        new(22f, 5.6f, 38f, 15.5f, -0.75f, 10), new(82f, 6.0f, 34f, 13.0f, 0.80f, 11), new(141f, 5.4f, 40f, 17.5f, 0.70f, 12),
    ];

    public static Image Paint() => Paint(Heaps, false);

    /// <summary>Closed deck: rolling banks from high above down to the horizon, every lower row in front of the one above it.</summary>
    public static Image PaintDeck()
    {
        var random = new RandomNumberGenerator { Seed = 1631 };
        var rows = new List<Heap>();
        foreach (var at in new[] { 44f, 38f, 32.5f, 27f, 22f, 17.5f, 13.5f, 10f, 7f, 4.6f, 2.6f })
        {
            var high = at * 0.24f + 2.2f;
            var count = Mathf.Max(4, Mathf.RoundToInt(180f / (high * 3.4f)));
            for (var n = 0; n < count; n++)
                rows.Add(new Heap((n + random.RandfRange(0.1f, 0.9f)) * 180f / count, at - high * random.RandfRange(0.45f, 0.95f), 180f / count * random.RandfRange(1.35f, 1.9f),
                    high * random.RandfRange(0.75f, 1.35f), random.RandfRange(0.15f, 0.8f), 100 + rows.Count));
        }
        return Paint([.. rows], true);
    }

    private static Image Paint(Heap[] heaps, bool closed)
    {
        var (nx, ny, up, alpha) = (new float[Width * Height], new float[Width * Height], new float[Width * Height], new float[Width * Height]);
        foreach (var heap in heaps) Add(heap, closed, nx, ny, up, alpha);
        var data = new byte[Width * Height * 4];
        static byte B(float v) => (byte)Mathf.Clamp(v * 255f + 0.5f, 0f, 255f);
        for (var i = 0; i < alpha.Length; i++)
            (data[i * 4], data[i * 4 + 1], data[i * 4 + 2], data[i * 4 + 3]) = (B(nx[i] * 0.5f + 0.5f), B(ny[i] * 0.5f + 0.5f), B(up[i]), B(alpha[i]));
        return Image.CreateFromData(Width, Height, false, Image.Format.Rgba8, data);
    }

    private static void Add(Heap heap, bool closed, float[] nx, float[] ny, float[] up, float[] alpha)
    {
        var random = new RandomNumberGenerator { Seed = (ulong)(1602 + heap.Seed * 7919) };
        var (wide, high) = (heap.Wide * PixelsPerDegree, heap.High * PixelsPerDegree);
        var (left, floor) = (heap.Azimuth * PixelsPerDegree - wide / 2f, heap.Base * PixelsPerDegree);
        // Outline: a tower that runs out to one side in smaller and smaller heads.
        var heads = Enumerable.Range(0, 7).Select(n => (At: (n + random.RandfRange(0.2f, 0.8f)) / 7f, Size: random.RandfRange(0.72f, 1.05f))).ToArray();
        float Top(float x)
        {
            var side = heap.Lean < 0f ? x : 1f - x;
            var lean = Mathf.Abs(heap.Lean);
            var peak = Mathf.Lerp(0.5f, 0.24f, lean);
            var body = side < peak ? Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(1f - side / peak, 2.4f))) : Mathf.Pow(1f - (side - peak) / (1f - peak), Mathf.Lerp(0.8f, 1.5f, lean));
            var head = heads.Max(h => h.Size * (1f - Mathf.Pow(Mathf.Min(1f, Mathf.Abs(x - h.At) * 8.5f), 2f) * 0.42f));
            return Mathf.Max(0.05f, body * head);
        }
        var margin = (int)(high * 0.35f) + 8;
        var (w, h) = ((int)wide + margin * 2, (int)high + margin * 2);
        var (x0, y0) = ((int)left - margin, (int)floor - margin);
        var (sx, sy, a) = (new float[w * h], new float[w * h], new float[w * h]);

        var dabs = new List<(float X, float Y, float R, float Order)>();
        void Brush(float perHeight, float inside, float from, float to, float back)
        {
            // Low banks are long: fewer and larger dabs, or they turn into pearls.
            var flat = Mathf.SmoothStep(3f, 7f, heap.Wide / heap.High);
            var count = Math.Max(5, (int)(perHeight * wide / high * Mathf.Lerp(1f, 0.62f, flat)));
            for (var n = 0; n < count; n++)
            {
                var at = (n + random.Randf()) / count;
                var top = Top(at) * high;
                var r = Mathf.Max(random.RandfRange(from, to) * Mathf.Lerp(1f, 1.35f, flat) * high * Mathf.Lerp(0.34f, 1f, top / high), 4f);
                var y = Mathf.Max(top * (1f - inside * random.Randf()) - r * 0.85f, 0f);
                // The higher, the further in: no end stands upright like a wall.
                var end = r * 0.8f + Mathf.Min(y * random.RandfRange(0.25f, 0.7f), wide * 0.3f);
                var x = Mathf.Clamp(at * wide, end, wide - end);
                dabs.Add((margin + x, margin + y, r, y + back * high + random.RandfRange(-0.08f, 0.08f) * high));
            }
        }
        Brush(9f, 1f, 0.24f, 0.38f, 2f); // behind all others, so no sky shows through
        Brush(11f, 0.9f, 0.18f, 0.31f, 0f);
        Brush(12f, 0.75f, 0.10f, 0.18f, 0f);
        dabs.Sort((one, other) => other.Order.CompareTo(one.Order));
        foreach (var (x, y, r, _) in dabs)
        {
            var rim = 1f - Mathf.Max(0.12f, 3f / r);
            for (var py = Math.Max(0, (int)(y - r)); py <= Math.Min(h - 1, (int)(y + r) + 1); py++)
            for (var px = Math.Max(0, (int)(x - r)); px <= Math.Min(w - 1, (int)(x + r) + 1); px++)
            {
                var (dx, dy) = ((px - x) / r, (py - y) / r);
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d >= 1f) continue;
                var i = py * w + px;
                var shape = 1f - Mathf.SmoothStep(rim, 1f, d);
                // A wide soft edge, and the lower half melts away entirely.
                var cover = (1f - Mathf.SmoothStep(0.70f, 1f, d)) * Mathf.SmoothStep(-0.9f, 0.35f, dy);
                if (a[i] < 0.5f) cover = Mathf.Max(cover, shape * (1f - a[i]));
                sx[i] = Mathf.Lerp(sx[i], dx, cover);
                sy[i] = Mathf.Lerp(sy[i], dy, cover);
                a[i] += (1f - a[i]) * shape;
            }
        }
        // Once more over everything with a soft brush; weighted with the shape, so nothing bleeds in from the sky.
        for (var i = 0; i < a.Length; i++) (sx[i], sy[i]) = (sx[i] * a[i], sy[i] * a[i]);
        var weight = (float[])a.Clone();
        var soft = Mathf.Max(1, Mathf.RoundToInt(high * 0.017f));
        Soften(sx, w, h, soft);
        Soften(sy, w, h, soft);
        Soften(weight, w, h, soft);
        Soften(a, w, h, Mathf.Max(1, Mathf.RoundToInt(high * 0.008f)));

        var middle = margin + wide / 2f;
        for (var y = 0; y < h; y++)
        {
            var row = Height - 1 - (y + y0);
            if (row is < 0 or >= Height) continue;
            for (var x = 0; x < w; x++)
            {
                var n = y * w + x;
                // Flat base that frays out softly.
                var along = (x - margin) / high;
                var hem = margin + (Mathf.Sin(along * 4.3f + heap.Seed) * 0.6f + Mathf.Sin(along * 10.7f + heap.Seed * 2.3f) * 0.4f) * high * 0.022f;
                var edge = Mathf.SmoothStep(0.15f, 0.85f, a[n]);
                edge *= closed ? Mathf.SmoothStep(-high * 0.1f, high * 0.35f, y - margin) : Mathf.SmoothStep(-high * 0.02f - 1f, high * 0.11f + 3f, y - hem);
                if (edge <= 0f) continue;
                var tilt = new Vector2((x - middle) / wide * 1.1f, (y - margin) / high * 0.9f - 0.3f);
                var slope = new Vector2(sx[n], sy[n]) / Mathf.Max(weight[n], 0.001f) * 0.72f + tilt * 0.6f;
                if (slope.LengthSquared() > 0.97f) slope = slope.Normalized() * 0.985f;
                var i = row * Width + Mathf.PosMod(x + x0, Width);
                var cover = alpha[i] < 0.01f ? 1f : edge; // nothing below it yet
                nx[i] = Mathf.Lerp(nx[i], slope.X, cover);
                ny[i] = Mathf.Lerp(ny[i], slope.Y, cover);
                up[i] = Mathf.Lerp(up[i], Mathf.Clamp((y - margin) / high, 0f, 1f), cover);
                alpha[i] += (1f - alpha[i]) * edge;
            }
        }
    }

    /// <summary>Three box blurs, close to a round soft brush.</summary>
    private static void Soften(float[] z, int w, int h, int radius)
    {
        var line = new float[Math.Max(w, h)];
        void Run(int start, int step, int count)
        {
            for (var n = 0; n < count; n++) line[n] = z[start + n * step];
            var sum = 0f;
            for (var n = -radius; n <= radius; n++) sum += line[Math.Clamp(n, 0, count - 1)];
            for (var n = 0; n < count; n++)
            {
                z[start + n * step] = sum / (radius * 2 + 1);
                sum += line[Math.Min(n + radius + 1, count - 1)] - line[Math.Max(n - radius, 0)];
            }
        }
        for (var pass = 0; pass < 3; pass++)
        {
            for (var y = 0; y < h; y++) Run(y * w, 1, w);
            for (var x = 0; x < w; x++) Run(x, w, h);
        }
    }
}

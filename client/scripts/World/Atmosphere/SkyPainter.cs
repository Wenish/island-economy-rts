using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Paints the heaped clouds of the photo mode (DD-170) out of thousands of round dabs, the way one would with a brush: far dabs first,
/// every lower one over the base of those above it. The picture holds no light: red and green are the slope of the dab (right and up),
/// blue the height within the cloud, alpha the shape. So <c>sky.gdshader</c> can light it from any side and in any colour. Half a turn of
/// the horizon wide and 45 degrees high, it repeats sideways. The deck of rain and storm is painted the same way, row over row down to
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
        var dabs = new List<(float X, float Y, float R, float Order)>();
        // Broad masses that fill the cloud, heads on them, and small curls along the outline only.
        void Brush(int count, float inside, float from, float to)
        {
            for (var n = 0; n < count; n++)
            {
                var x = random.Randf();
                var top = Top(x) * high;
                var y = top * (1f - inside * Mathf.Pow(random.Randf(), 1.4f));
                var r = Mathf.Max(random.RandfRange(from, to) * high * Mathf.Lerp(0.30f, 1f, top / high), 3f);
                dabs.Add((left + x * wide, floor + Mathf.Max(y - r * 0.80f, 0f), r, y + random.RandfRange(-0.06f, 0.06f) * high));
            }
        }
        var span = heap.Wide / heap.High;
        Brush((int)(span * 22f), 1f, 0.22f, 0.34f);
        for (var n = 0; n < dabs.Count; n++) dabs[n] = dabs[n] with { Order = dabs[n].Order + 2f * high }; // behind all others, so no sky shows through
        Brush((int)(span * 34f), 1f, 0.14f, 0.26f);
        Brush((int)(span * 52f), 0.75f, 0.06f, 0.13f);
        Brush((int)(span * 110f), 0.30f, 0.020f, 0.055f);
        dabs.Sort((a, b) => b.Order.CompareTo(a.Order));
        var middle = left + wide / 2f;
        foreach (var (x, y, r, _) in dabs)
        {
            var (y0, y1) = (Math.Max(0, (int)(y - r)), Math.Min(Height - 1, (int)(y + r) + 1));
            var tilt = new Vector2((x - middle) / wide * 1.1f, (y - floor) / high * 0.9f - 0.25f);
            for (var py = y0; py <= y1; py++)
            for (var px = (int)(x - r); px <= (int)(x + r) + 1; px++)
            {
                var (dx, dy) = ((px - x) / r, (py - y) / r);
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                var cover = Mathf.Clamp((1f - d) * r / 1.6f, 0f, 1f);
                // Flat base, a little torn.
                var hem = floor + Mathf.Sin(px * 0.021f + heap.Seed) * 2.5f + Mathf.Sin(px * 0.083f) * 1.3f;
                cover *= closed ? Mathf.SmoothStep(floor - high * 0.1f, floor + high * 0.35f, py) : Mathf.SmoothStep(hem - 1f, hem + high * 0.05f + 3f, py);
                if (cover <= 0f) continue;
                var shape = cover;
                // Only the upper edge of a dab stands out, its lower half melts into the cloud.
                cover *= Mathf.SmoothStep(-0.75f, 0.25f, dy);
                var i = (Height - 1 - py) * Width + Mathf.PosMod(px, Width);
                var slope = new Vector2(dx, dy) * 0.62f + tilt * 0.62f;
                if (slope.LengthSquared() > 0.97f) slope = slope.Normalized() * 0.985f;
                if (alpha[i] < 0.01f) cover = 1f; // nothing below it yet
                nx[i] = Mathf.Lerp(nx[i], slope.X, cover);
                ny[i] = Mathf.Lerp(ny[i], slope.Y, cover);
                up[i] = Mathf.Lerp(up[i], Mathf.Clamp((py - floor) / high, 0f, 1f), cover);
                alpha[i] += (1f - alpha[i]) * shape;
            }
        }
    }
}

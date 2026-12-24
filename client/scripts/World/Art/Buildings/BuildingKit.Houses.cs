using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Larger parts of dwelling houses (DD-120): log walls, half-timbered houses, shaped gables, outside stairs, oriels.</summary>
public sealed partial class BuildingKit
{
    /// <summary>Hut of stacked round logs that cross at the corners, on a low stone base. The outer side of the logs is the wall surface.</summary>
    public House AddLogHouse(Vector3 at, float sx, float sz, float wall, float roof, Paint logs, Paint roofPaint, bool ridgeX = true, Paint? gable = null, float eave = 0.11f)
    {
        const float r = 0.046f, stone = 0.07f;
        M.Box(at + new Vector3(0, -Sink, 0), new Vector3(sx + 0.03f, stone + Sink, sz + 0.03f), S.StoneDark, S.Stone);
        M.Box(at + new Vector3(0, stone, 0), new Vector3(sx - r * 2f, wall - stone, sz - r * 2f), logs.Darkened(0.35f));
        var rows = Mathf.Max(3, Mathf.RoundToInt((wall - stone) / (r * 1.9f)));
        for (var side = 0; side < 4; side++)
        {
            var along = side % 2 == 0 ? sx : sz;
            On(at, sx, sz, (Side)side, () =>
            {
                for (var i = 0; i < rows; i++)
                {
                    // Every second wall lies half a log higher, so the ends interlock.
                    var y = stone + (i + (side % 2 == 0 ? 0.5f : 0.95f)) * (wall - stone) / (rows + 0.4f);
                    M.LogX(new Vector3(0, y, -r), r, along + 0.09f, logs.Darkened(0.07f * ((i + side) % 3)), 6);
                }
            });
        }
        GableRoof(at + new Vector3(0, wall, 0), sx - 0.02f, sz - 0.02f, roof, roofPaint, gable ?? logs, ridgeX, eave);
        return new House(at, sx, sz, wall, roof, ridgeX, roofPaint);
    }

    /// <summary>Half-timbered house on a high base of field stones.</summary>
    public House AddTimberHouse(Vector3 at, float sx, float sz, float wall, float roof, Paint roofPaint, bool ridgeX = true, float stone = 0.26f, float eave = 0.10f, Paint? gable = null)
    {
        M.Box(at + new Vector3(0, -Sink, 0), new Vector3(sx + 0.07f, stone + Sink, sz + 0.07f), S.Stone, S.StoneLight.On(Surface.Plain));
        M.Box(at + new Vector3(0, stone, 0), new Vector3(sx, wall - stone, sz), S.Timbered);
        M.Box(at + new Vector3(0, stone, 0), new Vector3(sx + 0.035f, 0.045f, sz + 0.035f), S.TimberFrame);
        GableRoof(at + new Vector3(0, wall, 0), sx, sz, roof, roofPaint, gable ?? S.Timbered, ridgeX, eave);
        return new House(at, sx, sz, wall, roof, ridgeX, roofPaint);
    }

    /// <summary>Light stone band around a house at height <paramref name="y"/> (storey line, cornice).</summary>
    public void Course(House h, float y, float outward = 0.025f, float height = 0.04f, Paint? paint = null) =>
        M.Box(h.At + new Vector3(0, y, 0), new Vector3(h.Sx + outward * 2f, height, h.Sz + outward * 2f), paint ?? S.StoneLight.On(Surface.Plain));

    /// <summary>Corner stones in alternating widths on all four sides of a house.</summary>
    public void Quoins(House h, float from, float to, Paint? paint = null)
    {
        var stone = (paint ?? S.StoneLight).On(Surface.Plain);
        var n = Mathf.Max(2, Mathf.RoundToInt((to - from) / 0.13f));
        foreach (var x in new[] { -1f, 1f })
        foreach (var z in new[] { -1f, 1f })
            for (var i = 0; i < n; i++)
            {
                var size = i % 2 == 0 ? new Vector2(0.15f, 0.09f) : new Vector2(0.09f, 0.15f);
                M.Box(h.At + new Vector3(x * (h.Sx / 2f + 0.012f - size.X / 2f), from + i * (to - from) / n, z * (h.Sz / 2f + 0.012f - size.Y / 2f)),
                    new Vector3(size.X, (to - from) / n - 0.012f, size.Y), stone.Darkened(0.04f * (i % 2)));
            }
    }

    /// <summary>Stepped gable in front of a roof end: local XY plane, <paramref name="at"/> is the middle of the wall head, front = +Z.
    /// <paramref name="width"/> and <paramref name="height"/> are those of the roof behind it.</summary>
    public void StepGable(Vector3 at, float width, float height, Paint wall, int steps = 4, float thick = 0.10f)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        var rise = height / steps;
        for (var i = 0; i <= steps; i++)
        {
            var w = i == steps ? 0.17f : width * (1f - i / (float)steps) + 0.05f;
            var high = i == steps ? 0.10f : rise;
            M.Box(at + new Vector3(0, i * rise, 0), new Vector3(w, high, thick), wall);
            // Copings only on the steps that show.
            var next = i == steps ? 0f : i == steps - 1 ? 0.17f : width * (1f - (i + 1) / (float)steps) + 0.05f;
            if (i == steps) M.Box(at + new Vector3(0, i * rise + high, 0), new Vector3(w + 0.05f, 0.035f, thick + 0.05f), trim);
            else
                foreach (var s in new[] { -1f, 1f })
                    M.Box(at + new Vector3(s * (w + next) / 4f, (i + 1) * rise, 0), new Vector3((w - next) / 2f + 0.05f, 0.035f, thick + 0.05f), trim);
        }
    }

    /// <summary>Curved gable (Dutch style) in front of a roof end: swung shoulders, a neck and a round head. Same place as <see cref="StepGable"/>.</summary>
    public void CurvedGable(Vector3 at, float width, float height, Paint wall, float thick = 0.10f)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        // Height and half width as shares of the roof; never narrower than the roof line behind it.
        (float Y, float W)[] line = [(0f, 1.03f), (0.10f, 1.00f), (0.19f, 0.93f), (0.27f, 0.82f), (0.36f, 0.74f), (0.36f, 0.68f), (0.48f, 0.66f), (0.58f, 0.60f), (0.67f, 0.50f), (0.76f, 0.43f), (0.76f, 0.37f), (0.98f, 0.35f), (1.06f, 0.29f), (1.12f, 0.19f), (1.15f, 0.06f)];
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            if (b.Y - a.Y < 0.001f)
            {
                M.Box(at + new Vector3(0, a.Y * height - 0.02f, 0), new Vector3(a.W * width + 0.05f, 0.035f, thick + 0.05f), trim);
                continue;
            }
            M.TaperedBox(at + new Vector3(0, a.Y * height, 0), new Vector2(a.W * width, thick), new Vector2(b.W * width, thick), (b.Y - a.Y) * height, wall);
            // Coping along the curve.
            foreach (var s in new[] { -1f, 1f })
                Strut(at + new Vector3(s * a.W * width / 2f, a.Y * height, 0), at + new Vector3(s * b.W * width / 2f, b.Y * height, 0), thick * 0.62f, trim);
        }
        M.Lump(at + new Vector3(0, 1.17f * height + 0.03f, 0), Vector3.One * 0.045f, trim, 0, 0f);
    }

    /// <summary>Solid stone stairs that climb along local +X to a landing, with a parapet on the +Z side. x = 0 is the first step.</summary>
    public void OutsideStairs(Vector3 at, float run, float landing, float width, float top, int steps = 6)
    {
        var stone = S.StoneLight.On(Surface.Plain);
        for (var i = 0; i < steps; i++)
        {
            var high = top * (i + 1) / (steps + 1);
            var x = (i + 0.5f) * run / steps;
            M.Box(at + new Vector3(x, -Sink, 0), new Vector3(run / steps + 0.002f, high + Sink, width), S.Stone, stone.Darkened(0.04f * (i % 2)));
            M.Box(at + new Vector3(x, -Sink, width / 2f), new Vector3(run / steps + 0.002f, high + Sink + 0.12f, 0.055f), S.Stone, stone);
        }
        var end = run + landing / 2f;
        M.Box(at + new Vector3(end, -Sink, 0), new Vector3(landing, top + Sink, width), S.Stone, stone);
        M.Box(at + new Vector3(end, -Sink, width / 2f), new Vector3(landing + 0.02f, top + Sink + 0.13f, 0.055f), S.Stone, stone);
        M.Box(at + new Vector3(run + landing, -Sink, 0), new Vector3(0.055f, top + Sink + 0.13f, width + 0.05f), S.Stone, stone);
    }

    /// <summary>Oriel on a wall (local z = 0 is the wall): corbel, a storey with windows on three sides, small roof.</summary>
    public void Oriel(float x, float y, float width, float height, float depth, Paint walls, Paint roof, bool pointed = false)
    {
        var mid = depth / 2f - 0.02f;
        M.TaperedBox(new Vector3(x, y - 0.13f, mid - depth * 0.22f), new Vector2(width * 0.55f, depth * 0.35f), new Vector2(width, depth), 0.13f, S.Stone.On(Surface.Plain));
        M.Box(new Vector3(x, y, mid), new Vector3(width + 0.04f, 0.035f, depth + 0.04f), S.StoneLight.On(Surface.Plain));
        M.Box(new Vector3(x, y + 0.03f, mid), new Vector3(width, height - 0.03f, depth), walls);
        At(new Vector3(x, 0, depth - 0.02f), 0, () => Windows(2, width * 0.88f, y + 0.12f, width * 0.30f, height * 0.52f));
        foreach (var s in new[] { -1f, 1f })
            At(new Vector3(x + s * width / 2f, 0, mid), s * Mathf.Pi / 2f, () => Window(0, y + 0.12f, depth * 0.50f, height * 0.52f));
        if (pointed) GableRoof(new Vector3(x, y + height, mid - 0.06f), width, depth + 0.12f, width * 0.62f, roof, walls, false, 0.05f, 0.04f);
        else LeanRoof(new Vector3(x, y + height - 0.01f, mid + 0.02f), width + 0.10f, depth + 0.08f, depth * 0.75f, roof);
    }

    /// <summary>Round stair tower with narrow windows that climb around it and a pointed roof.</summary>
    public void StairTower(Vector3 at, float radius, float height, float roof, Paint walls, Paint roofPaint, float facing = 0f)
    {
        M.Cylinder(at + new Vector3(0, -Sink, 0), radius * 1.08f, 0.12f + Sink, S.StoneDark, 12);
        M.Cylinder(at + new Vector3(0, 0.10f, 0), radius, height - 0.10f, walls, 12);
        M.Cylinder(at + new Vector3(0, height * 0.52f, 0), radius * 1.05f, 0.035f, S.StoneLight.On(Surface.Plain), 12);
        Spire(at + new Vector3(0, height, 0), radius * 1.24f, roof, roofPaint, 12);
        for (var i = 0; i < 4; i++)
        {
            var a = facing + (i - 1) * 0.95f;
            At(at + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius * 0.96f, a, () => Window(0, height * (0.22f + 0.19f * i), 0.10f, 0.18f));
        }
    }

    // ---------------------------------------------------------------- palaces

    /// <summary>Mansard roof: a steep lower slope and a flat upper one. Returns the height of the ridge above <paramref name="at"/>.</summary>
    public float MansardRoof(Vector3 at, float sx, float sz, float lower, float upper, Paint roof, float inset = 0.13f, float eave = 0.06f)
    {
        var half = Mathf.Min(sx, sz) / 2f + eave;
        HipRoof(at, sx, sz, lower, roof, eave, 1f - inset / half);
        var (tx, tz) = (sx + (eave - inset) * 2f, sz + (eave - inset) * 2f);
        M.Box(at + new Vector3(0, lower - 0.015f, 0), new Vector3(tx + 0.04f, 0.04f, tz + 0.04f), S.StoneLight.On(Surface.Plain));
        HipRoof(at + new Vector3(0, lower + 0.035f, 0), tx, tz, upper, roof.Lightened(0.05f), 0.0f);
        return lower + 0.035f + upper;
    }

    /// <summary>Window in the lower slope of a mansard roof; use inside <see cref="On(House, Side, Action)"/>, <paramref name="y"/> is the wall head.</summary>
    public void MansardDormer(float x, float y, Paint roof, float width = 0.20f)
    {
        M.Box(new Vector3(x, y + 0.02f, -0.08f), new Vector3(width, 0.24f, 0.20f), S.PlasterWhite);
        At(new Vector3(x, 0, 0.02f), 0, () => Window(0, y + 0.07f, width * 0.56f, 0.16f));
        GableRoof(new Vector3(x, y + 0.25f, -0.08f), width, 0.20f, width * 0.45f, roof, S.StoneLight.On(Surface.Plain), false, 0.03f, 0.03f);
    }

    /// <summary>Tall palace window in a light stone surround with a small pediment.</summary>
    public void GrandWindow(float x, float y, float w = 0.18f, float h = 0.33f)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        M.Box(new Vector3(x, y - 0.02f, 0.002f), new Vector3(w + 0.075f, h + 0.055f, 0.024f), trim);
        Window(x, y, w, h);
        M.TaperedBox(new Vector3(x, y + h + 0.03f, 0.022f), new Vector2(w + 0.12f, 0.055f), new Vector2(w * 0.25f, 0.035f), 0.065f, trim);
    }

    /// <summary>Body of revolution: rings of (height, radius), closed at the top.</summary>
    public void Turned(Vector3 at, Paint paint, int segments, params (float Y, float R)[] rings)
    {
        for (var i = 0; i + 1 < rings.Length; i++)
            M.Cylinder(at + new Vector3(0, rings[i].Y, 0), rings[i].R, rings[i + 1].Y - rings[i].Y, i % 2 == 0 ? paint : paint.Lightened(0.05f), segments, rings[i + 1].R);
    }

    /// <summary>Onion dome with a gilded knob.</summary>
    public void Onion(Vector3 at, float radius, float height, Paint paint, int segments = 12)
    {
        float r = radius, h = height;
        M.Cylinder(at + new Vector3(0, -0.02f, 0), r * 1.12f, 0.045f, S.StoneLight.On(Surface.Plain), segments);
        Turned(at + new Vector3(0, 0.02f, 0), paint, segments, (0, r * 0.90f), (h * 0.12f, r * 1.10f), (h * 0.28f, r * 1.14f), (h * 0.44f, r * 0.94f), (h * 0.58f, r * 0.58f), (h * 0.72f, r * 0.28f), (h, r * 0.07f));
        M.Cylinder(at + new Vector3(0, h, 0), 0.014f, 0.14f, S.Gold, 4);
        M.Lump(at + new Vector3(0, h + 0.15f, 0), Vector3.One * 0.036f, S.Gold, 0, 0f);
    }

    /// <summary>White round tower with stone bands. <paramref name="windows"/> looks towards <paramref name="facing"/> and both sides of it.</summary>
    public void PalaceTower(Vector3 at, float radius, float height, float facing, int segments = 14, bool ground = true, float spread = 0.95f)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        M.Cylinder(at + new Vector3(0, -Sink, 0), radius * 1.07f, 0.18f + Sink, S.StoneLight, segments);
        M.Cylinder(at + new Vector3(0, 0.16f, 0), radius, height - 0.16f, S.PlasterWhite, segments);
        if (height > 0.9f) M.Cylinder(at + new Vector3(0, 0.62f, 0), radius * 1.06f, 0.04f, trim, segments);
        M.Cylinder(at + new Vector3(0, height - 0.05f, 0), radius * 1.10f, 0.06f, trim, segments);
        for (var i = -1; i <= 1; i++)
        {
            var a = facing + i * spread;
            At(at + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * radius * 0.97f, a, () =>
            {
                if (ground) Window(0, 0.26f, 0.13f, 0.26f);
                if (height > 0.9f) Window(0, 0.74f, 0.13f, 0.32f);
                if (height > 1.35f) Window(0, 1.18f, 0.12f, 0.18f);
            });
        }
    }

    /// <summary>Row of columns on an arc with an entablature; angles in radians, 0 = front.</summary>
    public void CurvedColonnade(Vector3 center, float radius, float from, float to, int columns, float height, float thick = 0.036f, float floor = 0.06f)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        Vector3 P(float a, float r) => center + new Vector3(Mathf.Sin(a) * r, 0, Mathf.Cos(a) * r);
        for (var i = 0; i < columns; i++) Column(P(Mathf.Lerp(from, to, i / (columns - 1f)), radius) + new Vector3(0, floor, 0), thick, height - floor);
        var parts = (columns - 1) * 2;
        for (var i = 0; i < parts; i++)
        {
            var a = Mathf.Lerp(from, to, (i + 0.5f) / parts);
            var length = 2f * (radius + 0.06f) * Mathf.Tan(Mathf.Abs(to - from) / parts / 2f) + 0.012f;
            At(P(a, radius) + new Vector3(0, height, 0), a, () =>
            {
                M.Box(Vector3.Zero, new Vector3(length, 0.07f, 0.11f), trim);
                M.Box(new Vector3(0, 0.065f, 0), new Vector3(length + 0.01f, 0.03f, 0.15f), trim.Lightened(0.05f));
            });
        }
    }

    /// <summary>Round steps that fan out from a door.</summary>
    public void FanSteps(Vector3 at, float radius, float top, int count = 3)
    {
        for (var i = 0; i < count; i++)
            M.Cylinder(at + new Vector3(0, -Sink, 0), radius * (1f - 0.24f * i), top * (i + 1) / count + Sink, S.StoneLight.On(Surface.Plain).Darkened(0.04f * (i % 2)), 14);
    }
}

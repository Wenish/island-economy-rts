using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI;

/// <summary>The islands behind the main menu and on the sea chart, both at the same place so the chart can fade into
/// the menu. Coordinates and radii belong to a 1920 x 1080 frame.</summary>
public static class SeaIslands
{
    private static readonly Color Shallows = new(UiTokens.Hex("2B5A63"), 0.30f);
    private static readonly Color Beach = new(UiTokens.Hex("B9A57A"), 0.55f);
    private static readonly Color Land = new(UiTokens.Hex("4F6E3E"), 0.55f);
    private static readonly Color Forest = new(UiTokens.Hex("3C5A31"), 0.55f);

    /// <summary>Scale of the beach ring, the coast line of the chart.</summary>
    public const float Coast = 0.85f;

    /// <summary>Islands of the Penpot frame at 1920 x 1080: centre and half size of the shallows ring.</summary>
    public static readonly (float X, float Y, float Rx, float Ry)[] All =
    {
        (1178, 315, 216, 164), (1627, 628, 294, 260), (1049, 791, 152, 131), (1849, 202, 172, 131),
        (1381, 997, 128, 100), (765, 129, 100, 71), (583, 934, 120, 83),
    };

    /// <summary>Dark sea with a lighter centre, stretched over the whole screen.</summary>
    public static ImageTexture Sea()
    {
        var sea = new Gradient();
        sea.SetColor(0, UiTokens.Hex("21505D"));
        sea.SetColor(1, UiTokens.Hex("0E1D24"));
        var gradient = new GradientTexture2D
        {
            Gradient = sea, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.56f, 0.52f), FillTo = new Vector2(1.08f, 1.05f),
            Width = 256, Height = 144,
        };
        // A gradient texture fills itself at the end of the frame, the loading screen needs it at once.
        return ImageTexture.CreateFromImage(gradient.GetImage());
    }

    public static void Paint(Rid item, Vector2 offset, Vector2 scale)
    {
        var s = Math.Min(scale.X, scale.Y);
        for (var i = 0; i < All.Length; i++)
        {
            var (x, y, rx, ry) = All[i];
            var c = offset + new Vector2(x, y) * scale;
            Fill(item, Outline(c, rx * s, ry * s, i, 1f), Shallows);
            Fill(item, Outline(c, rx * s, ry * s, i, Coast), Beach);
            Fill(item, Outline(c, rx * s, ry * s, i, 0.71f), Land);
            Fill(item, Outline(c + new Vector2(rx * s * 0.04f, ry * s * 0.03f), rx * s, ry * s, i + 11, 0.47f), Forest);
        }
    }

    /// <summary>Organic closed shape: an ellipse with three seeded harmonics on the radius.</summary>
    public static Vector2[] Outline(Vector2 c, float rx, float ry, int seed, float scale, int n = 64)
    {
        var pts = new Vector2[n];
        var p1 = seed * 1.7f;
        var p2 = seed * 2.9f + 1;
        var p3 = seed * 0.6f + 2;
        for (var k = 0; k < n; k++)
        {
            var a = Mathf.Tau * k / n;
            var r = 1 + 0.07f * Mathf.Sin(2 * a + p1) + 0.05f * Mathf.Sin(3 * a + p2) + 0.03f * Mathf.Sin(5 * a + p3);
            pts[k] = c + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry) * r * scale;
        }
        return pts;
    }

    private static void Fill(Rid item, Vector2[] points, Color color) => RenderingServer.CanvasItemAddPolygon(item, points, new[] { color });
}

/// <summary>Old hand-drawn sea chart (DD-119): the islands of the main menu in ink and washes on yellowed paper, with
/// coast hatching, a compass rose, courses, a sea serpent and the route of a small ship. Picture of the boot splash
/// (<c>--splash-shots</c> renders it) and of the <see cref="LoadingScreen"/>, where the ship is the progress.
/// The drawing goes into its own viewport, <c>sea_chart.gdshader</c> adds paper and pen. Drawn for 1920 x 1080 and scaled
/// to cover the screen, so everything that matters stays inside x 100 to 1820 and y 140 to 940.</summary>
public sealed partial class SeaChart : Control
{
    // The drawing is multiplied with the paper, white stays bare paper.
    private static readonly Color Ink = UiTokens.Hex("38261A");
    private static readonly Color RedInk = UiTokens.Hex("A8392A");
    private static readonly Color Ochre = UiTokens.Hex("D9A54A");
    private static readonly Color Bare = UiTokens.Hex("FBF6E8");

    /// <summary>Route from the small island in the south-west to the harbour of the large one.</summary>
    private static readonly Vector2[] Route = Smooth(
        [new(742, 862), new(822, 826), new(872, 730), new(915, 610), new(1010, 552), new(1140, 570), new(1255, 566), new(1350, 640)], 24);

    private static readonly (float X, float Y, string Depth)[] Soundings =
    {
        (905, 420, "41"), (1120, 612, "17"), (1300, 760, "12"), (1470, 330, "28"), (1560, 170, "36"), (1220, 900, "19"),
        (790, 560, "52"), (700, 700, "47"), (1700, 960, "31"), (840, 975, "33"), (1440, 470, "15"), (650, 420, "64"),
        (1190, 1000, "22"), (1630, 330, "18"), (965, 660, "24"), (240, 920, "71"), (930, 300, "38"), (560, 800, "55"),
    };

    private readonly SubViewport _sheet = new()
    {
        Disable3D = true, Msaa2D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, TransparentBg = false,
    };
    private readonly Control _drawing = new();
    private readonly ShaderMaterial _paper = new() { Shader = GD.Load<Shader>("res://assets/shaders/sea_chart.gdshader") };

    public float Progress { get; set; }
    public string? Status { get; set; }

    public SeaChart()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Material = _paper;
        _sheet.AddChild(_drawing);
        AddChild(_sheet);
    }

    public override void _Draw() => Paint(Size);

    public override void _Notification(int what)
    {
        if (what == NotificationResized) QueueRedraw();
    }

    /// <summary>Paints at once instead of at the end of the frame, for use before
    /// <see cref="RenderingServer.ForceDraw"/>.</summary>
    public void PaintNow(Vector2 size)
    {
        RenderingServer.CanvasItemClear(GetCanvasItem());
        Paint(size);
    }

    private void Paint(Vector2 size)
    {
        // The drawing has the real pixels of the screen, this control the size of the scaled interface.
        var pixels = size * GetViewportTransform().Scale;
        if (pixels.X < 1 || pixels.Y < 1) return;
        _sheet.Size = new Vector2I((int)MathF.Round(pixels.X), (int)MathF.Round(pixels.Y));
        var scale = Math.Max(pixels.X / 1920f, pixels.Y / 1080f);
        _paper.SetShaderParameter("size", pixels);
        _paper.SetShaderParameter("zoom", scale);
        var item = _drawing.GetCanvasItem();
        RenderingServer.CanvasItemClear(item);
        new Pen(item, scale, (pixels - new Vector2(1920, 1080) * scale) / 2).Chart(pixels, Math.Clamp(Progress, 0, 1), Status);
        RenderingServer.CanvasItemAddTextureRect(GetCanvasItem(), new Rect2(Vector2.Zero, size), _sheet.GetTexture().GetRid());
    }

    /// <summary>Catmull-Rom curve through the points.</summary>
    private static Vector2[] Smooth(Vector2[] p, int steps)
    {
        var line = new List<Vector2>();
        for (var i = 0; i < p.Length - 1; i++)
            for (var k = 0; k < steps; k++)
                line.Add(p[i].CubicInterpolate(p[i + 1], p[Math.Max(i - 1, 0)], p[Math.Min(i + 2, p.Length - 1)], k / (float)steps));
        line.Add(p[^1]);
        return [.. line];
    }

    /// <summary>Repeatable irregularity from 0 to 1.</summary>
    private static float Vary(float a, float b = 0)
    {
        var v = MathF.Sin(a * 12.9898f + b * 78.233f) * 43758.547f;
        return v - MathF.Floor(v);
    }

    /// <summary>Draws in the coordinates of the 1920 x 1080 frame.</summary>
    private readonly struct Pen(Rid item, float scale, Vector2 offset)
    {
        private static readonly Vector2 Rose = new(400, 620);

        public void Chart(Vector2 size, float progress, string? status)
        {
            RenderingServer.CanvasItemAddRect(item, new Rect2(Vector2.Zero, size), Colors.White);
            Courses();
            for (var i = 0; i < SeaIslands.All.Length; i++) Shore(i);
            for (var i = 0; i < SeaIslands.All.Length; i++) Island(i);
            Land();
            foreach (var (x, y, depth) in Soundings) Text(depth, new Vector2(x, y), UiFonts.SpectralRegular, 17, new Color(Ink, 0.55f));
            Swell();
            Serpent(new Vector2(1500, Math.Max(226, 150 - offset.Y / scale)));
            Compass(Rose, 168);
            Voyage(progress);
            Border(size);
            Title(Math.Max(214, 140 - offset.Y / scale), status); // clear of the border on wide screens
        }

        // ---- Pen ------------------------------------------------------------------------------------------

        private Vector2 At(Vector2 p) => offset + p * scale;

        private void Line(Vector2[] points, Color color, float width)
        {
            var at = new Vector2[points.Length];
            for (var i = 0; i < points.Length; i++) at[i] = At(points[i]);
            RenderingServer.CanvasItemAddPolyline(item, at, new[] { color }, width * scale, true);
        }

        private void Line(Vector2 a, Vector2 b, Color color, float width) => RenderingServer.CanvasItemAddLine(item, At(a), At(b), color, width * scale, true);

        private void Loop(Vector2[] points, Color color, float width) => Line([.. points, points[0]], color, width);

        private void Fill(Color color, params Vector2[] points)
        {
            var at = new Vector2[points.Length];
            for (var i = 0; i < points.Length; i++) at[i] = At(points[i]);
            RenderingServer.CanvasItemAddPolygon(item, at, new[] { color });
        }

        /// <summary>Colour with an ink outline.</summary>
        private void Shape(Color color, float width, params Vector2[] points)
        {
            Fill(color, points);
            Loop(points, Ink, width);
        }

        private void Rect(Vector2 a, Vector2 b, Color color) => RenderingServer.CanvasItemAddRect(item, new Rect2(At(a), (b - a) * scale), color);

        private void Circle(Vector2 c, float r, Color color, float width) => Loop(Arc(c, r, 0, Mathf.Tau, 96)[..^1], color, width);

        private static Vector2[] Arc(Vector2 c, float r, float from, float to, int n)
        {
            var pts = new Vector2[n + 1];
            for (var i = 0; i <= n; i++) pts[i] = c + Vector2.FromAngle(from + (to - from) * i / n) * r;
            return pts;
        }

        private void Text(string text, Vector2 baseline, Font font, int size, Color color) =>
            font.DrawString(item, At(baseline), text, HorizontalAlignment.Left, -1, Math.Max(1, (int)MathF.Round(size * scale)), color);

        // ---- Sea ------------------------------------------------------------------------------------------

        /// <summary>Courses that run from the compass rose and a second point over the whole sea.</summary>
        private void Courses()
        {
            for (var i = 0; i < 32; i++)
            {
                var dir = Vector2.FromAngle(Mathf.Tau * i / 32);
                Line(Rose + dir * 176, Rose + dir * 2400, i % 4 == 0 ? new Color(RedInk, 0.42f) : new Color(Ink, 0.20f), i % 4 == 0 ? 1.3f : 1);
                if (i % 2 == 0) Line(new Vector2(1420, 470), new Vector2(1420, 470) + dir * 2400, new Color(Ink, 0.14f), 1);
            }
        }

        /// <summary>Little waves on the open sea.</summary>
        private void Swell()
        {
            foreach (var (x, y) in new[]
            {
                (520f, 390f), (840f, 500f), (720f, 600f), (640f, 760f), (985f, 460f), (1000f, 960f), (1230f, 690f), (1290f, 850f),
                (1540f, 960f), (1450f, 130f), (1640f, 270f), (170f, 800f), (330f, 910f), (980f, 100f), (1780f, 960f),
            })
                for (var k = 0; k < 2; k++)
                {
                    var p = new Vector2(x + k * 15, y + k * 9);
                    Line(Smooth([p, p + new Vector2(8, -5), p + new Vector2(16, 0), p + new Vector2(24, -5), p + new Vector2(32, 0)], 5), new Color(Ink, 0.45f), 1.3f);
                }
        }

        private void Serpent(Vector2 p)
        {
            var c = UiTokens.Hex("9DB08C");
            Vector2 N(float x, float y) => p + new Vector2(x, y);
            Hump(p, 21, 10, c);
            Hump(N(48, 0), 16, 8, c);
            Hump(N(83, 0), 11, 6, c);
            var outer = Smooth([N(-24, 0), N(-30, -22), N(-25, -42), N(-38, -56), N(-54, -52), N(-72, -40)], 8);
            var inner = Smooth([N(-70, -35), N(-56, -39), N(-44, -41), N(-38, -34), N(-42, -20), N(-36, 0)], 8);
            Shape(c, 1.7f, [.. outer, .. inner]);
            for (var i = 0; i < 5; i++) Line(N(-26 - i % 2, -8 - i * 8), N(-18, -13 - i * 8), Ink, 1.4f); // mane
            Shape(c, 1.4f, N(-40, -56), N(-31, -68), N(-32, -52));
            Fill(Ink, Arc(N(-51, -47), 2, 0, Mathf.Tau, 10)[..^1]);
            Line(Smooth([N(-71, -37), N(-80, -36), N(-86, -41)], 5), RedInk, 1.6f);
            Shape(c, 1.5f, [.. Smooth([N(100, 0), N(105, -18), N(124, -30)], 6), .. Smooth([N(119, -16), N(128, -8), N(109, 0)], 6)]);
            for (var i = 0; i < 6; i++) Line(N(-58 + i * 34, 5 + i % 2 * 6), N(-32 + i * 34, 5 + i % 2 * 6), new Color(Ink, 0.7f), 1.4f);
        }

        private void Hump(Vector2 c, float r, float thick, Color color)
        {
            Shape(color, 1.7f, [.. Arc(c, r, Mathf.Pi, Mathf.Tau, 24), .. Arc(c, r - thick, Mathf.Tau, Mathf.Pi, 24)]);
            for (var i = 1; i < 6; i++)
            {
                var dir = Vector2.FromAngle(Mathf.Pi + Mathf.Pi * i / 6);
                Line(c + dir * r, c + dir * (r - thick * 0.45f), Ink, 1.1f); // scales
            }
        }

        // ---- Islands --------------------------------------------------------------------------------------

        /// <summary>Coast drawn by hand: the outline of the menu island with small bays.</summary>
        private static Vector2[] Coast(int i, float grow = 0)
        {
            var (x, y, rx, ry) = SeaIslands.All[i];
            var c = new Vector2(x, y);
            var pts = SeaIslands.Outline(c, rx, ry, i, SeaIslands.Coast, 260);
            for (var k = 0; k < pts.Length; k++)
            {
                var a = Mathf.Tau * k / pts.Length;
                var bays = 3.4f * MathF.Sin(11 * a + i) + 2.6f * MathF.Sin(19 * a + 2 * i) + 2.0f * MathF.Sin(37 * a + 3 * i) + 1.5f * MathF.Sin(61 * a + i);
                pts[k] += (pts[k] - c).Normalized() * (bays + grow);
            }
            return pts;
        }

        /// <summary>Blue wash along the coast and the level strokes of an engraver.</summary>
        private void Shore(int i)
        {
            Fill(new Color(UiTokens.Hex("9FC4BE"), 0.30f), Coast(i, 40));
            Fill(new Color(UiTokens.Hex("86B3AE"), 0.42f), Coast(i, 22));
            var coast = Coast(i);
            var top = coast.Min(p => p.Y);
            var bottom = coast.Max(p => p.Y);
            var row = 0;
            for (var y = top - 6; y < bottom + 8; y += 5.5f, row++)
            {
                var cuts = new List<float>();
                for (var k = 0; k < coast.Length; k++)
                {
                    var a = coast[k];
                    var b = coast[(k + 1) % coast.Length];
                    if (a.Y <= y != b.Y <= y) cuts.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
                cuts.Sort();
                for (var k = 0; k < cuts.Count; k++)
                {
                    var length = 11 + 17 * Vary(row, i * 7 + k);
                    Line(new Vector2(cuts[k], y), new Vector2(cuts[k] + (k % 2 == 0 ? -length : length), y), new Color(Ink, 0.62f), 1.15f);
                }
            }
        }

        private void Island(int i)
        {
            var (x, y, rx, ry) = SeaIslands.All[i];
            Fill(UiTokens.Hex("BDBD7E"), Coast(i));
            Fill(UiTokens.Hex("D6CF9A"), Coast(i, -9));
            Fill(UiTokens.Hex("E9DFB6"), Coast(i, -20));
            Fill(new Color(UiTokens.Hex("A9B878"), 0.55f), SeaIslands.Outline(new Vector2(x + rx * 0.04f, y + ry * 0.03f), rx, ry, i + 11, 0.5f));
            Loop(Coast(i), Ink, 2.6f);
        }

        /// <summary>Hills, woods and the town the ship sails to.</summary>
        private void Land()
        {
            Hill(1590, 590, 48); Hill(1640, 566, 78); Hill(1702, 592, 58); Hill(1748, 622, 40); Hill(1668, 618, 38);
            Hill(1152, 316, 38); Hill(1196, 300, 56); Hill(1238, 322, 40);
            Hill(1034, 776, 28); Hill(1062, 790, 38); Hill(1800, 190, 34); Hill(1836, 200, 48); Hill(1386, 994, 32); Hill(768, 128, 28); Hill(792, 138, 20);
            foreach (var (x, y) in new[]
            {
                (1590f, 690f), (1614, 704), (1640, 690), (1664, 706), (1690, 692), (1630, 726), (1716, 708), (1658, 734), (1600, 722), (1684, 732),
                (1120, 372), (1142, 384), (1166, 372), (1190, 386), (1214, 374), (1030, 832), (1052, 842), (1076, 830), (1810, 244), (1834, 254),
                (560, 930), (580, 940), (602, 928), (620, 942), (1360, 1024), (1382, 1034), (1490, 540), (1510, 552), (1752, 700),
            }) Tree(x, y);
            var town = new Vector2(1436, 640);
            House(town, 22); House(town + new Vector2(30, 9), 19);
            var tower = town + new Vector2(26, -6);
            Shape(Bare, 1.5f, tower + new Vector2(-6, 0), tower + new Vector2(-6, -28), tower + new Vector2(6, -28), tower + new Vector2(6, 0));
            Shape(RedInk, 1.5f, tower + new Vector2(-8, -28), tower + new Vector2(0, -50), tower + new Vector2(8, -28));
            House(town + new Vector2(6, 30), 21); House(town + new Vector2(38, 38), 18); House(town + new Vector2(64, 24), 17);
        }

        /// <summary>Mole hill of old maps: one bent stroke, the side away from the light hatched.</summary>
        private void Hill(float x, float y, float h)
        {
            Vector2 H(float px, float py) => new(x + px * h, y - py * h);
            var left = Smooth([H(-0.72f, 0), H(-0.42f, 0.42f), H(-0.2f, 0.84f), H(0, 1)], 8);
            var right = Smooth([H(0, 1), H(0.2f, 0.78f), H(0.42f, 0.36f), H(0.78f, 0)], 8);
            Fill(UiTokens.Hex("DCC48E"), [.. left, .. right[1..]]);
            for (var i = 3; i < right.Length - 1; i += 2)
            {
                var from = right[i];
                var length = (y - from.Y) * (0.45f + 0.3f * Vary(i, x));
                Line(from, from + new Vector2(-length * 0.28f, length), new Color(Ink, 0.75f), 1.1f);
            }
            Line([.. left, .. right[1..]], Ink, 2);
        }

        private void Tree(float x, float y)
        {
            var c = new Vector2(x, y - 12);
            Line(new Vector2(x, y), new Vector2(x, y - 6), Ink, 1.7f);
            Shape(UiTokens.Hex("8FA35F"), 1.4f, c + new Vector2(-8, 4), c + new Vector2(-9, -2), c + new Vector2(-4, -8), c + new Vector2(3, -9), c + new Vector2(8, -4), c + new Vector2(8, 3), c + new Vector2(2, 6));
            Line(c + new Vector2(3, 3), c + new Vector2(6, -3), Ink, 1.1f);
            Line(new Vector2(x + 1, y), new Vector2(x + 10, y), new Color(Ink, 0.6f), 1.1f);
        }

        private void House(Vector2 p, float w)
        {
            var h = w * 0.55f;
            Shape(Bare, 1.4f, p, p + new Vector2(0, -h), p + new Vector2(w, -h), p + new Vector2(w, 0));
            Shape(RedInk.Lightened(0.15f), 1.4f, p + new Vector2(-2, -h), p + new Vector2(w * 0.5f, -h - w * 0.55f), p + new Vector2(w + 2, -h));
            Line(p + new Vector2(w * 0.5f, 0), p + new Vector2(w * 0.5f, -h * 0.55f), Ink, 2.2f);
        }

        // ---- Compass --------------------------------------------------------------------------------------

        private void Compass(Vector2 c, float r)
        {
            Fill(new Color(UiTokens.Hex("F1E3BE"), 0.9f), Arc(c, r, 0, Mathf.Tau, 96)[..^1]);
            Circle(c, r, Ink, 2.2f);
            Circle(c, r - 10, Ink, 1.1f);
            Circle(c, r * 0.52f, Ink, 1.2f);
            for (var i = 0; i < 72; i++)
            {
                var dir = Vector2.FromAngle(Mathf.Tau * i / 72);
                Line(c + dir * (r - 10), c + dir * r, Ink, i % 2 == 0 ? 2.4f : 1);
            }
            for (var i = 0; i < 8; i++) Point(c, Mathf.Tau * (i + 0.5f) / 8, r * 0.50f, r * 0.10f, UiTokens.Hex("7FA39A"));
            for (var i = 0; i < 4; i++) Point(c, Mathf.Tau * (i + 0.5f) / 4, r * 0.72f, r * 0.14f, Ochre);
            for (var i = 0; i < 4; i++) Point(c, Mathf.Tau * i / 4, r * 0.93f, r * 0.17f, RedInk);
            Shape(Ochre, 1.8f, Arc(c, 9, 0, Mathf.Tau, 24)[..^1]);
            // Lily on the north point.
            var n = c + new Vector2(0, -r - 8);
            Shape(Ink, 1, [.. Smooth([n, n + new Vector2(-6, -18), n + new Vector2(0, -36)], 6), .. Smooth([n + new Vector2(0, -36), n + new Vector2(6, -18), n], 6)[1..^1]]);
            foreach (var side in new[] { -1f, 1f })
                Line(Smooth([n + new Vector2(side * 3, -4), n + new Vector2(side * 10, -14), n + new Vector2(side * 17, -20), n + new Vector2(side * 19, -12)], 6), Ink, 3);
            Line(n + new Vector2(-11, -5), n + new Vector2(11, -5), Ink, 2.4f);
        }

        /// <summary>One point of the rose, half coloured and half bare with strokes.</summary>
        private void Point(Vector2 c, float angle, float length, float width, Color color)
        {
            var dir = Vector2.FromAngle(angle);
            var tip = c + dir * length;
            var a = c + dir.Rotated(-Mathf.Pi / 4) * width;
            var b = c + dir.Rotated(Mathf.Pi / 4) * width;
            Shape(color, 1.4f, c, a, tip);
            Shape(Bare, 1.4f, c, tip, b);
        }

        // ---- Voyage ---------------------------------------------------------------------------------------

        /// <summary>The route: sailed part solid, the rest dashed up to the cross, the ship in between.</summary>
        private void Voyage(float progress)
        {
            var total = 0f;
            for (var i = 1; i < Route.Length; i++) total += Route[i].DistanceTo(Route[i - 1]);
            var sailed = total * progress;
            var done = new List<Vector2> { Route[0] };
            var dash = new List<Vector2>();
            var at = 0f;
            for (var i = 1; i < Route.Length; i++)
            {
                var step = Route[i].DistanceTo(Route[i - 1]);
                for (var d = 0f; d < step; d += 1)
                {
                    var p = Route[i - 1].Lerp(Route[i], d / step);
                    if (at + d <= sailed) done.Add(p);
                    else if ((at + d) % 20 < 11) dash.Add(p);
                    else if (dash.Count > 1) { Line([.. dash], RedInk, 3); dash.Clear(); }
                }
                at += step;
            }
            if (dash.Count > 1) Line([.. dash], RedInk, 3);
            if (done.Count > 1) Line([.. done], RedInk, 4);
            Fill(RedInk, Arc(Route[0], 6, 0, Mathf.Tau, 20)[..^1]);
            var goal = Route[^1];
            Line(goal + new Vector2(-11, -10), goal + new Vector2(10, 11), RedInk, 5);
            Line(goal + new Vector2(-10, 11), goal + new Vector2(11, -11), RedInk, 5);
            Ship(done[^1]);
        }

        private void Ship(Vector2 p)
        {
            Vector2 S(float x, float y) => p + new Vector2(x, y) * 1.4f;
            for (var i = 0; i < 3; i++) Line(S(-36 + i * 6, 5 + i * 4), S(30 - i * 10, 5 + i * 4), new Color(Ink, 0.7f), 1.5f);
            Line(S(-9, -6), S(-9, -52), Ink, 2.6f);
            Line(S(10, -6), S(10, -46), Ink, 2.4f);
            Line(S(24, -10), S(38, -20), Ink, 2.2f);
            Line(S(10, -44), S(37, -19), Ink, 1);
            Line(S(-9, -50), S(-27, -12), Ink, 1);
            Shape(UiTokens.Hex("B98552"), 2, S(-30, -16), S(-25, 0), S(-18, 5), S(16, 5), S(28, -11), S(13, -6), S(-16, -6), S(-19, -16));
            Line(S(-26, -4), S(20, -2), Ink, 1.2f);
            Sail(S(-21, -46), S(-1, -46), S(1, -30), S(-22, -30), 5);
            Sail(S(-23, -28), S(1, -28), S(3, -11), S(-24, -11), 6);
            Sail(S(3, -40), S(18, -40), S(20, -26), S(2, -26), 5);
            Sail(S(2, -24), S(20, -24), S(21, -11), S(2, -11), 5);
            Shape(RedInk, 1.2f, S(-9, -59), S(7, -56), S(-9, -52));
        }

        /// <summary>Sail between two yards, blown to the right.</summary>
        private void Sail(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float belly)
        {
            var wind = new Vector2(belly, 0);
            Shape(Bare, 1.5f, [.. Smooth([b, (b + c) / 2 + wind, c], 8), .. Smooth([d, (a + d) / 2 + wind * 0.6f, a], 8)]);
        }

        // ---- Title and border -----------------------------------------------------------------------------

        /// <summary>Title on a scroll, the status of the loading screen below.</summary>
        private void Title(float y, string? status)
        {
            const float left = 128, right = 726;
            var top = y - 66;
            var bottom = y + 28;
            var tail = UiTokens.Hex("D8BE86");
            foreach (var (x, side) in new[] { (left, -1f), (right, 1f) })
            {
                Shape(tail, 1.8f, new(x - side * 26, bottom), new(x - side * 26, bottom + 18), new(x + side * 36, bottom + 18), new(x + side * 18, bottom - 24), new(x + side * 36, top + 18), new(x, top + 18));
                Shape(Ink.Lightened(0.25f), 1.4f, new(x, bottom), new(x - side * 26, bottom), new(x - side * 26, bottom + 18));
            }
            Shape(UiTokens.Hex("F6EACB"), 2.2f, new(left, top), new(right, top), new(right, bottom), new(left, bottom));
            Loop([new(left + 7, top + 7), new(right - 7, top + 7), new(right - 7, bottom - 7), new(left + 7, bottom - 7)], new Color(Ink, 0.6f), 1.1f);
            Text("Island Economy RTS", new Vector2(160, y), UiFonts.SpectralSemiBold, 56, Ink);
            if (status is not null) Text(status, new Vector2(176, bottom + 48), UiFonts.SpectralMedium, 26, Ink);
        }

        /// <summary>Bare margin and a scale of alternating pieces, at the edge of the real screen.</summary>
        private void Border(Vector2 size)
        {
            const float inset = 40, band = 11;
            var screenFrom = -offset / scale;
            var screenTo = (size - offset) / scale;
            var from = screenFrom + new Vector2(inset, inset);
            var to = screenTo - new Vector2(inset, inset);
            Rect(screenFrom, new(screenTo.X, from.Y), Colors.White);
            Rect(new(screenFrom.X, to.Y), screenTo, Colors.White);
            Rect(new(screenFrom.X, from.Y), new(from.X, to.Y), Colors.White);
            Rect(new(to.X, from.Y), new(screenTo.X, to.Y), Colors.White);
            Rect(from, new(to.X, from.Y + band), Bare);
            Rect(new(from.X, to.Y - band), to, Bare);
            Rect(from, new(from.X + band, to.Y), Bare);
            Rect(new(to.X - band, from.Y), to, Bare);
            var nx = (int)MathF.Round((to.X - from.X) / 62) | 1;
            var ny = (int)MathF.Round((to.Y - from.Y) / 62) | 1;
            for (var i = 0; i < nx; i += 2)
            {
                var x0 = Mathf.Lerp(from.X, to.X, i / (float)nx);
                var x1 = Mathf.Lerp(from.X, to.X, (i + 1) / (float)nx);
                Rect(new(x0, from.Y), new(x1, from.Y + band), Ink);
                Rect(new(x0, to.Y - band), new(x1, to.Y), Ink);
            }
            for (var i = 0; i < ny; i += 2)
            {
                var y0 = Mathf.Lerp(from.Y, to.Y, i / (float)ny);
                var y1 = Mathf.Lerp(from.Y, to.Y, (i + 1) / (float)ny);
                Rect(new(from.X, y0), new(from.X + band, y1), Ink);
                Rect(new(to.X - band, y0), new(to.X, y1), Ink);
            }
            foreach (var (d, width) in new[] { (-6f, 2.6f), (0f, 1.3f), (band, 1.3f), (band + 5, 1f) })
                Loop([from + new Vector2(d, d), new(to.X - d, from.Y + d), to - new Vector2(d, d), new(from.X + d, to.Y - d)], Ink, width);
        }
    }
}

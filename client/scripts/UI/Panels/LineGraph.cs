using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Line chart in the E03 style: surface2 card (r6), overline title top left, legend top right, a few round
/// grid lines with values, time axis (-30 min, -20, -10, now) and 2 px lines. Samples fill slots from the right edge
/// (newest = now). Hovering shows a guide line and the values at that time. Drawn in <see cref="_Draw"/>.</summary>
public sealed partial class LineGraph : Control
{
    /// <summary>One line: name for the legend, colour and values (oldest first).</summary>
    public sealed record Series(string Name, Color Color, double[] Values);

    private const float PadLeft = 56, PadRight = 14, PadTop = 44, PadBottom = 34;

    private readonly List<Series> _series = new();
    private float _hoverX = -1;

    /// <summary>Number of sample slots across the full width.</summary>
    public int Slots { get; set; } = EconomyHistory.Capacity;
    /// <summary>Minutes the full width covers (time axis labels).</summary>
    public int SpanMinutes { get; set; } = 30;
    /// <summary>Overline title ("INCOME AND EXPENSES, LAST 30 MINUTES"), drawn uppercase.</summary>
    public string Title { get; set; } = "";
    /// <summary>Unit after hover values (" / min", " t", " coins").</summary>
    public string Unit { get; set; } = "";
    /// <summary>Text while fewer than two samples exist.</summary>
    public string EmptyText { get; set; } = "Collecting data. One sample every 10 s of game time.";

    public LineGraph()
    {
        CustomMinimumSize = new Vector2(320, 200);
        MouseFilter = MouseFilterEnum.Pass;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseExited += () => { _hoverX = -1; QueueRedraw(); };
    }

    public void SetSeries(IEnumerable<Series> series)
    {
        _series.Clear();
        _series.AddRange(series);
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion mm)
        {
            _hoverX = mm.Position.X;
            QueueRedraw();
        }
    }

    private Rect2 Plot => new(PadLeft, PadTop, Mathf.Max(10, Size.X - PadLeft - PadRight), Mathf.Max(10, Size.Y - PadTop - PadBottom));

    /// <inheritdoc/>
    public override void _Draw()
    {
        var size = Size;
        DrawStyleBox(UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard), new Rect2(Vector2.Zero, size));
        var overline = UiFonts.SansWeight(600, false, 1);
        var regular = UiFonts.Regular;
        var tabular = UiFonts.RegularTabular;
        if (Title.Length > 0) DrawString(overline, new Vector2(16, 26), Title.ToUpperInvariant(), HorizontalAlignment.Left, size.X * 0.6f, 11, UiTokens.Text3);

        // Legend, right aligned.
        var x = size.X - 24;
        for (var i = _series.Count - 1; i >= 0; i--)
        {
            var s = _series[i];
            var w = regular.GetStringSize(s.Name, HorizontalAlignment.Left, -1, 12).X;
            x -= w;
            DrawString(regular, new Vector2(x, 26), s.Name, HorizontalAlignment.Left, -1, 12, UiTokens.Text2);
            x -= 20;
            DrawRect(new Rect2(x, 20, 14, 3), s.Color);
            x -= 28;
        }

        var plot = Plot;
        double max = 0, min = 0;
        var any = false;
        foreach (var s in _series)
            foreach (var v in s.Values)
            {
                any = true;
                if (v > max) max = v;
                if (v < min) min = v;
            }
        var step = NiceStep(Math.Max(max - min, 1e-6) / 3);
        var top = Math.Max(step, Math.Ceiling(max / step) * step);
        var bottom = Math.Min(0, Math.Floor(min / step) * step);
        var range = top - bottom;
        float Y(double v) => (float)(plot.End.Y - (v - bottom) / range * plot.Size.Y);

        // Grid lines with values.
        for (var v = bottom; v <= top + step * 0.5; v += step)
        {
            var y = Y(v);
            DrawLine(new Vector2(plot.Position.X, y), new Vector2(plot.End.X, y), new Color(UiTokens.Line, v == 0 ? 1f : 0.6f), 1);
            DrawString(tabular, new Vector2(4, y + 4), Format(v), HorizontalAlignment.Right, PadLeft - 14, 11, UiTokens.Text3);
        }
        // Time axis.
        var slots = Math.Max(2, Slots);
        var stepX = plot.Size.X / (slots - 1);
        var ticks = new[] { 0, 1, 2, 3 };
        foreach (var t in ticks)
        {
            var fx = plot.Position.X + plot.Size.X * t / 3f;
            var label = t == 0 ? $"-{SpanMinutes} min" : t == 3 ? "now" : "-" + (SpanMinutes - SpanMinutes * t / 3).ToString(CultureInfo.InvariantCulture);
            var align = t == 0 ? HorizontalAlignment.Left : t == 3 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            var lx = t == 0 ? fx - 16 : t == 3 ? fx - 60 + 10 : fx - 30;
            DrawString(regular, new Vector2(lx, size.Y - 12), label, align, 60, 11, UiTokens.Text3);
        }

        var drawn = 0;
        foreach (var s in _series)
        {
            if (s.Values.Length < 2) continue;
            drawn++;
            var points = new Vector2[s.Values.Length];
            var offset = slots - s.Values.Length;
            for (var i = 0; i < s.Values.Length; i++)
                points[i] = new Vector2(plot.Position.X + (offset + i) * stepX, Y(s.Values[i]));
            DrawPolyline(points, s.Color, 2f, antialiased: true);
        }
        if (drawn == 0)
        {
            DrawString(regular, new Vector2(plot.Position.X, plot.Position.Y + plot.Size.Y / 2), any ? "Collecting data." : EmptyText,
                HorizontalAlignment.Center, plot.Size.X, 13, UiTokens.Text3);
            return;
        }
        DrawHover(plot, slots, stepX, Y);
    }

    private void DrawHover(Rect2 plot, int slots, float stepX, Func<double, float> y)
    {
        if (_hoverX < plot.Position.X - 4 || _hoverX > plot.End.X + 4) return;
        var count = _series.Max(s => s.Values.Length);
        if (count < 2) return;
        var slot = Mathf.Clamp(Mathf.RoundToInt((_hoverX - plot.Position.X) / stepX), slots - count, slots - 1);
        var gx = plot.Position.X + slot * stepX;
        DrawLine(new Vector2(gx, plot.Position.Y), new Vector2(gx, plot.End.Y), new Color(UiTokens.Text3, 0.6f), 1);

        var lines = new List<(string Text, Color Color)>();
        var ago = (slots - 1 - slot) * EconomyHistory.SampleSeconds / 60.0;
        var when = ago < 0.25 ? "Now" : $"{Math.Round(ago).ToString(CultureInfo.InvariantCulture)} min ago";
        foreach (var s in _series)
        {
            var i = slot - (slots - s.Values.Length);
            if (i < 0 || i >= s.Values.Length) continue;
            DrawCircle(new Vector2(gx, y(s.Values[i])), 3.5f, s.Color);
            lines.Add(($"{s.Name} {Format(s.Values[i])}{Unit}", s.Color));
        }
        var bold = UiFonts.Bold;
        var regular = UiFonts.RegularTabular;
        var w = Math.Max(bold.GetStringSize(when, HorizontalAlignment.Left, -1, 13).X,
            lines.Count == 0 ? 0 : lines.Max(l => regular.GetStringSize(l.Text, HorizontalAlignment.Left, -1, 13).X + 16)) + 24;
        var h = 16 + 18 + lines.Count * 18 + 6;
        var bx = gx + 12 + w > Size.X - 4 ? gx - 12 - w : gx + 12;
        var box = new Rect2(bx, plot.Position.Y + 4, w, h);
        DrawStyleBox(UiStyles.Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusCard), box);
        DrawString(bold, box.Position + new Vector2(12, 22), when, HorizontalAlignment.Left, -1, 13, UiTokens.Text);
        for (var i = 0; i < lines.Count; i++)
        {
            var ly = box.Position.Y + 22 + 18 * (i + 1);
            DrawRect(new Rect2(box.Position.X + 12, ly - 6, 10, 3), lines[i].Color);
            DrawString(regular, new Vector2(box.Position.X + 28, ly), lines[i].Text, HorizontalAlignment.Left, -1, 13, UiTokens.Text2);
        }
    }

    private static double NiceStep(double raw)
    {
        var exp = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var f = raw / exp;
        var nice = f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10;
        return nice * exp;
    }

    private static string Format(double v) =>
        Math.Abs(v) >= 10000 ? (v / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k"
        : Math.Abs(v) >= 100 ? Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture)
        : v.ToString(Math.Abs(v) >= 10 ? "0" : "0.#", CultureInfo.InvariantCulture);
}

using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-064: minimal line chart drawn in <see cref="_Draw"/>: one or more series over the same sample slots
/// (oldest left, newest at the right edge), a zero-based value axis with its maximum, a legend and a time axis.</summary>
public sealed partial class LineGraph : Control
{
    public sealed record Series(string Name, Color Color, double[] Values);

    private const int FontSize = 11;
    private const float Left = 46, Right = 8, Top = 18, Bottom = 16;

    private readonly List<Series> _series = new();

    /// <summary>Number of sample slots across the full width.</summary>
    public int Slots { get; set; } = EconomyHistory.Capacity;
    /// <summary>Label of the left end of the time axis.</summary>
    public string SpanLabel { get; set; } = "-30 min";
    public string Unit { get; set; } = "";

    public LineGraph()
    {
        CustomMinimumSize = new Vector2(420, 120);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetSeries(IEnumerable<Series> series)
    {
        _series.Clear();
        _series.AddRange(series);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        var size = Size;
        var plot = new Rect2(Left, Top, Mathf.Max(10, size.X - Left - Right), Mathf.Max(10, size.Y - Top - Bottom));
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, 0.25f));
        DrawRect(plot, new Color(1, 1, 1, 0.12f), filled: false);

        double max = 0, min = 0;
        foreach (var s in _series)
            foreach (var v in s.Values)
            {
                if (v > max) max = v;
                if (v < min) min = v;
            }
        if (max - min < 1e-6) max = min + 1;
        var range = max - min;

        DrawString(font, new Vector2(2, plot.Position.Y + FontSize), Format(max), HorizontalAlignment.Left, Left - 4, FontSize, Palette.UiTextDim);
        DrawString(font, new Vector2(2, plot.End.Y), Format(min), HorizontalAlignment.Left, Left - 4, FontSize, Palette.UiTextDim);
        if (min < 0)
        {
            var zeroY = (float)(plot.End.Y - (0 - min) / range * plot.Size.Y);
            DrawLine(new Vector2(plot.Position.X, zeroY), new Vector2(plot.End.X, zeroY), new Color(1, 1, 1, 0.2f));
        }
        DrawString(font, new Vector2(plot.Position.X, size.Y - 3), SpanLabel, HorizontalAlignment.Left, -1, FontSize, Palette.UiTextDim);
        DrawString(font, new Vector2(plot.End.X - 30, size.Y - 3), "now", HorizontalAlignment.Right, 30, FontSize, Palette.UiTextDim);

        var legendX = plot.Position.X;
        foreach (var s in _series)
        {
            var last = s.Values.Length > 0 ? s.Values[^1] : 0;
            var text = $"{s.Name} {Format(last)}{Unit}";
            DrawRect(new Rect2(legendX, 5, 10, 8), s.Color);
            DrawString(font, new Vector2(legendX + 13, 13), text, HorizontalAlignment.Left, -1, FontSize, Palette.UiText);
            legendX += 13 + font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize).X + 12;
        }

        var slots = Math.Max(2, Slots);
        var step = plot.Size.X / (slots - 1);
        foreach (var s in _series)
        {
            if (s.Values.Length < 2) continue;
            var points = new Vector2[s.Values.Length];
            var offset = slots - s.Values.Length;
            for (var i = 0; i < s.Values.Length; i++)
                points[i] = new Vector2(plot.Position.X + (offset + i) * step, (float)(plot.End.Y - (s.Values[i] - min) / range * plot.Size.Y));
            DrawPolyline(points, s.Color, 1.6f, antialiased: true);
        }
        if (_series.All(s => s.Values.Length < 2))
            DrawString(font, plot.Position + new Vector2(8, plot.Size.Y / 2), "Collecting data (one sample every 10 s of game time)...",
                HorizontalAlignment.Left, -1, FontSize, Palette.UiTextDim);
    }

    private static string Format(double v) =>
        Math.Abs(v) >= 10000 ? (v / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k"
        : v.ToString(Math.Abs(v) >= 100 ? "0" : "0.#", CultureInfo.InvariantCulture);
}

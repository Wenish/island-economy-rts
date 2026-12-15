using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Networking;

namespace IslandEconomyRTS.Client.UI;

/// <summary>F7. Samples rendered frames in real time, independent of simulation speed.</summary>
public sealed partial class PerformanceOverlay : Control
{
    private const ulong WindowMs = 10_000;
    private const int IntervalMs = 200;
    private const int RowHeight = 58;
    private readonly record struct Sample(ulong TimeMs, double Fps, double Rtt);
    private readonly Queue<Sample> _history = new(51);
    private SimDriver _driver = null!;
    private ulong _last;
    private int _frames;
    private Sample _current;
    internal bool HasPing => _history.Count > 0 && _current.Rtt >= 0;

    public void Initialize(SimDriver driver, Control toolbar)
    {
        _driver = driver;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        Size = new Vector2(166, (driver.Mode == DriverMode.Local ? 1 : 2) * RowHeight + 18);
        void Align() => Position = new Vector2(toolbar.Size.X - Size.X - 8, toolbar.Size.Y + 6);
        toolbar.Resized += Align;
        Align();
        Hide();
        SetProcess(false);
    }

    public void Toggle()
    {
        _history.Clear();
        _frames = 0;
        _last = Time.GetTicksMsec();
        Visible = !Visible;
        SetProcess(Visible);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _frames++;
        var now = Time.GetTicksMsec();
        var elapsed = now - _last;
        if (elapsed < IntervalMs) return;
        _current = new Sample(now, _frames * 1000.0 / elapsed, ReadPing());
        _frames = 0;
        _last = now;
        while (_history.TryPeek(out var first) && now - first.TimeMs > WindowMs)
            _history.Dequeue();
        _history.Enqueue(_current);
        QueueRedraw();
    }

    private double ReadPing()
    {
        if (_driver.Client is { State: ClientConnectionState.Connected } client)
            return client.Stats.RttMs;
        double worst = -1;
        if (_driver.Host is { } host)
            foreach (var peer in host.Peers)
                if (peer.State == PeerState.Connected) worst = Math.Max(worst, peer.RttMs);
        return worst;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Palette.UiPanel);
        var font = GetThemeDefaultFont();
        DrawGraph(font, 0, false, Palette.UiGood);
        if (_driver.Mode != DriverMode.Local)
            DrawGraph(font, RowHeight, true, new Color(0.47f, 0.84f, 1f));
        DrawString(font, new Vector2(32, Size.Y - 4), "−10 s", fontSize: 11, modulate: Palette.UiTextDim);
        DrawString(font, new Vector2(134, Size.Y - 4), "now", fontSize: 11, modulate: Palette.UiTextDim);
    }

    private void DrawGraph(Font font, int top, bool ping, Color color)
    {
        static double Value(Sample s, bool network) => network ? s.Rtt : s.Fps;
        var title = ping ? (_driver.Host == null ? "RTT" : "Max RTT") : "FPS";
        var reading = _history.Count == 0 || (ping && !HasPing) ? "—" : $"{Value(_current, ping):F0}";
        DrawString(font, new Vector2(8, top + 15), $"{title}  {reading}{(ping ? " ms" : "")}", fontSize: 13, modulate: color);

        double scale = ping ? 50 : 60;
        foreach (var sample in _history)
            while (Value(sample, ping) > scale) scale *= 2;

        const int left = 34, width = 124, height = 32;
        int bottom = top + 54;
        DrawString(font, new Vector2(2, bottom - height + 5), $"{scale:F0}", HorizontalAlignment.Right, 28, 10, Palette.UiTextDim);
        DrawString(font, new Vector2(2, bottom + 3), "0", HorizontalAlignment.Right, 28, 10, Palette.UiTextDim);
        DrawLine(new Vector2(left, bottom - height), new Vector2(left, bottom), Palette.UiTextDim);
        DrawLine(new Vector2(left, bottom), new Vector2(left + width, bottom), Palette.UiTextDim);
        Vector2? previous = null;
        foreach (var sample in _history)
        {
            var value = Value(sample, ping);
            if (value < 0)
            {
                previous = null;
                continue;
            }
            float age = (_last - sample.TimeMs) / (float)WindowMs;
            var point = new Vector2(left + width * (1 - age), bottom - height * (float)(value / scale));
            if (previous is { } start) DrawLine(start, point, color, 1.5f, true);
            else DrawCircle(point, 1.5f, color);
            previous = point;
        }
    }
}

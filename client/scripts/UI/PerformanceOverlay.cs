using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.UI;

/// <summary>F7. Samples rendered frames in real time, independent of simulation speed.</summary>
public sealed partial class PerformanceOverlay : Control
{
    private const ulong WindowMs = 10_000;
    private const int IntervalMs = 200;
    private const int RowHeight = 58;
    private const int LineHeight = 15;
    /// <summary>Lines for the graphics card and the processor under the graphs.</summary>
    private const int TimesHeight = 2 * LineHeight + 6;
    private const int GraphHeight = 2 * RowHeight + 18 + TimesHeight;
    private const int NetworkHeight = GraphHeight + 6 * LineHeight + 10;
    private readonly record struct Traffic(ulong TimeMs, long Received, long Sent);
    private readonly Queue<Traffic> _traffic = new(6);
    private double _down, _up;
    private NetStats? Stats => _driver.Client?.Stats ?? _driver.Host?.Stats;
    private double Jitter => _driver.Client?.JitterMs ?? _driver.Host?.JitterMs ?? -1;
    internal bool HasTraffic => _down > 0 && _up > 0;
    internal bool HasJitter => Jitter >= 0;
    private readonly record struct Sample(ulong TimeMs, double Fps, double Rtt);
    private readonly Queue<Sample> _history = new(51);
    private SimDriver _driver = null!;
    private ulong _last;
    private int _frames;
    private Sample _current;
    // Work per frame in milliseconds, average of one interval: graphics card, and processor (scripts and rendering).
    private double _gpuSum, _cpuSum, _gpuMs, _cpuMs;
    private readonly ScriptClock _scripts = new();
    private Rid Screen => GetViewport().GetViewportRid();
    internal bool HasPing => _history.Count > 0 && _current.Rtt >= 0;

    /// <param name="rightNeighbour">Sibling the overlay docks to the left of; its real rect is used because it
    /// can grow beyond its configured width.</param>
    public void Initialize(SimDriver driver, Control toolbar, Control? rightNeighbour = null)
    {
        _driver = driver;
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessPriority = int.MaxValue;
        AddChild(_scripts);
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        Size = new Vector2(166, driver.Mode == DriverMode.Local ? RowHeight + 18 + TimesHeight : NetworkHeight);
        void Align() => Position = new Vector2((rightNeighbour?.Position.X ?? toolbar.Size.X) - Size.X - 8, toolbar.Size.Y + 6);
        toolbar.Resized += Align;
        if (rightNeighbour != null) rightNeighbour.ItemRectChanged += Align;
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
        _gpuSum = _cpuSum = _gpuMs = _cpuMs = 0;
        RenderingServer.ViewportSetMeasureRenderTime(Screen, Visible);
        _traffic.Clear();
        _up = _down = -1;
        if (Visible && Stats is { } stats)
            _traffic.Enqueue(new Traffic(_last, stats.BytesReceived, stats.BytesSent));
        SetProcess(Visible);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _frames++;
        _gpuSum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(Screen);
        _cpuSum += _scripts.ElapsedMs + RenderingServer.ViewportGetMeasuredRenderTimeCpu(Screen) + RenderingServer.GetFrameSetupTimeCpu();
        var now = Time.GetTicksMsec();
        var elapsed = now - _last;
        if (elapsed < IntervalMs) return;
        if (_driver.Client?.LastResync != null && Size.Y == NetworkHeight)
            Size = new Vector2(Size.X, Size.Y + LineHeight);
        _current = new Sample(now, _frames * 1000.0 / elapsed, ReadPing());
        RenderingServer.ViewportSetMeasureRenderTime(Screen, true); // somebody else may have switched it off
        (_gpuMs, _cpuMs) = (_gpuSum / _frames, _cpuSum / _frames);
        _gpuSum = _cpuSum = 0;
        _frames = 0;
        _last = now;
        while (_history.TryPeek(out var first) && now - first.TimeMs > WindowMs)
            _history.Dequeue();
        _history.Enqueue(_current);
        if (Stats is { } stats && _traffic.TryPeek(out var start))
        {
            // Use actual elapsed time across five samples, including slow frames.
            var durationMs = now - start.TimeMs;
            _down = (stats.BytesReceived - start.Received) * 1000.0 / durationMs;
            _up = (stats.BytesSent - start.Sent) * 1000.0 / durationMs;
            _traffic.Enqueue(new Traffic(now, stats.BytesReceived, stats.BytesSent));
            while (_traffic.Count > 1 && now - _traffic.Peek().TimeMs >= 1000) _traffic.Dequeue();
        }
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
        var axisY = RowHeight + 14;
        if (Stats is { } stats)
        {
            DrawGraph(font, RowHeight, true, new Color(0.47f, 0.84f, 1f));
            axisY += RowHeight;
            DrawNetwork(font, stats);
        }
        DrawString(font, new Vector2(32, axisY), "−10 s", fontSize: 11, modulate: Palette.UiTextDim);
        DrawString(font, new Vector2(134, axisY), "now", fontSize: 11, modulate: Palette.UiTextDim);
        TimeRow(0, "Graphics", _gpuMs);
        TimeRow(1, "Processor", _cpuMs);

        void TimeRow(int index, string name, double ms)
        {
            var y = axisY + 18 + LineHeight * index;
            DrawString(font, new Vector2(8, y), name, fontSize: 12, modulate: Palette.UiTextDim);
            DrawString(font, new Vector2(75, y), ms > 0 ? $"{ms:F1} ms" : "n/a", HorizontalAlignment.Right, 83, 12, Palette.UiText);
        }
    }

    private void DrawNetwork(Font font, NetStats stats)
    {
        var host = _driver.Host;
        var client = _driver.Client;
        var status = client?.SyncStatus ?? host!.SyncStatus;
        var (label, color) = status switch
        {
            SyncStatus.Ok => ("OK", Palette.UiGood),
            SyncStatus.CatchUp => ("Catch-up", new Color(1f, 0.87f, 0.3f)),
            SyncStatus.Resync => ("Resync", new Color(1f, 0.59f, 0.22f)),
            SyncStatus.Fallback => ("Fallback", Palette.UiBad),
            _ => (host == null ? "Offline" : "No peers", Palette.UiTextDim)
        };
        var resyncs = client?.ResyncRequests ?? host!.ResyncRequests;
        var jitter = Jitter;
        DrawLine(new Vector2(8, GraphHeight + 2), new Vector2(158, GraphHeight + 2), Palette.UiBorder);
        Row(0, host == null ? "Jitter" : "Max jitter", jitter < 0 ? "n/a" : $"{jitter:F1} ms");
        Row(1, "Download", Rate(_down));
        Row(2, "Upload", Rate(_up));
        Row(3, "Resyncs", resyncs.ToString(), resyncs > 0 ? Palette.UiBorder.Lightened(0.4f) : Palette.UiText);
        Row(4, host == null ? "Snapshots" : "Snaps sent", (host == null ? stats.SnapshotsReceived : stats.SnapshotsSent).ToString());
        Row(5, "Sync", label, color);
        if (client?.LastResync is { } last)
        {
            var seconds = last.Tick / SimConstants.TicksPerSecond;
            var time = $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
            Row(6, time, last.Reason.ToString(), Palette.UiText);
        }

        void Row(int index, string name, string value, Color? tint = null)
        {
            var y = GraphHeight + 17 + LineHeight * index;
            DrawString(font, new Vector2(8, y), name, fontSize: 12, modulate: Palette.UiTextDim);
            DrawString(font, new Vector2(75, y), value, HorizontalAlignment.Right, 83, 12, tint ?? Palette.UiText);
        }
    }

    private static string Rate(double bytesPerSecond) => bytesPerSecond switch
    {
        < 0 => "n/a",
        < 1000 => $"{bytesPerSecond:F0} B/s",
        < 1_000_000 => $"{bytesPerSecond / 1000:F1} kB/s",
        _ => $"{bytesPerSecond / 1_000_000:F1} MB/s"
    };

    private void DrawGraph(Font font, int top, bool ping, Color color)
    {
        static double Value(Sample s, bool network) => network ? s.Rtt : s.Fps;
        var title = ping ? (_driver.Host == null ? "RTT" : "Max RTT") : "FPS";
        var reading = _history.Count == 0 || (ping && !HasPing) ? "n/a" : $"{Value(_current, ping):F0}";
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

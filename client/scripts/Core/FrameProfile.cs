using System.Globalization;
using System.Text;
using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Opt-in frame profiler (<c>--profile-frames</c>): accumulates per-section timings (renderers, UI, simulation
/// ticks) and appends one JSON line every 2 real seconds to <c>user://profile-frames.ndjson</c> with FPS, frame time,
/// render counters, GC counts and match size. Presentation only; the simulation never reads clocks.</summary>
public static class FrameProfile
{
    private const double WindowSeconds = 2.0;
    private static readonly Dictionary<string, (int Count, double TotalMs, double MaxMs)> Sections = new(StringComparer.Ordinal);
    private static readonly string FilePath = ProjectSettings.GlobalizePath("user://profile-frames.ndjson");
    private static double _window, _frameMsMax, _frameMsSum;
    private static int _frames, _gridChanges, _lastGrid, _gc0, _gc2;
    private static bool _started;

    public static bool Enabled { get; } = LaunchOptions.ProfileFrames || LaunchOptions.Bench;

    /// <summary>Start timestamp for <see cref="Add"/> (0 when disabled, so the hot path stays a flag check).</summary>
    public static ulong Now() => Enabled ? Time.GetTicksUsec() : 0;

    /// <summary>Adds one sample of <paramref name="section"/> started at <paramref name="startUsec"/> (from <see cref="Now"/>).</summary>
    public static void Add(string section, ulong startUsec)
    {
        if (Enabled) AddMs(section, (Time.GetTicksUsec() - startUsec) / 1000.0);
    }

    public static void AddMs(string section, double ms)
    {
        if (!Enabled) return;
        var t = Sections.GetValueOrDefault(section);
        Sections[section] = (t.Count + 1, t.TotalMs + ms, Math.Max(t.MaxMs, ms));
    }

    /// <summary>Benchmark: the sections since the last call as total milliseconds and longest single sample, then cleared.</summary>
    public static Dictionary<string, (double TotalMs, double MaxMs)> Drain()
    {
        var result = Sections.ToDictionary(s => s.Key, s => (s.Value.TotalMs, s.Value.MaxMs), StringComparer.Ordinal);
        Sections.Clear();
        return result;
    }

    /// <summary>Called once per frame; writes a line when the window is full. <paramref name="match"/> returns extra
    /// JSON members describing the match (only evaluated when a line is written).</summary>
    public static void Frame(double delta, int gridVersion, Func<string> match)
    {
        if (!LaunchOptions.ProfileFrames || LaunchOptions.Bench) return;
        if (!_started)
        {
            _started = true;
            File.WriteAllText(FilePath, "");
            GD.Print($"PROFILE frames -> {FilePath}");
        }
        _frames++;
        _frameMsSum += delta * 1000;
        _frameMsMax = Math.Max(_frameMsMax, delta * 1000);
        if (gridVersion != _lastGrid) { _gridChanges++; _lastGrid = gridVersion; }
        _window += delta;
        if (_window < WindowSeconds) return;

        var ic = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("{");
        sb.Append(ic, $"\"time\":{Time.GetTicksMsec() / 1000.0:F1},\"fps\":{Engine.GetFramesPerSecond()},\"frames\":{_frames},");
        sb.Append(ic, $"\"frameMsAvg\":{_frameMsSum / _frames:F2},\"frameMsMax\":{_frameMsMax:F1},");
        sb.Append(ic, $"\"draws\":{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)},");
        sb.Append(ic, $"\"objects\":{Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)},");
        sb.Append(ic, $"\"prims\":{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)},");
        var viewport = ((SceneTree)Engine.GetMainLoop()).Root.GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        sb.Append(ic, $"\"gpuMs\":{RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport):F2},\"renderCpuMs\":{RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport) + RenderingServer.GetFrameSetupTimeCpu():F2},");
        sb.Append(ic, $"\"nodes\":{Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)},\"gridChanges\":{_gridChanges},");
        sb.Append(ic, $"\"gc0\":{GC.CollectionCount(0) - _gc0},\"gc2\":{GC.CollectionCount(2) - _gc2},");
        sb.Append(match()).Append(",\"sections\":{");
        var first = true;
        foreach (var (name, s) in Sections.OrderByDescending(kv => kv.Value.TotalMs))
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append(ic, $"\"{name}\":{{\"n\":{s.Count},\"msPerFrame\":{s.TotalMs / _frames:F3},\"max\":{s.MaxMs:F2}}}");
        }
        sb.Append("}}\n");
        try { File.AppendAllText(FilePath, sb.ToString()); }
        catch (IOException e) { GD.PushWarning($"Frame profile write failed: {e.Message}"); }

        Sections.Clear();
        _window = 0; _frames = 0; _frameMsMax = 0; _frameMsSum = 0; _gridChanges = 0;
        _gc0 = GC.CollectionCount(0); _gc2 = GC.CollectionCount(2);
    }
}

using System.Globalization;
using System.Text.Json;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Average and percentiles of one measured value in milliseconds.</summary>
public sealed record BenchmarkStat(double Avg, double P95, double P99, double Max)
{
    public static BenchmarkStat Of(IReadOnlyCollection<double> values)
    {
        if (values.Count == 0) return new BenchmarkStat(0, 0, 0, 0);
        var sorted = values.Order().ToArray();
        double At(double q) => Math.Round(sorted[(int)((sorted.Length - 1) * q)], 3);
        return new BenchmarkStat(Math.Round(sorted.Average(), 3), At(0.95), At(0.99), At(1));
    }
}

/// <summary>Script cost of one renderer or system: average per frame and longest single call.</summary>
public sealed record BenchmarkScript(double MsPerFrame, double MaxMs);

public sealed class BenchmarkSection
{
    public string Name { get; set; } = "";
    public int Frames { get; set; }
    public BenchmarkStat FrameMs { get; set; } = BenchmarkStat.Of([]);
    public BenchmarkStat GpuMs { get; set; } = BenchmarkStat.Of([]);
    /// <summary>Scripts plus render preparation on the CPU.</summary>
    public BenchmarkStat CpuMs { get; set; } = BenchmarkStat.Of([]);
    /// <summary>Frames over 50 ms.</summary>
    public int Hitches { get; set; }
    public int DrawCalls { get; set; }
    public int Triangles { get; set; }
    public int NewPipelines { get; set; }
    public Dictionary<string, BenchmarkScript> Scripts { get; set; } = [];
}

/// <summary>Result file of the performance test. Holds hardware and timings only, never names, paths or addresses.</summary>
public sealed class BenchmarkResult
{
    public const double RegressionLimit = 0.10;
    /// <summary>Differences below this are timer noise on a fast PC, whatever their percentage.</summary>
    private const double NoiseMs = 0.1;
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string GameVersion { get; set; } = "";
    public string Match { get; set; } = "";
    public int ScenarioVersion { get; set; }
    public string ContentHash { get; set; } = "";
    public int Buildings { get; set; }
    public string Quality { get; set; } = "default";
    public string Gpu { get; set; } = "";
    public string GpuType { get; set; } = "";
    public string GpuApi { get; set; } = "";
    public string Cpu { get; set; } = "";
    public int CpuThreads { get; set; }
    public string System { get; set; } = "";
    public bool DebugBuild { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double VideoMemoryMiB { get; set; }
    public List<BenchmarkSection> Sections { get; set; } = [];

    /// <summary>Slowest section decides: 95 % of its frames at 60 FPS is smooth, at 30 FPS borderline. A run through all
    /// presets answers which one to use.</summary>
    public string Verdict
    {
        get
        {
            if (Quality != "all") return VerdictOf(Sections);
            var best = Presets().LastOrDefault(p => VerdictOf(p.Sections) == "Runs smoothly");
            if (best.Name is not null) return $"Runs smoothly up to {best.Name}";
            return VerdictOf(Presets().FirstOrDefault().Sections ?? []) + " even on low";
        }
    }

    private static string VerdictOf(IReadOnlyCollection<BenchmarkSection> sections) => sections.Count == 0 ? "No result" : sections.Max(s => s.FrameMs.P95) switch
    {
        <= 1000.0 / 60 => "Runs smoothly",
        <= 1000.0 / 30 => "Borderline",
        _ => "Too slow",
    };

    /// <summary>Sections of a run through all presets ("town/low"), by preset from Low to Ultra.</summary>
    private IEnumerable<(string Name, List<BenchmarkSection> Sections)> Presets() =>
        Sections.GroupBy(s => s.Name.Split('/')[^1]).Select(g => (g.Key, g.ToList()));

    /// <summary>What limits the slowest section.</summary>
    public string Bottleneck
    {
        get
        {
            if (Sections.Count == 0) return "";
            var worst = Sections.MaxBy(s => s.FrameMs.Avg)!;
            if (worst.GpuMs.Avg >= worst.CpuMs.Avg) return "graphics card";
            return worst.Scripts.TryGetValue("sim.tick", out var tick) && tick.MsPerFrame > worst.CpuMs.Avg / 2 ? "simulation" : "processor";
        }
    }

    public List<string> Report()
    {
        var ic = CultureInfo.InvariantCulture;
        var lines = new List<string>
        {
            string.Create(ic, $"{Verdict} (limited by: {Bottleneck})"),
            string.Create(ic, $"{Gpu}, {Cpu}, {Width} x {Height}, quality {Quality}, {Buildings} buildings, {VideoMemoryMiB:F0} MiB video memory"),
        };
        if (Quality == "all")
            foreach (var (name, sections) in Presets())
                lines.Add(string.Create(ic, $"{name,-8} {VerdictOf(sections),-14} | average {1000 / sections.Average(s => s.FrameMs.Avg),5:F0} FPS, slowest {1000 / sections.Max(s => s.FrameMs.Avg),5:F0} FPS | GPU {sections.Average(s => s.GpuMs.Avg),5:F2} ms, highest {sections.Max(s => s.GpuMs.Avg),5:F2} ms"));
        foreach (var s in Sections)
            lines.Add(string.Create(ic, $"{s.Name,-16} {1000 / Math.Max(0.001, s.FrameMs.Avg),5:F0} FPS | frame p95 {s.FrameMs.P95,6:F2} p99 {s.FrameMs.P99,6:F2} max {s.FrameMs.Max,6:F1} | GPU {s.GpuMs.Avg,5:F2} p95 {s.GpuMs.P95,5:F2} | CPU {s.CpuMs.Avg,5:F2} p99 {s.CpuMs.P99,5:F2} | {s.DrawCalls,5} draws {s.Triangles / 1e6,5:F2} M tris | {s.Hitches} hitches"));
        return lines;
    }

    /// <summary>Sections more than 10 % slower than <paramref name="before"/> (same PC, resolution and quality).</summary>
    public (List<string> Lines, bool Worse) CompareWith(BenchmarkResult before)
    {
        var ic = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        if (before.Gpu != Gpu || before.Cpu != Cpu || before.Width != Width || before.Height != Height || before.Quality != Quality)
            lines.Add("Note: different PC, resolution or quality, the comparison says little.");
        if (before.ScenarioVersion != ScenarioVersion || before.ContentHash != ContentHash || before.Match != Match)
            lines.Add("Note: the scenario or game data changed since the old result, part of the difference comes from that.");
        if (!before.Sections.Select(s => s.Name).SequenceEqual(Sections.Select(s => s.Name)))
            lines.Add("Note: the tours have different sections and see the match at different moments, the comparison says little.");
        var worse = false;
        foreach (var s in Sections)
        {
            if (before.Sections.FirstOrDefault(o => o.Name == s.Name) is not { } old) continue;
            foreach (var (label, now, then) in new[] { ("GPU", s.GpuMs.Avg, old.GpuMs.Avg), ("CPU", s.CpuMs.Avg, old.CpuMs.Avg), ("frame p95", s.FrameMs.P95, old.FrameMs.P95) })
            {
                if (then <= 0) continue;
                var change = now / then - 1;
                var slower = change > RegressionLimit && now - then > NoiseMs;
                worse |= slower;
                lines.Add(string.Create(ic, $"{s.Name,-16} {label,-9} {then,6:F2} -> {now,6:F2} ms ({change * 100:+0;-0;0} %){(slower ? "  SLOWER" : "")}"));
            }
        }
        lines.Add(worse ? "Regression: at least one value is more than 10 % slower." : "No regression.");
        return (lines, worse);
    }
}

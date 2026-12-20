using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Opt-in client timing (<c>--profile-load</c>): match build steps and repeated rebuild costs (minimap bake,
/// tree MultiMeshes, territory borders). Presentation only; the simulation never reads clocks.</summary>
public static class ClientProfile
{
    private static readonly Dictionary<string, (int Count, double TotalMs, double MaxMs)> Totals = new(StringComparer.Ordinal);
    private static ulong _markUsec;

    public static bool Enabled { get; } = LaunchOptions.ProfileLoad;

    public static ulong Now() => Time.GetTicksUsec();

    /// <summary>Starts a sequence of build step marks.</summary>
    public static void Begin()
    {
        if (Enabled) _markUsec = Time.GetTicksUsec();
    }

    /// <summary>Prints the time since the previous mark.</summary>
    public static void Mark(string step)
    {
        if (!Enabled) return;
        var now = Time.GetTicksUsec();
        GD.Print($"PROFILE load {step}: {(now - _markUsec) / 1000.0:F1} ms");
        _markUsec = now;
    }

    /// <summary>Adds one rebuild sample started at <paramref name="startUsec"/> (from <see cref="Now"/>).</summary>
    public static void Add(string name, ulong startUsec)
    {
        FrameProfile.Add("rebuild:" + name, startUsec);
        if (!Enabled) return;
        var ms = (Time.GetTicksUsec() - startUsec) / 1000.0;
        var t = Totals.GetValueOrDefault(name);
        Totals[name] = (t.Count + 1, t.TotalMs + ms, Math.Max(t.MaxMs, ms));
    }

    public static void Report()
    {
        foreach (var (name, t) in Totals.OrderBy(k => k.Key, StringComparer.Ordinal))
            GD.Print($"PROFILE {name}: {t.Count}x, avg {t.TotalMs / Math.Max(1, t.Count):F1} ms, max {t.MaxMs:F1} ms");
    }
}

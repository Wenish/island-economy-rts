using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Command line options. User args go after "--" (e.g. <c>Godot --path client -- --smoke-test</c>);
/// engine args are checked too so the flag also works without the separator.</summary>
public static class LaunchOptions
{
    private static bool? _smoke;

    /// <summary>Headless smoke test: start Quick Play, drive a few seconds of play through commands, exit 0/1.</summary>
    public static bool SmokeTest => _smoke ??= Has("--smoke-test");

    /// <summary>Optional <c>--screenshot=&lt;path&gt;</c>: the smoke test saves a PNG of the match view (windowed runs only).</summary>
    public static string? ScreenshotPath
    {
        get
        {
            foreach (var a in OS.GetCmdlineUserArgs())
                if (a.StartsWith("--screenshot=", StringComparison.Ordinal)) return a["--screenshot=".Length..];
            return null;
        }
    }

    private static bool Has(string flag)
    {
        foreach (var a in OS.GetCmdlineUserArgs())
            if (a == flag) return true;
        foreach (var a in OS.GetCmdlineArgs())
            if (a == flag) return true;
        return false;
    }
}

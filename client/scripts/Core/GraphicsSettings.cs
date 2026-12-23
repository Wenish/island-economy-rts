using System.Globalization;
using Godot;

namespace IslandEconomyRTS.Client.Core;

/// <summary>Quality presets. High is the reference picture (DD-088, DD-094), Custom means single options were changed.</summary>
public enum GraphicsPreset { Low, Medium, High, Ultra, Custom }

public enum GraphicsLevel { Off, Low, Medium, High, Ultra }

public enum AntiAliasing { Off, Fxaa, Msaa2, Msaa4, Msaa8 }

/// <summary>Everything a preset decides. <paramref name="MaxLines"/>: the 3D world renders with at most this many lines and
/// is scaled up (0 = always full resolution); the interface is never scaled.</summary>
public sealed record GraphicsOptions(int MaxLines, AntiAliasing AntiAliasing, GraphicsLevel Shadows, GraphicsLevel Occlusion,
    GraphicsLevel Detail, GraphicsLevel Vegetation, GraphicsLevel Effects)
{
    public static readonly GraphicsOptions Low = new(800, AntiAliasing.Fxaa, GraphicsLevel.Medium, GraphicsLevel.Off, GraphicsLevel.Low, GraphicsLevel.Low, GraphicsLevel.Low);
    public static readonly GraphicsOptions Medium = new(1440, AntiAliasing.Msaa2, GraphicsLevel.High, GraphicsLevel.Low, GraphicsLevel.Medium, GraphicsLevel.Medium, GraphicsLevel.High);
    public static readonly GraphicsOptions High = new(0, AntiAliasing.Msaa4, GraphicsLevel.High, GraphicsLevel.Medium, GraphicsLevel.High, GraphicsLevel.High, GraphicsLevel.High);
    public static readonly GraphicsOptions Ultra = new(0, AntiAliasing.Msaa8, GraphicsLevel.Ultra, GraphicsLevel.High, GraphicsLevel.Ultra, GraphicsLevel.Ultra, GraphicsLevel.High);

    public static GraphicsOptions Of(GraphicsPreset preset) => preset switch
    {
        GraphicsPreset.Low => Low,
        GraphicsPreset.High => High,
        GraphicsPreset.Ultra => Ultra,
        _ => Medium,
    };

    /// <summary>The preset with exactly these options, otherwise Custom.</summary>
    public GraphicsPreset Preset => this == Low ? GraphicsPreset.Low : this == Medium ? GraphicsPreset.Medium
        : this == High ? GraphicsPreset.High : this == Ultra ? GraphicsPreset.Ultra : GraphicsPreset.Custom;

    /// <summary>Options read from a file or the command line may be anything: every value goes back into its range.</summary>
    public GraphicsOptions Sanitized() => new(
        MaxLines <= 0 ? 0 : Math.Clamp(MaxLines, 480, 2160),
        Enum.IsDefined(AntiAliasing) ? AntiAliasing : AntiAliasing.Fxaa,
        Range(Shadows, GraphicsLevel.Off, GraphicsLevel.Ultra), Range(Occlusion, GraphicsLevel.Off, GraphicsLevel.High),
        Range(Detail, GraphicsLevel.Low, GraphicsLevel.Ultra), Range(Vegetation, GraphicsLevel.Low, GraphicsLevel.Ultra),
        Range(Effects, GraphicsLevel.Low, GraphicsLevel.High));

    private static GraphicsLevel Range(GraphicsLevel v, GraphicsLevel min, GraphicsLevel max) => (GraphicsLevel)Math.Clamp((int)v, (int)min, (int)max);

    /// <summary>"lines=800,aa=Fxaa,shadows=Low,..." for the settings file, benchmark results and <c>--gfx</c>.</summary>
    public string Serialize() => string.Create(CultureInfo.InvariantCulture,
        $"lines={MaxLines},aa={AntiAliasing},shadows={Shadows},occlusion={Occlusion},detail={Detail},vegetation={Vegetation},effects={Effects}");

    /// <summary>These options with the values of <paramref name="text"/> (<see cref="Serialize"/>, any part of it) put in.
    /// Unknown names and values are ignored.</summary>
    public GraphicsOptions With(string text)
    {
        var o = this;
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Split('=') is not [var key, var value]) continue;
            GraphicsLevel Level(GraphicsLevel old) => Enum.TryParse<GraphicsLevel>(value, true, out var l) ? l : old;
            o = key switch
            {
                "lines" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => o with { MaxLines = n },
                "aa" when Enum.TryParse<AntiAliasing>(value, true, out var a) => o with { AntiAliasing = a },
                "shadows" => o with { Shadows = Level(o.Shadows) },
                "occlusion" => o with { Occlusion = Level(o.Occlusion) },
                "detail" => o with { Detail = Level(o.Detail) },
                "vegetation" => o with { Vegetation = Level(o.Vegetation) },
                "effects" => o with { Effects = Level(o.Effects) },
                _ => o,
            };
        }
        return o.Sanitized();
    }
}

/// <summary>Graphics quality (DD-094): the chosen options, what a new PC starts with and pushing them to the engine. The parts
/// that belong to a running match (light, vegetation, models) listen to <see cref="Changed"/>. Presentation only.</summary>
public static class GraphicsSettings
{
    /// <summary>Frame limits that keep fans quiet without the player noticing (DD-094).</summary>
    public const int DefaultMaxFps = 60, MenuFps = 30, BackgroundFps = 15, BackgroundHostFps = 30;

    private static GraphicsOptions? _options;

    public static GraphicsOptions Options
    {
        get => _options ??= GraphicsOptions.Of(Recommended());
        set => _options = value.Sanitized();
    }

    /// <summary>The options in use changed: match nodes rebuild what depends on them.</summary>
    public static event Action? Changed;

    /// <summary>Safe start for a PC nobody has set up yet: a graphics card of its own gets Medium, everything else Low. High and
    /// Ultra are always the player's own choice.</summary>
    public static GraphicsPreset Recommended() => Recommended(RenderingServer.GetVideoAdapterType());

    public static GraphicsPreset Recommended(RenderingDevice.DeviceType type) =>
        type == RenderingDevice.DeviceType.DiscreteGpu ? GraphicsPreset.Medium : GraphicsPreset.Low;

    /// <summary>Resolution scale of the 3D world for a window of <paramref name="lines"/> pixels height.</summary>
    public static float ScaleFor(int maxLines, int lines) => maxLines <= 0 || lines <= maxLines ? 1f : Math.Max(0.4f, maxLines / (float)lines);

    private static GraphicsOptions? _applied;
    private static Window? _root;

    public static void Apply(Window root)
    {
        if (_root != root)
        {
            _root = root;
            root.SizeChanged += () => ApplyScale(root);
        }
        var o = Options;
        ApplyScale(root);
        if (o == _applied) return;
        _applied = o;
        root.Msaa3D = o.AntiAliasing switch
        {
            AntiAliasing.Msaa2 => Viewport.Msaa.Msaa2X,
            AntiAliasing.Msaa4 => Viewport.Msaa.Msaa4X,
            AntiAliasing.Msaa8 => Viewport.Msaa.Msaa8X,
            _ => Viewport.Msaa.Disabled,
        };
        root.ScreenSpaceAA = o.AntiAliasing == AntiAliasing.Fxaa ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        // How many pixels a simplified model may differ from the full one.
        root.MeshLodThreshold = o.Detail switch { GraphicsLevel.Low => 2f, GraphicsLevel.Medium => 1f, GraphicsLevel.High => 0.6f, _ => 0.25f };
        RenderingServer.DirectionalShadowAtlasSetSize(o.Shadows switch { GraphicsLevel.Low or GraphicsLevel.Medium => 2048, GraphicsLevel.Ultra => 8192, _ => 4096 }, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(o.Shadows switch
        {
            GraphicsLevel.Low => RenderingServer.ShadowQuality.SoftVeryLow, // grainy edges
            GraphicsLevel.Ultra => RenderingServer.ShadowQuality.SoftHigh,
            _ => RenderingServer.ShadowQuality.SoftLow,
        });
        RenderingServer.EnvironmentSetSsaoQuality(o.Occlusion switch
        {
            GraphicsLevel.Off or GraphicsLevel.Low => RenderingServer.EnvironmentSsaoQuality.VeryLow,
            GraphicsLevel.High => RenderingServer.EnvironmentSsaoQuality.High,
            _ => RenderingServer.EnvironmentSsaoQuality.Medium,
        }, o.Occlusion != GraphicsLevel.High, 0.5f, 2, 50, 300);
        Changed?.Invoke();
    }

    private static void ApplyScale(Window root)
    {
        var scale = ScaleFor(Options.MaxLines, root.Size.Y);
        // FSR 1 sharpens edges while scaling up, which suits the clean painted shapes; at full size it would only cost time.
        root.Scaling3DMode = scale < 1f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        root.Scaling3DScale = scale;
    }
}

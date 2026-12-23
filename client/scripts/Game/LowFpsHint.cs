using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Game;

/// <summary>DD-094: when a match stays below 25 FPS for 15 seconds because of the graphics card, one notice suggests the next
/// lower preset. It shows once per PC, and the game never changes the quality by itself.</summary>
public sealed partial class LowFpsHint : Node
{
    public const double MinFps = 25, Seconds = 15;

    private readonly Hud _hud;
    private readonly Action _openGraphics;
    private Rid _viewport;
    private double _slow, _gpuMs;
    private int _frames;
    private ulong _last;

    public LowFpsHint(Hud hud, Action openGraphics) => (_hud, _openGraphics) = (hud, openGraphics);

    /// <summary>The preset to suggest, null when nothing lower exists.</summary>
    public static GraphicsPreset? Lower(GraphicsPreset now) => now switch
    {
        GraphicsPreset.Ultra => GraphicsPreset.High,
        GraphicsPreset.High => GraphicsPreset.Medium,
        GraphicsPreset.Medium or GraphicsPreset.Custom => GraphicsPreset.Low,
        _ => null,
    };

    /// <summary>Lower graphics only help while the graphics card needs most of the frame. 0 ms: the driver does not measure.</summary>
    public static bool GraphicsAreSlow(double gpuMs, double frameMs) => gpuMs <= 0 || gpuMs > frameMs * 0.6;

    public override void _Ready() => _viewport = GetViewport().GetViewportRid();

    public override void _ExitTree() => Measure(false);

    private void Measure(bool on) => RenderingServer.ViewportSetMeasureRenderTime(_viewport, on);

    public override void _Process(double delta)
    {
        var now = Time.GetTicksUsec();
        var seconds = (now - _last) / 1e6;
        var first = _last == 0;
        _last = now;
        // A single long pause (loading, moving the window) says nothing about the usual frame rate.
        if (first || seconds > 1) return;
        var limited = Engine.MaxFps > 0 && Engine.MaxFps <= MinFps;
        if (limited || !DisplayServer.WindowIsFocused())
        {
            _slow = 0;
            return;
        }
        if (_slow == 0)
        {
            if (seconds < 1 / MinFps) return;
            Measure(true);
            (_gpuMs, _frames) = (0, 0);
        }
        _slow += seconds;
        _frames++;
        _gpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        // The average since the first slow frame counts, so single quick frames do not end the measurement.
        if (_frames / _slow > MinFps && _frames > 5)
        {
            _slow = 0;
            Measure(false);
            return;
        }
        if (_slow < Seconds) return;
        if (Lower(GraphicsSettings.Options.Preset) is { } lower && GraphicsAreSlow(_gpuMs / _frames, _slow * 1000 / _frames))
        {
            AppSettings.LowFpsHintShown = true;
            AppSettings.Save();
            _hud.Notifications.Push(new Notice(NotificationPriority.Warning, "The game runs slowly on this PC",
                $"The graphics preset {lower} would make it smoother.", Link: "Open graphics settings", Lifetime: 40, Clicked: _openGraphics));
            QueueFree();
        }
        _slow = 0;
        Measure(false);
    }
}

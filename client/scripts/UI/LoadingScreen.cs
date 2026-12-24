using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI;

/// <summary>The <see cref="SeaChart"/> over everything while a match is created and its scene is built (DD-119).
/// That work blocks the main thread and has to stay in one go (network sessions change their owner during the scene
/// change), so every step paints and presents its picture by itself. Does nothing without a window and in automated
/// runs.</summary>
public sealed partial class LoadingScreen : CanvasLayer
{
    private const int GiveUpAfterFrames = 30;
    private static LoadingScreen? _active;

    private readonly SeaChart _chart = new();
    private int _frames;
    private bool _finished;

    private LoadingScreen()
    {
        Name = "LoadingScreen";
        Layer = 110; // above menus, dialogs and popups
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_chart);
    }

    /// <summary>Shows the screen at once. Does nothing while it is already open.</summary>
    public static void Open(SceneTree tree)
    {
        if (_active is { _finished: false } || LaunchOptions.Automated || DisplayServer.GetName() == "headless") return;
        Close(); // still fading out from the previous match
        _active = new LoadingScreen();
        tree.Root.AddChild(_active);
        tree.Root.Disable3D = true; // no half-built world behind the chart
        Step(0.05f, "Charting the islands");
    }

    /// <summary>Moves the ship to <paramref name="progress"/> (0 to 1).</summary>
    public static void Step(float progress, string status)
    {
        if (_active is not { _finished: false } screen) return;
        screen._chart.Progress = progress;
        screen._chart.Status = status;
        screen._chart.PaintNow(screen.GetViewport().GetVisibleRect().Size);
        RenderingServer.ForceDraw();
    }

    /// <summary>The match is ready: covers its first frames, which still compile and upload, then fades out.</summary>
    public static void Finish()
    {
        if (_active is not { _finished: false } screen) return;
        Step(1, "Land ahoy");
        screen._finished = true;
        screen._frames = 0;
        screen.GetTree().Root.Disable3D = false;
    }

    /// <summary>Removes the screen without a fade (loading failed).</summary>
    public static void Close()
    {
        if (_active is not { } screen) return;
        _active = null;
        screen.GetTree().Root.Disable3D = false;
        screen.QueueFree();
    }

    public override void _Process(double delta)
    {
        _frames++;
        if (!_finished)
        {
            // Loading never leaves the main thread. Frames without an end mean that it failed with an exception.
            if (_frames > GiveUpAfterFrames) Close();
            return;
        }
        if (_frames != 3) return;
        var fade = CreateTween();
        fade.TweenProperty(_chart, "modulate:a", 0f, 0.5);
        fade.TweenCallback(Callable.From(() => { if (_active == this) Close(); }));
    }
}

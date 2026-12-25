using System.Diagnostics;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots of part 2 of the beginner guide (<c>--guide-shots=&lt;dir&gt; --guide-part2</c>, windowed, Quick Play). A
/// <see cref="GuideFollower"/> plays the match in fast motion. The first time the guide asks for something new it is done through the
/// marked buttons instead, one picture per click. Prints what the pointer marks, ends with an error when a click leads nowhere.</summary>
public sealed partial class GuidePartTwoShots : Node
{
    private const int MaxClicks = 30, MaxMinutes = 75;

    private GameRoot _root = null!;
    private GuideFollower _follower = null!;
    private readonly HashSet<string> _seen = [];
    private int _seconds, _picture;

    private GameSimulation Sim => _root.Driver.Sim;
    private GuideController Guide => _root.Hud.Guide;

    public override async void _Ready()
    {
        _root = GetParent<GameRoot>();
        if (LaunchOptions.ShotSize is { } size && DisplayServer.GetName() != "headless")
        {
            GetWindow().Mode = Window.ModeEnum.Windowed;
            GetWindow().Size = size;
        }
        _follower = new GuideFollower(() => Sim, () => Guide.Progress!, _root.Driver.LocalPlayerId, t => GD.Print($"GUIDE: !! {Clock} {t}"));
        await Wait(1.5);
        Guide.Start();
        try
        {
            await Play();
            GD.Print($"GUIDE: finished after {Clock}, {_picture} pictures");
            GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PushError($"GUIDE: {e}");
            GetTree().Quit(1);
        }
    }

    private string Clock => $"{_seconds / 60}:{_seconds % 60:00}";

    private async Task Play()
    {
        var frame = Stopwatch.StartNew();
        while (Guide.Active)
        {
            Guide.Refresh();
            if (Guide.Progress!.Finished) break;
            if (_seconds > MaxMinutes * 60) throw new TimeoutException($"stuck in {Guide.Progress!.Current}");
            var step = Guide.Progress.Current;
            var target = Guide.Target;
            if (step >= GuideStep.Needs && _seen.Add($"step {step}")) await Show($"{step}_card");
            if (step == GuideStep.Needs)
            {
                Guide.Next();
                continue;
            }
            if (step > GuideStep.Needs && target.Kind is not (GuideTargetKind.None or GuideTargetKind.Upgrade)
                && _seen.Add($"{target.Kind} {(target.Kind == GuideTargetKind.Build ? target.DefId : "")} {target.Settlement != 0}"))
                await Click(target);
            else _follower.Do(target);
            Second();
            if (frame.ElapsedMilliseconds < 150) continue;
            await Frame();
            frame.Restart();
        }
        await Show("end");
        Guide.Next();
        if (Guide.Active || Guide.Card.Visible) throw new InvalidOperationException("Finish leaves the guide open");
    }

    /// <summary>One second of the match.</summary>
    private void Second()
    {
        for (var i = 0; i < SimConstants.TicksPerSecond; i++) Sim.Tick();
        _seconds++;
    }

    /// <summary>Follows the pointer until the guide asks for something else.</summary>
    private async Task Click(GuideTarget first)
    {
        var hud = _root.Hud;
        var name = $"{Guide.Progress!.Current}_{first.Kind}_{first.DefId}";
        _root.Selection.Clear();
        var last = "";
        for (var i = 0; i < MaxClicks; i++)
        {
            Guide.Refresh();
            if (!Guide.Active || Guide.Target.Kind != first.Kind || Guide.Target.DefId != first.DefId && first.Kind == GuideTargetKind.Build) break;
            await Wait(0.2);
            var spot = hud.NextGuideSpot();
            var mark = Describe(spot);
            if (spot != default) await Show($"{name}_{i}");
            if (mark == last && spot.Control is not null && first.Kind != GuideTargetKind.LoadShip) throw new InvalidOperationException($"the click on {mark} leads nowhere");
            last = mark;
            if (spot.Control is BaseButton button)
            {
                if (button.ToggleMode) button.ButtonPressed = true;
                button.EmitSignal(BaseButton.SignalName.Pressed);
            }
            else if (spot.World is { } world)
            {
                var ship = Guide.Target.Entity;
                if (!OnScreen(world)) _root.CameraRig.JumpTo(new Vector3(world.X, 0, world.Z));
                else if (spot.Label is null && Sim.State.Ships.ContainsKey(ship) && _root.Selection.ShipId != ship) _root.Selection.SelectShip(ship);
                else if (spot.Label is null && Guide.Target.Kind == GuideTargetKind.Demolish) _root.Selection.SelectBuilding(ship);
                else _follower.Do(Guide.Target);
            }
            // A ship on its way, or the host works on a command.
            for (var s = 0; s < (spot == default ? 5 : 1); s++) Second();
        }
        _root.Tool.Cancel();
        _root.Selection.Clear();
        hud.SetBuildMenu(false);
        hud.Cargo.Close();
        hud.Routes.Close();
        hud.TradeMenu.Close();
    }

    private bool OnScreen(Vector3 world) => new Rect2(100, 120, GetViewport().GetVisibleRect().Size - new Vector2(500, 280)).HasPoint(_root.CameraRig.Camera.UnprojectPosition(world));

    private static string Describe(GuideSpot spot) => (spot.Control is { } c ? $"{c.GetType().Name} '{(c as KitButton)?.FullText ?? c.Name}'" : spot.World is { } w ? $"world {w}" : "nothing")
        + (spot.Label is { } label ? $" \"{label}\"" : "");

    private async Task Show(string name)
    {
        Guide.Refresh();
        await Wait(0.1);
        GD.Print($"GUIDE: {Clock} {++_picture:00}_{name} step={Guide.Progress?.Current} target={Guide.Target.Kind} {Guide.Target.DefId} marks {Describe(_root.Hud.NextGuideSpot())}");
        if (LaunchOptions.GuideShots is not { } dir || DisplayServer.GetName() == "headless") return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(dir);
        using var image = GetViewport().GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(dir, $"{_picture:00}_{name}.png"));
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
}

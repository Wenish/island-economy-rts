using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev pictures of a land battle (<c>--scenario battle --unit-shots=&lt;dir&gt;</c>, windowed): the own army is selected and ordered
/// to attack-move into the enemy, a picture every few seconds, afterwards the panel of a warship (DD-154, DD-155). Prints how many units
/// are left and fighting.</summary>
public sealed partial class LandBattleShots : Node
{
    /// <summary>Match seconds of the pictures.</summary>
    private static readonly double[] Moments = [2, 5, 8, 11, 14, 18, 24, 30];

    private GameRoot _root = null!;
    private double _time, _panelAt;
    private long _start = -1;
    private int _next, _shipsBefore;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        if (LaunchOptions.ShotSize is not { } size || DisplayServer.GetName() == "headless") return;
        GetWindow().Mode = Window.ModeEnum.Windowed;
        GetWindow().Size = size;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_time < 1.5) return;
        var sim = _root.Driver.Sim;
        var me = _root.Driver.LocalPlayerId;
        var field = sim.State.Units.Values.Where(u => u.IsOnLand).ToList();
        if (_start < 0)
        {
            var enemy = field.Where(u => u.OwnerId > 0 && u.OwnerId != me).ToList();
            // The army on the field, not the garrison at home.
            var own = field.Where(u => u.OwnerId == me && enemy.Any(e => Math.Abs(e.X - u.X) + Math.Abs(e.Y - u.Y) < 40)).Select(u => u.Id).ToList();
            _root.Selection.SelectGroup([], own, add: false);
            _root.CameraRig.JumpTo(new Vector3((float)enemy.Average(u => u.X), 0, (float)enemy.Average(u => u.Y) + 1), 13f);
            _root.Driver.SetSpeed(1);
            var order = new AttackMoveUnitsCommand(own, enemy.Average(u => u.X), enemy.Average(u => u.Y));
            GD.Print($"LAND BATTLE: {own.Count} against {enemy.Count}: {_root.Actions.Try(order)}");
            _start = sim.State.Tick;
            return;
        }
        if (_next < Moments.Length)
        {
            if (sim.State.Tick - _start < SimTime.SecondsToTicks(Moments[_next])) return;
            Save($"land_{Moments[_next]:00}s");
            GD.Print($"LAND BATTLE: own {field.Count(u => u.OwnerId == me)}, enemy {field.Count(u => u.OwnerId > 0 && u.OwnerId != me)}, "
                + $"fighting {field.Count(u => u.Engaged)}");
            if (++_next < Moments.Length) return;
            var near = sim.State.Ships.Values.First(s => s.OwnerId == me);
            _shipsBefore = sim.State.Ships.Count;
            _root.Actions.Try(new DevSpawnShipCommand("small_warship", near.X, near.Y));
            return;
        }
        if (_panelAt == 0 && sim.State.Ships.Count > _shipsBefore)
        {
            var ship = sim.State.Ships.Values.Last(s => s.OwnerId == me && s.DefId == "small_warship");
            _root.Selection.SelectShip(ship.Id);
            _root.CameraRig.JumpTo(new Vector3((float)ship.X, 0, (float)ship.Y), null);
            _panelAt = _time + 1;
        }
        if (_panelAt > 0 && _time > _panelAt)
        {
            Save("ship_panel");
            GetTree().Quit(0);
        }
        else if (_time > 60) GetTree().Quit(1);
    }

    private void Save(string name)
    {
        if (LaunchOptions.UnitShots is not { } dir || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(dir);
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"LAND BATTLE: {name} ({image.SavePng(System.IO.Path.Combine(dir, name + ".png"))})");
    }
}

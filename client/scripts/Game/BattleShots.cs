using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev pictures of a sea battle (<c>--ship-shots=&lt;dir&gt; --art-lab=ships:battle</c>, windowed): lets the warships attack the
/// pirates, or with <c>--scenario sea_battle</c> instead of the art lab the whole fleet attack the enemy fleet. Saves the start (scenario
/// only), the first broadside, the first hits and a sinking ship in a few moments each, then quits. Exit code 1 if no ship was hit or
/// went down.</summary>
public sealed partial class BattleShots : Node
{
    private static readonly float[] Broadside = [0.03f, 0.12f, 0.24f, 0.42f], Hit = [0.03f, 0.12f, 0.3f, 0.6f], Wreck = [0.05f, 0.5f, 1.1f, 1.7f, 2.3f];

    private GameRoot _root = null!;
    private readonly List<(double At, string Name)> _due = new();
    private double _time;
    private bool _ordered, _fired, _hit, _sank;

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
        var ships = _root.Driver.Sim.State.Ships.Values;
        if (!_ordered)
        {
            _ordered = true;
            _root.Driver.SetSpeed(1);
            if (LaunchOptions.ArtLab is null)
            {
                Save("start");
                var mine = ships.Where(s => s.OwnerId == _root.Driver.LocalPlayerId && s.MountedCannons > 0).Select(s => s.Id).ToList();
                var foes = ships.Where(s => s.OwnerId > 0 && s.OwnerId != _root.Driver.LocalPlayerId && s.MountedCannons > 0).ToList();
                GD.Print($"BATTLE: {mine.Count} ships attack {foes.Count}: {_root.Actions.Try(new AttackMoveShipsCommand(mine, foes.Average(s => s.X), foes.Average(s => s.Y)))}");
                return;
            }
            _root.CameraRig.JumpTo(new Vector3(39.5f, 0, 39.5f), 10f);
            foreach (var ship in ships.Where(s => s.OwnerId > 0 && s.MountedCannons > 0).ToList())
                if (ships.Where(s => s.OwnerId < 0).MinBy(s => (s.X - ship.X) * (s.X - ship.X) + (s.Y - ship.Y) * (s.Y - ship.Y)) is { } target)
                    GD.Print($"BATTLE: ship {ship.Id} attacks {target.Id}: {_root.Actions.Try(new AttackShipCommand([ship.Id], target.Id))}");
        }
        if (!_fired && _root.Projectiles.ShipShots > 0)
        {
            _fired = true;
            for (var i = 0; i < Broadside.Length; i++) _due.Add((_time + Broadside[i], $"broadside_{i}"));
        }
        if (!_hit && _root.Impacts.ShipHits > 0)
        {
            _hit = true;
            for (var i = 0; i < Hit.Length; i++) _due.Add((_time + Hit[i], $"hit_{i}"));
        }
        if (!_sank && _root.Ships.Sinking > 0)
        {
            _sank = true;
            for (var i = 0; i < Wreck.Length; i++) _due.Add((_time + Wreck[i], $"sinking_{i}"));
        }
        for (var i = _due.Count - 1; i >= 0; i--)
        {
            if (_due[i].At > _time) continue;
            Save(_due[i].Name);
            _due.RemoveAt(i);
        }
        if (_sank && _due.Count == 0 && _root.Ships.Sinking == 0) GetTree().Quit(_hit ? 0 : 1);
        else if (_time > 45) GetTree().Quit(1);
    }

    private void Save(string name)
    {
        if (LaunchOptions.ShipShots is not { } dir || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(dir);
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"BATTLE: {name} ({image.SavePng(System.IO.Path.Combine(dir, $"battle_{name}.png"))}), {_root.Projectiles.ShipShots} balls, {_root.Impacts.ShipHits} hits, {_root.Impacts.Splashes} splashes, {_root.Ships.Sinking} sinking");
    }
}

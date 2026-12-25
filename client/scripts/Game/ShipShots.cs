using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots of ship effects on the water (<c>--ship-shots=&lt;dir&gt;</c>, windowed): selects the own ship in
/// Quick Play, sails it straight ahead and then through a right-angle and a hairpin turn. Saves the ring, the order marker and
/// the wake (also from the other side, from far away and while paused) as <c>ship_&lt;name&gt;.png</c> the F8 preview, and quits. Uses normal move orders only.</summary>
public sealed partial class ShipShots : Node
{
    private readonly record struct Step(string Name, double Wait, float Turn = 0f, float Distance = 0f, int CameraTurn = 0, int Speed = -1, float Zoom = 13f, Action<UI.DebugPanel>? Panel = null);

    private static readonly Step[] Steps =
    [
        new("ring", 1.0),
        new("marker", 0.35, 0f, 5f),
        new("marker_ripples", 0.4),
        new("straight", 2.2, 0f, 14f),
        new("turn90_marker", 0.45, 90f, 14f),
        new("turn90_a", 0.6),
        new("turn90_b", 1.2),
        new("hairpin_a", 0.8, 170f, 14f),
        new("hairpin_b", 0.8),
        new("hairpin_c", 1.4),
        new("other_side", 1.2, 0f, 0f, 2),
        new("far", 0.4, Zoom: 45f),
        new("paused_a", 0.4, Speed: 0),
        new("paused_b", 1.5),
        new("stopped", 4.0, Speed: 2),
        new("resting_a", 9.0, Speed: 1, Zoom: 9f),
        new("resting_b", 1.0, Zoom: 9f),
        new("leaving_a", 0.35, 0f, 8f, Zoom: 9f),
        new("leaving_b", 0.4, Zoom: 9f),
        new("leaving_c", 0.6, Zoom: 9f),
        new("panel_all", 1.0, Zoom: 18f, Panel: p => { (p.Ships.Preview.Cargo, p.Ships.Preview.Guns, p.Ships.Preview.Troops) = (1f, 1f, 1f); p.Show(); }),
        new("panel_outline", 0.6, Zoom: 18f, Panel: p => { p.Ships.Preview.Silhouette = true; p.Ships.Preview.Refresh(); }),
        new("panel_hull", 0.6, Zoom: 18f, Panel: p => { (p.Ships.Preview.Silhouette, p.Ships.Preview.Rigged) = (false, false); p.Ships.Preview.Refresh(); }),
    ];

    private GameRoot _root = null!;
    private int _index = -1, _shipId;
    private double _wait = 1.5;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        if (LaunchOptions.ShotSize is not { } size || DisplayServer.GetName() == "headless") return;
        GetWindow().Mode = Window.ModeEnum.Windowed;
        GetWindow().Size = size;
    }

    public override void _Process(double delta)
    {
        if (_shipId != 0 && _root.Ships.GetShipPosition(_shipId) is { } at) _root.CameraRig.JumpTo(at, _index >= 0 && _index < Steps.Length ? Steps[_index].Zoom : 13f);
        _wait -= delta;
        if (_wait > 0) return;
        var sim = _root.Driver.Sim;
        if (_shipId == 0)
        {
            _shipId = sim.State.Ships.Values.Where(s => s.OwnerId == _root.Driver.LocalPlayerId).Min(s => s.Id);
            _root.Selection.SelectShip(_shipId);
        }
        if (_index >= 0) Save(Steps[_index].Name);
        if (++_index >= Steps.Length)
        {
            GetTree().Quit();
            return;
        }
        var step = Steps[_index];
        _wait = step.Wait;
        if (step.CameraTurn != 0) _root.CameraRig.Rotate90(step.CameraTurn);
        if (step.Speed >= 0) _root.Driver.SetSpeed(step.Speed);
        if (step.Panel is not null && _root.GetNode<MatchControls>("UI/MatchControls").Debug is { } debug)
        {
            step.Panel(debug);
            if (debug.Ships.Preview.Count == 0) debug.Ships.Preview.Display(_root.CameraRig.Focus);
        }
        if (step.Distance > 0) Sail(step);
    }

    /// <summary>Orders the ship to a point at the given bearing, to the other side or closer when land is in the way.</summary>
    private void Sail(Step step)
    {
        var ship = _root.Driver.Sim.State.Ships[_shipId];
        for (var distance = step.Distance; distance >= 4f; distance -= 2f)
            foreach (var turn in step.Turn == 0f ? [0f, 30f, -30f, 60f, -60f, 90f, -90f, 180f] : new[] { step.Turn, -step.Turn })
            {
                var heading = ship.Rotation + Mathf.DegToRad(turn);
                var target = new Vector3((float)(ship.X + Math.Cos(heading) * distance), 0, (float)(ship.Y + Math.Sin(heading) * distance));
                if (!_root.Driver.Validate(new MoveShipCommand([_shipId], target.X, target.Z)).Success) continue;
                _root.SelectTool.OrderAtWorld(target, shift: false, alt: false);
                return;
            }
        GD.PushError($"SHIP SHOTS: no water for {step.Name}");
    }

    private void Save(string name)
    {
        var ship = _root.Driver.Sim.State.Ships[_shipId];
        var pose = string.Create(CultureInfo.InvariantCulture, $"at {ship.X:F1},{ship.Y:F1} heading {Mathf.RadToDeg(ship.Rotation):F0} speed {ship.Speed:F1}");
        if (LaunchOptions.ShipShots is not { } dir || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, $"ship_{name}.png");
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"SHIP SHOTS: {path} ({image.SavePng(path)}) {pose}");
    }
}

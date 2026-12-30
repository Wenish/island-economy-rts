using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev pictures of moving land units (<c>--scenario military --unit-shots=&lt;dir&gt;</c>, windowed): every type walks sideways and
/// towards the camera, fights and dies on a meadow. Saves one sheet per motion with a row per type and time from left to right, then
/// quits. <c>--unit-motion=side|front|fight|death</c> takes only one of them. Exit code 1 if a motion could not be shown.</summary>
public sealed partial class UnitShots : Node
{
    private const int Frames = 12, Width = 190, Height = 200;
    private const float Zoom = 6f;
    private static readonly string[] Types = ["infantry", "cavalry", "musketeer", "cannoneer", "native_warrior"];

    private enum Motion { Side, Front, Fight, Death }

    /// <summary>One type on its own strip of the meadow.</summary>
    private sealed class Row
    {
        public int Unit, Frame = -1;
        public double Next;
        public Vector3 View;
    }

    private GameRoot _root = null!;
    private Image _sheet = null!;
    private Motion _motion, _last = Motion.Death;
    private readonly List<Row> _rows = [];
    private double _time, _started;
    private TilePos _meadow;

    private GameSimulation Sim => _root.Driver.Sim;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        _root.Driver.EventRaised += OnEvent;
        if (Enum.TryParse<Motion>(LaunchOptions.UnitMotion, true, out var only)) _motion = _last = only;
        GetWindow().Mode = Window.ModeEnum.Windowed;
        GetWindow().Size = LaunchOptions.ShotSize ?? new Vector2I(1600, 900);
    }

    public override void _ExitTree()
    {
        if (_root?.Driver is { } driver) driver.EventRaised -= OnEvent;
    }

    private void OnEvent(SimEvent e)
    {
        if (_motion == Motion.Fight && e.Type is SimEventType.UnitAttacked || _motion == Motion.Death && e.Type is SimEventType.UnitKilled)
            foreach (var row in _rows)
                if (row.Unit == e.EntityId && row.Frame < 0) Record(row);
    }

    /// <summary>The picture on the screen is one frame old: waits until the unit is on it.</summary>
    private void Record(Row row) => (row.Frame, row.Next) = (0, _time + 0.05);

    public override void _Process(double delta)
    {
        try
        {
            Step(delta);
        }
        catch (Exception e)
        {
            Fail(e.ToString());
        }
    }

    private void Step(double delta)
    {
        _time += delta;
        if (_time < 1.2) return;
        if (_rows.Count == 0)
        {
            Place();
            return;
        }
        // Walks: in full stride after a moment.
        if (_motion <= Motion.Front && _time - _started > 0.9)
            foreach (var row in _rows)
                if (row.Frame < 0) Record(row);
        if (_time - _started > 15) throw new InvalidOperationException($"{Types[_rows.FindIndex(r => r.Frame < Frames)]} did not finish {_motion}");
        if (_rows.Any(Due))
        {
            using var image = GetViewport().GetTexture().GetImage();
            image.Convert(Image.Format.Rgb8);
            for (var i = 0; i < _rows.Count; i++)
                if (Due(_rows[i])) Take(image, _rows[i], i);
        }
        if (_rows.Any(r => r.Frame < Frames)) return;
        _rows.Clear();
        var dir = LaunchOptions.UnitShots!;
        System.IO.Directory.CreateDirectory(dir);
        GD.Print($"UNITS: {_motion} {_sheet.SavePng(System.IO.Path.Combine(dir, $"units_{_motion}.png".ToLowerInvariant()))}");
        if (_motion++ != _last) return;
        SetProcess(false);
        GetTree().Quit(0);
    }

    private bool Due(Row row) => row.Frame >= 0 && row.Frame < Frames && _time >= row.Next;

    private double Interval(int row) => _motion switch
    {
        Motion.Fight => Sim.Content.GetUnit(Types[row]).CooldownSeconds / Frames,
        Motion.Death => 0.17,
        _ => 0.055,
    };

    private void Place()
    {
        _sheet = Image.CreateEmpty(Width * Frames, Height * Types.Length, false, Image.Format.Rgb8);
        if (_meadow == default) _meadow = Meadow();
        Sim.State.Units.Clear();
        _root.Units.Forget();
        var (cx, cy) = (_meadow.X + 0.5, _meadow.Y + 0.5);
        _root.CameraRig.JumpTo(new Vector3((float)cx, 0, (float)cy), Zoom);
        for (var i = 0; i < Types.Length; i++)
        {
            // Right and towards the viewer on the screen; the rows lie side by side across the way.
            const double s = 0.7071;
            var side = (i - 2) * 1.45;
            var (dx, dy, x, y) = _motion == Motion.Front ? (s, s, cx + side * s, cy - side * s) : (s, -s, cx + side * s, cy + side * s);
            var row = new Row();
            if (_motion <= Motion.Front)
            {
                row.Unit = Add(Types[i], 1, x - dx * 2.2, y - dy * 2.2, 100);
                Sim.Submit(1, new MoveUnitsCommand([row.Unit], x + dx * 3, y + dy * 3, false));
            }
            else
            {
                var way = Types[i] switch { "musketeer" => 1.6, "cannoneer" => 1.9, _ => 0.95 };
                row.Unit = Add(Types[i], 1, x - dx * way / 2, y - dy * way / 2, _motion == Motion.Death ? 1 : 100000);
                var target = Add("infantry", 2, x + dx * way / 2, y + dy * way / 2, 100000);
                Sim.Submit(1, new AttackUnitCommand([row.Unit], target));
                if (_motion == Motion.Death) Sim.State.Units[target].AttackTargetUnitId = row.Unit;
            }
            var unit = Sim.State.Units[row.Unit];
            row.View = new Vector3((float)unit.X, 0, (float)unit.Y);
            _rows.Add(row);
        }
        _started = _time;
    }

    private int Add(string type, int owner, double x, double y, int health)
    {
        GameSimulation.CreateUnit(Sim.State, Sim.Content.GetUnit(type), owner, x, y, _motion == Motion.Front ? 45 : -45);
        var unit = Sim.State.Units.Values.Last();
        unit.Health = health;
        return unit.Id;
    }

    /// <summary>The most open grass near the town.</summary>
    private TilePos Meadow()
    {
        var home = Sim.State.Buildings.Values.First(b => b.OwnerId == 1).Origin;
        var (best, open) = (home, 0);
        for (var y = home.Y - 40; y < home.Y + 40; y++)
        for (var x = home.X - 40; x < home.X + 40; x++)
        {
            var count = Open(new TilePos(x, y));
            if (count > open) (best, open) = (new TilePos(x, y), count);
        }
        GD.Print($"UNITS: meadow {best}, {open} of 81 tiles open");
        return best;
    }

    private int Open(TilePos middle)
    {
        var count = 0;
        for (var i = 0; i < 81; i++)
        {
            var at = middle.Offset(i % 9 - 4, i / 9 - 4);
            if (Sim.Map.InBounds(at) && Sim.Map.GetTerrain(at.X, at.Y) == TerrainType.Grass && Sim.Grid.BuildingAt(at) == 0
                && !Sim.State.Vegetation.ContainsKey(Sim.Map.Index(at))) count++;
        }
        return count;
    }

    private void Take(Image image, Row row, int index)
    {
        if (_root.Units.GetPosition(row.Unit) is { } now) row.View = now;
        var ground = _root.CameraRig.Heights!.HeightAt(row.View.X, row.View.Z);
        var at = _root.CameraRig.Camera.UnprojectPosition(row.View with { Y = ground + 0.25f }) * image.GetWidth() / GetViewport().GetVisibleRect().Size.X;
        var part = new Rect2I((int)at.X - Width / 2, (int)at.Y - Height * 6 / 10, Width, Height);
        _sheet.BlitRect(image, part, new Vector2I(row.Frame * Width, index * Height));
        row.Next += Interval(index);
        row.Frame++;
    }

    private void Fail(string message)
    {
        GD.PushError($"UNITS: {message}");
        GetTree().Quit(1);
        SetProcess(false);
    }
}

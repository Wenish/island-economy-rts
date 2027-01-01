using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots (<c>--camera=x,y[,zoom[,quarter turns]][;x,y...] --screenshot=&lt;dir&gt;</c>): jumps the camera to each
/// tile, waits for the view to settle, saves <c>cam_x_y.png</c> (plus zoom and turn when a tile is shot several times) and
/// quits. <c>--shot-size</c> sets the window size, <c>--place=&lt;building&gt;</c> shows its placement preview there. Presentation only, no commands.</summary>
public sealed partial class CameraShots : Node
{
    private readonly List<(float X, float Y, float? Zoom, int Turn)> _spots = [];
    private GameRoot _root = null!;
    private int _index = -1;
    private int _side;
    private double _wait;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        foreach (var spot in (LaunchOptions.CameraShots ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = spot.Split(',');
            if (p.Length < 2 || !float.TryParse(p[0], CultureInfo.InvariantCulture, out var x) ||
                !float.TryParse(p[1], CultureInfo.InvariantCulture, out var y)) { GD.PushError($"CAMERA: bad spot '{spot}'"); continue; }
            float? zoom = p.Length > 2 && float.TryParse(p[2], CultureInfo.InvariantCulture, out var z) ? z : null;
            _spots.Add((x, y, zoom, p.Length > 3 && int.TryParse(p[3], out var turn) ? turn & 3 : 0));
        }
        if (LaunchOptions.ShotSize is { } size && DisplayServer.GetName() != "headless")
        {
            GetWindow().Mode = Window.ModeEnum.Windowed;
            GetWindow().Size = size;
        }
        if (LaunchOptions.PlacePreview is { } id) _root.Tool.SelectBuilding(id);
        // Waves and leaves stand still too, so two pictures of the same moment can be compared pixel by pixel.
        if (LaunchOptions.Freeze) ProjectSettings.SetSetting("rendering/limits/time/time_rollover_secs", 0.0001);
        _wait = 1.5;
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0) return;
        if (_index >= 0 && LaunchOptions.ScreenshotPath is { } dir && DisplayServer.GetName() != "headless")
        {
            var (sx, sy, sz, st) = _spots[_index];
            var name = $"cam_{sx.ToString(CultureInfo.InvariantCulture)}_{sy.ToString(CultureInfo.InvariantCulture)}";
            if (_spots.Count(s => s.X == sx && s.Y == sy) > 1) name += $"_{sz?.ToString(CultureInfo.InvariantCulture)}" + (st > 0 ? $"_{st}" : "");
            var path = System.IO.Path.Combine(dir, name + ".png");
            System.IO.Directory.CreateDirectory(dir);
            using var image = GetViewport().GetTexture().GetImage();
            GD.Print($"CAMERA: screenshot {path} ({image.SavePng(path)}), {_root.Residents.People} residents and {_root.Residents.Dogs} dogs, cats at {_root.Cats.Places}");
        }
        _index++;
        if (_index >= _spots.Count)
        {
            GetTree().Quit();
            return;
        }
        var (x, y, zoom, side) = _spots[_index];
        _root.CameraRig.JumpTo(new Vector3(x + 0.5f, 0, y + 0.5f), zoom);
        if (LaunchOptions.PlacePreview is not null) _root.Tool.ForcedHover = new Simulation.Core.TilePos(Mathf.FloorToInt(x), Mathf.FloorToInt(y));
        var turns = side - _side;
        if (turns != 0) _root.CameraRig.Rotate90(turns);
        _side = side;
        _wait = turns != 0 ? 1.5 : 0.5; // the camera swings
    }
}

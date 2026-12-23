using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Dev screenshots (<c>--camera=x,y[,zoom][;x,y...] --screenshot=&lt;dir&gt;</c>): jumps the camera to each
/// tile, waits for the view to settle, saves <c>cam_x_y.png</c> (plus the zoom when a tile is shot several times) and
/// quits. <c>--shot-size</c> sets the window size. Presentation only, no commands.</summary>
public sealed partial class CameraShots : Node
{
    private readonly List<(float X, float Y, float? Zoom)> _spots = [];
    private GameRoot _root = null!;
    private int _index = -1;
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
            _spots.Add((x, y, zoom));
        }
        if (LaunchOptions.ShotSize is { } size && DisplayServer.GetName() != "headless")
        {
            GetWindow().Mode = Window.ModeEnum.Windowed;
            GetWindow().Size = size;
        }
        _wait = 1.5;
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0) return;
        if (_index >= 0 && LaunchOptions.ScreenshotPath is { } dir && DisplayServer.GetName() != "headless")
        {
            var (sx, sy, sz) = _spots[_index];
            var name = $"cam_{sx.ToString(CultureInfo.InvariantCulture)}_{sy.ToString(CultureInfo.InvariantCulture)}";
            if (_spots.Count(s => s.X == sx && s.Y == sy) > 1) name += $"_{sz?.ToString(CultureInfo.InvariantCulture)}";
            var path = System.IO.Path.Combine(dir, name + ".png");
            System.IO.Directory.CreateDirectory(dir);
            using var image = GetViewport().GetTexture().GetImage();
            GD.Print($"CAMERA: screenshot {path} ({image.SavePng(path)})");
        }
        _index++;
        if (_index >= _spots.Count)
        {
            GetTree().Quit();
            return;
        }
        var (x, y, zoom) = _spots[_index];
        _root.CameraRig.JumpTo(new Vector3(x + 0.5f, 0, y + 0.5f), zoom);
        _wait = 0.5;
    }
}

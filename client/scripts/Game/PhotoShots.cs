using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Pictures through the free camera of the photo mode (<c>--photo=x,z,height,yaw,pitch[,lens[,sun[,blur,sharp at]]][;...]</c>, DD-170), saved as
/// <c>photo_1.png</c> and so on into the <c>--screenshot</c> directory. Presentation only, no commands.</summary>
public sealed partial class PhotoShots : Node
{
    private readonly List<(float[] Pose, string? Mood)> _spots = [];
    private GameRoot _root = null!;
    private int _index = -1;
    private double _wait = 1.5;
    private bool _riding, _ready;

    /// <summary>Plays the path once and quits. The printed second says where the ride begins in a recorded video: before it lies the loading
    /// of the match and a moment for shadows and weather to settle.</summary>
    private void Ride(string file)
    {
        var photo = _root.PhotoMode!;
        if (_riding)
        {
            if (photo.Playing) return;
            GD.Print($"PHOTO: path ends at frame {Engine.GetProcessFrames()}");
            GetTree().Quit();
            SetProcess(false);
            return;
        }
        if (!_ready)
        {
            photo.Enter();
            if (!photo.Active || !photo.LoadPath(file, out _))
            {
                GD.PushError($"PHOTO: cannot play {file}: {(photo.Active ? "not a camera path" : "the photo mode does not open")}");
                GetTree().Quit(1);
                SetProcess(false);
                return;
            }
            photo.Show(photo.Path.Stops[0]);
            (_ready, _wait) = (true, 1.0);
            return;
        }
        _riding = true;
        GD.Print($"PHOTO: path starts at frame {Engine.GetProcessFrames()}, {photo.Path.Duration.ToString("0.##", CultureInfo.InvariantCulture)} s");
        photo.Start();
    }

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        foreach (var spot in (LaunchOptions.PhotoShots ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var mood = spot.Split('@');
            var values = mood[0].Split(',').Select(p => float.TryParse(p, CultureInfo.InvariantCulture, out var v) ? v : float.NaN).ToArray();
            if (values.Length < 5 || values.Any(float.IsNaN)) GD.PushError($"PHOTO: bad spot '{spot}'");
            else _spots.Add((values, mood.Length > 1 ? mood[1] : null));
        }
        if (LaunchOptions.PhotoPath is not null) _wait = 1.0;
        if (LaunchOptions.ShotSize is { } size && DisplayServer.GetName() != "headless")
        {
            GetWindow().Mode = Window.ModeEnum.Windowed;
            GetWindow().Size = size;
        }
        if (LaunchOptions.Freeze) ProjectSettings.SetSetting("rendering/limits/time/time_rollover_secs", 0.0001);
    }

    public override void _Process(double delta)
    {
        if ((_wait -= delta) > 0) return;
        if (LaunchOptions.PhotoPath is { } file)
        {
            Ride(file);
            return;
        }
        if (_index >= 0 && LaunchOptions.ScreenshotPath is { } dir && DisplayServer.GetName() != "headless")
        {
            System.IO.Directory.CreateDirectory(dir);
            using var image = GetViewport().GetTexture().GetImage();
            GD.Print($"CAMERA: photo {_index + 1} ({image.SavePng(System.IO.Path.Combine(dir, $"photo_{_index + 1}.png"))}), {Engine.GetFramesPerSecond()} fps, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draws");
        }
        if (++_index >= _spots.Count)
        {
            GetTree().Quit();
            return;
        }
        if (_root.PhotoMode is not { } photo) return;
        photo.Enter();
        if (photo.Camera is not { } camera)
        {
            GD.PushError("PHOTO: the photo mode does not open");
            GetTree().Quit(1);
            return;
        }
        var (v, wanted) = _spots[_index];
        if (wanted is not null && World.Atmosphere.TryParse(wanted, out var hour, out var weather, out var strength))
        {
            _root.Atmosphere.SetTime(hour);
            _root.Atmosphere.SetWeather(weather, strength);
            _root.Atmosphere.Effects.Hold = wanted.EndsWith(",strike", StringComparison.Ordinal);
        }
        camera.Show(new CameraPose(v[0], v[2], v[1], v[3], v[4], 0f, v.Length > 5 ? v[5] : 40f));
        _root.Atmosphere.SunTurn = v.Length > 6 ? v[6] : 0f;
        camera.Focused(v.Length > 8 ? v[8] : camera.FocusDistance, v.Length > 8 ? v[7] : 0f);
        _wait = 0.7;
    }
}

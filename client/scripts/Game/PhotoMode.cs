using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Photo mode (DD-170): F6 or the match menu swaps the strategy camera for a free one with perspective and shows the painted sky.
/// Nothing here sends a command. Time, weather and light are chosen for this view only, and everything is as before when it ends.
/// Added after <see cref="HiddenUi"/>, so it sees input first.</summary>
public sealed partial class PhotoMode : Node
{
    public const string ToggleAction = "photo_mode";

    private readonly GameRoot _game;
    private readonly HiddenUi _hidden;
    private readonly MatchControls _controls;
    private readonly TerrainRenderer _terrain;
    private readonly StringName[] _speedKeys;
    private Atmosphere.Choice _before;
    private bool _heldBefore;

    /// <summary>Folders in the user data: pictures and camera paths.</summary>
    public const string PhotoFolder = "user://photos", PathFolder = "user://camera-paths";

    private PhotoBar? _bar;
    private CanvasLayer? _layer;
    private float _glow = 0.5f;
    private double _playing = -1;
    private string? _pathWeather;
    private bool _developing;

    public Atmosphere Air => _game.Atmosphere;
    public MatchControls Match => _controls;
    public CameraPath Path { get; private set; } = new();
    public bool Playing => _playing >= 0;
    /// <summary>Strength of the glow (0 to 1).</summary>
    public float Glow { get => _glow; set { _glow = value; if (Active) WorldLight.SetGlow(value); } }
    /// <summary>The control panel; H hides it for a clean view.</summary>
    public bool BarVisible { get => _layer?.Visible == true; set { if (_layer is not null) _layer.Visible = value; } }

    public bool Active => Camera is not null;
    public PhotoCamera? Camera { get; private set; }

    public PhotoMode(GameRoot game, HiddenUi hidden, MatchControls controls, TerrainRenderer terrain)
    {
        (_game, _hidden, _controls, _terrain) = (game, hidden, controls, terrain);
        _speedKeys = InputMap.GetActions().Where(a => a.ToString().StartsWith("speed_", StringComparison.Ordinal)).ToArray();
    }

    public void Enter()
    {
        if (Active || _controls.NeedsPlayer) return;
        var rig = _game.CameraRig;
        var (focus, yaw, zoom) = (rig.Focus, rig.YawRadians, rig.Zoom);
        if (!_hidden.EnterPhoto()) return;
        var map = _game.Driver.Sim.Map;
        Camera = new PhotoCamera(rig, new Vector2(map.Width, map.Height));
        AddChild(Camera);
        Camera.Show(PhotoCamera.FirstView(focus, yaw, zoom));
        Camera.MakeCurrent();
        rig.Photo = Camera;
        _terrain.ShowHorizon(true);
        (_before, _heldBefore) = (_game.Atmosphere.Chosen, _controls.Held);
        _game.Atmosphere.Eye = Camera;
        WorldLight.SetGlow(_glow);
        if (LaunchOptions.NoGui) return;
        AddChild(_layer = new CanvasLayer { Name = "PhotoUi", Layer = 3 });
        _layer.AddChild(_bar = new PhotoBar(this));
    }

    public void Exit()
    {
        if (Camera is not { } camera) return;
        Camera = null;
        camera.Look(false);
        _playing = -1;
        _layer?.QueueFree();
        (_layer, _bar) = (null, null);
        WorldLight.SetGlow(0f);
        _game.CameraRig.Photo = null;
        _game.Atmosphere.Chosen = _before;
        _game.Atmosphere.Eye = null;
        _terrain.ShowHorizon(false);
        // An open menu holds the match by itself.
        if (!_controls.MenuOpen) _controls.Held = _heldBefore;
        camera.QueueFree();
        _hidden.Set(false);
    }

    public override void _Process(double delta)
    {
        if (!Active) return;
        if (_hidden.NeedsPlayer) Exit();
        else if (Playing) Play((float)delta);
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed(ToggleAction))
        {
            if (Active) Exit();
            else if (!_controls.MenuOpen && !(Godot.Input.IsMouseButtonPressed(MouseButton.Left) || Godot.Input.IsMouseButtonPressed(MouseButton.Right))) Enter();
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!Active || e is not InputEventKey key) return;
        // Somebody types the name of a path.
        if (GetViewport().GuiGetFocusOwner() is LineEdit edit)
        {
            if (!e.IsActionPressed("cancel")) return;
            edit.ReleaseFocus();
        }
        else if (e.IsActionPressed("cancel"))
        {
            if (Playing) Stop();
            else if (!BarVisible && _layer is not null) BarVisible = true;
            else Exit();
        }
        else if (key is { Keycode: Key.H, Pressed: true, Echo: false }) BarVisible = !BarVisible;
        else if (_speedKeys.Any(a => e.IsAction(a))) return;
        // The camera asks for its keys by itself, every other key belongs to the hidden game.
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active || e is not InputEventMouse) return;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click && Camera!.Blur > 0.01f && _game.CameraRig.TerrainPoint(click.Position) is { } at)
        {
            Camera.Focused(at.DistanceTo(Camera.Position), Camera.Blur);
            _bar?.Refresh();
        }
        else Camera!.Mouse(e);
        GetViewport().SetInputAsHandled();
    }

    // ---------------------------------------------------------------- camera path

    /// <summary>This view as a stop. Time, weather and sun only count if they were chosen by hand.</summary>
    public CameraStop StopHere(float seconds) => new(Camera!.Pose, seconds, Air.ManualTime ? Air.Hour : null,
        Air.ManualWeather?.ToString(), Air.ManualStrength, Air.SunTurn == 0f && Path.Stops.All(s => s.Sun is null) ? null : Air.SunTurn);

    public void Show(CameraStop stop)
    {
        Camera!.Show(stop.Pose);
        if (stop.Hour is { } hour) Air.SetTime(hour);
        if (Enum.TryParse<Weather>(stop.Weather, out var weather)) Air.SetWeather(weather, stop.Strength);
        if (stop.Sun is { } sun) Air.SunTurn = sun;
    }

    /// <summary>Rides along the path from its first stop, without the control panel.</summary>
    public void Start()
    {
        if (Camera is null || Path.Stops.Count == 0) return;
        Show(Path.Stops[0]);
        (_playing, _pathWeather, Camera.Free) = (0, Path.Stops[0].Weather, false);
        BarVisible = false;
    }

    public void Stop()
    {
        _playing = -1;
        if (Camera is not null) Camera.Free = true;
        BarVisible = true;
        _bar?.Refresh();
    }

    private void Play(float delta)
    {
        _playing += delta;
        var now = Path.At((float)_playing);
        Camera!.Show(now.Pose);
        if (now.Hour is { } hour) Air.SetTime(hour);
        if (now.Sun is { } sun) Air.SunTurn = sun;
        if (now.Weather != _pathWeather && Enum.TryParse<Weather>(now.Weather, out var weather)) Air.SetWeather(weather, now.Strength, fade: true);
        _pathWeather = now.Weather;
        if (_playing >= Path.Duration) Stop();
    }

    /// <summary>Names of the saved paths.</summary>
    public static string[] SavedPaths()
    {
        var folder = ProjectSettings.GlobalizePath(PathFolder);
        return System.IO.Directory.Exists(folder)
            ? [.. System.IO.Directory.GetFiles(folder, "*.json").Select(f => System.IO.Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)] : [];
    }

    private static string FileOf(string name) => System.IO.Path.Combine(ProjectSettings.GlobalizePath(PathFolder),
        new string([.. name.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '_')]) + ".json");

    /// <summary>Saves the path and returns the file, or null with the reason.</summary>
    public string? SavePath(string name, out string? problem)
    {
        problem = null;
        var file = FileOf(name);
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            System.IO.File.WriteAllText(file, Path.ToJson());
            return file;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
            return null;
        }
    }

    public bool LoadPath(string nameOrFile, out string? problem)
    {
        try
        {
            var file = nameOrFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? nameOrFile : FileOf(nameOrFile);
            if (CameraPath.FromJson(System.IO.File.ReadAllText(file), out problem) is not { } path) return false;
            Path = path;
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
            return false;
        }
    }

    public void ClearPath() => Path = new CameraPath();

    // ---------------------------------------------------------------- picture

    /// <summary>Saves what the camera sees, without the control panel, and returns the file.</summary>
    public async Task<string?> TakePhoto()
    {
        if (_developing || DisplayServer.GetName() == "headless") return null;
        _developing = true;
        try
        {
            BarVisible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            var folder = ProjectSettings.GlobalizePath(PhotoFolder);
            System.IO.Directory.CreateDirectory(folder);
            var file = System.IO.Path.Combine(folder, $"photo_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
            return image.SavePng(file) == Error.Ok ? file : null;
        }
        finally
        {
            _developing = false;
            BarVisible = true;
        }
    }

    public override void _ExitTree() => WorldLight.SetGlow(0f);
}

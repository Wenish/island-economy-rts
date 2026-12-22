using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.Menu;

public sealed partial class SettingsScreen : MenuScreen
{
    public override string Title => "Settings";

    private static readonly Vector2I[] Resolutions =
    [
        new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1080),
        new(2560, 1440), new(3440, 1440), new(3840, 2160),
    ];

    private static readonly int[] FpsLimits = [30, 60, 120, 144, 0];

    protected override void Build()
    {
        SpinBox Number(string title, double value, double min, double max, double step = 1)
        {
            var field = Spin(min, max, value, step);
            Body.AddChild(Row(title, field));
            return field;
        }
        CheckBox Toggle(string title, bool value)
        {
            var field = new CheckBox { ButtonPressed = value };
            Body.AddChild(Row(title, field));
            return field;
        }
        var name = new LineEdit { Text = AppSettings.PlayerName, MaxLength = 24, PlaceholderText = "Steam name or Player" };
        Body.AddChild(Row("Player name", name));
        var save = Number("Autosave min (0 off)", AppSettings.AutosaveMinutes, 0, 60);
        var audio = Toggle("Sound effects", AppSettings.SfxEnabled);
        Body.AddChild(Section("Display"));
        var mode = Options(["Fullscreen", "Borderless", "Windowed"], (int)AppSettings.WindowMode);
        mode.TooltipText = "Fullscreen takes over the screen exclusively. Borderless fills the screen as a window and switches faster.";
        Body.AddChild(Row("Window mode", mode));
        var monitor = new OptionButton { TooltipText = "Screen the game window is shown on" };
        var screens = DisplayServer.GetName() == "headless" ? 1 : DisplayServer.GetScreenCount();
        monitor.AddItem("Current screen", -1);
        for (var i = 0; i < screens; i++)
        {
            var size = DisplayServer.ScreenGetSize(i);
            monitor.AddItem($"Screen {i + 1} ({size.X} x {size.Y})", i);
        }
        monitor.Selected = Math.Max(0, monitor.GetItemIndex(AppSettings.Monitor));
        var monitorRow = Row("Monitor", monitor);
        monitorRow.Visible = screens > 1;
        Body.AddChild(monitorRow);
        var resolution = new OptionButton { TooltipText = "Window size in Windowed mode" };
        Body.AddChild(Row("Resolution", resolution));
        var sizes = new List<Vector2I>();
        void FillResolutions(Vector2I selected)
        {
            var screen = AppSettings.ScreenSize(monitor.GetSelectedId());
            sizes = Resolutions.Where(r => r.X <= screen.X && r.Y <= screen.Y).ToList();
            if (sizes.Count == 0) sizes.Add(Resolutions[0]);
            if (!sizes.Contains(selected) && selected.X <= screen.X && selected.Y <= screen.Y) sizes.Add(selected);
            resolution.Clear();
            foreach (var r in sizes) resolution.AddItem($"{r.X} x {r.Y}");
            var index = sizes.IndexOf(selected);
            resolution.Selected = index >= 0 ? index : sizes.Count - 1;
            resolution.Disabled = mode.Selected != (int)DisplayWindowMode.Windowed;
        }
        Vector2I SelectedResolution() => sizes[resolution.Selected];
        FillResolutions(AppSettings.WindowSize);
        mode.ItemSelected += _ => resolution.Disabled = mode.Selected != (int)DisplayWindowMode.Windowed;
        monitor.ItemSelected += _ => FillResolutions(SelectedResolution());
        var vsync = Toggle("VSync", AppSettings.VSync);
        vsync.TooltipText = "Syncs frames to the screen refresh rate to avoid tearing";
        var fpsValues = FpsLimits.Contains(AppSettings.MaxFps) ? FpsLimits : [AppSettings.MaxFps, .. FpsLimits];
        var fps = Options(fpsValues.Select(v => v == 0 ? "Unlimited" : $"{v} FPS"), Array.IndexOf(fpsValues, AppSettings.MaxFps));
        Body.AddChild(Row("FPS limit", fps));
        var render = Number("3D render scale", AppSettings.RenderScale * 100, 50, 100, 5);
        render.Suffix = "%";
        render.TooltipText = "Renders the 3D world at a lower resolution for weaker computers. The interface stays sharp.";
        var autoScale = Toggle("UI scale automatic", AppSettings.UiScaleAuto);
        autoScale.TooltipText = "The interface grows with the window height";
        var scale = Number("UI scale", AppSettings.UiScale * 100, 80, 150, 5);
        scale.Suffix = "%";
        scale.Editable = !autoScale.ButtonPressed;
        autoScale.Toggled += on => scale.Editable = !on;
        Body.AddChild(Section("Camera"));
        var edge = Toggle("Edge scrolling", AppSettings.EdgeScroll);
        var pan = Number("Pan speed", AppSettings.CameraPanSpeed, .2, 4, .05);
        var turn = Number("Rotation speed", AppSettings.CameraRotateSpeed, .25, 4, .05);
        var zoom = Number("Zoom speed", AppSettings.CameraZoomSpeed, .25, 4, .05);
        var min = Number("Closest zoom", AppSettings.ZoomMin, 5, 40);
        var max = Number("Farthest zoom", AppSettings.ZoomMax, 10, 140);
        var app = Number("Steam App ID", AppSettings.SteamAppId, 0, uint.MaxValue);
        Body.AddChild(Note("Restart after changing the App ID. Zero uses the Steam launch ID or 480 in debug builds."));
        Footer.AddChild(MenuButton("Apply", () =>
        {
            if (max.Value < min.Value + 5) { ShowStatus("Zoom range must span at least 5 units."); return; }
            AppSettings.PlayerName = name.Text.Trim();
            AppSettings.AutosaveMinutes = (int)save.Value;
            AppSettings.SfxEnabled = audio.ButtonPressed;
            AppSettings.WindowMode = (DisplayWindowMode)mode.Selected;
            AppSettings.Monitor = monitor.GetSelectedId();
            AppSettings.WindowSize = SelectedResolution();
            AppSettings.VSync = vsync.ButtonPressed;
            AppSettings.MaxFps = fpsValues[fps.Selected];
            AppSettings.RenderScale = (float)render.Value / 100f;
            AppSettings.UiScaleAuto = autoScale.ButtonPressed;
            AppSettings.UiScale = (float)scale.Value / 100f;
            AppSettings.EdgeScroll = edge.ButtonPressed;
            AppSettings.CameraPanSpeed = (float)pan.Value;
            AppSettings.CameraRotateSpeed = (float)turn.Value;
            AppSettings.CameraZoomSpeed = (float)zoom.Value;
            AppSettings.ZoomMin = (float)min.Value;
            AppSettings.ZoomMax = (float)max.Value;
            AppSettings.SteamAppId = (uint)app.Value;
            AppSettings.Save();
            AppSettings.Apply(GetTree());
            Back?.Invoke();
        }));
    }
}

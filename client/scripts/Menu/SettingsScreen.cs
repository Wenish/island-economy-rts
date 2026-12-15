using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.Menu;

public sealed partial class SettingsScreen : MenuScreen
{
    public override string Title => "Settings";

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
        var full = Toggle("Fullscreen", AppSettings.Fullscreen);
        var scale = Number("UI scale", AppSettings.UiScale, .75, 1.25, .05);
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
            AppSettings.Fullscreen = full.ButtonPressed;
            AppSettings.UiScale = (float)scale.Value;
            AppSettings.EdgeScroll = edge.ButtonPressed;
            AppSettings.CameraPanSpeed = (float)pan.Value;
            AppSettings.CameraRotateSpeed = (float)turn.Value;
            AppSettings.CameraZoomSpeed = (float)zoom.Value;
            AppSettings.ZoomMin = (float)min.Value;
            AppSettings.ZoomMax = (float)max.Value;
            AppSettings.SteamAppId = (uint)app.Value;
            AppSettings.Save();
            Back?.Invoke();
        }));
    }
}

using Godot;
using IslandEconomyRTS.Client.Game;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Control panel of the photo mode (DD-170): mood, light, lens and camera path. H hides it. Everything here changes only this view,
/// never the match.</summary>
public sealed partial class PhotoBar : Control
{
    private const int Wide = 330;

    /// <summary>The moods of <see cref="Atmosphere.Presets"/>; clear nights begin while most windows are still lit.</summary>
    private static readonly Atmosphere.Preset[] Moods =
        [.. Atmosphere.Presets.Select(p => p.Hour == 23f ? p with { Hour = 21.7f } : p)];

    private readonly PhotoMode _photo;
    private readonly List<(HSlider Slider, KitLabel Value, Func<float> Read, Func<float, string> Text)> _sliders = [];
    private readonly List<(KitButton Chip, Func<bool> On)> _chips = [];
    private readonly KitLabel _stopText = Ui.Text("", TextStyle.Body), _message = Ui.Paragraph("");
    private readonly LineEdit _name = Ui.Input("", "Name of the path", 40);
    private readonly Dropdown _saved = new(Array.Empty<DropdownItem>(), -1);
    private Control _pathRow = null!, _blurRow = null!;
    private int _stop;
    private float _seconds = 6f;

    public PhotoBar(PhotoMode photo) => _photo = photo;

    private PhotoCamera Camera => _photo.Camera!;
    private CameraPath Path => _photo.Path;

    public override void _Ready()
    {
        Theme = UiTheme.Get();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var col = Ui.VBox(10);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(Ui.Pad(col, 0, 0, 10, 0));
        var head = Ui.HBox(8, Ui.Text("Photo mode", TextStyle.WindowTitle), Ui.Spacer(), Ui.Btn("Done", ButtonKind.Secondary, _photo.Exit, "F6", size: ButtonSize.Compact));
        var keys = Ui.Paragraph("W A S D fly, Q E down and up, hold the right mouse button to look around, wheel changes the speed, Shift is faster, + and \u2212 zoom, H hides this panel.");
        var panel = Ui.Panel(UiTheme.SurfacePanel, Ui.VBox(12, head, scroll));
        AddChild(panel);
        panel.AddThemeStyleboxOverride("panel", UiStyles.Popup(16, 14));
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        (panel.OffsetLeft, panel.OffsetRight, panel.OffsetTop, panel.OffsetBottom) = (-Wide - 16, -16, 16, -16);

        col.AddChild(keys);
        col.AddChild(Ui.Overline("Mood"));
        col.AddChild(Chips(Moods.Select(m => (m.Name, (Action)(() => _photo.Air.Show(m)),
            (Func<bool>)(() => _photo.Air.ManualTime && _photo.Air.ManualWeather == m.Weather && Mathf.Abs(_photo.Air.Hour - m.Hour) < 0.06f)))
            .Append(("As in the match", _photo.Air.Automatic, () => !_photo.Air.ManualTime && _photo.Air.ManualWeather is null))));
        Slider(col, "Hour", 0, 24, 0.05, () => _photo.Air.Hour, v => _photo.Air.SetTime(Mathf.Min(v, 23.99f)), v => $"{(int)v:00}:{(int)(v % 1 * 60):00}");
        col.AddChild(Chips(Enum.GetValues<Weather>().Select(w => (w.ToString(), (Action)(() => _photo.Air.SetWeather(w, _photo.Air.ManualWeather is null ? 1f : _photo.Air.ManualStrength)),
            (Func<bool>)(() => _photo.Air.Weather == w))).Append(("Lightning", _photo.Air.Strike, () => false))));
        Slider(col, "Weather strength", 0, 1, 0.05, () => _photo.Air.Strength, v => _photo.Air.SetWeather(_photo.Air.ManualWeather ?? _photo.Air.Weather, v), Percent);
        Slider(col, "Turn the sun", -180, 180, 1, () => _photo.Air.SunTurn, v => _photo.Air.SunTurn = v, Degrees);

        col.AddChild(Ui.Overline("Camera"));
        Slider(col, "Zoom", CameraPath.MinLens, CameraPath.MaxLens, 1, () => Camera.Lens, v => Camera.Lens = v, Degrees);
        Slider(col, "Tilt", -45, 45, 0.5, () => Camera.Roll, v => Camera.Roll = v, Degrees);
        Slider(col, "Speed", PhotoCamera.MinSpeed, PhotoCamera.MaxSpeed, 0.5, () => Camera.Speed, v => Camera.Speed = v, v => $"{v:0.#}");
        Slider(col, "Glide", 0, 2, 0.05, () => Camera.Glide, v => Camera.Glide = v, v => $"{v:0.0#} s");
        Slider(col, "Glow", 0, 1, 0.05, () => _photo.Glow, v => _photo.Glow = v, Percent);
        Slider(col, "Blur of near and far", 0, 1, 0.05, () => Camera.Blur, v => { Camera.Focused(Camera.FocusDistance, v); Refresh(); }, Percent);
        _blurRow = Slider(col, "Sharp at (or click)", 2, 200, 0.5, () => Camera.FocusDistance, v => Camera.Focused(v, Camera.Blur), v => $"{v:0} tiles");
        if (_photo.Match.CanHold) col.AddChild(Ui.ToggleRow("Hold the match", _photo.Match.Held, on => _photo.Match.Held = on));
        col.AddChild(Ui.Btn("Save picture", ButtonKind.Primary, SavePicture));

        col.AddChild(Ui.Overline("Camera path"));
        col.AddChild(Ui.HBox(6, Ui.Btn("Add stop", ButtonKind.Secondary, Add, icon: "plus", size: ButtonSize.Compact),
            Ui.Btn("Play", ButtonKind.Secondary, _photo.Start, icon: "play", size: ButtonSize.Compact),
            Ui.Btn("New", ButtonKind.Ghost, Clear, size: ButtonSize.Compact)));
        _pathRow = Ui.VBox(6, Ui.HBox(6, Ui.Btn("<", ButtonKind.Secondary, () => Select(_stop - 1), size: ButtonSize.Compact), _stopText,
            Ui.Btn(">", ButtonKind.Secondary, () => Select(_stop + 1), size: ButtonSize.Compact)),
            Ui.HBox(6, Ui.Btn("Replace", ButtonKind.Secondary, Replace, size: ButtonSize.Compact), Ui.Btn("Remove", ButtonKind.Secondary, Remove, size: ButtonSize.Compact)));
        _stopText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _stopText.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(_pathRow);
        Slider(col, "Seconds to this stop", CameraPath.MinSeconds, 60, 0.5, () => Path.Stops.Count > 0 && _stop > 0 ? Path.Stops[_stop].Seconds : _seconds, SetSeconds, v => $"{v:0.#} s");
        col.AddChild(Ui.HBox(6, _name, Ui.Btn("Save", ButtonKind.Secondary, Save, size: ButtonSize.Compact)));
        col.AddChild(_saved);
        _saved.ItemSelected += i => Load(_saved.Items[i].Text);
        col.AddChild(_message);

        // No focus: the keys belong to the camera.
        foreach (var node in FindChildren("*", "Control", true, false))
            if (node is Button or Godot.Slider) ((Control)node).FocusMode = FocusModeEnum.None;
        ListSaved();
        Refresh();
    }

    private static string Percent(float v) => $"{v * 100:0} %";
    private static string Degrees(float v) => $"{v:0}\u00b0";

    private HFlowContainer Chips(IEnumerable<(string Text, Action Run, Func<bool> On)> chips)
    {
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        foreach (var (text, run, on) in chips)
        {
            var chip = Ui.Chip(text);
            chip.Pressed += run;
            _chips.Add((chip, on));
            flow.AddChild(chip);
        }
        return flow;
    }

    private Control Slider(Control parent, string label, double min, double max, double step, Func<float> read, Action<float> set, Func<float, string> text)
    {
        var slider = Ui.Slider(min, max, Mathf.Clamp(read(), min, max), step);
        var value = Ui.Text("", TextStyle.Small, UiTokens.Text2);
        slider.ValueChanged += v => set((float)v);
        _sliders.Add((slider, value, read, text));
        var box = Ui.VBox(0, Ui.HBox(6, Ui.Text(label, TextStyle.Small, UiTokens.Text2), Ui.Spacer(), value), slider);
        parent.AddChild(box);
        return box;
    }

    /// <summary>Keys, wheel and a running day change the values as well.</summary>
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _photo.Camera is null) return;
        foreach (var (slider, value, read, text) in _sliders)
        {
            var now = read();
            slider.SetValueNoSignal(now);
            var shown = text(now);
            if (value.Text != shown) value.Text = shown;
        }
        foreach (var (chip, on) in _chips)
            if (chip.ButtonPressed != on()) chip.SetPressedNoSignal(!chip.ButtonPressed);
    }

    public void Refresh()
    {
        if (_photo.Camera is null) return;
        _blurRow.Visible = Camera.Blur > 0.01f;
        var count = Path.Stops.Count;
        _stop = Mathf.Clamp(_stop, 0, Mathf.Max(0, count - 1));
        _pathRow.Visible = count > 0;
        _stopText.Text = count == 0 ? "" : $"Stop {_stop + 1} of {count}, at {Path.TimeOf(_stop):0.#} s";
    }

    private void Say(string text) => _message.Text = text;

    private void Select(int stop)
    {
        if (stop < 0 || stop >= Path.Stops.Count) return;
        _stop = stop;
        _photo.Show(Path.Stops[stop]);
        Refresh();
    }

    private void Add()
    {
        if (Path.Stops.Count >= CameraPath.MaxStops) return;
        // Behind the stop on show.
        _stop = Path.Stops.Count == 0 ? 0 : _stop + 1;
        Path.Stops.Insert(_stop, _photo.StopHere(_seconds));
        Say(Path.Stops.Count == 1 ? "Fly on and add the next stop." : "");
        Refresh();
    }

    private void Replace()
    {
        if (Path.Stops.Count > 0) Path.Stops[_stop] = _photo.StopHere(Path.Stops[_stop].Seconds);
    }

    private void Remove()
    {
        if (Path.Stops.Count > 0) Path.Stops.RemoveAt(_stop);
        Refresh();
    }

    private void Clear()
    {
        _photo.ClearPath();
        (_stop, _name.Text) = (0, "");
        Say("");
        Refresh();
    }

    private void SetSeconds(float seconds)
    {
        if (Path.Stops.Count > 0 && _stop > 0) Path.Stops[_stop] = Path.Stops[_stop] with { Seconds = seconds };
        else _seconds = seconds;
        Refresh();
    }

    private void Save()
    {
        if (Path.Stops.Count == 0 || _name.Text.Trim().Length == 0)
        {
            Say(Path.Stops.Count == 0 ? "Add a stop first." : "Give the path a name first.");
            return;
        }
        Say(_photo.SavePath(_name.Text, out var problem) is { } file ? $"Saved: {file}" : $"Not saved: {problem}");
        _name.ReleaseFocus();
        ListSaved();
    }

    private void Load(string name)
    {
        if (!_photo.LoadPath(name, out var problem))
        {
            Say($"Cannot load this path: {problem}");
            return;
        }
        (_name.Text, _stop) = (name, 0);
        Say("");
        Select(0);
    }

    private void ListSaved()
    {
        var names = PhotoMode.SavedPaths();
        _saved.SetItems(names.Select(n => new DropdownItem(n)), Array.IndexOf(names, _name.Text.Trim()));
        _saved.Visible = names.Length > 0;
    }

    private async void SavePicture()
    {
        var file = await _photo.TakePhoto();
        if (IsInsideTree()) Say(file is null ? "The picture could not be saved." : $"Saved: {file}");
    }
}

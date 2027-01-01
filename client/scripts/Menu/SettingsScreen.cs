using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Settings (frame 12): category list on the left (Gameplay, Display, Graphics, Audio, Camera, Controls, Advanced) with
/// the number of changed settings, the settings of one category on the right. Every change is a draft: dots mark
/// changed rows, the footer counts them, Apply (primary) is only enabled with changes, Reset puts the category back to
/// its defaults. Back with unsaved changes asks Apply or Discard. Category list and footer stay, the settings panel
/// scrolls. Steam App ID lives under Advanced.</summary>
public sealed partial class SettingsScreen : MenuScreen
{
    private enum Category { Gameplay, Display, Graphics, Audio, Camera, Controls, Advanced }

    private static readonly string[] CategoryNames = { "Gameplay", "Display", "Graphics", "Audio", "Camera", "Controls", "Advanced" };

    private sealed record Values(
        string PlayerName, int Autosave, bool Guide, bool PirateZones, bool Grid,
        DisplayWindowMode Mode, int Monitor, Vector2I Size, bool UiAuto, float UiScale, WideScreenLayout Wide,
        GraphicsOptions Graphics, bool DayNight, bool Weather, bool VSync, int MaxFps,
        AudioVolumes Audio,
        bool Edge, float Pan, float Rotate, float ZoomSpeed, float ZoomMin, float ZoomMax,
        uint AppId)
    {
        public static Values Current() => new(
            AppSettings.PlayerName, AppSettings.AutosaveMinutes, AppSettings.OfferGuide, AppSettings.ShowPirateZones, AppSettings.AlwaysShowGrid,
            AppSettings.WindowMode, AppSettings.Monitor, AppSettings.WindowSize, AppSettings.UiScaleAuto, AppSettings.UiScale, AppSettings.WideLayout,
            GraphicsSettings.Options, AppSettings.DayNightCycle, AppSettings.WeatherEffects, AppSettings.VSync, AppSettings.MaxFps,
            AppSettings.Audio,
            AppSettings.EdgeScroll, AppSettings.CameraPanSpeed, AppSettings.CameraRotateSpeed, AppSettings.CameraZoomSpeed, AppSettings.ZoomMin, AppSettings.ZoomMax,
            AppSettings.SteamAppId);

        public static Values Defaults { get; } = new(
            "", 5, true, true, false,
            DisplayWindowMode.Windowed, -1, new Vector2I(1600, 900), true, 1f, WideScreenLayout.Edges,
            GraphicsOptions.Of(GraphicsSettings.Recommended()), true, true, true, GraphicsSettings.DefaultMaxFps,
            AudioVolumes.Default,
            true, 1.1f, 1f, 1f, 7f, 85f,
            0);

        public void Write()
        {
            AppSettings.PlayerName = PlayerName.Trim();
            AppSettings.AutosaveMinutes = Autosave;
            AppSettings.OfferGuide = Guide;
            AppSettings.ShowPirateZones = PirateZones;
            AppSettings.AlwaysShowGrid = Grid;
            AppSettings.WindowMode = Mode;
            AppSettings.Monitor = Monitor;
            AppSettings.WindowSize = Size;
            AppSettings.UiScaleAuto = UiAuto;
            AppSettings.UiScale = UiScale;
            AppSettings.WideLayout = Wide;
            AppSettings.VSync = VSync;
            AppSettings.MaxFps = MaxFps;
            GraphicsSettings.Options = Graphics;
            AppSettings.DayNightCycle = DayNight;
            AppSettings.WeatherEffects = Weather;
            AppSettings.Audio = Audio;
            AppSettings.EdgeScroll = Edge;
            AppSettings.CameraPanSpeed = Pan;
            AppSettings.CameraRotateSpeed = Rotate;
            AppSettings.CameraZoomSpeed = ZoomSpeed;
            AppSettings.ZoomMin = ZoomMin;
            AppSettings.ZoomMax = ZoomMax;
            AppSettings.SteamAppId = AppId;
        }
    }

    /// <summary>One setting: its category, the rows showing it and how to read it from the values.</summary>
    private sealed record Field(Category Category, string Row, Func<Values, object> Get);

    private static readonly Field[] Fields =
    {
        new(Category.Gameplay, "name", v => v.PlayerName.Trim()),
        new(Category.Gameplay, "autosave", v => v.Autosave),
        new(Category.Gameplay, "guide", v => v.Guide),
        new(Category.Gameplay, "pirates", v => v.PirateZones),
        new(Category.Gameplay, "grid", v => v.Grid),
        new(Category.Display, "mode", v => v.Mode),
        new(Category.Display, "monitor", v => v.Monitor),
        new(Category.Display, "resolution", v => v.Size),
        new(Category.Display, "uiscale", v => v.UiAuto),
        new(Category.Display, "uiscale", v => Mathf.Snapped(v.UiScale, 0.01f)),
        new(Category.Display, "wide", v => v.Wide),
        new(Category.Graphics, "lines", v => v.Graphics.MaxLines),
        new(Category.Graphics, "aa", v => v.Graphics.AntiAliasing),
        new(Category.Graphics, "shadows", v => v.Graphics.Shadows),
        new(Category.Graphics, "occlusion", v => v.Graphics.Occlusion),
        new(Category.Graphics, "detail", v => v.Graphics.Detail),
        new(Category.Graphics, "vegetation", v => v.Graphics.Vegetation),
        new(Category.Graphics, "effects", v => v.Graphics.Effects),
        new(Category.Graphics, "daynight", v => v.DayNight),
        new(Category.Graphics, "weather", v => v.Weather),
        new(Category.Graphics, "vsync", v => v.VSync),
        new(Category.Graphics, "fps", v => v.MaxFps),
        new(Category.Audio, "master", v => Mathf.Snapped(v.Audio.Master, 0.01f)),
        new(Category.Audio, "music", v => Mathf.Snapped(v.Audio.Music, 0.01f)),
        new(Category.Audio, "ambience", v => Mathf.Snapped(v.Audio.Ambience, 0.01f)),
        new(Category.Audio, "sfx", v => Mathf.Snapped(v.Audio.Effects, 0.01f)),
        new(Category.Audio, "interface", v => Mathf.Snapped(v.Audio.Interface, 0.01f)),
        new(Category.Audio, "background", v => v.Audio.MuteInBackground),
        new(Category.Camera, "edge", v => v.Edge),
        new(Category.Camera, "pan", v => Mathf.Snapped(v.Pan, 0.01f)),
        new(Category.Camera, "rotate", v => Mathf.Snapped(v.Rotate, 0.01f)),
        new(Category.Camera, "zoomspeed", v => Mathf.Snapped(v.ZoomSpeed, 0.01f)),
        new(Category.Camera, "zoommin", v => Mathf.Snapped(v.ZoomMin, 0.01f)),
        new(Category.Camera, "zoommax", v => Mathf.Snapped(v.ZoomMax, 0.01f)),
        new(Category.Advanced, "appid", v => v.AppId),
    };

    private static readonly Vector2I[] Resolutions =
    [
        new(1280, 720), new(1366, 768), new(1600, 900), new(1920, 1080), new(2560, 1080),
        new(2560, 1440), new(3440, 1440), new(3840, 2160),
    ];

    private static readonly int[] FpsLimits = [30, 60, 120, 144, 0];
    private static readonly int[] AutosaveSteps = [0, 2, 5, 10, 15, 30];

    private Values _saved = Values.Current();
    private Values _draft = Values.Current();
    private Category _category;
    private readonly List<(Category Category, Button Button, KitLabel Count)> _nav = new();
    private readonly Dictionary<string, Control> _dots = new();
    private KitLabel _panelTitle = null!;
    private ScrollRegion _rows = null!;
    private KitButton _reset = null!;

    public override string Title => "Settings";

    /// <summary>Opens on <paramref name="category"/> (dev screenshots use Display).</summary>
    public SettingsScreen() : this(1) { }

    private SettingsScreen(int category) => _category = (Category)category;

    /// <summary>Opens on the Graphics category (hint about a low frame rate, dev screenshots).</summary>
    public static SettingsScreen OnGraphics() => new((int)Category.Graphics);

    /// <summary>Opens on the Controls category (match menu "Controls and hotkeys").</summary>
    public static SettingsScreen OnControls() => new((int)Category.Controls);

    protected override void Build()
    {
        Body.AddThemeConstantOverride("separation", 0);
        Body.AddChild(Ui.Gap(0, 24));
        var page = Ui.HBox(UiTokens.S32);
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        var nav = Ui.VBox(UiTokens.S4);
        nav.CustomMinimumSize = new Vector2(260, 0);
        for (var i = 0; i < CategoryNames.Length; i++)
        {
            var c = (Category)i;
            var b = new Button { FocusMode = FocusModeEnum.All, CustomMinimumSize = new Vector2(260, 44), MouseDefaultCursorShape = CursorShape.PointingHand, ToggleMode = true };
            var row = Ui.HBox(UiTokens.S8);
            row.MouseFilter = MouseFilterEnum.Ignore;
            row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            row.OffsetLeft = 16; row.OffsetRight = -16;
            var label = Ui.Text(CategoryNames[i], TextStyle.Control, UiTokens.Text2);
            label.AddThemeFontSizeOverride("font_size", 16);
            label.MouseFilter = MouseFilterEnum.Ignore;
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            var count = Ui.Text("", TextStyle.Pill, UiTokens.Warning);
            count.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(count);
            b.AddChild(row);
            b.Pressed += () => SelectCategory(c);
            b.SetMeta("label", label);
            nav.AddChild(b);
            _nav.Add((c, b, count));
        }
        page.AddChild(nav);

        var col = Ui.VBox(0);
        _panelTitle = Ui.Text("", TextStyle.PanelTitle);
        col.AddChild(Ui.Pad(_panelTitle, 24, 18, 24, 20));
        _rows = new ScrollRegion(UiTokens.S24);
        col.AddChild(Ui.Pad(_rows, 20, 0, 24, 24));
        col.GetChild<Control>(1).SizeFlagsVertical = SizeFlags.ExpandFill;
        var panel = DetailsPanel(col, 0);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        page.AddChild(panel);
        Body.AddChild(page);

        _reset = AddFooterButton("Reset", ResetCategory);
        SetPrimary("Apply", Apply);
        SelectCategory(_category);
    }

    /// <summary>Dev screenshots: two changed display settings so the dots, the counts and Apply show.</summary>
    internal void DemoChanges()
    {
        _draft = _draft with { Mode = _saved.Mode == DisplayWindowMode.Borderless ? DisplayWindowMode.Windowed : DisplayWindowMode.Borderless, MaxFps = _saved.MaxFps == 144 ? 60 : 144 };
        BuildRows();
        RefreshDirty();
    }

    // ---- Navigation and dirty state -------------------------------------------------------------------

    private void SelectCategory(Category c)
    {
        _category = c;
        foreach (var (cat, b, _) in _nav)
        {
            var on = cat == c;
            b.SetPressedNoSignal(on);
            var r = UiTokens.RadiusInput;
            var selected = UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, r);
            b.AddThemeStyleboxOverride("normal", on ? selected : UiStyles.Empty());
            b.AddThemeStyleboxOverride("hover", on ? selected : UiStyles.Box(new Color(UiTokens.Raised, 0.5f), null, 0, r));
            b.AddThemeStyleboxOverride("pressed", selected);
            b.AddThemeStyleboxOverride("hover_pressed", selected);
            b.AddThemeStyleboxOverride("focus", UiStyles.FocusRing(r));
            if (b.GetMeta("label").As<KitLabel>() is { } l) Ui.Tint(l, on ? UiTokens.Text : UiTokens.Text2);
        }
        _panelTitle.Text = CategoryNames[(int)c];
        _reset.Text = c == Category.Controls ? "Reset" : $"Reset {CategoryNames[(int)c].ToLowerInvariant()}";
        BuildRows();
        RefreshDirty();
    }

    private static bool Same(object a, object b) => a.Equals(b);

    private int DirtyCount(Category? c = null) =>
        Fields.Where(f => c is null || f.Category == c).Select(f => f.Row).Distinct()
            .Count(row => Fields.Where(f => f.Row == row).Any(f => !Same(f.Get(_saved), f.Get(_draft))));

    private bool RowDirty(string row) => Fields.Where(f => f.Row == row).Any(f => !Same(f.Get(_saved), f.Get(_draft)));

    private void RefreshDirty()
    {
        foreach (var (cat, _, count) in _nav)
        {
            var n = DirtyCount(cat);
            count.Text = n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "";
        }
        foreach (var (row, dot) in _dots) dot.Modulate = RowDirty(row) ? Colors.White : Colors.Transparent;
        var total = DirtyCount();
        var error = ValidationError();
        SetFooterNote(error ?? (total == 0 ? "" : total == 1 ? "1 unsaved change" : $"{total} unsaved changes"), error is null ? UiTokens.Warning : UiTokens.DangerLabel);
        UpdatePrimary("Apply", Apply, total == 0 ? "No changes to apply." : error);
        var atDefaults = Reset(_draft, _category) == _draft;
        _reset.DisabledReason = _category == Category.Controls ? "Keys cannot be changed yet." : atDefaults ? "Already at the default values." : null;
    }

    private string? ValidationError() =>
        _draft.ZoomMax < _draft.ZoomMin + 5 ? "Farthest zoom must be at least 5 more than the closest zoom." : null;

    private void Set(Values v)
    {
        if (v.Audio != _draft.Audio) AudioManager.Instance?.ApplyVolumes(v.Audio);
        _draft = v;
        RefreshDirty();
    }

    /// <summary>Volumes are heard while they are drafted. Leaving brings back the saved ones.</summary>
    public override void _ExitTree()
    {
        base._ExitTree();
        AudioManager.Instance?.ApplyVolumes(AppSettings.Audio);
    }

    // ---- Apply, reset, leave --------------------------------------------------------------------------

    private void Apply()
    {
        if (ValidationError() is not null || DirtyCount() == 0) return;
        _draft.Write();
        AppSettings.Save();
        AppSettings.Apply(GetTree());
        _saved = Values.Current();
        _draft = _saved;
        BuildRows();
        RefreshDirty();
    }

    private void ResetCategory()
    {
        _draft = Reset(_draft, _category);
        AudioManager.Instance?.ApplyVolumes(_draft.Audio);
        BuildRows();
        RefreshDirty();
    }

    private static Values Reset(Values v, Category c)
    {
        var d = Values.Defaults;
        return c switch
        {
            Category.Gameplay => v with { PlayerName = d.PlayerName, Autosave = d.Autosave, Guide = d.Guide, PirateZones = d.PirateZones, Grid = d.Grid },
            Category.Display => v with
            {
                Mode = d.Mode, Monitor = d.Monitor, Size = d.Size, UiAuto = d.UiAuto, UiScale = d.UiScale, Wide = d.Wide,
            },
            Category.Graphics => v with { Graphics = d.Graphics, VSync = d.VSync, MaxFps = d.MaxFps },
            Category.Audio => v with { Audio = d.Audio },
            Category.Camera => v with { Edge = d.Edge, Pan = d.Pan, Rotate = d.Rotate, ZoomSpeed = d.ZoomSpeed, ZoomMin = d.ZoomMin, ZoomMax = d.ZoomMax },
            Category.Advanced => v with { AppId = d.AppId },
            _ => v,
        };
    }

    protected override bool InterceptBack(Action leave)
    {
        var n = DirtyCount();
        if (n == 0) return false;
        var dialog = new ModalDialog("Apply your changes?", 560);
        dialog.Body.AddChild(Ui.Paragraph(
            $"You changed {(n == 1 ? "1 setting" : $"{n} settings")}. Apply {(n == 1 ? "it" : "them")} or discard {(n == 1 ? "it" : "them")} before you leave.",
            TextStyle.BodyMenu, UiTokens.Text2));
        dialog.SetCancel("Keep editing");
        dialog.AddSecondary("Discard", () =>
        {
            dialog.Close();
            _draft = _saved;
            leave();
        });
        var error = ValidationError();
        dialog.SetPrimary("Apply", () =>
        {
            dialog.Close();
            Apply();
            leave();
        }, error);
        dialog.Open();
        return true;
    }

    // ---- Rows -----------------------------------------------------------------------------------------

    private void BuildRows()
    {
        _rows.Clear();
        _dots.Clear();
        var v = _draft;
        switch (_category)
        {
            case Category.Gameplay:
                var name = Ui.Input(v.PlayerName, "Your Steam name or Player", 24);
                name.TextChanged += t => Set(_draft with { PlayerName = t });
                AddRow("name", "Player name", "Shown to other players in lobbies and matches.", name);
                var steps = AutosaveSteps.Contains(v.Autosave) ? AutosaveSteps : [.. AutosaveSteps, v.Autosave];
                var autosave = new Dropdown(steps.Select(m => m == 0 ? "Off" : $"Every {m} min"), Array.IndexOf(steps, v.Autosave));
                autosave.ItemSelected += i => Set(_draft with { Autosave = steps[i] });
                AddRow("autosave", "Autosave", "The game keeps the last 3 autosaves. Only the host saves in multiplayer.", autosave);
                AddRow("guide", "Offer the beginner guide", "Asks at the start of a new match whether you want the step by step guide.",
                    Toggle(v.Guide, on => Set(_draft with { Guide = on })));
                AddRow("pirates", "Show pirate waters", "Pirate zones and nests on the minimap and in the world.",
                    Toggle(v.PirateZones, on => Set(_draft with { PirateZones = on })));
                AddRow("grid", "Always show the tile grid", "When off, the grid on the ground appears only while you build.",
                    Toggle(v.Grid, on => Set(_draft with { Grid = on })));
                break;
            case Category.Display:
                BuildDisplayRows(v);
                break;
            case Category.Graphics:
                BuildGraphicsRows(v);
                break;
            case Category.Audio:
                BuildAudioRows(v.Audio);
                break;
            case Category.Camera:
                AddRow("edge", "Edge scrolling", "Moves the map when the mouse touches the screen edge.", Toggle(v.Edge, on => Set(_draft with { Edge = on })));
                AddRow("pan", "Pan speed", null, SliderRow(0.2, 4, 0.05, v.Pan, x => $"{x:0.00}x", x => Set(_draft with { Pan = (float)x })));
                AddRow("rotate", "Rotation speed", null, SliderRow(0.25, 4, 0.05, v.Rotate, x => $"{x:0.00}x", x => Set(_draft with { Rotate = (float)x })));
                AddRow("zoomspeed", "Zoom speed", null, SliderRow(0.25, 4, 0.05, v.ZoomSpeed, x => $"{x:0.00}x", x => Set(_draft with { ZoomSpeed = (float)x })));
                AddRow("zoommin", "Closest zoom", "How near the camera may come to the ground.", SliderRow(5, 40, 1, v.ZoomMin, x => $"{x:0}", x => Set(_draft with { ZoomMin = (float)x })));
                AddRow("zoommax", "Farthest zoom", "At least 5 more than the closest zoom.", SliderRow(10, 140, 1, v.ZoomMax, x => $"{x:0}", x => Set(_draft with { ZoomMax = (float)x })));
                break;
            case Category.Controls:
                BuildControls();
                break;
            case Category.Advanced:
                var app = Ui.Input(v.AppId == 0 ? "" : v.AppId.ToString(CultureInfo.InvariantCulture), "0 (default)", 10);
                app.TextChanged += t =>
                {
                    var ok = t.Trim().Length == 0 || uint.TryParse(t.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _);
                    Ui.SetError(app, !ok);
                    if (ok) Set(_draft with { AppId = t.Trim().Length == 0 ? 0 : uint.Parse(t.Trim(), CultureInfo.InvariantCulture) });
                };
                AddRow("appid", "Steam App ID", "Takes effect after a restart. 0 uses the Steam launch ID, or 480 in debug builds.", app);
                var folder = Ui.Btn("Show save folder", ButtonKind.Secondary, () =>
                {
                    System.IO.Directory.CreateDirectory(SaveManager.Directory);
                    OS.ShellOpen(SaveManager.Directory);
                });
                folder.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                AddRow("", "Save folder", SaveManager.Directory, folder);
                break;
        }
    }

    private void BuildAudioRows(AudioVolumes a)
    {
        void Volume(string id, string name, string hint, float value, Func<AudioVolumes, float, AudioVolumes> with, SoundId? sample)
        {
            var row = SliderRow(0, 100, 5, Math.Round(value * 20) * 5, x => x <= 0 ? "Off" : $"{x:0} %",
                x => Set(_draft with { Audio = with(_draft.Audio, (float)x / 100f) }));
            if (sample is { } sound && row.GetChild(0) is Slider slider)
            {
                ControlSounds.Silence(slider);
                slider.DragEnded += changed => { if (changed) SoundFx.Play(sound); };
            }
            AddRow(id, name, hint, row);
        }
        Volume("master", "Master volume", "All sound of the game.", a.Master, (x, y) => x with { Master = y }, null);
        Volume("music", "Music", "Calm pieces in the menu and during play.", a.Music, (x, y) => x with { Music = y }, null);
        Volume("ambience", "Ambience", "Sea, wind, birds, gulls, the town and the weather.", a.Ambience, (x, y) => x with { Ambience = y }, null);
        Volume("sfx", "Effects", "Workshops, animals, ships and battles.", a.Effects, (x, y) => x with { Effects = y }, SoundId.Chop);
        Volume("interface", "Interface", "Buttons, orders and alerts.", a.Interface, (x, y) => x with { Interface = y }, null);
        AddRow("background", "Mute in background", "Silences the game while another window is in front.",
            Toggle(a.MuteInBackground, on => Set(_draft with { Audio = _draft.Audio with { MuteInBackground = on } })));
    }

    private void BuildDisplayRows(Values v)
    {
        var mode = new SegmentedControl(new[] { "Fullscreen", "Borderless", "Windowed" }, (int)v.Mode);
        mode.SelectionChanged += i => { Set(_draft with { Mode = (DisplayWindowMode)i }); BuildRows(); };
        AddRow("mode", "Window mode", null, mode, new TooltipSpec("Window mode",
            "Fullscreen takes the screen over completely. Borderless fills the screen as a window and switches faster to other programs.",
            "Windowed uses the resolution below."));

        var screens = DisplayServer.GetName() == "headless" ? 1 : DisplayServer.GetScreenCount();
        if (screens > 1)
        {
            var items = new List<string> { "Current screen" };
            for (var i = 0; i < screens; i++)
            {
                var s = DisplayServer.ScreenGetSize(i);
                items.Add($"Screen {i + 1} ({s.X} x {s.Y})");
            }
            var monitor = new Dropdown(items, v.Monitor + 1);
            monitor.ItemSelected += i => Set(_draft with { Monitor = i - 1 });
            AddRow("monitor", "Monitor", "Screen the game is shown on.", monitor);
        }

        var screen = AppSettings.ScreenSize(v.Monitor);
        var sizes = Resolutions.Where(r => r.X <= screen.X && r.Y <= screen.Y).ToList();
        if (!sizes.Contains(screen) && DisplayServer.GetName() != "headless") sizes.Add(screen);
        if (!sizes.Contains(v.Size)) sizes.Add(v.Size);
        sizes = sizes.Distinct().OrderBy(s => s.X * s.Y).ToList();
        var resolution = new Dropdown(sizes.Select(s => ResolutionText(s, screen)), sizes.IndexOf(v.Size));
        resolution.ItemSelected += i => Set(_draft with { Size = sizes[i] });
        var windowed = v.Mode == DisplayWindowMode.Windowed;
        resolution.Disabled = !windowed;
        AddRow("resolution", "Resolution", windowed ? "Native resolution of your monitor is recommended." : "Only used in Windowed mode. The other modes use the screen resolution.", resolution);

        var scaleRow = Ui.HBox(UiTokens.S16);
        var auto = Ui.Toggle("Auto", v.UiAuto);
        auto.CustomMinimumSize = new Vector2(104, 28);
        scaleRow.AddChild(auto);
        var slider = Ui.Slider(80, 150, Math.Round(v.UiScale * 100 / 5) * 5, 5);
        slider.CustomMinimumSize = new Vector2(280, 24);
        slider.SizeFlagsHorizontal = SizeFlags.Fill;
        scaleRow.AddChild(slider);
        var value = Ui.Text("", TextStyle.Number);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.CustomMinimumSize = new Vector2(64, 0);
        value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scaleRow.AddChild(value);
        void ShowScale()
        {
            var a = _draft.UiAuto;
            slider.Editable = !a;
            slider.Modulate = new Color(1, 1, 1, a ? 0.4f : 1f);
            if (a) slider.SetValueNoSignal(Math.Round(AppSettings.EffectiveUiScale * 20) * 5);
            value.Text = a ? $"{AppSettings.EffectiveUiScale * 100:0} %" : $"{slider.Value:0} %";
        }
        auto.Toggled += on => { Set(_draft with { UiAuto = on }); ShowScale(); };
        slider.ValueChanged += x => { Set(_draft with { UiScale = (float)x / 100f }); ShowScale(); };
        ShowScale();
        AddRow("uiscale", "UI scale", "Auto follows screen height: 100 % at 1080 p, 133 % at 1440 p.", scaleRow,
            new TooltipSpec("UI scale",
                "Sizes all menus, the HUD and tooltips. Auto keeps the same physical size on 1080 p and 1440 p monitors. Set it manually for large TVs or small laptops.",
                "Range 80 to 150 %"));

        var wide = new Dropdown(new[] { "Side panels at screen edges", "Centred like 16:9" }, (int)v.Wide);
        wide.ItemSelected += i => Set(_draft with { Wide = (WideScreenLayout)i });
        AddRow("wide", "Wide-screen layout", "Where the extra width of 21:9 goes during play.", wide,
            new TooltipSpec("Wide-screen layout",
                "Side panels at screen edges gives the world the extra width. Centred like 16:9 keeps every panel close to the middle so your eyes travel less.",
                "Only matters on screens wider than 16:9."));
    }

    private static readonly string[] PresetNames = { "Low", "Medium", "High", "Ultra", "Custom" };
    private static readonly int[] LineSteps = [0, 1440, 1080, 900, 800, 720, 600];
    private static readonly string[] AntiAliasingNames = { "Off", "FXAA (fast)", "MSAA 2x", "MSAA 4x", "MSAA 8x" };

    private void BuildGraphicsRows(Values v)
    {
        var g = v.Graphics;
        void Change(GraphicsOptions o)
        {
            Set(_draft with { Graphics = o });
            BuildRows();
            RefreshDirty();
        }

        var recommended = PresetNames[(int)GraphicsSettings.Recommended()];
        var isCustom = g.Preset == GraphicsPreset.Custom;
        var preset = new SegmentedControl(isCustom ? PresetNames : PresetNames[..4], (int)g.Preset);
        preset.SelectionChanged += i => { if (i < 4) Change(GraphicsOptions.Of((GraphicsPreset)i)); };
        var adapter = RenderingServer.GetVideoAdapterName();
        AddRow("", "Quality", $"Recommended: {recommended}{(adapter.Length > 0 ? $" for your {adapter}" : "")}. The game never changes this by itself.", preset,
            new TooltipSpec("Quality",
                "Sets all options below. High is the look the game was made for. Low keeps the same style and runs on laptops without a graphics card.",
                "Changing a single option turns this into Custom."));

        var steps = LineSteps.Contains(g.MaxLines) ? LineSteps : [.. LineSteps, g.MaxLines];
        var lines = new Dropdown(steps.Select(n => n == 0 ? "Full resolution" : $"At most {n} lines"), Array.IndexOf(steps, g.MaxLines));
        lines.ItemSelected += i => Change(g with { MaxLines = steps[i] });
        AddRow("lines", "3D resolution", "Renders the world with fewer lines and scales it up. The interface stays sharp.", lines);

        var aa = new Dropdown(AntiAliasingNames, (int)g.AntiAliasing);
        aa.ItemSelected += i => Change(g with { AntiAliasing = (AntiAliasing)i });
        AddRow("aa", "Anti-aliasing", "Smooths the edges of buildings, trees and ships.", aa);

        void Level(string id, string name, string? hint, GraphicsLevel value, GraphicsLevel[] levels, Func<GraphicsLevel, GraphicsOptions> with, string[]? names = null)
        {
            var drop = new Dropdown(names ?? levels.Select(l => l.ToString()).ToArray(), Math.Max(0, Array.IndexOf(levels, value)));
            drop.ItemSelected += i => Change(with(levels[i]));
            AddRow(id, name, hint, drop);
        }
        GraphicsLevel[] four = [GraphicsLevel.Low, GraphicsLevel.Medium, GraphicsLevel.High, GraphicsLevel.Ultra];
        Level("shadows", "Shadows", null, g.Shadows, [GraphicsLevel.Off, .. four], l => g with { Shadows = l });
        Level("occlusion", "Contact shadows", "Soft darkening where things touch the ground.", g.Occlusion,
            [GraphicsLevel.Off, GraphicsLevel.Low, GraphicsLevel.Medium, GraphicsLevel.High], l => g with { Occlusion = l });
        Level("detail", "Model detail", "How early buildings, trees and ships become simpler when you zoom out.", g.Detail, four, l => g with { Detail = l });
        Level("vegetation", "Meadow and plants", "Amount of grass, flowers and small stones.", g.Vegetation, four, l => g with { Vegetation = l });
        Level("effects", "Water and smoke", null, g.Effects, [GraphicsLevel.Low, GraphicsLevel.High], l => g with { Effects = l }, ["Simple", "Full"]);

        AddRow("daynight", "Day and night cycle", "When off, it is always a sunny afternoon.",
            Toggle(v.DayNight, on => Set(_draft with { DayNight = on })));
        AddRow("weather", "Weather", "Rain, fog and storms now and then. They only change the look of the world.",
            Toggle(v.Weather, on => Set(_draft with { Weather = on })));
        AddRow("vsync", "VSync", null, Toggle(v.VSync, on => Set(_draft with { VSync = on })),
            new TooltipSpec("VSync", "Syncs frames to the refresh rate of the screen to avoid tearing.", "Can add a little input delay."));

        var fpsValues = FpsLimits.Contains(v.MaxFps) ? FpsLimits : [v.MaxFps, .. FpsLimits];
        var fps = new Dropdown(fpsValues.Select(x => x == 0 ? "Unlimited" : $"{x} fps"), Array.IndexOf(fpsValues, v.MaxFps));
        fps.ItemSelected += i => Set(_draft with { MaxFps = fpsValues[i] });
        AddRow("fps", "Frame rate limit", "Menus use 30 fps and a game in the background 15, to keep your computer cool.", fps);
    }

    private static string ResolutionText(Vector2I s, Vector2I screen)
    {
        var ratio = (float)s.X / s.Y;
        var aspect = Math.Abs(ratio - 16f / 9f) < 0.02f ? "16:9" : Math.Abs(ratio - 64f / 27f) < 0.08f ? "21:9" : Math.Abs(ratio - 16f / 10f) < 0.02f ? "16:10" : "";
        return $"{s.X} x {s.Y}" + (aspect.Length > 0 ? $", {aspect}" : "") + (s == screen ? " (native)" : "");
    }

    private static readonly (string Action, string Name)[] Shortcuts =
    {
        ("cam_forward", "Move camera up"), ("cam_back", "Move camera down"), ("cam_left", "Move camera left"), ("cam_right", "Move camera right"),
        ("cam_rotate_left", "Rotate left"), ("cam_rotate_right", "Rotate right"), ("cam_zoom_in", "Zoom in"), ("cam_zoom_out", "Zoom out"),
        ("cam_home", "Camera to your Trading Post"), ("cam_cycle_islands", "Next settlement"), ("cam_focus", "Focus the selection"),
        ("build_road", "Build road"), ("build_quay", "Build quay"), ("build_demolish", "Demolish"),
        ("build_rotate", "Rotate building"), ("speed_pause", "Pause"), ("speed_1", "Normal speed"), ("speed_2", "Speed 2x"), ("speed_4", "Speed 4x"),
        ("unit_attack_move", "Attack move"), ("unit_stop", "Stop"), ("unit_hold", "Hold position"), ("unit_formation", "Formation"),
        ("toggle_ui", "Hide or show the UI"), ("photo_mode", "Photo mode"), ("cancel", "Back, cancel, match menu"),
    };

    private void BuildControls()
    {
        _rows.Content.AddChild(Ui.Paragraph("Keys cannot be changed yet. Hover any button in the game to see its key.", TextStyle.Secondary, UiTokens.Text3));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 48);
        grid.AddThemeConstantOverride("v_separation", 4);
        foreach (var (action, name) in Shortcuts)
        {
            if (!InputMap.HasAction(action)) continue;
            var keys = InputMap.ActionGetEvents(action).OfType<InputEventKey>().Select(KeyName).Where(k => k.Length > 0).Distinct().ToList();
            if (keys.Count == 0) continue;
            var row = Ui.HBox(UiTokens.S8);
            row.CustomMinimumSize = new Vector2(420, 36);
            var l = Ui.Text(name, TextStyle.Body, UiTokens.Text);
            l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(l);
            foreach (var k in keys) row.AddChild(new Keycap(k) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
            grid.AddChild(row);
        }
        _rows.Content.AddChild(grid);
    }

    private static string KeyName(InputEventKey k)
    {
        var code = k.PhysicalKeycode != Key.None ? DisplayServer.KeyboardGetKeycodeFromPhysical(k.PhysicalKeycode) : k.Keycode;
        if (code == Key.None) return "";
        var s = OS.GetKeycodeString(code);
        return s switch { "Escape" => "Esc", "PageUp" => "Page Up", "PageDown" => "Page Down", _ => s };
    }

    private static ToggleSwitch Toggle(bool on, Action<bool> changed)
    {
        var t = Ui.Toggle("", on, changed);
        t.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return t;
    }

    private static HBoxContainer SliderRow(double min, double max, double step, double value, Func<double, string> format, Action<double> changed)
    {
        var row = Ui.HBox(UiTokens.S16);
        var slider = Ui.Slider(min, max, value, step);
        row.AddChild(slider);
        var label = Ui.Text(format(slider.Value), TextStyle.Number);
        label.HorizontalAlignment = HorizontalAlignment.Right;
        label.CustomMinimumSize = new Vector2(64, 0);
        row.AddChild(label);
        slider.ValueChanged += x => { label.Text = format(x); changed(x); };
        return row;
    }

    /// <summary>Settings row: changed dot, label with optional info dot and hint below, control 480 px wide at a fixed
    /// column so all controls line up.</summary>
    private void AddRow(string id, string label, string? hint, Control control, TooltipSpec? info = null)
    {
        var row = Ui.HBox(0);
        var dot = new MenuParts.Dot(UiTokens.Warning, false) { CustomMinimumSize = new Vector2(6, 6), SizeFlagsVertical = SizeFlags.ShrinkBegin };
        var dotBox = new MarginContainer { CustomMinimumSize = new Vector2(12, 0) };
        dotBox.AddThemeConstantOverride("margin_top", 17);
        dotBox.AddChild(dot);
        row.AddChild(dotBox);
        if (id.Length > 0) _dots[id] = dot;
        dot.Modulate = Colors.Transparent;
        var text = Ui.VBox(2);
        text.CustomMinimumSize = new Vector2(588, 0);
        text.SizeFlagsHorizontal = SizeFlags.Fill;
        var head = Ui.HBox(UiTokens.S12);
        head.CustomMinimumSize = new Vector2(0, 40);
        var l = Ui.Text(label, TextStyle.Control);
        l.AddThemeFontSizeOverride("font_size", 16);
        head.AddChild(l);
        if (info is not null) head.AddChild(new InfoDot(info));
        text.AddChild(head);
        if (hint is not null)
        {
            var h = Ui.Paragraph(hint, TextStyle.Small, UiTokens.Text3);
            h.CustomMinimumSize = new Vector2(0, 0);
            text.AddChild(h);
        }
        row.AddChild(text);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(480, 40) };
        box.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        control.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        if (control is not ToggleSwitch && control is not KitButton) control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var holder = new MarginContainer { CustomMinimumSize = new Vector2(480, 40) };
        holder.AddChild(control);
        box.AddChild(holder);
        row.AddChild(box);
        row.AddChild(Ui.Spacer());
        _rows.Content.AddChild(row);
    }
}

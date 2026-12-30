using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Game;

namespace IslandEconomyRTS.Client.UI;

/// <summary>F9 audio debug window (DD-139): live tracks, one-shot log, solo playback and copyable sound names.
/// Presentation only. Closing it returns to the game mix.</summary>
public sealed partial class AudioDebugPanel : PanelContainer
{
    private GameRoot _game = null!;
    private Label _status = null!;
    private Label _missing = null!;
    private Label _copied = null!;
    private Label _music = null!;
    private Label _buses = null!;
    private Label _thunder = null!;
    private Button _pause = null!;
    private VBoxContainer _ambience = null!;
    private VBoxContainer _loops = null!;
    private VBoxContainer _logBox = null!;
    private VBoxContainer _catalog = null!;
    private LineEdit _logQuery = null!;
    private LineEdit _catalogQuery = null!;
    private OptionButton _logBus = null!;
    private CheckBox _playedOnly = null!;
    private int _logVersion = -1;
    private double _refresh;
    private double _copiedLeft;
    private readonly List<(SoundId Id, int Building, float Distance, float Gain)> _loopScratch = new();
    private readonly Dictionary<SoundId, ProgressBar> _bars = new();
    private readonly List<LoopRow> _loopRows = new();
    private readonly List<LogRow> _logRows = new();
    private Label _noLoops = null!;
    private Label _noLog = null!;
    private string _missingText = "";
    private bool _catalogFilled;
    private bool _dragging;
    private Vector2 _drag;
    private static readonly AudioBus[] Buses = Enum.GetValues<AudioBus>();

    public void Initialize(GameRoot game)
    {
        _game = game;
        Theme = UiTheme.Get();
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(460, 520);
        SetAnchorsPreset(LayoutPreset.TopRight);
        OffsetLeft = -480;
        OffsetTop = 56;
        OffsetRight = -12;
        OffsetBottom = 640;

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        AddChild(root);

        var header = new HBoxContainer();
        header.AddChild(UiTheme.Label("Audio debug  F9", 16));
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddChild(spacer);
        header.AddChild(Small("Close", Close));
        header.GuiInput += OnHeader;
        root.AddChild(header);

        _status = UiTheme.Label("Game mix", 14);
        root.AddChild(_status);
        _copied = UiTheme.Label("", 13);
        root.AddChild(_copied);
        _missing = UiTheme.Label("", 13);
        _missing.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(_missing);

        var actions = new HBoxContainer();
        actions.AddChild(Small("Back to game sound", Back));
        actions.AddChild(Small("Stop solo", Back));
        actions.AddChild(Small("Copy playing", CopyPlaying));
        root.AddChild(actions);

        var buses = new HBoxContainer();
        foreach (var bus in Buses)
        {
            var captured = bus;
            buses.AddChild(Small(bus.ToString(), () => AudioManager.Instance?.PlayBusSolo(captured)));
        }
        root.AddChild(buses);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        root.AddChild(scroll);
        var body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(body);

        body.AddChild(UiTheme.Label("Playing now", 15));
        _music = UiTheme.Label("", 13);
        _music.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_music);
        _ambience = new VBoxContainer();
        body.AddChild(_ambience);
        foreach (var id in AmbienceMix.Layers) _ambience.AddChild(TrackRow(id));
        _thunder = UiTheme.Label("", 13);
        body.AddChild(_thunder);
        _loops = new VBoxContainer();
        body.AddChild(_loops);
        _buses = UiTheme.Label("", 13);
        _buses.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_buses);

        body.AddChild(new HSeparator());
        body.AddChild(UiTheme.Label("One-shot log", 15));
        var filters = new HBoxContainer();
        _logQuery = new LineEdit { PlaceholderText = "Filter log", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _logQuery.TextChanged += _ => _logVersion = -1;
        filters.AddChild(_logQuery);
        _logBus = new OptionButton();
        _logBus.AddItem("All buses");
        foreach (var bus in Buses) _logBus.AddItem(bus.ToString());
        _logBus.ItemSelected += _ => _logVersion = -1;
        filters.AddChild(_logBus);
        body.AddChild(filters);
        var logActions = new HBoxContainer();
        _playedOnly = new CheckBox { Text = "Played only" };
        _playedOnly.Toggled += _ => _logVersion = -1;
        logActions.AddChild(_playedOnly);
        _pause = Small("Pause", TogglePause);
        logActions.AddChild(_pause);
        logActions.AddChild(Small("Clear", () => { AudioDebug.Log.Clear(); _logVersion = -1; }));
        logActions.AddChild(Small("Copy log", CopyLog));
        body.AddChild(logActions);
        _logBox = new VBoxContainer();
        body.AddChild(_logBox);

        body.AddChild(new HSeparator());
        body.AddChild(UiTheme.Label("Catalog", 15));
        _catalogQuery = new LineEdit { PlaceholderText = "Search sounds" };
        _catalogQuery.TextChanged += _ => FillCatalog();
        body.AddChild(_catalogQuery);
        _catalog = new VBoxContainer();
        body.AddChild(_catalog);
        _noLoops = UiTheme.Label("No world loops", 13);
        _loops.AddChild(_noLoops);
        _noLog = UiTheme.Label("No one-shots yet", 13);
        _logBox.AddChild(_noLog);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (_copiedLeft > 0)
        {
            _copiedLeft -= delta;
            if (_copiedLeft <= 0) _copied.Text = "";
        }
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.15;
        RefreshLive();
        if (_logVersion != AudioDebug.Log.Version) FillLog();
    }

    public void Open()
    {
        if (!AudioDebug.Recording) AudioDebug.Begin();
        Visible = true;
        if (!_catalogFilled) FillCatalog();
        CacheMissing();
        RefreshLive();
        FillLog();
        _refresh = 0.15;
    }

    public void Close()
    {
        Visible = false;
        AudioManager.Instance?.BackToGameSound();
    }

    public void Toggle()
    {
        if (Visible) Close();
        else Open();
    }

    private void Back() => AudioManager.Instance?.BackToGameSound();

    private void RefreshLive()
    {
        var audio = AudioManager.Instance;
        SetText(_status, audio is not { Enabled: true }
            ? "Audio off"
            : AudioDebug.StatusText() + (AudioDebug.Paused ? "  ·  log paused" : ""));
        SetText(_missing, _missingText);

        if (audio?.Music is { } music)
        {
            var track = music.Current is { } id ? AudioCue.Key(id) : "pause";
            var deck = music.DeckIndex > 0 ? $"  deck {music.DeckIndex}" : "";
            var pause = music.PauseLeft >= 0 ? $"  next in {music.PauseLeft:0}s" : "";
            var duck = music.Ducking ? "  ducked" : "";
            SetText(_music, $"music  {track}{deck}  {music.Progress * 100:0}%{pause}{duck}");
        }
        else SetText(_music, "music  —");

        var thunderKey = AudioCue.Key(SoundId.Thunder);
        SetText(_thunder, audio is { Enabled: true } && audio.VoicePlaying(SoundId.Thunder)
            ? $"thunder  {thunderKey}  playing"
            : $"thunder  {thunderKey}  silent");

        if (audio is { Enabled: true })
        {
            var parts = new string[Buses.Length];
            for (var i = 0; i < Buses.Length; i++)
            {
                var bus = Buses[i];
                var mute = audio.BusSilent(bus) ? " muted" : "";
                parts[i] = $"{bus} {audio.BusVolume(bus) * 100:0}%{mute}";
            }
            SetText(_buses, "buses  " + string.Join("   ", parts));
        }
        else SetText(_buses, "buses  audio off");

        if (_game.WorldAudio is { } world)
        {
            foreach (var id in AmbienceMix.Layers)
            {
                if (_bars.TryGetValue(id, out var bar)) bar.Value = world.Ambience.LevelOf(id);
            }
            world.CopyLoops(_loopScratch);
            _noLoops.Visible = _loopScratch.Count == 0;
            while (_loopRows.Count < _loopScratch.Count) _loopRows.Add(MakeLoopRow());
            for (var i = 0; i < _loopRows.Count; i++)
            {
                var row = _loopRows[i];
                if (i >= _loopScratch.Count)
                {
                    row.Box.Visible = false;
                    continue;
                }
                var loop = _loopScratch[i];
                row.Id = loop.Id;
                row.Key = AudioCue.Key(loop.Id);
                row.Box.Visible = true;
                SetText(row.Label, $"{row.Key}  #{loop.Building}  {loop.Distance:0}m  {loop.Gain:0.00}");
            }
        }
    }

    private void CacheMissing()
    {
        var missing = SoundBank.MissingFiles().ToList();
        _missingText = missing.Count == 0 ? "" : "Missing: " + string.Join(", ", missing);
    }

    private LoopRow MakeLoopRow()
    {
        var row = new LoopRow();
        row.Box.AddChild(row.Label);
        row.Box.AddChild(Small("Copy", () => Copy(row.Key)));
        row.Box.AddChild(Small("Solo", () => AudioManager.Instance?.PlaySolo(row.Id)));
        _loops.AddChild(row.Box);
        return row;
    }

    private Control TrackRow(SoundId id)
    {
        var key = AudioCue.Key(id);
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = key, CustomMinimumSize = new Vector2(150, 0) });
        var bar = new ProgressBar { MinValue = 0, MaxValue = 1, ShowPercentage = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(80, 12) };
        _bars[id] = bar;
        row.AddChild(bar);
        row.AddChild(Small("Copy", () => Copy(key)));
        row.AddChild(Small("Solo", () => AudioManager.Instance?.PlaySolo(id)));
        return row;
    }

    private void FillLog()
    {
        _logVersion = AudioDebug.Log.Version;
        AudioBus? bus = _logBus.Selected <= 0 ? null : Buses[_logBus.Selected - 1];
        var shown = 0;
        var query = _logQuery.Text;
        var playedOnly = _playedOnly.ButtonPressed;
        for (var i = AudioDebug.Log.Count - 1; i >= 0 && shown < 80; i--)
        {
            var entry = AudioDebug.Log[i];
            if (!AudioCue.Matches(entry, query, bus, playedOnly)) continue;
            while (_logRows.Count <= shown) _logRows.Add(MakeLogRow());
            var row = _logRows[shown];
            row.Id = entry.Id;
            row.Variant = entry.Variant;
            row.Key = entry.Key;
            var where = entry.HasPosition ? $"  {entry.X:0},{entry.Z:0}" : "";
            var counts = $"  {AudioDebug.PlayedCount(entry.Id)}/{AudioDebug.RejectedCount(entry.Id)}";
            SetText(row.Label, $"{entry.Time:0.0}  {entry.Key}  {SoundCatalog.Get(entry.Id).Bus}  {entry.Source}  {entry.Result}{where}{counts}");
            row.Box.Visible = true;
            shown++;
        }
        for (var i = shown; i < _logRows.Count; i++) _logRows[i].Box.Visible = false;
        _noLog.Visible = shown == 0;
    }

    private LogRow MakeLogRow()
    {
        var row = new LogRow();
        row.Label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Label.MouseFilter = MouseFilterEnum.Stop;
        row.Label.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Copy(row.Key);
        };
        row.Box.AddChild(row.Label);
        row.Box.AddChild(Small("Copy", () => Copy(row.Key)));
        row.Box.AddChild(Small("Solo", () => AudioManager.Instance?.PlaySolo(row.Id, row.Variant)));
        _logBox.AddChild(row.Box);
        return row;
    }

    private void FillCatalog()
    {
        _catalogFilled = true;
        foreach (var child in _catalog.GetChildren()) child.QueueFree();
        var query = _catalogQuery.Text.Trim();
        string? group = null;
        foreach (var def in SoundCatalog.All)
        {
            var stem = AudioCue.Key(def.Id);
            if (query.Length > 0 && !stem.Contains(query, StringComparison.OrdinalIgnoreCase) && !def.Id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) && !def.Path().Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            if (group != def.Group)
            {
                group = def.Group;
                _catalog.AddChild(UiTheme.Label(group, 14));
            }
            AddCatalogRow(def.Id, -1, stem);
            if (def.Variants <= 1) continue;
            for (var v = 0; v < def.Variants; v++)
                AddCatalogRow(def.Id, v, AudioCue.Key(def.Id, v));
        }
    }

    private void AddCatalogRow(SoundId id, int variant, string key)
    {
        var def = SoundCatalog.Get(id);
        var path = def.Path(variant < 0 ? 0 : variant);
        var row = new HBoxContainer();
        var label = UiTheme.Label(variant < 0 ? $"{key}  ({id})  {path}" : $"    {key}  {path}", 12);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(label);
        row.AddChild(Small("Copy", () => Copy(key)));
        row.AddChild(Small("Solo", () => AudioManager.Instance?.PlaySolo(id, variant)));
        _catalog.AddChild(row);
    }

    private void TogglePause()
    {
        AudioDebug.Paused = !AudioDebug.Paused;
        _pause.Text = AudioDebug.Paused ? "Resume" : "Pause";
        _logVersion = -1;
    }

    private void Copy(string key)
    {
        DisplayServer.ClipboardSet(key);
        _copied.Text = "Copied " + key;
        _copiedLeft = 2;
    }

    private void CopyLog()
    {
        AudioBus? bus = _logBus.Selected <= 0 ? null : Buses[_logBus.Selected - 1];
        DisplayServer.ClipboardSet(AudioDebug.Log.Dump(_logQuery.Text, bus, _playedOnly.ButtonPressed));
        _copied.Text = "Copied log";
        _copiedLeft = 2;
    }

    private void CopyPlaying()
    {
        var names = new List<string>();
        if (AudioManager.Instance?.Music?.Current is { } music) names.Add(AudioCue.Key(music));
        if (_game.WorldAudio is { } world)
        {
            foreach (var id in AmbienceMix.Layers)
                if (world.Ambience.LevelOf(id) > WorldMix.Audible) names.Add(AudioCue.Key(id));
            world.CopyLoops(_loopScratch);
            foreach (var loop in _loopScratch) names.Add(AudioCue.Key(loop.Id));
        }
        if (AudioManager.Instance is { Enabled: true } playing && playing.VoicePlaying(SoundId.Thunder))
            names.Add(AudioCue.Key(SoundId.Thunder));
        var text = names.Count == 0 ? "(silence)" : string.Join(", ", names.Distinct());
        DisplayServer.ClipboardSet(text);
        _copied.Text = "Copied playing";
        _copiedLeft = 2;
    }

    private void OnHeader(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            _dragging = button.Pressed;
            _drag = button.Position;
        }
        else if (_dragging && e is InputEventMouseMotion motion)
        {
            Position += motion.Position - _drag;
        }
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    private static Button Small(string text, Action run)
    {
        var button = new Button { Text = text };
        button.Pressed += run;
        return button;
    }

    private sealed class LoopRow
    {
        public HBoxContainer Box { get; } = new();
        public Label Label { get; } = UiTheme.Label("", 13);
        public SoundId Id;
        public string Key = "";
    }

    private sealed class LogRow
    {
        public HBoxContainer Box { get; } = new();
        public Label Label { get; } = UiTheme.Label("", 12);
        public SoundId Id;
        public int Variant;
        public string Key = "";
    }
}

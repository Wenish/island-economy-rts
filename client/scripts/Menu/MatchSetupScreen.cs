using Godot;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

public enum MatchSetupMode
{
    Singleplayer,
    /// <summary>Direct connect host: opens a TCP lobby (DD-079), "Player" slots are taken by lobby members.</summary>
    DirectHost,
    SteamHost,
    /// <summary>Connected guest in someone else's lobby: settings are read-only.</summary>
    LobbyGuest,
}

/// <summary>Match configuration: map, slots (human / AI / open / closed, colour, team, AI difficulty), starting
/// conditions and treasury, speed, mode (Continuous / Economic Skirmish + target), seed. Builds a
/// <see cref="MatchConfig"/>, validates it with <see cref="MatchFactory.Validate"/> and starts the match.</summary>
public sealed partial class MatchSetupScreen : MenuScreen
{
    /// <summary>Display names of <see cref="MatchConfigs.PlayerColors"/> (same order, 10 colours).</summary>
    private static readonly string[] ColorNames = ["Blue", "Red", "Green", "Yellow", "Purple", "Teal", "Orange", "White", "Pink", "Brown"];
    private static string[] Colors => MatchConfigs.PlayerColors;
    private static string ColorName(int i) => i < ColorNames.Length ? ColorNames[i] : $"Colour {i + 1}";

    /// <summary>Longest preview image side in pixels; bigger maps are downsampled (DD-019, up to 1000×1000).</summary>
    private const int PreviewMaxPixels = 320;
    /// <summary>Map side above which the info warns about a slower start (DD-019).</summary>
    private const int LargeMapSide = 600;

    /// <summary>Result of a background map generation for the preview.</summary>
    private sealed record PreviewResult(string Id, MapDefinition? Map, byte[] Rgba, int Width, int Height, int Rivers);

    private sealed class SlotRow
    {
        public required OptionButton Kind;
        public required LineEdit Name;
        public required OptionButton Color;
        public required SpinBox Team;
        public required OptionButton Difficulty;
        public required Label Note;
        public required Button Seat;
        /// <summary>Name typed for this slot while it was an AI; restored when it becomes an AI again.</summary>
        public string? AiName;
    }

    private readonly MatchSetupMode _mode;
    private readonly int _port;
    private ContentDatabase Content => MatchLauncher.Content;
    private List<MapDefinition> _maps = [];
    /// <summary>Dropdown entries after the embedded maps: generated archipelagos (DD-016, WP-3).</summary>
    private static readonly (IslesMode Mode, string Label)[] Generated =
    [
        (IslesMode.Fair, "Generated isles - fair"),
        (IslesMode.Random, "Generated isles - random"),
    ];
    private Label _mapInfo = null!;
    private TextureRect _preview = null!;
    private string? _resolvedId;
    private MapDefinition? _resolvedMap;
    /// <summary>Map id the lobby currently wants (null = no valid generated spec); differs from
    /// <see cref="_resolvedId"/> while the preview is generating.</summary>
    private string? _wantedId;
    private Task<PreviewResult>? _previewTask;
    /// <summary>Lobby notes about adjusted generated-map settings (solo → random, island count clamped, ...).</summary>
    private string _specNote = "";
    private string? _specError;
    private CheckBox _islandsAuto = null!;
    private SpinBox _islands = null!;
    private Control _islandsRow = null!;
    private List<AiDifficultyChoice> _difficulties = [];
    private OptionButton _map = null!, _start = null!, _speed = null!, _victory = null!;
    /// <summary>Island size classes for generated maps (DD-019): smallest Tiny/Small/Medium/Large, largest
    /// Small/Medium/Large/Huge, smallest <= largest; "Shared start" only with largest = Huge.</summary>
    private static readonly IslandSizeClass[] MinClasses = [IslandSizeClass.Tiny, IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large];
    private static readonly IslandSizeClass[] MaxClasses = [IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large, IslandSizeClass.Huge];
    private OptionButton _minClass = null!, _maxClass = null!;
    /// <summary>DD-039 climate mode for generated maps (plantation crops per island), default North/South.</summary>
    private static readonly (ClimateMode Mode, string Label, string Tip)[] Climates =
    [
        (ClimateMode.NorthSouth, "North/South", "Like Anno 1602: northern islands grow tobacco, grapes and sugarcane, southern islands cocoa, cotton and spices"),
        (ClimateMode.Random, "Random", "Any island can grow any plantation crop"),
        (ClimateMode.Fair, "Fair", "Every player reaches every plantation crop at a comparable distance"),
    ];
    private OptionButton _climate = null!;
    private Control _climateRow = null!;
    private CheckBox _shared = null!;
    private Control _classRow = null!, _sharedRow = null!;
    /// <summary>Scrolling content of the two columns: players and lobby left, map and rules right.</summary>
    private VBoxContainer _leftCol = null!, _rightCol = null!;
    /// <summary>Label width of the rows in the narrower right column.</summary>
    private const float RightLabelWidth = 140;
    private SpinBox _treasury = null!, _target = null!, _seed = null!;
    private CheckBox _treasuryOverride = null!;
    private CheckBox _disasters = null!;
    private CheckBox _peaceful = null!;
    private OptionButton _pirates = null!, _pirateReturns = null!;
    private OptionButton _natives = null!;
    private SpinBox _pirateReturnLimit = null!;
    private OptionButton? _onDisconnect;
    private VBoxContainer _slotBox = null!;
    private readonly List<SlotRow> _slots = [];
    private Label _errors = null!;
    private Button _startButton = null!;

    public MatchSetupScreen(MatchSetupMode mode, int port = 0)
    {
        _mode = mode;
        _port = port;
    }

    private bool Multiplayer => _mode != MatchSetupMode.Singleplayer;

    public override string Title => _mode switch
    {
        MatchSetupMode.Singleplayer => "Singleplayer",
        MatchSetupMode.LobbyGuest => "Lobby",
        MatchSetupMode.SteamHost => _save is null ? "Steam Lobby" : "Steam Lobby (saved match)",
        _ => _save is null ? $"Host Direct Match (TCP port {_port})" : $"Host Saved Match (TCP port {_port})",
    };
    public override float PreferredWidth => 1220;
    public override float PreferredHeight => 760;
    protected override bool ScrollBody => false;

    private string[] KindNames => Multiplayer
        ? ["Player", "AI", "Closed"]
        : ["AI", "Open", "Closed"];

    protected override void Build()
    {
        _maps = Content.Maps.ToList();
        _difficulties = MatchFactory.AiDifficulties(Content);

        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 12);
        Body.AddChild(columns);
        _leftCol = Column(columns, 1.3f);
        _rightCol = Column(columns, 1f);

        _rightCol.AddChild(Card("Map", out var mapCard));
        _map = Compact(Options(_maps.Select(m => $"{m.Name}  ({m.Width}x{m.Height}, {m.StartPositions.Count} start positions)")
            .Concat(Generated.Select(g => $"{g.Label}  (1-{ProceduralMaps.IslesMaxPlayers} players)"))));
        _map.ItemSelected += _ => RebuildSlots();
        mapCard.AddChild(Row("Map", _map, RightLabelWidth));
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        _seed = Spin(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed, 1);
        _seed.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _seed.ValueChanged += _ => Validate();
        seedRow.AddChild(_seed);
        seedRow.AddChild(MenuButton("Random seed",
            () => _seed.Value = (int)GD.RandRange(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed),
            "Pick a random map seed"));
        mapCard.AddChild(Row("Map seed", seedRow, RightLabelWidth));
        var islandsRow = new HBoxContainer();
        islandsRow.AddThemeConstantOverride("separation", 6);
        _islandsAuto = new CheckBox
        {
            Text = "Auto", ButtonPressed = true,
            TooltipText = "Island count from the player count (solo 60, 4 players 20, 10 players 50)",
        };
        islandsRow.AddChild(_islandsAuto);
        _islands = Spin(ProceduralMaps.IslesMinIslands, ProceduralMaps.IslesMaxIslands, 20);
        _islands.TooltipText = $"Total island count {ProceduralMaps.IslesMinIslands}-{ProceduralMaps.IslesMaxIslands} without trader islets; "
            + "the map size follows. Fair 2-player maps use multiples of 2, fair 3-4 player maps multiples of 4.";
        _islands.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _islands.Editable = false;
        islandsRow.AddChild(_islands);
        _islandsAuto.Toggled += on =>
        {
            _islands.Editable = !on;
            Validate();
        };
        _islands.ValueChanged += _ => Validate();
        _islandsRow = Row("Islands", islandsRow, RightLabelWidth);
        mapCard.AddChild(_islandsRow);
        var classRow = new HBoxContainer();
        classRow.AddThemeConstantOverride("separation", 6);
        classRow.AddChild(UiTheme.Label("Smallest", 14));
        _minClass = Options(MinClasses.Select(ClassName), Array.IndexOf(MinClasses, ProceduralMaps.IslesDefaultMinClass));
        _minClass.TooltipText = "Smallest island size class on the generated map";
        classRow.AddChild(_minClass);
        classRow.AddChild(UiTheme.Label("Largest", 14));
        _maxClass = Options(MaxClasses.Select(ClassName), Array.IndexOf(MaxClasses, ProceduralMaps.IslesDefaultMaxClass));
        _maxClass.TooltipText = "Largest island size class; Huge adds huge islands spread over the map. "
            + "Start islands are Large (or the largest class when it is smaller).";
        classRow.AddChild(_maxClass);
        _shared = new CheckBox
        {
            Text = "Shared start",
            TooltipText = "Players share huge mainlands (up to 4 players each, harbours far apart)",
        };
        _minClass.ItemSelected += _ => SyncClasses(minChanged: true);
        _maxClass.ItemSelected += _ => SyncClasses(minChanged: false);
        _shared.Toggled += _ => Validate();
        _classRow = Row("Island sizes", classRow, RightLabelWidth);
        mapCard.AddChild(_classRow);
        _sharedRow = Row("", _shared, RightLabelWidth);
        mapCard.AddChild(_sharedRow);
        _climate = Options(Climates.Select(c => c.Label), Array.FindIndex(Climates, c => c.Mode == ClimateMode.NorthSouth));
        _climate.TooltipText = string.Join("\n", Climates.Select(c => $"{c.Label}: {c.Tip}."));
        _climate.ItemSelected += _ => Validate();
        _climateRow = Row("Climate", _climate, RightLabelWidth);
        mapCard.AddChild(_climateRow);
        var previewRow = new HBoxContainer();
        previewRow.AddThemeConstantOverride("separation", 10);
        _preview = new TextureRect
        {
            CustomMinimumSize = new Vector2(200, 200),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        previewRow.AddChild(_preview);
        _mapInfo = Note("");
        _mapInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _mapInfo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        previewRow.AddChild(_mapInfo);
        mapCard.AddChild(previewRow);

        _leftCol.AddChild(Card("Players", out var playersCard));
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        foreach (var (text, w, expand) in new[]
        {
            ("Slot", SlotColumnWidths[0], false), ("Type", SlotColumnWidths[1], false), ("Name", SlotColumnWidths[2], true),
            ("Colour", SlotColumnWidths[3], false), ("Team", SlotColumnWidths[4], false), ("AI difficulty", SlotColumnWidths[5], false),
            ("", SlotColumnWidths[6], false),
        })
        {
            var l = Note(text);
            l.AutowrapMode = TextServer.AutowrapMode.Off;
            l.CustomMinimumSize = new Vector2(w, 0);
            if (expand) l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            header.AddChild(l);
        }
        playersCard.AddChild(header);
        playersCard.AddChild(new HSeparator());
        _slotBox = new VBoxContainer();
        _slotBox.AddThemeConstantOverride("separation", 4);
        playersCard.AddChild(_slotBox);

        _rightCol.AddChild(Card("Start", out var startCard));
        var conditions = Content.StartingConditions.ToList();
        _start = Compact(Options(conditions.Select(c => $"{c.Name} ({c.Treasury:N0} coins, {c.ShipCargo.Count} cargo goods)")));
        _start.ItemSelected += _ => SyncTreasury();
        startCard.AddChild(Row("Resources", _start, RightLabelWidth));
        var treasuryRow = new HBoxContainer();
        _treasuryOverride = new CheckBox { Text = "Override" };
        _treasury = Spin(0, 1_000_000, conditions.FirstOrDefault()?.Treasury ?? 0, 500);
        _treasury.Editable = false;
        _treasuryOverride.Toggled += on => _treasury.Editable = on;
        treasuryRow.AddChild(_treasuryOverride);
        _treasury.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        treasuryRow.AddChild(_treasury);
        startCard.AddChild(Row("Treasury", treasuryRow, RightLabelWidth));

        var speeds = Content.Balance.GameSpeeds.Where(s => s > 0).ToList();
        _speed = Options(speeds.Select(s => $"{s}x"), Math.Max(0, speeds.IndexOf(Content.Balance.DefaultGameSpeed)));
        startCard.AddChild(Row("Game speed", _speed, RightLabelWidth));

        _rightCol.AddChild(Card("Victory", out var victoryCard));
        var victories = Content.VictoryConditions.ToList();
        _victory = Options(victories.Select(v => v.Name));
        _victory.ItemSelected += _ => SyncVictory();
        victoryCard.AddChild(Row("Mode", _victory, RightLabelWidth));
        _target = Spin(1, 100_000, 140, 1);
        victoryCard.AddChild(Row("Target", _target, RightLabelWidth));
        var victoryNote = Note("");
        victoryCard.AddChild(victoryNote);
        _victory.ItemSelected += _ => victoryNote.Text = victories[_victory.Selected].Description;
        victoryNote.Text = victories.FirstOrDefault()?.Description ?? "";

        _rightCol.AddChild(Card("World events", out var eventsCard));
        // DD-049: fire and plague, on by default.
        _disasters = new CheckBox
        {
            Text = "Fire and plague",
            ButtonPressed = true,
            TooltipText = "Buildings can catch fire and residences can be struck by the plague",
        };
        eventsCard.AddChild(Row("Disasters", _disasters, RightLabelWidth));

        // DD-068: peaceful mode (no war declarations or AI wars).
        _peaceful = new CheckBox
        {
            Text = "Peaceful mode (no war)",
            ButtonPressed = false,
            TooltipText = "Disables war declarations for players and AI",
        };
        eventsCard.AddChild(Row("Diplomacy", _peaceful, RightLabelWidth));

        // DD-069: pirate crews and whether destroyed crews come back.
        _pirates = Compact(Options(["Off", "Normal", "Plague (+1 crew, bigger fleets)"], 1));
        _pirates.TooltipText = "Pirate crews arrive once a player has grown; peaceful mode also turns them off";
        eventsCard.AddChild(Row("Pirates", _pirates, RightLabelWidth));
        var returnsRow = new HBoxContainer();
        returnsRow.AddThemeConstantOverride("separation", 8);
        _pirateReturns = Options(["Always", "Limited"], 1);
        _pirateReturns.TooltipText = "Whether a fully destroyed crew comes back (Limited: after this many defeats it is gone for good)";
        _pirateReturns.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pirateReturnLimit = Spin(MatchConfig.MinPirateReturnLimit, MatchConfig.MaxPirateReturnLimit, MatchConfig.DefaultPirateReturnLimit);
        _pirateReturnLimit.TooltipText = "Defeats after which a crew stays away";
        returnsRow.AddChild(_pirateReturns);
        returnsRow.AddChild(_pirateReturnLimit);
        eventsCard.AddChild(Row("Pirates return", returnsRow, RightLabelWidth));
        _pirates.ItemSelected += _ => SyncPirates();
        _pirateReturns.ItemSelected += _ => SyncPirates();
        _peaceful.Toggled += _ => SyncPirates();
        SyncPirates();

        // DD-083: native tribes on islands that are neither start nor trader islands.
        _natives = Compact(Options(["Off", "Few", "Normal", "Many"], (int)NativeMode.Normal));
        _natives.TooltipText = "Native villages on free islands: they trade their goods for cloth and alcohol and never attack.\n" +
            "The number of tribes grows with the map size; small maps may have none.";
        _natives.ItemSelected += _ => Validate();
        eventsCard.AddChild(Row("Natives", _natives, RightLabelWidth));

        // DD-078: what happens while a remote player's connection is lost.
        if (_mode != MatchSetupMode.Singleplayer)
        {
            _onDisconnect = Options(["Pause and wait", "Keep running"], 0);
            _onDisconnect.TooltipText = $"Pause and wait: the match pauses for up to {MatchConfig.DefaultDisconnectWaitSeconds} s while a player reconnects, " +
                "then you decide whether to keep waiting.\nKeep running: the match continues. Either way the player keeps their slot and can rejoin.";
            _rightCol.AddChild(Card("Multiplayer", out var mpCard));
            mpCard.AddChild(Row("On disconnect", _onDisconnect, RightLabelWidth));
        }

        _errors = Note("", new Color(1f, 0.6f, 0.5f));
        Body.AddChild(_errors);

        _startButton = _mode switch
        {
            MatchSetupMode.Singleplayer => MenuButton("Start Match", StartMatch, "Create the match"),
            MatchSetupMode.LobbyGuest => MenuButton("Waiting for the host...", ToggleReady, "The host starts the match"),
            _ => MenuButton("Open Lobby", StartMatch, "Open the lobby so players can join; you can still change every setting"),
        };
        Footer.AddChild(_startButton);

        SyncClasses(minChanged: true);
        RebuildSlots();
        SyncTreasury();
        SyncVictory();
        BuildLobby();
    }

    /// <summary>Slot table column widths: slot, type, name (expands), colour, team, AI difficulty, take/leave.</summary>
    private static readonly float[] SlotColumnWidths = [28, 110, 110, 112, 64, 124, 70];

    /// <summary>Vertically scrolling column in <paramref name="parent"/>; returns its content box.</summary>
    private static VBoxContainer Column(HBoxContainer parent, float ratio)
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = ratio,
        };
        parent.AddChild(scroll);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(box);
        return box;
    }

    /// <summary>Dropdown whose width follows the layout instead of its longest entry (long texts are clipped).</summary>
    private static OptionButton Compact(OptionButton o)
    {
        o.FitToLongestItem = false;
        o.ClipText = true;
        return o;
    }

    private static string ClassName(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => "Tiny",
        IslandSizeClass.Small => "Small",
        IslandSizeClass.Medium => "Medium",
        IslandSizeClass.Large => "Large",
        _ => "Huge",
    };

    private IslandSizeClass MinClass => MinClasses[Math.Clamp(_minClass.Selected, 0, MinClasses.Length - 1)];
    private IslandSizeClass MaxClass => MaxClasses[Math.Clamp(_maxClass.Selected, 0, MaxClasses.Length - 1)];
    private ClimateMode Climate => Climates[Math.Clamp(_climate.Selected, 0, Climates.Length - 1)].Mode;
    /// <summary>Keeps smallest <= largest by moving the other selector and shows "Shared start" only for Huge.</summary>
    private void SyncClasses(bool minChanged)
    {
        if (MinClass > MaxClass)
        {
            if (minChanged) _maxClass.Select(Array.IndexOf(MaxClasses, MinClass));
            else _minClass.Select(Array.IndexOf(MinClasses, MaxClass));
        }
        var huge = MaxClass == IslandSizeClass.Huge;
        _shared.Visible = huge;
        _sharedRow.Visible = huge && GeneratedMode is not null;
        _shared.Disabled = !huge;
        if (!huge) _shared.SetPressedNoSignal(false);
        Validate();
    }

    /// <summary>Selected generated mode, or null for an embedded map.</summary>
    private IslesMode? GeneratedMode
    {
        get
        {
            var i = _map.Selected - _maps.Count;
            return i >= 0 && i < Generated.Length ? Generated[i].Mode : null;
        }
    }

    private MapDefinition EmbeddedMap => _maps[Math.Clamp(_map.Selected, 0, _maps.Count - 1)];

    private int ActivePlayers
    {
        get
        {
            var active = 0;
            for (var i = 0; i < _slots.Count; i++)
                if (KindOf(i) is SlotKind.Human or SlotKind.Ai) active++;
            return active;
        }
    }

    /// <summary>Map id of the current settings (updated by <see cref="Validate"/>); empty when the generated
    /// settings have no valid map.</summary>
    private string MapId { get; set; } = "";

    /// <summary>True while lobby controls are adjusted programmatically (no nested <see cref="Validate"/>).</summary>
    private bool _syncing;

    private static int RoundUp(int n, int step) => (n + step - 1) / step * step;

    /// <summary>Generated-map spec of the lobby settings (DD-019), or null with <see cref="_specError"/>. The player
    /// count follows the active slots; 1 player forces random mode ("solo maps are random"); shared start needs
    /// largest = Huge, 2+ players and, on fair maps above 4 players, an even count; a fixed island count snaps to
    /// the fair fold (2 or 4 for 2–4 players) and is clamped to the valid minimum and the 1000-tile map limit.
    /// Also updates the shared checkbox and the island spin box.</summary>
    private IslesMapSpec? ResolveSpec()
    {
        _specError = null;
        _specNote = "";
        if (GeneratedMode is not { } mode) return null;
        var notes = new List<string>();
        var players = Math.Clamp(ActivePlayers, ProceduralMaps.IslesMinPlayers, ProceduralMaps.IslesMaxPlayers);
        if (players == 1 && mode == IslesMode.Fair)
        {
            mode = IslesMode.Random;
            notes.Add("Solo maps are random: one start island in a large world.");
        }
        var huge = MaxClass == IslandSizeClass.Huge;
        var sharedAllowed = huge && players >= 2 && !(mode == IslesMode.Fair && players > 4 && players % 2 == 1);
        _shared.Disabled = !sharedAllowed || _settingsLocked;
        if (huge && !sharedAllowed)
            notes.Add(players < 2
                ? "Shared start needs 2+ players."
                : "Shared start on fair maps needs an even player count (not available for 5, 7 or 9 players).");
        var shared = sharedAllowed && _shared.ButtonPressed;
        var seed = Math.Clamp((int)_seed.Value, ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed);
        var spec = new IslesMapSpec(mode, players, seed, ProceduralMaps.IslesAutoIslands, MinClass, MaxClass, shared, Climate);

        var fold = ProceduralMaps.IslesFold(spec);
        var step = mode == IslesMode.Fair && fold <= 4 ? fold : 1;
        var min = RoundUp(ProceduralMaps.MinIslands(spec), step);
        var max = ProceduralMaps.IslesMaxIslands / step * step;
        var auto = _islandsAuto.ButtonPressed;
        var wanted = (int)_islands.Value;
        var n = auto ? ProceduralMaps.ResolvedIslands(spec) : Math.Max(min, Math.Min(max, RoundUp(wanted, step)));
        if (!auto)
            while (n - step >= min && ProceduralMaps.EstimatedSide(spec with { Islands = n }) == 0) n -= step;
        _syncing = true;
        try
        {
            // Range snaps to MinValue + k·Step, so a fold-aligned minimum keeps the arrows on valid counts.
            _islands.Step = step;
            _islands.MinValue = Math.Min(min, n);
            _islands.MaxValue = Math.Max(max, n);
            _islands.SetValueNoSignal(n);
        }
        finally
        {
            _syncing = false;
        }
        if (!auto)
        {
            spec = spec with { Islands = n };
            if (n != wanted)
                notes.Add($"Island count set to {n} ({(step > 1 ? $"fair {players}-player maps use multiples of {step}, " : "")}"
                    + $"{min}-{max} for this setup).");
        }
        _specNote = string.Join(" ", notes);
        if (!ProceduralMaps.IsValidIsles(spec, out var reason))
        {
            _specError = $"These map settings are not possible: {reason}.";
            return null;
        }
        return spec;
    }

    /// <summary>Shows the preview and info for <paramref name="id"/>. Generated maps take up to ~1.5 s, so the map
    /// is generated on a background task (<see cref="ContentDatabase.FindMap"/> is lock-safe and caches it);
    /// <see cref="Tick"/> applies the result. One generation runs at a time; the latest wanted id follows.</summary>
    private void RefreshMap(string? id)
    {
        _wantedId = id;
        var note = _specNote.Length > 0 ? $"\n{_specNote}" : "";
        if (id is null)
        {
            _preview.Texture = null;
            _resolvedId = null;
            _resolvedMap = null;
            _mapInfo.Text = (_specError ?? "Invalid map settings.") + note;
            return;
        }
        if (id == _resolvedId)
        {
            _preview.Modulate = Godot.Colors.White;
            _mapInfo.Text = _resolvedInfo + note;
            return;
        }
        _preview.Modulate = new Color(1, 1, 1, 0.35f);
        _mapInfo.Text = $"{GameText.MapName(Content, id)}\nGenerating map..." + note;
        if (_previewTask is null) StartPreview(id);
    }

    private string _resolvedInfo = "";
    private string? _previewTaskId;

    private void StartPreview(string id)
    {
        var content = Content;
        _previewTaskId = id;
        _previewTask = Task.Run(() => BuildPreview(content, id));
    }

    /// <summary>Applies a finished preview generation and starts the next one if the settings changed meanwhile.</summary>
    public override void Tick(double delta)
    {
        LobbyTick();
        if (_previewTask is not { IsCompleted: true } task) return;
        var id = _previewTaskId!;
        _previewTask = null;
        _previewTaskId = null;
        if (id != _wantedId) { } // settings changed meanwhile: the map is cached, Validate starts the wanted one
        else if (task.IsCompletedSuccessfully) ApplyPreview(task.Result);
        else
        {
            GD.PushWarning($"Map preview for {id} failed: {task.Exception?.GetBaseException().Message}");
            ApplyPreview(new PreviewResult(id, null, [], 0, 0, 0));
        }
        Validate();
    }

    /// <summary>Background part: generates (or fetches) the map and renders the preview pixels, downsampled to at
    /// most <see cref="PreviewMaxPixels"/> per side; start ships are white marks.</summary>
    private static PreviewResult BuildPreview(ContentDatabase content, string id)
    {
        var m = content.FindMap(id);
        if (m is null) return new PreviewResult(id, null, [], 0, 0, 0);
        var tiles = content.GetTileMap(m.Id);
        var f = Math.Max(1, (Math.Max(m.Width, m.Height) + PreviewMaxPixels - 1) / PreviewMaxPixels);
        var (w, h) = ((m.Width + f - 1) / f, (m.Height + f - 1) / f);
        var rgba = new byte[w * h * 4];
        for (var py = 0; py < h; py++)
        for (var px = 0; px < w; px++)
        {
            var (x, y) = (Math.Min(px * f + f / 2, m.Width - 1), Math.Min(py * f + f / 2, m.Height - 1));
            Put(rgba, py * w + px, Minimap.TerrainColor(tiles.GetTerrain(x, y), x, y));
        }
        foreach (var start in m.StartPositions)
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
            {
                var (px, py) = (start.ShipSpawn.X / f + dx, start.ShipSpawn.Y / f + dy);
                if (px >= 0 && py >= 0 && px < w && py < h) Put(rgba, py * w + px, Godot.Colors.White);
            }
        var rivers = 0;
        for (var i = 0; i < tiles.TileCount; i++)
            if (tiles.GetTerrain(i) == TerrainType.River) rivers++;
        return new PreviewResult(id, m, rgba, w, h, rivers);
    }

    private static void Put(byte[] buffer, int index, Color c)
    {
        var o = index * 4;
        buffer[o] = (byte)Math.Clamp(MathF.Round(c.R * 255f), 0f, 255f);
        buffer[o + 1] = (byte)Math.Clamp(MathF.Round(c.G * 255f), 0f, 255f);
        buffer[o + 2] = (byte)Math.Clamp(MathF.Round(c.B * 255f), 0f, 255f);
        buffer[o + 3] = 255;
    }

    private void ApplyPreview(PreviewResult r)
    {
        _resolvedId = r.Id;
        _resolvedMap = r.Map;
        var name = GameText.MapName(Content, r.Id);
        if (r.Map is not { } m)
        {
            _preview.Texture = null;
            _resolvedInfo = $"{name}\nThis seed produced no valid map. Pick another seed.";
            return;
        }
        var img = Image.CreateFromData(r.Width, r.Height, false, Image.Format.Rgba8, r.Rgba);
        _preview.Texture = ImageTexture.CreateFromImage(img);
        _resolvedInfo = $"{name}\n{m.Width}x{m.Height} tiles, {m.Islands.Count} islands, {m.StartPositions.Count} start position"
            + $"{(m.StartPositions.Count == 1 ? "" : "s")}, {r.Rivers} river tiles. White marks are the starting ships."
            + (ProceduralMaps.TryParseIslesMapId(r.Id, out IslesMapSpec spec) ? GeneratedInfo(m, spec) : "");
    }

    /// <summary>Extra map info for generated maps: island size range, shared start, trader count, large-map note.</summary>
    private static string GeneratedInfo(MapDefinition m, in IslesMapSpec spec) =>
        $"\nIslands {ClassName(spec.Min).ToLowerInvariant()} to {ClassName(spec.Max).ToLowerInvariant()}"
        + (spec.Shared ? $", players share {(ProceduralMaps.MainlandGroups(spec.Players) == 1 || spec.Players <= 4 ? "a huge mainland" : "huge mainlands")} (harbours far apart)" : "")
        + (m.Traders.Count > 0 ? $", {m.Traders.Count} free trader{(m.Traders.Count == 1 ? "" : "s")}" : "")
        + "."
        + "\nClimate: " + ClimateTip(spec.Climate) + "."
        + (Math.Max(m.Width, m.Height) > LargeMapSide ? "\nLarge map: slower start (loading takes a few seconds)." : "")
        + "\nThe player count follows the active slots, the seed picks the layout.";

    private static string ClimateTip(ClimateMode mode)
    {
        foreach (var c in Climates)
            if (c.Mode == mode) return c.Tip;
        return mode.ToString();
    }

    private void RebuildSlots()
    {
        _classRow.Visible = GeneratedMode is not null;
        _islandsRow.Visible = GeneratedMode is not null;
        _climateRow.Visible = GeneratedMode is not null;
        _sharedRow.Visible = GeneratedMode is not null && MaxClass == IslandSizeClass.Huge;
        foreach (var c in _slotBox.GetChildren()) c.QueueFree();
        _slots.Clear();
        var count = GeneratedMode is null ? Math.Max(2, EmbeddedMap.StartPositions.Count) : ProceduralMaps.IslesMaxPlayers;
        // No validation while the slots are half built: intermediate player counts would start map generations.
        _syncing = true;
        try
        {
            for (var i = 0; i < count; i++) AddSlot(i);
        }
        finally
        {
            _syncing = false;
        }
        Validate();
    }

    private void AddSlot(int index)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var label = UiTheme.Label($"{index + 1}", 14);
        label.CustomMinimumSize = new Vector2(SlotColumnWidths[0], 0);
        row.AddChild(label);

        OptionButton kind;
        if (index == 0 && !Multiplayer)
        {
            kind = Options(["You"]);
            kind.Disabled = true;
        }
        else
        {
            // Default: one opponent (AI in singleplayer), two player slots when hosting, remaining slots closed.
            var def = index == 1 || (index == 0 && Multiplayer) ? 0 : 2;
            kind = Options(KindNames, def);
        }
        kind.CustomMinimumSize = new Vector2(SlotColumnWidths[1], 0);
        row.AddChild(kind);

        var defaultName = index == 0 ? AppSettings.EffectivePlayerName(SteamManager.PersonaName) : $"Player {index + 1}";
        var name = new LineEdit
        {
            Text = defaultName, CustomMinimumSize = new Vector2(SlotColumnWidths[2], 0), MaxLength = 24,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        row.AddChild(name);
        var color = Options(Enumerable.Range(0, Colors.Length).Select(ColorName), index % Colors.Length);
        color.CustomMinimumSize = new Vector2(SlotColumnWidths[3], 0);
        for (var c = 0; c < Colors.Length; c++) color.SetItemIcon(c, Swatch(Colors[c]));
        row.AddChild(color);
        var team = Spin(1, ProceduralMaps.IslesMaxPlayers, index + 1);
        team.CustomMinimumSize = new Vector2(SlotColumnWidths[4], 0);
        row.AddChild(team);
        var diff = Compact(Options(_difficulties.Select(d => d.Implemented ? d.Name : $"{d.Name} *"),
            Math.Max(0, _difficulties.FindIndex(d => d.Id == Content.Balance.DefaultAiDifficultyId))));
        diff.CustomMinimumSize = new Vector2(SlotColumnWidths[5], 0);
        // Keeps the columns aligned while the difficulty is hidden for non-AI slots.
        var diffCell = new Control { CustomMinimumSize = new Vector2(SlotColumnWidths[5], 0) };
        diffCell.AddChild(diff);
        diff.SetAnchorsPreset(LayoutPreset.FullRect);
        row.AddChild(diffCell);
        var seat = MenuButton("Take", () => SeatPressed(index), "Play in this slot", 28);
        seat.CustomMinimumSize = new Vector2(SlotColumnWidths[6], 28);
        var seatCell = new Control { CustomMinimumSize = new Vector2(SlotColumnWidths[6], 0) };
        seatCell.AddChild(seat);
        seat.SetAnchorsPreset(LayoutPreset.FullRect);
        seat.Visible = false;
        row.AddChild(seatCell);
        _slotBox.AddChild(row);
        var note = Note("");
        _slotBox.AddChild(note);

        var slot = new SlotRow { Kind = kind, Name = name, Color = color, Team = team, Difficulty = diff, Note = note, Seat = seat };
        _slots.Add(slot);
        kind.ItemSelected += _ => SyncSlot(slot, index);
        diff.ItemSelected += _ => SyncSlot(slot, index);
        color.ItemSelected += c => ColorPicked(index, c);
        name.TextChanged += text =>
        {
            if (KindOf(index) == SlotKind.Ai) slot.AiName = text;
            Validate();
        };
        SyncSlot(slot, index);
    }

    private SlotKind KindOf(int index)
    {
        if (index == 0 && !Multiplayer) return SlotKind.Human;
        var text = KindNames[Math.Clamp(_slots[index].Kind.Selected, 0, KindNames.Length - 1)];
        return text switch
        {
            "AI" => SlotKind.Ai,
            "Open" => SlotKind.Open,
            "Player" => SlotKind.Human,
            _ => SlotKind.Closed,
        };
    }

    private void SyncSlot(SlotRow slot, int index)
    {
        var kind = KindOf(index);
        var active = kind is SlotKind.Human or SlotKind.Ai;
        var editable = !_settingsLocked;
        slot.Difficulty.Visible = kind == SlotKind.Ai;
        slot.Name.Editable = editable && (Multiplayer ? kind == SlotKind.Ai : index == 0 || kind == SlotKind.Ai);
        slot.Name.Modulate = active ? Godot.Colors.White : new Color(1, 1, 1, 0.4f);
        slot.Team.Editable = active && editable;
        if (Multiplayer)
        {
            slot.Name.Text = kind switch
            {
                SlotKind.Human => SeatLabel(index),
                SlotKind.Ai => slot.AiName ?? $"AI {index}",
                _ => "(closed)",
            };
        }
        else if (index > 0 && kind == SlotKind.Ai && slot.Name.Text.StartsWith("Player", StringComparison.Ordinal))
        {
            slot.Name.Text = $"AI {index}";
        }
        var choice = _difficulties[Math.Clamp(slot.Difficulty.Selected, 0, _difficulties.Count - 1)];
        slot.Note.Text = kind switch
        {
            SlotKind.Ai when choice.Note is not null => $"Slot {index + 1}: {choice.Name} - {choice.Note}",
            SlotKind.Open => $"Slot {index + 1}: open (no player in singleplayer)",
            _ => "",
        };
        slot.Note.Visible = slot.Note.Text.Length > 0;
        SyncSeatButton(index);
        SyncColorControls();
        Validate();
    }

    private void SyncTreasury()
    {
        var c = Content.StartingConditions[Math.Clamp(_start.Selected, 0, Content.StartingConditions.Count - 1)];
        if (!_treasuryOverride.ButtonPressed) _treasury.Value = c.Treasury;
        Validate();
    }

    private void SyncPirates()
    {
        var off = _pirates.Selected == 0 || _peaceful.ButtonPressed;
        _pirateReturns.Disabled = off;
        _pirateReturnLimit.Editable = !off && _pirateReturns.Selected == 1;
    }

    private void SyncVictory()
    {
        var v = Content.VictoryConditions[Math.Clamp(_victory.Selected, 0, Content.VictoryConditions.Count - 1)];
        var hasTarget = v.Type != VictoryType.None;
        _target.Editable = hasTarget;
        _target.GetParent<Control>().Visible = hasTarget;
        if (hasTarget && v.DefaultTarget > 0) _target.Value = v.DefaultTarget;
        Validate();
    }

    public MatchConfig BuildConfig()
    {
        var victory = Content.VictoryConditions[Math.Clamp(_victory.Selected, 0, Content.VictoryConditions.Count - 1)];
        var start = Content.StartingConditions[Math.Clamp(_start.Selected, 0, Content.StartingConditions.Count - 1)];
        var speeds = Content.Balance.GameSpeeds.Where(s => s > 0).ToList();
        var config = new MatchConfig
        {
            MapId = MapId,
            Seed = (ulong)_seed.Value,
            StartingConditionsId = start.Id,
            StartingTreasuryOverride = _treasuryOverride.ButtonPressed ? (int)_treasury.Value : null,
            InitialSpeed = speeds[Math.Clamp(_speed.Selected, 0, speeds.Count - 1)],
            VictoryConditionId = victory.Id,
            VictoryTargetOverride = victory.Type != VictoryType.None && (int)_target.Value != victory.DefaultTarget ? (int)_target.Value : null,
            DisastersEnabled = _disasters.ButtonPressed,
            PeacefulMode = _peaceful.ButtonPressed,
            PirateMode = (PirateMode)Math.Clamp(_pirates.Selected, 0, 2),
            PirateReturns = _pirateReturns.Selected == 0 ? PirateReturns.Always : PirateReturns.Limited,
            PirateReturnLimit = (int)_pirateReturnLimit.Value,
            NativeMode = (NativeMode)Math.Clamp(_natives.Selected, 0, (int)NativeMode.Many),
            DisconnectPolicy = _onDisconnect?.Selected == 1 ? DisconnectPolicy.KeepRunning : DisconnectPolicy.PauseAndWait,
            DevMode = MatchLauncher.DevBuild,
            IsMultiplayer = Multiplayer,
            HostPlayerId = Multiplayer ? 1 : 0,
        };
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            var kind = KindOf(i);
            var typed = s.Name.Text.Trim();
            config.Slots.Add(new PlayerSlotConfig
            {
                SlotIndex = i,
                Kind = kind,
                Name = kind switch
                {
                    SlotKind.Ai => typed.Length > 0 ? typed : $"AI {i}",
                    SlotKind.Human when i == 0 && !Multiplayer => typed.Length > 0 ? typed : $"Player {i + 1}",
                    _ => $"Player {i + 1}",
                },
                Color = Colors[Math.Clamp(s.Color.Selected, 0, Colors.Length - 1)],
                Team = (int)s.Team.Value,
                AiDifficultyId = _difficulties[Math.Clamp(s.Difficulty.Selected, 0, _difficulties.Count - 1)].Id,
            });
        }
        return config;
    }

    private void Validate()
    {
        if (_errors is null || _slots.Count == 0 || _victory is null || _syncing) return;
        string? id = GeneratedMode is null ? EmbeddedMap.Id : ResolveSpec() is { } spec ? ProceduralMaps.IslesMapId(spec) : null;
        MapId = id ?? "";
        RefreshMap(id);
        // While the preview generates, FindMap would block on the generator lock: validate once it is done.
        var generating = id is not null && id != _resolvedId;
        var errors = id is null ? [_specError ?? "Invalid map settings."]
            : generating ? []
            : _save is not null ? []
            : _resolvedMap is null ? ["No valid map for this seed. Pick another seed."]
            : MatchFactory.Validate(Content, BuildConfig());
        if (Multiplayer && _save is null && !BuildConfig().Slots.Any(s => s.Kind == SlotKind.Human))
            errors.Add("Add at least one \"Player\" slot (you need one yourself).");
        _errors.Text = string.Join("\n", errors);
        _errors.Visible = errors.Count > 0;
        _startButton.Disabled = _mode == MatchSetupMode.LobbyGuest ? !GuestSeated : errors.Count > 0 || generating;
        if (errors.Count == 0 && !generating) PublishLobbyConfig();
    }

    private void StartMatch()
    {
        if (_save is not null || _host is not null)
        {
            if (_host is null) OpenLobby();
            else StartFromLobby();
            return;
        }
        var config = BuildConfig();
        var errors = MatchFactory.Validate(Content, config);
        if (errors.Count > 0)
        {
            ShowStatus(string.Join(" ", errors));
            return;
        }
        if (_mode == MatchSetupMode.Singleplayer)
        {
            MatchLauncher.StartLocal(GetTree(), MatchFactory.Create(Content, config));
            return;
        }
        OpenLobby();
    }

    private static ImageTexture Swatch(string hex)
    {
        var img = Image.CreateEmpty(14, 14, false, Image.Format.Rgba8);
        img.Fill(Color.FromHtml(hex));
        return ImageTexture.CreateFromImage(img);
    }
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

public enum MatchSetupMode
{
    Singleplayer,
    /// <summary>Direct connect host: opens a TCP lobby (DD-079), open player slots are taken by lobby members.</summary>
    DirectHost,
    SteamHost,
    /// <summary>Connected guest in someone else's lobby: settings are read-only text.</summary>
    LobbyGuest,
}

/// <summary>Singleplayer match setup and the multiplayer lobby (Penpot frames 07 to 10, 21:9 and 1280 x 720 lobby).
/// One layout for both: players table, map panel and rules panel. Singleplayer shows Players and Map left and Rules
/// right. The lobby shows Players and Chat left and a Map / Rules tab panel right; on 21:9 screens at least 2200 px
/// wide the chat becomes a fixed 400 px side panel. Pages never scroll: the slot list, the chat log and the rules
/// scroll inside their panels. Builds a <see cref="MatchConfig"/>, validates it with <see cref="MatchFactory.Validate"/>
/// and starts the match (singleplayer) or the lobby start confirmation (host).</summary>
public sealed partial class MatchSetupScreen : MenuScreen
{
    /// <summary>Display names of <see cref="MatchConfigs.PlayerColors"/> (same order, 10 colours).</summary>
    private static readonly string[] ColorNames = ["Blue", "Red", "Green", "Yellow", "Purple", "Teal", "Orange", "White", "Pink", "Brown"];
    private static string[] Colors => MatchConfigs.PlayerColors;
    private static string ColorName(int i) => i >= 0 && i < ColorNames.Length ? ColorNames[i] : $"Colour {i + 1}";
    private static Color ColorOf(int i) => Color.FromHtml(Colors[Math.Clamp(i, 0, Colors.Length - 1)]);

    /// <summary>Captains for new AI opponents, picked by slot so names stay stable while the setup is open.</summary>
    private static readonly string[] AiNames =
        ["Admiral Hood", "Lady Wren", "Sir Fenwick", "Lady Leona", "Captain Marlow", "Baron Ashby", "Commodore Vane", "Dame Holloway", "Master Corbin", "Lady Brandt"];

    /// <summary>Map side above which the info warns about a slower start (DD-019).</summary>
    private const int LargeMapSide = 600;

    /// <summary>21:9: the chat becomes a side panel from this width (UI px) on (README rule 10).</summary>
    private const float WideFrom = 2200;
    private const float ChatSideWidth = 400;

    private readonly MatchSetupMode _mode;
    private readonly int _port;
    private ContentDatabase Content => MatchLauncher.Content;
    private List<MapDefinition> _maps = [];
    private List<AiDifficultyChoice> _difficulties = [];

    /// <summary>Generated archipelagos listed after the embedded maps (DD-016, DD-019). The first one is
    /// preselected in a new match (DD-164).</summary>
    private static readonly (IslesMode Mode, string Label)[] Generated =
    [
        (IslesMode.Random, "Generated isles (random)"),
        (IslesMode.Fair, "Generated isles (fair)"),
    ];

    /// <summary>True while controls are set from code (no nested <see cref="Validate"/>).</summary>
    private bool _syncing;
    private bool _built;

    /// <summary>Validation result of the current settings (empty = ok).</summary>
    private List<string> _errors = [];
    private bool _generating;

    public MatchSetupScreen(MatchSetupMode mode, int port = 0)
    {
        _mode = mode;
        _port = port;
    }

    private bool IsLobbyMode => _mode != MatchSetupMode.Singleplayer;
    private bool IsGuest => _mode == MatchSetupMode.LobbyGuest;
    private bool IsHost => _mode is MatchSetupMode.DirectHost or MatchSetupMode.SteamHost;

    /// <inheritdoc/>
    public override string Title => IsLobbyMode ? LobbyTitle() : "Singleplayer";

    /// <inheritdoc/>
    public override string? Breadcrumb => IsLobbyMode ? "Multiplayer" : "Main menu";

    /// <inheritdoc/>
    public override string BackText => _mode switch
    {
        MatchSetupMode.Singleplayer => "Back",
        MatchSetupMode.LobbyGuest => "Leave lobby",
        _ => "Close lobby",
    };

    /// <summary>21:9 lobby with the chat as a side panel.</summary>
    private bool Wide => IsLobbyMode && Size.X >= WideFrom && AppSettings.WideLayout == WideScreenLayout.Edges;

    /// <inheritdoc/>
    protected override float ColumnMaxWidth => Wide ? MaxContentWidth + ChatSideWidth + UiTokens.S24 : MaxContentWidth;

    // ---- Layout --------------------------------------------------------------------------------------

    private HBoxContainer _columns = null!;
    private VBoxContainer _leftCol = null!;
    /// <summary>Players above Map (singleplayer only).</summary>
    private SetupColumn? _setupColumn;
    private PanelContainer? _chatSide;
    private bool _wideApplied;

    protected override void Build()
    {
        _maps = Content.Maps.ToList();
        _difficulties = MatchFactory.AiDifficulties(Content);
        InitSlots();

        BuildSettings();
        BuildPlayers();
        if (IsLobbyMode) BuildChat();

        // Frame 07/08: panels start 47 px under the title.
        Body.AddChild(Ui.Gap(0, 8));
        _columns = Ui.HBox(UiTokens.S24);
        _columns.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(_columns);
        _leftCol = Ui.VBox(UiTokens.S16);
        _leftCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _leftCol.SizeFlagsStretchRatio = 940;
        _columns.AddChild(_leftCol);
        Control right;
        if (IsLobbyMode)
        {
            _leftCol.AddChild(_playersPanel);
            _playersPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
            _playersPanel.SizeFlagsStretchRatio = 480;
            _chatPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
            _chatPanel.SizeFlagsStretchRatio = 296;
            _leftCol.AddChild(_chatPanel);
            right = _tabsPanel;
        }
        else
        {
            _setupColumn = new SetupColumn(_playersPanel, _mapPanel, UiTokens.S16);
            _leftCol.AddChild(_setupColumn);
            right = _rulesPanel;
        }
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        right.SizeFlagsStretchRatio = 636;
        right.SizeFlagsVertical = SizeFlags.ExpandFill;
        _columns.AddChild(right);
        if (IsLobbyMode)
        {
            _chatSide = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(ChatSideWidth, 0), ThemeTypeVariation = UiTheme.ClearPanel };
            _chatSide.AddThemeStyleboxOverride("panel", UiStyles.Empty());
            _columns.AddChild(_chatSide);
        }

        SetPrimary(_mode switch
        {
            MatchSetupMode.Singleplayer => "Start match",
            MatchSetupMode.LobbyGuest => "I'm ready",
            _ => "Start match",
        }, PrimaryPressed);

        _syncing = true;
        try
        {
            SyncClasses(minChanged: true);
            SyncTreasury();
            SyncVictory();
            SyncPirates();
        }
        finally
        {
            _syncing = false;
        }
        _built = true;
        BuildLobby();
        RebuildPlayers();
        RefreshEditability();
        Validate();
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationResized && _built) ApplyWide();
    }

    /// <summary>Moves the chat between the left column and the 21:9 side panel.</summary>
    private void ApplyWide()
    {
        if (!IsLobbyMode || _chatSide is null) return;
        var wide = Wide;
        if (wide == _wideApplied) return;
        _wideApplied = wide;
        _chatPanel.GetParent()?.RemoveChild(_chatPanel);
        if (wide)
        {
            _chatSide.Visible = true;
            _chatSide.AddChild(_chatPanel);
            _chatPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        }
        else
        {
            _chatSide.Visible = false;
            _leftCol.AddChild(_chatPanel);
        }
        _playersPanel.SizeFlagsVertical = SizeFlags.ExpandFill;
        ApplyChatLayout(wide);
    }

    /// <summary>Surface panel (r6, line outline) with a Spectral 20 title, an optional right-aligned note and a
    /// content column. Returns the panel; <paramref name="content"/> fills it.</summary>
    private static PanelContainer TitledPanel(string title, out VBoxContainer content, out KitLabel note, int gap = UiTokens.S12)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusCard, UiTokens.S16, UiTokens.S16));
        content = Ui.VBox(gap);
        panel.AddChild(content);
        var head = Ui.HBox(UiTokens.S12);
        var t = Ui.Text(title, TextStyle.PanelTitle);
        head.AddChild(Ui.Pad(t, 8, 4, 0, 0));
        note = Ui.Text("", TextStyle.Small, UiTokens.Text3, ellipsis: true);
        note.HorizontalAlignment = HorizontalAlignment.Right;
        note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(note);
        content.AddChild(head);
        return panel;
    }

    /// <summary>Two stacked panels that never need more height than their small minimum sizes, so a long players list
    /// cannot push the footer off the screen. The top panel gets up to <see cref="ExtraWanted"/> px more than its
    /// minimum while the bottom one keeps its own, the bottom panel takes the rest.</summary>
    private sealed partial class SetupColumn : Container
    {
        private readonly Control _top, _bottom;
        private readonly int _gap;
        private float _extraWanted;

        public SetupColumn(Control top, Control bottom, int gap)
        {
            _top = top;
            _bottom = bottom;
            _gap = gap;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            AddChild(top);
            AddChild(bottom);
        }

        /// <summary>Height the top panel would like on top of its minimum.</summary>
        public float ExtraWanted
        {
            get => _extraWanted;
            set
            {
                _extraWanted = value;
                QueueSort();
            }
        }

        public override Vector2 _GetMinimumSize()
        {
            var a = _top.GetCombinedMinimumSize();
            var b = _bottom.GetCombinedMinimumSize();
            return new Vector2(Math.Max(a.X, b.X), a.Y + _gap + b.Y);
        }

        public override void _Notification(int what)
        {
            if (what != NotificationSortChildren) return;
            var min = _top.GetCombinedMinimumSize().Y;
            var room = Size.Y - _gap - _bottom.GetCombinedMinimumSize().Y;
            var top = Math.Max(min, Math.Min(min + _extraWanted, room));
            FitChildInRect(_top, new Rect2(0, 0, Size.X, top));
            FitChildInRect(_bottom, new Rect2(0, top + _gap, Size.X, Math.Max(0, Size.Y - top - _gap)));
        }
    }

    // ---- Primary and footer ------------------------------------------------------------------------

    private void PrimaryPressed()
    {
        switch (_mode)
        {
            case MatchSetupMode.Singleplayer: StartMatch(); break;
            case MatchSetupMode.LobbyGuest: ToggleReady(); break;
            default:
                if (!LobbyOpen && !DemoActive) OpenLobby();
                else OpenStartDialog();
                break;
        }
    }

    /// <summary>Primary label, kind and disabled reason plus the footer note (rule 2: the reason sits next to a
    /// disabled primary).</summary>
    private void RefreshPrimary()
    {
        if (PrimaryButton is not { } primary) return;
        string? reason = _generating ? "The map is still being drawn." : _errors.FirstOrDefault();
        switch (_mode)
        {
            case MatchSetupMode.Singleplayer:
                UpdatePrimary("Start match", PrimaryPressed, reason);
                SetFooterNote(reason ?? "", UiTokens.Text2);
                break;
            case MatchSetupMode.LobbyGuest:
                RefreshGuestPrimary();
                break;
            default:
                if (!LobbyOpen && !DemoActive)
                {
                    UpdatePrimary("Open lobby", PrimaryPressed);
                    if (_lobbyError is { } err) ShowStatus(err);
                    break;
                }
                if (reason is null && HostStartBlocker() is { } blocker) reason = blocker;
                UpdatePrimary("Start match", PrimaryPressed, reason);
                SetFooterNote(reason ?? HostSummaryLine(), reason is null ? UiTokens.Text2 : UiTokens.Warning);
                break;
        }
        primary.Kind = ButtonKind.Primary;
        if (IsGuest && GuestSeated && Me?.IsReady == true) primary.Kind = ButtonKind.Secondary;
    }

    private void StartMatch()
    {
        var config = BuildConfig();
        var errors = MatchFactory.Validate(Content, config);
        if (errors.Count > 0)
        {
            ShowStatus(string.Join(" ", errors));
            return;
        }
        if (MenuDemo.Active) return;
        LoadingScreen.Open(GetTree()); // a generated map takes a moment
        MatchLauncher.StartLocal(GetTree(), MatchFactory.Create(Content, config));
    }

    // ---- Config --------------------------------------------------------------------------------------

    /// <summary>Map id of the current settings (updated by <see cref="Validate"/>); empty when the generated
    /// settings have no valid map.</summary>
    private string MapId { get; set; } = "";

    public MatchConfig BuildConfig()
    {
        var victory = SelectedVictory;
        var conditions = Content.StartingConditions;
        var custom = _resources.Selected >= conditions.Count;
        var start = conditions[custom ? 0 : Math.Clamp(_resources.Selected, 0, conditions.Count - 1)];
        var speeds = Speeds;
        var config = new MatchConfig
        {
            MapId = MapId,
            Seed = (ulong)SeedValue,
            StartingConditionsId = start.Id,
            StartingTreasuryOverride = custom ? TreasuryValue : null,
            InitialSpeed = speeds[Math.Clamp(_speed.Selected, 0, speeds.Count - 1)],
            VictoryConditionId = victory.Id,
            VictoryTargetOverride = victory.HasTarget && _target.Value != victory.DefaultTarget ? _target.Value : null,
            DisastersEnabled = _disasters.ButtonPressed,
            PeacefulMode = _peaceful.ButtonPressed,
            PirateMode = (PirateMode)Math.Clamp(_pirates.Selected, 0, 2),
            PirateReturns = _pirateReturns.Selected <= 0 ? PirateReturns.Always : PirateReturns.Limited,
            PirateReturnLimit = Math.Clamp(_pirateReturns.Selected <= 0 ? MatchConfig.DefaultPirateReturnLimit : _pirateReturns.Selected,
                MatchConfig.MinPirateReturnLimit, MatchConfig.MaxPirateReturnLimit),
            NativeMode = (NativeMode)Math.Clamp(_natives.Selected, 0, (int)NativeMode.Many),
            DisconnectPolicy = _onDisconnect?.Selected == 1 ? DisconnectPolicy.KeepRunning : DisconnectPolicy.PauseAndWait,
            DevMode = MatchLauncher.DevBuild,
            IsMultiplayer = IsLobbyMode,
            HostPlayerId = IsLobbyMode ? 1 : 0,
        };
        foreach (var s in _slots)
        {
            var typed = s.Name.Trim();
            config.Slots.Add(new PlayerSlotConfig
            {
                SlotIndex = s.Index,
                Kind = s.Kind,
                Name = s.Kind switch
                {
                    SlotKind.Ai => typed.Length > 0 ? typed : AiName(s.Index),
                    SlotKind.Human when !IsLobbyMode => typed.Length > 0 ? typed : "Player",
                    _ => $"Player {s.Index + 1}",
                },
                Color = Colors[Math.Clamp(s.Color, 0, Colors.Length - 1)],
                Team = s.Team,
                AiDifficultyId = _difficulties[Math.Clamp(s.Difficulty, 0, _difficulties.Count - 1)].Id,
            });
        }
        return config;
    }

    private void Validate()
    {
        if (!_built || _syncing) return;
        string? id = GeneratedMode is null ? EmbeddedMap.Id : ResolveSpec() is { } spec ? ProceduralMaps.IslesMapId(spec) : null;
        MapId = id ?? "";
        RefreshMap(id);
        // While the preview generates, FindMap would block on the generator lock: validate once it is done.
        _generating = id is not null && id != _resolvedId;
        var errors = id is null ? [_specError ?? "These map settings are not possible."]
            : _generating ? []
            : IsSaveLobby ? []
            : _resolvedMap is null ? ["This seed gives no valid map. Pick another seed."]
            : MatchFactory.Validate(Content, BuildConfig()).Select(Plain).ToList();
        if (IsHost && !IsSaveLobby && !_slots.Any(s => s.Kind == SlotKind.Human))
            errors.Add("Add at least one open player slot. You need one yourself.");
        _errors = errors;
        RefreshMapInfo();
        RefreshMarks();
        RefreshPlayersNote();
        RefreshReadOnly();
        RefreshPrimary();
        if (errors.Count == 0 && !_generating) PublishLobbyConfig();
    }

    /// <summary>Player-facing copy of a rule text from the simulation: no dashes or semicolons (README rule 4).</summary>
    private static string Plain(string text) => text.Replace("–", " to ").Replace("—", ", ").Replace(";", ",");

    // ---- Map preview ---------------------------------------------------------------------------------

    private string? _resolvedId;
    private MapDefinition? _resolvedMap;
    private MapPreview.Result? _resolvedPreview;
    /// <summary>Map id the setup currently wants (null = no valid generated spec); differs from
    /// <see cref="_resolvedId"/> while the preview is generating.</summary>
    private string? _wantedId;
    private Task<MapPreview.Result>? _previewTask;
    private string? _previewTaskId;

    /// <summary>Shows the preview for <paramref name="id"/>. Generated maps take up to 1.5 s, so the map is generated
    /// on a background task (<see cref="ContentDatabase.FindMap"/> is lock-safe and caches it); <see cref="Tick"/>
    /// applies the result. One generation runs at a time, the latest wanted id follows.</summary>
    private void RefreshMap(string? id)
    {
        _wantedId = id;
        if (id is null)
        {
            _preview.ShowMessage("No map for these settings");
            _resolvedId = null;
            _resolvedMap = null;
            _resolvedPreview = null;
            return;
        }
        if (id == _resolvedId) return;
        _preview.ShowBusy("Drawing the map");
        if (_previewTask is null) StartPreview(id);
    }

    private void StartPreview(string id)
    {
        var content = Content;
        _previewTaskId = id;
        _previewTask = Task.Run(() => MapPreview.Build(content, id));
    }

    /// <summary>Applies a finished preview generation and starts the next one if the settings changed meanwhile.</summary>
    public override void Tick(double delta)
    {
        LobbyTick(delta);
        if (_previewTask is not { IsCompleted: true } task) return;
        var id = _previewTaskId!;
        _previewTask = null;
        _previewTaskId = null;
        if (id != _wantedId) { } // settings changed meanwhile: the map is cached, Validate starts the wanted one
        else if (task.IsCompletedSuccessfully) ApplyPreview(task.Result);
        else
        {
            GD.PushWarning($"Map preview for {id} failed: {task.Exception?.GetBaseException().Message}");
            ApplyPreview(MapPreview.Result.Empty(id));
        }
        Validate();
    }

    private void ApplyPreview(MapPreview.Result r)
    {
        _resolvedId = r.Id;
        _resolvedMap = r.Map;
        _resolvedPreview = r;
        _preview.ShowResult(r);
    }

    /// <summary>Start harbours in player colours: the k-th active slot gets the k-th start position (as
    /// <c>GameSimulation.CreateNew</c> assigns them). Open lobby slots are white, unused starts grey.</summary>
    private void RefreshMarks()
    {
        if (_resolvedPreview is not { Map: not null } r) return;
        var colors = new List<Color?>();
        foreach (var s in _slots)
        {
            if (s.Kind is not (SlotKind.Human or SlotKind.Ai)) continue;
            var open = IsLobbyMode && s.Kind == SlotKind.Human && Occupant(s.Index) is null;
            colors.Add(open ? null : ColorOf(s.Color));
        }
        while (colors.Count < r.Starts.Count) colors.Add(UiTokens.Hex("3A4A52"));
        _preview.SetMarks(colors);
    }
}

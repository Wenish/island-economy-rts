using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Map and rules settings of the match setup: the controls, their mechanic tooltips (tooltip catalog, checked
/// against the simulation rules) and the read-only text guests and saved matches see instead of disabled inputs.</summary>
public sealed partial class MatchSetupScreen
{
    private static readonly CultureInfo En = CultureInfo.InvariantCulture;

    /// <summary>Island size classes for generated maps (DD-019): smallest Tiny/Small/Medium/Large, largest
    /// Small/Medium/Large/Huge, smallest &lt;= largest. Shared start only with largest = Huge.</summary>
    private static readonly IslandSizeClass[] MinClasses = [IslandSizeClass.Tiny, IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large];
    private static readonly IslandSizeClass[] MaxClasses = [IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large, IslandSizeClass.Huge];

    /// <summary>DD-039 climate modes for generated maps.</summary>
    private static readonly (ClimateMode Mode, string Label)[] Climates =
    [
        (ClimateMode.NorthSouth, "North / South"),
        (ClimateMode.Random, "Random"),
        (ClimateMode.Fair, "Fair"),
    ];

    /// <summary>One label / control row. Locked rows hide the control and show <see cref="Value"/> as text.</summary>
    private sealed class SettingRow
    {
        public required string Label;
        public required HBoxContainer Row;
        public required Control Editor;
        public required KitLabel Value;
        public required Func<string> ReadOnly;
        /// <summary>Only shown when this returns true (generated map rows).</summary>
        public Func<bool>? Shown;
    }

    private readonly List<SettingRow> _settingRows = [];

    // Map
    private Dropdown _map = null!;
    private NumberEdit _seed = null!;
    private KitButton _newSeed = null!;
    private ToggleSwitch _islandsAuto = null!;
    private Stepper _islands = null!;
    private Dropdown _minClass = null!, _maxClass = null!;
    private ToggleSwitch _shared = null!;
    private SettingRow _sharedRow = null!;
    private KitLabel _sharedNote = null!;
    private Dropdown _climate = null!;
    private MapPreviewBox _preview = null!;
    private KitLabel _mapInfoTitle = null!, _mapInfoDetail = null!, _mapInfoNote = null!;
    private string _specNote = "";
    private string? _specError;

    // Rules
    private Dropdown _resources = null!;
    private NumberEdit _treasury = null!;
    private SettingRow _treasuryRow = null!;
    private SegmentedControl _speed = null!;
    private Dropdown _victory = null!;
    private KitLabel _victoryNote = null!;
    private Stepper _target = null!;
    private KitLabel _targetUnit = null!;
    private Dropdown _pirates = null!, _pirateReturns = null!, _natives = null!;
    private ToggleSwitch _disasters = null!, _peaceful = null!;
    private Dropdown? _onDisconnect;
    private Stepper? _maxConnections;
    private KitLabel? _guestRulesNote;

    // Panels
    private PanelContainer _mapPanel = null!;
    private PanelContainer _rulesPanel = null!;
    private PanelContainer _tabsPanel = null!;
    private TabStrip? _tabs;

    private List<int> Speeds => Content.Balance.GameSpeeds.Where(s => s > 0).ToList();
    private VictoryConditionDefinition SelectedVictory =>
        Content.VictoryConditions[Math.Clamp(_victory.Selected, 0, Content.VictoryConditions.Count - 1)];

    private int SeedValue => _seed.Value;
    private int TreasuryValue => _treasury.Value;

    private static int RandomSeed() => (int)GD.RandRange(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed);

    // ---- Tooltips (tooltip catalog, checked against the rules in Simulation) -------------------------

    private TooltipSpec MapTip()
    {
        var fixedMaps = string.Join(" ", _maps.Select(m =>
            $"{m.Name} is a fixed {m.Width} x {m.Height} map for up to {m.StartPositions.Count} players."));
        return new TooltipSpec("Map",
            fixedMaps + " Generated maps build a new archipelago from the seed. Fair gives every start comparable land, random does not.",
            $"Default: Generated isles (random). Generated maps: 1 to {ProceduralMaps.IslesMaxPlayers} players");
    }

    private static readonly TooltipSpec SeedTip = new("Seed",
        "The number a generated map is built from. Same seed and settings always give the same islands, so you can share a map you liked.",
        $"{ProceduralMaps.IslesMinSeed} to {ProceduralMaps.IslesMaxSeed.ToString("N0", En)}");

    private static readonly TooltipSpec IslandsTip = new("Islands",
        $"Auto picks the island count from the player count (solo {ProceduralMaps.AutoIslands(1)}, 4 players {ProceduralMaps.AutoIslands(4)}, "
        + $"10 players {ProceduralMaps.AutoIslands(10)}). Turn Auto off to set it yourself.",
        $"{ProceduralMaps.IslesMinIslands} to {ProceduralMaps.IslesMaxIslands}. Fair maps for 2 to 4 players snap to multiples of 2 or 4.");

    private static readonly TooltipSpec SizesTip = new("Island sizes",
        "Smallest and largest island on the map. Bigger islands fit longer production chains, but there are fewer of them.",
        "Shared start needs Huge as largest size");

    private static readonly TooltipSpec SharedTip = new("Shared start",
        "Players start on shared huge mainlands, up to 4 per island, with harbours far apart.",
        "Needs Huge islands and at least 2 players. Fair maps with more than 4 players need an even count.");

    // DD-039: plantation crops by climate, grain is independent of it (DD-025).
    private static readonly TooltipSpec ClimateTip = new("Climate",
        "Decides which plantation crops grow where. North / South puts tobacco, grapes and sugarcane in the north and cocoa, cotton "
        + "and spices in the south. Fair gives every player each crop at a similar distance, Random places them freely.",
        "Default: North / South. Grain does not depend on the climate.");

    private TooltipSpec ResourcesTip()
    {
        string Describe(StartingConditionsDefinition c)
        {
            var cargo = c.ShipCargo.GroupBy(x => x.Resource).Select(g =>
                $"{g.Sum(x => x.Amount)} {(Content.FindResource(g.Key)?.Name ?? g.Key).ToLowerInvariant()}").ToList();
            return $"{c.Name}: {c.Treasury.ToString("N0", En)} coins with {JoinAnd(cargo)}.";
        }
        return new TooltipSpec("Resources",
            "Coins and cargo on your starting ship. " + string.Join(" ", Content.StartingConditions.Select(Describe)),
            $"Custom: {Content.StartingConditions[0].Name} cargo, treasury from 0 to 1,000,000");
    }

    private TooltipSpec SpeedTip() => new("Game speed",
        "Simulation speed for the whole match. In multiplayer everyone plays at the same speed.",
        JoinOr(Speeds.Select(s => $"{s}x").ToList()));

    private TooltipSpec VictoryTip() => new("Victory mode",
        string.Join("\n", Content.VictoryConditions.Select(v => $"{VictoryText.Name(v)}: {VictoryText.Description(v)}")),
        "Default: Continuous. The winner's team wins too.");

    private TooltipSpec TargetTip(VictoryConditionDefinition v)
    {
        if (!v.HasTarget) return new TooltipSpec("Target", NoTargetText(v) + ".");
        var (min, max, step) = VictoryText.TargetRange(v);
        var body = $"The first player to reach this many {VictoryText.Unit(Content, v)} wins."
            + (VictoryText.HasHigherTier(Content, v) ? " Residents of higher tiers count too." : "")
            + (v.Type == VictoryType.Wealth ? " The target must be above the starting treasury." : "");
        return new TooltipSpec("Target", body,
            $"{VictoryText.Number(min)} to {VictoryText.Number(max)}, steps of {VictoryText.Number(step)}. Default: {VictoryText.Number(v.DefaultTarget)}");
    }

    private static string NoTargetText(VictoryConditionDefinition v) =>
        v.Type == VictoryType.Military ? "None, the last side standing wins" : "None, the game is endless";

    /// <summary>DD-134: every condition with a short note; Military is off in a peaceful match.</summary>
    private IEnumerable<DropdownItem> VictoryItems() => Content.VictoryConditions.Select(v =>
        v.Type == VictoryType.Military && _peaceful.ButtonPressed
            ? new DropdownItem(VictoryText.Name(v), "Not in peaceful mode", true)
            : new DropdownItem(VictoryText.Name(v), VictoryText.Note(Content, v)));

    private static readonly TooltipSpec PiratesTip = new("Pirates",
        "Pirate crews build nests, raid ships and coastal buildings. Plague adds one crew and sends bigger fleets.",
        "Off when Peaceful is on");

    // PirateWaveSystem.DefeatWave: a crew returns while DefeatCount < limit, so limit N = N - 1 returns.
    private static readonly TooltipSpec PirateReturnsTip = new("Pirates return",
        "A crew that loses its nest and all its ships comes back after a while and builds a new nest. Up to 2 times means its third defeat is final.",
        "Default: up to 2 times. Off when pirates are off or the match is peaceful.");

    private static readonly TooltipSpec NativesTip = new("Natives",
        "Native villages are self-sufficient and grow on their own. Barter goods with them by ship. War against one tribe does not affect the others.",
        "Off, Few, Normal or Many. Small maps may have none.");

    // DD-049: any finished building except warehouse, roads, bridges, quays and fields can burn.
    private static readonly TooltipSpec DisastersTip = new("Disasters",
        "Fires can break out in finished buildings and spread to their neighbours. Plague breaks out in residences and spreads to houses nearby.",
        "Default: on. Fire stations and doctors keep both in check.");

    private static readonly TooltipSpec PeacefulTip = new("Peaceful",
        "Nobody can declare war, neither players nor AI. Pirates are switched off as well.",
        "Default: off. Natives stay.");

    private static readonly TooltipSpec DisconnectTip = new("On disconnect",
        $"Pause and wait: the match pauses up to {MatchConfig.DefaultDisconnectWaitSeconds} s so a dropped player can reclaim their slot. "
        + "Keep running: the match goes on and they rejoin later.",
        "Default: Pause and wait");

    private static readonly TooltipSpec MaxConnectionsTip = new("Max. connections",
        "Total network seats: players in slots, spectators and you.",
        $"{ProtocolConstants.MinConnections} to {ProtocolConstants.MaxConnections}, never below the current member count");

    internal static readonly TooltipSpec TeamTip = new("Team",
        "Players with the same team number are allies from the start. Give everyone a different number for a free-for-all.",
        $"Teams 1 to {ProceduralMaps.IslesMaxPlayers}");

    // ---- Building --------------------------------------------------------------------------------------

    private void BuildSettings()
    {
        // Map controls
        var mapItems = _maps.Select(m => new DropdownItem(m.Name, $"up to {m.StartPositions.Count}"))
            .Concat(Generated.Select(g => new DropdownItem(g.Label, $"1 to {ProceduralMaps.IslesMaxPlayers}")));
        _map = new Dropdown(mapItems, _maps.Count);
        _map.ItemSelected += _ => MapChanged();
        _seed = new NumberEdit(ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed, RandomSeed());
        _seed.CustomMinimumSize = new Vector2(120, UiTokens.InputHeight);
        _seed.ValueChanged += _ => Validate();
        _newSeed = Ui.Btn("New seed", ButtonKind.Secondary, () => { _seed.Value = RandomSeed(); Validate(); },
            tip: TooltipSpec.Label("Pick a random seed"));
        _newSeed.CustomMinimumSize = new Vector2(140, UiTokens.InputHeight);
        _islandsAuto = Ui.Toggle("Auto", true, on => { _islands.Editable = !on && !_settingsLocked; Validate(); });
        _islands = new Stepper(ProceduralMaps.IslesMinIslands, ProceduralMaps.IslesMaxIslands, 20, 1, 120) { Editable = false };
        _islands.ValueChanged += _ => Validate();
        _minClass = new Dropdown(MinClasses.Select(c => c.ToString()), Array.IndexOf(MinClasses, IslandSizeClass.Small));
        _maxClass = new Dropdown(MaxClasses.Select(c => c.ToString()), Array.IndexOf(MaxClasses, ProceduralMaps.IslesDefaultMaxClass));
        _minClass.ItemSelected += _ => SyncClasses(minChanged: true);
        _maxClass.ItemSelected += _ => SyncClasses(minChanged: false);
        _shared = Ui.Toggle("Off", false, _ => { SyncSharedLabel(); Validate(); });
        _climate = new Dropdown(Climates.Select(c => c.Label), 0);
        _climate.ItemSelected += _ => Validate();
        _preview = new MapPreviewBox(IsLobbyMode ? 260 : MaxPreviewSide);
        _mapInfoTitle = Ui.Text("", TextStyle.SmallStrong, UiTokens.Text);
        _mapInfoTitle.AddThemeFontSizeOverride("font_size", IsLobbyMode ? 15 : 14);
        _mapInfoDetail = Ui.Paragraph("", TextStyle.Secondary, UiTokens.Text2);
        _mapInfoNote = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
        _sharedNote = Ui.Paragraph("Shared start becomes available when the largest island size is Huge.", TextStyle.Small, UiTokens.Text3);
        _sharedNote.HorizontalAlignment = HorizontalAlignment.Center;

        // Rule controls
        var conditions = Content.StartingConditions;
        _resources = new Dropdown(conditions.Select(c => new DropdownItem($"{c.Name} ({c.Treasury.ToString("N0", En)} coins)"))
            .Append(new DropdownItem("Custom treasury")), 0);
        _resources.ItemSelected += _ => SyncTreasury();
        _treasury = new NumberEdit(0, 1_000_000, conditions[0].Treasury, 500) { PlaceholderText = "0 to 1,000,000" };
        _treasury.ValueChanged += _ => Validate();
        var speeds = Speeds;
        _speed = new SegmentedControl(speeds.Select(s => $"{s}x"), Math.Max(0, speeds.IndexOf(Content.Balance.DefaultGameSpeed)), 77);
        _speed.CustomMinimumSize = new Vector2(240, UiTokens.InputHeight);
        _speed.SelectionChanged += _ => Validate();
        _peaceful = Ui.Toggle(PeacefulText(false), false, on => { _peaceful.Text = PeacefulText(on); SyncPirates(); SyncPeacefulVictory(); });
        _victory = new Dropdown(VictoryItems(), 0);
        _victory.ItemSelected += _ => SyncVictory();
        _victoryNote = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
        _target = new Stepper(VictoryText.FallbackMin, VictoryText.FallbackMax, 140, VictoryText.FallbackStep, 180)
        {
            Format = n => n > 0 ? VictoryText.Number(n) : "",
        };
        _target.ValueChanged += _ => Validate();
        _targetUnit = Ui.Text("", TextStyle.Body, UiTokens.Text2, ellipsis: true);
        _targetUnit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pirates = new Dropdown(
        [
            new DropdownItem("Off"), new DropdownItem("Normal"), new DropdownItem("Plague", "1 more crew, bigger fleets"),
        ], 1);
        _pirates.ItemSelected += _ => { SyncPirates(); Validate(); };
        _pirateReturns = new Dropdown(Enumerable.Range(0, MatchConfig.MaxPirateReturnLimit + 1).Select(i => i == 0
            ? "Always" : ReturnsShort(i)), MatchConfig.DefaultPirateReturnLimit);
        _pirateReturns.ItemSelected += _ => Validate();
        _natives = new Dropdown(["Off", "Few", "Normal", "Many"], (int)NativeMode.Normal);
        _natives.ItemSelected += _ => Validate();
        _disasters = Ui.Toggle("Fire and plague", true, on => { _disasters.Text = DisastersText(on); Validate(); });
        if (IsLobbyMode)
        {
            _onDisconnect = new Dropdown([$"Pause up to {MatchConfig.DefaultDisconnectWaitSeconds} s", "Keep running"], 0);
            _onDisconnect.ItemSelected += _ => Validate();
            _maxConnections = new Stepper(ProtocolConstants.MinConnections, ProtocolConstants.MaxConnections, Math.Clamp(InitialMaxConnections,
                ProtocolConstants.MinConnections, ProtocolConstants.MaxConnections), 1, 140);
            _maxConnections.ValueChanged += MaxConnectionsChanged;
        }

        if (IsLobbyMode) BuildTabsPanel();
        else BuildSingleplayerPanels();
    }

    private static string ReturnsShort(int limit) => (limit - 1) switch
    {
        <= 0 => "Never",
        1 => "Once",
        var n => $"Up to {n} times",
    };

    private static string FirstUpper(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string DisastersText(bool on) => on ? "Fire and plague" : "Off, no fire or plague";
    private static string PeacefulText(bool on) => on ? "On, nobody can declare war" : "Off, war can be declared";

    /// <summary>Singleplayer: Map panel (preview left, fields right) and Rules panel with sticky sections.</summary>
    private void BuildSingleplayerPanels()
    {
        _mapPanel = TitledPanel("Map", out var mapContent, out _, UiTokens.S16);
        var row = Ui.HBox(UiTokens.S24);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        mapContent.AddChild(row);
        // The holder is no container: its small minimum lets the panel shrink, the preview follows its height.
        _previewHolder = new Control { CustomMinimumSize = new Vector2(MaxPreviewSide, MinPreviewSide), MouseFilter = MouseFilterEnum.Ignore };
        _previewHolder.AddChild(_preview);
        _previewHolder.Resized += FitSingleplayerPreview;
        row.AddChild(Ui.Pad(_previewHolder, 8, 0, 0, 0));
        var scroll = new ScrollRegion(UiTokens.S12);
        row.AddChild(scroll);
        var fields = scroll.Content;
        AddMapRows(fields, 110, 14, "Sizes");
        fields.AddChild(Ui.Gap(0, 8));
        fields.AddChild(_mapInfoTitle);
        fields.AddChild(_mapInfoDetail);
        fields.AddChild(_mapInfoNote);

        _rulesPanel = TitledPanel("Rules", out var rulesContent, out _, UiTokens.S8);
        var sections = new SectionScroll(8);
        rulesContent.AddChild(sections);
        AddRuleRows(sections);
    }

    private const int MinPreviewSide = 200, MaxPreviewSide = 376;
    private Control _previewHolder = null!;

    /// <summary>Preview side follows the free height of the map panel, smaller with many players or at 1280 x 720.</summary>
    private void FitSingleplayerPreview()
    {
        var side = (int)Math.Clamp(_previewHolder.Size.Y, MinPreviewSide, MaxPreviewSide);
        if (_preview.Side != side)
        {
            _preview.Side = side;
            _previewHolder.CustomMinimumSize = new Vector2(side, MinPreviewSide);
        }
        _preview.Position = Vector2.Zero;
        _preview.Size = new Vector2(side, side);
    }

    /// <summary>Lobby: one panel with Map and Rules tabs. Tab content scrolls under the fixed tabs (08b).</summary>
    private void BuildTabsPanel()
    {
        _tabsPanel = new PanelContainer();
        _tabsPanel.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusCard, UiTokens.S24, 12));
        var col = Ui.VBox(UiTokens.S16);
        _tabsPanel.AddChild(col);
        _tabs = new TabStrip(["Map", "Rules"], 0);
        col.AddChild(_tabs);

        var mapTab = new SectionScroll();
        var top = Ui.HBox(UiTokens.S24);
        top.AddChild(_preview);
        var info = Ui.VBox(UiTokens.S8);
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        info.AddChild(Ui.Gap(0, 2));
        info.AddChild(_mapInfoTitle);
        info.AddChild(_mapInfoDetail);
        info.AddChild(Ui.Gap(0, 22));
        info.AddChild(_mapInfoNote);
        top.AddChild(info);
        mapTab.Scroll.Content.AddChild(top);
        mapTab.Scroll.Content.AddChild(Ui.Gap(0, 12));
        AddMapRows(mapTab.Scroll.Content, 136, 24, "Island sizes");
        mapTab.Scroll.Content.AddChild(Ui.Pad(_sharedNote, 200, 8, 0, 0));
        col.AddChild(mapTab);

        var rulesTab = new SectionScroll { Visible = false };
        _guestRulesNote = Ui.Paragraph("Set by the host. Changes show up here right away and are announced in chat.", TextStyle.Small, UiTokens.Text3);
        _guestRulesNote.Visible = false;
        rulesTab.Scroll.Content.AddChild(_guestRulesNote);
        AddRuleRows(rulesTab);
        col.AddChild(rulesTab);

        _tabs.TabChanged += i =>
        {
            mapTab.Visible = i == 0;
            rulesTab.Visible = i == 1;
        };
    }

    private void AddMapRows(VBoxContainer parent, int labelWidth, int gap, string sizesLabel)
    {
        AddRow(parent, "Map", MapTip(), _map, () => MapLabel(), labelWidth, gap);
        var seedRow = Ui.HBox(12, _seed, _newSeed);
        _seed.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddRow(parent, "Seed", SeedTip, seedRow, () => SeedValue.ToString(En), labelWidth, gap);
        var islands = Ui.HBox(12, _islandsAuto, Ui.Spacer(), _islands);
        _islands.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddRow(parent, "Islands", IslandsTip, islands, () => _islandsAuto.ButtonPressed ? _islandsAuto.Text : _islands.Value.ToString(En),
            labelWidth, gap).Shown = () => GeneratedMode is not null;
        var to = Ui.Text("to", TextStyle.Secondary, UiTokens.Text3);
        to.HorizontalAlignment = HorizontalAlignment.Center;
        to.CustomMinimumSize = new Vector2(24, 0);
        _minClass.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _maxClass.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddRow(parent, sizesLabel, SizesTip, Ui.HBox(8, _minClass, to, _maxClass), () => $"{MinClass} to {MaxClass}",
            labelWidth, gap).Shown = () => GeneratedMode is not null;
        _sharedRow = AddRow(parent, "Shared start", SharedTip, _shared, () => _shared.ButtonPressed ? "On, shared mainlands" : "Off",
            labelWidth, gap);
        _sharedRow.Shown = () => GeneratedMode is not null && MaxClass == IslandSizeClass.Huge;
        AddRow(parent, "Climate", ClimateTip, _climate, () => Climates[Math.Clamp(_climate.Selected, 0, Climates.Length - 1)].Label,
            labelWidth, gap).Shown = () => GeneratedMode is not null;
    }

    private void AddRuleRows(SectionScroll sections)
    {
        const int labelWidth = 136, gap = 24;
        var p = sections.Scroll.Content;
        sections.AddSection("Start");
        AddRow(p, "Resources", ResourcesTip(), _resources, () => _resources.Selected >= Content.StartingConditions.Count
            ? $"Custom ({TreasuryValue.ToString("N0", En)} coins)" : _resources.Items[Math.Max(0, _resources.Selected)].Text, labelWidth, gap);
        _treasuryRow = AddRow(p, "Treasury", null, Ui.HBox(12, _treasury, Ui.Text("coins", TextStyle.Body, UiTokens.Text2)),
            () => $"{TreasuryValue.ToString("N0", En)} coins", labelWidth, gap);
        _treasuryRow.Shown = () => _resources.Selected >= Content.StartingConditions.Count && !_settingsLocked;
        _treasury.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddRow(p, "Game speed", SpeedTip(), Ui.HBox(0, _speed, Ui.Spacer()), () => $"{Speeds[Math.Clamp(_speed.Selected, 0, Speeds.Count - 1)]}x",
            labelWidth, gap);
        sections.AddSection("Victory");
        AddRow(p, "Mode", VictoryTip(), _victory, () => VictoryText.Name(SelectedVictory), labelWidth, gap);
        p.AddChild(Ui.Pad(_victoryNote, labelWidth + 16 + gap, 0, 0, 0));
        AddRow(p, "Target", null, Ui.HBox(16, _target, _targetUnit), () => SelectedVictory.HasTarget
            ? VictoryText.Amount(Content, SelectedVictory, _target.Value) : NoTargetText(SelectedVictory), labelWidth, gap);
        sections.AddSection("World");
        AddRow(p, "Pirates", PiratesTip, _pirates, () => _peaceful.ButtonPressed ? "Off, the match is peaceful"
            : _pirates.Items[Math.Max(0, _pirates.Selected)].Text, labelWidth, gap);
        AddRow(p, "Pirates return", PirateReturnsTip, _pirateReturns, () => _pirateReturns.Disabled ? "No pirates"
            : _pirateReturns.Items[Math.Max(0, _pirateReturns.Selected)].Text, labelWidth, gap);
        AddRow(p, "Natives", NativesTip, _natives, () => _natives.Items[Math.Max(0, _natives.Selected)].Text, labelWidth, gap);
        AddRow(p, "Disasters", DisastersTip, _disasters, () => DisastersText(_disasters.ButtonPressed), labelWidth, gap);
        AddRow(p, "Peaceful", PeacefulTip, _peaceful, () => _peaceful.ButtonPressed ? "On, nobody can declare war" : "Off, war allowed",
            labelWidth, gap);
        if (_onDisconnect is not null && _maxConnections is not null)
        {
            sections.AddSection("Connection");
            AddRow(p, "On disconnect", DisconnectTip, _onDisconnect, () => _onDisconnect.Items[Math.Max(0, _onDisconnect.Selected)].Text,
                labelWidth, gap);
            AddRow(p, "Max. connections", MaxConnectionsTip, Ui.HBox(0, _maxConnections, Ui.Spacer()),
                () => _maxConnections.Value.ToString(En), labelWidth, gap);
        }
    }

    /// <summary>Label (text2 15), info dot with the mechanic tooltip, the control and its read-only text.</summary>
    private SettingRow AddRow(VBoxContainer parent, string label, TooltipSpec? tip, Control editor, Func<string> readOnly, int labelWidth, int gap)
    {
        var row = Ui.HBox(0);
        row.CustomMinimumSize = new Vector2(0, UiTokens.InputHeight);
        var l = Ui.Text(label, TextStyle.Body, UiTokens.Text2, ellipsis: true);
        l.CustomMinimumSize = new Vector2(labelWidth, 0);
        l.SizeFlagsHorizontal = SizeFlags.Fill;
        row.AddChild(l);
        if (tip is not null)
        {
            var dot = new InfoDot(tip) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            row.AddChild(dot);
        }
        else row.AddChild(Ui.Gap(16));
        row.AddChild(Ui.Gap(gap));
        editor.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        editor.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(editor);
        var value = Ui.Text("", TextStyle.Control, UiTokens.Text, ellipsis: true);
        value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        value.Visible = false;
        row.AddChild(value);
        parent.AddChild(row);
        var setting = new SettingRow { Label = label, Row = row, Editor = editor, Value = value, ReadOnly = readOnly };
        _settingRows.Add(setting);
        return setting;
    }

    /// <summary>Editable controls for the host and singleplayer, plain text for guests and saved matches.</summary>
    private void RefreshEditability()
    {
        foreach (var r in _settingRows)
        {
            r.Editor.Visible = !_settingsLocked;
            r.Value.Visible = _settingsLocked;
            r.Row.CustomMinimumSize = new Vector2(0, _settingsLocked ? 36 : UiTokens.InputHeight);
        }
        _newSeed.Visible = !_settingsLocked;
        _islands.Editable = !_settingsLocked && !_islandsAuto.ButtonPressed;
        if (_guestRulesNote is not null)
        {
            _guestRulesNote.Visible = _settingsLocked;
            _guestRulesNote.Text = IsSaveLobby
                ? "Saved match. The rules come from the save and cannot change."
                : "Set by the host. Changes show up here right away and are announced in chat.";
        }
        if (_maxConnections is not null)
        {
            // Guests read the host's limit, saves keep editing it.
            var row = _settingRows.FirstOrDefault(r => r.Editor.IsAncestorOf(_maxConnections));
            if (row is not null)
            {
                row.Editor.Visible = !IsGuest;
                row.Value.Visible = IsGuest;
            }
        }
        RefreshReadOnly();
    }

    /// <summary>Row visibility (generated map rows, custom treasury) and the read-only texts.</summary>
    private void RefreshReadOnly()
    {
        foreach (var r in _settingRows)
        {
            r.Row.Visible = r.Shown?.Invoke() ?? true;
            if (r.Value.Visible) r.Value.Text = r.ReadOnly();
        }
        var generated = GeneratedMode is not null;
        _sharedNote.Visible = generated && MaxClass != IslandSizeClass.Huge && !_settingsLocked;
        _islandsAuto.Text = $"Auto ({_autoIslands})";
    }

    private string MapLabel()
    {
        var i = Math.Clamp(_map.Selected, 0, _map.Items.Count - 1);
        return _map.Items.Count > 0 ? _map.Items[i].Text : "";
    }

    // ---- Map logic --------------------------------------------------------------------------------------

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
    private IslandSizeClass MinClass => MinClasses[Math.Clamp(_minClass.Selected, 0, MinClasses.Length - 1)];
    private IslandSizeClass MaxClass => MaxClasses[Math.Clamp(_maxClass.Selected, 0, MaxClasses.Length - 1)];
    private ClimateMode Climate => Climates[Math.Clamp(_climate.Selected, 0, Climates.Length - 1)].Mode;
    private int _autoIslands = 20;

    private void MapChanged()
    {
        ResizeSlots(SlotCountForMap());
        RebuildPlayers();
        Validate();
    }

    /// <summary>Keeps smallest &lt;= largest by moving the other selector. Shared start only for Huge.</summary>
    private void SyncClasses(bool minChanged)
    {
        if (MinClass > MaxClass)
        {
            if (minChanged) _maxClass.Selected = Array.IndexOf(MaxClasses, MinClass);
            else _minClass.Selected = Array.IndexOf(MinClasses, MaxClass);
        }
        if (MaxClass != IslandSizeClass.Huge) _shared.SetPressedNoSignal(false);
        SyncSharedLabel();
        Validate();
    }

    private void SyncSharedLabel() => _shared.Text = _shared.ButtonPressed ? "On, players share huge mainlands" : "Off";

    private void SyncTreasury()
    {
        var custom = _resources.Selected >= Content.StartingConditions.Count;
        if (!custom) _treasury.Value = Content.StartingConditions[Math.Max(0, _resources.Selected)].Treasury;
        Validate();
    }

    private void SyncPirates()
    {
        var off = _pirates.Selected == 0 || _peaceful.ButtonPressed;
        _pirateReturns.Disabled = off;
        _pirateReturns.TooltipText = off ? (_peaceful.ButtonPressed ? "No pirates in a peaceful match." : "Pirates are off.") : "";
        _pirates.Disabled = _peaceful.ButtonPressed;
        _pirates.TooltipText = _peaceful.ButtonPressed ? "Peaceful matches have no pirates." : "";
    }

    private void SyncVictory()
    {
        _victory.SetItems(VictoryItems());
        var v = SelectedVictory;
        var hasTarget = v.HasTarget;
        _victoryNote.Text = VictoryText.Description(v);
        _victory.TooltipText = new TooltipSpec(VictoryText.Name(v), VictoryText.Description(v)).PlainText;
        _target.Editable = hasTarget && !_settingsLocked;
        _target.Field.Tip = TargetTip(v);
        if (hasTarget)
        {
            var (min, max, step) = VictoryText.TargetRange(v);
            _target.Step = step;
            _target.Min = min;
            _target.Max = max;
            if (v.DefaultTarget > 0 && !_syncing) _target.Value = v.DefaultTarget;
            _targetUnit.Text = VictoryText.Unit(Content, v);
        }
        else
        {
            _target.Min = 0;
            _target.Max = 0;
            _target.Value = 0;
            _targetUnit.Text = NoTargetText(v);
        }
        Ui.Tint(_targetUnit, hasTarget ? UiTokens.Text2 : UiTokens.Text3);
        Validate();
    }

    /// <summary>DD-134: turning Peaceful on leaves Military for the Continuous Game.</summary>
    private void SyncPeacefulVictory()
    {
        if (_peaceful.ButtonPressed && SelectedVictory.Type == VictoryType.Military)
        {
            _victory.Selected = Math.Max(0, Content.VictoryConditions.ToList().FindIndex(v => v.Type == VictoryType.None));
            SyncVictory();
            return;
        }
        _victory.SetItems(VictoryItems());
        Validate();
    }

    private void MaxConnectionsChanged(int value)
    {
        if (_host?.Lobby is not { } lobby) return;
        _host.SetMaxConnections(value);
        _maxConnections!.Value = lobby.MaxConnections;
        _steamLobby?.SetMemberLimit(lobby.MaxConnections);
        RefreshHeader();
    }

    private static int RoundUp(int n, int step) => (n + step - 1) / step * step;

    /// <summary>Generated-map spec of the settings (DD-019), or null with <see cref="_specError"/>. The player count
    /// follows the active slots. 1 player forces random mode (solo maps are random). Shared start needs largest = Huge,
    /// 2+ players and, on fair maps above 4 players, an even count. A fixed island count snaps to the fair fold (2 or 4
    /// for 2 to 4 players) and is clamped to the valid minimum and the 1000 tile map limit. Also updates the shared
    /// toggle and the island stepper.</summary>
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
                ? "Shared start needs 2 or more players."
                : "Shared start on fair maps needs an even player count, so not for 5, 7 or 9 players.");
        var shared = sharedAllowed && _shared.ButtonPressed;
        var spec = new IslesMapSpec(mode, players, SeedValue, ProceduralMaps.IslesAutoIslands, MinClass, MaxClass, shared, Climate);

        var fold = ProceduralMaps.IslesFold(spec);
        var step = mode == IslesMode.Fair && fold <= 4 ? fold : 1;
        var min = RoundUp(ProceduralMaps.MinIslands(spec), step);
        var max = ProceduralMaps.IslesMaxIslands / step * step;
        var auto = _islandsAuto.ButtonPressed;
        _autoIslands = ProceduralMaps.ResolvedIslands(spec);
        var wanted = _islands.Value;
        var n = auto ? _autoIslands : Math.Max(min, Math.Min(max, RoundUp(wanted, step)));
        if (!auto)
            while (n - step >= min && ProceduralMaps.EstimatedSide(spec with { Islands = n }) == 0) n -= step;
        _islands.Step = step;
        _islands.Min = Math.Min(min, n);
        _islands.Max = Math.Max(max, n);
        _islands.Value = n;
        if (!auto)
        {
            spec = spec with { Islands = n };
            if (n != wanted)
                notes.Add($"Island count set to {n}. " + (step > 1 ? $"Fair {players} player maps use multiples of {step}, " : "")
                    + $"{min} to {max} fit this setup.");
        }
        _specNote = string.Join(" ", notes);
        if (!ProceduralMaps.IsValidIsles(spec, out var reason))
        {
            _specError = $"These map settings are not possible: {Plain(reason ?? "unknown reason")}.";
            return null;
        }
        return spec;
    }

    /// <summary>Tiles, islands and start positions of the resolved map, plus notes (marks, adjusted settings).</summary>
    private void RefreshMapInfo()
    {
        var notes = new List<string>();
        if (_wantedId is null)
        {
            _mapInfoTitle.Text = "No map";
            _mapInfoDetail.Text = _specError ?? "These map settings are not possible.";
            Ui.Tint(_mapInfoDetail, UiTokens.DangerText);
        }
        else if (_generating || _resolvedPreview is null)
        {
            _mapInfoTitle.Text = "Drawing the map";
            _mapInfoDetail.Text = "This takes a moment for large maps.";
            Ui.Tint(_mapInfoDetail, UiTokens.Text2);
        }
        else if (_resolvedPreview.Map is not { } m)
        {
            _mapInfoTitle.Text = "No map for this seed";
            _mapInfoDetail.Text = "Pick another seed.";
            Ui.Tint(_mapInfoDetail, UiTokens.DangerText);
        }
        else
        {
            var starts = m.StartPositions.Count;
            var islands = $"{m.Islands.Count} islands, {starts} start position{(starts == 1 ? "" : "s")}";
            var extra = new List<string>();
            if (IsLobbyMode) extra.Add($"{_resolvedPreview.Rivers} river tiles");
            if (m.Traders.Count > 0) extra.Add($"{m.Traders.Count} free trader{(m.Traders.Count == 1 ? "" : "s")}");
            if (IsLobbyMode)
            {
                _mapInfoTitle.Text = $"{m.Width} x {m.Height} tiles";
                _mapInfoDetail.Text = string.Join(", ", new[] { islands }.Concat(extra));
            }
            else
            {
                _mapInfoTitle.Text = $"{m.Width} x {m.Height} tiles, {islands}";
                _mapInfoDetail.Text = extra.Count > 0 ? FirstUpper(string.Join(", ", extra)) + "." : "";
            }
            Ui.Tint(_mapInfoDetail, UiTokens.Text2);
            notes.Add(IsLobbyMode ? "Squares mark start harbours in player colours, white is the open slot." : "Squares mark start harbours in player colours.");
            if (Math.Max(m.Width, m.Height) > LargeMapSide) notes.Add("Large map: loading takes a few seconds.");
        }
        _mapInfoDetail.Visible = _mapInfoDetail.Text.Length > 0;
        if (_specNote.Length > 0) notes.Add(_specNote);
        _mapInfoNote.Text = string.Join(" ", notes);
        _mapInfoNote.Visible = _mapInfoNote.Text.Length > 0;
    }

    /// <summary>"A", "A and B", "A, B and C".</summary>
    private static string JoinAnd(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };

    private static string JoinOr(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " or " + items[^1],
    };

    /// <summary>Scroll region with sticky section titles (frame 07: "rules panel scrolls with sticky section
    /// titles"). The title of the section under the top edge stays pinned while its rows scroll.</summary>
    private sealed partial class SectionScroll : Control
    {
        public ScrollRegion Scroll { get; }
        private readonly PanelContainer _sticky;
        private readonly KitLabel _stickyText;
        private readonly List<(Control Header, string Title)> _sections = [];

        public SectionScroll(int inset = 0)
        {
            SizeFlagsVertical = SizeFlags.ExpandFill;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            CustomMinimumSize = new Vector2(0, 120);
            ClipContents = true;
            Scroll = new ScrollRegion(UiTokens.S12);
            Scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Scroll.OffsetLeft = inset;
            AddChild(Scroll);
            _sticky = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            _sticky.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, null, 0, 0, 0, 6));
            _stickyText = Ui.Overline("");
            _sticky.AddChild(_stickyText);
            AddChild(_sticky);
            _sticky.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
            _sticky.OffsetLeft = inset;
            _sticky.OffsetRight = -UiTokens.ScrollbarWidth - 4;
            Scroll.GetVScrollBar().ValueChanged += _ => UpdateSticky();
            Scroll.Resized += UpdateSticky;
        }

        public void AddSection(string title)
        {
            var header = Ui.Pad(Ui.Overline(title), 0, _sections.Count == 0 ? 4 : 14, 0, 0);
            Scroll.Content.AddChild(header);
            _sections.Add((header, title));
        }

        private void UpdateSticky()
        {
            var y = Scroll.ScrollVertical;
            string? current = null;
            foreach (var (header, title) in _sections)
                if (header.Position.Y + 12 < y) current = title;
            _sticky.Visible = current is not null;
            if (current is not null) _stickyText.Text = current;
        }
    }
}

using System.Text;
using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>In-match HUD: top bar (coins + net/min, island goods, population, time, speed, Finance/Routes),
/// construction menu by category with unlock state, selection panels (ship / building, bottom left), minimap
/// (bottom right), floating windows (cargo, trader, trade routes, finance), toasts with sounds for rejections and
/// events, and the build cursor tooltip. Reads sim state; submits commands only (via <see cref="UiActions"/>).</summary>
public sealed partial class Hud : Control
{
    /// <summary>Every entry of the construction grid (buildings, trees, fields) has this fixed size, so the menu
    /// never grows wider than <see cref="ItemColumns"/> slots, whatever the names and costs.</summary>
    private static readonly Vector2 ItemSize = new(140, 56);
    private const int ItemColumns = 2;
    private const float MenuWidth = 2 * 140 + 4 + 16 + 20;

    private static readonly BuildingCategory[] CategoryOrder =
        [BuildingCategory.Infrastructure, BuildingCategory.Residence, BuildingCategory.Production, BuildingCategory.Public, BuildingCategory.Storage, BuildingCategory.Maritime, BuildingCategory.Military];

    private SimDriver _driver = null!;
    private BuildTool _tool = null!;
    private CameraRig _camera = null!;
    private Selection _selection = null!;
    private UiActions _actions = null!;

    private Label _coins = null!, _island = null!, _goods = null!, _population = null!, _time = null!, _tooltipLabel = null!;
    private Label _hint = null!, _curse = null!;
    private PanelContainer _tooltip = null!;
    private VBoxContainer _toasts = null!, _layout = null!;
    private HBoxContainer _bottom = null!;
    private GridContainer _items = null!;
    public event Action? MenuRequested;
    private Button _roadButton = null!, _quayButton = null!, _bridgeButton = null!, _demolishButton = null!;
    private readonly List<(string? Crop, Button Button)> _plantButtons = new();
    private readonly Dictionary<RoadKind, Button> _surfaceButtons = new();
    private readonly Dictionary<int, Button> _speedButtons = new();
    private readonly Dictionary<BuildingCategory, Button> _categoryButtons = new();
    private readonly Dictionary<string, Button> _buildingButtons = new(StringComparer.Ordinal);
    private BuildingCategory _category = BuildingCategory.Infrastructure;
    private double _refresh, _scoreRefresh;
    private const float ScoreRowHeight = 20;
    private VBoxContainer _scoreBox = null!;
    private readonly List<Label> _scoreRows = new();
    private int _lastSpeed = 1;
    private readonly StringBuilder _sb = new(256);

    public ShipPanel ShipPanel { get; private set; } = null!;
    public BuildingPanel BuildingPanel { get; private set; } = null!;
    public MarketCartPanel MarketCartPanel { get; private set; } = null!;
    public UnitPanel UnitPanel { get; private set; } = null!;
    public CargoWindow Cargo { get; private set; } = null!;
    public TraderWindow Trader { get; private set; } = null!;
    public PirateNestWindow PirateNest { get; private set; } = null!;
    public NativeVillageWindow NativeVillage { get; private set; } = null!;
    public TradeOfferWindow TradeMenu { get; private set; } = null!;
    public ForeignTradeWindow ForeignTrade { get; private set; } = null!;
    public TradeRouteEditor Routes { get; private set; } = null!;
    public FinanceWindow Finance { get; private set; } = null!;
    public CityListWindow Cities { get; private set; } = null!;
    public DiplomacyWindow Diplomacy { get; private set; } = null!;
    public ShipListWindow ShipList { get; private set; } = null!;
    public StatisticsWindow Statistics { get; private set; } = null!;
    public EventLogWindow Events { get; private set; } = null!;
    /// <summary>DD-064: client-side samples for the statistics graphs and the event list (not saved).</summary>
    public EconomyHistory History { get; } = new();
    public EventLog EventLog { get; } = new();
    private Button _eventsButton = null!;
    private int _shownUnread = -1;
    public PerformanceOverlay Performance { get; } = new();
    public Minimap Minimap { get; private set; } = null!;
    public ChatPanel Chat { get; private set; } = null!;
    public LargeMapOverlay LargeMap { get; private set; } = null!;

    private GameSimulation Sim => _driver.Sim;
    private int Player => _driver.LocalPlayerId;

    public void Initialize(SimDriver driver, BuildTool tool, CameraRig camera, Selection selection, UiActions actions, ShipRenderer ships)
    {
        _driver = driver;
        _tool = tool;
        _camera = camera;
        _selection = selection;
        _actions = actions;
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _layout = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _layout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _layout.AddThemeConstantOverride("separation", 6);
        AddChild(_layout);
        var topBar = BuildTopBar();
        BuildToasts();
        _layout.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _bottom = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        margin.AddChild(_bottom);
        BuildSelectionSlot();
        _bottom.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        var constructionMenu = BuildConstructionMenu();
        // DD-079: spectators watch only, so there is nothing to build.
        constructionMenu.Visible = !_driver.IsSpectator;
        BuildMinimapSlot(ships);
        BuildScoreboard();
        Chat = new ChatPanel();
        AddChild(Chat);
        Chat.Initialize(_driver);
        AddChild(Performance);
        Performance.Initialize(_driver, topBar, constructionMenu);
        BuildTooltip();
        _hint = UiTheme.Label("WASD/arrows, middle-drag: pan   Wheel: zoom   Q/E: rotate view   Home: start   Tab: islands   F: focus ship   Space: pause   F1/F2/F3: speed 1x/2x/4x\n" +
                              "LMB: select / drag box   Shift: add   RMB: move ships (Shift: queue), on Trading Post or trader: dock, on hostile tower or pirate nest: attack   Ctrl/Cmd+1-9: set group   1-9: select group (twice: focus)\n" +
                              "R / Shift+Wheel: rotate building   RMB/Esc: cancel tool   T: road   K: quay   B: bridge   Del/X: demolish   C: cities   L: ships   G: statistics   N: events\n" +
                              "Units: V attack move   U stop   H hold   O formation   RMB-drag: formation line   Hold Alt: all health bars", 12, Palette.UiTextDim);
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.MouseFilter = MouseFilterEnum.Ignore;
        _hint.AnchorLeft = 0;
        _hint.AnchorRight = 1;
        _hint.AnchorTop = 1;
        _hint.AnchorBottom = 1;
        _hint.GrowVertical = GrowDirection.Begin;
        _hint.OffsetLeft = 360;
        _hint.OffsetRight = -(MenuWidth + 24);
        _hint.OffsetTop = -8;
        _hint.OffsetBottom = -8;
        AddChild(_hint);
        _layout.AddChild(margin);
        BuildWindows();

        _driver.EventRaised += OnSimEvent;
        _actions.Rejected += t => Toast(t, Palette.UiBad);
        _tool.Feedback += t =>
        {
            Toast(t, Palette.UiBad);
            SoundFx.Play(Sfx.Reject);
        };
        _tool.ModeChanged += SyncToolButtons;
        _selection.Changed += OnSelectionChanged;
        SelectCategory(_category);
        Refresh();
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.EventRaised -= OnSimEvent;
    }

    // ---------------------------------------------------------------- layout

    private PanelContainer BuildTopBar()
    {
        var bar = new PanelContainer();
        _layout.AddChild(bar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 18);
        bar.AddChild(row);
        _coins = UiTheme.Label("", 16, new Color(1f, 0.86f, 0.45f));
        _coins.MouseFilter = MouseFilterEnum.Stop;
        _coins.TooltipText = "Treasury and net income per minute (Finance window for details)";
        _island = UiTheme.Label("", 16);
        // Goods line clips instead of widening the bar past the viewport (full list in the tooltip).
        _goods = UiTheme.Label("", 14);
        _goods.ClipText = true;
        _goods.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _goods.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _goods.CustomMinimumSize = new Vector2(120, 0);
        _goods.MouseFilter = MouseFilterEnum.Stop;
        _population = UiTheme.Label("");
        _population.MouseFilter = MouseFilterEnum.Stop;
        row.AddChild(_coins);
        row.AddChild(_island);
        row.AddChild(_goods);
        row.AddChild(_population);

        var finance = new Button { Text = "Finance", FocusMode = FocusModeEnum.None, TooltipText = "Income, upkeep and tax rates" };
        finance.Pressed += () => ToggleWindow(Finance);
        var routes = new Button { Text = "Trade Routes", FocusMode = FocusModeEnum.None, TooltipText = "Create and edit trade routes" };
        routes.Pressed += () => ToggleWindow(Routes);
        row.AddChild(finance);
        row.AddChild(routes);
        // DD-064: overview windows.
        var cities = new Button { Text = "Cities", FocusMode = FocusModeEnum.None, TooltipText = "Your settlements: residents, happiness, shortages (C)" };
        cities.Pressed += () => ToggleWindow(Cities);
        var diplomacy = new Button { Text = "Diplomacy", FocusMode = FocusModeEnum.None, TooltipText = "Treaties, relations, tribute, favors (Y)" };
        diplomacy.Pressed += () => ToggleWindow(Diplomacy);
        var ships = new Button { Text = "Ships", FocusMode = FocusModeEnum.None, TooltipText = "Your ships: status, cargo, health (L)" };
        ships.Pressed += () => ToggleWindow(ShipList);
        var stats = new Button { Text = "Statistics", FocusMode = FocusModeEnum.None, TooltipText = "Production, consumption and finance graphs (G)" };
        stats.Pressed += () => ToggleWindow(Statistics);
        _eventsButton = new Button { Text = "Events", FocusMode = FocusModeEnum.None, TooltipText = "Recent events with jump to the location (N)" };
        _eventsButton.Pressed += () => ToggleWindow(Events);
        row.AddChild(cities);
        row.AddChild(diplomacy);
        row.AddChild(ships);
        row.AddChild(stats);
        row.AddChild(_eventsButton);

        _curse = UiTheme.Label("", 14, Palette.UiBad);
        _curse.MouseFilter = MouseFilterEnum.Stop;
        _curse.TooltipText = "You destroyed a native village: drought on your settlement with the most farms, more fires and plague";
        _curse.Visible = false;
        row.AddChild(_curse);
        _time = UiTheme.Label("");
        row.AddChild(_time);

        var speeds = new HBoxContainer();
        speeds.AddThemeConstantOverride("separation", 2);
        var group = new ButtonGroup();
        foreach (var s in Sim.Content.Balance.GameSpeeds)
        {
            var b = new Button { Text = s == 0 ? "II" : $"{s}x", ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(38, 0), FocusMode = FocusModeEnum.None };
            var speed = s;
            b.Disabled = !_driver.CanControlSpeed;
            b.Pressed += () => _driver.SetSpeed(speed);
            b.TooltipText = s switch { 0 => "Pause (Space)", 1 => "Game speed 1x (F1)", 2 => "Game speed 2x (F2)", 4 => "Game speed 4x (F3)", _ => $"Game speed {s}x" };
            speeds.AddChild(b);
            _speedButtons[s] = b;
        }
        row.AddChild(speeds);

        var menu = new Button { Text = "Menu", FocusMode = FocusModeEnum.None, TooltipText = "Save, settings and leave match (Esc)" };
        menu.Pressed += () => MenuRequested?.Invoke();
        row.AddChild(menu);
        return bar;
    }

    private void BuildSelectionSlot()
    {
        // Fixed-width slot so the construction menu stays centred whether or not something is selected.
        var slot = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkEnd };
        slot.AddThemeConstantOverride("separation", 4);
        _bottom.AddChild(slot);
        ShipPanel = new ShipPanel { Visible = false };
        ShipPanel.Setup(_driver, _actions, _selection, "Ship", new Vector2(340, 0));
        ShipPanel.OpenCargo += id => Cargo.OpenFor(id);
        ShipPanel.OpenTrade += id =>
        {
            var trader = _actions.DockedTrader(id);
            if (trader is not null) Trader.OpenFor(trader.Id, id);
            else if (_actions.DockedForeignSettlement(id) is not null) ForeignTrade.OpenFor(id);
        };
        ShipPanel.FoundSettlement += id => _tool.SelectFoundSettlement(id);
        ShipPanel.Closed += () => _selection.Clear();
        BuildingPanel = new BuildingPanel { Visible = false };
        BuildingPanel.Setup(_driver, _actions, _selection, "Building", new Vector2(340, 0));
        BuildingPanel.OpenRoutes += () => Routes.Open();
        BuildingPanel.OpenTradeMenu += id => TradeMenu.OpenFor(id);
        BuildingPanel.OpenPirateNest += id => PirateNest.OpenFor(id);
        BuildingPanel.OpenNativeVillage += id => NativeVillage.OpenFor(id);
        BuildingPanel.Closed += () => _selection.Clear();
        BuildingPanel.SelectMarketCart += id => _selection.SelectMarketCart(id);
        MarketCartPanel = new MarketCartPanel { Visible = false };
        MarketCartPanel.Setup(_driver, _actions, _selection, "Market Cart", new Vector2(340, 0));
        MarketCartPanel.Closed += () => _selection.Clear();
        MarketCartPanel.OpenRoutes += () => Routes.Open();
        MarketCartPanel.OpenNativeVillage += id => NativeVillage.OpenFor(id);
        UnitPanel = new UnitPanel { Visible = false };
        UnitPanel.Setup(_driver, _actions, _selection, "Units", new Vector2(340, 0));
        UnitPanel.Closed += () => _selection.Clear();
        slot.AddChild(UnitPanel);
        slot.AddChild(ShipPanel);
        slot.AddChild(BuildingPanel);
        slot.AddChild(MarketCartPanel);
    }

    private void BuildMinimapSlot(ShipRenderer ships)
    {
        var slot = new HBoxContainer { CustomMinimumSize = new Vector2(340, 0), MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End, SizeFlagsVertical = SizeFlags.ShrinkEnd };
        _bottom.AddChild(slot);
        var panel = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkEnd };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        Minimap = new Minimap();
        Minimap.Initialize(_driver, _camera, _selection, ships);
        panel.AddChild(Minimap);
        slot.AddChild(panel);
        LargeMap = new LargeMapOverlay();
        LargeMap.Initialize(Minimap);
        AddChild(LargeMap);
    }

    private float ScoreboardHeight() => Sim.State.Players.Count * ScoreRowHeight + 4;

    /// <summary>Live ranking in the right column directly above the minimap; the construction menu ends above it.</summary>
    private void BuildScoreboard()
    {
        _scoreBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        _scoreBox.AddThemeConstantOverride("separation", 0);
        _scoreBox.AnchorLeft = _scoreBox.AnchorRight = 1;
        _scoreBox.AnchorTop = _scoreBox.AnchorBottom = 1;
        _scoreBox.OffsetLeft = -(MenuWidth + 12);
        _scoreBox.OffsetRight = -12;
        _scoreBox.OffsetBottom = -256;
        _scoreBox.OffsetTop = -(256 + ScoreboardHeight());
        _scoreBox.GrowHorizontal = GrowDirection.Begin;
        _scoreBox.GrowVertical = GrowDirection.Begin;
        AddChild(_scoreBox);
        foreach (var _ in Sim.State.Players)
        {
            var row = UiTheme.Label("", 14);
            row.HorizontalAlignment = HorizontalAlignment.Right;
            row.CustomMinimumSize = new Vector2(0, ScoreRowHeight);
            row.MouseFilter = MouseFilterEnum.Stop;
            row.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
            row.AddThemeConstantOverride("outline_size", 4);
            _scoreBox.AddChild(row);
            _scoreRows.Add(row);
        }
    }

    private void RefreshScoreboard()
    {
        var scores = ScoreRules.ComputeAll(Sim);
        var ranked = Sim.State.Players.Values.OrderByDescending(p => scores[p.Id].Total).ThenBy(p => p.Id).ToList();
        for (var i = 0; i < ranked.Count && i < _scoreRows.Count; i++)
        {
            var p = ranked[i];
            var s = scores[p.Id];
            var row = _scoreRows[i];
            row.Text = $"{p.Name}: {s.Total:N0}";
            row.TooltipText = $"Buildings {s.Buildings:N0}, residents {s.Residents:N0}, goods produced {s.Goods:N0}, " +
                $"money {s.Money:N0}, settled area {s.Area:N0}, siege {s.Siege:N0}";
            var color = Color.FromHtml(p.Color);
            row.AddThemeColorOverride("font_color", color);
            row.AddThemeFontSizeOverride("font_size", p.Id == Player ? 16 : 14);
        }
    }

    private void BuildWindows()
    {
        Cargo = AddWindow(new CargoWindow { DefaultAnchor = new Vector2(1, 0) }, "Cargo", new Vector2(560, 0));
        Trader = AddWindow(new TraderWindow { DefaultAnchor = new Vector2(1, 0) }, "Trader", new Vector2(600, 0));
        TradeMenu = AddWindow(new TradeOfferWindow { DefaultAnchor = new Vector2(1, 0) }, "Trade menu", new Vector2(460, 0));
        ForeignTrade = AddWindow(new ForeignTradeWindow { DefaultAnchor = new Vector2(1, 0) }, "Trading Post", new Vector2(460, 0));
        ForeignTrade.OpenDiplomacy += () => Diplomacy.Open();
        Routes = AddWindow(new TradeRouteEditor { DefaultAnchor = new Vector2(0, 0) }, "Trade Routes", new Vector2(740, 0));
        Routes.Message += t => Toast(t, Palette.UiBad);
        Finance = AddWindow(new FinanceWindow { DefaultAnchor = new Vector2(1, 0) }, "Finance", new Vector2(360, 0));
        Cities = AddWindow(new CityListWindow { DefaultAnchor = new Vector2(0, 0) }, "Cities", new Vector2(460, 0));
        Diplomacy = AddWindow(new DiplomacyWindow { DefaultAnchor = new Vector2(0.5f, 0) }, "Diplomacy", new Vector2(540, 0));
        ShipList = AddWindow(new ShipListWindow { DefaultAnchor = new Vector2(0, 0) }, "Ships", new Vector2(460, 0));
        Statistics = AddWindow(new StatisticsWindow { History = History, DefaultAnchor = new Vector2(0.5f, 0) }, "Statistics", new Vector2(450, 0));
        Events = AddWindow(new EventLogWindow { Log = EventLog, DefaultAnchor = new Vector2(1, 0) }, "Events", new Vector2(460, 0));
        PirateNest = AddWindow(new PirateNestWindow { DefaultAnchor = new Vector2(1, 0) }, "Pirate nest", new Vector2(420, 0));
        NativeVillage = AddWindow(new NativeVillageWindow { DefaultAnchor = new Vector2(1, 0) }, "Native village", new Vector2(440, 0));
        Trader.Closed += () => { if (_selection.TraderId != 0) _selection.Clear(); };
    }

    private T AddWindow<T>(T window, string title, Vector2 minSize) where T : UiWindow
    {
        window.Visible = false;
        AddChild(window);
        window.Setup(_driver, _actions, _selection, title, minSize);
        window.JumpRequested += p => _camera.FocusOn(p);
        return window;
    }

    private static void ToggleWindow(UiWindow w) => w.Toggle();

    private PanelContainer BuildConstructionMenu()
    {
        // Fixed-size sidebar on the right edge between the top bar and the minimap: new buildings only add scrolling,
        // the menu never takes more screen space.
        var panel = new PanelContainer();
        panel.AnchorLeft = panel.AnchorRight = 1;
        panel.AnchorTop = 0;
        panel.AnchorBottom = 1;
        panel.OffsetLeft = -(MenuWidth + 12);
        panel.OffsetRight = -12;
        panel.OffsetTop = 66;
        panel.OffsetBottom = -(256 + ScoreboardHeight() + 6);
        panel.GrowHorizontal = GrowDirection.Begin;
        AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        panel.AddChild(col);

        col.AddChild(UiTheme.Label("Tools", 12, Palette.UiTextDim));
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 4);
        col.AddChild(tabs);
        _roadButton = ToolButton("Road", "Build roads: click or drag an L-shaped path (T)", () => Toggle(ToolMode.Road, _tool.SelectRoad));
        _quayButton = ToolButton("Quay", "Build a quay on beach: works like a road, the only path allowed on the coast (K)", () => Toggle(ToolMode.Quay, _tool.SelectQuay));
        _bridgeButton = ToolButton("Bridge", $"Build a wooden bridge across a river: works like a road, the only path allowed on rivers. Cost per tile: {GameText.Cost(Sim, Sim.Content.Balance.BridgeCost)} (B)", () => Toggle(ToolMode.Bridge, _tool.SelectBridge));
        _demolishButton = ToolButton("Demolish", "Demolish buildings, remove roads, or clear trees and fields in your territory (Del)", () => Toggle(ToolMode.Demolish, _tool.SelectDemolish));
        tabs.AddChild(_roadButton);
        tabs.AddChild(_quayButton);
        tabs.AddChild(_bridgeButton);
        tabs.AddChild(_demolishButton);
        foreach (var tool in new[] { _roadButton, _quayButton, _bridgeButton, _demolishButton })
            tool.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // DD-058: paved road and plazas, drawn with the road tool.
        var surfaces = new HBoxContainer();
        surfaces.AddThemeConstantOverride("separation", 4);
        col.AddChild(surfaces);
        foreach (var kind in new[] { RoadKind.Paved, RoadKind.Plaza1, RoadKind.Plaza2, RoadKind.Plaza3 })
        {
            if (Simulation.World.RoadTypes.Definition(Sim.Content.Balance, kind) is not { } def) continue;
            var k = kind;
            var unlock = def.Unlock is { } u ? $"\nNeeds {u.MinResidents} {Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId}" : "";
            var speed = def.SpeedFactor.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            var b = ToolButton(kind == RoadKind.Paved ? "Paved" : def.Name,
                $"{def.Name}: carts and carriers move {speed}x faster on it; draw over existing roads to pave them. " +
                $"Cost per tile: {GameText.Cost(Sim, def.Cost)}{unlock}",
                () => { if (_tool.Mode == ToolMode.Road && _tool.RoadSurface == k) _tool.Cancel(); else _tool.SelectRoad(k); });
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            surfaces.AddChild(b);
            _surfaceButtons[kind] = b;
        }
        col.AddChild(new HSeparator());
        col.AddChild(UiTheme.Label("Buildings", 12, Palette.UiTextDim));
        var cats = new GridContainer { Columns = 3 };
        cats.AddThemeConstantOverride("h_separation", 4);
        cats.AddThemeConstantOverride("v_separation", 4);
        col.AddChild(cats);
        var catGroup = new ButtonGroup();
        foreach (var cat in CategoryOrder)
        {
            if (!Sim.Content.Buildings.Any(b => b.Category == cat && b.FactionOnly is null && (b.Placeable || b.IsSettlementCore))) continue;
            var b = new Button { Text = CategoryName(cat), ToggleMode = true, ButtonGroup = catGroup, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var c = cat;
            b.Pressed += () => SelectCategory(c);
            cats.AddChild(b);
            _categoryButtons[cat] = b;
        }
        col.AddChild(new HSeparator());

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(scroll);
        _items = new GridContainer { Columns = ItemColumns };
        _items.AddThemeConstantOverride("h_separation", 4);
        _items.AddThemeConstantOverride("v_separation", 4);
        scroll.AddChild(_items);
        return panel;
    }

    private Button ToolButton(string text, string tooltip, Action onPressed)
    {
        var b = new Button { Text = text, ToggleMode = true, TooltipText = tooltip, FocusMode = FocusModeEnum.None };
        b.Pressed += onPressed;
        return b;
    }

    private void TogglePlant(string? crop)
    {
        if (_tool.Mode == ToolMode.Plant && _tool.PlantCrop == crop) _tool.Cancel();
        else _tool.SelectPlant(crop);
    }

    private void Toggle(ToolMode mode, Action select)
    {
        if (_tool.Mode == mode) _tool.Cancel();
        else select();
    }

    private static string CategoryName(BuildingCategory c) => c switch
    {
        BuildingCategory.Infrastructure => "Infrastructure",
        BuildingCategory.Residence => "Residences",
        BuildingCategory.Production => "Production",
        BuildingCategory.Public => "Public",
        BuildingCategory.Storage => "Storage",
        BuildingCategory.Maritime => "Maritime",
        BuildingCategory.Military => "Military",
        _ => c.ToString(),
    };

    private void SelectCategory(BuildingCategory category)
    {
        _category = category;
        if (_categoryButtons.TryGetValue(category, out var cb)) cb.ButtonPressed = true;
        foreach (var child in _items.GetChildren())
        {
            _items.RemoveChild(child); // detach now so the menu's minimum size reflects the new tab immediately
            child.QueueFree();
        }
        _buildingButtons.Clear();
        _plantButtons.Clear();
        var shownCrops = new HashSet<string>(StringComparer.Ordinal);
        var treeShown = false;
        foreach (var def in Sim.Content.Buildings)
        {
            // DD-076: the player watchtower defends land too, so the Military tab lists it as well.
            var alsoMilitary = category == BuildingCategory.Military && def.Id == Sim.Content.Military?.TowerBuildingId;
            if ((def.Category != category && !alsoMilitary) || def.FactionOnly is not null || !(def.Placeable || def.IsSettlementCore)) continue;
            if (_buildingButtons.ContainsKey(def.Id)) continue;
            var b = ItemButton($"{def.Name}\n{ShortCost(def.BuildCost)}", BuildingTooltip(def));
            var id = def.Id;
            b.Pressed += () =>
            {
                if (_tool.BuildingId == id && _tool.Mode is ToolMode.Building or ToolMode.FoundSettlement) _tool.Cancel();
                else _tool.SelectBuilding(id);
            };
            _items.AddChild(b);
            _buildingButtons[id] = b;
            // DD-011: the planting tool sits right next to the building that harvests it.
            if (def.Harvest is { Target: HarvestTarget.Tree } && !treeShown)
            {
                AddPlantButton(null);
                treeShown = true;
            }
            else if (def.Harvest is { Target: HarvestTarget.Field, Crop: { } crop } && shownCrops.Add(crop))
                AddPlantButton(crop);
        }
        if (category == BuildingCategory.Production)
        {
            // Crops or trees no building harvests yet still get a tool (data-driven content).
            if (!treeShown) AddPlantButton(null);
            foreach (var crop in Sim.Content.Crops)
                if (shownCrops.Add(crop.Id)) AddPlantButton(crop.Id);
        }
        SyncToolButtons();
        UpdateUnlocks();
    }

    /// <summary>Test hook (scenario test): shows a construction tab and returns the bottom bar's minimum width
    /// and the labels of its grid entries in order.</summary>
    public (float MinWidth, IReadOnlyList<string> Items) InspectConstructionTab(BuildingCategory category)
    {
        SelectCategory(category);
        var items = _items.GetChildren().OfType<Button>().Select(b => b.Text.Split('\n')[0]).ToList();
        return (_bottom.GetCombinedMinimumSize().X, items);
    }

    public IReadOnlyList<BuildingCategory> ConstructionTabs => _categoryButtons.Keys.ToList();

    public void ShowConstructionTab(BuildingCategory category) => SelectCategory(category);

    /// <summary>One construction grid entry with the shared fixed size; long names are cut with an ellipsis.</summary>
    private static Button ItemButton(string text, string tooltip)
    {
        var b = new Button
        {
            Text = text,
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            TooltipText = tooltip,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = ItemSize,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
        };
        b.AddThemeFontSizeOverride("font_size", 12);
        return b;
    }

    private void AddPlantButton(string? cropId)
    {
        Button button;
        if (cropId is null)
        {
            var cost = GameText.Cost(Sim, Sim.Content.Balance.TreePlantCost);
            button = ItemButton($"Tree\n{cost} each",
                $"Plant trees on free land: click or drag an area ({cost} per tree). Grown after {Sim.Content.Balance.TreeGrowthSeconds:0} s; felled trees regrow.");
        }
        else
        {
            var crop = Sim.Content.FindCrop(cropId);
            if (crop is null) return;
            var name = GameText.ResourceName(Sim, crop.Resource);
            button = ItemButton($"{name} Field\n{GameText.Cost(Sim, crop.PlantCost)} each",
                $"Plant {name.ToLowerInvariant()} fields on grass: click or drag an area ({GameText.Cost(Sim, crop.PlantCost)} per field). " +
                $"Ripe after {crop.GrowthSeconds:0} s ({Sim.Content.Balance.BrownSoilGrowthFactor:0.#}x longer on brown soil), regrows after harvest. " +
                $"Needs island fertility: {Sim.Content.FindFertility(crop.Fertility)?.Name ?? crop.Fertility}.");
        }
        button.Pressed += () => TogglePlant(cropId);
        _items.AddChild(button);
        _plantButtons.Add((cropId, button));
    }

    private string ShortCost(CostDefinition cost)
    {
        _sb.Clear();
        if (cost.Coins > 0) _sb.Append(cost.Coins).Append('c');
        foreach (var g in cost.Goods)
        {
            if (_sb.Length > 0) _sb.Append(cost.Goods.Count >= 3 && g == cost.Goods[1] ? '\n' : ' ');
            _sb.Append(g.Amount).Append(' ').Append(GameText.ResourceName(Sim, g.Resource));
        }
        return _sb.ToString();
    }

    private string BuildingTooltip(BuildingDefinition def)
    {
        var sb = new StringBuilder();
        sb.Append(def.Name);
        if (def.Description.Length > 0) sb.Append('\n').Append(def.Description);
        sb.Append("\nSize: ").Append(def.Footprint.Width).Append('x').Append(def.Footprint.Height).Append(" tiles");
        sb.Append("\nCost: ").Append(GameText.Cost(Sim, def.BuildCost));
        if (def.UpkeepPerMinute > 0) sb.Append("\nUpkeep: ").Append(def.UpkeepPerMinute.ToString("0.#")).Append(" coins/min");
        if (def.Recipe is { } r)
        {
            sb.Append("\nProduces: ");
            sb.Append(string.Join(", ", r.Outputs.Select(o => $"{o.Amount} {GameText.ResourceName(Sim, o.Resource)}")));
            if (r.Inputs.Count > 0) sb.Append(" from ").Append(string.Join(", ", r.Inputs.Select(i => $"{i.Amount} {GameText.ResourceName(Sim, i.Resource)}")));
            sb.Append(" every ").Append(r.CycleSeconds.ToString("0.#")).Append(" s");
        }
        if (def.Mining != null)
            sb.Append("\nBuild on surveyed iron rock. Connect the blue entrance tile for cart pickup.");
        if (def.QuarrySlots > 0)
            sb.Append("\nMountain edge · ").Append(def.QuarrySlots).Append(" workplaces. Leave the blue entrance open.");
        if (def.QuarryRange > 0)
            sb.Append("\nNeeds a quarry within ").Append(def.QuarryRange).Append(" walking tiles. Carts collect bricks here.");
        if (def.FetchRadius > 0 && def.Recipe is { } fetch)
            sb.Append("\nA carrier fetches ").Append(string.Join(", ", fetch.Inputs.Select(i => GameText.ResourceName(Sim, i.Resource))))
                .Append(" from producers within ").Append(def.FetchRadius).Append(" tiles (else from a marketplace in reach).");
        else if (!def.RequiresRoad && def.Recipe is { Outputs.Count: > 0 } && !def.IsMountainSite)
            sb.Append("\nNo road needed: processors in reach send carriers.");
        if (def.RequiredFertility is { } f) sb.Append("\nNeeds island fertility: ").Append(Sim.Content.FindFertility(f)?.Name ?? f);
        if (def.NaturalResource is { } nr) sb.Append("\nFull output with ").Append(nr.MinTiles).Append(" ").Append(Sim.Content.FindNaturalResource(nr.Resource)?.Name ?? nr.Resource).Append(" tiles within ").Append(nr.Radius).Append(" tiles. Overlaps share yield.");
        if (def.Harvest is { } hv)
            sb.Append(hv.Target == HarvestTarget.Tree
                    ? "\nA forester fells grown trees within "
                    : "\nA farmer harvests ripe " + (hv.Crop is { } c && Sim.Content.FindCrop(c) is { } crop ? GameText.ResourceName(Sim, crop.Resource).ToLowerInvariant() : "") + " fields within ")
                .Append(hv.Radius).Append(" tiles. ")
                .Append(hv.Target == HarvestTarget.Tree ? "Felled trees regrow; plant more with the Tree tool." : "Plant fields with the Field tool; they regrow after harvest.");
        sb.Append(def.RequiresCoast ? "\nOn the coast: must touch water, may cover beach" : "\nNot on beach (reserved for coastal buildings)");
        if (def.RequiresLandAccess) sb.Append("\nNeeds grass or forest next to it for a normal road (no beach corners)");
        if (def.RequiresRiver) sb.Append("\nMust sit half on a straight river");
        if (def.RequiresRoad) sb.Append("\nNeeds a road connection to a warehouse");
        if (def.Unlock is { } u) sb.Append("\nUnlocks at ").Append(u.MinResidents).Append(' ').Append(Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId).Append(" residents");
        if (def.IsSettlementCore) sb.Append("\nFounds a settlement from your ship (select the ship first)");
        // DD-071 military buildings.
        if (def.Defense is { } defense && def.FactionOnly is null) sb.Append("\nHealth: ").Append(defense.MaxHealth);
        if (def.TrainsUnits)
            sb.Append("\nTrains land units: up to ").Append(def.UnitsPerOrder).Append(" per order, ")
                .Append(def.TrainSecondsPerUnit.ToString("0")).Append(" s per unit (weapons from the island storage)");
        if (def.Heals) sb.Append("\nWounded units heal inside");
        if (def.Gate) sb.Append("\nLets your and allied units pass, blocks enemies; can be closed for everyone");
        if (def.Category == BuildingCategory.Military && def.Footprint is { Width: 1, Height: 1 } && def.Defense is not null)
            sb.Append("\nDrag to build a line (like roads)");
        return sb.ToString();
    }

    // Residents per tier (all tiers from content, in tier order) plus workers.
    private string PopulationTooltip(int residents, int workers)
    {
        var tip = new StringBuilder();
        tip.Append(residents).Append(" residents + ").Append(workers).Append(" workers");
        foreach (var tier in Sim.Content.Tiers.OrderBy(t => t.Order))
        {
            var count = 0;
            foreach (var b in Sim.State.Buildings.Values)
                if (b.OwnerId == Player && b.Residence is { } r && r.TierId == tier.Id) count += r.Residents;
            if (count > 0) tip.Append('\n').Append(tier.Name).Append(' ').Append(count);
        }
        return tip.ToString();
    }

    /// <summary>Unlock state per building button across the player's islands: locked buttons are dimmed and the
    /// tooltip says how many residents are missing. Still clickable: the preview shows the reason in red.</summary>
    private void UpdateUnlocks()
    {
        foreach (var (id, button) in _buildingButtons)
        {
            var def = Sim.Content.FindBuilding(id);
            if (def is null) continue;
            if (SpecialBuildingLock(def) is { } special)
            {
                var (lockText, lockTip) = special;
                var label = lockText is null ? $"{def.Name}\n{ShortCost(def.BuildCost)}" : $"{def.Name}\n{lockText}";
                if (button.Text != label) button.Text = label;
                button.Modulate = lockText is null ? Colors.White : new Color(1, 1, 1, 0.55f);
                var specialTip = BuildingTooltip(def) + lockTip;
                if (button.TooltipText != specialTip) button.TooltipText = specialTip;
                continue;
            }
            if (def.Unlock is not { } u) continue;
            var have = ConstructionRules.PlayerResidentsAtOrAbove(Sim, _driver.LocalPlayerId, u.TierId);
            var locked = have < u.MinResidents;
            var tierName = Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId;
            var text = locked ? $"{def.Name}\n{have}/{u.MinResidents} {tierName}" : $"{def.Name}\n{ShortCost(def.BuildCost)}";
            if (button.Text != text) button.Text = text;
            button.Modulate = locked ? new Color(1, 1, 1, 0.55f) : Colors.White;
            var tip = BuildingTooltip(def) + (locked ? $"\nLOCKED: needs {u.MinResidents} {tierName} residents across all islands (you have {have})" : "");
            if (button.TooltipText != tip) button.TooltipText = tip;
        }
    }

    /// <summary>DD-063 button state of the monument (unlock progress) and once-per-player buildings that already exist:
    /// (null = available, else short locked text; tooltip suffix). Null when the normal resident unlock applies.</summary>
    private (string? Text, string Tip)? SpecialBuildingLock(BuildingDefinition def)
    {
        var playerId = _driver.LocalPlayerId;
        if (def.MaxPerPlayer > 0 && MonumentRules.CountForPlayer(Sim, playerId, def.Id) >= def.MaxPerPlayer)
            return ("Already built", $"\nLOCKED: only {def.MaxPerPlayer} per player");
        if (!Sim.State.Players.TryGetValue(playerId, out var player)) return null;
        if (def.RequiresTriumphCredit)
        {
            var owned = MonumentRules.CountForPlayer(Sim, playerId, def.Id);
            var credits = player.TriumphalArchCredits;
            return owned < credits
                ? (null, $"\nArches: {owned}/{credits}")
                : ($"{owned}/{credits} arches", $"\nLOCKED: Defeat an opponent to unlock ({owned}/{credits}). Conquer at least one of their settlements first.");
        }
        if (!def.RequiresMonumentUnlock) return null;
        if (player.MonumentUnlocked) return (null, "\nUnlocked");
        var rule = Sim.Content.Balance.MonumentUnlock;
        var tierName = Sim.Content.FindTier(rule.TierId)?.Name ?? rule.TierId;
        var happy = MonumentRules.HappyResidents(Sim, playerId);
        var minutesLeft = (int)Math.Ceiling(MonumentRules.SecondsUntilUnlock(Sim, player) / 60);
        return happy < rule.MinResidents
            ? ($"{happy}/{rule.MinResidents} happy", $"\nLOCKED: needs {rule.MinResidents} {tierName} (or higher) with happiness {rule.MinHappiness}+ for {rule.Seconds / 60:0} minutes (you have {happy})")
            : ($"{minutesLeft} min left", $"\nLOCKED: keep {rule.MinResidents} happy {tierName} for {minutesLeft} more minutes");
    }

    private void BuildToasts()
    {
        _toasts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _toasts.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _layout.AddChild(_toasts);
    }

    private void BuildTooltip()
    {
        _tooltip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false, ZIndex = 10 };
        _tooltipLabel = UiTheme.Label("", 14);
        _tooltipLabel.MouseFilter = MouseFilterEnum.Ignore;
        _tooltip.AddChild(_tooltipLabel);
        AddChild(_tooltip);
    }

    // ---------------------------------------------------------------- updates

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Hud", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        History.Update(Sim, Player);
        if (EventLog.Unread != _shownUnread)
        {
            _shownUnread = EventLog.Unread;
            _eventsButton.Text = _shownUnread > 0 ? $"Events ({_shownUnread})" : "Events";
        }
        _refresh -= delta;
        if (_refresh <= 0)
        {
            _refresh = 0.2;
            Refresh();
        }
        _scoreRefresh -= delta;
        if (_scoreRefresh <= 0)
        {
            _scoreRefresh = 1;
            RefreshScoreboard();
        }
        UpdateTooltip();
        UpdateToasts(delta);
    }

    private void UpdateTooltip()
    {
        if (!_tool.TooltipVisible)
        {
            _tooltip.Visible = false;
            return;
        }
        if (_tooltipLabel.Text != _tool.TooltipText) _tooltipLabel.Text = _tool.TooltipText;
        _tooltipLabel.AddThemeColorOverride("font_color", _tool.TooltipOk ? Palette.UiText : new Color(1f, 0.78f, 0.7f));
        _tooltip.Visible = true;
        _tooltip.ResetSize();
        var mouse = GetViewport().GetMousePosition();
        var size = GetViewportRect().Size;
        var pos = mouse + new Vector2(22, 22);
        if (pos.X + _tooltip.Size.X > size.X) pos.X = mouse.X - _tooltip.Size.X - 12;
        if (pos.Y + _tooltip.Size.Y > size.Y) pos.Y = mouse.Y - _tooltip.Size.Y - 12;
        _tooltip.Position = pos;
    }

    private SettlementState? CurrentSettlement()
    {
        var focus = _camera.Focus;
        var tile = new TilePos(Mathf.FloorToInt(focus.X), Mathf.FloorToInt(focus.Z));
        var island = Sim.Map.GetIsland(tile);
        SettlementState? first = null;
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId != Player) continue;
            first ??= s;
            if (island is not null && s.IslandId == island.Id) return s;
        }
        return first;
    }

    private readonly HashSet<string> _surveyed = new();
    private bool _surveyReady;

    private void Refresh()
    {
        if (!Sim.State.Players.TryGetValue(Player, out var player)) return;
        foreach (var island in Sim.Map.Islands)
        {
            if (!_driver.IsExplored(island.Id)) continue;
            if (_surveyed.Add(island.Id) && _surveyReady)
                Toast(GameText.Survey(Sim, Player, island), Palette.UiGood);
        }
        _surveyReady = true;
        _selection.Prune(Sim.State.Ships.ContainsKey, Sim.State.Buildings.ContainsKey, Sim.State.Traders.ContainsKey, Sim.State.MarketCarts.ContainsKey, Sim.State.Units.ContainsKey);
        var net = FinanceRules.GetRates(Sim, Player).Net;
        _coins.Text = $"Coins {player.Treasury:N0}  ({(net >= 0 ? "+" : "")}{net:0}/min)";

        var settlement = CurrentSettlement();
        if (settlement is null)
        {
            _island.Text = "No settlement";
            _goods.Text = "Select your ship and found a Trading Post on a coast";
        }
        else
        {
            _island.Text = settlement.Name;
            _sb.Clear();
            foreach (var g in Sim.Content.Goods)
            {
                if (_sb.Length > 0) _sb.Append("   ");
                _sb.Append(g.Name).Append(' ').Append(settlement.GetAmount(g.Id));
            }
            _sb.Append("   (cap ").Append(settlement.Capacity).Append(')');
            _goods.Text = _sb.ToString();
            _goods.TooltipText = _goods.Text.Replace("   ", "\n");
        }

        // DD-032: the total counts residents plus workers of completed buildings.
        var residents = PopulationRules.PlayerResidents(Sim, Player);
        var workers = PopulationRules.PlayerWorkers(Sim, Player);
        var popText = $"Population {residents + workers}";
        var popTip = PopulationTooltip(residents, workers);
        if (_population.Text != popText || _population.TooltipText != popTip)
        {
            _population.Text = popText;
            _population.TooltipText = popTip;
        }

        var seconds = (long)SimTime.TicksToSeconds(Sim.CurrentTick);
        _time.Text = $"{seconds / 3600:0}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        var curse = (long)Math.Ceiling(NativeView.CurseSecondsLeft(Sim, Player));
        _curse.Visible = curse > 0;
        if (curse > 0) _curse.Text = $"Curse {curse / 60}:{curse % 60:00}";
        if (_speedButtons.TryGetValue(Sim.State.Speed, out var sb) && !sb.ButtonPressed) sb.ButtonPressed = true;
        if (Sim.State.Speed > 0) _lastSpeed = Sim.State.Speed;

        UpdateSelectionPanels();
        UpdateUnlocks();
    }

    private void OnSelectionChanged()
    {
        UpdateSelectionPanels();
        if (_selection.TraderId != 0)
        {
            Trader.OpenFor(_selection.TraderId, _selection.ShipId);
        }
        if (_selection.BuildingId != 0 && Sim.State.Buildings.TryGetValue(_selection.BuildingId, out var b)
            && SimConstants.IsPirate(b.OwnerId) && Sim.State.FindPirateCrew(b.OwnerId) is { } crew && crew.NestBuildingId == b.Id)
            PirateNest.OpenFor(crew.Id);
        if (_selection.BuildingId != 0 && Sim.State.Buildings.TryGetValue(_selection.BuildingId, out var hut)
            && NativeView.Tribe(Sim, hut.OwnerId) is { } tribe && tribe.ChiefHutBuildingId == hut.Id
            && tribe.Status != NativeTribeStatus.Destroyed)
            NativeVillage.OpenFor(tribe.Id);
    }

    private void UpdateSelectionPanels()
    {
        var hasShips = _selection.Ships.Count > 0;
        if (hasShips != ShipPanel.Visible) ShipPanel.Visible = hasShips;
        if (hasShips) ShipPanel.Refresh();
        var hasUnits = _selection.Units.Count > 0;
        if (hasUnits != UnitPanel.Visible) UnitPanel.Visible = hasUnits;
        if (hasUnits) UnitPanel.Refresh();
        var hasBuilding = _selection.BuildingId != 0 && Sim.State.Buildings.ContainsKey(_selection.BuildingId);
        if (hasBuilding != BuildingPanel.Visible) BuildingPanel.Visible = hasBuilding;
        if (hasBuilding) BuildingPanel.Refresh();
        var hasCart = _selection.MarketCartId != 0 && Sim.State.MarketCarts.ContainsKey(_selection.MarketCartId);
        if (hasCart != MarketCartPanel.Visible) MarketCartPanel.Visible = hasCart;
        if (hasCart) MarketCartPanel.Refresh();
    }

    private void SyncToolButtons()
    {
        _roadButton.SetPressedNoSignal(_tool.Mode == ToolMode.Road && _tool.RoadSurface == RoadKind.Road);
        foreach (var (kind, b) in _surfaceButtons)
            b.SetPressedNoSignal(_tool.Mode == ToolMode.Road && _tool.RoadSurface == kind);
        _quayButton.SetPressedNoSignal(_tool.Mode == ToolMode.Quay);
        _bridgeButton.SetPressedNoSignal(_tool.Mode == ToolMode.Bridge);
        _demolishButton.SetPressedNoSignal(_tool.Mode == ToolMode.Demolish);
        foreach (var (crop, b) in _plantButtons)
            b.SetPressedNoSignal(_tool.Mode == ToolMode.Plant && _tool.PlantCrop == crop);
        foreach (var (id, b) in _buildingButtons)
            b.SetPressedNoSignal(_tool.Mode is ToolMode.Building or ToolMode.FoundSettlement && _tool.BuildingId == id);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key is { CtrlPressed: false, AltPressed: false, MetaPressed: false })
        {
            UiWindow? window = key.Keycode switch
            {
                Key.C => Cities,
                Key.Y => Diplomacy,
                Key.L => ShipList,
                Key.G => Statistics,
                Key.N => Events,
                _ => null,
            };
            if (key.Keycode == Key.M) LargeMap.Toggle();
            else if (window is not null) window.Toggle();
            if (key.Keycode == Key.M || window is not null)
            {
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (!_driver.CanControlSpeed) return;
        if (e.IsActionPressed("speed_pause")) _driver.SetSpeed(Sim.IsPaused ? _lastSpeed : 0);
        else if (e.IsActionPressed("speed_1")) _driver.SetSpeed(1);
        else if (e.IsActionPressed("speed_2")) _driver.SetSpeed(2);
        else if (e.IsActionPressed("speed_4")) _driver.SetSpeed(4);
        else return;
        GetViewport().SetInputAsHandled();
    }

    // ---------------------------------------------------------------- feedback

    private void OnSimEvent(SimEvent e)
    {
        if (e.Type == SimEventType.PlayerDefeated && e.PlayerId != Player)
        {
            if (Sim.State.Players.TryGetValue(e.PlayerId, out var loser)) Report(e, $"{loser.Name} has been defeated", Palette.UiGood);
            return;
        }
        if (e.PlayerId != Player && e.PlayerId != SimConstants.NoPlayer) return;
        switch (e.Type)
        {
            // DD-071..073 land military.
            case SimEventType.UnitTrained:
                Report(e, $"Unit trained: {UnitName(e.Message)}", Palette.UiGood);
                break;
            case SimEventType.UnitKilled:
                Report(e, $"Your {UnitName(e.Message)} was killed", Palette.UiBad);
                break;
            case SimEventType.EmbarkShipFull:
                Report(e, $"{ShipName(e.EntityId)} is full: {e.Value} unit(s) stay ashore", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.SettlementConquered:
                Report(e, $"You conquered {e.Message ?? "a settlement"}!", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.SettlementLost:
                Report(e, $"{e.Message ?? "A settlement"} was captured by {PlayerName((int)e.Value)}", Palette.UiBad);
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.PlayerDefeated:
                Report(e, "You have been defeated: no settlement, ship or land unit left", Palette.UiBad);
                break;
            case SimEventType.CommandRejected:
                Toast(GameText.Rejection(e.Reason, e.Message), Palette.UiBad);
                SoundFx.Play(Sfx.Reject);
                break;
            case SimEventType.BuildingPlaced:
                SoundFx.Play(Sfx.Place);
                break;
            case SimEventType.SettlementFounded:
                if (Sim.State.Settlements.TryGetValue(e.EntityId, out var s)) Report(e, $"Settlement founded: {s.Name}", Palette.UiGood);
                if (_tool.Mode == ToolMode.FoundSettlement) _tool.Cancel();
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ShipBuilt:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var ship)) Report(e, $"Ship launched: {ship.Name}", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ResidenceUpgraded:
                Toast($"Residence upgraded to {Sim.Content.FindBuilding(e.Message ?? "")?.Name ?? "next tier"}", Palette.UiGood);
                break;
            case SimEventType.ResidenceDowngraded:
                Report(e, $"Residence downgraded to {Sim.Content.FindBuilding(e.Message ?? "")?.Name ?? "a lower tier"} (needs unmet)", Palette.UiBad);
                break;
            case SimEventType.TradingPostUpgraded:
                Report(e, $"Trading Post upgraded to {e.Message ?? "the next tier"}", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.RouteWarning:
                if (Sim.State.TradeRoutes.TryGetValue(e.EntityId, out var route) && Enum.IsDefined(typeof(RouteWarning), (int)e.Value))
                    Report(e, $"{route.Name}: {GameText.Warning((RouteWarning)(int)e.Value)}", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.Notification:
                if (e.Reason == 0 && e.CommandType is not null) break; // batch placement summary: placement sounds suffice
                if (!string.IsNullOrEmpty(e.Message)) Toast(e.Reason != 0 ? GameText.Rejection(e.Reason, e.Message) : e.Message, new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.GameSpeedChanged:
                _refresh = 0;
                break;
            case SimEventType.MatchEnded:
                Report(e, "The match has ended", Palette.UiText);
                break;
            // DD-049 disasters (only the owner's own buildings reach this point).
            case SimEventType.BuildingCaughtFire:
                Report(e, $"Fire! {BuildingName(e.Message)} is burning", Palette.UiBad);
                break;
            case SimEventType.FireExtinguished:
                Report(e, $"Fire at {BuildingName(e.Message)} put out", Palette.UiGood);
                break;
            case SimEventType.BuildingBurnedDown:
                Report(e, $"{BuildingName(e.Message)} burned down", Palette.UiBad);
                break;
            case SimEventType.PlagueOutbreak:
                Report(e, $"Plague outbreak in a {BuildingName(e.Message)}", Palette.UiBad);
                break;
            case SimEventType.PlagueEnded:
                Report(e, e.Value != 0 ? $"Doctor cured the plague in a {BuildingName(e.Message)}" : $"Plague in a {BuildingName(e.Message)} has ended", Palette.UiGood);
                break;
            // DD-059: one shared text so repeated emigration from several houses stacks into one toast.
            case SimEventType.ResidentsEmigrated:
                Report(e, "Unhappy residents are leaving their houses", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.ResidenceDecayed:
                Report(e, $"An empty {BuildingName(e.Message)} has fallen into ruin", Palette.UiBad);
                break;
            case SimEventType.ShipRepaired:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var repaired)) Report(e, $"Ship repaired: {repaired.Name}", Palette.UiGood);
                break;
            case SimEventType.SettlementTradeExecuted:
                if (Sim.State.Settlements.TryGetValue(e.EntityId, out var traded))
                    Report(e, $"{traded.Name} {(e.Value > 0 ? "sold" : "bought")} {Math.Abs(e.Value)} {GameText.ResourceName(Sim, e.Message ?? "")} {(e.Value > 0 ? "to" : "from")} another player", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.MarketCartLost:
                Report(e, "A market cart was lost with its building", Palette.UiBad);
                break;
            case SimEventType.MonumentUnlocked:
                Report(e, "Your citizens are proud: the Monument can now be built", Palette.UiGood);
                _refresh = 0;
                break;
            case SimEventType.TriumphalArchUnlocked:
                var beaten = Sim.State.Players.TryGetValue(e.EntityId, out var victim) ? victim.Name : "an opponent";
                Report(e, $"Victory over {beaten}: you may build a Triumphal Arch ({e.Value} earned)", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                _refresh = 0;
                break;
            case SimEventType.BuildingCompleted when Sim.Content.FindBuilding(e.Message ?? "")?.TaxTolerance is { } tolerance:
                Report(e, $"{BuildingName(e.Message)} completed: {Sim.Content.FindTier(tolerance.TierId)?.Name ?? tolerance.TierId} tolerate higher taxes for a while", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.ShipSold:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var sold))
                    Report(e, e.Value > 0 ? $"{sold.Name} sold for {e.Value:N0} coins" : $"Bought {sold.Name} for {-e.Value:N0} coins", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.MineDepleted:
                Report(e, $"The ore under your {BuildingName(e.Message)} is exhausted", Palette.UiBad);
                break;
            case SimEventType.ShipDestroyed:
                Report(e, $"Your {Sim.Content.FindShip(e.Message ?? "")?.Name ?? "ship"} was sunk in naval combat", Palette.UiBad);
                break;
            // Own trades are the player's doing (or a route's): logged without a toast.
            case SimEventType.TradeExecuted when e.Value != 0:
            {
                var visitor = Sim.State.Ships.TryGetValue(e.EntityId, out var tradeShip) ? tradeShip.Name
                    : Sim.State.MarketCarts.TryGetValue(e.EntityId, out var cart) ? cart.Name : "Your ship";
                var verb = e.Value < 0 ? "bought" : "sold";
                Log(e, $"{visitor} {verb} {Math.Abs(e.Value)} {GameText.ResourceName(Sim, e.Message ?? "")}", Palette.UiText);
                break;
            }
            default:
                OnCombatOrPirateEvent(e);
                break;
        }
    }

    private static readonly Color PirateWarn = new(1f, 0.7f, 0.4f);

    /// <summary>DD-069 building combat and pirate events (Value carries the crew id), DD-083 native events (Value
    /// carries the tribe id).</summary>
    private void OnCombatOrPirateEvent(SimEvent e)
    {
        var crew = PirateView.CrewName(Sim, (int)e.Value);
        switch (e.Type)
        {
            // Every shot is an event: a merged toast only, no log spam.
            case SimEventType.BuildingAttacked:
                Toast($"Your {BuildingName(Sim.State.Buildings.TryGetValue(e.EntityId, out var hit) ? hit.DefId : null)} is under fire", Palette.UiBad);
                break;
            case SimEventType.BuildingDestroyed:
                Report(e, $"Your {BuildingName(e.Message)} was destroyed", Palette.UiBad);
                break;
            case SimEventType.BuildingRepaired:
                Report(e, $"{BuildingName(e.Message)} repaired", Palette.UiGood);
                break;
            case SimEventType.PirateWaveArrived:
                Report(e, e.Message == "return" ? $"{crew} are back, their hideout is unknown" : $"Pirate sails sighted: {crew} have arrived", PirateWarn);
                break;
            case SimEventType.PirateRaidWarning:
                Report(e, $"{crew} are closing in on {SettlementName(e.EntityId)}", PirateWarn);
                break;
            case SimEventType.PirateRaid:
                Report(e, $"{crew} raided {SettlementName(e.EntityId)}{LootText(e.Message)}", Palette.UiBad);
                break;
            case SimEventType.PirateRaidAborted:
                Report(e, $"{crew} called off their raid on {SettlementName(e.EntityId)}", Palette.UiGood);
                break;
            case SimEventType.PirateNestFounded:
                Report(e, KnowsCrew((int)e.Value) ? $"{crew} have built a nest" : "Rumours say a pirate crew has built a nest", PirateWarn);
                break;
            case SimEventType.PirateNestUpgraded:
                if (KnowsCrew((int)e.Value)) Report(e, $"{crew} expanded their nest: {e.Message}", PirateWarn);
                break;
            case SimEventType.PirateRevierExpanded:
                if (KnowsCrew((int)e.Value)) Report(e, $"{crew} have extended their waters", PirateWarn);
                break;
            case SimEventType.PirateNoNestSite:
                // Emitted on every retry: log each crew and reason once.
                if (_noSiteLogged.Add((e.Value, e.Message ?? "")))
                    Log(e, $"{crew} found no place for a hideout ({NoSiteText(e.Message)})", Palette.UiTextDim);
                break;
            case SimEventType.PirateNestDestroyed:
                Report(e, e.Message == Player.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    ? $"The nest of {crew} is destroyed. The bounty is yours!" : $"The nest of {crew} was destroyed", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.PirateIntelUpdated when e.Message is "rumor" or "known":
                Report(e, e.Message == "known" ? $"The waters of {crew} are now known" : $"Rumours of {crew} reach your harbours", PirateWarn);
                break;
            case SimEventType.PirateTributePaid:
                Report(e, e.Message == "contract" ? $"{crew} are now hunting your rival" : $"Tribute paid: {crew} leave you alone for now", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.PirateTributeVoided:
                Report(e, $"You attacked {crew}: your tribute is void", PirateWarn);
                break;
            case SimEventType.PiratesHiredAgainstYou:
                Report(e, $"Someone has hired {crew} against you", Palette.UiBad);
                break;
            case SimEventType.PirateCrewClash:
                Report(e, $"Pirate crews clash: {PirateView.CrewName(Sim, ParseInt(e.Message))} sank a ship of {crew}", PirateWarn);
                break;
            case SimEventType.PirateWaveDefeated:
                Report(e, e.Message == "final" ? $"{crew} are defeated for good" : $"{crew} are beaten, but they will return", Palette.UiGood);
                break;
            case SimEventType.PirateShipSurrendered:
                Report(e, $"{ShipName(e.EntityId)} struck its colours to {crew}{(e.Message == "auto" ? " (automatic)" : "")}", PirateWarn);
                break;
            case SimEventType.PirateShipPlundered:
                Report(e, $"{crew} plundered {ShipName(e.EntityId)}{LootText(e.Message)}", Palette.UiBad);
                break;
            // DD-083 natives.
            case SimEventType.NativeVillageDiscovered:
                Report(e, $"You discovered the village of {e.Message ?? "a native tribe"}: barter goods for their wares", Palette.UiGood);
                break;
            case SimEventType.NativeWarDeclared:
                Report(e, $"You are at war with {e.Message ?? "the natives"}", Palette.UiBad);
                break;
            case SimEventType.NativeVillageDestroyed:
                if (e.PlayerId == Player)
                {
                    Report(e, e.EntityId != 0
                        ? $"The village of {e.Message} is destroyed. A curse of drought lies on {SettlementName(e.EntityId)}"
                        : $"The village of {e.Message} is destroyed. Its spirits curse you", Palette.UiBad);
                    SoundFx.Play(Sfx.Reject);
                }
                else Report(e, $"The village of {e.Message ?? "a native tribe"} was destroyed", new Color(1f, 0.8f, 0.45f));
                break;
            case SimEventType.NativeRelocationRequested:
                Report(e, $"{NativeView.TribeName(Sim, (int)e.Value)} accepted your goods and are moving away", Palette.UiGood);
                SoundFx.Play(Sfx.Coin);
                break;
            case SimEventType.NativeVillageRelocated:
                Report(e, $"{NativeView.TribeName(Sim, (int)e.Value)} have settled their new village; the old land is free", Palette.UiGood);
                break;
        }
    }

    private readonly HashSet<(long, string)> _noSiteLogged = [];

    private static string NoSiteText(string? reason) => reason switch
    {
        nameof(PirateNoSiteReason.NoFreeIsland) => "no free island left",
        nameof(PirateNoSiteReason.NoValidSite) => "no island with room for a nest",
        nameof(PirateNoSiteReason.NoReachableWater) => "no reachable water",
        _ => reason ?? "",
    };

    private bool KnowsCrew(int crewId) =>
        Sim.State.Players.TryGetValue(Player, out var p) && p.PirateIntel is { } known && known.TryGetValue(crewId, out var intel)
        && intel?.Level == PirateIntelLevel.Known;

    private string SettlementName(int id) => Sim.State.Settlements.TryGetValue(id, out var s) ? s.Name : "your Trading Post";
    private string ShipName(int id) => Sim.State.Ships.TryGetValue(id, out var s) ? s.Name : "Your ship";
    private static int ParseInt(string? s) => int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    /// <summary>": 5 Wood, 2 Tools" from the sim's "res:amount,…" summary.</summary>
    private string LootText(string? summary)
    {
        if (string.IsNullOrEmpty(summary)) return "";
        var parts = new List<string>();
        foreach (var item in summary.Split(','))
        {
            var i = item.IndexOf(':');
            if (i > 0) parts.Add($"{item[(i + 1)..]} {GameText.ResourceName(Sim, item[..i])}");
        }
        return parts.Count > 0 ? ": " + string.Join(", ", parts) : "";
    }

    private Vector3? PirateLocation(SimEvent e)
    {
        var crewId = (int)e.Value;
        switch (e.Type)
        {
            case SimEventType.PirateRaidWarning or SimEventType.PirateRaid or SimEventType.PirateRaidAborted:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var s) ? BuildingCenter(s.TradingPostBuildingId) : null;
            case SimEventType.PirateWaveArrived or SimEventType.PirateTributePaid or SimEventType.PirateCrewClash
                or SimEventType.PirateShipSurrendered or SimEventType.PirateShipPlundered:
                return Sim.State.Ships.TryGetValue(e.EntityId, out var ship) ? new Vector3((float)ship.X, 0, (float)ship.Y) : null;
            case SimEventType.PirateNestFounded or SimEventType.PirateNestUpgraded or SimEventType.PirateNestDestroyed or SimEventType.PirateIntelUpdated
                or SimEventType.PirateRevierExpanded:
                foreach (var z in PirateView.Zones(Sim, Player))
                    if (z.Crew.Id == crewId) return new Vector3(z.Center.X, 0, z.Center.Y);
                return e.Type == SimEventType.PirateNestDestroyed ? BuildingCenter(e.EntityId) : null;
            default:
                return null;
        }
    }

    /// <summary>DD-064: toast plus an entry in the event list.</summary>
    private void Report(SimEvent e, string text, Color color)
    {
        Toast(text, color);
        Log(e, text, color);
    }

    private void Log(SimEvent e, string text, Color color) =>
        EventLog.Add((long)SimTime.TicksToSeconds(e.Tick), text, color, EventLocation(e));

    /// <summary>World position an event refers to (building, ship, settlement or market cart), if it still exists.</summary>
    private Vector3? EventLocation(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.ShipBuilt or SimEventType.ShipRepaired or SimEventType.ShipSold or SimEventType.TradeExecuted:
                if (Sim.State.Ships.TryGetValue(e.EntityId, out var ship)) return new Vector3((float)ship.X, 0, (float)ship.Y);
                if (Sim.State.MarketCarts.TryGetValue(e.EntityId, out var cart)) return new Vector3((float)cart.X, 0, (float)cart.Y);
                return null;
            case SimEventType.SettlementFounded or SimEventType.SettlementTradeExecuted:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var s) ? BuildingCenter(s.TradingPostBuildingId) : null;
            case SimEventType.MarketCartLost:
                return BuildingCenter((int)e.Value);
            case SimEventType.RouteWarning or SimEventType.MatchEnded or SimEventType.MonumentUnlocked or SimEventType.Notification:
                return null;
            // DD-071..073 military events.
            case SimEventType.UnitTrained:
                return Sim.State.Units.TryGetValue(e.EntityId, out var unit) ? new Vector3((float)unit.X, 0, (float)unit.Y) : BuildingCenter((int)e.Value);
            case SimEventType.UnitKilled or SimEventType.PlayerDefeated or SimEventType.UnitAttacked or SimEventType.TriumphalArchUnlocked:
                return null;
            case SimEventType.EmbarkShipFull:
                return Sim.State.Ships.TryGetValue(e.EntityId, out var full) ? new Vector3((float)full.X, 0, (float)full.Y) : null;
            case SimEventType.SettlementConquered or SimEventType.SettlementLost:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var taken) ? BuildingCenter(taken.TradingPostBuildingId) : null;
            case SimEventType.NativeVillageDiscovered or SimEventType.NativeWarDeclared or SimEventType.NativeRelocationRequested
                or SimEventType.NativeVillageRelocated:
                return NativeView.Tribe(Sim, (int)e.Value) is { } tribe ? BuildingCenter(tribe.ChiefHutBuildingId) : null;
            case SimEventType.NativeVillageDestroyed:
                return Sim.State.Settlements.TryGetValue(e.EntityId, out var drought) ? BuildingCenter(drought.TradingPostBuildingId) : null;
            case >= SimEventType.PirateWaveArrived:
                return PirateLocation(e);
            default:
                return BuildingCenter(e.EntityId);
        }
    }

    private Vector3? BuildingCenter(int buildingId)
    {
        if (!Sim.State.Buildings.TryGetValue(buildingId, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def) return null;
        var (x, y) = Simulation.World.Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)x, 0, (float)y);
    }

    private string BuildingName(string? defId) => Sim.Content.FindBuilding(defId ?? "")?.Name ?? "building";
    private string UnitName(string? defId) => Sim.Content.FindUnit(defId ?? "")?.Name ?? "unit";
    private string PlayerName(int playerId) => Sim.State.Players.TryGetValue(playerId, out var p) ? p.Name : "another player";

    private sealed class ToastEntry
    {
        public required PanelContainer Panel;
        public required Label Label;
        public required string Text;
        public int Count = 1;
        public double Age;
    }

    private const double ToastLifetime = 4.0;
    private readonly List<ToastEntry> _toastEntries = new();

    /// <summary>Short message under the top bar; identical messages are merged.</summary>
    public void Toast(string text, Color color)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var t in _toastEntries)
        {
            if (t.Text != text) continue;
            t.Count++;
            t.Age = 0;
            t.Label.Text = $"{text}  (x{t.Count})";
            return;
        }
        if (_toastEntries.Count >= 5)
        {
            _toastEntries[0].Panel.QueueFree();
            _toastEntries.RemoveAt(0);
        }
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var label = UiTheme.Label(text, 15, color);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        panel.AddChild(label);
        _toasts.AddChild(panel);
        _toastEntries.Add(new ToastEntry { Panel = panel, Label = label, Text = text });
    }

    private void UpdateToasts(double delta)
    {
        for (var i = _toastEntries.Count - 1; i >= 0; i--)
        {
            var t = _toastEntries[i];
            t.Age += delta;
            var fade = t.Age - (ToastLifetime - 0.6);
            t.Panel.Modulate = new Color(1, 1, 1, fade > 0 ? (float)Math.Max(0, 1 - fade / 0.6) : 1f);
            if (t.Age < ToastLifetime) continue;
            t.Panel.QueueFree();
            _toastEntries.RemoveAt(i);
        }
    }

    /// <summary>Texts of the visible toasts (smoke test / diagnostics).</summary>
    public IEnumerable<string> ToastTexts => _toastEntries.Select(t => t.Text);
}

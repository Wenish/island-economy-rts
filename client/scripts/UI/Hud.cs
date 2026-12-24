using System.Text;
using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Windows the top bar and hotkeys open (<see cref="Hud.OpenWindow"/>). Later work packages swap the
/// targets (Economy becomes the tabbed Economy window, Fleet the Fleet window) without touching the callers.</summary>
public enum HudWindow
{
    /// <summary>Economy window, G (last used tab).</summary>
    Economy,
    /// <summary>Fleet, L. Closes the docked route editor first when it is open.</summary>
    Fleet,
    /// <summary>Diplomacy, Y.</summary>
    Diplomacy,
    /// <summary>Events log, N.</summary>
    Events,
    /// <summary>Economy window on Population, C (was the city list).</summary>
    Cities,
    /// <summary>Economy window on Finance (treasury click).</summary>
    Finance,
    /// <summary>Economy window on Goods (stock dropdown primary).</summary>
    Goods,
    /// <summary>Trade route editor.</summary>
    Routes,
}

/// <summary>In-match HUD (design H01, DD-087). The world is the focus, the HUD sits at the edges:
/// <list type="bullet">
/// <item><see cref="TopBar"/> (UI/Hud/TopBar.cs): switcher, treasury, population, pinned goods, All goods, window
/// buttons, clock, speed, menu.</item>
/// <item><see cref="NotificationStack"/> (UI/Hud/Notifications.cs) top right, fed by <see cref="Toast"/> and the sim
/// events in UI/Hud/HudEvents.cs, which also fill the <see cref="EventLog"/>.</item>
/// <item><see cref="MapCluster"/> (UI/Hud/MapCluster.cs) bottom right: goal, score, minimap, layer toggles.</item>
/// <item><see cref="StockDropdown"/> (UI/Hud/StockDropdown.cs), H04.</item>
/// <item>Build dock and build menu (UI/Hud/BuildDock.cs, UI/Hud/HudConstruction.cs), selection panels bottom left,
/// floating windows.</item>
/// <item><see cref="Escape"/> (UI/Hud/EscapeStack.cs): what Esc closes first.</item>
/// </list>
/// Reads sim state and submits commands only (via <see cref="UiActions"/>).</summary>
public sealed partial class Hud : Control
{
    private SimDriver _driver = null!;
    private BuildTool _tool = null!;
    private CameraRig _camera = null!;
    private Selection _selection = null!;
    private UiActions _actions = null!;

    private HBoxContainer _bottom = null!;
    private TopBar _topBar = null!;
    private MapCluster _mapCluster = null!;
    private StockDropdown? _stock;
    private PopupHandle? _stockPopup;
    private double _refresh, _scoreRefresh, _stockRefresh, _goodsWatch;
    private int _lastSpeed = 1;
    private readonly StringBuilder _sb = new(256);

    public event Action? MenuRequested;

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
    /// <summary>Economy window (E01 to E03): Goods, Population, Finance, Statistics.</summary>
    public EconomyWindow Economy { get; private set; } = null!;
    /// <summary>Facade: Economy window on the Finance tab.</summary>
    public EconomyTabHandle Finance { get; private set; } = null!;
    /// <summary>Facade: Economy window on the Population tab (old city list).</summary>
    public EconomyTabHandle Cities { get; private set; } = null!;
    public DiplomacyWindow Diplomacy { get; private set; } = null!;
    /// <summary>Fleet window (F01). Named ShipList for the tests that used the old ship list.</summary>
    public FleetWindow ShipList { get; private set; } = null!;
    /// <summary>Facade: Economy window on the Statistics tab.</summary>
    public EconomyTabHandle Statistics { get; private set; } = null!;
    public EventLogWindow Events { get; private set; } = null!;
    /// <summary>DD-064: client-side samples for the statistics graphs, goods chips and the event list (not saved).</summary>
    public EconomyHistory History { get; } = new();
    public EventLog EventLog { get; } = new();
    public PerformanceOverlay Performance { get; } = new();
    public Minimap Minimap { get; private set; } = null!;
    public ChatPanel Chat { get; private set; } = null!;
    public LargeMapOverlay LargeMap { get; private set; } = null!;
    /// <summary>What the island under the pointer offers, on the large map (DD-115).</summary>
    public IslandCard IslandCard { get; private set; } = null!;
    /// <summary>Notification cards top right.</summary>
    public NotificationStack Notifications { get; } = new();
    /// <summary>DD-118: beginner guide (step card top right).</summary>
    public GuideController Guide { get; private set; } = null!;
    /// <summary>Esc layering: register popups, tools and windows here, <c>MatchControls</c> closes the top one.</summary>
    public EscapeStack Escape { get; } = new();

    private GameSimulation Sim => _driver.Sim;
    private int Player => _driver.LocalPlayerId;

    internal SimDriver Driver => _driver;
    internal GameSimulation GameSim => _driver.Sim;
    internal int LocalPlayer => _driver.LocalPlayerId;
    internal CameraRig Camera => _camera;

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

        // Bottom left: selection panels (WP-5 rebuilds them at 420 wide).
        _bottom = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _bottom.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _bottom.GrowVertical = GrowDirection.Begin;
        _bottom.OffsetLeft = 16;
        _bottom.OffsetBottom = -16;
        _bottom.OffsetTop = -16;
        AddChild(_bottom);
        BuildSelectionSlot();

        var constructionMenu = BuildConstructionMenu();
        // DD-079: spectators watch only, so there is nothing to build.
        _dock.Visible = !_driver.IsSpectator;

        Minimap = new Minimap();
        Minimap.Initialize(_driver, _camera, _selection, ships);
        LargeMap = new LargeMapOverlay();
        LargeMap.Initialize(Minimap);
        _mapCluster = new MapCluster(this, Minimap);
        AddChild(_mapCluster);

        Guide = new GuideController(this);
        AddChild(Guide);
        AddChild(Guide.Card);
        AddChild(Notifications);
        Notifications.JumpRequested += p => _camera.FocusOn(p);
        Notifications.MoreRequested += () => OpenWindow(HudWindow.Events);

        _topBar = new TopBar(this);
        _topBar.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        AddChild(_topBar);

        Chat = new ChatPanel();
        AddChild(Chat);
        Chat.Initialize(_driver);
        Chat.OpenChanged += open => _bottom.Visible = !open; // O05: the open chat takes the selection panel's place
        AddChild(Performance);
        Performance.Initialize(_driver, _topBar, Notifications);
        BuildTooltip();
        BuildWindows();
        AddChild(LargeMap);
        IslandCard = new IslandCard(_driver, LargeMap);
        AddChild(IslandCard);

        Escape.Register(EscLayer.Popup, () => _stockPopup?.IsOpen == true, () => _stockPopup?.Close());
        Escape.Register(EscLayer.Popup, () => Chat.IsOpen, Chat.Close);
        Escape.Register(EscLayer.Popup, () => LargeMap.Visible, LargeMap.Toggle);
        RegisterBuildEscape();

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
        ReportRunningDisasters();
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.EventRaised -= OnSimEvent;
        _stockPopup?.Close();
    }

    // ---------------------------------------------------------------- layout

    private void BuildSelectionSlot()
    {
        // Fixed-width slot bottom left.
        var slot = new VBoxContainer { CustomMinimumSize = new Vector2(SelectionPanel.Width, 0), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkEnd };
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
        ShipPanel.OpenRoutes += id => { Routes.Open(); if (id != 0) Routes.SelectRoute(id); };
        ShipPanel.NewRouteForShips += ships => Routes.NewRouteForShips(ships);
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
        foreach (SelectionPanel panel in new SelectionPanel[] { UnitPanel, ShipPanel, BuildingPanel, MarketCartPanel })
        {
            panel.Tool = _tool;
            panel.TopEdge = () => _placement.TopLeftBottom;
            panel.History = History;
            panel.JumpRequested += p => _camera.FocusOn(p);
            Escape.RegisterWindow(panel, panel.Close);
        }
    }

    private void BuildWindows()
    {
        // Every window is a UiWindow: kit frame, window zone, Enter = brass primary, Esc through the Esc stack.
        Cargo = AddWindow(new CargoWindow(), "Cargo");
        Trader = AddWindow(new TraderWindow(), "Trader");
        TradeMenu = AddWindow(new TradeOfferWindow(), "Trade menu");
        ForeignTrade = AddWindow(new ForeignTradeWindow(), "Trading Post");
        ForeignTrade.OpenDiplomacy += () => Diplomacy.Open();
        Routes = AddWindow(new TradeRouteEditor(), "Trade routes");
        Routes.Message += t => Toast(t, Palette.UiBad);
        Economy = new EconomyWindow();
        Economy.Attach(this, _tool, _camera);
        AddWindow(Economy, "Economy");
        Escape.Register(EscLayer.Popup, () => Economy.Markers.Active, Economy.Markers.Clear);
        Finance = new EconomyTabHandle(Economy, EconomyTab.Finance);
        Cities = new EconomyTabHandle(Economy, EconomyTab.Population);
        Statistics = new EconomyTabHandle(Economy, EconomyTab.Statistics);
        Diplomacy = AddWindow(new DiplomacyWindow(), "Diplomacy");
        ShipList = AddWindow(new FleetWindow(), "Fleet");
        ShipList.Editor = Routes;
        Events = AddWindow(new EventLogWindow { Log = EventLog }, "Events");
        PirateNest = AddWindow(new PirateNestWindow(), "Pirate nest");
        NativeVillage = AddWindow(new NativeVillageWindow(), "Native village");
        Trader.Closed += () => { if (_selection.TraderId != 0) _selection.Clear(); };
    }

    private T AddWindow<T>(T window, string title) where T : UiWindow
    {
        window.Visible = false;
        AddChild(window);
        window.Setup(_driver, _actions, _selection, title);
        window.JumpRequested += p => _camera.FocusOn(p);
        Escape.RegisterWindow(window, window.Close);
        window.Raised += () => Escape.Raise(window);
        return window;
    }

    private UiWindow? WindowFor(HudWindow w) => w switch
    {
        HudWindow.Fleet => Routes.Visible ? Routes : ShipList,
        HudWindow.Diplomacy => Diplomacy,
        HudWindow.Events => Events,
        HudWindow.Routes => Routes,
        _ => null,
    };

    /// <summary>Tab of the Economy window a HUD window maps to (null tab = last used).</summary>
    private static bool IsEconomy(HudWindow w, out EconomyTab? tab)
    {
        tab = w switch
        {
            HudWindow.Cities => EconomyTab.Population,
            HudWindow.Finance => EconomyTab.Finance,
            HudWindow.Goods => EconomyTab.Goods,
            _ => null,
        };
        return w is HudWindow.Economy or HudWindow.Cities or HudWindow.Finance or HudWindow.Goods;
    }

    /// <summary>Opens a window (top bar buttons, hotkeys, notification chip).</summary>
    public void OpenWindow(HudWindow w)
    {
        if (IsEconomy(w, out var tab)) Economy.Open(tab);
        else WindowFor(w)?.Open();
    }

    /// <summary>Opens or closes a window.</summary>
    public void ToggleWindow(HudWindow w)
    {
        if (IsEconomy(w, out var tab)) Economy.Toggle(tab);
        else WindowFor(w)?.Toggle();
    }

    internal void RequestMenu() => MenuRequested?.Invoke();

    /// <summary>Opens the H04 stock dropdown for the island under the camera, or closes it.</summary>
    public void ToggleStockDropdown()
    {
        if (_stockPopup?.IsOpen == true)
        {
            _stockPopup.Close();
            return;
        }
        if (CurrentSettlement() is not { } settlement) return;
        _stock = new StockDropdown(this, settlement);
        _stock.OverviewRequested += () =>
        {
            _stockPopup?.Close();
            OpenWindow(HudWindow.Goods);
        };
        _stockPopup = PopupLayer.Open(_topBar.StockAnchor, _stock, false, () => _stock = null);
        _stockRefresh = 0.5;
    }

    /// <summary>True while the stock dropdown is open (tests).</summary>
    public bool StockDropdownOpen => _stockPopup?.IsOpen == true;

    // ---------------------------------------------------------------- updates

    public override void _Process(double delta) { var t = Core.FrameProfile.Now(); ProcessTimed(delta); Core.FrameProfile.Add("Hud", t); }
    private void ProcessTimed(double delta)
    {
        if (_driver?.Sim is null) return;
        History.Update(Sim, Player);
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
            _mapCluster.Refresh();
        }
        if (_stock is not null && _stockPopup?.IsOpen == true)
        {
            _stockRefresh -= delta;
            if (_stockRefresh <= 0)
            {
                _stockRefresh = 0.5;
                _stock.Refresh();
            }
        }
        _goodsWatch -= delta;
        if (_goodsWatch <= 0)
        {
            _goodsWatch = 2;
            WatchGoods();
        }
        UpdateTooltip();
        ArrangeGuide();
        Notifications.LimitHeight(_mapCluster.GlobalPosition.Y - Notifications.GlobalPosition.Y - 16);
        Notifications.Update(delta);
        // Windows draw above the cards. While an open window overlaps them the stack hides instead of showing cut
        // cards. They keep ageing into the Events log, urgent ones come back when the window closes.
        Notifications.Visible = !WindowCovers(Notifications.GetGlobalRect());
        _camera.HoldEdgeScroll = DraggedWindow();
    }

    /// <summary>Space the notifications need below the guide card, about two cards. With less they stand to its left.</summary>
    private const float NoticeSpace = 170;

    /// <summary>Guide card top right (narrow next to an open window), notifications below it.</summary>
    private void ArrangeGuide()
    {
        float top = UiTokens.TopBarHeight + 16, right = -16;
        var card = Guide.Card;
        if (card.Visible)
        {
            var bottom = _mapCluster.GlobalPosition.Y - 16;
            var wide = new Rect2(Size.X - 16 - GuideCard.Wide, top, GuideCard.Wide, card.Size.Y);
            card.Arrange(WindowCovers(wide) ? GuideCard.Narrow : GuideCard.Wide, bottom - top);
            if (bottom - (top + card.Size.Y + 8) >= NoticeSpace) top += card.Size.Y + 8;
            else right -= card.Size.X + 8;
        }
        if (Notifications.OffsetTop == top && Notifications.OffsetRight == right) return;
        Notifications.OffsetTop = top;
        Notifications.OffsetRight = right;
        Notifications.OffsetLeft = right - 340;
    }

    /// <summary>A click anywhere on a window brings it in front of the other windows.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        for (Node? node = GetViewport().GuiGetHoveredControl(); node is not null && node != this; node = node.GetParent())
        {
            if (node is not UiWindow window) continue;
            window.BringToFront();
            return;
        }
    }

    private bool DraggedWindow()
    {
        foreach (var child in GetChildren())
            if (child is UiWindow { Visible: true, Dragging: true }) return true;
        return false;
    }

    private bool WindowCovers(Rect2 rect)
    {
        foreach (var child in GetChildren())
            if (child is UiWindow { Visible: true } w && w.GetGlobalRect().Intersects(rect)) return true;
        return false;
    }

    /// <summary>The own settlement on the island under the camera, else the first own settlement.</summary>
    internal SettlementState? CurrentSettlement()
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

    /// <summary>Moves the camera to a settlement's Trading Post (settlement switcher).</summary>
    internal void FocusSettlement(SettlementState s)
    {
        if (BuildingCenter(s.TradingPostBuildingId) is { } p) _camera.FocusOn(p);
    }

    private readonly HashSet<string> _surveyed = new();
    private bool _surveyReady;

    private void Refresh()
    {
        if (!Sim.State.Players.ContainsKey(Player)) return;
        foreach (var island in Sim.Map.Islands)
        {
            if (!_driver.IsExplored(island.Id)) continue;
            if (_surveyed.Add(island.Id) && _surveyReady)
                Notifications.Push(new Notice(NotificationPriority.Info, $"{island.Name} surveyed", SurveyText(island),
                    NotificationStack.Clock(Sim.CurrentTick), new Vector3(island.Anchor.X, 0, island.Anchor.Y), "Show on map"));
        }
        _surveyReady = true;
        _selection.Prune(Sim.State.Ships.ContainsKey, Sim.State.Buildings.ContainsKey, Sim.State.Traders.ContainsKey, Sim.State.MarketCarts.ContainsKey, Sim.State.Units.ContainsKey);
        _topBar.Refresh();
        if (Sim.State.Speed > 0) _lastSpeed = Sim.State.Speed;
        UpdateSelectionPanels();
        UpdateUnlocks();
    }

    private string SurveyText(Simulation.World.IslandDefinition island)
    {
        var survey = IslandSurvey.For(Sim, Player, island);
        return $"Fertility: {survey.CropNames}. Iron deposits: {survey.Iron}. Gold deposits: {survey.Gold}.";
    }

    // Goods that run out on an island (client-derived, H01 "Isla Verde runs out of Cloth"): one urgent card per
    // island and good until the stock recovers.
    private readonly HashSet<(int, string)> _goodsAlerts = new();

    private HashSet<string>? _needGoods;

    /// <summary>Goods residents consume (tier needs). Only these raise "runs out" cards, production chains run
    /// their intermediate goods empty all the time.</summary>
    private HashSet<string> NeedGoods()
    {
        if (_needGoods is not null) return _needGoods;
        _needGoods = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tier in Sim.Content.Tiers)
            foreach (var need in tier.Needs)
            {
                if (need.Kind != Simulation.Content.NeedKind.Good) continue;
                if (need.IsEitherOr) foreach (var t in need.Targets) _needGoods.Add(t);
                else _needGoods.Add(need.Target);
            }
        return _needGoods;
    }

    private void WatchGoods()
    {
        var needs = NeedGoods();
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId != Player) continue;
            foreach (var good in Sim.Content.Goods)
            {
                if (!needs.Contains(good.Id)) continue;
                var info = GoodsStock.Compute(Sim, History, s, good);
                var key = (s.Id, good.Id);
                var short_ = info.State is Kit.GoodsState.Empty or Kit.GoodsState.EmptySoon && info.Used > 0.01;
                if (!short_) { _goodsAlerts.Remove(key); continue; }
                if (!_goodsAlerts.Add(key)) continue;
                ReportGoodsShortage(s, good, info);
            }
        }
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

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key is { CtrlPressed: false, AltPressed: false, MetaPressed: false, ShiftPressed: false })
        {
            HudWindow? window = key.Keycode switch
            {
                Key.G => HudWindow.Economy,
                Key.L => HudWindow.Fleet,
                Key.Y => HudWindow.Diplomacy,
                Key.N => HudWindow.Events,
                Key.C => HudWindow.Cities,
                _ => null,
            };
            if (key.Keycode == Key.M) LargeMap.Toggle();
            else if (window is { } w) ToggleWindow(w);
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

    /// <summary>Short message as a notification card (warning for <see cref="Palette.UiBad"/>, else info). It fades
    /// after a few seconds, identical messages merge. The first line is the title, further lines the body. Kept as the general feedback API (saves, rejections).</summary>
    public void Toast(string text, Color color)
    {
        if (string.IsNullOrEmpty(text)) return;
        var priority = color == Palette.UiBad ? NotificationPriority.Warning : NotificationPriority.Info;
        var (title, body) = SplitTitle(text);
        Notifications.Push(new Notice(priority, title, body, Lifetime: 6));
    }

    private static (string Title, string? Body) SplitTitle(string text)
    {
        var nl = text.IndexOf('\n');
        return nl < 0 ? (text, null) : (text[..nl], text[(nl + 1)..]);
    }

    /// <summary>Card with what the clicked island offers (<paramref name="mountain"/>: the clicked mountain). There is
    /// one such card, the next click replaces it.</summary>
    public void ShowIslandInfo(Simulation.World.IslandDefinition island, TilePos? mountain)
    {
        var (title, body) = SplitTitle(GameText.Survey(Sim, Player, island, mountain));
        Notifications.Push(new Notice(NotificationPriority.Info, title, body, Key: "island-info", Replaces: true));
    }

    /// <summary>Texts of the visible notifications (smoke test / diagnostics).</summary>
    public IEnumerable<string> ToastTexts => Notifications.Titles;
}

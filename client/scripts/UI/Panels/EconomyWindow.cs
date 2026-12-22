using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Tabs of the <see cref="EconomyWindow"/>.</summary>
public enum EconomyTab
{
    /// <summary>E01: per good stock and flows, detail with chain and sellers.</summary>
    Goods,
    /// <summary>E02: tier cards, needs, next unlocks (key C).</summary>
    Population,
    /// <summary>E03: treasury, finance chart and lines, tax rates.</summary>
    Finance,
    /// <summary>Statistics graphs over 30 minutes.</summary>
    Statistics,
}

/// <summary>Economy window (frames E01 to E03, DD-087): the kit <see cref="WindowFrame"/> at 240,140 with 1440 x 800
/// (shrinks on small screens), tabs Goods, Population, Finance, Statistics and the scope selector (all islands or
/// one). Replaces the old Finance, Cities and Statistics windows, which stay reachable as
/// <see cref="EconomyTabHandle"/> facades (Hud.Finance, Hud.Cities, Hud.Statistics). Only reads sim state and submits
/// commands through <see cref="UiActions"/>. Enter runs the primary of the open tab, Esc closes (Hud.Escape).</summary>
public sealed partial class EconomyWindow : Control
{
    /// <summary>Design size at 100 %.</summary>
    public const int DesignWidth = 1440, DesignHeight = 800;

    private Hud _hud = null!;
    private WindowFrame _frame = null!;
    private Dropdown _scopeBox = null!;
    private readonly List<int> _scopeIds = new();
    private string _scopeKey = "";
    private EconomyPage[] _pages = [];
    private double _refresh;
    private EconomyTab _tab = EconomyTab.Goods;

    internal SimDriver Driver { get; private set; } = null!;
    internal UiActions Actions { get; private set; } = null!;
    internal Selection Selection { get; private set; } = null!;
    internal BuildTool Tool { get; private set; } = null!;
    internal CameraRig Camera { get; private set; } = null!;
    internal Hud Hud => _hud;
    internal GameSimulation Sim => Driver.Sim;
    internal int Player => Driver.LocalPlayerId;
    internal EconomyHistory History => _hud.History;

    /// <summary>Houses highlighted on the map by "Show houses missing ..." (E02).</summary>
    public HouseMarkers Markers { get; private set; } = null!;

    /// <summary>Scope: settlement id, 0 = all own islands.</summary>
    public int Scope { get; private set; }

    /// <summary>Open tab.</summary>
    public EconomyTab Tab => _tab;

    /// <summary>Raised when the window closes.</summary>
    public event Action? Closed;

    /// <summary>Builds the window. Called once by the HUD.</summary>
    public void Setup(Hud hud, SimDriver driver, UiActions actions, Selection selection, BuildTool tool, CameraRig camera)
    {
        _hud = hud;
        Driver = driver;
        Actions = actions;
        Selection = selection;
        Tool = tool;
        Camera = camera;
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;

        Markers = new HouseMarkers(this);
        hud.AddChild(Markers);
        hud.MoveChild(Markers, 0);

        _frame = new WindowFrame("Economy", "G");
        _frame.CloseRequested += Close;
        _frame.AddTabs("Goods", "Population", "Finance", "Statistics");
        _frame.Tabs.TabChanged += i => ShowTab((EconomyTab)i);
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            _frame.Body.AddThemeConstantOverride(side, 0);
        _scopeBox = new Dropdown(new[] { "All islands" }) { CustomMinimumSize = new Vector2(200, 36), TooltipText = "Show all your islands or one" };
        _scopeBox.ItemSelected += i =>
        {
            Scope = i >= 0 && i < _scopeIds.Count ? _scopeIds[i] : 0;
            foreach (var p in _pages) p.OnScopeChanged();
            RefreshNow();
        };
        _frame.HeaderExtras.AddChild(_scopeBox);
        AddChild(_frame);

        _pages =
        [
            new GoodsPage(), new PopulationPage(), new FinancePage(), new StatisticsPage(),
        ];
        var stack = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        foreach (var p in _pages)
        {
            p.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            p.Visible = false;
            stack.AddChild(p);
            p.Attach(this);
        }
        _frame.SetContent(stack);
        ShowTab(EconomyTab.Goods);
        if (EconomyShots.Requested() is { } shots) AddChild(new EconomyShots(this, shots));
        Callable.From(() => { if (GetViewport() is { } vp) vp.SizeChanged += Layout; Layout(); }).CallDeferred();
    }

    /// <summary>Opens the window, on <paramref name="tab"/> or the last used tab.</summary>
    public void Open(EconomyTab? tab = null)
    {
        Markers.Clear();
        if (tab is { } t) ShowTab(t);
        if (!Visible)
        {
            Visible = true;
            SoundFx.Play(Sfx.Click);
        }
        Layout();
        GetParent()?.MoveChild(this, -1);
        RefreshNow();
    }

    /// <summary>Closes the window.</summary>
    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        Closed?.Invoke();
    }

    /// <summary>Closes when open on <paramref name="tab"/> (or any tab for null), otherwise opens there.</summary>
    public void Toggle(EconomyTab? tab = null)
    {
        if (Visible && (tab is null || tab == _tab)) Close();
        else Open(tab);
    }

    /// <summary>Switches the tab (also from inside a page, e.g. Tax rates).</summary>
    internal void ShowTab(EconomyTab tab)
    {
        _tab = tab;
        _frame.Tabs.Selected = (int)tab;
        for (var i = 0; i < _pages.Length; i++) _pages[i].Visible = i == (int)tab;
        // Gap decision 6: finance is per player, so the Finance tab shows all islands without a selector.
        _scopeBox.Visible = _pages[(int)tab].UsesScope;
        if (IsInsideTree() && Driver?.Sim is not null) RefreshNow();
    }

    private void RefreshNow()
    {
        _refresh = 0.25;
        if (Driver?.Sim is null) return;
        RefreshScope();
        _pages[(int)_tab].Refresh();
    }

    /// <summary>Places the frame: 1440 x 800 centred (240,140 at 1920 x 1080), smaller when the screen is smaller,
    /// always below the top bar and above the build dock.</summary>
    private void Layout()
    {
        if (!IsInsideTree()) return;
        var screen = GetViewportRect().Size;
        const float top = 64, bottom = 88, side = 24;
        var w = Mathf.Min(DesignWidth, screen.X - 2 * side);
        var h = Mathf.Min(DesignHeight, screen.Y - top - bottom);
        var x = Mathf.Max(side, (screen.X - w) / 2);
        var y = Mathf.Clamp((screen.Y - h) / 2, top, Mathf.Max(top, screen.Y - bottom - h));
        _frame.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
        _frame.Size = new Vector2(w, h);
    }

    private void RefreshScope()
    {
        var key = string.Join(",", Sim.State.Settlements.Values.Where(s => s.OwnerId == Player).Select(s => $"{s.Id}:{s.Name}"));
        if (key == _scopeKey) return;
        _scopeKey = key;
        _scopeIds.Clear();
        _scopeIds.Add(0);
        var items = new List<DropdownItem> { new("All islands") };
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId != Player) continue;
            _scopeIds.Add(s.Id);
            items.Add(new DropdownItem(s.Name));
        }
        var index = Math.Max(0, _scopeIds.IndexOf(Scope));
        Scope = _scopeIds[index];
        _scopeBox.SetItems(items, index);
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (!Visible || Driver?.Sim is null) return;
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.25;
        RefreshScope();
        _pages[(int)_tab].Refresh();
    }

    /// <inheritdoc/>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } k || k.Keycode is not (Key.Enter or Key.KpEnter)) return;
        if (k.CtrlPressed || k.AltPressed || k.ShiftPressed) return;
        if (_pages[(int)_tab].Primary is not { Disabled: false } primary || !primary.IsVisibleInTree()) return;
        GetViewport().SetInputAsHandled();
        primary.EmitSignal(BaseButton.SignalName.Pressed);
    }

    // ---------------------------------------------------------------- actions shared by the pages

    /// <summary>Dev shots: a tax preview on the second tier (one step up) without applying it.</summary>
    internal void PreviewTaxForShots() => (_pages[(int)EconomyTab.Finance] as FinancePage)?.PreviewForShots();

    /// <summary>Name of the scope for sentences: the island name or "your islands".</summary>
    internal string ScopeName => Scope != 0 && Sim.State.Settlements.TryGetValue(Scope, out var s) ? s.Name : "your islands";

    /// <summary>True if <paramref name="settlementId"/> is inside the scope.</summary>
    internal bool InScope(int settlementId) => Scope == 0 || settlementId == Scope;

    /// <summary>Closes the window, moves the camera to the building and selects it.</summary>
    internal void GoToBuilding(int buildingId)
    {
        if (!Sim.State.Buildings.TryGetValue(buildingId, out var b)) return;
        Close();
        Camera.JumpTo(WorldCenter(b));
        Selection.SelectBuilding(b.Id);
    }

    /// <summary>Closes the window and starts placing <paramref name="defId"/> with the build tool.</summary>
    internal void StartBuilding(string defId)
    {
        Close();
        Selection.Clear();
        Tool.SelectBuilding(defId);
    }

    /// <summary>Ground centre of a building in world space.</summary>
    internal Vector3 WorldCenter(BuildingState b)
    {
        if (Sim.Content.FindBuilding(b.DefId) is not { } def) return new Vector3(b.Origin.X + 0.5f, 0, b.Origin.Y + 0.5f);
        var (x, y) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)x, 0, (float)y);
    }

    // ---------------------------------------------------------------- formatting

    internal static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Thousands with a comma: 12,480.</summary>
    internal static string N0(double v) => Math.Round(v).ToString("#,0", Inv);

    /// <summary>Signed whole number: +142, -30, 0.</summary>
    internal static string Signed(double v)
    {
        var r = Math.Round(v);
        return r > 0 ? "+" + N0(r) : r < 0 ? "-" + N0(-r) : "0";
    }

    /// <summary>Rate with one decimal: 1.2 (unsigned).</summary>
    internal static string Rate1(double v) => (Math.Abs(v) < 0.05 ? 0 : Math.Abs(v)).ToString("0.0", Inv);

    /// <summary>Signed rate with one decimal: +0.4, -0.2, 0.0.</summary>
    internal static string SignedRate1(double v) => Math.Abs(v) < 0.05 ? "0.0" : (v > 0 ? "+" : "-") + Math.Abs(v).ToString("0.0", Inv);
}

/// <summary>One tab of the <see cref="EconomyWindow"/>. Builds once, refreshes 4 times a second while visible.</summary>
public abstract partial class EconomyPage : Control
{
    protected EconomyWindow W = null!;
    protected GameSimulation Sim => W.Sim;
    protected int Player => W.Player;

    internal void Attach(EconomyWindow window)
    {
        W = window;
        MouseFilter = MouseFilterEnum.Ignore;
        Build();
    }

    protected abstract void Build();

    /// <summary>Updates the shown values from sim state.</summary>
    public abstract void Refresh();

    /// <summary>The brass primary of the tab (Enter runs it).</summary>
    public virtual KitButton? Primary => null;

    /// <summary>False hides the scope selector while the tab is open.</summary>
    public virtual bool UsesScope => true;

    /// <summary>Called after the scope changed.</summary>
    public virtual void OnScopeChanged() { }

    /// <summary>Label with a rich tooltip.</summary>
    protected static KitLabel Tipped(KitLabel label, TooltipSpec tip)
    {
        label.Tip = tip;
        label.MouseFilter = MouseFilterEnum.Stop;
        return label;
    }

    /// <summary>Small caption above a big value (Residents, Treasury).</summary>
    protected static VBoxContainer Stat(string caption, out KitLabel value, int size, int width)
    {
        var box = Ui.VBox(2);
        box.CustomMinimumSize = new Vector2(width, 0);
        box.AddChild(Ui.Text(caption, TextStyle.Caption));
        value = Ui.Text("", TextStyle.Number);
        value.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        value.AddThemeFontSizeOverride("font_size", size);
        box.AddChild(value);
        return box;
    }

    protected static void SetText(Label label, string text, Color? color = null)
    {
        if (label.Text != text) label.Text = text;
        if (color is { } c) Ui.Tint(label, c);
    }

    protected static void Clear(Node node)
    {
        foreach (var c in node.GetChildren()) { node.RemoveChild(c); c.QueueFree(); }
    }

    /// <summary>Fixed-width cell around a control or a label.</summary>
    protected static Control Cell(Control c, int width, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        c.CustomMinimumSize = new Vector2(width, c.CustomMinimumSize.Y);
        c.SizeFlagsHorizontal = SizeFlags.Fill;
        if (c is Label l) l.HorizontalAlignment = align;
        return c;
    }
}

/// <summary>Facade for the HUD properties of the old windows (Hud.Finance, Hud.Cities, Hud.Statistics): opens the
/// <see cref="EconomyWindow"/> on one tab. <see cref="Visible"/> is true while the Economy window is open.</summary>
public sealed class EconomyTabHandle
{
    private readonly EconomyWindow _window;

    /// <summary>The tab this handle opens.</summary>
    public EconomyTab Tab { get; }

    public EconomyTabHandle(EconomyWindow window, EconomyTab tab)
    {
        _window = window;
        Tab = tab;
    }

    /// <summary>True while the Economy window is open.</summary>
    public bool Visible => _window.Visible;

    /// <summary>Opens the Economy window on <see cref="Tab"/>.</summary>
    public void Open() => _window.Open(Tab);

    /// <summary>Closes the Economy window.</summary>
    public void Close() => _window.Close();

    /// <summary>Closes when open on this tab, otherwise opens it there.</summary>
    public void Toggle() => _window.Toggle(Tab);
}

/// <summary>Map highlight of houses (E02 "Show houses missing Cloth"): a bubble with the missing good's icon above
/// each house, drawn in screen space over the world. Stays for <see cref="Seconds"/> real seconds, until Esc
/// (Hud.Escape) or until the Economy window opens again. Presentation only.</summary>
public sealed partial class HouseMarkers : Control
{
    /// <summary>How long the markers stay.</summary>
    public const double Seconds = 30;

    private readonly EconomyWindow _window;
    private readonly List<int> _buildings = new();
    private string? _icon;
    private bool _isGood;
    private double _left;
    private double _pulse;

    public HouseMarkers(EconomyWindow window)
    {
        _window = window;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    /// <summary>True while markers are shown.</summary>
    public bool Active => Visible;

    /// <summary>Number of marked houses.</summary>
    public int Count => _buildings.Count;

    /// <summary>Marks <paramref name="buildingIds"/>. <paramref name="icon"/> is a goods id (good need) or a UI
    /// icon name (service need).</summary>
    public void Show(IEnumerable<int> buildingIds, string icon, bool isGood)
    {
        _buildings.Clear();
        _buildings.AddRange(buildingIds);
        _icon = icon;
        _isGood = isGood;
        _left = Seconds;
        Visible = _buildings.Count > 0;
        QueueRedraw();
    }

    /// <summary>Removes the markers.</summary>
    public void Clear()
    {
        if (!Visible) return;
        Visible = false;
        _buildings.Clear();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (!Visible) return;
        _left -= delta;
        _pulse += delta;
        if (_left <= 0) { Clear(); return; }
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_window.Driver?.Sim is not { } sim || _window.Camera?.Camera is not { } cam) return;
        var tex = _icon is null ? null : _isGood ? UiIcons.Goods(_icon, 22) : UiIcons.Icon(_icon, 18, UiTokens.DangerText);
        var fade = (float)Math.Min(1, _left / 1.5);
        var ring = 1f + 0.12f * (float)Math.Sin(_pulse * 5);
        foreach (var id in _buildings)
        {
            if (!sim.State.Buildings.TryGetValue(id, out var b)) continue;
            var world = _window.WorldCenter(b) + new Vector3(0, World.TerrainHeights.LandLevel + 1.4f, 0);
            if (cam.IsPositionBehind(world)) continue;
            var p = cam.UnprojectPosition(world);
            if (!GetViewportRect().Grow(40).HasPoint(p)) continue;
            p = GetGlobalTransform().AffineInverse() * p;
            var r = 16f * ring;
            DrawCircle(p + new Vector2(0, 2), r + 2, new Color(0, 0, 0, 0.35f * fade));
            DrawCircle(p, r, new Color(UiTokens.Popup, 0.95f * fade));
            DrawArc(p, r, 0, Mathf.Tau, 32, new Color(UiTokens.DangerText, fade), 2f, true);
            DrawLine(p + new Vector2(0, r), p + new Vector2(0, r + 10), new Color(UiTokens.DangerText, fade), 2f, true);
            if (tex is not null) DrawTextureRect(tex, new Rect2(p - tex.GetSize() / 2, tex.GetSize()), false, new Color(1, 1, 1, fade));
        }
    }
}

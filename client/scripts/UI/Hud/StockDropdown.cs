using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H04 island stock dropdown (640 wide, max 640 high), opened from All goods or a goods chip. Every good of
/// the island sorted by urgency, filter chips, row = icon, name, state text, stock / capacity with bar, net per minute,
/// pin toggle (also right click). Pinned goods show in the top bar. Primary opens the goods overview.</summary>
public sealed partial class StockDropdown : PanelContainer
{
    private const int Width = 640, MaxHeight = 640, RowH = 52;
    private static readonly (string Label, ResourceCategory? Category)[] Filters =
        [("All", null), ("Building", ResourceCategory.Construction), ("Needs", ResourceCategory.Consumer),
         ("Raw", ResourceCategory.Raw), ("Intermediate", ResourceCategory.Intermediate)];

    private readonly Hud _hud;
    private readonly int _settlementId;
    private readonly KitLabel _title, _subtitle;
    private readonly ScrollRegion _list;
    private readonly Dictionary<string, StockRow> _rows = new(StringComparer.Ordinal);
    private ResourceCategory? _filter;
    private string _order = "";

    /// <summary>Raised by the primary button.</summary>
    public event Action? OverviewRequested;

    public StockDropdown(Hud hud, SettlementState settlement)
    {
        _hud = hud;
        _settlementId = settlement.Id;
        Name = "StockDropdown";
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(Width, 0);
        AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusPanel).WithShadow());
        var col = Ui.VBox(0);
        AddChild(col);

        var head = Ui.VBox(4);
        _title = Ui.Text("", TextStyle.PanelTitle);
        _title.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        _title.AddThemeFontSizeOverride("font_size", 21);
        head.AddChild(_title);
        _subtitle = Ui.Text("", TextStyle.Small, UiTokens.Text2);
        head.AddChild(_subtitle);
        head.AddChild(Ui.Gap(0, 8));
        var filters = Ui.HBox(8);
        var group = new ButtonGroup();
        foreach (var (label, category) in Filters)
        {
            var chip = Ui.Chip(label, category is null, group);
            chip.FocusMode = FocusModeEnum.None;
            var c = category;
            chip.Pressed += () => { _filter = c; _order = ""; Refresh(); };
            filters.AddChild(chip);
        }
        filters.AddChild(Ui.Spacer());
        var sorted = Ui.Text("Sorted by urgency", TextStyle.Caption);
        sorted.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        filters.AddChild(sorted);
        head.AddChild(filters);
        col.AddChild(Ui.Pad(head, 20, 14, 20, 12));
        col.AddChild(Ui.Divider());

        _list = new ScrollRegion(0) { SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddChild(Ui.Pad(_list, 8, 8, 6, 8));
        col.AddChild(Ui.Divider());

        var foot = Ui.HBox(20);
        var primary = Ui.Primary("Open goods overview", () => OverviewRequested?.Invoke(), null);
        primary.CustomMinimumSize = new Vector2(240, 40);
        primary.FocusMode = FocusModeEnum.None;
        foot.AddChild(primary);
        var hint = Ui.Text("Pinned goods appear in the top bar.", TextStyle.Small, UiTokens.Text3);
        hint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        foot.AddChild(hint);
        col.AddChild(Ui.Pad(foot, 20, 12, 20, 12));

        foreach (var good in hud.GameSim.Content.Goods)
        {
            if (!good.Tradable) continue;
            var row = new StockRow(good);
            row.PinToggled += TogglePin;
            _rows[good.Id] = row;
            _list.Content.AddChild(row);
        }
    }

    public override void _Ready() => Refresh();

    /// <summary>Settlement whose stock is shown (fixed while open).</summary>
    public int SettlementId => _settlementId;

    /// <summary>The scrolling goods list (tests).</summary>
    internal ScrollRegion List => _list;

    private void TogglePin(string id)
    {
        var pinned = AppSettings.PinnedGoods;
        if (!pinned.Remove(id)) pinned.Add(id);
        AppSettings.Save();
        Refresh();
    }

    /// <summary>Updates values and order (twice a second while open).</summary>
    public void Refresh()
    {
        var sim = _hud.GameSim;
        if (!sim.State.Settlements.TryGetValue(_settlementId, out var settlement)) return;
        _title.Text = $"{settlement.Name} stock";
        var post = sim.State.Buildings.TryGetValue(settlement.TradingPostBuildingId, out var tp) ? sim.Content.FindBuilding(tp.DefId)?.Name : null;
        _subtitle.Text = post is null ? $"Capacity {settlement.Capacity} per good" : $"Capacity {settlement.Capacity} per good, {post}";
        var infos = new List<GoodsStockInfo>();
        foreach (var good in sim.Content.Goods)
        {
            if (!_rows.TryGetValue(good.Id, out var row)) continue;
            var info = GoodsStock.Compute(sim, _hud.History, settlement, good);
            var pinned = AppSettings.PinnedGoods.Contains(good.Id);
            row.Set(info, pinned, settlement.Name);
            row.Visible = _filter is null || good.Category == _filter;
            infos.Add(info);
        }
        var pins = AppSettings.PinnedGoods;
        var ordered = infos
            .OrderBy(i => i.Urgency)
            .ThenBy(i => i.Urgency < 3 ? i.MinutesLeft ?? double.MaxValue : 0)
            .ThenBy(i => pins.Contains(i.Good.Id) ? pins.IndexOf(i.Good.Id) : int.MaxValue)
            .ThenBy(i => i.Good.Order)
            .Select(i => i.Good.Id).ToList();
        var key = string.Join(",", ordered);
        if (key != _order)
        {
            _order = key;
            for (var i = 0; i < ordered.Count; i++) _list.Content.MoveChild(_rows[ordered[i]], i);
        }
        var visible = _rows.Values.Count(r => r.Visible);
        // Eight rows, then the list scrolls; the dropdown stays under 640 and inside the screen.
        var room = GetViewportRect().Size.Y - UiTokens.TopBarHeight - 2 * UiTokens.PopupEdge - (MaxHeight - 8 * RowH - 16);
        var listHeight = Math.Min(visible * RowH, Math.Min(8 * RowH, (int)room));
        _list.CustomMinimumSize = new Vector2(0, Math.Max(RowH * 3, listHeight));
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_accept"))
        {
            GetViewport().SetInputAsHandled();
            OverviewRequested?.Invoke();
        }
    }
}

/// <summary>One row of the stock dropdown (52 high). Hover raises the row. Right click toggles the pin.</summary>
public sealed partial class StockRow : PanelContainer
{
    private readonly string _id;
    private readonly KitLabel _state, _amount, _capacity, _rate;
    private readonly ThinBar _bar;
    private readonly KitButton _pin;
    private TooltipSpec? _tip;
    private bool _pinned;

    public event Action<string>? PinToggled;

    public StockRow(ResourceDefinition good)
    {
        _id = good.Id;
        Name = "Stock_" + good.Id;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(0, 52);
        SetHover(false);
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
        var row = Ui.HBox(12);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        var icon = Ui.Goods(good.Id, 32);
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(icon);
        var names = Ui.VBox(0);
        names.MouseFilter = MouseFilterEnum.Ignore;
        names.CustomMinimumSize = new Vector2(174, 0);
        names.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        names.AddChild(Ui.Text(good.Name, TextStyle.BodyStrong, ellipsis: true));
        _state = Ui.Text("", TextStyle.Caption);
        names.AddChild(_state);
        row.AddChild(names);
        row.AddChild(Ui.Gap(2));

        var stock = Ui.VBox(4);
        stock.MouseFilter = MouseFilterEnum.Ignore;
        stock.CustomMinimumSize = new Vector2(170, 0);
        stock.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var nums = Ui.HBox(6);
        nums.MouseFilter = MouseFilterEnum.Ignore;
        _amount = Ui.Text("", TextStyle.Number);
        _amount.HorizontalAlignment = HorizontalAlignment.Right;
        _amount.CustomMinimumSize = new Vector2(34, 0);
        nums.AddChild(_amount);
        _capacity = Ui.Text("", TextStyle.Caption);
        _capacity.AddThemeFontOverride("font", UiFonts.RegularTabular);
        _capacity.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        nums.AddChild(_capacity);
        stock.AddChild(nums);
        _bar = new ThinBar(0, null, 5);
        _bar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stock.AddChild(_bar);
        row.AddChild(stock);

        row.AddChild(Ui.Spacer());
        _rate = Ui.Text("", TextStyle.Secondary);
        _rate.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        _rate.HorizontalAlignment = HorizontalAlignment.Right;
        _rate.CustomMinimumSize = new Vector2(100, 0);
        _rate.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_rate);
        row.AddChild(Ui.Gap(18));
        _pin = Ui.IconBtn("pin", "Pin to top bar", () => PinToggled?.Invoke(_id), null, bare: true, iconSize: 20);
        _pin.FocusMode = FocusModeEnum.None;
        _pin.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_pin);
        row.AddChild(Ui.Gap(12));
    }

    private void SetHover(bool on) =>
        AddThemeStyleboxOverride("panel", on ? UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput, 12, 0) : UiStyles.Empty(12, 0));

    public void Set(GoodsStockInfo info, bool pinned, string islandName)
    {
        _state.Text = info.StateText;
        _state.Visible = _state.Text.Length > 0;
        Ui.Tint(_state, info.StateColor);
        _amount.Text = info.Amount.ToString(CultureInfo.InvariantCulture);
        Ui.Tint(_amount, GoodsStates.Text(info.State));
        _capacity.Text = "/ " + info.Capacity.ToString(CultureInfo.InvariantCulture);
        _bar.Value = info.Capacity > 0 ? info.Amount / (float)info.Capacity : 0;
        _bar.Fill = GoodsStates.Bar(info.State);
        _rate.Text = GoodsStock.Rate(info.Net);
        Ui.Tint(_rate, GoodsStock.RateColor(info.Net));
        if (_pinned != pinned || _pin.Icon is null)
        {
            _pinned = pinned;
            _pin.SetUiIcon(pinned ? "pinned" : "pin", 20);
            _pin.Tip = TooltipSpec.Label(pinned ? "Unpin from top bar" : "Pin to top bar");
            _pin.AddThemeColorOverride("icon_normal_color", pinned ? UiTokens.Text : UiTokens.Text3);
        }
        _tip = GoodsStock.Tooltip(info, islandName, "Right click a row to pin or unpin.");
        TooltipText = _tip.PlainText;
    }

    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            AcceptEvent();
            Core.SoundFx.ControlClick();
            PinToggled?.Invoke(_id);
        }
    }
}

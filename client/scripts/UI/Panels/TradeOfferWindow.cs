using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-061: trade menu of an own settlement (opened from its Trading Post) in the in-game window style. The
/// table lists the offers with limit, price, stock and how much other players can trade now, each row with Edit and
/// Remove. Below, the offer editor: good, Sell or Buy, stock limit and price; primary Set offer
/// (SetTradeOfferCommand), Remove uses ClearTradeOfferCommand.</summary>
public sealed partial class TradeOfferWindow : UiWindow
{
    private KitLabel _subtitle = null!, _status = null!, _limitLabel = null!, _priceRange = null!, _empty = null!;
    private DataTable _table = null!;
    private Dropdown _good = null!;
    private SegmentedControl _mode = null!;
    private HSlider _limit = null!;
    private HBoxContainer _priceBox = null!;
    private Stepper? _price;
    private KitButton _set = null!;
    private string _listKey = "";
    private readonly List<string> _goods = new();

    public int SettlementId { get; private set; }

    protected override string WindowTitle => "Trade menu";
    protected override Vector2 DesignSize => new(960, 720);
    protected override float DesignTop => 150;

    public void OpenFor(int settlementId)
    {
        if (SettlementId != settlementId) _listKey = "";
        SettlementId = settlementId;
        Open();
        if (Current() is { } s) LoadEditor(s);
    }

    protected override void Build()
    {
        _subtitle = Ui.Text("", TextStyle.Secondary, ellipsis: true);
        _subtitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var header = Frame.Tabs.GetParent();
        header.AddChild(_subtitle);
        header.MoveChild(_subtitle, 1);
        Frame.Tabs.Visible = false;

        var col = Ui.VBox(16);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        Frame.SetContent(col);
        _status = Ui.Paragraph("", TextStyle.Small, UiTokens.Text2);
        col.AddChild(_status);
        _table = new DataTable(new[]
        {
            new DataColumn("Good", 0),
            new DataColumn("Offer", 100),
            new DataColumn("Limit", 80, HorizontalAlignment.Right),
            new DataColumn("Price", 90, HorizontalAlignment.Right),
            new DataColumn("Stock", 80, HorizontalAlignment.Right),
            new DataColumn("Tradable now", 110, HorizontalAlignment.Right),
            new DataColumn("", 170),
        }, 52);
        _table.RowActivated += key => Edit((string)key);
        var tableBox = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        tableBox.AddChild(_table);
        _empty = Ui.Paragraph("No offers yet. Pick a good below and set a limit and a price.", TextStyle.Body, UiTokens.Text3);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.MouseFilter = MouseFilterEnum.Ignore;
        tableBox.AddChild(_empty);
        col.AddChild(tableBox);

        var editor = new PanelContainer();
        editor.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 20, 16));
        var ed = Ui.VBox(14);
        editor.AddChild(ed);
        ed.AddChild(Ui.Overline("Offer", small: true));
        var row1 = Ui.HBox(16);
        _good = new Dropdown(Array.Empty<DropdownItem>()) { CustomMinimumSize = new Vector2(240, UiTokens.InputHeight) };
        _good.ItemSelected += _ => { if (Current() is { } s) LoadEditor(s, keepGood: true); };
        row1.AddChild(_good);
        _mode = new SegmentedControl(new[] { "Sell", "Buy" }, 0, 90);
        _mode.Segments[0].Tip = new TooltipSpec("Sell", "Other players buy this good from you, but only the stock above the limit.");
        _mode.Segments[1].Tip = new TooltipSpec("Buy", "Other players sell this good to you until your stock reaches the limit.");
        _mode.SelectionChanged += _ => ApplyDefaultPrice();
        row1.AddChild(_mode);
        ed.AddChild(row1);
        var row2 = Ui.HBox(16);
        row2.AddChild(Fixed(Ui.Text("Limit", TextStyle.Body), 60));
        _limit = Ui.Slider(0, 100, 20);
        _limit.CustomMinimumSize = new Vector2(300, 24);
        _limit.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _limit.ValueChanged += _ => UpdateLimitLabel();
        row2.AddChild(_limit);
        _limitLabel = Ui.Text("", TextStyle.Small);
        row2.AddChild(_limitLabel);
        ed.AddChild(row2);
        _priceBox = Ui.HBox(16);
        _priceBox.AddChild(Fixed(Ui.Text("Price", TextStyle.Body), 60));
        _priceRange = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        _priceBox.AddChild(_priceRange);
        ed.AddChild(_priceBox);
        col.AddChild(editor);

        _set = Ui.Primary("Set offer", Submit, key: null);
        _set.CustomMinimumSize = new Vector2(200, _set.CustomMinimumSize.Y);
        Frame.AddFooterRight(_set);
        PrimaryButton = _set;
    }

    private static Control Fixed(Control c, int width)
    {
        c.CustomMinimumSize = new Vector2(width, 0);
        return c;
    }

    private SettlementState? Current() =>
        Sim.State.Settlements.TryGetValue(SettlementId, out var s) && s.OwnerId == Player ? s : null;

    private string SelectedGood() => _good.Selected >= 0 && _good.Selected < _goods.Count ? _goods[_good.Selected] : "";

    private TradeOfferMode SelectedMode() => _mode.Selected == 1 ? TradeOfferMode.Buy : TradeOfferMode.Sell;

    /// <summary>Fills the editor from the selected good's offer, or with defaults for a new offer.</summary>
    private void LoadEditor(SettlementState s, bool keepGood = false)
    {
        if (_goods.Count == 0)
        {
            var items = new List<DropdownItem>();
            foreach (var r in Sim.Content.Resources.OrderBy(r => r.Order))
            {
                if (r.IsCurrency || !TradeOfferRules.TryPriceRange(Sim.Content, r.Id, out _, out _)) continue;
                _goods.Add(r.Id);
                items.Add(new DropdownItem(r.Name));
            }
            _good.SetItems(items, 0);
        }
        if (!keepGood && _good.Selected < 0 && _goods.Count > 0) _good.Selected = 0;
        var good = SelectedGood();
        _limit.MaxValue = Math.Max(1, s.Capacity);
        if (TradeOfferRules.Find(s, good) is { } offer)
        {
            _mode.Selected = offer.Mode == TradeOfferMode.Buy ? 1 : 0;
            _limit.Value = offer.LimitStock;
            SetPrice(good, offer.Price);
        }
        else
        {
            _limit.Value = Math.Min(s.Capacity, 20);
            ApplyDefaultPrice();
        }
        UpdateLimitLabel();
    }

    private void SetPrice(string good, int value)
    {
        if (!TradeOfferRules.TryPriceRange(Sim.Content, good, out var min, out var max)) return;
        _price?.QueueFree();
        _price = new Stepper(min, max, value, 1, 160) { Format = v => $"{v} coins" };
        _priceBox.AddChild(_price);
        _priceBox.MoveChild(_price, 1);
        FleetWindow.SetText(_priceRange, $"per t, from {min} to {max}");
    }

    private void ApplyDefaultPrice()
    {
        var good = SelectedGood();
        var price = TradeOfferRules.DefaultPrice(Sim.Content, good, SelectedMode());
        if (price > 0) SetPrice(good, price);
        UpdateLimitLabel();
    }

    private void UpdateLimitLabel() =>
        FleetWindow.SetText(_limitLabel, SelectedMode() == TradeOfferMode.Sell ? $"Keep {(int)_limit.Value} t, sell the rest" : $"Buy until {(int)_limit.Value} t in stock");

    private void Submit()
    {
        var good = SelectedGood();
        if (good.Length == 0 || _price is null) return;
        Actions.SetTradeOffer(SettlementId, good, SelectedMode(), (int)_limit.Value, _price.Value);
    }

    private void Edit(string resource)
    {
        var i = _goods.IndexOf(resource);
        if (i < 0 || Current() is not { } s) return;
        _good.Selected = i;
        LoadEditor(s, keepGood: true);
    }

    private void RebuildList(SettlementState s)
    {
        _empty.Visible = s.TradeOffers.Count == 0;
        _table.SetRows(s.TradeOffers.Select(o =>
        {
            var res = o.Resource;
            var name = Ui.HBox(10);
            name.MouseFilter = MouseFilterEnum.Ignore;
            var icon = Ui.Goods(res, 24);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            name.AddChild(icon);
            var label = Ui.Text(GameText.ResourceName(Sim, res), TextStyle.BodyStrong, ellipsis: true);
            label.MouseFilter = MouseFilterEnum.Ignore;
            name.AddChild(label);
            var sell = o.Mode == TradeOfferMode.Sell;
            var room = TradeOfferRules.OfferRoom(s, o);
            var actions = Ui.HBox(8);
            actions.AddChild(Ui.Btn("Edit", ButtonKind.Secondary, () => Edit(res), size: ButtonSize.Compact));
            var remove = Ui.Btn("Remove", ButtonKind.Ghost, () => Actions.ClearTradeOffer(SettlementId, res), size: ButtonSize.Compact);
            remove.Tip = new TooltipSpec("Remove offer", "Other players can no longer trade this good with you.");
            actions.AddChild(remove);
            return new DataRow(res, new object[]
            {
                name,
                new Pill(sell ? "Sells" : "Buys", sell ? Tone.Success : Tone.Info),
                $"{o.LimitStock} t",
                $"{o.Price} coins",
                $"{s.GetAmount(res)} t",
                $"{room} t",
                actions,
            });
        }));
    }

    public override void Refresh()
    {
        if (Current() is not { } s)
        {
            Close();
            return;
        }
        var key = string.Join(";", s.TradeOffers.Select(o => $"{o.Resource}:{o.Mode}:{o.LimitStock}:{o.Price}:{s.GetAmount(o.Resource)}:{TradeOfferRules.OfferRoom(s, o)}"));
        if (key != _listKey)
        {
            _listKey = key;
            RebuildList(s);
        }
        var slots = TradeOfferRules.Slots(Sim.Content, s);
        var partners = Sim.State.Players.Values
            .Where(p => p.Id != Player && DiplomacyRules.CanTrade(Sim, Player, p.Id))
            .Select(p => p.Name)
            .ToList();
        FleetWindow.SetText(_subtitle, $"{s.Name}, {s.TradeOffers.Count} of {slots} offers used");
        var partnerText = partners.Count > 0
            ? $"Trading partners: {string.Join(", ", partners)}."
            : "No trading partners yet. Propose a trade agreement in Diplomacy (Y).";
        FleetWindow.SetText(_status, $"Other players buy what you sell above the limit and sell you what you buy up to the limit. {partnerText} " +
            $"More offers come with a Trading Post upgrade ({TradingPostRules.CurrentTier(Sim.Content, s).Name} now).");
        var good = SelectedGood();
        var full = TradeOfferRules.Find(s, good) is null && s.TradeOffers.Count >= slots;
        _set.DisabledReason = good.Length == 0 ? "Pick a good first." : full ? "All offer slots are used. Remove one or upgrade the Trading Post." : null;
        FleetWindow.SetText(_set, TradeOfferRules.Find(s, good) is null ? "Set offer" : "Update offer");
        _limit.MaxValue = Math.Max(1, s.Capacity);
    }
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-061: trade menu of an own settlement (opened from its Trading Post) in the in-game window style. The
/// table lists the offers with limit, price, stock and how much other players can trade now, each row with Edit and
/// Remove. Below, the offer editor: good, Sell or Buy, stock limit and price; primary Set offer
/// (SetTradeOfferCommand), Remove uses ClearTradeOfferCommand. DD-100: table, goods list and editor show the market
/// rate from real trades, or the Free Trader's prices while there is none. DD-108: each row shows the tons and coins
/// traded through that offer. DD-112: the title names the island, the dropdown in the header switches to another own
/// island.</summary>
public sealed partial class TradeOfferWindow : UiWindow
{
    private KitLabel _subtitle = null!, _status = null!, _limitLabel = null!, _priceRange = null!, _empty = null!, _market = null!, _advice = null!, _editorTitle = null!;
    private DataTable _table = null!;
    private Dropdown _good = null!, _island = null!;
    private SegmentedControl _mode = null!;
    private HSlider _limit = null!;
    private HBoxContainer _priceBox = null!;
    private Stepper? _price;
    private KitButton _set = null!, _useMarket = null!;
    private string _listKey = "", _marketKey = "", _islandKey = "";
    private readonly List<int> _islandIds = new();
    private readonly List<string> _goods = new();

    public int SettlementId { get; private set; }

    protected override string WindowTitle => "Trade menu";
    protected override Vector2 DesignSize => new(1280, 780);
    protected override float DesignTop => 130;

    public void OpenFor(int settlementId)
    {
        var switched = SettlementId != settlementId;
        SettlementId = settlementId;
        Open();
        LoadIsland(switched);
    }

    /// <summary>Loads the editor for the current island. After a switch it starts with Sell, so nothing chosen for the
    /// previous island stays.</summary>
    private void LoadIsland(bool switched)
    {
        if (Current() is not { } s) return;
        if (switched) _mode.Selected = 0;
        LoadEditor(s);
        Refresh();
    }

    /// <summary>The own islands with their used offers, rebuilt only when something changed. Hidden with one island.</summary>
    private void RefreshIslands()
    {
        var own = Sim.State.Settlements.Values.Where(s => s.OwnerId == Player).ToList();
        var notes = own.Select(s => $"{s.TradeOffers.Count} / {TradeOfferRules.Slots(Sim.Content, s)}").ToList();
        var key = $"{SettlementId}|" + string.Join(";", own.Select((s, i) => $"{s.Id}:{s.Name}:{notes[i]}"));
        if (key == _islandKey) return;
        _islandKey = key;
        _islandIds.Clear();
        _islandIds.AddRange(own.Select(s => s.Id));
        _island.SetItems(own.Select((s, i) => new DropdownItem(s.Name, notes[i])), Math.Max(0, _islandIds.IndexOf(SettlementId)));
        _island.Visible = own.Count > 1;
    }

    protected override void Build()
    {
        _subtitle = Ui.Text("", TextStyle.Secondary, ellipsis: true);
        _subtitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var header = Frame.Tabs.GetParent();
        header.AddChild(_subtitle);
        header.MoveChild(_subtitle, 1);
        Frame.Tabs.Visible = false;
        _island = new Dropdown(Array.Empty<DropdownItem>()) { CustomMinimumSize = new Vector2(240, 36), TooltipText = "Switch to another of your islands" };
        _island.ItemSelected += i =>
        {
            if (i < 0 || i >= _islandIds.Count) return;
            SettlementId = _islandIds[i];
            LoadIsland(switched: true);
        };
        Frame.HeaderExtras.AddChild(_island);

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
            new DataColumn("Market", 100, HorizontalAlignment.Right),
            new DataColumn("Stock", 80, HorizontalAlignment.Right),
            new DataColumn("Tradable now", 110, HorizontalAlignment.Right),
            new DataColumn("Traded so far", 130, HorizontalAlignment.Right),
            new DataColumn("", 170),
        }, 52);
        _table.RowActivated += key => Edit((string)key);
        var tableBox = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        tableBox.AddChild(_table);
        _empty = Ui.Paragraph("", TextStyle.Body, UiTokens.Text3);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.MouseFilter = MouseFilterEnum.Ignore;
        tableBox.AddChild(_empty);
        col.AddChild(tableBox);

        var editor = new PanelContainer();
        editor.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 20, 16));
        var ed = Ui.VBox(14);
        editor.AddChild(ed);
        _editorTitle = Ui.Overline("Offer", small: true);
        ed.AddChild(_editorTitle);
        var row1 = Ui.HBox(16);
        _good = new Dropdown(Array.Empty<DropdownItem>()) { CustomMinimumSize = new Vector2(320, UiTokens.InputHeight) };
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
        _useMarket = Ui.Btn("Use market rate", ButtonKind.Secondary, UseMarketRate, size: ButtonSize.Compact);
        _useMarket.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _priceBox.AddChild(_useMarket);
        ed.AddChild(_priceBox);
        var hints = Ui.VBox(4);
        _market = Ui.Paragraph("", TextStyle.Small, UiTokens.Text2);
        hints.AddChild(_market);
        _advice = Ui.Paragraph("", TextStyle.Small, UiTokens.Text2);
        hints.AddChild(_advice);
        ed.AddChild(hints);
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
            foreach (var r in Sim.Content.Resources.OrderBy(r => r.Order))
                if (!r.IsCurrency && TradeOfferRules.TryPriceRange(Sim.Content, r.Id, out _, out _)) _goods.Add(r.Id);
            UpdateGoods();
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

    /// <summary>The goods list with the rate of each good or what the Free Trader's ship accepts in the chosen direction,
    /// rebuilt only when one changed.</summary>
    private void UpdateGoods()
    {
        var notes = _goods.Select(g => MarketText.Short(Sim, g, SelectedMode())).ToList();
        var key = string.Join(";", notes);
        if (key == _marketKey) return;
        _marketKey = key;
        _good.SetItems(_goods.Select((g, i) => new DropdownItem(GameText.ResourceName(Sim, g), notes[i])), Math.Max(0, _good.Selected));
    }

    /// <summary>Beginner guide (DD-118): what to set next for a buy offer of <paramref name="good"/> above the stock, and
    /// what to do there. In the open goods list the row of the good.</summary>
    internal (Control Control, string Label) NextForBuying(string good)
    {
        var name = GameText.ResourceName(Sim, good);
        if (SelectedGood() != good)
            return _good.OpenRow(_goods.IndexOf(good)) is { } row ? (row, $"Now click {name}") : (_good, $"Open the list and pick {name}");
        if (SelectedMode() != TradeOfferMode.Buy) return (_mode.Segments[1], "Switch to Buy");
        return Current() is { } s && (int)_limit.Value <= s.GetAmount(good) ? (_limit, "Drag it above your stock") : (_set, "Save the offer");
    }

    /// <summary>Opens the goods list (dev screenshots).</summary>
    internal void ShowGoodsList() => _good.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Opens or closes the island list (dev screenshots).</summary>
    internal void ShowIslandList() => _island.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>Picks an island in the header like a click does (dev screenshots).</summary>
    internal void PickIsland(int settlementId) => _island.Pick(_islandIds.IndexOf(settlementId));

    private void UseMarketRate()
    {
        var good = SelectedGood();
        if (MarketRules.Rate(Sim, good) is not { } rate || !TradeOfferRules.TryPriceRange(Sim.Content, good, out var min, out var max)) return;
        SetPrice(good, Math.Clamp(rate.Price, min, max));
        UpdateMarket();
    }

    /// <summary>The rate of the selected good and who accepts the chosen price.</summary>
    private void UpdateMarket()
    {
        var good = SelectedGood();
        if (good.Length == 0 || _price is null) return;
        FleetWindow.SetText(_market, MarketText.Source(Sim, good));
        var (text, accepted) = MarketText.Advice(Sim, good, SelectedMode(), _price.Value);
        if (_advice.FullText != text)
        {
            _advice.Text = text;
            Ui.Tint(_advice, accepted ? UiTokens.Success : UiTokens.Warning);
        }
        _useMarket.Visible = MarketRules.Rate(Sim, good) is not null;
    }

    private void SetPrice(string good, int value)
    {
        if (!TradeOfferRules.TryPriceRange(Sim.Content, good, out var min, out var max)) return;
        _price?.QueueFree();
        _price = new Stepper(min, max, value, 1, 160) { Format = v => $"{v} coins" };
        _price.ValueChanged += _ => UpdateMarket();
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
            var market = Ui.Text(MarketText.Short(Sim, res, o.Mode), TextStyle.Secondary, MarketRules.Rate(Sim, res) is null ? UiTokens.Text3 : null);
            market.HorizontalAlignment = HorizontalAlignment.Right;
            market.AddThemeFontOverride("font", UiFonts.RegularTabular);
            market.MouseFilter = MouseFilterEnum.Pass;
            market.Tip = new TooltipSpec("Market rate", MarketText.Source(Sim, res), MarketText.ShipLimit(Sim, res, o.Mode));
            var traded = Ui.VBox(0);
            traded.MouseFilter = MouseFilterEnum.Ignore;
            var tradedTip = new TooltipSpec("Traded so far", MarketText.TradedDetails(Sim, o), "Counts until you remove the offer or switch between Sell and Buy.");
            traded.AddChild(TradedLine(MarketText.Traded(o), o.Totals is null ? TextStyle.Secondary : TextStyle.BodyStrong, o.Totals is null ? UiTokens.Text3 : null, tradedTip));
            if (o.Totals is not null) traded.AddChild(TradedLine(MarketText.TradedCoins(o), TextStyle.Small, sell ? UiTokens.Success : UiTokens.Text2, tradedTip));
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
                market,
                $"{s.GetAmount(res)} t",
                $"{room} t",
                traded,
                actions,
            });
        }));
    }

    private static KitLabel TradedLine(string text, TextStyle style, Color? color, TooltipSpec tip)
    {
        var line = Ui.Text(text, style, color);
        line.HorizontalAlignment = HorizontalAlignment.Right;
        line.MouseFilter = MouseFilterEnum.Pass;
        line.Tip = tip;
        return line;
    }

    public override void Refresh()
    {
        if (Current() is not { } s)
        {
            Close();
            return;
        }
        // The id keeps an island without offers from matching the key of another one.
        var key = $"{s.Id}|" + string.Join(";", s.TradeOffers.Select(o => $"{o.Resource}:{o.Mode}:{o.LimitStock}:{o.Price}:{s.GetAmount(o.Resource)}:{TradeOfferRules.OfferRoom(s, o)}:{MarketText.Source(Sim, o.Resource)}:{MarketText.TradedDetails(Sim, o)}"));
        if (key != _listKey)
        {
            _listKey = key;
            RebuildList(s);
        }
        UpdateGoods();
        UpdateMarket();
        var slots = TradeOfferRules.Slots(Sim.Content, s);
        var partners = Sim.State.Players.Values
            .Where(p => p.Id != Player && DiplomacyRules.CanTrade(Sim, Player, p.Id))
            .Select(p => p.Name)
            .ToList();
        Title = $"Trade menu: {s.Name}";
        FleetWindow.SetText(_subtitle, $"{s.TradeOffers.Count} of {slots} offers used");
        FleetWindow.SetText(_editorTitle, $"Offer on {s.Name}");
        FleetWindow.SetText(_empty, $"{s.Name} has no offers yet. Pick a good below and set a limit and a price.");
        RefreshIslands();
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

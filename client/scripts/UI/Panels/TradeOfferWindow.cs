using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-061: trade menu of an own settlement (opened from its Trading Post). Lists the offers with slots
/// used/available and edits them through SetTradeOffer/ClearTradeOffer: good, buy or sell, stock limit and price.</summary>
public sealed partial class TradeOfferWindow : UiWindow
{
    private Label _status = null!;
    private GridContainer _grid = null!;
    private OptionButton _good = null!, _mode = null!;
    private HSlider _limit = null!;
    private Label _limitLabel = null!, _priceHint = null!;
    private SpinBox _price = null!;
    private Button _set = null!;
    private string _listKey = "";
    private readonly List<string> _goods = new();

    public int SettlementId { get; private set; }

    public void OpenFor(int settlementId)
    {
        if (SettlementId != settlementId) _listKey = "";
        SettlementId = settlementId;
        Open();
        if (Sim.State.Settlements.TryGetValue(settlementId, out var s)) LoadEditor(s);
    }

    protected override void Build()
    {
        _status = Small();
        _status.CustomMinimumSize = new Vector2(440, 0);
        Body.AddChild(_status);
        _grid = new GridContainer { Columns = 8 };
        _grid.AddThemeConstantOverride("h_separation", 8);
        _grid.AddThemeConstantOverride("v_separation", 3);
        Body.AddChild(_grid);
        Body.AddChild(new HSeparator());

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        _good = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(150, 0) };
        _good.AddThemeFontSizeOverride("font_size", 13);
        _good.ItemSelected += _ => { if (Current() is { } s) LoadEditor(s, keepGood: true); };
        _mode = new OptionButton { FocusMode = FocusModeEnum.None };
        _mode.AddThemeFontSizeOverride("font_size", 13);
        _mode.AddItem("Sell", (int)TradeOfferMode.Sell);
        _mode.AddItem("Buy", (int)TradeOfferMode.Buy);
        _mode.ItemSelected += _ => ApplyDefaultPrice();
        row.AddChild(_good);
        row.AddChild(_mode);
        Body.AddChild(row);

        var limitRow = new HBoxContainer();
        limitRow.AddThemeConstantOverride("separation", 6);
        limitRow.AddChild(Small("Limit"));
        _limit = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, CustomMinimumSize = new Vector2(220, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None };
        _limit.ValueChanged += _ => UpdateLimitLabel();
        _limitLabel = Small();
        _limitLabel.CustomMinimumSize = new Vector2(150, 0);
        limitRow.AddChild(_limit);
        limitRow.AddChild(_limitLabel);
        Body.AddChild(limitRow);

        var priceRow = new HBoxContainer();
        priceRow.AddThemeConstantOverride("separation", 6);
        priceRow.AddChild(Small("Price"));
        _price = new SpinBox { MinValue = 1, MaxValue = 1000, Step = 1, UpdateOnTextChanged = true };
        _priceHint = Small("", Palette.UiTextDim);
        _set = SmallButton("Set offer", Submit, "Add or update the offer for this good");
        priceRow.AddChild(_price);
        priceRow.AddChild(_priceHint);
        priceRow.AddChild(_set);
        Body.AddChild(priceRow);
    }

    private SettlementState? Current() =>
        Sim.State.Settlements.TryGetValue(SettlementId, out var s) && s.OwnerId == Player ? s : null;

    private string SelectedGood() => _good.Selected >= 0 && _good.Selected < _goods.Count ? _goods[_good.Selected] : "";

    private TradeOfferMode SelectedMode() => (TradeOfferMode)_mode.GetItemId(Math.Max(0, _mode.Selected));

    /// <summary>Fills the editor from the selected good's offer, or with defaults for a new offer.</summary>
    private void LoadEditor(SettlementState s, bool keepGood = false)
    {
        if (_goods.Count == 0)
        {
            foreach (var r in Sim.Content.Resources.OrderBy(r => r.Order))
            {
                if (r.IsCurrency || !TradeOfferRules.TryPriceRange(Sim.Content, r.Id, out _, out _)) continue;
                _goods.Add(r.Id);
                _good.AddItem(r.Name);
            }
        }
        if (!keepGood && _good.Selected < 0 && _goods.Count > 0) _good.Select(0);
        var good = SelectedGood();
        _limit.MaxValue = Math.Max(1, s.Capacity);
        if (TradeOfferRules.TryPriceRange(Sim.Content, good, out var min, out var max))
        {
            _price.MinValue = min;
            _price.MaxValue = max;
            _priceHint.Text = $"coins ({min}-{max})";
        }
        if (TradeOfferRules.Find(s, good) is { } offer)
        {
            _mode.Select(_mode.GetItemIndex((int)offer.Mode));
            _limit.Value = offer.LimitStock;
            _price.Value = offer.Price;
        }
        else
        {
            _limit.Value = Math.Min(s.Capacity, 20);
            ApplyDefaultPrice();
        }
        UpdateLimitLabel();
    }

    private void ApplyDefaultPrice()
    {
        var price = TradeOfferRules.DefaultPrice(Sim.Content, SelectedGood(), SelectedMode());
        if (price > 0) _price.Value = price;
        UpdateLimitLabel();
    }

    private void UpdateLimitLabel() =>
        _limitLabel.Text = SelectedMode() == TradeOfferMode.Sell ? $"keep {(int)_limit.Value} t" : $"buy up to {(int)_limit.Value} t";

    private void Submit()
    {
        var good = SelectedGood();
        if (good.Length == 0) return;
        Actions.SetTradeOffer(SettlementId, good, SelectedMode(), (int)_limit.Value, (int)_price.Value);
    }

    private void Edit(string resource)
    {
        var i = _goods.IndexOf(resource);
        if (i < 0 || Current() is not { } s) return;
        _good.Select(i);
        LoadEditor(s, keepGood: true);
    }

    private void RebuildList(SettlementState s)
    {
        ClearChildren(_grid);
        foreach (var h in new[] { "Good", "Offer", "Limit", "Price", "Stock", "Avail.", "", "" }) _grid.AddChild(Heading(h));
        foreach (var o in s.TradeOffers)
        {
            var res = o.Resource;
            _grid.AddChild(Small(GameText.ResourceName(Sim, res)));
            _grid.AddChild(Small(o.Mode == TradeOfferMode.Sell ? "Sells" : "Buys", o.Mode == TradeOfferMode.Sell ? Palette.UiGood : new Color(0.62f, 0.82f, 1f)));
            _grid.AddChild(Small(o.LimitStock.ToString()));
            _grid.AddChild(Small($"{o.Price}c", new Color(1f, 0.86f, 0.45f)));
            var stock = Small();
            stock.SetMeta("stock", res);
            _grid.AddChild(stock);
            var avail = Small();
            avail.SetMeta("avail", res);
            _grid.AddChild(avail);
            _grid.AddChild(SmallButton("Edit", () => Edit(res), "Load this offer into the editor"));
            _grid.AddChild(SmallButton("Remove", () => Actions.ClearTradeOffer(SettlementId, res), "Remove the offer"));
        }
    }

    public override void Refresh()
    {
        if (Current() is not { } s)
        {
            Close();
            return;
        }
        var key = string.Join(";", s.TradeOffers.Select(o => $"{o.Resource}:{o.Mode}:{o.LimitStock}:{o.Price}"));
        if (key != _listKey)
        {
            _listKey = key;
            RebuildList(s);
        }
        foreach (var child in _grid.GetChildren())
        {
            if (child is not Label l) continue;
            if (l.HasMeta("stock")) l.Text = s.GetAmount(l.GetMeta("stock").AsString()).ToString();
            else if (l.HasMeta("avail"))
            {
                var res = l.GetMeta("avail").AsString();
                var room = TradeOfferRules.Find(s, res) is { } offer ? TradeOfferRules.OfferRoom(s, offer) : 0;
                l.Text = $"{room}t";
                l.AddThemeColorOverride("font_color", room > 0 ? Palette.UiText : Palette.UiTextDim);
            }
        }
        var slots = TradeOfferRules.Slots(Sim.Content, s);
        var partners = Sim.State.Players.Values
            .Where(p => p.Id != Player && DiplomacyRules.CanTrade(Sim, Player, p.Id))
            .Select(p => p.Name)
            .ToList();
        var partnerText = partners.Count > 0
            ? $"Trading partners: {string.Join(", ", partners)}."
            : "No trading partners yet — propose a Trade Agreement in Diplomacy (D).";
        Title = $"Trade menu: {s.Name}";
        _status.Text = $"Slots {s.TradeOffers.Count}/{slots} ({TradingPostRules.CurrentTier(Sim.Content, s).Name}). "
            + "Other players buy what you sell above the limit and sell what you buy up to the limit. "
            + partnerText;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var good = SelectedGood();
        var full = TradeOfferRules.Find(s, good) is null && s.TradeOffers.Count >= slots;
        _set.Disabled = good.Length == 0 || full;
        _set.TooltipText = full ? "All trade slots are used (upgrade the Trading Post for more)" : "Add or update the offer for this good";
        _limit.MaxValue = Math.Max(1, s.Capacity);
    }
}

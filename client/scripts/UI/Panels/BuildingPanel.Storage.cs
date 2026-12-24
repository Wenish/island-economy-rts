using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

// S03: Trading Post (tabs Stock, Trade offers, Ships docked with constant height, next tier, facts, Keep building
// material) and the stock grid of Marketplaces and storage buildings.
public sealed partial class BuildingPanel
{
    private const int StockRows = 3;
    private const int CellHeight = 52;
    /// <summary>Minimum goods cell width: three cells, two 8 px gaps and the vertical scroll bar fit into
    /// <see cref="Sel.Inner"/>; the cells expand to the width the scroll container leaves them.</summary>
    private const int CellMinWidth = 120;
    private int _tpTab;

    /// <summary>Runs <paramref name="body"/> with the row helpers writing into <paramref name="list"/>.</summary>
    private void WithRows(NodeList list, Action body)
    {
        var saved = Rows;
        Rows = list;
        list.Begin();
        try { body(); }
        finally
        {
            list.End();
            Rows = saved;
        }
    }

    private void TradingPostSection()
    {
        var s = _settlement!;
        var docked = Sim.State.Ships.Values.Where(x => x.DockedAtId == s.Id).OrderBy(x => x.Id).ToList();
        var slots = TradeOfferRules.Slots(Sim.Content, s);
        var tabs = Rows.Take("tp-tabs", () =>
        {
            var strip = new TabStrip(["Stock", "Trade offers", "Ships"], 0, windowStyle: true);
            foreach (var t in strip.Tabs) t.CustomMinimumSize = new Vector2(0, 40);
            strip.TabChanged += i => { _tpTab = i; Refresh(); };
            return strip;
        });
        Sel.SetText(tabs.Tabs[1], _own || s.TradeOffers.Count > 0 ? $"Trade offers {s.TradeOffers.Count} / {slots}" : "Trade offers");
        Sel.SetText(tabs.Tabs[2], $"Ships {docked.Count}");
        if (tabs.Selected != _tpTab) tabs.Selected = _tpTab;
        Log("Tabs: Stock, " + tabs.Tabs[1].Text + ", " + tabs.Tabs[2].Text);

        var body = Rows.Take("tp-body", () => new TabBody(StockRows * CellHeight + (StockRows - 1) * 8 + 52));
        WithRows(body.List, () =>
        {
            switch (_tpTab)
            {
                case 1: OffersTab(s, slots); break;
                case 2: ShipsTab(docked); break;
                default: StockGrid(s, "tp"); break;
            }
        });

        if (_own) NextTier(s);
        Line("tp-facts");
        if (_def.CartCount > 0) Fact("carts", "Carts", $"{_def.CartCount} carry goods from the producers");
        Fact("ships", "Ships", docked.Count == 0 ? "None docked" : Sel.And(docked.Select(x => x.Name).ToList()) + " docked");
        if (_own && _def.UpkeepPerMinute > 0) Fact("upkeep", "Upkeep", $"{Fmt(FinanceRules.UpkeepPerMinute(Sim, _def, _b))} coins / min");
        if (!_own) ForeignOffersNote(s);
        if (_own)
        {
            MaterialLock(s);
            MarketCartOrder();
            var sid = s.Id;
            Primary("Trade menu", () => OpenTradeMenu?.Invoke(sid), "trade",
                tip: new TooltipSpec("Trade menu", "Goods this island buys from or sells to ships of other players."));
            Secondary("Trade routes", () => OpenRoutes?.Invoke(), "routes", tip: new TooltipSpec("Trade routes", "Ships carry goods between your islands automatically."));
        }
    }

    /// <summary>Stock grid: three columns of goods cells sorted by urgency, scrolls inside a fixed height.</summary>
    private void StockGrid(SettlementState s, string key)
    {
        var goods = Sim.Content.Goods.Select((g, i) => (Good: g, Index: i, Info: History is not null
                ? GoodsStock.Compute(Sim, History, s, g)
                : GoodsStock.Classify(g, s.GetAmount(g.Id), s.Capacity, 0, 0, 0)))
            .OrderBy(x => x.Info.Urgency).ThenBy(x => x.Index).ToList();
        var visible = StockRows * 3;
        var more = Math.Max(0, goods.Count - visible);
        Rows.Take(key + "-cap", () => new CaptionRow()).Set($"Capacity {s.Capacity} per good", "Sorted by urgency");
        Log($"Capacity {s.Capacity} per good");
        var grid = Rows.Take(key + "-grid", () => new StockGridView(StockRows * CellHeight + (StockRows - 1) * 8));
        grid.List.Begin();
        foreach (var (good, _, info) in goods)
        {
            var cell = grid.List.Take(good.Id, () => new GoodsCell(good.Id, CellMinWidth) { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            cell.Set(info.Amount, info.Capacity, info.State);
            var state = info.StateText;
            var tip = new TooltipSpec(good.Name,
                $"{info.Amount} of {info.Capacity} t in stock." + (info.Produced > 0.01 || info.Used > 0.01 ? $" Made {info.Produced:0.#} and used {info.Used:0.#} per minute." : ""),
                state.Length > 0 ? state : null);
            if (cell.Tip != tip) cell.Tip = tip;
            Info.Append(good.Name).Append(' ').Append(info.Amount).Append("   ");
        }
        grid.List.End();
        Info.Append('\n');
        if (more > 0) Note(key + "-more", $"{more} more goods, scroll", caption: true);
    }

    /// <summary>Shows the trade offers of a selected Trading Post (dev screenshots).</summary>
    internal void ShowOffers()
    {
        _tpTab = 1;
        Refresh();
    }

    private void OffersTab(SettlementState s, int slots)
    {
        if (s.TradeOffers.Count == 0)
        {
            Note("offers-none", _own
                ? $"No trade offers yet. Up to {slots} goods can be listed. Open the Trade menu to sell surplus or buy what you lack."
                : "This Trading Post has no trade offers.", caption: !_own);
            return;
        }
        foreach (var o in s.TradeOffers)
        {
            var sell = o.Mode == TradeOfferMode.Sell;
            var room = TradeOfferRules.OfferRoom(s, o);
            var row = Rows.Take("offer:" + o.Resource, () => new OfferRow(o.Resource));
            var who = _own ? (sell ? "Sells" : "Buys") : (sell ? "Sells to you" : "Buys from you");
            row.Set($"{who} {Res(o.Resource)}", $"{o.Price} coins per t, {room} t {(sell ? "available" : "wanted")}" + (_own && o.Totals is not null ? ", " + MarketText.Traded(o).ToLowerInvariant() : ""),
                sell ? Tone.Success : Tone.Info, sell ? "Sell" : "Buy");
            // DD-108: what went through the offer is the owner's business.
            var tip = _own ? new TooltipSpec("Traded so far", MarketText.TradedDetails(Sim, o)) : null;
            if (row.Tip != tip) row.Tip = tip;
            Log($"{who} {Res(o.Resource)} {o.Price}");
        }
    }

    private void ShipsTab(List<ShipState> docked)
    {
        if (docked.Count == 0)
        {
            Note("ships-none", "No ship is docked. Right click this Trading Post with a ship selected to dock.", caption: true);
            return;
        }
        foreach (var ship in docked)
        {
            var id = ship.Id;
            var row = Rows.Take("ship:" + id, () => new OfferRow(null));
            var def = Sim.Content.FindShip(ship.DefId);
            var load = ship.Cargo.Count(c => c.Resource is not null && c.Amount > 0);
            row.Set(ship.Name, $"{def?.Name ?? ship.DefId}, {load} of {ship.Cargo.Count} holds loaded", ship.OwnerId == Player ? Tone.Neutral : Tone.Warning,
                ship.OwnerId == Player ? "Yours" : OwnerName(ship.OwnerId));
            row.Clicked = _ => Selection.SelectShip(id);
            row.Tip = TooltipSpec.Label("Select " + ship.Name);
            Log(ship.Name);
        }
    }

    private void ForeignOffersNote(SettlementState s)
    {
        if (SimConstants.IsPirate(s.OwnerId)) return;
        if (SimConstants.IsNative(s.OwnerId))
        {
            Note("barter", "No trade menu. The natives barter, open their village.", caption: true);
            return;
        }
        var canTrade = DiplomacyRules.CanTrade(Sim, Player, s.OwnerId);
        Note("agreement", canTrade ? "Trade agreement active. Dock a ship here to trade." : "No trade agreement. Propose one in Diplomacy (Y).",
            canTrade ? UiTokens.Success : UiTokens.Warning);
    }

    // DD-034: tier, base storage and what the next tier needs.
    private void NextTier(SettlementState s)
    {
        if (TradingPostRules.NextTier(Sim.Content, s) is not { } next)
        {
            Line("tier-line");
            Note("tier-max", $"{TradingPostRules.CurrentTier(Sim.Content, s).Name} is the highest tier.", caption: true);
            return;
        }
        Line("tier-line");
        Head("tier-head", "Next tier");
        var check = TradingPostRules.CheckUpgrade(Sim, Player, s);
        var unlocked = TradingPostRules.IsUnlocked(Sim, Player, next);
        var row = Rows.Take("tier-row", () => new TitlePillRow());
        row.Set(next.Name, check.Success ? "Ready" : unlocked ? "Missing goods" : "Locked", check.Success ? Tone.Success : unlocked ? Tone.Warning : Tone.Neutral);
        Log(next.Name);
        Note("tier-desc", $"Storage {next.StorageCapacity} per good and {next.TradeOfferSlots} trade offers.");
        if (next.Unlock is { } u)
        {
            var have = ConstructionRules.PlayerResidentsAtOrAbove(Sim, s.OwnerId, u.TierId);
            var tierName = Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId;
            Check("tier-unlock", $"{u.MinResidents} {tierName} on all islands", $"{Math.Min(have, u.MinResidents)} of {u.MinResidents}",
                have >= u.MinResidents ? ConditionState.Met : ConditionState.Locked);
        }
        var cost = next.UpgradeCost ?? Simulation.Content.CostDefinition.Free;
        Note("tier-cost", "Cost " + GameText.Cost(Sim, cost), caption: true);
        var id = _b.Id;
        Orders("tier-orders", [new OrderSpec("tp-up", "Upgrade to " + next.Name, "build", () => Actions.UpgradeTradingPost(id),
            check.Success ? null : GameText.Rejection(check.Reason, check.Detail), new TooltipSpec("Upgrade to " + next.Name, $"Storage {next.StorageCapacity} per good and {next.TradeOfferSlots} trade offers.", "Cost " + GameText.Cost(Sim, cost)))]);
    }

    private void MaterialLock(SettlementState s)
    {
        var row = Rows.Take("material", () =>
        {
            var box = Ui.HBox(8);
            var check = new CheckBoxRow("Keep building material for construction") { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            box.AddChild(check);
            box.AddChild(new InfoDot(MaterialTip));
            return box;
        });
        var check = row.GetChild<CheckBoxRow>(0);
        check.Tip = MaterialTip;
        check.SetChecked(s.BuildingMaterialLocked);
        var sid = s.Id;
        check.Changed = on => Actions.SetBuildingMaterialLock(sid, on);
        Log("Keep building material for construction: " + (s.BuildingMaterialLocked ? "on" : "off"));
    }

    private static readonly TooltipSpec MaterialTip = new("Keep building material",
        "Houses on this island do not spend Wood, Tools or Bricks on upgrades while this is on, so the material stays for your construction.",
        "Turn it off to let houses upgrade again. Default: off.");

    // DD-062: one market cart per own Marketplace or Trading Post.
    private void MarketCartOrder()
    {
        if (_b.Construction != ConstructionState.Completed) return;
        var cartId = MarketCartRules.CartOf(Sim, _b.Id)?.Id ?? 0;
        var mc = Sim.Content.Balance.MarketCart;
        var cost = GameText.Cost(Sim, mc.Cost);
        OrderSpec spec;
        if (cartId != 0) spec = new OrderSpec("cart", "Select market cart", "cargo", () => SelectMarketCart?.Invoke(cartId), null,
            TooltipSpec.Label("Select this building's market cart"));
        else
        {
            var check = new RequestMarketCartCommand(_b.Id).Validate(Sim, Player);
            var id = _b.Id;
            spec = new OrderSpec("cart", "Request market cart", "cargo", () => Actions.RequestMarketCart(id),
                check.Success ? null : GameText.Rejection(check.Reason, check.Detail),
                new TooltipSpec("Market cart", $"A cart you steer over the island. It carries {mc.CargoSlots} x {mc.SlotCapacity} t and trades with other settlements.", "Cost " + cost));
        }
        Orders("cart-orders", [spec]);
    }

    /// <summary>Marketplace and storage buildings: stock, service radius, material lock, market cart.</summary>
    private void StorageSection(SettlementState s, bool showTabs)
    {
        StockGrid(s, "store");
        if (_def.ServiceId is not null && _def.ServiceRadius > 0) Fact("radius", "Supplies", $"Houses within {_def.ServiceRadius} tiles");
        if (_def.CartCount > 0) Fact("carts", "Carts", $"{_def.CartCount} carry goods from the producers");
        if (_def.StorageCapacityBonus > 0) Fact("capacity", "Storage", $"+{_def.StorageCapacityBonus} per good on this island");
        if (!_own) return;
        if (_def.ServiceId == Sim.Content.Balance.GoodsSupplyServiceId) MaterialLock(s);
        MarketCartOrder();
    }
}

/// <summary>Fixed-height area under the Trading Post tabs (the panel does not jump between tabs).</summary>
public sealed partial class TabBody : VBoxContainer
{
    public NodeList List { get; }

    public TabBody() : this(200) { }

    public TabBody(int height)
    {
        AddThemeConstantOverride("separation", 8);
        CustomMinimumSize = new Vector2(0, height);
        List = new NodeList(this);
    }
}

/// <summary>Goods cells in three columns inside a scroll region of fixed height.</summary>
public sealed partial class StockGridView : ScrollContainer
{
    public NodeList List { get; }

    public StockGridView() : this(172) { }

    public StockGridView(int height)
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        CustomMinimumSize = new Vector2(0, height);
        var grid = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        AddChild(grid);
        List = new NodeList(grid);
    }
}

/// <summary>Row with a goods icon (or none), title, caption and a pill (trade offers, docked ships).</summary>
public sealed partial class OfferRow : ClickCard
{
    private readonly KitLabel _title, _sub;
    private readonly Pill _pill;

    public OfferRow() : this(null) { }

    public OfferRow(string? resource) : base(10, 6)
    {
        Clickable = resource is null;
        CustomMinimumSize = new Vector2(0, 44);
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        if (resource is not null) row.AddChild(Ui.Goods(resource, 24));
        else row.AddChild(Ui.Icon("fleet", 20, UiTokens.Text2));
        var texts = Ui.VBox(0);
        texts.MouseFilter = MouseFilterEnum.Ignore;
        texts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _title.MouseFilter = MouseFilterEnum.Ignore;
        _sub = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text2, ellipsis: true);
        _sub.MouseFilter = MouseFilterEnum.Ignore;
        texts.AddChild(_title);
        texts.AddChild(_sub);
        row.AddChild(texts);
        _pill = new Pill("", Tone.Neutral) { MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(_pill);
    }

    public void Set(string title, string sub, Tone tone, string pill)
    {
        Sel.SetText(_title, title);
        Sel.SetText(_sub, sub);
        if (_pill.Text != pill) _pill.Text = pill;
        if (_pill.Tone != tone) _pill.Tone = tone;
    }
}

/// <summary>Bold title with a pill on the right (Next tier: Trading Post III, Locked).</summary>
public sealed partial class TitlePillRow : HBoxContainer
{
    private readonly KitLabel _title;
    private readonly Pill _pill;

    public TitlePillRow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _title = Sel.Label("", UiFonts.Bold, 15, UiTokens.Text, ellipsis: true);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_title);
        _pill = new Pill("", Tone.Neutral);
        AddChild(_pill);
    }

    public void Set(string title, string pill, Tone tone)
    {
        Sel.SetText(_title, title);
        if (_pill.Text != pill) _pill.Text = pill;
        if (_pill.Tone != tone) _pill.Tone = tone;
    }
}

/// <summary>Small text on the left, caption on the right ("Capacity 50 per good ... Sorted by urgency").</summary>
public sealed partial class CaptionRow : HBoxContainer
{
    private readonly KitLabel _left, _right;

    public CaptionRow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _left = Ui.Text("", TextStyle.Small, UiTokens.Text2);
        _left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_left);
        _right = Ui.Text("", TextStyle.Caption, UiTokens.Text3);
        _right.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_right);
    }

    public void Set(string left, string right)
    {
        Sel.SetText(_left, left);
        Sel.SetText(_right, right);
    }
}

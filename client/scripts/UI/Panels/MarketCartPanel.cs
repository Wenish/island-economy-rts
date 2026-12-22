using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-062: panel for the selected market cart: cargo, activity, Stop / Send home. Next to an own Marketplace
/// or Trading Post it lists the island's goods with load/unload buttons; next to a foreign one it lists that
/// settlement's trade offers with buy/sell buttons (DD-061). RMB in the world drives the cart.</summary>
public sealed partial class MarketCartPanel : UiWindow
{
    private const int Step = 5;

    private sealed class Row
    {
        public required string Resource;
        public required Label Stock, Cart;
        public required Button[] Buttons;
        public TradeOfferMode Mode;
    }

    private RichTextLabel _info = null!;
    private Button _stop = null!, _dismiss = null!;
    private Label _placeLabel = null!;
    private GridContainer _grid = null!;
    private readonly List<Row> _rows = new();
    private string _key = "";
    private readonly StringBuilder _sb = new(256);

    private int CartId => Selection.MarketCartId;

    /// <summary>DD-083: "Routes" opens the trade route editor (market cart routes).</summary>
    public event Action? OpenRoutes;
    /// <summary>DD-083: "Village" next to a chief hut, with the tribe id.</summary>
    public event Action<int>? OpenNativeVillage;
    private Button _routes = null!, _village = null!;
    private int _villageTribe;

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(300, 0), MouseFilter = MouseFilterEnum.Pass };
        _info.AddThemeFontSizeOverride("normal_font_size", 13);
        _info.AddThemeFontSizeOverride("bold_font_size", 13);
        _info.AddThemeColorOverride("default_color", Palette.UiText);
        Body.AddChild(_info);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        _stop = SmallButton("Stop", () => Actions.StopMarketCart(CartId), "Stop the cart");
        _dismiss = SmallButton("Send home", () => Actions.DismissMarketCart(CartId),
            "Return the cart to its building (must stand next to it); its cargo goes into the warehouse");
        row.AddChild(_stop);
        row.AddChild(_dismiss);
        _routes = SmallButton("Routes", () => OpenRoutes?.Invoke(), "Automatic market cart routes over this island");
        row.AddChild(_routes);
        _village = SmallButton("Village", () => OpenNativeVillage?.Invoke(_villageTribe), "Barter with the natives next to this cart");
        row.AddChild(_village);
        Body.AddChild(row);

        _placeLabel = Small("", Palette.UiTextDim);
        _placeLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _placeLabel.CustomMinimumSize = new Vector2(300, 0);
        Body.AddChild(_placeLabel);
        _grid = new GridContainer { Columns = 5 };
        _grid.AddThemeConstantOverride("h_separation", 4);
        _grid.AddThemeConstantOverride("v_separation", 3);
        Body.AddChild(_grid);
    }

    /// <summary>DD-083: the tribe whose chief hut is in barter range of the cart, or 0.</summary>
    private int NearbyVillage(MarketCartState cart)
    {
        foreach (var tribe in Sim.State.NativeTribes)
            if (tribe.Status != NativeTribeStatus.Destroyed && tribe.IslandId == cart.IslandId
                && Sim.State.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var hut)
                && Simulation.Systems.Natives.NativeTradeRules.CheckCartRange(Sim, cart, tribe, hut).Success)
                return tribe.Id;
        return 0;
    }

    public override void Refresh()
    {
        if (!Sim.State.MarketCarts.TryGetValue(CartId, out var cart))
        {
            Visible = false;
            return;
        }
        var own = cart.OwnerId == Player;
        Title = cart.Name;
        var cartId = cart.Id;
        SetRename(own ? cart.Name : null, name => Actions.RenameMarketCart(cartId, name));
        var slotCap = Sim.Content.Balance.MarketCart.SlotCapacity;
        _sb.Clear();
        if (!own && Sim.State.Players.TryGetValue(cart.OwnerId, out var owner))
            _sb.Append("[color=#e9b8a8]Owned by ").Append(owner.Name).Append("[/color]\n");
        _sb.Append(cart.Activity == MarketCartActivity.Moving ? "Driving" : "Standing");
        if (Sim.State.Settlements.TryGetValue(cart.SettlementId, out var home)) _sb.Append("   home: ").Append(home.Name);
        _sb.Append("\nCargo:\n");
        foreach (var slot in cart.Cargo)
        {
            _sb.Append("  ");
            if (slot.Resource is null || slot.Amount == 0) _sb.Append("[color=#9a8f7a](empty)[/color]");
            else _sb.Append(GameText.ResourceName(Sim, slot.Resource)).Append(' ').Append(slot.Amount).Append('/').Append(slotCap);
            _sb.Append('\n');
        }
        if (own && cart.TradeRouteId != 0 && Sim.State.TradeRoutes.TryGetValue(cart.TradeRouteId, out var route))
        {
            _sb.Append("Route: ").Append(route.Name).Append(", stop ").Append(cart.RouteStopIndex + 1);
            if (cart.RouteSuspendedByManualOrder) _sb.Append(" [color=#f0c070](suspended by your order)[/color]");
            else if (route.Paused) _sb.Append(" [color=#f0c070](paused)[/color]");
            _sb.Append('\n');
        }
        if (own) _sb.Append("[color=#bfae8f]Right-click land on this island to drive there[/color]");
        _info.Text = _sb.ToString().TrimEnd('\n');
        _stop.Visible = _dismiss.Visible = _routes.Visible = own;
        _villageTribe = own ? NearbyVillage(cart) : 0;
        _village.Visible = _villageTribe != 0;
        _stop.Disabled = cart.Activity != MarketCartActivity.Moving;
        if (!own)
        {
            _placeLabel.Visible = _grid.Visible = false;
            return;
        }
        _dismiss.Disabled = !new Simulation.Commands.DismissMarketCartCommand(cart.Id).Validate(Sim, Player).Success;

        var ownPlace = MarketCartRules.NearbySettlement(Sim, cart, own: true);
        var foreign = ownPlace is null ? MarketCartRules.NearbySettlement(Sim, cart, own: false) : null;
        _placeLabel.Visible = true;
        if (ownPlace is not null)
        {
            _placeLabel.Text = $"At {ownPlace.Name}: load and unload goods ({Step} t or all).";
            var goods = Sim.Content.Goods.Where(g => ownPlace.GetAmount(g.Id) > 0 || cart.CargoAmount(g.Id) > 0).Select(g => g.Id).ToList();
            Rebuild("own:" + ownPlace.Id + ":" + string.Join(",", goods), () => BuildOwnRows(goods));
            foreach (var r in _rows)
            {
                r.Stock.Text = ownPlace.GetAmount(r.Resource).ToString();
                r.Cart.Text = cart.CargoAmount(r.Resource).ToString();
                var load = Actions.MarketCartTransferAmount(cart.Id, r.Resource, true, UiActions.All);
                var unload = Actions.MarketCartTransferAmount(cart.Id, r.Resource, false, UiActions.All);
                r.Buttons[0].Disabled = load <= 0;
                r.Buttons[1].Disabled = unload <= 0;
            }
        }
        else if (foreign is not null)
        {
            var who = Sim.State.Players.TryGetValue(foreign.OwnerId, out var p) ? p.Name : "?";
            _placeLabel.Text = foreign.TradeOffers.Count == 0
                ? $"At {foreign.Name} ({who}): this settlement offers no goods."
                : $"At {foreign.Name} ({who}): trade by its offers. Coins: {Sim.State.Players[Player].Treasury:N0}";
            Rebuild("foreign:" + foreign.Id + ":" + string.Join(";", foreign.TradeOffers.Select(o => $"{o.Resource}:{o.Mode}:{o.Price}")),
                () => BuildOfferRows(foreign));
            foreach (var r in _rows)
            {
                var max = Actions.MarketCartTradeAmount(cart.Id, r.Resource, UiActions.All);
                r.Stock.Text = max.ToString();
                r.Cart.Text = cart.CargoAmount(r.Resource).ToString();
                foreach (var b in r.Buttons) b.Disabled = max <= 0;
            }
        }
        else if (_villageTribe != 0)
        {
            _placeLabel.Text = $"Next to {GameText.HarbourName(Sim, _villageTribe)}: open the village to barter.";
            Rebuild("none", () => { });
        }
        else
        {
            _placeLabel.Text = "Drive next to a Marketplace or Trading Post on this island to load or trade.";
            Rebuild("none", () => { });
        }
        _grid.Visible = _rows.Count > 0;
    }

    private void Rebuild(string key, Action build)
    {
        if (key == _key) return;
        _key = key;
        ClearChildren(_grid);
        _rows.Clear();
        build();
    }

    private void BuildOwnRows(List<string> goods)
    {
        foreach (var h in new[] { "Good", "Island", "", "", "Cart" }) _grid.AddChild(Heading(h));
        foreach (var res in goods)
        {
            _grid.AddChild(Small(GameText.ResourceName(Sim, res)));
            var stock = Small();
            stock.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(stock);
            var load = SmallButton($"Load {Step}", () => Actions.MarketCartTransfer(CartId, res, true, Step), $"Load {Step} t into the cart", 64);
            var unload = SmallButton("Unload", () => Actions.MarketCartTransfer(CartId, res, false, UiActions.All), "Unload all of it into the warehouse", 64);
            _grid.AddChild(load);
            _grid.AddChild(unload);
            var cartAmount = Small();
            cartAmount.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(cartAmount);
            _rows.Add(new Row { Resource = res, Stock = stock, Cart = cartAmount, Buttons = [load, unload] });
        }
    }

    private void BuildOfferRows(SettlementState s)
    {
        foreach (var h in new[] { "Good", "Offer", "Max", "", "Cart" }) _grid.AddChild(Heading(h));
        foreach (var o in s.TradeOffers)
        {
            var res = o.Resource;
            var mode = o.Mode;
            var cartBuys = mode == TradeOfferMode.Sell;
            _grid.AddChild(Small(GameText.ResourceName(Sim, res)));
            _grid.AddChild(Small($"{(cartBuys ? "Buy" : "Sell")} {o.Price}c", cartBuys ? new Color(0.62f, 0.82f, 1f) : Palette.UiGood));
            var max = Small();
            max.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(max);
            var trade = SmallButton(cartBuys ? $"Buy {Step}" : "Sell all", () => Actions.MarketCartTrade(CartId, res, mode, cartBuys ? Step : UiActions.All),
                cartBuys ? $"Buy {Step} t" : "Sell as much as the offer takes", 64);
            _grid.AddChild(trade);
            var cartAmount = Small();
            cartAmount.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(cartAmount);
            _rows.Add(new Row { Resource = res, Stock = max, Cart = cartAmount, Buttons = [trade], Mode = mode });
        }
    }
}

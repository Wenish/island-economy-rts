using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-062: panel for the selected market cart in the selection panel style (S04 language): cargo holds,
/// route card, and next to an own Marketplace or Trading Post one row per good with Load and Unload; next to a foreign
/// one the settlement's trade offers with Buy and Sell (DD-061). Orders Stop, Send home, Routes and Village (DD-083).
/// RMB in the world drives the cart.</summary>
public sealed partial class MarketCartPanel : SelectionPanel
{
    private const int Step = 5;

    private int CartId => Selection.MarketCartId;

    /// <summary>DD-083: "Routes" opens the trade route editor (market cart routes).</summary>
    public event Action? OpenRoutes;
    /// <summary>DD-083: "Village" next to a chief hut, with the tribe id.</summary>
    public event Action<int>? OpenNativeVillage;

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
        BeginRows();
        var own = cart.OwnerId == Player;
        var cartId = cart.Id;
        Title = cart.Name;
        SetRename(own ? cart.Name : null, name => Actions.RenameMarketCart(cartId, name));
        var home = Sim.State.Settlements.TryGetValue(cart.SettlementId, out var h) ? h : null;
        var doing = cart.Activity == MarketCartActivity.Moving ? "Driving" : "Standing";
        var subtitle = home is null ? $"Market cart, {doing.ToLowerInvariant()}" : $"{doing}, home {home.Name}";
        SetHeader("cargo", null, subtitle);
        LocateTarget = new Vector3((float)cart.X, 0, (float)cart.Y);
        Log(Title);
        Log(subtitle);

        if (!own && Sim.State.Players.TryGetValue(cart.OwnerId, out var owner))
            Note("owner", $"Owned by {owner.Name}", UiTokens.Text2);

        Cargo(cart);
        if (own)
        {
            RouteCard(cart);
            var village = NearbyVillage(cart);
            CartOrders(cart, village);
            Place(cart, village);
        }
        EndRows();
    }

    private void Cargo(MarketCartState cart)
    {
        var cap = Sim.Content.Balance.MarketCart.SlotCapacity;
        var used = cart.Cargo.Count(c => c.Resource is not null && c.Amount > 0);
        Head("cargo-head", "Cargo", $"{used} of {cart.Cargo.Count} holds, {cap} t each");
        var grid = Rows.Take("holds", () => new HoldGrid());
        grid.List.Begin();
        for (var i = 0; i < cart.Cargo.Count; i++)
        {
            var slot = cart.Cargo[i];
            var res = slot.Resource is not null && slot.Amount > 0 ? slot.Resource : null;
            var tile = grid.List.Take($"{i}:{res}", () => new HoldTile(res));
            tile.Set(slot.Amount, cap, res is null ? null : GameText.ResourceName(Sim, res));
            Log(res is null ? "(empty)" : $"{GameText.ResourceName(Sim, res)} {slot.Amount}/{cap}");
        }
        grid.List.End();
    }

    private void RouteCard(MarketCartState cart)
    {
        if (cart.TradeRouteId == 0 || !Sim.State.TradeRoutes.TryGetValue(cart.TradeRouteId, out var route)) return;
        Line("route-line");
        Head("route-head", "Route");
        var (pill, tone) = route.Paused ? ("Paused", Tone.Warning)
            : cart.RouteSuspendedByManualOrder ? ("Your order", Tone.Warning)
            : ("On route", Tone.Success);
        var line = route.Stops.Count == 0 ? "No stops yet."
            : $"Stop {Math.Min(cart.RouteStopIndex, route.Stops.Count - 1) + 1} of {route.Stops.Count}";
        var card = Rows.Take("route-card", () => new RouteCard());
        card.Set(route.Name, line, pill, tone, route.Warnings.Select(GameText.Warning).FirstOrDefault());
        card.Clicked = _ => OpenRoutes?.Invoke();
        card.Tip = new TooltipSpec(route.Name, "Click to open the route editor.");
        Log($"Route: {route.Name}, {line}");
        if (cart.RouteSuspendedByManualOrder)
            Note("route-suspended", "Your own order paused the route for this cart.", UiTokens.Warning, caption: true);
    }

    private void Place(MarketCartState cart, int village)
    {
        Line("place-line");
        var ownPlace = MarketCartRules.NearbySettlement(Sim, cart, own: true);
        var foreign = ownPlace is null ? MarketCartRules.NearbySettlement(Sim, cart, own: false) : null;
        if (ownPlace is not null)
        {
            Head("place-head", $"At {ownPlace.Name}", "Load and unload");
            var goods = Sim.Content.Goods.Where(g => ownPlace.GetAmount(g.Id) > 0 || cart.CargoAmount(g.Id) > 0).Select(g => g.Id).ToList();
            if (goods.Count == 0) Note("place-empty", "The store and the cart are empty.", caption: true);
            var list = Rows.Take("own-list", () => new ScrollList(5 * 52));
            list.List.Begin();
            foreach (var res in goods)
            {
                var r = res;
                var row = list.List.Take("own:" + res, () => new CartGoodsRow(r, 2));
                var stock = ownPlace.GetAmount(res);
                var inCart = cart.CargoAmount(res);
                var name = GameText.ResourceName(Sim, res);
                var load = Actions.MarketCartTransferAmount(cart.Id, res, true, UiActions.All);
                var unload = Actions.MarketCartTransferAmount(cart.Id, res, false, UiActions.All);
                row.Set(name, $"Store {stock} t, cart {inCart} t", UiTokens.Text2);
                row.SetButton(0, $"Load {Step}", () => Actions.MarketCartTransfer(CartId, r, true, Step),
                    load <= 0 ? (stock <= 0 ? $"No {name} in the store." : "The cart is full.") : null,
                    new TooltipSpec($"Load {Step} t", $"Moves up to {Step} t {name} from the store into the cart."));
                row.SetButton(1, "Unload all", () => Actions.MarketCartTransfer(CartId, r, false, UiActions.All),
                    unload <= 0 ? (inCart <= 0 ? $"No {name} in the cart." : "The store is full.") : null,
                    new TooltipSpec("Unload all", $"Moves all {name} from the cart into the store."));
                Log($"{name}: store {stock}, cart {inCart}");
            }
            list.List.End();
        }
        else if (foreign is not null)
        {
            var who = Sim.State.Players.TryGetValue(foreign.OwnerId, out var p) ? p.Name : "another player";
            Head("place-head", $"At {foreign.Name}", who);
            if (foreign.TradeOffers.Count == 0) Note("place-empty", "This settlement offers no goods.", caption: true);
            var list = Rows.Take("offer-list", () => new ScrollList(5 * 52));
            list.List.Begin();
            foreach (var o in foreign.TradeOffers)
            {
                var res = o.Resource;
                var mode = o.Mode;
                var cartBuys = mode == TradeOfferMode.Sell;
                var row = list.List.Take($"offer:{res}:{mode}", () => new CartGoodsRow(res, 1));
                var name = GameText.ResourceName(Sim, res);
                var max = Actions.MarketCartTradeAmount(cart.Id, res, UiActions.All);
                var sub = cartBuys ? $"Sells for {o.Price} coins, up to {max} t" : $"Buys for {o.Price} coins, up to {max} t";
                row.Set(name, sub, cartBuys ? UiTokens.Text2 : UiTokens.Success);
                row.SetButton(0, cartBuys ? $"Buy {Step}" : "Sell all",
                    () => Actions.MarketCartTrade(CartId, res, mode, cartBuys ? Step : UiActions.All),
                    max <= 0 ? (cartBuys ? "Nothing to buy now. Check coins, stock and free cart space." : $"No {name} in the cart or the offer is full.") : null,
                    new TooltipSpec(cartBuys ? $"Buy {Step} t {name}" : $"Sell {name}", cartBuys
                        ? $"{o.Price} coins per t. Your coins: {Sel.Int(Sim.State.Players[Player].Treasury)}."
                        : $"{o.Price} coins per t, as much as the offer takes."));
                Log($"{name}: {sub}");
            }
            list.List.End();
        }
        else if (village != 0)
        {
            Note("place-village", $"Next to {GameText.HarbourName(Sim, village)}. Open the village to barter.", caption: true);
        }
        else
        {
            Note("place-none", "Drive next to a Marketplace or Trading Post on this island to load or trade. Right click land to drive there.", caption: true);
        }
    }

    private void CartOrders(MarketCartState cart, int village)
    {
        Head("orders-head", "Orders");
        var id = cart.Id;
        var dismiss = new DismissMarketCartCommand(cart.Id).Validate(Sim, Player);
        var stopKey = Sel.KeyOf("unit_stop", "U");
        var orders = new List<OrderSpec>
        {
            new("stop", "Stop", "stop", () => Actions.StopMarketCart(id),
                cart.Activity != MarketCartActivity.Moving ? "The cart is standing already." : null,
                new TooltipSpec("Stop", "The cart stops where it is."), Hotkey: stopKey),
            new("home", "Send home", "anchor", () => Actions.DismissMarketCart(id),
                dismiss.Success ? null : "Drive the cart next to its building first.",
                new TooltipSpec("Send home", "The cart returns into its building. Its cargo goes into the store.")),
            new("routes", "Routes", "routes", () => OpenRoutes?.Invoke(), null,
                new TooltipSpec("Routes", "Automatic market cart routes over this island.")),
        };
        if (village != 0)
            orders.Add(new OrderSpec("village", "Village", "natives", () => OpenNativeVillage?.Invoke(village), null,
                new TooltipSpec("Village", "Barter with the natives next to this cart.")));
        Orders("orders", orders);
    }
}

/// <summary>One good next to a place (market cart): goods icon, name, a caption and up to two compact buttons.</summary>
public sealed partial class CartGoodsRow : PanelContainer
{
    private readonly KitLabel _name, _sub;
    private readonly ActionButton[] _buttons;

    public CartGoodsRow() : this("wood", 1) { }

    public CartGoodsRow(string resource, int buttons)
    {
        AddThemeStyleboxOverride("panel", Sel.Card(10, 6));
        CustomMinimumSize = new Vector2(0, 44);
        var row = Ui.HBox(10);
        AddChild(row);
        row.AddChild(Ui.Goods(resource, 24));
        var texts = Ui.VBox(0);
        texts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _sub = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text2, ellipsis: true);
        texts.AddChild(_name);
        texts.AddChild(_sub);
        row.AddChild(texts);
        _buttons = new ActionButton[buttons];
        for (var i = 0; i < buttons; i++)
        {
            var b = new ActionButton("", ButtonKind.Secondary, ButtonSize.Compact);
            b.CustomMinimumSize = new Vector2(78, 28);
            b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            b.AddThemeFontSizeOverride("font_size", 13);
            _buttons[i] = b;
            row.AddChild(b);
        }
    }

    public void Set(string name, string sub, Color subColor)
    {
        Sel.SetText(_name, name);
        Sel.SetText(_sub, sub);
        Sel.SetColor(_sub, subColor);
    }

    public void SetButton(int index, string text, Action onClick, string? disabledReason, TooltipSpec tip) =>
        _buttons[index].Set(text, onClick, disabledReason, tip);
}

/// <summary>Vertical list that grows with its rows up to <c>maxHeight</c> and scrolls after that.</summary>
public sealed partial class ScrollList : ScrollContainer
{
    private readonly VBoxContainer _box;
    private readonly float _max;

    public NodeList List { get; }

    public ScrollList() : this(260) { }

    public ScrollList(float maxHeight)
    {
        _max = maxHeight;
        HorizontalScrollMode = ScrollMode.Disabled;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _box = Ui.VBox(8);
        _box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_box);
        List = new NodeList(_box);
    }

    public override void _Process(double delta)
    {
        var h = Mathf.Min(_box.GetCombinedMinimumSize().Y, _max);
        if (Math.Abs(CustomMinimumSize.Y - h) > 0.5f) CustomMinimumSize = new Vector2(0, h);
    }
}

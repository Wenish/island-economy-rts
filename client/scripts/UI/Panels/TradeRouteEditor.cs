using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Trade route editor. Left: own routes (New / Delete). Right: the selected route as an editable
/// <see cref="RouteDraft"/>: name, stops (own Trading Posts or the trader) with per-good load/unload instructions
/// (amount, min source stock, max destination stock), reorder/remove; Save submits Create/UpdateTradeRouteCommand.
/// Ships: assign the selected ships / unassign; Pause/Resume; warnings from the route state. The public methods
/// are the same ones the buttons use (smoke test).</summary>
public sealed partial class TradeRouteEditor : UiWindow
{
    private ItemList _list = null!;
    private LineEdit _name = null!;
    private Label _dirty = null!, _empty = null!;
    private RichTextLabel _warnings = null!;
    private VBoxContainer _stops = null!, _editor = null!, _shipsBox = null!;
    private OptionButton _harbours = null!;
    private Button _pause = null!, _save = null!, _delete = null!, _assign = null!;
    private Label _vehicleHeading = null!;
    private string _listKey = "", _harbourKey = "", _loadedSig = "", _shipsKey = "";
    private int _awaitNewAbove = -1;
    private readonly StringBuilder _sb = new(256);

    public RouteDraft? Draft { get; private set; }

    protected override void Build()
    {
        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", 10);
        Body.AddChild(split);

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(170, 0) };
        _list = new ItemList { CustomMinimumSize = new Vector2(170, 330), SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        _list.AddThemeFontSizeOverride("font_size", 13);
        _list.ItemSelected += idx => SelectRoute((int)_list.GetItemMetadata((int)idx).AsInt32());
        left.AddChild(Heading("Routes"));
        left.AddChild(_list);
        var lb = new HBoxContainer();
        lb.AddChild(SmallButton("New", () => NewRoute(), "Start a new ship route draft (needs at least 2 stops)"));
        lb.AddChild(SmallButton("New cart", () => NewRoute(TradeVehicle.MarketCart),
            "Start a new market cart route: warehouses, foreign Trading Posts and native villages on one island"));
        _delete = SmallButton("Delete", DeleteSelected, "Delete this route (its ships stop)");
        lb.AddChild(_delete);
        left.AddChild(lb);
        split.AddChild(left);

        var right = new VBoxContainer { CustomMinimumSize = new Vector2(540, 0) };
        right.AddThemeConstantOverride("separation", 5);
        split.AddChild(right);
        _empty = Small("Select a route or press New.", Palette.UiTextDim);
        right.AddChild(_empty);
        _editor = new VBoxContainer();
        _editor.AddThemeConstantOverride("separation", 5);
        right.AddChild(_editor);

        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 4);
        nameRow.AddChild(Small("Name"));
        _name = new LineEdit { MaxLength = RouteDraft.MaxNameLength, SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "Route name" };
        _name.AddThemeFontSizeOverride("font_size", 13);
        _name.TextChanged += t => { if (Draft is not null) { Draft.Name = t; Draft.Dirty = true; } };
        _name.TextSubmitted += _ => { _name.ReleaseFocus(); Save(); };
        nameRow.AddChild(_name);
        _save = SmallButton("Save", () => Save(), "Apply the route changes");
        nameRow.AddChild(_save);
        nameRow.AddChild(SmallButton("Revert", Revert, "Discard unsaved changes"));
        _pause = SmallButton("Pause", TogglePause, "Pause / resume all ships of this route");
        nameRow.AddChild(_pause);
        _editor.AddChild(nameRow);
        _dirty = Small("", new Color(1f, 0.8f, 0.45f));
        _editor.AddChild(_dirty);
        _warnings = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Pass };
        _warnings.AddThemeFontSizeOverride("normal_font_size", 13);
        _editor.AddChild(_warnings);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(540, 250), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _stops = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _stops.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_stops);
        _editor.AddChild(scroll);

        var addRow = new HBoxContainer();
        addRow.AddThemeConstantOverride("separation", 4);
        addRow.AddChild(Small("Add stop"));
        _harbours = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _harbours.AddThemeFontSizeOverride("font_size", 13);
        addRow.AddChild(_harbours);
        addRow.AddChild(SmallButton("Add", AddSelectedHarbour, "Append this harbour as the next stop"));
        _editor.AddChild(addRow);

        _editor.AddChild(new HSeparator());
        var shipHead = new HBoxContainer();
        _vehicleHeading = Heading("Ships");
        shipHead.AddChild(_vehicleHeading);
        shipHead.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _assign = SmallButton("Assign selected ships", () => AssignSelectedShips(), "Put the currently selected ships on this route");
        shipHead.AddChild(_assign);
        _editor.AddChild(shipHead);
        _shipsBox = new VBoxContainer();
        _editor.AddChild(_shipsBox);
    }

    // ---------------------------------------------------------------- operations (buttons + smoke test)

    public void NewRoute(TradeVehicle vehicle = TradeVehicle.Ship)
    {
        var n = Sim.State.TradeRoutes.Values.Count(r => r.OwnerId == Player) + 1;
        Draft = new RouteDraft { Name = vehicle == TradeVehicle.MarketCart ? $"Cart route {n}" : $"Route {n}", Vehicle = vehicle, Dirty = true };
        _harbourKey = "";
        _loadedSig = "";
        _list.DeselectAll();
        LoadDraftIntoUi();
    }

    public void SelectRoute(int routeId)
    {
        if (!Sim.State.TradeRoutes.TryGetValue(routeId, out var route) || route.OwnerId != Player) return;
        Draft = RouteDraft.From(route);
        _loadedSig = Signature(route);
        _harbourKey = "";
        LoadDraftIntoUi();
        for (var i = 0; i < _list.ItemCount; i++)
            if (_list.GetItemMetadata(i).AsInt32() == routeId) _list.Select(i);
    }

    public void AddStop(RouteStopKind kind, int targetId)
    {
        if (Draft is null) NewRoute();
        Draft!.AddStop(kind, targetId);
        RebuildStops();
    }

    public void AddInstruction(int stopIndex, string resource, CargoAction action, int amount = 0)
    {
        Draft?.AddInstruction(stopIndex, resource, action, amount);
        RebuildStops();
    }

    public void MoveStop(int index, int delta)
    {
        Draft?.MoveStop(index, delta);
        RebuildStops();
    }

    public void RemoveStop(int index)
    {
        Draft?.RemoveStop(index);
        RebuildStops();
    }

    /// <summary>Submits the draft. New routes are selected once the sim has created them.</summary>
    public bool Save()
    {
        if (Draft is null) return false;
        if (Draft.Stops.Count < RouteDraft.MinStops)
        {
            Toast($"A route needs at least {RouteDraft.MinStops} stops");
            return false;
        }
        var isNew = Draft.RouteId == 0;
        var maxId = Sim.State.TradeRoutes.Count == 0 ? 0 : Sim.State.TradeRoutes.Keys.Max();
        if (!Actions.SaveRoute(Draft)) return false;
        Draft.Dirty = false;
        if (isNew) _awaitNewAbove = maxId;
        else _loadedSig = ""; // reload once the update is applied
        return true;
    }

    public void Revert()
    {
        if (Draft is null) return;
        if (Draft.RouteId != 0) SelectRoute(Draft.RouteId);
        else
        {
            Draft = null;
            LoadDraftIntoUi();
        }
    }

    public void DeleteSelected()
    {
        if (Draft is null) return;
        if (Draft.RouteId != 0 && !Actions.DeleteRoute(Draft.RouteId)) return;
        Draft = null;
        LoadDraftIntoUi();
    }

    public void TogglePause()
    {
        if (Draft is null || !Sim.State.TradeRoutes.TryGetValue(Draft.RouteId, out var route)) return;
        Actions.PauseRoute(route.Id, !route.Paused);
    }

    /// <summary>Assigns the currently selected own ships (cart routes: the selected market cart); returns the number accepted.</summary>
    public int AssignSelectedShips()
    {
        if (Draft is null || Draft.RouteId == 0)
        {
            Toast(Draft?.Vehicle == TradeVehicle.MarketCart ? "Save the route first, then assign market carts" : "Save the route first, then assign ships");
            return 0;
        }
        if (Draft.Vehicle == TradeVehicle.MarketCart)
        {
            if (!Sim.State.MarketCarts.TryGetValue(Selection.MarketCartId, out var cart) || cart.OwnerId != Player)
            {
                Toast("Select one of your market carts first");
                return 0;
            }
            return Actions.AssignMarketCart(Draft.RouteId, cart.Id) ? 1 : 0;
        }
        var own = Selection.Ships.Where(id => Sim.State.Ships.TryGetValue(id, out var s) && s.OwnerId == Player).ToList();
        if (own.Count == 0)
        {
            Toast("Select one or more of your ships first");
            return 0;
        }
        return Actions.AssignShips(Draft.RouteId, own);
    }

    public event Action<string>? Message;
    private void Toast(string text) => Message?.Invoke(text);

    private void AddSelectedHarbour()
    {
        if (_harbours.Selected < 0) return;
        var meta = _harbours.GetItemMetadata(_harbours.Selected).AsInt32();
        if (meta == 0) return;
        var kind = SimConstants.IsNative(meta) ? RouteStopKind.NativeVillage
            : Sim.State.Traders.ContainsKey(meta) ? RouteStopKind.Trader
            : Sim.State.Settlements.TryGetValue(meta, out var s) && s.OwnerId != Player ? RouteStopKind.ForeignSettlement
            : RouteStopKind.Settlement;
        AddStop(kind, meta);
    }

    // ---------------------------------------------------------------- refresh

    private static string Signature(TradeRouteState r)
    {
        var sb = new StringBuilder();
        sb.Append(r.Name).Append('|');
        foreach (var s in r.Stops)
        {
            sb.Append(s.Kind).Append(s.TargetId).Append('[');
            foreach (var i in s.Instructions) sb.Append(i.Resource).Append(i.Action).Append(i.Amount).Append(',').Append(i.MinSourceStock).Append(',').Append(i.MaxDestinationStock).Append(';');
            sb.Append(']');
        }
        return sb.ToString();
    }

    public override void Refresh()
    {
        RefreshList();
        RefreshHarbours();

        if (_awaitNewAbove >= 0)
        {
            var created = Sim.State.TradeRoutes.Values.FirstOrDefault(r => r.OwnerId == Player && r.Id > _awaitNewAbove);
            if (created is not null)
            {
                _awaitNewAbove = -1;
                SelectRoute(created.Id);
            }
        }

        TradeRouteState? route = null;
        if (Draft is not null && Draft.RouteId != 0)
        {
            if (!Sim.State.TradeRoutes.TryGetValue(Draft.RouteId, out route))
            {
                Draft = null;
                LoadDraftIntoUi();
                return;
            }
            if (!Draft.Dirty && Signature(route) != _loadedSig) SelectRoute(route.Id);
        }
        if (Draft is null) return;

        _dirty.Text = Draft.Dirty ? (Draft.RouteId == 0 ? "New route - not saved yet" : "Unsaved changes") : "";
        _pause.Visible = route is not null;
        _pause.Text = route is { Paused: true } ? "Resume" : "Pause";
        _delete.Disabled = false;

        _sb.Clear();
        if (route is not null)
        {
            if (route.Paused) _sb.Append("[color=#f0c070]Paused[/color]\n");
            foreach (var w in route.Warnings) _sb.Append("[color=#f0907a]! ").Append(GameText.Warning(w)).Append("[/color]\n");
            for (var i = 0; i < route.Stops.Count; i++)
                foreach (var w in route.Stops[i].Warnings)
                    _sb.Append("[color=#f0907a]! Stop ").Append(i + 1).Append(": ").Append(GameText.Warning(w)).Append("[/color]\n");
        }
        AppendPirateWarnings(Draft);
        _warnings.Text = _sb.ToString().TrimEnd('\n');
        _warnings.Visible = _sb.Length > 0;
        RefreshShips(route);
    }

    /// <summary>DD-069: stops inside, or straight legs through, a known pirate revier (rumours are too vague).</summary>
    private void AppendPirateWarnings(RouteDraft draft)
    {
        if (draft.Vehicle == TradeVehicle.MarketCart) return;
        var zones = PirateView.Zones(Sim, Player);
        if (zones.Count == 0 || draft.Stops.Count == 0) return;
        var docks = new List<Vector2?>();
        foreach (var stop in draft.Stops)
            docks.Add(MaritimeRules.TryGetHarbour(Sim, stop.TargetId, out var h) ? new Vector2((float)h.DockX, (float)h.DockY) : null);
        for (var i = 0; i < docks.Count; i++)
        {
            if (docks[i] is not { } a) continue;
            foreach (var z in PirateView.KnownZonesAt(Sim, zones, WaterNavigation.TileAt(a.X, a.Y)))
                _sb.Append("[color=#f0b25e]! Stop ").Append(i + 1).Append(" lies in the waters of ").Append(z.Name).Append("[/color]\n");
            if (docks.Count < 2 || docks[(i + 1) % docks.Count] is not { } b || (docks.Count == 2 && i == 1)) continue;
            foreach (var z in PirateView.KnownZonesOnSegment(Sim, zones, a, b))
                _sb.Append("[color=#f0b25e]! Leg ").Append(i + 1).Append('-').Append((i + 1) % docks.Count + 1)
                    .Append(" crosses the waters of ").Append(z.Name).Append("[/color]\n");
        }
    }

    private void RefreshList()
    {
        _sb.Clear();
        foreach (var r in Sim.State.TradeRoutes.Values)
            if (r.OwnerId == Player) _sb.Append(r.Id).Append(r.Name).Append(r.Paused).Append(r.Warnings.Count > 0).Append(r.ShipIds.Count).Append(r.CartIds.Count).Append('|');
        var key = _sb.ToString();
        if (key == _listKey) return;
        _listKey = key;
        _list.Clear();
        foreach (var r in Sim.State.TradeRoutes.Values)
        {
            if (r.OwnerId != Player) continue;
            var label = r.Vehicle == TradeVehicle.MarketCart
                ? $"{r.Name}  ({r.CartIds.Count} cart{(r.CartIds.Count == 1 ? "" : "s")})"
                : $"{r.Name}  ({r.ShipIds.Count} ship{(r.ShipIds.Count == 1 ? "" : "s")})";
            if (r.Paused) label += "  paused";
            if (r.Warnings.Count > 0 || r.Stops.Any(s => s.Warnings.Count > 0)) label += "  !";
            var idx = _list.AddItem(label);
            _list.SetItemMetadata(idx, r.Id);
            if (Draft?.RouteId == r.Id) _list.Select(idx);
        }
    }

    private void RefreshHarbours()
    {
        var cart = Draft?.Vehicle == TradeVehicle.MarketCart;
        var island = cart && Draft!.Stops.Count > 0 ? MarketCartRouteRules.StopIsland(Sim, Draft.Stops[0].Kind, Draft.Stops[0].TargetId) : null;
        _sb.Clear().Append(cart).Append(island).Append('|');
        foreach (var s in Sim.State.Settlements.Values) _sb.Append(s.Id).Append(s.Name).Append(s.OwnerId).Append(HasPost(s)).Append(',');
        foreach (var t in Sim.State.Traders.Values) _sb.Append(t.Id).Append(',');
        foreach (var n in Sim.State.NativeTribes) _sb.Append(n.Id).Append(n.Status).Append(n.IslandId).Append(n.FindRelation(Player)?.Discovered).Append(',');
        var key = _sb.ToString();
        if (key == _harbourKey) return;
        _harbourKey = key;
        _harbours.Clear();
        bool OnIsland(string islandId) => !cart || island is null || islandId == island;
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId != Player || !OnIsland(s.IslandId)) continue;
            _harbours.AddItem(cart ? $"{s.Name} (warehouse)" : $"{s.Name} (Trading Post)");
            _harbours.SetItemMetadata(_harbours.ItemCount - 1, s.Id);
        }
        if (!cart)
            foreach (var t in Sim.State.Traders.Values)
            {
                _harbours.AddItem($"{GameText.HarbourName(Sim, t.Id)} (trader)");
                _harbours.SetItemMetadata(_harbours.ItemCount - 1, t.Id);
            }
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId == Player || !HasPost(s) || !Sim.State.Players.TryGetValue(s.OwnerId, out var p) || !OnIsland(s.IslandId)) continue;
            _harbours.AddItem($"{s.Name} ({p.Name}, trade menu)");
            _harbours.SetItemMetadata(_harbours.ItemCount - 1, s.Id);
        }
        // DD-083: discovered villages; ships only reach a coastal chief hut.
        foreach (var n in Sim.State.NativeTribes)
        {
            if (n.Status == NativeTribeStatus.Destroyed || n.FindRelation(Player)?.Discovered != true || (!cart && !n.Coastal) || !OnIsland(n.IslandId)) continue;
            _harbours.AddItem($"{n.Name} (native village, barter)");
            _harbours.SetItemMetadata(_harbours.ItemCount - 1, n.Id);
        }
        if (_harbours.ItemCount == 0)
        {
            _harbours.AddItem("(found a settlement first)");
            _harbours.SetItemMetadata(0, 0);
        }
        _harbours.Select(0);
    }

    private bool HasPost(SettlementState s) => Sim.State.Buildings.ContainsKey(s.TradingPostBuildingId);

    private void RefreshShips(TradeRouteState? route)
    {
        var cart = Draft?.Vehicle == TradeVehicle.MarketCart;
        _vehicleHeading.Text = cart ? "Market carts" : "Ships";
        _assign.Text = cart ? "Assign selected cart" : "Assign selected ships";
        _assign.TooltipText = cart ? "Put the currently selected market cart on this route" : "Put the currently selected ships on this route";
        if (cart)
        {
            RefreshCarts(route);
            return;
        }
        var key = route is null ? "" : string.Join(",", route.ShipIds.Select(id => Sim.State.Ships.TryGetValue(id, out var s) ? $"{id}{s.RouteSuspendedByManualOrder}{s.RouteStopIndex}" : "x"));
        if (key == _shipsKey) return;
        _shipsKey = key;
        ClearChildren(_shipsBox);
        if (route is null || route.ShipIds.Count == 0)
        {
            _shipsBox.AddChild(Small(route is null ? "Save the route, then assign ships." : "No ships assigned.", Palette.UiTextDim));
            return;
        }
        foreach (var id in route.ShipIds)
        {
            if (!Sim.State.Ships.TryGetValue(id, out var ship)) continue;
            var row = new HBoxContainer();
            var text = $"{ship.Name}  stop {ship.RouteStopIndex + 1}";
            if (ship.RouteSuspendedByManualOrder) text += "  (suspended)";
            var label = Small(text);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            var shipId = id;
            row.AddChild(SmallButton("Select", () => Selection.SelectShip(shipId)));
            row.AddChild(SmallButton("Unassign", () => Actions.UnassignShip(shipId)));
            _shipsBox.AddChild(row);
        }
    }

    /// <summary>DD-083: the market carts driving a cart route.</summary>
    private void RefreshCarts(TradeRouteState? route)
    {
        var key = "c" + (route is null ? "" : string.Join(",", route.CartIds.Select(id => Sim.State.MarketCarts.TryGetValue(id, out var c) ? $"{id}{c.Name}{c.RouteSuspendedByManualOrder}{c.RouteStopIndex}" : "x")));
        if (key == _shipsKey) return;
        _shipsKey = key;
        ClearChildren(_shipsBox);
        if (route is null || route.CartIds.Count == 0)
        {
            _shipsBox.AddChild(Small(route is null ? "Save the route, then assign market carts." : "No market carts assigned.", Palette.UiTextDim));
            return;
        }
        foreach (var id in route.CartIds)
        {
            if (!Sim.State.MarketCarts.TryGetValue(id, out var cart)) continue;
            var row = new HBoxContainer();
            var text = $"{(cart.Name.Length > 0 ? cart.Name : "Market cart")}  stop {cart.RouteStopIndex + 1}";
            if (cart.RouteSuspendedByManualOrder) text += "  (suspended)";
            var label = Small(text);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            var cartId = id;
            row.AddChild(SmallButton("Select", () => Selection.SelectMarketCart(cartId)));
            row.AddChild(SmallButton("Unassign", () => Actions.UnassignMarketCart(cartId)));
            _shipsBox.AddChild(row);
        }
    }

    // ---------------------------------------------------------------- draft -> controls

    private void LoadDraftIntoUi()
    {
        _editor.Visible = Draft is not null;
        _empty.Visible = Draft is null;
        _shipsKey = "-";
        if (Draft is null) return;
        if (_name.Text != Draft.Name) _name.Text = Draft.Name;
        RebuildStops();
        Refresh();
    }

    private void RebuildStops()
    {
        ClearChildren(_stops);
        if (Draft is null) return;
        if (Draft.Stops.Count == 0) _stops.AddChild(Small("No stops yet: add at least two harbours below.", Palette.UiTextDim));
        for (var i = 0; i < Draft.Stops.Count; i++) _stops.AddChild(StopBox(i, Draft.Stops[i]));
    }

    private Control StopBox(int index, RouteDraft.Stop stop)
    {
        var panel = new PanelContainer();
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 3);
        panel.AddChild(col);
        var head = new HBoxContainer();
        var suffix = stop.Kind switch
        {
            RouteStopKind.Trader => " (trader)", RouteStopKind.ForeignSettlement => " (foreign)", RouteStopKind.NativeVillage => " (native village)", _ => "",
        };
        var title = Heading($"{index + 1}. {GameText.HarbourName(Sim, stop.TargetId)}{suffix}");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (stop.Kind == RouteStopKind.ForeignSettlement) title.TooltipText = OffersText(stop.TargetId);
        head.AddChild(title);
        head.AddChild(SmallButton("Up", () => MoveStop(index, -1), "Move this stop up"));
        head.AddChild(SmallButton("Down", () => MoveStop(index, 1), "Move this stop down"));
        head.AddChild(SmallButton("Remove", () => RemoveStop(index), "Remove this stop"));
        col.AddChild(head);

        if (stop.Instructions.Count > 0)
        {
            var grid = new GridContainer { Columns = 6 };
            grid.AddThemeConstantOverride("h_separation", 4);
            foreach (var h in new[] { "Good", "Action", "Amount", "Keep min", "Fill max", "" }) grid.AddChild(Small(h, Palette.UiTextDim));
            for (var j = 0; j < stop.Instructions.Count; j++) AddInstructionRow(grid, index, j, stop);
            col.AddChild(grid);
        }
        var goods = Goods(stop);
        var addRow = new HBoxContainer();
        addRow.AddThemeConstantOverride("separation", 4);
        if (stop.Kind == RouteStopKind.ForeignSettlement)
        {
            var offers = Sim.State.Settlements.TryGetValue(stop.TargetId, out var fs) ? fs.TradeOffers : [];
            var sells = offers.FirstOrDefault(o => o.Mode == TradeOfferMode.Sell)?.Resource;
            var buys = offers.FirstOrDefault(o => o.Mode == TradeOfferMode.Buy)?.Resource;
            addRow.AddChild(SmallButton("+ Buy", () => AddInstruction(index, sells ?? goods.FirstOrDefault() ?? "wood", CargoAction.Load),
                "Buy a good from this settlement's sell offers"));
            addRow.AddChild(SmallButton("+ Sell", () => AddInstruction(index, buys ?? goods.FirstOrDefault() ?? "wood", CargoAction.Unload),
                "Sell a good into this settlement's buy offers"));
            var hint = Small(OffersText(stop.TargetId), Palette.UiTextDim);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.AddChild(hint);
        }
        else if (stop.Kind == RouteStopKind.NativeVillage && Sim.State.FindNativeTribe(stop.TargetId) is { } tribe)
        {
            var accepted = Sim.Content.Natives.Trade.AcceptedGoods;
            addRow.AddChild(SmallButton("+ Deliver", () => AddInstruction(index, accepted.FirstOrDefault() ?? "cloth", CargoAction.Unload),
                "Deliver cloth or alcohol for barter credit"));
            addRow.AddChild(SmallButton("+ Pick up", () => AddInstruction(index, tribe.OfferResource, CargoAction.Load),
                $"Pick up {NativeView.GoodName(Sim, tribe.OfferResource)} from your barter credit"));
            var hint = Small($"Takes {string.Join(" and ", accepted.Select(g => NativeView.GoodName(Sim, g)))} up to its demand; " +
                $"gives {NativeView.GoodName(Sim, tribe.OfferResource)} from your credit and its stock.", Palette.UiTextDim);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.AddChild(hint);
        }
        else
        {
            addRow.AddChild(SmallButton("+ Load", () => AddInstruction(index, goods.FirstOrDefault() ?? "wood", CargoAction.Load), "Load a good at this stop"));
            addRow.AddChild(SmallButton("+ Unload", () => AddInstruction(index, goods.FirstOrDefault() ?? "wood", CargoAction.Unload), "Unload a good at this stop"));
        }
        col.AddChild(addRow);
        return panel;
    }

    /// <summary>The current trade menu of a foreign settlement, for the stop hint.</summary>
    private string OffersText(int settlementId)
    {
        if (!Sim.State.Settlements.TryGetValue(settlementId, out var s) || s.TradeOffers.Count == 0)
            return "No offers right now: the ship skips its instructions here until the owner lists the goods.";
        return "Offers: " + string.Join(", ", s.TradeOffers.Select(o =>
            $"{(o.Mode == TradeOfferMode.Sell ? "sells" : "buys")} {GameText.ResourceName(Sim, o.Resource)} for {o.Price}"));
    }

    /// <summary>Goods selectable at a stop (trader: only the goods it trades; foreign settlement: goods with a price;
    /// native village: the accepted goods to deliver, the tribe's good to pick up).</summary>
    private List<string> Goods(RouteDraft.Stop stop, CargoAction? action = null)
    {
        if (stop.Kind == RouteStopKind.NativeVillage)
        {
            var offer = Sim.State.FindNativeTribe(stop.TargetId)?.OfferResource;
            var accepted = Sim.Content.Natives.Trade.AcceptedGoods;
            return action switch
            {
                CargoAction.Load => offer is null ? [] : [offer],
                CargoAction.Unload => accepted.ToList(),
                _ => accepted.Concat(offer is null ? [] : [offer]).ToList(),
            };
        }
        if (stop.Kind == RouteStopKind.Trader && Sim.State.Traders.TryGetValue(stop.TargetId, out var t) && Sim.Content.FindTrader(t.DefId) is { } def)
            return def.Goods.Select(g => g.Resource).ToList();
        if (stop.Kind == RouteStopKind.ForeignSettlement)
            return Sim.Content.Goods.Where(g => Simulation.Systems.TradeOfferRules.TryPriceRange(Sim.Content, g.Id, out _, out _)).Select(g => g.Id).ToList();
        return Sim.Content.Goods.Select(g => g.Id).ToList();
    }

    private void AddInstructionRow(GridContainer grid, int stopIndex, int index, RouteDraft.Stop stop)
    {
        var ins = stop.Instructions[index];
        var native = stop.Kind == RouteStopKind.NativeVillage;
        var goods = Goods(stop, native ? ins.Action : null);
        var good = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(110, 0) };
        good.AddThemeFontSizeOverride("font_size", 13);
        foreach (var g in goods) good.AddItem(GameText.ResourceName(Sim, g));
        good.Select(Math.Max(0, goods.IndexOf(ins.Resource)));
        good.ItemSelected += i => { ins.Resource = goods[(int)i]; Draft!.Dirty = true; };
        grid.AddChild(good);

        var action = new OptionButton { FocusMode = FocusModeEnum.None };
        action.AddThemeFontSizeOverride("font_size", 13);
        var foreign = stop.Kind == RouteStopKind.ForeignSettlement;
        action.AddItem(foreign ? "Buy" : native ? "Pick up" : "Load");
        action.AddItem(foreign ? "Sell" : native ? "Deliver" : "Unload");
        if (foreign) action.TooltipText = "Buy: from the settlement's sell offer. Sell: into its buy offer. Amounts stop at the offer limits.";
        if (native) action.TooltipText = "Pick up: the tribe's good from your barter credit. Deliver: cloth or alcohol up to the village's demand.";
        action.Select(ins.Action == CargoAction.Load ? 0 : 1);
        grid.AddChild(action);

        var amount = Spin(ins.Amount, "0 = fill the hold (load) / everything (unload)", v => ins.Amount = v);
        var min = Spin(ins.MinSourceStock, "Loading never takes the island stock below this", v => ins.MinSourceStock = v);
        var max = Spin(ins.MaxDestinationStock, "Unloading never fills the island stock above this (0 = capacity)", v => ins.MaxDestinationStock = v);
        grid.AddChild(amount);
        grid.AddChild(min);
        grid.AddChild(max);
        void SyncEnabled()
        {
            min.Editable = ins.Action == CargoAction.Load;
            max.Editable = ins.Action == CargoAction.Unload;
            min.Modulate = min.Editable ? Colors.White : new Color(1, 1, 1, 0.4f);
            max.Modulate = max.Editable ? Colors.White : new Color(1, 1, 1, 0.4f);
        }
        SyncEnabled();
        action.ItemSelected += i =>
        {
            ins.Action = i == 0 ? CargoAction.Load : CargoAction.Unload;
            Draft!.Dirty = true;
            if (native)
            {
                // The good list depends on the direction at a village: switch to a valid good and rebuild.
                var valid = Goods(stop, ins.Action);
                if (!valid.Contains(ins.Resource) && valid.Count > 0) ins.Resource = valid[0];
                RebuildStops();
                return;
            }
            SyncEnabled();
        };
        grid.AddChild(SmallButton("x", () => { Draft?.RemoveInstruction(stopIndex, index); RebuildStops(); }, "Remove this instruction"));
    }

    private SpinBox Spin(int value, string tooltip, Action<int> set)
    {
        var s = new SpinBox { MinValue = 0, MaxValue = 999, Step = 1, Value = value, TooltipText = tooltip, CustomMinimumSize = new Vector2(78, 0), SelectAllOnFocus = true, UpdateOnTextChanged = true };
        s.GetLineEdit().AddThemeFontSizeOverride("font_size", 13);
        s.ValueChanged += v => { set((int)v); if (Draft is not null) Draft.Dirty = true; };
        return s;
    }
}

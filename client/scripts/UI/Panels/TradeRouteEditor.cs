using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Trade route editor (F02), docked left 600 wide so the map stays live. Route selector, New route and
/// the state pill on top, then one card per stop (number, name, kind, move up / down / remove, instruction rows with
/// good, Load / Unload, amount and keep / limit rule, inline warnings), Add stop (list or click a post on the map),
/// ships on the route with Assign selected ships. Edits change a <see cref="RouteDraft"/> only: Save route submits
/// Create/UpdateTradeRouteCommand, Revert discards, closing with unsaved changes asks once. Stops show on the map as
/// numbered brass markers with dashed legs (<see cref="RouteOverlay"/>). The public methods are the same ones the
/// buttons use (smoke test).</summary>
public sealed partial class TradeRouteEditor : UiWindow
{
    private readonly record struct StopTarget(RouteStopKind Kind, int Id, string Name, string Note, string Group);

    private KitButton _selector = null!, _newRoute = null!, _save = null!, _revert = null!, _assign = null!;
    private KitLabel _selectorName = null!, _selectorNote = null!, _dirty = null!, _empty = null!, _shipsHeading = null!;
    private Pill _state = null!;
    private LineEdit _nameEdit = null!;
    private VBoxContainer _editor = null!, _stops = null!, _routeWarnings = null!, _shipRows = null!;
    private KitButton _addStop = null!;
    private readonly List<VBoxContainer> _stopWarnings = new();
    private readonly StringBuilder _sb = new(256);
    private string _loadedSig = "", _shipsKey = "", _warnKey = "";
    private int _awaitNewAbove = -1;
    /// <summary>The saved new route is still shown, so select it once the sim has created it.</summary>
    private bool _showCreated;
    /// <summary>Ships that join the new draft when it is saved (DD-114), and those of the save under way.</summary>
    private readonly List<int> _forShips = new();
    private List<int> _awaitShips = new();
    private bool _confirmOpen;
    private PopupHandle? _popup;
    private RouteOverlay? _overlay;

    /// <summary>The route being edited (null = none picked).</summary>
    public RouteDraft? Draft { get; private set; }

    public event Action<string>? Message;

    protected override string WindowTitle => "Trade routes";
    protected override string? Hotkey => "L";
    protected override Rect2 Layout(Vector2 canvas) => new(16, 64, 600, Math.Max(320, canvas.Y - 64 - 16));

    protected override void Build()
    {
        if (Frame.Tabs.GetParent().GetChild(0) is Label title) title.AddThemeFontSizeOverride("font_size", 22);
        Frame.Body.AddThemeConstantOverride("margin_left", 20);
        Frame.Body.AddThemeConstantOverride("margin_right", 20);
        Frame.Body.AddThemeConstantOverride("margin_top", 14);
        Frame.Body.AddThemeConstantOverride("margin_bottom", 8);
        var col = Ui.VBox(16);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        Frame.SetContent(col);

        var top = Ui.HBox(10);
        _selector = new KitButton("", ButtonKind.Secondary) { ThemeTypeVariation = UiTheme.SelectButton, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _selector.CustomMinimumSize = new Vector2(0, 40);
        _selector.Pressed += OpenRouteList;
        _selector.Tip = new TooltipSpec("Your routes", "Pick the route to edit. The map shows its stops.");
        var sel = Ui.HBox(10);
        sel.MouseFilter = MouseFilterEnum.Ignore;
        sel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        sel.OffsetLeft = 12;
        sel.OffsetRight = -12;
        var routesIcon = Ui.Icon("routes", 18, UiTokens.Text2);
        routesIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        sel.AddChild(routesIcon);
        _selectorName = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
        _selectorName.AddThemeFontOverride("font", UiFonts.Bold);
        _selectorName.MouseFilter = MouseFilterEnum.Ignore;
        sel.AddChild(_selectorName);
        _selectorNote = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        sel.AddChild(_selectorNote);
        var chevron = Ui.Icon("chevronDown", 18, UiTokens.Text2);
        chevron.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        sel.AddChild(chevron);
        _selector.AddChild(sel);
        _nameEdit = Ui.Input("", "Route name", RouteDraft.MaxNameLength);
        _nameEdit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _nameEdit.Visible = false;
        _nameEdit.TextSubmitted += _ => FinishRename(true);
        _nameEdit.FocusExited += () => FinishRename(true);
        _nameEdit.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
            _nameEdit.AcceptEvent();
            FinishRename(false);
        };
        top.AddChild(_selector);
        top.AddChild(_nameEdit);
        _newRoute = Ui.Secondary("New route", () => NewRoute());
        _newRoute.CustomMinimumSize = new Vector2(110, 40);
        _newRoute.AddThemeFontSizeOverride("font_size", 14);
        _newRoute.Tip = new TooltipSpec("New route", "Starts an empty ship route. Add stops from the list or click Trading Posts on the map.");
        top.AddChild(_newRoute);
        _state = new Pill("New", Tone.Neutral);
        top.AddChild(_state);
        var more = Ui.IconBtn("more", "More route actions", null, null, bare: true, iconSize: 18);
        more.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        more.Pressed += () => OpenMoreMenu(more);
        top.AddChild(more);
        col.AddChild(top);

        var scroll = _scroll = new ScrollRegion(10);
        col.AddChild(scroll);
        _empty = Ui.Paragraph("Pick a route above or start a new one. A route is a loop of stops: ships sail it on their own, " +
            "load at one Trading Post and unload at the next.", TextStyle.Body, UiTokens.Text2);
        scroll.Content.AddChild(_empty);
        _editor = Ui.VBox(10);
        scroll.Content.AddChild(_editor);
        _routeWarnings = Ui.VBox(6);
        _editor.AddChild(_routeWarnings);
        _stops = Ui.VBox(10);
        _editor.AddChild(_stops);
        _addStop = Ui.Ghost("Add stop", () => OpenAddStop(_addStop), icon: "plus");
        _addStop.CustomMinimumSize = new Vector2(0, 40);
        _addStop.AddThemeFontSizeOverride("font_size", 14);
        _addStop.Tip = new TooltipSpec("Add stop", "Pick a Trading Post, the Free Trader or a native village.", "Or click a Trading Post on the map while this editor is open.");
        _editor.AddChild(_addStop);
        _editor.AddChild(Ui.Gap(0, 4));
        _shipsHeading = Ui.Overline("Ships on this route", small: true);
        _editor.AddChild(_shipsHeading);
        _shipRows = Ui.VBox(6);
        _editor.AddChild(_shipRows);
        _assign = Ui.Btn("Assign selected ships", ButtonKind.Secondary, () => AssignSelectedShips(), size: ButtonSize.Compact, icon: "plus");
        _assign.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _editor.AddChild(_assign);

        _dirty = Ui.Text("", TextStyle.SmallStrong, UiTokens.Warning);
        _dirty.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Frame.AddFooterLeft(_dirty);
        _revert = Ui.Ghost("Revert", Revert);
        _revert.CustomMinimumSize = new Vector2(110, _revert.CustomMinimumSize.Y);
        _revert.Tip = new TooltipSpec("Revert", "Throws away the changes since the last save.");
        _save = Ui.Primary("Save route", () => Save(), key: null);
        _save.CustomMinimumSize = new Vector2(160, _save.CustomMinimumSize.Y);
        Frame.AddFooterRight(_revert);
        Frame.AddFooterRight(_save);
        PrimaryButton = _save;

        Closed += OnClosed;
        Callable.From(AttachOverlay).CallDeferred();
        LoadDraftIntoUi();
    }

    private void AttachOverlay()
    {
        if (_overlay is not null || GetParent() is not Control parent) return;
        _overlay = new RouteOverlay(this);
        parent.AddChild(_overlay);
        parent.MoveChild(_overlay, 0);
    }

    // ---------------------------------------------------------------- operations (buttons, map clicks, smoke test)

    /// <summary>Opens the editor on a route.</summary>
    public void OpenRoute(int routeId)
    {
        Open();
        SelectRoute(routeId);
    }

    /// <summary>Opens the editor to give <paramref name="shipId"/> a route: its route, else the first route, else a new
    /// draft it joins on save. The ship is selected, so Assign puts it on the shown route.</summary>
    public void OpenForShip(int shipId)
    {
        Open();
        if (Sim.State.Ships.TryGetValue(shipId, out var ship) && ship.TradeRouteId != 0) SelectRoute(ship.TradeRouteId);
        else if (Sim.State.TradeRoutes.Values.FirstOrDefault(r => r.OwnerId == Player && r.Vehicle == TradeVehicle.Ship) is { } first) SelectRoute(first.Id);
        else NewRouteForShips([shipId]);
        _shipsKey = "-";
        Refresh();
    }

    /// <summary>Opens the editor with an empty route. The ships are assigned as soon as it is saved (DD-114). Asks
    /// first when another route has unsaved changes.</summary>
    public void NewRouteForShips(IReadOnlyList<int> shipIds)
    {
        Open();
        ConfirmSwitch(() =>
        {
            NewRoute();
            _forShips.AddRange(shipIds);
            Refresh();
        });
    }

    public void NewRoute(TradeVehicle vehicle = TradeVehicle.Ship)
    {
        var n = Sim.State.TradeRoutes.Values.Count(r => r.OwnerId == Player) + 1;
        Draft = new RouteDraft { Name = vehicle == TradeVehicle.MarketCart ? $"Cart route {n}" : $"Route {n}", Vehicle = vehicle, Dirty = true };
        _loadedSig = "";
        _showCreated = false;
        _forShips.Clear();
        LoadDraftIntoUi();
    }

    public void SelectRoute(int routeId)
    {
        if (!Sim.State.TradeRoutes.TryGetValue(routeId, out var route) || route.OwnerId != Player) return;
        Draft = RouteDraft.From(route);
        _loadedSig = Signature(route);
        _showCreated = false;
        _forShips.Clear();
        LoadDraftIntoUi();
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
            Toast($"A route needs at least {RouteDraft.MinStops} stops.");
            return false;
        }
        var isNew = Draft.RouteId == 0;
        var maxId = Sim.State.TradeRoutes.Count == 0 ? 0 : Sim.State.TradeRoutes.Keys.Max();
        if (!Actions.SaveRoute(Draft)) return false;
        Draft.Dirty = false;
        if (isNew)
        {
            _awaitNewAbove = maxId;
            _awaitShips = _forShips.ToList();
            _showCreated = true;
        }
        else _loadedSig = ""; // reload once the update is applied
        Refresh();
        return true;
    }

    public void Revert()
    {
        if (Draft is null) return;
        if (Draft.RouteId != 0) SelectRoute(Draft.RouteId);
        else
        {
            Draft = null;
            _forShips.Clear();
            LoadDraftIntoUi();
        }
    }

    public void DeleteSelected()
    {
        if (Draft is null) return;
        if (Draft.RouteId != 0 && !Actions.DeleteRoute(Draft.RouteId)) return;
        Draft = null;
        _forShips.Clear();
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
            Toast(Draft?.Vehicle == TradeVehicle.MarketCart ? "Save the route first, then assign market carts." : "Save the route first, then assign ships.");
            return 0;
        }
        if (Draft.Vehicle == TradeVehicle.MarketCart)
        {
            if (!Sim.State.MarketCarts.TryGetValue(Selection.MarketCartId, out var cart) || cart.OwnerId != Player)
            {
                Toast("Select one of your market carts first.");
                return 0;
            }
            return Actions.AssignMarketCart(Draft.RouteId, cart.Id) ? 1 : 0;
        }
        var own = SelectedOwnShips();
        if (own.Count == 0)
        {
            Toast("Select one or more of your ships first.");
            return 0;
        }
        _shipsKey = "-";
        return Actions.AssignShips(Draft.RouteId, own);
    }

    /// <summary>SelectionTool hook: a click on a Trading Post, the trader pier or a native chief hut adds it as the
    /// next stop while the editor shows a route. Returns false when the click should select as usual.</summary>
    public bool PickStop(int harbourId, int buildingId)
    {
        if (!Visible || Draft is null) return false;
        var targets = Candidates();
        StopTarget? hit = null;
        foreach (var t in targets)
        {
            var native = t.Kind == RouteStopKind.NativeVillage && Sim.State.FindNativeTribe(t.Id) is { } tribe && tribe.ChiefHutBuildingId == buildingId && buildingId != 0;
            if ((harbourId != 0 && t.Kind != RouteStopKind.NativeVillage && t.Id == harbourId) || native) { hit = t; break; }
        }
        if (hit is not { } target) return false;
        if (Draft.Stops.Count >= RouteDraft.MaxStops)
        {
            Toast($"A route has at most {RouteDraft.MaxStops} stops.");
            return true;
        }
        if (Draft.Stops.Count > 0 && Draft.Stops[^1].TargetId == target.Id)
        {
            Toast($"{target.Name} is already the last stop.");
            return true;
        }
        AddStop(target.Kind, target.Id);
        return true;
    }

    private void Toast(string text) => Message?.Invoke(text);

    private List<int> SelectedOwnShips() => OwnShips(Selection.Ships);

    private List<int> OwnShips(IEnumerable<int> ids) =>
        ids.Where(id => Sim.State.Ships.TryGetValue(id, out var s) && s.OwnerId == Player).ToList();

    // ---------------------------------------------------------------- close, rename, menus

    private void OnClosed()
    {
        _popup?.Close();
        if (Draft is not { Dirty: true } draft || _confirmOpen || draft.Stops.Count == 0) return;
        _confirmOpen = true;
        var dialog = new ModalDialog("Unsaved changes", 520);
        dialog.Body.AddChild(Ui.Paragraph($"{(draft.Name.Length > 0 ? draft.Name : "This route")} has changes that are not saved. " +
            "Ships keep sailing the last saved version.", TextStyle.Body, UiTokens.Text2));
        var canSave = draft.Stops.Count >= RouteDraft.MinStops;
        dialog.SetPrimary("Save route", () => { dialog.Close(); Save(); },
            canSave ? null : $"A route needs at least {RouteDraft.MinStops} stops.");
        dialog.AddSecondary("Discard changes", () => { dialog.Close(); Revert(); });
        dialog.SetCancel("Keep editing", Open);
        dialog.Closed += () => _confirmOpen = false;
        dialog.Open();
    }

    private void StartRename()
    {
        if (Draft is null) return;
        _nameEdit.Text = Draft.Name;
        _nameEdit.Visible = true;
        _selector.Visible = false;
        _nameEdit.GrabFocus();
        _nameEdit.SelectAll();
    }

    private void FinishRename(bool apply)
    {
        if (!_nameEdit.Visible) return;
        _nameEdit.Visible = false;
        _selector.Visible = true;
        if (!apply || Draft is null) return;
        var name = _nameEdit.Text.Trim();
        if (name.Length == 0 || name == Draft.Name) return;
        Draft.Name = name;
        Draft.Dirty = true;
        Refresh();
    }

    private void OpenPopup(Control anchor, Control content, bool matchWidth = true, Dictionary<string, Control>? rows = null, ScrollContainer? scroll = null)
    {
        _popup?.Close();
        (_popupRows, _popupScroll) = (rows, scroll);
        _popup = PopupLayer.Open(anchor, content, matchWidth);
    }

    private static PanelContainer PopupPanel(Control content)
    {
        var p = new PanelContainer { ThemeTypeVariation = UiTheme.PopupPanelKind };
        p.AddChild(content);
        return p;
    }

    private KitButton MenuRow(string text, string? note, Action onPressed, Control? lead = null, bool disabled = false, string? reason = null)
    {
        var b = new KitButton("") { ThemeTypeVariation = UiTheme.RowButton, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        b.CustomMinimumSize = new Vector2(0, UiTokens.DropdownItemHeight);
        var row = Ui.HBox(10);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 12;
        row.OffsetRight = -12;
        if (lead is not null)
        {
            lead.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            lead.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(lead);
        }
        var label = Ui.Text(text, TextStyle.Body, disabled ? UiTokens.Text3 : UiTokens.Text, ellipsis: true);
        label.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(label);
        if (!string.IsNullOrEmpty(note))
        {
            var n = Ui.Text(note, TextStyle.Small, UiTokens.Text3);
            n.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(n);
        }
        b.AddChild(row);
        var minWidth = UiFonts.Regular.GetStringSize(text, HorizontalAlignment.Left, -1, 15).X + (string.IsNullOrEmpty(note) ? 0 : UiFonts.Regular.GetStringSize(note, HorizontalAlignment.Left, -1, 13).X + 10) + (lead is null ? 0 : 30) + 34;
        b.CustomMinimumSize = new Vector2(Math.Min(520, minWidth), b.CustomMinimumSize.Y);
        if (disabled) b.DisabledReason = reason ?? "Not available";
        b.Pressed += () =>
        {
            _popup?.Close();
            onPressed();
        };
        return b;
    }

    private void OpenRouteList()
    {
        var list = new ScrollRegion(2);
        var rows = new Dictionary<string, Control>();
        var own = Sim.State.TradeRoutes.Values.Where(r => r.OwnerId == Player).ToList();
        foreach (var r in own)
        {
            var id = r.Id;
            var count = r.Vehicle == TradeVehicle.MarketCart ? r.CartIds.Count : r.ShipIds.Count;
            var unit = r.Vehicle == TradeVehicle.MarketCart ? (count == 1 ? "cart" : "carts") : (count == 1 ? "ship" : "ships");
            var note = $"{count} {unit}" + (r.Paused ? ", paused" : "");
            list.Content.AddChild(rows[RouteKey(id)] = MenuRow(r.Name, note, () => ConfirmSwitch(() => SelectRoute(id)), Ui.Icon("routes", 16, UiTokens.Text2)));
        }
        if (own.Count == 0) list.Content.AddChild(Ui.Pad(Ui.Text("No routes yet. Press New route.", TextStyle.Small, UiTokens.Text3), 12, 8, 12, 8));
        list.CustomMinimumSize = new Vector2(0, Math.Min(Math.Max(1, own.Count), UiTokens.DropdownMaxItems) * (UiTokens.DropdownItemHeight + 2) + 4);
        OpenPopup(_selector, PopupPanel(list), rows: rows, scroll: list);
    }

    /// <summary>Switching routes with unsaved edits asks first.</summary>
    private void ConfirmSwitch(Action proceed)
    {
        if (Draft is not { Dirty: true } draft || draft.Stops.Count == 0)
        {
            proceed();
            return;
        }
        var dialog = new ModalDialog("Unsaved changes", 520);
        dialog.Body.AddChild(Ui.Paragraph($"{draft.Name} has changes that are not saved.", TextStyle.Body, UiTokens.Text2));
        dialog.SetPrimary("Save route", () => { dialog.Close(); if (Save()) proceed(); },
            draft.Stops.Count >= RouteDraft.MinStops ? null : $"A route needs at least {RouteDraft.MinStops} stops.");
        dialog.AddSecondary("Discard changes", () => { dialog.Close(); proceed(); });
        dialog.SetCancel("Keep editing");
        dialog.Open();
    }

    private void OpenMoreMenu(Control anchor)
    {
        var col = Ui.VBox(2);
        var route = Draft is not null && Sim.State.TradeRoutes.TryGetValue(Draft.RouteId, out var r) ? r : null;
        col.AddChild(MenuRow("Rename route", null, StartRename, Ui.Icon("routes", 16, UiTokens.Text2), Draft is null, "Pick a route first."));
        col.AddChild(MenuRow(route is { Paused: true } ? "Resume route" : "Pause route", null, TogglePause,
            Ui.Icon(route is { Paused: true } ? "play" : "pause", 16, UiTokens.Text2), route is null, "Save the route first."));
        col.AddChild(MenuRow("New market cart route", null, () => ConfirmSwitch(() => NewRoute(TradeVehicle.MarketCart)), Ui.Icon("plus", 16, UiTokens.Text2)));
        col.AddChild(MenuRow("Delete route", null, ConfirmDelete, Ui.Icon("demolish", 16, UiTokens.DangerText), Draft is null, "Pick a route first."));
        OpenPopup(anchor, PopupPanel(col), false);
    }

    private void ConfirmDelete()
    {
        if (Draft is null) return;
        if (Draft.RouteId == 0)
        {
            DeleteSelected();
            return;
        }
        var name = Draft.Name;
        var ships = Sim.State.TradeRoutes.TryGetValue(Draft.RouteId, out var r) ? r.ShipIds.Count + r.CartIds.Count : 0;
        var dialog = new ModalDialog($"Delete {name}?", 520);
        dialog.Body.AddChild(Ui.Paragraph(ships == 0 ? "The route and its stops are removed." :
            $"The route and its stops are removed. {ships} {(ships == 1 ? "ship stops" : "ships stop")} where they are and keep their cargo.", TextStyle.Body, UiTokens.Text2));
        var del = dialog.SetPrimary("Delete route", () => { dialog.Close(); DeleteSelected(); });
        del.Kind = ButtonKind.Danger;
        dialog.SetCancel("Keep route");
        dialog.Open();
    }

    private void OpenAddStop(Control anchor)
    {
        if (Draft is null) return;
        var list = new ScrollRegion(2);
        var rows = new Dictionary<string, Control>();
        string? group = null;
        var targets = Candidates();
        foreach (var t in targets)
        {
            if (t.Group != group)
            {
                group = t.Group;
                list.Content.AddChild(Ui.Pad(Ui.Overline(group, small: true), 12, 8, 12, 2));
            }
            var target = t;
            list.Content.AddChild(rows[StopKey(t.Kind, t.Id)] = MenuRow(t.Name, t.Note, () => AddStop(target.Kind, target.Id), null,
                Draft.Stops.Count >= RouteDraft.MaxStops, $"A route has at most {RouteDraft.MaxStops} stops."));
        }
        if (targets.Count == 0) list.Content.AddChild(Ui.Pad(Ui.Text("Found a settlement with a Trading Post first.", TextStyle.Small, UiTokens.Text3), 12, 8, 12, 8));
        list.Content.AddChild(Ui.Pad(Ui.Text("Or click a Trading Post on the map.", TextStyle.Small, UiTokens.Text3), 12, 8, 12, 6));
        list.CustomMinimumSize = new Vector2(0, Math.Min(list.Content.GetCombinedMinimumSize().Y, UiTokens.DropdownMaxItems * (UiTokens.DropdownItemHeight + 2) + 40));
        OpenPopup(anchor, PopupPanel(list), rows: rows, scroll: list);
    }

    /// <summary>Stops the draft can use: own posts (or warehouses on the cart island), the Free Trader, foreign posts
    /// and discovered native villages (ships only reach coastal ones).</summary>
    private List<StopTarget> Candidates()
    {
        var result = new List<StopTarget>();
        if (Draft is null) return result;
        var cart = Draft.Vehicle == TradeVehicle.MarketCart;
        var island = cart && Draft.Stops.Count > 0 ? MarketCartRouteRules.StopIsland(Sim, Draft.Stops[0].Kind, Draft.Stops[0].TargetId) : null;
        bool OnIsland(string islandId) => !cart || island is null || islandId == island;
        foreach (var s in Sim.State.Settlements.Values)
            if (s.OwnerId == Player && OnIsland(s.IslandId))
                result.Add(new StopTarget(RouteStopKind.Settlement, s.Id, s.Name, cart ? "warehouse" : "", cart ? "Your warehouses" : "Your Trading Posts"));
        if (!cart)
            foreach (var t in Sim.State.Traders.Values)
                result.Add(new StopTarget(RouteStopKind.Trader, t.Id, GameText.HarbourName(Sim, t.Id), "coins", "Free Trader"));
        foreach (var s in Sim.State.Settlements.Values)
        {
            if (s.OwnerId == Player || !HasPost(s) || !Sim.State.Players.TryGetValue(s.OwnerId, out var p) || !OnIsland(s.IslandId)) continue;
            result.Add(new StopTarget(RouteStopKind.ForeignSettlement, s.Id, s.Name, DiplomacyRules.CanTrade(Sim, Player, s.OwnerId) ? p.Name : $"{p.Name}, no agreement", "Foreign Trading Posts"));
        }
        foreach (var n in Sim.State.NativeTribes)
        {
            if (n.Status == NativeTribeStatus.Destroyed || n.FindRelation(Player)?.Discovered != true || (!cart && !n.Coastal) || !OnIsland(n.IslandId)) continue;
            result.Add(new StopTarget(RouteStopKind.NativeVillage, n.Id, n.Name, "barter", "Native villages"));
        }
        return result;
    }

    private bool HasPost(SettlementState s) => Sim.State.Buildings.ContainsKey(s.TradingPostBuildingId);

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

    // Closing the window with Save route hides it before the sim has created the route.
    public override void _Process(double delta)
    {
        base._Process(delta);
        if (!Visible && _awaitNewAbove >= 0 && Driver?.Sim is not null) AdoptCreatedRoute();
    }

    /// <summary>Once the sim has created the saved route: shows it (unless the player moved on to another one) and puts
    /// the waiting ships on it. True when the editor now shows it.</summary>
    private bool AdoptCreatedRoute()
    {
        if (_awaitNewAbove < 0) return false;
        var created = Sim.State.TradeRoutes.Values.FirstOrDefault(r => r.OwnerId == Player && r.Id > _awaitNewAbove);
        if (created is null) return false;
        _awaitNewAbove = -1;
        var ships = OwnShips(_awaitShips);
        _awaitShips.Clear();
        var show = _showCreated;
        if (show) SelectRoute(created.Id);
        if (ships.Count > 0) Actions.AssignShips(created.Id, ships);
        return show;
    }

    public override void Refresh()
    {
        if (AdoptCreatedRoute()) return;

        TradeRouteState? route = null;
        if (Draft is not null && Draft.RouteId != 0)
        {
            if (!Sim.State.TradeRoutes.TryGetValue(Draft.RouteId, out route))
            {
                Draft = null;
                LoadDraftIntoUi();
                return;
            }
            if (!Draft.Dirty && Signature(route) != _loadedSig)
            {
                SelectRoute(route.Id);
                return;
            }
        }

        var hasRoutes = Sim.State.TradeRoutes.Values.Any(r => r.OwnerId == Player);
        FleetWindow.SetText(_selectorName, Draft is null ? hasRoutes ? "Pick a route" : "No routes yet" : Draft.Name);
        var vehicles = route is null ? 0 : route.Vehicle == TradeVehicle.MarketCart ? route.CartIds.Count : route.ShipIds.Count;
        var cart = Draft?.Vehicle == TradeVehicle.MarketCart;
        FleetWindow.SetText(_selectorNote, Draft is null || route is null ? "" : $"{vehicles} {(cart ? vehicles == 1 ? "cart" : "carts" : vehicles == 1 ? "ship" : "ships")}");
        _selector.Disabled = !hasRoutes && Draft is null;

        _state.Visible = Draft is not null;
        if (route is not null)
        {
            var (text, tone, tip) = FleetWindow.RouteState(route);
            _state.Text = text;
            _state.Tone = tone;
            _state.Tip = tip;
        }
        else if (Draft is not null)
        {
            _state.Text = "New";
            _state.Tone = Tone.Neutral;
            _state.Tip = new TooltipSpec("New route", "Not saved yet. Add at least two stops and press Save route.");
        }

        FleetWindow.SetText(_dirty, Draft is not { Dirty: true } ? "" : Draft.RouteId == 0 ? "New route, not saved yet" : "Unsaved changes");
        _save.DisabledReason = Draft is null ? "Pick or start a route first."
            : Draft.Stops.Count < RouteDraft.MinStops ? $"A route needs at least {RouteDraft.MinStops} stops."
            : !Draft.Dirty ? "Nothing changed since the last save." : null;
        _revert.DisabledReason = Draft is { Dirty: true } ? null : "Nothing to revert.";
        if (Draft is null) return;
        RefreshWarnings(route);
        RefreshShips(route);
    }

    private void RefreshWarnings(TradeRouteState? route)
    {
        if (Draft is null) return;
        var perStop = new List<string>[Draft.Stops.Count];
        for (var i = 0; i < perStop.Length; i++) perStop[i] = new List<string>();
        var general = new List<string>();
        if (route is not null)
        {
            foreach (var w in route.Warnings)
                if (w != RouteWarning.NoShips) general.Add(GameText.Warning(w) + ".");
            for (var i = 0; i < route.Stops.Count && i < perStop.Length; i++)
            {
                if (Draft.Stops[i].TargetId != route.Stops[i].TargetId) continue;
                foreach (var w in route.Stops[i].Warnings) perStop[i].Add(GameText.Warning(w) + ".");
            }
        }
        AddPirateWarnings(Draft, perStop);
        _sb.Clear();
        foreach (var g in general) _sb.Append(g).Append('|');
        for (var i = 0; i < perStop.Length; i++) _sb.Append(i).Append(':').Append(string.Join(";", perStop[i])).Append('|');
        var key = _sb.ToString();
        if (key == _warnKey) return;
        _warnKey = key;
        ClearChildren(_routeWarnings);
        foreach (var g in general) _routeWarnings.AddChild(WarningLine(g));
        _routeWarnings.Visible = general.Count > 0;
        for (var i = 0; i < perStop.Length && i < _stopWarnings.Count; i++)
        {
            ClearChildren(_stopWarnings[i]);
            foreach (var w in perStop[i]) _stopWarnings[i].AddChild(WarningLine(w));
            _stopWarnings[i].Visible = perStop[i].Count > 0;
        }
    }

    private static Control WarningLine(string text)
    {
        var row = Ui.HBox(8);
        var icon = Ui.Icon("warning", 16, UiTokens.Warning);
        icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(icon);
        row.AddChild(Ui.Paragraph(text, TextStyle.Caption, UiTokens.Warning));
        return row;
    }

    /// <summary>DD-069: stops inside, or straight legs through, a known pirate revier (rumours are too vague). A leg
    /// warning shows at the stop it leads to.</summary>
    private void AddPirateWarnings(RouteDraft draft, List<string>[] perStop)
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
                perStop[i].Add($"This stop lies in the waters of {z.Name}.");
            var next = (i + 1) % docks.Count;
            if (docks.Count < 2 || docks[next] is not { } b || (docks.Count == 2 && i == 1)) continue;
            foreach (var z in PirateView.KnownZonesOnSegment(Sim, zones, a, b))
                perStop[next].Add($"Leg {i + 1} to {next + 1} crosses the waters of {z.Name}.");
        }
    }

    /// <summary>Legs (from stop index) that cross known pirate waters, for the map overlay.</summary>
    internal HashSet<int> PirateLegs()
    {
        var legs = new HashSet<int>();
        if (Draft is null || Draft.Vehicle == TradeVehicle.MarketCart || Draft.Stops.Count < 2) return legs;
        var zones = PirateView.Zones(Sim, Player);
        if (zones.Count == 0) return legs;
        for (var i = 0; i < Draft.Stops.Count; i++)
        {
            var next = (i + 1) % Draft.Stops.Count;
            if (Draft.Stops.Count == 2 && i == 1) break;
            if (!MaritimeRules.TryGetHarbour(Sim, Draft.Stops[i].TargetId, out var a) || !MaritimeRules.TryGetHarbour(Sim, Draft.Stops[next].TargetId, out var b)) continue;
            if (PirateView.KnownZonesOnSegment(Sim, zones, new Vector2((float)a.DockX, (float)a.DockY), new Vector2((float)b.DockX, (float)b.DockY)).Any()) legs.Add(i);
        }
        return legs;
    }

    /// <summary>World position and label of each draft stop for the map overlay (null = position unknown).</summary>
    internal List<(Vector3? World, string Name)> MapStops()
    {
        var list = new List<(Vector3?, string)>();
        if (Draft is null) return list;
        var cart = Draft.Vehicle == TradeVehicle.MarketCart;
        foreach (var stop in Draft.Stops)
        {
            Vector3? p = null;
            if (stop.Kind == RouteStopKind.NativeVillage)
            {
                if (Sim.State.FindNativeTribe(stop.TargetId) is { } tribe) p = BuildingCentre(tribe.ChiefHutBuildingId);
            }
            else if (cart && Sim.State.Settlements.TryGetValue(stop.TargetId, out var s)) p = BuildingCentre(s.TradingPostBuildingId);
            else if (MaritimeRules.TryGetHarbour(Sim, stop.TargetId, out var h)) p = new Vector3((float)h.DockX, 0, (float)h.DockY);
            list.Add((p, FleetText.StopName(Sim, stop.Kind, stop.TargetId)));
        }
        return list;
    }

    private Vector3? BuildingCentre(int buildingId)
    {
        if (!Sim.State.Buildings.TryGetValue(buildingId, out var b) || Sim.Content.FindBuilding(b.DefId) is not { } def) return null;
        var (x, y) = Footprint.Center(b.Origin, def.Footprint.Width, def.Footprint.Height, b.Rotation);
        return new Vector3((float)x, 0.4f, (float)y);
    }

    private void RefreshShips(TradeRouteState? route)
    {
        var cart = Draft?.Vehicle == TradeVehicle.MarketCart;
        FleetWindow.SetText(_shipsHeading, cart ? "Market carts on this route" : "Ships on this route");
        var selected = SelectedOwnShips();
        var cartSelected = Sim.State.MarketCarts.TryGetValue(Selection.MarketCartId, out var selCart) && selCart.OwnerId == Player;
        var newRoute = route is null;
        if (cart)
        {
            _assign.Text = "Assign selected cart";
            _assign.DisabledReason = newRoute ? "Save the route first." : !cartSelected ? "Select one of your market carts on the map first." : null;
        }
        else
        {
            var onRoute = route is null ? 0 : selected.Count(id => route.ShipIds.Contains(id));
            _assign.Text = selected.Count == 1 && Sim.State.Ships.TryGetValue(selected[0], out var one) ? $"Assign {one.Name}"
                : selected.Count > 1 ? $"Assign {selected.Count} selected ships" : "Assign selected ships";
            _assign.DisabledReason = newRoute ? "Save the route first." : selected.Count == 0 ? "Select ships on the map first."
                : onRoute == selected.Count ? "The selected ships already sail this route." : null;
        }

        var waiting = route is null ? OwnShips(_forShips) : [];
        _sb.Clear().Append(cart).Append(route?.Id).Append('|');
        foreach (var id in waiting) _sb.Append(id).Append(Sim.State.Ships[id].Name).Append(',');
        if (route is not null)
        {
            if (cart)
                foreach (var id in route.CartIds)
                    _sb.Append(id).Append(Sim.State.MarketCarts.TryGetValue(id, out var c) ? $"{c.Name}{c.RouteStopIndex}{c.RouteSuspendedByManualOrder}" : "x").Append(',');
            else
                foreach (var id in route.ShipIds)
                    _sb.Append(id).Append(Sim.State.Ships.TryGetValue(id, out var s) ? ShipLine(s, route) : "x").Append(',');
        }
        var key = _sb.ToString();
        if (key == _shipsKey) return;
        _shipsKey = key;
        ClearChildren(_shipRows);
        if (route is null)
        {
            _shipRows.AddChild(waiting.Count switch
            {
                0 => Ui.Text(cart ? "Save the route, then assign market carts." : "Save the route, then assign ships.", TextStyle.Small, UiTokens.Text3),
                1 => Ui.Text($"{Sim.State.Ships[waiting[0]].Name} joins this route when you save it.", TextStyle.Small, UiTokens.Text),
                _ => Ui.Text($"{waiting.Count} ships join this route when you save it.", TextStyle.Small, UiTokens.Text),
            });
            return;
        }
        var ids = cart ? route.CartIds : route.ShipIds;
        if (ids.Count == 0)
        {
            _shipRows.AddChild(Ui.Text(cart ? "No market cart drives this route yet. Select one and press Assign." : "No ship sails this route yet. Select ships on the map and press Assign.",
                TextStyle.Small, UiTokens.Text3));
            return;
        }
        foreach (var id in ids)
        {
            string name, line;
            if (cart)
            {
                if (!Sim.State.MarketCarts.TryGetValue(id, out var c)) continue;
                name = c.Name.Length > 0 ? c.Name : "Market cart";
                line = c.RouteSuspendedByManualOrder ? "Suspended by your order" : $"Heading for stop {c.RouteStopIndex + 1}";
            }
            else
            {
                if (!Sim.State.Ships.TryGetValue(id, out var s)) continue;
                name = s.Name;
                line = ShipLine(s, route);
            }
            _shipRows.AddChild(VehicleRow(id, name, line, cart));
        }
    }

    private string ShipLine(ShipState s, TradeRouteState route)
    {
        if (s.RouteSuspendedByManualOrder) return "Suspended by your order";
        var stop = s.RouteStopIndex + 1;
        return s.Activity switch
        {
            ShipActivity.Loading => $"At stop {stop}, loading",
            ShipActivity.Unloading => $"At stop {stop}, unloading",
            ShipActivity.Docked => $"At stop {stop}",
            ShipActivity.WaitingForDock => $"Waiting for a berth at stop {stop}",
            ShipActivity.Moving or ShipActivity.Docking => $"Sailing to stop {stop}",
            _ => route.Paused ? "Waiting, route paused" : "Waiting",
        };
    }

    private Control VehicleRow(int id, string name, string line, bool cart)
    {
        var row = new PanelContainer { CustomMinimumSize = new Vector2(0, 44), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        row.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 12, 0));
        row.TooltipText = cart ? "Click to select the market cart." : "Click to select the ship.";
        row.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            row.AcceptEvent();
            Core.SoundFx.ControlClick();
            if (cart) Selection.SelectMarketCart(id);
            else Selection.SelectShip(id);
        };
        var h = Ui.HBox(10);
        h.MouseFilter = MouseFilterEnum.Ignore;
        var icon = Ui.Icon(cart ? "cargo" : "fleet", 20, UiTokens.Text2);
        icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        h.AddChild(icon);
        var n = Ui.Text(name, TextStyle.BodyStrong, ellipsis: true);
        n.AddThemeFontSizeOverride("font_size", 14);
        n.CustomMinimumSize = new Vector2(128, 0);
        n.SizeFlagsHorizontal = SizeFlags.Fill;
        n.MouseFilter = MouseFilterEnum.Ignore;
        h.AddChild(n);
        var l = Ui.Text(line, TextStyle.Small, UiTokens.Text2, ellipsis: true);
        l.MouseFilter = MouseFilterEnum.Ignore;
        h.AddChild(l);
        var remove = Ui.Ghost("Remove", () =>
        {
            if (cart) Actions.UnassignMarketCart(id);
            else Actions.UnassignShip(id);
        }, size: ButtonSize.Compact);
        remove.AddThemeFontSizeOverride("font_size", 13);
        remove.Tip = new TooltipSpec("Remove from route", cart ? "The cart stops where it is." : "The ship stops where it is and keeps its cargo.");
        h.AddChild(remove);
        row.AddChild(h);
        return row;
    }

    // ---------------------------------------------------------------- draft -> controls

    private void LoadDraftIntoUi()
    {
        _editor.Visible = Draft is not null;
        _empty.Visible = Draft is null;
        _shipsKey = "-";
        _warnKey = "-";
        FinishRename(false);
        RebuildStops();
        Refresh();
    }

    private void RebuildStops()
    {
        ClearChildren(_stops);
        _stopWarnings.Clear();
        _addGood.Clear();
        _goodButtons.Clear();
        _actionButtons.Clear();
        _warnKey = "-";
        if (Draft is null) return;
        if (Draft.Stops.Count == 0)
            _stops.AddChild(Ui.Paragraph("No stops yet. Add at least two: press Add stop or click a Trading Post on the map.", TextStyle.Small, UiTokens.Text3));
        for (var i = 0; i < Draft.Stops.Count; i++) _stops.AddChild(StopCard(i, Draft.Stops[i]));
        _addStop.DisabledReason = Draft.Stops.Count >= RouteDraft.MaxStops ? $"A route has at most {RouteDraft.MaxStops} stops." : null;
    }

    private Control StopCard(int index, RouteDraft.Stop stop)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 14, 12));
        var col = Ui.VBox(10);
        card.AddChild(col);

        var head = Ui.HBox(12);
        head.AddChild(new NumberBadge(index + 1, 26));
        var names = Ui.VBox(0);
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var title = Ui.Text(FleetText.StopName(Sim, stop.Kind, stop.TargetId), TextStyle.BodyStrong, ellipsis: true);
        title.AddThemeFontOverride("font", UiFonts.Bold);
        names.AddChild(title);
        names.AddChild(Ui.Text(FleetText.StopKind(Sim, Player, stop.Kind, stop.TargetId), TextStyle.Caption, ellipsis: true));
        head.AddChild(names);
        var up = Ui.IconBtn("chevronUp", "Move up", () => MoveStop(index, -1), null, bare: true, iconSize: 16);
        var down = Ui.IconBtn("chevronDown", "Move down", () => MoveStop(index, 1), null, bare: true, iconSize: 16);
        var remove = Ui.IconBtn("close", "Remove stop", () => RemoveStop(index), null, bare: true, iconSize: 16);
        if (index == 0) up.DisabledReason = "This is the first stop.";
        if (index == Draft!.Stops.Count - 1) down.DisabledReason = "This is the last stop.";
        foreach (var b in new[] { up, down, remove })
        {
            b.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            head.AddChild(b);
        }
        col.AddChild(head);

        var body = Ui.VBox(10);
        for (var j = 0; j < stop.Instructions.Count; j++) body.AddChild(InstructionRow(index, j, stop));
        var (addText, addTip) = stop.Kind switch
        {
            RouteStopKind.ForeignSettlement => ("+ Buy or sell", "Buy from its sell offers or sell into its buy offers. Amounts stop at the offer limits."),
            RouteStopKind.Trader => ("+ Buy or sell", "The Free Trader buys and sells for coins at fixed prices."),
            RouteStopKind.NativeVillage => ("+ Deliver or pick up", "Deliver cloth or alcohol for barter credit, pick up the village good from that credit."),
            _ => ("+ Load or unload", "Load a good here or unload one."),
        };
        var add = Ui.Ghost(addText, () => AddInstruction(index, DefaultGood(stop), stop.Kind == RouteStopKind.NativeVillage ? CargoAction.Unload : CargoAction.Load));
        add.AddThemeColorOverride("font_color", UiTokens.Focus);
        add.AddThemeColorOverride("font_hover_color", UiTokens.Text);
        add.AddThemeFontSizeOverride("font_size", 13);
        add.CustomMinimumSize = new Vector2(0, 24);
        add.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        add.Tip = new TooltipSpec(addText[2..], addTip);
        add.FocusMode = FocusModeEnum.None;
        foreach (var s in new[] { "normal", "hover", "pressed", "disabled", "focus" }) add.AddThemeStyleboxOverride(s, UiStyles.Empty());
        if (stop.Instructions.Count >= RouteDraft.MaxInstructionsPerStop) add.DisabledReason = $"A stop has at most {RouteDraft.MaxInstructionsPerStop} goods.";
        body.AddChild(add);
        _addGood[stop] = add;
        var warnings = Ui.VBox(6);
        warnings.Visible = false;
        _stopWarnings.Add(warnings);
        body.AddChild(warnings);
        col.AddChild(Ui.Pad(body, 38, 0, 0, 0));
        return card;
    }

    private string DefaultGood(RouteDraft.Stop stop)
    {
        if (stop.Kind == RouteStopKind.ForeignSettlement && Sim.State.Settlements.TryGetValue(stop.TargetId, out var fs) && fs.TradeOffers.FirstOrDefault() is { } offer)
            return offer.Resource;
        var goods = Goods(stop, stop.Kind == RouteStopKind.NativeVillage ? CargoAction.Unload : null);
        return goods.FirstOrDefault(g => stop.Instructions.All(i => i.Resource != g)) ?? goods.FirstOrDefault() ?? "wood";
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
            return Sim.Content.Goods.Where(g => TradeOfferRules.TryPriceRange(Sim.Content, g.Id, out _, out _)).Select(g => g.Id).ToList();
        return Sim.Content.Goods.Select(g => g.Id).ToList();
    }

    private static readonly TooltipSpec AmountTip = new("Keep and fill rules",
        "Load: Fill takes as much as the hold allows but leaves the Keep amount on the island.\nUnload: All empties the hold up to the stock limit, so the island never overflows.",
        "Amount 0 or Fill means as much as possible.");

    private Control InstructionRow(int stopIndex, int index, RouteDraft.Stop stop)
    {
        var ins = stop.Instructions[index];
        var native = stop.Kind == RouteStopKind.NativeVillage;
        var foreign = stop.Kind == RouteStopKind.ForeignSettlement;
        var trader = stop.Kind == RouteStopKind.Trader;
        var row = Ui.HBox(10);

        var good = new KitButton("") { ThemeTypeVariation = UiTheme.BareIconButton, ExpandIcon = false, IconAlignment = HorizontalAlignment.Center, FocusMode = FocusModeEnum.None };
        good.Icon = UiIcons.Goods(ins.Resource, 26);
        good.AddThemeConstantOverride("icon_max_width", 26);
        good.CustomMinimumSize = new Vector2(30, 30);
        good.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        good.Tip = new TooltipSpec(GameText.ResourceName(Sim, ins.Resource), "Click to pick another good.");
        good.Pressed += () => OpenGoodsPicker(good, stop, ins);
        _goodButtons[ins] = good;
        row.AddChild(good);

        string[] labels = foreign || trader ? ["Buy", "Sell"] : native ? ["Pick up", "Deliver"] : ["Load", "Unload"];
        var seg = new SegmentedControl(labels, ins.Action == CargoAction.Load ? 0 : 1, native ? 76 : 63, 30) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        foreach (var s in seg.Segments) s.AddThemeFontSizeOverride("font_size", 13);
        seg.SelectionChanged += i =>
        {
            ins.Action = i == 0 ? CargoAction.Load : CargoAction.Unload;
            Draft!.Dirty = true;
            if (native)
            {
                var valid = Goods(stop, ins.Action);
                if (!valid.Contains(ins.Resource) && valid.Count > 0) ins.Resource = valid[0];
            }
            RebuildStops();
            Refresh();
        };
        row.AddChild(seg);
        _actionButtons[ins] = seg;

        var amount = NumberField(ins.Action == CargoAction.Load ? "Fill" : "All", 90, ins.Amount, AmountTip, v => ins.Amount = v);
        amount.Format = v => v > 0 ? $"{v} t" : "";
        amount.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(amount);

        row.AddChild(RuleHint(stop, ins));
        var remove = Ui.IconBtn("close", "Remove this good", () => { Draft?.RemoveInstruction(stopIndex, index); RebuildStops(); Refresh(); }, null, bare: true, iconSize: 14);
        remove.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(remove);
        return row;
    }

    /// <summary>Amount in tons that writes into the draft. 0 shows the placeholder.</summary>
    private NumberEdit NumberField(string placeholder, int width, int tons, TooltipSpec tip, Action<int> set)
    {
        var field = Field(new NumberEdit(0, 999, tons), placeholder, width, tip);
        field.Format = v => v > 0 ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        field.ValueChanged += v =>
        {
            set(v);
            Draft!.Dirty = true;
            Refresh();
        };
        return field;
    }

    /// <summary>The rule text right of the amount: keep / stock limit at own posts (editable inline), prices at the
    /// trader and foreign posts, barter notes at villages.</summary>
    private Control RuleHint(RouteDraft.Stop stop, RouteDraft.Instruction ins)
    {
        var box = Ui.HBox(6);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var load = ins.Action == CargoAction.Load;
        Label Txt(string t, Color? c = null)
        {
            var l = Ui.Text(t, TextStyle.Caption, c ?? UiTokens.Text2);
            l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            return l;
        }
        switch (stop.Kind)
        {
            case RouteStopKind.Settlement:
            {
                var tip = load
                    ? new TooltipSpec("Keep on the island", "Loading never takes the island stock below this amount.", "0 loads everything that fits.")
                    : new TooltipSpec("Stock limit", "Unloading never fills the island above this amount.", "Empty means up to the storage capacity.");
                var field = NumberField(load ? "0" : "max", 52, load ? ins.MinSourceStock : ins.MaxDestinationStock, tip,
                    v => { if (load) ins.MinSourceStock = v; else ins.MaxDestinationStock = v; });
                field.CustomMinimumSize = new Vector2(52, 26);
                field.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                box.AddChild(Txt(load ? "Keep" : "Up to"));
                box.AddChild(field);
                box.AddChild(Txt(load ? "t on the island" : "t in stock"));
                break;
            }
            case RouteStopKind.Trader:
            {
                var good = Sim.State.Traders.TryGetValue(stop.TargetId, out var t) ? MaritimeRules.TraderGood(Sim, t, ins.Resource) : null;
                if (good is null) box.AddChild(Txt("The trader does not trade this", UiTokens.Warning));
                else if (load) box.AddChild(Txt($"Costs {good.BuyPrice} coins per t"));
                else box.AddChild(good.PlayerCanSell ? Txt($"Pays {good.SellPrice} coins per t") : Txt("The trader does not buy this", UiTokens.Warning));
                break;
            }
            case RouteStopKind.ForeignSettlement:
            {
                var offer = Sim.State.Settlements.TryGetValue(stop.TargetId, out var fs) ? TradeOfferRules.Find(fs, ins.Resource) : null;
                var match = offer is not null && (offer.Mode == TradeOfferMode.Sell) == load;
                box.AddChild(!match ? Txt(load ? "No sell offer for this good now" : "No buy offer for this good now", UiTokens.Warning)
                    : Txt(load ? $"They sell at {offer!.Price} coins per t" : $"They pay {offer!.Price} coins per t"));
                break;
            }
            case RouteStopKind.NativeVillage:
                box.AddChild(Txt(load ? "From your barter credit" : "Up to the village demand"));
                break;
        }
        return box;
    }

    private void OpenGoodsPicker(Control anchor, RouteDraft.Stop stop, RouteDraft.Instruction ins)
    {
        var goods = Goods(stop, stop.Kind == RouteStopKind.NativeVillage ? ins.Action : null);
        var grid = new GridContainer { Columns = Math.Min(6, Math.Max(1, goods.Count)) };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);
        var rows = new Dictionary<string, Control>();
        foreach (var g in goods)
        {
            var id = g;
            var b = new KitButton("") { ThemeTypeVariation = UiTheme.IconButton, ExpandIcon = false, IconAlignment = HorizontalAlignment.Center };
            b.Icon = UiIcons.Goods(g, 30);
            b.AddThemeConstantOverride("icon_max_width", 30);
            b.CustomMinimumSize = new Vector2(44, 44);
            b.Tip = TooltipSpec.Label(GameText.ResourceName(Sim, g));
            if (g == ins.Resource) b.AddThemeStyleboxOverride("normal", UiStyles.Box(UiTokens.Raised, UiTokens.Brass, 1, UiTokens.RadiusInput));
            b.Pressed += () =>
            {
                _popup?.Close();
                if (ins.Resource == id) return;
                ins.Resource = id;
                Draft!.Dirty = true;
                RebuildStops();
                Refresh();
            };
            grid.AddChild(b);
            rows[g] = b;
        }
        var col = Ui.VBox(8);
        col.AddChild(Ui.Overline("Pick a good", small: true));
        col.AddChild(grid);
        OpenPopup(anchor, PopupPanel(col), false, rows);
        _pickingFor = ins;
    }

    /// <summary>Brass number badge (stop cards and map markers).</summary>
    private sealed partial class NumberBadge : Control
    {
        private readonly string _text;
        private readonly int _size;

        public NumberBadge(int number, int size)
        {
            _text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _size = size;
            CustomMinimumSize = new Vector2(size, size);
            SizeFlagsVertical = SizeFlags.ShrinkBegin;
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            var c = new Vector2(_size, _size) / 2;
            DrawCircle(c, _size / 2f, UiTokens.Brass, true, -1, true);
            var font = UiFonts.Bold;
            var fs = _size >= 30 ? 15 : 13;
            var w = font.GetStringSize(_text, HorizontalAlignment.Left, -1, fs);
            DrawString(font, new Vector2(c.X - w.X / 2, c.Y + font.GetAscent(fs) / 2 - 1), _text, HorizontalAlignment.Left, -1, fs, UiTokens.OnBrass);
        }
    }
}

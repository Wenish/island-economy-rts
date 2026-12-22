using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Fleet window (F01, key L): tab Ships lists every own ship with status, route, cargo, health, upkeep and
/// a jump; tab Trade routes lists the routes. The primary assigns a route to the first idle ship, else starts a new
/// route. Routes are edited in the docked <see cref="TradeRouteEditor"/> (F02), which keeps the map visible.</summary>
public sealed partial class FleetWindow : ShellWindow
{
    private Control _shipsPage = null!, _routesPage = null!;
    private KitLabel _footerText = null!;
    private KitButton _secondary = null!, _primary = null!;
    private int _tab;
    private int _idleShip;

    /// <summary>The docked route editor (set by the HUD).</summary>
    public TradeRouteEditor? Editor { get; set; }

    protected override string WindowTitle => "Fleet";
    protected override string? Hotkey => "L";
    protected override Rect2 Layout(Vector2 canvas) => Centered(canvas, 1440, 800, 140);

    protected override void BuildContent()
    {
        Frame.AddTabs("Ships", "Trade routes");
        Frame.Tabs.TabChanged += t =>
        {
            _tab = t;
            ShowTab();
        };
        Frame.Body.AddThemeConstantOverride("margin_left", 16);
        Frame.Body.AddThemeConstantOverride("margin_right", 16);
        Frame.Body.AddThemeConstantOverride("margin_top", 18);
        Frame.Body.AddThemeConstantOverride("margin_bottom", 12);
        var stack = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        Frame.SetContent(stack);
        _shipsPage = BuildShipsPage();
        _routesPage = BuildRoutesPage();
        foreach (var page in new[] { _shipsPage, _routesPage })
        {
            page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            stack.AddChild(page);
        }

        _footerText = Ui.Text("", TextStyle.Secondary, ellipsis: true);
        _footerText.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _footerText.CustomMinimumSize = new Vector2(520, 0);
        Frame.AddFooterLeft(_footerText);
        _secondary = Ui.Secondary("New route", NewRoute);
        _secondary.CustomMinimumSize = new Vector2(180, _secondary.CustomMinimumSize.Y);
        _secondary.Tip = new TooltipSpec("New route", "Opens the trade route editor next to the map with an empty route.");
        _primary = Ui.Primary("New route", OnPrimary, key: null, icon: "routes");
        _primary.CustomMinimumSize = new Vector2(272, _primary.CustomMinimumSize.Y);
        Frame.AddFooterRight(_secondary);
        Frame.AddFooterRight(_primary);
        PrimaryButton = _primary;
        ShowTab();
    }

    /// <summary>Opens the window on a tab (0 Ships, 1 Trade routes).</summary>
    public void OpenTab(int tab)
    {
        _tab = tab;
        Frame.Tabs.Selected = tab;
        ShowTab();
        Open();
    }

    private void ShowTab()
    {
        _shipsPage.Visible = _tab == 0;
        _routesPage.Visible = _tab == 1;
        if (Driver?.Sim is not null) Refresh();
    }

    public override void Refresh()
    {
        if (_tab == 0) RefreshShips();
        else RefreshRoutes();
        RefreshFooter();
    }

    private void RefreshFooter()
    {
        if (_tab == 0)
        {
            var idle = _idleShip != 0 && Sim.State.Ships.TryGetValue(_idleShip, out var ship) ? ship : null;
            SetText(_footerText, idle is null ? Sim.State.Ships.Values.Any(s => s.OwnerId == Player) ? "Every ship has work." : "" : $"{idle.Name} has no route and costs upkeep while idle.");
            _secondary.Visible = idle is not null;
            SetText(_primary, idle is null ? "New route" : $"Assign route to {idle.Name}");
            _primary.Tip = idle is null
                ? new TooltipSpec("New route", "Opens the trade route editor next to the map with an empty route.")
                : new TooltipSpec($"Assign route to {idle.Name}", $"Selects {idle.Name} and opens the trade route editor. Pick a route and press Assign.");
            return;
        }
        var route = SelectedRoute();
        var count = Sim.State.TradeRoutes.Values.Count(r => r.OwnerId == Player);
        SetText(_footerText, count == 0 ? "No trade routes yet." : "Double click a route to edit it on the map.");
        _secondary.Visible = route is not null;
        SetText(_primary, route is null ? "New route" : $"Edit {route.Name}");
        _primary.Tip = route is null ? null : new TooltipSpec($"Edit {route.Name}", "Opens the route in the editor next to the map. The map stays live.");
    }

    internal static void SetText(Label l, string text)
    {
        if ((l is KitLabel k ? k.FullText : l.Text) == text) return;
        l.Text = text;
        // KitLabel only takes outside text in its next _Process; a resize before that refits the old text and drops
        // the new one. Re-arming Ellipsis takes the new full text at once.
        if (l is KitLabel { Ellipsis: true } cut) cut.Ellipsis = true;
    }

    internal static void SetText(Button b, string text)
    {
        if (b.Text != text) b.Text = text;
    }

    private void OnPrimary()
    {
        if (_tab == 1)
        {
            if (SelectedRoute() is { } route) EditRoute(route.Id);
            else NewRoute();
            return;
        }
        if (_idleShip != 0) AssignRoute(_idleShip);
        else NewRoute();
    }

    private void NewRoute()
    {
        if (Editor is null) return;
        Close();
        Editor.Open();
        Editor.NewRoute();
    }

    private void EditRoute(int routeId)
    {
        if (Editor is null) return;
        Close();
        Editor.OpenRoute(routeId);
    }

    private void AssignRoute(int shipId)
    {
        if (Editor is null) return;
        Selection.SelectShip(shipId);
        Close();
        Editor.OpenForShip(shipId);
    }

    // ---------------------------------------------------------------- trade routes tab

    private DataTable _routes = null!;
    private KitLabel _routesSummary = null!;
    private string _routesKey = "";

    private Control BuildRoutesPage()
    {
        var page = Ui.VBox(0);
        var head = Ui.HBox(36);
        _routesSummary = Ui.Text("", TextStyle.BodyStrong);
        _routesSummary.AddThemeFontOverride("font", UiFonts.Bold);
        head.AddChild(_routesSummary);
        head.AddChild(Ui.Text("Ships on a route sail, load and unload on their own.", TextStyle.Small, UiTokens.Text3));
        page.AddChild(Ui.Pad(head, 12, 0, 12, 20));
        _routes = new DataTable(new[]
        {
            new DataColumn("Route", 0, HorizontalAlignment.Left, true),
            new DataColumn("Stops", 440),
            new DataColumn("Ships", 80, HorizontalAlignment.Right, true),
            new DataColumn("State", 150),
            new DataColumn("Issues", 300),
        }, 60);
        _routes.RowSelected += _ => RefreshFooter();
        _routes.RowActivated += key => EditRoute((int)key);
        page.AddChild(_routes);
        return page;
    }

    private TradeRouteState? SelectedRoute()
    {
        if (_routes.Selected is int id && Sim.State.TradeRoutes.TryGetValue(id, out var r) && r.OwnerId == Player) return r;
        return Sim.State.TradeRoutes.Values.FirstOrDefault(r => r.OwnerId == Player);
    }

    private void RefreshRoutes()
    {
        var own = Sim.State.TradeRoutes.Values.Where(r => r.OwnerId == Player).ToList();
        var key = string.Join("|", own.Select(r => $"{r.Id}{r.Name}{r.Paused}{r.ShipIds.Count}{r.CartIds.Count}{r.Stops.Count}{r.Warnings.Count}{r.Stops.Sum(s => s.Warnings.Count)}"));
        SetText(_routesSummary, own.Count == 1 ? "1 trade route" : $"{own.Count} trade routes");
        if (key == _routesKey) return;
        _routesKey = key;
        _routes.SetRows(own.Select(r =>
        {
            var (state, tone, tip) = RouteState(r);
            var pill = new Pill(state, tone) { Tip = tip };
            var stops = string.Join(", ", r.Stops.Select(s => GameText.HarbourName(Sim, s.TargetId)));
            var vehicles = r.Vehicle == TradeVehicle.MarketCart ? r.CartIds.Count : r.ShipIds.Count;
            var issues = r.Warnings.Where(w => w != RouteWarning.NoShips).Select(GameText.Warning)
                .Concat(r.Stops.SelectMany((s, i) => s.Warnings.Select(w => $"Stop {i + 1}: {GameText.Warning(w)}"))).ToList();
            return new DataRow(r.Id, new object[]
            {
                r.Vehicle == TradeVehicle.MarketCart ? $"{r.Name} (market cart)" : r.Name,
                stops.Length == 0 ? "No stops" : stops,
                vehicles.ToString(),
                pill,
                issues.Count == 0 ? "None" : string.Join(". ", issues),
            }, new IComparable?[] { r.Name, null, vehicles, null, null });
        }));
    }

    /// <summary>State pill of a route: Paused, No ships, Problem or Active.</summary>
    internal static (string Text, Tone Tone, TooltipSpec Tip) RouteState(TradeRouteState r)
    {
        var vehicles = r.Vehicle == TradeVehicle.MarketCart ? r.CartIds.Count : r.ShipIds.Count;
        if (r.Paused) return ("Paused", Tone.Warning, new TooltipSpec("Paused", "Every ship on this route waits where it is until you resume it."));
        if (vehicles == 0) return (r.Vehicle == TradeVehicle.MarketCart ? "No carts" : "No ships", Tone.Warning,
            new TooltipSpec("Nobody sails it", "Select ships on the map and press Assign in the route editor."));
        if (r.Warnings.Any(w => w is RouteWarning.Unreachable or RouteWarning.StopDemolished or RouteWarning.InvalidShip))
            return ("Problem", Tone.Danger, new TooltipSpec("Problem", "A stop is gone or cannot be reached. Open the route to fix it."));
        return ("Active", Tone.Success, new TooltipSpec("Active", "Ships sail the stops in order and repeat the loop."));
    }
}

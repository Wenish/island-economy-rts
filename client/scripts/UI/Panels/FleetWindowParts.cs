using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Base of the rebuilt in-game windows (F01 to F03): hides the old <see cref="UiWindow"/> title bar and hosts
/// a kit <see cref="WindowFrame"/> instead. The window keeps a fixed place from <see cref="Layout"/> (design zones at
/// 1920 x 1080, scaled down for smaller canvases) and Enter presses <see cref="PrimaryButton"/> while it is the front
/// window. Hud, Esc stack and tests keep using the <see cref="UiWindow"/> API (Open, Close, Visible).</summary>
public abstract partial class ShellWindow : UiWindow
{
    private Rect2 _applied;

    /// <summary>The kit frame (title, tabs, close X, body, footer).</summary>
    protected WindowFrame Frame { get; private set; } = null!;

    /// <summary>The brass primary of the current view; Enter presses it while enabled.</summary>
    protected KitButton? PrimaryButton { get; set; }

    /// <summary>Window title in the frame header.</summary>
    protected abstract string WindowTitle { get; }

    /// <summary>Keycap next to the close X (null = none).</summary>
    protected virtual string? Hotkey => null;

    /// <summary>Rect of the window on a canvas of <paramref name="canvas"/> UI px.</summary>
    protected abstract Rect2 Layout(Vector2 canvas);

    /// <summary>Builds the window content into <see cref="Frame"/>.</summary>
    protected abstract void BuildContent();

    protected sealed override void Build()
    {
        Theme = UiTheme.Get();
        ThemeTypeVariation = UiTheme.ClearPanel;
        CustomMinimumSize = Vector2.Zero;
        var col = GetChild<Control>(0);
        col.AddThemeConstantOverride("separation", 0);
        col.GetChild<Control>(0).Visible = false; // old title bar
        col.GetChild<Control>(1).Visible = false; // old separator
        Body.AddThemeConstantOverride("separation", 0);
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        Frame = new WindowFrame(WindowTitle, Hotkey) { SizeFlagsVertical = SizeFlags.ExpandFill };
        Frame.CloseRequested += Close;
        Body.AddChild(Frame);
        VisibilityChanged += () =>
        {
            if (Visible) Callable.From(ApplyLayout).CallDeferred();
        };
        BuildContent();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (Visible) ApplyLayout();
    }

    /// <summary>Moves and sizes the window to its zone.</summary>
    protected void ApplyLayout()
    {
        if (!IsInsideTree()) return;
        var r = Layout(GetParentAreaSize());
        r = new Rect2(r.Position.Round(), r.Size.Round());
        if (r == _applied && Position == r.Position && Size == r.Size) return;
        _applied = r;
        Position = r.Position;
        Size = r.Size;
    }

    /// <summary>A window centred horizontally: <paramref name="width"/> x <paramref name="height"/> at
    /// <paramref name="top"/> on a 1080 high canvas, shrunk on smaller canvases so the margins stay.</summary>
    protected static Rect2 Centered(Vector2 canvas, float width, float height, float top)
    {
        var w = Math.Min(width, canvas.X - 160);
        var y = top * canvas.Y / 1080f;
        var h = Math.Min(height, canvas.Y - 2 * y);
        return new Rect2((canvas.X - w) / 2, y, w, h);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } k || k.Keycode is not (Key.Enter or Key.KpEnter)) return;
        if (PrimaryButton is not { Disabled: false } primary || !primary.IsVisibleInTree() || !IsFrontWindow()) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        GetViewport().SetInputAsHandled();
        primary.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>True when no other visible window is drawn above this one.</summary>
    protected bool IsFrontWindow()
    {
        var parent = GetParent();
        for (var i = parent.GetChildCount() - 1; i >= 0; i--)
            if (parent.GetChild(i) is UiWindow { Visible: true } w) return w == this;
        return false;
    }

    /// <summary>Text field with a rich tooltip (LineEdit has no kit tooltip of its own).</summary>
    protected static LineEdit Field(string placeholder, int width, TooltipSpec? tip = null)
    {
        var f = new TipField { PlaceholderText = placeholder, CustomMinimumSize = new Vector2(width, 30), Spec = tip, SelectAllOnFocus = true };
        f.AddThemeStyleboxOverride("normal", UiStyles.Input(UiTokens.Line, 10, 4));
        f.AddThemeStyleboxOverride("focus", UiStyles.Input(UiTokens.Focus, 10, 4));
        f.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        f.AddThemeFontSizeOverride("font_size", 13);
        if (tip is not null) f.TooltipText = tip.PlainText;
        return f;
    }

    private sealed partial class TipField : LineEdit
    {
        public TooltipSpec? Spec;
        public override GodotObject? _MakeCustomTooltip(string forText) => Spec is null ? null : RichTooltip.Build(Spec);
    }
}

/// <summary>Click amounts of the cargo and trade windows: click 10 t, Shift all, Ctrl 1 t (F03).</summary>
public static class CargoStep
{
    /// <summary>Amount for the current modifier keys.</summary>
    public static int Current() =>
        Godot.Input.IsKeyPressed(Key.Shift) ? UiActions.All : Godot.Input.IsKeyPressed(Key.Ctrl) || Godot.Input.IsKeyPressed(Key.Meta) ? 1 : 10;

    /// <summary>Footer legend: Shift all, Ctrl 1 t.</summary>
    public static HBoxContainer Legend()
    {
        var row = Ui.HBox(8);
        row.AddChild(new Keycap("Click") { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        row.AddChild(Ui.Text("10 t", TextStyle.Small));
        row.AddChild(Ui.Gap(14));
        row.AddChild(new Keycap("Shift") { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        row.AddChild(Ui.Text("all", TextStyle.Small));
        row.AddChild(Ui.Gap(14));
        row.AddChild(new Keycap("Ctrl") { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        row.AddChild(Ui.Text("1 t", TextStyle.Small));
        row.AddChild(Ui.Gap(14));
        row.AddChild(Ui.Text("Drag goods between the sides", TextStyle.Small, UiTokens.Text3));
        return row;
    }
}

/// <summary>A goods row or hold tile that moves cargo: click (with <see cref="CargoStep"/>) or drag it onto the other
/// side. <see cref="Payload"/> names the move ("ship:wood" or "island:wood").</summary>
public partial class CargoTile : KitButton
{
    private readonly Func<Control>? _preview;

    /// <summary>Drag payload, empty = not draggable.</summary>
    public string Payload { get; set; } = "";

    public CargoTile(Func<Control>? preview = null)
    {
        _preview = preview;
        ThemeTypeVariation = UiTheme.RowButton;
        Alignment = HorizontalAlignment.Left;
        FocusMode = FocusModeEnum.None;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Disabled || Payload.Length == 0) return default;
        if (_preview?.Invoke() is { } p) SetDragPreview(p);
        return Payload;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) => Column() is { } col && col.Accepts(data);

    public override void _DropData(Vector2 atPosition, Variant data) => Column()?.Drop(data);

    private DropColumn? Column()
    {
        for (var n = GetParent(); n is not null; n = n.GetParent())
            if (n is DropColumn col) return col;
        return null;
    }
}

/// <summary>Panel that accepts dragged cargo whose payload starts with <see cref="Prefix"/>.</summary>
public sealed partial class DropColumn : PanelContainer
{
    /// <summary>Payload prefix this side accepts ("island:" for goods coming from the ship).</summary>
    public string Prefix { get; init; } = "";

    /// <summary>Called with the resource id of a dropped good.</summary>
    public Action<string>? Dropped { get; set; }

    public DropColumn()
    {
        AddThemeStyleboxOverride("panel", UiStyles.Empty());
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Pass;
    }

    public bool Accepts(Variant data) => data.VariantType == Variant.Type.String && data.AsString().StartsWith(Prefix, StringComparison.Ordinal);

    public void Drop(Variant data)
    {
        if (Accepts(data)) Dropped?.Invoke(data.AsString()[Prefix.Length..]);
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) => Accepts(data);

    public override void _DropData(Vector2 atPosition, Variant data) => Drop(data);
}

/// <summary>Shared texts and lookups of the fleet windows.</summary>
public static class FleetText
{
    /// <summary>Own settlement with a Trading Post nearest to the ship (cargo window "Dock at").</summary>
    public static SettlementState? NearestPort(GameSimulation sim, ShipState ship, int player)
    {
        SettlementState? nearest = null;
        var best = double.PositiveInfinity;
        foreach (var port in sim.State.Settlements.Values)
        {
            if (port.OwnerId != player || !MaritimeRules.TryGetHarbour(sim, port.Id, out var harbour)) continue;
            var dx = ship.X - harbour.DockX;
            var dy = ship.Y - harbour.DockY;
            var d = dx * dx + dy * dy;
            if (d >= best) continue;
            nearest = port;
            best = d;
        }
        return nearest;
    }

    /// <summary>"30 t" with the unit.</summary>
    public static string Tons(int amount) => $"{amount} t";

    /// <summary>Health colour: success from 75 %, warning from 40 %, else danger.</summary>
    public static Color Health(float fraction) => fraction >= 0.75f ? UiTokens.Success : fraction >= 0.4f ? UiTokens.Warning : UiTokens.DangerText;

    /// <summary>Status pill of a ship (F01): word, tone and an explaining tooltip.</summary>
    public static (string Text, Tone Tone, TooltipSpec Tip) Status(GameSimulation sim, ShipState s)
    {
        var name = s.Name;
        if (s.SalePrice > 0)
            return ("For sale", Tone.Info, new TooltipSpec("For sale", $"{name} is listed for {s.SalePrice:N0} coins. Other players can buy it at their Trading Post.", "Take it off the market in the ship panel."));
        TradeRouteState? route = null;
        if (s.TradeRouteId != 0) sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out route);
        if (s.PathUnreachable)
            return ("Cannot reach target", Tone.Danger, new TooltipSpec("Cannot reach target", $"{name} found no sea path to its destination.", "Give it a new order or change the route."));
        if (route is { Paused: true })
            return ("Route paused", Tone.Warning, new TooltipSpec("Route paused", $"All ships on {route.Name} wait until you resume the route.", "Resume it in the trade route editor."));
        if (route is not null && s.RouteSuspendedByManualOrder)
            return ("Route suspended", Tone.Warning, new TooltipSpec("Route suspended", $"{name} follows your own order and left {route.Name} for now.", "Assign the route again to send it back."));
        var dockName = s.DockedAtId != 0 ? GameText.HarbourName(sim, s.DockedAtId) : null;
        if (s.Activity is ShipActivity.Loading or ShipActivity.Unloading && dockName is not null)
            return ($"{GameText.Activity(s.Activity)} at {dockName}", Tone.Success, new TooltipSpec(GameText.Activity(s.Activity), $"{name} moves goods at {dockName}."));
        if (s.DockedAtId != 0 && route is not null && route.Stops.Count > 0)
        {
            var stop = route.Stops[Math.Clamp(s.RouteStopIndex, 0, route.Stops.Count - 1)];
            if (stop.Warnings.Contains(RouteWarning.MissingGoods) && stop.Instructions.FirstOrDefault(i => i.Action == CargoAction.Load) is { } load)
            {
                var good = GameText.ResourceName(sim, load.Resource);
                var body = load.MinSourceStock > 0
                    ? $"{name} waits at {dockName} until more {good} is in stock (route rule Keep {load.MinSourceStock} t)."
                    : $"{name} waits at {dockName} until {good} is in stock.";
                return ("Waiting for goods", Tone.Warning, new TooltipSpec("Waiting for goods", body + "\nLower the amount or add a second producer.", "Click the route to edit it."));
            }
        }
        if (dockName is not null)
            return ($"Docked at {dockName}", Tone.Success, new TooltipSpec("Docked", $"{name} lies at {dockName}. Open the cargo to move goods."));
        if (s.Activity == ShipActivity.WaitingForDock)
            return ("Waiting for a berth", Tone.Warning, new TooltipSpec("Waiting for a berth", $"All berths are taken. {name} docks as soon as one is free.", "A Trading Post upgrade adds berths."));
        if (s.Activity is ShipActivity.Moving or ShipActivity.Docking)
        {
            var target = s.Orders.FirstOrDefault(o => o.IsDock) is { } dock ? GameText.HarbourName(sim, dock.TargetId) : null;
            var text = target is null ? "Sailing" : $"Sailing to {target}";
            return (text, Tone.Info, new TooltipSpec(text, route is null ? $"{name} follows your order." : $"{name} sails {route.Name}."));
        }
        return ("Idle at sea", Tone.Neutral, new TooltipSpec("Idle at sea", $"{name} has no orders and costs upkeep while it waits.", "Assign a route or give it an order."));
    }

    /// <summary>"Wool run, stop 2 of 3" or "No route".</summary>
    public static string Route(GameSimulation sim, ShipState s)
    {
        if (s.TradeRouteId == 0 || !sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var route)) return "No route";
        return route.Stops.Count == 0 ? route.Name : $"{route.Name}, stop {Math.Clamp(s.RouteStopIndex, 0, route.Stops.Count - 1) + 1} of {route.Stops.Count}";
    }

    /// <summary>Kind line under a stop name in the route editor.</summary>
    public static string StopKind(GameSimulation sim, int player, RouteStopKind kind, int targetId) => kind switch
    {
        RouteStopKind.Trader => "Free Trader, buys and sells for coins",
        RouteStopKind.NativeVillage => "Native village, barter",
        RouteStopKind.ForeignSettlement when sim.State.Settlements.TryGetValue(targetId, out var s) =>
            Simulation.Systems.DiplomacyRules.CanTrade(sim, player, s.OwnerId) ? "Foreign Trading Post, trade agreement" : "Foreign Trading Post, no trade agreement",
        RouteStopKind.ForeignSettlement => "Foreign Trading Post",
        _ => "Your settlement",
    };

    /// <summary>Stop name, foreign posts with their owner ("Porto Rojo, Mara").</summary>
    public static string StopName(GameSimulation sim, RouteStopKind kind, int targetId)
    {
        var name = GameText.HarbourName(sim, targetId);
        if (kind == RouteStopKind.ForeignSettlement && sim.State.Settlements.TryGetValue(targetId, out var s)
            && sim.State.Players.TryGetValue(s.OwnerId, out var owner))
            return $"{name}, {owner.Name}";
        return name;
    }
}

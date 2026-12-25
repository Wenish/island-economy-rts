using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Two-sided transfer layout of F03, shared by the cargo, trader and foreign trade windows. Left: goods of
/// the island or trading partner, one row each (icon, name, optional price, amount). Right: one tile per ship hold
/// (filled with icon, name, bar and amount, empty outlined). Click a row or hold to move goods, Shift all, Ctrl 1 t,
/// or drag them onto the other side. Either side can show a message instead (not docked, no ship).</summary>
public sealed partial class TransferView : HBoxContainer
{
    private sealed class LeftRow
    {
        public required CargoTile Tile;
        public required KitLabel Amount, Price;
        public required TextureRect Chevron;
    }

    private sealed class Hold
    {
        public required CargoTile Tile;
        public required PanelContainer Empty;
        public required KitLabel EmptyText, Name, Amount, Price;
        public required TextureRect Icon;
        public required ThinBar Bar;
        public string? Resource;
    }

    private readonly Dictionary<string, LeftRow> _left = new();
    private readonly List<Hold> _holds = new();
    private readonly KitLabel _leftTitle, _leftHint, _rightTitle, _rightNote, _rightHint;
    private readonly VBoxContainer _leftRows, _holdRows, _leftMessage, _rightMessage;
    private readonly ScrollRegion _leftScroll, _holdScroll;
    private readonly string _leftName, _holdName;

    /// <summary>A left row was clicked or a hold was dropped on the left side (resource).</summary>
    public event Action<string>? MoveLeftToShip;

    /// <summary>A hold was clicked or a left row was dropped on the ship side (resource).</summary>
    public event Action<string>? MoveShipToLeft;

    /// <summary>Creates the view. Row and hold buttons are named <c>{leftName}_{res}_10</c> and
    /// <c>{holdName}_{res}_10</c> (tests find them by name).</summary>
    public TransferView(string leftName, string holdName)
    {
        _leftName = leftName;
        _holdName = holdName;
        AddThemeConstantOverride("separation", 0);
        SizeFlagsVertical = SizeFlags.ExpandFill;

        var left = new DropColumn { Prefix = "island:", Dropped = r => MoveShipToLeft?.Invoke(r) };
        var lcol = Ui.VBox(14);
        left.AddChild(Ui.Pad(lcol, 20, 16, 38, 0));
        var lhead = Ui.HBox(12);
        _leftTitle = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
        _leftTitle.AddThemeFontOverride("font", UiFonts.Bold);
        _leftTitle.AddThemeFontSizeOverride("font_size", 16);
        _leftHint = Ui.Text("", TextStyle.Caption);
        _leftHint.HorizontalAlignment = HorizontalAlignment.Right;
        lhead.AddChild(_leftTitle);
        lhead.AddChild(_leftHint);
        lcol.AddChild(lhead);
        _leftScroll = new ScrollRegion(6);
        _leftRows = _leftScroll.Content;
        lcol.AddChild(_leftScroll);
        _leftMessage = Ui.VBox(12);
        _leftMessage.Visible = false;
        lcol.AddChild(_leftMessage);
        AddChild(left);

        AddChild(new ColorRect { Color = UiTokens.Line, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore });

        var right = new DropColumn { Prefix = "ship:", Dropped = r => MoveLeftToShip?.Invoke(r) };
        var rcol = Ui.VBox(14);
        right.AddChild(Ui.Pad(rcol, 32, 16, 28, 0));
        var rhead = Ui.HBox(12);
        _rightTitle = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
        _rightTitle.AddThemeFontOverride("font", UiFonts.Bold);
        _rightTitle.AddThemeFontSizeOverride("font_size", 16);
        _rightNote = Ui.Text("", TextStyle.Caption);
        _rightNote.HorizontalAlignment = HorizontalAlignment.Right;
        rhead.AddChild(_rightTitle);
        rhead.AddChild(_rightNote);
        rcol.AddChild(rhead);
        _holdScroll = new ScrollRegion(8);
        _holdRows = _holdScroll.Content;
        _rightHint = Ui.Text("", TextStyle.Caption);
        rcol.AddChild(_holdScroll);
        _rightMessage = Ui.VBox(12);
        _rightMessage.Visible = false;
        rcol.AddChild(_rightMessage);
        AddChild(right);
    }

    /// <summary>Header of the left side.</summary>
    public void SetLeftHeader(string title, string hint)
    {
        FleetWindow.SetText(_leftTitle, title);
        FleetWindow.SetText(_leftHint, hint);
    }

    /// <summary>Header of the ship side.</summary>
    public void SetRightHeader(string title, string note, string hint)
    {
        FleetWindow.SetText(_rightTitle, title);
        FleetWindow.SetText(_rightNote, note);
        FleetWindow.SetText(_rightHint, hint);
    }

    /// <summary>Creates one left row per good (once), in the given order.</summary>
    public void SetLeftGoods(GameSimulationView view, IEnumerable<string> resources)
    {
        foreach (var r in _left.Values) r.Tile.QueueFree();
        _left.Clear();
        foreach (var res in resources)
        {
            var id = res;
            var icon = Ui.Goods(res, 28);
            var tile = new CargoTile(() => Ui.Goods(id, 36)) { Name = $"{_leftName}_{res}_10", Payload = "ship:" + res };
            tile.CustomMinimumSize = new Vector2(0, 46);
            Style(tile, UiTokens.Surface2);
            var h = Ui.HBox(12);
            h.MouseFilter = MouseFilterEnum.Ignore;
            h.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            h.OffsetLeft = 12;
            h.OffsetRight = -16;
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            h.AddChild(icon);
            var name = Ui.Text(view.Name(res), TextStyle.BodyStrong, ellipsis: true);
            name.AddThemeFontSizeOverride("font_size", 14);
            name.MouseFilter = MouseFilterEnum.Ignore;
            h.AddChild(name);
            var price = Ui.Text("", TextStyle.Caption);
            price.MouseFilter = MouseFilterEnum.Ignore;
            price.CustomMinimumSize = new Vector2(110, 0);
            price.HorizontalAlignment = HorizontalAlignment.Right;
            h.AddChild(price);
            var amount = Ui.Text("", TextStyle.BodyStrong, UiTokens.Text2);
            amount.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
            amount.AddThemeFontSizeOverride("font_size", 14);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            amount.CustomMinimumSize = new Vector2(70, 0);
            amount.MouseFilter = MouseFilterEnum.Ignore;
            h.AddChild(amount);
            var chevron = Ui.Icon("chevronRight", 20, UiTokens.Brass);
            chevron.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            chevron.Modulate = new Color(1, 1, 1, 0);
            h.AddChild(chevron);
            tile.AddChild(h);
            tile.Pressed += () => MoveLeftToShip?.Invoke(id);
            tile.MouseEntered += () => chevron.Modulate = new Color(1, 1, 1, tile.Disabled ? 0 : 1);
            tile.MouseExited += () => chevron.Modulate = new Color(1, 1, 1, 0);
            _leftRows.AddChild(tile);
            _left[res] = new LeftRow { Tile = tile, Amount = amount, Price = price, Chevron = chevron };
        }
    }

    /// <summary>Beginner guide (DD-130): the row of a good on the left side while it is in view.</summary>
    internal Control? LeftRowOf(string res) => _left.TryGetValue(res, out var row) && row.Tile.IsVisibleInTree() ? _reveal.In(_leftScroll, row.Tile) : null;

    private readonly RevealOnce _reveal = new();

    /// <summary>Updates one left row. <paramref name="disabledReason"/> null = clickable.</summary>
    public void UpdateLeft(string res, bool visible, string amount, string price, string? disabledReason, TooltipSpec tip)
    {
        if (!_left.TryGetValue(res, out var row)) return;
        if (row.Tile.Visible != visible) row.Tile.Visible = visible;
        FleetWindow.SetText(row.Amount, amount);
        FleetWindow.SetText(row.Price, price);
        if (row.Tile.DisabledReason != disabledReason) row.Tile.DisabledReason = disabledReason;
        if (row.Tile.Tip?.Title != tip.Title || row.Tile.Tip?.Body != tip.Body) row.Tile.Tip = tip;
        row.Tile.Payload = disabledReason is null ? "ship:" + res : "";
    }

    /// <summary>Builds <paramref name="count"/> hold tiles (only when the count changes).</summary>
    public void SetHoldCount(int count)
    {
        if (_holds.Count == count) return;
        foreach (var c in _holdRows.GetChildren()) c.QueueFree();
        _holds.Clear();
        for (var i = 0; i < count; i++)
        {
            var hold = new Hold
            {
                Tile = null!, Empty = null!, EmptyText = null!, Name = null!, Amount = null!, Price = null!, Icon = null!, Bar = null!,
            };
            var tile = new CargoTile(() => hold.Resource is null ? Ui.Gap(1, 1) : Ui.Goods(hold.Resource, 36));
            tile.CustomMinimumSize = new Vector2(0, 64);
            Style(tile, UiTokens.Surface2);
            var h = Ui.HBox(12);
            h.MouseFilter = MouseFilterEnum.Ignore;
            h.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            h.OffsetLeft = 14;
            h.OffsetRight = -20;
            var icon = new TextureRect { CustomMinimumSize = new Vector2(36, 36), StretchMode = TextureRect.StretchModeEnum.KeepCentered, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            h.AddChild(icon);
            var mid = Ui.VBox(8);
            mid.MouseFilter = MouseFilterEnum.Ignore;
            mid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            mid.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var name = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
            name.AddThemeFontSizeOverride("font_size", 14);
            name.MouseFilter = MouseFilterEnum.Ignore;
            var bar = new ThinBar(0, UiTokens.BarNeutral, 5) { CustomMinimumSize = new Vector2(100, 5), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            mid.AddChild(name);
            mid.AddChild(bar);
            h.AddChild(mid);
            var price = Ui.Text("", TextStyle.Caption);
            price.MouseFilter = MouseFilterEnum.Ignore;
            price.HorizontalAlignment = HorizontalAlignment.Right;
            h.AddChild(price);
            var amount = Ui.Text("", TextStyle.BodyStrong, UiTokens.Text2);
            amount.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
            amount.AddThemeFontSizeOverride("font_size", 14);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            amount.CustomMinimumSize = new Vector2(96, 0);
            amount.MouseFilter = MouseFilterEnum.Ignore;
            h.AddChild(amount);
            tile.AddChild(h);
            tile.Pressed += () =>
            {
                if (hold.Resource is { } r) MoveShipToLeft?.Invoke(r);
            };

            var empty = new PanelContainer { CustomMinimumSize = new Vector2(0, 64), MouseFilter = MouseFilterEnum.Pass };
            empty.AddThemeStyleboxOverride("panel", UiStyles.Outline(UiTokens.Line, 1, UiTokens.RadiusCard, 16, 0));
            var emptyText = Ui.Text("", TextStyle.Small, UiTokens.Text3);
            emptyText.MouseFilter = MouseFilterEnum.Ignore;
            empty.AddChild(emptyText);

            hold.Tile = tile;
            hold.Empty = empty;
            hold.EmptyText = emptyText;
            hold.Name = name;
            hold.Amount = amount;
            hold.Price = price;
            hold.Icon = icon;
            hold.Bar = bar;
            _holds.Add(hold);
            _holdRows.AddChild(tile);
            _holdRows.AddChild(empty);
        }
        if (_rightHint.GetParent() is { } p) p.RemoveChild(_rightHint);
        _holdRows.AddChild(_rightHint);
    }

    /// <summary>Updates hold <paramref name="index"/>; <paramref name="resource"/> null = empty hold.</summary>
    public void UpdateHold(int index, string? resource, string name, int amount, int capacity, string price, string? disabledReason, TooltipSpec? tip)
    {
        if (index < 0 || index >= _holds.Count) return;
        var h = _holds[index];
        var filled = resource is not null && amount > 0;
        if (h.Tile.Visible != filled) h.Tile.Visible = filled;
        if (h.Empty.Visible == filled) h.Empty.Visible = !filled;
        if (!filled)
        {
            h.Resource = null;
            FleetWindow.SetText(h.EmptyText, $"Empty hold, {capacity} t");
            return;
        }
        if (h.Resource != resource)
        {
            h.Resource = resource;
            h.Icon.Texture = UiIcons.Goods(resource!, 36);
            h.Tile.Name = $"{_holdName}_{resource}_10";
        }
        FleetWindow.SetText(h.Name, name);
        FleetWindow.SetText(h.Amount, $"{amount} / {capacity} t");
        FleetWindow.SetText(h.Price, price);
        h.Bar.Value = capacity <= 0 ? 0 : (float)amount / capacity;
        if (h.Tile.DisabledReason != disabledReason) h.Tile.DisabledReason = disabledReason;
        if (tip is not null && (h.Tile.Tip?.Title != tip.Title || h.Tile.Tip?.Body != tip.Body)) h.Tile.Tip = tip;
        h.Tile.Payload = disabledReason is null ? "island:" + resource : "";
    }

    /// <summary>Shows a message instead of the left rows (null = rows).</summary>
    public void ShowLeftMessage(string? title, string body = "", Control? action = null) => ShowMessage(_leftMessage, _leftScroll, title, body, action);

    /// <summary>Shows a message instead of the holds (null = holds).</summary>
    public void ShowRightMessage(string? title, string body = "", Control? action = null) => ShowMessage(_rightMessage, _holdScroll, title, body, action);

    private string _leftKey = "", _rightKey = "";

    /// <summary>Meta flag for message actions the owner reuses (they are detached, never freed).</summary>
    public const string KeepMeta = "transfer_keep";

    private void ShowMessage(VBoxContainer box, Control normal, string? title, string body, Control? action)
    {
        normal.Visible = title is null;
        box.Visible = title is not null;
        var key = title + "|" + body + "|" + action?.GetInstanceId();
        var isLeft = box == _leftMessage;
        if (key == (isLeft ? _leftKey : _rightKey)) return;
        if (isLeft) _leftKey = key; else _rightKey = key;
        foreach (var c in box.GetChildren())
        {
            box.RemoveChild(c);
            if (c != action && !c.HasMeta(KeepMeta)) c.QueueFree();
        }
        if (title is null) return;
        box.AddChild(Ui.Gap(0, 24));
        var t = Ui.Text(title, TextStyle.BodyStrong);
        t.AddThemeFontSizeOverride("font_size", 16);
        box.AddChild(t);
        if (body.Length > 0) box.AddChild(Ui.Paragraph(body, TextStyle.Body, UiTokens.Text2));
        if (action is not null)
        {
            action.GetParent()?.RemoveChild(action);
            action.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            box.AddChild(Ui.Gap(0, 4));
            box.AddChild(action);
        }
    }

    private static void Style(KitButton b, Color fill)
    {
        b.AddThemeStyleboxOverride("normal", UiStyles.Box(fill, null, 0, UiTokens.RadiusCard));
        b.AddThemeStyleboxOverride("hover", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusCard));
        b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, UiTokens.RadiusCard));
        b.AddThemeStyleboxOverride("hover_pressed", UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, UiTokens.RadiusCard));
        b.AddThemeStyleboxOverride("disabled", UiStyles.Box(new Color(fill, 0.55f), null, 0, UiTokens.RadiusCard));
        b.AddThemeStyleboxOverride("focus", UiStyles.Empty());
    }
}

/// <summary>Names of goods for <see cref="TransferView"/>.</summary>
public readonly record struct GameSimulationView(Simulation.GameSimulation Sim)
{
    public string Name(string res) => GameText.ResourceName(Sim, res);
}

/// <summary>Cargo transfer (F03) between the island of the own Trading Post a ship is docked at (left) and the ship's
/// holds (right). Click moves 10 t, Shift all, Ctrl 1 t, drag and drop between the sides. Primary Unload all to the
/// island, secondary Load all fills free holds with what the next route stop unloads (New). Not docked: a message and
/// Dock at the nearest own post. Transfers submit Load/UnloadCargoCommand via <see cref="UiActions.Transfer"/>.</summary>
public sealed partial class CargoWindow : UiWindow
{
    private TransferView _view = null!;
    private KitLabel _subtitle = null!;
    private KitButton _dock = null!, _loadAll = null!, _unloadAll = null!;
    private Control _precise = null!;
    private readonly Dictionary<string, (Button Load, Button Unload)> _preciseButtons = new();
    private int _dockTarget;

    public int ShipId { get; private set; }

    protected override string WindowTitle => "Cargo";
    protected override Vector2 DesignSize => new(1000, 680);
    protected override float DesignTop => 180;

    public void OpenFor(int shipId)
    {
        ShipId = shipId;
        Open();
    }

    protected override void Build()
    {
        _subtitle = Ui.Text("", TextStyle.Secondary, ellipsis: true);
        _subtitle.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var header = Frame.Tabs.GetParent();
        header.AddChild(_subtitle);
        header.MoveChild(_subtitle, 1);
        Frame.Tabs.Visible = false;
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" }) Frame.Body.AddThemeConstantOverride(side, 0);

        _view = new TransferView("load", "unload");
        _view.MoveLeftToShip += res => Actions.Transfer(ShipId, res, toShip: true, CargoStep.Current());
        _view.MoveShipToLeft += res => Actions.Transfer(ShipId, res, toShip: false, CargoStep.Current());
        var body = Ui.VBox(0);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(_view);
        // Ctrl-click path as named buttons (1 t each way): tests and scripted clicks use them.
        _precise = new Control { Visible = false };
        body.AddChild(_precise);
        Frame.SetContent(body);
        _view.SetLeftGoods(new GameSimulationView(Sim), Sim.Content.Goods.Select(g => g.Id));
        foreach (var good in Sim.Content.Goods)
        {
            var res = good.Id;
            var load = new Button { Name = $"load_{res}_1" };
            load.Pressed += () => Actions.Transfer(ShipId, res, toShip: true, 1);
            var unload = new Button { Name = $"unload_{res}_1" };
            unload.Pressed += () => Actions.Transfer(ShipId, res, toShip: false, 1);
            _precise.AddChild(load);
            _precise.AddChild(unload);
            _preciseButtons[res] = (load, unload);
        }

        _dock = Ui.Primary("Dock", () =>
        {
            if (_dockTarget != 0) Actions.DockShips([ShipId], _dockTarget, queue: false);
        }, key: null, icon: "anchor");
        _dock.Name = "DockButton";
        _dock.SetMeta(TransferView.KeepMeta, true);
        _dock.Tip = new TooltipSpec("Dock", "The ship sails to the Trading Post and docks. This replaces its current orders and pauses its route.");

        Frame.AddFooterLeft(CargoStep.Legend());
        _loadAll = Ui.Secondary("Load all", LoadAll);
        _loadAll.CustomMinimumSize = new Vector2(140, _loadAll.CustomMinimumSize.Y);
        _unloadAll = Ui.Primary("Unload all", UnloadAll, key: null, icon: "cargo");
        _unloadAll.CustomMinimumSize = new Vector2(260, _unloadAll.CustomMinimumSize.Y);
        Frame.AddFooterRight(_loadAll);
        Frame.AddFooterRight(_unloadAll);
        PrimaryButton = _unloadAll;
    }

    public override void Refresh()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || ship.OwnerId != Player)
        {
            Close();
            return;
        }
        var def = Sim.Content.FindShip(ship.DefId);
        var settlement = Actions.DockedSettlement(ShipId);
        var docked = settlement is not null;
        var cap = def?.SlotCapacity ?? 0;

        // Header and the not-docked message.
        _dockTarget = 0;
        string sub;
        if (settlement is not null) sub = $"{ship.Name}, docked at {settlement.Name}";
        else if (!ship.PathUnreachable && ship.Orders.FirstOrDefault() is { Kind: ShipOrderKind.DockAtSettlement } order)
        {
            var target = GameText.HarbourName(Sim, order.TargetId);
            sub = $"{ship.Name}, sailing to {target}";
            _view.ShowLeftMessage($"{ship.Name} is on the way to {target}.", "Goods can move as soon as the ship docks.");
        }
        else if (FleetText.NearestPort(Sim, ship, Player) is { } port)
        {
            _dockTarget = port.Id;
            sub = ship.DockedAtId != 0 ? $"{ship.Name}, at {GameText.HarbourName(Sim, ship.DockedAtId)}" : $"{ship.Name}, at sea";
            FleetWindow.SetText(_dock, $"Dock at {port.Name}");
            _view.ShowLeftMessage($"{ship.Name} is not at one of your Trading Posts.",
                "Dock to move goods. You can also right-click a Trading Post while the ship is selected.", _dock);
        }
        else
        {
            sub = $"{ship.Name}, at sea";
            _view.ShowLeftMessage("No Trading Post to dock at.", "Found a settlement with a Trading Post, then goods can move here.");
        }
        _dock.Visible = _dockTarget != 0;
        FleetWindow.SetText(_subtitle, sub);
        if (docked) _view.ShowLeftMessage(null);

        // Island side.
        _view.SetLeftHeader(settlement?.Name ?? "Island", docked ? "Click moves 10 t to the ship" : "");
        foreach (var good in Sim.Content.Goods)
        {
            var res = good.Id;
            var stock = settlement?.GetAmount(res) ?? 0;
            var possible = Actions.TransferAmount(ShipId, res, true, 10);
            var reason = !docked ? "Dock at one of your Trading Posts first."
                : possible > 0 ? null
                : stock <= 0 ? $"The island has no {good.Name}."
                : $"No free hold. A hold carries one good, up to {cap} t.";
            _view.UpdateLeft(res, docked && stock > 0, FleetText.Tons(stock), "", reason,
                new TooltipSpec($"Move {good.Name} to {ship.Name}", $"10 t go into the first free hold. A hold carries one good, up to {cap} t.", "Shift moves all, Ctrl moves 1 t."));
            var (load, unload) = _preciseButtons[res];
            load.Disabled = Actions.TransferAmount(ShipId, res, true, 1) <= 0;
            unload.Disabled = Actions.TransferAmount(ShipId, res, false, 1) <= 0;
        }

        // Ship side.
        var slots = def?.CargoSlots ?? ship.Cargo.Count;
        _view.SetHoldCount(slots);
        var used = ship.Cargo.Count(c => c.Resource is not null && c.Amount > 0);
        _view.SetRightHeader(ship.Name, $"{used} of {slots} holds used", docked ? "Click a hold to move 10 t to the island." : "");
        for (var i = 0; i < slots; i++)
        {
            var slot = i < ship.Cargo.Count ? ship.Cargo[i] : null;
            if (slot?.Resource is not { } res || slot.Amount <= 0)
            {
                _view.UpdateHold(i, null, "", 0, cap, "", null, null);
                continue;
            }
            var name = GameText.ResourceName(Sim, res);
            var reason = !docked ? "Dock at one of your Trading Posts first."
                : Actions.TransferAmount(ShipId, res, false, 10) > 0 ? null : $"The island storage for {name} is full.";
            _view.UpdateHold(i, res, name, slot.Amount, cap, "", reason,
                new TooltipSpec($"Move {name} to {settlement?.Name ?? "the island"}", "10 t go to the island storage.", "Shift moves all, Ctrl moves 1 t."));
        }

        // Footer.
        _loadAll.Visible = docked;
        _unloadAll.Visible = docked;
        if (!docked) return;
        FleetWindow.SetText(_unloadAll, $"Unload all to {settlement!.Name}");
        _unloadAll.DisabledReason = used == 0 ? "The hold is empty."
            : ship.Cargo.Any(c => c.Resource is { } r && c.Amount > 0 && Actions.TransferAmount(ShipId, r, false, UiActions.All) > 0) ? null
            : "The island storage is full for every good on board.";
        var plan = LoadAllGoods(ship, settlement);
        _loadAll.DisabledReason = plan.Reason;
        _loadAll.Tip = plan.Reason is null ? new TooltipSpec("Load all", $"Fills the free holds with {string.Join(", ", plan.Goods.Select(g => GameText.ResourceName(Sim, g)))}, " +
            "the goods the next route stop unloads.", "Keep amounts of the route still apply.") : null;
    }

    /// <summary>Beginner guide (DD-130): what to press next to load <paramref name="good"/> at settlement <paramref name="home"/>.</summary>
    internal (Control? Control, string Label) NextForLoading(string good, int home) =>
        Actions.DockedSettlement(ShipId)?.Id == home ? (_view.LeftRowOf(good), $"Click to load {GameText.ResourceName(Sim, good)}")
        : _dockTarget == home ? (_dock, "Dock first") : (null, "");

    private void UnloadAll()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship)) return;
        foreach (var res in ship.Cargo.Where(c => c.Resource is not null && c.Amount > 0).Select(c => c.Resource!).Distinct().ToList())
            if (Actions.TransferAmount(ShipId, res, false, UiActions.All) > 0) Actions.Transfer(ShipId, res, toShip: false, UiActions.All);
        Refresh();
    }

    private void LoadAll()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || Actions.DockedSettlement(ShipId) is not { } settlement) return;
        var plan = LoadAllGoods(ship, settlement);
        foreach (var (res, keep) in plan.Keep)
        {
            var amount = Actions.TransferAmount(ShipId, res, true, UiActions.All);
            amount = Math.Min(amount, Math.Max(0, settlement.GetAmount(res) - keep));
            if (amount > 0) Actions.Transfer(ShipId, res, toShip: true, amount);
        }
        Refresh();
    }

    /// <summary>Load all (New): the goods the next stop of the ship's route unloads, else the goods the route loads at
    /// this stop, with the route's keep amounts. Reason is null when at least one good can be loaded now.</summary>
    private (List<string> Goods, List<(string Resource, int Keep)> Keep, string? Reason) LoadAllGoods(ShipState ship, SettlementState here)
    {
        var none = (new List<string>(), new List<(string, int)>(), (string?)null);
        if (ship.TradeRouteId == 0 || !Sim.State.TradeRoutes.TryGetValue(ship.TradeRouteId, out var route) || route.Stops.Count == 0)
            return none with { Item3 = "Load all needs a route. It loads what the next stop unloads." };
        var index = route.Stops.FindIndex(s => s.TargetId == here.Id);
        if (ship.RouteStopIndex >= 0 && ship.RouteStopIndex < route.Stops.Count && route.Stops[ship.RouteStopIndex].TargetId == here.Id) index = ship.RouteStopIndex;
        if (index < 0) return none with { Item3 = $"{here.Name} is not a stop of {route.Name}." };
        var keep = new List<(string, int)>();
        var next = route.Stops[(index + 1) % route.Stops.Count];
        foreach (var ins in next.Instructions)
            if (ins.Action == CargoAction.Unload && keep.All(k => k.Item1 != ins.Resource))
            {
                var rule = route.Stops[index].Instructions.FirstOrDefault(i => i.Action == CargoAction.Load && i.Resource == ins.Resource);
                keep.Add((ins.Resource, rule?.MinSourceStock ?? 0));
            }
        if (keep.Count == 0)
            foreach (var ins in route.Stops[index].Instructions)
                if (ins.Action == CargoAction.Load && keep.All(k => k.Item1 != ins.Resource)) keep.Add((ins.Resource, ins.MinSourceStock));
        var goods = keep.Select(k => k.Item1).ToList();
        if (goods.Count == 0) return (goods, keep, "The route moves no goods from here.");
        var any = keep.Any(k => Math.Min(Actions.TransferAmount(ShipId, k.Item1, true, UiActions.All), here.GetAmount(k.Item1) - k.Item2) > 0);
        return (goods, keep, any ? null : "Nothing to load: no stock above the keep amount or no free hold.");
    }
}

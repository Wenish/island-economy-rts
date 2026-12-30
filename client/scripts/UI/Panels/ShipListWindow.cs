using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Ships tab of the <see cref="FleetWindow"/> (F01, DD-064 ship list): one row per own ship with name and
/// type, status pill with explanation, route and stop, cargo, health and upkeep. Click selects the ship, moves the
/// camera to it and closes the window, the crosshair only moves the camera, double click on the name renames.</summary>
public sealed partial class FleetWindow
{
    private const int ShipColumn = 268, StatusColumn = 220, RouteColumn = 200, CargoColumn = 280, HealthColumn = 160;

    private ScrollRegion _shipRows = null!;
    private KitLabel _shipCount = null!, _limitNote = null!, _noShips = null!;
    private readonly List<ShipRow> _rows = new();
    private string _shipKey = "";
    private int _pendingClose;
    private double _closeTimer;

    private Control BuildShipsPage()
    {
        var page = Ui.VBox(0);
        var head = Ui.HBox(37);
        _shipCount = Ui.Text("", TextStyle.BodyStrong);
        _shipCount.AddThemeFontOverride("font", UiFonts.Bold);
        _limitNote = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        head.AddChild(_shipCount);
        head.AddChild(_limitNote);
        page.AddChild(Ui.Pad(head, 12, 0, 12, 20));

        var header = Ui.HBox(0);
        header.CustomMinimumSize = new Vector2(0, 32);
        void Col(string text, int width)
        {
            var l = Ui.Overline(text, small: true);
            l.CustomMinimumSize = new Vector2(width, 0);
            l.SizeFlagsHorizontal = width == 0 ? SizeFlags.ExpandFill : SizeFlags.Fill;
            header.AddChild(l);
        }
        Col("Ship", ShipColumn);
        Col("Status", StatusColumn);
        Col("Route", RouteColumn);
        Col("Cargo", CargoColumn);
        Col("Health", HealthColumn);
        Col("Upkeep", 0);
        page.AddChild(Ui.Pad(header, 12, 0, 16, 0));
        page.AddChild(Ui.Divider());
        _shipRows = new ScrollRegion(6);
        page.AddChild(Ui.Pad(_shipRows, 0, 8, 0, 0));
        _shipRows.GetParent<Control>().SizeFlagsVertical = SizeFlags.ExpandFill;
        _noShips = Ui.Paragraph("You have no ships yet. Build one at a Shipyard, then it shows up here.", TextStyle.Body, UiTokens.Text2);
        _shipRows.Content.AddChild(Ui.Pad(_noShips, 16, 16, 16, 0));
        return page;
    }

    private void RefreshShips()
    {
        var own = Sim.State.Ships.Values.Where(s => s.OwnerId == Player).ToList();
        var key = string.Join(",", own.Select(s => s.Id));
        if (key != _shipKey)
        {
            _shipKey = key;
            foreach (var r in _rows) r.QueueFree();
            _rows.Clear();
            foreach (var s in own)
            {
                var row = new ShipRow(this, s.Id);
                _rows.Add(row);
                _shipRows.Content.AddChild(row);
            }
        }
        _noShips.GetParent<Control>().Visible = own.Count == 0;
        var limit = FleetRules.FleetLimit(Sim, Player);
        var queued = FleetRules.FleetCount(Sim, Player) - own.Count;
        SetText(_shipCount, $"Ships {own.Count} of {limit}");
        var booster = Sim.Content.Buildings.FirstOrDefault(b => b.FleetLimitBonus > 0)?.Name;
        var note = limit >= Sim.Content.Balance.FleetLimitMax ? $"Fleet limit {limit}, the most you can have."
            : booster is null ? $"Fleet limit {limit}." : $"Fleet limit {limit}. A {booster} raises it.";
        if (queued > 0) note += queued == 1 ? " One more ship is being built." : $" {queued} more ships are being built.";
        SetText(_limitNote, note);

        _idleShip = 0;
        foreach (var row in _rows)
        {
            if (!Sim.State.Ships.TryGetValue(row.ShipId, out var ship)) continue;
            row.Update(ship);
            if (_idleShip == 0 && ship.TradeRouteId == 0 && ship.Activity == ShipActivity.Idle && ship.Orders.Count == 0 && ship.SalePrice == 0)
                _idleShip = ship.Id;
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (_pendingClose == 0) return;
        _closeTimer -= delta;
        if (_closeTimer > 0) return;
        var id = _pendingClose;
        _pendingClose = 0;
        if (!Visible || !Sim.State.Ships.TryGetValue(id, out var ship)) return;
        Close();
        JumpTo(new Vector3((float)ship.X, 0, (float)ship.Y));
    }

    private void OnRowClicked(ShipRow row, bool doubleClick, bool onName)
    {
        if (doubleClick)
        {
            _pendingClose = 0;
            if (onName) row.StartRename();
            return;
        }
        Selection.SelectShip(row.ShipId);
        foreach (var r in _rows) r.SetSelected(r == row);
        // Wait a moment so a double click on the name can still rename instead of closing.
        _pendingClose = row.ShipId;
        _closeTimer = 0.3;
    }

    private void JumpToShip(int shipId)
    {
        if (Sim.State.Ships.TryGetValue(shipId, out var ship)) JumpTo(new Vector3((float)ship.X, 0, (float)ship.Y));
    }

    private void OpenShipRoute(int shipId)
    {
        if (Editor is null || !Sim.State.Ships.TryGetValue(shipId, out var ship) || ship.TradeRouteId == 0) return;
        _pendingClose = 0;
        EditRoute(ship.TradeRouteId);
    }

    private sealed partial class ShipRow : PanelContainer
    {
        public readonly int ShipId;
        private readonly FleetWindow _w;
        private readonly KitLabel _name, _type, _route, _health, _upkeep, _empty;
        private readonly LineEdit _rename;
        private readonly Control _nameBox;
        private readonly Pill _status;
        private readonly HBoxContainer _cargo;
        private readonly ThinBar _bar;
        private string _cargoKey = "";
        private bool _hover, _selected;

        public ShipRow(FleetWindow w, int shipId)
        {
            _w = w;
            ShipId = shipId;
            CustomMinimumSize = new Vector2(0, 66);
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            var h = Ui.HBox(0);
            h.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(h);

            var ship = Ui.HBox(14);
            ship.MouseFilter = MouseFilterEnum.Ignore;
            ship.CustomMinimumSize = new Vector2(ShipColumn, 0);
            var icon = Ui.Icon("fleet", 22, UiTokens.Text2);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            ship.AddChild(icon);
            var names = Ui.VBox(1);
            names.MouseFilter = MouseFilterEnum.Ignore;
            names.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _name = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
            _name.AddThemeFontOverride("font", UiFonts.Bold);
            _name.CustomMinimumSize = new Vector2(180, 0);
            _rename = Ui.Input("", "Ship name", 32);
            _rename.Visible = false;
            _rename.CustomMinimumSize = new Vector2(200, 28);
            _rename.TextSubmitted += Submit;
            _rename.FocusExited += () => _rename.Visible = false;
            _rename.GuiInput += e =>
            {
                if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
                {
                    _rename.AcceptEvent();
                    _rename.Visible = false;
                }
            };
            _rename.VisibilityChanged += () => _name.Visible = !_rename.Visible;
            _type = Ui.Text("", TextStyle.Caption, ellipsis: true);
            names.AddChild(_name);
            names.AddChild(_rename);
            names.AddChild(_type);
            _nameBox = names;
            ship.AddChild(names);
            h.AddChild(ship);

            _status = new Pill("", Tone.Neutral);
            h.AddChild(Cell(_status, StatusColumn));
            _route = Ui.Text("", TextStyle.Small, ellipsis: true);
            _route.MouseFilter = MouseFilterEnum.Stop;
            _route.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
                _route.AcceptEvent();
                Core.SoundFx.ControlClick();
                _w.OpenShipRoute(ShipId);
            };
            h.AddChild(Cell(_route, RouteColumn));
            _cargo = Ui.HBox(16);
            _cargo.MouseFilter = MouseFilterEnum.Ignore;
            _empty = Ui.Text("Empty hold", TextStyle.Small, UiTokens.Text3);
            h.AddChild(Cell(Ui.HBox(0, _cargo, _empty), CargoColumn));
            var health = Ui.VBox(6);
            health.MouseFilter = MouseFilterEnum.Ignore;
            _health = Ui.Text("", TextStyle.SmallStrong);
            _bar = new ThinBar(1, UiTokens.Success, 5) { CustomMinimumSize = new Vector2(120, 5), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
            health.AddChild(_health);
            health.AddChild(_bar);
            h.AddChild(Cell(health, HealthColumn));
            _upkeep = Ui.Text("", TextStyle.Small);
            var up = Cell(_upkeep, 0);
            up.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            h.AddChild(up);
            var go = Ui.IconBtn("goto", "Go to ship", () => _w.JumpToShip(ShipId), null, iconSize: 18);
            go.CustomMinimumSize = new Vector2(36, 36);
            go.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            go.Tip = new TooltipSpec("Go to ship", "Moves the camera to the ship. The list stays open.");
            h.AddChild(go);
            MouseEntered += () => { _hover = true; Paint(); };
            MouseExited += () => { _hover = false; Paint(); };
            Paint();
        }

        private static Control Cell(Control c, int width)
        {
            var box = new MarginContainer { CustomMinimumSize = new Vector2(width, 0), MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeConstantOverride("margin_right", 16);
            c.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            box.AddChild(c);
            return box;
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            Paint();
        }

        private void Paint() =>
            AddThemeStyleboxOverride("panel", UiStyles.Box(_selected || _hover ? UiTokens.Raised : Colors.Transparent, _selected ? UiTokens.LineStrong : null, 1, UiTokens.RadiusInput, 16, 0));

        public void Update(ShipState ship)
        {
            var sim = _w.Sim;
            var def = sim.Content.FindShip(ship.DefId);
            SetText(_name, ship.Name);
            SetText(_type, def?.Name ?? ship.DefId);
            var (text, tone, tip) = FleetText.Status(sim, ship);
            if (_status.Text != text) _status.Text = text;
            if (_status.Tone != tone) _status.Tone = tone;
            if (_status.Tip?.Body != tip.Body) _status.Tip = tip;

            var onRoute = ship.TradeRouteId != 0;
            SetText(_route, FleetText.Route(sim, ship));
            Ui.Tint(_route, onRoute ? UiTokens.Text2 : UiTokens.Text3);
            _route.MouseDefaultCursorShape = onRoute ? CursorShape.PointingHand : CursorShape.Arrow;
            _route.Tip = onRoute ? new TooltipSpec(_route.Text, "Click the route to edit it.") : null;

            var key = string.Join(",", ship.Cargo.Where(c => c.Resource is not null && c.Amount > 0).Select(c => c.Resource + c.Amount));
            if (key != _cargoKey)
            {
                _cargoKey = key;
                foreach (var c in _cargo.GetChildren()) c.QueueFree();
                var goods = ship.Cargo.Where(c => c.Resource is not null && c.Amount > 0).ToList();
                foreach (var slot in goods.Take(3))
                {
                    var item = Ui.HBox(6);
                    item.MouseFilter = MouseFilterEnum.Ignore;
                    var g = Ui.Goods(slot.Resource!, 24);
                    g.TooltipText = GameText.ResourceName(sim, slot.Resource!);
                    g.MouseFilter = MouseFilterEnum.Pass;
                    item.AddChild(g);
                    item.AddChild(Ui.Text(FleetText.Tons(slot.Amount), TextStyle.SmallStrong));
                    _cargo.AddChild(item);
                }
                if (goods.Count > 3) _cargo.AddChild(Ui.Text($"+{goods.Count - 3} more", TextStyle.Small, UiTokens.Text3));
                _empty.Visible = goods.Count == 0;
            }

            var frac = def is null || def.MaxHealth <= 0 ? 1f : Math.Clamp((float)ship.Health / def.MaxHealth, 0, 1);
            SetText(_health, $"{Mathf.RoundToInt(frac * 100)} %");
            Ui.Tint(_health, frac >= 0.75f ? UiTokens.Text : FleetText.Health(frac));
            _bar.Value = frac;
            _bar.Fill = FleetText.Health(frac);
            SetText(_upkeep, def is null ? "" : $"{def.UpkeepPerMinute:0.#} / min");
        }

        public void StartRename()
        {
            _rename.Text = _name.FullText;
            _rename.Visible = true;
            _rename.GrabFocus();
            _rename.SelectAll();
        }

        private void Submit(string text)
        {
            var name = text.Trim();
            if (name.Length > 0 && name != _name.FullText) _w.Actions.RenameShip(ShipId, name);
            _rename.Visible = false;
        }

        public override void _GuiInput(InputEvent e)
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb) return;
            AcceptEvent();
            Core.SoundFx.ControlClick();
            var onName = _nameBox.GetGlobalRect().HasPoint(mb.GlobalPosition);
            _w.OnRowClicked(this, mb.DoubleClick, onName);
        }
    }
}

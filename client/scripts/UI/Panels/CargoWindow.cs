using Godot;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Cargo transfer between the island inventory (left) and a ship docked at the player's Trading Post
/// (right): per good 1 / 10 / all in both directions. Buttons are only enabled while the ship is docked and the
/// amount is possible; clicks submit Load/UnloadCargoCommand via <see cref="UiActions.Transfer"/>.</summary>
public sealed partial class CargoWindow : UiWindow
{
    private static readonly int[] Steps = [UiActions.All, 10, 1];

    private sealed class Row
    {
        public required string Resource;
        public required Label Island, Ship;
        public required Button[] Unload, Load;
    }

    private readonly List<Row> _rows = new();
    private Label _status = null!, _shipCap = null!;

    private Button _dock = null!;
    private int _dockTarget;

    public int ShipId { get; private set; }

    public void OpenFor(int shipId)
    {
        ShipId = shipId;
        Open();
    }

    protected override void Build()
    {
        _status = Small();
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(420, 0);
        Body.AddChild(_status);
        _dock = SmallButton("", () =>
        {
            if (_dockTarget != 0) Actions.DockShips([ShipId], _dockTarget, queue: false);
        }, "Sail to the nearest own Trading Post and dock. Replaces current orders and suspends automatic trade.");
        _dock.Name = "DockButton";
        Body.AddChild(_dock);
        var grid = new GridContainer { Columns = 9 };
        grid.AddThemeConstantOverride("h_separation", 3);
        grid.AddThemeConstantOverride("v_separation", 3);
        Body.AddChild(grid);
        grid.AddChild(Heading("Island"));
        for (var i = 0; i < 3; i++) grid.AddChild(new Control());
        grid.AddChild(Heading("Good"));
        for (var i = 0; i < 3; i++) grid.AddChild(new Control());
        grid.AddChild(Heading("Ship"));
        foreach (var good in Sim.Content.Goods)
        {
            var res = good.Id;
            var island = Small();
            island.HorizontalAlignment = HorizontalAlignment.Right;
            island.CustomMinimumSize = new Vector2(44, 0);
            grid.AddChild(island);
            var unload = new Button[3];
            for (var i = 0; i < 3; i++)
            {
                var step = Steps[i];
                unload[i] = SmallButton(StepText(step, toShip: false), () => Actions.Transfer(ShipId, res, toShip: false, step), $"Unload {StepName(step)} to the island", 40);
                unload[i].Name = $"unload_{res}_{step}";
                grid.AddChild(unload[i]);
            }
            var name = Small(good.Name);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.CustomMinimumSize = new Vector2(80, 0);
            grid.AddChild(name);
            var load = new Button[3];
            for (var i = 0; i < 3; i++)
            {
                var step = Steps[2 - i];
                load[i] = SmallButton(StepText(step, toShip: true), () => Actions.Transfer(ShipId, res, toShip: true, step), $"Load {StepName(step)} onto the ship", 40);
                load[i].Name = $"load_{res}_{step}";
                grid.AddChild(load[i]);
            }
            var ship = Small();
            ship.CustomMinimumSize = new Vector2(44, 0);
            grid.AddChild(ship);
            _rows.Add(new Row { Resource = res, Island = island, Ship = ship, Unload = unload, Load = load });
        }
        _shipCap = Small("", Palette.UiTextDim);
        Body.AddChild(_shipCap);
    }

    private static string StepText(int step, bool toShip) => step == UiActions.All
        ? (toShip ? "All>" : "<All")
        : (toShip ? $"{step}>" : $"<{step}");

    private static string StepName(int step) => step == UiActions.All ? "as much as possible" : step.ToString();

    public override void Refresh()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || ship.OwnerId != Player)
        {
            Close();
            return;
        }
        var settlement = Actions.DockedSettlement(ShipId);
        Title = settlement is null ? $"Cargo: {ship.Name}" : $"Cargo: {settlement.Name} / {ship.Name}";
        _dockTarget = 0;
        if (settlement is not null)
            _status.Text = $"Docked at {settlement.Name}. Island storage {settlement.Capacity} per good.";
        else if (!ship.PathUnreachable && ship.Orders.FirstOrDefault() is { Kind: ShipOrderKind.DockAtSettlement } order)
            _status.Text = $"{GameText.Activity(ship.Activity)} · {GameText.HarbourName(Sim, order.TargetId)}. Transfers unlock when docked.";
        else if (NearestPort(ship) is { } port)
        {
            _dockTarget = port.Id;
            _dock.Text = $"Dock at {port.Name}";
            _status.Text = "Dock to transfer goods. You can also right-click a Trading Post with the ship selected.";
        }
        else
            _status.Text = "Found a settlement with a Trading Post to transfer goods.";
        _dock.Visible = _dockTarget != 0;
        _status.AddThemeColorOverride("font_color", settlement is null ? Palette.UiBad : Palette.UiTextDim);
        foreach (var row in _rows)
        {
            row.Island.Text = settlement is null ? "-" : settlement.GetAmount(row.Resource).ToString();
            row.Ship.Text = ship.CargoAmount(row.Resource).ToString();
            for (var i = 0; i < 3; i++)
            {
                row.Unload[i].Disabled = Actions.TransferAmount(ShipId, row.Resource, false, Steps[i]) <= 0;
                row.Load[i].Disabled = Actions.TransferAmount(ShipId, row.Resource, true, Steps[2 - i]) <= 0;
            }
        }
        var def = Sim.Content.FindShip(ship.DefId);
        var used = ship.Cargo.Count(c => c.Resource is not null);
        _shipCap.Text = def is null ? "" : $"Ship holds: {used}/{def.CargoSlots} slots used, {def.SlotCapacity} per slot";
    }

    private SettlementState? NearestPort(ShipState ship)
    {
        SettlementState? nearest = null;
        var best = double.PositiveInfinity;
        foreach (var port in Sim.State.Settlements.Values)
        {
            if (port.OwnerId != Player || !MaritimeRules.TryGetHarbour(Sim, port.Id, out var harbour)) continue;
            var dx = ship.X - harbour.DockX;
            var dy = ship.Y - harbour.DockY;
            var distanceSquared = dx * dx + dy * dy;
            if (distanceSquared >= best) continue;
            nearest = port;
            best = distanceSquared;
        }
        return nearest;
    }
}

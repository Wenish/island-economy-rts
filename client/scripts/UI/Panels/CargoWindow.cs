using Godot;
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
        _status.Text = settlement is null
            ? "The ship is not docked at your Trading Post: right-click your Trading Post with the ship selected."
            : $"Docked at {settlement.Name}. Island storage {settlement.Capacity} per good.";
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
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Neutral trader: stock and prices per good; with an own ship docked there, buy/sell 1 / 10 / max via
/// Buy/SellGoodsCommand. Opened from the ship panel (Trade) or by selecting the trader's pier.</summary>
public sealed partial class TraderWindow : UiWindow
{
    private static readonly int[] Steps = [1, 10, UiActions.All];

    private sealed class Row
    {
        public required string Resource;
        public required Label Stock, Ship;
        public required Button[] Buy, Sell;
    }

    private readonly List<Row> _rows = new();
    private Label _status = null!;
    private GridContainer _grid = null!;
    private int _builtFor;

    public int TraderId { get; private set; }
    public int ShipId { get; private set; }

    /// <summary>Opens for a trader; the ship is the given one or the first own ship docked there.</summary>
    public void OpenFor(int traderId, int shipId)
    {
        TraderId = traderId;
        ShipId = shipId;
        Open();
    }

    protected override void Build()
    {
        _status = Small();
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(420, 0);
        Body.AddChild(_status);
        _grid = new GridContainer { Columns = 11 };
        _grid.AddThemeConstantOverride("h_separation", 3);
        _grid.AddThemeConstantOverride("v_separation", 3);
        Body.AddChild(_grid);
    }

    private void BuildRows(TraderState trader)
    {
        _builtFor = trader.Id;
        ClearChildren(_grid);
        _rows.Clear();
        foreach (var h in new[] { "Good", "Stock", "Buy", "", "", "", "Sell", "", "", "", "Ship" }) _grid.AddChild(Heading(h));
        var def = Sim.Content.FindTrader(trader.DefId);
        if (def is null) return;
        foreach (var good in def.Goods)
        {
            var res = good.Resource;
            _grid.AddChild(Small(GameText.ResourceName(Sim, res)));
            var stock = Small();
            stock.CustomMinimumSize = new Vector2(40, 0);
            _grid.AddChild(stock);
            _grid.AddChild(Small($"{good.BuyPrice}c", new Color(1f, 0.86f, 0.45f)));
            var buy = new Button[3];
            for (var i = 0; i < 3; i++)
            {
                var step = Steps[i];
                buy[i] = SmallButton(step == UiActions.All ? "Max" : $"+{step}", () => Actions.Trade(ShipId, res, buy: true, step), $"Buy {(step == UiActions.All ? "as much as fits / you can afford" : step.ToString())}", 38);
                _grid.AddChild(buy[i]);
            }
            _grid.AddChild(Small(good.PlayerCanSell ? $"{good.SellPrice}c" : "-", new Color(1f, 0.86f, 0.45f)));
            var sell = new Button[3];
            for (var i = 0; i < 3; i++)
            {
                var step = Steps[i];
                sell[i] = SmallButton(step == UiActions.All ? "All" : $"-{step}", () => Actions.Trade(ShipId, res, buy: false, step), $"Sell {(step == UiActions.All ? "all" : step.ToString())}", 38);
                _grid.AddChild(sell[i]);
            }
            var ship = Small();
            ship.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(ship);
            _rows.Add(new Row { Resource = res, Stock = stock, Ship = ship, Buy = buy, Sell = sell });
        }
    }

    public override void Refresh()
    {
        if (!Sim.State.Traders.TryGetValue(TraderId, out var trader))
        {
            Close();
            return;
        }
        if (_builtFor != trader.Id) BuildRows(trader);
        if (Actions.DockedTrader(ShipId)?.Id != trader.Id)
        {
            ShipId = 0;
            foreach (var s in Sim.State.Ships.Values)
                if (s.OwnerId == Player && s.DockedAtId == trader.Id) { ShipId = s.Id; break; }
        }
        Sim.State.Ships.TryGetValue(ShipId, out var ship);
        var name = Sim.Content.FindTrader(trader.DefId)?.Name ?? "Trader";
        Title = ship is null ? name : $"{name} / {ship.Name}";
        _status.Text = ship is null
            ? "No ship of yours is docked here: select a ship and right-click the trader's pier."
            : $"Trading with {ship.Name}. Coins: {(Sim.State.Players.TryGetValue(Player, out var p) ? p.Treasury : 0):N0}";
        _status.AddThemeColorOverride("font_color", ship is null ? Palette.UiBad : Palette.UiTextDim);
        foreach (var row in _rows)
        {
            row.Stock.Text = trader.Stock.GetOrDefault(row.Resource).ToString();
            row.Ship.Text = ship is null ? "-" : ship.CargoAmount(row.Resource).ToString();
            for (var i = 0; i < 3; i++)
            {
                row.Buy[i].Disabled = ship is null || Actions.TradeAmount(ShipId, row.Resource, true, Steps[i]) <= 0;
                row.Sell[i].Disabled = ship is null || Actions.TradeAmount(ShipId, row.Resource, false, Steps[i]) <= 0;
            }
        }
    }
}

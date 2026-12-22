using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-061: trading with the offers of a foreign settlement an own ship is docked at (opened from the ship
/// panel). Shows only the offered goods with price and the amount possible now; buy/sell 1 / 10 / max via
/// BuyFromSettlement/SellToSettlement.</summary>
public sealed partial class ForeignTradeWindow : UiWindow
{
    private static readonly int[] Steps = [1, 10, UiActions.All];

    private sealed class Row
    {
        public required string Resource;
        public required Label Max, Ship;
        public required Button[] Trade;
    }

    private readonly List<Row> _rows = new();
    private Label _status = null!;
    private Button _diplomacy = null!;
    private GridContainer _grid = null!;
    private string _key = "";

    public event Action? OpenDiplomacy;

    public int ShipId { get; private set; }

    public void OpenFor(int shipId)
    {
        ShipId = shipId;
        _key = "";
        Open();
    }

    protected override void Build()
    {
        _status = Small();
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(420, 0);
        Body.AddChild(_status);
        _diplomacy = SmallButton("Open Diplomacy", () => OpenDiplomacy?.Invoke(), "Open Diplomacy to propose a Trade Agreement");
        _diplomacy.Visible = false;
        Body.AddChild(_diplomacy);
        _grid = new GridContainer { Columns = 8 };
        _grid.AddThemeConstantOverride("h_separation", 4);
        _grid.AddThemeConstantOverride("v_separation", 3);
        Body.AddChild(_grid);
    }

    private void BuildRows(SettlementState s)
    {
        ClearChildren(_grid);
        _rows.Clear();
        foreach (var h in new[] { "Good", "Offer", "Price", "Max", "", "", "", "Ship" }) _grid.AddChild(Heading(h));
        foreach (var o in s.TradeOffers)
        {
            var res = o.Resource;
            var shipBuys = o.Mode == TradeOfferMode.Sell;
            _grid.AddChild(Small(GameText.ResourceName(Sim, res)));
            _grid.AddChild(Small(shipBuys ? "Buy" : "Sell", shipBuys ? new Color(0.62f, 0.82f, 1f) : Palette.UiGood));
            _grid.AddChild(Small($"{o.Price}c", new Color(1f, 0.86f, 0.45f)));
            var max = Small();
            max.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(max);
            var buttons = new Button[3];
            for (var i = 0; i < 3; i++)
            {
                var step = Steps[i];
                var label = step == UiActions.All ? (shipBuys ? "Max" : "All") : (shipBuys ? $"+{step}" : $"-{step}");
                var tip = shipBuys ? $"Buy {(step == UiActions.All ? "as much as possible" : step.ToString())}" : $"Sell {(step == UiActions.All ? "as much as possible" : step.ToString())}";
                buttons[i] = SmallButton(label, () => Actions.OfferTrade(ShipId, res, step), tip, 38);
                _grid.AddChild(buttons[i]);
            }
            var ship = Small();
            ship.CustomMinimumSize = new Vector2(36, 0);
            _grid.AddChild(ship);
            _rows.Add(new Row { Resource = res, Max = max, Ship = ship, Trade = buttons });
        }
    }

    public override void Refresh()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || Actions.DockedForeignSettlement(ShipId) is not { } s)
        {
            Close();
            return;
        }
        var key = s.Id + ":" + string.Join(";", s.TradeOffers.Select(o => $"{o.Resource}:{o.Mode}:{o.Price}"));
        if (key != _key)
        {
            _key = key;
            BuildRows(s);
        }
        var owner = Sim.State.Players.TryGetValue(s.OwnerId, out var p) ? p.Name : "?";
        Title = $"{s.Name} ({owner}) / {ship.Name}";
        var coins = Sim.State.Players.TryGetValue(Player, out var me) ? me.Treasury : 0;
        var canTrade = DiplomacyRules.CanTrade(Sim, Player, s.OwnerId);
        _diplomacy.Visible = !canTrade;
        _status.Text = !canTrade
            ? "No trade agreement with this player. Propose a Trade Agreement in Diplomacy first."
            : s.TradeOffers.Count == 0
                ? "This Trading Post offers no goods."
                : $"Goods this island sells to you (Buy) or buys from you (Sell). Coins: {coins:N0}";
        _status.AddThemeColorOverride("font_color", (!canTrade || s.TradeOffers.Count == 0) ? Palette.UiBad : Palette.UiTextDim);
        foreach (var row in _rows)
        {
            var max = canTrade ? Actions.OfferTradeAmount(ShipId, row.Resource, UiActions.All) : 0;
            row.Max.Text = max.ToString();
            row.Ship.Text = ship.CargoAmount(row.Resource).ToString();
            foreach (var b in row.Trade) b.Disabled = max <= 0;
        }
    }
}

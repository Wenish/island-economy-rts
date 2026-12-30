using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Free Trader (F03 layout with prices): left the trader's goods with price and stock, click buys 10 t
/// (Shift as much as fits and you can pay, Ctrl 1 t); right the holds of the own ship docked there, click sells.
/// Drag and drop works both ways. Primary Sell all. Opened from the ship panel (Trade) or by selecting the pier;
/// without a docked ship it shows prices only. DD-100: goods traded recently also show their market rate.</summary>
public sealed partial class TraderWindow : UiWindow
{
    private TransferView _view = null!;
    private KitLabel _subtitle = null!, _coins = null!;
    private KitButton _sellAll = null!;
    private int _builtFor;

    public int TraderId { get; private set; }
    public int ShipId { get; private set; }

    protected override string WindowTitle => "Trade";
    protected override Vector2 DesignSize => new(1000, 680);
    protected override float DesignTop => 180;

    /// <summary>Opens for a trader; the ship is the given one or the first own ship docked there.</summary>
    public void OpenFor(int traderId, int shipId)
    {
        TraderId = traderId;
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
        _view = new TransferView("buy", "sell");
        _view.MoveLeftToShip += res => Actions.Trade(ShipId, res, buy: true, CargoStep.Current());
        _view.MoveShipToLeft += res => Actions.Trade(ShipId, res, buy: false, CargoStep.Current());
        Frame.SetContent(_view);

        var left = Ui.HBox(24);
        left.AddChild(CargoStep.Legend());
        _coins = Ui.Text("", TextStyle.Small);
        _coins.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        left.AddChild(_coins);
        Frame.AddFooterLeft(left);
        _sellAll = Ui.Primary("Sell all", SellAll, key: null, icon: "coin");
        _sellAll.CustomMinimumSize = new Vector2(240, _sellAll.CustomMinimumSize.Y);
        Frame.AddFooterRight(_sellAll);
        PrimaryButton = _sellAll;
    }

    public override void Refresh()
    {
        if (!Sim.State.Traders.TryGetValue(TraderId, out var trader) || Sim.Content.FindTrader(trader.DefId) is not { } def)
        {
            Close();
            return;
        }
        if (_builtFor != trader.Id)
        {
            _builtFor = trader.Id;
            _view.SetLeftGoods(new GameSimulationView(Sim), def.Goods.Select(g => g.Resource));
        }
        if (Actions.DockedTrader(ShipId)?.Id != trader.Id)
        {
            ShipId = 0;
            foreach (var s in Sim.State.Ships.Values)
                if (s.OwnerId == Player && s.DockedAtId == trader.Id) { ShipId = s.Id; break; }
        }
        Sim.State.Ships.TryGetValue(ShipId, out var ship);
        var name = GameText.TraderName(Sim, trader);
        var shipDef = ship is null ? null : Sim.Content.FindShip(ship.DefId);
        FleetWindow.SetText(_subtitle, ship is null ? $"{name}, no ship of yours docked" : $"{ship.Name}, docked at {name}");
        var treasury = Sim.State.Players.TryGetValue(Player, out var p) ? p.Treasury : 0;
        FleetWindow.SetText(_coins, $"Your coins {treasury:N0}");

        _view.SetLeftHeader(name, ship is null ? "Prices per t" : "Click buys 10 t");
        foreach (var good in def.Goods)
        {
            var res = good.Resource;
            var goodName = GameText.ResourceName(Sim, res);
            var stock = trader.Stock.GetOrDefault(res);
            var reason = ship is null ? "Dock a ship at the trader first."
                : Actions.TradeAmount(ShipId, res, true, 10) > 0 ? null
                : stock <= 0 ? $"The trader has no {goodName} left."
                : treasury < good.BuyPrice ? "Not enough coins."
                : "No free hold for it.";
            _view.UpdateLeft(res, true, FleetText.Tons(stock), $"{good.BuyPrice} coins per t{Market(res)}", reason,
                new TooltipSpec($"Buy {goodName}", $"10 t cost {good.BuyPrice * 10:N0} coins and go into the first free hold. {MarketText.Source(Sim, res)}", "Shift buys as much as fits, Ctrl buys 1 t."));
        }

        if (ship is null || shipDef is null)
        {
            _view.SetRightHeader("Your ship", "", "");
            _view.ShowRightMessage("No ship of yours is docked here.", "Select a ship and right-click the trader's harbour to dock, then buy and sell here.");
            _sellAll.Visible = false;
            return;
        }
        _view.ShowRightMessage(null);
        _view.SetHoldCount(shipDef.CargoSlots);
        var used = ship.Cargo.Count(c => c.Resource is not null && c.Amount > 0);
        _view.SetRightHeader(ship.Name, $"{used} of {shipDef.CargoSlots} holds used", "Click a hold to sell 10 t.");
        var total = 0;
        for (var i = 0; i < shipDef.CargoSlots; i++)
        {
            var slot = i < ship.Cargo.Count ? ship.Cargo[i] : null;
            if (slot?.Resource is not { } res || slot.Amount <= 0)
            {
                _view.UpdateHold(i, null, "", 0, shipDef.SlotCapacity, "", null, null);
                continue;
            }
            var goodName = GameText.ResourceName(Sim, res);
            var good = MaritimeRules.TraderGood(Sim, trader, res);
            var sells = good is { PlayerCanSell: true };
            var reason = !sells ? "The trader does not buy this." : Actions.TradeAmount(ShipId, res, false, 10) > 0 ? null : "The trader has no room for more.";
            _view.UpdateHold(i, res, goodName, slot.Amount, shipDef.SlotCapacity, (sells ? $"{good!.SellPrice} coins per t" : "Not bought here") + Market(res), reason,
                new TooltipSpec($"Sell {goodName}", (sells ? $"10 t bring {good!.SellPrice * 10:N0} coins. " : "The trader does not buy this good. ") + MarketText.Source(Sim, res), "Shift sells all, Ctrl sells 1 t."));
        }
        foreach (var res in ship.Cargo.Where(c => c.Resource is not null && c.Amount > 0).Select(c => c.Resource!).Distinct())
            if (MaritimeRules.TraderGood(Sim, trader, res) is { PlayerCanSell: true } g) total += Actions.TradeAmount(ShipId, res, false, UiActions.All) * g.SellPrice;
        _sellAll.Visible = true;
        FleetWindow.SetText(_sellAll, total > 0 ? $"Sell all for {total:N0} coins" : "Sell all");
        _sellAll.DisabledReason = total > 0 ? null : used == 0 ? "The hold is empty." : "Nothing on board that the trader buys.";
    }

    /// <summary>Second line with the market rate, only when there is one: the trader's own price is the line above.</summary>
    private string Market(string res) => MarketRules.Rate(Sim, res) is { } r ? $"\nMarket {r.Price}" : "";

    private void SellAll()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || Actions.DockedTrader(ShipId) is not { } trader) return;
        foreach (var res in ship.Cargo.Where(c => c.Resource is not null && c.Amount > 0).Select(c => c.Resource!).Distinct().ToList())
            if (MaritimeRules.TraderGood(Sim, trader, res) is { PlayerCanSell: true } && Actions.TradeAmount(ShipId, res, false, UiActions.All) > 0)
                Actions.Trade(ShipId, res, buy: false, UiActions.All);
        Refresh();
    }
}

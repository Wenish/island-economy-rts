using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-061: trading with the offers of a foreign Trading Post an own ship is docked at, in the F03 layout with
/// prices. Left: the goods the post sells, with price and how much it gives now, click buys 10 t (Shift max, Ctrl
/// 1 t). Right: the ship's holds, click sells into the post's buy offers. Primary Sell all. Without a trade agreement
/// it explains why and offers Diplomacy. DD-100: every price has the market rate or the Free Trader's price below it.</summary>
public sealed partial class ForeignTradeWindow : UiWindow
{
    private TransferView _view = null!;
    private KitLabel _subtitle = null!, _coins = null!;
    private KitButton _sellAll = null!, _diplomacy = null!;
    private string _key = "";

    public event Action? OpenDiplomacy;

    public int ShipId { get; private set; }

    protected override string WindowTitle => "Trade";
    protected override Vector2 DesignSize => new(1000, 680);
    protected override float DesignTop => 180;

    public void OpenFor(int shipId)
    {
        ShipId = shipId;
        _key = "";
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
        _view.MoveLeftToShip += res => Trade(res, buy: true);
        _view.MoveShipToLeft += res => Trade(res, buy: false);
        Frame.SetContent(_view);
        _diplomacy = Ui.Primary("Open Diplomacy", () => OpenDiplomacy?.Invoke(), key: null, icon: "diplomacy");
        _diplomacy.SetMeta(TransferView.KeepMeta, true);
        _diplomacy.Tip = new TooltipSpec("Open Diplomacy", "Propose a trade agreement. Once accepted, your ships trade with this post.");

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

    /// <summary>Buys from a sell offer or sells into a buy offer, only when the direction matches the offer.</summary>
    private void Trade(string res, bool buy)
    {
        if (Actions.DockedForeignSettlement(ShipId) is not { } s || TradeOfferRules.Find(s, res) is not { } offer) return;
        if ((offer.Mode == TradeOfferMode.Sell) != buy) return;
        Actions.OfferTrade(ShipId, res, CargoStep.Current());
    }

    public override void Refresh()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || Actions.DockedForeignSettlement(ShipId) is not { } s
            || Sim.Content.FindShip(ship.DefId) is not { } def)
        {
            Close();
            return;
        }
        var sells = s.TradeOffers.Where(o => o.Mode == TradeOfferMode.Sell).ToList();
        var buys = s.TradeOffers.Where(o => o.Mode == TradeOfferMode.Buy).ToList();
        var key = s.Id + ":" + string.Join(";", sells.Select(o => o.Resource));
        if (key != _key)
        {
            _key = key;
            _view.SetLeftGoods(new GameSimulationView(Sim), sells.Select(o => o.Resource));
        }
        var owner = Sim.State.Players.TryGetValue(s.OwnerId, out var p) ? p.Name : "another player";
        FleetWindow.SetText(_subtitle, $"{ship.Name}, docked at {s.Name}, {owner}");
        var coins = Sim.State.Players.TryGetValue(Player, out var me) ? me.Treasury : 0;
        FleetWindow.SetText(_coins, $"Your coins {coins:N0}");
        var canTrade = DiplomacyRules.CanTrade(Sim, Player, s.OwnerId);

        var buyNote = buys.Count == 0 ? "Buys nothing" : "Buys " + string.Join(", ", buys.Select(o => $"{GameText.ResourceName(Sim, o.Resource)} {o.Price}"));
        _view.SetLeftHeader(s.Name, buyNote);
        if (!canTrade)
            _view.ShowLeftMessage($"No trade agreement with {owner}.", "Without an agreement this post neither sells to you nor buys from you.", _diplomacy);
        else if (sells.Count == 0)
            _view.ShowLeftMessage($"{s.Name} sells nothing right now.", buys.Count == 0 ? "It has no offers at all." : "It buys goods. Sell them from your holds on the right.");
        else _view.ShowLeftMessage(null);
        foreach (var o in sells)
        {
            var name = GameText.ResourceName(Sim, o.Resource);
            var max = canTrade ? Actions.OfferTradeAmount(ShipId, o.Resource, UiActions.All) : 0;
            var reason = !canTrade ? "No trade agreement." : max > 0 ? null : "Nothing left to buy, not enough coins or no free hold.";
            _view.UpdateLeft(o.Resource, true, $"{max} t", $"{o.Price} coins per t\n{MarketText.Short(Sim, o.Resource, TradeOfferMode.Sell)}", reason,
                new TooltipSpec($"Buy {name}", $"10 t cost {o.Price * 10:N0} coins. {s.Name} sells up to {max} t now. {MarketText.Source(Sim, o.Resource)} {MarketText.Trader(Sim, o.Resource)}", "Shift buys as much as possible, Ctrl buys 1 t."));
        }

        _view.SetHoldCount(def.CargoSlots);
        var used = ship.Cargo.Count(c => c.Resource is not null && c.Amount > 0);
        _view.SetRightHeader(ship.Name, $"{used} of {def.CargoSlots} holds used", "Click a hold to sell 10 t.");
        var total = 0;
        for (var i = 0; i < def.CargoSlots; i++)
        {
            var slot = i < ship.Cargo.Count ? ship.Cargo[i] : null;
            if (slot?.Resource is not { } res || slot.Amount <= 0)
            {
                _view.UpdateHold(i, null, "", 0, def.SlotCapacity, "", null, null);
                continue;
            }
            var name = GameText.ResourceName(Sim, res);
            var offer = buys.FirstOrDefault(o => o.Resource == res);
            var room = canTrade && offer is not null ? Actions.OfferTradeAmount(ShipId, res, UiActions.All) : 0;
            var reason = !canTrade ? "No trade agreement." : offer is null ? $"{s.Name} does not buy {name}." : room > 0 ? null : "It wants no more right now.";
            _view.UpdateHold(i, res, name, slot.Amount, def.SlotCapacity, (offer is null ? "Not bought here" : $"{offer.Price} coins per t") + "\n" + MarketText.Short(Sim, res, TradeOfferMode.Buy), reason,
                new TooltipSpec($"Sell {name}", (offer is null ? $"{s.Name} has no buy offer for {name}." : $"10 t bring {offer.Price * 10:N0} coins. It takes up to {room} t now.")
                    + $" {MarketText.Source(Sim, res)} {MarketText.Trader(Sim, res)}", "Shift sells all, Ctrl sells 1 t."));
        }
        foreach (var o in buys)
            if (canTrade && ship.CargoAmount(o.Resource) > 0) total += Actions.OfferTradeAmount(ShipId, o.Resource, UiActions.All) * o.Price;
        _sellAll.Visible = canTrade;
        FleetWindow.SetText(_sellAll, total > 0 ? $"Sell all for {total:N0} coins" : "Sell all");
        _sellAll.DisabledReason = total > 0 ? null : used == 0 ? "The hold is empty." : $"Nothing on board that {s.Name} buys.";
    }

    private void SellAll()
    {
        if (!Sim.State.Ships.TryGetValue(ShipId, out var ship) || Actions.DockedForeignSettlement(ShipId) is not { } s) return;
        foreach (var o in s.TradeOffers.Where(o => o.Mode == TradeOfferMode.Buy).ToList())
            if (ship.CargoAmount(o.Resource) > 0 && Actions.OfferTradeAmount(ShipId, o.Resource, UiActions.All) > 0)
                Actions.OfferTrade(ShipId, o.Resource, UiActions.All);
        Refresh();
    }
}

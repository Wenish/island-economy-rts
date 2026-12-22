using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Natives;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-083 native village: fixed exchange rate, barter credit, friendship, the village's demand and stock,
/// and the barter actions (deliver cloth or alcohol, pick up the tribe's good, ask the tribe to move). Every action
/// needs an own ship (coastal chief hut) or market cart next to the chief hut; the window uses the selected one if it
/// qualifies, else the first that does. Opened from the chief hut.</summary>
public sealed partial class NativeVillageWindow : UiWindow
{
    private static readonly int[] Amounts = [1, 5, 10];

    private int _tribeId;
    private RichTextLabel _info = null!;
    private VBoxContainer _deliver = null!;
    private Button[] _pickup = [];
    private Button _relocate = null!;
    private readonly StringBuilder _sb = new();
    private string _deliverKey = "";
    private readonly List<(string Resource, Label Need, Button[] Buttons)> _deliverRows = [];

    public void OpenFor(int tribeId)
    {
        _tribeId = tribeId;
        _deliverKey = "";
        Open();
        Refresh();
    }

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(400, 0) };
        _info.AddThemeFontSizeOverride("normal_font_size", 14);
        Body.AddChild(_info);

        Body.AddChild(Heading("Deliver"));
        _deliver = new VBoxContainer();
        _deliver.AddThemeConstantOverride("separation", 2);
        Body.AddChild(_deliver);

        Body.AddChild(Heading("Pick up"));
        var pickRow = new HBoxContainer();
        pickRow.AddThemeConstantOverride("separation", 6);
        _pickup = new Button[Amounts.Length];
        for (var i = 0; i < Amounts.Length; i++)
        {
            var amount = Amounts[i];
            _pickup[i] = SmallButton($"Pick up {amount}", () =>
            {
                if (Vehicle() is { } v) Actions.PickUpFromNatives(v.Kind, v.Id, _tribeId, amount);
            });
            pickRow.AddChild(_pickup[i]);
        }
        Body.AddChild(pickRow);

        Body.AddChild(Heading("Relocation"));
        _relocate = SmallButton("Ask the tribe to move", () =>
        {
            if (Vehicle() is { } v) Actions.RequestNativeRelocation(v.Kind, v.Id, _tribeId);
        });
        Body.AddChild(_relocate);
    }

    private readonly record struct BarterVehicle(TradeVehicle Kind, int Id, string Name, List<CargoSlot> Cargo, int SlotCapacity);

    /// <summary>The vehicle the barter goes through: the selected own ship or market cart if it is in range, else the
    /// lowest-id ship, then the lowest-id cart that is.</summary>
    private BarterVehicle? Vehicle()
    {
        if (Sim.State.FindNativeTribe(_tribeId) is not { } tribe
            || !Sim.State.Buildings.TryGetValue(tribe.ChiefHutBuildingId, out var hut)) return null;
        BarterVehicle? Try(TradeVehicle kind, int id, string name) =>
            NativeTradeRules.CheckVehicle(Sim, Player, kind, id, tribe, hut, out var cargo, out var cap).Success
                ? new BarterVehicle(kind, id, name, cargo, cap) : null;
        if (Selection.ShipId != 0 && Sim.State.Ships.TryGetValue(Selection.ShipId, out var sel) && Try(TradeVehicle.Ship, sel.Id, sel.Name) is { } s)
            return s;
        if (Selection.MarketCartId != 0 && Try(TradeVehicle.MarketCart, Selection.MarketCartId, "Market cart") is { } c)
            return c;
        foreach (var ship in Sim.State.Ships.Values)
            if (ship.OwnerId == Player && Try(TradeVehicle.Ship, ship.Id, ship.Name) is { } v) return v;
        foreach (var cart in Sim.State.MarketCarts.Values)
            if (cart.OwnerId == Player && Try(TradeVehicle.MarketCart, cart.Id, "Market cart") is { } v) return v;
        return null;
    }

    private string NoVehicleReason(NativeTribeState tribe) => tribe.Coastal
        ? "Bring an own ship or market cart next to the chief hut"
        : "The chief hut is inland: bring an own market cart next to it";

    public override void Refresh()
    {
        if (Sim.State.FindNativeTribe(_tribeId) is not { } tribe || tribe.Status == NativeTribeStatus.Destroyed)
        {
            Close();
            return;
        }
        Title = tribe.Name;
        var relation = tribe.FindRelation(Player);
        var vehicle = Vehicle();
        var offer = NativeView.GoodName(Sim, tribe.OfferResource);
        var trade = Sim.Content.Natives.Trade;

        _sb.Clear();
        _sb.Append("[color=").Append(NativeView.TribeColor(Sim).Lightened(0.3f).ToHtml(false)).Append(']')
            .Append(NativeView.RelationStatus(Sim, tribe, Player)).Append("[/color]");
        if (NativeView.NextTierProgress(Sim, tribe, Player) is { } next)
            _sb.Append(" · ").Append(Fmt(next.Tons)).Append('/').Append(Fmt(next.Next)).Append(" t traded to the next level");
        _sb.Append('\n');
        if (NativeVillageRules.Village(Sim.State, tribe) is { } village)
            _sb.Append("Village: ").Append(NativeVillageRules.Huts(Sim.State, village).Count()).Append(" huts, ")
                .Append(tribe.Workforce).Append(" natives\n");
        _sb.Append("Offers ").Append(offer).Append(": ").Append(NativeTradeRules.Offer(Sim, tribe)).Append(" t in stock\n");
        _sb.Append("Rate: 1 t ").Append(string.Join(" or ", trade.AcceptedGoods.Select(g => NativeView.GoodName(Sim, g))))
            .Append(" → ").Append(NativeTradeRules.CreditPerTon(Sim, relation).ToString("0.##")).Append(" t ").Append(offer).Append('\n');
        _sb.Append("Your credit: ").Append((relation?.Credit ?? 0).ToString("0.##")).Append(" t ").Append(offer).Append('\n');
        if (!tribe.Coastal) _sb.Append("[color=#c8c0a8]Inland chief hut: barter by market cart only.[/color]\n");
        if (relation?.AtWar == true)
            _sb.Append("[color=#f0907a]You are at war with this tribe: no barter.[/color]\n");
        else if (tribe.Status == NativeTribeStatus.Relocating)
            _sb.Append("[color=#f0c070]The tribe is moving to a new site.[/color]\n");
        _sb.Append(vehicle is { } v ? $"Trading through: {v.Name}" : $"[color=#f0907a]{NoVehicleReason(tribe)}.[/color]");
        _info.Text = _sb.ToString();

        RefreshDeliver(tribe, vehicle);

        var free = vehicle is { } pv ? MaritimeRules.FreeCargoSpace(pv.Cargo, pv.SlotCapacity, tribe.OfferResource) : 0;
        for (var i = 0; i < _pickup.Length; i++)
            SetCheck(_pickup[i], vehicle is { } p ? new PickUpFromNativesCommand(p.Kind, p.Id, tribe.Id, Amounts[i]) : null,
                $"Load {Amounts[i]} t {offer} from your credit (fits: {free} t)", NoVehicleReason(tribe));

        var relocation = Sim.Content.Natives.Relocation;
        var tiers = trade.FriendshipTiers;
        var tierName = tiers.Count == 0 ? "" : tiers[Math.Clamp(relocation.MinFriendshipTier, 0, tiers.Count - 1)].Name;
        var cost = string.Join(", ", relocation.Cost.Select(c => $"{c.Amount} {NativeView.GoodName(Sim, c.Resource)}"));
        _relocate.Text = $"Ask the tribe to move ({cost})";
        SetCheck(_relocate, vehicle is { } r ? new RequestNativeRelocationCommand(r.Kind, r.Id, tribe.Id) : null,
            $"Pay {cost} from the cargo: the tribe rebuilds on a free site and frees this land (needs level {tierName})",
            NoVehicleReason(tribe));
    }

    private void RefreshDeliver(NativeTribeState tribe, BarterVehicle? vehicle)
    {
        var goods = Sim.Content.Natives.Trade.AcceptedGoods;
        var key = string.Join(";", goods);
        if (key != _deliverKey)
        {
            _deliverKey = key;
            ClearChildren(_deliver);
            _deliverRows.Clear();
            foreach (var good in goods)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 6);
                var need = Small();
                need.CustomMinimumSize = new Vector2(190, 0);
                row.AddChild(need);
                var buttons = new Button[Amounts.Length];
                for (var i = 0; i < Amounts.Length; i++)
                {
                    var amount = Amounts[i];
                    var resource = good;
                    buttons[i] = SmallButton($"Give {amount}", () =>
                    {
                        if (Vehicle() is { } v) Actions.DeliverToNatives(v.Kind, v.Id, _tribeId, resource, amount);
                    });
                    row.AddChild(buttons[i]);
                }
                _deliver.AddChild(row);
                _deliverRows.Add((good, need, buttons));
            }
        }
        var relation = tribe.FindRelation(Player);
        foreach (var (resource, need, buttons) in _deliverRows)
        {
            var demand = NativeVillageRules.Demand(Sim, tribe, resource);
            var coverage = NativeVillageRules.Coverage(Sim, tribe, resource);
            need.Text = $"{NativeView.GoodName(Sim, resource)}: needs {demand} t ({coverage:P0} covered)";
            for (var i = 0; i < buttons.Length; i++)
                SetCheck(buttons[i], vehicle is { } v ? new DeliverToNativesCommand(v.Kind, v.Id, tribe.Id, resource, Amounts[i]) : null,
                    $"Give {Amounts[i]} t: +{NativeTradeRules.CreditFor(Sim, relation, Amounts[i]):0.##} t {NativeView.GoodName(Sim, tribe.OfferResource)} credit",
                    NoVehicleReason(tribe));
        }
    }

    private void SetCheck(Button button, IGameCommand? command, string okTooltip, string missing)
    {
        if (command is null)
        {
            button.Disabled = true;
            button.TooltipText = missing;
            return;
        }
        var check = Sim.Validate(Player, command);
        button.Disabled = !check.Success;
        button.TooltipText = check.Success ? okTooltip : GameText.Rejection(check.Reason, check.Detail);
    }
}

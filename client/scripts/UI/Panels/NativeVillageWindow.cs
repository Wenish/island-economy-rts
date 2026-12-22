using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Natives;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-083 native village in the D01 window style: standing and friendship with the next level, barter credit
/// and the village stock, one row per accepted good (Give 1, 5, 10), pick up from the credit and the paid request to
/// move the village. The brass primary is the next barter step (give everything the village takes, then pick up
/// everything the credit and the hold allow) and says why when nothing is possible. Every action needs an own ship
/// (coastal chief hut) or market cart next to the chief hut: the selected one if it qualifies, else the first one.
/// Opened from the chief hut or the diplomacy window.</summary>
public sealed partial class NativeVillageWindow : UiWindow
{
    private static readonly int[] Amounts = [1, 5, 10];

    private int _tribeId;
    private WindowFrame _frame = null!;
    private Pill _standing = null!;
    private KitLabel _subtitle = null!, _tierTitle = null!, _tierProgress = null!, _rate = null!;
    private ThinBar _tierBar = null!;
    private KitLabel _credit = null!, _stock = null!, _vehicle = null!, _warning = null!;
    private TextureRect _vehicleIcon = null!;
    private VBoxContainer _deliver = null!;
    private string _deliverKey = "";
    private readonly List<(string Resource, TextureRect Icon, KitLabel Need, KitLabel Carried, KitButton[] Buttons)> _deliverRows = [];
    private TextureRect _pickIcon = null!;
    private KitLabel _pickName = null!, _pickInfo = null!;
    private KitButton[] _pickup = [];
    private KitLabel _moveText = null!;
    private KitButton _move = null!;
    private KitButton _primary = null!;
    private KitLabel _primaryReason = null!;
    private Action? _primaryAction;

    public void OpenFor(int tribeId)
    {
        _tribeId = tribeId;
        _deliverKey = "";
        Open();
        Refresh();
    }

    protected override void Build()
    {
        _frame = WindowChrome.Apply(this, Body, "Native village", null, new Vector2(760, 680));
        foreach (var side in new[] { "margin_top", "margin_bottom" }) _frame.Body.AddThemeConstantOverride(side, 0);
        foreach (var side in new[] { "margin_left", "margin_right" }) _frame.Body.AddThemeConstantOverride(side, 0);

        var col = Ui.VBox(0);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        var scroll = new ScrollRegion(0);
        var pad = Ui.Pad(scroll, UiTokens.WindowPadding, 20, UiTokens.WindowPadding, 12);
        pad.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(pad);
        var c = scroll.Content;

        // Status line.
        var head = Ui.HBox(12);
        _standing = Ui.Status("Friend", Tone.Success);
        head.AddChild(_standing);
        _subtitle = Ui.Text("", TextStyle.Small, UiTokens.Text2, ellipsis: true);
        head.AddChild(_subtitle);
        c.AddChild(head);

        // Friendship.
        Section(c, out _tierTitle, false);
        var tierRow = Ui.HBox(12);
        _tierBar = new ThinBar(0, UiTokens.Success, 5) { CustomMinimumSize = new Vector2(240, 5) };
        tierRow.AddChild(_tierBar);
        _tierProgress = Ui.Text("", TextStyle.Secondary, UiTokens.Text2, ellipsis: true);
        tierRow.AddChild(_tierProgress);
        c.AddChild(tierRow);
        c.AddChild(Ui.Gap(0, 6));
        _rate = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
        c.AddChild(_rate);

        // Barter.
        Section(c, out var barterTitle, true);
        barterTitle.Text = "Barter";
        var facts = Ui.HBox(24);
        _credit = Ui.Text("", TextStyle.Secondary, UiTokens.Text);
        _stock = Ui.Text("", TextStyle.Secondary, UiTokens.Text);
        facts.AddChild(Fact("Your credit", _credit, new TooltipSpec("Barter credit", "Goods you have paid for and can still pick up at the chief hut.")));
        facts.AddChild(Fact("Village stock", _stock, new TooltipSpec("Village stock", "What the village can hand out now.")));
        c.AddChild(facts);
        c.AddChild(Ui.Gap(0, 10));
        var vehicleRow = Ui.HBox(8);
        _vehicleIcon = Ui.Icon("fleet", 16, UiTokens.Text2);
        _vehicleIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        vehicleRow.AddChild(_vehicleIcon);
        _vehicle = Ui.Text("", TextStyle.Small, UiTokens.Text2, ellipsis: true);
        vehicleRow.AddChild(_vehicle);
        c.AddChild(vehicleRow);
        _warning = Ui.Paragraph("", TextStyle.Small, UiTokens.Warning);
        c.AddChild(_warning);
        c.AddChild(Ui.Gap(0, 8));
        _deliver = Ui.VBox(4);
        c.AddChild(_deliver);

        var pickRow = Ui.HBox(12);
        pickRow.CustomMinimumSize = new Vector2(0, 48);
        _pickIcon = Ui.Goods("tobacco", 28);
        _pickIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        pickRow.AddChild(_pickIcon);
        var pickText = Ui.VBox(0);
        pickText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        pickText.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _pickName = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
        _pickInfo = Ui.Text("", TextStyle.Small, UiTokens.Text3, ellipsis: true);
        pickText.AddChild(_pickName);
        pickText.AddChild(_pickInfo);
        pickRow.AddChild(pickText);
        _pickup = new KitButton[Amounts.Length];
        for (var i = 0; i < Amounts.Length; i++)
        {
            var amount = Amounts[i];
            _pickup[i] = AmountButton($"Take {amount}", () => PickUp(amount));
            pickRow.AddChild(_pickup[i]);
        }
        c.AddChild(pickRow);

        // Relocation.
        Section(c, out var moveTitle, true);
        moveTitle.Text = "Move the village";
        var moveRow = Ui.HBox(16);
        _moveText = Ui.Paragraph("", TextStyle.Small, UiTokens.Text2);
        moveRow.AddChild(_moveText);
        _move = WindowChrome.NoFocus(Ui.Btn("Ask to move", ButtonKind.Secondary, ConfirmMove, size: ButtonSize.Compact));
        _move.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        moveRow.AddChild(_move);
        c.AddChild(moveRow);

        // Footer: the next barter step.
        col.AddChild(Ui.Divider());
        var footer = Ui.HBox(UiTokens.S12);
        _primary = WindowChrome.NoFocus(Ui.Btn("Give goods", ButtonKind.Primary, () => _primaryAction?.Invoke(), "Enter", "trade"));
        _primary.CustomMinimumSize = new Vector2(220, _primary.CustomMinimumSize.Y);
        footer.AddChild(_primary);
        _primaryReason = Ui.Reason("");
        _primaryReason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _primaryReason.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        footer.AddChild(_primaryReason);
        col.AddChild(Ui.Pad(footer, UiTokens.WindowPadding, 16, UiTokens.WindowPadding, 16));
        _frame.SetContent(col);
    }

    public override void _UnhandledKeyInput(InputEvent e) => WindowChrome.HandleEnter(this, e, _primary);

    private static void Section(VBoxContainer c, out KitLabel title, bool divider)
    {
        if (divider)
        {
            c.AddChild(Ui.Gap(0, 16));
            c.AddChild(Ui.Divider());
            c.AddChild(Ui.Gap(0, 16));
        }
        else c.AddChild(Ui.Gap(0, 20));
        title = Ui.Overline("", true);
        c.AddChild(title);
        c.AddChild(Ui.Gap(0, 8));
    }

    private static Control Fact(string label, KitLabel value, TooltipSpec tip)
    {
        var row = new TipRow(tip, 8);
        row.AddChild(Ui.Text(label, TextStyle.Small, UiTokens.Text3));
        value.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        row.AddChild(value);
        return row;
    }

    private static KitButton AmountButton(string text, Action onPressed)
    {
        var b = WindowChrome.NoFocus(Ui.Btn(text, ButtonKind.Secondary, onPressed, size: ButtonSize.Compact));
        b.CustomMinimumSize = new Vector2(76, UiTokens.ButtonHeightCompact);
        b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return b;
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
        foreach (var ship in Sim.State.Ships.Values.OrderBy(x => x.Id))
            if (ship.OwnerId == Player && Try(TradeVehicle.Ship, ship.Id, ship.Name) is { } v) return v;
        foreach (var cart in Sim.State.MarketCarts.Values.OrderBy(x => x.Id))
            if (cart.OwnerId == Player && Try(TradeVehicle.MarketCart, cart.Id, "Market cart") is { } v) return v;
        return null;
    }

    private static string NoVehicleReason(NativeTribeState tribe) => tribe.Coastal
        ? "Bring an own ship or market cart next to the chief hut."
        : "The chief hut is inland. Bring an own market cart next to it.";

    private static int Carried(BarterVehicle v, string resource)
    {
        var total = 0;
        foreach (var slot in v.Cargo)
            if (slot.Resource == resource) total += slot.Amount;
        return total;
    }

    private void Deliver(string resource, int amount)
    {
        if (Vehicle() is { } v) Actions.DeliverToNatives(v.Kind, v.Id, _tribeId, resource, amount);
        Refresh();
    }

    private void PickUp(int amount)
    {
        if (Vehicle() is { } v) Actions.PickUpFromNatives(v.Kind, v.Id, _tribeId, amount);
        Refresh();
    }

    public override void Refresh()
    {
        if (Sim.State.FindNativeTribe(_tribeId) is not { } tribe || tribe.Status == NativeTribeStatus.Destroyed)
        {
            Close();
            return;
        }
        Title = tribe.Name;
        _frame.Title = tribe.Name;
        var relation = tribe.FindRelation(Player);
        var vehicle = Vehicle();
        var offer = DiplomacyText.Good(Sim, tribe.OfferResource);
        var atWar = relation?.AtWar == true;

        var (standing, tone) = DiplomacyText.NativeStanding(Sim, tribe, Player);
        _standing.Text = standing;
        _standing.Tone = tone;
        var island = Sim.Map.GetIsland(tribe.IslandId)?.Name;
        var huts = NativeVillageRules.Village(Sim.State, tribe) is { } village ? NativeVillageRules.Huts(Sim.State, village).Count() : 0;
        _subtitle.Text = $"Village{(island is null ? "" : $" on {island}")}. {huts} hut{(huts == 1 ? "" : "s")}, {tribe.Workforce} natives. Trades {offer} for {DiplomacyText.AcceptedGoods(Sim)}.";

        var tier = NativeTradeRules.FriendshipTier(Sim, relation);
        _tierTitle.Text = $"Friendship: {DiplomacyText.Tier(Sim, tier)}";
        if (NativeView.NextTierProgress(Sim, tribe, Player) is { } next)
        {
            _tierBar.Visible = true;
            _tierBar.Value = (float)(next.Tons / Math.Max(1, next.Next));
            _tierProgress.Text = $"{DiplomacyText.Tons(next.Tons)} of {DiplomacyText.Tons(next.Next)} traded to become {DiplomacyText.Tier(Sim, tier + 1)}";
        }
        else
        {
            _tierBar.Visible = false;
            _tierProgress.Text = "Highest friendship reached.";
        }
        _rate.Text = $"Each ton of {DiplomacyText.AcceptedGoods(Sim)} you give earns {NativeTradeRules.CreditPerTon(Sim, relation):0.##} t {offer} at this level. Friendship grows with every ton you trade.";

        _credit.Text = $"{DiplomacyText.Tons(relation?.Credit ?? 0)} {offer}";
        _stock.Text = $"{DiplomacyText.Tons(NativeTradeRules.Offer(Sim, tribe))} {offer}";
        _vehicleIcon.Visible = vehicle is not null;
        _vehicle.Visible = vehicle is not null;
        if (vehicle is { } tv)
            _vehicle.Text = $"Trading through {(tv.Kind == TradeVehicle.Ship ? "the ship " : "")}{tv.Name}";
        _warning.Text = atWar ? "You are at war with this tribe. They do not trade with you."
            : tribe.Status == NativeTribeStatus.Relocating ? "The tribe is moving to a new site. Barter still works until they leave."
            : vehicle is null ? NoVehicleReason(tribe) : "";
        _warning.Visible = _warning.Text.Length > 0;

        RefreshDeliver(tribe, relation, vehicle, atWar);
        RefreshPickup(tribe, relation, vehicle, atWar, offer);
        RefreshMove(tribe, vehicle, atWar);
        RefreshPrimary(tribe, relation, vehicle, atWar, offer);
    }

    private void RefreshDeliver(NativeTribeState tribe, NativeRelationState? relation, BarterVehicle? vehicle, bool atWar)
    {
        var goods = NativeTradeRules.Def(Sim).AcceptedGoods;
        var key = string.Join(";", goods);
        if (key != _deliverKey)
        {
            _deliverKey = key;
            WindowChrome.Clear(_deliver);
            _deliverRows.Clear();
            foreach (var good in goods)
            {
                var row = Ui.HBox(12);
                row.CustomMinimumSize = new Vector2(0, 48);
                var icon = Ui.Goods(good, 28);
                icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(icon);
                var text = Ui.VBox(0);
                text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                var need = Ui.Text("", TextStyle.BodyStrong, ellipsis: true);
                var carried = Ui.Text("", TextStyle.Small, UiTokens.Text3, ellipsis: true);
                text.AddChild(need);
                text.AddChild(carried);
                row.AddChild(text);
                var buttons = new KitButton[Amounts.Length];
                for (var i = 0; i < Amounts.Length; i++)
                {
                    var amount = Amounts[i];
                    var resource = good;
                    buttons[i] = AmountButton($"Give {amount}", () => Deliver(resource, amount));
                    row.AddChild(buttons[i]);
                }
                _deliver.AddChild(row);
                _deliverRows.Add((good, icon, need, carried, buttons));
            }
        }
        var offer = DiplomacyText.Good(Sim, tribe.OfferResource);
        foreach (var (resource, _, need, carried, buttons) in _deliverRows)
        {
            var name = DiplomacyText.Good(Sim, resource);
            var demand = NativeVillageRules.Demand(Sim, tribe, resource);
            var coverage = NativeVillageRules.Coverage(Sim, tribe, resource);
            var onBoard = vehicle is { } v ? Carried(v, resource) : 0;
            need.Text = demand > 0 ? $"{name}: the village takes {demand} t" : $"{name}: the village needs none now";
            carried.Text = $"{coverage:P0} of their need covered. {(vehicle is null ? "No vehicle at the hut." : $"{onBoard} t on board.")}";
            for (var i = 0; i < buttons.Length; i++)
            {
                var n = Amounts[i];
                string? reason = atWar ? "You are at war with this tribe."
                    : vehicle is null ? NoVehicleReason(tribe)
                    : onBoard < n ? $"{vehicle.Value.Name} carries {onBoard} t {name}."
                    : demand < n ? $"The village takes {demand} t {name} now."
                    : null;
                if (reason is null && vehicle is { } dv)
                {
                    var check = Sim.Validate(Player, new DeliverToNativesCommand(dv.Kind, dv.Id, tribe.Id, resource, n));
                    if (!check.Success) reason = GameText.Rejection(check.Reason, check.Detail);
                }
                buttons[i].DisabledReason = reason;
                if (reason is null)
                    buttons[i].Tip = new TooltipSpec($"Give {n} t {name}", $"Earns {NativeTradeRules.CreditFor(Sim, relation, n):0.##} t {offer} credit and friendship.");
            }
        }
    }

    private void RefreshPickup(NativeTribeState tribe, NativeRelationState? relation, BarterVehicle? vehicle, bool atWar, string offer)
    {
        _pickIcon.Texture = UiIcons.Goods(tribe.OfferResource, 28);
        var credit = NativeTradeRules.WholeCredit(relation);
        var stock = NativeTradeRules.Offer(Sim, tribe);
        var free = vehicle is { } v ? MaritimeRules.FreeCargoSpace(v.Cargo, v.SlotCapacity, tribe.OfferResource) : 0;
        _pickName.Text = $"Pick up {offer}";
        _pickInfo.Text = vehicle is null ? $"{credit} t of credit ready." : $"{credit} t of credit ready. Room for {free} t on board.";
        for (var i = 0; i < _pickup.Length; i++)
        {
            var n = Amounts[i];
            string? reason = atWar ? "You are at war with this tribe."
                : vehicle is null ? NoVehicleReason(tribe)
                : credit < n ? $"Your credit covers {credit} t. Give goods first."
                : stock < n ? $"The village has {stock} t {offer}."
                : free < n ? $"Room for {free} t on {vehicle.Value.Name}."
                : null;
            if (reason is null && vehicle is { } pv)
            {
                var check = Sim.Validate(Player, new PickUpFromNativesCommand(pv.Kind, pv.Id, tribe.Id, n));
                if (!check.Success) reason = GameText.Rejection(check.Reason, check.Detail);
            }
            _pickup[i].DisabledReason = reason;
            if (reason is null) _pickup[i].Tip = new TooltipSpec($"Pick up {n} t {offer}", "Loads it from your credit into the hold.");
        }
    }

    private string RelocationCost() =>
        string.Join(" and ", Sim.Content.Natives.Relocation.Cost.Select(c => $"{c.Amount} t {DiplomacyText.Good(Sim, c.Resource)}"));

    private void RefreshMove(NativeTribeState tribe, BarterVehicle? vehicle, bool atWar)
    {
        var relocation = Sim.Content.Natives.Relocation;
        var tierName = DiplomacyText.Tier(Sim, relocation.MinFriendshipTier);
        _moveText.Text = $"Pay {RelocationCost()} from the hold and the tribe rebuilds on a free site. The land here becomes free to settle. Needs friendship {tierName}.";
        string? reason = atWar ? "You are at war with this tribe."
            : tribe.Status == NativeTribeStatus.Relocating ? "The tribe is already moving."
            : NativeTradeRules.FriendshipTier(Sim, tribe.FindRelation(Player)) < relocation.MinFriendshipTier ? $"Needs friendship {tierName}."
            : vehicle is null ? NoVehicleReason(tribe)
            : null;
        if (reason is null && vehicle is { } v)
        {
            var check = Sim.Validate(Player, new RequestNativeRelocationCommand(v.Kind, v.Id, tribe.Id));
            if (!check.Success) reason = GameText.Rejection(check.Reason, check.Detail);
        }
        _move.DisabledReason = reason;
    }

    private void RefreshPrimary(NativeTribeState tribe, NativeRelationState? relation, BarterVehicle? vehicle, bool atWar, string offer)
    {
        _primaryAction = null;
        string text = "Give goods";
        string? reason = null;
        if (atWar) reason = "No barter while you are at war with this tribe.";
        else if (vehicle is not { } v) reason = NoVehicleReason(tribe);
        else
        {
            // Give first (it earns credit and frees room), then pick up.
            string? bestGood = null;
            var best = 0;
            foreach (var good in NativeTradeRules.Def(Sim).AcceptedGoods)
            {
                var max = NativeTradeRules.MaxDelivery(Sim, tribe, good, Carried(v, good));
                if (max > best) { best = max; bestGood = good; }
            }
            var free = MaritimeRules.FreeCargoSpace(v.Cargo, v.SlotCapacity, tribe.OfferResource);
            var pick = NativeTradeRules.MaxPickup(Sim, tribe, Player, free);
            if (bestGood is not null && Sim.Validate(Player, new DeliverToNativesCommand(v.Kind, v.Id, tribe.Id, bestGood, best)).Success)
            {
                text = $"Give {best} t {DiplomacyText.Good(Sim, bestGood)}";
                var good = bestGood;
                var amount = best;
                _primaryAction = () => Deliver(good, amount);
            }
            else if (pick > 0 && Sim.Validate(Player, new PickUpFromNativesCommand(v.Kind, v.Id, tribe.Id, pick)).Success)
            {
                text = $"Pick up {pick} t {offer}";
                var amount = pick;
                _primaryAction = () => PickUp(amount);
            }
            else
            {
                var carriesAny = NativeTradeRules.Def(Sim).AcceptedGoods.Any(g => Carried(v, g) > 0);
                var wantsAny = NativeTradeRules.Def(Sim).AcceptedGoods.Any(g => NativeVillageRules.Demand(Sim, tribe, g) > 0);
                reason = !wantsAny ? $"The village needs no {DiplomacyText.AcceptedGoods(Sim)} right now. Come back later."
                    : !carriesAny ? $"Load {DiplomacyText.AcceptedGoods(Sim)} onto {v.Name} first."
                    : NativeTradeRules.WholeCredit(relation) > 0 && free <= 0 ? $"The hold of {v.Name} is full."
                    : "Nothing to trade right now.";
            }
        }
        _primary.Text = text;
        _primary.DisabledReason = reason;
        _primaryReason.Text = reason is null || reason == _warning.Text ? "" : reason;
    }

    private void ConfirmMove()
    {
        if (Sim.State.FindNativeTribe(_tribeId) is not { } tribe) return;
        var d = new ModalDialog($"Ask {tribe.Name} to move?", 560);
        d.Body.AddChild(Ui.Paragraph($"You hand over {RelocationCost()} from the hold. The tribe builds a new village on a free site, then the old village is cleared and its land can be settled.",
            TextStyle.BodyMenu, UiTokens.Text2));
        d.SetCancel("Keep them here");
        d.SetPrimary("Pay and ask to move", () =>
        {
            d.Close();
            if (Vehicle() is { } v) Actions.RequestNativeRelocation(v.Kind, v.Id, _tribeId);
            Refresh();
        });
        d.Open();
    }
}

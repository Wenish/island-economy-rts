using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-069 pirate nest in the D01 window style: tribute with its remaining time, hiring the crew against a
/// rival, and the fenced loot with Buy 1, 5, 10. The brass primary is Pay tribute while none runs (then Extend tribute
/// as a secondary). Every deal needs an own ship without mounted cannons at the nest's pier: the selected ship if it
/// qualifies, else the first one that does. Disabled actions say why. Opened by selecting the nest Kontor or from the
/// diplomacy window.</summary>
public sealed partial class PirateNestWindow : UiWindow
{
    private const string NoShipReason = "Bring an own ship without mounted cannons to the pier of the nest.";
    private static readonly int[] BuyAmounts = [1, 5, 10];

    private int _crewId;
    private WindowFrame _frame = null!;
    private Pill _standing = null!;
    private KitLabel _subtitle = null!, _tributeText = null!, _tributeState = null!, _hireText = null!, _ship = null!, _warning = null!;
    private TextureRect _shipIcon = null!;
    private VBoxContainer _contracts = null!;
    private Dropdown _target = null!;
    private KitButton _hire = null!, _primary = null!;
    private KitLabel _primaryReason = null!;
    private VBoxContainer _loot = null!;
    private KitLabel _lootEmpty = null!;
    private readonly List<int> _targets = [];
    private string _targetsKey = "", _lootKey = "", _contractKey = "";
    private readonly List<(string Resource, KitLabel Info, KitButton[] Buttons)> _lootRows = [];

    public void OpenFor(int crewId)
    {
        _crewId = crewId;
        _targetsKey = _lootKey = _contractKey = "";
        Open();
        Refresh();
    }

    protected override void Build()
    {
        _frame = WindowChrome.Apply(this, Body, "Pirate nest", null, new Vector2(760, 680));
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            _frame.Body.AddThemeConstantOverride(side, 0);

        var col = Ui.VBox(0);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;
        var scroll = new ScrollRegion(0);
        var pad = Ui.Pad(scroll, UiTokens.WindowPadding, 20, UiTokens.WindowPadding, 12);
        pad.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(pad);
        var c = scroll.Content;

        var head = Ui.HBox(12);
        _standing = Ui.Status("Hostile", Tone.Danger);
        head.AddChild(_standing);
        _subtitle = Ui.Text("", TextStyle.Small, UiTokens.Text2, ellipsis: true);
        head.AddChild(_subtitle);
        c.AddChild(head);
        c.AddChild(Ui.Gap(0, 10));
        var shipRow = Ui.HBox(8);
        _shipIcon = Ui.Icon("fleet", 16, UiTokens.Text2);
        _shipIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        shipRow.AddChild(_shipIcon);
        _ship = Ui.Text("", TextStyle.Small, UiTokens.Text2, ellipsis: true);
        shipRow.AddChild(_ship);
        c.AddChild(shipRow);
        _warning = Ui.Paragraph("", TextStyle.Small, UiTokens.Warning);
        c.AddChild(_warning);

        // Tribute.
        Section(c, "Tribute", false);
        var tributeRow = new TipRow(new TooltipSpec("Tribute", "While it lasts the crew leaves your ships and towns alone.", "Attacking the crew ends it at once."), 10);
        tributeRow.AddChild(Ui.Text("Your tribute", TextStyle.Small, UiTokens.Text));
        _tributeState = Ui.Text("", TextStyle.SmallStrong, UiTokens.Text2);
        tributeRow.AddChild(_tributeState);
        c.AddChild(tributeRow);
        c.AddChild(Ui.Gap(0, 4));
        _tributeText = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
        c.AddChild(_tributeText);

        // Hire.
        Section(c, "Hire against a rival", true);
        var hireRow = Ui.HBox(12);
        _target = new Dropdown(new[] { new DropdownItem("No rival", null, true) }) { CustomMinimumSize = new Vector2(240, UiTokens.InputHeight), FocusMode = FocusModeEnum.None };
        hireRow.AddChild(_target);
        _hire = WindowChrome.NoFocus(Ui.Btn("Hire", ButtonKind.Secondary, Hire, icon: "attack"));
        hireRow.AddChild(_hire);
        c.AddChild(hireRow);
        c.AddChild(Ui.Gap(0, 6));
        _hireText = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
        c.AddChild(_hireText);
        _contracts = Ui.VBox(2);
        c.AddChild(_contracts);

        // Loot.
        Section(c, "Loot for sale", true);
        _loot = Ui.VBox(4);
        c.AddChild(_loot);
        _lootEmpty = Ui.Text("The crew has nothing to sell right now.", TextStyle.Secondary, UiTokens.Text3);
        c.AddChild(_lootEmpty);

        col.AddChild(Ui.Divider());
        var footer = Ui.HBox(UiTokens.S12);
        _primary = WindowChrome.NoFocus(Ui.Btn("Pay tribute", ButtonKind.Primary, PayTribute, "Enter", "coin"));
        _primary.CustomMinimumSize = new Vector2(220, _primary.CustomMinimumSize.Y);
        footer.AddChild(_primary);
        _primaryReason = Ui.Reason("");
        _primaryReason.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _primaryReason.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        footer.AddChild(_primaryReason);
        col.AddChild(Ui.Pad(footer, UiTokens.WindowPadding, 16, UiTokens.WindowPadding, 16));
        _frame.SetContent(col);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (_primary.Kind == ButtonKind.Primary) WindowChrome.HandleEnter(this, e, _primary);
    }

    private static void Section(VBoxContainer c, string title, bool divider)
    {
        if (divider)
        {
            c.AddChild(Ui.Gap(0, 16));
            c.AddChild(Ui.Divider());
            c.AddChild(Ui.Gap(0, 16));
        }
        else c.AddChild(Ui.Gap(0, 20));
        c.AddChild(Ui.Overline(title, true));
        c.AddChild(Ui.Gap(0, 8));
    }

    /// <summary>The ship the deals go through: the selected own ship if it is at the pier, else the lowest-id one.</summary>
    private int? VisitingShip()
    {
        if (Selection.ShipId != 0 && PirateVisitRules.CheckVisit(Sim, Player, Selection.ShipId, _crewId, out _, out _, out _, out _, out _).Success)
            return Selection.ShipId;
        foreach (var ship in Sim.State.Ships.Values.OrderBy(s => s.Id))
            if (ship.OwnerId == Player && PirateVisitRules.CheckVisit(Sim, Player, ship.Id, _crewId, out _, out _, out _, out _, out _).Success)
                return ship.Id;
        return null;
    }

    /// <summary>Why no own ship can deal: an armed ship at the pier gets its own hint.</summary>
    private string ShipReason()
    {
        foreach (var ship in Sim.State.Ships.Values.OrderBy(s => s.Id))
        {
            if (ship.OwnerId != Player) continue;
            var r = PirateVisitRules.CheckVisit(Sim, Player, ship.Id, _crewId, out _, out _, out _, out _, out _);
            if (!r.Success && r.Detail == "unmount the cannons first") return $"{ship.Name} carries cannons. Unmount them to deal with the pirates.";
        }
        return NoShipReason;
    }

    private void PayTribute()
    {
        if (VisitingShip() is { } s) Actions.PayPirateTribute(s, _crewId);
        Refresh();
    }

    private void Hire()
    {
        if (VisitingShip() is { } s && _target.Selected >= 0 && _target.Selected < _targets.Count)
            Actions.HirePirates(s, _crewId, _targets[_target.Selected]);
        Refresh();
    }

    private string? Check(IGameCommand? command, string missing)
    {
        if (command is null) return missing;
        var check = Sim.Validate(Player, command);
        return check.Success ? null : check.Reason == CommandRejectReason.InsufficientFunds
            ? "Not enough coins."
            : GameText.Rejection(check.Reason, check.Detail);
    }

    public override void Refresh()
    {
        if (Sim.State.FindPirateCrew(_crewId) is not { } crew || crew.Status == PirateCrewStatus.Defeated || crew.NestBuildingId == 0)
        {
            Close();
            return;
        }
        var tick = Sim.State.Tick;
        var name = PirateView.CrewName(Sim, crew.Id);
        Title = name;
        _frame.Title = name;
        var ship = VisitingShip();
        var pirates = Sim.Content.Pirates;
        var shipReason = ship is null ? ShipReason() : null;

        var tribute = crew.Tributes.FirstOrDefault(t => t.PlayerId == Player && t.ExpiresTick > tick);
        _standing.Text = tribute is null ? "Hostile" : "Tribute paid";
        _standing.Tone = tribute is null ? Tone.Danger : Tone.Success;
        var ships = Sim.State.Ships.Values.Count(s => s.OwnerId == crew.Id && s.Health > 0);
        _subtitle.Text = $"{PirateView.StageName(Sim, crew)}. {ships} ship{(ships == 1 ? "" : "s")} at sea.";
        _shipIcon.Visible = _ship.Visible = ship is not null;
        if (ship is { } sid && Sim.State.Ships.TryGetValue(sid, out var s)) _ship.Text = $"Dealing through the ship {s.Name}";
        _warning.Text = shipReason ?? "";
        _warning.Visible = shipReason is not null;

        // Tribute.
        var price = PirateVisitRules.TributePrice(Sim, Player);
        var minutes = pirates.Tribute.DurationSeconds / 60.0;
        var duration = minutes >= 1 ? $"{minutes:0} minutes" : $"{pirates.Tribute.DurationSeconds:0} seconds";
        _tributeState.Text = tribute is null ? "None" : $"Safe for {DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, tribute.ExpiresTick))}";
        _tributeState.AddThemeColorOverride("font_color", tribute is null ? UiTokens.DangerText : UiTokens.Success);
        _tributeText.Text = $"Pay {DiplomacyText.Coins(price)} and the crew leaves your ships and towns alone for {duration}. The price grows with your population." +
            (tribute is null ? "" : " Paying again adds the time on top.");
        var tributeReason = Check(ship is { } ts ? new PayPirateTributeCommand(ts, crew.Id) : null, shipReason ?? NoShipReason);
        _primary.Kind = tribute is null ? ButtonKind.Primary : ButtonKind.Secondary;
        _primary.KeyHint = tribute is null ? "Enter" : null;
        _primary.Text = tribute is null ? $"Pay tribute ({DiplomacyText.Coins(price)})" : $"Extend tribute ({DiplomacyText.Coins(price)})";
        _primary.DisabledReason = tributeReason;
        _primaryReason.Text = tributeReason is null || tributeReason == shipReason ? "" : tributeReason;

        // Hire.
        RefreshTargets();
        var target = _target.Selected >= 0 && _target.Selected < _targets.Count ? _targets[_target.Selected] : 0;
        var contractTime = pirates.Contract.DurationSeconds / 60.0;
        _hire.Text = $"Hire for {DiplomacyText.Coins(pirates.Contract.Coins)}";
        _hire.DisabledReason = Sim.State.Match.PeacefulMode ? "Not in peaceful mode."
            : _targets.Count == 0 ? "No rival to hire them against."
            : Check(ship is { } hs && target != 0 ? new HirePiratesCommand(hs, crew.Id, target) : null, shipReason ?? NoShipReason);
        _target.Disabled = _targets.Count == 0;
        _hireText.Text = $"The crew prefers the rival's ships and towns for {(contractTime >= 1 ? $"{contractTime:0} minutes" : $"{pirates.Contract.DurationSeconds:0} seconds")}. The rival learns that someone hired them, not who.";
        RefreshContracts(crew, tick);

        RefreshLoot(crew, ship, shipReason);
    }

    private void RefreshContracts(PirateCrewState crew, long tick)
    {
        var key = new StringBuilder();
        foreach (var k in crew.Contracts)
            if (k.PlayerId == Player && k.ExpiresTick > tick) key.Append(k.TargetPlayerId).Append(':').Append(k.ExpiresTick).Append(';');
        if (key.ToString() != _contractKey)
        {
            _contractKey = key.ToString();
            WindowChrome.Clear(_contracts);
            foreach (var k in crew.Contracts)
            {
                if (k.PlayerId != Player || k.ExpiresTick <= tick || !Sim.State.Players.TryGetValue(k.TargetPlayerId, out var victim)) continue;
                var row = Ui.HBox(10);
                row.CustomMinimumSize = new Vector2(0, 28);
                var ic = Ui.Icon("attack", 16, UiTokens.Warning);
                ic.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(ic);
                row.AddChild(WindowChrome.Cell($"Hired against {victim.Name}", TextStyle.Small, UiTokens.Text, 260));
                var left = WindowChrome.Cell("", TextStyle.SmallStrong, UiTokens.Warning, 160);
                left.SetMeta("expires", k.ExpiresTick);
                row.AddChild(left);
                _contracts.AddChild(row);
            }
        }
        foreach (var row in _contracts.GetChildren())
            if (row.GetChildCount() > 2 && row.GetChild(2) is KitLabel l && l.HasMeta("expires"))
                l.Text = $"{DiplomacyText.Clock(DiplomacyText.SecondsUntil(Sim, l.GetMeta("expires").AsInt64()))} left";
    }

    private void RefreshTargets()
    {
        var key = new StringBuilder();
        var ids = new List<int>();
        foreach (var p in Sim.State.Players.Values.OrderBy(p => p.Id))
        {
            if (p.Id == Player || p.IsDefeated || !PirateVisitRules.CheckContractTarget(Sim, Player, p.Id).Success) continue;
            ids.Add(p.Id);
            key.Append(p.Id).Append(':').Append(p.Name).Append(';');
        }
        if (key.ToString() == _targetsKey) return;
        _targetsKey = key.ToString();
        var previous = _target.Selected >= 0 && _target.Selected < _targets.Count ? _targets[_target.Selected] : 0;
        _targets.Clear();
        _targets.AddRange(ids);
        var items = ids.Select(id => new DropdownItem(Sim.State.Players[id].Name, null, false, Palette.FromHex(Sim.State.Players[id].Color))).ToList();
        if (items.Count == 0) items.Add(new DropdownItem("No rival", null, true));
        var keep = _targets.IndexOf(previous);
        _target.SetItems(items, keep >= 0 ? keep : 0);
    }

    private void RefreshLoot(PirateCrewState crew, int? ship, string? shipReason)
    {
        var nest = PirateNestRules.NestSettlement(Sim.State, crew);
        Sim.State.Buildings.TryGetValue(crew.NestBuildingId, out var kontor);
        var key = new StringBuilder();
        var goods = new List<(string Id, int Supply, int Price)>();
        if (nest is not null && kontor is not null)
            foreach (var r in Sim.Content.Goods)
            {
                var price = PirateVisitRules.FencePrice(Sim.Content, r.Id);
                var supply = price > 0 ? PirateVisitRules.FenceSupply(Sim, crew, nest, kontor, r.Id) : 0;
                if (supply <= 0) continue;
                goods.Add((r.Id, supply, price));
                key.Append(r.Id).Append(';');
            }
        _lootEmpty.Visible = goods.Count == 0;
        if (key.ToString() != _lootKey)
        {
            _lootKey = key.ToString();
            WindowChrome.Clear(_loot);
            _lootRows.Clear();
            foreach (var (id, _, price) in goods)
            {
                var row = Ui.HBox(12);
                row.CustomMinimumSize = new Vector2(0, 48);
                var icon = Ui.Goods(id, 28);
                icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(icon);
                var text = Ui.VBox(0);
                text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                text.AddChild(Ui.Text(DiplomacyText.Good(Sim, id), TextStyle.BodyStrong, ellipsis: true));
                var info = Ui.Text("", TextStyle.Small, UiTokens.Text3, ellipsis: true);
                text.AddChild(info);
                row.AddChild(text);
                var buttons = new KitButton[BuyAmounts.Length];
                for (var i = 0; i < BuyAmounts.Length; i++)
                {
                    var amount = BuyAmounts[i];
                    var resource = id;
                    buttons[i] = WindowChrome.NoFocus(Ui.Btn($"Buy {amount}", ButtonKind.Secondary, () =>
                    {
                        if (VisitingShip() is { } s) Actions.BuyPirateGoods(s, _crewId, resource, amount);
                        Refresh();
                    }, size: ButtonSize.Compact));
                    buttons[i].CustomMinimumSize = new Vector2(72, UiTokens.ButtonHeightCompact);
                    buttons[i].SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    row.AddChild(buttons[i]);
                }
                _loot.AddChild(row);
                _lootRows.Add((id, info, buttons));
            }
        }
        for (var i = 0; i < _lootRows.Count && i < goods.Count; i++)
        {
            var (resource, info, buttons) = _lootRows[i];
            var (_, supply, price) = goods[i];
            info.Text = $"{price} coins per t, {supply} t for sale";
            for (var j = 0; j < buttons.Length; j++)
            {
                var n = BuyAmounts[j];
                var reason = supply < n ? $"Only {supply} t for sale."
                    : Check(ship is { } s ? new BuyPirateGoodsCommand(s, crew.Id, resource, n) : null, shipReason ?? NoShipReason);
                buttons[j].DisabledReason = reason;
                if (reason is null) buttons[j].Tip = new TooltipSpec($"Buy {n} t {DiplomacyText.Good(Sim, resource)}", $"Costs {DiplomacyText.Coins(n * price)}. The goods go into the hold of the ship at the pier.");
            }
        }
    }
}

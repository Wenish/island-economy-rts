using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-069 pirate nest: tribute, hiring the crew against another player and buying fenced loot. Every
/// deal needs an own ship without mounted cannons at the nest's pier; the window picks the selected ship if it
/// qualifies, else the first one that does. Opened by selecting the nest Kontor.</summary>
public sealed partial class PirateNestWindow : UiWindow
{
    private const string NoShipReason = "Bring an own ship without mounted cannons to the nest's pier";
    private static readonly int[] BuyAmounts = [1, 5, 10];

    private int _crewId;
    private RichTextLabel _info = null!;
    private Button _tribute = null!, _hire = null!;
    private OptionButton _target = null!;
    private VBoxContainer _loot = null!;
    private Label _lootEmpty = null!;
    private readonly List<int> _targets = [];
    private readonly StringBuilder _sb = new();
    private string _targetsKey = "", _lootKey = "";
    private readonly List<(string Resource, Label Stock, Button[] Buttons)> _lootRows = [];

    public void OpenFor(int crewId)
    {
        _crewId = crewId;
        _targetsKey = _lootKey = "";
        Open();
        Refresh();
    }

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(380, 0) };
        _info.AddThemeFontSizeOverride("normal_font_size", 14);
        Body.AddChild(_info);

        Body.AddChild(Heading("Tribute"));
        _tribute = SmallButton("Pay tribute", () => { if (VisitingShip() is { } s) Actions.PayPirateTribute(s, _crewId); });
        Body.AddChild(_tribute);

        Body.AddChild(Heading("Hire against a rival"));
        var hireRow = new HBoxContainer();
        hireRow.AddThemeConstantOverride("separation", 8);
        _target = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(180, 0) };
        _target.AddThemeFontSizeOverride("font_size", 13);
        _hire = SmallButton("Hire", () =>
        {
            if (VisitingShip() is { } s && _target.Selected >= 0 && _target.Selected < _targets.Count)
                Actions.HirePirates(s, _crewId, _targets[_target.Selected]);
        });
        hireRow.AddChild(_target);
        hireRow.AddChild(_hire);
        Body.AddChild(hireRow);

        Body.AddChild(Heading("Loot for sale"));
        _loot = new VBoxContainer();
        _loot.AddThemeConstantOverride("separation", 2);
        Body.AddChild(_loot);
        _lootEmpty = Small("The crew has nothing to sell right now.", new Color(0.75f, 0.7f, 0.6f));
        Body.AddChild(_lootEmpty);
    }

    /// <summary>The ship the deals go through: the selected own ship if it is at the pier, else the lowest-id one.</summary>
    private int? VisitingShip()
    {
        if (Selection.ShipId != 0 && PirateVisitRules.CheckVisit(Sim, Player, Selection.ShipId, _crewId, out _, out _, out _, out _, out _).Success)
            return Selection.ShipId;
        foreach (var ship in Sim.State.Ships.Values)
            if (ship.OwnerId == Player && PirateVisitRules.CheckVisit(Sim, Player, ship.Id, _crewId, out _, out _, out _, out _, out _).Success)
                return ship.Id;
        return null;
    }

    public override void Refresh()
    {
        if (Sim.State.FindPirateCrew(_crewId) is not { } crew || crew.Status == PirateCrewStatus.Defeated || crew.NestBuildingId == 0)
        {
            Close();
            return;
        }
        var tick = Sim.State.Tick;
        Title = PirateView.CrewName(Sim, crew.Id);
        var ship = VisitingShip();
        var pirates = Sim.Content.Pirates;

        _sb.Clear();
        _sb.Append("[color=").Append(PirateView.CrewColor(Sim, crew.Id).Lightened(0.3f).ToHtml(false)).Append(']')
            .Append(PirateView.StageName(Sim, crew)).Append("[/color]\n");
        foreach (var t in crew.Tributes)
            if (t.PlayerId == Player && t.ExpiresTick > tick)
                _sb.Append("[color=#9fd08a]Your tribute keeps them off your ships and towns for ")
                    .Append(Fmt(SimTime.TicksToSeconds(t.ExpiresTick - tick))).Append(" s[/color]\n");
        foreach (var c in crew.Contracts)
            if (c.PlayerId == Player && c.ExpiresTick > tick && Sim.State.Players.TryGetValue(c.TargetPlayerId, out var victim))
                _sb.Append("[color=#f0c070]Hired against ").Append(victim.Name).Append(" for ")
                    .Append(Fmt(SimTime.TicksToSeconds(c.ExpiresTick - tick))).Append(" s[/color]\n");
        _sb.Append(ship is { } id && Sim.State.Ships.TryGetValue(id, out var s)
            ? $"Dealing through: {s.Name}"
            : $"[color=#f0907a]{NoShipReason}.[/color]");
        _info.Text = _sb.ToString();

        var price = PirateVisitRules.TributePrice(Sim, Player);
        var tributeSeconds = Fmt(pirates.Tribute.DurationSeconds);
        _tribute.Text = $"Pay tribute ({price} coins)";
        SetCheck(_tribute, ship is { } ts ? new PayPirateTributeCommand(ts, crew.Id) : null,
            $"Pay {price} coins: the crew leaves your ships and towns alone for {tributeSeconds} s");

        RefreshTargets();
        var target = _target.Selected >= 0 && _target.Selected < _targets.Count ? _targets[_target.Selected] : 0;
        _hire.Text = $"Hire ({pirates.Contract.Coins} coins)";
        SetCheck(_hire, ship is { } hs && target != 0 ? new HirePiratesCommand(hs, crew.Id, target) : null,
            $"Pay {pirates.Contract.Coins} coins: the crew prefers this rival's ships and towns for {Fmt(pirates.Contract.DurationSeconds)} s",
            target == 0 ? "No rival to hire them against" : null);

        RefreshLoot(crew, ship);
    }

    private void SetCheck(Button button, IGameCommand? command, string okTooltip, string? missing = null)
    {
        if (command is null)
        {
            button.Disabled = true;
            button.TooltipText = missing ?? NoShipReason;
            return;
        }
        var check = Sim.Validate(Player, command);
        button.Disabled = !check.Success;
        button.TooltipText = check.Success ? okTooltip : GameText.Rejection(check.Reason, check.Detail);
    }

    private void RefreshTargets()
    {
        var key = new StringBuilder();
        var ids = new List<int>();
        foreach (var p in Sim.State.Players.Values)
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
        _target.Clear();
        foreach (var id in ids) _target.AddItem(Sim.State.Players[id].Name);
        var keep = _targets.IndexOf(previous);
        if (_targets.Count > 0) _target.Select(keep >= 0 ? keep : 0);
    }

    private void RefreshLoot(PirateCrewState crew, int? ship)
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
            ClearChildren(_loot);
            _lootRows.Clear();
            foreach (var (id, _, price) in goods)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 6);
                var name = Small($"{GameText.ResourceName(Sim, id)} ({price} coins/t)");
                name.CustomMinimumSize = new Vector2(170, 0);
                row.AddChild(name);
                var stock = Small();
                stock.CustomMinimumSize = new Vector2(60, 0);
                row.AddChild(stock);
                var buttons = new Button[BuyAmounts.Length];
                for (var i = 0; i < BuyAmounts.Length; i++)
                {
                    var amount = BuyAmounts[i];
                    var resource = id;
                    buttons[i] = SmallButton($"Buy {amount}", () => { if (VisitingShip() is { } s) Actions.BuyPirateGoods(s, _crewId, resource, amount); });
                    row.AddChild(buttons[i]);
                }
                _loot.AddChild(row);
                _lootRows.Add((id, stock, buttons));
            }
        }
        for (var i = 0; i < _lootRows.Count && i < goods.Count; i++)
        {
            var (resource, stock, buttons) = _lootRows[i];
            stock.Text = $"{goods[i].Supply} t";
            for (var j = 0; j < buttons.Length; j++)
                SetCheck(buttons[j], ship is { } s ? new BuyPirateGoodsCommand(s, crew.Id, resource, BuyAmounts[j]) : null,
                    $"Buy {BuyAmounts[j]} t for {BuyAmounts[j] * goods[i].Price} coins into the ship's hold");
        }
    }
}

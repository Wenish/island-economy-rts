using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-071: panel for the selected land units: count and health per type (each unit for small groups),
/// stance and activity; Formation (block/line), Stop, Hold, Heal (nearest own doctor or castle), Dismiss (with
/// confirmation). Enemy units show their owner and health only.</summary>
public sealed partial class UnitPanel : UiWindow
{
    private const int ListLimit = 10;

    private RichTextLabel _info = null!;
    private ProgressBar _health = null!;
    private Label _healthLabel = null!;
    private HBoxContainer _buttons = null!, _buttons2 = null!;
    private Button _formation = null!, _stop = null!, _hold = null!, _heal = null!, _dismiss = null!;
    private ConfirmationDialog _confirm = null!;
    private readonly StringBuilder _sb = new(512);
    private readonly List<int> _own = new();
    private readonly SortedDictionary<string, (int Count, int Health, int Max)> _byType = new(StringComparer.Ordinal);

    protected override void Build()
    {
        _info = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, CustomMinimumSize = new Vector2(300, 0), MouseFilter = MouseFilterEnum.Pass };
        _info.AddThemeFontSizeOverride("normal_font_size", 13);
        _info.AddThemeFontSizeOverride("bold_font_size", 13);
        _info.AddThemeColorOverride("default_color", Palette.UiText);
        Body.AddChild(_info);

        var row = new HBoxContainer();
        _health = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(200, 12), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _health.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.35f, 0.8f, 0.3f) });
        _health.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.1f, 0.07f, 0.05f, 0.9f) });
        _healthLabel = Small();
        row.AddChild(_health);
        row.AddChild(_healthLabel);
        Body.AddChild(row);

        _buttons = new HBoxContainer();
        _buttons.AddThemeConstantOverride("separation", 4);
        _formation = SmallButton("Formation: Block", ToggleFormation, "Switch the formation between block and line (O)");
        _stop = SmallButton("Stop", () => Actions.StopUnits(_own), "Stop and drop all orders (U)");
        _hold = SmallButton("Hold", () => Actions.HoldUnits(_own), "Hold position: only fight what is in range (H)");
        _buttons.AddChild(_formation);
        _buttons.AddChild(_stop);
        _buttons.AddChild(_hold);
        Body.AddChild(_buttons);

        _buttons2 = new HBoxContainer();
        _buttons2.AddThemeConstantOverride("separation", 4);
        _heal = SmallButton("Heal", Heal, "Send the wounded units to the nearest own doctor or castle");
        _dismiss = SmallButton("Dismiss", () => _confirm.PopupCentered(), "Dismiss the selected units (half of their weapons return in own territory)");
        _buttons2.AddChild(_heal);
        _buttons2.AddChild(_dismiss);
        Body.AddChild(_buttons2);

        _confirm = new ConfirmationDialog { Title = "Dismiss units", OkButtonText = "Dismiss", CancelButtonText = "Keep" };
        _confirm.Confirmed += () => Actions.DismissUnits(_own.ToList());
        AddChild(_confirm);
    }

    private void ToggleFormation()
    {
        if (_own.Count == 0) return;
        var current = Sim.State.Units[_own[0]].Formation;
        Actions.SetFormation(_own, current == UnitFormation.Block ? UnitFormation.Line : UnitFormation.Block);
    }

    /// <summary>Nearest own completed doctor or castle (to the wounded units' centre) that accepts the heal command.</summary>
    private void Heal()
    {
        var wounded = new List<int>();
        double cx = 0, cy = 0;
        foreach (var id in _own)
        {
            var u = Sim.State.Units[id];
            if (u.Health >= UnitRules.Def(Sim, u).MaxHealth) continue;
            wounded.Add(id);
            cx += u.X;
            cy += u.Y;
        }
        if (wounded.Count == 0)
        {
            Actions.HealUnits(_own, 0);
            return;
        }
        cx /= wounded.Count;
        cy /= wounded.Count;
        var candidates = new List<(double D, int Id)>();
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (!HealingRules.IsHealingBuilding(Sim, b, Player, out var def)) continue;
            candidates.Add((UnitRules.DistanceToFootprint(cx, cy, b, def), b.Id));
        }
        candidates.Sort();
        foreach (var (_, id) in candidates)
        {
            if (!Driver.Validate(new HealUnitsCommand(wounded, id)).Success) continue;
            Actions.HealUnits(wounded, id);
            return;
        }
        Actions.HealUnits(wounded, candidates.Count > 0 ? candidates[0].Id : 0);
    }

    public override void Refresh()
    {
        _own.Clear();
        _byType.Clear();
        var shown = 0;
        int health = 0, max = 0, ownerId = 0, wounded = 0, aboard = 0, healing = 0, holding = 0;
        UnitState? first = null;
        foreach (var id in Selection.Units)
        {
            if (!Sim.State.Units.TryGetValue(id, out var u) || Sim.Content.FindUnit(u.DefId) is not { } def) continue;
            first ??= u;
            shown++;
            ownerId = u.OwnerId;
            if (u.OwnerId == Player) _own.Add(id);
            health += u.Health;
            max += def.MaxHealth;
            if (u.Health < def.MaxHealth) wounded++;
            if (u.EmbarkedShipId != 0) aboard++;
            if (u.HealingAtId != 0) healing++;
            if (u.Stance == UnitStance.Hold) holding++;
            var t = _byType.GetValueOrDefault(def.Name);
            _byType[def.Name] = (t.Count + 1, t.Health + u.Health, t.Max + def.MaxHealth);
        }
        if (first is null)
        {
            Visible = false;
            return;
        }
        _sb.Clear();
        if (shown == 1)
        {
            var def = Sim.Content.GetUnit(first.DefId);
            Title = def.Name;
            AppendOwner(first.OwnerId);
            _sb.Append("Damage ").Append(def.Damage).Append(" every ").Append(Fmt(def.CooldownSeconds)).Append(" s, range ").Append(Fmt(def.Range))
                .Append(", speed ").Append(Fmt(def.Speed)).Append('\n');
            _sb.Append("[color=#bfae8f]").Append(Activity(first)).Append("[/color]\n");
            if (first.OwnerId == Player)
                _sb.Append("[color=#bfae8f]Upkeep ").Append(Fmt(def.UpkeepPerMinute)).Append(" coins/min, ").Append(def.TransportSlots)
                    .Append(def.TransportSlots == 1 ? " ship slot" : " ship slots").Append("[/color]\n");
        }
        else
        {
            Title = $"{shown} units selected";
            if (ownerId != Player) AppendOwner(ownerId);
            foreach (var (name, t) in _byType)
                _sb.Append("[b]").Append(t.Count).Append("x ").Append(name).Append("[/b]  health ").Append(t.Health).Append('/').Append(t.Max).Append('\n');
            if (shown <= ListLimit)
            {
                foreach (var id in Selection.Units)
                {
                    if (!Sim.State.Units.TryGetValue(id, out var u) || Sim.Content.FindUnit(u.DefId) is not { } def) continue;
                    _sb.Append("  [color=").Append(HealthColor(u.Health, def.MaxHealth)).Append(']').Append(def.Name).Append(' ')
                        .Append(u.Health).Append('/').Append(def.MaxHealth).Append("[/color]  [color=#9a8f7a]").Append(Activity(u)).Append("[/color]\n");
                }
            }
            if (aboard > 0) _sb.Append("[color=#9fd0ff]").Append(aboard).Append(" aboard a ship[/color]\n");
            if (healing > 0) _sb.Append("[color=#a8e08a]").Append(healing).Append(" healing[/color]\n");
            if (holding > 0) _sb.Append("[color=#bfae8f]").Append(holding).Append(" holding position[/color]\n");
        }
        _info.Text = _sb.ToString().TrimEnd('\n');
        var fraction = max > 0 ? (double)health / max : 0;
        _health.Value = fraction;
        _healthLabel.Text = $"{health}/{max}";
        if (_health.GetThemeStylebox("fill") is StyleBoxFlat fill) fill.BgColor = HealthBars.FillColor((float)fraction);

        var any = _own.Count > 0;
        _buttons.Visible = _buttons2.Visible = any;
        if (!any) return;
        var formation = Sim.State.Units[_own[0]].Formation;
        _formation.Text = formation == UnitFormation.Block ? "Formation: Block" : "Formation: Line";
        _hold.Disabled = holding == _own.Count;
        _heal.Disabled = wounded == 0;
        _heal.TooltipText = wounded == 0 ? "No wounded units selected" : $"Send {wounded} wounded unit(s) to the nearest own doctor or castle";
        _confirm.DialogText = _own.Count == 1
            ? "Dismiss this unit? Half of its weapons return to the island if it stands in your territory."
            : $"Dismiss {_own.Count} units? Half of their weapons return to the island if they stand in your territory.";
    }

    private void AppendOwner(int ownerId)
    {
        if (ownerId == Player || !Sim.State.Players.TryGetValue(ownerId, out var owner)) return;
        _sb.Append("[color=#e9b8a8]Owned by ").Append(owner.Name).Append("[/color]\n");
    }

    private static string HealthColor(int health, int max) =>
        health >= max ? "#a8e08a" : health * 2 >= max ? "#f0c070" : "#f0907a";

    private string Activity(UnitState u)
    {
        if (u.EmbarkedShipId != 0) return Sim.State.Ships.TryGetValue(u.EmbarkedShipId, out var s) ? $"aboard {s.Name}" : "aboard a ship";
        if (u.HealingAtId != 0) return "healing";
        if (u.Engaged) return "fighting";
        if (u.HealTargetId != 0) return "walking to heal";
        if (u.BoardShipId != 0) return "walking to the ship";
        if (u.Orders.Count > 0)
            return u.Orders[0].Kind switch
            {
                UnitOrderKind.AttackMove => "attack move",
                UnitOrderKind.Patrol => "patrolling",
                UnitOrderKind.Chase => "attacking",
                _ => "moving",
            };
        return u.Stance == UnitStance.Hold ? "holding position" : "idle";
    }
}

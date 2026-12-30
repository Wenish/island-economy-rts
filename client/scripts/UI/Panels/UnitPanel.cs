using Godot;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>DD-071, design S05: panel for the selected land units. One row per unit type (count, role, health); a
/// click keeps only that type, Shift+click removes it. Formation (Block or Line, O), upkeep and ship slots, orders
/// Stop, Hold, Heal (nearest own doctor or castle) and Dismiss (with confirmation), and Attack move as the primary.
/// Enemy units show their owner, types and health only.</summary>
public sealed partial class UnitPanel : SelectionPanel
{
    private readonly List<int> _own = new();
    private readonly SortedDictionary<string, Group> _groups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _activities = new(StringComparer.Ordinal);

    /// <summary>Asks the selection tool to arm attack move (the next click picks the target).</summary>
    public event Action? AttackMoveRequested;

    private sealed class Group
    {
        public required UnitDefinition Def;
        public readonly List<int> Ids = new();
        public int Health, Max;
    }

    public override void Refresh()
    {
        _own.Clear();
        _groups.Clear();
        _activities.Clear();
        int shown = 0, ownerId = 0, wounded = 0, aboard = 0, healing = 0, slots = 0;
        UnitStance? stance = null;
        var mixed = false;
        double upkeep = 0, cx = 0, cy = 0;
        UnitState? first = null;
        foreach (var id in Selection.Units)
        {
            if (!Sim.State.Units.TryGetValue(id, out var u) || Sim.Content.FindUnit(u.DefId) is not { } def) continue;
            first ??= u;
            shown++;
            ownerId = u.OwnerId;
            cx += u.X;
            cy += u.Y;
            if (u.OwnerId == Player)
            {
                _own.Add(id);
                mixed |= stance is { } other && other != u.Stance;
                stance = u.Stance;
                upkeep += def.UpkeepPerMinute;
                slots += def.TransportSlots;
            }
            if (u.Health < def.MaxHealth) wounded++;
            if (u.EmbarkedShipId != 0) aboard++;
            if (u.HealingAtId != 0) healing++;
            if (!_groups.TryGetValue(def.Id, out var g)) _groups[def.Id] = g = new Group { Def = def };
            g.Ids.Add(id);
            g.Health += u.Health;
            g.Max += def.MaxHealth;
            var activity = Activity(u);
            _activities[activity] = _activities.GetValueOrDefault(activity) + 1;
        }
        if (first is null)
        {
            Visible = false;
            return;
        }

        BeginRows();
        var own = first.OwnerId == Player;
        var types = _groups.Values.OrderByDescending(g => g.Ids.Count).ThenBy(g => g.Def.Name, StringComparer.Ordinal).ToList();
        Title = shown == 1 ? types[0].Def.Name : $"{shown} units";
        var parts = new List<string>(types.Count + 1);
        if (shown > 1) parts.Add(string.Join(", ", types.Select(g => $"{g.Ids.Count} {g.Def.Name}")));
        parts.Add(Summary(shown));
        if (!own && Sim.State.Players.TryGetValue(ownerId, out var owner)) parts.Add("owned by " + owner.Name);
        var subtitle = string.Join(", ", parts);
        if (shown == 1) subtitle = char.ToUpperInvariant(subtitle[0]) + subtitle[1..];
        SetHeader("attack", null, subtitle, own ? GroupOf() : 0);
        SetRename(null, null);
        LocateTarget = new Vector3((float)(cx / shown), 0, (float)(cy / shown));
        Log(Title);
        Log(subtitle);

        Head("sel-head", "Selection");
        foreach (var g in types)
        {
            var row = Rows.Take("type:" + g.Def.Id, () => new UnitGroupRow());
            var role = Role(g.Def);
            var ids = g.Ids;
            row.Set($"{g.Ids.Count}x", g.Def.Name, role, g.Health, g.Max,
                types.Count > 1 ? mb => PickType(ids, mb.ShiftPressed) : null,
                new TooltipSpec(g.Def.Name, $"{role}. Speed {Fmt(g.Def.Speed)} tiles per second, sight {Fmt(g.Def.Sight)} tiles.",
                    types.Count > 1 ? "Click keeps only this type, Shift+click removes it." : null));
            Log($"{g.Ids.Count}x {g.Def.Name}, {role}, Health {g.Health} / {g.Max}");
        }
        if (aboard > 0) Note("aboard", shown == 1 ? AboardText(first) : $"{aboard} of {shown} are aboard a ship.", UiTokens.Text2, caption: true);
        if (healing > 0) Note("healing", shown == 1 ? "Healing." : $"{healing} of {shown} are healing.", UiTokens.Success, caption: true);

        if (own) OwnSection(wounded, mixed ? null : stance, upkeep, slots);
        EndRows();
    }

    private void OwnSection(int wounded, UnitStance? stance, double upkeep, int slots)
    {
        Line("own-line");
        var formation = Sim.State.Units[_own[0]].Formation;
        var f = Rows.Take("formation", () => new FormationRow(i => SetFormation(i == 0 ? UnitFormation.Block : UnitFormation.Line)));
        f.Set(formation == UnitFormation.Block ? 0 : 1, Sel.KeyOf("unit_formation", "O"));
        Log("Formation: " + (formation == UnitFormation.Block ? "Block" : "Line"));
        var holdKey = Sel.KeyOf("unit_hold", "H");
        Rows.Take("stance", () => new StanceRow("units", s => Actions.SetStance(_own, s))).Set(stance, holdKey);
        Log("Stance: " + StanceRow.NameOf(stance));
        Fact("upkeep", "Upkeep", $"{Fmt(upkeep)} coins / min");
        Fact("slots", "Ship slots", $"{slots} needed to embark",
            tip: new TooltipSpec("Ship slots", "Troop places these units take on a ship. Select a ship with enough free places and right click it to embark."));

        Head("orders-head", "Orders");
        var stopKey = Sel.KeyOf("unit_stop", "U");
        Orders("orders", new List<OrderSpec>
        {
            new("stop", "Stop", "stop", () => Actions.StopUnits(_own), null,
                new TooltipSpec("Stop", "Drop all orders and stand still.", Hotkey: stopKey), Hotkey: stopKey),
            new("heal", "Heal", "health", Heal, wounded == 0 ? "Nobody here is wounded." : null,
                new TooltipSpec("Heal", wounded == 1 ? "Send the wounded unit to the nearest own doctor or castle."
                    : $"Send the {wounded} wounded units to the nearest own doctor or castle.")),
            new("dismiss", "Dismiss", "close", AskDismiss, null,
                new TooltipSpec("Dismiss", "Send the units home. Half of their weapons return to the island if they stand in your territory."),
                ButtonKind.Danger),
        });

        var attackKey = Sel.KeyOf("unit_attack_move", "V");
        var attack = FooterButton("attack", ButtonKind.Primary, "Attack move", () => AttackMoveRequested?.Invoke(), "attack",
            tip: new TooltipSpec("Attack move", "Units walk to the target and fight every enemy on the way. A plain right click only moves.",
                "Shift queues, Alt+right click patrols.", attackKey), expand: true);
        if (attack.KeyHint != attackKey)
        {
            attack.KeyHint = attackKey;
            attack.CustomMinimumSize = new Vector2(0, 44);
            attack.ContentAlignment = HorizontalAlignment.Center;
        }
    }

    private void SetFormation(UnitFormation formation)
    {
        if (_own.Count > 0) Actions.SetFormation(_own, formation);
    }

    private void AskDismiss()
    {
        if (_own.Count == 0) return;
        var ids = _own.ToList();
        var body = ids.Count == 1
            ? "Dismiss this unit? Half of its weapons return to the island if it stands in your territory."
            : $"Dismiss {ids.Count} units? Half of their weapons return to the island if they stand in your territory.";
        Confirm(ids.Count == 1 ? "Dismiss unit" : "Dismiss units", body, "Dismiss", () => Actions.DismissUnits(ids));
    }

    /// <summary>Click keeps only this type, Shift+click removes it from the selection.</summary>
    private void PickType(IReadOnlyList<int> ids, bool remove)
    {
        var keep = remove ? Selection.Units.Where(id => !ids.Contains(id)).ToList() : ids.ToList();
        if (keep.Count > 0) Selection.SelectUnits(keep, add: false);
    }

    /// <summary>Control group that holds exactly these units, or 0.</summary>
    private int GroupOf()
    {
        for (var i = 1; i < 10; i++)
        {
            var g = Selection.UnitGroup(i);
            if (g.Count > 0 && g.Count == Selection.Units.Count && Selection.Group(i).Count == Selection.Ships.Count && g.All(Selection.IsUnitSelected)) return i;
        }
        return 0;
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

    private static string Role(UnitDefinition def)
    {
        if (def.Role == UnitRole.Melee) return $"Melee, {def.Damage} damage";
        return def.CanAttackShips ? $"Range {Fmt(def.Range)}, can fire at ships" : $"Range {Fmt(def.Range)}, {def.Damage} damage";
    }

    /// <summary>What the selection does: the shared activity, or the most common one with its count.</summary>
    private string Summary(int shown)
    {
        if (_activities.Count == 1) return _activities.Keys.First();
        var top = _activities.OrderByDescending(a => a.Value).ThenBy(a => a.Key, StringComparer.Ordinal).First();
        return $"{top.Value} {top.Key}";
    }

    private string AboardText(UnitState u) =>
        Sim.State.Ships.TryGetValue(u.EmbarkedShipId, out var s) ? $"Aboard {s.Name}." : "Aboard a ship.";

    private string Activity(UnitState u)
    {
        if (u.EmbarkedShipId != 0) return "aboard";
        if (u.HealingAtId != 0) return "healing";
        if (u.Engaged) return "fighting";
        if (u.HealTargetId != 0) return "walking to heal";
        if (u.BoardShipId != 0) return "walking to the ship";
        if (u.Orders.Count > 0)
            return u.Orders[0].Kind switch
            {
                UnitOrderKind.AttackMove => "on attack move",
                UnitOrderKind.Patrol => "patrolling",
                UnitOrderKind.Chase => "attacking",
                UnitOrderKind.Return => "returning",
                _ => "moving",
            };
        return u.Stance == UnitStance.Hold ? "standing ground" : "idle";
    }
}

/// <summary>One unit type of the selection (design S05 "Unit group"): count, name, role caption, health text and a
/// 130 px health bar on the right.</summary>
public sealed partial class UnitGroupRow : ClickCard
{
    private readonly KitLabel _count, _name, _role, _health;
    private readonly ThinBar _bar;

    public UnitGroupRow() : base(12, 8)
    {
        CustomMinimumSize = new Vector2(0, 56);
        var row = Ui.HBox(4);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        _count = Sel.Label("", UiFonts.BoldTabular, 15, UiTokens.Text2);
        _count.CustomMinimumSize = new Vector2(30, 0);
        _count.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _count.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(_count);
        var texts = Ui.VBox(0);
        texts.MouseFilter = MouseFilterEnum.Ignore;
        texts.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _role = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text3, ellipsis: true);
        _name.MouseFilter = _role.MouseFilter = MouseFilterEnum.Ignore;
        texts.AddChild(_name);
        texts.AddChild(_role);
        row.AddChild(texts);
        var right = Ui.VBox(8);
        right.MouseFilter = MouseFilterEnum.Ignore;
        right.CustomMinimumSize = new Vector2(142, 0);
        _health = Sel.Label("", UiFonts.RegularTabular, 12, UiTokens.Text2);
        _health.HorizontalAlignment = HorizontalAlignment.Right;
        _health.MouseFilter = MouseFilterEnum.Ignore;
        right.AddChild(_health);
        _bar = new ThinBar(1, UiTokens.Success, 5) { CustomMinimumSize = new Vector2(130, 5), SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        _bar.MouseFilter = MouseFilterEnum.Ignore;
        right.AddChild(_bar);
        row.AddChild(right);
    }

    public void Set(string count, string name, string role, int health, int max, Action<InputEventMouseButton>? clicked, TooltipSpec tip)
    {
        Sel.SetText(_count, count);
        Sel.SetText(_name, name);
        Sel.SetText(_role, role);
        Sel.SetText(_health, $"Health {health} / {max}");
        var share = max > 0 ? (float)health / max : 0f;
        _bar.Value = share;
        _bar.Fill = Sel.ShareBar(share);
        Clicked = clicked;
        Clickable = clicked is not null;
        Tip = tip;
    }
}

/// <summary>Formation row: label, Block or Line segmented toggle (180 x 30) and the hotkey.</summary>
public sealed partial class FormationRow : HBoxContainer
{
    private readonly SegmentedControl _toggle;
    private readonly Keycap _key;
    private string _keyText = "";

    public FormationRow(Action<int> changed)
    {
        AddThemeConstantOverride("separation", 12);
        var label = Sel.Label("Formation", UiFonts.Regular, 13, UiTokens.Text3);
        label.CustomMinimumSize = new Vector2(Sel.FactLabelWidth - 12, 0);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddChild(label);
        _toggle = new SegmentedControl([], 0, 0, 30) { CustomMinimumSize = new Vector2(180, 30) };
        _toggle.AddSegment("Block", null, 88, new TooltipSpec("Block", "Melee in front, ranged behind, in a compact square."));
        _toggle.AddSegment("Line", null, 88, new TooltipSpec("Line", "One wide row. Good for ranged units and wide fronts."));
        _toggle.SelectionChanged += changed;
        AddChild(_toggle);
        _key = new Keycap("O") { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        AddChild(_key);
    }

    public void Set(int selected, string key)
    {
        if (_toggle.Selected != selected) _toggle.Selected = selected;
        if (key == _keyText) return;
        _keyText = key;
        _key.Key = key;
    }
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI.Panels;

// Service buildings, shipyards (DD-060), castles (DD-071), towers and walls (DD-069, DD-073), gates and capture.
public sealed partial class BuildingPanel
{
    // ---------------------------------------------------------------- service buildings

    private void ServiceStatus()
    {
        var b = _b;
        string word;
        Tone tone;
        if (FireRules.IsBurning(b)) { word = "Burning"; tone = Tone.Danger; }
        else if (!b.Enabled) { word = "Paused"; tone = Tone.Neutral; }
        else if (_def.RequiresRoad && !b.IsRoadConnected) { word = "No road"; tone = Tone.Danger; }
        else { word = "In service"; tone = Tone.Success; }
        Rows.Take("status", () => new StatusLine()).Set(word, tone, _def.ServiceRadius > 0 ? $"Reach {_def.ServiceRadius} tiles" : "", UiTokens.Text2, null,
            _def.ServiceRadius > 0 ? new TooltipSpec("Reach", "One tile in the marked area is enough. Green buildings are served, amber ones miss the road.") : null);
        Log("Status: " + word);
        if (FireRules.IsBurning(b)) FireNotes();
        if (!string.IsNullOrEmpty(_def.Description)) Note("desc", _def.Description, caption: true);
        if (_def.ServiceRadius > 0) Log($"Service radius {_def.ServiceRadius} tiles");
        if (_def.ExtraServiceIds.Count > 0)
            Fact("also", "Also serves", Sel.And(_def.ExtraServiceIds.Select(ServiceName).ToList()));
        if (_def.ServiceId == Sim.Content.Balance.FireStationServiceId) Fact("firecart", "Fire cart", FireCartText());
        if (!_own) return;
        if (!b.Enabled) Primary("Resume", ToggleEnabled, "play");
        else if (_def.RequiresRoad && !b.IsRoadConnected)
            Primary("Build road", () => Tool?.SelectRoad(), "road", tip: new TooltipSpec("Build road", "Service buildings work along the road network.", null, "T"));
    }

    private string FireCartText()
    {
        if (FireRules.GetFireCart(Sim, _b) is not { } cart) return _b.Enabled ? "Ready at the station" : "Waits while the station is paused";
        var target = Sim.State.Buildings.TryGetValue(cart.TargetId, out var t) && Sim.Content.FindBuilding(t.DefId) is { } td ? td.Name : null;
        if (cart.Extinguishing) return target is null ? "Putting out the fire" : $"Putting out the fire at the {target}";
        return cart.Returning ? "Driving back to the station" : $"Driving to the {target ?? "fire"}";
    }

    // ---------------------------------------------------------------- shipyard

    private void ShipyardSection()
    {
        var yard = _b.Shipyard!;
        if (!_b.IsRoadConnected) Note("yard-road", "No road connection, so construction is paused.", UiTokens.DangerText);
        if (!_own) return;
        if (!_b.IsRoadConnected) Primary("Build road", () => Tool?.SelectRoad(), "road");
        Head("yard-head", "Build ships", $"Fleet {FleetRules.FleetCount(Sim, Player)} of {FleetRules.FleetLimit(Sim, Player)}");
        var orders = new List<OrderSpec>();
        foreach (var shipId in _def.BuildableShips)
        {
            if (Sim.Content.FindShip(shipId) is not { } ship) continue;
            var id = shipId;
            var seconds = ship.BuildTimeSeconds * FleetRules.BuildTimeFactor(_def, id);
            var check = new BuildShipCommand(_b.Id, id).Validate(Sim, Player);
            var reason = check.Success ? null : check.Reason switch
            {
                CommandRejectReason.NotUnlocked when ship.Unlock is { } unlock =>
                    $"Unlocks at {unlock.MinResidents} {Sim.Content.GetTier(unlock.TierId).Name} or higher. " +
                    $"You have {ConstructionRules.PlayerResidentsAtOrAbove(Sim, Player, unlock.TierId)} across all islands.",
                CommandRejectReason.InsufficientResources when check.Detail is { } resource =>
                    $"Not enough {GameText.ResourceName(Sim, resource)}.",
                _ => GameText.Rejection(check.Reason, check.Detail),
            };
            var holds = ship.CargoSlots == 1 ? "1 cargo hold" : $"{ship.CargoSlots} cargo holds";
            orders.Add(new OrderSpec("ship:" + id, ship.Name, "fleet", () => Actions.BuildShip(_b.Id, id),
                reason,
                new TooltipSpec(ship.Name, $"{holds} of {ship.SlotCapacity} t, top speed {Fmt(ship.MaxSpeed)}, upkeep {Fmt(ship.UpkeepPerMinute)} coins / min. Built in {Sel.Time(seconds)}.",
                    "Cost " + GameText.Cost(Sim, ship.BuildCost))));
        }
        Orders("yard-orders", orders);
        Head("yard-queue", "Queue", $"{yard.Queue.Count} of {Sim.Content.Balance.ShipyardMaxQueue}");
        if (yard.Queue.Count == 0) Note("yard-empty", "Nothing in the queue.", caption: true);
        for (var i = 0; i < yard.Queue.Count; i++)
        {
            var order = yard.Queue[i];
            var orderId = order.OrderId;
            var what = order.Kind == ShipyardOrderKind.Repair
                ? $"Repair {(Sim.State.Ships.TryGetValue(order.ShipId, out var rs) ? rs.Name : "ship")}"
                : Sim.Content.FindShip(order.ShipDefId)?.Name ?? order.ShipDefId;
            var pct = order.TotalTicks <= 0 ? 0 : 1.0 - (double)order.TicksRemaining / order.TotalTicks;
            var caption = i == 0 ? $"{pct * 100:0} %, ready in {Sel.Time(SimTime.TicksToSeconds(order.TicksRemaining))}" : "Waiting";
            Rows.Take("yard:" + orderId, () => new ProgressRow()).Set(what, caption, i == 0 ? (float)pct : 0,
                "Cancel", () => Actions.CancelShipBuild(_b.Id, orderId), TooltipSpec.Label("Cancel and get part of the cost back"));
            Log($"{what} {caption}");
        }
    }

    // ---------------------------------------------------------------- DD-071 castle training

    private void TrainingSection()
    {
        if (_b.Training is { Count: > 0 } && !_own) Note("training-foreign", "Training units.", UiTokens.Warning);
        if (!_own) return;
        var mil = Sim.Content.Military;
        Head("train-head", "Train units", $"Units {UnitRules.CountUnitsWithTraining(Sim.State, Player)} of {mil.MaxUnitsPerPlayer}");
        foreach (var unit in Sim.Content.Units)
        {
            if (unit.FactionOnly is not null) continue;
            var id = unit.Id;
            var n = Math.Max(1, _def.UnitsPerOrder);
            var one = new TrainUnitsCommand(_b.Id, id, 1).Validate(Sim, Player);
            var many = new TrainUnitsCommand(_b.Id, id, n).Validate(Sim, Player);
            var unlocked = UnitRules.IsUnlocked(Sim, Player, unit);
            var row = Rows.Take("train:" + id, () => new TrainRow());
            row.Set(unit.Name, (unlocked ? "" : "Locked, ") + GameText.Cost(Sim, unit.Cost), UnitTip(unit),
                ("+1", () => Actions.TrainUnits(_b.Id, id, 1), one.Success ? null : GameText.Rejection(one.Reason, one.Detail)),
                n > 1 ? ($"+{n}", () => Actions.TrainUnits(_b.Id, id, n), many.Success ? null : GameText.Rejection(many.Reason, many.Detail)) : null);
            Log($"{unit.Name} {GameText.Cost(Sim, unit.Cost)}");
        }
        Fact("weapons", "In storage", WeaponsText());
        Head("train-queue", "Queue", $"{_b.Training?.Count ?? 0} of {mil.TrainingQueueMax}");
        if (_b.Training is not { Count: > 0 } training)
        {
            Note("train-empty", "Nothing in training.", caption: true);
            return;
        }
        for (var i = 0; i < training.Count; i++)
        {
            var o = training[i];
            var name = Sim.Content.FindUnit(o.UnitDefId)?.Name ?? o.UnitDefId;
            var head = i == 0;
            var pct = head && o.TicksPerUnit > 0 ? 1.0 - (double)o.TicksRemaining / o.TicksPerUnit : 0;
            var caption = head ? (o.TicksRemaining == 0 ? "Waiting for free ground" : $"{pct * 100:0} %") : "Waiting";
            var index = i;
            Rows.Take("trainq:" + i + ":" + o.UnitDefId, () => new ProgressRow()).Set($"{o.Remaining}x {name}", caption, (float)pct,
                "Cancel", () => Actions.CancelTraining(_b.Id, index), TooltipSpec.Label("Cancel: coins and weapons of the units not trained yet come back"));
        }
    }

    private string WeaponsText()
    {
        var parts = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in Sim.Content.Units)
        foreach (var g in unit.Cost.Goods)
            if (seen.Add(g.Resource)) parts.Add($"{_settlement?.GetAmount(g.Resource) ?? 0} {Res(g.Resource)}");
        return parts.Count == 0 ? "Nothing needed" : string.Join(", ", parts);
    }

    private TooltipSpec UnitTip(UnitDefinition unit)
    {
        var body = $"Health {unit.MaxHealth}, {unit.Damage} damage every {Fmt(unit.CooldownSeconds)} s, range {Fmt(unit.Range)}, speed {Fmt(unit.Speed)}.";
        var strong = unit.VsUnitType.Where(kv => kv.Value > 1).Select(kv => Sim.Content.FindUnit(kv.Key)?.Name ?? kv.Key).ToList();
        if (unit.VsBuilding > 1) strong.Add("buildings");
        if (strong.Count > 0) body += $"\n\nStrong against {Sel.And(strong)}.";
        if (unit.CanAttackShips) body += " Can fire at ships.";
        string footer = $"Upkeep {Fmt(unit.UpkeepPerMinute)} coins / min, {unit.TransportSlots} ship {(unit.TransportSlots == 1 ? "slot" : "slots")}.";
        if (unit.Unlock is { } u && ConstructionRules.PlayerResidentsAtOrAbove(Sim, Player, u.TierId) < u.MinResidents)
            footer = $"Unlocks at {u.MinResidents} {Sim.Content.FindTier(u.TierId)?.Name ?? u.TierId} on all islands.";
        return new TooltipSpec(unit.Name, body, footer);
    }

    // ---------------------------------------------------------------- defense, gates, healing, capture

    private void MilitarySection()
    {
        var b = _b;
        var def = _def;
        if (def.Defense is { } defense)
        {
            var health = BuildingCombatRules.Health(def, b);
            var share = defense.MaxHealth > 0 ? health / (float)defense.MaxHealth : 1;
            Rows.Take("health", () => new MeterRow()).Set("Health", $"{health} / {defense.MaxHealth}", share, Sel.ShareBar(share));
            Log($"Health {health}/{defense.MaxHealth}");
            if (BuildingCombatRules.IsRepairing(b)) Note("repairing", $"Repairing, done in {Sel.Time(SimTime.TicksToSeconds(b.RepairTicksRemaining))}.", UiTokens.Success, caption: true);
            if (defense.Range > 0 && defense.Damage > 0)
                Fact("guns", "Guns", $"{defense.Damage} damage every {Fmt(defense.CooldownSeconds)} s, range {Fmt(defense.Range)} tiles");
            if (_own && b.Damage > 0 && !BuildingCombatRules.IsRepairing(b))
            {
                var (coins, goods) = BuildingCombatRules.RepairCost(def, b);
                var cost = GameText.Cost(Sim, new CostDefinition { Coins = coins, Goods = goods });
                var check = new RepairBuildingCommand(b.Id).Validate(Sim, Player);
                var id = b.Id;
                Primary("Repair", () => Actions.RepairBuilding(id), "repair", check.Success ? null : GameText.Rejection(check.Reason, check.Detail),
                    new TooltipSpec("Repair", $"Back to full health in {Sel.Time(SimTime.TicksToSeconds(BuildingCombatRules.RepairTicks(def, b)))}.", "Cost " + cost));
            }
        }
        if (def.Gate)
        {
            Note("gate", b.GateClosed ? "Gate closed. Nobody passes." : "Gate open for your units and allies.", b.GateClosed ? UiTokens.Warning : UiTokens.Success);
            if (_own)
            {
                var id = b.Id;
                var closed = b.GateClosed;
                Secondary(closed ? "Open gate" : "Close gate", () => Actions.SetGateOpen(id, closed), closed ? "play" : "stop", null,
                    new TooltipSpec(closed ? "Open gate" : "Close gate", closed ? "Your units and allies can pass again." : "Closes the gate for everyone, your own units too."));
            }
        }
        if (def.Heals && _own)
            Fact("healing", "Healing", $"{HealingRules.Occupants(Sim.State, b.Id)} of {Sim.Content.Military.HealCapacityPerBuilding} units inside");
        if (ConquestRules.Status(Sim, b.Id) is { } capture && (capture.Progress > 0 || capture.Capturer != 0))
        {
            var who = Sim.State.Players.TryGetValue(capture.ProgressOwnerId != 0 ? capture.ProgressOwnerId : capture.Capturer, out var p) ? p.Name : "an enemy";
            Note("capture", $"Being captured by {who}: {capture.Progress:0} %.", UiTokens.DangerText);
            Note("capture-state", capture.Block == CaptureBlock.None
                ? $"{capture.Attackers} units capture it, {capture.RatePerSecond:0.#} % per second."
                : HealthBars.CaptureBlockText(capture.Block) + ".", caption: true);
        }
    }
}

/// <summary>Queue row: title, caption, progress bar and a ghost Cancel button (shipyard and castle queues).</summary>
public sealed partial class ProgressRow : PanelContainer
{
    private readonly KitLabel _title, _caption;
    private readonly ThinBar _bar;
    private readonly ActionButton _cancel;

    public ProgressRow()
    {
        AddThemeStyleboxOverride("panel", Sel.Card(12, 8));
        var row = Ui.HBox(10);
        AddChild(row);
        var col = Ui.VBox(4);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var head = Ui.HBox(8);
        _title = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_title);
        _caption = Sel.Label("", UiFonts.RegularTabular, 12, UiTokens.Text2);
        _caption.HorizontalAlignment = HorizontalAlignment.Right;
        head.AddChild(_caption);
        col.AddChild(head);
        _bar = new ThinBar(0, UiTokens.Brass, 4) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddChild(_bar);
        row.AddChild(col);
        _cancel = new ActionButton("Cancel", ButtonKind.Ghost, ButtonSize.Compact);
        _cancel.CustomMinimumSize = new Vector2(0, 30);
        _cancel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_cancel);
    }

    public void Set(string title, string caption, float progress, string action, Action onClick, TooltipSpec? tip)
    {
        Sel.SetText(_title, title);
        Sel.SetText(_caption, caption);
        _bar.Value = progress;
        _cancel.Set(action, onClick, null, tip);
    }
}

/// <summary>Castle unit row: name, cost caption, +1 and +N buttons with disabled reasons.</summary>
public sealed partial class TrainRow : PanelContainer
{
    private readonly KitLabel _name, _cost;
    private readonly ActionButton _one, _many;
    private TooltipSpec? _tip;

    public TrainRow()
    {
        AddThemeStyleboxOverride("panel", Sel.Card(12, 6));
        MouseFilter = MouseFilterEnum.Pass;
        var row = Ui.HBox(8);
        AddChild(row);
        var col = Ui.VBox(0);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _name = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _cost = Sel.Label("", UiFonts.Regular, 12, UiTokens.Text2, ellipsis: true);
        col.AddChild(_name);
        col.AddChild(_cost);
        row.AddChild(col);
        _one = new ActionButton("+1", ButtonKind.Secondary, ButtonSize.Compact) { CustomMinimumSize = new Vector2(48, 32) };
        _many = new ActionButton("+5", ButtonKind.Secondary, ButtonSize.Compact) { CustomMinimumSize = new Vector2(48, 32) };
        _one.SizeFlagsVertical = _many.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_one);
        row.AddChild(_many);
    }

    public void Set(string name, string cost, TooltipSpec tip, (string Text, Action OnClick, string? Disabled) one, (string Text, Action OnClick, string? Disabled)? many)
    {
        Sel.SetText(_name, name);
        Sel.SetText(_cost, cost);
        if (_tip != tip) { _tip = tip; _name.Tip = tip; }
        _one.Set(one.Text, one.OnClick, one.Disabled, tip);
        _many.Visible = many is not null;
        if (many is { } m) _many.Set(m.Text, m.OnClick, m.Disabled, tip);
    }
}

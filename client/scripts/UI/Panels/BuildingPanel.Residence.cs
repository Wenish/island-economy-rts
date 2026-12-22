using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

// S02: residences. Happiness with trend, growth needs with supply level, services in reach, upgrade checklist
// (plus met, cross not met, lock needs an unlock), taxes. Primary Upgrade, disabled with the reason in one line below.
public sealed partial class BuildingPanel
{
    /// <summary>Last seen happiness per house and the last change (client-side trend, presentation only).</summary>
    private readonly Dictionary<int, (int Value, int Delta)> _happiness = new();

    private void ResidenceSection(ResidenceState r)
    {
        var tier = Sim.Content.FindTier(r.TierId);
        if (tier is null) return;
        HappinessMeter(r, tier);
        ResidenceWarnings(r, tier);
        NeedsSection(r, tier);
        var multi = Selection.Buildings.Count > 1 ? Selection.Buildings.Count : 0;
        if (multi > 0) Note("multi", $"{multi} houses of this tier are selected. Upgrade automatically applies to all of them.", UiTokens.Focus);
        if (tier.Upgrade is { } up && tier.UpgradeToTierId is { } nextId && _own) UpgradeSection(r, tier, up, nextId);
        Line("tax-line");
        Sim.State.Players.TryGetValue(_b.OwnerId, out var owner);
        var rate = owner is not null && owner.TaxRates.TryGetValue(tier.Id, out var p) ? p : Sim.Content.Balance.TaxRate.DefaultPercent;
        Fact("taxes", "Taxes", $"{Fmt(r.Residents * tier.TaxPerResidentPerMinute * rate / 100.0)} coins / min at {rate} % tax", null,
            new TooltipSpec("Taxes", $"Each {tier.Name} resident pays {Fmt(tier.TaxPerResidentPerMinute)} coins per minute at 100 %. Change the rate in Economy, Finance.",
                "Higher taxes lower happiness."));
    }

    private void HappinessMeter(ResidenceState r, PopulationTierDefinition tier)
    {
        var growth = tier.MinHappinessForGrowth;
        var upgrade = tier.Upgrade?.MinHappiness ?? 85;
        var color = r.Happiness >= upgrade ? UiTokens.Success : r.Happiness >= growth ? UiTokens.Warning : UiTokens.DangerText;
        Rows.Take("happiness", () => new MeterRow()).Set("Happiness", $"{r.Happiness} / 100", r.Happiness / 100f, color,
            new TooltipSpec("Happiness", $"Rises with supplied needs and lower taxes. From {growth} the house grows, from {upgrade} it can upgrade.",
                $"Below {Sim.Content.Balance.EmigrationHappinessThreshold} residents start to leave."));
        Log($"Happiness: {r.Happiness}/100");

        // Trend from the last change seen by this client, reason from the largest missing need.
        if (!_happiness.TryGetValue(_b.Id, out var seen)) seen = (r.Happiness, 0);
        else if (seen.Value != r.Happiness) seen = (r.Happiness, r.Happiness - seen.Value);
        _happiness[_b.Id] = seen;
        NeedDefinition? worst = null;
        var worstLoss = 0.0;
        foreach (var need in tier.Needs)
        {
            var sat = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v : 0;
            var loss = need.HappinessWeight * (1 - sat);
            if (loss > worstLoss + 0.01) { worst = need; worstLoss = loss; }
        }
        var trend = seen.Delta > 0 ? $"Rose by {seen.Delta} at the last check" : seen.Delta < 0 ? $"Fell by {-seen.Delta} at the last check" : "";
        string text;
        if (worst is not null && worstLoss >= 1)
            text = trend.Length > 0 ? $"{trend} while {NeedName(worst)} is missing." : $"{NeedName(worst)} missing costs {worstLoss:0} happiness.";
        else text = trend.Length > 0 ? trend + "." : "All needs are supplied.";
        Note("happiness-note", text, caption: true);
    }

    private void ResidenceWarnings(ResidenceState r, PopulationTierDefinition tier)
    {
        var balance = Sim.Content.Balance;
        // DD-049: plague, a doctor in range heals it, otherwise it runs its course.
        if (r.PlagueTicks > 0)
        {
            var doctor = PopulationRules.IsCovered(Sim, _b, balance.DoctorServiceId);
            var left = Math.Max(0, balance.PlagueDurationSeconds - SimTime.TicksToSeconds(r.PlagueTicks - 1));
            Note("plague", doctor
                ? $"Plague. Residents are dying and the house does not grow. A doctor in range is healing it."
                : $"Plague. Residents are dying and the house does not grow. No doctor in range, it ends in about {Sel.Time(left)}.", UiTokens.DangerText);
        }
        else if (r.PlagueImmuneTicks > 0)
            Note("immune", $"Immune to the plague for about {Sel.Time(SimTime.TicksToSeconds(r.PlagueImmuneTicks))}.", UiTokens.Success, caption: true);
        // DD-059: unhappy houses lose residents, empty houses decay to a ruin.
        if (PopulationRules.DecaySecondsLeft(Sim, _b) is { } decay)
            Note("decay", $"Empty house. It decays in about {Sel.Time(decay)}.", UiTokens.DangerText);
        if (PopulationRules.IsEmigrating(Sim, r) && r.Residents > 0)
            Note("emigration", $"Residents are leaving. Raise happiness above {balance.EmigrationHappinessThreshold}.", UiTokens.DangerText);
        else if (r.UnhappyTicks > 0 && r.PlagueTicks <= 0)
        {
            var left = Math.Max(0, balance.EmigrationDelaySeconds - SimTime.TicksToSeconds(r.UnhappyTicks));
            Note("unhappy", $"Unhappy. Residents leave in about {Sel.Time(left)}.", UiTokens.Warning);
        }
        // DD-033: goods reach a house only through a Marketplace in range.
        if (tier.Needs.Any(n => n.Kind == NeedKind.Good) && !PopulationRules.IsGoodsSupplied(Sim, _b))
            Note("no-market", "No Marketplace in range, so no goods reach this house.", UiTokens.DangerText);
        DowngradeWarning(r, tier);
    }

    // DD-047: entry requirements unmet, the house drops a tier after the tier's tolerance.
    private void DowngradeWarning(ResidenceState r, PopulationTierDefinition tier)
    {
        if (r.UnmetEntryTicks <= 0 || PopulationRules.PreviousTier(Sim, tier.Id) is not { } previous) return;
        var threshold = Sim.Content.Balance.NeedMetThreshold;
        var missing = new List<string>();
        foreach (var need in previous.Needs)
        {
            if (!need.RequiredForUpgrade) continue;
            bool met;
            if (need.Kind == NeedKind.Service)
                met = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v >= threshold : PopulationRules.IsCovered(Sim, _b, need.Target);
            else if (r.NeedSatisfaction.TryGetValue(need.Target, out var sat)) met = sat >= threshold;
            else if (!need.IsEitherOr) met = true; // good the current tier does not consume (DD-046)
            else
            {
                var tracked = need.Targets.Where(t => r.NeedSatisfaction.ContainsKey(t)).ToList();
                met = tracked.Count == 0 || tracked.Any(t => r.NeedSatisfaction[t] >= threshold);
            }
            if (!met) missing.Add(NeedName(need));
        }
        var interval = Math.Max(1, SimTime.SecondsToTicks(Sim.Content.Balance.PopulationIntervalSeconds));
        var tolerance = SimTime.SecondsToTicks(tier.DowngradeToleranceSeconds);
        var downAt = (tolerance / interval + 1) * interval;
        var seconds = Math.Max(0, downAt - r.UnmetEntryTicks) / SimConstants.TicksPerSecond;
        Note("downgrade", $"{(missing.Count > 0 ? Sel.And(missing) : "Entry needs")} missing. The house drops to {previous.Name} in about {Sel.Time(seconds)}.", UiTokens.DangerText);
    }

    private void NeedsSection(ResidenceState r, PopulationTierDefinition tier)
    {
        var shown = tier.Needs.Where(n => n.RequiredForGrowth || !n.RequiredForUpgrade).ToList();
        if (shown.Count == 0) return;
        Head("needs-head", "Needs for growth");
        var threshold = Sim.Content.Balance.NeedMetThreshold;
        foreach (var need in shown.Where(n => n.Kind == NeedKind.Good))
        {
            var sat = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v : 0;
            var met = sat >= threshold;
            var icon = need.IsEitherOr ? need.Targets[0] : need.Target;
            var value = met ? "Supplied" : need.RequiredForGrowth ? $"{sat * 100:0} %, missing" : $"{sat * 100:0} %";
            var color = met ? UiTokens.Success : need.RequiredForGrowth ? UiTokens.DangerText : UiTokens.Warning;
            Rows.Take("need:" + need.Target, () => new NeedRow(icon)).Set(NeedName(need), (float)sat, value, color,
                new TooltipSpec(NeedName(need), need.RequiredForGrowth
                        ? $"Needed to grow. Worth up to {need.HappinessWeight} happiness."
                        : $"Not needed to grow, worth up to {need.HappinessWeight} happiness.",
                    need.ConsumptionPerResidentPerMinute > 0 ? $"Each resident uses {need.ConsumptionPerResidentPerMinute:0.###} per minute." : null));
            Log($"{NeedName(need)}: {value}");
        }
        var marketNeeded = tier.Needs.Any(n => n.Kind == NeedKind.Good) && shown.All(n => n.Target != Sim.Content.Balance.GoodsSupplyServiceId);
        if (marketNeeded)
        {
            var supplied = PopulationRules.IsGoodsSupplied(Sim, _b);
            Check("svc:market", ServiceName(Sim.Content.Balance.GoodsSupplyServiceId) + " in reach", "", supplied ? ConditionState.Met : ConditionState.Missing);
        }
        foreach (var need in shown.Where(n => n.Kind == NeedKind.Service))
        {
            var covered = PopulationRules.IsNeedMet(Sim, r, need.Target) || PopulationRules.IsCovered(Sim, _b, need.Target);
            Check("svc:" + need.Target, NeedName(need) + " in reach", "", covered ? ConditionState.Met : ConditionState.Missing);
        }
    }

    private void UpgradeSection(ResidenceState r, PopulationTierDefinition tier, UpgradeRequirementDefinition up, string nextId)
    {
        var next = Sim.Content.FindTier(nextId);
        var nextHouse = next is not null ? Sim.Content.FindBuilding(next.ResidenceBuildingId)?.Name ?? next.Name : nextId;
        Line("upgrade-line");
        var threshold = Sim.Content.Balance.NeedMetThreshold;
        var met = 0;
        var total = 0;
        var missing = new List<string>();
        var checks = new List<(string Key, string Text, string Value, ConditionState State)>();

        foreach (var need in tier.Needs.Where(n => n.RequiredForUpgrade))
        {
            total++;
            if (need.Kind == NeedKind.Good)
            {
                var sat = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v : 0;
                if (sat >= threshold) { met++; checks.Add(("up:" + need.Target, NeedName(need), "Supplied", ConditionState.Met)); continue; }
                var stock = _settlement is null ? 0 : (need.IsEitherOr ? need.Targets : [need.Target]).Sum(t => _settlement.GetAmount(t));
                checks.Add(("up:" + need.Target, NeedName(need), stock == 0 ? "None in stock" : $"{sat * 100:0} %", ConditionState.Missing));
                missing.Add(need.IsEitherOr ? Res(need.Targets[0]) : Res(need.Target));
            }
            else
            {
                var covered = PopulationRules.IsNeedMet(Sim, r, need.Target) || PopulationRules.IsCovered(Sim, _b, need.Target);
                var building = ServiceBuilding(need.Target);
                var name = (building?.Name ?? need.Target) + " in reach";
                if (covered) { met++; checks.Add(("up:" + need.Target, name, "", ConditionState.Met)); continue; }
                var lockText = building is null ? null : LockText(building);
                checks.Add(("up:" + need.Target, name, lockText ?? "Not in reach", lockText is null ? ConditionState.Missing : ConditionState.Locked));
                missing.Add(building?.Name ?? need.Target);
            }
        }
        total++;
        if (r.Happiness >= up.MinHappiness) { met++; checks.Add(("up:happy", $"Happiness at least {up.MinHappiness}", r.Happiness.ToString(), ConditionState.Met)); }
        else
        {
            checks.Add(("up:happy", $"Happiness at least {up.MinHappiness}", r.Happiness.ToString(), ConditionState.Missing));
            missing.Add($"{up.MinHappiness - r.Happiness} more happiness");
        }
        total++;
        if (r.Residents >= up.MinResidents) { met++; checks.Add(("up:res", $"{up.MinResidents} residents", $"{r.Residents} of {up.MinResidents}", ConditionState.Met)); }
        else
        {
            checks.Add(("up:res", $"{up.MinResidents} residents", $"{r.Residents} of {up.MinResidents}", ConditionState.Missing));
            missing.Add($"{up.MinResidents - r.Residents} more residents");
        }
        if (up.Cost.Goods.Count > 0)
        {
            total++;
            var short_ = up.Cost.Goods.Where(g => _settlement is null || ConstructionRules.Available(_settlement, g.Resource) < g.Amount).ToList();
            if (_settlement?.BuildingMaterialLocked == true)
            {
                checks.Add(("up:mat", "Building material", "Kept for construction", ConditionState.Missing));
                missing.Add("released building material");
            }
            else if (short_.Count == 0) { met++; checks.Add(("up:mat", "Building material", "In stock", ConditionState.Met)); }
            else
            {
                var g = short_[0];
                var have = _settlement is null ? 0 : ConstructionRules.Available(_settlement, g.Resource);
                checks.Add(("up:mat", "Building material", $"{g.Amount - have} {Res(g.Resource)} short", ConditionState.Missing));
                missing.Add(Res(g.Resource));
            }
        }
        if (up.Cost.Coins > 0 && Sim.State.Players.TryGetValue(_b.OwnerId, out var owner) && owner.Treasury < up.Cost.Coins)
        {
            total++;
            checks.Add(("up:coins", "Coins", $"{up.Cost.Coins - (int)owner.Treasury} short", ConditionState.Missing));
            missing.Add("coins");
        }

        Head("upgrade-head", "Upgrade to " + nextHouse, $"{met} of {total} met");
        // Open conditions first; met ones fill up to six rows, the rest is one summary line.
        var open = checks.Where(c => c.State != ConditionState.Met).OrderBy(c => c.State == ConditionState.Locked).ToList();
        var done = checks.Where(c => c.State == ConditionState.Met).ToList();
        var shownOpen = open.Count <= 7 ? open : open.Take(6).ToList();
        var room = Math.Max(0, 6 - shownOpen.Count);
        var shownDone = done.Count <= room + 1 ? done : done.Take(room).ToList();
        foreach (var c in shownOpen.Concat(shownDone)) Check(c.Key, c.Text, c.Value, c.State);
        var moreOpen = open.Skip(shownOpen.Count).Select(c => c.Text).ToList();
        var moreDone = done.Skip(shownDone.Count).Select(c => c.Text).ToList();
        if (moreOpen.Count + moreDone.Count > 0)
        {
            var parts = new List<string>(2);
            if (moreOpen.Count > 0) parts.Add($"{moreOpen.Count} more missing");
            if (moreDone.Count > 0) parts.Add($"{moreDone.Count} more met");
            var body = (moreOpen.Count > 0 ? "Missing: " + string.Join(", ", moreOpen) + "." : "")
                + (moreOpen.Count > 0 && moreDone.Count > 0 ? "\n" : "")
                + (moreDone.Count > 0 ? "Met: " + string.Join(", ", moreDone) + "." : "");
            Note("upgrade-more", string.Join(", ", parts), moreOpen.Count > 0 ? UiTokens.DangerText : UiTokens.Text3, caption: true,
                tip: new TooltipSpec("Other conditions", body));
        }
        Note("upgrade-cost", "Cost " + GameText.Cost(Sim, up.Cost), caption: true);

        var blockers = PopulationRules.GetUpgradeBlockers(Sim, _b);
        // Short enough for one line: three names, then "and N more".
        var named = missing.Count > 4 ? [.. missing.Take(3), $"{missing.Count - 3} more"] : missing;
        var reason = blockers == UpgradeBlockers.None ? null : missing.Count > 0 ? "Needs " + Sel.And(named) + "." : string.Join(", ", GameText.UpgradeBlockers(blockers)) + ".";
        var id = _b.Id;
        Primary("Upgrade", () => Actions.Upgrade(id), reason is null ? "build" : "lock", reason is null ? null : reason,
            new TooltipSpec("Upgrade to " + nextHouse, $"Room for {next?.MaxResidentsPerResidence ?? 0} residents who pay more taxes and need more goods.", "Cost " + GameText.Cost(Sim, up.Cost)));
        FooterReason(reason);

        _footerTail = () => AutoUpgradeBox(r, id);
    }

    private void AutoUpgradeBox(ResidenceState r, int id)
    {
        var auto = Buttons.Take("auto", () => new CheckBoxRow("Upgrade automatically")
        {
            Tip = new TooltipSpec("Upgrade automatically", "Upgrades this house as soon as all conditions are met and the material is in stock.\n\n" +
                "Use it for whole streets with Ctrl+click on houses of one tier.", "Default: off. The house never downgrades because of this option."),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
        });
        auto.SetChecked(r.AutoUpgrade);
        auto.Changed = on =>
        {
            foreach (var houseId in Selection.Buildings.Count > 0 ? Selection.Buildings : [id]) Actions.SetAutoUpgrade(houseId, on);
        };
    }
}

/// <summary>Need row (S02): goods icon, name, supply bar, value right ("Supplied", "40 %, missing").</summary>
public sealed partial class NeedRow : HBoxContainer
{
    private readonly KitLabel _name, _value;
    private readonly ThinBar _bar;

    /// <summary>Creates a row.</summary>
    public NeedRow() : this("food") { }

    /// <summary>Creates a row with the icon of <paramref name="resource"/>.</summary>
    public NeedRow(string resource)
    {
        AddThemeConstantOverride("separation", 10);
        MouseFilter = MouseFilterEnum.Pass;
        CustomMinimumSize = new Vector2(0, 32);
        AddChild(Ui.Goods(resource, 28));
        _name = Sel.Label("", UiFonts.SemiBold, 14, UiTokens.Text, ellipsis: true);
        _name.CustomMinimumSize = new Vector2(86, 0);
        _name.SizeFlagsHorizontal = SizeFlags.Fill;
        AddChild(_name);
        _bar = new ThinBar(0, null, 5) { CustomMinimumSize = new Vector2(130, 5) };
        AddChild(_bar);
        _value = Ui.Text("", TextStyle.SmallStrong);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        _value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_value);
    }

    /// <summary>Updates the row.</summary>
    public void Set(string name, float share, string value, Color color, TooltipSpec? tip)
    {
        Sel.SetText(_name, name);
        _bar.Value = share;
        _bar.Fill = color == UiTokens.DangerText ? UiTokens.Danger : color;
        Sel.SetText(_value, value);
        Sel.SetColor(_value, color);
        if (_name.Tip != tip) _name.Tip = tip;
        if (_value.Tip != tip) _value.Tip = tip;
    }
}

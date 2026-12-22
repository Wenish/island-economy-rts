using System.Text;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>E02 Economy, population (key C, replaces the old city list): residents, houses, happiness and taxes of the
/// scope, one card per tier (reached filled with happiness, taxes and growth needs in percent, unreached outlined with
/// the start condition), the next building unlocks with progress (player wide, like the unlock rule) and the primary
/// "Show houses missing &lt;good&gt;", which marks those houses on the map.</summary>
public sealed partial class PopulationPage : EconomyPage
{
    private sealed class TierStat
    {
        public required PopulationTierDefinition Tier;
        public int Houses, Residents;
        public double HappinessSum, HappinessWeight, Taxes;
        public readonly List<(NeedDefinition Need, double Sum, int Weight)> Needs = new();
        public double Happiness => HappinessWeight > 0 ? HappinessSum / HappinessWeight : 0;
    }

    /// <summary>A need some houses lack: houses, label and marker icon.</summary>
    private sealed record Missing(string Label, string Icon, bool IsGood, List<int> Houses, List<string> TierNames);

    private KitLabel _residents = null!, _houses = null!, _happiness = null!, _taxes = null!;
    private HBoxContainer _cards = null!;
    private KitLabel _unlockTitle = null!;
    private ScrollRegion _unlocks = null!;
    private KitLabel _footerText = null!;
    private KitButton _primary = null!;
    private Missing? _missing;
    private string _cardsKey = "", _unlockKey = "";

    public override KitButton? Primary => _primary;

    protected override void Build()
    {
        var col = Ui.VBox(0);
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(col);

        var body = Ui.VBox(0);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        col.AddChild(Ui.Pad(body, 28, 19, 28, 0));
        body.GetParent<Control>().SizeFlagsVertical = SizeFlags.ExpandFill;

        var stats = Ui.HBox(0);
        stats.AddChild(Stat("Residents", out _residents, 22, 200));
        stats.AddChild(Stat("Houses", out _houses, 22, 200));
        stats.AddChild(Stat("Happiness", out _happiness, 22, 200));
        stats.AddChild(Stat("Taxes", out _taxes, 22, 200));
        _happiness.Tip = new TooltipSpec("Happiness", "Average of all houses, weighted by residents. Needs met, services in reach and the tax rate raise or lower it.");
        _happiness.MouseFilter = MouseFilterEnum.Stop;
        _taxes.Tip = new TooltipSpec("Taxes", "Coins per minute the residents of this scope pay at the current tax rates.", "Change the rates in the Finance tab.");
        _taxes.MouseFilter = MouseFilterEnum.Stop;
        body.AddChild(stats);
        body.AddChild(Ui.Gap(0, 12));
        body.AddChild(Ui.Divider());
        body.AddChild(Ui.Gap(0, 19));

        _cards = Ui.HBox(12);
        _cards.CustomMinimumSize = new Vector2(0, 300);
        body.AddChild(_cards);
        body.AddChild(Ui.Gap(0, 24));

        _unlockTitle = Ui.Overline("", small: true);
        body.AddChild(_unlockTitle);
        body.AddChild(Ui.Gap(0, 6));
        _unlocks = new ScrollRegion(0);
        body.AddChild(_unlocks);

        col.AddChild(Ui.Divider());
        var footer = Ui.HBox(12);
        _footerText = Ui.Text("", TextStyle.Secondary, ellipsis: true);
        _footerText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _footerText.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        footer.AddChild(_footerText);
        var tax = Ui.Secondary("Tax rates", () => W.ShowTab(EconomyTab.Finance));
        tax.CustomMinimumSize = new Vector2(180, tax.CustomMinimumSize.Y);
        tax.Tip = new TooltipSpec("Tax rates", "Opens the Finance tab, where you preview and apply tax rates per tier.");
        footer.AddChild(tax);
        _primary = Ui.Btn("Show houses missing goods", ButtonKind.Primary, ShowMissing, icon: "eye");
        _primary.CustomMinimumSize = new Vector2(312, _primary.CustomMinimumSize.Y);
        footer.AddChild(_primary);
        col.AddChild(Ui.Pad(footer, 28, 15, 24, 15));
    }

    public override void Refresh()
    {
        var stats = Collect(out var missing);
        var residents = stats.Sum(s => s.Residents);
        var houses = stats.Sum(s => s.Houses);
        var weight = stats.Sum(s => s.HappinessWeight);
        var happy = weight > 0 ? stats.Sum(s => s.HappinessSum) / weight : 0;
        SetText(_residents, EconomyWindow.N0(residents));
        SetText(_houses, EconomyWindow.N0(houses));
        var firstUpgrade = stats.FirstOrDefault()?.Tier.Upgrade?.MinHappiness ?? 70;
        SetText(_happiness, houses == 0 ? "-" : $"{Math.Round(happy)} / 100", houses == 0 ? UiTokens.Text3 : HappinessColor(happy, firstUpgrade));
        SetText(_taxes, $"{EconomyWindow.Signed(stats.Sum(s => s.Taxes))} / min");

        RefreshCards(stats);
        RefreshUnlocks();

        _missing = missing;
        if (missing is null)
        {
            SetText(_footerText, houses == 0 ? $"No houses on {W.ScopeName} yet." : $"Every house on {W.ScopeName} has what it needs.", UiTokens.Text2);
            _primary.Text = "Show houses missing goods";
            _primary.SetUiIcon("eye");
            _primary.DisabledReason = houses == 0 ? "There are no houses in this scope." : "No house lacks a good or a service right now.";
        }
        else
        {
            var tiers = missing.TierNames.Count == 1 ? Residence(missing.TierNames[0]) : "houses";
            var n = missing.Houses.Count;
            SetText(_footerText, $"{n} {(n == 1 ? Singular(tiers) : tiers)} {(n == 1 ? "lacks" : "lack")} {missing.Label} on {W.ScopeName}.", UiTokens.Text2);
            _primary.Text = $"Show houses missing {missing.Label}";
            _primary.SetUiIcon("eye");
            _primary.DisabledReason = null;
            _primary.Tip = new TooltipSpec("Show on the map", $"Marks the {n} {(n == 1 ? "house" : "houses")} on the map for {HouseMarkers.Seconds:0} seconds and moves the camera there.", "Esc removes the marks.");
        }
    }

    // ---------------------------------------------------------------- data

    private List<TierStat> Collect(out Missing? missing)
    {
        var stats = new List<TierStat>();
        var byTier = new Dictionary<string, TierStat>(StringComparer.Ordinal);
        foreach (var tier in Sim.Content.Tiers.OrderBy(t => t.Order))
        {
            if (tier.FactionOnly is not null) continue;
            var s = new TierStat { Tier = tier };
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && need.RequiredForGrowth) s.Needs.Add((need, 0, 0));
            stats.Add(s);
            byTier[tier.Id] = s;
        }
        Sim.State.Players.TryGetValue(Player, out var player);
        var tax = Sim.Content.Balance.TaxRate;
        var threshold = Sim.Content.Balance.NeedMetThreshold;
        var lacking = new Dictionary<string, (NeedDefinition Need, List<int> Houses, SortedSet<string> Tiers)>(StringComparer.Ordinal);
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.OwnerId != Player || b.Residence is not { } r || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            if (!W.InScope(b.SettlementId) || !byTier.TryGetValue(r.TierId, out var s)) continue;
            s.Houses++;
            s.Residents += r.Residents;
            var w = Math.Max(1, r.Residents);
            s.HappinessSum += r.Happiness * (double)w;
            s.HappinessWeight += w;
            var rate = player is not null && player.TaxRates.TryGetValue(r.TierId, out var p) ? p : tax.DefaultPercent;
            s.Taxes += r.Residents * s.Tier.TaxPerResidentPerMinute * rate / 100.0;
            for (var i = 0; i < s.Needs.Count; i++)
            {
                var (need, sum, weight) = s.Needs[i];
                s.Needs[i] = (need, sum + r.NeedSatisfaction.GetOrDefault(need.Target) * w, weight + w);
            }
            if (r.Residents <= 0) continue;
            foreach (var need in s.Tier.Needs)
            {
                if (r.NeedSatisfaction.GetOrDefault(need.Target) >= threshold) continue;
                if (!lacking.TryGetValue(need.Target, out var entry)) lacking[need.Target] = entry = (need, new List<int>(), new SortedSet<string>(StringComparer.Ordinal));
                entry.Houses.Add(b.Id);
                entry.Tiers.Add(s.Tier.Id);
            }
        }
        // Growth goods first, then other goods, then services. Most houses first.
        missing = lacking.Values
            .OrderBy(e => e.Need.Kind == NeedKind.Good ? e.Need.RequiredForGrowth ? 0 : 1 : 2)
            .ThenByDescending(e => e.Houses.Count)
            .ThenBy(e => e.Need.Target, StringComparer.Ordinal)
            .Select(e => new Missing(NeedLabel(e.Need), e.Need.Kind == NeedKind.Good ? (e.Need.IsEitherOr ? e.Need.Targets[0] : e.Need.Target) : "cat_public",
                e.Need.Kind == NeedKind.Good, e.Houses, e.Tiers.ToList()))
            .FirstOrDefault();
        return stats;
    }

    private string NeedLabel(NeedDefinition need)
    {
        if (need.Kind == NeedKind.Good)
            return need.IsEitherOr
                ? string.Join(" or ", need.Targets.Select(t => Sim.Content.FindResource(t)?.Name ?? t))
                : Sim.Content.FindResource(need.Target)?.Name ?? need.Target;
        return Sim.Content.Buildings.FirstOrDefault(b => b.FactionOnly is null && b.ProvidesService(need.Target))?.Name ?? need.Target;
    }

    private string Residence(string tierId)
    {
        var tier = Sim.Content.FindTier(tierId);
        var name = tier is null ? null : Sim.Content.FindBuilding(tier.ResidenceBuildingId)?.Name;
        return name is null ? "houses" : name + "s";
    }

    private static string Singular(string plural) => plural == "houses" ? "house" : plural.EndsWith('s') ? plural[..^1] : plural;

    private Color HappinessColor(double happiness, int upgradeMin) =>
        happiness >= upgradeMin ? UiTokens.Success
        : happiness >= Sim.Content.Balance.EmigrationHappinessThreshold ? UiTokens.Warning
        : UiTokens.DangerText;

    // ---------------------------------------------------------------- tier cards

    private void RefreshCards(List<TierStat> stats)
    {
        var threshold = Sim.Content.Balance.NeedMetThreshold;
        var reachedTop = -1;
        for (var i = 0; i < stats.Count; i++) if (stats[i].Houses > 0) reachedTop = i;
        var sb = new StringBuilder();
        foreach (var s in stats)
        {
            sb.Append(s.Tier.Id).Append(s.Houses).Append(':').Append(s.Residents).Append(':').Append(Math.Round(s.Happiness)).Append(':').Append(Math.Round(s.Taxes));
            foreach (var n in s.Needs) sb.Append(':').Append(n.Weight > 0 ? Math.Round(n.Sum / n.Weight * 100) : -1);
            sb.Append('|');
        }
        var key = sb.ToString();
        if (key == _cardsKey) return;
        _cardsKey = key;
        Clear(_cards);
        for (var i = 0; i < stats.Count; i++)
        {
            var s = stats[i];
            _cards.AddChild(s.Houses > 0 ? ReachedCard(s, threshold) : OpenCard(s, i, reachedTop, stats));
        }
    }

    private PanelContainer CardFrame(bool reached)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(160, 300) };
        card.AddThemeStyleboxOverride("panel", reached
            ? UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusPanel, 16, 14)
            : UiStyles.Box(Colors.Transparent, UiTokens.Line, 1, UiTokens.RadiusPanel, 16, 14));
        return card;
    }

    private static Control Head(PopulationTierDefinition tier, string sub, bool reached)
    {
        var head = Ui.HBox(12);
        var icon = Ui.Icon("tier_" + tier.Id, 28, reached ? UiTokens.Text : UiTokens.Text3);
        icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        head.AddChild(icon);
        var names = Ui.VBox(0);
        var name = Ui.Text(tier.Name, TextStyle.BannerTitle, reached ? UiTokens.Text : UiTokens.Text3, ellipsis: true);
        name.AddThemeFontSizeOverride("font_size", 17);
        names.AddChild(name);
        names.AddChild(Ui.Text(sub, TextStyle.Caption));
        names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(names);
        return head;
    }

    private static Control BigCount(int residents, bool reached)
    {
        var row = Ui.HBox(16);
        var n = Ui.Text(EconomyWindow.N0(residents), TextStyle.NumberLarge, reached ? UiTokens.Text : UiTokens.Text3);
        n.AddThemeFontSizeOverride("font_size", 32);
        row.AddChild(n);
        var unit = Ui.Text(residents == 1 ? "resident" : "residents", TextStyle.Small, UiTokens.Text3);
        unit.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        row.AddChild(Ui.Pad(unit, 0, 0, 0, 8));
        row.GetChild<Control>(1).SizeFlagsVertical = SizeFlags.ShrinkEnd;
        return row;
    }

    private static HBoxContainer Pair(string caption, Control value)
    {
        var row = Ui.HBox(8);
        var c = Ui.Text(caption, TextStyle.Caption);
        c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(c);
        row.AddChild(value);
        return row;
    }

    private Control ReachedCard(TierStat s, double threshold)
    {
        var card = CardFrame(true);
        var col = Ui.VBox(0);
        card.AddChild(col);
        col.AddChild(Head(s.Tier, $"{s.Houses} {(s.Houses == 1 ? "house" : "houses")}", true));
        col.AddChild(Ui.Gap(0, 12));
        col.AddChild(BigCount(s.Residents, true));
        col.AddChild(Ui.Gap(0, 12));

        var upgradeMin = s.Tier.Upgrade?.MinHappiness;
        var color = HappinessColor(s.Happiness, upgradeMin ?? 0);
        var value = Ui.Text(Math.Round(s.Happiness).ToString(EconomyWindow.Inv), TextStyle.SmallStrong, color);
        value.AddThemeFontOverride("font", UiFonts.BoldTabular);
        var leave = Sim.Content.Balance.EmigrationHappinessThreshold;
        var body = "Average of all houses of this tier. Needs met, services in reach and the tax rate raise or lower it.\n\n" +
                   (upgradeMin is { } m ? $"Below {m} a house cannot upgrade, below {leave} residents start to leave." : $"Below {leave} residents start to leave.");
        var tip = new TooltipSpec("Happiness", body, "Shown per house in the house panel.");
        var pair = Pair("Happiness", Tipped(value, tip));
        Tipped((KitLabel)pair.GetChild(0), tip);
        col.AddChild(pair);
        col.AddChild(Ui.Gap(0, 6));
        col.AddChild(new ThinBar((float)(s.Happiness / 100.0), color, 5));
        col.AddChild(Ui.Gap(0, 12));
        var taxes = Ui.Text($"{EconomyWindow.Signed(s.Taxes)} / min", TextStyle.SmallStrong, UiTokens.Text);
        taxes.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        col.AddChild(Pair("Taxes", taxes));

        col.AddChild(Ui.Gap(0, 16));
        string? worst = null;
        var worstValue = 2.0;
        if (s.Needs.Count > 0)
        {
            col.AddChild(Ui.Overline("Growth needs", small: true));
            col.AddChild(Ui.Gap(0, 6));
            foreach (var (need, sum, weight) in s.Needs)
            {
                var share = weight > 0 ? sum / weight : 0;
                var label = NeedLabel(need);
                if (share < threshold && share < worstValue) { worstValue = share; worst = label; }
                var row = Ui.HBox(8);
                row.CustomMinimumSize = new Vector2(0, 30);
                var icon = Ui.Goods(need.IsEitherOr ? need.Targets[0] : need.Target, 22);
                icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(icon);
                var n = Ui.Text(label, TextStyle.Small, UiTokens.Text, ellipsis: true);
                n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                n.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(n);
                var pct = Ui.Text($"{Math.Round(share * 100)} %", TextStyle.SmallStrong,
                    share >= threshold ? UiTokens.Success : share >= 0.5 ? UiTokens.Warning : UiTokens.DangerText);
                pct.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(pct);
                col.AddChild(row);
            }
        }
        col.AddChild(Ui.Spacer());
        var pill = worst is null
            ? Ui.Status("All needs met", Tone.Success)
            : worstValue >= 0.5 ? Ui.Status($"{worst} low", Tone.Warning) : Ui.Status($"{worst} missing", Tone.Danger);
        pill.Tip = worst is null
            ? new TooltipSpec("All needs met", "Every growth need of this tier is fully supplied, so houses can grow.")
            : new TooltipSpec($"{worst} for {s.Tier.Name}", $"Houses only grow while every growth need is supplied. Supply {worst} to their Marketplace.");
        col.AddChild(pill);
        return card;
    }

    private Control OpenCard(TierStat s, int index, int reachedTop, List<TierStat> stats)
    {
        var card = CardFrame(false);
        var col = Ui.VBox(0);
        card.AddChild(col);
        col.AddChild(Head(s.Tier, "none yet", false));
        col.AddChild(Ui.Gap(0, 12));
        col.AddChild(BigCount(0, false));
        col.AddChild(Ui.Spacer());
        Pill pill;
        if (index == reachedTop + 1)
        {
            if (index == 0)
            {
                var name = Singular(Residence(s.Tier.Id));
                pill = Ui.Status($"Build a {name}", Tone.Neutral);
                pill.Tip = new TooltipSpec(s.Tier.Name, $"Build a {name} near a Marketplace. Its residents move in as {s.Tier.Name}.");
            }
            else
            {
                var prev = stats[index - 1].Tier;
                var name = Singular(Residence(prev.Id));
                pill = Ui.Status($"Upgrade a {name}", Tone.Neutral);
                var min = prev.Upgrade?.MinHappiness ?? 70;
                pill.Tip = new TooltipSpec($"Reach {s.Tier.Name}",
                    $"A {name} can upgrade once its residents are at least {min} happy and every need of {prev.Name} is met.",
                    "Select a house to see its upgrade checklist.");
            }
        }
        else if (index < reachedTop)
        {
            var name = Residence(s.Tier.Id);
            pill = Ui.Status("All upgraded", Tone.Neutral);
            pill.Tip = new TooltipSpec(s.Tier.Name, $"Every {Singular(name)} in this scope has moved up to a higher tier.");
        }
        else
        {
            pill = Ui.Status("Locked", Tone.Neutral);
            var prev = index > 0 ? stats[index - 1].Tier.Name : "";
            pill.Tip = new TooltipSpec("Locked", $"Reach {prev} first.");
        }
        col.AddChild(pill);
        return card;
    }

    // ---------------------------------------------------------------- next unlocks

    private void RefreshUnlocks()
    {
        var groups = new SortedDictionary<(int Order, int Min, string Tier), List<string>>();
        foreach (var def in Sim.Content.Buildings)
        {
            if (def.FactionOnly is not null || def.Unlock is not { } u || ConstructionRules.IsUnlocked(Sim, Player, def)) continue;
            if (Sim.Content.FindTier(u.TierId) is not { } tier) continue;
            var k = (tier.Order, u.MinResidents, tier.Id);
            if (!groups.TryGetValue(k, out var list)) groups[k] = list = new();
            if (!list.Contains(def.Name)) list.Add(def.Name);
        }
        var rows = groups.Take(4).ToList();
        var sb = new StringBuilder();
        foreach (var ((_, min, tierId), names) in rows)
            sb.Append(tierId).Append(min).Append(':').Append(ConstructionRules.PlayerResidentsAtOrAbove(Sim, Player, tierId)).Append(':').Append(names.Count).Append('|');
        var key = sb.ToString();
        if (key == _unlockKey) return;
        _unlockKey = key;
        var tiers = rows.Select(r => r.Key.Tier).Distinct().ToList();
        var tierName = tiers.Count == 1 ? Sim.Content.FindTier(tiers[0])?.Name : null;
        _unlockTitle.Text = (tierName is null ? "Next unlocks on all islands" : $"Next unlocks, {tierName} on all islands").ToUpperInvariant();
        _unlocks.Clear();
        if (rows.Count == 0)
        {
            _unlocks.Content.AddChild(Ui.Pad(Ui.Text("Every building is unlocked.", TextStyle.Small, UiTokens.Text3), 0, 12, 0, 0));
            return;
        }
        foreach (var ((_, min, tierId), names) in rows)
        {
            var tier = Sim.Content.FindTier(tierId)!;
            var have = ConstructionRules.PlayerResidentsAtOrAbove(Sim, Player, tierId);
            var share = Math.Clamp(have / (double)Math.Max(1, min), 0, 1);
            var row = Ui.HBox(0);
            row.CustomMinimumSize = new Vector2(0, 52);
            var label = Ui.Text($"{min} {tier.Name}", TextStyle.CardTitle, ellipsis: true);
            label.CustomMinimumSize = new Vector2(122, 0);
            label.SizeFlagsHorizontal = SizeFlags.Fill;
            label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(label);
            var bar = new ThinBar((float)share, UiTokens.Brass, 6) { CustomMinimumSize = new Vector2(220, 6), SizeFlagsHorizontal = SizeFlags.Fill };
            row.AddChild(bar);
            row.AddChild(Ui.Gap(10));
            var pct = Ui.Text($"{Math.Floor(share * 100)} %", TextStyle.Small);
            pct.AddThemeFontOverride("font", UiFonts.RegularTabular);
            pct.CustomMinimumSize = new Vector2(60, 0);
            pct.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            pct.Tip = new TooltipSpec($"{min} {tier.Name}", $"You have {have} {tier.Name} or higher on all islands. At {min} these buildings unlock everywhere you have enough of them.");
            pct.MouseFilter = MouseFilterEnum.Stop;
            row.AddChild(pct);
            row.AddChild(Ui.Gap(10));
            var list = Ui.Text(string.Join(", ", names), TextStyle.Secondary, UiTokens.Text2, ellipsis: true);
            list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            list.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(list);
            _unlocks.Content.AddChild(row);
        }
    }

    // ---------------------------------------------------------------- primary

    private void ShowMissing()
    {
        if (_missing is not { } m || m.Houses.Count == 0) return;
        // Camera to the settlement with the most marked houses.
        var bySettlement = m.Houses
            .Where(id => Sim.State.Buildings.ContainsKey(id))
            .GroupBy(id => Sim.State.Buildings[id].SettlementId)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .FirstOrDefault();
        W.Close();
        W.Markers.Show(m.Houses, m.Icon, m.IsGood);
        if (bySettlement is not null)
        {
            var sum = Vector3.Zero;
            var n = 0;
            foreach (var id in bySettlement) { sum += W.WorldCenter(Sim.State.Buildings[id]); n++; }
            W.Camera.JumpTo(sum / Math.Max(1, n));
        }
        var count = m.Houses.Count;
        W.Hud.Toast($"{count} {(count == 1 ? "house" : "houses")} missing {m.Label} {(count == 1 ? "is" : "are")} marked on the map.", Palette.UiText);
    }
}

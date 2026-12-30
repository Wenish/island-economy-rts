using System.Globalization;
using System.Text;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI;

/// <summary>What a build card places.</summary>
public enum BuildEntryKind
{
    Building,
    /// <summary>DD-011 tree planting tool.</summary>
    Tree,
    /// <summary>DD-011 crop field planting tool.</summary>
    Field,
    /// <summary>DD-058 paved road or plaza (road tool with a surface).</summary>
    Surface,
}

/// <summary>One card of the build panel (H02): a building, a planting tool or a road surface, with its category,
/// the tier group that unlocks it, the art icon and the words search matches.</summary>
public sealed class BuildEntry
{
    public required string Key { get; init; }
    public required BuildEntryKind Kind { get; init; }
    public required string Name { get; init; }
    public required BuildingCategory Category { get; init; }
    public BuildingDefinition? Def { get; init; }
    public string? CropId { get; init; }
    public RoadKind Surface { get; init; }
    /// <summary>Index of the unlocking tier (0 = first tier), 99 = special buildings.</summary>
    public required int Group { get; init; }
    public required string GroupTitle { get; init; }
    /// <summary>Residents needed for the unlock (sort key inside the group).</summary>
    public int UnlockResidents { get; init; }
    /// <summary>Goods icon of the art tile, or null for <see cref="ArtIcon"/>.</summary>
    public string? ArtGood { get; init; }
    /// <summary>UI icon of the art tile when there is no output good.</summary>
    public string ArtIcon { get; init; } = "build";
    /// <summary>Lower-case words search matches: name, goods made and used, tier, category.</summary>
    public string Search { get; init; } = "";
}

/// <summary>Why a card is locked (DD-127). <paramref name="Text"/> is the short card text for locks without a tier,
/// <paramref name="Detail"/> the full sentence.</summary>
public readonly record struct BuildLock(string Text, string Detail)
{
    /// <summary>How far the player is, or null when the lock has nothing to measure.</summary>
    public UnlockProgress? Progress { get; init; }
}

/// <summary>Progress towards an unlock: <paramref name="Have"/> of <paramref name="Need"/>, what is counted, and a short
/// note for under the bar. <paramref name="TierId"/> is set when residents are counted, the card then shows the
/// numbers with the tier icon. <paramref name="Unit"/> follows the numbers ("min").</summary>
public readonly record struct UnlockProgress(int Have, int Need, string Title, string Note, string? TierId = null, string Unit = "")
{
    public float Share => Need <= 0 ? 0 : Math.Clamp(Have / (float)Need, 0, 1);
}

/// <summary>Dynamic state of a card: unlock, affordability on the island under the camera.</summary>
public readonly record struct BuildEntryState(BuildLock? Lock, int Coins, bool CoinsShort, string? MissingGood, int MissingAmount)
{
    public bool Locked => Lock is not null;
}

/// <summary>Builds the H02 card list from content (data-driven) and the texts of the building tooltip: purpose,
/// recipe, cost, upkeep, placement needs, balancing hint, controls. All player-visible text goes through
/// <see cref="Plain"/> so content strings follow the design text rules.</summary>
public static class BuildCatalog
{
    public static readonly BuildingCategory[] CategoryOrder =
        [BuildingCategory.Infrastructure, BuildingCategory.Residence, BuildingCategory.Production, BuildingCategory.Public, BuildingCategory.Storage, BuildingCategory.Maritime, BuildingCategory.Military];

    public static string CategoryName(BuildingCategory c) => c switch
    {
        BuildingCategory.Infrastructure => "Infrastructure",
        BuildingCategory.Residence => "Residences",
        BuildingCategory.Production => "Production",
        BuildingCategory.Public => "Public",
        BuildingCategory.Storage => "Storage",
        BuildingCategory.Maritime => "Maritime",
        BuildingCategory.Military => "Military",
        _ => c.ToString(),
    };

    public static string CategoryIcon(BuildingCategory c) => c switch
    {
        BuildingCategory.Infrastructure => "cat_infrastructure",
        BuildingCategory.Residence => "cat_residences",
        BuildingCategory.Production => "cat_production",
        BuildingCategory.Public => "cat_public",
        BuildingCategory.Storage => "cat_storage",
        BuildingCategory.Maritime => "cat_maritime",
        BuildingCategory.Military => "cat_military",
        _ => "build",
    };

    private static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Removes separators the design text rules forbid from content strings (middle dot, semicolon,
    /// dashes, ellipsis character, curly quotes).</summary>
    public static string Plain(string text)
    {
        if (text.Length == 0) return text;
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case ';':
                    sb.Append('.');
                    if (i + 2 < text.Length && text[i + 1] == ' ' && char.IsLower(text[i + 2]))
                    {
                        sb.Append(' ').Append(char.ToUpperInvariant(text[i + 2]));
                        i += 2;
                    }
                    break;
                case '\u00b7': sb.Append(','); break;
                case '\u2013' or '\u2014': sb.Append(','); break;
                case '\u2026': sb.Append("..."); break;
                case '\u2018' or '\u2019': sb.Append('\''); break;
                case '\u201c' or '\u201d': sb.Append('"'); break;
                case '\u00d7': sb.Append('x'); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString().Replace(" ,", ",").Replace(" . ", ". ");
    }

    // ---------------------------------------------------------------- entries

    /// <summary>All cards of one category in display order: tier groups, inside a group by unlock size and content
    /// order, every planting tool right after the building that harvests it (DD-011).</summary>
    public static List<BuildEntry> Entries(GameSimulation sim, BuildingCategory category)
    {
        var tiers = PlayerTiers(sim);
        var list = new List<(BuildEntry Entry, int Order)>();
        var order = 0;
        foreach (var def in sim.Content.Buildings)
        {
            order++;
            // DD-076: the player watchtower defends land too, so the Military tab lists it as well.
            var alsoMilitary = category == BuildingCategory.Military && def.Id == sim.Content.Military?.TowerBuildingId;
            if ((def.Category != category && !alsoMilitary) || def.FactionOnly is not null || !(def.Placeable || def.IsSettlementCore)) continue;
            if (list.Any(e => e.Entry.Def?.Id == def.Id)) continue;
            list.Add((BuildingEntry(sim, def, category, tiers), order));
        }
        if (category == BuildingCategory.Infrastructure)
        {
            foreach (var kind in new[] { RoadKind.Paved, RoadKind.Plaza1, RoadKind.Plaza2, RoadKind.Plaza3 })
            {
                if (RoadTypes.Definition(sim.Content.Balance, kind) is not { } road) continue;
                var (group, title) = TierGroup(sim, tiers, road.Unlock?.TierId);
                list.Add((new BuildEntry
                {
                    Key = "surface:" + kind, Kind = BuildEntryKind.Surface, Name = road.Name, Category = category, Surface = kind,
                    Group = group, GroupTitle = title, UnlockResidents = road.Unlock?.MinResidents ?? 0, ArtIcon = "road",
                    Search = $"{road.Name} road street {title} {CategoryName(category)}".ToLowerInvariant(),
                }, -100 + (int)kind));
            }
        }
        var sorted = list.OrderBy(e => e.Entry.Group).ThenBy(e => e.Entry.UnlockResidents).ThenBy(e => e.Order).Select(e => e.Entry).ToList();
        if (category != BuildingCategory.Production) return sorted;

        // DD-011: planting tools sit right after the building that harvests them.
        var result = new List<BuildEntry>(sorted.Count + 8);
        var shownCrops = new HashSet<string>(StringComparer.Ordinal);
        var treeShown = false;
        foreach (var entry in sorted)
        {
            result.Add(entry);
            if (entry.Def?.Harvest is not { } hv) continue;
            if (hv.Target == HarvestTarget.Tree && !treeShown)
            {
                result.Add(TreeEntry(sim, entry));
                treeShown = true;
            }
            else if (hv.Target == HarvestTarget.Field && hv.Crop is { } crop && shownCrops.Add(crop) && sim.Content.FindCrop(crop) is { } cdef)
                result.Add(FieldEntry(sim, cdef, entry.Group, entry.GroupTitle, entry.UnlockResidents));
        }
        // Crops or trees no building harvests yet still get a tool (data-driven content).
        var last = result.Count > 0 ? result[^1] : null;
        if (!treeShown) result.Add(TreeEntry(sim, last));
        foreach (var crop in sim.Content.Crops)
            if (shownCrops.Add(crop.Id)) result.Add(FieldEntry(sim, crop, last?.Group ?? 0, last?.GroupTitle ?? "Pioneers", last?.UnlockResidents ?? 0));
        return result;
    }

    private static List<PopulationTierDefinition> PlayerTiers(GameSimulation sim) => sim.Content.Tiers.Where(t => t.FactionOnly is null).ToList();

    private static (int Group, string Title) TierGroup(GameSimulation sim, List<PopulationTierDefinition> tiers, string? tierId)
    {
        if (tierId is null) return (0, tiers.Count > 0 ? tiers[0].Name : "Pioneers");
        var i = tiers.FindIndex(t => t.Id == tierId);
        return i < 0 ? (0, tiers.Count > 0 ? tiers[0].Name : "Pioneers") : (i, tiers[i].Name);
    }

    private static BuildEntry BuildingEntry(GameSimulation sim, BuildingDefinition def, BuildingCategory category, List<PopulationTierDefinition> tiers)
    {
        var tierId = def.Unlock?.TierId;
        var residents = def.Unlock?.MinResidents ?? 0;
        if (def.RequiresMonumentUnlock)
        {
            tierId = sim.Content.Balance.MonumentUnlock.TierId;
            residents = sim.Content.Balance.MonumentUnlock.MinResidents;
        }
        var (group, title) = def.RequiresTriumphCredit ? (99, "Special") : TierGroup(sim, tiers, tierId);
        var good = ArtGood(sim, def);
        var words = new StringBuilder(def.Name).Append(' ').Append(title).Append(' ').Append(CategoryName(category));
        if (def.Recipe is { } r)
        {
            foreach (var o in r.Outputs) words.Append(' ').Append(GameText.ResourceName(sim, o.Resource));
            foreach (var i in r.Inputs) words.Append(' ').Append(GameText.ResourceName(sim, i.Resource));
        }
        if (def.Harvest?.Crop is { } crop && sim.Content.FindCrop(crop) is { } c) words.Append(' ').Append(GameText.ResourceName(sim, c.Resource));
        return new BuildEntry
        {
            Key = $"{category}:b:{def.Id}", Kind = BuildEntryKind.Building, Name = def.Name, Category = category, Def = def,
            Group = group, GroupTitle = title, UnlockResidents = residents,
            ArtGood = good, ArtIcon = good is null ? ArtIconFor(sim, def) : "build",
            Search = words.ToString().ToLowerInvariant(),
        };
    }

    private static BuildEntry TreeEntry(GameSimulation sim, BuildEntry? near) => new()
    {
        Key = "tree", Kind = BuildEntryKind.Tree, Name = "Tree", Category = BuildingCategory.Production,
        Group = near?.Group ?? 0, GroupTitle = near?.GroupTitle ?? "Pioneers", UnlockResidents = near?.UnlockResidents ?? 0,
        ArtGood = UiIcons.HasGoods("wood") ? "wood" : null, ArtIcon = "build",
        Search = $"tree forest wood plant {near?.GroupTitle}".ToLowerInvariant(),
    };

    private static BuildEntry FieldEntry(GameSimulation sim, CropDefinition crop, int group, string title, int residents)
    {
        var name = GameText.ResourceName(sim, crop.Resource);
        return new BuildEntry
        {
            Key = "field:" + crop.Id, Kind = BuildEntryKind.Field, Name = name + " Field", Category = BuildingCategory.Production, CropId = crop.Id,
            Group = group, GroupTitle = title, UnlockResidents = residents,
            ArtGood = UiIcons.HasGoods(crop.Resource) ? crop.Resource : null, ArtIcon = "build",
            Search = $"{name} field plant {crop.Name} {title}".ToLowerInvariant(),
        };
    }

    private static string? ArtGood(GameSimulation sim, BuildingDefinition def)
    {
        string? id = def.Recipe?.Outputs.FirstOrDefault()?.Resource;
        if (id is null && def.Harvest?.Crop is { } crop) id = sim.Content.FindCrop(crop)?.Resource;
        if (id is null && def.QuarrySlots > 0) id = "bricks";
        if (id is null && def.Mining is { Deposit: var deposit }) id = deposit == DepositKind.Gold ? "gold" : "iron_ore";
        return id is not null && UiIcons.HasGoods(id) ? id : null;
    }

    private static string ArtIconFor(GameSimulation sim, BuildingDefinition def)
    {
        if (def.IsResidence && def.ResidenceTierId is { } tier && UiIcons.HasIcon("tier_" + tier)) return "tier_" + tier;
        if (def.IsSettlementCore) return "anchor";
        if (def.IsWarehouse) return "trade";
        if (def.StorageCapacityBonus > 0) return "storage";
        if (def.BuildableShips.Count > 0) return "fleet";
        if (def.FleetLimitBonus > 0) return "anchor";
        if (def.ServiceId == "fire" || def.Id.Contains("fire", StringComparison.Ordinal)) return "fire";
        if (def.Heals && def.Category == BuildingCategory.Public) return "health";
        if (def.Defense?.CanFire == true && !def.TrainsUnits) return "attack";
        if (def.MaxPerPlayer > 0 || def.RequiresMonumentUnlock || def.RequiresTriumphCredit) return "score";
        return CategoryIcon(def.Category);
    }

    // ---------------------------------------------------------------- state

    /// <summary>Unlock and cost state of a card for the local player and the island under the camera.</summary>
    public static BuildEntryState State(GameSimulation sim, int playerId, Simulation.State.SettlementState? settlement, BuildEntry e)
    {
        var treasury = sim.State.Players.TryGetValue(playerId, out var p) ? p.Treasury : 0;
        CostDefinition? cost = e.Kind switch
        {
            BuildEntryKind.Building => e.Def!.BuildCost,
            BuildEntryKind.Tree => sim.Content.Balance.TreePlantCost,
            BuildEntryKind.Field => sim.Content.FindCrop(e.CropId!)?.PlantCost,
            BuildEntryKind.Surface => RoadTypes.Definition(sim.Content.Balance, e.Surface)?.Cost,
            _ => null,
        };
        var coins = cost?.Coins ?? 0;
        string? missing = null;
        var missingAmount = 0;
        if (cost is not null && settlement is not null)
            foreach (var g in cost.Goods)
                if (ConstructionRules.Available(settlement, g.Resource) < g.Amount)
                {
                    missing = g.Resource;
                    missingAmount = g.Amount;
                    break;
                }
        return new BuildEntryState(Lock(sim, playerId, e), coins, coins > treasury, missing, missingAmount);
    }

    /// <summary>Lock of a card with the progress towards it, or null when the player can build it.</summary>
    public static BuildLock? Lock(GameSimulation sim, int playerId, BuildEntry e)
    {
        UnlockRequirement? unlock = e.Kind switch
        {
            BuildEntryKind.Building => e.Def!.Unlock,
            BuildEntryKind.Field => sim.Content.FindCropFarm(e.CropId!)?.Unlock, // DD-121
            BuildEntryKind.Surface => RoadTypes.Definition(sim.Content.Balance, e.Surface)?.Unlock,
            _ => null,
        };
        if (e.Def is { } def)
        {
            if (def.MaxPerPlayer > 0 && MonumentRules.CountForPlayer(sim, playerId, def.Id) >= def.MaxPerPlayer)
                return new BuildLock("Already built", $"You can build only {def.MaxPerPlayer} per player.");
            if (sim.State.Players.TryGetValue(playerId, out var player))
            {
                if (def.RequiresTriumphCredit)
                {
                    var owned = MonumentRules.CountForPlayer(sim, playerId, def.Id);
                    var credits = player.TriumphalArchCredits;
                    if (owned >= credits)
                        return new BuildLock("Defeat a rival", $"Defeat an opponent to unlock one. Conquer at least one of their settlements first. Built {owned} of {credits}.");
                }
                if (def.RequiresMonumentUnlock && !player.MonumentUnlocked)
                {
                    var rule = sim.Content.Balance.MonumentUnlock;
                    var tierName = sim.Content.FindTier(rule.TierId)?.Name ?? rule.TierId;
                    var happy = MonumentRules.HappyResidents(sim, playerId);
                    if (happy < rule.MinResidents)
                        return new BuildLock($"{rule.MinResidents} happy {tierName}", $"Needs {rule.MinResidents} {tierName} or higher with happiness {rule.MinHappiness} or more for {N(rule.Seconds / 60)} minutes. You have {happy}.")
                        {
                            Progress = new UnlockProgress(happy, rule.MinResidents, $"Happy {tierName}, all islands",
                                $"Counts {tierName} or higher with happiness {rule.MinHappiness} or more. Then keep them for {N(rule.Seconds / 60)} minutes.", rule.TierId),
                        };
                    var minutes = (int)Math.Ceiling(MonumentRules.SecondsUntilUnlock(sim, player) / 60);
                    var total = (int)Math.Ceiling(rule.Seconds / 60d);
                    return new BuildLock($"{minutes} min left", $"Keep {rule.MinResidents} happy {tierName} for {minutes} more minutes.")
                    {
                        Progress = new UnlockProgress(total - minutes, total, $"{rule.MinResidents} happy {tierName} kept",
                            $"Unlocks in {minutes} min. Starts over when you drop below {rule.MinResidents}.", Unit: "min"),
                    };
                }
            }
        }
        if (unlock is null) return null;
        if (e.Kind is BuildEntryKind.Building or BuildEntryKind.Field &&
            ConstructionRules.HasBuildingPopulation(sim, playerId, unlock)) return null;
        var have = ConstructionRules.PlayerResidentsAtOrAbove(sim, playerId, unlock.TierId);
        if (have >= unlock.MinResidents) return null;
        var tier = sim.Content.FindTier(unlock.TierId)?.Name ?? unlock.TierId;
        return new BuildLock($"{unlock.MinResidents} {tier}", $"Unlocks at {unlock.MinResidents} {tier} or higher on all your islands. You have {have}.")
        {
            Progress = new UnlockProgress(have, unlock.MinResidents, $"{tier} on all islands",
                $"{unlock.MinResidents - have} more to unlock it." + (HasHigherTier(sim, unlock.TierId) ? " Higher tiers count too." : ""), unlock.TierId),
        };
    }

    private static bool HasHigherTier(GameSimulation sim, string tierId) =>
        sim.Content.FindTier(tierId) is { } tier && sim.Content.Tiers.Any(t => t.FactionOnly is null && t.Order > tier.Order);

    // ---------------------------------------------------------------- tooltip texts

    /// <summary>"2 x 2 tiles".</summary>
    public static string FootprintText(BuildEntry e) =>
        e.Def is { } d ? $"{d.Footprint.Width} x {d.Footprint.Height} tiles" : e.Kind == BuildEntryKind.Surface ? "per tile" : "1 x 1 tile";

    /// <summary>Purpose sentence: content description plus who needs the output.</summary>
    public static string Purpose(GameSimulation sim, BuildEntry e)
    {
        switch (e.Kind)
        {
            case BuildEntryKind.Tree:
                return $"Plant trees on free land. Foresters fell grown trees for Wood. Grown after {N(sim.Content.Balance.TreeGrowthSeconds)} s, felled trees regrow.";
            case BuildEntryKind.Field:
            {
                var crop = sim.Content.FindCrop(e.CropId!);
                var name = crop is null ? "crop" : GameText.ResourceName(sim, crop.Resource);
                var farm = sim.Content.FindCropFarm(e.CropId!)?.Name;
                return $"Plant {name} fields on grass." + (farm is null ? "" : $" A {farm} harvests them.") +
                       (crop is null ? "" : $" Ripe after {N(crop.GrowthSeconds)} s, they regrow after the harvest.");
            }
            case BuildEntryKind.Surface:
            {
                var road = RoadTypes.Definition(sim.Content.Balance, e.Surface);
                return road is null ? "" : $"Carts and carriers move {N(road.SpeedFactor)}x faster on it. Draw over existing roads to pave them. Rivers get a stone bridge for {GameText.Cost(sim, sim.Content.Balance.StoneBridgeCost)} per tile.";
            }
        }
        var def = e.Def!;
        var text = Plain(def.Description).Trim();
        if (text.Length > 0 && !text.EndsWith('.')) text += ".";
        if (def.Recipe?.Outputs.FirstOrDefault() is { } output && NeedingTier(sim, output.Resource) is { } tier)
            text += $" {tier.Name} need {GameText.ResourceName(sim, output.Resource)}.";
        else if (def.ServiceId is { } service && NeedingTierForService(sim, service) is { } st && !text.Contains(st.Name, StringComparison.Ordinal))
            text += $" {st.Name} need it nearby.";
        return text.Trim();
    }

    private static PopulationTierDefinition? NeedingTier(GameSimulation sim, string resource)
    {
        foreach (var t in PlayerTiers(sim))
            foreach (var n in t.Needs)
                if (n.Kind == NeedKind.Good && (n.IsEitherOr ? n.Targets.Contains(resource) : n.Target == resource)) return t;
        return null;
    }

    private static PopulationTierDefinition? NeedingTierForService(GameSimulation sim, string service)
    {
        foreach (var t in PlayerTiers(sim))
            foreach (var n in t.Needs)
                if (n.Kind != NeedKind.Good && (n.IsEitherOr ? n.Targets.Contains(service) : n.Target == service)) return t;
        return null;
    }

    /// <summary>Cost of the card as (coins, goods).</summary>
    public static CostDefinition? Cost(GameSimulation sim, BuildEntry e) => e.Kind switch
    {
        BuildEntryKind.Building => e.Def!.BuildCost,
        BuildEntryKind.Tree => sim.Content.Balance.TreePlantCost,
        BuildEntryKind.Field => sim.Content.FindCrop(e.CropId!)?.PlantCost,
        BuildEntryKind.Surface => RoadTypes.Definition(sim.Content.Balance, e.Surface)?.Cost,
        _ => null,
    };

    /// <summary>"10 coins per minute while working", null without upkeep.</summary>
    public static string? Upkeep(BuildEntry e)
    {
        if (e.Def is not { UpkeepPerMinute: > 0 } d) return null;
        var text = $"{N(d.UpkeepPerMinute)} coins per minute";
        if (d.IdleUpkeepPerMinute is { } idle && idle < d.UpkeepPerMinute)
            text += idle <= 0 ? " while working" : $" while working, {N(idle)} when idle";
        return text;
    }

    /// <summary>Where it may stand and what it needs nearby, as one plain sentence.</summary>
    public static string Needs(GameSimulation sim, BuildEntry e)
    {
        switch (e.Kind)
        {
            case BuildEntryKind.Tree: return "Free grass or cleared forest in your territory";
            case BuildEntryKind.Field:
            {
                var crop = sim.Content.FindCrop(e.CropId!);
                var fert = crop is null ? null : sim.Content.FindFertility(crop.Fertility)?.Name ?? crop.Fertility;
                return fert is null ? "Grass in your territory" : $"Grass in your territory and {fert} fertility on the island";
            }
            case BuildEntryKind.Surface: return "Your territory, over grass or existing roads";
        }
        var d = e.Def!;
        var parts = new List<string>();
        if (d.IsSettlementCore) parts.Add("A coast with free land and a ship carrying the goods");
        if (d.RequiresCoast && !d.IsSettlementCore) parts.Add("On the coast, touching water");
        if (d.RequiresRiver) parts.Add("Half on a straight river");
        if (d.Mining is { } m) parts.Add(m.Deposit == DepositKind.Gold ? "A surveyed mountain edge with gold" : "A surveyed mountain edge with iron ore");
        else if (d.QuarrySlots > 0) parts.Add("A straight mountain edge with a free entrance");
        if (d.RequiredFertility is { } f) parts.Add($"{sim.Content.FindFertility(f)?.Name ?? f} fertility on the island");
        if (d.NaturalResource is { } nr) parts.Add($"{nr.MinTiles} {sim.Content.FindNaturalResource(nr.Resource)?.Name ?? nr.Resource} tiles within {nr.Radius} tiles");
        if (d.Harvest is { } hv)
            parts.Add(hv.Target == HarvestTarget.Tree ? $"Trees within {hv.Radius} tiles"
                : $"{(hv.Crop is { } c && sim.Content.FindCrop(c) is { } crop ? GameText.ResourceName(sim, crop.Resource) : "Crop")} fields {(hv.Radius == 1 ? "right next to it" : $"within {hv.Radius} tiles")}");
        if (d.QuarryRange > 0) parts.Add($"A quarry within {d.QuarryRange} walking tiles");
        if (d.FetchRadius > 0 && d.Recipe is { Inputs.Count: > 0 } r)
            parts.Add($"{string.Join(" and ", r.Inputs.Select(i => GameText.ResourceName(sim, i.Resource)))} producers within {d.FetchRadius} tiles");
        if (d.RequiresRoad) parts.Add("Road to a Trading Post or Marketplace");
        if (d.RequiresLandAccess) parts.Add("Grass or forest next to it for the road");
        if (parts.Count == 0) parts.Add(d.RequiresCoast ? "The coast" : d.BeachAllowed ? "Free land in your territory, also on the shore" : "Free land in your territory, not on the shore");
        var sb = new StringBuilder(parts[0]);
        for (var i = 1; i < parts.Count; i++)
            sb.Append(i == parts.Count - 1 ? " and " : ", ").Append(LowerFirst(parts[i]));
        return sb.ToString();
    }

    private static string LowerFirst(string s) =>
        s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    /// <summary>Extra rows of the building tooltip (service reach, storage, defence, training).</summary>
    public static IEnumerable<(string Label, string Value)> Extras(GameSimulation sim, BuildEntry e)
    {
        if (e.Def is not { } d) yield break;
        if (d.ServiceRadius > 0 && d.ServiceId is not null) yield return ("Reach", $"Residences within {d.ServiceRadius} tiles");
        if (d.StorageCapacityBonus > 0) yield return ("Storage", $"+{d.StorageCapacityBonus} for every good");
        if (d.FleetLimitBonus > 0) yield return ("Fleet", $"+{d.FleetLimitBonus} ships");
        if (d.Defense is { } def && d.FactionOnly is null) yield return ("Health", def.MaxHealth.ToString(CultureInfo.InvariantCulture));
        if (d.TrainsUnits) yield return ("Trains", $"Up to {d.UnitsPerOrder} units per order, {N(d.TrainSecondsPerUnit)} s each");
    }

    /// <summary>Balancing hint (New): how many producers keep a processor busy, or how many residents one building
    /// supplies. Null when nothing useful can be said.</summary>
    public static string? Hint(GameSimulation sim, BuildEntry e)
    {
        if (e.Def is not { Recipe: { CycleSeconds: > 0 } recipe } def) return null;
        if (recipe.Inputs.Count > 0)
        {
            var parts = new List<string>();
            foreach (var input in recipe.Inputs)
            {
                if (RawProducer(sim, input.Resource) is not { } producer) continue;
                var supply = Rate(producer, input.Resource);
                if (supply <= 0) continue;
                var n = input.Amount * 60.0 / recipe.CycleSeconds / supply;
                parts.Add(Count(n, producer.Name));
            }
            if (parts.Count == 0) return null;
            return $"One {def.Name} needs {string.Join(" and ", parts)} to work at full speed.";
        }
        var output = recipe.Outputs.FirstOrDefault();
        if (output is null) return null;
        var rate = output.Amount * 60.0 / recipe.CycleSeconds;
        var consumer = sim.Content.Buildings.FirstOrDefault(b => b.FactionOnly is null && b.Placeable && b.Recipe is { CycleSeconds: > 0 } r
            && r.Inputs.Any(i => i.Resource == output.Resource));
        if (consumer is not null)
        {
            var demand = consumer.Recipe!.Inputs.First(i => i.Resource == output.Resource).Amount * 60.0 / consumer.Recipe.CycleSeconds;
            var k = demand / rate;
            return k >= 0.85
                ? $"{Count(k, def.Name)} keep one {consumer.Name} busy."
                : $"One {def.Name} keeps {Count(1 / k, consumer.Name)} busy.";
        }
        foreach (var t in PlayerTiers(sim))
            foreach (var need in t.Needs)
                if (need.Kind == NeedKind.Good && need.ConsumptionPerResidentPerMinute > 0 && (need.IsEitherOr ? need.Targets.Contains(output.Resource) : need.Target == output.Resource))
                {
                    var residents = rate / need.ConsumptionPerResidentPerMinute;
                    var rounded = residents >= 100 ? Math.Round(residents / 10) * 10 : Math.Round(residents);
                    return $"One {def.Name} supplies about {rounded.ToString("0", CultureInfo.InvariantCulture)} {t.Name} with {GameText.ResourceName(sim, output.Resource)}.";
                }
        return null;
    }

    private static BuildingDefinition? RawProducer(GameSimulation sim, string resource)
    {
        BuildingDefinition? any = null;
        foreach (var b in sim.Content.Buildings)
        {
            if (b.FactionOnly is not null || !b.Placeable || b.Recipe is not { CycleSeconds: > 0 } r || r.Outputs.All(o => o.Resource != resource)) continue;
            if (r.Inputs.Count == 0) return b;
            any ??= b;
        }
        return any;
    }

    private static double Rate(BuildingDefinition b, string resource) =>
        b.Recipe!.Outputs.Where(o => o.Resource == resource).Sum(o => o.Amount) * 60.0 / b.Recipe.CycleSeconds;

    /// <summary>"one Sheep Farm", "2 Sheep Farms", "1.5 Sheep Farms".</summary>
    private static string Count(double n, string name)
    {
        var rounded = Math.Abs(n - Math.Round(n)) < 0.15 ? Math.Round(n) : Math.Round(n * 2) / 2;
        if (rounded <= 1.01 && rounded >= 0.99) return "one " + name;
        return N(rounded) + " " + name + "s";
    }

    /// <summary>Recipe sentence for the compact tooltip: "Turns 2 Wool into 1 Cloth every 31 s."</summary>
    public static string? RecipeSentence(GameSimulation sim, BuildEntry e)
    {
        if (e.Def?.Recipe is not { Outputs.Count: > 0 } r) return null;
        var outs = string.Join(" and ", r.Outputs.Select(o => $"{o.Amount} {GameText.ResourceName(sim, o.Resource)}"));
        if (r.Inputs.Count == 0) return $"Makes {outs} every {N(r.CycleSeconds)} s.";
        var ins = string.Join(" and ", r.Inputs.Select(i => $"{i.Amount} {GameText.ResourceName(sim, i.Resource)}"));
        return $"Turns {ins} into {outs} every {N(r.CycleSeconds)} s.";
    }

    /// <summary>Controls line at the foot of the tooltip.</summary>
    public static string Controls(BuildEntry e)
    {
        if (e.Def is { IsSettlementCore: true }) return "Click, then pick a spot on the coast. Your ship must carry the goods.";
        if (e.Kind is BuildEntryKind.Tree or BuildEntryKind.Field) return "Click to plant. Drag to fill an area, right click cancels.";
        if (e.Kind == BuildEntryKind.Surface) return "Click to pick it. Drag a path, right click cancels.";
        if (e.Def is { IsResidence: true }) return "Click to place. Drag to fill an area, R rotates, right click cancels.";
        if (e.Def is { Category: BuildingCategory.Military, Footprint: { Width: 1, Height: 1 }, Defense: not null, TrainsUnits: false })
            return "Click to place. Drag to build a line, right click cancels.";
        return "Click to place. R rotates, right click cancels.";
    }
}

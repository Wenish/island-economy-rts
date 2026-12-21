using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>Production chains derived from buildings.json for the AI (WP-2): who produces a good, which goods a
/// building consumes and at what rate. Built once per <see cref="ContentDatabase"/> and cached; every list keeps
/// content order, so the AI's choices are deterministic.</summary>
public sealed class AiEconomyModel
{
    private static readonly ConditionalWeakTable<ContentDatabase, AiEconomyModel> Cache = new();

    private readonly Dictionary<string, List<BuildingDefinition>> _producers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _materials = new(StringComparer.Ordinal);

    private AiEconomyModel(ContentDatabase content)
    {
        foreach (var def in content.Buildings)
            if (def.UpgradesTo is { } to) _upgradedFrom[to] = def.Id;
        foreach (var def in content.Buildings)
        {
            if (def.FactionOnly is not null) continue; // DD-069: pirate buildings are not the AI's to build
            foreach (var g in def.BuildCost.Goods) _materials.Add(g.Resource);
            if (def.Recipe is null || def.Recipe.CycleSeconds <= 0) continue;
            foreach (var o in def.Recipe.Outputs)
            {
                if (!_producers.TryGetValue(o.Resource, out var list)) _producers[o.Resource] = list = [];
                if (!list.Contains(def)) list.Add(def);
            }
        }
        // Precomputed (read-only afterwards): the model is shared across simulations and threads.
        foreach (var def in content.Buildings) _members[def.Id] = BuildMembers(def);
        foreach (var (good, producers) in _producers)
            _heads[good] = producers.Where(d => d.Recipe is { Inputs.Count: > 0 })
                .Select((d, i) => (Def: d, Index: i, Length: _members[d.Id].Count))
                .OrderBy(x => x.Length).ThenBy(x => x.Index).Select(x => x.Def).ToList();
    }

    public static AiEconomyModel For(ContentDatabase content) => Cache.GetValue(content, c => new AiEconomyModel(c));

    private readonly Dictionary<string, string> _upgradedFrom = new(StringComparer.Ordinal);

    /// <summary>DD-056: the placeable building an upgraded one started as (large/deep iron mine → iron mine);
    /// the id itself otherwise. The AI counts upgraded buildings as their base.</summary>
    public string BaseOf(string defId)
    {
        for (var i = 0; i < 8 && _upgradedFrom.TryGetValue(defId, out var from); i++) defId = from;
        return defId;
    }

    /// <summary>Buildings whose recipe outputs <paramref name="good"/>, in content order.</summary>
    public IReadOnlyList<BuildingDefinition> ProducersOf(string good) =>
        _producers.TryGetValue(good, out var list) ? list : [];

    /// <summary>Processors of <paramref name="good"/> (recipe with inputs): the chain heads, shortest chain first
    /// (fewest <see cref="ChainMembers"/>: cattle farm + butcher before grain farm + windmill + bakery), ties in
    /// content order.</summary>
    public IReadOnlyList<BuildingDefinition> ChainHeadsOf(string good) =>
        _heads.TryGetValue(good, out var list) ? list : [];

    private readonly Dictionary<string, List<BuildingDefinition>> _heads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<BuildingDefinition>> _members = new(StringComparer.Ordinal);

    /// <summary>True if the good is spent on construction (wood, tools, bricks). Chains don't count producers of such
    /// goods town-wide; a processor that consumes one gets its own producer in carrier reach instead.</summary>
    public bool IsMaterial(string good) => _materials.Contains(good);

    /// <summary>The building the AI builds for <paramref name="good"/> upstream of a processor: the first producer in
    /// content order (e.g. cattle farm for cattle, windmill for flour, iron mine for iron ore).</summary>
    public BuildingDefinition? UpstreamOf(string good) => ProducersOf(good).FirstOrDefault();

    /// <summary>Recipe goods per minute at full speed (outputs, or inputs with <paramref name="input"/>).</summary>
    public static double RatePerMinute(BuildingDefinition? def, string good, bool input = false)
    {
        if (def?.Recipe is not { CycleSeconds: > 0 } r) return 0;
        var list = input ? r.Inputs : r.Outputs;
        var sum = 0;
        foreach (var g in list)
            if (g.Resource == good) sum += g.Amount;
        return sum * 60.0 / r.CycleSeconds;
    }

    /// <summary>Every building of the chain of <paramref name="head"/> (head first, then its non-material
    /// upstream, recursively, without repeats).</summary>
    public IReadOnlyList<BuildingDefinition> ChainMembers(BuildingDefinition head) =>
        _members.TryGetValue(head.Id, out var list) ? list : BuildMembers(head);

    private List<BuildingDefinition> BuildMembers(BuildingDefinition head)
    {
        var result = new List<BuildingDefinition>();
        void Visit(BuildingDefinition d)
        {
            if (result.Contains(d)) return;
            result.Add(d);
            if (d.Recipe is null) return;
            foreach (var input in d.Recipe.Inputs)
                if (!IsMaterial(input.Resource) && UpstreamOf(input.Resource) is { } up) Visit(up);
        }
        Visit(head);
        return result;
    }

    /// <summary>True if the island can host <paramref name="def"/>: its required fertility, and for mines an ore
    /// deposit of the mine's kind.</summary>
    public static bool IslandSupports(IslandDefinition island, BuildingDefinition def)
    {
        if (def.RequiredFertility is { } f && !island.Fertilities.Contains(f)) return false;
        if (def.Mining is { } m)
            return m.Deposit switch
            {
                DepositKind.Iron => island.IronDeposits.Count > 0,
                DepositKind.Gold => island.GoldDeposits.Count > 0,
                _ => false,
            };
        return true;
    }

    /// <summary>Units of a building needed for <paramref name="units"/> (fractional) units of work, rounding up only
    /// when the shortfall exceeds <paramref name="slack"/> (2.08 cattle farms per butcher → 2).</summary>
    public static int UnitsFor(double units, double slack = Slack) =>
        units <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(units - slack));

    /// <summary>Shortfall (in building units) the AI accepts before planning one more building.</summary>
    public const double Slack = 0.15;
}

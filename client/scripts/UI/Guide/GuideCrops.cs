using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>One way to make a good that needs fertile land: the farm, and the workshop unless the farm makes the good itself.</summary>
public sealed record GuideCrop(string Good, BuildingDefinition Farm, BuildingDefinition? Workshop)
{
    public IEnumerable<BuildingDefinition> Buildings => Workshop is null ? [Farm] : [Farm, Workshop];
}

/// <summary>A good the guide wants made on an island. <paramref name="Settlement"/> is null before the island is settled.</summary>
public sealed record GuidePlot(GuideCrop Crop, IslandDefinition Island, SettlementState? Settlement);

/// <summary>DD-130: which goods the next tier needs from fertile land and on which known islands they grow. It only uses islands
/// the player has explored, so it never tells what an unknown island offers.</summary>
public sealed class GuideCrops
{
    private readonly Func<GameSimulation> _sim;
    private readonly int _player;
    private readonly GuideSites _sites;
    /// <summary>Per need the ways to meet it.</summary>
    private readonly List<List<GuideCrop>> _needs;

    public GuideCrops(Func<GameSimulation> sim, int player, PopulationTierDefinition tier, GuideSites sites)
    {
        _sim = sim;
        _player = player;
        _sites = sites;
        var model = AiEconomyModel.For(sim().Content);
        _needs = tier.Needs.Where(n => n.Kind == NeedKind.Good && n.RequiredForUpgrade)
            .Select(n => (n.IsEitherOr ? n.Targets : [n.Target]).SelectMany(g => Ways(model, tier, g)).ToList())
            .Where(ways => ways.Count > 0 && ways.TrueForAll(w => w.Farm.RequiredFertility is not null)).ToList();
    }

    private GameSimulation Sim => _sim();

    private IEnumerable<GuideCrop> Ways(AiEconomyModel model, PopulationTierDefinition tier, string good)
    {
        bool Open(BuildingDefinition d) => d.Placeable && d.FactionOnly is null && (d.Unlock is not { } u || Sim.Content.GetTier(u.TierId).Order <= tier.Order);
        foreach (var head in model.ProducersOf(good).Where(Open))
        {
            if (head.Recipe is not { Inputs.Count: > 0 } recipe) yield return new GuideCrop(good, head, null);
            else
                foreach (var farm in model.ProducersOf(recipe.Inputs[0].Resource).Where(Open)) yield return new GuideCrop(good, farm, head);
        }
    }

    /// <summary>Goods one of which is still missing on the known islands, one group per need.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Missing => _missing;
    private List<List<string>> _missing = [];

    /// <summary>What to make where. Own islands come first, then the known island that covers most, then the closest.</summary>
    public IReadOnlyList<GuidePlot> Plan()
    {
        var plots = new List<GuidePlot>();
        _missing = [];
        var own = Sim.State.Settlements.Values.Where(s => s.OwnerId == _player).ToList();
        if (own.Count == 0) return plots;
        var open = new List<List<GuideCrop>>();
        foreach (var ways in _needs)
        {
            // A farm that stands decides, then the oldest settlement that can grow it.
            var standing = (from s in own from w in ways where Has(s, w.Farm) select new GuidePlot(w, Island(s), s)).FirstOrDefault();
            var plot = standing ?? (from s in own from w in ways where Grows(Island(s), w) select new GuidePlot(w, Island(s), s)).FirstOrDefault();
            if (plot is not null) plots.Add(plot);
            else open.Add(ways);
        }
        while (open.Count > 0)
        {
            var home = Island(own[0]).Anchor;
            var best = Free().Select(i => (Island: i, Covers: open.Count(ways => ways.Exists(w => Grows(i, w)))))
                .Where(x => x.Covers > 0).OrderByDescending(x => x.Covers).ThenBy(x => x.Island.Anchor.DistanceSquared(home)).ThenBy(x => x.Island.Id, StringComparer.Ordinal)
                .Select(x => x.Island).FirstOrDefault();
            if (best is null) break;
            foreach (var ways in open.ToList())
            {
                if (ways.Find(w => Grows(best, w)) is not { } way) continue;
                plots.Add(new GuidePlot(way, best, null));
                open.Remove(ways);
            }
        }
        _missing = open.Select(ways => ways.Select(w => w.Good).Distinct().ToList()).ToList();
        return plots;
    }

    /// <summary>True if the home island alone cannot feed the next tier.</summary>
    public bool NeedsColony(IslandDefinition home) => _needs.Exists(ways => !ways.Exists(w => Grows(home, w)));

    /// <summary>Goods that known islands offer, for the list of what was found.</summary>
    public IEnumerable<string> Offers(IslandDefinition island) =>
        _needs.SelectMany(ways => ways).Where(w => Grows(island, w)).Select(w => w.Good).Distinct();

    /// <summary>Known islands without an own settlement that still have room for one. Islands of others only when nothing else is left to
    /// explore.</summary>
    private IEnumerable<IslandDefinition> Free()
    {
        var taken = Sim.State.Settlements.Values.Select(s => s.IslandId).ToHashSet();
        var all = Sim.Map.Definition.Islands.Where(i => i.Settleable && ExplorationRules.IsExplored(Sim, _player, i.Id)
            && !Sim.State.Settlements.Values.Any(s => s.OwnerId == _player && s.IslandId == i.Id) && _sites.HasRoom(i.Id)).ToList();
        var alone = all.Where(i => !taken.Contains(i.Id)).ToList();
        return NextUnknown() is null ? all : alone;
    }

    /// <summary>The closest island the player does not know yet, and the water in front of it to send the ship to.</summary>
    public (IslandDefinition Island, TilePos Water)? NextUnknown()
    {
        if (Sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == _player) is not { } ship) return null;
        var nav = WaterNavigation.For(Sim);
        var at = nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3) ?? WaterNavigation.TileAt(ship.X, ship.Y);
        var component = nav.ComponentOf(at);
        (IslandDefinition, TilePos)? best = null;
        var distance = long.MaxValue;
        foreach (var island in Sim.Map.Definition.Islands)
        {
            if (!island.Settleable || ExplorationRules.IsExplored(Sim, _player, island.Id)) continue;
            if (!_water.TryGetValue(island.Id, out var water)) _water[island.Id] = water = nav.NearestNavigable(island.Anchor, 80, component);
            if (water is not { } w || w.DistanceSquared(at) >= distance) continue;
            distance = w.DistanceSquared(at);
            best = (island, w);
        }
        return best;
    }

    private readonly Dictionary<string, TilePos?> _water = [];

    private IslandDefinition Island(SettlementState s) => Sim.Map.GetIsland(s.IslandId)!;

    private static bool Grows(IslandDefinition island, GuideCrop crop) => AiEconomyModel.IslandSupports(island, crop.Farm);

    private bool Has(SettlementState s, BuildingDefinition def) => Sim.State.Buildings.Values.Any(b => b.SettlementId == s.Id && b.DefId == def.Id && !b.IsRuin);
}

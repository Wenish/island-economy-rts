using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Way of a hunter to the edge of the wood and the wood tile he shoots into.</summary>
public sealed record HuntingTrip(List<TilePos> Path, TilePos Target);

/// <summary>DD-124: where the hunter of a building that lives from game could walk. Only for showing him: the output of these
/// buildings comes from the wood around them alone, nothing here changes or reads anything a rule depends on.</summary>
public static class HuntingTrips
{
    private const int StepTicks = SimConstants.TicksPerSecond;
    /// <summary>Kneeling, aiming, shooting and getting up.</summary>
    public const double WorkSeconds = 6;
    public static int WorkTicks => SimTime.SecondsToTicks(WorkSeconds);

    public static bool IsHunter(BuildingDefinition def) => def.NaturalResource?.Resource == "wildlife" && def.Recipe is not null;

    /// <summary>One of the places within reach from which he can shoot into the wood and be back before the shortest production
    /// cycle ends, chosen by <paramref name="pick"/>. Open ground beside the wood comes first, so he is not hidden by the trees,
    /// and rather not right at the hut. Null if there is no such place.</summary>
    public static HuntingTrip? Find(GameSimulation sim, BuildingState b, int pick)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        if (!IsHunter(def) || def.NaturalResource is not { } need || sim.Content.FindNaturalResource(need.Resource) is not { } game) return null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var (origin, player) = (b.Origin, b.OwnerId);
        var spare = SimTime.SecondsToTicks(def.Recipe!.CycleSeconds) - WorkTicks;
        var limit = spare / 2 * FootPaths.Straight / StepTicks;
        bool Walk(TilePos t) => HarvestRules.Walkable(sim, player, t) && HarvestRules.InRange(sim, player, origin, w, h, need.Radius, t);
        bool Wood(TilePos t) => sim.Grid.IsUsableResourceTile(game, origin, w, h, need.Radius, t);
        // Best group so far: 0 in the wood, 1 beside it, 2 beside it and some steps away from the hut.
        var best = -1;
        var places = new List<(TilePos At, TilePos Target)>();
        var search = new FootPaths.Search(sim.Map);
        search.Run(Footprint.AdjacentTiles(origin, def.Footprint.Width, def.Footprint.Height, b.Rotation), Walk,
            (_, cost) => cost <= limit, (node, cost) =>
            {
                if (sim.Grid.BuildingAt(node) != 0) return false; // DD-161: he passes gates but does not stop in them
                var inside = sim.Grid.HasTree(sim.Map.Index(node));
                foreach (var side in TilePos.Orthogonal)
                {
                    var next = node.Offset(side.X, side.Y);
                    if (!Wood(next)) continue;
                    var group = inside ? 0 : cost >= 2 * FootPaths.Straight ? 2 : 1;
                    if (group < best) break;
                    if (group > best) places.Clear();
                    best = group;
                    places.Add((node, next));
                    break;
                }
                return false;
            });
        if (places.Count == 0) return null;
        var (at, target) = places[(int)((uint)pick * 2654435761u % (uint)places.Count)];
        return new HuntingTrip(search.PathTo(at), target);
    }

    /// <summary>False if something stands in the way by now.</summary>
    public static bool IsOpen(GameSimulation sim, BuildingState b, HuntingTrip trip) =>
        FootPaths.PrefixValid(trip.Path, trip.Path.Count, t => HarvestRules.Walkable(sim, b.OwnerId, t));

    /// <summary>The hunter <paramref name="behind"/> ticks ago. He leaves at the start of the production cycle; null once he is home.</summary>
    public static MiningWorker? GetWorker(GameSimulation sim, BuildingState b, HuntingTrip trip, double behind = 0)
    {
        if (b.Status != ProductionStatus.Producing) return null;
        var (walk, work) = (HarvestRules.WalkTicks(trip.Path), WorkTicks);
        var t = Math.Max(0, b.ProductionTicks - behind);
        if (t >= 2 * walk + work) return null;
        var (w, h) = EconomyUtil.Size(sim.Content.GetBuilding(b.DefId), b);
        var returning = t >= walk + work;
        var (x, y) = FootPaths.Position(trip.Path, FootPaths.Exit(b.Origin, w, h, trip.Path[0]), returning ? 2 * walk + work - t : Math.Min(t, walk), StepTicks);
        return new MiningWorker(x, y, trip.Target, t >= walk && !returning, returning);
    }
}

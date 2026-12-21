using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>DD-070 natural reviers (docs/design/PirateRevier.md, "Revier einer Crew", "Wachstum", "Überschneidungen").
/// <list type="bullet">
/// <item>A revier is a list of islands (<see cref="PirateCrewState.RevierIslands"/>): the nest (or site) island, then
/// islands whose <see cref="SeaZones"/> touch the revier, nearest island centre to the nest first (ties: island index),
/// each added only while its centre is within the stage's maxReach and the zone water stays within the stage's water
/// budget (an island that doesn't fit is skipped, smaller ones may still follow). No randomness.</item>
/// <item>A tile is in the revier when its zone's island is in the list (island tiles included); open sea never is.
/// Reviers of different crews may overlap: tiles in two or more are contested waters.</item>
/// <item>Recomputed when the wave picks a site, on founding and on every stage upgrade (event
/// <see cref="SimEventType.PirateRevierExpanded"/> when it grew); saves without the list recompute it on load.
/// Without a list (but <see cref="PirateCrewState.HasRevier"/>) the old circle of revierRadius applies.</item>
/// </list></summary>
public static class PirateRevier
{
    /// <summary>Derived per revier list instance (lists are replaced, never edited): island mask, water tiles, bounds.</summary>
    private sealed class Info
    {
        public required bool[] Mask;
        public required int WaterTiles;
        public required int MinX, MinY, MaxX, MaxY;
    }

    private static readonly ConditionalWeakTable<List<int>, Info> Infos = new();

    public static SeaZones Zones(GameSimulation sim) => SeaZones.For(sim.Map, sim.Content.Pirates.Revier.ZoneMaxDistance);

    // ---------------------------------------------------------------- building

    /// <summary>Revier islands around <paramref name="nestIsland"/> for a nest at (<paramref name="x"/>,
    /// <paramref name="y"/>) of the 0-based <paramref name="stage"/> (see the class summary).</summary>
    public static List<int> Build(GameSimulation sim, int nestIsland, double x, double y, int stage)
    {
        var zones = Zones(sim);
        var rv = sim.Content.Pirates.Revier;
        var budget = (long)Math.Round(rv.WaterBudget * rv.StageBudgetFactors[Math.Clamp(stage, 0, rv.StageBudgetFactors.Count - 1)]);
        var reach = rv.StageMaxReach[Math.Clamp(stage, 0, rv.StageMaxReach.Count - 1)];
        var result = new List<int> { nestIsland };
        if (nestIsland < 0 || nestIsland >= zones.IslandCount) return result;

        var seen = new bool[zones.IslandCount];
        seen[nestIsland] = true;
        long water = zones.WaterTileCount(nestIsland);
        var frontier = new SortedSet<(double Distance, int Island)>();
        void Push(int island)
        {
            foreach (var n in zones.Neighbours(island))
            {
                if (seen[n]) continue;
                seen[n] = true;
                var (cx, cy) = zones.IslandCentre(n);
                frontier.Add((Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)), n));
            }
        }
        Push(nestIsland);
        while (frontier.Count > 0)
        {
            var next = frontier.Min;
            frontier.Remove(next);
            if (next.Distance > reach) break;
            var w = zones.WaterTileCount(next.Island);
            if (water + w > budget) continue;
            water += w;
            result.Add(next.Island);
            Push(next.Island);
        }
        return result;
    }

    /// <summary>Rebuilds the crew's revier around <paramref name="island"/> at its current stage (stage I before
    /// founding). With <paramref name="announce"/>, emits <see cref="SimEventType.PirateRevierExpanded"/> if it grew.</summary>
    public static void Recompute(GameSimulation sim, PirateCrewState crew, int island, bool announce)
    {
        var stage = crew.NestBuildingId != 0 ? crew.NestStage : 0;
        var islands = Build(sim, island, crew.RevierX, crew.RevierY, stage);
        var old = crew.RevierIslands;
        crew.RevierIslands = islands;
        if (!announce || (old is not null && islands.Count <= old.Count)) return;
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateRevierExpanded, 0)
        {
            EntityId = crew.NestBuildingId,
            Value = crew.Id,
            Message = islands.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
    }

    /// <summary>Island of the crew's nest, else the island whose zone holds the revier centre (or the nearest island
    /// centre); -1 without a revier.</summary>
    public static int NestIsland(GameSimulation sim, PirateCrewState crew)
    {
        if (PirateNestRules.NestSettlement(sim.State, crew) is { } nest) return sim.Map.GetIslandIndex(nest.IslandId);
        if (!crew.HasRevier) return -1;
        var zones = Zones(sim);
        var zone = zones.ZoneAt(WaterNavigation.TileAt(crew.RevierX, crew.RevierY));
        if (zone >= 0) return zone;
        var best = -1;
        var bestD = double.MaxValue;
        for (var i = 0; i < zones.IslandCount; i++)
        {
            var (cx, cy) = zones.IslandCentre(i);
            var d = (cx - crew.RevierX) * (cx - crew.RevierX) + (cy - crew.RevierY) * (cy - crew.RevierY);
            if (d < bestD) (best, bestD) = (i, d);
        }
        return best;
    }

    /// <summary>Saves from before DD-070: crews with a revier but no island list get it rebuilt (no event).</summary>
    public static void EnsureComputed(GameSimulation sim)
    {
        foreach (var crew in sim.State.PirateCrews)
        {
            if (!crew.HasRevier || crew.RevierIslands is not null) continue;
            var island = NestIsland(sim, crew);
            if (island >= 0) Recompute(sim, crew, island, announce: false);
        }
    }

    // ---------------------------------------------------------------- queries

    private static Info? InfoOf(GameSimulation sim, PirateCrewState crew)
    {
        if (!crew.HasRevier || crew.RevierIslands is not { } islands) return null;
        return Infos.GetValue(islands, list => CreateInfo(Zones(sim), sim.Map, list));
    }

    private static Info CreateInfo(SeaZones zones, TileMap map, List<int> islands)
    {
        var mask = new bool[zones.IslandCount];
        int water = 0, minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var island in islands)
        {
            if (island < 0 || island >= mask.Length || mask[island]) continue;
            mask[island] = true;
            var tiles = zones.WaterTiles(island);
            water += tiles.Length;
            foreach (var t in tiles)
            {
                int y = t / map.Width, x = t - y * map.Width;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        return new Info { Mask = mask, WaterTiles = water, MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY };
    }

    /// <summary>True if the tile (water or island tile) lies in the crew's revier; O(1).</summary>
    public static bool IsInRevier(GameSimulation sim, PirateCrewState crew, TilePos tile)
    {
        if (!crew.HasRevier) return false;
        if (InfoOf(sim, crew) is not { } info)
        {
            var dx = tile.X + 0.5 - crew.RevierX;
            var dy = tile.Y + 0.5 - crew.RevierY;
            var r = sim.Content.Pirates.RevierRadius;
            return dx * dx + dy * dy <= r * r;
        }
        var zone = Zones(sim).ZoneAt(tile);
        return zone >= 0 && info.Mask[zone];
    }

    public static bool IsInRevier(GameSimulation sim, PirateCrewState crew, double x, double y) =>
        IsInRevier(sim, crew, WaterNavigation.TileAt(x, y));

    /// <summary>True if the island belongs to the crew's revier (fallback: its centre within the circle).</summary>
    public static bool ContainsIsland(GameSimulation sim, PirateCrewState crew, int island)
    {
        if (!crew.HasRevier) return false;
        if (InfoOf(sim, crew) is { } info) return island >= 0 && island < info.Mask.Length && info.Mask[island];
        var (cx, cy) = Zones(sim).IslandCentre(island);
        var r = sim.Content.Pirates.RevierRadius;
        return (cx - crew.RevierX) * (cx - crew.RevierX) + (cy - crew.RevierY) * (cy - crew.RevierY) <= r * r;
    }

    /// <summary>Navigable water tiles of the revier zones (0 without an island list).</summary>
    public static int RevierWaterTiles(GameSimulation sim, PirateCrewState crew) => InfoOf(sim, crew)?.WaterTiles ?? 0;

    /// <summary>Uniformly drawn water tile of the revier zones (one draw from <paramref name="rng"/>); null without
    /// an island list or water.</summary>
    public static TilePos? RandomPatrolTile(GameSimulation sim, PirateCrewState crew, SimRandom rng)
    {
        if (InfoOf(sim, crew) is not { WaterTiles: > 0 } info) return null;
        var zones = Zones(sim);
        var pick = rng.Next(info.WaterTiles);
        var seen = new bool[info.Mask.Length];
        foreach (var island in crew.RevierIslands!)
        {
            if (island < 0 || island >= seen.Length || seen[island]) continue;
            seen[island] = true;
            var tiles = zones.WaterTiles(island);
            if (pick < tiles.Length) return sim.Map.PosOf(tiles[pick]);
            pick -= tiles.Length;
        }
        return null;
    }

    /// <summary>Number of crews whose revier contains the tile.</summary>
    public static int CrewsAt(GameSimulation sim, TilePos tile)
    {
        var n = 0;
        foreach (var crew in sim.State.PirateCrews)
            if (IsInRevier(sim, crew, tile)) n++;
        return n;
    }

    /// <summary>Contested waters: the tile lies in the reviers of two or more crews.</summary>
    public static bool IsContested(GameSimulation sim, TilePos tile) => CrewsAt(sim, tile) >= 2;

    /// <summary>Bounding box (inclusive tiles) of the revier water, for the deliberately vague rumor circle; the
    /// circle's box without an island list; null without a revier or water.</summary>
    public static (int MinX, int MinY, int MaxX, int MaxY)? Bounds(GameSimulation sim, PirateCrewState crew)
    {
        if (!crew.HasRevier) return null;
        if (InfoOf(sim, crew) is not { } info)
        {
            var r = sim.Content.Pirates.RevierRadius;
            return ((int)Math.Floor(crew.RevierX - r), (int)Math.Floor(crew.RevierY - r), (int)Math.Floor(crew.RevierX + r), (int)Math.Floor(crew.RevierY + r));
        }
        return info.WaterTiles == 0 ? null : (info.MinX, info.MinY, info.MaxX, info.MaxY);
    }

    /// <summary>Island mask of a revier list (index = island), for scoring hypothetical reviers.</summary>
    internal static bool[] Mask(SeaZones zones, List<int> islands)
    {
        var mask = new bool[zones.IslandCount];
        foreach (var i in islands)
            if (i >= 0 && i < mask.Length) mask[i] = true;
        return mask;
    }
}

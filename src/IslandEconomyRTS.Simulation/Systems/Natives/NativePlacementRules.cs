using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Natives;

/// <summary>A village site: chief hut origin (rotation 0) on an island, whether the chief hut is close to navigable
/// sea (barter by ship) and the good the tribe will offer.</summary>
public readonly record struct NativeVillageSite(TilePos Origin, int IslandIndex, bool Coastal, NativeOfferDefinition Offer);

/// <summary>DD-083 village placement at match start (docs/design/NativeSystem.md, "Aktivierung und Anzahl",
/// "Platzierung", "Dorf und Territorium"). No randomness: the result only depends on the map (and so on the seed).
/// <list type="bullet">
/// <item>Candidates: settleable islands that are no start island, no trader islet and at least count.minSizeClass.
/// Count = candidates / divisor of the lobby mode, at least count.min (if any candidate), at most
/// count.maxCandidateShare of the candidates, at most <see cref="SimConstants.MaxNativeTribes"/>.</item>
/// <item>Island fit: the island has the fertility of an offer (natives.json order) and the best chief hut site has
/// food in reach of a start workshop with a natural resource (fishing grounds, forest game).</item>
/// <item>Chief hut site per island: free buildable footprint off the beach within site.maxCoastDistance of the sea, so
/// the village sits at the island edge and never splits it. Coastal sites first, then the most free land in the
/// territory, then row-major origin.</item>
/// <item>Ranking, one island after the other: home distance tier (site.minDistanceFromHomes, then the relaxed
/// distances, then any), then spread (distance to the villages chosen so far, in steps of <see cref="SpreadStep"/>
/// up to minDistanceFromHomes), then coastal, then island index.</item>
/// <item>Village: settlement owned by the tribe, completed chief hut, start stock, the start workshops plus the offer
/// field and processor (with footpaths), the start huts and the start warriors.</item>
/// </list></summary>
public static class NativePlacementRules
{
    /// <summary>Tiles per spread step in the ranking (finer differences fall to the coastal criterion).</summary>
    public const int SpreadStep = 10;

    /// <summary>Tribes for <paramref name="candidates"/> candidate islands in <paramref name="mode"/> (see the class summary).</summary>
    public static int TribeCount(NativeCountDefinition count, NativeMode mode, int candidates)
    {
        if (candidates <= 0) return 0;
        var divisor = mode switch
        {
            NativeMode.Few => count.FewDivisor,
            NativeMode.Normal => count.NormalDivisor,
            NativeMode.Many => count.ManyDivisor,
            _ => 0,
        };
        if (divisor <= 0) return 0;
        var max = Math.Max(count.Min, (int)Math.Floor(candidates * count.MaxCandidateShare));
        return Math.Min(Math.Clamp(candidates / divisor, count.Min, max), SimConstants.MaxNativeTribes);
    }

    /// <summary>Display name of the tribe with 0-based <paramref name="index"/>; names repeat with a number.</summary>
    public static string TribeName(NativeDefinition natives, int index)
    {
        var names = natives.TribeNames;
        if (names.Count == 0) return $"Tribe {index + 1}";
        var round = index / names.Count;
        return round == 0 ? names[index % names.Count] : $"{names[index % names.Count]} {round + 1}";
    }

    /// <summary>Indices of the candidate islands (settleable, no start island, no trader islet, large enough), ascending.</summary>
    public static List<int> CandidateIslands(GameSimulation sim)
    {
        var map = sim.Map;
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var start in map.Definition.StartPositions) excluded.Add(start.HomeIslandId);
        foreach (var trader in map.Definition.Traders)
            if (trader.IslandId is { } id) excluded.Add(id);
        var minClass = sim.Content.Natives.Count.MinSizeClass;
        var result = new List<int>();
        for (var i = 0; i < map.Islands.Count; i++)
        {
            var island = map.Islands[i];
            if (!island.Settleable || island.Role == IslandRole.Start || excluded.Contains(island.Id)) continue;
            if (IslandShapes.ClassOf(map.IslandTileIndices(i).Length) < minClass) continue;
            result.Add(i);
        }
        return result;
    }

    /// <summary>Creates the tribes of a new match (nothing when natives are off or tribes exist already).</summary>
    public static void PlaceVillages(GameSimulation sim)
    {
        if (!sim.State.Match.NativesEnabled || sim.State.NativeTribes.Count > 0) return;
        var candidates = CandidateIslands(sim);
        var count = TribeCount(sim.Content.Natives.Count, sim.State.Match.NativeMode, candidates.Count);
        var sites = ChooseSites(sim, candidates, count);
        for (var i = 0; i < sites.Count; i++) CreateVillage(sim, i, sites[i]);
    }

    // ---------------------------------------------------------------- ranking

    /// <summary>Up to <paramref name="count"/> village sites in ranking order (see the class summary).</summary>
    public static List<NativeVillageSite> ChooseSites(GameSimulation sim, List<int> candidates, int count)
    {
        var site = sim.Content.Natives.Site;
        var waterDistance = new int[sim.Map.TileCount];
        var open = new List<(NativeVillageSite Site, int Tier, double X, double Y)>();
        foreach (var island in candidates)
        {
            if (BestSiteOnIsland(sim, island, waterDistance) is not { } s) continue;
            var (x, y) = SiteCentre(sim, s);
            open.Add((s, HomeTier(site, PirateNestRules.HomeDistance(sim, x, y)), x, y));
        }
        var chosen = new List<NativeVillageSite>();
        var centres = new List<(double X, double Y)>();
        while (chosen.Count < count && open.Count > 0)
        {
            var best = 0;
            var bestSpread = Spread(site, centres, open[0].X, open[0].Y);
            for (var i = 1; i < open.Count; i++)
            {
                var spread = Spread(site, centres, open[i].X, open[i].Y);
                var a = open[i];
                var b = open[best];
                var better = a.Tier != b.Tier ? a.Tier < b.Tier
                    : spread != bestSpread ? spread > bestSpread
                    : a.Site.Coastal != b.Site.Coastal ? a.Site.Coastal
                    : a.Site.IslandIndex < b.Site.IslandIndex;
                if (!better) continue;
                best = i;
                bestSpread = spread;
            }
            chosen.Add(open[best].Site);
            centres.Add((open[best].X, open[best].Y));
            open.RemoveAt(best);
        }
        return chosen;
    }

    /// <summary>0 = at least minDistanceFromHomes from every home island; one tier per relaxed distance; last any.</summary>
    private static int HomeTier(NativeSiteDefinition site, double homeDistance)
    {
        if (homeDistance >= site.MinDistanceFromHomes) return 0;
        var step = 0;
        while (step < site.RelaxedHomeDistances.Count && homeDistance < site.RelaxedHomeDistances[step]) step++;
        return 1 + step;
    }

    /// <summary>Distance to the nearest chosen village in whole <see cref="SpreadStep"/>s, capped at minDistanceFromHomes.</summary>
    private static int Spread(NativeSiteDefinition site, List<(double X, double Y)> centres, double x, double y)
    {
        var nearest = site.MinDistanceFromHomes;
        foreach (var (cx, cy) in centres) nearest = Math.Min(nearest, Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)));
        return (int)Math.Floor(nearest / SpreadStep);
    }

    public static (double X, double Y) SiteCentre(GameSimulation sim, NativeVillageSite site)
    {
        var fp = ChiefHutDefinition(sim.Content).Footprint;
        return Footprint.Center(site.Origin, fp.Width, fp.Height, 0);
    }

    public static BuildingDefinition ChiefHutDefinition(ContentDatabase content) => content.GetBuilding(content.Natives.Village.ChiefHutBuildingId);

    // ---------------------------------------------------------------- site on an island

    /// <summary>Best chief hut site on the island (see the class summary), or null when the island has no offer
    /// fertility, no fitting site or no food in reach. <paramref name="waterDistance"/> is scratch space.</summary>
    public static NativeVillageSite? BestSiteOnIsland(GameSimulation sim, int islandIndex, int[] waterDistance)
    {
        var map = sim.Map;
        var natives = sim.Content.Natives;
        NativeOfferDefinition? offer = null;
        foreach (var o in natives.Offers)
        {
            if (!map.Islands[islandIndex].Fertilities.Contains(o.Fertility)) continue;
            offer = o;
            break;
        }
        if (offer is null) return null;

        ComputeWaterDistance(map, islandIndex, waterDistance);
        var fp = ChiefHutDefinition(sim.Content).Footprint;
        TilePos? best = null;
        var bestCoastal = false;
        var bestRoom = -1;
        foreach (var idx in map.IslandTileIndices(islandIndex))
        {
            var origin = map.PosOf(idx);
            if (!SiteTilesOk(sim, origin, fp.Width, fp.Height, islandIndex, waterDistance)) continue;
            var coastal = NearNavigableSea(sim, origin, fp.Width, fp.Height, natives.Site.CoastalChiefHutMaxWaterDistance);
            if (best is not null && bestCoastal && !coastal) continue;
            var room = FreeLandInTerritory(sim, origin, islandIndex);
            if (best is not null && coastal == bestCoastal && room <= bestRoom) continue;
            best = origin;
            bestCoastal = coastal;
            bestRoom = room;
        }
        if (best is not { } site || !FoodInReach(sim, site)) return null;
        return new NativeVillageSite(site, islandIndex, bestCoastal, offer);
    }

    /// <summary>Footprint tiles free, unclaimed, buildable land off the beach of the island, the whole footprint within
    /// site.maxCoastDistance of the sea.</summary>
    private static bool SiteTilesOk(GameSimulation sim, TilePos origin, int w, int h, int islandIndex, int[] waterDistance)
    {
        var map = sim.Map;
        var maxCoast = sim.Content.Natives.Site.MaxCoastDistance;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = origin.Offset(x, y);
            if (!map.InBounds(p) || map.GetIslandIndex(p) != islandIndex) return false;
            var idx = map.Index(p);
            var terrain = map.GetTerrain(idx);
            if (!TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach) return false;
            if (waterDistance[idx] > maxCoast) return false;
            if (!sim.Grid.IsFree(idx) || sim.State.TerritorySettlement[idx] != 0 || MiningRules.IsReservedEntrance(sim, p)) return false;
        }
        return true;
    }

    /// <summary>Chebyshev distance of every island tile to the nearest sea tile (or map edge), by breadth-first search.</summary>
    private static void ComputeWaterDistance(TileMap map, int islandIndex, int[] distance)
    {
        var tiles = map.IslandTileIndices(islandIndex);
        var queue = new Queue<int>();
        foreach (var idx in tiles)
        {
            distance[idx] = int.MaxValue;
            var p = map.PosOf(idx);
            foreach (var o in TilePos.AllNeighbours)
            {
                var n = new TilePos(p.X + o.X, p.Y + o.Y);
                if (map.InBounds(n) && !map.IsWater(n)) continue;
                distance[idx] = 1;
                queue.Enqueue(idx);
                break;
            }
        }
        while (queue.Count > 0)
        {
            var idx = queue.Dequeue();
            var p = map.PosOf(idx);
            foreach (var o in TilePos.AllNeighbours)
            {
                var n = new TilePos(p.X + o.X, p.Y + o.Y);
                if (!map.InBounds(n) || map.GetIslandIndex(n) != islandIndex) continue;
                var ni = map.Index(n);
                if (distance[ni] <= distance[idx] + 1) continue;
                distance[ni] = distance[idx] + 1;
                queue.Enqueue(ni);
            }
        }
    }

    /// <summary>True if a navigable sea tile lies within <paramref name="range"/> tiles (Chebyshev) of the footprint.</summary>
    private static bool NearNavigableSea(GameSimulation sim, TilePos origin, int w, int h, int range)
    {
        var nav = WaterNavigation.For(sim);
        for (var y = origin.Y - range; y < origin.Y + h + range; y++)
        for (var x = origin.X - range; x < origin.X + w + range; x++)
            if (nav.IsNavigable(x, y)) return true;
        return false;
    }

    /// <summary>Free unclaimed buildable land off the beach of the island that the chief hut at <paramref name="origin"/>
    /// would claim (same disc as <see cref="GridIndex.RecomputeTerritory"/>).</summary>
    private static int FreeLandInTerritory(GameSimulation sim, TilePos origin, int islandIndex)
    {
        var map = sim.Map;
        var def = ChiefHutDefinition(sim.Content);
        var (w, h) = (def.Footprint.Width, def.Footprint.Height);
        var r = def.TerritoryRadius;
        var cx2 = 2 * origin.X + w;
        var cy2 = 2 * origin.Y + h;
        var limit = 4 * r * r;
        var room = 0;
        for (var y = origin.Y - r - 1; y <= origin.Y + h + r; y++)
        for (var x = origin.X - r - 1; x <= origin.X + w + r; x++)
        {
            if (!map.InBounds(x, y)) continue;
            var dx = 2 * x + 1 - cx2;
            var dy = 2 * y + 1 - cy2;
            if (dx * dx + dy * dy > limit) continue;
            var idx = map.Index(x, y);
            var terrain = map.GetTerrain(idx);
            if (map.GetIslandIndex(idx) != islandIndex || !TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach) continue;
            if (sim.Grid.IsFree(idx) && sim.State.TerritorySettlement[idx] == 0) room++;
        }
        return room;
    }

    /// <summary>True if a start workshop with a natural resource (fishing grounds, forest game) finds at least its
    /// minTiles of it within the territory radius plus its own radius of the chief hut.</summary>
    private static bool FoodInReach(GameSimulation sim, TilePos origin)
    {
        var content = sim.Content;
        var hut = ChiefHutDefinition(content);
        foreach (var start in content.Natives.Village.StartBuildings)
        {
            if (content.GetBuilding(start.Building).NaturalResource is not { } nr || content.FindNaturalResource(nr.Resource) is not { } resource) continue;
            var tiles = sim.Grid.CountNaturalResource(resource, origin, hut.Footprint.Width, hut.Footprint.Height, hut.TerritoryRadius + nr.Radius);
            if (tiles >= Math.Max(1, nr.MinTiles)) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- village

    /// <summary>The start workshops (natives.json startBuildings) followed by the offer's field and processor.</summary>
    public static List<BuildingDefinition> StartWorkshops(ContentDatabase content, NativeOfferDefinition offer)
    {
        var result = new List<BuildingDefinition>();
        foreach (var start in content.Natives.Village.StartBuildings)
            for (var i = 0; i < start.Count; i++) result.Add(content.GetBuilding(start.Building));
        result.Add(content.GetBuilding(offer.FieldBuildingId));
        if (offer.ProcessorBuildingId is { } processor) result.Add(content.GetBuilding(processor));
        return result;
    }

    /// <summary>Creates tribe <paramref name="index"/> with its start village at <paramref name="site"/> (see the class summary).
    /// Start workshops or huts without a site are skipped; the village builds them later.</summary>
    public static NativeTribeState CreateVillage(GameSimulation sim, int index, NativeVillageSite site)
    {
        var state = sim.State;
        var content = sim.Content;
        var natives = content.Natives;
        var island = sim.Map.Islands[site.IslandIndex];
        var tribe = new NativeTribeState
        {
            Id = SimConstants.NativeOwnerId(index),
            Name = TribeName(natives, index),
            IslandId = island.Id,
            OfferResource = site.Offer.Resource,
            Coastal = site.Coastal,
        };
        state.NativeTribes.Add(tribe);

        var village = new SettlementState
        {
            Id = state.AllocateEntityId(),
            OwnerId = tribe.Id,
            IslandId = island.Id,
            Name = tribe.Name,
            FoundedTick = state.Tick,
            TradingPostTier = 1,
        };
        village.Capacity = TradingPostRules.BaseCapacity(content, village);
        state.Settlements[village.Id] = village;

        var hutDef = ChiefHutDefinition(content);
        var chiefHut = ConstructionRules.CreateBuilding(sim, hutDef, tribe.Id, village.Id, site.Origin, 0);
        if (chiefHut.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, chiefHut, hutDef, emit: false);
        village.TradingPostBuildingId = chiefHut.Id;
        tribe.SettlementId = village.Id;
        tribe.ChiefHutBuildingId = chiefHut.Id;
        ConstructionRules.RecomputeCapacity(sim, village);
        foreach (var g in natives.Village.StartStock) ConstructionRules.AddToInventory(village, g.Resource, g.Amount);

        foreach (var def in StartWorkshops(content, site.Offer)) NativeVillageLayout.TryBuild(sim, tribe, village, chiefHut, def, startVillage: true);
        var residenceDef = content.GetBuilding(natives.Village.HutBuildingId);
        for (var i = 0; i < natives.Village.StartHuts; i++)
            if (NativeVillageLayout.TryBuild(sim, tribe, village, chiefHut, residenceDef, startVillage: true) is { Residence: { } r }) tribe.Workforce += r.Residents;

        var warrior = content.GetUnit(natives.Warriors.UnitId);
        for (var i = 0; i < natives.Warriors.Start; i++)
        {
            if (UnitRules.GroundNextTo(sim, chiefHut, hutDef, tribe.Id) is not { } tile) break;
            GameSimulation.CreateUnit(state, warrior, tribe.Id, tile.X + 0.5, tile.Y + 0.5, 0).Stance = UnitStance.Defensive;
        }
        return tribe;
    }
}

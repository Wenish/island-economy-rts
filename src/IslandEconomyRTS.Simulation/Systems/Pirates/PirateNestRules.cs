using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems.Pirates;

/// <summary>A nest Kontor site: origin and rotation of the Kontor and the water tile in front of its quay.</summary>
public readonly record struct PirateNestSite(TilePos Origin, int Rotation, TilePos Water, int IslandIndex);

/// <summary>DD-069 nest rules (docs/design/PirateSystem.md, "Nestplatz", "Welle", "Nest", "Zerstörung").
/// <list type="bullet">
/// <item>Site: one candidate per unsettled settleable island (the valid Kontor site closest to the centroid of the
/// players' Trading Posts), ranked by the DD-070 relaxation ladder (<see cref="RankSites(GameSimulation, PirateCrewState, out int)"/>):
/// never on another crew's nest or site island, reviers may overlap. No randomness.</item>
/// <item>Spawn: the map edge in the site's water body (<see cref="EdgeSpawn"/>), else the open sea nearest to the site
/// in that water body (<see cref="SpawnPoint"/>).</item>
/// <item>Founding: the nest Kontor (pirates.json nestBuildingId) is founded like a player Trading Post: coins from the
/// crew treasury, goods from the founder ship's cargo, the rest of the cargo into the nest inventory (the nest stock).
/// The nest settlement's tier is its 1-based nest stage.</item>
/// <item>Destruction: when the Kontor and every other defensive crew building are down, the top damaging player gets
/// the whole treasury and the nest goods fitting their ships near the Kontor (valuable first); the rest is lost.
/// All nest buildings become ruins without a settlement, the territory is released.</item>
/// </list></summary>
public static class PirateNestRules
{
    /// <summary>Tiles inward from the map edge searched for the wave's spawn tile.</summary>
    public const int EdgeSearchDepth = 6;

    public static BuildingDefinition NestDefinition(ContentDatabase content) => content.GetBuilding(content.Pirates.NestBuildingId);

    /// <summary>The crew's nest settlement (one per crew), or null.</summary>
    public static SettlementState? NestSettlement(GameState state, PirateCrewState crew)
    {
        if (crew.NestBuildingId == 0 || !state.Buildings.TryGetValue(crew.NestBuildingId, out var kontor)) return null;
        return state.Settlements.TryGetValue(kontor.SettlementId, out var s) && s.OwnerId == crew.Id ? s : null;
    }

    // ---------------------------------------------------------------- site selection

    /// <summary>Best nest site for <paramref name="crew"/> in priority order whose water tile passes
    /// <paramref name="accept"/> (e.g. reachable from the map edge or from the founder ship); null if none.</summary>
    public static PirateNestSite? ChooseSite(GameSimulation sim, PirateCrewState crew, Func<PirateNestSite, bool> accept) =>
        ChooseSite(sim, crew, accept, out _);

    /// <summary><see cref="ChooseSite(GameSimulation, PirateCrewState, Func{PirateNestSite, bool})"/> with the reason
    /// when no site qualifies (<see cref="PirateNoSiteReason.None"/> on success).</summary>
    public static PirateNestSite? ChooseSite(GameSimulation sim, PirateCrewState crew, Func<PirateNestSite, bool> accept,
        out PirateNoSiteReason reason)
    {
        var ranked = RankSites(sim, crew, out var freeIslands);
        foreach (var site in ranked)
        {
            if (!accept(site)) continue;
            reason = PirateNoSiteReason.None;
            return site;
        }
        reason = ranked.Count > 0 ? PirateNoSiteReason.NoReachableWater
            : freeIslands > 0 ? PirateNoSiteReason.NoValidSite : PirateNoSiteReason.NoFreeIsland;
        return null;
    }

    /// <summary>All candidate sites, best first (see the class summary).</summary>
    public static List<PirateNestSite> RankSites(GameSimulation sim, PirateCrewState crew) => RankSites(sim, crew, out _);

    /// <summary>DD-070 ranking (docs/design/PirateRevier.md "Robuste Nestplatzwahl"). Candidates: one site per settleable
    /// island without a settlement and not chosen as another crew's site. Tiers: 0 = at least minDistanceFromHomes from
    /// every home island and in no other crew's revier; 1 = the same distance, inside another revier (overlap is
    /// allowed); then one tier per relaxedHomeDistances step; last any free island. Tiers 0/1 by the zone-based
    /// <c>Threat</c> of the stage-I revier (highest first), then distance to the players' centroid; the relaxed tiers outside other
    /// reviers first, then farthest from the home islands. Ties: island order.</summary>
    public static List<PirateNestSite> RankSites(GameSimulation sim, PirateCrewState crew, out int freeIslands)
    {
        var map = sim.Map;
        var p = sim.Content.Pirates;
        var zones = PirateRevier.Zones(sim);
        var (cx, cy) = PlayerCentroid(sim);
        var homes = HomeIslandIndices(sim);
        var minHome = p.NestSite.MinDistanceFromHomes;
        var relaxed = p.NestSite.RelaxedHomeDistances;
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in sim.State.Settlements.Values) taken.Add(s.IslandId);
        foreach (var other in sim.State.PirateCrews)
            if (other.Id != crew.Id && other.HasSite && other.RevierIslands is [var siteIsland, ..] && siteIsland >= 0 && siteIsland < map.Islands.Count)
                taken.Add(map.Islands[siteIsland].Id);
        var targets = new List<(double X, double Y, int Owner, bool Home)>();
        var lanes = new List<(double AX, double AY, double BX, double BY)>();
        CollectTargetsAndLanes(sim, targets, lanes);

        freeIslands = 0;
        var ranked = new List<(int Tier, int Sub, int Threat, double Key, int Island, PirateNestSite Site)>();
        for (var i = 0; i < map.Islands.Count; i++)
        {
            var isl = map.Islands[i];
            if (!isl.Settleable || taken.Contains(isl.Id)) continue;
            freeIslands++;
            if (BestSiteOnIsland(sim, i, cx, cy) is not { } site) continue;
            var (sx, sy) = SiteCentre(sim, site);
            var homeDist = DistanceToIslands(map, homes, sx, sy);
            var foreign = InOtherRevier(sim, crew, i);
            int tier;
            if (homeDist >= minHome) tier = foreign ? 1 : 0;
            else
            {
                var step = 0;
                while (step < relaxed.Count && homeDist < relaxed[step]) step++;
                tier = 2 + step;
            }
            if (tier <= 1)
            {
                var mask = PirateRevier.Mask(zones, PirateRevier.Build(sim, i, sx, sy, 0));
                var centroidDist = Math.Sqrt((sx - cx) * (sx - cx) + (sy - cy) * (sy - cy));
                ranked.Add((tier, 0, Threat(zones, mask, targets, lanes), centroidDist, i, site));
            }
            else ranked.Add((tier, foreign ? 1 : 0, 0, -homeDist, i, site));
        }
        ranked.Sort(static (a, b) => a.Tier != b.Tier ? a.Tier.CompareTo(b.Tier)
            : a.Sub != b.Sub ? a.Sub.CompareTo(b.Sub)
            : a.Threat != b.Threat ? b.Threat.CompareTo(a.Threat)
            : a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Island.CompareTo(b.Island));
        return ranked.ConvertAll(r => r.Site);
    }

    /// <summary>True if the island lies in the revier of another crew.</summary>
    private static bool InOtherRevier(GameSimulation sim, PirateCrewState crew, int island)
    {
        foreach (var other in sim.State.PirateCrews)
            if (other.Id != crew.Id && PirateRevier.ContainsIsland(sim, other, island)) return true;
        return false;
    }

    /// <summary>Tiles between two samples of a sea lane in the zone-based <c>Threat</c>.</summary>
    public const double LaneSampleStep = 4;

    /// <summary>DD-070: what a revier (island <paramref name="mask"/> over <paramref name="zones"/>) can prey on: player
    /// secondary settlements whose Trading Post centre lies in it, the players owning them and the sea lanes with a
    /// sample (every <see cref="LaneSampleStep"/> tiles, both ends included) in it.</summary>
    public static int Threat(SeaZones zones, bool[] mask, List<(double X, double Y, int Owner, bool Home)> targets,
        List<(double AX, double AY, double BX, double BY)> lanes)
    {
        bool In(double x, double y)
        {
            var zone = zones.ZoneAt(WaterNavigation.TileAt(x, y));
            return zone >= 0 && zone < mask.Length && mask[zone];
        }
        var score = 0;
        var owners = 0L;
        foreach (var t in targets)
        {
            if (t.Home || !In(t.X, t.Y)) continue;
            score += ColonyThreat;
            var bit = 1L << Math.Clamp(t.Owner, 0, 63);
            if ((owners & bit) == 0) score += OwnerThreat;
            owners |= bit;
        }
        foreach (var l in lanes)
        {
            var length = Math.Sqrt((l.BX - l.AX) * (l.BX - l.AX) + (l.BY - l.AY) * (l.BY - l.AY));
            var samples = Math.Max(1, (int)Math.Ceiling(length / LaneSampleStep));
            for (var k = 0; k <= samples; k++)
            {
                var t = (double)k / samples;
                if (!In(l.AX + t * (l.BX - l.AX), l.AY + t * (l.BY - l.AY))) continue;
                score++;
                break;
            }
        }
        return score;
    }

    /// <summary>Weight of a raidable (non-home) player settlement inside the revier in <see cref="Threat"/>.</summary>
    public const int ColonyThreat = 3;
    /// <summary>Extra weight per player owning such a settlement (spreads raids over several players).</summary>
    public const int OwnerThreat = 2;
    /// <summary>Share of the revier radius a sea lane must come within to count as covered.</summary>
    public const double LaneCoverFactor = 0.8;

    /// <summary>What a revier centred at (<paramref name="x"/>, <paramref name="y"/>) can prey on: player
    /// secondary settlements (Trading Post centres) inside it, the players owning them and the busy sea lanes passing
    /// through it (<see cref="CollectTargetsAndLanes"/>).</summary>
    public static int Threat(double x, double y, double radius, List<(double X, double Y, int Owner, bool Home)> targets,
        List<(double AX, double AY, double BX, double BY)> lanes)
    {
        var score = 0;
        var owners = 0L;
        foreach (var t in targets)
        {
            if (t.Home || (t.X - x) * (t.X - x) + (t.Y - y) * (t.Y - y) > radius * radius) continue;
            score += ColonyThreat;
            var bit = 1L << Math.Clamp(t.Owner, 0, 63);
            if ((owners & bit) == 0) score += OwnerThreat;
            owners |= bit;
        }
        var laneRadius = radius * LaneCoverFactor;
        foreach (var l in lanes)
            if (SegmentDistance(x, y, l.AX, l.AY, l.BX, l.BY) <= laneRadius) score++;
        return score;
    }

    /// <summary>Player Trading Posts (Home = on the owner's start island) and the sea lanes ships use: from each
    /// player's home Trading Post to each of its other Trading Posts and to every trader's dock. Stable order
    /// (settlement and trader ids ascending).</summary>
    public static void CollectTargetsAndLanes(GameSimulation sim, List<(double X, double Y, int Owner, bool Home)> targets,
        List<(double AX, double AY, double BX, double BY)> lanes)
    {
        var state = sim.State;
        foreach (var s in state.Settlements.Values.OrderBy(s => s.Id))
        {
            if (!state.Players.ContainsKey(s.OwnerId) || !state.Buildings.TryGetValue(s.TradingPostBuildingId, out var tp)) continue;
            if (sim.Content.FindBuilding(tp.DefId) is not { } def) continue;
            var (x, y) = Footprint.Center(tp.Origin, def.Footprint.Width, def.Footprint.Height, tp.Rotation);
            targets.Add((x, y, s.OwnerId, PirateRaidRules.IsHomeIsland(sim, s)));
        }
        foreach (var home in targets)
        {
            if (!home.Home) continue;
            foreach (var other in targets)
                if (!other.Home && other.Owner == home.Owner) lanes.Add((home.X, home.Y, other.X, other.Y));
            foreach (var trader in state.Traders.Values.OrderBy(t => t.Id))
                lanes.Add((home.X, home.Y, trader.Dock.X + 0.5, trader.Dock.Y + 0.5));
        }
    }

    private static double SegmentDistance(double x, double y, double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var len = dx * dx + dy * dy;
        var t = len <= 0 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / len, 0, 1);
        var px = ax + t * dx - x;
        var py = ay + t * dy - y;
        return Math.Sqrt(px * px + py * py);
    }

    public static (double X, double Y) SiteCentre(GameSimulation sim, PirateNestSite site)
    {
        var fp = NestDefinition(sim.Content).Footprint;
        return Footprint.Center(site.Origin, fp.Width, fp.Height, site.Rotation);
    }

    /// <summary>Centroid of the players' Trading Posts; without settlements the players' start spawns; else the map centre.</summary>
    public static (double X, double Y) PlayerCentroid(GameSimulation sim)
    {
        double sx = 0, sy = 0;
        var n = 0;
        foreach (var s in sim.State.Settlements.Values)
        {
            if (!sim.State.Players.ContainsKey(s.OwnerId) || !sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var tp)) continue;
            var def = sim.Content.FindBuilding(tp.DefId);
            if (def is null) continue;
            var (x, y) = Footprint.Center(tp.Origin, def.Footprint.Width, def.Footprint.Height, tp.Rotation);
            sx += x;
            sy += y;
            n++;
        }
        if (n == 0)
        {
            foreach (var player in sim.State.Players.Values)
            {
                if (sim.Map.Definition.StartPositions.FirstOrDefault(sp => sp.Index == player.StartPositionIndex) is not { } start) continue;
                sx += start.ShipSpawn.X + 0.5;
                sy += start.ShipSpawn.Y + 0.5;
                n++;
            }
        }
        return n == 0 ? (sim.Map.Width / 2.0, sim.Map.Height / 2.0) : (sx / n, sy / n);
    }

    /// <summary>Distance from a point to the nearest home island tile of any player.</summary>
    internal static double HomeDistance(GameSimulation sim, double x, double y) => DistanceToIslands(sim.Map, HomeIslandIndices(sim), x, y);

    private static List<int> HomeIslandIndices(GameSimulation sim)
    {
        var result = new List<int>();
        foreach (var player in sim.State.Players.Values)
        {
            if (sim.Map.Definition.StartPositions.FirstOrDefault(sp => sp.Index == player.StartPositionIndex) is not { } start) continue;
            var index = sim.Map.GetIslandIndex(start.HomeIslandId);
            if (index >= 0 && !result.Contains(index)) result.Add(index);
        }
        return result;
    }

    /// <summary>Distance from a point to the nearest tile centre of any of the islands (∞ without islands).</summary>
    private static double DistanceToIslands(TileMap map, List<int> islands, double x, double y)
    {
        var best = double.MaxValue;
        foreach (var island in islands)
        {
            foreach (var idx in map.IslandTileIndices(island))
            {
                var dx = idx % map.Width + 0.5 - x;
                var dy = idx / map.Width + 0.5 - y;
                var d = dx * dx + dy * dy;
                if (d < best) best = d;
            }
        }
        return best == double.MaxValue ? best : Math.Sqrt(best);
    }

    /// <summary>Valid Kontor site on the island closest to (<paramref name="cx"/>, <paramref name="cy"/>): free,
    /// unclaimed buildable footprint around a coastal tile whose quay faces the sea (same tile rules as founding;
    /// ships and coins are checked when founding). Ties: row-major origin, then rotation.</summary>
    private static PirateNestSite? BestSiteOnIsland(GameSimulation sim, int islandIndex, double cx, double cy)
    {
        var map = sim.Map;
        var fp = NestDefinition(sim.Content).Footprint;
        var origins = new SortedSet<int>();
        foreach (var idx in map.IslandTileIndices(islandIndex))
        {
            var t = map.PosOf(idx);
            if (!map.IsCoastal(t)) continue;
            for (var oy = 0; oy < Math.Max(fp.Width, fp.Height); oy++)
            for (var ox = 0; ox < Math.Max(fp.Width, fp.Height); ox++)
            {
                var o = t.Offset(-ox, -oy);
                if (map.InBounds(o)) origins.Add(map.Index(o));
            }
        }
        PirateNestSite? best = null;
        var bestD = double.MaxValue;
        foreach (var idx in origins)
        {
            var origin = map.PosOf(idx);
            for (var rotation = 0; rotation < 4; rotation++)
            {
                if (!SiteTilesOk(sim, origin, rotation, islandIndex, out var water)) continue;
                var (x, y) = Footprint.Center(origin, fp.Width, fp.Height, rotation);
                var d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (d >= bestD) continue;
                bestD = d;
                best = new PirateNestSite(origin, rotation, water, islandIndex);
            }
        }
        return best;
    }

    private static bool SiteTilesOk(GameSimulation sim, TilePos origin, int rotation, int islandIndex, out TilePos water)
    {
        var map = sim.Map;
        var fp = NestDefinition(sim.Content).Footprint;
        water = default;
        if (PlacementCheck.FoundingIslandIndex(sim, origin, rotation) != islandIndex) return false;
        var nav = WaterNavigation.For(sim);
        var (w, h) = Footprint.RotatedSize(fp.Width, fp.Height, rotation);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var p = origin.Offset(x, y);
            var pier = Footprint.IsFrontRow(origin, fp.Width, fp.Height, rotation, p);
            if (pier && nav.IsNavigable(p)) continue;
            if (!map.IsBuildable(p) || map.GetIslandIndex(p) != islandIndex) return false;
            if (pier && map.GetTerrain(p) != TerrainType.Beach) return false;
            var idx = map.Index(p);
            if (!sim.Grid.IsFree(idx) || sim.State.TerritorySettlement[idx] != 0 || MiningRules.IsReservedEntrance(sim, p)) return false;
        }
        if (!PlacementCheck.FacesWater(sim, origin, rotation)) return false;
        foreach (var t in Footprint.FrontTiles(origin, fp.Width, fp.Height, rotation))
        {
            if (!nav.IsNavigable(t)) continue;
            water = t;
            return true;
        }
        return false;
    }

    /// <summary>Navigable tile at the map edge nearest to <paramref name="water"/> (edges by distance, then W, E, N, S;
    /// along the edge outward from the projection, up to <see cref="EdgeSearchDepth"/> tiles inward) in the same water
    /// body; null if there is none.</summary>
    public static TilePos? EdgeSpawn(GameSimulation sim, TilePos water)
    {
        var nav = WaterNavigation.For(sim);
        var component = nav.ComponentOf(water);
        if (component == 0) return null;
        int width = sim.Map.Width, height = sim.Map.Height;
        var edges = new[] { (water.X, 0), (width - 1 - water.X, 1), (water.Y, 2), (height - 1 - water.Y, 3) };
        Array.Sort(edges);
        foreach (var (_, edge) in edges)
        {
            var vertical = edge <= 1;
            var length = vertical ? height : width;
            var projection = vertical ? water.Y : water.X;
            for (var offset = 0; offset < length; offset++)
            for (var sign = 1; sign >= -1; sign -= 2)
            {
                if (offset == 0 && sign < 0) continue;
                var along = projection + sign * offset;
                if (along < 0 || along >= length) continue;
                for (var depth = 0; depth < EdgeSearchDepth; depth++)
                {
                    var tile = edge switch
                    {
                        0 => new TilePos(depth, along),
                        1 => new TilePos(width - 1 - depth, along),
                        2 => new TilePos(along, depth),
                        _ => new TilePos(along, height - 1 - depth),
                    };
                    if (nav.IsNavigable(tile) && nav.ComponentOf(tile) == component) return tile;
                }
            }
        }
        return null;
    }

    /// <summary>DD-070 wave spawn for a site's quay water: <see cref="EdgeSpawn"/>, else <see cref="OpenSeaSpawn"/>;
    /// null only when the water is not navigable.</summary>
    public static TilePos? SpawnPoint(GameSimulation sim, TilePos water) => EdgeSpawn(sim, water) ?? OpenSeaSpawn(sim, water);

    /// <summary>Nearest tile (8-neighbour steps over navigable water of the same body; ties: neighbour order) without a
    /// sea zone (open sea); without open sea the tile farthest from every island met (first found); null when
    /// <paramref name="water"/> is not navigable. Makes inland seas and lagoons reachable.</summary>
    public static TilePos? OpenSeaSpawn(GameSimulation sim, TilePos water)
    {
        var nav = WaterNavigation.For(sim);
        var component = nav.ComponentOf(water);
        if (component == 0) return null;
        var map = sim.Map;
        var zones = PirateRevier.Zones(sim);
        var visited = new bool[map.TileCount];
        var queue = new Queue<TilePos>();
        visited[map.Index(water)] = true;
        queue.Enqueue(water);
        var best = water;
        var bestDistance = zones.DistanceAt(water);
        while (queue.Count > 0)
        {
            var t = queue.Dequeue();
            var d = zones.DistanceAt(t);
            if (d < 0) return t;
            if (d > bestDistance) (best, bestDistance) = (t, d);
            foreach (var o in TilePos.AllNeighbours)
            {
                var n = new TilePos(t.X + o.X, t.Y + o.Y);
                if (!map.InBounds(n) || visited[map.Index(n)]) continue;
                visited[map.Index(n)] = true;
                if (nav.IsNavigable(n) && nav.ComponentOf(n) == component) queue.Enqueue(n);
            }
        }
        return best;
    }

    // ---------------------------------------------------------------- founding

    /// <summary>True if the ship carries the nest Kontor's build goods.</summary>
    public static bool CarriesKontorMaterial(ContentDatabase content, ShipState ship)
    {
        foreach (var g in NestDefinition(content).BuildCost.Goods)
            if (ship.CargoAmount(g.Resource) < g.Amount) return false;
        return true;
    }

    /// <summary>Validates founding the nest at the crew's site with <paramref name="ship"/> (player founding rules).</summary>
    public static bool CanFound(GameSimulation sim, PirateCrewState crew, ShipState ship, PlacementPreview preview) =>
        crew.HasSite && PlacementCheck.CheckFoundSettlement(sim, crew.Id, ship.Id, new TilePos(crew.SiteX, crew.SiteY), crew.SiteRotation,
            preview, NestDefinition(sim.Content), crew.Treasury);

    /// <summary>Founds the nest (validated by <see cref="CanFound"/>): pays the Kontor, creates the nest settlement named
    /// after the crew, resets the bounty tally and centres the revier on the Kontor.</summary>
    public static SettlementState Found(GameSimulation sim, PirateCrewState crew, ShipState ship)
    {
        var def = NestDefinition(sim.Content);
        crew.Treasury -= def.BuildCost.Coins;
        var settlement = FoundSettlementCommand.CreateSettlement(sim, crew.Id, ship, def, new TilePos(crew.SiteX, crew.SiteY), crew.SiteRotation);
        if (sim.Content.Pirates.FindCrew(crew.DefId) is { } crewDef) settlement.Name = crewDef.Name;
        var kontor = sim.State.Buildings[settlement.TradingPostBuildingId];
        crew.NestBuildingId = kontor.Id;
        crew.NestStage = 0;
        crew.NestFoundedTick = sim.State.Tick;
        crew.DamageByPlayer.Clear();
        crew.HasSite = false;
        crew.FounderShipId = 0;
        (crew.RevierX, crew.RevierY) = Footprint.Center(kontor.Origin, def.Footprint.Width, def.Footprint.Height, kontor.Rotation);
        crew.HasRevier = true;
        PirateRevier.Recompute(sim, crew, sim.Map.GetIslandIndex(settlement.IslandId), announce: false);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.PirateNestFounded, 0) { EntityId = kontor.Id, Value = crew.Id });
        return settlement;
    }

    // ---------------------------------------------------------------- destruction

    /// <summary>True when the nest Kontor is gone or a ruin and no other defensive building of the nest stands.</summary>
    public static bool IsNestDown(GameSimulation sim, PirateCrewState crew)
    {
        if (crew.NestBuildingId == 0) return false;
        if (sim.State.Buildings.TryGetValue(crew.NestBuildingId, out var kontor) && !kontor.IsRuin) return false;
        if (NestSettlement(sim.State, crew) is not { } nest) return true;
        foreach (var b in sim.State.Buildings.Values)
            if (b.SettlementId == nest.Id && !b.IsRuin && sim.Content.FindBuilding(b.DefId)?.Defense is not null) return false;
        return true;
    }

    /// <summary>The player who dealt the most damage to the crew's buildings (ties: lowest id); 0 if none.</summary>
    public static int TopDamager(GameSimulation sim, PirateCrewState crew)
    {
        var best = 0;
        var bestDamage = 0;
        foreach (var (playerId, damage) in crew.DamageByPlayer)
        {
            if (damage <= bestDamage || !sim.State.Players.ContainsKey(playerId)) continue;
            best = playerId;
            bestDamage = damage;
        }
        return best;
    }

    /// <summary>Destroys the nest (see the class summary). Returns the bounty receiver (0 = none).</summary>
    public static int DestroyNest(GameSimulation sim, PirateCrewState crew)
    {
        var state = sim.State;
        var kontorId = crew.NestBuildingId;
        var nest = NestSettlement(state, crew);
        var winner = TopDamager(sim, crew);
        if (winner != 0 && crew.Treasury > 0)
        {
            FinanceRules.Book(sim, winner, FinanceCategory.TradeIncome, crew.Treasury);
            crew.Treasury = 0;
        }

        if (nest is not null)
        {
            if (winner != 0 && state.Buildings.TryGetValue(kontorId, out var kontor)) LootToShips(sim, nest, crew, kontor, winner);
            nest.Inventory.Clear();
            nest.ReservedIn.Clear();
            nest.ReservedOut.Clear();
            var buildings = new List<BuildingState>();
            foreach (var b in state.Buildings.Values)
                if (b.SettlementId == nest.Id) buildings.Add(b);
            foreach (var b in buildings)
            {
                if (b.IsRuin) continue;
                FireRules.MakeRuin(sim, b);
                sim.Emit(new SimEvent(state.Tick, SimEventType.BuildingDestroyed, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
            }
            DemolishBuildingCommand.AbandonSettlement(sim, nest);
            foreach (var b in buildings)
            {
                b.SettlementId = 0;
                b.Damage = 0;
            }
            state.Settlements.Remove(nest.Id);
            sim.Grid.RecomputeTerritory();
            sim.Grid.BuildingStateChanged();
        }
        crew.Stock.Clear();
        crew.NestBuildingId = 0;
        crew.NestStage = 0;
        crew.NestFoundedTick = 0;
        crew.Workforce = 0;
        crew.RumShortage = false;
        crew.NextNestStepTick = 0;
        crew.DamageByPlayer.Clear();
        crew.HasSite = false;
        crew.FounderShipId = 0;
        sim.Emit(new SimEvent(state.Tick, SimEventType.PirateNestDestroyed, 0)
        {
            EntityId = kontorId,
            Value = crew.Id,
            Message = winner.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        return winner;
    }

    /// <summary>Nest goods (and crew stock) into the winner's ships near the Kontor: goods by highest trader buy
    /// price (then id), ships by id, as much as fits.</summary>
    private static void LootToShips(GameSimulation sim, SettlementState nest, PirateCrewState crew, BuildingState kontor, int winner)
    {
        var def = sim.Content.GetBuilding(kontor.DefId);
        var radius = sim.Content.Pirates.Destruction.LootShipRadius;
        var ships = new List<(ShipState Ship, ShipDefinition Def)>();
        foreach (var s in sim.State.Ships.Values)
        {
            if (s.OwnerId != winner || s.Health <= 0 || sim.Content.FindShip(s.DefId) is not { } sd) continue;
            if (FleetRules.DistanceToFootprint(s, kontor, def) <= radius) ships.Add((s, sd));
        }
        if (ships.Count == 0) return;

        var goods = new SortedStringMap<int>();
        foreach (var (res, amount) in nest.Inventory) goods[res] = goods.GetValueOrDefault(res) + amount;
        foreach (var (res, amount) in crew.Stock) goods[res] = goods.GetValueOrDefault(res) + amount;
        var order = new List<(string Resource, int Amount, int Value)>();
        foreach (var (res, amount) in goods)
            if (amount > 0 && MaritimeRules.IsGood(sim, res)) order.Add((res, amount, GoodValue(sim.Content, res)));
        order.Sort(static (a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Resource, b.Resource));
        foreach (var (res, amount, _) in order)
        {
            var left = amount;
            foreach (var (ship, shipDef) in ships)
            {
                if (left <= 0) break;
                left -= MaritimeRules.AddCargo(ship, shipDef, res, left);
            }
        }
    }

    /// <summary>Highest trader buy price of a good (0 if no trader buys it).</summary>
    public static int GoodValue(ContentDatabase content, string resource)
    {
        var best = 0;
        foreach (var t in content.Traders)
            foreach (var g in t.Goods)
                if (g.Resource == resource && g.BuyPrice > best) best = g.BuyPrice;
        return best;
    }
}

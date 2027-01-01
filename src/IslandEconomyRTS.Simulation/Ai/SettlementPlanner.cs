using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>Where a building should preferably go.</summary>
public enum SiteFocus
{
    /// <summary>Close to the settlement's Trading Post.</summary>
    Core,
    /// <summary>Close to <see cref="SiteRequest.FocusTile"/> (e.g. the Marketplace for residences).</summary>
    Tile,
    /// <summary>About <see cref="SiteRequest.RingDistance"/> tiles from the Trading Post (territory expansion).</summary>
    Ring,
    /// <summary>DD-054: a territory building where it claims the most unclaimed buildable land of the island (at least
    /// <see cref="SettlementPlanner.MinLandGain"/> tiles), closer to the Trading Post on ties.</summary>
    Expand,
    /// <summary>DD-130 (beginner guide): a service building where it reaches the most buildings that lack its service, close to
    /// <see cref="SiteRequest.FocusTile"/> on ties.</summary>
    Serve,
}

/// <param name="MaxDistance">WP-3: with <see cref="SiteFocus.Tile"/>, only sites whose footprint centre lies at most this
/// far from the focus tile's centre (0 = no limit), e.g. a service that must cover one house.</param>
/// <param name="MinResourceShare">WP-3: for a building with a natural resource, the share of its minTiles a site needs
/// at least (0 = any site with some resource), e.g. 0.5 so a sheep farm runs at half its recipe or better.</param>
/// <param name="Blocked">DD-130: footprints (origin, width, height) the caller does not want, null for none.</param>
/// <param name="MustReach">DD-130: with <see cref="SiteFocus.Serve"/>, a building the service has to reach (0 = any).</param>
/// <param name="AnyOffset">DD-130: also sites that ignore the block grid.</param>
/// <param name="Dry">DD-130: the road must not cross a beach, so it needs no Kai.</param>
/// <param name="WithRoad">DD-130: the site needs a road although the building works without one.</param>
public readonly record struct SiteRequest(string BuildingId, SiteFocus Focus = SiteFocus.Core, TilePos FocusTile = default, int RingDistance = 8,
    double MaxDistance = 0, double MinResourceShare = 0, Func<TilePos, int, int, bool>? Blocked = null, int MustReach = 0,
    bool AnyOffset = false, bool Dry = false, bool WithRoad = false);

/// <summary>A placement plan: new road, Kai and bridge tiles (built first, may be empty) and a building origin that passed
/// <see cref="PlacementCheck"/>. <see cref="Reason"/> != None means no affordable valid site exists right now
/// (the best site was blocked by that reason, e.g. InsufficientResources / InsufficientFunds).</summary>
public sealed class SitePlan
{
    public string BuildingId { get; init; } = "";
    public TilePos Origin { get; init; }
    public int Rotation { get; init; }
    public List<TilePos> Roads { get; init; } = [];
    /// <summary>DD-015: new Kai tiles (the beach part of the connecting route; place with RoadKind.Quay).</summary>
    public List<TilePos> Quays { get; init; } = [];
    /// <summary>DD-016: new bridge tiles (the river part of the connecting route; place with RoadKind.Bridge).</summary>
    public List<TilePos> Bridges { get; init; } = [];
    public CommandRejectReason Reason { get; init; }
    public bool IsValid => Reason == CommandRejectReason.None;
}

/// <summary>Block-grid layout planner shared by the AI and the scenario builder. Road lines run every
/// <see cref="Pitch"/> tiles through the settlement (anchored at the Trading Post's land side), so every
/// 4×4 block between them is surrounded by potential roads; buildings (≤ 4 tiles per side) are placed inside
/// blocks only and connected by the shortest new road along the grid lines to the warehouse network (BFS).
/// Read-only on state: callers turn plans into normal commands. Holds only scratch buffers (no game state).</summary>
public sealed class SettlementPlanner
{
    public const int Pitch = 5;
    /// <summary>Best-scored candidates fully checked per request.</summary>
    public const int MaxCheckedCandidates = 16;
    /// <summary>DD-015: extra score per new Kai tile, so sites reachable by normal roads are preferred.</summary>
    public const double QuayPenalty = 8;
    /// <summary>DD-016: extra score per new bridge tile, so sites reachable without crossing a river are preferred.</summary>
    public const double BridgePenalty = 8;
    /// <summary>Unclaimed buildable tiles a <see cref="SiteFocus.Expand"/> site must claim at least.</summary>
    public const int MinLandGain = 40;

    private static readonly ConditionalWeakTable<GameSimulation, SettlementPlanner> Instances = new();

    private readonly GameSimulation _sim;
    private readonly TileMap _map;
    private readonly int[] _dist;
    private readonly int[] _parent;
    /// <summary>New Kai (beach) tiles on the BFS path to a tile (subset of _dist).</summary>
    private readonly int[] _quays;
    /// <summary>New bridge (river) tiles on the BFS path to a tile (subset of _dist).</summary>
    private readonly int[] _bridges;
    private readonly int[] _queue;
    private readonly List<int> _touched = [];
    private readonly PlacementPreview _preview = new();
    private readonly List<Candidate> _candidates = [];

    private SettlementPlanner(GameSimulation sim)
    {
        _sim = sim;
        _map = sim.Map;
        _dist = new int[_map.TileCount];
        _parent = new int[_map.TileCount];
        _quays = new int[_map.TileCount];
        _bridges = new int[_map.TileCount];
        _queue = new int[_map.TileCount];
        Array.Fill(_dist, -1);
    }

    public static SettlementPlanner For(GameSimulation sim) => Instances.GetValue(sim, s => new SettlementPlanner(s));

    /// <summary>Grid anchor of a settlement: a grid crossing diagonally next to its Trading Post on the land side, so
    /// the Trading Post sits inside a block and grid lines run along its back and one flank, never along the quay that
    /// faces the water (DD-021). Rotations 0 and 3 (quay south / east) keep the anchor one tile north-west.</summary>
    public TilePos GridOrigin(SettlementState s)
    {
        if (!_sim.State.Buildings.TryGetValue(s.TradingPostBuildingId, out var tp)) return TilePos.Zero;
        var core = _sim.Content.SettlementCoreBuilding.Footprint;
        var (w, h) = Footprint.RotatedSize(core.Width, core.Height, tp.Rotation);
        return Footprint.NormalizeRotation(tp.Rotation) switch
        {
            1 => tp.Origin.Offset(w, -1),  // quay west: grid line along the east (back) side
            2 => tp.Origin.Offset(-1, h),  // quay north: grid line along the south (back) side
            _ => tp.Origin.Offset(-1, -1),
        };
    }

    public static bool IsGridLine(TilePos gridOrigin, int x, int y) =>
        Mod(x - gridOrigin.X, Pitch) == 0 || Mod(y - gridOrigin.Y, Pitch) == 0;

    private static int Mod(int a, int m) => ((a % m) + m) % m;

    /// <summary>Allowed block offsets (1..4) for a footprint side of length <paramref name="size"/>.</summary>
    private static ReadOnlySpan<int> Offsets(int size) => size switch
    {
        1 => [1, 2, 3, 4],
        2 => [1, 3],
        3 => [1, 2],
        4 => [1],
        _ => [],
    };

    /// <summary>Offsets of a 2×2 farm with a harvest ring of one tile (DD-101): 2 puts farm and ring into one block.</summary>
    private static ReadOnlySpan<int> RingFarmOffsets => [1, 2, 3];

    /// <summary>Bounding box of all tiles the settlement may claim (territory buildings' radii).</summary>
    public (int MinX, int MinY, int MaxX, int MaxY) TerritoryBounds(SettlementState s)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id) continue;
            var def = _sim.Content.FindBuilding(b.DefId);
            if (def is null || def.TerritoryRadius <= 0) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            minX = Math.Min(minX, b.Origin.X - def.TerritoryRadius - 1);
            minY = Math.Min(minY, b.Origin.Y - def.TerritoryRadius - 1);
            maxX = Math.Max(maxX, b.Origin.X + w + def.TerritoryRadius);
            maxY = Math.Max(maxY, b.Origin.Y + h + def.TerritoryRadius);
        }
        if (minX == int.MaxValue) return (0, 0, -1, -1);
        return (Math.Max(0, minX), Math.Max(0, minY), Math.Min(_map.Width - 1, maxX), Math.Min(_map.Height - 1, maxY));
    }

    /// <summary>Finds the best valid, affordable site (incl. connecting road, Kai and bridge cost) for a building.
    /// Sites whose Kai or bridge tiles cannot be paid are skipped (unless <paramref name="ignoreQuayCost"/>, used by
    /// setup code that funds Kai and bridges itself); sites needing fewer Kai/bridge tiles are preferred.</summary>
    public SitePlan? FindSite(int playerId, SettlementState s, SiteRequest request, bool ignoreQuayCost = false)
    {
        var plan = FindSiteCore(playerId, s, request, ignoreQuayCost, false, out var routeSkipped);
        // DD-016: grid-line routes may all cross a river mouth (bridge + Kai). If those were unaffordable, retry
        // with free routing before reporting a bottleneck.
        if (plan is { IsValid: false } && routeSkipped
            && FindSiteCore(playerId, s, request, ignoreQuayCost, true, out _) is { IsValid: true } free) return free;
        return plan;
    }

    private SitePlan? FindSiteCore(int playerId, SettlementState s, SiteRequest request, bool ignoreQuayCost, bool forceAnyTile,
        out bool routeSkipped)
    {
        routeSkipped = false;
        var def = _sim.Content.FindBuilding(request.BuildingId);
        if (def is null || !def.Placeable) return null;
        var gridOrigin = GridOrigin(s);
        var bounds = TerritoryBounds(s);
        if (bounds.MaxX < bounds.MinX) return null;
        var mine = def.Mining is not null;
        var anyTile = mine || def.QuarryRange > 0 || forceAnyTile;

        var tp = _sim.State.Buildings.GetValueOrDefault(s.TradingPostBuildingId);
        var core = tp is null ? new TilePos((bounds.MinX + bounds.MaxX) / 2, (bounds.MinY + bounds.MaxY) / 2) : tp.Origin.Offset(1, 1);
        var focus = request.Focus is SiteFocus.Tile or SiteFocus.Serve ? request.FocusTile : core;
        if (request.Focus == SiteFocus.Serve) CollectUnserved(s, def, request.MustReach);
        var nrDef = def.NaturalResource is null ? null : _sim.Content.FindNaturalResource(def.NaturalResource.Resource);
        CollectCarrierContext(playerId, s, def);

        // Pass 1 routes along the grid lines; if that reaches no site (e.g. the only grid-line exit of the Trading
        // Post is beach blocked by a foreign territory, DD-015), pass 2 routes over any free tile.
        _candidates.Clear();
        for (var pass = 0; pass < 2 && _candidates.Count == 0; pass++)
        {
            if (pass == 1)
            {
                if (anyTile) break;
                anyTile = true;
            }
            ComputeRoadDistances(playerId, s, gridOrigin, bounds, anyTile, beach: !request.Dry);
            var rotations = def.IsMountainSite || def.RequiresRiver ? 4 : def.Footprint.Width == def.Footprint.Height ? 1 : 2;
            for (var rot = 0; rot < rotations; rot++)
            {
                var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rot);
                // Search every origin along irregular coastlines, rivers and mountain edges.
                var free = def.RequiresCoast || def.IsMountainSite || def.RequiresRiver || def.QuarryRange > 0 || request.AnyOffset;
                // DD-101: a farm that only harvests the ring around it may stand in the middle of a block, off the roads.
                var ringFarm = def.Harvest is { Target: HarvestTarget.Field, Radius: 1 };
                var offX = free ? AnyOffset : ringFarm ? RingFarmOffsets : Offsets(w);
                var offY = free ? AnyOffset : ringFarm ? RingFarmOffsets : Offsets(h);
                if (offX.IsEmpty || offY.IsEmpty) continue;
                var step = free ? 1 : Pitch;
                // Iterate blocks: block origin = gridOrigin + k * Pitch.
                var bx0 = free ? bounds.MinX : gridOrigin.X + (int)Math.Floor((bounds.MinX - gridOrigin.X) / (double)Pitch) * Pitch;
                var by0 = free ? bounds.MinY : gridOrigin.Y + (int)Math.Floor((bounds.MinY - gridOrigin.Y) / (double)Pitch) * Pitch;
                for (var by = by0; by <= bounds.MaxY; by += step)
                for (var bx = bx0; bx <= bounds.MaxX; bx += step)
                foreach (var oy in offY)
                foreach (var ox in offX)
                {
                    var origin = new TilePos(bx + ox, by + oy);
                    if (!FootprintFree(s.Id, origin, w, h, def.RequiresCoast, out var coastal, def.IsMountainSite, def.RequiresRiver, rot)) continue;
                    if (request.Blocked is { } blocked && blocked(origin, w, h)) continue;
                    if (def.RequiresCoast && !coastal) continue;
                    if (def.RequiresLandAccess && !PlacementCheck.HasLandAccess(_sim, playerId, origin, w, h)) continue;
                    if (def.Mining is not null && MiningRules.FindTarget(_sim, playerId, def, origin, rot) is null) continue;
                    if (def.Mining is { } mining && !MineRules.HasRoom(_sim, mining, origin)) continue;
                    if (def.IsMountainSite && !MiningRules.IsEntranceValid(_sim, playerId, def, origin, rot)) continue;
                    var roadEnd = -1;
                    var road = def.RequiresRoad || def.IsWarehouse || mine || request.WithRoad
                        ? RoadCost(origin, w, h, out roadEnd, mine ? (def, rot) : null) : 0;
                    if (road < 0) continue;
                    var carrierPenalty = CarrierPenalty(def, origin, w, h);
                    if (carrierPenalty < 0) continue;
                    var score = carrierPenalty;
                    var cx = origin.X + w / 2.0;
                    var cy = origin.Y + h / 2.0;
                    var dx = cx - (focus.X + 0.5);
                    var dy = cy - (focus.Y + 0.5);
                    var d = Math.Sqrt(dx * dx + dy * dy);
                    if (request.MaxDistance > 0 && request.Focus == SiteFocus.Tile && d > request.MaxDistance) continue;
                    if (request.Focus == SiteFocus.Expand)
                    {
                        var gain = LandGain(origin, w, h, def.TerritoryRadius);
                        if (gain < MinLandGain) continue;
                        score -= gain;
                    }
                    if (request.Focus == SiteFocus.Serve)
                    {
                        var served = Serves(def, origin, w, h);
                        if (served <= 0) continue;
                        score -= served * ServedBonus;
                    }
                    score += request.Focus == SiteFocus.Ring ? Math.Abs(d - request.RingDistance) * 2 : d;
                    score += road * 1.5;
                    var quays = roadEnd >= 0 ? _quays[roadEnd] : 0;
                    score += quays * QuayPenalty;
                    var bridges = roadEnd >= 0 ? _bridges[roadEnd] : 0;
                    score += bridges * BridgePenalty;
                    if (free) score += 2 * GridLineTiles(gridOrigin, origin, w, h);
                    if (def.Harvest is not null)
                    {
                        // DD-011: trees in range (planting fills the rest) / existing + plantable fields of the crop.
                        var n = HarvestSupply(playerId, s, def, origin, rot);
                        if (n <= 0 && def.Harvest.Target == HarvestTarget.Field) continue;
                        var min = WantedPlants(_sim, def);
                        // A gap with a few fields is not worth the land that services and houses need.
                        if (ringFarm && n < min / 2) continue;
                        score += Math.Max(0, min - n) * 6 - Math.Min(n, min * 2);
                        // Ring fields on grid lines block later roads or lose their tile to them.
                        if (ringFarm) score += 2 * GridLineTiles(gridOrigin, origin.Offset(-1, -1), w + 2, h + 2);
                    }
                    if (nrDef is not null)
                    {
                        var n = _sim.Grid.CountUsableResource(nrDef, origin, w, h, def.NaturalResource!.Radius);
                        var min = def.NaturalResource.MinTiles;
                        if (n <= 0 || n < min * request.MinResourceShare) continue;
                        score += Math.Max(0, min - n) * 6 - Math.Min(n, min * 2);
                    }
                    _candidates.Add(new Candidate(origin, rot, score, road, quays, bridges, roadEnd, w, h));
                }
            }
        }
        if (_candidates.Count == 0) return null;
        _candidates.Sort(static (a, b) =>
        {
            var c = a.Score.CompareTo(b.Score);
            if (c != 0) return c;
            c = a.Origin.CompareTo(b.Origin);
            return c != 0 ? c : a.Rotation.CompareTo(b.Rotation);
        });

        var player = _sim.State.Players[playerId];
        var roadCoins = _sim.Content.Balance.RoadCost.Coins;
        var quayCost = _sim.Content.Balance.QuayCost;
        var bridgeCost = _sim.Content.Balance.BridgeCost;
        var firstReason = CommandRejectReason.None;
        // Sites skipped only because their Kai/bridge route is unaffordable don't use up the checked budget, so a
        // Trading Post at a river mouth still finds the plain sites behind them (DD-016, generated maps).
        var n2 = def.QuarryRange > 0 ? _candidates.Count : Math.Min(MaxCheckedCandidates * 4, _candidates.Count);
        var checkedSites = 0;
        if (def.QuarryRange > 0) CollectFreeQuarries(playerId, s);
        for (var i = 0; i < n2; i++)
        {
            if (def.QuarryRange <= 0 && checkedSites >= MaxCheckedCandidates) break;
            checkedSites++;
            var c = _candidates[i];
            // The walk to a quarry is searched for every site, so sites too far from all of them are left out first.
            if (def.QuarryRange > 0 && (!AnyInReach(_freeQuarries, c.Origin, c.W, c.H, def.QuarryRange + 2) || QuarryRules.FindQuarry(_sim, playerId, def, c.Origin, c.Rotation) is null))
                continue;
            if (!PlacementCheck.CheckBuilding(_sim, playerId, def.Id, c.Origin, c.Rotation, _preview))
            {
                if (firstReason == CommandRejectReason.None) firstReason = _preview.PrimaryReason;
                // Cost/unlock problems are the same for every site: stop early.
                if (_preview.PrimaryReason is CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources
                    or CommandRejectReason.NotUnlocked or CommandRejectReason.LimitReached)
                    break;
                continue;
            }
            var kai = ignoreQuayCost ? 0 : c.Quays;
            var bridge = ignoreQuayCost ? 0 : c.Bridges;
            if (player.Treasury < def.BuildCost.Coins + (c.Road - c.Quays - c.Bridges) * roadCoins
                + kai * quayCost.Coins + bridge * bridgeCost.Coins)
            {
                // DD-015/DD-016: a site needing Kai or bridge tiles may be unaffordable while one without them is not.
                if (kai > 0 || bridge > 0)
                {
                    if (firstReason == CommandRejectReason.None) firstReason = CommandRejectReason.InsufficientFunds;
                    checkedSites--;
                    routeSkipped = true;
                    continue;
                }
                firstReason = CommandRejectReason.InsufficientFunds;
                break;
            }
            if ((kai > 0 || bridge > 0) && !CanAffordRouteGoods(s, def, kai, quayCost, bridge, bridgeCost))
            {
                if (firstReason == CommandRejectReason.None) firstReason = CommandRejectReason.InsufficientResources;
                checkedSites--;
                routeSkipped = true;
                continue;
            }
            var roads = new List<TilePos>(c.Road);
            var quays = new List<TilePos>(c.Quays);
            var bridgeTiles = new List<TilePos>(c.Bridges);
            ReconstructRoad(c.RoadEnd, roads, quays, bridgeTiles);
            if (Overlaps(roads, c.Origin, c.W, c.H) || Overlaps(quays, c.Origin, c.W, c.H)) continue;
            return new SitePlan { BuildingId = def.Id, Origin = c.Origin, Rotation = c.Rotation, Roads = roads, Quays = quays, Bridges = bridgeTiles };
        }
        return new SitePlan { BuildingId = def.Id, Reason = firstReason == CommandRejectReason.None ? CommandRejectReason.InvalidPlacement : firstReason };
    }

    /// <summary>Score of one building a <see cref="SiteFocus.Serve"/> site reaches, in tiles of distance.</summary>
    private const double ServedBonus = 3;

    private readonly List<(TilePos Origin, int W, int H)> _unserved = [];
    private (TilePos Origin, int W, int H)? _mustReach;

    /// <summary>Buildings of the settlement the service of <paramref name="def"/> is meant for and that lack it.</summary>
    private void CollectUnserved(SettlementState s, BuildingDefinition def, int mustReach)
    {
        _unserved.Clear();
        _mustReach = null;
        if (def.ServiceId is not { } service) return;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.IsRuin || _sim.Content.FindBuilding(b.DefId) is not { } target) continue;
            var (w, h) = Footprint.RotatedSize(target.Footprint.Width, target.Footprint.Height, b.Rotation);
            if (b.Id == mustReach) _mustReach = (b.Origin, w, h);
            if (ServiceReach.Affects(_sim, def, target) && !PopulationRules.IsCovered(_sim, b, service)) _unserved.Add((b.Origin, w, h));
        }
    }

    /// <summary>How many of the unserved buildings a service at this site reaches, -1 when it misses the one it must reach.</summary>
    private int Serves(BuildingDefinition def, TilePos origin, int w, int h)
    {
        var limit = ServiceReach.RadiusSquared(def);
        bool Reaches((TilePos Origin, int W, int H) t) => ServiceReach.DistanceSquared(2 * origin.X + w, 2 * origin.Y + h, t.Origin, t.W, t.H) <= limit;
        if (_mustReach is { } must && !Reaches(must)) return -1;
        var n = 0;
        foreach (var t in _unserved)
            if (Reaches(t)) n++;
        return n;
    }

    /// <summary>Unclaimed buildable land tiles (no beach) of the footprint's island a territory radius around the
    /// footprint would claim (same circle as <see cref="GridIndex.RecomputeTerritory"/>).</summary>
    public int LandGain(TilePos origin, int w, int h, int radius)
    {
        if (radius <= 0) return 0;
        var island = _map.GetIslandIndex(origin);
        if (island < 0) return 0;
        var cx2 = 2 * origin.X + w;
        var cy2 = 2 * origin.Y + h;
        var limit = 4 * radius * radius;
        var territory = _sim.State.TerritorySettlement;
        var n = 0;
        for (var y = origin.Y - radius - 1; y <= origin.Y + h + radius; y++)
        for (var x = origin.X - radius - 1; x <= origin.X + w + radius; x++)
        {
            if (!_map.InBounds(x, y)) continue;
            var dx = 2 * x + 1 - cx2;
            var dy = 2 * y + 1 - cy2;
            if (dx * dx + dy * dy > limit) continue;
            var idx = _map.Index(x, y);
            if (territory[idx] != 0 || _map.GetIslandIndex(idx) != island) continue;
            var terrain = _map.GetTerrain(idx);
            if (TerrainInfo.IsBuildable(terrain) && terrain != TerrainType.Beach) n++;
        }
        return n;
    }

    /// <summary>Free buildable land tiles (no beach, no road, building or planted vegetation) in the settlement's
    /// territory.</summary>
    public int FreeLand(SettlementState s)
    {
        var (minX, minY, maxX, maxY) = TerritoryBounds(s);
        var territory = _sim.State.TerritorySettlement;
        var n = 0;
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            var idx = _map.Index(x, y);
            if (territory[idx] != s.Id || !_sim.Grid.IsFree(idx) || _sim.Grid.VegetationAt(idx) is { OwnerId: not null }) continue;
            var terrain = _map.GetTerrain(idx);
            if (TerrainInfo.IsBuildable(terrain) && terrain != TerrainType.Beach) n++;
        }
        return n;
    }

    // ---- DD-011 planted trees and fields ----

    /// <summary>Extra plants kept on top of growth / cycle, so a harvest worker never waits for regrowth.</summary>
    public const int PlantMargin = 2;

    /// <summary>Trees the AI and scenario setups plant at most around a forester. DD-048: a forester needs about
    /// 40 trees for the full Anno rate (2.8 wood/min); planting all of them eats the land of a whole quarter, so
    /// planted woods stop at half (about 1.4 wood/min) and foresters in natural forest get the rest from it.</summary>
    public const int MaxPlantedTrees = 12;

    /// <summary>Plants a harvest building needs in range to work continuously: growth seconds / cycle seconds
    /// (each harvested plant regrows for one growth period) plus <see cref="PlantMargin"/>, for foresters capped at
    /// <see cref="MaxPlantedTrees"/>. 0 without harvest.</summary>
    public static int WantedPlants(GameSimulation sim, BuildingDefinition def) => WantedPlants(sim, def, 1);

    /// <summary><see cref="WantedPlants(GameSimulation, BuildingDefinition)"/> for a (proposed) site: DD-057 fields
    /// regrow slower on brown soil, so a crop farm on poor land wants more fields.</summary>
    public static int WantedPlants(GameSimulation sim, BuildingDefinition def, TilePos origin, int rotation)
    {
        if (def.Harvest is not { } harvest) return 0;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        return WantedPlants(sim, def, SoilRules.AreaGrowthFactor(sim, harvest, origin, w, h));
    }

    /// <summary>DD-130: plants for the full output, for foresters without the cap of <see cref="MaxPlantedTrees"/>.</summary>
    public static int FullPlants(GameSimulation sim, BuildingDefinition def) => WantedPlants(sim, def, 1, capTrees: false);

    private static int WantedPlants(GameSimulation sim, BuildingDefinition def, double soilFactor, bool capTrees = true)
    {
        if (def.Harvest is not { } harvest || def.Recipe is not { CycleSeconds: > 0 } recipe) return 0;
        var tree = harvest.Target == HarvestTarget.Tree;
        var growth = tree
            ? sim.Content.Balance.TreeGrowthSeconds
            : (sim.Content.FindCrop(harvest.Crop!)?.GrowthSeconds ?? 0) * soilFactor;
        var wanted = (int)Math.Ceiling(growth / recipe.CycleSeconds) + PlantMargin;
        return tree && capTrees ? Math.Min(wanted, MaxPlantedTrees) : wanted;
    }

    /// <summary>Harvest supply of a (proposed) site: trees in range for a forester (natural or planted, any
    /// age), existing fields of the crop plus tiles where such a field could be planted for a crop farm.</summary>
    public int HarvestSupply(int playerId, SettlementState s, BuildingDefinition def, TilePos origin, int rotation)
    {
        if (def.Harvest is not { } harvest) return 0;
        var n = HarvestRules.CountTargets(_sim, playerId, def, origin, rotation, readyOnly: false);
        if (harvest.Target == HarvestTarget.Tree) return n;
        var crop = _sim.Content.FindCrop(harvest.Crop!);
        if (crop is null) return n;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var r = harvest.Radius;
        for (var y = origin.Y - r; y < origin.Y + h + r; y++)
        for (var x = origin.X - r; x < origin.X + w + r; x++)
        {
            var tile = new TilePos(x, y);
            if (HarvestRules.InArea(_sim, playerId, origin, w, h, r, tile) && IsPlantable(s, tile, crop)) n++;
        }
        return n;
    }

    /// <summary>True if a tree (<paramref name="crop"/> null) or a field of <paramref name="crop"/> could be planted
    /// on the tile by the settlement (territory, terrain, free of buildings, roads and vegetation, fertility).
    /// Costs and island survey are left to <see cref="PlacementCheck.CheckPlanting"/>.</summary>
    public bool IsPlantable(SettlementState s, TilePos tile, CropDefinition? crop)
    {
        if (!_map.InBounds(tile)) return false;
        var idx = _map.Index(tile);
        if (_sim.State.TerritorySettlement[idx] != s.Id) return false;
        var terrain = _sim.Grid.TerrainAt(idx); // DD-014: cleared forest is grass
        // DD-020: trees grow on grass and cleared forest, never on beach; fields only on grass.
        if (crop is not null ? terrain != TerrainType.Grass : terrain is not (TerrainType.Grass or TerrainType.Forest)) return false;
        var grid = _sim.Grid;
        if (grid.BuildingAt(idx) != 0 || grid.HasRoad(idx) || grid.VegetationAt(idx) is not null || grid.IsStandingForest(idx)) return false;
        if (MiningRules.IsReservedEntrance(_sim, tile)) return false;
        return crop is null || _map.IslandHasFertility(tile, crop.Fertility);
    }

    /// <summary>Up to <paramref name="count"/> tiles to plant around a harvest building (trees for a forester,
    /// fields of its crop for a crop farm), nearest first; tiles off the road grid lines are preferred so roads
    /// planned later do not cross the plants. Deterministic order (distance, grid line, y, x).</summary>
    public List<TilePos> PlantTiles(SettlementState s, BuildingState b, int count)
    {
        var result = new List<TilePos>();
        var def = _sim.Content.FindBuilding(b.DefId);
        if (count <= 0 || def?.Harvest is not { } harvest) return result;
        var crop = harvest.Target == HarvestTarget.Field ? _sim.Content.FindCrop(harvest.Crop!) : null;
        if (harvest.Target == HarvestTarget.Field && crop is null) return result;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var r = harvest.Radius;
        var gridOrigin = GridOrigin(s);
        var soil = SoilMap.For(_map);
        var found = new List<(int Key, TilePos Tile)>();
        for (var y = b.Origin.Y - r; y < b.Origin.Y + h + r; y++)
        for (var x = b.Origin.X - r; x < b.Origin.X + w + r; x++)
        {
            var tile = new TilePos(x, y);
            if (!HarvestRules.InArea(_sim, b.OwnerId, b.Origin, w, h, r, tile) || !IsPlantable(s, tile, crop)) continue;
            var dx = Math.Max(0, Math.Max(b.Origin.X - x, x - (b.Origin.X + w - 1)));
            var dy = Math.Max(0, Math.Max(b.Origin.Y - y, y - (b.Origin.Y + h - 1)));
            // DD-057: at equal distance, fields go on green soil first.
            var key = 2 * ((IsGridLine(gridOrigin, x, y) ? 1000 : 0) + dx * dx + dy * dy)
                + (crop is not null && soil.IsBrown(_map.Index(x, y)) ? 1 : 0);
            found.Add((key, tile));
        }
        found.Sort(static (a, c) =>
        {
            var k = a.Key.CompareTo(c.Key);
            return k != 0 ? k : a.Tile.CompareTo(c.Tile);
        });
        for (var i = 0; i < found.Count && result.Count < count; i++) result.Add(found[i].Tile);
        return result;
    }

    /// <summary>DD-054: up to <paramref name="count"/> standing natural forest tiles around a crop farm that become
    /// plantable for its crop once cleared (DD-012/DD-014: cleared forest is grass), nearest first, off the grid
    /// lines first. Empty for foresters.</summary>
    public List<TilePos> ForestToClear(SettlementState s, BuildingState b, int count)
    {
        var result = new List<TilePos>();
        var def = _sim.Content.FindBuilding(b.DefId);
        if (count <= 0 || def?.Harvest is not { Target: HarvestTarget.Field } harvest) return result;
        if (_sim.Content.FindCrop(harvest.Crop!) is not { } crop) return result;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var r = harvest.Radius;
        var gridOrigin = GridOrigin(s);
        var found = new List<(int Key, TilePos Tile)>();
        for (var y = b.Origin.Y - r; y < b.Origin.Y + h + r; y++)
        for (var x = b.Origin.X - r; x < b.Origin.X + w + r; x++)
        {
            var tile = new TilePos(x, y);
            if (!_map.InBounds(tile) || !HarvestRules.InArea(_sim, b.OwnerId, b.Origin, w, h, r, tile)) continue;
            var idx = _map.Index(tile);
            if (_sim.State.TerritorySettlement[idx] != s.Id || !_sim.Grid.IsStandingForest(idx) || !_sim.Grid.IsFree(idx)
                || _sim.Grid.VegetationAt(idx) is not null || MiningRules.IsReservedEntrance(_sim, tile)
                || !_map.IslandHasFertility(tile, crop.Fertility)) continue;
            var dx = Math.Max(0, Math.Max(b.Origin.X - x, x - (b.Origin.X + w - 1)));
            var dy = Math.Max(0, Math.Max(b.Origin.Y - y, y - (b.Origin.Y + h - 1)));
            found.Add(((IsGridLine(gridOrigin, x, y) ? 1000 : 0) + dx * dx + dy * dy, tile));
        }
        found.Sort(static (a, c) =>
        {
            var k = a.Key.CompareTo(c.Key);
            return k != 0 ? k : a.Tile.CompareTo(c.Tile);
        });
        for (var i = 0; i < found.Count && result.Count < count; i++) result.Add(found[i].Tile);
        return result;
    }

    // ---- DD-009 carriers: processors near their input producers, producers near their processors ----

    /// <summary>Score penalty for a processor that would only reach a warehouse (no producer of an input).</summary>
    public const double WarehouseOnlyPenalty = 60;
    /// <summary>Score penalty for a producer outside the catchment of every processor that fetches its output.</summary>
    public const double OutsideConsumerPenalty = 40;

    private readonly List<(TilePos Origin, int W, int H, int Radius)> _inputSources = [];
    private readonly List<(TilePos Origin, int W, int H, int Radius)> _inputWarehouses = [];
    private readonly List<(TilePos Origin, int W, int H, int Radius)> _consumers = [];

    /// <summary>Collects (incl. under construction) the settlement's producers of <paramref name="def"/>'s carrier
    /// inputs, its warehouses and the carrier processors that fetch <paramref name="def"/>'s outputs.</summary>
    private void CollectCarrierContext(int playerId, SettlementState s, BuildingDefinition def)
    {
        _inputSources.Clear();
        _inputWarehouses.Clear();
        _consumers.Clear();
        var fetches = def.FetchRadius > 0 && def.Recipe is { Inputs.Count: > 0 };
        var produces = def.Recipe is { Outputs.Count: > 0 };
        if (!fetches && !produces) return;
        foreach (var b in _sim.State.Buildings.Values)
        {
            // DD-049: a ruin neither produces nor fetches.
            if (b.SettlementId != s.Id || b.OwnerId != playerId || b.IsRuin) continue;
            var other = _sim.Content.FindBuilding(b.DefId);
            if (other is null) continue;
            var (w, h) = Footprint.RotatedSize(other.Footprint.Width, other.Footprint.Height, b.Rotation);
            if (fetches)
            {
                if (other.IsWarehouse) _inputWarehouses.Add((b.Origin, w, h, 0));
                else if (other.Recipe is not null && Shares(other.Recipe.Outputs, def.Recipe!.Inputs)) _inputSources.Add((b.Origin, w, h, 0));
            }
            if (produces && other.FetchRadius > 0 && other.Recipe is not null && Shares(def.Recipe!.Outputs, other.Recipe.Inputs))
                _consumers.Add((b.Origin, w, h, other.FetchRadius));
        }
    }

    private static bool Shares(IReadOnlyList<ResourceAmount> a, IReadOnlyList<ResourceAmount> b)
    {
        foreach (var x in a)
        foreach (var y in b)
            if (x.Resource == y.Resource) return true;
        return false;
    }

    /// <summary>Extra score for a site (−1 = excluded): a carrier processor needs a producer of an input in its
    /// catchment (or at least a warehouse, penalised); a producer prefers the catchment of a processor that
    /// fetches its output.</summary>
    private double CarrierPenalty(BuildingDefinition def, TilePos origin, int w, int h)
    {
        var penalty = 0.0;
        if (def.FetchRadius > 0 && def.Recipe is { Inputs.Count: > 0 } && !AnyInReach(_inputSources, origin, w, h, def.FetchRadius))
        {
            if (!AnyInReach(_inputWarehouses, origin, w, h, def.FetchRadius)) return -1;
            penalty += WarehouseOnlyPenalty;
        }
        if (_consumers.Count > 0 && !AnyInReach(_consumers, origin, w, h, -1)) penalty += OutsideConsumerPenalty;
        return penalty;
    }

    private readonly List<(TilePos Origin, int W, int H, int Radius)> _freeQuarries = [];

    /// <summary>True if a quarry of the settlement takes another mason. Without one no mason has a site.</summary>
    public bool HasFreeQuarry(int playerId, SettlementState s)
    {
        CollectFreeQuarries(playerId, s);
        return _freeQuarries.Count > 0;
    }

    /// <summary>Quarries of the settlement that take another mason (<see cref="QuarryRules.FindQuarry"/>).</summary>
    private void CollectFreeQuarries(int playerId, SettlementState s)
    {
        _freeQuarries.Clear();
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.OwnerId != playerId || !b.Enabled || b.Construction != ConstructionState.Completed) continue;
            if (_sim.Content.FindBuilding(b.DefId) is not { QuarrySlots: > 0 } def || QuarryRules.Occupancy(_sim, b) >= def.QuarrySlots) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            _freeQuarries.Add((b.Origin, w, h, 0));
        }
    }

    /// <summary>True if any footprint in <paramref name="list"/> is within the Chebyshev gap <paramref name="radius"/>
    /// of the site (radius −1 = use each entry's own radius, i.e. the site lies in that processor's catchment).</summary>
    private static bool AnyInReach(List<(TilePos Origin, int W, int H, int Radius)> list, TilePos origin, int w, int h, int radius)
    {
        foreach (var e in list)
        {
            var r = radius >= 0 ? radius : e.Radius;
            if (Gap(origin.X, origin.X + w - 1, e.Origin.X, e.Origin.X + e.W - 1) <= r &&
                Gap(origin.Y, origin.Y + h - 1, e.Origin.Y, e.Origin.Y + e.H - 1) <= r) return true;
        }
        return false;
    }

    private static int Gap(int aMin, int aMax, int bMin, int bMax) => Math.Max(0, Math.Max(bMin - aMax, aMin - bMax));

    /// <summary>True if the settlement holds the building's goods plus the goods of <paramref name="quays"/> Kai tiles
    /// and <paramref name="bridges"/> bridge tiles (all out of the same storage).</summary>
    private static bool CanAffordRouteGoods(SettlementState s, BuildingDefinition def, int quays, CostDefinition quayCost,
        int bridges, CostDefinition bridgeCost)
    {
        return Check(quayCost) && Check(bridgeCost);

        bool Check(CostDefinition cost)
        {
            foreach (var g in cost.Goods)
            {
                var need = 0;
                foreach (var qg in quayCost.Goods)
                    if (qg.Resource == g.Resource) need += qg.Amount * quays;
                foreach (var bg in bridgeCost.Goods)
                    if (bg.Resource == g.Resource) need += bg.Amount * bridges;
                foreach (var bg in def.BuildCost.Goods)
                    if (bg.Resource == g.Resource) need += bg.Amount;
                if (ConstructionRules.Available(s, g.Resource) < need) return false;
            }
            return true;
        }
    }

    /// <summary>New road, Kai (beach) and bridge (river) tiles connecting an existing (unconnected) building to the
    /// warehouse network, or null. <paramref name="alongGrid"/> (DD-130): along the grid lines if they lead there, so the
    /// road does not cut a block, and on from every road the player started already (DD-132).</summary>
    public (List<TilePos> Roads, List<TilePos> Quays, List<TilePos> Bridges)? RoadToBuilding(int playerId, SettlementState s, BuildingState b, bool alongGrid = false)
    {
        var def = _sim.Content.FindBuilding(b.DefId);
        if (def is null) return null;
        var bounds = TerritoryBounds(s);
        if (bounds.MaxX < bounds.MinX) return null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var portal = def.Mining is not null ? (def, b.Rotation) : ((BuildingDefinition, int)?)null;
        var end = -1;
        // Tiles on the beach need the Quay tool, so they are the last way out.
        for (var pass = 0; alongGrid && end < 0 && pass < 3; pass++)
        {
            ComputeRoadDistances(playerId, s, GridOrigin(s), bounds, anyTile: pass > 0, beach: pass == 2, reuse: true);
            RoadCost(b.Origin, w, h, out end, portal);
        }
        if (end < 0)
        {
            ComputeRoadDistances(playerId, s, GridOrigin(s), bounds, anyTile: true);
            if (RoadCost(b.Origin, w, h, out end, portal) < 0) return null;
        }
        var roads = new List<TilePos>();
        var quays = new List<TilePos>();
        var bridges = new List<TilePos>();
        ReconstructRoad(end, roads, quays, bridges);
        return (roads, quays, bridges);
    }

    /// <summary>DD-130: true if a road over free tiles of the own territory could connect a building placed there with the
    /// warehouse network. The footprint itself is no way.</summary>
    public bool CanReach(int playerId, SettlementState s, BuildingDefinition def, TilePos origin, int rotation)
    {
        var bounds = TerritoryBounds(s);
        if (bounds.MaxX < bounds.MinX) return false;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        ComputeRoadDistances(playerId, s, GridOrigin(s), bounds, anyTile: true, (origin, w, h));
        return RoadCost(origin, w, h, out _, def.Mining is not null ? (def, rotation) : null) >= 0;
    }

    /// <summary>All buildable, free grid-line tiles inside the settlement's territory (bulk layouts). Beach tiles are
    /// skipped (DD-015: they would need Kai tiles).</summary>
    public List<TilePos> GridRoadTiles(SettlementState s)
    {
        var result = new List<TilePos>();
        var gridOrigin = GridOrigin(s);
        var bounds = TerritoryBounds(s);
        for (var y = bounds.MinY; y <= bounds.MaxY; y++)
        for (var x = bounds.MinX; x <= bounds.MaxX; x++)
        {
            if (!IsGridLine(gridOrigin, x, y)) continue;
            var idx = _map.Index(x, y);
            var terrain = _map.GetTerrain(idx);
            if (_sim.State.TerritorySettlement[idx] != s.Id || !TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach || !_sim.Grid.IsFree(idx)) continue;
            result.Add(new TilePos(x, y));
        }
        return result;
    }

    /// <summary>All block slots for a W×H footprint (rotation 0) whose tiles are free and in the territory.</summary>
    public List<TilePos> BlockSlots(SettlementState s, int w, int h)
    {
        var result = new List<TilePos>();
        var gridOrigin = GridOrigin(s);
        var bounds = TerritoryBounds(s);
        if (bounds.MaxX < bounds.MinX) return result;
        var bx0 = gridOrigin.X + (int)Math.Floor((bounds.MinX - gridOrigin.X) / (double)Pitch) * Pitch;
        var by0 = gridOrigin.Y + (int)Math.Floor((bounds.MinY - gridOrigin.Y) / (double)Pitch) * Pitch;
        for (var by = by0; by <= bounds.MaxY; by += Pitch)
        for (var bx = bx0; bx <= bounds.MaxX; bx += Pitch)
        foreach (var oy in Offsets(h))
        foreach (var ox in Offsets(w))
        {
            var origin = new TilePos(bx + ox, by + oy);
            if (FootprintFree(s.Id, origin, w, h, false, out _)) result.Add(origin);
        }
        return result;
    }

    private static readonly int[] AnyOffsetArray = [0];
    private static ReadOnlySpan<int> AnyOffset => AnyOffsetArray;

    private static int GridLineTiles(TilePos gridOrigin, TilePos origin, int w, int h)
    {
        var n = 0;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            if (IsGridLine(gridOrigin, origin.X + x, origin.Y + y)) n++;
        return n;
    }

    private static bool Overlaps(List<TilePos> roads, TilePos origin, int w, int h)
    {
        foreach (var r in roads)
            if (r.X >= origin.X && r.Y >= origin.Y && r.X < origin.X + w && r.Y < origin.Y + h) return true;
        return false;
    }

    private bool FootprintFree(int settlementId, TilePos origin, int w, int h, bool wantCoast, out bool coastal, bool mountainSite = false, bool requiresRiver = false, int rot = 0)
    {
        coastal = false;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var px = origin.X + x;
            var py = origin.Y + y;
            if (!_map.InBounds(px, py)) return false;
            var idx = _map.Index(px, py);
            if (_sim.State.TerritorySettlement[idx] != settlementId) return false;
            if (!_sim.Grid.IsFree(idx)) return false;
            // DD-011: never build over planted trees or fields (building would clear them).
            if (_sim.Grid.VegetationAt(idx) is { OwnerId: not null }) return false;
            var p = new TilePos(px, py);
            var riverRow = requiresRiver && (Footprint.NormalizeRotation(rot) switch
            {
                0 => py == origin.Y + h - 1,
                1 => px == origin.X,
                2 => py == origin.Y,
                _ => px == origin.X + w - 1,
            });
            if (riverRow)
            {
                if (!PlacementCheck.IsStraightRiverTile(_map, p, rot)) return false;
                continue;
            }
            var terrain = _map.GetTerrain(idx);
            if (mountainSite ? terrain != TerrainType.Rock : !TerrainInfo.IsBuildable(terrain)) return false;
            // DD-015: beach is reserved for coastal buildings.
            if (terrain == TerrainType.Beach && !wantCoast) return false;
            if (wantCoast && !coastal && _map.IsCoastal(p)) coastal = true;
        }
        return true;
    }

    // ---- road BFS over grid lines ----

    private readonly Stack<int> _started = new();

    /// <summary>Multi-source BFS from the settlement's connected network (own roads in warehouse networks and
    /// completed warehouse footprints) over free buildable grid-line tiles of the territory (or any free tile with
    /// <paramref name="anyTile"/>). _dist = new road tiles needed to reach a tile (0 = network tile). With <paramref name="reuse"/>
    /// own roads without a connection cost nothing wherever they lie, so the way goes on where the player stopped.</summary>
    private void ComputeRoadDistances(int playerId, SettlementState s, TilePos gridOrigin, (int MinX, int MinY, int MaxX, int MaxY) bounds, bool anyTile = false,
        (TilePos Origin, int W, int H)? footprint = null, bool beach = true, bool reuse = false)
    {
        foreach (var i in _touched) _dist[i] = -1;
        _touched.Clear();
        var grid = _sim.Grid;
        var head = 0;
        var tail = 0;
        for (var y = bounds.MinY; y <= bounds.MaxY; y++)
        for (var x = bounds.MinX; x <= bounds.MaxX; x++)
        {
            var p = new TilePos(x, y);
            var net = grid.NetworkAt(p);
            if (net == 0 || !grid.NetworkHasWarehouse(net)) continue;
            var idx = _map.Index(x, y);
            if (grid.HasRoad(idx) ? grid.RoadOwner(p) != playerId : OwnerOfBuildingAt(idx) != playerId) continue;
            _dist[idx] = 0;
            _quays[idx] = 0;
            _bridges[idx] = 0;
            _parent[idx] = -1;
            _touched.Add(idx);
            _queue[tail++] = idx;
        }
        while (head < tail || _started.Count > 0)
        {
            // A started road is followed to its ends first, so the distances in the queue stay sorted.
            var idx = _started.Count > 0 ? _started.Pop() : _queue[head++];
            var x = idx % _map.Width;
            var y = idx / _map.Width;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < bounds.MinX || ny < bounds.MinY || nx > bounds.MaxX || ny > bounds.MaxY) continue;
                var n = _map.Index(nx, ny);
                if (_dist[n] >= 0) continue;
                if (footprint is { } f && nx >= f.Origin.X && ny >= f.Origin.Y && nx < f.Origin.X + f.W && ny < f.Origin.Y + f.H) continue;
                var started = reuse && grid.RoadOwner(new TilePos(nx, ny)) == playerId;
                if (!anyTile && !started && !IsGridLine(gridOrigin, nx, ny)) continue;
                var terrain = _map.GetTerrain(n);
                // DD-016: river tiles are crossed by bridges.
                if (_sim.State.TerritorySettlement[n] != s.Id || !TerrainInfo.IsBuildable(terrain) && !TerrainInfo.IsRiver(terrain)) continue;
                // During a repair a road stub at the portal might be disconnected.
                var existing = started || anyTile && grid.RoadOwner(_map.PosOf(n)) == playerId;
                // DD-161: roads run through own gates, a closed one cuts them.
                if (grid.IsClosedGate(n)) continue;
                var free = grid.IsFree(n) || !grid.HasRoad(n) && grid.PassageGate(n)?.OwnerId == playerId;
                if (!existing && (!free || !beach && terrain == TerrainType.Beach)) continue;
                _dist[n] = _dist[idx] + (existing ? 0 : 1);
                _quays[n] = _quays[idx] + (!existing && terrain == TerrainType.Beach ? 1 : 0);
                _bridges[n] = _bridges[idx] + (!existing && TerrainInfo.IsRiver(terrain) ? 1 : 0);
                _parent[n] = idx;
                _touched.Add(n);
                if (started) _started.Push(n);
                else _queue[tail++] = n;
            }
        }
    }

    private int OwnerOfBuildingAt(int idx)
    {
        var id = _sim.Grid.BuildingAt(idx);
        return id != 0 && _sim.State.Buildings.TryGetValue(id, out var b) ? b.OwnerId : 0;
    }

    /// <summary>Min new road tiles to connect a footprint (−1 = unreachable); <paramref name="end"/> = best adjacent tile.</summary>
    private int RoadCost(TilePos origin, int w, int h, out int end, (BuildingDefinition Def, int Rotation)? portal = null)
    {
        end = -1;
        var best = int.MaxValue;
        var candidates = portal is { } p
            ? MiningRules.Entrances(origin, p.Def, p.Rotation)
            : Footprint.AdjacentTiles(origin, w, h, 0);
        foreach (var t in candidates)
        {
            if (!_map.InBounds(t)) continue;
            var idx = _map.Index(t);
            var d = _dist[idx];
            if (d < 0 || d >= best) continue;
            best = d;
            end = idx;
        }
        return best == int.MaxValue ? -1 : best;
    }

    /// <summary>New tiles of the BFS path, split by terrain: beach tiles become Kai (DD-015), river tiles bridges
    /// (DD-016), the rest roads.</summary>
    private void ReconstructRoad(int idx, List<TilePos> roads, List<TilePos> quays, List<TilePos> bridges)
    {
        while (idx >= 0 && _dist[idx] > 0)
        {
            if (!_sim.Grid.HasRoad(idx))
            {
                var terrain = _map.GetTerrain(idx);
                (terrain == TerrainType.Beach ? quays : TerrainInfo.IsRiver(terrain) ? bridges : roads).Add(_map.PosOf(idx));
            }
            idx = _parent[idx];
        }
        roads.Reverse();
        quays.Reverse();
        bridges.Reverse();
    }

    private readonly record struct Candidate(TilePos Origin, int Rotation, double Score, int Road, int Quays, int Bridges, int RoadEnd, int W, int H);
}

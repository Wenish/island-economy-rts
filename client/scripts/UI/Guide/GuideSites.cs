using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>A road the guide suggests for a building without one.</summary>
public sealed record GuideRoad(BuildingState Building, IReadOnlyList<TilePos> Roads, IReadOnlyList<TilePos> Quays, IReadOnlyList<TilePos> Bridges);

/// <summary>DD-130: where the beginner guide suggests to build. Every site is valid, can be connected by road, brings its
/// full use where the land allows it and leaves the buildings that already stand theirs. Reads the simulation only and stays
/// free of Godot, so the tests can use it. Results are not cached here.</summary>
public sealed class GuideSites
{
    /// <summary>Houses suggested at once.</summary>
    public const int HouseCount = 4;

    /// <summary>Blocks next to the first Marketplace that houses and workshops leave free for the services of a tier.</summary>
    private const int ReservedBlocks = 2;

    /// <summary>Sites given up per request because their road costs others too much land.</summary>
    private const int MaxRefused = 24;

    /// <summary>Shares of the full natural resource tried in this order, so a farm only gets a poor site when no better one is left.
    /// The first one leaves room for roads that cross the land later.</summary>
    private static readonly double[] ResourceShares = [1.25, 1, 0.75, 0.5, 0];

    private readonly Func<GameSimulation> _sim;
    private readonly int _player;

    public GuideSites(Func<GameSimulation> sim, int player)
    {
        _sim = sim;
        _player = player;
    }

    private GameSimulation Sim => _sim();
    private ContentDatabase Content => Sim.Content;
    private SettlementPlanner Planner => SettlementPlanner.For(Sim);

    /// <summary>Best sites for a building in a settlement, best first. Several only for houses, and only as many as the player
    /// can pay. Empty when nothing fits or the player cannot pay it.</summary>
    public IReadOnlyList<SitePlan> Suggest(string defId, SettlementState s)
    {
        if (Content.FindBuilding(defId) is not { } def || !def.Placeable || !Affordable(def, s, 1)) return [];
        if (!def.IsResidence) return Best(def, s, []) is { } one ? [one] : [];
        var chosen = new List<SitePlan>();
        while (chosen.Count < HouseCount && Affordable(def, s, chosen.Count + 1) && Best(def, s, chosen) is { } next)
        {
            // Every road tile belongs to one site only.
            next.Roads.RemoveAll(t => chosen.Exists(c => c.Roads.Contains(t)));
            next.Quays.RemoveAll(t => chosen.Exists(c => c.Quays.Contains(t)));
            next.Bridges.RemoveAll(t => chosen.Exists(c => c.Bridges.Contains(t)));
            chosen.Add(next);
        }
        return chosen;
    }

    /// <summary>Island a second settlement should stand on, null for the home island.</summary>
    public string? ColonyIsland { get; set; }

    private (int Ship, int Island, int Layout, SitePlan? Site) _founding;

    /// <summary>Best place for a Trading Post on the island in question, wherever the ship is right now.</summary>
    public SitePlan? Founding(ShipState ship)
    {
        var island = IslandIndex(ColonyIsland ?? HomeIsland());
        if (island < 0) return null;
        var layout = Sim.Grid.LayoutVersion;
        if (_founding.Ship == ship.Id && _founding.Island == island)
        {
            // The ship moves on, the site stays as long as it is free.
            if (_founding.Layout == layout || _founding.Site is { } old && StillFree(ship, old))
            {
                _founding.Layout = layout;
                return _founding.Site;
            }
        }
        var best = FoundingSites.Best(Sim, _player, island, ship, nearShip: false, _scratch);
        var site = best is { } b ? new SitePlan { BuildingId = Content.SettlementCoreBuilding.Id, Origin = b.Origin, Rotation = b.Rotation } : null;
        _founding = (ship.Id, island, layout, site);
        return site;
    }

    private readonly PlacementPreview _scratch = new();

    private bool StillFree(ShipState ship, SitePlan site) =>
        PlacementCheck.CheckFoundSettlement(Sim, _player, ship.Id, site.Origin, site.Rotation, _scratch)
        || _scratch.PrimaryReason is CommandRejectReason.OutOfRange or CommandRejectReason.InsufficientResources or CommandRejectReason.InsufficientFunds;

    private string? HomeIsland() => Sim.State.Players.TryGetValue(_player, out var me)
        ? Sim.Map.Definition.StartPositions.FirstOrDefault(p => p.Index == me.StartPositionIndex)?.HomeIslandId : null;

    private int IslandIndex(string? id)
    {
        for (var i = 0; i < Sim.Map.Islands.Count; i++)
            if (Sim.Map.Islands[i].Id == id) return i;
        return -1;
    }

    /// <summary>The own building without a road that comes first and the road it needs, null when every building has one or
    /// none can be reached.</summary>
    public GuideRoad? Road(SettlementState s) => Unconnected(s).Select(b => RoadTo(s, b)).FirstOrDefault(r => r is not null);

    /// <summary>The road a building needs, along the lines the suggestions keep free where possible. Null when no road can reach it.</summary>
    public GuideRoad? RoadTo(SettlementState s, BuildingState b) =>
        Planner.RoadToBuilding(_player, s, b, alongGrid: true) is var (roads, quays, bridges) ? new GuideRoad(b, roads, quays, bridges) : null;

    /// <summary>Own buildings of a settlement that need a road and have none, oldest first.</summary>
    public IEnumerable<BuildingState> Unconnected(SettlementState s) => Sim.State.Buildings.Values
        .Where(b => b.SettlementId == s.Id && !b.IsRuin && !b.IsRoadConnected && Content.FindBuilding(b.DefId) is { RequiresRoad: true } or { Mining: not null })
        .OrderBy(b => b.Id);

    /// <summary>True if a road could still connect a building placed there.</summary>
    public bool CanReach(SettlementState s, BuildingDefinition def, TilePos origin, int rotation) =>
        !def.RequiresRoad && def.Mining is null || Planner.CanReach(_player, s, def, origin, rotation);

    private SitePlan? Best(BuildingDefinition def, SettlementState s, List<SitePlan> chosen)
    {
        var reserved = def.ServiceId is not null && !def.IsWarehouse ? [] : Reserved(s);
        var protectedLand = Protected(s, def);
        foreach (var land in protectedLand) land.Spent = chosen.Sum(c => land.Loss(c, Size(def, c.Rotation)));
        // The land kept for others is given up before no site is suggested at all.
        for (var strict = 1; strict >= 0; strict--)
        {
            if (strict == 0 && reserved.Count == 0 && protectedLand.Count == 0) break;
            var keep = strict == 1;
            foreach (var request in Requests(def, s))
            {
                if (keep && def.NaturalResource is not null && request.MinResourceShare <= 0) continue;
                var inner = request.Blocked;
                var refused = new HashSet<TilePos>();
                bool Blocked(TilePos o, int w, int h) =>
                    refused.Contains(o) || inner is not null && inner(o, w, h) || chosen.Exists(c => Taken(c, o, w, h))
                    || keep && (reserved.Exists(r => Overlap(r, SettlementPlanner.Pitch - 1, SettlementPlanner.Pitch - 1, o, w, h)) || protectedLand.Exists(p => p.Harmed(o, w, h)));
                while (refused.Count < MaxRefused && Planner.FindSite(_player, s, request with { Blocked = Blocked }) is { IsValid: true } plan)
                {
                    // The road counts too.
                    if (!chosen.Exists(c => Crosses(plan, c)) && !(keep && protectedLand.Exists(p => p.Harmed(plan, Size(def, plan.Rotation))))) return plan;
                    refused.Add(plan.Origin);
                }
            }
        }
        return null;
    }

    /// <summary>What to ask the planner for, most wanted first.</summary>
    private IEnumerable<SiteRequest> Requests(BuildingDefinition def, SettlementState s)
    {
        var own = Sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && !b.IsRuin).ToList();
        var markets = own.Where(b => b.DefId == MarketId).ToList();
        if (def.Id == MarketId)
        {
            if (markets.Count > 0) yield return new SiteRequest(def.Id, SiteFocus.Expand);
            yield return new SiteRequest(def.Id, SiteFocus.Ring, RingDistance: markets.Count == 0 ? 7 : 8 + 5 * markets.Count);
            yield break;
        }
        if (def.IsResidence)
        {
            // Goods only reach houses near a Marketplace, so no other house is suggested once there is one.
            foreach (var market in markets)
            {
                var marketDef = Content.GetBuilding(market.DefId);
                var (mw, mh) = Size(marketDef, market.Rotation);
                bool OutOfReach(TilePos o, int w, int h) =>
                    ServiceReach.DistanceSquared(2 * market.Origin.X + mw, 2 * market.Origin.Y + mh, o, w, h) > ServiceReach.RadiusSquared(marketDef);
                yield return new SiteRequest(def.Id, SiteFocus.Tile, Centre(market), Blocked: OutOfReach);
            }
            if (markets.Count == 0) yield return new SiteRequest(def.Id);
            yield break;
        }
        if (def.ServiceId is not null && def.ServiceRadius > 0)
        {
            var focus = markets.Count > 0 ? Centre(markets[0]) : (TilePos?)null;
            if (focus is { } centre)
            {
                var fire = def.ServiceId == Content.Balance.FireStationServiceId;
                if (!fire && Anchor(own, markets[0]) is { } anchor) yield return new SiteRequest(def.Id, SiteFocus.Serve, centre, MustReach: anchor.Id);
                yield return new SiteRequest(def.Id, SiteFocus.Serve, centre);
                yield return new SiteRequest(def.Id, SiteFocus.Tile, centre);
            }
            yield return new SiteRequest(def.Id);
            yield break;
        }
        var near = Partner(def, own);
        if (def.NaturalResource is not null)
        {
            foreach (var share in ResourceShares)
            {
                if (near is { } p) yield return new SiteRequest(def.Id, SiteFocus.Tile, p, MinResourceShare: share);
                else yield return new SiteRequest(def.Id, MinResourceShare: share);
            }
            yield break;
        }
        if (near is { } at) yield return new SiteRequest(def.Id, SiteFocus.Tile, at);
        yield return new SiteRequest(def.Id);
    }

    /// <summary>Where the building this one works with stands: the quarry of a workshop, the producer of an input that no
    /// workshop uses yet, or the workshop that takes the output.</summary>
    private TilePos? Partner(BuildingDefinition def, List<BuildingState> own)
    {
        if (def.QuarryRange > 0)
            return own.LastOrDefault(b => Content.GetBuilding(b.DefId).QuarrySlots > QuarryRules.Occupancy(Sim, b)) is { } quarry
                ? MiningRules.Entrance(quarry.Origin, Content.GetBuilding(quarry.DefId), quarry.Rotation) : null;
        if (def.Recipe is not { } recipe) return null;
        if (def.FetchRadius > 0 && recipe.Inputs.Count > 0)
        {
            var producers = own.Where(b => Gives(b, recipe.Inputs)).ToList();
            var users = own.Where(b => b.DefId == def.Id).ToList();
            return (producers.LastOrDefault(p => !users.Exists(u => Near(u, p, def.FetchRadius))) ?? producers.LastOrDefault())?.Origin;
        }
        return own.LastOrDefault(b => Content.GetBuilding(b.DefId) is { FetchRadius: > 0, Recipe: { } r } && r.Inputs.Any(i => recipe.Outputs.Any(o => o.Resource == i.Resource)))?.Origin;
    }

    private bool Gives(BuildingState b, IReadOnlyList<ResourceAmount> inputs) =>
        Content.GetBuilding(b.DefId) is { IsWarehouse: false, Recipe: { } r } && r.Outputs.Any(o => inputs.Any(i => i.Resource == o.Resource));

    private static bool Near(BuildingState a, BuildingState b, int radius) =>
        Math.Abs(a.Origin.X - b.Origin.X) <= radius && Math.Abs(a.Origin.Y - b.Origin.Y) <= radius;

    /// <summary>The house all services should reach, so it can move up: the one with the most services so far, then the closest to
    /// the first Marketplace.</summary>
    private BuildingState? Anchor(List<BuildingState> own, BuildingState market)
    {
        var services = own.Where(b => Content.GetBuilding(b.DefId) is { ServiceId: not null, ServiceRadius: > 0 }).ToList();
        var centre = Centre(market);
        return own.Where(b => b.Residence is not null)
            .OrderByDescending(h => services.Count(v => ServiceReach.Touches(Content.GetBuilding(v.DefId), v.Origin, v.Rotation, Content.GetBuilding(h.DefId), h.Origin, h.Rotation)))
            .ThenBy(h => h.Origin.DistanceSquared(centre)).ThenBy(h => h.Id).FirstOrDefault();
    }

    /// <summary>Origins of the 4×4 blocks closest to the first Marketplace that hold nothing but services. Kept free while the
    /// player still misses a service building his people will ask for.</summary>
    private List<TilePos> Reserved(SettlementState s)
    {
        var own = Sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && !b.IsRuin).ToList();
        if (own.Find(b => b.DefId == MarketId) is not { } market) return [];
        var wanted = Content.Tiers.Where(t => t.FactionOnly is null).OrderBy(t => t.Order).Take(2)
            .SelectMany(t => t.Needs).Where(n => n.Kind == NeedKind.Service).Select(n => n.Target).ToHashSet();
        if (wanted.All(w => own.Exists(b => Content.GetBuilding(b.DefId).ProvidesService(w)))) return [];

        const int size = SettlementPlanner.Pitch - 1;
        var grid = Planner.GridOrigin(s);
        var centre = Centre(market);
        var blocks = new List<(int Distance, TilePos Origin)>();
        var first = new TilePos(grid.X + FloorDiv(centre.X - grid.X) * SettlementPlanner.Pitch + 1, grid.Y + FloorDiv(centre.Y - grid.Y) * SettlementPlanner.Pitch + 1);
        for (var y = -2; y <= 2; y++)
        for (var x = -2; x <= 2; x++)
        {
            var origin = first.Offset(x * SettlementPlanner.Pitch, y * SettlementPlanner.Pitch);
            if (IsServiceBlock(s, origin, size)) blocks.Add((origin.Offset(size / 2, size / 2).DistanceSquared(centre), origin));
        }
        return blocks.OrderBy(b => b.Distance).ThenBy(b => b.Origin).Take(ReservedBlocks).Select(b => b.Origin).ToList();
    }

    private static int FloorDiv(int a) => (int)Math.Floor(a / (double)SettlementPlanner.Pitch);

    private bool IsServiceBlock(SettlementState s, TilePos origin, int size)
    {
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var tile = origin.Offset(x, y);
            if (!Sim.Map.InBounds(tile)) return false;
            var idx = Sim.Map.Index(tile);
            var terrain = Sim.Map.GetTerrain(idx);
            if (Sim.State.TerritorySettlement[idx] != s.Id || !TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach || Sim.Grid.HasRoad(idx)) return false;
            if (Sim.Grid.BuildingAt(idx) is var id and not 0
                && (!Sim.State.Buildings.TryGetValue(id, out var b) || Content.GetBuilding(b.DefId) is not { ServiceId: not null, IsWarehouse: false })) return false;
        }
        return true;
    }

    /// <summary>Land an own farm, forester or plantation lives from. A site must not take so much of it that the building falls
    /// below its full output.</summary>
    /// <param name="Shared">Radius in which the new building would use the same land, so both only get half of it (0 = it does not).</param>
    private sealed record Land(HashSet<TilePos> Tiles, double Spare, int Shared = 0)
    {
        /// <summary>What the sites chosen before take already.</summary>
        public double Spent { get; set; }

        public bool Harmed(TilePos origin, int w, int h) => Loss(origin, w, h) is > 0 and var lost && Spent + lost > Spare;

        public bool Harmed(SitePlan plan, (int W, int H) size) => Loss(plan, size) is > 0 and var lost && Spent + lost > Spare;

        public double Loss(SitePlan plan, (int W, int H) size) =>
            Loss(plan.Origin, size.W, size.H) + plan.Roads.Concat(plan.Quays).Concat(plan.Bridges).Count(Tiles.Contains);

        private double Loss(TilePos origin, int w, int h)
        {
            var lost = 0.0;
            for (var y = -Shared; y < h + Shared; y++)
            for (var x = -Shared; x < w + Shared; x++)
            {
                if (!Tiles.Contains(origin.Offset(x, y))) continue;
                var dx = Math.Max(0, Math.Max(-x, x - (w - 1)));
                var dy = Math.Max(0, Math.Max(-y, y - (h - 1)));
                if (dx == 0 && dy == 0) lost++;
                else if (dx * dx + dy * dy <= Shared * Shared) lost += 0.5;
            }
            return lost;
        }
    }

    private List<Land> Protected(SettlementState s, BuildingDefinition def)
    {
        var result = new List<Land>();
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.IsRuin) continue;
            var other = Content.GetBuilding(b.DefId);
            var (w, h) = Size(other, b.Rotation);
            if (other.NaturalResource is { } need && Content.FindNaturalResource(need.Resource) is { } resource)
            {
                var tiles = Around(b.Origin, w, h, need.Radius).Where(t => Sim.Grid.IsUsableResourceTile(resource, b.Origin, w, h, need.Radius, t)).ToHashSet();
                result.Add(new Land(tiles, Sim.Grid.CountUsableResource(resource, b.Origin, w, h, need.Radius, b.Id) - need.MinTiles,
                    def.NaturalResource is { } mine && mine.Resource == need.Resource ? mine.Radius : 0));
            }
            else if (other.Harvest is { } harvest && other.Id != def.Id)
            {
                var crop = harvest.Target == HarvestTarget.Field ? Content.FindCrop(harvest.Crop!) : null;
                var tiles = Around(b.Origin, w, h, harvest.Radius).Where(t => HarvestRules.InArea(Sim, _player, b.Origin, w, h, harvest.Radius, t)
                    && (HarvestRules.IsPlant(Sim, harvest, Sim.Map.Index(t)) || crop is not null && Planner.IsPlantable(s, t, crop))).ToHashSet();
                // A forester replants what he fells, so the trees that stand are what he lives from.
                result.Add(new Land(tiles, tiles.Count - SettlementPlanner.FullPlants(Sim, other)));
            }
        }
        return result;
    }

    private static IEnumerable<TilePos> Around(TilePos origin, int w, int h, int radius)
    {
        for (var y = -radius; y < h + radius; y++)
        for (var x = -radius; x < w + radius; x++)
            yield return origin.Offset(x, y);
    }

    private string MarketId => _marketId ??= Content.Buildings.First(b => b.ServiceId == Content.Balance.GoodsSupplyServiceId && b.FactionOnly is null).Id;
    private string? _marketId;

    private bool Affordable(BuildingDefinition def, SettlementState s, int count) =>
        Sim.State.Players[_player].Treasury >= def.BuildCost.Coins * count
        && def.BuildCost.Goods.All(g => ConstructionRules.Available(s, g.Resource) >= g.Amount * count);

    private TilePos Centre(BuildingState b)
    {
        var (w, h) = Size(Content.GetBuilding(b.DefId), b.Rotation);
        return b.Origin.Offset(w / 2, h / 2);
    }

    private static (int W, int H) Size(BuildingDefinition def, int rotation) => Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);

    private bool Taken(SitePlan plan, TilePos origin, int w, int h)
    {
        var (pw, ph) = Size(Content.GetBuilding(plan.BuildingId), plan.Rotation);
        return Overlap(plan.Origin, pw, ph, origin, w, h) || plan.Roads.Concat(plan.Quays).Concat(plan.Bridges).Any(t => Overlap(t, 1, 1, origin, w, h));
    }

    private bool Crosses(SitePlan plan, SitePlan earlier)
    {
        var (w, h) = Size(Content.GetBuilding(earlier.BuildingId), earlier.Rotation);
        return plan.Roads.Concat(plan.Quays).Concat(plan.Bridges).Any(t => Overlap(t, 1, 1, earlier.Origin, w, h));
    }

    private static bool Overlap(TilePos a, int aw, int ah, TilePos b, int bw, int bh) =>
        a.X < b.X + bw && b.X < a.X + aw && a.Y < b.Y + bh && b.Y < a.Y + ah;
}

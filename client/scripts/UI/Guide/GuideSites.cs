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
/// free of Godot, so the tests can use it. Results are not cached here, <see cref="GuidePlan"/> keeps them.</summary>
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
    /// <param name="defId">Building.</param>
    /// <param name="s">Settlement.</param>
    /// <param name="count">Houses still needed, 0 for as many as fit in a group.</param>
    public IReadOnlyList<SitePlan> Suggest(string defId, SettlementState s, int count = 0)
    {
        var group = count > 0 ? Math.Min(count, HouseCount) : HouseCount;
        if (Content.FindBuilding(defId) is not { } def || !def.Placeable || !Affordable(def, s, 1)) return [];
        if (!def.IsResidence) return Best(def, s, []) is { } one ? [one] : [];
        var chosen = new List<SitePlan>();
        while (chosen.Count < group && Affordable(def, s, chosen.Count + 1) && Best(def, s, chosen) is { } next)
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

    private readonly Dictionary<int, (int Layout, int Settlements, SitePlan? Site)> _founding = [];

    /// <summary>Best place for a Trading Post on the island in question, wherever the ship is right now.</summary>
    public SitePlan? Founding(ShipState ship)
    {
        if (ColonyIsland is null && Sim.State.Settlements.Values.Any(s => s.OwnerId == _player)) return null;
        return Founding(ship, ColonyIsland ?? HomeIsland());
    }

    /// <summary>True if a new settlement fits on the island.</summary>
    public bool HasRoom(string islandId) => Sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == _player) is { } ship && Founding(ship, islandId) is not null;

    private SitePlan? Founding(ShipState ship, string? islandId)
    {
        var island = IslandIndex(islandId);
        if (island < 0) return null;
        var layout = Sim.Grid.LayoutVersion;
        var settlements = Sim.State.Settlements.Count;
        // The ship moves on, the site stays as long as it is free. A full island is only looked at again when a settlement came or went.
        if (_founding.TryGetValue(island, out var known)
            && (known.Layout == layout || (known.Site is { } old ? StillFree(ship, old) : known.Settlements == settlements)))
        {
            _founding[island] = known with { Layout = layout };
            return known.Site;
        }
        var fishing = FishingSpots(island);
        var reach = Content.SettlementCoreBuilding.TerritoryRadius - 4;
        // A town without food goes nowhere, so a coast with enough fish comes before open land.
        double Fish(TilePos at) => FishBonus * Math.Min(WantedFishers, fishing.Count(f => f.DistanceSquared(at) <= reach * reach));
        var best = FoundingSites.Best(Sim, _player, island, ship, nearShip: false, _scratch, fishing.Count == 0 ? null : Fish);
        var site = best is { } b ? new SitePlan { BuildingId = Content.SettlementCoreBuilding.Id, Origin = b.Origin, Rotation = b.Rotation } : null;
        _founding[island] = (layout, settlements, site);
        return site;
    }

    /// <summary>Good places for fishermen a town should have around its Trading Post, and what one is worth in open tiles.</summary>
    private const int WantedFishers = 4, FishBonus = 60;

    private const string FishGood = "food";

    /// <summary>Tiles of an island where a fisherman finds enough fish and gets a road without a quay.</summary>
    private List<TilePos> FishingSpots(int island)
    {
        var def = Content.Buildings.FirstOrDefault(b => b is { RequiresCoast: true, NaturalResource: not null, FactionOnly: null, Recipe: { } r } && r.Outputs.Any(o => o.Resource == FishGood));
        if (def is null || Content.FindNaturalResource(def.NaturalResource!.Resource) is not { } fish) return [];
        var spots = new List<TilePos>();
        foreach (var i in Sim.Map.IslandTileIndices(island))
        {
            var t = Sim.Map.PosOf(i);
            if (Sim.Map.IsBuildable(t) && Sim.Map.IsCoastal(t) && Sim.Grid.IsFree(i) && Sim.State.TerritorySettlement[i] == 0
                && PlacementCheck.HasLandAccess(Sim, _player, t, 1, 1)
                && Sim.Grid.CountUsableResource(fish, t, 1, 1, def.NaturalResource.Radius) >= def.NaturalResource.MinTiles) spots.Add(t);
        }
        return spots;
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
        .Where(b => b.SettlementId == s.Id && !b.IsRuin && !b.IsRoadConnected && NeedsRoad(b))
        .OrderBy(b => b.Id);

    /// <summary>True for buildings that do not work without a road. A farm whose product no workshop fetches needs one too, or its goods
    /// never reach the store.</summary>
    public bool NeedsRoad(BuildingState b)
    {
        var def = Content.GetBuilding(b.DefId);
        if (def.RequiresRoad || def.Mining is not null) return true;
        if (def.Recipe is not { Outputs.Count: > 0 }) return false;
        if (Delivers(def)) return true;
        var shops = Sim.State.Buildings.Values.Where(o => o.SettlementId == b.SettlementId && !o.IsRuin && Fetches(Content.GetBuilding(o.DefId), def)).ToList();
        return shops.Count > 0 && !shops.Exists(o => CarrierRules.Reaches(Sim, Content.GetBuilding(o.DefId), o.Origin, o.Rotation, b));
    }

    /// <summary>True if the workshop can get its input: its carrier walks to a producer, or to a warehouse that a producer reaches by road.</summary>
    public bool IsFed(BuildingState shop)
    {
        var def = Content.GetBuilding(shop.DefId);
        if (def.FetchRadius <= 0 || def.Recipe is not { Inputs.Count: > 0 } recipe) return true;
        var own = Sim.State.Buildings.Values.Where(b => b.SettlementId == shop.SettlementId && !b.IsRuin).ToList();
        bool Reaches(BuildingState b) => CarrierRules.Reaches(Sim, def, shop.Origin, shop.Rotation, b);
        var producers = own.Where(b => Gives(b, recipe.Inputs)).ToList();
        return producers.Exists(Reaches) || producers.Exists(b => b.IsRoadConnected) && own.Exists(b => Content.GetBuilding(b.DefId).IsWarehouse && Reaches(b));
    }

    /// <summary>True for a producer whose goods no workshop fetches, so they have to reach the store by road.</summary>
    private bool Delivers(BuildingDefinition def) => def.Recipe is { Outputs.Count: > 0 } && !Content.Buildings.Any(o => Fetches(o, def));

    private static bool Fetches(BuildingDefinition shop, BuildingDefinition producer) => shop.FetchRadius > 0 && shop.Recipe is { } r && producer.Recipe is { } p
        && r.Inputs.Any(i => p.Outputs.Any(o => o.Resource == i.Resource));

    private bool InReach(BuildingState producer, TilePos shop, int w, int h, int radius)
    {
        var (pw, ph) = Size(Content.GetBuilding(producer.DefId), producer.Rotation);
        return Math.Max(producer.Origin.X - (shop.X + w - 1), shop.X - (producer.Origin.X + pw - 1)) <= radius
            && Math.Max(producer.Origin.Y - (shop.Y + h - 1), shop.Y - (producer.Origin.Y + ph - 1)) <= radius;
    }

    /// <summary>What a road costs.</summary>
    public CostDefinition Cost(GuideRoad road)
    {
        var parts = new[] { (Cost: Content.Balance.RoadCost, Count: road.Roads.Count), (Cost: Content.Balance.QuayCost, Count: road.Quays.Count), (Cost: Content.Balance.BridgeCost, Count: road.Bridges.Count) };
        return new CostDefinition
        {
            Coins = parts.Sum(p => p.Cost.Coins * p.Count),
            Goods = parts.Where(p => p.Count > 0).SelectMany(p => p.Cost.Goods.Select(g => (g.Resource, Amount: g.Amount * p.Count))).GroupBy(g => g.Resource)
                .Select(g => new ResourceAmount { Resource = g.Key, Amount = g.Sum(x => x.Amount) }).ToList(),
        };
    }

    private readonly Dictionary<(string Def, int Settlement, bool Tight), bool> _room = [];
    private readonly Dictionary<int, (int Layout, int Print, long Tick)> _surroundings = [];

    /// <summary>Tiles around a settlement whose buildings can matter for a site in it, such as a fisherman of a neighbour.</summary>
    private const int SurroundingTiles = 24;

    /// <summary>A search is repeated after this many ticks at the latest: few sites also depend on coins for quays and bridges.</summary>
    private const long RoomTicks = 30 * 20;

    /// <summary>Forgets what fits into a settlement once something changed in or around it. Others build all the time somewhere on the
    /// map, and looking for a site that does not exist takes long.</summary>
    private void CheckSurroundings(SettlementState s)
    {
        var layout = Sim.Grid.LayoutVersion;
        var tick = Sim.CurrentTick;
        var known = _surroundings.TryGetValue(s.Id, out var old);
        var due = !known || tick - old.Tick >= RoomTicks || tick < old.Tick;
        if (!due && old.Layout == layout) return;
        var print = Surroundings(s);
        if (due || print != old.Print)
        {
            foreach (var key in _room.Keys.Where(k => k.Settlement == s.Id).ToList()) _room.Remove(key);
            old.Tick = tick;
        }
        _surroundings[s.Id] = (layout, print, old.Tick);
    }

    /// <summary>Fingerprint of everything a site search reads: land, buildings, roads and plants.</summary>
    private int Surroundings(SettlementState s)
    {
        var bounds = Planner.TerritoryBounds(s);
        bool Close(TilePos t) => t.X >= bounds.MinX - SurroundingTiles && t.X <= bounds.MaxX + SurroundingTiles
            && t.Y >= bounds.MinY - SurroundingTiles && t.Y <= bounds.MaxY + SurroundingTiles;
        // Sums, so the order of the entries does not matter.
        var sum = HashCode.Combine(bounds, Sim.Grid.TerritoryTileCount(s.Id), s.OwnerId);
        unchecked
        {
            foreach (var b in Sim.State.Buildings.Values)
                if (b.OwnerId == _player || Close(b.Origin))
                    sum += HashCode.Combine(HashCode.Combine(b.Id, b.DefId, b.OwnerId, b.SettlementId), b.Construction, b.IsRuin, b.GateClosed, b.Enabled, b.IsRoadConnected);
            foreach (var road in Sim.State.Roads.Values)
                if (Close(road.Tile)) sum += HashCode.Combine(1, road.Tile, road.OwnerId, road.Kind);
            foreach (var plant in Sim.State.Vegetation.Values)
                if (Close(plant.Tile)) sum += HashCode.Combine(2, plant.Tile, plant.Kind, plant.Crop);
            foreach (var i in Sim.State.ClearedForestTiles)
                if (Close(Sim.Map.PosOf(i))) sum += HashCode.Combine(3, i);
        }
        return sum;
    }

    /// <summary>True if a building fits somewhere in the settlement, whether the player can pay it right now or not.</summary>
    /// <param name="defId">Building.</param>
    /// <param name="s">Settlement.</param>
    /// <param name="tight">Also count the gaps between the blocks, the last resort of the suggestions.</param>
    public bool HasSite(string defId, SettlementState s, bool tight = false)
    {
        CheckSurroundings(s);
        if (_room.TryGetValue((defId, s.Id, tight), out var known)) return known;
        return _room[(defId, s.Id, tight)] = Content.FindBuilding(defId) is { } def
            && (def.QuarryRange <= 0 || Planner.HasFreeQuarry(_player, s)) && Groups(def, s).SelectMany(g => g.Requests).Where(r => tight || !r.AnyOffset).Any(r => Planner.FindSite(_player, s, r) is { Reason:
            CommandRejectReason.None or CommandRejectReason.InsufficientFunds or CommandRejectReason.InsufficientResources or CommandRejectReason.NotUnlocked });
    }

    /// <summary>True if a road could still connect a building placed there.</summary>
    public bool CanReach(SettlementState s, BuildingDefinition def, TilePos origin, int rotation) =>
        !def.RequiresRoad && def.Mining is null || Planner.CanReach(_player, s, def, origin, rotation);

    private SitePlan? Best(BuildingDefinition def, SettlementState s, List<SitePlan> chosen)
    {
        var reserved = def.ServiceId is not null && !def.IsWarehouse ? [] : Reserved(s);
        var protectedLand = Protected(s, def);
        foreach (var land in protectedLand) land.Spent = chosen.Sum(c => land.Loss(c, Size(def, c.Rotation)));
        var ways = Ways(s);
        foreach (var group in Groups(def, s))
        // The land kept for others is given up before no site is suggested at all.
        for (var strict = 1; strict >= 0; strict--)
        {
            if (strict == 0 && reserved.Count == 0 && protectedLand.Count == 0) break;
            var keep = strict == 1;
            foreach (var request in group.Requests)
            {
                if (keep && def.NaturalResource is not null && request.MinResourceShare <= 0) continue;
                var inner = request.Blocked;
                var refused = new HashSet<TilePos>();
                bool Blocked(TilePos o, int w, int h) =>
                    refused.Contains(o) || ways.Exists(t => Overlap(t, 1, 1, o, w, h)) || inner is not null && inner(o, w, h) || chosen.Exists(c => Taken(c, o, w, h))
                    || keep && (reserved.Exists(r => Overlap(r, SettlementPlanner.Pitch - 1, SettlementPlanner.Pitch - 1, o, w, h)) || protectedLand.Exists(p => p.Harmed(o, w, h)));
                while (refused.Count < MaxRefused && Planner.FindSite(_player, s, request with { Blocked = Blocked }) is { IsValid: true } plan)
                {
                    // The road counts too, and a workshop next to its producers must reach them on foot.
                    if ((group.Producers is not { } from || from.Count(p => CarrierRules.Reaches(Sim, def, plan.Origin, plan.Rotation, p)) >= group.Reached)
                        && !chosen.Exists(c => Crosses(plan, c)) && !(keep && protectedLand.Exists(p => p.Harmed(plan, Size(def, plan.Rotation))))) return plan;
                    refused.Add(plan.Origin);
                }
            }
        }
        return null;
    }

    /// <summary>Tiles the masons walk on and the mouths of the quarries. A building there would stop the workshop.</summary>
    private List<TilePos> Ways(SettlementState s)
    {
        var result = new List<TilePos>();
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.IsRuin) continue;
            var def = Content.GetBuilding(b.DefId);
            if (def.QuarryRange > 0 && QuarryRules.Way(Sim, b) is { } way) result.AddRange(way);
            if (def.QuarrySlots > 0) result.Add(MiningRules.Entrance(b.Origin, def, b.Rotation));
        }
        return result;
    }

    private sealed record Group(List<SiteRequest> Requests, List<BuildingState>? Producers = null, int Reached = 0);

    /// <summary>The requests in groups. The next group only counts when the one before finds nothing, also not on land kept for others:
    /// workshops next to their producers, roads without a quay, roads with one, gaps between the blocks.</summary>
    private IEnumerable<Group> Groups(BuildingDefinition def, SettlementState s)
    {
        var road = Delivers(def);
        var all = Requests(def, s).Select(r => r with { Dry = true, WithRoad = road }).ToList();
        if (def.FetchRadius > 0 && def.Recipe is { Inputs.Count: > 0 } recipe
            && Sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && !b.IsRuin && Gives(b, recipe.Inputs)).ToList() is { Count: > 0 } producers)
        {
            // Producers without a workshop first, and as many of them as possible.
            var shops = Sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && !b.IsRuin && b.DefId == def.Id).ToList();
            var idle = producers.Where(p => !shops.Exists(o => CarrierRules.Reaches(Sim, def, o.Origin, o.Rotation, p))).ToList();
            Group Near(List<BuildingState> of, int count) =>
                new(all.Select(r => r with { Blocked = (o, w, h) => of.Count(p => InReach(p, o, w, h, def.FetchRadius)) < count }).ToList(), of, count);
            if (idle.Count > 1) yield return Near(idle, 2);
            if (idle.Count > 0) yield return Near(idle, 1);
            yield return Near(producers, 1);
        }
        yield return new Group(all);
        yield return new Group(all.Select(r => r with { Dry = false }).ToList());
        yield return new Group(all.Select(r => r with { Dry = false, AnyOffset = true }).ToList());
    }

    /// <summary>True if a mason fits next to a quarry placed there: free land with a road, close to one of the mouths.</summary>
    private bool HasMasonSite(BuildingDefinition quarry, SettlementState s, TilePos origin, int w, int h)
    {
        if (Content.Buildings.FirstOrDefault(b => b is { QuarryRange: > 0, FactionOnly: null }) is not { } mason) return true;
        var (mw, mh) = (mason.Footprint.Width, mason.Footprint.Height);
        bool Free(TilePos t) => Sim.Map.InBounds(t) && Sim.Grid.TerritoryAt(t) == s.Id && Sim.Grid.IsWalkableGround(t) && Sim.Grid.BuildingAt(t) == 0;
        bool Fits(TilePos o)
        {
            for (var y = 0; y < mh; y++)
            for (var x = 0; x < mw; x++)
            {
                var t = o.Offset(x, y);
                if (!Free(t) || !Sim.Grid.IsFree(Sim.Map.Index(t)) || !Sim.Map.IsBuildable(t) || Sim.Map.GetTerrain(Sim.Map.Index(t)) == TerrainType.Beach || Overlap(t, 1, 1, origin, w, h)) return false;
            }
            return true;
        }
        for (var rotation = 0; rotation < 4; rotation++)
        {
            if (Size(quarry, rotation) != (w, h)) continue;
            var mouth = MiningRules.Entrance(origin, quarry, rotation);
            if (!Free(mouth)) continue;
            // Two steps shorter than the longest way, because the mason still walks around the corner.
            var steps = new Dictionary<TilePos, int> { [mouth] = 0 };
            var queue = new Queue<TilePos>([mouth]);
            var tried = 0;
            while (queue.TryDequeue(out var at))
            {
                if (steps[at] > 1 && Fits(at) && tried++ < 6 && Planner.CanReach(_player, s, mason, at, 0)) return true;
                if (steps[at] >= mason.QuarryRange - 2) continue;
                foreach (var d in TilePos.Orthogonal)
                    if (at.Offset(d.X, d.Y) is var next && Free(next) && !Overlap(next, 1, 1, origin, w, h) && steps.TryAdd(next, steps[at] + 1)) queue.Enqueue(next);
            }
        }
        return false;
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
        if (def.QuarrySlots > 0)
        {
            yield return new SiteRequest(def.Id, Blocked: (o, w, h) => !HasMasonSite(def, s, o, w, h));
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

    /// <summary>The player can pay for one of these right now.</summary>
    public bool CanPay(string defId, SettlementState s) => Content.FindBuilding(defId) is { } def && Affordable(def, s, 1);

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

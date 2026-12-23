using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Scenarios;

/// <summary>DD-094: dev scenario 14 "lategame", the performance reference. 10 players late in a match with every
/// settleable island built on. Always built from the current content, so it does not age like a save.</summary>
public static partial class ScenarioCatalog
{
    /// <summary>Raise whenever the layout below changes on purpose: benchmark results of different versions are not
    /// comparable (the client writes it into the result file).</summary>
    public const int LateGameVersion = 1;
    public const int LateGamePlayers = 10;
    public const int LateGameStandardBuildings = 3000;
    /// <summary>GDD §28.12 upper bound.</summary>
    public const int LateGameMaximumBuildings = 8000;
    /// <summary>Fixed map seed, so every PC measures the same map whatever <see cref="ScenarioOptions.Seed"/> is.</summary>
    private const int LateGameMapSeed = 7;
    private const int LateGameWarmupSeconds = 30;
    private const string Castle = "castle";
    private const string Wall = "wall";
    private const string Monument = "monument";

    /// <summary>One building request of a town or colony: how many, and beside which earlier building of the settlement
    /// (null = around the Trading Post).</summary>
    private readonly record struct Wanted(string Id, int Count, string? Near = null);

    private static readonly string[] LateServices =
        [Tavern, School, AiContentIds.Chapel, FireStation, Doctor, Church, PublicBath, College, Theatre];

    /// <summary>Production of a capital. Everything is optional: an island without rock or room skips that chain.</summary>
    private static readonly Wanted[] CapitalChains =
    [
        new(AiContentIds.Fisherman, 5), new(AiContentIds.Forester, 4), new(HuntingLodge, 2),
        new(AiContentIds.Quarry, 1), new(AiContentIds.Stonemason, 2, AiContentIds.Quarry),
        new(GrainFarm, 3), new(Windmill, 1, GrainFarm), new(Bakery, 1, Windmill),
        new(CattleFarm, 3), new(Butcher, 1, CattleFarm),
        new(AiContentIds.SheepFarm, 4), new(AiContentIds.Weaver, 2, AiContentIds.SheepFarm), new(Tailor, 1, AiContentIds.Weaver),
        new("small_shipyard", 1), new(LargeShipyard, 1), new(HarbourOffice, 1), new(MilitaryTower, 2), new(AiContentIds.Storage, 4),
    ];

    /// <summary>Production every colony gets, before the plantations its fertilities allow.</summary>
    private static readonly Wanted[] ColonyChains =
    [
        new(AiContentIds.Fisherman, 3), new(AiContentIds.Forester, 3), new(CattleFarm, 2), new(Butcher, 1, CattleFarm),
        new(AiContentIds.SheepFarm, 2), new(AiContentIds.Weaver, 1, AiContentIds.SheepFarm), new(AiContentIds.Storage, 1),
        new(MilitaryTower, 1),
    ];

    /// <summary>Plantation and its workshop per fertility.</summary>
    private static readonly (string Fertility, Wanted[] Chain)[] FertilityChains =
    [
        ("grain", [new(GrainFarm, 3), new(Windmill, 1, GrainFarm), new(Bakery, 1, Windmill)]),
        (AiContentIds.SugarFertility, [new(AiContentIds.Plantation, 2), new(AiContentIds.Distillery, 1, AiContentIds.Plantation)]),
        ("tobacco", [new(TobaccoPlantation, 2), new(TobaccoWorkshop, 1, TobaccoPlantation)]),
        ("grapes", [new(Vineyard, 2)]),
        ("spices", [new(SpicePlantation, 2)]),
        ("cotton", [new(CottonPlantation, 2), new(AiContentIds.Weaver, 1, CottonPlantation)]),
        ("cocoa", [new(CocoaPlantation, 2)]),
    ];

    private static readonly (string Good, int Amount)[] LateStock =
    [
        ("wood", 100), ("tools", 100), ("bricks", 100), ("iron", 40), ("food", 100), ("cloth", 100), ("alcohol", 100),
        ("tobacco_products", 100), ("spices", 100), ("cocoa", 100), ("clothes", 100), ("jewelry", 100), ("swords", 40), ("muskets", 40), ("cannons", 20),
    ];

    private static readonly (string Unit, int Count)[] LateTroops = [("infantry", 14), ("cavalry", 6), ("musketeer", 8), ("cannoneer", 2)];
    private static readonly string[] LateWarships = ["small_warship", "small_warship", "large_warship", "troop_transport"];

    /// <summary>10 players (player 1 the local human, 9 Medium AIs that adopt their towns and go on playing) on a
    /// generated archipelago. Every player builds a capital with all tiers, services, chains, harbour, castle and walls
    /// on its start island. The other settleable islands go to the player with the fewest colonies whose capital is
    /// nearest: a small town plus the chains the island's fertilities and mountains allow, with trade routes home. Then
    /// warships, troops, one war with a land battle, a few fires and construction sites, and a short warm-up.
    /// <see cref="ScenarioOptions.LateGameBuildings"/> sets the size: houses fill up what the chains leave.</summary>
    private static GameSimulation LateGame(ContentDatabase content, ScenarioOptions o)
    {
        var target = Math.Clamp(o.LateGameBuildings, 500, LateGameMaximumBuildings);
        var large = target > LateGameStandardBuildings;
        var config = DevConfig(o, "lategame", "rich", aiCount: LateGamePlayers - 1);
        config.Seed = LateGameMapSeed;
        config.DisastersEnabled = true;
        config.MapId = ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, LateGamePlayers, LateGameMapSeed,
            Min: large ? IslandSizeClass.Medium : IslandSizeClass.Tiny, Max: large ? IslandSizeClass.Huge : IslandSizeClass.Large));
        var sim = MatchFactory.Create(content, config);
        var b = new ScenarioBuilder(sim);

        var capitals = new SortedDictionary<int, SettlementState>();
        var homes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var player in sim.State.Players.Values.OrderBy(p => p.Id).ToList())
        {
            if (sim.Map.Definition.StartPositions.FirstOrDefault(p => p.Index == player.StartPositionIndex) is not { } start) continue;
            var island = sim.Map.GetIsland(start.HomeIslandId)!;
            if (FoundOn(b, player.Id, b.FirstShip(player.Id), island) is not { } home) continue;
            homes.Add(island.Id);
            capitals[player.Id] = home;
        }
        var colonyIslands = sim.Map.Islands.Where(i => i.Settleable && !homes.Contains(i.Id)).OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
        var perCapital = target * (large ? 45 : 50) / 100 / Math.Max(1, capitals.Count);
        foreach (var (pid, home) in capitals) LateCapital(b, pid, home, perCapital);

        var colonies = capitals.Keys.ToDictionary(id => id, _ => new List<SettlementState>());
        for (var k = 0; k < colonyIslands.Count; k++)
        {
            var island = colonyIslands[k];
            foreach (var pid in capitals.Keys.OrderBy(id => colonies[id].Count).ThenBy(id => TileDistance(sim.Map.GetIsland(capitals[id].IslandId)!.Anchor, island.Anchor)).ThenBy(id => id).ToList())
            {
                var shore = NearestWater(sim, island.Anchor);
                b.Run(pid, new DevSpawnShipCommand(LargeShip, shore.X + 0.5, shore.Y + 0.5));
                var ship = sim.State.Ships.Values.Last();
                if (FoundOn(b, pid, ship, island) is not { } colony) continue;
                colonies[pid].Add(colony);
                var left = target - sim.State.Buildings.Count;
                LateColony(b, pid, colony, sim.State.Buildings.Count + Math.Max(0, left) / (colonyIslands.Count - k) - 1);
                LateRoute(b, pid, capitals[pid], colony, ship);
                break;
            }
            sim.DrainEvents();
        }

        foreach (var (pid, home) in capitals)
        {
            LateFleet(b, pid, home);
            LateGarrison(b, pid, home, pid, LateTroops);
            if (!sim.State.AiStates.ContainsKey(pid)) continue;
            b.AdoptAiSettlements(pid, home, colonies[pid].FirstOrDefault());
            var ai = sim.State.AiStates[pid];
            ai.ProductionSettlementIds = [.. colonies[pid].Select(c => c.Id)];
            ai.TradeRouteIds = [.. sim.State.TradeRoutes.Values.Where(r => r.OwnerId == pid).Select(r => r.Id)];
            ai.TradeRouteId = ai.TradeRouteIds.FirstOrDefault();
        }
        LateSites(b, capitals);
        foreach (var s in sim.State.Settlements.Values.ToList()) LateGoods(b, s);
        foreach (var pid in capitals.Keys) b.EnsureCoins(pid, 60000);
        sim.RunTicks(SimTime.SecondsToTicks(LateGameWarmupSeconds));
        LateFires(b, capitals);
        LateWar(b, capitals);
        return sim;
    }

    private static double TileDistance(TilePos a, TilePos b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Founds on <paramref name="island"/> with the ship, trying the shores west, north, east and south of its
    /// anchor. Null if no site is free.</summary>
    private static SettlementState? FoundOn(ScenarioBuilder b, int pid, ShipState ship, IslandDefinition island)
    {
        foreach (var (dx, dy) in new[] { (-1, 0), (0, -1), (1, 0), (0, 1) })
        {
            var shore = NearestWater(b.Sim, island.Anchor, dx, dy);
            b.TeleportShip(ship, shore.X + 0.5, shore.Y + 0.5);
            if (b.TryFoundNearShip(pid, ship, island.Id) is not { } s) continue;
            b.SetTradingPostTier(s, b.Sim.Content.Balance.TradingPostTiers.Count);
            return s;
        }
        return null;
    }

    /// <summary>Capital: a core of aristocrat houses first (their residents unlock every building), services in two
    /// rings, all chains, castle with walls, then houses in falling tiers outwards.</summary>
    private static void LateCapital(ScenarioBuilder b, int pid, SettlementState home, int target)
    {
        var sim = b.Sim;
        var end = sim.State.Buildings.Count + target;
        LateMarkets(b, pid, home, 3);
        var market = Own(sim, home, AiContentIds.Marketplace).FirstOrDefault() ?? sim.State.Buildings[home.TradingPostBuildingId];
        var centre = market.Origin.Offset(2, 1);
        TownRoads(b, home, centre, 13);
        var core = TownHouses(b, home, centre, 42);
        foreach (var house in core) UpgradeTo(b, pid, home, house, "aristocrats");
        b.FillResidences(home);
        foreach (var id in LateServices) LatePlace(b, pid, home, new Wanted(id, 1), centre);
        LatePlace(b, pid, home, new Wanted("palace", 1), centre);
        if (pid == 1) sim.State.Players[pid].MonumentUnlocked = true;
        LatePlace(b, pid, home, new Wanted(Monument, 1), centre);
        LateMines(b, pid, home);
        foreach (var w in CapitalChains) LatePlace(b, pid, home, w);
        LateCastle(b, pid, home);
        LateMarkets(b, pid, home, 3);
        LatePlant(b, pid, home);

        // The town grows outwards from the first market, later quarters around the other markets.
        foreach (var m in Own(sim, home, AiContentIds.Marketplace).OrderBy(m => TileDistance(m.Origin, market.Origin)).ThenBy(m => m.Id).ToList())
        {
            var left = end - sim.State.Buildings.Count;
            if (left <= 0) break;
            var focus = m.Origin.Offset(2, 1);
            TownRoads(b, home, focus, 14);
            var houses = TownHouses(b, home, focus, left);
            foreach (var house in houses)
            {
                var d = TileDistance(house.Origin, centre);
                UpgradeTo(b, pid, home, house, d < 16 ? "merchants" : d < 26 ? "citizens" : "settlers");
            }
            if (houses.Count < 12) continue;
            foreach (var id in LateServices.Take(6)) LatePlace(b, pid, home, new Wanted(id, 1), focus);
        }
        LateRoadsPaved(b, pid, home, centre);
        b.FillResidences(home);
    }

    /// <summary>Colony: Trading Post and markets, the chains its fertilities and mountains allow, then a small town of
    /// pioneers and settlers up to <paramref name="end"/> buildings in the whole match.</summary>
    private static void LateColony(ScenarioBuilder b, int pid, SettlementState s, int end)
    {
        var sim = b.Sim;
        LateMarkets(b, pid, s, 2);
        LateGoods(b, s);
        var island = sim.Map.GetIsland(s.IslandId)!;
        LateMines(b, pid, s);
        foreach (var (fertility, chain) in FertilityChains)
            if (island.Fertilities.Contains(fertility))
                foreach (var w in chain) LatePlace(b, pid, s, w);
        foreach (var w in ColonyChains) LatePlace(b, pid, s, w);
        LatePlant(b, pid, s);
        foreach (var m in Own(sim, s, AiContentIds.Marketplace))
        {
            var left = end - sim.State.Buildings.Count;
            if (left <= 0) break;
            var focus = m.Origin.Offset(2, 1);
            TownRoads(b, s, focus, 12);
            var houses = TownHouses(b, s, focus, left);
            foreach (var house in houses)
                if (TileDistance(house.Origin, focus) < 9) UpgradeTo(b, pid, s, house, "settlers");
            if (houses.Count >= 8)
                foreach (var id in LateServices.Take(3)) LatePlace(b, pid, s, new Wanted(id, 1), focus);
        }
        b.FillResidences(s);
    }

    private static List<BuildingState> Own(GameSimulation sim, SettlementState s, string defId) =>
        sim.State.Buildings.Values.Where(x => x.SettlementId == s.Id && x.DefId == defId).OrderBy(x => x.Id).ToList();

    private static void LateMarkets(ScenarioBuilder b, int pid, SettlementState s, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var request = i == 0 && Own(b.Sim, s, AiContentIds.Marketplace).Count == 0
                ? new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 11)
                : new SiteRequest(AiContentIds.Marketplace, SiteFocus.Expand);
            if (b.Place(pid, s, request, required: false) is null) return;
            b.CompleteConstruction();
        }
    }

    /// <summary>Places what the island has room for, beside <paramref name="focus"/>, beside the building named in the
    /// request or around the Trading Post.</summary>
    private static void LatePlace(ScenarioBuilder b, int pid, SettlementState s, Wanted w, TilePos? focus = null)
    {
        var def = b.Sim.Content.GetBuilding(w.Id);
        for (var i = 0; i < w.Count; i++)
        {
            if (!ConstructionRules.IsUnlocked(b.Sim, pid, def)) return;
            var near = focus ?? (w.Near is null ? null : Own(b.Sim, s, w.Near).Select(x => (TilePos?)x.Origin).LastOrDefault());
            if (w.Near is not null && near is null) return;
            var request = near is { } at ? new SiteRequest(w.Id, SiteFocus.Tile, at) : new SiteRequest(w.Id);
            if (b.Place(pid, s, request, required: false) is null) return;
            b.CompleteConstruction();
        }
    }

    /// <summary>Claims the first iron and gold mountain with a marketplace and builds mine, smelter and smiths.</summary>
    private static void LateMines(ScenarioBuilder b, int pid, SettlementState s)
    {
        var map = b.Sim.Map;
        foreach (var (deposits, mineId, followers) in new[]
                 {
                     (map.IronDeposits(s.IslandId), IronMine, new[] { IronSmelter, ToolSmith, Swordsmith, CannonFoundry, Gunsmith }),
                     (map.GoldDeposits(s.IslandId), GoldMine, new[] { Goldsmith }),
                 })
        {
            if (deposits.Count == 0) continue;
            var deposit = deposits[0];
            if (b.Sim.State.TerritorySettlement[map.Index(deposit)] != s.Id)
            {
                b.PlaceNear(pid, s, AiContentIds.Marketplace, deposit, required: false);
                b.CompleteConstruction();
            }
            LatePlace(b, pid, s, new Wanted(mineId, 1), deposit);
            if (Own(b.Sim, s, mineId).FirstOrDefault() is not { } mine) continue;
            var mouth = MiningRules.Entrance(mine.Origin, b.Sim.Content.GetBuilding(mine.DefId), mine.Rotation);
            foreach (var id in followers) LatePlace(b, pid, s, new Wanted(id, 1), mouth);
        }
    }

    /// <summary>Ripe fields and grown trees around every harvest building.</summary>
    private static void LatePlant(ScenarioBuilder b, int pid, SettlementState s)
    {
        foreach (var x in b.Sim.State.Buildings.Values.Where(x => x.SettlementId == s.Id).ToList())
            if (b.Sim.Content.GetBuilding(x.DefId).Harvest is not null) b.PlantAround(pid, s, x);
    }

    /// <summary>The planner's street grid within <paramref name="radius"/> tiles of <paramref name="centre"/>.</summary>
    private static void TownRoads(ScenarioBuilder b, SettlementState s, TilePos centre, int radius) =>
        PlaceRoads(b, s, b.Planner.GridRoadTiles(s).Where(t => TileDistance(t, centre) <= radius).ToList());

    /// <summary>Up to <paramref name="count"/> pioneer houses in the street blocks within reach of the market at
    /// <paramref name="centre"/>, nearest first.</summary>
    private static List<BuildingState> TownHouses(ScenarioBuilder b, SettlementState s, TilePos centre, int count)
    {
        var sim = b.Sim;
        var slots = b.Planner.BlockSlots(s, 2, 2)
            .Where(t => TileDistance(t, centre) <= 13 && sim.Grid.IsFootprintConnected(t, 2, 2, 0, s.OwnerId))
            .OrderBy(t => TileDistance(t, centre)).ThenBy(t => t.Y).ThenBy(t => t.X).Take(Math.Max(0, count)).ToList();
        var last = sim.State.Buildings.Count == 0 ? 0 : sim.State.Buildings.Keys.Max();
        PlaceBatch(b, s, AiContentIds.PioneerResidence, slots);
        b.CompleteConstruction();
        return sim.State.Buildings.Values.Where(x => x.Id > last).OrderBy(x => x.Id).ToList();
    }

    /// <summary>Castle with a wall ring three tiles out; roads and blocked tiles stay open.</summary>
    private static void LateCastle(ScenarioBuilder b, int pid, SettlementState s)
    {
        LatePlace(b, pid, s, new Wanted("fortress", 1));
        LatePlace(b, pid, s, new Wanted(Castle, 1));
        if (Own(b.Sim, s, Castle).FirstOrDefault() is not { } castle) return;
        var walls = new List<TilePos>();
        const int gap = 3;
        var size = b.Sim.Content.GetBuilding(Castle).Footprint.Width;
        b.EnsureGood(pid, s, "bricks", 100);
        for (var y = -gap; y < size + gap; y++)
        for (var x = -gap; x < size + gap; x++)
        {
            if (x != -gap && y != -gap && x != size + gap - 1 && y != size + gap - 1) continue;
            var tile = castle.Origin.Offset(x, y);
            if (b.Sim.Map.InBounds(tile) && b.Sim.Validate(pid, new PlaceBuildingCommand(Wall, tile)).Success) walls.Add(tile);
        }
        PlaceBatch(b, s, Wall, walls);
        b.CompleteConstruction();
    }

    /// <summary>Plaza around the first market, paving on the next streets.</summary>
    private static void LateRoadsPaved(ScenarioBuilder b, int pid, SettlementState s, TilePos centre)
    {
        var sim = b.Sim;
        var ordered = new List<TilePos>();
        for (var y = centre.Y - 14; y <= centre.Y + 14; y++)
        for (var x = centre.X - 14; x <= centre.X + 14; x++)
        {
            var tile = new TilePos(x, y);
            if (!sim.Map.InBounds(tile)) continue;
            var idx = sim.Map.Index(tile);
            if (sim.State.TerritorySettlement[idx] == s.Id && sim.Grid.HasRoad(idx) && sim.Grid.RoadSpeedPercent(idx) == 100
                && sim.Map.GetTerrain(idx) is (TerrainType.Grass or TerrainType.Forest)) ordered.Add(tile);
        }
        ordered = [.. ordered.Where(t => sim.Grid.HasRoad(sim.Map.Index(t))).OrderBy(t => TileDistance(t, centre)).ThenBy(t => t.Y).ThenBy(t => t.X)];
        const int step = 20;
        for (var i = 0; i < Math.Min(ordered.Count, 200); i += step)
        {
            LateGoods(b, s);
            b.EnsureCoins(pid, 5000);
            var cmd = new PlaceRoadCommand(ordered.Skip(i).Take(step).ToList(), i < 2 * step ? RoadKind.Plaza1 : RoadKind.Paved);
            if (sim.Validate(pid, cmd).Success) b.Run(pid, cmd);
        }
    }

    private static void LateGoods(ScenarioBuilder b, SettlementState s)
    {
        foreach (var (good, amount) in LateStock) b.EnsureGood(s.OwnerId, s, good, amount);
    }

    /// <summary>Two ships per colony: food and cloth out, the colony's goods home.</summary>
    private static void LateRoute(ScenarioBuilder b, int pid, SettlementState home, SettlementState colony, ShipState ship)
    {
        var sim = b.Sim;
        var fertilities = sim.Map.GetIsland(colony.IslandId)!.Fertilities;
        var goods = new List<string>();
        if (fertilities.Contains(AiContentIds.SugarFertility) || fertilities.Contains("grapes")) goods.Add("alcohol");
        if (fertilities.Contains("tobacco")) goods.Add("tobacco_products");
        if (fertilities.Contains("spices")) goods.Add("spices");
        if (fertilities.Contains("cocoa")) goods.Add("cocoa");
        if (goods.Count == 0) goods.Add("food");
        LateGoods(b, colony);
        var route = HomeRoute(b, pid, home, colony, [.. goods.Take(3)], ship);
        b.Run(pid, new DevSpawnShipCommand(AiContentIds.Ship, ship.X, ship.Y));
        b.Run(pid, new AssignShipToRouteCommand(route, sim.State.Ships.Values.Last().Id));
    }

    private static void LateFleet(ScenarioBuilder b, int pid, SettlementState home)
    {
        var sim = b.Sim;
        var kontor = sim.State.Buildings[home.TradingPostBuildingId].Origin;
        var at = WaterNavigation.For(sim).NearestNavigable(kontor, 40) ?? kontor;
        foreach (var id in LateWarships)
        {
            var cmd = new DevSpawnShipCommand(id, at.X + 0.5, at.Y + 0.5);
            if (sim.Validate(pid, cmd).Success) b.Run(pid, cmd);
        }
    }

    /// <summary>Troops of <paramref name="owner"/> beside the castle (else the Trading Post) of a settlement.</summary>
    private static List<int> LateGarrison(ScenarioBuilder b, int pid, SettlementState s, int owner, (string Unit, int Count)[] troops, int offset = 0)
    {
        var sim = b.Sim;
        var spot = Own(sim, s, Castle).FirstOrDefault() ?? sim.State.Buildings[s.TradingPostBuildingId];
        var ground = UnitRules.GroundNextTo(sim, spot, sim.Content.GetBuilding(spot.DefId), pid) ?? spot.Origin;
        var before = sim.State.Units.Count == 0 ? 0 : sim.State.Units.Keys.Max();
        foreach (var (unit, count) in troops)
        {
            var cmd = new DevSpawnUnitsCommand(owner, unit, count, ground.X + 0.5 + offset, ground.Y + 0.5 + offset);
            if (sim.Validate(owner, cmd).Success) b.Run(owner, cmd);
        }
        return sim.State.Units.Keys.Where(id => id > before).ToList();
    }

    /// <summary>Players 2 and 3 are at war, with 3's landing force attacking 2's castle. Starts after the warm-up, so the fight
    /// is on when the match opens.</summary>
    private static void LateWar(ScenarioBuilder b, SortedDictionary<int, SettlementState> capitals)
    {
        if (!capitals.TryGetValue(2, out var home) || !capitals.ContainsKey(3)) return;
        var war = new DeclareWarCommand(3);
        if (b.Sim.Validate(2, war).Success) b.Run(2, war);
        var attackers = LateGarrison(b, 2, home, 3, [.. LateTroops, .. LateTroops], offset: 6);
        var target = Own(b.Sim, home, Castle).FirstOrDefault() ?? b.Sim.State.Buildings[home.TradingPostBuildingId];
        var attack = new AttackMoveUnitsCommand(attackers, target.Origin.X + 0.5, target.Origin.Y + 0.5);
        if (attackers.Count > 0 && b.Sim.Validate(3, attack).Success) b.Run(3, attack);
    }

    /// <summary>Three construction sites per capital.</summary>
    private static void LateSites(ScenarioBuilder b, SortedDictionary<int, SettlementState> capitals)
    {
        foreach (var (pid, home) in capitals)
        {
            var market = Own(b.Sim, home, AiContentIds.Marketplace).LastOrDefault();
            foreach (var id in new[] { AiContentIds.Storage, AiContentIds.PioneerResidence, Bakery })
                b.Place(pid, home, market is null ? new SiteRequest(id) : new SiteRequest(id, SiteFocus.Tile, market.Origin), required: false);
        }
    }

    /// <summary>One burning house in every second capital, lit after the warm-up so the fires burn at the start.</summary>
    private static void LateFires(ScenarioBuilder b, SortedDictionary<int, SettlementState> capitals)
    {
        foreach (var (pid, home) in capitals)
            if (pid % 2 == 1 && Residences(b.Sim, home).LastOrDefault(h => h.Construction == ConstructionState.Completed) is { } house)
                FireRules.Ignite(b.Sim, house);
    }
}

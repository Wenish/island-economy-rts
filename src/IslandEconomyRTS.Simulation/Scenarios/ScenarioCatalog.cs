using System.Globalization;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Scenarios;

/// <summary>A development scenario for the menu and the <c>--scenario &lt;id&gt;</c> command line argument
/// (<see cref="Number"/> or <see cref="Id"/> both work).</summary>
public sealed record ScenarioInfo(int Number, string Id, string Name, string Description);

/// <summary>Scenario parameters. Performance values only affect the Performance Sandbox.</summary>
public sealed class ScenarioOptions
{
    public ulong Seed { get; set; } = 1;
    public string PlayerName { get; set; } = "Player";
    /// <summary>Performance Sandbox: total buildings to place (residences included, Trading Posts and Marketplaces not).</summary>
    public int PerfBuildings { get; set; } = 500;
    /// <summary>Performance Sandbox: how many of <see cref="PerfBuildings"/> are residences (-1 = 60 %).</summary>
    public int PerfResidences { get; set; } = -1;
    public int PerfShips { get; set; } = 10;
    public int PerfRoutes { get; set; } = 5;
    /// <summary>Full Skirmish: Settler residents needed to win (null = content default).</summary>
    public int? VictoryTarget { get; set; }
    /// <summary>Save &amp; Resume: game seconds simulated after setup so production, carts and ships are active.</summary>
    public double WarmupSeconds { get; set; } = 60;
}

/// <summary>The 9 development scenarios (scope "Dev tools / scenarios"). All run as dev sessions
/// (<see cref="MatchConfig.DevMode"/>, <see cref="MatchConfig.ScenarioId"/> set); player 1 is the local human.</summary>
public static class ScenarioCatalog
{
    public static IReadOnlyList<ScenarioInfo> All { get; } =
    [
        new(1, "exploration", "Island Exploration", "Fresh start with the starting ship and no settlement: sail around, inspect islands and fertility, found anywhere."),
        new(2, "economy", "Economy Sandbox", "A founded settlement with roads, foresters, fishermen, marketplace, residences, sheep farm, weaver and chapel already producing."),
        new(3, "population", "Population Sandbox", "Large residential settlement with Pioneers and some Settlers, cloth chain and services, to watch needs, growth, decline and upgrades."),
        new(4, "maritime", "Maritime Logistics", "Two settlements (home + sugarcane island), three ships, an active trade route and the neutral trader nearby."),
        new(5, "finance", "Financial Sandbox", "Developed settlement with heavy upkeep and an almost empty treasury: taxes, upkeep, debt and recovery."),
        new(6, "performance", "Performance Sandbox", "Generated island grid filled with many buildings, residences, ships and trade routes (configurable counts)."),
        new(7, "skirmish", "Full Skirmish", "Human vs. Medium AI from the standard start, Economic Skirmish victory (first to the Settler target wins)."),
        new(8, "save_resume", "Save & Resume", "Running economy with active production, carts, consumption, ship cargo and a trade route: save and load mid-action."),
        new(9, "chains", "Production Chains", "Every production chain already running (wood, fish, hunting, cloth, bricks, food, tools, alcohol, wine, tobacco products, spices, cotton, cocoa, clothes, weapons, gold and jewelry) plus tavern, school and citizen houses, for you and for a Medium AI on another island that keeps playing."),
    ];

    /// <summary>By number ("3") or id ("population"), case-insensitive.</summary>
    public static ScenarioInfo? Find(string idOrNumber)
    {
        if (string.IsNullOrWhiteSpace(idOrNumber)) return null;
        var key = idOrNumber.Trim();
        if (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return All.FirstOrDefault(s => s.Number == n);
        return All.FirstOrDefault(s => string.Equals(s.Id, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Builds the scenario. Throws <see cref="ArgumentException"/> for unknown ids.</summary>
    public static GameSimulation Build(ContentDatabase content, string idOrNumber, ScenarioOptions? options = null)
    {
        var info = Find(idOrNumber) ?? throw new ArgumentException($"Unknown scenario '{idOrNumber}'.");
        options ??= new ScenarioOptions();
        var sim = info.Number switch
        {
            1 => Exploration(content, options),
            2 => Economy(content, options),
            3 => Population(content, options),
            4 => Maritime(content, options),
            5 => Finance(content, options),
            6 => Performance(content, options),
            7 => Skirmish(content, options),
            8 => SaveResume(content, options),
            9 => Chains(content, options),
            _ => throw new ArgumentException($"Unknown scenario '{idOrNumber}'."),
        };
        sim.DrainEvents();
        return sim;
    }

    private static MatchConfig DevConfig(ScenarioOptions o, string scenarioId, string startingConditions = "standard", int aiCount = 0)
    {
        var config = MatchConfigs.Singleplayer(o.PlayerName, aiCount: aiCount, seed: o.Seed);
        config.DevMode = true;
        config.ScenarioId = scenarioId;
        config.StartingConditionsId = startingConditions;
        return config;
    }

    private static (GameSimulation Sim, ScenarioBuilder B, SettlementState Home) Founded(ContentDatabase content, ScenarioOptions o, string id)
    {
        var sim = MatchFactory.Create(content, DevConfig(o, id, "rich"));
        var b = new ScenarioBuilder(sim);
        var home = b.FoundNearShip(1, b.FirstShip(1));
        // DD-034: the sandboxes stand for a developed home island, so its Trading Post starts at the highest tier.
        b.SetTradingPostTier(home, content.Balance.TradingPostTiers.Count);
        return (sim, b, home);
    }

    private static GameSimulation Exploration(ContentDatabase content, ScenarioOptions o) =>
        MatchFactory.Create(content, DevConfig(o, "exploration"));

    private static GameSimulation Economy(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home) = Founded(content, o, "economy");
        b.BuildEconomy(1, home);
        return sim;
    }

    private static GameSimulation Population(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home) = Founded(content, o, "population");
        b.BuildEconomy(1, home, residences: 16);
        b.Place(1, home, new SiteRequest(AiContentIds.Fisherman), required: false);
        b.Place(1, home, new SiteRequest(AiContentIds.Weaver), required: false);
        b.Place(1, home, new SiteRequest(AiContentIds.SheepFarm), required: false);
        b.CompleteConstruction();
        b.UpgradeResidences(1, home, 4);
        foreach (var (res, amount) in new[] { ("food", 80), ("cloth", 40), ("wood", 60), ("tools", 30) }) b.EnsureGood(1, home, res, amount);
        return sim;
    }

    /// <summary>Home economy + colony on the sugarcane island + trade route with an assigned ship.</summary>
    private static (GameSimulation Sim, ScenarioBuilder B, SettlementState Home, SettlementState Colony) TwoIslands(ContentDatabase content, ScenarioOptions o, string id)
    {
        var (sim, b, home) = Founded(content, o, id);
        b.BuildEconomy(1, home, residences: 8, chapel: false);
        var sugar = sim.Map.Islands.First(i => i.Fertilities.Contains(AiContentIds.SugarFertility) && i.Settleable);
        var shore = NearestWater(sim, sugar.Anchor);
        var (colony, _) = b.FoundWithSpawnedShip(1, sugar.Id, shore.X + 0.5, shore.Y + 0.5);
        b.Place(1, colony, new SiteRequest(AiContentIds.Fisherman), required: false);
        // DD-033: the colony's residences get food only through a Marketplace in range.
        var colonyMarket = b.Place(1, colony, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7), required: false);
        b.CompleteConstruction();
        var colonyHouses = colonyMarket is null ? new SiteRequest(AiContentIds.PioneerResidence)
            : new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, colonyMarket.Origin.Offset(1, 1));
        b.PlaceMany(1, colony, colonyHouses, 4, required: false);
        b.CompleteConstruction();
        b.EnsureGood(1, colony, AiContentIds.Sugarcane, 30);

        b.Run(1, new CreateTradeRouteCommand("Home - Cane",
        [
            new RouteStopSpec(RouteStopKind.Settlement, home.Id,
            [
                new CargoInstructionSpec("food", CargoAction.Load, 20, MinSourceStock: 10),
                new CargoInstructionSpec("wood", CargoAction.Load, 20, MinSourceStock: 20),
                new CargoInstructionSpec("sugarcane", CargoAction.Unload),
            ]),
            new RouteStopSpec(RouteStopKind.Settlement, colony.Id,
            [
                new CargoInstructionSpec("food", CargoAction.Unload, MaxDestinationStock: 60),
                new CargoInstructionSpec("wood", CargoAction.Unload, MaxDestinationStock: 60),
                new CargoInstructionSpec("sugarcane", CargoAction.Load),
            ]),
        ]));
        var routeId = sim.State.TradeRoutes.Keys.Max();
        b.Run(1, new AssignShipToRouteCommand(routeId, b.FirstShip(1).Id));
        return (sim, b, home, colony);
    }

    private static TilePos NearestWater(GameSimulation sim, TilePos anchor, int dx = -1, int dy = 0)
    {
        // Walk from the anchor in direction (dx, dy) to the first navigable tile, then step two tiles out to sea.
        var nav = WaterNavigation.For(sim);
        for (var p = anchor; sim.Map.InBounds(p); p = p.Offset(dx, dy))
        {
            if (nav.IsNavigable(p)) return p.Offset(2 * dx, 2 * dy);
        }
        return nav.NearestNavigable(anchor, 40) ?? anchor;
    }

    private static GameSimulation Maritime(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home, _) = TwoIslands(content, o, "maritime");
        var trader = sim.State.Traders.Values.First();
        b.Run(1, new DevSpawnShipCommand(AiContentIds.Ship, trader.Dock.X + 0.5, trader.Dock.Y - 3.5));
        b.EnsureCoins(1, 5000);
        return sim;
    }

    private static GameSimulation Finance(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home) = Founded(content, o, "finance");
        b.BuildEconomy(1, home, residences: 6);
        b.Place(1, home, new SiteRequest(AiContentIds.Storage), required: false);
        b.Place(1, home, new SiteRequest(AiContentIds.Weaver), required: false);
        b.CompleteConstruction();
        ScenarioBuilder.SetTreasury(sim, 1, 150);
        return sim;
    }

    private static GameSimulation Skirmish(ContentDatabase content, ScenarioOptions o)
    {
        var config = MatchConfigs.EconomicSkirmish(o.PlayerName, o.VictoryTarget, o.Seed);
        config.DevMode = true;
        config.ScenarioId = "skirmish";
        return MatchFactory.Create(content, config);
    }

    private static GameSimulation SaveResume(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, _, _) = TwoIslands(content, o, "save_resume");
        sim.RunTicks(SimTime.SecondsToTicks(o.WarmupSeconds));
        return sim;
    }

    // ---- production chains ----

    /// <summary>Player 1 (human, west_isle) and player 2 (Medium AI, east_isle) each start with every production
    /// chain built and completed: wood, fish, cloth, bricks (quarry + 2 stonemasons), food (grain → flour → food,
    /// cattle → food), tools (iron mine → smelter → tool smith), settlers for the unlocks, tavern + school and enough
    /// citizen houses for the citizen unlocks (DD-040), plus hunting lodge, tailor and the weapon smiths (DD-044).
    /// Player 1 also gets a sugarcane colony (sugarcane plantation + distillery, tobacco plantation + tobacco workshop,
    /// vineyard, gold mine + goldsmith) and a spice colony (spice plantation, cotton plantation + weaver, cocoa
    /// plantation); the AI gets them too if its ship finds a founding site there (the spice colony is not adopted by
    /// the AI, it simply keeps producing).</summary>
    private static GameSimulation Chains(ContentDatabase content, ScenarioOptions o)
    {
        var sim = MatchFactory.Create(content, DevConfig(o, "chains", "rich", aiCount: 1));
        var b = new ScenarioBuilder(sim);

        var home = b.FoundNearShip(1, b.FirstShip(1));
        BuildChains(b, 1, home);
        var colony = SugarColony(b, 1);
        SpiceColony(b, 1);

        var aiShip = b.FirstShip(2);
        var aiIsland = sim.Map.Definition.StartPositions.First(p => p.Index == sim.State.Players[2].StartPositionIndex).HomeIslandId;
        var shore = NearestWater(sim, sim.Map.GetIsland(aiIsland!)!.Anchor);
        b.TeleportShip(aiShip, shore.X + 0.5, shore.Y + 0.5);
        var aiHome = b.FoundNearShip(2, aiShip, aiIsland);
        BuildChains(b, 2, aiHome);
        var aiColony = SugarColony(b, 2);
        SpiceColony(b, 2);
        GoldChain(b, 2, aiColony);
        GoldChain(b, 1, colony);
        b.AdoptAiSettlements(2, aiHome, aiColony);
        return sim;
    }

    private const string GrainFarm = "grain_farm";
    private const string Windmill = "windmill";
    private const string Bakery = "bakery";
    private const string CattleFarm = "cattle_farm";
    private const string Butcher = "butcher";
    private const string IronMine = "iron_mine";
    private const string IronSmelter = "iron_smelter";
    private const string ToolSmith = "tool_smith";
    private const string Tavern = "tavern";
    private const string School = "school";
    private const string TobaccoPlantation = "tobacco_plantation";
    private const string TobaccoWorkshop = "tobacco_workshop";
    private const string SpicePlantation = "spice_plantation";
    private const string HuntingLodge = "hunting_lodge";
    private const string Vineyard = "vineyard";
    private const string CottonPlantation = "cotton_plantation";
    private const string CocoaPlantation = "cocoa_plantation";
    private const string Tailor = "tailor";
    private const string Swordsmith = "swordsmith";
    private const string Gunsmith = "gunsmith";
    private const string CannonFoundry = "cannon_foundry";
    private const string GoldMine = "gold_mine";
    private const string Goldsmith = "goldsmith";

    /// <summary>Houses per home (DD-045/046), upgraded up front so the unlocks hold (higher tiers count toward
    /// lower-tier requirements): 20 settler houses, 18 of them on to citizens (270 ≥ 200 citizens for tailor, cotton
    /// and cocoa, also ≥ 120 settlers for iron) and 16 of those on to merchants (400 ≥ 400 merchants for the
    /// gunsmith). Two settler and two citizen houses remain.</summary>
    private const int HomeResidences = 20;
    private const int CitizenHouses = 18;
    private const int MerchantHouses = 16;

    private static void BuildChains(ScenarioBuilder b, int pid, SettlementState home)
    {
        var sim = b.Sim;
        b.BuildEconomy(pid, home, residences: HomeResidences);
        b.UpgradeAllResidences(pid, home);
        b.UpgradeResidences(pid, home, CitizenHouses);
        b.UpgradeResidences(pid, home, MerchantHouses);
        b.FillResidences(home);

        // Iron: claim the iron mountain with a marketplace, then mine → smelter → tool smith.
        var deposit = sim.Map.IronDeposits(home.IslandId)[0];
        b.PlaceNear(pid, home, AiContentIds.Marketplace, deposit);
        b.CompleteConstruction();
        var mine = b.PlaceNear(pid, home, IronMine, deposit)!;
        var mouth = MiningRules.Entrance(mine.Origin, mine.Rotation);
        b.PlaceNear(pid, home, IronSmelter, mouth);
        b.CompleteConstruction();
        b.PlaceNear(pid, home, ToolSmith, mouth);

        // Food: grain farms → windmill → bakery, cattle farms → butcher.
        var grain = b.Place(pid, home, new SiteRequest(GrainFarm, SiteFocus.Ring, RingDistance: 12))!;
        b.PlaceNear(pid, home, GrainFarm, grain.Origin);
        b.CompleteConstruction();
        var mill = b.PlaceNear(pid, home, Windmill, grain.Origin)!;
        b.CompleteConstruction();
        b.PlaceNear(pid, home, Bakery, mill.Origin);
        foreach (var farm in sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == GrainFarm).ToList())
            b.PlantAround(pid, home, farm);
        var cattle = b.Place(pid, home, new SiteRequest(CattleFarm, SiteFocus.Ring, RingDistance: 12))!;
        b.PlaceNear(pid, home, CattleFarm, cattle.Origin);
        b.CompleteConstruction();
        b.PlaceNear(pid, home, Butcher, cattle.Origin);
        b.CompleteConstruction();
        // Later chain buildings may stand on trees planted by BuildEconomy: top the foresters up again.
        foreach (var forester in sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Forester).ToList())
            b.PlantAround(pid, home, forester);
        // Citizens (DD-040): tavern and school beside the residences.
        var market = sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Marketplace).OrderBy(x => x.Id).First();
        b.PlaceNear(pid, home, Tavern, market.Origin.Offset(1, 1));
        b.PlaceNear(pid, home, School, market.Origin.Offset(1, 1));
        b.CompleteConstruction();
        // Bricks last, so no later building or planted tree blocks the stonemasons' walk to the quarry
        // (DD-035 larger territories changed the planner's layout). Quarry on rock, two stonemasons at its entrance.
        var quarry = b.Place(pid, home, new SiteRequest(AiContentIds.Quarry))!;
        b.CompleteConstruction();
        var quarryMouth = MiningRules.Entrance(quarry.Origin, quarry.Rotation);
        b.PlaceNear(pid, home, AiContentIds.Stonemason, quarryMouth);
        b.PlaceNear(pid, home, AiContentIds.Stonemason, quarryMouth);
        b.CompleteConstruction();
        // DD-044: hunter in the natural forest, tailor beside the weaver, weapon smiths around the iron smelter
        // (a seeded iron stock keeps all four iron consumers busy).
        b.Place(pid, home, new SiteRequest(HuntingLodge));
        var weaver = sim.State.Buildings.Values.First(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Weaver);
        b.PlaceNear(pid, home, Tailor, weaver.Origin);
        b.PlaceNear(pid, home, Swordsmith, mouth);
        b.PlaceNear(pid, home, Gunsmith, mouth);
        b.PlaceNear(pid, home, CannonFoundry, mouth);
        b.CompleteConstruction();
        foreach (var (res, amount) in new[] { ("wood", 60), ("tools", 30), ("food", 60), ("cloth", 30), ("bricks", 20),
                     ("alcohol", 20), ("tobacco_products", 10), ("spices", 10), ("iron", 30) })
            b.EnsureGood(pid, home, res, amount);
    }

    /// <summary>Colony on the sugarcane island with plantation + distillery. The founding ship is spawned off the
    /// west shore and, if that side is taken, moved around the island (north, east, south). Null if no founding
    /// site is left (the ship then stays as a spare ship).</summary>
    private static SettlementState? SugarColony(ScenarioBuilder b, int pid)
    {
        var sim = b.Sim;
        var colony = FoundColony(b, pid, AiContentIds.SugarFertility, alsoFertility: "tobacco");
        if (colony is null) return null;
        b.Place(pid, colony, new SiteRequest(AiContentIds.Fisherman), required: false);
        var plantation = b.Place(pid, colony, new SiteRequest(AiContentIds.Plantation))!;
        b.CompleteConstruction();
        b.PlaceNear(pid, colony, AiContentIds.Distillery, plantation.Origin);
        b.CompleteConstruction();
        b.PlantAround(pid, colony, plantation);
        // Tobacco (DD-040): the sugarcane island also has tobacco fertility. A marketplace widens the territory first.
        if (sim.Map.GetIsland(colony.IslandId)!.Fertilities.Contains("tobacco"))
        {
            b.Place(pid, colony, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7), required: false);
            b.CompleteConstruction();
            var tobacco = b.Place(pid, colony, new SiteRequest(TobaccoPlantation))!;
            b.CompleteConstruction();
            b.PlaceNear(pid, colony, TobaccoWorkshop, tobacco.Origin);
            b.CompleteConstruction();
            b.PlantAround(pid, colony, tobacco);
        }
        // DD-044: vineyard (grapes → alcohol).
        if (sim.Map.GetIsland(colony.IslandId)!.Fertilities.Contains("grapes"))
        {
            var vineyard = b.Place(pid, colony, new SiteRequest(Vineyard))!;
            b.CompleteConstruction();
            b.PlantAround(pid, colony, vineyard);
        }
        b.EnsureGood(pid, colony, AiContentIds.Wood, 30);
        return colony;
    }

    /// <summary>DD-044: claims the colony island's gold mountain with a marketplace, then gold mine + goldsmith. Runs
    /// after both players' colonies exist, so neither territory crowds out the other's chains. Null if no site.</summary>
    private static BuildingState? GoldChain(ScenarioBuilder b, int pid, SettlementState? colony)
    {
        if (colony is null) return null;
        foreach (var gold in b.Sim.Map.GoldDeposits(colony.IslandId))
        {
            b.PlaceNear(pid, colony, AiContentIds.Marketplace, gold, required: false);
            b.CompleteConstruction();
            if (b.PlaceNear(pid, colony, GoldMine, gold, required: false) is not { } mine) continue;
            b.CompleteConstruction();
            b.PlaceNear(pid, colony, Goldsmith, MiningRules.Entrance(mine.Origin, mine.Rotation));
            b.CompleteConstruction();
            return mine;
        }
        return null;
    }

    /// <summary>Colony on the spice island with spice, cotton (+ weaver) and cocoa plantations and their fields. Null if
    /// no founding site is left.</summary>
    private static SettlementState? SpiceColony(ScenarioBuilder b, int pid)
    {
        var colony = FoundColony(b, pid, "spices");
        if (colony is null) return null;
        var plantation = b.Place(pid, colony, new SiteRequest(SpicePlantation))!;
        b.CompleteConstruction();
        b.PlantAround(pid, colony, plantation);
        // DD-044: cotton (→ wool for a weaver) and cocoa share the southern island; a marketplace widens the territory.
        b.Place(pid, colony, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7), required: false);
        b.CompleteConstruction();
        var cotton = b.Place(pid, colony, new SiteRequest(CottonPlantation))!;
        b.CompleteConstruction();
        b.PlaceNear(pid, colony, AiContentIds.Weaver, cotton.Origin);
        b.CompleteConstruction();
        b.PlantAround(pid, colony, cotton);
        var cocoa = b.Place(pid, colony, new SiteRequest(CocoaPlantation))!;
        b.CompleteConstruction();
        b.PlantAround(pid, colony, cocoa);
        b.EnsureGood(pid, colony, AiContentIds.Wood, 30);
        return colony;
    }

    /// <summary>Founds a colony on the first settleable island with <paramref name="fertility"/> (preferring one that
    /// also allows <paramref name="alsoFertility"/>). The founding ship is spawned off the west shore and, if that side
    /// is taken, moved around the island (north, east, south). Null if no founding site is left (the ship then stays
    /// as a spare ship).</summary>
    private static SettlementState? FoundColony(ScenarioBuilder b, int pid, string fertility, string? alsoFertility = null)
    {
        var sim = b.Sim;
        var candidates = sim.Map.Islands.Where(i => i.Fertilities.Contains(fertility) && i.Settleable).ToList();
        var island = candidates.FirstOrDefault(i => alsoFertility is not null && i.Fertilities.Contains(alsoFertility)) ?? candidates.First();
        var shores = new[] { (-1, 0), (0, -1), (1, 0), (0, 1) }.Select(d => NearestWater(sim, island.Anchor, d.Item1, d.Item2)).ToList();
        b.Run(pid, new DevSpawnShipCommand(AiContentIds.Ship, shores[0].X + 0.5, shores[0].Y + 0.5));
        var ship = sim.State.Ships.Values.Last();
        foreach (var shore in shores)
        {
            b.TeleportShip(ship, shore.X + 0.5, shore.Y + 0.5);
            if (b.TryFoundNearShip(pid, ship, island.Id) is { } colony) return colony;
        }
        return null;
    }

    // ---- performance ----

    /// <summary>Generated <see cref="ProceduralMaps"/> grid. Per island: Trading Post on the west shore, grid roads,
    /// one Marketplace near the centre, then residences and production buildings in the block slots until the
    /// requested counts are reached. Extra ships spawn next to islands; routes connect consecutive settlements.</summary>
    private static GameSimulation Performance(ContentDatabase content, ScenarioOptions o)
    {
        var total = Math.Max(1, o.PerfBuildings);
        var residencesLeft = o.PerfResidences >= 0 ? Math.Min(o.PerfResidences, total) : total * 6 / 10;
        var productionLeft = total - residencesLeft;
        var islandsPerSide = Math.Clamp((int)Math.Ceiling(Math.Sqrt(total / 64.0 + 1)), 1, ProceduralMaps.MaxPerfIslandsPerSide);

        var config = DevConfig(o, "performance", "rich");
        config.MapId = ProceduralMaps.PerfMapId(islandsPerSide);
        var sim = MatchFactory.Create(content, config);
        var b = new ScenarioBuilder(sim);
        var ship = b.FirstShip(1);
        var settlements = new List<SettlementState>();
        var production = new[] { AiContentIds.Forester, AiContentIds.Fisherman, AiContentIds.Weaver, AiContentIds.Storage };

        for (var j = 0; j < islandsPerSide && residencesLeft + productionLeft > 0; j++)
        for (var i = 0; i < islandsPerSide && residencesLeft + productionLeft > 0; i++)
        {
            var corner = ProceduralMaps.PerfIslandCorner(i, j);
            var mid = corner.Y + (ProceduralMaps.IslandLand + 2) / 2;
            b.TeleportShip(ship, corner.X - 2.5, mid + 0.5);
            var s = b.FoundNearShip(1, ship, ProceduralMaps.PerfIslandId(i, j));
            settlements.Add(s);
            PlaceGridRoads(b, s);
            b.Place(1, s, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 11), required: false);
            b.CompleteConstruction();
            PlaceGridRoads(b, s);

            // Rocks and irregular territory boundaries can interrupt the road grid.
            var slots = b.Planner.BlockSlots(s, 2, 2);
            slots.RemoveAll(tile => !sim.Grid.IsFootprintConnected(tile, 2, 2, 0, s.OwnerId));
            var resCount = Math.Min(residencesLeft, slots.Count * 6 / 10 + (productionLeft == 0 ? slots.Count : 0));
            resCount = Math.Min(resCount, slots.Count);
            residencesLeft -= PlaceBatch(b, s, AiContentIds.PioneerResidence, slots.GetRange(0, resCount));
            b.CompleteConstruction();
            b.FillResidences(s);

            var rest = b.Planner.BlockSlots(s, 2, 2);
            rest.RemoveAll(tile => !sim.Grid.IsFootprintConnected(tile, 2, 2, 0, s.OwnerId));
            var byDef = new Dictionary<string, List<TilePos>>(StringComparer.Ordinal);
            foreach (var p in rest)
            {
                if (byDef.Values.Sum(l => l.Count) >= productionLeft) break;
                var (def, site) = PickProduction(sim, p, s.OwnerId, byDef.Values.Sum(l => l.Count));
                if (!byDef.TryGetValue(def, out var list)) byDef[def] = list = [];
                list.Add(site);
            }
            foreach (var def in production)
                if (byDef.TryGetValue(def, out var list)) productionLeft -= PlaceBatch(b, s, def, list);
            // DD-015: block slots stay off the beach; the beach ring takes road-connected fishermen instead.
            if (productionLeft > 0)
            {
                var huts = BeachFishermanSites(sim, s);
                productionLeft -= PlaceBatch(b, s, AiContentIds.Fisherman, huts.GetRange(0, Math.Min(productionLeft, huts.Count)));
            }
            b.CompleteConstruction();
            sim.DrainEvents();
        }

        // Ships and routes.
        var extraShips = Math.Max(0, o.PerfShips - sim.State.Ships.Count);
        for (var k = 0; k < extraShips; k++)
        {
            var s = settlements[k % settlements.Count];
            var tp = sim.State.Buildings[s.TradingPostBuildingId];
            b.Run(1, new DevSpawnShipCommand(AiContentIds.Ship, tp.Origin.X - 3.5, tp.Origin.Y + 1.5 + (k / settlements.Count) % 4));
        }
        var ships = sim.State.Ships.Values.Where(sh => sh.OwnerId == 1).Select(sh => sh.Id).ToList();
        for (var r = 0; r < o.PerfRoutes && settlements.Count >= 2; r++)
        {
            var a = settlements[r % settlements.Count];
            var c = settlements[(r + 1) % settlements.Count];
            b.Run(1, new CreateTradeRouteCommand($"Route {r + 1}",
            [
                new RouteStopSpec(RouteStopKind.Settlement, a.Id, [new CargoInstructionSpec("wood", CargoAction.Load, 20)]),
                new RouteStopSpec(RouteStopKind.Settlement, c.Id, [new CargoInstructionSpec("wood", CargoAction.Unload)]),
            ]));
            if (r < ships.Count) b.Run(1, new AssignShipToRouteCommand(sim.State.TradeRoutes.Keys.Max(), ships[r]));
        }
        foreach (var s in settlements)
            foreach (var res in new[] { "wood", "food", "tools" }) b.EnsureGood(1, s, res, 50);
        return sim;
    }

    private static (string DefId, TilePos Site) PickProduction(GameSimulation sim, TilePos origin, int ownerId, int index)
    {
        // A connected 2×2 slot may touch the road only on its far side. Find the
        // coastal tile that actually connects the 1×1 hut to the warehouse.
        for (var y = 0; y < 2; y++)
        for (var x = 0; x < 2; x++)
        {
            var tile = origin.Offset(x, y);
            if (sim.Map.IsCoastal(tile) && sim.Grid.IsFootprintConnected(tile, 1, 1, 0, ownerId))
                return (AiContentIds.Fisherman, tile);
        }
        if (index % 2 == 0
            && HarvestRules.CountTargets(sim, ownerId, sim.Content.GetBuilding(AiContentIds.Forester), origin, 0, readyOnly: false) > 0)
            return (AiContentIds.Forester, origin);
        return (index % 5 == 4 ? AiContentIds.Storage : AiContentIds.Weaver, origin);
    }

    /// <summary>Free coastal beach tiles of the settlement whose 1×1 footprint touches its road network, spaced
    /// (no two orthogonally adjacent, so a hut never blocks its neighbour's access). Row-major order.</summary>
    private static List<TilePos> BeachFishermanSites(GameSimulation sim, SettlementState s)
    {
        var result = new List<TilePos>();
        var taken = new HashSet<int>();
        var map = sim.Map;
        var bounds = SettlementPlanner.For(sim).TerritoryBounds(s);
        for (var y = bounds.MinY; y <= bounds.MaxY; y++)
        for (var x = bounds.MinX; x <= bounds.MaxX; x++)
        {
            var idx = map.Index(x, y);
            if (sim.State.TerritorySettlement[idx] != s.Id || map.GetTerrain(idx) != TerrainType.Beach || !sim.Grid.IsFree(idx)) continue;
            var tile = new TilePos(x, y);
            if (!map.IsCoastal(tile) || !sim.Grid.IsFootprintConnected(tile, 1, 1, 0, s.OwnerId)) continue;
            if ((x > 0 && taken.Contains(idx - 1)) || (y > 0 && taken.Contains(idx - map.Width))) continue;
            taken.Add(idx);
            result.Add(tile);
        }
        return result;
    }

    private static void PlaceGridRoads(ScenarioBuilder b, SettlementState s)
    {
        var tiles = b.Planner.GridRoadTiles(s);
        for (var start = 0; start < tiles.Count; start += PlacementCheck.MaxItems)
        {
            var chunk = tiles.GetRange(start, Math.Min(PlacementCheck.MaxItems, tiles.Count - start));
            b.EnsureCoins(1, chunk.Count * b.Sim.Content.Balance.RoadCost.Coins + 1000);
            if (b.Sim.Validate(1, new PlaceRoadCommand(chunk)).Success) b.Run(1, new PlaceRoadCommand(chunk));
        }
    }

    /// <summary>Places in batches (costs funded per batch); returns the number placed.</summary>
    private static int PlaceBatch(ScenarioBuilder b, SettlementState s, string defId, List<TilePos> origins)
    {
        if (origins.Count == 0) return 0;
        var def = b.Sim.Content.GetBuilding(defId);
        var maxGood = def.BuildCost.Goods.Count == 0 ? 1 : def.BuildCost.Goods.Max(g => g.Amount);
        var batch = Math.Max(1, Math.Min(64, s.Capacity / maxGood));
        var before = b.Sim.State.Buildings.Count;
        for (var start = 0; start < origins.Count; start += batch)
        {
            var chunk = origins.GetRange(start, Math.Min(batch, origins.Count - start));
            b.EnsureCost(1, s, def.BuildCost, chunk.Count);
            var cmd = new PlaceBuildingsCommand(defId, chunk);
            if (b.Sim.Validate(1, cmd).Success) b.Run(1, cmd);
        }
        b.Sim.DrainEvents();
        return b.Sim.State.Buildings.Count - before;
    }
}

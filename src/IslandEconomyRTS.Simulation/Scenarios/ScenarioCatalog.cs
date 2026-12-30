using System.Globalization;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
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
    /// <summary>Late Game: buildings in the whole match (500 to <see cref="ScenarioCatalog.LateGameMaximumBuildings"/>).</summary>
    public int LateGameBuildings { get; set; } = ScenarioCatalog.LateGameStandardBuildings;
}

/// <summary>The development scenarios (scope "Dev tools / scenarios"). All run as dev sessions
/// (<see cref="MatchConfig.DevMode"/>, <see cref="MatchConfig.ScenarioId"/> set); player 1 is the local human.</summary>
public static partial class ScenarioCatalog
{
    public static IReadOnlyList<ScenarioInfo> All { get; } =
    [
        new(1, "exploration", "Island Exploration", "Fresh start with the starting ship and no settlement: sail around, inspect islands, crop fertilities (grain, sugarcane, tobacco, grapes, spices, cotton, cocoa) and the iron and gold mountains, found anywhere."),
        new(2, "economy", "Economy Sandbox", "A founded settlement with roads, foresters, fishermen, a hunting lodge, marketplace, a town of 16 pioneer houses, sheep farms, weaver and chapel already producing."),
        new(3, "population", "Population Sandbox", "A town with Pioneer, Settler, Citizen, Merchant and Aristocrat houses, every service (chapel, tavern, school, church, public bath, college, theatre) and seeded goods: watch needs, growth and auto-upgrades, and one Citizen house out of reach of a service counting down and dropping a tier."),
        new(4, "maritime", "Maritime Logistics", "Two settlements (settler town at home + sugarcane colony with plantation and distillery), three ships, a trade route bringing alcohol home and food and wood out, and the neutral trader nearby."),
        new(5, "finance", "Financial Sandbox", "Pioneer and Settler settlement with heavy upkeep and an almost empty treasury: at default taxes it slides toward debt, the tax sliders of both tiers decide recovery."),
        new(6, "performance", "Performance Sandbox", "Generated island grid filled with many buildings, pioneer and settler residences, ships and trade routes (configurable counts)."),
        new(7, "skirmish", "Full Skirmish", "Human vs. Medium AI from the standard start, Economic Skirmish victory (first to the Settler target wins)."),
        new(8, "save_resume", "Save & Resume", "Running two-island economy with active production, carts, consumption, ship cargo, a trade route and a Citizen house mid-way through its downgrade countdown: save and load mid-action."),
        new(9, "chains", "Production Chains", "Every production chain already running (wood, fish, hunting, cloth, bricks, food, tools, alcohol, wine, tobacco products, spices, cotton, cocoa, clothes, weapons, gold and jewelry) plus tavern, school, church, public bath, college, theatre and a town up to merchants and an aristocrat house, with trade routes shipping the colony goods home (home and colony stock seeded for well over an hour), for you and for a Medium AI on another island that keeps playing."),
        new(10, "disasters", "Fire & Plague", "Disasters on (DD-049): a settler town with a fire station and a doctor that each cover only part of it. At start one building burns inside and one outside the fire station's reach, and one house inside and one outside the doctor's reach has the plague: watch the fire cart put out a fire, an unattended fire spread and burn down to a ruin, the doctor heal and the plague run its course."),
        new(11, "economy2", "Anno Economy", "The DD-055..064 economy in one place: a merchant town with an iron mine whose mountain runs dry within minutes (then upgrade it), grain fields on green and brown soil, a water mill at the river, paved roads and a plaza, a large shipyard with a harbour office, a small and a large trading ship (the large one on a route buying from the Medium AI's trade menu), the AI's settlement on its own island offering goods, a market cart, the monument unlocked and plenty of coins and goods."),
        new(12, "pirates", "Pirates", "Pirates on (DD-069): the Maritime home town and sugarcane colony with a stocked colony Kontor and a trade route, an armed warship at home, an unarmed trading ship with cargo at the colony, the roaming Free Trader, and the first pirate crew arriving at once close to its nest site, so the nest is founded within a minute or two and starts building, raiding and hunting."),
        new(13, "military", "Land Military", "Land military (DD-071..076): a citizen town with a castle, a doctor and weapons in stock, infantry, cavalry, musketeers and a cannoneer beside the castle and a troop transport anchored offshore. A Medium AI at war on the neighbouring island guards its Kontor with a watchtower and a few infantry: board, land, destroy the tower, beat the defenders and capture the Kontor."),
        new(14, "lategame", "Late Game", "Performance reference (DD-094): 10 players late in a match, every settleable island built on, with capitals of all tiers, colonies, trade routes, fleets, troops, one war, fires and construction sites. Start with --bench for the automatic measurement."),
        new(15, "midgame", "Mid Game", "The middle of a normal match: 6 players on a random map with the default settings (pirates, natives, disasters). You own three islands with trade routes, a town of about 450 residents that supplies itself, free land on the main island and coins and goods to try things out. The five Medium AIs have towns and colonies of their own."),
        new(16, BattleId, "Land Battle", "Two armies drawn up on an open field, a moment before the attack: infantry, cavalry, musketeers and cannons on both sides, already at war. The enemy guards an outpost with a castle, a watchtower and a Kontor. Its AI is paused, so nothing happens until you give the order; its troops defend themselves. Your castle at home has weapons for reinforcements and a transport waits at the beach."),
        new(17, SeaBattleId, "Sea Battle", "Two fleets drawn up on the open sea, a moment before the attack: large and small warships with all cannons mounted, already at war. The enemy AI is paused, so nothing happens until you give the order; its ships defend themselves. The shipyard of your town right behind you repairs damaged ships and has wood, cloth and cannons for new ones."),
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
            10 => Disasters(content, options),
            11 => AnnoEconomy(content, options),
            12 => Pirates(content, options),
            13 => Military(content, options),
            14 => LateGame(content, options),
            15 => MidGame(content, options),
            16 => Battle(content, options),
            17 => SeaBattle(content, options),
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
        config.DisastersEnabled = false; // DD-049: dev scenarios stay calm unless they test fire or plague
        config.PirateMode = PirateMode.Off; // DD-069: likewise without pirates
        config.NativeMode = NativeMode.Off; // DD-083: and without native villages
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
        // DD-045: pioneer houses hold 2 residents, so 16 houses make the town; a third fisherman and the hunter
        // (DD-044) feed it.
        b.BuildEconomy(1, home, residences: EconomyHouses);
        b.Place(1, home, new SiteRequest(AiContentIds.Fisherman), required: false);
        b.Place(1, home, new SiteRequest(HuntingLodge), required: false);
        b.CompleteConstruction();
        return sim;
    }

    private const int EconomyHouses = 16;

    private const string FireStation = "fire_station";
    private const string Doctor = "doctor";

    /// <summary>DD-049 showcase with disasters on: the Economy town (settlers, so it holds), a fire station and a doctor
    /// each placed at the town's edge so they cover only part of it. Setup shortcuts: four houses are lifted to citizens
    /// only to unlock both buildings (then all houses are set to settlers), and the starting fires and infections go
    /// through <see cref="FireRules.Ignite"/> and <see cref="PlagueRules.Infect"/>: two residences inside the station's
    /// reach (put out by its cart one after the other, DD-129), one building outside (spreads after fireSpreadSeconds, ruin after
    /// fireBurnDownSeconds), one house inside the doctor's reach (healed after plagueHealSecondsWithDoctor) and one
    /// outside (spreads, runs plagueDurationSeconds). DD-050: the plague only hits citizens+ houses of a player with the
    /// doctor unlocked, so the two plague houses and the three uncovered houses nearest the uncovered one are citizens
    /// (5 × 15 keeps the doctor unlocked; without taverns and schools they step down after downgradeToleranceSeconds).</summary>
    private static GameSimulation Disasters(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home) = Founded(content, o, "disasters");
        sim.State.Match.DisastersEnabled = true;
        b.BuildEconomy(1, home, residences: EconomyHouses);
        b.PlaceMany(1, home, new SiteRequest(AiContentIds.Fisherman), 2, required: false);
        b.Place(1, home, new SiteRequest(HuntingLodge), required: false);
        b.CompleteConstruction();
        foreach (var house in Residences(sim, home).OrderBy(h => h.Id).Take(4)) UpgradeTo(b, 1, home, house, "citizens");
        b.FillResidences(home);

        var station = PlacePartial(b, home, FireStation, (s, h) => FireRules.Covers(sim, s, h));
        var doctor = PlacePartial(b, home, Doctor, (_, h) => PopulationRules.IsCovered(sim, h, Doctor));
        foreach (var house in Residences(sim, home)) SetTier(b, 1, home, house, "settlers");
        b.FillResidences(home);
        var houses = Residences(sim, home).OrderBy(h => h.Id).ToList();
        BuildingState? coveredSick = null, uncoveredSick = null;
        var citizens = new List<BuildingState>();
        if (doctor is not null)
        {
            coveredSick = houses.FirstOrDefault(h => PopulationRules.IsCovered(sim, h, Doctor));
            uncoveredSick = houses.FirstOrDefault(h => !PopulationRules.IsCovered(sim, h, Doctor));
            if (coveredSick is not null) citizens.Add(coveredSick);
            if (uncoveredSick is not null)
            {
                citizens.Add(uncoveredSick);
                citizens.AddRange(houses.Where(h => h != uncoveredSick && !PopulationRules.IsCovered(sim, h, Doctor))
                    .OrderBy(h => Distance(uncoveredSick, h)).ThenBy(h => h.Id).Take(3));
            }
            foreach (var house in citizens) UpgradeTo(b, 1, home, house, "citizens");
            b.FillResidences(home);
        }
        foreach (var (res, amount) in new[] { ("food", 150), ("cloth", 80), ("alcohol", 60), ("wood", 80), ("tools", 40), ("bricks", 30) })
            b.EnsureGood(1, home, res, amount);

        if (station is not null)
        {
            // Covered: a house at a few tiles from the station so its cart is visible but arrives before the fire spreads.
            var covered = houses.Where(h => !citizens.Contains(h) && FireRules.Covers(sim, station, h))
                .OrderBy(h => Math.Abs(Distance(station, h) - 8)).ThenBy(h => h.Id).FirstOrDefault();
            var uncovered = sim.State.Buildings.Values
                .Where(x => x.SettlementId == home.Id && !citizens.Contains(x) && !FireRules.Covers(sim, station, x) && FireRules.CanBurn(content.GetBuilding(x.DefId), x))
                .OrderBy(x => x.Residence is null ? 1 : 0).ThenBy(x => x.Id).FirstOrDefault();
            // DD-129: a second one a few tiles further, so the cart goes from house to house.
            var next = covered is null ? null : houses.Where(h => h != covered && !citizens.Contains(h) && FireRules.Covers(sim, station, h))
                .OrderBy(h => Math.Abs(Distance(covered, h) - 5)).ThenBy(h => h.Id).FirstOrDefault();
            if (covered is not null) FireRules.Ignite(sim, covered);
            if (next is not null) FireRules.Ignite(sim, next);
            if (uncovered is not null) FireRules.Ignite(sim, uncovered);
        }
        if (coveredSick is not null) PlagueRules.Infect(sim, coveredSick);
        if (uncoveredSick is not null) PlagueRules.Infect(sim, uncoveredSick);
        return sim;
    }

    private static double Distance(BuildingState a, BuildingState b) =>
        Math.Sqrt((a.Origin.X - b.Origin.X) * (a.Origin.X - b.Origin.X) + (a.Origin.Y - b.Origin.Y) * (a.Origin.Y - b.Origin.Y));

    /// <summary>Places <paramref name="defId"/> next to edge residences (farthest from the town centre first) until it
    /// covers some but not all residences per <paramref name="covers"/>; a site that covers all or none is demolished
    /// again. Falls back to the last site tried. Null if no site exists.</summary>
    private static BuildingState? PlacePartial(ScenarioBuilder b, SettlementState home, string defId, Func<BuildingState, BuildingState, bool> covers)
    {
        var sim = b.Sim;
        var houses = Residences(sim, home).OrderBy(h => h.Id).ToList();
        if (houses.Count == 0) return null;
        var cx = houses.Average(h => h.Origin.X);
        var cy = houses.Average(h => h.Origin.Y);
        var edge = houses.OrderByDescending(h => (h.Origin.X - cx) * (h.Origin.X - cx) + (h.Origin.Y - cy) * (h.Origin.Y - cy)).ThenBy(h => h.Id).Take(6).ToList();
        BuildingState? last = null;
        foreach (var focus in edge)
        {
            if (last is not null)
            {
                b.Run(1, new DemolishBuildingCommand(last.Id));
                sim.Grid.UpdateConnectivityFlags();
            }
            var focusTile = new TilePos(focus.Origin.X + Math.Sign(focus.Origin.X - cx) * 4, focus.Origin.Y + Math.Sign(focus.Origin.Y - cy) * 4);
            last = b.PlaceNear(1, home, defId, focusTile, required: false);
            if (last is null) return null;
            b.CompleteConstruction();
            var covered = houses.Count(h => covers(last, h));
            if (covered > 0 && covered < houses.Count) return last;
        }
        return last;
    }

    /// <summary>Population Sandbox houses and the tier mix (DD-046), highest tier first. Houses left over stay pioneers.</summary>
    private const int PopulationHouses = 15;
    private static readonly (string Tier, int Count)[] PopulationMix = [("aristocrats", 1), ("merchants", 4), ("citizens", 3), ("settlers", 3)];
    private static readonly string[] AllServices = [AiContentIds.Marketplace, AiContentIds.Chapel, Tavern, School, Church, PublicBath, College, Theatre];

    /// <summary>Every tier (DD-046) side by side with the services it needs and seeded goods, so needs, growth,
    /// auto-upgrades and one deliberate downgrade (DD-047) can be watched. All houses go to merchants first, so the
    /// services unlock (theatre: 300 merchants), then each house takes the highest tier of the mix its site covers
    /// with entry services. One citizen house stands where a service is missing and drops to settlers after the
    /// downgrade tolerance.</summary>
    private static GameSimulation Population(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home) = Founded(content, o, "population");
        b.BuildEconomy(1, home, residences: PopulationHouses);
        foreach (var id in new[] { AiContentIds.Fisherman, AiContentIds.Fisherman, AiContentIds.Fisherman, AiContentIds.Weaver, AiContentIds.SheepFarm, HuntingLodge })
            b.Place(1, home, new SiteRequest(id), required: false);
        b.PlaceMany(1, home, new SiteRequest(AiContentIds.Storage, SiteFocus.Ring, RingDistance: 14), 3, required: false);
        b.CompleteConstruction();
        foreach (var house in Residences(sim, home)) UpgradeTo(b, 1, home, house, "merchants");
        b.FillResidences(home);

        var market = sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Marketplace).OrderBy(x => x.Id).First();
        var houses = Residences(sim, home);
        var centre = new TilePos((int)Math.Round(houses.Average(h => h.Origin.X + 1.0)), (int)Math.Round(houses.Average(h => h.Origin.Y + 1.0)));
        b.PlaceNear(1, home, School, centre);
        // Keep an outer house beyond the tavern even when the college also supplies school.
        b.PlaceNear(1, home, Tavern, centre.Offset(10, 0));
        b.CompleteConstruction();
        foreach (var id in new[] { Church, PublicBath, College, Theatre })
        {
            b.PlaceNear(1, home, id, market.Origin);
            b.CompleteConstruction();
        }

        var free = Residences(sim, home).OrderBy(h => h.Id).ToList();
        // DD-047 showcase: a citizen house out of reach of one of its entry services counts down and drops.
        var dropping = free.FirstOrDefault(h => PopulationRules.IsGoodsSupplied(sim, h) && !EntryServicesCovered(sim, h, AllServices, "citizens"));
        if (dropping is not null)
        {
            SetTier(b, 1, home, dropping, "citizens");
            free.Remove(dropping);
        }
        foreach (var (tier, count) in PopulationMix)
        {
            foreach (var house in free.Where(h => EntryServicesCovered(sim, h, AllServices, tier)).Take(count).ToList())
            {
                SetTier(b, 1, home, house, tier);
                free.Remove(house);
            }
        }
        foreach (var house in free) SetTier(b, 1, home, house, "pioneers");
        b.FillResidences(home);
        // Pioneers and settlers upgrade on their own once their needs are met; the first pioneer house stays a pioneer
        // house and the dropping house is left alone.
        var keepPioneer = Residences(sim, home).Where(h => h.Residence!.TierId == "pioneers").MinBy(h => h.Id);
        foreach (var house in Residences(sim, home).Where(h => h != dropping && h != keepPioneer && h.Residence!.TierId is "pioneers" or "settlers").OrderBy(h => h.Id))
            b.Run(1, new SetAutoUpgradeCommand(house.Id, true));
        foreach (var (res, amount) in new[] { ("food", 250), ("cloth", 150), ("wood", 80), ("tools", 40), ("bricks", 40), ("alcohol", 250),
                     ("tobacco_products", 250), ("spices", 250), ("cocoa", 250), ("clothes", 80), ("jewelry", 50) })
            b.EnsureGood(1, home, res, amount);
        return sim;
    }

    /// <summary>Home economy (settler town, its 48 settlers unlock the plantation and distillery) + colony on the
    /// sugarcane island producing alcohol + trade route with an assigned ship (food and wood out, alcohol home).</summary>
    private static (GameSimulation Sim, ScenarioBuilder B, SettlementState Home, SettlementState Colony) TwoIslands(ContentDatabase content, ScenarioOptions o, string id)
    {
        var (sim, b, home) = Founded(content, o, id);
        b.BuildEconomy(1, home, residences: 8);
        // Settlers drop a tier without food (DD-047): two more fishermen and the hunter (DD-044) keep it stocked.
        b.PlaceMany(1, home, new SiteRequest(AiContentIds.Fisherman), 2, required: false);
        b.Place(1, home, new SiteRequest(HuntingLodge), required: false);
        b.CompleteConstruction();
        b.UpgradeAllResidences(1, home);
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
        b.FillResidences(colony);
        var plantation = b.Place(1, colony, new SiteRequest(AiContentIds.Plantation))!;
        b.CompleteConstruction();
        b.PlaceNear(1, colony, AiContentIds.Distillery, plantation.Origin);
        b.CompleteConstruction();
        b.PlantAround(1, colony, plantation);
        b.EnsureGood(1, colony, AiContentIds.Sugarcane, 20);
        b.EnsureGood(1, colony, "alcohol", 10);
        b.EnsureGood(1, colony, AiContentIds.Wood, 20);

        b.Run(1, new CreateTradeRouteCommand("Home to Cane",
        [
            new RouteStopSpec(RouteStopKind.Settlement, home.Id,
            [
                new CargoInstructionSpec("food", CargoAction.Load, 10, MinSourceStock: 40),
                new CargoInstructionSpec("wood", CargoAction.Load, 20, MinSourceStock: 30),
                new CargoInstructionSpec("alcohol", CargoAction.Unload),
            ]),
            new RouteStopSpec(RouteStopKind.Settlement, colony.Id,
            [
                new CargoInstructionSpec("food", CargoAction.Unload, MaxDestinationStock: 25),
                new CargoInstructionSpec("wood", CargoAction.Unload, MaxDestinationStock: 25),
                new CargoInstructionSpec("alcohol", CargoAction.Load),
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

    /// <summary>Tiles between the pirate wave's spawn and its nest site in the Pirates scenario.</summary>
    public const int PirateApproachTiles = 24;

    /// <summary>DD-069 showcase: the Maritime two-island economy with pirates switched on after setup (crews created
    /// then, so the setup ran without them), goods in the colony Kontor worth a raid, a fully armed small warship at
    /// home and an unarmed small trading ship with cargo off the colony (surrenders automatically). Crew -1 arrives at
    /// once <see cref="PirateApproachTiles"/> from its nest site (setup shortcut on
    /// <see cref="PirateWaveSystem.ArriveNear"/>); the other crews keep the normal trigger.</summary>
    private static GameSimulation Pirates(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home, colony) = TwoIslands(content, o, "pirates");
        sim.State.Match.PirateMode = PirateMode.Normal;
        PirateRules.EnsureCrews(sim.State, content, Math.Max(sim.Map.Width, sim.Map.Height));
        foreach (var (res, amount) in new[] { ("tools", 20), ("cloth", 20), ("food", 30), ("bricks", 15) })
            b.EnsureGood(1, colony, res, amount);
        b.EnsureCoins(1, 10000);

        var homeTp = sim.State.Buildings[home.TradingPostBuildingId].Origin;
        var warSpot = WaterNavigation.For(sim).NearestNavigable(homeTp, 12) ?? homeTp;
        b.Run(1, new DevSpawnShipCommand(PirateWarship, warSpot.X + 0.5, warSpot.Y + 0.5));
        var warship = sim.State.Ships.Values.Last();
        warship.MountedCannons = content.GetShip(PirateWarship).MaxCannons;

        var colonyTp = sim.State.Buildings[colony.TradingPostBuildingId].Origin;
        var tradeSpot = WaterNavigation.For(sim).NearestNavigable(colonyTp, 12) ?? colonyTp;
        b.Run(1, new DevSpawnShipCommand(AiContentIds.Ship, tradeSpot.X + 0.5, tradeSpot.Y + 0.5));
        var trader = sim.State.Ships.Values.Last();
        var traderDef = content.GetShip(trader.DefId);
        MaritimeRules.AddCargo(trader, traderDef, "tools", 10);
        MaritimeRules.AddCargo(trader, traderDef, "cloth", 10);

        PirateWaveSystem.ArriveNear(sim, sim.State.PirateCrews[0], PirateApproachTiles);
        return sim;
    }

    private const string PirateWarship = "small_warship";

    // ---- land military (DD-071..076) ----

    public const string MilitaryTransport = "troop_transport";
    public const string MilitaryCastle = "castle";
    public const string MilitaryTower = "watchtower";
    /// <summary>Tiles of open water between the home coast and the troop transport.</summary>
    public const int MilitaryTransportOffshore = 10;
    /// <summary>Player 1's units: exactly the 12 slots of the troop transport (cavalry and cannoneers take 2).</summary>
    public static readonly (string Unit, int Count)[] MilitaryUnits = [("infantry", 4), ("cavalry", 2), ("musketeer", 2), ("cannoneer", 1)];
    public const int MilitaryDefenders = 3;
    private const int MilitaryHomeHouses = 14;
    private const int MilitaryAiHouses = 10;

    /// <summary>DD-071..076 showcase. Player 1: a town of citizen houses (setup shortcut; 14 × 15 residents unlock the
    /// castle, infantry and cavalry; musketeers and cannoneers need merchants and are only spawned), tavern and
    /// school, a castle and a doctor, weapons in stock, <see cref="MilitaryUnits"/> beside the castle and a troop
    /// transport <see cref="MilitaryTransportOffshore"/> tiles off the coast towards the AI. Player 2 (Medium AI, at
    /// war with player 1): its settlement on its start island with a watchtower beside the Kontor (citizen houses for
    /// the unlock, then set back to settlers so the AI stays below the castle unlock) and
    /// <see cref="MilitaryDefenders"/> infantry next to the Kontor; no weapons, so it cannot train more.</summary>
    private static GameSimulation Military(ContentDatabase content, ScenarioOptions o)
    {
        var sim = MatchFactory.Create(content, DevConfig(o, "military", "rich", aiCount: 1));
        var b = new ScenarioBuilder(sim);
        var (home, castle) = MilitaryHome(b);

        var castleDef = content.GetBuilding(castle.DefId);
        var ground = UnitRules.GroundNextTo(sim, castle, castleDef, 1) ?? castle.Origin;
        var k = 0;
        foreach (var (unit, count) in MilitaryUnits)
        {
            b.Run(1, new DevSpawnUnitsCommand(1, unit, count, ground.X + 0.5 + 2 * (k % 2), ground.Y + 0.5 + 2 * (k / 2)));
            k++;
        }

        var aiHome = MilitaryAiSettlement(b, content.Balance.TradingPostTiers.Count);
        b.Run(1, new DeclareWarCommand(2));
        var transportAt = Offshore(sim, sim.State.Buildings[home.TradingPostBuildingId].Origin, sim.State.Buildings[aiHome.TradingPostBuildingId].Origin);
        b.Run(1, new DevSpawnShipCommand(MilitaryTransport, transportAt.X + 0.5, transportAt.Y + 0.5));
        return sim;
    }

    /// <summary>Player 1's town of citizen houses with castle, doctor and weapons in stock.</summary>
    private static (SettlementState Home, BuildingState Castle) MilitaryHome(ScenarioBuilder b)
    {
        var sim = b.Sim;
        var home = b.FoundNearShip(1, b.FirstShip(1));
        b.SetTradingPostTier(home, sim.Content.Balance.TradingPostTiers.Count);
        b.BuildEconomy(1, home, residences: MilitaryHomeHouses);
        b.Place(1, home, new SiteRequest(HuntingLodge), required: false);
        b.CompleteConstruction();
        foreach (var house in Residences(sim, home)) UpgradeTo(b, 1, home, house, "citizens");
        b.FillResidences(home);
        var houses = Residences(sim, home);
        var centre = new TilePos((int)Math.Round(houses.Average(h => h.Origin.X + 1.0)), (int)Math.Round(houses.Average(h => h.Origin.Y + 1.0)));
        b.PlaceNear(1, home, School, centre, required: false);
        b.PlaceNear(1, home, Tavern, centre, required: false);
        b.CompleteConstruction();
        var castle = b.Place(1, home, new SiteRequest(MilitaryCastle))!;
        b.Place(1, home, new SiteRequest(Doctor), required: false);
        b.CompleteConstruction();
        foreach (var (res, amount) in new[] { ("food", 150), ("cloth", 80), ("alcohol", 80), ("wood", 60), ("tools", 40), ("bricks", 40),
                     ("swords", 30), ("muskets", 12), ("cannons", 6) })
            b.EnsureGood(1, home, res, amount);
        b.EnsureCoins(1, 20000);
        return (home, castle);
    }

    /// <summary>The AI's settlement on its start island (adopted as its home) with a watchtower next to the Kontor and a
    /// few infantry in front of it. <paramref name="tier"/>: what its houses are in the end, citizens keep the castle unlocked.</summary>
    private static SettlementState MilitaryAiSettlement(ScenarioBuilder b, int maxTier, int houses = MilitaryAiHouses, string tier = "settlers")
    {
        var sim = b.Sim;
        var aiShip = b.FirstShip(2);
        var aiIsland = sim.Map.Definition.StartPositions.First(p => p.Index == sim.State.Players[2].StartPositionIndex).HomeIslandId;
        var shore = NearestWater(sim, sim.Map.GetIsland(aiIsland!)!.Anchor);
        b.TeleportShip(aiShip, shore.X + 0.5, shore.Y + 0.5);
        var aiHome = b.FoundNearShip(2, aiShip, aiIsland);
        b.BuildEconomy(2, aiHome, residences: houses);
        b.CompleteConstruction();
        b.SetTradingPostTier(aiHome, maxTier);
        // Setup shortcut: citizens unlock the watchtower (100 settlers); settlers afterwards keep the castle locked.
        foreach (var house in Residences(sim, aiHome)) UpgradeTo(b, 2, aiHome, house, "citizens");
        b.FillResidences(aiHome);
        var kontor = sim.State.Buildings[aiHome.TradingPostBuildingId];
        b.PlaceNear(2, aiHome, MilitaryTower, kontor.Origin);
        b.CompleteConstruction();
        foreach (var house in Residences(sim, aiHome)) SetTier(b, 2, aiHome, house, tier);
        b.FillResidences(aiHome);
        b.AdoptAiSettlements(2, aiHome);
        var kontorDef = sim.Content.GetBuilding(kontor.DefId);
        var ground = UnitRules.GroundNextTo(sim, kontor, kontorDef, 2) ?? kontor.Origin;
        b.Run(2, new DevSpawnUnitsCommand(2, "infantry", MilitaryDefenders, ground.X + 0.5, ground.Y + 0.5));
        return aiHome;
    }

    /// <summary>Land Military: a land tile on the AI's home island for the troops to land at, 8 to 20 tiles from its
    /// Kontor and as far from its watchtower as possible (null without AI settlement).</summary>
    public static TilePos? MilitaryLandingTarget(GameSimulation sim)
    {
        if (sim.State.Settlements.Values.Where(s => s.OwnerId == 2).OrderBy(s => s.Id).FirstOrDefault() is not { } aiHome) return null;
        var kontor = sim.State.Buildings[aiHome.TradingPostBuildingId];
        var tower = sim.State.Buildings.Values.Where(x => x.OwnerId == 2 && x.DefId == MilitaryTower).OrderBy(x => x.Id).FirstOrDefault();
        var nav = LandNavigation.For(sim);
        var anchor = tower?.Origin ?? kontor.Origin;
        var island = sim.Map.GetIslandIndex(kontor.Origin);
        var component = UnitRules.GroundNextTo(sim, kontor, sim.Content.GetBuilding(kontor.DefId), 1) is { } g ? nav.IslandComponentOf(g) : 0;
        TilePos? best = null;
        var bestScore = -1;
        for (var y = kontor.Origin.Y - 20; y <= kontor.Origin.Y + 20; y++)
        for (var x = kontor.Origin.X - 20; x <= kontor.Origin.X + 20; x++)
        {
            var p = new TilePos(x, y);
            if (!sim.Map.InBounds(p) || sim.Map.GetIslandIndex(p) != island || !nav.IsPassable(p, 1)
                || (component != 0 && nav.IslandComponentOf(p) != component)) continue;
            var dk = (x - kontor.Origin.X) * (x - kontor.Origin.X) + (y - kontor.Origin.Y) * (y - kontor.Origin.Y);
            if (dk < 8 * 8 || dk > 20 * 20) continue;
            var score = (x - anchor.X) * (x - anchor.X) + (y - anchor.Y) * (y - anchor.Y);
            if (score > bestScore) { bestScore = score; best = p; }
        }
        return best;
    }

    /// <summary>Open water <see cref="MilitaryTransportOffshore"/> tiles beyond the coast, walking from
    /// <paramref name="from"/> towards <paramref name="towards"/> (else the nearest navigable tile).</summary>
    private static TilePos Offshore(GameSimulation sim, TilePos from, TilePos towards)
    {
        var nav = WaterNavigation.For(sim);
        double dx = towards.X - from.X, dy = towards.Y - from.Y;
        var len = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
        dx /= len;
        dy /= len;
        TilePos? last = null;
        var water = 0;
        for (var step = 1; step < (int)len && water < MilitaryTransportOffshore; step++)
        {
            var p = new TilePos((int)Math.Floor(from.X + 0.5 + dx * step), (int)Math.Floor(from.Y + 0.5 + dy * step));
            if (!sim.Map.InBounds(p)) break;
            if (nav.IsNavigable(p)) { last = p; water++; }
            else if (water > 0) break;
        }
        return last ?? nav.NearestNavigable(from, 40) ?? from;
    }

    private const int FinanceSettlerHouses = 2;

    /// <summary>Developed settlement with pioneers and settlers (two tax sliders), heavy upkeep and an almost empty
    /// treasury: at default taxes it slides toward debt, raised taxes recover it.</summary>
    private static GameSimulation Finance(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home) = Founded(content, o, "finance");
        b.BuildEconomy(1, home, residences: 8);
        b.Place(1, home, new SiteRequest(AiContentIds.Fisherman), required: false);
        b.Place(1, home, new SiteRequest(HuntingLodge), required: false);
        b.PlaceMany(1, home, new SiteRequest(AiContentIds.Storage), 2, required: false);
        b.Place(1, home, new SiteRequest(AiContentIds.Weaver), required: false);
        b.Place(1, home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 12), required: false);
        b.CompleteConstruction();
        b.UpgradeResidences(1, home, FinanceSettlerHouses);
        b.FillResidences(home);
        b.EnsureGood(1, home, "food", 80);
        ScenarioBuilder.SetTreasury(sim, 1, 150);
        return sim;
    }

    private static GameSimulation Skirmish(ContentDatabase content, ScenarioOptions o)
    {
        var config = MatchConfigs.EconomicSkirmish(o.PlayerName, o.VictoryTarget, o.Seed);
        config.DevMode = true;
        config.ScenarioId = "skirmish";
        config.DisastersEnabled = false;
        config.PirateMode = PirateMode.Off;
        config.NativeMode = NativeMode.Off;
        return MatchFactory.Create(content, config);
    }

    private static GameSimulation SaveResume(ContentDatabase content, ScenarioOptions o)
    {
        var (sim, b, home, _) = TwoIslands(content, o, "save_resume");
        // DD-047: one citizen house without tavern and school (not built here) runs its downgrade timer during the
        // warmup, so a save mid-countdown covers it; it drops to settlers after the tolerance.
        var citizen = Residences(sim, home).OrderBy(h => h.Id).First();
        UpgradeTo(b, 1, home, citizen, "citizens");
        b.FillResidences(home);
        sim.RunTicks(SimTime.SecondsToTicks(o.WarmupSeconds));
        return sim;
    }

    // ---- Anno economy (DD-055..064) ----

    private const int AnnoCoreHouses = 14;
    private const int AnnoOuterHouses = 10;
    /// <summary>Ore left in the home iron mountain at start: the mine (1 t per minute) runs dry after about 3 minutes.</summary>
    public const int AnnoOreLeft = 3;
    private const int AnnoPlazaTiles = 6;
    private const int AnnoPavedTiles = 24;
    private const int AnnoBrownFields = 4;
    private const string WaterMill = "water_mill";
    public const string LargeShipyard = "large_shipyard";
    public const string HarbourOffice = "harbour_office";
    public const string LargeShip = "large_trading_ship";

    /// <summary>Showcase of the DD-055..064 economy for player 1 (home island) next to a Medium AI (player 2, its own
    /// start island). Home: a merchant town (500+ merchants unlock the large shipyard) with its services, an iron mine
    /// on a mountain set to <see cref="AnnoOreLeft"/> t (setup shortcut on <see cref="GameState.MineReserves"/>) plus
    /// smelter and tool smith, grain farms with fields on green and brown soil (DD-057), a water mill at a river (else
    /// a windmill) and a bakery, plaza and paved tiles laid over the roads nearest the marketplace (DD-058), a large
    /// shipyard and a harbour office (DD-060), a large trading ship next to the starting ship, a market cart (DD-062),
    /// the monument unlocked (setup shortcut on <see cref="PlayerState.MonumentUnlocked"/>, DD-063) and generous coins
    /// and goods. The AI settlement sells cloth and tools and buys alcohol in its trade menu (DD-061); the large ship
    /// runs a route that buys there and unloads at home.</summary>
    private static GameSimulation AnnoEconomy(ContentDatabase content, ScenarioOptions o)
    {
        var sim = MatchFactory.Create(content, DevConfig(o, "economy2", "rich", aiCount: 1));
        var b = new ScenarioBuilder(sim);
        var maxTier = content.Balance.TradingPostTiers.Count;
        var home = b.FoundNearShip(1, b.FirstShip(1));
        b.SetTradingPostTier(home, maxTier);
        var market = AnnoTown(b, home);

        // A further marketplace widens the territory for the mine, fields and the coast buildings.
        b.Place(1, home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 16), required: false);
        b.CompleteConstruction();
        b.PlaceMany(1, home, new SiteRequest(AiContentIds.Storage, SiteFocus.Ring, RingDistance: 14), StorageExtensions, required: false);
        b.CompleteConstruction();

        AnnoMine(b, home);
        AnnoFields(b, home);
        b.Place(1, home, new SiteRequest(LargeShipyard), required: false);
        b.Place(1, home, new SiteRequest(HarbourOffice), required: false);
        b.CompleteConstruction();
        AnnoRoads(b, home, market);

        var aiHome = AnnoAiSettlement(b, maxTier);
        AnnoFleet(b, home, aiHome);
        b.EnsureCoins(1, 5000);
        b.Run(1, new RequestMarketCartCommand(market.Id));
        sim.State.Players[1].MonumentUnlocked = true;

        foreach (var (res, amount) in new[] { ("wood", 150), ("tools", 80), ("bricks", 120), ("food", 250), ("cloth", 120),
                     ("alcohol", 200), ("tobacco_products", 150), ("spices", 150), ("cocoa", 150), ("clothes", 60), ("jewelry", 40) })
            b.EnsureGood(1, home, res, amount);
        b.EnsureCoins(1, 50000);
        return sim;
    }

    /// <summary>Merchant town: core houses around the first marketplace, its entry services (DD-047), outer houses
    /// around the school, all lifted to merchants (setup shortcut) and covered as in <see cref="BuildChains"/>.
    /// Returns the first marketplace.</summary>
    private static BuildingState AnnoTown(ScenarioBuilder b, SettlementState home)
    {
        var sim = b.Sim;
        b.BuildEconomy(1, home, residences: AnnoCoreHouses);
        b.PlaceMany(1, home, new SiteRequest(AiContentIds.Fisherman), 2, required: false);
        b.Place(1, home, new SiteRequest(HuntingLodge), required: false);
        b.CompleteConstruction();
        foreach (var house in Residences(sim, home)) UpgradeTo(b, 1, home, house, "merchants");
        b.FillResidences(home);

        var market = sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Marketplace).OrderBy(x => x.Id).First();
        var houses = Residences(sim, home);
        var centre = new TilePos((int)Math.Round(houses.Average(h => h.Origin.X + 1.0)), (int)Math.Round(houses.Average(h => h.Origin.Y + 1.0)));
        var school = b.PlaceNear(1, home, School, centre)!;
        b.PlaceNear(1, home, Tavern, centre);
        b.CompleteConstruction();
        foreach (var id in new[] { Church, PublicBath })
        {
            b.PlaceNear(1, home, id, market.Origin);
            b.CompleteConstruction();
        }
        string[] entry = [AiContentIds.Marketplace, AiContentIds.Chapel, Tavern, School, Church, PublicBath];
        RelocateUncovered(b, 1, home, entry);
        var outer = b.PlaceMany(1, home, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, school.Origin), AnnoOuterHouses, required: false);
        b.CompleteConstruction();
        foreach (var house in outer) UpgradeTo(b, 1, home, house, "merchants");
        b.FillResidences(home);
        for (var round = 0; round < 3 && Residences(sim, home).Any(h => !TownServicesCovered(sim, h, entry)); round++)
        {
            foreach (var id in entry) CoverResidences(b, 1, home, id);
            RelocateUncovered(b, 1, home, entry);
        }
        SwapUncoveredTiers(b, 1, home, entry);
        b.FillResidences(home);
        return market;
    }

    /// <summary>DD-056: iron mine (+ smelter and tool smith at its mouth) on a mountain that is almost exhausted.</summary>
    private static void AnnoMine(ScenarioBuilder b, SettlementState home)
    {
        var sim = b.Sim;
        var deposits = sim.Map.IronDeposits(home.IslandId);
        if (deposits.Count == 0) return;
        b.PlaceNear(1, home, AiContentIds.Marketplace, deposits[0], required: false);
        b.CompleteConstruction();
        if (b.PlaceNear(1, home, IronMine, deposits[0], required: false) is not { } mine) return;
        var mouth = MiningRules.Entrance(mine.Origin, sim.Content.GetBuilding(mine.DefId), mine.Rotation);
        b.PlaceNear(1, home, IronSmelter, mouth, required: false);
        b.CompleteConstruction();
        b.PlaceNear(1, home, ToolSmith, mouth, required: false);
        b.CompleteConstruction();
        if (MineRules.MountainAt(sim, mine.Origin) is { } mountain)
            sim.State.MineReserves[mountain.Key] = new MineReserveState { Remaining = AnnoOreLeft };
    }

    /// <summary>DD-057: two grain farms beside a brown soil patch (fields on green and brown soil), a water mill at the
    /// river (windmill if no river site) and a bakery.</summary>
    private static void AnnoFields(ScenarioBuilder b, SettlementState home)
    {
        var sim = b.Sim;
        var map = sim.Map;
        var tp = sim.State.Buildings[home.TradingPostBuildingId].Origin;
        var soil = SoilMap.For(map);
        TilePos? brown = null;
        var best = int.MaxValue;
        for (var idx = 0; idx < sim.State.TerritorySettlement.Length; idx++)
        {
            if (sim.State.TerritorySettlement[idx] != home.Id || !soil.IsBrown(idx) || !sim.Grid.IsFree(idx)) continue;
            var p = map.PosOf(idx);
            var d = (p.X - tp.X) * (p.X - tp.X) + (p.Y - tp.Y) * (p.Y - tp.Y);
            if (d < best) { best = d; brown = p; }
        }
        var waterMill = ReachRiver(b, home) is { } river ? b.PlaceNear(1, home, WaterMill, river, required: false) : null;
        b.CompleteConstruction();
        var grain = waterMill is not null ? b.PlaceNear(1, home, GrainFarm, waterMill.Origin, required: false) : null;
        grain ??= brown is { } focus ? b.PlaceNear(1, home, GrainFarm, focus, required: false) : null;
        grain ??= b.Place(1, home, new SiteRequest(GrainFarm, SiteFocus.Ring, RingDistance: 12), required: false);
        if (grain is null) return;
        b.PlaceNear(1, home, GrainFarm, brown ?? grain.Origin, required: false);
        b.CompleteConstruction();
        var mill = waterMill ?? b.PlaceNear(1, home, Windmill, grain.Origin, required: false);
        b.CompleteConstruction();
        if (mill is not null) b.PlaceNear(1, home, Bakery, mill.Origin, required: false);
        b.CompleteConstruction();
        foreach (var farm in sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == GrainFarm).ToList())
            b.PlantAround(1, home, farm);
        PlantBrown(b, home, grain);
    }

    /// <summary>Widens the territory with marketplaces toward the island's river tile nearest the Trading Post until a
    /// river tile lies inside it (at most <see cref="RiverMarketplaces"/>). Returns that river tile, or null.</summary>
    private static TilePos? ReachRiver(ScenarioBuilder b, SettlementState home)
    {
        var sim = b.Sim;
        var map = sim.Map;
        var tp = sim.State.Buildings[home.TradingPostBuildingId].Origin;
        var island = map.GetIslandIndex(tp);
        var rivers = Enumerable.Range(0, sim.State.TerritorySettlement.Length)
            .Where(i => map.GetTerrain(i) == TerrainType.River && map.GetIslandIndex(i) == island)
            .Select(i => map.PosOf(i))
            .OrderBy(p => (p.X - tp.X) * (p.X - tp.X) + (p.Y - tp.Y) * (p.Y - tp.Y)).ThenBy(p => p.Y).ThenBy(p => p.X).ToList();
        if (rivers.Count == 0) return null;
        for (var i = 0; ; i++)
        {
            var inside = rivers.Where(p => sim.State.TerritorySettlement[map.Index(p)] == home.Id).Cast<TilePos?>().FirstOrDefault();
            if (inside is not null || i >= RiverMarketplaces) return inside;
            if (b.PlaceNear(1, home, AiContentIds.Marketplace, rivers[0], required: false) is null) return null;
            b.CompleteConstruction();
        }
    }

    private const int RiverMarketplaces = 4;

    /// <summary>Tops up a few ripe fields on free brown tiles in the farm's reach so both soils are on show.</summary>
    private static void PlantBrown(ScenarioBuilder b, SettlementState home, BuildingState farm)
    {
        var sim = b.Sim;
        var def = sim.Content.GetBuilding(farm.DefId);
        if (def.Harvest is not { Crop: { } crop } harvest) return;
        var soil = SoilMap.For(sim.Map);
        var planted = 0;
        for (var y = farm.Origin.Y - harvest.Radius; y <= farm.Origin.Y + harvest.Radius + 1 && planted < AnnoBrownFields; y++)
        for (var x = farm.Origin.X - harvest.Radius; x <= farm.Origin.X + harvest.Radius + 1 && planted < AnnoBrownFields; x++)
        {
            var tile = new TilePos(x, y);
            if (!sim.Map.InBounds(tile) || !soil.IsBrown(sim.Map.Index(tile))) continue;
            var cmd = new PlantCommand([tile], crop);
            b.EnsureCost(1, home, PlacementCheck.PlantCost(sim.Content, crop));
            if (!sim.Validate(1, cmd).Success) continue;
            b.Run(1, cmd);
            sim.Grid.ResetGrowth(sim.Map.Index(tile), sim.State.Tick);
            planted++;
        }
    }

    /// <summary>DD-058: the plain land roads nearest the first marketplace become a plaza (I), the next ones paving.</summary>
    private static void AnnoRoads(ScenarioBuilder b, SettlementState home, BuildingState market)
    {
        var sim = b.Sim;
        var map = sim.Map;
        var roads = new List<(int D, TilePos Tile)>();
        for (var idx = 0; idx < sim.State.TerritorySettlement.Length; idx++)
        {
            if (sim.State.TerritorySettlement[idx] != home.Id || !sim.Grid.HasRoad(idx) || sim.Grid.RoadSpeedPercent(idx) != 100) continue;
            if (map.GetTerrain(idx) is not (TerrainType.Grass or TerrainType.Forest)) continue;
            var p = map.PosOf(idx);
            roads.Add(((p.X - market.Origin.X) * (p.X - market.Origin.X) + (p.Y - market.Origin.Y) * (p.Y - market.Origin.Y), p));
        }
        var ordered = roads.OrderBy(r => r.D).ThenBy(r => r.Tile.Y).ThenBy(r => r.Tile.X).Select(r => r.Tile).ToList();
        b.EnsureGood(1, home, "bricks", 3 * (AnnoPlazaTiles + AnnoPavedTiles));
        b.EnsureCoins(1, 20 * (AnnoPlazaTiles + AnnoPavedTiles) + 1000);
        var plaza = new PlaceRoadCommand(ordered.Take(AnnoPlazaTiles).ToList(), RoadKind.Plaza1);
        if (sim.Validate(1, plaza).Success) b.Run(1, plaza);
        var paved = new PlaceRoadCommand(ordered.Skip(AnnoPlazaTiles).Take(AnnoPavedTiles).ToList(), RoadKind.Paved);
        if (sim.Validate(1, paved).Success) b.Run(1, paved);
    }

    /// <summary>The Medium AI's settlement on its start island (adopted as its home): a small economy, the highest
    /// Trading Post tier and a trade menu that sells cloth and tools and buys alcohol (DD-061, trader prices).</summary>
    private static SettlementState AnnoAiSettlement(ScenarioBuilder b, int maxTier)
    {
        var sim = b.Sim;
        var aiShip = b.FirstShip(2);
        var aiIsland = sim.Map.Definition.StartPositions.First(p => p.Index == sim.State.Players[2].StartPositionIndex).HomeIslandId;
        var shore = NearestWater(sim, sim.Map.GetIsland(aiIsland!)!.Anchor);
        b.TeleportShip(aiShip, shore.X + 0.5, shore.Y + 0.5);
        var aiHome = b.FoundNearShip(2, aiShip, aiIsland);
        b.BuildEconomy(2, aiHome, residences: 8);
        b.CompleteConstruction();
        b.SetTradingPostTier(aiHome, maxTier);
        b.AdoptAiSettlements(2, aiHome);
        foreach (var (res, amount) in new[] { ("cloth", 60), ("tools", 50), ("food", 80) }) b.EnsureGood(2, aiHome, res, amount);
        foreach (var (res, mode, limit) in new[] { ("cloth", TradeOfferMode.Sell, 10), ("tools", TradeOfferMode.Sell, 20), ("alcohol", TradeOfferMode.Buy, 40) })
        {
            var cmd = new SetTradeOfferCommand(aiHome.Id, res, mode, limit, TradeOfferRules.DefaultPrice(sim.Content, res, mode));
            if (sim.Validate(2, cmd).Success) b.Run(2, cmd);
        }
        return aiHome;
    }

    /// <summary>DD-060: a large trading ship beside the starting ship, on a route that buys cloth and tools from the
    /// AI's trade menu and unloads them at home; the large shipyard queues a small ship (built faster there).</summary>
    private static void AnnoFleet(ScenarioBuilder b, SettlementState home, SettlementState aiHome)
    {
        var sim = b.Sim;
        var first = b.FirstShip(1);
        var spot = WaterNavigation.For(sim).NearestNavigable(new TilePos((int)first.X + 2, (int)first.Y), 12) ?? new TilePos((int)first.X, (int)first.Y);
        b.Run(1, new DevSpawnShipCommand(LargeShip, spot.X + 0.5, spot.Y + 0.5));
        var large = sim.State.Ships.Values.Last();
        b.Run(1, new CreateTradeRouteCommand($"{home.Name} to {aiHome.Name}",
        [
            new RouteStopSpec(RouteStopKind.ForeignSettlement, aiHome.Id,
            [
                new CargoInstructionSpec("cloth", CargoAction.Load, 20),
                new CargoInstructionSpec("tools", CargoAction.Load, 10),
            ]),
            new RouteStopSpec(RouteStopKind.Settlement, home.Id,
            [
                new CargoInstructionSpec("cloth", CargoAction.Unload),
                new CargoInstructionSpec("tools", CargoAction.Unload),
            ]),
        ]));
        b.Run(1, new AssignShipToRouteCommand(sim.State.TradeRoutes.Values.Where(r => r.OwnerId == 1).Max(r => r.Id), large.Id));
        var yard = sim.State.Buildings.Values.FirstOrDefault(x => x.OwnerId == 1 && x.DefId == LargeShipyard);
        if (yard is null) return;
        var ship = sim.Content.FindShip(AiContentIds.Ship)!;
        b.EnsureCost(1, home, ship.BuildCost);
        var build = new BuildShipCommand(yard.Id, AiContentIds.Ship);
        if (sim.Validate(1, build).Success) b.Run(1, build);
    }

    // ---- production chains ----

    /// <summary>Player 1 (human, west_isle) and player 2 (Medium AI, east_isle) each start with every production
    /// chain built and completed: wood, fish, cloth, bricks (quarry + 2 stonemasons), food (grain → flour → food,
    /// cattle → food), tools (iron mine → smelter → tool smith), hunting lodge, tailor and the weapon smiths (DD-044),
    /// and a town of merchant houses (DD-046) with one aristocrat house, every house within reach of the services its
    /// tier needs (DD-047) and goods seeded for about an hour at DD-048 consumption; colony stock shipped home by one
    /// route per colony (<see cref="HomeRoutes"/>) extends that further.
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
        var spice = SpiceColony(b, 1);

        var aiShip = b.FirstShip(2);
        var aiIsland = sim.Map.Definition.StartPositions.First(p => p.Index == sim.State.Players[2].StartPositionIndex).HomeIslandId;
        var shore = NearestWater(sim, sim.Map.GetIsland(aiIsland!)!.Anchor);
        b.TeleportShip(aiShip, shore.X + 0.5, shore.Y + 0.5);
        var aiHome = b.FoundNearShip(2, aiShip, aiIsland);
        BuildChains(b, 2, aiHome);
        var aiColony = SugarColony(b, 2);
        var aiSpice = SpiceColony(b, 2);
        GoldChain(b, 2, aiColony);
        GoldChain(b, 1, colony);
        b.AdoptAiSettlements(2, aiHome, aiColony);
        HomeRoutes(b, 1, home, colony, spice);
        var aiRoute = HomeRoutes(b, 2, aiHome, aiColony, aiSpice);
        // The AI keeps the scenario route as its colony route instead of creating its own (first ship stays its main ship).
        if (aiRoute != 0) sim.State.AiStates[2].TradeRouteId = aiRoute;
        return sim;
    }

    /// <summary>Colony goods each colony route ships home (DD-044 chains; cloth also feeds the home tailor), plus food.
    /// Jewelry is listed first: at DD-048 consumption the home stock of alcohol stays near capacity, and a hold full of
    /// alcohol would never make room for it.</summary>
    private static readonly string[] SugarGoods = ["jewelry", "tobacco_products", "alcohol", "food"];
    private static readonly string[] SpiceGoods = ["spices", "cocoa", "cloth", "food"];
    private const int ColonyStorageExtensions = 2;

    /// <summary>One trade route per colony with the colony's founding ship, which starts at the colony: it loads the
    /// colony goods and food there and unloads them at home (4 cargo slots). The merchant town consumes far more than
    /// one plantation per chain makes, so each colony gets the highest Trading Post tier, storage extensions and a
    /// stock of its goods (as if it had been producing for a while) that the ship brings home after the home stock.
    /// Returns the sugar colony route id (0 if none).</summary>
    private static int HomeRoutes(ScenarioBuilder b, int pid, SettlementState home, SettlementState? sugar, SettlementState? spice)
    {
        var ships = b.Sim.State.Ships.Values.Where(s => s.OwnerId == pid).OrderBy(s => s.Id).Skip(1).ToList();
        var first = 0;
        var k = 0;
        foreach (var (colony, goods) in new[] { (sugar, SugarGoods), (spice, SpiceGoods) })
        {
            if (colony is null || k >= ships.Count) continue;
            b.SetTradingPostTier(colony, b.Sim.Content.Balance.TradingPostTiers.Count);
            b.PlaceMany(pid, colony, new SiteRequest(AiContentIds.Storage), ColonyStorageExtensions, required: false);
            b.CompleteConstruction();
            foreach (var good in goods) b.EnsureGood(pid, colony, good, colony.Capacity);
            var id = HomeRoute(b, pid, home, colony, goods, ships[k++]);
            if (first == 0) first = id;
        }
        return first;
    }

    private static int HomeRoute(ScenarioBuilder b, int pid, SettlementState home, SettlementState colony, string[] goods, ShipState ship)
    {
        var sim = b.Sim;
        b.Run(pid, new CreateTradeRouteCommand($"{home.Name} to {colony.Name}",
        [
            new RouteStopSpec(RouteStopKind.Settlement, home.Id, [.. goods.Select(g => new CargoInstructionSpec(g, CargoAction.Unload))]),
            new RouteStopSpec(RouteStopKind.Settlement, colony.Id, [.. goods.Select(g => new CargoInstructionSpec(g, CargoAction.Load))]),
        ]));
        var routeId = sim.State.TradeRoutes.Values.Where(r => r.OwnerId == pid).Max(r => r.Id);
        b.Run(pid, new AssignShipToRouteCommand(routeId, ship.Id, StartStopIndex: 1));
        return routeId;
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
    /// lower-tier requirements). A first batch of <see cref="CoreHouses"/> goes straight to merchants (300 merchants
    /// unlock every building but the gunsmith); bricks, iron, grain and the public buildings then take their sites
    /// before a second batch of <see cref="OuterHouses"/> fills in around the school. Planned: 2 settler, 2 citizen,
    /// 18 merchant and 1 aristocrat house; a house no free site brings within reach of its services swaps tiers or
    /// drops (setup only), which the spare merchant houses absorb (still ≥ 400 merchants, ≥ 200 citizens for tailor,
    /// cotton and cocoa, ≥ 120 settlers for iron).</summary>
    private const int CoreHouses = 12;
    private const int OuterHouses = 11;
    private static readonly string[] OuterTiers = ["merchants", "merchants", "merchants", "merchants", "merchants", "merchants", "merchants", "citizens", "citizens", "settlers", "settlers"];
    private const int StorageExtensions = 4;
    private const int ExtraFishermen = 4;
    private const string Church = "church";
    private const string PublicBath = "public_bath";
    private const string College = "college";
    private const string Theatre = "theatre";

    private static void BuildChains(ScenarioBuilder b, int pid, SettlementState home)
    {
        var sim = b.Sim;
        b.BuildEconomy(pid, home, residences: CoreHouses);
        foreach (var house in Residences(sim, home)) UpgradeTo(b, pid, home, house, "merchants");
        b.FillResidences(home);

        // Bricks (quarry on rock, two stonemasons at its entrance) and the tailor beside the weaver come first, before
        // the services and the second batch of houses take the free sites there.
        var quarry = b.Place(pid, home, new SiteRequest(AiContentIds.Quarry))!;
        b.CompleteConstruction();
        var quarryMouth = MiningRules.Entrance(quarry.Origin, sim.Content.GetBuilding(quarry.DefId), quarry.Rotation);
        b.PlaceNear(pid, home, AiContentIds.Stonemason, quarryMouth);
        b.PlaceNear(pid, home, AiContentIds.Stonemason, quarryMouth);
        b.CompleteConstruction();
        var weaver = sim.State.Buildings.Values.First(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Weaver);
        b.PlaceNear(pid, home, Tailor, weaver.Origin);
        b.CompleteConstruction();
        // Iron: claim the iron mountain with a marketplace, then mine → smelter → tool smith, and the weapon smiths
        // around the smelter (DD-044; a seeded iron stock keeps all four iron consumers busy). The gunsmith needs 400
        // merchants and follows the second batch of houses.
        var deposit = sim.Map.IronDeposits(home.IslandId)[0];
        b.PlaceNear(pid, home, AiContentIds.Marketplace, deposit);
        b.CompleteConstruction();
        var mine = b.PlaceNear(pid, home, IronMine, deposit)!;
        var mouth = MiningRules.Entrance(mine.Origin, sim.Content.GetBuilding(mine.DefId), mine.Rotation);
        b.PlaceNear(pid, home, IronSmelter, mouth);
        b.CompleteConstruction();
        b.PlaceNear(pid, home, ToolSmith, mouth);
        b.PlaceNear(pid, home, Swordsmith, mouth);
        b.PlaceNear(pid, home, CannonFoundry, mouth);
        b.CompleteConstruction();
        // Two further marketplaces: one at the edge of the town, one where it claims the most new land for the chains.
        b.Place(pid, home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 16), required: false);
        b.CompleteConstruction();
        b.Place(pid, home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Expand), required: false);
        b.CompleteConstruction();
        // Food: grain farms → windmill → bakery, with their fields, before the houses take the land.
        var grain = b.Place(pid, home, new SiteRequest(GrainFarm, SiteFocus.Ring, RingDistance: 12))!;
        b.PlaceNear(pid, home, GrainFarm, grain.Origin);
        b.CompleteConstruction();
        // Fields first: they fill the narrow ring around the farms (DD-101) before mill and bakery can stand on it.
        foreach (var farm in sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == GrainFarm).ToList())
            b.PlantAround(pid, home, farm);
        var mill = b.PlaceNear(pid, home, Windmill, grain.Origin)!;
        b.CompleteConstruction();
        b.PlaceNear(pid, home, Bakery, mill.Origin);
        b.CompleteConstruction();
        // Storage for the stock seeded at the end: highest Trading Post tier (DD-034, developed home) plus extensions.
        b.PlaceMany(pid, home, new SiteRequest(AiContentIds.Storage, SiteFocus.Ring, RingDistance: 14), StorageExtensions, required: false);
        b.CompleteConstruction();
        b.SetTradingPostTier(home, sim.Content.Balance.TradingPostTiers.Count);
        // Services beside the residences (DD-047: a house whose tier misses an entry service drops a tier). Tavern and
        // school (DD-040) at the centre of the houses. Core houses out of reach of a service move next to it, the second
        // batch of houses fills in around the school, extra services and moves cover the rest.
        var market = sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Marketplace).OrderBy(x => x.Id).First();
        var houses = Residences(sim, home);
        var centre = new TilePos((int)Math.Round(houses.Average(h => h.Origin.X + 1.0)), (int)Math.Round(houses.Average(h => h.Origin.Y + 1.0)));
        var school = b.PlaceNear(pid, home, School, centre)!;
        b.PlaceNear(pid, home, Tavern, centre);
        b.CompleteConstruction();
        // DD-046: church and public bath (merchants), college and theatre (aristocrats) with their larger radius, all
        // before the second batch of houses.
        foreach (var id in new[] { Church, PublicBath, College, Theatre })
        {
            b.PlaceNear(pid, home, id, market.Origin);
            b.CompleteConstruction();
        }
        string[] basic = [AiContentIds.Marketplace, AiContentIds.Chapel, Tavern, School];
        RelocateUncovered(b, pid, home, basic);
        var outer = b.PlaceMany(pid, home, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, school.Origin), OuterHouses);
        b.CompleteConstruction();
        for (var i = 0; i < outer.Count; i++) UpgradeTo(b, pid, home, outer[i], OuterTiers[i]);
        b.FillResidences(home);
        b.PlaceNear(pid, home, Gunsmith, mouth);
        b.CompleteConstruction();
        foreach (var id in basic) CoverResidences(b, pid, home, id);
        string[] entry = [.. basic, Church, PublicBath];
        for (var round = 0; round < 3 && Residences(sim, home).Any(h => !TownServicesCovered(sim, h, entry)); round++)
        {
            foreach (var id in entry) CoverResidences(b, pid, home, id);
            RelocateUncovered(b, pid, home, entry);
        }
        SwapUncoveredTiers(b, pid, home, entry);
        // One merchant house within reach of college and theatre goes on to aristocrats (DD-046 showcase).
        var aristocrat = Residences(sim, home).FirstOrDefault(r => r.Residence!.TierId == "merchants"
            && new[] { AiContentIds.Marketplace, AiContentIds.Chapel, Tavern, School, Church, PublicBath, College, Theatre }
                .All(id => WellCovered(sim, r, id)));
        if (aristocrat is not null) UpgradeTo(b, pid, home, aristocrat, "aristocrats");
        b.FillResidences(home);
        // The houses and services fill the core territory: a further marketplace widens it for the food chains.
        b.Place(pid, home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 16), required: false);
        b.CompleteConstruction();

        // Food: cattle farms → butcher (grain came first).
        var cattle = b.Place(pid, home, new SiteRequest(CattleFarm, SiteFocus.Ring, RingDistance: 12))!;
        b.PlaceNear(pid, home, CattleFarm, cattle.Origin);
        b.CompleteConstruction();
        var butcher = b.PlaceNear(pid, home, Butcher, cattle.Origin)!;
        b.CompleteConstruction();
        // A crowded territory can push the butcher away from the pastures: a third cattle farm beside it.
        b.PlaceNear(pid, home, CattleFarm, butcher.Origin, required: false);
        b.CompleteConstruction();
        // Later chain buildings may stand on trees planted by BuildEconomy: top the foresters up again.
        foreach (var forester in sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == AiContentIds.Forester).ToList())
            b.PlantAround(pid, home, forester);
        // DD-044: hunter in the natural forest.
        b.Place(pid, home, new SiteRequest(HuntingLodge));
        b.CompleteConstruction();
        // Extra fishermen for the large merchant town. Its needs exceed the home production, so the stock below is
        // seeded (DD-048 consumption: about an hour for spices and tobacco products; the colony routes ship more in).
        b.PlaceMany(pid, home, new SiteRequest(AiContentIds.Fisherman), ExtraFishermen, required: false);
        b.CompleteConstruction();
        foreach (var (res, amount) in new[] { ("wood", 60), ("tools", 30), ("bricks", 20), ("iron", 30), ("food", 300),
                     ("cloth", 150), ("alcohol", 300), ("tobacco_products", 200), ("spices", 200), ("cocoa", 300),
                     ("clothes", 60), ("jewelry", 40) })
            b.EnsureGood(pid, home, res, amount);
    }

    private static List<BuildingState> Residences(GameSimulation sim, SettlementState home) =>
        sim.State.Buildings.Values.Where(r => r.SettlementId == home.Id && r.Residence is not null).ToList();

    /// <summary>Setup shortcut: upgrades one residence tier by tier up to <paramref name="tierId"/> (costs funded).</summary>
    private static void UpgradeTo(ScenarioBuilder b, int pid, SettlementState home, BuildingState house, string tierId)
    {
        while (house.Residence!.TierId != tierId && b.Sim.Content.GetTier(house.Residence.TierId).Upgrade is { } upgrade)
        {
            b.EnsureCost(pid, home, upgrade.Cost);
            PopulationRules.Upgrade(b.Sim, house);
        }
    }

    /// <summary>True if the residence is covered by each of <paramref name="services"/> that the entry requirements
    /// (DD-047) of its tier (or of <paramref name="tierId"/>) include.</summary>
    private static bool EntryServicesCovered(GameSimulation sim, BuildingState house, IReadOnlyCollection<string> services, string? tierId = null) =>
        EntryServices(sim, house, services, tierId).All(id => PopulationRules.IsCovered(sim, house, id));

    /// <summary>Like <see cref="EntryServicesCovered"/>, but with the margin of <see cref="WellCovered"/>.</summary>
    private static bool TownServicesCovered(GameSimulation sim, BuildingState house, IReadOnlyCollection<string> services, string? tierId = null) =>
        EntryServices(sim, house, services, tierId).All(id => WellCovered(sim, house, id));

    private static IEnumerable<string> EntryServices(GameSimulation sim, BuildingState house, IReadOnlyCollection<string> services, string? tierId) =>
        PopulationRules.PreviousTier(sim, tierId ?? house.Residence!.TierId) is not { } previous ? []
            : previous.Needs.Where(n => n.Kind == NeedKind.Service && n.RequiredForUpgrade && services.Contains(n.Target)).Select(n => n.Target);

    /// <summary>Planned towns keep a margin: the middle of the house lies in the reach, not only one tile of it (DD-099).</summary>
    private static bool WellCovered(GameSimulation sim, BuildingState house, string serviceId)
    {
        var (w, h) = EconomyUtil.Size(sim.Content.GetBuilding(house.DefId), house);
        return PopulationRules.IsCovered(sim, house, serviceId, sim.State.Buildings.Values.Where(s =>
        {
            var def = sim.Content.GetBuilding(s.DefId);
            if (!def.ProvidesService(serviceId)) return false;
            var (sw, sh) = EconomyUtil.Size(def, s);
            long dx = 2 * (s.Origin.X - house.Origin.X) + sw - w, dy = 2 * (s.Origin.Y - house.Origin.Y) + sh - h;
            return dx * dx + dy * dy <= ServiceReach.RadiusSquared(def);
        }));
    }

    /// <summary>Setup shortcut: moves a residence up or down to <paramref name="tierId"/> in place (costs funded).</summary>
    private static void SetTier(ScenarioBuilder b, int pid, SettlementState home, BuildingState house, string tierId)
    {
        var content = b.Sim.Content;
        while (content.GetTier(house.Residence!.TierId).Order > content.GetTier(tierId).Order)
            PopulationRules.Downgrade(b.Sim, house, PopulationRules.PreviousTier(b.Sim, house.Residence.TierId)!);
        UpgradeTo(b, pid, home, house, tierId);
    }

    /// <summary>Setup shortcut for residences no free site could bring into reach of their entry services: each swaps
    /// its tier with a lower-tier residence whose site has the services the higher tier needs, so the tier counts stay
    /// the same. Without such a partner it drops to the highest tier its site supports (or is demolished if it lacks
    /// even a marketplace).</summary>
    private static void SwapUncoveredTiers(ScenarioBuilder b, int pid, SettlementState home, IReadOnlyCollection<string> services)
    {
        var sim = b.Sim;
        foreach (var house in Residences(sim, home).Where(h => !TownServicesCovered(sim, h, services)).ToList())
        {
            var tierId = house.Residence!.TierId;
            var order = sim.Content.GetTier(tierId).Order;
            var partner = Residences(sim, home).FirstOrDefault(r => sim.Content.GetTier(r.Residence!.TierId).Order < order
                && TownServicesCovered(sim, r, services, tierId) && TownServicesCovered(sim, house, services, r.Residence.TierId));
            if (partner is not null)
            {
                var lower = partner.Residence!.TierId;
                SetTier(b, pid, home, house, lower);
                SetTier(b, pid, home, partner, tierId);
                continue;
            }
            var fallback = sim.Content.Tiers.Where(t => t.Order < order && TownServicesCovered(sim, house, services, t.Id)).MaxBy(t => t.Order);
            if (fallback is not null) SetTier(b, pid, home, house, fallback.Id);
            // A house left without a marketplace would get no goods at all (DD-033): leave it out.
            if (!PopulationRules.IsGoodsSupplied(sim, house)) b.Run(pid, new DemolishBuildingCommand(house.Id));
        }
        sim.Grid.UpdateConnectivityFlags();
        b.FillResidences(home);
    }

    /// <summary>Setup shortcut: demolishes each residence that misses one of <paramref name="services"/> as an entry
    /// service and builds it anew (same tier, filled) at the free site nearest a building providing the missing
    /// service, trying each provider until the new house has all <paramref name="services"/>. If none works the house
    /// stays at the site next to the first provider.</summary>
    private static void RelocateUncovered(ScenarioBuilder b, int pid, SettlementState home, IReadOnlyCollection<string> services)
    {
        var sim = b.Sim;
        foreach (var house in Residences(sim, home).Where(h => !TownServicesCovered(sim, h, services)).ToList())
        {
            var missing = services.First(id => !TownServicesCovered(sim, house, [id]));
            var providers = sim.State.Buildings.Values.Where(x => x.SettlementId == home.Id && x.DefId == missing).ToList();
            if (providers.Count == 0) continue;
            var tierId = house.Residence!.TierId;
            b.Run(pid, new DemolishBuildingCommand(house.Id));
            sim.Grid.UpdateConnectivityFlags();
            for (var i = 0; i <= providers.Count; i++)
            {
                // Last pass: no provider gave a covered site, keep the house beside the first one.
                var focus = providers[i < providers.Count ? i : 0].Origin;
                if (b.Place(pid, home, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, focus), required: false) is not { } moved) break;
                b.CompleteConstruction();
                UpgradeTo(b, pid, home, moved, tierId);
                if (i == providers.Count || TownServicesCovered(sim, moved, services)) break;
                b.Run(pid, new DemolishBuildingCommand(moved.Id));
                sim.Grid.UpdateConnectivityFlags();
            }
        }
        b.FillResidences(home);
    }

    /// <summary>Places <paramref name="defId"/> (whose service id equals its building id) next to residences that lack
    /// it as an entry requirement (DD-047: a requiredForUpgrade service of the tier below) until all are covered. A
    /// building that does not cover the residence it was placed for (no free site close enough) is demolished again
    /// and the next uncovered residence is tried.</summary>
    private static void CoverResidences(ScenarioBuilder b, int pid, SettlementState home, string defId)
    {
        var sim = b.Sim;
        for (var pass = 0; pass < 6; pass++)
        {
            var uncovered = Residences(sim, home).Where(r => PopulationRules.PreviousTier(sim, r.Residence!.TierId) is { } previous
                && previous.Needs.Any(n => n.Kind == NeedKind.Service && n.RequiredForUpgrade && n.Target == defId)
                && !WellCovered(sim, r, defId)).ToList();
            var placed = false;
            foreach (var target in uncovered)
            {
                if (b.PlaceNear(pid, home, defId, target.Origin, required: false) is not { } building) return;
                b.CompleteConstruction();
                if (WellCovered(sim, target, defId)) { placed = true; break; }
                b.Run(pid, new DemolishBuildingCommand(building.Id));
                sim.Grid.UpdateConnectivityFlags();
            }
            if (!placed) return;
        }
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
            var smith = b.PlaceNear(pid, colony, Goldsmith, MiningRules.Entrance(mine.Origin, b.Sim.Content.GetBuilding(mine.DefId), mine.Rotation));
            b.CompleteConstruction();
            // DD-048: the mine yields 1 gold / 80 s and the goldsmith works 96 s per gold, so a running chain starts
            // with gold at the smith (else the first jewelry takes more than three minutes).
            if (smith is not null) ProductionRules.Add(smith.InputStorage, "gold", 2);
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
        // DD-048: cocoa (about 24 fields) claims its land before cotton (about 17).
        b.Place(pid, colony, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7), required: false);
        b.CompleteConstruction();
        var cocoa = b.Place(pid, colony, new SiteRequest(CocoaPlantation))!;
        b.CompleteConstruction();
        b.PlantAround(pid, colony, cocoa);
        var cotton = b.Place(pid, colony, new SiteRequest(CottonPlantation))!;
        b.CompleteConstruction();
        b.PlaceNear(pid, colony, AiContentIds.Weaver, cotton.Origin);
        b.CompleteConstruction();
        b.PlantAround(pid, colony, cotton);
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
            // A third of the residences are settler houses (DD-045: 6 residents), so several tiers are simulated.
            b.UpgradeResidences(1, s, resCount / 3);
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
        // Developed islands (DD-034): highest Trading Post tier. Most islands have no fishermen, so food is seeded to
        // capacity (settlers drop a tier without it, DD-047).
        foreach (var s in settlements)
        {
            b.SetTradingPostTier(s, content.Balance.TradingPostTiers.Count);
            foreach (var res in new[] { "wood", "tools" }) b.EnsureGood(1, s, res, 50);
            b.EnsureGood(1, s, "food", s.Capacity);
            b.EnsureGood(1, s, "cloth", 100);
        }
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

    private static void PlaceGridRoads(ScenarioBuilder b, SettlementState s) => PlaceRoads(b, s, b.Planner.GridRoadTiles(s));

    private static void PlaceRoads(ScenarioBuilder b, SettlementState s, List<TilePos> tiles)
    {
        for (var start = 0; start < tiles.Count; start += PlacementCheck.MaxItems)
        {
            var chunk = tiles.GetRange(start, Math.Min(PlacementCheck.MaxItems, tiles.Count - start));
            b.EnsureCoins(s.OwnerId, chunk.Count * b.Sim.Content.Balance.RoadCost.Coins + 1000);
            if (b.Sim.Validate(s.OwnerId, new PlaceRoadCommand(chunk)).Success) b.Run(s.OwnerId, new PlaceRoadCommand(chunk));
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
            b.EnsureCost(s.OwnerId, s, def.BuildCost, chunk.Count);
            var cmd = new PlaceBuildingsCommand(defId, chunk);
            if (b.Sim.Validate(s.OwnerId, cmd).Success) b.Run(s.OwnerId, cmd);
        }
        b.Sim.DrainEvents();
        return b.Sim.State.Buildings.Count - before;
    }
}

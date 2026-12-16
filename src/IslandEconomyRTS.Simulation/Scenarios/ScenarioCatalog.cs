using System.Globalization;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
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

/// <summary>The 8 development scenarios (scope "Dev tools / scenarios"). All run as dev sessions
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
            _ => throw new ArgumentException($"Unknown scenario '{idOrNumber}'."),
        };
        sim.DrainEvents();
        return sim;
    }

    private static MatchConfig DevConfig(ScenarioOptions o, string scenarioId, string startingConditions = "standard")
    {
        var config = MatchConfigs.Singleplayer(o.PlayerName, aiCount: 0, seed: o.Seed);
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
        b.PlaceMany(1, colony, new SiteRequest(AiContentIds.PioneerResidence), 4, required: false);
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

    private static TilePos NearestWater(GameSimulation sim, TilePos anchor)
    {
        // Walk west from the anchor to the first navigable tile, then step two tiles out to sea.
        var nav = WaterNavigation.For(sim);
        for (var x = anchor.X; x >= 0; x--)
        {
            var p = new TilePos(x, anchor.Y);
            if (nav.IsNavigable(p)) return p.Offset(-2, 0);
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

    // ---- performance ----

    /// <summary>Generated <see cref="ProceduralMaps"/> grid. Per island: Trading Post on the west shore, grid roads,
    /// one Marketplace near the centre, then residences and production buildings in the block slots until the
    /// requested counts are reached. Extra ships spawn next to islands; routes connect consecutive settlements.</summary>
    private static GameSimulation Performance(ContentDatabase content, ScenarioOptions o)
    {
        var total = Math.Max(1, o.PerfBuildings);
        var residencesLeft = o.PerfResidences >= 0 ? Math.Min(o.PerfResidences, total) : total * 6 / 10;
        var productionLeft = total - residencesLeft;
        var islandsPerSide = Math.Clamp((int)Math.Ceiling(Math.Sqrt(total / 70.0 + 1)), 1, ProceduralMaps.MaxPerfIslandsPerSide);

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
        if (index % 2 == 0 && sim.Content.GetBuilding(AiContentIds.Forester).NaturalResource is { } req
            && sim.Content.FindNaturalResource(req.Resource) is { } forest
            && sim.Grid.CountNaturalResource(forest, origin, 2, 2, req.Radius) > 0)
            return (AiContentIds.Forester, origin);
        return (index % 5 == 4 ? AiContentIds.Storage : AiContentIds.Weaver, origin);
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

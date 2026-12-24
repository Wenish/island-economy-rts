using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Scenarios;

/// <summary>Dev scenario 15 "midgame": the look into the middle of a normal match after a code change. Always built from
/// the current content, so it does not age like a save.</summary>
public static partial class ScenarioCatalog
{
    public const int MidGamePlayers = 6;
    public const int MidGameTreasury = 15000;
    private const int MidGameAiTreasury = 8000;
    private const int MidGameWarmupSeconds = 60;
    /// <summary>Houses that go up first and count as merchants during the setup, so every service is unlocked.</summary>
    private const int MidCoreHouses = 12;

    /// <summary>Houses per tier (the best tiers stand nearest to the market) and what the town works at.</summary>
    private sealed record MidTown(int Merchants, int Citizens, int Settlers, int Pioneers, int Markets, string[] Services, Wanted[] Chains);

    /// <summary>The player's town, about 450 residents. Food, cloth, bricks and tools are made at home, alcohol, tobacco
    /// products, spices and cocoa come from the two colonies. The rates cover the consumption of this population with a
    /// margin, checked by MidGameScenarioTests.</summary>
    private static readonly MidTown PlayerTown = new(4, 20, 8, 4, 3,
        [Tavern, School, AiContentIds.Chapel, FireStation, Doctor, Church, PublicBath],
        [
            new(AiContentIds.Fisherman, 5), new(AiContentIds.Forester, 3), new(HuntingLodge, 1),
            new(AiContentIds.SheepFarm, 4), new(AiContentIds.Weaver, 2, AiContentIds.SheepFarm),
            new(CattleFarm, 2), new(Butcher, 1, CattleFarm),
            new(AiContentIds.Storage, 3), new("small_shipyard", 1), new(HarbourOffice, 1), new(MilitaryTower, 1),
        ]);

    private static readonly MidTown AiTown = new(0, 10, 12, 6, 2,
        [Tavern, School, AiContentIds.Chapel, FireStation, Doctor],
        [
            new(AiContentIds.Fisherman, 4), new(AiContentIds.Forester, 3), new(HuntingLodge, 1),
            new(AiContentIds.SheepFarm, 3), new(AiContentIds.Weaver, 1, AiContentIds.SheepFarm),
            new(CattleFarm, 2), new(Butcher, 1, CattleFarm),
            new(AiContentIds.Storage, 2), new(MilitaryTower, 1),
        ]);

    /// <summary>A colony good: the first crop the island allows supplies it (plantations, workshops).</summary>
    private sealed record MidCrop(string Good, params (string Fertility, string Plantation, int Count, string? Workshop)[] Sources);

    private static readonly MidCrop Alcohol = new("alcohol",
        (AiContentIds.SugarFertility, AiContentIds.Plantation, 4, AiContentIds.Distillery), ("grapes", Vineyard, 3, null));
    private static readonly MidCrop Tobacco = new("tobacco_products", ("tobacco", TobaccoPlantation, 3, TobaccoWorkshop));
    private static readonly MidCrop Spices = new("spices", ("spices", SpicePlantation, 2, null));
    private static readonly MidCrop Cocoa = new("cocoa", ("cocoa", CocoaPlantation, 1, null));

    private static readonly (string Good, int Amount)[] MidStock =
    [
        ("wood", 100), ("tools", 60), ("bricks", 80), ("iron", 10), ("food", 100), ("cloth", 60), ("alcohol", 60),
        ("tobacco_products", 50), ("spices", 50), ("cocoa", 40),
    ];

    /// <summary>6 players (player 1 the local human, 5 Medium AIs that adopt their towns and go on playing) on a randomly
    /// generated map with the defaults of the match setup: pirates, natives and disasters on. The map comes from
    /// <see cref="ScenarioOptions.Seed"/>. Player 1 has a town on the start island and two colonies, one for alcohol and
    /// tobacco, one for spices and cocoa, each with a trade route home. Each AI has a town and one colony.</summary>
    private static GameSimulation MidGame(ContentDatabase content, ScenarioOptions o)
    {
        var seed = (int)Math.Clamp(o.Seed, (ulong)ProceduralMaps.IslesMinSeed, (ulong)ProceduralMaps.IslesMaxSeed);
        var config = MatchConfigs.Singleplayer(o.PlayerName, aiCount: MidGamePlayers - 1, seed: (ulong)seed);
        config.DevMode = true;
        config.ScenarioId = "midgame";
        // Island sizes of the match setup screen; everything else is the default of the spec and of MatchConfig.
        config.MapId = ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, MidGamePlayers, seed, Min: IslandSizeClass.Small));
        var sim = MatchFactory.Create(content, config);
        var b = new ScenarioBuilder(sim);

        var homes = new SortedDictionary<int, SettlementState>();
        foreach (var player in sim.State.Players.Values.OrderBy(p => p.Id).ToList())
        {
            var start = sim.Map.Definition.StartPositions.First(p => p.Index == player.StartPositionIndex).HomeIslandId!;
            homes[player.Id] = MidHome(b, player.Id, sim.Map.GetIsland(start)!)
                ?? throw new InvalidOperationException($"Scenario setup: no founding site on {start}.");
        }
        foreach (var (pid, home) in homes) BuildMidTown(b, pid, home, pid == 1 ? PlayerTown : AiTown);

        // The player picks first; an island belongs to one player only.
        var free = sim.Map.Islands.Where(i => i.Settleable && sim.State.Settlements.Values.All(s => s.IslandId != i.Id)).ToList();
        foreach (var (pid, home) in homes)
        {
            var colonies = new List<SettlementState>();
            foreach (var crops in pid == 1 ? new[] { new[] { Alcohol, Tobacco }, [Spices, Cocoa] } : [[Alcohol, Tobacco]])
                if (MidColony(b, pid, home, crops, free) is { } colony) colonies.Add(colony);
            if (!sim.State.AiStates.TryGetValue(pid, out var ai)) continue;
            b.AdoptAiSettlements(pid, home, colonies.FirstOrDefault());
            ai.ProductionSettlementIds = [.. colonies.Select(c => c.Id)];
            ai.TradeRouteIds = [.. sim.State.TradeRoutes.Values.Where(r => r.OwnerId == pid).Select(r => r.Id)];
            ai.TradeRouteId = ai.TradeRouteIds.FirstOrDefault();
        }

        foreach (var (pid, home) in homes)
        {
            var kontor = sim.State.Buildings[home.TradingPostBuildingId].Origin;
            var sea = WaterNavigation.For(sim).NearestNavigable(kontor, 40) ?? kontor;
            b.TeleportShip(b.FirstShip(pid), sea.X + 0.5, sea.Y + 0.5);
            b.Run(pid, new DevSpawnShipCommand(PirateWarship, sea.X + 0.5, sea.Y + 0.5));
            var warship = sim.State.Ships.Values.Last();
            warship.MountedCannons = content.GetShip(warship.DefId).MaxCannons;
            foreach (var (good, amount) in MidStock) b.EnsureGood(pid, home, good, amount);
            ScenarioBuilder.SetTreasury(sim, pid, pid == 1 ? MidGameTreasury : MidGameAiTreasury);
        }
        // Half an hour into a match the player has seen the islands around and the first pirates sail in.
        foreach (var island in sim.Map.Islands)
            if (TileDistance(island.Anchor, sim.Map.GetIsland(homes[1].IslandId)!.Anchor) < sim.Map.Width / 2.0)
                sim.State.Players[1].ExploredIslands.TryAdd(island.Id, 0);
        sim.State.PirateCrews[0].ArrivalRequested = true;
        sim.RunTicks(SimTime.SecondsToTicks(MidGameWarmupSeconds));
        return sim;
    }

    /// <summary>Founds on the side of the island with the most building land behind the shore.</summary>
    private static SettlementState? MidHome(ScenarioBuilder b, int pid, IslandDefinition island)
    {
        const int radius = 24;
        var map = b.Sim.Map;
        var ship = b.FirstShip(pid);
        var shores = new[] { (-1, 0), (0, -1), (1, 0), (0, 1) }.Select(d => NearestWater(b.Sim, island.Anchor, d.Item1, d.Item2)).ToList();
        foreach (var shore in shores.OrderByDescending(Land))
        {
            b.TeleportShip(ship, shore.X + 0.5, shore.Y + 0.5);
            if (b.TryFoundNearShip(pid, ship, island.Id) is not { } home) continue;
            b.SetTradingPostTier(home, b.Sim.Content.Balance.TradingPostTiers.Count);
            return home;
        }
        return null;

        int Land(TilePos shore)
        {
            var n = 0;
            for (var y = shore.Y - radius; y <= shore.Y + radius; y++)
            for (var x = shore.X - radius; x <= shore.X + radius; x++)
                if (map.InBounds(x, y) && map.GetIsland(new TilePos(x, y))?.Id == island.Id && TerrainInfo.IsBuildable(map.GetTerrain(map.Index(x, y)))) n++;
            return n;
        }
    }

    /// <summary>Services stand in the middle of the houses, so they reach most of them. A house left without a service its
    /// tier needs drops to the tier its site supports.</summary>
    private static void BuildMidTown(ScenarioBuilder b, int pid, SettlementState home, MidTown town)
    {
        var sim = b.Sim;
        LateMarkets(b, pid, home, 1);
        var centre = Own(sim, home, AiContentIds.Marketplace).First().Origin.Offset(2, 1);
        TownRoads(b, home, centre, 13);
        foreach (var house in TownHouses(b, home, centre, MidCoreHouses)) UpgradeTo(b, pid, home, house, "merchants");
        b.FillResidences(home);
        foreach (var id in town.Services) LatePlace(b, pid, home, new Wanted(id, 1), centre);
        var wanted = town.Merchants + town.Citizens + town.Settlers + town.Pioneers;
        TownHouses(b, home, centre, wanted - Residences(sim, home).Count);
        // Houses the first quarter has no room for go around the other markets.
        LateMarkets(b, pid, home, town.Markets - 1);
        foreach (var market in Own(sim, home, AiContentIds.Marketplace).Skip(1))
        {
            if (wanted <= Residences(sim, home).Count) break;
            var quarter = market.Origin.Offset(2, 1);
            TownRoads(b, home, quarter, 10);
            TownHouses(b, home, quarter, wanted - Residences(sim, home).Count);
        }

        var houses = Residences(sim, home).OrderBy(h => TileDistance(h.Origin, centre)).ThenBy(h => h.Id).ToList();
        for (var i = 0; i < houses.Count; i++)
        {
            var rank = i;
            var tier = rank < town.Merchants ? "merchants" : (rank -= town.Merchants) < town.Citizens ? "citizens"
                : rank - town.Citizens < town.Settlers ? "settlers" : "pioneers";
            SetTier(b, pid, home, houses[i], tier);
        }
        b.FillResidences(home);
        string[] services = [AiContentIds.Marketplace, .. town.Services.Except([FireStation, Doctor])];
        foreach (var id in services) CoverResidences(b, pid, home, id);
        SwapUncoveredTiers(b, pid, home, services);

        MidMines(b, pid, home);
        foreach (var w in town.Chains) LatePlace(b, pid, home, w);
        LatePlant(b, pid, home);
    }

    /// <summary>Iron mine, smelter and tool smith on the first iron mountain, claimed with a marketplace if needed, and a
    /// quarry with its stonemason (first, it finds room at fewer places).</summary>
    private static void MidMines(ScenarioBuilder b, int pid, SettlementState s)
    {
        var map = b.Sim.Map;
        // The nearest quarry may have no room for the stonemason: then try the rock near the other landmarks.
        var landmarks = new[] { s.TradingPostBuildingId }.Select(id => b.Sim.State.Buildings[id].Origin)
            .Concat(map.IronDeposits(s.IslandId)).Concat(Own(b.Sim, s, AiContentIds.Marketplace).Select(m => m.Origin)).ToList();
        foreach (var near in landmarks)
        {
            LatePlace(b, pid, s, new Wanted(AiContentIds.Quarry, 1), near);
            AtMouth(AiContentIds.Quarry, AiContentIds.Stonemason);
            if (Own(b.Sim, s, AiContentIds.Stonemason).Count > 0) break;
            if (Own(b.Sim, s, AiContentIds.Quarry).FirstOrDefault() is not { } quarry) continue;
            b.Run(pid, new DemolishBuildingCommand(quarry.Id));
            b.Sim.Grid.UpdateConnectivityFlags();
        }
        if (map.IronDeposits(s.IslandId) is { Count: > 0 } deposits)
        {
            if (b.Sim.State.TerritorySettlement[map.Index(deposits[0])] != s.Id)
            {
                b.PlaceNear(pid, s, AiContentIds.Marketplace, deposits[0], required: false);
                b.CompleteConstruction();
            }
            LatePlace(b, pid, s, new Wanted(IronMine, 1), deposits[0]);
            AtMouth(IronMine, IronSmelter, ToolSmith);
        }

        void AtMouth(string mineId, params string[] followers)
        {
            if (Own(b.Sim, s, mineId).FirstOrDefault() is not { } mine) return;
            var mouth = MiningRules.Entrance(mine.Origin, b.Sim.Content.GetBuilding(mineId), mine.Rotation);
            foreach (var id in followers) LatePlace(b, pid, s, new Wanted(id, 1), mouth);
        }
    }

    /// <summary>Settles the island that allows most of <paramref name="crops"/>, nearest first, and ships the goods home.
    /// Null if no island has a founding site.</summary>
    private static SettlementState? MidColony(ScenarioBuilder b, int pid, SettlementState home, MidCrop[] crops, List<IslandDefinition> free)
    {
        var sim = b.Sim;
        var anchor = sim.Map.GetIsland(home.IslandId)!.Anchor;
        (string Fertility, string Plantation, int Count, string? Workshop)? Source(MidCrop crop, IslandDefinition island) =>
            crop.Sources.Where(s => island.Fertilities.Contains(s.Fertility)).Select(s => ((string, string, int, string?)?)s).FirstOrDefault();

        b.Run(pid, new DevSpawnShipCommand(AiContentIds.Ship, b.FirstShip(pid).X, b.FirstShip(pid).Y));
        var ship = sim.State.Ships.Values.Last();
        // Unarmed on purpose: it surrenders to pirates and loses cargo, an armed one fights, sinks and ends the route.
        foreach (var island in free.OrderByDescending(i => crops.Count(c => Source(c, i) is not null))
                     .ThenBy(i => TileDistance(i.Anchor, anchor)).ThenBy(i => i.Id, StringComparer.Ordinal).ToList())
        {
            if (FoundOn(b, pid, ship, island) is not { } colony) continue;
            free.Remove(island);
            LateMarkets(b, pid, colony, 1);
            LatePlace(b, pid, colony, new Wanted(AiContentIds.Fisherman, 2));
            foreach (var crop in crops)
            {
                if (Source(crop, island) is not var (_, plantation, count, workshop)) continue;
                for (var i = 0; i < count; i++)
                {
                    LatePlace(b, pid, colony, new Wanted(plantation, 1));
                    if (workshop is null) ConnectLast(b, pid, colony, plantation);
                    // Fields before the next building, so nothing else takes the land around the plantation.
                    LatePlant(b, pid, colony);
                }
                if (workshop is not null) LatePlace(b, pid, colony, new Wanted(workshop, 2, plantation));
            }
            LatePlace(b, pid, colony, new Wanted(AiContentIds.Forester, 1));
            LatePlace(b, pid, colony, new Wanted(AiContentIds.Storage, 1));
            LatePlant(b, pid, colony);
            if (Own(sim, colony, AiContentIds.Marketplace).FirstOrDefault() is { } market)
                LatePlace(b, pid, colony, new Wanted(AiContentIds.PioneerResidence, 8), market.Origin.Offset(1, 1));
            b.FillResidences(colony);
            foreach (var (good, amount) in new[] { ("food", 40), ("wood", 40), ("tools", 10), ("bricks", 10) }) b.EnsureGood(pid, colony, good, amount);
            foreach (var crop in crops) b.EnsureGood(pid, colony, crop.Good, 20);
            MidRoute(b, pid, home, colony, [.. crops.Select(c => c.Good)], ship);
            return colony;
        }
        return null;
    }

    /// <summary>Carts collect only from buildings on the road network. A plantation without a workshop to fetch the harvest
    /// needs a road, which the planner does not demand (DD-054).</summary>
    private static void ConnectLast(ScenarioBuilder b, int pid, SettlementState s, string defId)
    {
        if (Own(b.Sim, s, defId).LastOrDefault() is not { IsRoadConnected: false } building) return;
        if (b.Planner.RoadToBuilding(pid, s, building) is not var (roads, quays, bridges)) return;
        var balance = b.Sim.Content.Balance;
        foreach (var (tiles, kind, cost) in new[]
                 {
                     (roads, RoadKind.Road, balance.RoadCost), (quays, RoadKind.Quay, balance.QuayCost), (bridges, RoadKind.Bridge, balance.BridgeCost),
                 })
        {
            if (tiles.Count == 0) continue;
            b.EnsureCost(pid, s, cost, tiles.Count);
            b.Run(pid, new PlaceRoadCommand(tiles, kind));
        }
        b.Sim.Grid.UpdateConnectivityFlags();
    }

    /// <summary>The colony's goods home, tools and bricks to build with out, as far as the town can spare them.</summary>
    private static void MidRoute(ScenarioBuilder b, int pid, SettlementState home, SettlementState colony, string[] goods, ShipState ship)
    {
        (string Good, int Amount, int Keep, int Fill)[] supplies = [("tools", 10, 40, 20), ("bricks", 10, 40, 40)];
        b.Run(pid, new CreateTradeRouteCommand($"{home.Name} to {colony.Name}",
        [
            new RouteStopSpec(RouteStopKind.Settlement, home.Id,
            [
                .. goods.Select(g => new CargoInstructionSpec(g, CargoAction.Unload)),
                .. supplies.Select(s => new CargoInstructionSpec(s.Good, CargoAction.Load, s.Amount, MinSourceStock: s.Keep)),
            ]),
            new RouteStopSpec(RouteStopKind.Settlement, colony.Id,
            [
                .. supplies.Select(s => new CargoInstructionSpec(s.Good, CargoAction.Unload, MaxDestinationStock: s.Fill)),
                .. goods.Select(g => new CargoInstructionSpec(g, CargoAction.Load)),
            ]),
        ]));
        b.Run(pid, new AssignShipToRouteCommand(b.Sim.State.TradeRoutes.Keys.Max(), ship.Id, StartStopIndex: 1));
    }
}

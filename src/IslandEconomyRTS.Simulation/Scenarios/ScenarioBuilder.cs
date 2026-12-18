using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Scenarios;

/// <summary>Setup helpers for development scenarios. Everything goes through normal and dev commands
/// (<see cref="GameSimulation.ExecuteNow"/>, scenarios run with <see cref="MatchConfig.DevMode"/>) and the grid, so
/// territory, road networks, carts and caches initialise like in a played match. Documented setup shortcuts that
/// bypass commands: <see cref="CompleteConstruction"/> (finishes build timers), <see cref="FillResidences"/>
/// (sets residents to the maximum, used to satisfy unlocks), <see cref="TeleportShip"/> (moves an idle ship) and
/// <see cref="SetTreasury"/> and <see cref="PlantAround"/> with <c>ripe</c> (starts the planted fields/trees fully
/// grown, DD-011: only scenarios may pre-place fields) and <see cref="SetTradingPostTier"/> (skips the unlock and cost of
/// Trading Post upgrades, DD-034).</summary>
public sealed class ScenarioBuilder
{
    private readonly PlacementPreview _preview = new();

    public ScenarioBuilder(GameSimulation sim)
    {
        Sim = sim;
        Planner = SettlementPlanner.For(sim);
    }

    public GameSimulation Sim { get; }
    public SettlementPlanner Planner { get; }

    /// <summary>Executes a command now; throws if it is rejected (a scenario bug).</summary>
    public void Run(int playerId, IGameCommand command)
    {
        var r = Sim.ExecuteNow(playerId, command);
        if (!r.Success) throw new InvalidOperationException($"Scenario setup: {command.GetType().Name} rejected: {r}");
    }

    public ShipState FirstShip(int playerId) => Sim.State.Ships.Values.First(s => s.OwnerId == playerId);

    public SettlementState SettlementOn(int playerId, string islandId) =>
        Sim.State.Settlements.Values.First(s => s.OwnerId == playerId && s.IslandId == islandId);

    /// <summary>Dev: tops the treasury up to at least <paramref name="coins"/>.</summary>
    public void EnsureCoins(int playerId, int coins)
    {
        var have = Sim.State.Players[playerId].Treasury;
        if (have < coins) Run(playerId, new DevAddCoinsCommand(coins - have));
    }

    /// <summary>Dev: tops a settlement good up to at least <paramref name="amount"/> (capped by capacity).</summary>
    public void EnsureGood(int playerId, SettlementState s, string resource, int amount)
    {
        var missing = Math.Min(amount, s.Capacity) - ConstructionRules.Available(s, resource);
        if (missing > 0 && ConstructionRules.FreeCapacity(s, resource) > 0)
            Run(playerId, new DevAddGoodsCommand(s.Id, resource, Math.Min(missing, ConstructionRules.FreeCapacity(s, resource))));
    }

    public void EnsureCost(int playerId, SettlementState s, CostDefinition cost, int times = 1, int extraCoins = 500)
    {
        EnsureCoins(playerId, cost.Coins * times + extraCoins);
        foreach (var g in cost.Goods) EnsureGood(playerId, s, g.Resource, g.Amount * times);
    }

    /// <summary>Setup shortcut: moves an own ship (orders cleared) to a water position.</summary>
    public void TeleportShip(ShipState ship, double x, double y)
    {
        ship.Orders.Clear();
        ship.Path.Clear();
        ship.PathIndex = 0;
        ship.PathRequested = false;
        ship.Speed = 0;
        ship.X = x;
        ship.Y = y;
    }

    public static void SetTreasury(GameSimulation sim, int playerId, int coins) => sim.State.Players[playerId].Treasury = coins;

    /// <summary>Setup shortcut (DD-034): sets the Trading Post tier of a settlement (1-based, clamped) without unlock or
    /// cost and recomputes its storage capacity. Used by sandboxes that stand for an already developed settlement.</summary>
    public void SetTradingPostTier(SettlementState s, int tier)
    {
        s.TradingPostTier = Math.Clamp(tier, 1, Sim.Content.Balance.TradingPostTiers.Count);
        ConstructionRules.RecomputeCapacity(Sim, s);
    }

    /// <summary>Founds at the best valid Trading Post site within reach of the ship (most open land around).</summary>
    public SettlementState FoundNearShip(int playerId, ShipState ship, string? islandId = null) =>
        TryFoundNearShip(playerId, ship, islandId) ?? throw new InvalidOperationException($"Scenario setup: no founding site near ship {ship.Id}.");

    /// <summary>Like <see cref="FoundNearShip"/>, but returns null if no valid site is within reach of the ship.</summary>
    public SettlementState? TryFoundNearShip(int playerId, ShipState ship, string? islandId = null)
    {
        var map = Sim.Map;
        var core = Sim.Content.SettlementCoreBuilding;
        EnsureCoins(playerId, core.BuildCost.Coins + 100);
        foreach (var g in core.BuildCost.Goods)
            if (ship.CargoAmount(g.Resource) < g.Amount) Run(playerId, new DevAddGoodsCommand(ship.Id, g.Resource, g.Amount - ship.CargoAmount(g.Resource)));
        var r = (int)Math.Ceiling(Sim.Content.Balance.FoundSettlementMaxShipDistance) + 1;
        TilePos? best = null;
        var bestRotation = 0;
        var bestScore = int.MinValue;
        for (var y = (int)ship.Y - r; y <= (int)ship.Y + r; y++)
        for (var x = (int)ship.X - r; x <= (int)ship.X + r; x++)
        for (var rotation = 0; rotation < 4; rotation++)
        {
            var p = new TilePos(x, y);
            if (!map.InBounds(p)) continue;
            if (islandId is not null && map.GetIsland(p)?.Id != islandId) continue;
            if (!PlacementCheck.CheckFoundSettlement(Sim, playerId, ship.Id, p, rotation, _preview)) continue;
            var score = OpenLand(p.Offset(1, 1), 9, map.GetIslandIndex(p));
            if (score > bestScore) { bestScore = score; best = p; bestRotation = rotation; }
        }
        if (best is null) return null;
        Run(playerId, new FoundSettlementCommand(ship.Id, best.Value, bestRotation));
        var island = map.GetIsland(best.Value)!;
        return SettlementOn(playerId, island.Id);
    }

    private int OpenLand(TilePos center, int radius, int islandIndex)
    {
        var map = Sim.Map;
        var n = 0;
        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        for (var x = center.X - radius; x <= center.X + radius; x++)
        {
            if (!map.InBounds(x, y) || (x - center.X) * (x - center.X) + (y - center.Y) * (y - center.Y) > radius * radius) continue;
            var idx = map.Index(x, y);
            if (map.GetIslandIndex(idx) == islandIndex && TerrainInfo.IsBuildable(map.GetTerrain(idx)) && Sim.State.TerritorySettlement[idx] == 0) n++;
        }
        return n;
    }

    /// <summary>Places a building at the planner's best site (roads included), funding it via dev commands.
    /// Returns the building, or null if no site exists (optional buildings).</summary>
    public BuildingState? Place(int playerId, SettlementState s, SiteRequest request, bool required = true)
    {
        var def = Sim.Content.GetBuilding(request.BuildingId);
        EnsureCost(playerId, s, def.BuildCost, extraCoins: 1000);
        var plan = Planner.FindSite(playerId, s, request, ignoreQuayCost: true);
        if (plan is not { IsValid: true })
        {
            if (required) throw new InvalidOperationException($"Scenario setup: no site for {def.Id} in {s.Name} ({plan?.Reason}).");
            return null;
        }
        if (plan.Roads.Count > 0) Run(playerId, new PlaceRoadCommand(plan.Roads));
        if (plan.Quays.Count > 0)
        {
            // DD-015: route over the beach as Kai tiles, funded like the building.
            // Kai goods on top of the building's own goods (both come out of the same storage).
            var quay = Sim.Content.Balance.QuayCost;
            EnsureCoins(playerId, quay.Coins * plan.Quays.Count + def.BuildCost.Coins + 500);
            foreach (var g in quay.Goods)
                EnsureGood(playerId, s, g.Resource, g.Amount * plan.Quays.Count
                    + def.BuildCost.Goods.Where(bg => bg.Resource == g.Resource).Sum(bg => bg.Amount));
            Run(playerId, new PlaceRoadCommand(plan.Quays, RoadKind.Quay));
        }
        if (plan.Bridges.Count > 0)
        {
            // DD-016: route over a river as bridge tiles, funded like the building.
            var bridge = Sim.Content.Balance.BridgeCost;
            EnsureCoins(playerId, bridge.Coins * plan.Bridges.Count + def.BuildCost.Coins + 500);
            foreach (var g in bridge.Goods)
                EnsureGood(playerId, s, g.Resource, g.Amount * plan.Bridges.Count
                    + def.BuildCost.Goods.Where(bg => bg.Resource == g.Resource).Sum(bg => bg.Amount));
            Run(playerId, new PlaceRoadCommand(plan.Bridges, RoadKind.Bridge));
        }
        Run(playerId, new PlaceBuildingCommand(def.Id, plan.Origin, plan.Rotation));
        return Sim.State.Buildings.Values.Last();
    }

    /// <summary>DD-011: plants trees (forester) or fields of the crop (crop farm) around a harvest building via
    /// <see cref="PlantCommand"/> until <see cref="SettlementPlanner.WantedPlants"/> plants are in range, funded via
    /// dev coins. Setup shortcut with <paramref name="ripe"/>: the new plants start grown/ripe (ReadyTick set to
    /// the current tick before the match runs). Returns the number of planted tiles.</summary>
    public int PlantAround(int playerId, SettlementState s, BuildingState building, bool ripe = true)
    {
        var def = Sim.Content.GetBuilding(building.DefId);
        if (def.Harvest is not { } harvest) return 0;
        var have = HarvestRules.CountTargets(Sim, playerId, def, building.Origin, building.Rotation, readyOnly: false);
        var tiles = Planner.PlantTiles(s, building, SettlementPlanner.WantedPlants(Sim, def) - have);
        if (tiles.Count == 0) return 0;
        var crop = harvest.Target == HarvestTarget.Field ? harvest.Crop : null;
        EnsureCost(playerId, s, PlacementCheck.PlantCost(Sim.Content, crop), tiles.Count);
        Run(playerId, new PlantCommand(tiles, crop));
        if (ripe)
            foreach (var tile in tiles)
                Sim.Grid.ResetGrowth(Sim.Map.Index(tile), Sim.State.Tick);
        return tiles.Count;
    }

    public List<BuildingState> PlaceMany(int playerId, SettlementState s, SiteRequest request, int count, bool required = true)
    {
        var list = new List<BuildingState>();
        for (var i = 0; i < count; i++)
        {
            var b = Place(playerId, s, request, required);
            if (b is null) break;
            list.Add(b);
        }
        return list;
    }

    /// <summary>Setup shortcut: completes every building under construction (like the build timer ran out).</summary>
    public void CompleteConstruction()
    {
        foreach (var b in Sim.State.Buildings.Values.Where(b => b.Construction == ConstructionState.UnderConstruction).ToList())
            ConstructionRules.OnCompleted(Sim, b, Sim.Content.GetBuilding(b.DefId), emit: false);
        Sim.Grid.UpdateConnectivityFlags();
    }

    /// <summary>Setup shortcut: fills completed residences of a settlement to their maximum.</summary>
    public void FillResidences(SettlementState s)
    {
        foreach (var b in Sim.State.Buildings.Values)
            if (b.SettlementId == s.Id && b.Residence is { } r && b.Construction == ConstructionState.Completed) r.Residents = r.MaxResidents;
    }

    /// <summary>Upgrades residences in place through <see cref="PopulationRules.Upgrade"/> (cost funded via dev commands).</summary>
    public int UpgradeResidences(int playerId, SettlementState s, int count)
    {
        var done = 0;
        foreach (var b in Sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && b.Residence is not null).ToList())
        {
            if (done >= count) break;
            var tier = Sim.Content.GetTier(b.Residence!.TierId);
            if (tier.Upgrade is null || !PopulationRules.UpgradeKeepsFootprint(Sim, b)) continue;
            EnsureCost(playerId, s, tier.Upgrade.Cost);
            PopulationRules.Upgrade(Sim, b);
            done++;
        }
        return done;
    }

    /// <summary>A standard developed economy around the Trading Post (forester, fisherman, marketplace,
    /// residences, sheep farm, weaver, chapel, storage) with filled residences and stocked goods.</summary>
    public void BuildEconomy(int playerId, SettlementState s, int residences = 8, bool clothChain = true, bool chapel = true)
    {
        Place(playerId, s, new SiteRequest(AiContentIds.Forester));
        Place(playerId, s, new SiteRequest(AiContentIds.Fisherman));
        Place(playerId, s, new SiteRequest(AiContentIds.Fisherman));
        var market = Place(playerId, s, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7))!;
        CompleteConstruction();
        var focus = new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1));
        PlaceMany(playerId, s, focus, residences, required: false);
        CompleteConstruction();
        FillResidences(s);
        if (clothChain)
        {
            PlaceMany(playerId, s, new SiteRequest(AiContentIds.SheepFarm), 2, required: false);
            Place(playerId, s, new SiteRequest(AiContentIds.Weaver), required: false);
        }
        if (chapel) Place(playerId, s, new SiteRequest(AiContentIds.Chapel, SiteFocus.Tile, market.Origin.Offset(1, 1)), required: false);
        Place(playerId, s, new SiteRequest(AiContentIds.Forester), required: false);
        CompleteConstruction();
        foreach (var b in Sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && b.DefId == AiContentIds.Forester).ToList())
            PlantAround(playerId, s, b);
        foreach (var (res, amount) in new[] { ("wood", 60), ("tools", 30), ("food", 50) }) EnsureGood(playerId, s, res, amount);
    }

    /// <summary>Places <paramref name="request"/> near <paramref name="focus"/>; returns null if no site.</summary>
    public BuildingState? PlaceNear(int playerId, SettlementState s, string defId, TilePos focus, bool required = true) =>
        Place(playerId, s, new SiteRequest(defId, SiteFocus.Tile, focus), required);

    /// <summary>Upgrades every residence to the next tier and fills them, so tier unlocks hold.</summary>
    public void UpgradeAllResidences(int playerId, SettlementState s)
    {
        UpgradeResidences(playerId, s, int.MaxValue);
        CompleteConstruction();
        FillResidences(s);
    }

    /// <summary>Setup shortcut: hands a settlement built by the scenario to an AI player as its home (and
    /// optionally colony), so the AI skips founding and continues developing it.</summary>
    public void AdoptAiSettlements(int playerId, SettlementState home, SettlementState? colony = null)
    {
        var ai = Sim.State.AiStates[playerId];
        ai.Phase = AiPhases.Develop;
        ai.HomeSettlementId = home.Id;
        ai.TargetIslandId = home.IslandId;
        ai.FoundingSite = null;
        if (colony is not null) ai.ColonySettlementId = colony.Id;
    }

    /// <summary>Settles a second island with a dev-spawned ship next to <paramref name="islandId"/>'s coast.</summary>
    public (SettlementState Settlement, ShipState Ship) FoundWithSpawnedShip(int playerId, string islandId, double shipX, double shipY)
    {
        Run(playerId, new DevSpawnShipCommand(AiContentIds.Ship, shipX, shipY));
        var ship = Sim.State.Ships.Values.Last();
        return (FoundNearShip(playerId, ship, islandId), ship);
    }
}

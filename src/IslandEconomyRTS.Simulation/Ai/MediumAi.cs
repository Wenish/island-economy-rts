using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>Content ids the economic AI plans with (0.0.1 content).</summary>
public static class AiContentIds
{
    public const string Forester = "forester";
    public const string Fisherman = "fishermans_hut";
    public const string Marketplace = "marketplace";
    public const string PioneerResidence = "pioneer_residence";
    public const string SheepFarm = "sheep_farm";
    public const string Weaver = "weaver";
    public const string Chapel = "chapel";
    public const string Storage = "storage_extension";
    public const string Shipyard = "small_shipyard";
    public const string HarbourOffice = "harbour_office";
    public const string Plantation = "sugarcane_plantation";
    public const string Distillery = "distillery";
    public const string Ship = "small_trading_ship";
    public const string Wood = "wood";
    public const string Tools = "tools";
    public const string Food = "food";
    public const string Cloth = "cloth";
    public const string Wool = "wool";
    public const string Sugarcane = "sugarcane";
    public const string Alcohol = "alcohol";
    public const string PioneerTier = "pioneers";
    public const string SugarFertility = "sugarcane";
    public const string Bricks = "bricks";
    public const string Quarry = "quarry";
    public const string Stonemason = "stonemason";
}

/// <summary>AI phases (<see cref="AiState.Phase"/>).</summary>
public static class AiPhases
{
    public const string Start = "Start";
    public const string Sailing = "Sailing";
    public const string Develop = "Develop";
}

/// <summary>Medium economic AI, one decision turn. Rule/utility based and stateless between turns apart from
/// <see cref="AiState"/>. Flow: sail the starting ship to the best island (space, forest, crop suitability, distance) →
/// found a Trading Post → roads + Forester + Fisherman → Marketplace → Pioneer residences → Sheep Farm + Weaver
/// → Chapel → auto-upgrade to the next tier (once cloth is in stock; later steps through a supply gate, WP-3) → taxes tuned by happiness/treasury → buys
/// Tools/Wood at the neutral trader when low (sail, buy, sail back, unload) → Shipyard + second ship → second
/// settlement on the island that grows the cash crops the home island lacks (WP-3: crop chains such as sugarcane +
/// distillery and tobacco + workshop, Fisherman, residences, Marketplace (DD-033); unlocks count the player's whole
/// population) → trade route shipping food/wood/tools/bricks out and the colony's goods home. Placement uses <see cref="SettlementPlanner"/> (block grid + <see cref="PlacementCheck"/>).
/// Bottlenecks: missing goods start a trader errand or more producers, missing roads are rebuilt, low coins raise
/// taxes and disable idle producers. DD-049: ruins are ignored by the census and demolished, and with disasters on
/// fire stations and doctors cover the houses once unlocked. Every action is a normal command; the log keeps the reasons.</summary>
public sealed partial class MediumAi
{
    /// <summary>Errand of the main ship is abandoned after this many seconds (at least; large maps scale it, see
    /// <see cref="ShipTaskTimeoutFor"/>).</summary>
    public const double ShipTaskTimeoutSeconds = 480;
    /// <summary>DD-019 large maps: colony candidates farther than this from the ship cost
    /// <see cref="ColonyFarPenaltyPerTile"/> per extra tile on top of the normal distance penalty.</summary>
    public const int ColonyReachTiles = 200;
    public const double ColonyFarPenaltyPerTile = 12;
    /// <summary>Home island bonus when choosing the first settlement: the AI stays on its own start island (or its
    /// region of a shared mainland) as long as it has a founding site, even next to a neutral Huge island.</summary>
    public const double HomeIslandBonus = 6000;
    private const string TaskBuy = "BuyGoods";
    private const string TaskColony = "FoundColony";

    private readonly GameSimulation _sim;
    private readonly AiState _ai;
    private readonly AiDifficultyDefinition _diff;
    private readonly PlayerState _player;
    private readonly int _pid;
    private readonly SettlementPlanner _planner;
    private readonly PlacementPreview _preview = new();

    public MediumAi(GameSimulation sim, AiState ai, AiDifficultyDefinition difficulty)
    {
        _sim = sim;
        _ai = ai;
        _diff = difficulty;
        _pid = ai.PlayerId;
        _player = sim.State.Players[_pid];
        _planner = SettlementPlanner.For(sim);
    }

    private long Tick => _sim.State.Tick;

    /// <summary>DD-019: errand timeout for a ship with <paramref name="maxSpeed"/> tiles/s on a map of the given size:
    /// 1.5 × map diagonal / speed, at least <see cref="ShipTaskTimeoutSeconds"/> (a 1000-tile diagonal at 3 tiles/s
    /// takes ~470 s).</summary>
    public static double ShipTaskTimeoutFor(int width, int height, double maxSpeed) =>
        maxSpeed <= 0 ? ShipTaskTimeoutSeconds
            : Math.Max(ShipTaskTimeoutSeconds, 1.5 * Math.Sqrt((double)width * width + (double)height * height) / maxSpeed);

    /// <summary>Island ranking penalty for the ship's distance to an island: 3 per tile; colonies beyond
    /// <see cref="ColonyReachTiles"/> cost <see cref="ColonyFarPenaltyPerTile"/> more per extra tile (DD-019 large maps:
    /// the second settlement stays within reach of home and its trade route).</summary>
    public static double IslandDistancePenalty(double distance, bool colony) =>
        distance * 3 + (colony && distance > ColonyReachTiles ? (distance - ColonyReachTiles) * ColonyFarPenaltyPerTile : 0);

    private bool ShipTaskTimedOut(ShipState ship) =>
        Tick - _ai.ShipTaskStartedTick > SimTime.SecondsToTicks(ShipTaskTimeoutFor(_sim.Map.Width, _sim.Map.Height, _sim.Content.GetShip(ship.DefId).MaxSpeed));

    public void Decide()
    {
        _ai.Decisions++;
        if (_ai.Decisions == 1 && _ai.DifficultyId != _diff.Id)
            Log($"Difficulty '{_ai.DifficultyId}' is not implemented: playing {_diff.Name}.");
        switch (_ai.Phase)
        {
            case AiPhases.Start:
                ChooseHome();
                break;
            case AiPhases.Sailing:
                FoundHome();
                break;
            default:
                Develop();
                StepDiplomacy();
                break;
        }
    }

    // ---------------------------------------------------------------- helpers

    private void Log(string text) => _ai.AddLog(Tick, text);

    /// <summary>Logs at most once per <paramref name="cooldownSeconds"/> per key (avoids log spam).</summary>
    private void LogThrottled(string key, string text, double cooldownSeconds = 60)
    {
        var mk = "log:" + key;
        if (_ai.Memory.TryGetValue(mk, out var next) && Tick < next) return;
        _ai.Memory[mk] = Tick + SimTime.SecondsToTicks(cooldownSeconds);
        Log(text);
    }

    private bool Issue(IGameCommand command, string? what = null)
    {
        _ai.CommandsIssued++;
        var r = _sim.ExecuteNow(_pid, command);
        if (r.Success)
        {
            if (what is not null) Log(what);
            return true;
        }
        _ai.CommandsRejected++;
        Log($"{command.GetType().Name} rejected: {r}");
        return false;
    }

    private BuildingDefinition Def(string id) => _sim.Content.GetBuilding(id);

    private SettlementState? Settlement(int id) =>
        id != 0 && _sim.State.Settlements.TryGetValue(id, out var s) && s.OwnerId == _pid ? s : null;

    /// <summary>Persisted production settlements, with the legacy single colony folded in for old saves.
    /// Settlement ids are unique and remain in founding order.</summary>
    private List<SettlementState> ProductionSettlements(bool includeHome)
    {
        var result = new List<SettlementState>();
        if (includeHome && Settlement(_ai.HomeSettlementId) is { } home) result.Add(home);
        var ids = _ai.ProductionSettlementIds;
        if (ids.Count == 0 && _ai.ColonySettlementId != 0) ids = [_ai.ColonySettlementId];
        foreach (var id in ids)
            if (Settlement(id) is { } s && !result.Any(x => x.Id == s.Id)) result.Add(s);
        return result;
    }

    private void AddProductionSettlement(int id)
    {
        if (_ai.ProductionSettlementIds.Count == 0 && _ai.ColonySettlementId != 0)
            _ai.ProductionSettlementIds.Add(_ai.ColonySettlementId);
        if (!_ai.ProductionSettlementIds.Contains(id))
        {
            _ai.ProductionSettlementIds.Add(id);
            _cropPlan = null;
            _missingCrops = null;
        }
        if (_ai.ColonySettlementId == 0) _ai.ColonySettlementId = id;
    }

    private List<int> AiRouteIds()
    {
        if (_ai.TradeRouteIds.Count > 0) return _ai.TradeRouteIds;
        return _ai.TradeRouteId == 0 ? [] : [_ai.TradeRouteId];
    }

    private void AddAiRoute(int id)
    {
        if (_ai.TradeRouteIds.Count == 0 && _ai.TradeRouteId != 0)
            _ai.TradeRouteIds.Add(_ai.TradeRouteId);
        if (!_ai.TradeRouteIds.Contains(id)) _ai.TradeRouteIds.Add(id);
        if (_ai.TradeRouteId == 0) _ai.TradeRouteId = id;
    }

    /// <summary>DD-133: ships without unit capacity; warships and transports stay out of the economy.</summary>
    internal bool IsTradeShip(ShipState ship) => _sim.Content.GetShip(ship.DefId).UnitCapacity <= 0;

    internal ShipState? MainShip()
    {
        if (_ai.Memory.TryGetValue("mainShip", out var id) && _sim.State.Ships.TryGetValue((int)id, out var ship) && ship.OwnerId == _pid
            && IsTradeShip(ship))
            return ship;
        foreach (var s in _sim.State.Ships.Values)
        {
            if (s.OwnerId != _pid || s.TradeRouteId != 0 || !IsTradeShip(s)) continue;
            _ai.Memory["mainShip"] = s.Id;
            return s;
        }
        return null;
    }

    internal int OwnShipCount()
    {
        var n = 0;
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && IsTradeShip(s)) n++;
        return n;
    }

    /// <summary>DD-018: the trader whose dock is nearest to the home trading post (else the main ship, else the
    /// own start spawn); ties go to the lower id. Generated fair maps with a continent have one trader per sector.</summary>
    private int TraderId()
    {
        TilePos from;
        if (Settlement(_ai.HomeSettlementId) is { } home && _sim.State.Buildings.TryGetValue(home.TradingPostBuildingId, out var post))
            from = post.Origin;
        else if (MainShip() is { } ship)
            from = WaterNavigation.TileAt(ship.X, ship.Y);
        else if (OwnStart() is { } start)
            from = start.ShipSpawn;
        else
            from = default;
        var best = 0;
        var bestD2 = long.MaxValue;
        foreach (var (id, t) in _sim.State.Traders)
        {
            long dx = t.Dock.X - from.X, dy = t.Dock.Y - from.Y;
            var d2 = dx * dx + dy * dy;
            if (d2 < bestD2) { bestD2 = d2; best = id; }
        }
        return best;
    }

    private StartPositionDefinition? OwnStart() =>
        _sim.Map.Definition.StartPositions.FirstOrDefault(p => p.Index == _player.StartPositionIndex);

    private bool ShipIdle(ShipState ship) => ship.Orders.Count == 0;

    // ---------------------------------------------------------------- founding

    private void ChooseHome()
    {
        var ship = MainShip();
        if (ship is null)
        {
            LogThrottled("noship", "No ship to found a settlement with.", 300);
            return;
        }
        if (!TryStartFounding(ship, colony: false)) LogThrottled("nohome", "No reachable island with a founding site.", 120);
    }

    /// <summary>Picks island + site and sends the ship there. Returns false if nothing suitable exists.</summary>
    private bool TryStartFounding(ShipState ship, bool colony, bool city = false)
    {
        // DD-054: a second city ranks islands by open land like the home settlement.
        var islands = RankIslands(ship, colony && !city);
        foreach (var (islandIndex, _) in islands)
        {
            var site = BestFoundingSite(islandIndex, ship, nearShip: false);
            if (site is null) continue;
            var island = _sim.Map.Islands[islandIndex];
            var size = _sim.Content.SettlementCoreBuilding.Footprint;
            var (sw, sh) = Footprint.RotatedSize(size.Width, size.Height, site.Value.Rotation);
            var move = new MoveShipCommand([ship.Id], site.Value.Origin.X + sw / 2.0, site.Value.Origin.Y + sh / 2.0);
            if (!_sim.Validate(_pid, move).Success) continue;
            if (!Issue(move, $"Sailing to {island.Name} to found a settlement at {site.Value.Origin}.")) return false;
            _ai.TargetIslandId = island.Id;
            _ai.FoundingSite = site.Value.Origin;
            _ai.ShipTaskStartedTick = Tick;
            if (!colony) _ai.Phase = AiPhases.Sailing;
            return true;
        }
        return false;
    }

    /// <summary>Settleable islands without an own settlement, best first. Score: buildable space, forest,
    /// sugarcane fertility (colony), home island bonus, minus foreign settlements and distance (colonies beyond
    /// <see cref="ColonyReachTiles"/> cost extra).</summary>
    private List<(int Index, double Score)> RankIslands(ShipState ship, bool colony)
    {
        var map = _sim.Map;
        var homeIsland = map.Definition.StartPositions.FirstOrDefault(p => p.Index == _player.StartPositionIndex)?.HomeIslandId;
        // DD-018/DD-019: the start island (or the own region of a shared mainland) is the promised home; it must not
        // lose against a nearby neutral Huge island with more land (Large start ~2500 vs Huge ~5400 land tiles).
        var result = new List<(int, double)>();
        for (var i = 0; i < map.Islands.Count; i++)
        {
            var isl = map.Islands[i];
            if (!isl.Settleable) continue;
            var own = false;
            var foreign = 0;
            foreach (var s in _sim.State.Settlements.Values)
            {
                if (s.IslandId != isl.Id) continue;
                if (s.OwnerId == _pid) own = true;
                else if (!SimConstants.IsNative(s.OwnerId)) foreign++;
            }
            if (own) continue;
            var buildable = 0;
            foreach (var t in map.GetIslandTiles(i))
                if (map.IsBuildable(t)) buildable++;
            var score = (double)buildable;
            var hasForest = isl.Resources.Any(r => r.Id == "forest");
            if (colony)
            {
                // Survey unknown shores first. WP-3: a visited island is chosen for the cash crops the home island
                // lacks (3000 per crop group it can grow); one that grows none of them is skipped.
                if (ExplorationRules.IsExplored(_sim, _pid, isl.Id))
                {
                    var covered = ColonyCropScore(isl);
                    var economic = EconomicScore(isl);
                    if (economic == 0) continue;
                    // Score each independently selected requirement once; one island may cover several.
                    score += 3000 * covered;
                    if (!HasToolChainSettlement() && IslandSupportsToolChain(isl)) score += 3000;
                }
                // An unknown island might grow every missing crop: it beats a known island that grows only part of
                // them, but not one that grows a single missing crop when only one is missing.
                else score += 3000 * (MissingCropGroups().Count + (HasToolChainSettlement() ? 0 : 1)) - 1500;
            }
            else
            {
                score += hasForest ? 300 : -600;
                score += isl.Id == homeIsland ? HomeIslandBonus : 0;
            }
            // DD-018 shared continents: rivals on the own home island are expected neighbours, not a reason to leave.
            if (isl.Id != homeIsland) score -= foreign * 1500;
            // DD-083: the village territory takes land and the tribe stays.
            if (HasNativeVillage(isl.Id)) score -= NativeIslandPenalty;
            // DD-069: known pirate waters make a poor colony.
            if (isl.Id != homeIsland) score -= PirateIslandPenalty(isl.Anchor.X + 0.5, isl.Anchor.Y + 0.5);
            var dx = isl.Anchor.X + 0.5 - ship.X;
            var dy = isl.Anchor.Y + 0.5 - ship.Y;
            score -= IslandDistancePenalty(Math.Sqrt(dx * dx + dy * dy), colony);
            result.Add((i, score));
        }
        result.Sort((a, b) => b.Item2 != a.Item2 ? b.Item2.CompareTo(a.Item2) : a.Item1.CompareTo(b.Item1));
        return result;
    }

    /// <summary>See <see cref="FoundingSites.Best"/>.</summary>
    private (TilePos Origin, int Rotation)? BestFoundingSite(int islandIndex, ShipState ship, bool nearShip) =>
        FoundingSites.Best(_sim, _pid, islandIndex, ship, nearShip, _preview);

    private void FoundHome()
    {
        var ship = MainShip();
        if (ship is null)
        {
            _ai.Phase = AiPhases.Start;
            return;
        }
        if (!ShipIdle(ship))
        {
            if (ShipTaskTimedOut(ship))
            {
                Log("Founding voyage took too long. Choosing again.");
                Issue(new StopShipCommand([ship.Id]));
                _ai.Phase = AiPhases.Start;
            }
            return;
        }
        var settlementId = TryFoundAtTarget(ship);
        if (settlementId == 0)
        {
            Log("Could not found at the target. Choosing again.");
            _ai.Phase = AiPhases.Start;
            return;
        }
        _ai.HomeSettlementId = settlementId;
        _ai.Phase = AiPhases.Develop;
    }

    /// <summary>Founds on <see cref="AiState.TargetIslandId"/> at the planned site or the best site in range.</summary>
    private int TryFoundAtTarget(ShipState ship)
    {
        var islandIndex = _ai.TargetIslandId is null ? -1 : _sim.Map.GetIslandIndex(_ai.TargetIslandId);
        if (islandIndex < 0) return 0;
        (TilePos Origin, int Rotation)? site = null;
        if (_ai.FoundingSite is { } planned && PlacementCheck.FoundingRotation(_sim, _pid, ship.Id, planned, _preview) is var r and >= 0)
            site = (planned, r);
        site ??= BestFoundingSite(islandIndex, ship, nearShip: true);
        if (site is not { } found) return 0;
        var island = _sim.Map.Islands[islandIndex];
        if (!Issue(new FoundSettlementCommand(ship.Id, found.Origin, found.Rotation), $"Founded a settlement on {island.Name} at {found.Origin}.")) return 0;
        foreach (var s in _sim.State.Settlements.Values)
            if (s.OwnerId == _pid && s.IslandId == island.Id) return s.Id;
        return 0;
    }

    // ---------------------------------------------------------------- development

    private void Develop()
    {
        var home = Settlement(_ai.HomeSettlementId);
        if (home is null)
        {
            Log("Home settlement lost. Starting over.");
            ClearOffense();
            _ai.HomeSettlementId = 0;
            _ai.Phase = AiPhases.Start;
            return;
        }
        var census = CensusOf(home);
        ManageTaxes(census);
        ManageCoins();
        ManageNeedInputs(home);
        FixRoads(home, census);
        _ruinsCleared = ClearRuins(census, MaxRuinDemolitionsPerDecision);
        MarkSaturatedCropGroups();
        TrackShipLosses();
        ArmShips(home);
        ManagePirates(home);
        ManageMilitary(home);
        ManageMainShip(home, census);
        ManageSafety(home, census);
        BuildHome(home, census);
        TendPlants(home, census);
        var city = City();
        var cityCensus = city is null ? null : CensusOf(city);
        ManageUpgrades(home, census, cityCensus);
        ManageTradingPosts(home);
        ManageTradeOffers(home);
        ManageMines();
        ManageShipyard(home, census);
        foreach (var colony in ProductionSettlements(includeHome: false))
        {
            BuildColony(colony, census);
            var colonyCensus = CensusOf(colony);
            FixRoads(colony, colonyCensus);
            TendPlants(colony, colonyCensus);
            ManageTradeRoute(home, colony);
        }
        if (city is not null && cityCensus is not null)
        {
            FixRoads(city, cityCensus);
            ManageSafety(city, cityCensus);
            BuildCity(city, cityCensus, census);
            ManageTradeRoute(home, city);
        }
    }

    /// <summary>Ruins (DD-049) the AI demolishes per decision at most (home first, then the colony).</summary>
    public const int MaxRuinDemolitionsPerDecision = 3;
    private int _ruinsCleared;

    /// <summary>DD-049: demolishes up to <paramref name="max"/> ruins of the settlement (lowest id first; free). Returns
    /// how many were cleared.</summary>
    private int ClearRuins(Census c, int max)
    {
        var n = 0;
        foreach (var ruin in c.Ruins)
        {
            if (n >= max) break;
            var cmd = new DemolishBuildingCommand(ruin.Id);
            if (!_sim.Validate(_pid, cmd).Success) continue;
            if (Issue(cmd, $"Cleared the ruin of {Def(ruin.DefId).Name} {ruin.Id}.")) n++;
        }
        return n;
    }

    /// <summary>Fire stations a settlement gets at most: 1 + residences / this.</summary>
    public const int ResidencesPerFireStation = 12;

    /// <summary>DD-049, only with disasters on: a fire station for the lowest-id residence no station covers (once
    /// unlocked, capped at 1 + residences / <see cref="ResidencesPerFireStation"/>), likewise a doctor. The doctor
    /// goes first (and may dip into the coin reserve) when a plague-infected house is not covered. One placement per
    /// decision, none while another station of the kind is under construction.</summary>
    private void ManageSafety(SettlementState s, Census c)
    {
        if (!_sim.State.Match.DisastersEnabled || c.UnderConstruction >= _diff.MaxParallelConstructions) return;
        var balance = _sim.Content.Balance;
        var urgentDoctor = false;
        foreach (var b in c.Buildings)
            if (PlagueRules.IsInfected(b) && !PopulationRules.IsCovered(_sim, b, balance.DoctorServiceId, c.Buildings))
            {
                urgentDoctor = true;
                break;
            }
        if (urgentDoctor && TrySafetyBuilding(s, c, balance.DoctorServiceId, urgent: true)) return;
        if (TrySafetyBuilding(s, c, balance.FireStationServiceId, urgent: false)) return;
        if (!urgentDoctor) TrySafetyBuilding(s, c, balance.DoctorServiceId, urgent: false);
    }

    private bool TrySafetyBuilding(SettlementState s, Census c, string serviceId, bool urgent)
    {
        BuildingDefinition? def = null;
        foreach (var d in _sim.Content.Buildings)
            if (d.ServiceId == serviceId && Unlocked(s, d)) { def = d; break; }
        if (def is null || SiteCoolingDown(s, def.Id)) return false;
        var count = 0;
        foreach (var b in c.Buildings)
        {
            if (b.DefId != def.Id) continue;
            if (b.Construction != ConstructionState.Completed) return false; // wait for the one being built
            count++;
        }
        if (count >= 1 + c.Residences / ResidencesPerFireStation) return false;
        // Protection is cheap next to a lost house: a quarter of the reserve is enough (an urgent doctor needs none).
        if (_player.Treasury - def.BuildCost.Coins < (urgent ? 0 : _diff.ReserveCoins / 4)) return false;
        var (gap, first) = c.ServiceGap(serviceId, tierNeedOnly: false);
        if (gap == 0 || first is null) return false;
        if (!TryBuild(s, new SiteRequest(def.Id, SiteFocus.Tile, first.Origin))) return false;
        c.Add(def.Id);
        return true;
    }

    private bool Unlocked(SettlementState s, BuildingDefinition def) =>
        ConstructionRules.IsUnlocked(_sim, s.OwnerId, def);

    /// <summary>Plans and places a building (roads first). Records the bottleneck if it fails.</summary>
    /// <summary>Kai tiles a coastal building is assumed to need when its site is short of goods.</summary>
    private const int QuayStock = 4;

    private bool TryBuild(SettlementState s, SiteRequest request)
    {
        var def = Def(request.BuildingId);
        var plan = _planner.FindSite(_pid, s, request);
        if (plan is null)
        {
            LogThrottled("nosite:" + def.Id + ":" + s.Id, $"No free site for {def.Name} in {s.Name}.", 120);
            _ai.Memory["nosite:" + def.Id + ":" + s.Id] = Tick + SimTime.SecondsToTicks(60);
            return false;
        }
        if (!plan.IsValid)
        {
            if (plan.Reason == CommandRejectReason.InsufficientResources)
            {
                foreach (var g in def.BuildCost.Goods)
                    if (ConstructionRules.Available(s, g.Resource) < g.Amount)
                        _ai.Memory["short:" + g.Resource] = Tick;
                // DD-015/DD-021: coastal sites behind a beach need Kai tiles, which cost goods (bricks) of their own.
                if (def.RequiresCoast)
                    foreach (var g in _sim.Content.Balance.QuayCost.Goods)
                        if (ConstructionRules.Available(s, g.Resource) < g.Amount * QuayStock)
                            _ai.Memory["short:" + g.Resource] = Tick;
                LogThrottled("short:" + def.Id, $"Bottleneck: not enough goods for {def.Name} in {s.Name}.", 90);
            }
            else if (plan.Reason == CommandRejectReason.InsufficientFunds)
            {
                LogThrottled("coins:" + def.Id, $"Bottleneck: not enough coins for {def.Name}.", 90);
            }
            else
            {
                LogThrottled("blocked:" + def.Id, $"Cannot place {def.Name}: {plan.Reason}.", 120);
                _ai.Memory["nosite:" + def.Id + ":" + s.Id] = Tick + SimTime.SecondsToTicks(60);
            }
            return false;
        }
        // DD-033/DD-045: small houses spread further, so a residence only goes where a Marketplace supplies it; the
        // cooldown then lets NextHomeBuilding add another Marketplace.
        if (def.ResidenceTierId is not null && !InMarketRange(s, def, plan.Origin, plan.Rotation))
        {
            LogThrottled("nomarket:" + s.Id, $"No site for {def.Name} in Marketplace range in {s.Name}.", 120);
            _ai.Memory["nosite:" + def.Id + ":" + s.Id] = Tick + SimTime.SecondsToTicks(60);
            return false;
        }
        if (plan.Roads.Count > 0 && !Issue(new PlaceRoadCommand(plan.Roads))) return false;
        if (plan.Quays.Count > 0 && !Issue(new PlaceRoadCommand(plan.Quays, RoadKind.Quay))) return false;
        if (plan.Bridges.Count > 0 && !Issue(new PlaceRoadCommand(plan.Bridges, RoadKind.Bridge))) return false;
        return Issue(new PlaceBuildingCommand(def.Id, plan.Origin, plan.Rotation),
            $"Placed {def.Name} at {plan.Origin}{(plan.Roads.Count > 0 ? $" (+{plan.Roads.Count} road)" : "")}{(plan.Quays.Count > 0 ? $" (+{plan.Quays.Count} quay)" : "")}{(plan.Bridges.Count > 0 ? $" (+{plan.Bridges.Count} bridge)" : "")} in {s.Name}.");
    }

    private bool SiteCoolingDown(SettlementState s, string defId) =>
        _ai.Memory.TryGetValue("nosite:" + defId + ":" + s.Id, out var until) && Tick < until;

    private void BuildHome(SettlementState home, Census c)
    {
        var slots = _diff.MaxParallelConstructions - c.UnderConstruction;
        var placedResidences = 0;
        for (var guard = 0; guard < 6 && slots > 0; guard++)
        {
            var request = NextHomeBuilding(home, c);
            if (request is null) return;
            if (!TryBuild(home, request.Value)
                && !(_serviceHouse is not null && SiteCoolingDown(home, request.Value.BuildingId)
                    && (FirstServiceElsewhere(home, c, request.Value) || ClearBlockForService(home, c, request.Value))))
            {
                // WP-2: a late-game building without a site (full island) retries less often than the growth basics.
                var key = "nosite:" + request.Value.BuildingId + ":" + home.Id;
                if ((_economyRequest || (request.Value.BuildingId == AiContentIds.Marketplace && ExpansionDone()))
                    && _ai.Memory.TryGetValue(key, out var until) && until > Tick)
                    _ai.Memory[key] = Tick + SimTime.SecondsToTicks(EconomySiteRetrySeconds);
                return;
            }
            c.Add(request.Value.BuildingId);
            if (_feedKey is not null) _ai.Memory[_feedKey] = Tick;
            if (request.Value.BuildingId == AiContentIds.PioneerResidence && ++placedResidences < 3) continue;
            slots--;
        }
    }

    /// <summary>DD-054: free buildable land in the territory below which the settlement grows its territory.</summary>
    public const int MinFreeLand = 240;

    private bool LandShort(SettlementState s) => _planner.FreeLand(s) < MinFreeLand;

    /// <summary>A Marketplace claims its territory only when completed, so the next one waits for it.</summary>
    private static bool MarketUnderConstruction(Census c)
    {
        foreach (var b in c.Buildings)
            if (b.DefId == AiContentIds.Marketplace && b.Construction != ConstructionState.Completed) return true;
        return false;
    }

    /// <summary>True if one tile of the footprint lies in the reach of a Marketplace (any construction state)
    /// of the settlement, or if the settlement has no Marketplace yet (a new colony builds its houses first).</summary>
    private bool InMarketRange(SettlementState s, BuildingDefinition def, TilePos origin, int rotation)
    {
        var serviceId = _sim.Content.Balance.GoodsSupplyServiceId;
        var any = false;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id) continue;
            var market = Def(b.DefId);
            if (market.ServiceId != serviceId) continue;
            any = true;
            if (ServiceReach.Touches(market, b.Origin, b.Rotation, def, origin, rotation)) return true;
        }
        return !any;
    }

    /// <summary>Utility list for the home settlement, first match wins.</summary>
    private SiteRequest? NextHomeBuilding(SettlementState s, Census c)
    {
        _feedKey = null;
        _economyRequest = false;
        _serviceHouse = null;
        if (SavingForWealth) return NextEssentialBuilding(s, c);
        var reserve = _diff.ReserveCoins;
        var treasury = _player.Treasury;
        var market = c.FirstOf(AiContentIds.Marketplace);
        var focusResidences = market is null ? new SiteRequest(AiContentIds.PioneerResidence)
            : new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1));
        bool Can(string id) => !SiteCoolingDown(s, id) && Unlocked(s, Def(id));
        bool Affordable(string id) => treasury - Def(id).BuildCost.Coins >= reserve;
        // The cloth chain waits for its goods instead of blocking the rest of the list (houses need only wood; a
        // tool-starved AI kept retrying a weaver and placed nothing else).
        bool InStock(string id) => Def(id).BuildCost.Goods.All(g => ConstructionRules.Available(s, g.Resource) >= g.Amount);
        // Expansion first: until the shipyard stands, the cloth chain stays at EarlyWeavers weavers, and once it is
        // unlocked new houses wait for it too, so the island doesn't fill up before it (it needs a coastal 3x3 site).
        var yardDef = Def(AiContentIds.Shipyard);
        var noYard = OwnShipCount() < 2 && c.Count(AiContentIds.Shipyard) == 0;
        var shipyardPending = noYard && Unlocked(s, yardDef) && !SiteCoolingDown(s, yardDef.Id);

        if (c.Count(AiContentIds.Forester) == 0 && Can(AiContentIds.Forester)) return new SiteRequest(AiContentIds.Forester);
        if (c.Count(AiContentIds.Fisherman) == 0 && Can(AiContentIds.Fisherman)) return new SiteRequest(AiContentIds.Fisherman);
        if (c.Residences < 3 && Can(AiContentIds.PioneerResidence)) return focusResidences;
        if (c.Count(AiContentIds.Marketplace) == 0 && Can(AiContentIds.Marketplace))
            return new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7);
        // Fishermen first (cheap, no bricks); the farm chains (WP-2) take over once they are capped or have no site.
        if (c.FoodDemand > c.Count(AiContentIds.Fisherman) * c.FoodPerFisher * 0.85 && c.Count(AiContentIds.Fisherman) < MaxFishers && Can(AiContentIds.Fisherman))
            return new SiteRequest(AiContentIds.Fisherman);
        var foresters = c.Count(AiContentIds.Forester);
        if (foresters < 1 + c.Residences / 8 && foresters < 4 && Can(AiContentIds.Forester)) return new SiteRequest(AiContentIds.Forester);

        if (Can(AiContentIds.Weaver) && Unlocked(s, Def(AiContentIds.SheepFarm)))
        {
            var weavers = c.Count(AiContentIds.Weaver);
            var sheep = c.Count(AiContentIds.SheepFarm);
            // Plan the chain for every house that will upgrade (early, so the sheep farms claim their pasture before
            // the town covers it). While tools are short (tool-starved AIs on crowded maps share one trader) only for
            // the houses already committed to the cloth tier, a quarter weaver ahead, so the tools go to houses and
            // upgrades first. WP-3: after the expansion the plan covers the houses at the tier the AI aims for
            // (citizens need more cloth per house).
            var toolsShort = _ai.Memory.TryGetValue("short:" + AiContentIds.Tools, out var shortTick)
                && Tick - shortTick < SimTime.SecondsToTicks(ToolsShortMemorySeconds);
            var clothDemand = toolsShort ? c.CommittedClothDemand + 0.25 * ClothPerWeaver
                : ExpansionDone() ? Math.Max(c.ClothDemand, c.PlannedDemand.GetValueOrDefault(AiContentIds.Cloth)) : c.ClothDemand;
            clothDemand += ProcessorDemand(c, AiContentIds.Cloth);
            var maxWeavers = noYard ? Math.Max(weavers, EarlyWeavers) : MaxWeavers;
            // WP-3: the wool side counts the farms' real pasture efficiency (a farm squeezed between houses makes a
            // fraction of its recipe rate). Farms follow the newest weaver while the weavers lack wool, and each new
            // weaver goes next to the newest farm, so every pair stays within carrier reach (DD-009). With no farm
            // site near the newest weaver (cooldown) the territory grows (Marketplace below).
            var weaverCloth = weavers * ClothPerWeaverRecipe;
            var woolCloth = WoolCloth(includeConstruction: true);
            if (Math.Min(weaverCloth, woolCloth) < clothDemand)
            {
                if (woolCloth <= weaverCloth)
                {
                    if (!SiteCoolingDown(s, AiContentIds.SheepFarm) && sheep < MaxSheepFarms
                        && Affordable(AiContentIds.SheepFarm) && InStock(AiContentIds.SheepFarm))
                        // A farm on scraps of pasture makes a fraction of its recipe and blocks land for more.
                        return Newest(c, AiContentIds.Weaver) is { } weaver
                            ? new SiteRequest(AiContentIds.SheepFarm, SiteFocus.Tile, weaver.Origin, MinResourceShare: MinPastureShare)
                            : new SiteRequest(AiContentIds.SheepFarm, MinResourceShare: MinPastureShare);
                }
                else if (weavers < maxWeavers && Affordable(AiContentIds.Weaver) && InStock(AiContentIds.Weaver))
                    return Newest(c, AiContentIds.SheepFarm) is { } farm
                        ? new SiteRequest(AiContentIds.Weaver, SiteFocus.Tile, farm.Origin)
                        : new SiteRequest(AiContentIds.Weaver);
            }
        }
        if (c.Count(AiContentIds.Chapel) == 0 && Can(AiContentIds.Chapel) && Affordable(AiContentIds.Chapel)
            && c.ServiceGap(Def(AiContentIds.Chapel).ServiceId!, tierNeedOnly: false).Count > 0)
            return market is null ? new SiteRequest(AiContentIds.Chapel) : new SiteRequest(AiContentIds.Chapel, SiteFocus.Tile, market.Origin.Offset(1, 1));
        if (c.Count(AiContentIds.Quarry) == 0 && Can(AiContentIds.Quarry) && Affordable(AiContentIds.Quarry))
            return new SiteRequest(AiContentIds.Quarry);
        if (c.FirstOf(AiContentIds.Quarry) is { Construction: ConstructionState.Completed } quarry
            && c.Count(AiContentIds.Stonemason) == 0
            && Can(AiContentIds.Stonemason) && Affordable(AiContentIds.Stonemason))
            return new SiteRequest(AiContentIds.Stonemason, SiteFocus.Tile, MiningRules.Entrance(quarry.Origin, Def(quarry.DefId), quarry.Rotation));
        // WP-3: citizen upgrades and the colony's plantations cost bricks; a recent brick shortage adds stonemasons.
        if (ExpansionDone() && c.FirstOf(AiContentIds.Quarry) is { Construction: ConstructionState.Completed } quarry2
            && c.Count(AiContentIds.Stonemason) is > 0 and < MaxStonemasons && RecentlyShort(AiContentIds.Bricks, 120)
            && Can(AiContentIds.Stonemason) && Affordable(AiContentIds.Stonemason))
            return new SiteRequest(AiContentIds.Stonemason, SiteFocus.Tile, MiningRules.Entrance(quarry2.Origin, Def(quarry2.DefId), quarry2.Rotation));
        if (c.Count(AiContentIds.Storage) < 2 && c.StorageNearlyFull && Can(AiContentIds.Storage) && Affordable(AiContentIds.Storage))
            return new SiteRequest(AiContentIds.Storage);
        var markets = c.Count(AiContentIds.Marketplace);
        // Territory expansion when houses, fishermen or (DD-045: the cloth chain grows with the settler houses) sheep
        // farms run out of sites.
        // DD-054: also before the territory fills up, where the new Marketplace claims the most unclaimed land (early,
        // while roads still reach the territory edge); once citizens live here, land is worth a quarter of the reserve.
        var citizens = PlanCap() > BasePlannedTierOrder;
        var landShort = LandShort(s);
        if (markets is > 0 and < MaxMarketplaces && (SiteCoolingDown(s, AiContentIds.PioneerResidence) || SiteCoolingDown(s, AiContentIds.Fisherman)
                || SiteCoolingDown(s, AiContentIds.SheepFarm) || (ExpansionDone() && EconomyWaitsForSite(s)) || landShort)
            && Can(AiContentIds.Marketplace) && !(landShort && MarketUnderConstruction(c))
            && treasury - Def(AiContentIds.Marketplace).BuildCost.Coins >= (landShort && citizens ? reserve / 4 : reserve))
        {
            var expand = new SiteRequest(AiContentIds.Marketplace, SiteFocus.Expand);
            if (landShort && _planner.FindSite(_pid, s, expand) is { IsValid: true }) return expand;
            return new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 8 + 5 * markets);
        }
        var targetResidences = Math.Min(HomeResidenceCap(c), 4 + c.FullResidences);
        // An upgrade earns far more tax than a new 2-resident pioneer house (DD-045): while auto-upgrade houses wait
        // only for coins or goods, the coins go to them before the town grows further.
        if (c.UpgradesWaiting > 0 && treasury < reserve) return null;
        if (shipyardPending) return null;
        if (c.Residences < targetResidences && Can(AiContentIds.PioneerResidence)
            && c.FoodDemand <= FoodSupply(c))
            return focusResidences;
        // WP-2: once the colony stands (expansion first), food chains, the next tier's services and tools.
        if (!ExpansionDone()) return null;
        var economy = NextEconomyBuilding(s, c);
        _economyRequest = economy is not null;
        return economy;
    }

    // ---------------------------------------------------------------- WP-2 production chains and services

    /// <summary>Fishermen's huts the home settlement gets at most (more food then comes from the farm chains).</summary>
    public const int MaxFishers = 8;
    /// <summary>Share of a chain head's recipe rate the AI plans with (carrier walks, short input gaps).</summary>
    public const double ChainEfficiency = 0.9;
    /// <summary>Heads (butchers, bakeries) per food chain; further food comes from the next chain in content order.</summary>
    public const int MaxChainHeads = 3;
    /// <summary>Tool makers the AI builds when its island has iron.</summary>
    public const int MaxToolMakers = 1;
    /// <summary>Buildings per tier service (tavern, school) a settlement gets at most: 1 + residences / this.</summary>
    public const int ResidencesPerService = 8;
    /// <summary>Tool stock below which the AI buys tools while its own tool makers produce (12 otherwise).</summary>
    public const int ToolBuyThresholdWithSmith = 6;

    private AiEconomyModel Model => _model ??= AiEconomyModel.For(_sim.Content);
    private AiEconomyModel? _model;
    /// <summary>Memory key recorded once the pending request (a material producer for one processor) is placed.</summary>
    private string? _feedKey;
    /// <summary>Seconds a chain or service building (and, after the colony, a Marketplace) without a site waits before
    /// the next search (60 s for the growth basics).</summary>
    public const double EconomySiteRetrySeconds = 300;
    /// <summary>True if the pending request came from <see cref="NextEconomyBuilding"/>.</summary>
    private bool _economyRequest;
    /// <summary>Set when a chain or service waits for coins or goods: the rest of the list waits too.</summary>
    private bool _blocked;

    /// <summary>Expansion first: the economy beyond fish, cloth and bricks waits for the colony (or a failed attempt).</summary>
    private bool ExpansionDone() =>
        ProductionIslandsFull() || UngrownCropGroups() == 0 && HasToolChainSettlement()
        || _ai.Memory.TryGetValue("colonyRetry", out var retry) && Tick < retry;

    internal bool ProductionNeedsExpansion() =>
        !ProductionIslandsFull() && (MissingCropGroups().Count > 0 || !HasToolChainSettlement());

    /// <summary>DD-133: the difficulty's limit of production islands after the home is reached.</summary>
    private bool ProductionIslandsFull() =>
        _diff.MaxProductionIslands > 0 && ProductionSettlements(includeHome: false).Count >= _diff.MaxProductionIslands;

    private bool IslandSupportsToolChain(IslandDefinition island) =>
        Model.ChainHeadsOf(AiContentIds.Tools)
            .Any(head => Model.ChainMembers(head).All(d => AiEconomyModel.IslandSupports(island, d)));

    private bool HasToolChainSettlement() =>
        ProductionSettlements(includeHome: true).Any(s =>
            _sim.Map.GetIsland(s.IslandId) is { } island && IslandSupportsToolChain(island));

    private int ToolChainSettlementId()
    {
        foreach (var s in ProductionSettlements(includeHome: true))
            if (_sim.Map.GetIsland(s.IslandId) is { } island && IslandSupportsToolChain(island)) return s.Id;
        return 0;
    }

    private int EconomicScore(IslandDefinition island) =>
        ColonyCropScore(island) + (HasToolChainSettlement() || !IslandSupportsToolChain(island) ? 0 : 1);

    /// <summary>WP-2: true if a building of the food or tool chains or a tier service (tavern, school) found no site
    /// recently, so the territory should grow (another Marketplace on a wider ring).</summary>
    private bool EconomyWaitsForSite(SettlementState s)
    {
        foreach (var good in new[] { AiContentIds.Food, AiContentIds.Tools })
        foreach (var head in Model.ChainHeadsOf(good))
        foreach (var d in Model.ChainMembers(head))
            if (Unlocked(s, d) && SiteCoolingDown(s, d.Id)) return true;
        foreach (var d in _sim.Content.Buildings)
            if (d.ServiceId is { } id && TierServiceIds.Contains(id) && Unlocked(s, d) && SiteCoolingDown(s, d.Id)) return true;
        return false;
    }

    /// <summary>Services <see cref="NextService"/> plans: every tier service except the Marketplace and the DD-049
    /// safety services. WP-3: further chapels too (the first one comes early in <see cref="NextHomeBuilding"/>), as
    /// the citizen upgrade needs every house covered.</summary>
    private HashSet<string> TierServiceIds => _tierServiceIds ??= BuildTierServiceIds();
    private HashSet<string>? _tierServiceIds;

    private HashSet<string> BuildTierServiceIds()
    {
        var balance = _sim.Content.Balance;
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tier in _sim.Content.Tiers)
        foreach (var need in tier.Needs)
            if (need.Kind == NeedKind.Service && need.Target != balance.GoodsSupplyServiceId
                && need.Target != balance.FireStationServiceId && need.Target != balance.DoctorServiceId)
                set.Add(need.Target);
        return set;
    }

    /// <summary>Food per minute the settlement's producers supply in the AI's planning: fishermen at their recipe
    /// rate, every other food producer (butcher, bakery) at <see cref="ChainEfficiency"/>.</summary>
    private double FoodSupply(Census c)
    {
        var supply = c.Count(AiContentIds.Fisherman) * c.FoodPerFisher;
        foreach (var d in Model.ProducersOf(AiContentIds.Food))
            if (d.Id != AiContentIds.Fisherman)
                supply += c.Count(d.Id) * AiEconomyModel.RatePerMinute(d, AiContentIds.Food) * ChainEfficiency;
        return supply;
    }

    /// <summary>WP-2/WP-3, first match wins: the tool chain when the island has iron; the services the town's tiers
    /// need where houses lack them (chapel, tavern, school; also while the tool chain waits for coins or goods); food
    /// chains (content order, e.g. cattle farm + butcher, then grain farm + windmill + bakery) while the planned food
    /// (<see cref="Census.PlannedDemand"/>) exceeds the supply; the cash crops the home island grows itself.</summary>
    private SiteRequest? NextEconomyBuilding(SettlementState s, Census c)
    {
        _blocked = false;
        if (_sim.Map.GetIsland(s.IslandId) is not { } island) return null;
        // Tools first: the mine, smelter and tool maker need land near the ore deposit before the town around it
        // fills up. WP-3: while they wait for coins or goods, the services the upgrade needs (chapel, tavern, school)
        // may go ahead (they are cheaper), and both come before farms claim the land between the houses.
        foreach (var head in Model.ChainHeadsOf(AiContentIds.Tools))
        {
            if (!ChainFeasible(s, island, head)) continue;
            if (Chain(s, c, head, MaxToolMakers, null, 0) is { } req) return req;
            break;
        }
        var toolsBlocked = _blocked;
        _blocked = false;
        if (NextService(s, c) is { } service) return service;
        if (_blocked || toolsBlocked) return null;
        var deficit = c.PlannedDemand.GetValueOrDefault(AiContentIds.Food) - FoodSupply(c);
        foreach (var head in Model.ChainHeadsOf(AiContentIds.Food))
        {
            if (!ChainFeasible(s, island, head)) continue;
            var rate = AiEconomyModel.RatePerMinute(head, AiContentIds.Food) * ChainEfficiency;
            // A new chain only for a real gap (a rest below the rounding slack is covered by the existing ones).
            var have = c.Count(head.Id);
            if (have == 0 && deficit / rate <= AiEconomyModel.Slack) continue;
            var units = Math.Min(MaxChainHeads, have + Math.Max(0, deficit) / rate);
            if (Chain(s, c, head, units, null, 0) is { } req) return req;
            if (_blocked) return null;
        }
        // WP-3: cash crops the home island can grow itself (the colony grows the rest, BuildColony).
        foreach (var crop in CropPlan())
        {
            if (crop.SettlementId != s.Id || !ChainFeasible(s, island, crop.Head)) continue;
            if (Chain(s, c, crop.Head, CropUnits(c, crop), null, 0) is { } req) return req;
            if (_blocked) return null;
        }
        // DD-054: processors of planned goods that only need goods the warehouse already holds (a tailor's cloth, a
        // goldsmith's shipped gold) are supplied by cart, so they go near the market without a chain of their own.
        foreach (var (good, head) in HomeProcessors(s))
        {
            if (!Unlocked(s, head) || SiteCoolingDown(s, head.Id) || !ProcessorShort(good, head, c.PlannedDemand.GetValueOrDefault(good))) continue;
            if (!Ready(s, head)) return null;
            var market = c.FirstOf(AiContentIds.Marketplace);
            return market is null ? new SiteRequest(head.Id) : new SiteRequest(head.Id, SiteFocus.Tile, market.Origin);
        }
        return null;
    }

    /// <summary>Processors the home town supplies by cart: <see cref="ProcessedGoods"/> and the crop processors moved
    /// off their colony (<see cref="HeadAtHome"/>).</summary>
    private List<(string Good, BuildingDefinition Head)> HomeProcessors(SettlementState home)
    {
        var processed = ProcessedGoods();
        foreach (var crop in CropPlan())
            if (crop.SettlementId != home.Id && HeadAtHome(crop)) processed.Add((crop.Good, crop.Head));
        return processed;
    }

    /// <summary>True if the player owns fewer processors than <paramref name="demand"/> needs (at least
    /// <see cref="MinCropUnits"/>, at most <see cref="MaxChainHeads"/>).</summary>
    private bool ProcessorShort(string good, BuildingDefinition head, double demand)
    {
        var rate = AiEconomyModel.RatePerMinute(head, good) * ChainEfficiency;
        if (rate <= 0) return false;
        var units = Math.Min(MaxChainHeads, Math.Max(MinCropUnits, demand / rate));
        return OwnCount(head.Id) < AiEconomyModel.UnitsFor(units);
    }

    private static string HeadAtHomeKey(CropChoice crop) => "headHome:" + crop.Good;

    /// <summary>DD-054: the crop's processor found no site on its colony, so it stands at home and the colony ships
    /// the processor's inputs.</summary>
    private bool HeadAtHome(CropChoice crop) => _ai.Memory.ContainsKey(HeadAtHomeKey(crop));

    /// <summary>True if the processor has inputs and the colony has a producer of each of them.</summary>
    private bool ColonyMakesInputs(SettlementState colony, Census c, BuildingDefinition head)
    {
        if (head.Recipe is not { Inputs.Count: > 0 } recipe) return false;
        foreach (var input in recipe.Inputs)
            if (Model.IsMaterial(input.Resource) || Model.UpstreamOf(input.Resource) is not { } up || c.Count(up.Id) == 0) return false;
        return true;
    }

    private int OwnCount(string defId)
    {
        var n = 0;
        foreach (var b in _sim.State.Buildings.Values)
            if (b.OwnerId == _pid && b.DefId == defId && !b.IsRuin) n++;
        return n;
    }

    /// <summary>Upgrade goods of the planned tiers (below <see cref="PlanCap"/>) that are not crop goods and whose
    /// producer only consumes other needed goods (clothes from cloth), with that producer.</summary>
    private List<(string Good, BuildingDefinition Head)> ProcessedGoods()
    {
        var cap = PlanCap();
        var needed = new List<string>();
        foreach (var tier in _sim.Content.Tiers)
        {
            if (tier.Order >= cap) continue;
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good)
                    foreach (var t in need.IsEitherOr ? need.Targets : [need.Target])
                        if (!needed.Contains(t)) needed.Add(t);
        }
        var list = new List<(string, BuildingDefinition)>();
        foreach (var good in needed)
        {
            if (IsCropGood(good)) continue;
            foreach (var d in Model.ProducersOf(good))
                if (d.Recipe is { Inputs.Count: > 0 } r && r.Inputs.All(i => needed.Contains(i.Resource) && i.Resource != good))
                {
                    list.Add((good, d));
                    break;
                }
        }
        return list;
    }

    /// <summary>Goods per minute the settlement's processors take from <paramref name="good"/> (a tailor's cloth).</summary>
    private double ProcessorDemand(Census c, string good)
    {
        var total = 0.0;
        foreach (var b in c.Buildings)
        {
            var d = Def(b.DefId);
            if (d.Recipe is { } r && r.Inputs.Any(i => i.Resource == good))
                total += AiEconomyModel.RatePerMinute(d, good, input: true) * ChainEfficiency;
        }
        return total;
    }

    /// <summary>True if every building of the chain is unlocked, not waiting for a site and possible on the island
    /// (fertility, surveyed ore deposit).</summary>
    private bool ChainFeasible(SettlementState s, IslandDefinition island, BuildingDefinition head)
    {
        foreach (var d in Model.ChainMembers(head))
        {
            if (!Unlocked(s, d) || SiteCoolingDown(s, d.Id) || !AiEconomyModel.IslandSupports(island, d)) return false;
            if (d.Mining is not null && !ExplorationRules.IsExplored(_sim, _pid, island.Id)) return false;
        }
        return true;
    }

    /// <summary>Next building for <paramref name="units"/> (fractional) working units of <paramref name="def"/>,
    /// weaver-pair pattern generalised: first the upstream producers for one more unit, each next to the newest
    /// building of its consumer; then the unit itself next to its newest upstream producer (a smelter at the mine
    /// entrance). A processor that consumes a construction material (a smelter's wood) gets one producer of it in
    /// carrier reach unless a producer or warehouse is already there. Null when nothing is missing or (<see cref="_blocked"/>) the next building waits for coins or goods.</summary>
    private SiteRequest? Chain(SettlementState s, Census c, BuildingDefinition def, double units, TilePos? focus, int depth)
    {
        var want = AiEconomyModel.UnitsFor(units);
        var have = c.Count(def.Id);
        var target = have >= want ? have : have + 1;
        var consumer = NewestLive(s, def.Id);
        BuildingState? source = null;
        if (def.Recipe is { } recipe && depth < 4)
        {
            foreach (var input in recipe.Inputs)
            {
                if (Model.IsMaterial(input.Resource) || Model.UpstreamOf(input.Resource) is not { } up) continue;
                var upRate = AiEconomyModel.RatePerMinute(up, input.Resource);
                if (upRate <= 0) continue;
                var upUnits = AiEconomyModel.RatePerMinute(def, input.Resource, input: true) * Math.Min(target, units) / upRate;
                if (Chain(s, c, up, upUnits, consumer?.Origin ?? focus, depth + 1) is { } req) return req;
                if (_blocked) return null;
                source ??= NewestLive(s, up.Id);
            }
            if (def.FetchRadius > 0)
                foreach (var input in recipe.Inputs)
                {
                    if (!Model.IsMaterial(input.Resource) || Model.UpstreamOf(input.Resource) is not { } up) continue;
                    foreach (var b in c.Buildings)
                    {
                        if (b.DefId != def.Id) continue;
                        var key = "feed:" + b.Id + ":" + input.Resource;
                        if (_ai.Memory.TryGetValue(key, out _) || ProducerInReach(s, b, def, input.Resource)) continue;
                        if (SiteCoolingDown(s, up.Id) || !Unlocked(s, Def(up.Id))) break;
                        if (!Ready(s, up)) return null;
                        _feedKey = key;
                        return new SiteRequest(up.Id, SiteFocus.Tile, b.Origin);
                    }
                }
        }
        if (have >= want || !Ready(s, def)) return null;
        TilePos? site = source is null ? focus ?? consumer?.Origin
            : Def(source.DefId).Mining is not null ? MiningRules.Entrance(source.Origin, Def(source.DefId), source.Rotation) : source.Origin;
        return site is { } tile ? new SiteRequest(def.Id, SiteFocus.Tile, tile) : new SiteRequest(def.Id);
    }

    /// <summary>Affordable above the coin reserve and the build goods in stock. Otherwise sets <see cref="_blocked"/>
    /// (missing goods are recorded as shortages, so the main ship buys them).</summary>
    private bool Ready(SettlementState s, BuildingDefinition def)
    {
        if (_player.Treasury - def.BuildCost.Coins < _diff.ReserveCoins)
        {
            _blocked = true;
            return false;
        }
        var ok = true;
        foreach (var g in def.BuildCost.Goods)
            if (ConstructionRules.Available(s, g.Resource) < g.Amount)
            {
                _ai.Memory["short:" + g.Resource] = Tick;
                ok = false;
            }
        if (!ok)
        {
            _blocked = true;
            LogThrottled("wait:" + def.Id, $"Waiting for goods for {def.Name} in {s.Name}.", 120);
        }
        return ok;
    }

    /// <summary>The settlement's building of <paramref name="defId"/> with the highest id, including ones placed
    /// earlier in this decision (the census does not list those).</summary>
    private BuildingState? NewestLive(SettlementState s, string defId)
    {
        BuildingState? newest = null;
        foreach (var b in _sim.State.Buildings.Values)
            if (b.SettlementId == s.Id && Model.BaseOf(b.DefId) == defId && !b.IsRuin && (newest is null || b.Id > newest.Id)) newest = b;
        return newest;
    }

    /// <summary>True if a producer of <paramref name="good"/> or a warehouse (carriers fetch stock there too) of the
    /// settlement lies in the carrier reach of <paramref name="processor"/> (Chebyshev gap between footprints ≤ its
    /// fetch radius).</summary>
    private bool ProducerInReach(SettlementState s, BuildingState processor, BuildingDefinition def, string good)
    {
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, processor.Rotation);
        var producers = Model.ProducersOf(good);
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id || b.IsRuin || b.Id == processor.Id) continue;
            var other = Def(b.DefId);
            if (!other.IsWarehouse && !producers.Contains(other)) continue;
            var (ow, oh) = Footprint.RotatedSize(other.Footprint.Width, other.Footprint.Height, b.Rotation);
            var gx = Math.Max(0, Math.Max(b.Origin.X - (processor.Origin.X + w - 1), processor.Origin.X - (b.Origin.X + ow - 1)));
            var gy = Math.Max(0, Math.Max(b.Origin.Y - (processor.Origin.Y + h - 1), processor.Origin.Y - (b.Origin.Y + oh - 1)));
            if (gx <= def.FetchRadius && gy <= def.FetchRadius) return true;
        }
        return false;
    }

    /// <summary>Services the town's tiers need (tiers.json, content order), apart from the Marketplace and the
    /// DD-049 safety services: one for the lowest-id uncovered house of a tier that needs it, once unlocked,
    /// capped at 1 + residences / <see cref="ResidencesPerService"/>, none while one of the kind is being built.</summary>
    private SiteRequest? NextService(SettlementState s, Census c)
    {
        foreach (var tier in _sim.Content.Tiers)
        {
            if (!c.HappinessByTier.ContainsKey(tier.Id)) continue;
            foreach (var need in tier.Needs)
            {
                if (need.Kind != NeedKind.Service || !TierServiceIds.Contains(need.Target)) continue;
                // DD-133: no services that only the upgrade beyond the difficulty's tier limit needs.
                if (TierCapped && tier.Order >= TierLimit && !need.RequiredForGrowth && !NeededBelowTierLimit(need.Target)) continue;
                if (SavingForWealth && !EssentialService(tier, need)) continue;
                var serviceId = need.Target;
                BuildingDefinition? def = null;
                foreach (var d in _sim.Content.Buildings)
                    if (d.ServiceId == serviceId && Unlocked(s, d)) { def = d; break; }
                if (def is null || SiteCoolingDown(s, def.Id)) continue;
                var count = c.Count(def.Id);
                if (count >= 1 + c.Residences / ResidencesPerService) continue;
                var completed = 0;
                foreach (var b in c.Buildings)
                    if (b.DefId == def.Id && b.Construction == ConstructionState.Completed) completed++;
                if (completed < count) continue; // wait for the one being built
                var (gap, first) = c.ServiceGap(serviceId);
                if (gap == 0 || first is null) continue;
                if (!Ready(s, def)) return null;
                var house = ServiceTarget(c, tier, serviceId, def.Id);
                var houseDef = Def(house.DefId);
                var (hw, hh) = Footprint.RotatedSize(houseDef.Footprint.Width, houseDef.Footprint.Height, house.Rotation);
                // The planner measures from the focus tile's centre; the house centre lies (w/2 − 0.5, h/2 − 0.5) off it.
                var offset = Math.Sqrt((hw / 2.0 - 0.5) * (hw / 2.0 - 0.5) + (hh / 2.0 - 0.5) * (hh / 2.0 - 0.5));
                _serviceHouse = house;
                return new SiteRequest(def.Id, SiteFocus.Tile, house.Origin, MaxDistance: def.ServiceRadius - offset);
            }
        }
        return null;
    }

    /// <summary>Uncovered houses <see cref="FirstServiceElsewhere"/> tries besides the target house.</summary>
    public const int FirstServiceTries = 12;

    /// <summary>The first building of a tier service whose target house has no site tries the other uncovered houses
    /// (lowest id first), so a packed settler town still gets its first school before other buildings take the gaps.</summary>
    private bool FirstServiceElsewhere(SettlementState s, Census c, SiteRequest request)
    {
        var def = Def(request.BuildingId);
        if (def.ServiceId is not { } serviceId || c.Count(def.Id) > 0 || _serviceHouse is not { } target) return false;
        var tried = 0;
        foreach (var house in c.Uncovered(serviceId).OrderBy(b => b.Id))
        {
            if (house.Id == target.Id) continue;
            if (++tried > FirstServiceTries) break;
            var houseDef = Def(house.DefId);
            var (hw, hh) = Footprint.RotatedSize(houseDef.Footprint.Width, houseDef.Footprint.Height, house.Rotation);
            var offset = Math.Sqrt((hw / 2.0 - 0.5) * (hw / 2.0 - 0.5) + (hh / 2.0 - 0.5) * (hh / 2.0 - 0.5));
            var alt = new SiteRequest(def.Id, SiteFocus.Tile, house.Origin, MaxDistance: def.ServiceRadius - offset);
            if (_planner.FindSite(_pid, s, alt) is not { IsValid: true }) continue;
            _ai.Memory.Remove("nosite:" + def.Id + ":" + s.Id);
            return TryBuild(s, alt);
        }
        return false;
    }

    /// <summary>The house the pending <see cref="NextService"/> request must cover (null for other requests).</summary>
    private BuildingState? _serviceHouse;

    /// <summary>DD-054: minimum seconds between two blocks of houses cleared for a service.</summary>
    public const double ServiceClearSeconds = 120;

    /// <summary>Completed tier services of the settlement (not the Marketplace, not <paramref name="exceptService"/>)
    /// whose every covered house another building of the same service covers too.</summary>
    private HashSet<int> RedundantServices(SettlementState s, string exceptService)
    {
        var supply = _sim.Content.Balance.GoodsSupplyServiceId;
        var all = _sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id && !b.IsRuin).OrderBy(b => b.Id).ToList();
        var houses = all.Where(b => b.Residence is not null).ToList();
        var result = new HashSet<int>();
        foreach (var b in all)
        {
            var d = Def(b.DefId);
            if (d.ServiceId is not { } service || b.Residence is not null || service == supply || service == exceptService
                || b.Construction != ConstructionState.Completed) continue;
            var self = new[] { b };
            var others = all.Where(o => o.Id != b.Id && Def(o.DefId).ProvidesService(service)).ToList();
            if (others.Count == 0) continue;
            if (houses.All(h => !PopulationRules.IsCovered(_sim, h, service, self) || PopulationRules.IsCovered(_sim, h, service, others)))
                result.Add(b.Id);
        }
        return result;
    }

    /// <summary>DD-054: one grid block (<see cref="SettlementPlanner.Pitch"/>) near the target house whose buildings
    /// are all movable, fewest residents first (ties: nearest, then lowest block).</summary>
    private bool ClearGridBlockForService(SettlementState s, Census c, SiteRequest request, BuildingState house)
    {
        if (_ai.Memory.TryGetValue("clearTick", out var last) && Tick - last < SimTime.SecondsToTicks(ServiceClearSeconds)) return false;
        // The early town still grows into free land (the food chain goes first); only a citizen town clears houses.
        if (PlanCap() <= BasePlannedTierOrder) return false;
        var def = Def(request.BuildingId);
        // The target house first, then the other uncovered houses of its kind.
        var targets = new List<(BuildingState House, double X, double Y)>();
        foreach (var t in c.Uncovered(def.ServiceId!).Where(b => b.DefId == house.DefId).OrderBy(b => b.Id != house.Id).ThenBy(b => b.Id))
        {
            var td = Def(t.DefId);
            var (tw, th) = Footprint.RotatedSize(td.Footprint.Width, td.Footprint.Height, t.Rotation);
            targets.Add((t, t.Origin.X + tw / 2.0, t.Origin.Y + th / 2.0));
        }
        if (targets.Count == 0 || targets[0].House.Id != house.Id) return false;
        var grid = _planner.GridOrigin(s);
        var pitch = SettlementPlanner.Pitch;
        // Once the second city exists, its open land takes the cloth chain, so the home town's may give way too.
        var farmsMove = City() is not null;
        int Block(int v, int g) => (int)Math.Floor((v - g - 1) / (double)pitch);
        var blocks = new Dictionary<(int X, int Y), (List<BuildingState> Houses, int Residents, bool Blocked)>();
        var redundant = RedundantServices(s, def.ServiceId!);
        var serviceBlocks = new HashSet<(int, int)>();
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id) continue;
            var d = Def(b.DefId);
            var (w, h) = Footprint.RotatedSize(d.Footprint.Width, d.Footprint.Height, b.Rotation);
            var keys = new HashSet<(int, int)>();
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                keys.Add((Block(b.Origin.X + x, grid.X), Block(b.Origin.Y + y, grid.Y)));
            foreach (var key in keys)
            {
                var e = blocks.GetValueOrDefault(key, ([], 0, false));
                // At most one redundant service per block, so two services cannot both count on the other.
                var service = redundant.Contains(b.Id) && serviceBlocks.Add(key);
                var movable = b.Residence is not null || service
                    || (farmsMove && b.DefId is AiContentIds.SheepFarm or AiContentIds.Weaver);
                if (!movable || b.Id == house.Id || b.IsRuin || b.Construction != ConstructionState.Completed) e.Blocked = true;
                else
                {
                    e.Houses.Add(b);
                    e.Residents += b.Residence?.Residents ?? 0;
                }
                blocks[key] = e;
            }
        }
        var ranked = new List<(double Score, (int X, int Y) Key, TilePos Origin)>();
        foreach (var (key, e) in blocks)
        {
            if (e.Blocked || e.Houses.Count == 0) continue;
            double cx = grid.X + key.X * pitch + 1 + (pitch - 1) / 2.0, cy = grid.Y + key.Y * pitch + 1 + (pitch - 1) / 2.0;
            for (var i = 0; i < targets.Count; i++)
            {
                var (target, hx, hy) = targets[i];
                if (e.Houses.Contains(target)) continue;
                if (FitInBlock(s, def, grid, key, e.Houses, hx, hy) is not { } origin) continue;
                ranked.Add((i * 10000 + e.Residents * 100 + Math.Sqrt((cx - hx) * (cx - hx) + (cy - hy) * (cy - hy)), key, origin));
                break;
            }
        }
        if (ranked.Count == 0) return false;
        ranked.Sort((a, b) => a.Score != b.Score ? a.Score.CompareTo(b.Score) : a.Key.CompareTo(b.Key));
        var best = ranked[0];
        _ai.Memory["clearTick"] = Tick;
        var houses = blocks[best.Key].Houses;
        houses.Sort((a, b) => a.Id.CompareTo(b.Id));
        foreach (var b in houses)
            if (!Issue(new DemolishBuildingCommand(b.Id))) return false;
        Log($"Cleared {houses.Count} buildings for {def.Name} in {s.Name}.");
        _ai.Memory.Remove("nosite:" + def.Id + ":" + s.Id);
        return TryBuild(s, request with { FocusTile = best.Origin, MaxDistance = 3 });
    }

    /// <summary>An origin inside the grid block <paramref name="key"/> where the service fits once the block's houses
    /// are gone (own territory, buildable land, no road or planted vegetation, every other building one of
    /// <paramref name="houses"/>) and its centre lies within its service radius of the house centre.</summary>
    private TilePos? FitInBlock(SettlementState s, BuildingDefinition def, TilePos grid, (int X, int Y) key,
        List<BuildingState> houses, double hx, double hy)
    {
        var pitch = SettlementPlanner.Pitch;
        var size = pitch - 1;
        int bx0 = grid.X + key.X * pitch + 1, by0 = grid.Y + key.Y * pitch + 1;
        var map = _sim.Map;
        for (var rot = 0; rot < 2; rot++)
        {
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rot);
            if (w > size || h > size) continue;
            for (var oy = 0; oy <= size - h; oy++)
            for (var ox = 0; ox <= size - w; ox++)
            {
                var origin = new TilePos(bx0 + ox, by0 + oy);
                double cx = origin.X + w / 2.0, cy = origin.Y + h / 2.0;
                if ((cx - hx) * (cx - hx) + (cy - hy) * (cy - hy) > (def.ServiceRadius - 1.0) * (def.ServiceRadius - 1.0)) continue;
                var ok = true;
                for (var y = 0; y < h && ok; y++)
                for (var x = 0; x < w && ok; x++)
                {
                    var p = origin.Offset(x, y);
                    if (!map.InBounds(p)) { ok = false; break; }
                    var idx = map.Index(p);
                    var terrain = map.GetTerrain(idx);
                    var occupant = _sim.Grid.BuildingAt(idx);
                    ok = _sim.State.TerritorySettlement[idx] == s.Id && TerrainInfo.IsBuildable(terrain) && terrain != TerrainType.Beach
                        && !_sim.Grid.HasRoad(idx) && _sim.Grid.VegetationAt(idx) is not { OwnerId: not null }
                        && (occupant == 0 || houses.Any(b => b.Id == occupant));
                }
                if (ok) return origin;
            }
        }
        return null;
    }

    /// <summary>DD-054: a tier service without a site (a town packed with houses) first tries a grid block near its
    /// target house (<see cref="ClearGridBlockForService"/>). A service the settlement's highest tier needs then gets
    /// the footprint that covers the most of its uncovered houses. Every footprint tile must be own buildable land without road or planted
    /// vegetation, free or under a movable building (a completed residence, a redundant service, the cloth chain once
    /// the second city exists), and the footprint must touch an own road that reaches a warehouse. Score: newly
    /// covered houses weighted by the other upgrade services they already have, minus
    /// <see cref="ClearPenaltyPerBuilding"/> per demolished building (ties: fewer residents, then row-major origin).
    /// The buildings are demolished with normal commands and the service is placed at once. At most one demolition
    /// per <see cref="ServiceClearSeconds"/>.</summary>
    private bool ClearBlockForService(SettlementState s, Census c, SiteRequest request)
    {
        // The early town still grows into free land (the food chain goes first); only a citizen town clears houses.
        if (PlanCap() <= BasePlannedTierOrder) return false;
        if (_serviceHouse is { } target && ClearGridBlockForService(s, c, request, target)) return true;
        var topTier = _sim.Content.Tiers.LastOrDefault(t => c.HappinessByTier.ContainsKey(t.Id));
        if (topTier is null || !topTier.Needs.Any(n => n.Kind == NeedKind.Service && n.Target == Def(request.BuildingId).ServiceId)) return false;
        // The missing site first makes the second city due (CityDue); houses give way once it exists or failed.
        if (_diff.BuildsSecondCity && City() is null && !_ai.Memory.ContainsKey("cityRetry")) return false;
        var mayDemolish = !(_ai.Memory.TryGetValue("clearTick", out var last) && Tick - last < SimTime.SecondsToTicks(ServiceClearSeconds));
        var def = Def(request.BuildingId);
        var serviceId = def.ServiceId!;
        var targets = new List<(BuildingState House, int W, int H, double Weight)>();
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var t in c.Uncovered(serviceId).OrderBy(b => b.Id))
        {
            if (!t.IsRoadConnected) continue;
            var td = Def(t.DefId);
            var (tw, th) = Footprint.RotatedSize(td.Footprint.Width, td.Footprint.Height, t.Rotation);
            var weight = 2.0;
            if (_sim.Content.Tiers.FirstOrDefault(x => x.Id == t.Residence!.TierId) is { } tier)
                foreach (var need in tier.Needs)
                    if (need.Kind == NeedKind.Service && need.RequiredForUpgrade && need.Target != serviceId
                        && PopulationRules.IsNeedMet(_sim, t.Residence!, need.Target)) weight++;
            targets.Add((t, tw, th, weight));
            minX = Math.Min(minX, t.Origin.X); minY = Math.Min(minY, t.Origin.Y);
            maxX = Math.Max(maxX, t.Origin.X + tw); maxY = Math.Max(maxY, t.Origin.Y + th);
        }
        if (targets.Count == 0) return false;
        var movable = new Dictionary<int, BuildingState>();
        foreach (var b in _sim.State.Buildings.Values)
            if (b.SettlementId == s.Id && b.Residence is not null && !b.IsRuin && b.Construction == ConstructionState.Completed)
                movable[b.Id] = b;
        // Demolished residents must not drop the service below its unlock (the placement would be rejected).
        var spareResidents = int.MaxValue;
        if (def.Unlock is { } unlock)
            spareResidents = Math.Min(ConstructionRules.PlayerResidentsAtOrAbove(_sim, _pid, unlock.TierId),
                ConstructionRules.ResidentsAtOrAbove(_sim, s.Id, unlock.TierId)) - unlock.MinResidents;
        var map = _sim.Map;
        var grid = _sim.Grid;
        bool Site(TilePos p, out int occupant)
        {
            occupant = 0;
            if (!map.InBounds(p)) return false;
            var idx = map.Index(p);
            var terrain = map.GetTerrain(idx);
            if (_sim.State.TerritorySettlement[idx] != s.Id || !TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach
                || grid.HasRoad(idx) || grid.VegetationAt(idx) is { OwnerId: not null }) return false;
            occupant = grid.BuildingAt(idx);
            return occupant == 0 || movable.ContainsKey(occupant);
        }
        bool RoadAccess(int x, int y) =>
            grid.RoadOwner(new TilePos(x, y)) == _pid && grid.NetworkHasWarehouse(grid.NetworkAt(new TilePos(x, y)));
        var radius = def.ServiceRadius;
        var r2 = ServiceReach.RadiusSquared(def);
        (double Score, int Residents, TilePos Origin, int Rotation, List<int> Demolish)? best = null;
        var cleared = new SortedSet<int>();
        for (var rot = 0; rot < (def.Footprint.Width == def.Footprint.Height ? 1 : 2); rot++)
        {
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rot);
            for (var oy = minY - radius - h; oy <= maxY + radius; oy++)
            for (var ox = minX - radius - w; ox <= maxX + radius; ox++)
            {
                cleared.Clear();
                var ok = true;
                for (var y = 0; y < h && ok; y++)
                for (var x = 0; x < w && ok; x++)
                {
                    ok = Site(new TilePos(ox + x, oy + y), out var occupant);
                    if (ok && occupant != 0) cleared.Add(occupant);
                }
                if (!ok || (cleared.Count > 0 && !mayDemolish)) continue;
                var road = false;
                for (var x = 0; x < w && !road; x++)
                    road = RoadAccess(ox + x, oy - 1) || RoadAccess(ox + x, oy + h);
                for (var y = 0; y < h && !road; y++)
                    road = RoadAccess(ox - 1, oy + y) || RoadAccess(ox + w, oy + y);
                if (!road) continue;
                int cx2 = 2 * ox + w, cy2 = 2 * oy + h;
                var gain = 0.0;
                var covered = 0;
                foreach (var (house, hw, hh, weight) in targets)
                {
                    if (cleared.Contains(house.Id)) continue;
                    if (ServiceReach.DistanceSquared(cx2, cy2, house.Origin, hw, hh) > r2) continue;
                    gain += weight;
                    covered++;
                }
                var score = gain - ClearPenaltyPerBuilding * cleared.Count;
                if (covered < Math.Min(MinClearCoverage, targets.Count) || score <= 0) continue;
                var residents = 0;
                foreach (var id in cleared) residents += movable[id].Residence?.Residents ?? 0;
                if (residents > spareResidents) continue;
                if (best is { } b0 && (score < b0.Score || score == b0.Score && residents >= b0.Residents)) continue;
                best = (score, residents, new TilePos(ox, oy), rot, cleared.ToList());
            }
        }
        if (best is not { } pick) return false;
        if (pick.Demolish.Count > 0)
        {
            _ai.Memory["clearTick"] = Tick;
            foreach (var id in pick.Demolish)
                if (!Issue(new DemolishBuildingCommand(id))) return false;
            Log($"Cleared {pick.Demolish.Count} buildings for {def.Name} in {s.Name}.");
        }
        _ai.Memory.Remove("nosite:" + def.Id + ":" + s.Id);
        return Issue(new PlaceBuildingCommand(def.Id, pick.Origin, pick.Rotation), $"Placed {def.Name} at {pick.Origin} in {s.Name}.")
            || TryBuild(s, request with { FocusTile = pick.Origin, MaxDistance = 3 });
    }

    /// <summary>Score a demolished building costs <see cref="ClearBlockForService"/> (a newly covered house is worth
    /// 2 plus its other upgrade services).</summary>
    public const double ClearPenaltyPerBuilding = 3;
    /// <summary>Uncovered houses a service placed by <see cref="ClearBlockForService"/> covers at least (or all).</summary>
    public const int MinClearCoverage = 3;

    /// <summary>WP-3: the house a new service building must cover (its site lies within the service radius). Upgrade
    /// coverage counts only where all services meet, so the uncovered houses that already have the most of the tier's
    /// other upgrade services come first (ties: lowest id). If the last pick of this service is still uncovered (its
    /// site search failed), the next house in that order gets its turn.</summary>
    private BuildingState ServiceTarget(Census c, PopulationTierDefinition tier, string serviceId, string defId)
    {
        var list = c.Uncovered(serviceId);
        var ranked = new List<(BuildingState House, int Covered)>(list.Count);
        foreach (var b in list)
        {
            var covered = 0;
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Service && need.RequiredForUpgrade && need.Target != serviceId
                    && PopulationRules.IsNeedMet(_sim, b.Residence!, need.Target)) covered++;
            ranked.Add((b, covered));
        }
        ranked.Sort((a, b) => a.Covered != b.Covered ? b.Covered.CompareTo(a.Covered) : a.House.Id.CompareTo(b.House.Id));
        var key = "svcpick:" + defId;
        var index = 0;
        if (_ai.Memory.TryGetValue(key, out var last))
        {
            var at = ranked.FindIndex(r => r.House.Id == last);
            if (at >= 0) index = (at + 1) % ranked.Count;
        }
        var house = ranked[index].House;
        _ai.Memory[key] = house.Id;
        return house;
    }

    private void BuildColony(SettlementState colony, Census home)
    {
        var c = CensusOf(colony);
        _ruinsCleared += ClearRuins(c, MaxRuinDemolitionsPerDecision - _ruinsCleared);
        if (c.UnderConstruction >= _diff.MaxParallelConstructions) return;
        bool Can(string id) => !SiteCoolingDown(colony, id) && Unlocked(colony, Def(id));
        var island = _sim.Map.GetIsland(colony.IslandId);
        SiteRequest? CropChains(bool first)
        {
            if (island is null) return null;
            foreach (var crop in CropPlan())
            {
                if (crop.SettlementId != colony.Id) continue;
                if (!HeadAtHome(crop) && SiteCoolingDown(colony, crop.Head.Id) && ColonyMakesInputs(colony, c, crop.Head))
                {
                    _ai.Memory[HeadAtHomeKey(crop)] = 1;
                    Log($"{crop.Head.Name} moves to the home island and {colony.Name} ships its inputs.");
                }
                if (!ChainFeasible(colony, island, crop.Head)) continue;
                _blocked = false;
                _feedKey = null;
                var units = first ? MinCropUnits : SavingForWealth ? EssentialCropUnits(home, crop) : CropUnits(home, crop);
                if (units > 0 && Chain(colony, c, crop.Head, units, null, 0) is { } req) return req;
                if (first) return null; // the first crop's starter chain goes before everything else
            }
            return null;
        }
        // The founding cargo covers the first crop's starter chain (two plantations and a distillery); then a small
        // village, then every crop chain at the size the home town plans.
        var next = SiteForToolChain();
        if (next is null) next = CropChains(first: true);
        SiteRequest? SiteForToolChain()
        {
            if (island is null || SavingForWealth) return null;
            if (ToolChainSettlementId() != colony.Id) return null;
            foreach (var head in Model.ChainHeadsOf(AiContentIds.Tools))
                if (ChainFeasible(colony, island, head)
                    && Chain(colony, c, head, MaxToolMakers, null, 0) is { } req) return req;
            return null;
        }
        if (next is null && c.Count(AiContentIds.Fisherman) == 0 && Can(AiContentIds.Fisherman)) next = new SiteRequest(AiContentIds.Fisherman);
        else if (next is null && c.Residences < 6 && Can(AiContentIds.PioneerResidence))
            next = c.FirstOf(AiContentIds.Marketplace) is { } market
                ? new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1))
                : new SiteRequest(AiContentIds.PioneerResidence);
        // DD-033: the village only gets food through a Marketplace in range.
        else if (next is null && c.Count(AiContentIds.Marketplace) == 0 && Can(AiContentIds.Marketplace))
            next = new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7);
        // DD-054: a crop chain without a site grows the colony's territory.
        else if (next is null && island is not null && c.Count(AiContentIds.Marketplace) is > 0 and < MaxMarketplaces
            && !MarketUnderConstruction(c) && Can(AiContentIds.Marketplace)
            && _player.Treasury - Def(AiContentIds.Marketplace).BuildCost.Coins >= (SavingForWealth ? Reserve : _diff.ReserveCoins / 4)
            && CropPlan().Any(crop => crop.SettlementId == colony.Id
                && Model.ChainMembers(crop.Head).Any(d => SiteCoolingDown(colony, d.Id) && Unlocked(colony, d))))
            next = new SiteRequest(AiContentIds.Marketplace, SiteFocus.Expand);
        next ??= CropChains(first: false);
        if (next is not null && TryBuild(colony, next.Value) && _feedKey is not null) _ai.Memory[_feedKey] = Tick;
        _feedKey = null;
    }

    /// <summary>DD-011: keeps every forester and crop farm supplied. If fewer plants (any age) than
    /// <see cref="SettlementPlanner.WantedPlants"/> are in range, plants trees / fields of the crop on the nearest
    /// free tiles with a normal <see cref="PlantCommand"/>, capped by coins above the reserve. Natural trees regrow
    /// after felling, so a forester in a forest needs no planting.</summary>
    private void TendPlants(SettlementState s, Census c)
    {
        foreach (var b in c.Buildings)
        {
            var def = Def(b.DefId);
            if (def.Harvest is not { } harvest || b.OwnerId != _pid) continue;
            var missing = SettlementPlanner.WantedPlants(_sim, def)
                - HarvestRules.CountTargets(_sim, _pid, def, b.Origin, b.Rotation, readyOnly: false);
            if (missing <= 0) continue;
            var crop = harvest.Target == HarvestTarget.Field ? harvest.Crop : null;
            if (crop is not null && !ConstructionRules.IsCropUnlocked(_sim, _pid, crop)) continue; // DD-121
            var cost = PlacementCheck.PlantCost(_sim.Content, crop);
            var budget = _player.Treasury - _diff.ReserveCoins;
            if (cost.Coins > 0) missing = Math.Min(missing, budget / cost.Coins);
            if (missing <= 0)
            {
                LogThrottled("plantcoins", "Bottleneck: not enough coins to plant trees or fields.", 120);
                return;
            }
            var tiles = _planner.PlantTiles(s, b, missing);
            if (tiles.Count == 0 && _planner.ForestToClear(s, b, missing) is { Count: > 0 } forest
                && PlacementCheck.CheckClearVegetation(_sim, _pid, forest, _preview))
            {
                // DD-054: a crop farm in a forest clears the trees first; the fields follow next decision.
                Issue(new ClearVegetationCommand(forest), $"Cleared {forest.Count} forest tiles for {def.Name} {b.Id} in {s.Name}.");
                continue;
            }
            if (tiles.Count == 0)
            {
                LogThrottled("noplant:" + b.Id, $"No free tiles to plant around {def.Name} {b.Id}.", 300);
                continue;
            }
            if (!PlacementCheck.CheckPlanting(_sim, _pid, tiles, crop, _preview)) continue;
            Issue(new PlantCommand(tiles, crop),
                $"Planted {tiles.Count} {(crop is null ? "trees" : crop + " fields")} around {def.Name} {b.Id} in {s.Name}.");
        }
    }

    /// <summary>True if a building of the census consumes <paramref name="good"/>.</summary>
    private bool ConsumedIn(Census c, string good)
    {
        foreach (var b in c.Buildings)
            if (Def(b.DefId).Recipe is { } r && r.Inputs.Any(i => i.Resource == good)) return true;
        return false;
    }

    private void FixRoads(SettlementState s, Census c)
    {
        foreach (var b in c.Buildings)
        {
            if (b.Construction != ConstructionState.Completed || b.IsRoadConnected) continue;
            var def = Def(b.DefId);
            // DD-054: carts only collect output from buildings touching the warehouse road network; a producer whose
            // output a processor of the settlement fetches (DD-009) needs no road.
            if (!def.RequiresRoad && def.Mining is null
                && !(def.Recipe is { Outputs.Count: > 0 } recipe && recipe.Outputs.Any(o => !ConsumedIn(c, o.Resource)))) continue;
            var route = _planner.RoadToBuilding(_pid, s, b);
            if (route is not { } r || r.Roads.Count + r.Quays.Count + r.Bridges.Count == 0)
            {
                LogThrottled("noroad:" + b.Id, $"Bottleneck: {def.Name} {b.Id} has no road and none can be built.", 180);
                continue;
            }
            // DD-015: beach tiles of the route are Kai tiles (validated before issuing so a missing brick does not
            // leave half a road).
            if (r.Quays.Count > 0 && !_sim.Validate(_pid, new PlaceRoadCommand(r.Quays, RoadKind.Quay)).Success)
            {
                LogThrottled("noquay:" + b.Id, $"Bottleneck: {def.Name} {b.Id} needs {r.Quays.Count} quay tiles it cannot pay.", 180);
                continue;
            }
            // DD-016: same for the river tiles of the route (bridges cost wood).
            if (r.Bridges.Count > 0 && !_sim.Validate(_pid, new PlaceRoadCommand(r.Bridges, RoadKind.Bridge)).Success)
            {
                LogThrottled("nobridge:" + b.Id, $"Bottleneck: {def.Name} {b.Id} needs {r.Bridges.Count} bridge tiles it cannot pay.", 180);
                continue;
            }
            if (r.Roads.Count > 0) Issue(new PlaceRoadCommand(r.Roads));
            if (r.Quays.Count > 0) Issue(new PlaceRoadCommand(r.Quays, RoadKind.Quay));
            if (r.Bridges.Count > 0) Issue(new PlaceRoadCommand(r.Bridges, RoadKind.Bridge));
            Log($"Reconnected {def.Name} {b.Id} with {r.Roads.Count} road, {r.Quays.Count} quay and {r.Bridges.Count} bridge tiles.");
            return;
        }
    }

    // ---------------------------------------------------------------- finance

    /// <summary>Happiness above the tier's growth/upgrade threshold at which the AI raises taxes when short of coins.</summary>
    public const int TaxComfortMargin = 10;
    /// <summary>DD-133 adaptive taxes: lower a tier's tax below this average happiness.</summary>
    public const int AdaptiveTaxLowHappiness = 70;
    /// <summary>DD-133 adaptive taxes: raise a tier's tax above this average happiness, up to the target rate.</summary>
    public const int AdaptiveTaxHighHappiness = 85;

    private void ManageTaxes(Census c)
    {
        var rule = _sim.Content.Balance.TaxRate;
        var threshold = _sim.Content.Balance.EmigrationHappinessThreshold;
        var stepHappiness = rule.StepPercent * rule.HappinessPerPercent;
        var leastByTier = LeastHappinessByTier();
        foreach (var tier in _sim.Content.Tiers)
        {
            var rate = _player.TaxRates.TryGetValue(tier.Id, out var current) ? current : rule.DefaultPercent;
            // DD-059: a house of the tier in any settlement (e.g. a colony still waiting for its Marketplace) is below
            // the emigration threshold: cut the tax at once by enough steps to lift it above, then wait one population
            // interval (happiness is only recomputed then) before reacting again.
            int? least = leastByTier.TryGetValue(tier.Id, out var l) ? l : null;
            var restoreKey = "emigrationTaxRestore:" + tier.Id;
            if (least < threshold && rate > rule.MinPercent)
            {
                var key = "emigrationTax:" + tier.Id;
                if (_ai.Memory.TryGetValue(key, out var last)
                    && Tick - last <= SimTime.SecondsToTicks(_sim.Content.Balance.PopulationIntervalSeconds)) continue;
                var steps = (int)Math.Ceiling((threshold + 1 - least.Value) / stepHappiness);
                var cut = Math.Max(rule.MinPercent, rate - steps * rule.StepPercent);
                var cutCmd = new SetTaxRateCommand(tier.Id, cut);
                if (!_sim.Validate(_pid, cutCmd).Success) continue;
                _ai.Memory[key] = Tick;
                _ai.Memory.TryAdd(restoreKey, rate);
                Issue(cutCmd, $"Tax for {tier.Name}: {rate}% to {cut}% (a house is at happiness {least}, residents would leave).");
                continue;
            }
            if (!c.HappinessByTier.TryGetValue(tier.Id, out var hp))
            {
                // No home houses of the tier to steer by: step back to the rate before the cut once it is safe.
                if (!_ai.Memory.TryGetValue(restoreKey, out var before)) continue;
                if (rate >= before) _ai.Memory.Remove(restoreKey);
                else if (least is null || least - stepHappiness >= threshold)
                {
                    var up = new SetTaxRateCommand(tier.Id, (int)Math.Min(before, rate + rule.StepPercent));
                    if (_sim.Validate(_pid, up).Success) Issue(up, $"Tax for {tier.Name}: {rate}% -> {up.Percent}% (no house at risk of emigration).");
                }
                continue;
            }
            _ai.Memory.Remove(restoreKey);
            var avg = hp.Sum / (double)hp.Count;
            var desired = _diff.TargetTaxRatePercent;
            // DD-133: adaptive taxes keep the shortage boost, measured against at least the default level's reserve,
            // so a small reserve does not cut the income the economy needs.
            var cushion = _diff.AdaptiveTaxes
                ? Math.Max(Reserve, MatchFactory.EffectiveAiDifficulty(_sim.Content, null).ReserveCoins)
                : Reserve;
            if (_player.Treasury < 0) desired += 2 * rule.StepPercent;
            else if (_player.Treasury < cushion) desired += rule.StepPercent;
            else if (_player.Treasury < 2 * cushion && rate > desired) desired = rate; // hysteresis
            // Short of coins and the tier is comfortably above its growth and upgrade happiness: one more step (each
            // costs happinessPerPercent × step). Upgrades and new buildings are coin-bound (DD-045 small houses).
            var comfort = Math.Max(tier.MinHappinessForGrowth, tier.Upgrade?.MinHappiness ?? 0);
            if (_player.Treasury < 2 * cushion && avg >= comfort + TaxComfortMargin)
                desired = Math.Max(desired, rate + rule.StepPercent);
            else if (_player.Treasury < 2 * cushion && avg >= comfort && rate > desired) desired = rate;
            if (_diff.AdaptiveTaxes)
            {
                AdaptTax(tier, rate, desired, avg, least, stepHappiness);
                continue;
            }
            if (avg < tier.MinHappinessForGrowth + 5) desired = Math.Min(desired, rate - rule.StepPercent);
            // DD-059: no raise that would push a house below the emigration threshold.
            if (least - stepHappiness < threshold) desired = Math.Min(desired, rate);
            desired = Math.Clamp(desired, rule.MinPercent, rule.MaxPercent);
            if (desired == rate) continue;
            var next = rate + Math.Sign(desired - rate) * rule.StepPercent;
            next = Math.Clamp(next, rule.MinPercent, rule.MaxPercent);
            var cmd = new SetTaxRateCommand(tier.Id, next);
            if (!_sim.Validate(_pid, cmd).Success) continue;
            Issue(cmd, $"Tax for {tier.Name}: {rate}% -> {next}% (happiness {avg:F0}, treasury {_player.Treasury}).");
        }
    }

    /// <summary>DD-133: lowers the tax below <see cref="AdaptiveTaxLowHappiness"/> and raises it above
    /// <see cref="AdaptiveTaxHighHappiness"/> up to <paramref name="target"/> (the target rate plus the shortage
    /// boost). One step per population interval at most, as happiness is only recomputed then.</summary>
    private void AdaptTax(PopulationTierDefinition tier, int rate, int target, double avg, int? least, double stepHappiness)
    {
        var rule = _sim.Content.Balance.TaxRate;
        var desired = rate;
        if (avg < AdaptiveTaxLowHappiness) desired = rate - rule.StepPercent;
        else if (avg > AdaptiveTaxHighHappiness && rate < target) desired = Math.Min(target, rate + rule.StepPercent);
        if (desired > target) desired = rate - rule.StepPercent;
        if (desired > rate && least - stepHappiness < _sim.Content.Balance.EmigrationHappinessThreshold) desired = rate;
        desired = Math.Clamp(desired, rule.MinPercent, rule.MaxPercent);
        if (desired == rate) return;
        var key = "adaptiveTax:" + tier.Id;
        if (_ai.Memory.TryGetValue(key, out var last) && Tick - last < SimTime.SecondsToTicks(_sim.Content.Balance.PopulationIntervalSeconds)) return;
        var cmd = new SetTaxRateCommand(tier.Id, desired);
        if (!_sim.Validate(_pid, cmd).Success) return;
        _ai.Memory[key] = Tick;
        Issue(cmd, $"Tax for {tier.Name}: {rate}% -> {desired}% (happiness {avg:F0}).");
    }

    /// <summary>DD-059: per tier, the lowest happiness of the player's residences that can emigrate (completed,
    /// plague-free, in a settlement with a completed Marketplace) and that the population system has evaluated since
    /// they were built or changed tier.</summary>
    private Dictionary<string, int> LeastHappinessByTier()
    {
        var least = new Dictionary<string, int>(StringComparer.Ordinal);
        var supplied = new HashSet<int>();
        foreach (var s in _sim.State.Settlements.Values)
            if (s.OwnerId == _pid && PopulationRules.HasGoodsSupply(_sim, s.Id, _sim.State.Buildings.Values)) supplied.Add(s.Id);
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.IsRuin || b.Construction != ConstructionState.Completed || !supplied.Contains(b.SettlementId)) continue;
            if (b.Residence is not { } r || r.PlagueTicks > 0 || r.NeedSatisfaction.Count == 0) continue;
            if (!least.TryGetValue(r.TierId, out var current) || r.Happiness < current) least[r.TierId] = r.Happiness;
        }
        return least;
    }

    private void ManageCoins()
    {
        if (_player.Treasury < 0)
        {
            var disabled = 0;
            foreach (var b in _sim.State.Buildings.Values)
            {
                if (b.OwnerId != _pid || !b.Enabled || b.Status != ProductionStatus.OutputFull) continue;
                if (Issue(new SetBuildingEnabledCommand(b.Id, false), $"Low coins: paused {Def(b.DefId).Name} {b.Id} (output full).")) disabled++;
                if (disabled >= 2) break;
            }
        }
        else if (_player.Treasury > _diff.ReserveCoins)
        {
            foreach (var b in _sim.State.Buildings.Values)
            {
                if (b.OwnerId != _pid || b.Enabled || b.IsRuin || _ai.Memory.ContainsKey(NeedPauseKey(b.Id))) continue;
                Issue(new SetBuildingEnabledCommand(b.Id, true), $"Coins recovered: resumed {Def(b.DefId).Name} {b.Id}.");
                break;
            }
        }
    }

    /// <summary>Home stock of a residents' good below which a processor turning it into something else pauses.</summary>
    private const int NeedInputLow = 10;
    /// <summary>Home stock of that good at which the paused processor resumes.</summary>
    private const int NeedInputRecovered = 30;
    /// <summary>Home stock of the processor's own output from which it may pause.</summary>
    private const int NeedOutputStocked = 20;

    private static string NeedPauseKey(int buildingId) => "needpause:" + buildingId;

    /// <summary>Keeps home processors from eating a good the residents consume (the tailor turns cloth into clothes):
    /// pauses one while the home stock of that input is short and its own output is stocked, and resumes it once the
    /// input has recovered or the output runs low. Coin pauses (<see cref="ManageCoins"/>) leave these alone.</summary>
    private void ManageNeedInputs(SettlementState home)
    {
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.SettlementId != home.Id || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            if (Def(b.DefId).Recipe is not { Inputs.Count: > 0, Outputs.Count: > 0 } recipe) continue;
            string? input = null;
            foreach (var g in recipe.Inputs)
                if (IsResidentGood(g.Resource)) { input = g.Resource; break; }
            if (input is null) continue;
            var key = NeedPauseKey(b.Id);
            var output = recipe.Outputs[0].Resource;
            if (!_ai.Memory.ContainsKey(key))
            {
                if (b.Enabled && home.GetAmount(input) < NeedInputLow && home.GetAmount(output) >= NeedOutputStocked
                    && Issue(new SetBuildingEnabledCommand(b.Id, false), $"Short of {input}: paused {Def(b.DefId).Name} {b.Id}."))
                    _ai.Memory[key] = Tick;
            }
            else if (home.GetAmount(input) >= NeedInputRecovered || home.GetAmount(output) < NeedOutputStocked / 2)
            {
                _ai.Memory.Remove(key);
                if (!b.Enabled) Issue(new SetBuildingEnabledCommand(b.Id, true), $"{input} recovered: resumed {Def(b.DefId).Name} {b.Id}.");
            }
        }
    }

    /// <summary>Home stock of a residents' good below which the main ship may buy it at the trader.</summary>
    private const int NeedBuyLow = 20;
    /// <summary>Home stock the main ship tops a short residents' good up to.</summary>
    private const int NeedBuyTarget = 50;
    /// <summary>Coins above the reserve the player must hold before buying residents' goods.</summary>
    private const int NeedBuyCoins = 2500;
    private static readonly int NeedBuyPersistTicks = SimTime.SecondsToTicks(120);

    private static string NeedLowKey(string good) => "needlow:" + good;

    /// <summary>Residents' goods are only bought once a production settlement stands (the start capital goes into
    /// building up) and the treasury holds <see cref="NeedBuyCoins"/> above the reserve.</summary>
    private bool CanBuyNeeds() => HasProductionSettlement() && _player.Treasury >= Reserve + NeedBuyCoins;

    /// <summary>Share of the trader's restock rate of a residents' good the upgrade gates count as supply while
    /// <see cref="CanBuyNeeds"/> holds (the main ship tops the good up there).</summary>
    private const double TraderSupplyShare = 1.0;

    /// <summary>Goods per minute the main ship can count on buying at the trader (0 unless <see cref="CanBuyNeeds"/>).</summary>
    private double TraderSupply(string good)
    {
        if (!CanBuyNeeds() || TraderId() is var tid && tid == 0) return 0;
        return MaritimeRules.TraderGood(_sim, _sim.State.Traders[tid], good) is { } def ? def.RestockPerMinute * TraderSupplyShare : 0;
    }

    /// <summary>Residents' goods (needs of every tier the player's houses hold, and of the tier they upgrade to) whose home
    /// stock has stayed below <see cref="NeedBuyLow"/> for <see cref="NeedBuyPersistTicks"/> and that the trader sells.
    /// Tracks the first tick a good ran low in AI memory.</summary>
    private List<string> ShortNeedGoods(SettlementState home)
    {
        var content = _sim.Content;
        var tiers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.Residence is not { } r || content.FindTier(r.TierId) is not { } tier) continue;
            tiers.Add(tier.Id);
            if (tier.UpgradeToTierId is { } next && !(TierCapped && content.FindTier(next) is { } n && AboveTierLimit(n))) tiers.Add(next);
        }
        var goods = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in tiers)
        {
            if (content.FindTier(id) is not { } tier) continue;
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good)
                    foreach (var g in need.IsEitherOr ? need.Targets : [need.Target]) goods.Add(g);
        }
        var trader = TraderId() is var tid && tid != 0 ? _sim.State.Traders[tid] : null;
        var shorts = new List<string>();
        foreach (var g in goods)
        {
            if (g == AiContentIds.Food) continue;
            var key = NeedLowKey(g);
            if (home.GetAmount(g) >= NeedBuyLow) { _ai.Memory.Remove(key); continue; }
            if (!_ai.Memory.TryGetValue(key, out var since)) { _ai.Memory[key] = Tick; continue; }
            if (Tick - since >= NeedBuyPersistTicks && trader is not null && MaritimeRules.TraderGood(_sim, trader, g) is not null
                && trader.Stock.GetOrDefault(g) >= 3)
                shorts.Add(g);
        }
        return shorts;
    }

    private bool IsResidentGood(string resource)
    {
        foreach (var tier in _sim.Content.Tiers)
        foreach (var need in tier.Needs)
            if (need.Kind == NeedKind.Good && need.Target == resource && need.ConsumptionPerResidentPerMinute > 0) return true;
        return false;
    }

    // ---------------------------------------------------------------- upgrades / shipyard / routes

    internal void ManageUpgrades(SettlementState home) => ManageUpgrades(home, CensusOf(home), null);

    internal void ManageTaxes(SettlementState home) => ManageTaxes(CensusOf(home));

    private void ManageUpgrades(SettlementState home, Census c, Census? city)
    {
        // DD-054: the second city's houses share the gates (and the production) with the home town.
        var houses = city is null ? c.Buildings : c.Buildings.Concat(city.Buildings).ToList();
        if (TierCapped) HoldAtTierLimit();
        var n = FirstStepUpgrades(c, houses);
        GateUpgrades(home, c, city, houses, n);
        if (TierCapped || _ai.Memory.ContainsKey(TierLockUsedKey)) ManageTierLimitLock();
    }

    private const string TierLockUsedKey = "tierLockUsed";

    /// <summary>DD-133: switches off auto-upgrade on every own house whose next tier lies above the tier limit. The
    /// switch survives an upgrade, so houses that just reached the limit would otherwise keep rising.</summary>
    private void HoldAtTierLimit()
    {
        var content = _sim.Content;
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.IsRuin || b.Residence is not { AutoUpgrade: true } r) continue;
            if (content.FindTier(r.TierId)?.UpgradeToTierId is { } id && content.FindTier(id) is { } next && AboveTierLimit(next))
                Issue(new SetAutoUpgradeCommand(b.Id, false));
        }
    }

    private static string TierLockKey(int settlementId) => "tierLock:" + settlementId;

    /// <summary>DD-133: while the difficulty caps the tier, locks a settlement's building material once houses there
    /// could rise above the limit. Unlocks while houses below the limit wait to upgrade, unless a house could still
    /// pass the limit before the next decision.</summary>
    private void ManageTierLimitLock()
    {
        var content = _sim.Content;
        foreach (var s in _sim.State.Settlements.Values)
        {
            if (s.OwnerId != _pid) continue;
            var key = TierLockKey(s.Id);
            var ours = _ai.Memory.ContainsKey(key);
            if (!TierCapped)
            {
                if (!ours) continue;
                _ai.Memory.Remove(key);
                if (s.BuildingMaterialLocked) Issue(new SetBuildingMaterialLockCommand(s.Id, false), $"Unlocked building material in {s.Name}.");
                continue;
            }
            bool atLimit = false, waiting = false, risk = false;
            var slow = _diff.DecisionIntervalSeconds >= content.Balance.PopulationIntervalSeconds;
            foreach (var b in _sim.State.Buildings.Values)
            {
                if (b.SettlementId != s.Id || b.IsRuin || b.Construction != ConstructionState.Completed || b.Residence is not { } r) continue;
                if (content.FindTier(r.TierId)?.UpgradeToTierId is not { } id || content.FindTier(id) is not { } next) continue;
                if (AboveTierLimit(next))
                {
                    atLimit = true;
                    if (r.AutoUpgrade) risk = true;
                }
                else if (r.AutoUpgrade)
                {
                    waiting = true;
                    if (slow && next.Order == TierLimit) risk = true;
                }
            }
            var locked = atLimit && (risk || !waiting);
            if (locked == s.BuildingMaterialLocked || !locked && !ours) continue;
            if (!Issue(new SetBuildingMaterialLockCommand(s.Id, locked))) continue;
            LogThrottled(key + locked, locked
                ? $"Locked building material in {s.Name} to stay at the tier limit."
                : $"Unlocked building material in {s.Name} for further upgrades.", 300);
            if (locked)
            {
                _ai.Memory[key] = Tick;
                _ai.Memory[TierLockUsedKey] = 1;
            }
            else _ai.Memory.Remove(key);
        }
        if (!TierCapped) _ai.Memory.Remove(TierLockUsedKey);
    }

    /// <summary>Auto-upgrade into the first cloth tier (pioneers → settlers). Later steps go through
    /// <see cref="GateUpgrades"/>. Returns the commands issued.</summary>
    private int FirstStepUpgrades(Census c, List<BuildingState> houses)
    {
        if (SavingForWealth)
        {
            var held = 0;
            foreach (var b in houses)
            {
                if (held >= MaxUpgradeTogglesPerDecision) break;
                if (b.Residence is not { AutoUpgrade: true } r || _sim.Content.FindTier(r.TierId) is not { UpgradeToTierId: { } id } tier
                    || _sim.Content.FindTier(id) is not { } next || !IsFirstStep(tier, next)) continue;
                if (TryIssue(new SetAutoUpgradeCommand(b.Id, false))) held++;
            }
            return held;
        }
        var weaver = c.FirstOf(AiContentIds.Weaver);
        if (weaver is null || weaver.Construction != ConstructionState.Completed) return 0;
        // Stock the new tier's essential good before committing the first households.
        if (_sim.State.Settlements[weaver.SettlementId].GetAmount(AiContentIds.Cloth) < 3) return 0;
        // DD-045: a settler house holds only 6 residents, so the step into the first cloth-consuming tier is capped by
        // the completed weavers' cloth (otherwise many houses upgrade, starve of cloth and shrink) and keeps the coin
        // reserve (each upgrade costs coins like a whole house used to). WP-3: the cloth counts the sheep farms' real
        // pasture efficiency.
        var clothHouses = 0;
        foreach (var b in houses)
            if (b.Residence is { } r && (r.AutoUpgrade || ClothPerHouse(r.TierId) > 0)) clothHouses++;
        var supply = ClothSupply(includeConstruction: false);
        var n = 0;
        string? logged = null;
        foreach (var b in houses)
        {
            if (b.Residence is null || b.Residence.AutoUpgrade || b.Construction != ConstructionState.Completed) continue;
            var tier = _sim.Content.FindTier(b.Residence.TierId);
            if (tier?.UpgradeToTierId is not { } targetId) continue;
            if (TierCapped && _sim.Content.FindTier(targetId) is { } target && AboveTierLimit(target)) continue;
            var nextCloth = ClothPerHouse(targetId);
            if (ClothPerHouse(tier.Id) > 0 || nextCloth <= 0) continue;
            if ((clothHouses + 1) * nextCloth > supply) continue;
            if (_player.Treasury - (tier.Upgrade?.Cost.Coins ?? 0) < _diff.ReserveCoins) continue;
            clothHouses++;
            if (!Issue(new SetAutoUpgradeCommand(b.Id, true))) continue;
            n++;
            if (logged != targetId)
            {
                logged = targetId;
                Log($"Enabled auto-upgrade to {_sim.Content.FindTier(targetId)?.Name ?? targetId}.");
            }
            if (n >= MaxUpgradeTogglesPerDecision) break;
        }
        return n;
    }

    /// <summary>Share of the recipe rate the AI plans with (carrier walks, short wool gaps).</summary>
    public const double WeaverPlanningEfficiency = 0.9;
    /// <summary>Weavers (each with <see cref="SheepFarmsPerWeaver"/> farms) the AI builds at most per settlement.</summary>
    public const int MaxWeavers = 7;
    public const int SheepFarmsPerWeaver = 2;
    /// <summary>Marketplaces per settlement (each further one expands the territory on a wider ring).</summary>
    public const int MaxMarketplaces = 4;
    /// <summary>Residences of the home settlement. DD-045: 24 full settler houses already hold the 140-settler
    /// skirmish target; more houses only cover the land the shipyard and the cloth chain need.</summary>
    public const int MaxHomeResidences = 30;
    /// <summary>Weavers the AI may build while the shipyard waits for its site and coins.</summary>
    public const int EarlyWeavers = 4;
    /// <summary>A tools bottleneck within this many seconds limits the cloth plan to committed houses.</summary>
    public const double ToolsShortMemorySeconds = 120;

    /// <summary>Cloth per minute one weaver with <see cref="SheepFarmsPerWeaver"/> sheep farms supplies in the AI's
    /// planning: the weaver's recipe rate, capped by the farms' wool, times <see cref="WeaverPlanningEfficiency"/>.
    /// Derived from content (DD-048: 1 cloth / 31 s from 2 wool, a farm 1 wool / 31 s → 1.94/min, planned 1.74/min);
    /// the old fixed 1.7 over-planned, so too many houses upgraded and the settlers oscillated on short cloth.</summary>
    public static double ClothPerWeaverFor(ContentDatabase content) => ClothSupplyFor(content, 1, SheepFarmsPerWeaver);

    /// <summary>Cloth per minute <paramref name="weavers"/> weavers and <paramref name="farms"/> (full-pasture) sheep
    /// farms supply in the AI's planning: the weavers' recipe rate, capped by the farms' wool, times
    /// <see cref="WeaverPlanningEfficiency"/>.</summary>
    public static double ClothSupplyFor(ContentDatabase content, int weavers, double farms)
    {
        static double PerMinute(BuildingDefinition? def, string resource, bool input)
        {
            if (def?.Recipe is not { CycleSeconds: > 0 } r) return 0;
            var list = input ? r.Inputs : r.Outputs;
            return list.Where(g => g.Resource == resource).Sum(g => g.Amount) * 60.0 / r.CycleSeconds;
        }
        var weaver = content.FindBuilding(AiContentIds.Weaver);
        var farm = content.FindBuilding(AiContentIds.SheepFarm);
        var cloth = weavers * PerMinute(weaver, AiContentIds.Cloth, input: false);
        var woolIn = weavers * PerMinute(weaver, AiContentIds.Wool, input: true);
        var woolOut = farms * PerMinute(farm, AiContentIds.Wool, input: false);
        if (woolIn > 0 && woolOut < woolIn) cloth *= woolOut / woolIn;
        return cloth * WeaverPlanningEfficiency;
    }

    private double ClothPerWeaver => _clothPerWeaver ??= ClothPerWeaverFor(_sim.Content);
    private double? _clothPerWeaver;

    /// <summary>Cloth per minute a full house of the tier consumes (0 if the tier has no cloth need).</summary>
    private double ClothPerHouse(string tierId)
    {
        if (_sim.Content.FindTier(tierId) is not { } tier) return 0;
        foreach (var need in tier.Needs)
            if (need.Kind == NeedKind.Good && need.Target == AiContentIds.Cloth) return need.ConsumptionPerResidentPerMinute * tier.MaxResidentsPerResidence;
        return 0;
    }

    /// <summary>DD-034: once the colony trade route runs, upgrades the home Trading Post when storage runs full and the
    /// next tier is unlocked and affordable while keeping the coin reserve and enough wood, tools and colony bricks for further building. The colony keeps tier I
    /// (its stock stays small; upgrading it early starved the colony of coins and bricks).</summary>
    private void ManageTradingPosts(SettlementState home)
    {
        if (TradingPostRules.NextTier(_sim.Content, home) is not { } next) return;
        // Expansion first: coins and bricks go to the second ship and colony before more storage.
        if (AiRouteIds().Count == 0 || !StoragePressure(home)) return;
        var cost = next.UpgradeCost ?? CostDefinition.Free;
        if (_player.Treasury - cost.Coins < Reserve) return;
        foreach (var g in cost.Goods)
        {
            var keep = g.Resource == AiContentIds.Bricks ? ColonyBricks() : TradingPostKeepStock;
            if (ConstructionRules.Available(home, g.Resource) - g.Amount < keep) return;
        }
        if (!TradingPostRules.CheckUpgrade(_sim, _pid, home).Success) return;
        Issue(new UpgradeTradingPostCommand(home.TradingPostBuildingId), $"Upgraded the Trading Post on {home.Name} to {next.Name}.");
    }

    /// <summary>Seconds between two reviews of the home trade menu (DD-061).</summary>
    public const int TradeOfferIntervalSeconds = 180;

    /// <summary>DD-061: publishes a simple trade menu at the home Trading Post every
    /// <see cref="TradeOfferIntervalSeconds"/>. Sell offers for goods stocked above 80 % of the capacity that keep
    /// 60 % at home, then Buy offers (up to <see cref="NeedBuyTarget"/>, at most half the slots) for residents' goods
    /// that have been short for a while (the low marks <see cref="ShortNeedGoods"/> keeps, read only). Prices are the
    /// trader defaults. Only changes are issued.</summary>
    private void ManageTradeOffers(SettlementState home)
    {
        const string key = "tradeOffersAt";
        var noShips = OwnShipCount() == 0;
        if (noShips) _ai.Memory.Remove(key); // review right after the fleet is back
        else if (_ai.Memory.TryGetValue(key, out var due) && Tick < due) return;
        else _ai.Memory[key] = Tick + SimTime.SecondsToTicks(TradeOfferIntervalSeconds);
        var content = _sim.Content;
        var slots = TradeOfferRules.Slots(content, home);
        var wanted = new List<(string Resource, TradeOfferMode Mode, int Limit)>();
        // DD-067: without ships the roaming Free Trader delivers what a new shipyard and ship need.
        if (noShips)
            foreach (var (resource, need) in ShipRebuildGoods())
            {
                if (wanted.Count >= slots) break;
                if (!TradeOfferRules.TryPriceRange(content, resource, out _, out _)) continue;
                if (ConstructionRules.Available(home, resource) >= need) continue;
                wanted.Add((resource, TradeOfferMode.Buy, Math.Min(need + ShipRebuildMargin, home.Capacity)));
            }
        // DD-066: the roaming Free Trader serves default prices, so building materials stay off the menu and
        // residents' goods are only bought while the AI could also afford them by ship.
        foreach (var good in content.Goods)
        {
            if (wanted.Count >= slots) break;
            if (BuildingMaterials().Contains(good.Id)) continue;
            if (TradeOfferRules.TryPriceRange(content, good.Id, out _, out _) && home.GetAmount(good.Id) * 5 > home.Capacity * 4)
                wanted.Add((good.Id, TradeOfferMode.Sell, home.Capacity * 3 / 5));
        }
        var buySlots = CanBuyNeeds() ? Math.Min(slots / 2, slots - wanted.Count) : 0;
        foreach (var good in content.Goods)
        {
            if (buySlots == 0) break;
            if (!TradeOfferRules.TryPriceRange(content, good.Id, out _, out _) || wanted.Any(w => w.Resource == good.Id)) continue;
            if (!_ai.Memory.TryGetValue(NeedLowKey(good.Id), out var since) || Tick - since < NeedBuyPersistTicks) continue;
            wanted.Add((good.Id, TradeOfferMode.Buy, Math.Min(NeedBuyTarget, home.Capacity)));
            buySlots--;
        }

        var changed = false;
        foreach (var offer in home.TradeOffers.ToList())
            if (!wanted.Any(w => w.Resource == offer.Resource))
                changed |= Issue(new ClearTradeOfferCommand(home.Id, offer.Resource));
        foreach (var (resource, mode, limit) in wanted)
        {
            var price = TradeOfferRules.DefaultPrice(content, resource, mode);
            if (TradeOfferRules.Find(home, resource) is { } o && o.Mode == mode && o.LimitStock == limit && o.Price == price) continue;
            changed |= Issue(new SetTradeOfferCommand(home.Id, resource, mode, limit, price));
        }
        if (changed)
            Log(home.TradeOffers.Count == 0 ? "Cleared the trade menu." : "Trade menu: " + string.Join(", ",
                home.TradeOffers.Select(o => $"{(o.Mode == TradeOfferMode.Sell ? "sell" : "buy")} {o.Resource} at {o.Price}")) + ".");
    }

    /// <summary>DD-056: a depleted mine is upgraded (large mine first, deep mine once the mountain is exhausted) when
    /// unlocked and affordable above the coin reserve. When the upgrade is not unlocked yet and another mountain of
    /// the island still holds ore, the mine is demolished so the tool chain builds a new one there. Otherwise the
    /// tool maker runs dry and the main ship buys tools (<see cref="OwnToolsProducing"/>). One action per decision.</summary>
    private void ManageMines()
    {
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.Status != ProductionStatus.Depleted || b.IsRuin) continue;
            var def = Def(b.DefId);
            if (def.Mining is not { } mining || MineRules.MountainAt(_sim, b.Origin) is not { } here) continue;
            if (MineRules.UpgradeTarget(_sim, b) is { } next && ConstructionRules.IsUnlocked(_sim, _pid, next) && UpgradeHelps(here, next))
            {
                if (_player.Treasury - next.BuildCost.Coins < Reserve) return;
                var cmd = new UpgradeMineCommand(b.Id);
                var check = _sim.Validate(_pid, cmd);
                if (check.Success) Issue(cmd, $"Upgraded the depleted {def.Name} {b.Id} to {next.Name}.");
                else if (check.Reason == CommandRejectReason.InsufficientResources && check.Detail is { } good) _ai.Memory["short:" + good] = Tick;
                return;
            }
            var elsewhere = false;
            foreach (var m in MountainIndex.For(_sim.Map).All)
                if (m.Key != here.Key && m.IslandId == here.IslandId && m.Kind == mining.Deposit && MineRules.Remaining(_sim, m) > 0)
                    elsewhere = true;
            if (!elsewhere) continue;
            Issue(new DemolishBuildingCommand(b.Id), $"Demolished the depleted {def.Name} {b.Id}. Mining another mountain.");
            return;
        }
    }

    /// <summary>A large mine only helps while the mountain's one-time bonus is unused or the deep mine after it is
    /// unlocked; the deep mine always does (it is only offered on an exhausted mountain).</summary>
    private bool UpgradeHelps(Mountain mountain, BuildingDefinition next)
    {
        if (next.Mining is not { ReserveBonus: > 0 }) return true;
        if (!_sim.State.MineReserves.TryGetValue(mountain.Key, out var r) || !r.Expanded) return true;
        return next.UpgradesTo is { } deep && _sim.Content.FindBuilding(deep) is { } d && ConstructionRules.IsUnlocked(_sim, _pid, d);
    }

    /// <summary>True when some good fills at least 90 % of the settlement's capacity (more storage would help).</summary>
    private bool StoragePressure(SettlementState s)
    {
        foreach (var good in _sim.Content.Goods)
            if (s.GetAmount(good.Id) * 10 >= s.Capacity * 9) return true;
        return false;
    }

    /// <summary>Wood and tools the AI keeps after a Trading Post upgrade (it buys more below 12).</summary>
    private const int TradingPostKeepStock = 12;

    private HashSet<string>? _buildingMaterials;

    /// <summary>Goods used in any building or ship build cost (the AI keeps them for construction).</summary>
    private HashSet<string> BuildingMaterials()
    {
        if (_buildingMaterials is not null) return _buildingMaterials;
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in _sim.Content.Buildings)
            if (b.FactionOnly is null)
                foreach (var g in b.BuildCost.Goods) set.Add(g.Resource);
        foreach (var s in _sim.Content.Ships)
            if (s.FactionOnly is null)
                foreach (var g in s.BuildCost.Goods) set.Add(g.Resource);
        return _buildingMaterials = set;
    }

    /// <summary>Extra units above the rebuild need the AI asks the Free Trader for.</summary>
    private const int ShipRebuildMargin = 10;

    /// <summary>DD-067: goods for one new AI ship plus the shipyard when it is missing, summed per good (ordered by id).</summary>
    private List<(string Resource, int Amount)> ShipRebuildGoods()
    {
        var need = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in _sim.Content.GetShip(AiContentIds.Ship).BuildCost.Goods)
            need[g.Resource] = need.GetValueOrDefault(g.Resource) + g.Amount;
        if (!_sim.State.Buildings.Values.Any(b => b.OwnerId == _pid && b.DefId == AiContentIds.Shipyard && !b.IsRuin))
            foreach (var g in Def(AiContentIds.Shipyard).BuildCost.Goods)
                need[g.Resource] = need.GetValueOrDefault(g.Resource) + g.Amount;
        return need.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    /// <summary>DD-067: how long after a damaged or lost ship the AI keeps arming its ships.</summary>
    public const int AttackMemorySeconds = 600;
    /// <summary>Coins above the reserve the AI keeps when it buys cannons.</summary>
    private const int CannonBuyCoins = 500;
    private const string AttackedKey = "attackedAt";
    private const string ShipCountKey = "shipCount";

    /// <summary>DD-067: remembers being attacked when an own ship is damaged or the fleet shrank since the last decision.</summary>
    private void TrackShipLosses()
    {
        var count = 0;
        var damaged = false;
        foreach (var s in _sim.State.Ships.Values)
        {
            if (s.OwnerId != _pid) continue;
            count++;
            if (s.Health < _sim.Content.GetShip(s.DefId).MaxHealth) damaged = true;
        }
        if (damaged || (_ai.Memory.TryGetValue(ShipCountKey, out var before) && count < before))
            _ai.Memory[AttackedKey] = Tick;
        _ai.Memory[ShipCountKey] = count;
    }

    private bool RecentlyAttacked() =>
        _ai.Memory.TryGetValue(AttackedKey, out var at) && Tick - at < SimTime.SecondsToTicks(AttackMemorySeconds);

    /// <summary>DD-067: mounts cannons from cargo (loading them from the home island when docked there) so the
    /// automatic broadside fire defends the ship.</summary>
    private void ArmShips(SettlementState home)
    {
        var reserved = WarshipCannonNeed();
        foreach (var ship in _sim.State.Ships.Values.ToList())
        {
            if (ship.OwnerId != _pid) continue;
            if (reserved > 0 && ship.DefId == WarshipId) continue;
            // DD-069: a ship on its way to pay tribute must arrive unarmed.
            if (_ai.ShipTask == TaskTribute && _ai.ShipTaskShipId == ship.Id) continue;
            var def = _sim.Content.GetShip(ship.DefId);
            var room = def.MaxCannons - ship.MountedCannons;
            if (room <= 0) continue;
            var cargo = ship.CargoAmount(NavalCombatSystem.CannonResourceId);
            if (reserved > 0 && !RecentlyAttacked()) continue;
            if (cargo < room && ship.DockedAtId == home.Id)
            {
                var load = Math.Min(room - cargo, Math.Min(ConstructionRules.Available(home, NavalCombatSystem.CannonResourceId) - reserved,
                    MaritimeRules.FreeCargoSpace(ship, def, NavalCombatSystem.CannonResourceId)));
                if (load > 0 && Issue(new LoadCargoCommand(ship.Id, NavalCombatSystem.CannonResourceId, load))) cargo += load;
            }
            var mount = Math.Min(room, cargo);
            if (mount > 0) Issue(new MountCannonsCommand(ship.Id, mount), $"Mounted {mount} cannons on ship {ship.Id}.");
        }
    }

    private void ManageShipyard(SettlementState home, Census c)
    {
        // DD-133: extra trade ships follow once the first colony stands, so they do not delay it.
        var desiredShips = Math.Max(2, ProductionSettlements(includeHome: true).Count) + (City() is null ? 0 : 1) + (_diff.ExtraTradeShips > 0 && HasProductionSettlement() ? _diff.ExtraTradeShips : 0);
        if (SavingForWealth) desiredShips = EssentialShips();
        if (OwnShipCount() >= desiredShips) return;
        // DD-060: a full fleet waits for a harbour office instead of ordering more ships.
        if (FleetRules.FleetCount(_sim, _pid) >= FleetRules.FleetLimit(_sim, _pid))
        {
            ManageHarbourOffice(home, c);
            return;
        }
        var yard = c.FirstOf(AiContentIds.Shipyard);
        if (yard is null)
        {
            var def = Def(AiContentIds.Shipyard);
            if (!Unlocked(home, def) || SiteCoolingDown(home, def.Id) || c.UnderConstruction >= _diff.MaxParallelConstructions) return;
            // Build the yard as soon as it is affordable (before the island fills up); the ship order waits for coins.
            if (_player.Treasury < def.BuildCost.Coins + _diff.ReserveCoins / 2) return;
            TryBuild(home, new SiteRequest(def.Id));
            return;
        }
        if (yard.Construction != ConstructionState.Completed || yard.Shipyard is not { Queue.Count: 0 }) return;
        var cmd = new BuildShipCommand(yard.Id, AiContentIds.Ship);
        var check = _sim.Validate(_pid, cmd);
        if (check.Success && _player.Treasury - _sim.Content.GetShip(AiContentIds.Ship).BuildCost.Coins >= _diff.ReserveCoins / 2)
        {
            Issue(cmd, "Ordered a second ship.");
            return;
        }
        if (check.Reason == CommandRejectReason.InsufficientResources)
            foreach (var g in _sim.Content.GetShip(AiContentIds.Ship).BuildCost.Goods)
                if (ConstructionRules.Available(home, g.Resource) < g.Amount) _ai.Memory["short:" + g.Resource] = Tick;
        LogThrottled("shipwait", $"Waiting for ship materials/coins ({check}).", 120);
    }

    /// <summary>DD-060: one harbour office at a time near the home Trading Post once the fleet limit blocks a wanted
    /// ship and the office is affordable on top of half the reserve.</summary>
    private void ManageHarbourOffice(SettlementState home, Census c)
    {
        if (_sim.Content.FindBuilding(AiContentIds.HarbourOffice) is not { } def) return;
        if (FleetRules.FleetLimit(_sim, _pid) >= _sim.Content.Balance.FleetLimitMax) return;
        if (c.Buildings.Any(b => b.DefId == def.Id && b.Construction != ConstructionState.Completed)) return;
        if (!Unlocked(home, def) || SiteCoolingDown(home, def.Id) || c.UnderConstruction >= _diff.MaxParallelConstructions) return;
        if (_player.Treasury < def.BuildCost.Coins + _diff.ReserveCoins / 2) return;
        if (TryBuild(home, new SiteRequest(def.Id))) c.Add(def.Id);
    }

    /// <summary>Creates a home/colony trade route once an unassigned ship is free; its cargo comes from
    /// <see cref="RouteStops"/>, and a colony good the route does not carry yet is added (<see cref="MergedRouteStops"/>).</summary>
    private void ManageTradeRoute(SettlementState home, SettlementState colony)
    {
        var existing = AiRouteIds().Select(id => _sim.State.TradeRoutes.GetValueOrDefault(id))
            .FirstOrDefault(r => r is not null && r.OwnerId == _pid
                && r.Stops.Any(st => st.Kind == RouteStopKind.Settlement && st.TargetId == home.Id)
                && r.Stops.Any(st => st.Kind == RouteStopKind.Settlement && st.TargetId == colony.Id));
        if (existing is not null)
        {
            // DD-067: a route whose ship was lost gets the next free non-main ship.
            if (!_sim.State.Ships.Values.Any(s => s.OwnerId == _pid && s.TradeRouteId == existing.Id))
            {
                var mainShip = MainShip();
                var spare = _sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == _pid && s != mainShip && s.TradeRouteId == 0 && IsTradeShip(s));
                if (spare is not null)
                    Issue(new AssignShipToRouteCommand(existing.Id, spare.Id), $"Assigned ship {spare.Id} to trade route {existing.Name}.");
            }
            // DD-054: the AI's own routes follow the colony's needs; other routes (player, scenario) keep their cargo.
            if (_ai.Memory.ContainsKey("ownRoute:" + existing.Id))
            {
                var key = "routeUpd:" + existing.Id;
                if (_ai.Memory.TryGetValue(key, out var last) && Tick - last < SimTime.SecondsToTicks(RouteUpdateSeconds)) return;
                var stops = RouteStops(home, colony);
                if (SameStops(existing, stops)) return;
                var cmd = new UpdateTradeRouteCommand(existing.Id, null, stops);
                if (!_sim.Validate(_pid, cmd).Success) return;
                _ai.Memory[key] = Tick;
                Issue(cmd);
                return;
            }
            if (MergedRouteStops(existing, home, colony) is not { } merged) return;
            var update = new UpdateTradeRouteCommand(existing.Id, null, merged);
            if (!_sim.Validate(_pid, update).Success) return;
            Issue(update, $"Updated trade route {existing.Name}: colony goods {string.Join(", ", ColonyGoods(colony))}.");
            return;
        }
        var main = MainShip();
        ShipState? routeShip = null;
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s != main && s.TradeRouteId == 0 && IsTradeShip(s)) { routeShip = s; break; }
        if (routeShip is null) return;
        var create = new CreateTradeRouteCommand($"{home.Name} to {colony.Name}", RouteStops(home, colony));
        if (!_sim.Validate(_pid, create).Success) return;
        if (!Issue(create)) return;
        var routeId = _sim.State.TradeRoutes.Values.Where(r => r.OwnerId == _pid).Max(r => r.Id);
        AddAiRoute(routeId);
        _ai.Memory["ownRoute:" + routeId] = 1;
        _ai.Memory["routeUpd:" + routeId] = Tick;
        Issue(new AssignShipToRouteCommand(routeId, routeShip.Id), $"Created trade route {home.Name} <-> {colony.Name} with ship {routeShip.Id}.");
    }

    // ---------------------------------------------------------------- main ship errands

    private void ManageMainShip(SettlementState home, Census c)
    {
        var ship = MainShip();
        if (ship is null) return;
        if (_ai.ShipTask.Length > 0)
        {
            if (_ai.ShipTaskShipId != ship.Id || ShipTaskTimedOut(ship))
            {
                Log($"Ship errand '{_ai.ShipTask}' abandoned.");
                _ai.ShipTask = "";
                return;
            }
            if (_ai.ShipTask == TaskBuy) ContinueBuy(home, ship);
            else if (IsPirateTask(_ai.ShipTask)) ContinuePirateTask(ship);
            else if (_ai.ShipTask == TaskNatives) ContinueNativeBarter(home, ship);
            else ContinueColony(home, ship, city: _ai.ShipTask == TaskCity);
            return;
        }

        var tools = ConstructionRules.Available(home, AiContentIds.Tools);
        var wood = ConstructionRules.Available(home, AiContentIds.Wood);
        var recentShort = (string r) => _ai.Memory.TryGetValue("short:" + r, out var t) && Tick - t < SimTime.SecondsToTicks(90);
        // WP-2: once the own tool makers produce, the ship only buys tools when the stock runs really low.
        var needTools = OwnToolsProducing(c)
            ? tools < ToolBuyThresholdWithSmith || (recentShort(AiContentIds.Tools) && tools < 2 * ToolBuyThresholdWithSmith)
            : tools < 12 || (tools < 18 && ProductionNeedsExpansion() && c.TotalResidents >= _diff.SecondSettlementMinResidents)
                || (recentShort(AiContentIds.Tools) && tools < 30);
        var needWood = wood < 12 || (recentShort(AiContentIds.Wood) && wood < 25 && c.Count(AiContentIds.Forester) < 2)
            || ColonyWoodShort(home, c);
        var bricks = ConstructionRules.Available(home, AiContentIds.Bricks);
        var needBricks = (c.Count(AiContentIds.Stonemason) == 0 && c.TotalResidents >= _diff.SecondSettlementMinResidents
            && bricks < ColonyBricks()) || (recentShort(AiContentIds.Bricks) && bricks < 20);
        if (SavingForWealth)
        {
            // Only materials an essential building is missing.
            needTools = recentShort(AiContentIds.Tools) && tools < 30;
            needWood = recentShort(AiContentIds.Wood) && wood < 25;
            needBricks = recentShort(AiContentIds.Bricks) && bricks < 20;
        }
        var needGoods = TraderId() != 0 ? ShortNeedGoods(home) : [];
        var buyNeeds = needGoods.Count > 0 && CanBuyNeeds();
        var needCannons = RecentlyAttacked() && ship.MountedCannons < _sim.Content.GetShip(ship.DefId).MaxCannons
            && _player.Treasury >= _diff.ReserveCoins + CannonBuyCoins + 200;
        var needSwords = SwordsToBuy(home) >= 3 && _player.Treasury >= _diff.ReserveCoins;
        var needMilitary = _player.Treasury >= _diff.ReserveCoins
            && !_ai.Memory.ContainsKey(MilBuyKey) && MilitaryGoodsToBuy(home).Count > 0;
        if (needMilitary && TraderId() != 0) _ai.Memory[MilBuyKey] = Tick;
        if ((needTools || needWood || needBricks || buyNeeds || needCannons || needSwords || needMilitary) && _player.Treasury >= 300 && TraderId() != 0)
        {
            StartTask(TaskBuy, ship, needTools ? $"Tools low ({tools}): sailing to the trader." : needWood ? $"Wood low ({wood}): sailing to the trader."
                : needBricks ? "Buying bricks for expansion." : needCannons ? "Attacked: sailing to the trader for cannons."
                : needSwords ? "Garrison short of swords: sailing to the trader."
                : needMilitary ? "Buying supplies for the army at the trader."
                : $"Residents short of {string.Join(", ", needGoods)}: sailing to the trader.");
            Issue(new MoveShipCommand([ship.Id], 0, 0, TraderId()));
            return;
        }

        if (!SavingForWealth && ProductionNeedsExpansion() && c.TotalResidents >= _diff.SecondSettlementMinResidents
            && _player.Treasury >= _diff.ReserveCoins + 1500 && wood >= ColonyWood && tools >= 18
            && ConstructionRules.Available(home, AiContentIds.Bricks) >= ColonyBricks()
            && !(_ai.Memory.TryGetValue("colonyRetry", out var retry) && Tick < retry))
        {
            StartTask(TaskColony, ship, "Preparing another production settlement.");
            Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
        }
        else if (!SavingForWealth && CityDue(home, c) && _player.Treasury >= _diff.ReserveCoins + 1500 && wood >= ColonyWood && tools >= 18
            && ConstructionRules.Available(home, AiContentIds.Bricks) >= ColonyBricks())
            StartCityFounding(home, ship);
        else if (ShipIdle(ship)) TryStartNativeBarter(home, ship);
    }

    /// <summary>Wood the home needs in stock before the main ship founds a further production settlement.</summary>
    public const int ColonyWood = 50;

    private bool HasProductionSettlement() => ProductionSettlements(includeHome: false).Count > 0;

    /// <summary>A further production settlement is due and everything but the wood is ready: the trader tops it up
    /// (the home's wood otherwise stalls below <see cref="ColonyWood"/> once the first colony stands).</summary>
    private bool ColonyWoodShort(SettlementState home, Census c) =>
        ConstructionRules.Available(home, AiContentIds.Wood) < ColonyWood && HasProductionSettlement()
        && home.TradingPostTier >= 2
        && !SavingForWealth && ProductionNeedsExpansion() && c.TotalResidents >= _diff.SecondSettlementMinResidents
        && _player.Treasury >= _diff.ReserveCoins + 1500
        && ConstructionRules.Available(home, AiContentIds.Tools) >= 18
        && ConstructionRules.Available(home, AiContentIds.Bricks) >= ColonyBricks();

    /// <summary>True if a completed tool maker (a chain head of tools) of the settlement works or waits on full output.</summary>
    private bool OwnToolsProducing(Census c)
    {
        foreach (var b in c.Buildings)
            if (b.Construction == ConstructionState.Completed && b.Status is ProductionStatus.Producing or ProductionStatus.OutputFull
                && Model.ChainHeadsOf(AiContentIds.Tools).Any(d => d.Id == b.DefId)) return true;
        return false;
    }

    private void StartTask(string task, ShipState ship, string log)
    {
        _ai.ShipTask = task;
        _ai.ShipTaskShipId = ship.Id;
        _ai.ShipTaskStage = 0;
        _ai.ShipTaskStartedTick = Tick;
        Log(log);
    }

    private void EndTask(string? log = null)
    {
        _ai.ShipTask = "";
        _ai.ShipTaskStage = 0;
        if (log is not null) Log(log);
    }

    private int ColonyBricks() =>
        2 * Def(AiContentIds.Plantation).BuildCost.Goods.Where(g => g.Resource == AiContentIds.Bricks).Sum(g => g.Amount)
        + Def(AiContentIds.Distillery).BuildCost.Goods.Where(g => g.Resource == AiContentIds.Bricks).Sum(g => g.Amount);

    private void ContinueBuy(SettlementState home, ShipState ship)
    {
        var traderId = TraderId();
        if (_ai.ShipTaskStage == 0)
        {
            if (ship.DockedAtId != traderId)
            {
                if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, traderId));
                return;
            }
            var trader = _sim.State.Traders[traderId];
            var shipDef = _sim.Content.GetShip(ship.DefId);
            var bought = new List<string>();
            var toolTarget = OwnToolsProducing(CensusOf(home)) ? 20 : 40;
            foreach (var (res, target) in new[] { (AiContentIds.Tools, toolTarget), (AiContentIds.Wood, ColonyWoodShort(home, CensusOf(home)) ? ColonyWood + 10 : 40), (AiContentIds.Bricks, ColonyBricks() + 3) })
            {
                var good = MaritimeRules.TraderGood(_sim, trader, res);
                if (good is null) continue;
                if (SavingForWealth && !RecentlyShort(res, 180)) continue;
                var have = ConstructionRules.Available(home, res) + ship.CargoAmount(res);
                var amount = Math.Min(target - have, trader.Stock.GetOrDefault(res));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, res));
                amount = Math.Min(amount, ConstructionRules.FreeCapacity(home, res) - ship.CargoAmount(res));
                amount = Math.Min(amount, Math.Max(0, _player.Treasury - 150) / good.BuyPrice);
                if (amount < 3) continue;
                if (Issue(new BuyGoodsCommand(ship.Id, res, amount))) bought.Add($"{amount} {res}");
            }
            foreach (var res in CanBuyNeeds() ? ShortNeedGoods(home) : [])
            {
                var good = MaritimeRules.TraderGood(_sim, trader, res);
                if (good is null) continue;
                var spare = _player.Treasury - Reserve - NeedBuyCoins / 2;
                var amount = Math.Min(NeedBuyTarget - ConstructionRules.Available(home, res) - ship.CargoAmount(res), trader.Stock.GetOrDefault(res));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, res));
                amount = Math.Min(amount, ConstructionRules.FreeCapacity(home, res) - ship.CargoAmount(res));
                amount = Math.Min(amount, Math.Max(0, spare) / good.BuyPrice);
                if (amount < 3) continue;
                if (Issue(new BuyGoodsCommand(ship.Id, res, amount))) bought.Add($"{amount} {res}");
            }
            if (RecentlyAttacked() && MaritimeRules.TraderGood(_sim, trader, NavalCombatSystem.CannonResourceId) is { } cannon)
            {
                var amount = shipDef.MaxCannons - ship.MountedCannons - ship.CargoAmount(NavalCombatSystem.CannonResourceId);
                amount = Math.Min(amount, trader.Stock.GetOrDefault(NavalCombatSystem.CannonResourceId));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, NavalCombatSystem.CannonResourceId));
                amount = Math.Min(amount, Math.Max(0, _player.Treasury - _diff.ReserveCoins - CannonBuyCoins) / cannon.BuyPrice);
                if (amount > 0 && Issue(new BuyGoodsCommand(ship.Id, NavalCombatSystem.CannonResourceId, amount)))
                {
                    bought.Add($"{amount} cannons");
                    Issue(new MountCannonsCommand(ship.Id, amount));
                }
            }
            if (SwordsToBuy(home) - ship.CargoAmount(SwordsId) is > 0 and var swords
                && MaritimeRules.TraderGood(_sim, trader, SwordsId) is { BuyPrice: > 0 } sword)
            {
                var amount = Math.Min(swords, trader.Stock.GetOrDefault(SwordsId));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, SwordsId));
                amount = Math.Min(amount, ConstructionRules.FreeCapacity(home, SwordsId) - ship.CargoAmount(SwordsId));
                amount = Math.Min(amount, Math.Max(0, _player.Treasury - _diff.ReserveCoins / 2) / sword.BuyPrice);
                if (amount > 0 && Issue(new BuyGoodsCommand(ship.Id, SwordsId, amount))) bought.Add($"{amount} swords");
            }
            foreach (var (res, want) in MilitaryGoodsToBuy(home))
            {
                if (MaritimeRules.TraderGood(_sim, trader, res) is not { BuyPrice: > 0 } good) continue;
                var amount = Math.Min(want - ship.CargoAmount(res), trader.Stock.GetOrDefault(res));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, res));
                amount = Math.Min(amount, ConstructionRules.FreeCapacity(home, res) - ship.CargoAmount(res));
                amount = Math.Min(amount, Math.Max(0, _player.Treasury - _diff.ReserveCoins / 2) / good.BuyPrice);
                if (amount > 0 && Issue(new BuyGoodsCommand(ship.Id, res, amount))) bought.Add($"{amount} {res}");
            }
            if (_diff.Warships > 0 && !RecentlyAttacked()
                && MaritimeRules.TraderGood(_sim, trader, NavalCombatSystem.CannonResourceId) is { BuyPrice: > 0 } warCannon)
            {
                var res = NavalCombatSystem.CannonResourceId;
                var amount = Math.Min(WarshipCannonNeed() - ConstructionRules.Available(home, res) - ship.CargoAmount(res), trader.Stock.GetOrDefault(res));
                amount = Math.Min(amount, MaritimeRules.FreeCargoSpace(ship, shipDef, res));
                amount = Math.Min(amount, ConstructionRules.FreeCapacity(home, res) - ship.CargoAmount(res));
                amount = Math.Min(amount, Math.Max(0, _player.Treasury - Reserve - CannonBuyCoins) / warCannon.BuyPrice);
                if (amount > 0 && Issue(new BuyGoodsCommand(ship.Id, res, amount))) bought.Add($"{amount} cannons");
            }
            Log(bought.Count > 0 ? $"Bought {string.Join(", ", bought)} at the trader." : "Trader had nothing affordable.");
            _ai.ShipTaskStage = 1;
            Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
            return;
        }
        if (ship.DockedAtId != home.Id)
        {
            if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
            return;
        }
        UnloadAll(home, ship);
        EndTask("Unloaded the purchase at home.");
    }

    private void UnloadAll(SettlementState s, ShipState ship)
    {
        foreach (var good in _sim.Content.Goods)
        {
            var amount = Math.Min(ship.CargoAmount(good.Id), ConstructionRules.FreeCapacity(s, good.Id));
            if (amount > 0) Issue(new UnloadCargoCommand(ship.Id, good.Id, amount));
        }
    }

    private void ContinueColony(SettlementState home, ShipState ship, bool city = false)
    {
        var retryKey = city ? "cityRetry" : "colonyRetry";
        switch (_ai.ShipTaskStage)
        {
            case 0:
            {
                if (ship.DockedAtId != home.Id)
                {
                    if (ShipIdle(ship)) Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
                    return;
                }
                var shipDef = _sim.Content.GetShip(ship.DefId);
                foreach (var (res, amount, keep) in new[] { (AiContentIds.Wood, 40, 10), (AiContentIds.Tools, 14, 4), (AiContentIds.Food, 10, 10), (AiContentIds.Bricks, ColonyBricks(), 0) })
                {
                    var n = Math.Min(amount - ship.CargoAmount(res), ConstructionRules.Available(home, res) - keep);
                    n = Math.Min(n, MaritimeRules.FreeCargoSpace(ship, shipDef, res));
                    if (n > 0) Issue(new LoadCargoCommand(ship.Id, res, n));
                }
                var core = _sim.Content.SettlementCoreBuilding;
                if (core.BuildCost.Goods.Any(g => ship.CargoAmount(g.Resource) < g.Amount))
                {
                    _ai.Memory[retryKey] = Tick + SimTime.SecondsToTicks(120);
                    EndTask("Not enough founding goods for a colony.");
                    return;
                }
                if (!TryStartFounding(ship, colony: true, city))
                {
                    _ai.Memory[retryKey] = Tick + SimTime.SecondsToTicks(300);
                    EndTask("No island for another settlement.");
                    return;
                }
                _ai.ShipTaskStage = 1;
                return;
            }
            default:
            {
                if (!ShipIdle(ship)) return;
                // WP-3: an unknown island that might grow more of the missing crops is surveyed before settling for
                // a known one that grows only part of them (each detour explores one island).
                if (!city && (_ai.TargetIslandId is not { } target || !ExplorationRules.IsExplored(_sim, _pid, target)
                    || _sim.Map.GetIsland(target) is not { } targetIsland || EconomicScore(targetIsland) == 0
                    || (RankIslands(ship, colony: true) is [var top, ..] && _sim.Map.Islands[top.Index].Id != target
                        && !ExplorationRules.IsExplored(_sim, _pid, _sim.Map.Islands[top.Index].Id))))
                {
                    if (TryStartFounding(ship, colony: true)) return;
                    _ai.Memory[retryKey] = Tick + SimTime.SecondsToTicks(300);
                    EndTask("No suitable production island found.");
                    return;
                }
                var id = TryFoundAtTarget(ship);
                if (id == 0)
                {
                    _ai.Memory[retryKey] = Tick + SimTime.SecondsToTicks(300);
                    EndTask("Founding failed. Will retry later.");
                    return;
                }
                if (city)
                {
                    _ai.Memory[CityKey] = id;
                    EndTask($"Founded the second city {_sim.State.Settlements[id].Name}.");
                }
                else
                {
                    AddProductionSettlement(id);
                    EndTask();
                }
                return;
            }
        }
    }

    /// <summary>The settlement's building of <paramref name="defId"/> with the highest id (built last), or null.</summary>
    private static BuildingState? Newest(Census c, string defId)
    {
        BuildingState? newest = null;
        foreach (var b in c.Buildings)
            if (b.DefId == defId && (newest is null || b.Id > newest.Id)) newest = b;
        return newest;
    }

    // ---------------------------------------------------------------- census

    /// <summary>Per-turn summary of one settlement (counts include buildings under construction). DD-049: ruins are
    /// not part of <see cref="Buildings"/> or any count; they are listed in <see cref="Ruins"/> (ascending id).</summary>
    private sealed class Census
    {
        private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, BuildingState> _first = new(StringComparer.Ordinal);
        private readonly GameSimulation _sim;
        private readonly Dictionary<string, (int Count, BuildingState? First)> _gaps = new(StringComparer.Ordinal);

        public List<BuildingState> Buildings { get; } = [];
        /// <summary>DD-049: burnt-down buildings of the settlement, ascending id.</summary>
        public List<BuildingState> Ruins { get; } = [];
        public int UnderConstruction { get; private set; }
        public int Residences { get; private set; }
        public int FullResidences { get; private set; }
        public int TotalResidents { get; private set; }
        /// <summary>Goods per minute the houses consume when full, by need key (tiers.json): every good need of the
        /// house's tier, plus the goods its next tier adds (planned ahead for the houses that will upgrade).</summary>
        public Dictionary<string, double> Demand { get; } = new(StringComparer.Ordinal);
        /// <summary>Like <see cref="Demand"/>, but next-tier goods only for houses already set to auto-upgrade.</summary>
        public Dictionary<string, double> CommittedDemand { get; } = new(StringComparer.Ordinal);
        /// <summary>WP-2/WP-3: goods per minute every house consumes when full at the tier the AI aims for: its next
        /// tier up to <see cref="MaxPlannedTierOrder"/> (a settler house plans the food, cloth, alcohol and tobacco of a
        /// full citizen house), else its own tier. Production chains plan with this, so the goods are there before the
        /// houses upgrade and grow.</summary>
        public Dictionary<string, double> PlannedDemand { get; } = new(StringComparer.Ordinal);
        public double FoodDemand => Demand.GetValueOrDefault(AiContentIds.Food);
        public double ClothDemand => Demand.GetValueOrDefault(AiContentIds.Cloth);
        /// <summary>Cloth of the cloth-tier houses and of the houses already set to auto-upgrade into it.</summary>
        public double CommittedClothDemand => CommittedDemand.GetValueOrDefault(AiContentIds.Cloth);
        /// <summary>Completed auto-upgrade houses whose needs are met that wait only for upgrade coins or goods.</summary>
        public int UpgradesWaiting { get; private set; }
        public double FoodPerFisher { get; }
        public bool StorageNearlyFull { get; }
        public Dictionary<string, (int Sum, int Count)> HappinessByTier { get; } = new(StringComparer.Ordinal);

        public Census(GameSimulation sim, SettlementState s, int maxTierOrder)
        {
            _sim = sim;
            var planCap = PlanCap(sim, s.OwnerId, maxTierOrder);
            foreach (var b in sim.State.Buildings.Values)
            {
                if (b.SettlementId != s.Id) continue;
                if (b.IsRuin)
                {
                    Ruins.Add(b);
                    continue;
                }
                Buildings.Add(b);
                if (b.Construction == ConstructionState.UnderConstruction) UnderConstruction++;
                // Residences of every tier (pioneer, settler, citizen) count as one residence kind, upgraded mines
                // (DD-056) as the mine they started as.
                var key = b.Residence is not null ? AiContentIds.PioneerResidence : AiEconomyModel.For(sim.Content).BaseOf(b.DefId);
                _counts[key] = _counts.GetValueOrDefault(key) + 1;
                _first.TryAdd(b.DefId, b);
                if (b.Residence is not { } r) continue;
                Residences++;
                TotalResidents += r.Residents;
                if (b.Construction == ConstructionState.Completed && r.Residents >= r.MaxResidents - 1) FullResidences++;
                if (b.Construction == ConstructionState.Completed && r.AutoUpgrade && r.UpgradeEligible) UpgradesWaiting++;
                var tier = sim.Content.FindTier(r.TierId);
                if (tier is null) continue;
                foreach (var need in tier.Needs)
                {
                    if (need.Kind != NeedKind.Good) continue;
                    var amount = need.ConsumptionPerResidentPerMinute * r.MaxResidents;
                    Demand[need.Target] = Demand.GetValueOrDefault(need.Target) + amount;
                    CommittedDemand[need.Target] = CommittedDemand.GetValueOrDefault(need.Target) + amount;
                }
                // WP-3: chains plan every house at the tier the AI aims for (its next tier up to
                // MaxPlannedTierOrder, e.g. a settler house as a full citizen house), whether or not the upgrade gate
                // has committed it yet, so production runs ahead of the upgrades.
                var aspired = tier.UpgradeToTierId is { } aimId && sim.Content.FindTier(aimId) is { } aim && aim.Order <= planCap ? aim : tier;
                foreach (var need in aspired.Needs)
                    if (need.Kind == NeedKind.Good)
                        PlannedDemand[need.Target] = PlannedDemand.GetValueOrDefault(need.Target)
                            + Math.Max(need.ConsumptionPerResidentPerMinute * aspired.MaxResidentsPerResidence, ConsumptionOf(tier, need.Target) * r.MaxResidents);
                if (tier.UpgradeToTierId is { } nextId && sim.Content.FindTier(nextId) is { } next
                    && (maxTierOrder >= MaxPlannedTierOrder || next.Order <= maxTierOrder))
                    foreach (var need in next.Needs)
                    {
                        if (need.Kind != NeedKind.Good) continue;
                        var future = need.ConsumptionPerResidentPerMinute * next.MaxResidentsPerResidence;
                        if (HasGoodNeed(tier, need.Target)) continue;
                        Demand[need.Target] = Demand.GetValueOrDefault(need.Target) + future;
                        if (r.AutoUpgrade) CommittedDemand[need.Target] = CommittedDemand.GetValueOrDefault(need.Target) + future;
                    }
                if (b.Construction == ConstructionState.Completed)
                {
                    var hp = HappinessByTier.GetValueOrDefault(tier.Id);
                    HappinessByTier[tier.Id] = (hp.Sum + r.Happiness, hp.Count + 1);
                }
            }
            var fisher = sim.Content.FindBuilding(AiContentIds.Fisherman);
            FoodPerFisher = fisher?.Recipe is { } recipe ? recipe.Outputs.Sum(o => o.Amount) * 60.0 / recipe.CycleSeconds : 1;
            foreach (var good in sim.Content.Goods)
                if (s.GetAmount(good.Id) >= s.Capacity * 0.85) StorageNearlyFull = true;
        }

        private static bool HasGoodNeed(PopulationTierDefinition tier, string target)
        {
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && need.Target == target) return true;
            return false;
        }

        private static double ConsumptionOf(PopulationTierDefinition tier, string target)
        {
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Good && need.Target == target) return need.ConsumptionPerResidentPerMinute;
            return 0;
        }

        /// <summary>Completed residences not covered by <paramref name="serviceId"/>
        /// (<see cref="PopulationRules.IsCovered(GameSimulation, BuildingState, string, IEnumerable{BuildingState})"/>),
        /// and the lowest-id one. Computed once per service and turn, only when asked for. With
        /// <paramref name="tierNeedOnly"/> only houses whose tier has the service as a need count.</summary>
        /// <summary>The uncovered residences of <see cref="ServiceGap"/> (tier need only), ascending id.</summary>
        public List<BuildingState> Uncovered(string serviceId)
        {
            ServiceGap(serviceId);
            return _uncovered["n:" + serviceId];
        }

        private readonly Dictionary<string, List<BuildingState>> _uncovered = new(StringComparer.Ordinal);

        public (int Count, BuildingState? First) ServiceGap(string serviceId, bool tierNeedOnly = true)
        {
            var key = (tierNeedOnly ? "n:" : "a:") + serviceId;
            if (_gaps.TryGetValue(key, out var cached)) return cached;
            var count = 0;
            BuildingState? first = null;
            var list = _uncovered[key] = [];
            foreach (var b in Buildings)
            {
                if (b.Residence is not { } r || b.Construction != ConstructionState.Completed) continue;
                if (tierNeedOnly && (_sim.Content.FindTier(r.TierId) is not { } tier
                    || !tier.Needs.Any(n => n.Kind == NeedKind.Service && n.Target == serviceId))) continue;
                if (PopulationRules.IsCovered(_sim, b, serviceId, Buildings)) continue;
                count++;
                list.Add(b);
                if (first is null || b.Id < first.Id) first = b;
            }
            return _gaps[key] = (count, first);
        }

        public int Count(string defId) => _counts.GetValueOrDefault(defId);

        public BuildingState? FirstOf(string defId) => _first.GetValueOrDefault(defId);

        public void Add(string defId)
        {
            UnderConstruction++;
            _counts[defId] = _counts.GetValueOrDefault(defId) + 1;
            if (defId == AiContentIds.PioneerResidence) Residences++;
        }
    }
}

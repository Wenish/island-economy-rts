using System.Globalization;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

/// <summary>Headless pacing harness (WP-10). Runs (a) Medium AI vs Medium AI and (b) a scripted "reasonable
/// human" build order vs a Medium AI on the default map and prints milestones in game minutes. Balance values
/// are provisional; this tool only measures them.</summary>
internal static class Pacing
{
    private static readonly int[] SettlerMilestones = [50, 100, 200, 250, 300, 350, 400];

    public static int Run(string[] args)
    {
        var minutes = 70;
        ulong seed = 1;
        var mode = "all";
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--minutes": minutes = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seed": seed = ulong.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--mode": mode = args[++i]; break;
            }
        }
        var content = ContentLoader.Default;
        Console.WriteLine($"Pacing harness: {minutes} game minutes, seed {seed}, map {MatchConfigs.QuickPlay().MapId}");
        if (mode is "all" or "ai") RunMatch(content, "AI vs AI", MatchConfigs.AiOnly(2, seed: seed), minutes, human: false);
        if (mode is "all" or "human") RunMatch(content, "Scripted human vs AI", MatchConfigs.Singleplayer("Human", 1, seed: seed), minutes, human: true);
        return 0;
    }

    private sealed class Track
    {
        public double? Founded, FirstProduction, FirstSettler, Colony, ColonyAlcohol, RouteAlcohol;
        public readonly Dictionary<int, double> Settlers = [];
        public readonly List<string> Samples = [];
    }

    private static void RunMatch(ContentDatabase content, string title, MatchConfig config, int minutes, bool human)
    {
        var sim = MatchFactory.Create(content, config);
        var humanId = human ? sim.State.Players.Values.First(p => !p.IsAi).Id : 0;
        var script = human ? new ScriptedHuman(sim, humanId) : null;
        var tracks = sim.State.Players.Keys.ToDictionary(id => id, _ => new Track());
        var totalTicks = minutes * SimConstants.TicksPerMinute;
        for (var t = 0; t < totalTicks && !sim.State.Victory.IsEnded; t++)
        {
            script?.Update();
            sim.Tick();
            if (sim.State.Tick % SimConstants.TicksPerSecond != 0) continue;
            var min = sim.State.Tick / (double)SimConstants.TicksPerMinute;
            foreach (var (pid, tr) in tracks) Observe(sim, pid, tr, min);
            sim.DrainEvents();
        }

        Console.WriteLine($"\n== {title} ==");
        foreach (var (pid, tr) in tracks)
        {
            var p = sim.State.Players[pid];
            var rates = FinanceRules.GetRates(sim, pid);
            Console.WriteLine($"{p.Name} ({(p.IsAi ? "AI" : "scripted human")}): founded {M(tr.Founded)}, first production {M(tr.FirstProduction)}, first Settler {M(tr.FirstSettler)}, "
                              + string.Join(", ", SettlerMilestones.Select(n => $"{n} Settlers {M(tr.Settlers.GetValueOrDefault(n, -1) < 0 ? null : tr.Settlers[n])}"))
                              + $"; colony {M(tr.Colony)}, colony alcohol {M(tr.ColonyAlcohol)}, alcohol shipped {M(tr.RouteAlcohol)}");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  end: treasury {p.Treasury}, net {rates.Net:F0}/min (taxes {rates.Taxes:F0}, upkeep {rates.BuildingUpkeep + rates.ShipUpkeep:F0}), Pioneers+ {VictorySystem.ResidentsAtOrAbove(sim, pid, content.GetTier("pioneers"))}, Settlers {VictorySystem.ResidentsAtOrAbove(sim, pid, content.GetTier("settlers"))}"));
            foreach (var s in tr.Samples) Console.WriteLine("  " + s);
            if (Environment.GetEnvironmentVariable("PACING_DEBUG") == "1" && sim.State.AiStates.TryGetValue(pid, out var aiDbg))
                foreach (var l in aiDbg.Log.TakeLast(25)) Console.WriteLine($"    log {l.Tick / (double)SimConstants.TicksPerMinute:F1}: {l.Text}");
            if (Environment.GetEnvironmentVariable("PACING_DEBUG") == "1")
                foreach (var g in sim.State.Buildings.Values.Where(b => b.OwnerId == pid).GroupBy(b => b.DefId)) Console.WriteLine($"    {g.Key}: {g.Count()}");
            if (Environment.GetEnvironmentVariable("PACING_DEBUG") == "1")
                foreach (var st in sim.State.Settlements.Values.Where(x => x.OwnerId == pid))
                {
                    var plan = SettlementPlanner.For(sim).FindSite(pid, st, new SiteRequest(AiContentIds.PioneerResidence));
                    Console.WriteLine($"    {st.Name}: house site {plan?.Reason.ToString() ?? "none"}; " + string.Join(", ", sim.Content.Goods.Select(g => $"{g.Id} {st.GetAmount(g.Id)}")));
                }
        }
    }

    private static void Observe(GameSimulation sim, int pid, Track tr, double min)
    {
        var settlements = sim.State.Settlements.Values.Where(s => s.OwnerId == pid).ToList();
        if (settlements.Count > 0) tr.Founded ??= min;
        if (settlements.Count > 1) tr.Colony ??= min;
        if (tr.FirstProduction is null)
            foreach (var b in sim.State.Buildings.Values)
                if (b.OwnerId == pid && b.OutputStorage.Values.Any(v => v > 0)) { tr.FirstProduction = min; break; }
        var settlers = VictorySystem.ResidentsAtOrAbove(sim, pid, sim.Content.GetTier("settlers"));
        if (settlers > 0) tr.FirstSettler ??= min;
        foreach (var n in SettlerMilestones)
            if (settlers >= n) tr.Settlers.TryAdd(n, min);
        if (sim.State.AiStates.TryGetValue(pid, out var ai) && ai.ColonySettlementId != 0)
        {
            foreach (var b in sim.State.Buildings.Values)
                if (b.SettlementId == ai.ColonySettlementId && b.DefId == AiContentIds.Distillery && b.OutputStorage.GetOrDefault(AiContentIds.Alcohol) > 0)
                    tr.ColonyAlcohol ??= min;
            var home = sim.State.Settlements.GetValueOrDefault(ai.HomeSettlementId);
            if (home is not null && ai.TradeRouteId != 0 && home.GetAmount(AiContentIds.Alcohol) > 0) tr.RouteAlcohol ??= min;
        }
        if (Math.Abs(min % 5) < 1e-9 && min > 0)
        {
            var rates = FinanceRules.GetRates(sim, pid);
            var p = sim.State.Players[pid];
            var res = 0;
            var houses = 0;
            foreach (var b in sim.State.Buildings.Values)
                if (b.OwnerId == pid && b.Residence is { } r) { res += r.Residents; houses++; }
            tr.Samples.Add(string.Create(CultureInfo.InvariantCulture,
                $"t={min,3:F0} min: residents {res,4} in {houses,3} houses, Settlers {settlers,4}, treasury {p.Treasury,6}, net {rates.Net,6:F0}/min, buildings {sim.State.Buildings.Values.Count(b => b.OwnerId == pid),3}"));
        }
    }

    private static string M(double? minutes) => minutes is null ? "-" : minutes.Value.ToString("F1", CultureInfo.InvariantCulture);
}

/// <summary>A "reasonable human" build order. Acts every <see cref="ActSeconds"/> game seconds with at most two
/// actions per turn (human attention), uses the same commands and placement planner as everyone else. Founding
/// reuses the Medium AI founding turn (choose island, sail, found), then switches to the script.</summary>
internal sealed class ScriptedHuman
{
    private const double ActSeconds = 8;
    private readonly GameSimulation _sim;
    private readonly int _pid;
    private readonly AiState _founder;
    private readonly SettlementPlanner _planner;
    private long _next;
    private int _homeId;
    private string _errand = "";
    private int _errandStage;
    private readonly Dictionary<string, long> _cooldown = [];

    public ScriptedHuman(GameSimulation sim, int pid)
    {
        _sim = sim;
        _pid = pid;
        _founder = new AiState { PlayerId = pid };
        _planner = SettlementPlanner.For(sim);
    }

    private PlayerState Player => _sim.State.Players[_pid];
    private BuildingDefinition Def(string id) => _sim.Content.GetBuilding(id);

    public void Update()
    {
        if (_sim.State.Tick < _next) return;
        _next = _sim.State.Tick + SimTime.SecondsToTicks(ActSeconds);
        if (_homeId == 0)
        {
            new MediumAi(_sim, _founder, _sim.Content.FindAiDifficulty("medium")!).Decide();
            if (_founder.Phase == AiPhases.Develop) _homeId = _founder.HomeSettlementId;
            return;
        }
        var home = _sim.State.Settlements[_homeId];
        Errand(home);
        var actions = 2;
        while (actions > 0 && Next(home) is { } request)
        {
            actions--;
            if (!TryBuild(home, request)) _cooldown[request.BuildingId] = _sim.State.Tick + SimTime.SecondsToTicks(90);
        }
        Upgrades(home);
    }

    private List<BuildingState> Own(SettlementState s) => _sim.State.Buildings.Values.Where(b => b.SettlementId == s.Id).ToList();

    private SiteRequest? Next(SettlementState s)
    {
        var all = Own(s);
        int Count(string id) => all.Count(b => b.DefId == id);
        var residences = all.Where(b => b.Residence is not null).ToList();
        var building = all.Count(b => b.Construction == ConstructionState.UnderConstruction);
        if (building >= 3) return null;
        bool Can(string id) => !(_cooldown.TryGetValue(id, out var until) && _sim.State.Tick < until) && ConstructionRules.IsUnlocked(_sim, _pid, Def(id)) && Player.Treasury >= Def(id).BuildCost.Coins + 300
                               && Def(id).BuildCost.Goods.All(g => ConstructionRules.Available(s, g.Resource) >= g.Amount);
        var market = all.FirstOrDefault(b => b.DefId == AiContentIds.Marketplace);
        var houseReq = market is null ? new SiteRequest(AiContentIds.PioneerResidence)
            : new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1));
        double foodDemand = 0, clothDemand = 0;
        foreach (var b in residences)
        {
            foreach (var need in _sim.Content.GetTier(b.Residence!.TierId).Needs)
            {
                if (need.Target == AiContentIds.Food) foodDemand += need.ConsumptionPerResidentPerMinute * b.Residence.MaxResidents;
                if (need.Target == AiContentIds.Cloth) clothDemand += need.ConsumptionPerResidentPerMinute * b.Residence.MaxResidents;
            }
        }
        var fisherRate = PerMinute(AiContentIds.Fisherman);
        var weaverRate = PerMinute(AiContentIds.Weaver);

        if (Count(AiContentIds.Forester) == 0 && Can(AiContentIds.Forester)) return new SiteRequest(AiContentIds.Forester);
        if (Count(AiContentIds.Fisherman) == 0 && Can(AiContentIds.Fisherman)) return new SiteRequest(AiContentIds.Fisherman);
        if (market is null) return Can(AiContentIds.Marketplace) ? new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7) : null;
        if (residences.Count < 4 && Can(AiContentIds.PioneerResidence)) return houseReq;
        if (foodDemand > Count(AiContentIds.Fisherman) * fisherRate * 0.9 && Count(AiContentIds.Fisherman) < 10 && Can(AiContentIds.Fisherman))
            return new SiteRequest(AiContentIds.Fisherman);
        if (Count(AiContentIds.Forester) < 2 + residences.Count / 12 && Count(AiContentIds.Forester) < 4 && Can(AiContentIds.Forester))
            return new SiteRequest(AiContentIds.Forester);
        if (Count(AiContentIds.SheepFarm) == 0 && Can(AiContentIds.SheepFarm)) return new SiteRequest(AiContentIds.SheepFarm);
        if (Count(AiContentIds.Weaver) == 0 && Count(AiContentIds.SheepFarm) > 0 && Can(AiContentIds.Weaver)) return new SiteRequest(AiContentIds.Weaver);
        if (Count(AiContentIds.Chapel) == 0 && Can(AiContentIds.Chapel)) return new SiteRequest(AiContentIds.Chapel, SiteFocus.Tile, market.Origin.Offset(1, 1));
        if (Count(AiContentIds.Weaver) > 0 && clothDemand > Count(AiContentIds.Weaver) * weaverRate * 0.9 && Count(AiContentIds.Weaver) < 6)
        {
            // Keep the chain balanced: a new weaver only when enough sheep farms feed it.
            if (Count(AiContentIds.SheepFarm) < (Count(AiContentIds.Weaver) + 1) * SheepPerWeaver() - 0.01)
            {
                if (Can(AiContentIds.SheepFarm)) return new SiteRequest(AiContentIds.SheepFarm);
            }
            else if (Can(AiContentIds.Weaver)) return new SiteRequest(AiContentIds.Weaver);
        }
        if (Count(AiContentIds.Storage) < 2 && Can(AiContentIds.Storage) && _sim.Content.Goods.Any(g => s.GetAmount(g.Id) >= s.Capacity * 0.8))
            return new SiteRequest(AiContentIds.Storage);
        var full = residences.Count(b => b.Construction == ConstructionState.Completed && b.Residence!.Residents >= b.Residence.MaxResidents - 1);
        if (residences.Count < Math.Min(40, 4 + full) && foodDemand <= Count(AiContentIds.Fisherman) * fisherRate && Can(AiContentIds.PioneerResidence))
            return houseReq;
        return null;
    }

    private double SheepPerWeaver() => PerMinute(AiContentIds.Weaver) / Math.Max(0.01, PerMinute(AiContentIds.SheepFarm));

    private double PerMinute(string id) => Def(id).Recipe is { } r ? r.Outputs.Sum(o => o.Amount) * 60.0 / r.CycleSeconds : 0;

    private bool TryBuild(SettlementState s, SiteRequest request)
    {
        var plan = _planner.FindSite(_pid, s, request);
        if (plan is not { IsValid: true }) return false;
        if (plan.Roads.Count > 0 && !_sim.ExecuteNow(_pid, new PlaceRoadCommand(plan.Roads)).Success) return false;
        if (plan.Quays.Count > 0 && !_sim.ExecuteNow(_pid, new PlaceRoadCommand(plan.Quays, RoadKind.Quay)).Success) return false;
        if (plan.Bridges.Count > 0 && !_sim.ExecuteNow(_pid, new PlaceRoadCommand(plan.Bridges, RoadKind.Bridge)).Success) return false;
        return _sim.ExecuteNow(_pid, new PlaceBuildingCommand(request.BuildingId, plan.Origin, plan.Rotation)).Success;
    }

    /// <summary>Once cloth flows, the player turns on auto-upgrade for every Pioneer residence.</summary>
    private void Upgrades(SettlementState s)
    {
        if (s.GetAmount(AiContentIds.Cloth) < 3) return;
        foreach (var b in Own(s))
            if (b.Residence is { AutoUpgrade: false } r && b.Construction == ConstructionState.Completed && _sim.Content.GetTier(r.TierId).UpgradeToTierId is not null)
                _sim.ExecuteNow(_pid, new SetAutoUpgradeCommand(b.Id, true));
    }

    /// <summary>Buys Tools (and Wood when short) at the free trader with the starting ship.</summary>
    private void Errand(SettlementState home)
    {
        var ship = _sim.State.Ships.Values.FirstOrDefault(x => x.OwnerId == _pid);
        var trader = _sim.State.Traders.Keys.FirstOrDefault();
        if (ship is null || trader == 0) return;
        if (_errand == "")
        {
            if ((ConstructionRules.Available(home, AiContentIds.Tools) < 10 || ConstructionRules.Available(home, AiContentIds.Wood) < 8) && Player.Treasury > 600)
            {
                _errand = "buy";
                _errandStage = 0;
                _sim.ExecuteNow(_pid, new MoveShipCommand([ship.Id], 0, 0, trader));
            }
            return;
        }
        if (_errandStage == 0)
        {
            if (ship.DockedAtId != trader) { if (ship.Orders.Count == 0) _sim.ExecuteNow(_pid, new MoveShipCommand([ship.Id], 0, 0, trader)); return; }
            var t = _sim.State.Traders[trader];
            foreach (var (res, want) in new[] { (AiContentIds.Tools, 30), (AiContentIds.Wood, 30) })
            {
                var good = MaritimeRules.TraderGood(_sim, t, res);
                if (good is null) continue;
                var amount = Math.Min(want - ConstructionRules.Available(home, res), t.Stock.GetOrDefault(res));
                amount = Math.Min(amount, Math.Max(0, Player.Treasury - 400) / good.BuyPrice);
                if (amount > 0) _sim.ExecuteNow(_pid, new BuyGoodsCommand(ship.Id, res, amount));
            }
            _errandStage = 1;
            _sim.ExecuteNow(_pid, new MoveShipCommand([ship.Id], 0, 0, home.Id));
            return;
        }
        if (ship.DockedAtId != home.Id) { if (ship.Orders.Count == 0) _sim.ExecuteNow(_pid, new MoveShipCommand([ship.Id], 0, 0, home.Id)); return; }
        foreach (var good in _sim.Content.Goods)
        {
            var n = Math.Min(ship.CargoAmount(good.Id), ConstructionRules.FreeCapacity(home, good.Id));
            if (n > 0) _sim.ExecuteNow(_pid, new UnloadCargoCommand(ship.Id, good.Id, n));
        }
        _errand = "";
    }
}

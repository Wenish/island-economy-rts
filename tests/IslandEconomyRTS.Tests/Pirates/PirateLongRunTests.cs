using System.Diagnostics;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-11) integration: determinism and save continuation of a pirate match with several crews on a
/// large generated map with Medium AIs. The hour-long run with the <see cref="PirateAudit"/> is in
/// <see cref="PirateBalanceTests"/>.</summary>
public class PirateLongRunTests(ITestOutputHelper output)
{
    /// <summary>4 Medium AIs on Large start islands next to Huge ones: map side ≥ 400, so two crews.</summary>
    private const string MapId = "proc_isles_g6_rand_ns_4_7_a_lh";
    private const int Ais = 4;

    private static MatchConfig Config(ulong seed)
    {
        var config = MatchConfigs.AiOnly(Ais, seed: seed).Calm();
        config.MapId = MapId;
        config.PirateMode = PirateMode.Normal;
        return config;
    }

    private static void RequestArrivals(GameSimulation sim)
    {
        foreach (var crew in sim.State.PirateCrews) crew.ArrivalRequested = true;
    }

    // The hour-long audit run lives in PirateBalanceTests (natural activation, WP-12 targets).

    [Fact]
    public void Pirate_match_is_deterministic_and_continues_identically_after_save_and_load()
    {
        static GameSimulation Start()
        {
            var sim = GameSimulation.CreateNew(TestUtil.Content, Config(5));
            sim.RunTicks(SimConstants.TicksPerMinute * 3);
            RequestArrivals(sim);
            return sim;
        }
        var a = Start();
        a.RunTicks(SimConstants.TicksPerMinute * 5 + 7);
        var save = SaveGameSerializer.SerializeState(a.State);
        a.RunTicks(SimConstants.TicksPerMinute * 4);

        var b = Start();
        b.RunTicks(SimConstants.TicksPerMinute * 9 + 7);
        Assert.Contains(a.State.PirateCrews, c => c.NestBuildingId != 0);
        Assert.Equal(Hash(a), Hash(b));

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(save));
        loaded.RunTicks(SimConstants.TicksPerMinute * 4);
        Assert.Equal(Hash(a), Hash(loaded));
        output.WriteLine($"state hash after {a.State.Tick} ticks: {Hash(a)}");
    }

    private static string Hash(GameSimulation sim) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(SaveGameSerializer.SerializeStateJson(sim.State)));
}

/// <summary>Wraps every pipeline system and compares the pirates' holdings before and after each step. Pirate goods
/// = nest inventories + crew ship cargo + crew building storage, returning carriers and paid shipyard goods + crew
/// carts; pirate coins = treasuries + paid shipyard coins. A gain is only allowed with a source in the same step:
/// production in ProductionSystem (outputs of pirate recipes), the wave start cargo and treasury (crews turning
/// Active in PirateWaves), or a matching loss of the players (settlement stock + ship cargo; coins: treasuries) or
/// of the traders (stock + Free Trader cargo; a coin gain when trader stock rose and pirate goods fell = fence sale).
/// Player/trader holdings are only measured around the systems that may move goods to pirates; anywhere else any
/// non-production gain counts as a violation.</summary>
internal sealed class PirateAudit
{
    private static readonly HashSet<string> TransferSystems =
        ["NavalCombat", "PirateWaves", "PirateNests", "PirateShips", "PirateIntel", "AI"];

    private readonly ContentDatabase _content;
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly string[] _ids;
    private readonly HashSet<string> _producible = new(StringComparer.Ordinal);
    private readonly List<BuildingState> _crewBuildings = [];
    private readonly List<CartState> _crewCarts = [];
    private long _scannedTick = -1;

    /// <summary>Off = systems run unchecked (e.g. before any crew arrived, to save time).</summary>
    public bool Enabled { get; set; } = true;
    public List<string> Violations { get; } = [];
    public SortedDictionary<string, long> Produced { get; } = new(StringComparer.Ordinal);
    public long Steps, InjectedCoins, CoinsFromPlayers, FenceSaleCoins, GoodsFromPlayers, GoodsFromTraders;

    public PirateAudit(ContentDatabase content)
    {
        _content = content;
        _ids = content.Resources.Select(r => r.Id).ToArray();
        for (var i = 0; i < _ids.Length; i++) _index[_ids[i]] = i;
        foreach (var b in content.Buildings)
            if (b.FactionOnly == "pirates" && b.Recipe is { } r)
                foreach (var o in r.Outputs) _producible.Add(o.Resource);
    }

    public List<ISimulationSystem> Wrap(List<ISimulationSystem> systems) =>
        systems.Select(s => (ISimulationSystem)new Audited(s, this, TransferSystems.Contains(s.Name))).ToList();

    private sealed class Snapshot(int n)
    {
        public readonly long[] Pirate = new long[n], Players = new long[n], Traders = new long[n];
        public long PirateCoins, PlayerCoins;
        public int Active;
    }

    private sealed class Audited(ISimulationSystem inner, PirateAudit audit, bool full) : ISimulationSystem
    {
        public string Name => inner.Name;
        public void Initialize(GameSimulation sim) => inner.Initialize(sim);

        public void Update(GameSimulation sim)
        {
            if (!audit.Enabled)
            {
                inner.Update(sim);
                return;
            }
            var before = audit.Take(sim, full);
            inner.Update(sim);
            audit.Check(sim, inner.Name, before, audit.Take(sim, full), full);
        }
    }

    private void Add(long[] into, string? res, long amount)
    {
        if (res is not null && amount != 0 && _index.TryGetValue(res, out var i)) into[i] += amount;
    }

    private Snapshot Take(GameSimulation sim, bool full)
    {
        var state = sim.State;
        if (_scannedTick != state.Tick)
        {
            _scannedTick = state.Tick;
            _crewBuildings.Clear();
            _crewCarts.Clear();
            foreach (var b in state.Buildings.Values) if (SimConstants.IsPirate(b.OwnerId)) _crewBuildings.Add(b);
            foreach (var c in state.Carts.Values) if (SimConstants.IsPirate(c.OwnerId)) _crewCarts.Add(c);
        }
        var s = new Snapshot(_ids.Length);
        foreach (var crew in state.PirateCrews)
        {
            s.PirateCoins += crew.Treasury;
            if (crew.Status == PirateCrewStatus.Active) s.Active++;
        }
        foreach (var settlement in state.Settlements.Values)
        {
            if (SimConstants.IsPirate(settlement.OwnerId)) foreach (var (res, n) in settlement.Inventory) Add(s.Pirate, res, n);
            else if (full && settlement.OwnerId > 0) foreach (var (res, n) in settlement.Inventory) Add(s.Players, res, n);
        }
        foreach (var ship in state.Ships.Values)
        {
            var into = SimConstants.IsPirate(ship.OwnerId) ? s.Pirate : !full ? null : ship.OwnerId > 0 ? s.Players : s.Traders;
            if (into is null) continue;
            foreach (var slot in ship.Cargo) Add(into, slot.Resource, slot.Amount);
        }
        foreach (var b in _crewBuildings)
        {
            if (!state.Buildings.ContainsKey(b.Id)) continue;
            foreach (var (res, n) in b.InputStorage) Add(s.Pirate, res, n);
            foreach (var (res, n) in b.OutputStorage) Add(s.Pirate, res, n);
            if (b.CarrierReturning) Add(s.Pirate, b.CarrierResource, b.CarrierAmount);
            if (b.Shipyard is { } yard)
                foreach (var order in yard.Queue)
                {
                    s.PirateCoins += order.PaidCoins;
                    foreach (var g in order.PaidGoods) Add(s.Pirate, g.Resource, g.Amount);
                }
        }
        foreach (var c in _crewCarts)
            if (state.Carts.ContainsKey(c.Id)) Add(s.Pirate, c.CargoResource, c.CargoAmount);
        if (!full) return s;
        foreach (var p in state.Players.Values) s.PlayerCoins += p.Treasury;
        foreach (var t in state.Traders.Values) foreach (var (res, n) in t.Stock) Add(s.Traders, res, n);
        return s;
    }

    private void Check(GameSimulation sim, string system, Snapshot before, Snapshot after, bool full)
    {
        Steps++;
        var arrivals = Math.Max(0, after.Active - before.Active);
        var wave = _content.Pirates.Wave;
        var pirateGoodsFell = false;
        var traderStockRose = false;
        for (var i = 0; i < _ids.Length; i++)
        {
            var gain = after.Pirate[i] - before.Pirate[i];
            if (gain < 0) pirateGoodsFell = true;
            if (full && after.Traders[i] > before.Traders[i]) traderStockRose = true;
            if (gain <= 0) continue;
            var res = _ids[i];
            if (system == "Production" && _producible.Contains(res))
            {
                Produced[res] = Produced.GetValueOrDefault(res) + gain;
                continue;
            }
            long allowed = 0;
            if (system == "PirateWaves" && arrivals > 0)
                foreach (var c in wave.Cargo)
                    if (c.Resource == res)
                        allowed += arrivals * (long)(c.Resource == "cannons" ? c.Amount - wave.PirateShips * wave.MountedCannonsPerShip : c.Amount);
            var fromPlayers = full ? Math.Max(0, before.Players[i] - after.Players[i]) : 0;
            var fromTraders = full ? Math.Max(0, before.Traders[i] - after.Traders[i]) : 0;
            if (gain > allowed + fromPlayers + fromTraders)
            {
                Violations.Add($"tick {sim.State.Tick} {system}: pirates +{gain} {res} (allowed {allowed}, players -{fromPlayers}, traders -{fromTraders})");
                continue;
            }
            GoodsFromPlayers += Math.Min(gain, fromPlayers);
            GoodsFromTraders += Math.Max(0, Math.Min(gain - fromPlayers, fromTraders));
        }

        var coinGain = after.PirateCoins - before.PirateCoins;
        if (coinGain <= 0) return;
        var injected = system == "PirateWaves" ? arrivals * (long)wave.Treasury : 0;
        var paid = full ? Math.Max(0, before.PlayerCoins - after.PlayerCoins) : 0;
        if (coinGain <= injected + paid)
        {
            InjectedCoins += Math.Min(coinGain, injected);
            CoinsFromPlayers += Math.Max(0, coinGain - injected);
            return;
        }
        if (system == "PirateShips" && traderStockRose && pirateGoodsFell)
        {
            FenceSaleCoins += coinGain;
            return;
        }
        Violations.Add($"tick {sim.State.Tick} {system}: pirate coins +{coinGain} (injected {injected}, players paid {paid})");
    }
}

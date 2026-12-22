using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Coin flows per minute of one finance line (taxes, upkeep, trade, construction).</summary>
public readonly record struct FinanceFlows(double Taxes, double TradeIncome, double BuildingUpkeep, double ShipUpkeep,
    double MilitaryUpkeep, double TradeExpense, double Construction)
{
    /// <summary>Taxes plus trade income.</summary>
    public double Income => Taxes + TradeIncome;
    /// <summary>Running costs without construction: upkeep and trade expenses.</summary>
    public double Expenses => BuildingUpkeep + ShipUpkeep + MilitaryUpkeep + TradeExpense;
}

/// <summary>Flows of one good in one scope over a time window, per minute (economy window, goods tab).</summary>
public readonly record struct GoodsFlows(double Produced, double Used, double Import, double Export)
{
    /// <summary>Stock change per minute from the four flows.</summary>
    public double Balance => Produced - Used + Import - Export;
}

/// <summary>DD-064: client-side history for the economy window, goods chips and the event list (presentation only,
/// never saved). Every <see cref="SampleSeconds"/> of game time it records, per own settlement and good, the
/// estimated production and consumption rate (recipe rate x rolling utilization of each building, residents' good
/// needs), the stock and the goods ships moved in or out of the island, plus the treasury and the player's finance
/// totals. Imports and exports (gap decision 4) come from the cargo changes of the player's ships: unloading at an own
/// island is an import there, loading an export. For all islands together only trade with traders and other players
/// counts (cargo bought or sold while docked at a trader or a foreign Trading Post). Keeps <see cref="Capacity"/>
/// samples.</summary>
public sealed class EconomyHistory
{
    public const double SampleSeconds = 10;
    public const int Capacity = 180; // 30 minutes
    /// <summary>Samples of the goods table window ("per minute, last 5 minutes").</summary>
    public const int TableSamples = 30;
    /// <summary>Samples the finance lines are averaged over (one minute, the finance booking runs every 10 s).</summary>
    public const int FinanceSamples = 6;

    public sealed class SettlementSample
    {
        public required double[] Production, Consumption, Stock;
        /// <summary>Tons unloaded from / loaded onto own ships at this island since the previous sample.</summary>
        public required double[] Imported, Exported;
        public int Capacity;
    }

    public sealed class Sample
    {
        public long Tick;
        public int Treasury;
        /// <summary>Per-minute income and expenses (incl. construction) over the last minute.</summary>
        public double IncomePerMinute, ExpensesPerMinute;
        /// <summary>Per-minute flows of each finance line over the last minute.</summary>
        public FinanceFlows Finance;
        /// <summary>Lifetime finance totals at this sample (for the rolling rates).</summary>
        public FinanceTotalsSnapshot Totals;
        /// <summary>Tons bought from (imported) and sold to (exported) traders and other players since the previous sample.</summary>
        public double[] TradeImported = [], TradeExported = [];
        public readonly SortedDictionary<int, SettlementSample> Settlements = new();
    }

    /// <summary>Copy of <see cref="FinanceTotals"/> at one sample.</summary>
    public readonly record struct FinanceTotalsSnapshot(double Taxes, double TradeIncome, double BuildingUpkeep, double ShipUpkeep,
        double MilitaryUpkeep, double TradeExpense, double Construction)
    {
        public static FinanceTotalsSnapshot Of(FinanceTotals t) =>
            new(t.Taxes, t.TradeIncome, t.BuildingUpkeep, t.ShipUpkeep, t.MilitaryUpkeep, t.TradeExpense, t.Construction + t.ShipConstruction);
    }

    private readonly List<Sample> _samples = new();
    private long _nextTick = -1, _lastTick = -1, _trackedTick = -1;

    // Ship cargo tracking between samples (imports / exports).
    private readonly Dictionary<int, Dictionary<string, int>> _cargo = new();
    private readonly SortedDictionary<int, double[]> _imported = new(), _exported = new();
    private double[] _tradeImported = [], _tradeExported = [];
    private readonly Dictionary<string, int> _cargoNow = new(StringComparer.Ordinal);
    private readonly List<int> _goneShips = new();

    public IReadOnlyList<Sample> Samples => _samples;
    public IReadOnlyList<ResourceDefinition> Goods { get; private set; } = [];

    /// <summary>Called every frame; tracks ship cargo once per tick and samples when enough game time passed
    /// (nothing while paused).</summary>
    public void Update(GameSimulation sim, int playerId)
    {
        var tick = sim.CurrentTick;
        if (tick < _lastTick) Reset(); // a save was loaded
        _lastTick = tick;
        if (Goods.Count == 0) Goods = sim.Content.Goods;
        if (tick != _trackedTick)
        {
            _trackedTick = tick;
            TrackShips(sim, playerId);
        }
        if (_nextTick >= 0 && tick < _nextTick) return;
        _nextTick = tick + SimTime.SecondsToTicks(SampleSeconds);
        Goods = sim.Content.Goods;
        TakeSample(sim, playerId, tick);
    }

    private void Reset()
    {
        _samples.Clear();
        _nextTick = -1;
        _trackedTick = -1;
        _cargo.Clear();
        _imported.Clear();
        _exported.Clear();
        _tradeImported = [];
        _tradeExported = [];
    }

    public int GoodIndex(string resource)
    {
        for (var i = 0; i < Goods.Count; i++)
            if (Goods[i].Id == resource) return i;
        return -1;
    }

    /// <summary>Samples the measured stock trend looks back over (2 minutes).</summary>
    public const int TrendSamples = 12;

    /// <summary>Latest estimated production and use per minute of good <paramref name="goodIndex"/> in a settlement,
    /// plus the measured stock change per minute over the last <see cref="TrendSamples"/> samples (null until two
    /// samples exist). The measured trend also covers construction, trade and full storage. False without a sample.</summary>
    public bool TryRates(int settlementId, int goodIndex, out double produced, out double used, out double? measured)
    {
        produced = used = 0;
        measured = null;
        if (_samples.Count == 0 || goodIndex < 0) return false;
        var last = _samples[^1];
        if (!last.Settlements.TryGetValue(settlementId, out var now) || goodIndex >= now.Stock.Length) return false;
        produced = now.Production[goodIndex];
        used = now.Consumption[goodIndex];
        for (var i = Math.Max(0, _samples.Count - 1 - TrendSamples); i < _samples.Count - 1; i++)
        {
            var old = _samples[i];
            if (!old.Settlements.TryGetValue(settlementId, out var then) || goodIndex >= then.Stock.Length) continue;
            var minutes = SimTime.TicksToSeconds(last.Tick - old.Tick) / 60.0;
            if (minutes > 0) measured = (now.Stock[goodIndex] - then.Stock[goodIndex]) / minutes;
            break;
        }
        return true;
    }

    /// <summary>Average flows per minute of good <paramref name="goodIndex"/> over the last <paramref name="window"/>
    /// samples. <paramref name="settlementId"/> 0 = all own islands (imports and exports then only count trade with
    /// traders and other players).</summary>
    public GoodsFlows Flows(int settlementId, int goodIndex, int window = TableSamples)
    {
        if (_samples.Count == 0 || goodIndex < 0) return default;
        var first = Math.Max(0, _samples.Count - window);
        double produced = 0, used = 0, imported = 0, exported = 0;
        var n = 0;
        for (var i = first; i < _samples.Count; i++)
        {
            var s = _samples[i];
            n++;
            foreach (var (id, e) in s.Settlements)
            {
                if (settlementId != 0 && id != settlementId || goodIndex >= e.Stock.Length) continue;
                produced += e.Production[goodIndex];
                used += e.Consumption[goodIndex];
                // The first sample's moves happened before the window started.
                if (i == first || settlementId == 0) continue;
                imported += e.Imported[goodIndex];
                exported += e.Exported[goodIndex];
            }
            if (settlementId == 0 && i > first && goodIndex < s.TradeImported.Length)
            {
                imported += s.TradeImported[goodIndex];
                exported += s.TradeExported[goodIndex];
            }
        }
        var minutes = SimTime.TicksToSeconds(_samples[^1].Tick - _samples[first].Tick) / 60.0;
        return new GoodsFlows(n > 0 ? produced / n : 0, n > 0 ? used / n : 0,
            minutes > 0 ? imported / minutes : 0, minutes > 0 ? exported / minutes : 0);
    }

    /// <summary>Series over all samples (oldest first) of a value per settlement sample, summed over the scope
    /// (0 = all own islands).</summary>
    public double[] Series(int settlementId, Func<SettlementSample, double> value)
    {
        var result = new double[_samples.Count];
        for (var i = 0; i < _samples.Count; i++)
            foreach (var (id, e) in _samples[i].Settlements)
                if (settlementId == 0 || id == settlementId) result[i] += value(e);
        return result;
    }

    /// <summary>Stock of a good over all samples (oldest first) in the scope.</summary>
    public double[] StockSeries(int settlementId, int goodIndex) =>
        goodIndex < 0 ? [] : Series(settlementId, e => goodIndex < e.Stock.Length ? e.Stock[goodIndex] : 0);

    private void TakeSample(GameSimulation sim, int playerId, long tick)
    {
        if (!sim.State.Players.TryGetValue(playerId, out var player)) return;
        var n = Goods.Count;
        var sample = new Sample { Tick = tick, Treasury = player.Treasury, Totals = FinanceTotalsSnapshot.Of(player.Finance.Lifetime) };
        // Finance lines: rolling one-minute rates (bookings come every 10 s, single samples would jump).
        var back = _samples.Count >= FinanceSamples ? _samples[^FinanceSamples] : _samples.Count > 0 ? _samples[0] : null;
        if (back is not null && tick > back.Tick)
        {
            var minutes = SimTime.TicksToSeconds(tick - back.Tick) / 60.0;
            var a = back.Totals;
            var b = sample.Totals;
            sample.Finance = new FinanceFlows((b.Taxes - a.Taxes) / minutes, (b.TradeIncome - a.TradeIncome) / minutes,
                (b.BuildingUpkeep - a.BuildingUpkeep) / minutes, (b.ShipUpkeep - a.ShipUpkeep) / minutes,
                (b.MilitaryUpkeep - a.MilitaryUpkeep) / minutes, (b.TradeExpense - a.TradeExpense) / minutes,
                (b.Construction - a.Construction) / minutes);
            sample.IncomePerMinute = sample.Finance.Income;
            sample.ExpensesPerMinute = sample.Finance.Expenses + sample.Finance.Construction;
        }
        sample.TradeImported = _tradeImported.Length == n ? _tradeImported : new double[n];
        sample.TradeExported = _tradeExported.Length == n ? _tradeExported : new double[n];
        _tradeImported = new double[n];
        _tradeExported = new double[n];

        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId != playerId) continue;
            var entry = new SettlementSample
            {
                Production = new double[n], Consumption = new double[n], Stock = new double[n],
                Imported = _imported.TryGetValue(s.Id, out var imp) && imp.Length == n ? imp : new double[n],
                Exported = _exported.TryGetValue(s.Id, out var exp) && exp.Length == n ? exp : new double[n],
                Capacity = s.Capacity,
            };
            for (var i = 0; i < n; i++) entry.Stock[i] = s.GetAmount(Goods[i].Id);
            sample.Settlements[s.Id] = entry;
        }
        _imported.Clear();
        _exported.Clear();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.IsRuin || b.Construction != ConstructionState.Completed) continue;
            if (!sample.Settlements.TryGetValue(b.SettlementId, out var entry)) continue;
            if (b.Residence is { Residents: > 0 } r) AddResidents(sim, r, entry);
            if (sim.Content.FindBuilding(b.DefId) is not { Recipe: { CycleSeconds: > 0 } recipe } def || b.Utilization <= 0) continue;
            var cycleTicks = ProductionRules.CycleTicks(def, b);
            if (cycleTicks <= 0) continue;
            var cyclesPerMinute = 60.0 * SimConstants.TicksPerSecond / cycleTicks * b.Utilization;
            foreach (var o in recipe.Outputs) Add(entry.Production, o.Resource, o.Amount * cyclesPerMinute);
            foreach (var input in recipe.Inputs) Add(entry.Consumption, input.Resource, input.Amount * cyclesPerMinute);
        }
        _samples.Add(sample);
        if (_samples.Count > Capacity) _samples.RemoveAt(0);
    }

    /// <summary>Compares every own ship's cargo with the last tick and books the change where the ship is docked.</summary>
    private void TrackShips(GameSimulation sim, int playerId)
    {
        var n = Goods.Count;
        if (n == 0) return;
        if (_tradeImported.Length != n) { _tradeImported = new double[n]; _tradeExported = new double[n]; }
        foreach (var ship in sim.State.Ships.Values)
        {
            if (ship.OwnerId != playerId) continue;
            _cargoNow.Clear();
            foreach (var slot in ship.Cargo)
                if (slot.Resource is { } res && slot.Amount > 0) _cargoNow[res] = _cargoNow.GetValueOrDefault(res) + slot.Amount;
            if (!_cargo.TryGetValue(ship.Id, out var before))
            {
                _cargo[ship.Id] = new Dictionary<string, int>(_cargoNow, StringComparer.Ordinal);
                continue;
            }
            if (!SameCargo(before, _cargoNow))
            {
                var own = ship.DockedAtId != 0 ? MaritimeRules.DockedOwnSettlement(sim, ship, playerId) : null;
                var external = own is null && ship.DockedAtId != 0
                    && (sim.State.Traders.ContainsKey(ship.DockedAtId) || TradeOfferRules.DockedForeignSettlement(sim, ship) is not null);
                if (own is not null || external)
                {
                    for (var i = 0; i < n; i++)
                    {
                        var id = Goods[i].Id;
                        var delta = _cargoNow.GetValueOrDefault(id) - before.GetValueOrDefault(id);
                        if (delta == 0) continue;
                        if (own is not null)
                        {
                            // Unloading at an own island imports there, loading exports.
                            var target = delta < 0 ? Bucket(_imported, own.Id, n) : Bucket(_exported, own.Id, n);
                            target[i] += Math.Abs(delta);
                        }
                        else if (delta > 0) _tradeImported[i] += delta;
                        else _tradeExported[i] -= delta;
                    }
                }
                before.Clear();
                foreach (var (k, v) in _cargoNow) before[k] = v;
            }
        }
        if (_cargo.Count == 0) return;
        _goneShips.Clear();
        foreach (var id in _cargo.Keys)
            if (!sim.State.Ships.TryGetValue(id, out var s) || s.OwnerId != playerId) _goneShips.Add(id);
        foreach (var id in _goneShips) _cargo.Remove(id);
    }

    private static bool SameCargo(Dictionary<string, int> a, Dictionary<string, int> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var (k, v) in a)
            if (!b.TryGetValue(k, out var w) || w != v) return false;
        return true;
    }

    private static double[] Bucket(SortedDictionary<int, double[]> map, int settlementId, int n)
    {
        if (!map.TryGetValue(settlementId, out var values) || values.Length != n) map[settlementId] = values = new double[n];
        return values;
    }

    private void AddResidents(GameSimulation sim, ResidenceState r, SettlementSample entry)
    {
        if (sim.Content.FindTier(r.TierId) is not { } tier) return;
        foreach (var need in tier.Needs)
        {
            if (need.Kind != NeedKind.Good || need.ConsumptionPerResidentPerMinute <= 0) continue;
            var good = need.IsEitherOr ? need.Targets[0] : need.Target;
            Add(entry.Consumption, good, r.Residents * need.ConsumptionPerResidentPerMinute);
        }
    }

    private void Add(double[] values, string resource, double amount)
    {
        var i = GoodIndex(resource);
        if (i >= 0) values[i] += amount;
    }
}

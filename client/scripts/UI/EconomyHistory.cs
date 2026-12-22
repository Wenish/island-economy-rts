using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI;

/// <summary>DD-064: client-side history for the statistics window (presentation only, never saved). Every
/// <see cref="SampleSeconds"/> of game time it records, per own settlement and good, the estimated production and
/// consumption rate (recipe rate × rolling utilization of each building, residents' good needs) and the stock, plus
/// the treasury and the income/expenses since the previous sample. Keeps the last <see cref="Capacity"/> samples.</summary>
public sealed class EconomyHistory
{
    public const double SampleSeconds = 10;
    public const int Capacity = 180; // 30 minutes

    public sealed class SettlementSample
    {
        public required double[] Production, Consumption, Stock;
    }

    public sealed class Sample
    {
        public long Tick;
        public int Treasury;
        public double IncomePerMinute, ExpensesPerMinute;
        public readonly SortedDictionary<int, SettlementSample> Settlements = new();
    }

    private readonly List<Sample> _samples = new();
    private long _nextTick = -1, _lastTick = -1;
    private double _lastIncome, _lastExpenses;
    private long _lastFinanceTick = -1;

    public IReadOnlyList<Sample> Samples => _samples;
    public IReadOnlyList<ResourceDefinition> Goods { get; private set; } = [];

    /// <summary>Called every frame; samples when enough game time passed (nothing while paused).</summary>
    public void Update(GameSimulation sim, int playerId)
    {
        var tick = sim.CurrentTick;
        if (tick < _lastTick) Reset(); // a save was loaded
        _lastTick = tick;
        if (_nextTick >= 0 && tick < _nextTick) return;
        _nextTick = tick + SimTime.SecondsToTicks(SampleSeconds);
        Goods = sim.Content.Goods;
        TakeSample(sim, playerId, tick);
    }

    private void Reset()
    {
        _samples.Clear();
        _nextTick = -1;
        _lastFinanceTick = -1;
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

    private void TakeSample(GameSimulation sim, int playerId, long tick)
    {
        if (!sim.State.Players.TryGetValue(playerId, out var player)) return;
        var sample = new Sample { Tick = tick, Treasury = player.Treasury };
        var life = player.Finance.Lifetime;
        if (_lastFinanceTick >= 0 && tick > _lastFinanceTick)
        {
            var minutes = SimTime.TicksToSeconds(tick - _lastFinanceTick) / 60.0;
            sample.IncomePerMinute = (life.Income - _lastIncome) / minutes;
            sample.ExpensesPerMinute = (life.Expenses - _lastExpenses) / minutes;
        }
        _lastIncome = life.Income;
        _lastExpenses = life.Expenses;
        _lastFinanceTick = tick;

        var n = Goods.Count;
        foreach (var s in sim.State.Settlements.Values)
        {
            if (s.OwnerId != playerId) continue;
            var entry = new SettlementSample { Production = new double[n], Consumption = new double[n], Stock = new double[n] };
            for (var i = 0; i < n; i++) entry.Stock[i] = s.GetAmount(Goods[i].Id);
            sample.Settlements[s.Id] = entry;
        }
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

using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>Why a residence cannot upgrade right now (UI shows the missing requirements).</summary>
[Flags]
public enum UpgradeBlockers
{
    None = 0,
    NotResidence = 1,
    UnderConstruction = 2,
    MaxTier = 4,
    NotEnoughResidents = 8,
    LowHappiness = 16,
    NeedsUnmet = 32,
    MissingGoods = 64,
    InsufficientFunds = 128,
    /// <summary>DD-055: the settlement's building material is locked and the upgrade costs goods.</summary>
    MaterialLocked = 256,
}

/// <summary>Population rules (GDD §5–6, scope "Population"). Aggregated per residence (§28.9).
/// <list type="bullet">
/// <item>Goods needs (DD-033): goods reach a residence only through a Marketplace, i.e. a residence is supplied
/// only while it is covered (service rule below) by a building providing balance.goodsSupplyServiceId. The
/// Trading Post and storage extensions only store goods. Every population interval each settlement consumes the
/// demand of its supplied residences (residents × rate × interval) from the island inventory. Supply ratio per
/// good = min(1, available / supplied demand); residences carry fractional consumption in
/// <c>ConsumptionRemainder</c>. Unsupplied residences consume nothing and their goods satisfaction is 0, exactly
/// as if the goods were missing.</item>
/// <item>Either-or goods needs (DD-040, <see cref="NeedDefinition.Targets"/>): served after the single-good demand
/// from what stock is left, alternatives in listed order (the first is used up before the next). Satisfaction =
/// covered share of the group demand, stored under the need key "a|b"; remainders per consumed good.</item>
/// <item>Service needs (coverage model): a residence is covered by a service when a completed, enabled,
/// road-connected building providing it (Marketplace, Chapel) belongs to the same settlement, shares a road
/// network with the residence (warehouse footprints count as network) and the Euclidean distance between the
/// footprint centres is ≤ its service radius.</item>
/// <item>Happiness (0–100) = tier base + Σ need weight × satisfaction + (default tax − tax rate) × balance
/// happinessPerPercent.</item>
/// <item>Growth: all growth needs met (satisfaction ≥ balance.needMetThreshold) and happiness ≥ tier minimum →
/// +growthPerInterval up to the maximum. Decline: growth needs unmet longer than the tier tolerance →
/// −declinePerInterval per interval, never below 1 resident.</item>
/// <item>Upgrade: residents ≥ minResidents, happiness ≥ minHappiness, all upgrade needs met, cost (coins from
/// the treasury, which must cover it, and goods from the island inventory). Manual command or auto-upgrade
/// (checked each interval). The building keeps its entity id and footprint; DefId/tier change in place.</item>
/// <item>Downgrade (DD-047): the entry requirements of a tier are the requiredForUpgrade needs of the tier that
/// upgrades into it. Services are checked by coverage; goods by this interval's satisfaction (an either-or need is
/// met if its group or any alternative is met); a good the current tier does not consume at all is not checked
/// (aristocrats need no cloth, DD-046). While any entry requirement is unmet, <c>UnmetEntryTicks</c> grows by the
/// interval; once it exceeds the tier's downgradeToleranceSeconds the residence drops one tier in place (same
/// entity id, residents clamped to the lower maximum, no refund). Meeting all entry requirements resets the timer.
/// The lowest tier never downgrades.</item>
/// <item>Plague (DD-049, <see cref="PlagueRules"/>): an infected residence gets −plagueHappinessPenalty happiness,
/// does not grow and loses ceil(residents × plagueResidentLossFraction) per interval, never below 1 resident.</item>
/// <item>Emigration and decay (DD-059, <see cref="UpdateEmigrationAndDecay"/>): happiness below the threshold for
/// emigrationDelaySeconds makes residents leave each interval, down to 0; an empty residence decays to a ruin after
/// residenceDecaySeconds. Infected residences and settlements without a completed Marketplace are exempt.</item>
/// </list></summary>
public static class PopulationRules
{
    /// <summary>Residents of all of the player's residences (unlocks, taxes and victory count only these).</summary>
    public static int PlayerResidents(GameSimulation sim, int playerId)
    {
        var total = 0;
        foreach (var b in sim.State.Buildings.Values)
            if (b.OwnerId == playerId && b.Residence is { } r) total += r.Residents;
        return total;
    }

    /// <summary>DD-032: workers of the player's completed buildings (disabled ones included). A pure count for
    /// display; it does not affect production.</summary>
    public static int PlayerWorkers(GameSimulation sim, int playerId)
    {
        var total = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != playerId || b.Construction != ConstructionState.Completed || b.IsRuin) continue; // DD-049
            if (sim.Content.FindBuilding(b.DefId) is { } def) total += def.Workers;
        }
        return total;
    }

    /// <summary>DD-032: displayed total population = residents + workers.</summary>
    public static int PlayerTotalPopulation(GameSimulation sim, int playerId) =>
        PlayerResidents(sim, playerId) + PlayerWorkers(sim, playerId);

    /// <summary>DD-033: true if goods can reach the residence (covered by a goods supply service, the Marketplace).</summary>
    public static bool IsGoodsSupplied(GameSimulation sim, BuildingState residence) =>
        IsCovered(sim, residence, sim.Content.Balance.GoodsSupplyServiceId);

    public static bool IsNeedMet(GameSimulation sim, ResidenceState r, string target) =>
        r.NeedSatisfaction.TryGetValue(target, out var v) && v >= sim.Content.Balance.NeedMetThreshold;

    /// <summary>True if the residence is covered by the given service (see class summary).</summary>
    public static bool IsCovered(GameSimulation sim, BuildingState residence, string serviceId) =>
        IsCovered(sim, residence, serviceId, sim.State.Buildings.Values);

    /// <summary>Coverage check against a pre-filtered candidate set (e.g. the settlement's service buildings,
    /// in ascending id). Candidates of other settlements or services are ignored, so any superset works.</summary>
    public static bool IsCovered(GameSimulation sim, BuildingState residence, string serviceId, IEnumerable<BuildingState> candidates)
    {
        var resDef = sim.Content.FindBuilding(residence.DefId);
        if (resDef is null) return false;
        var (rw, rh) = EconomyUtil.Size(resDef, residence);
        var rcx2 = 2 * residence.Origin.X + rw;
        var rcy2 = 2 * residence.Origin.Y + rh;
        foreach (var s in candidates)
        {
            if (s.SettlementId != residence.SettlementId || s.Construction != ConstructionState.Completed || !s.Enabled || s.IsRuin) continue;
            var def = sim.Content.FindBuilding(s.DefId);
            if (def is null || !def.ProvidesService(serviceId)) continue;
            if (def.RequiresRoad && !s.IsRoadConnected) continue;
            var (w, h) = EconomyUtil.Size(def, s);
            // Doubled integer coordinates (exact): centre*2 = 2*origin + size.
            long dx = 2 * s.Origin.X + w - rcx2;
            long dy = 2 * s.Origin.Y + h - rcy2;
            long r2 = 4L * def.ServiceRadius * def.ServiceRadius;
            if (dx * dx + dy * dy > r2) continue;
            if (EconomyUtil.ShareNetwork(sim, def, s, resDef, residence)) return true;
        }
        return false;
    }

    /// <summary>Upgrade requirements that are not met (None = can upgrade now).</summary>
    public static UpgradeBlockers GetUpgradeBlockers(GameSimulation sim, BuildingState b)
    {
        var r = b.Residence;
        if (r is null) return UpgradeBlockers.NotResidence;
        if (b.Construction != ConstructionState.Completed) return UpgradeBlockers.UnderConstruction;
        if (b.IsRuin) return UpgradeBlockers.MaxTier; // DD-049: a ruin can only be demolished
        var tier = sim.Content.FindTier(r.TierId);
        if (tier?.Upgrade is null || tier.UpgradeToTierId is null) return UpgradeBlockers.MaxTier;
        var blockers = UpgradeBlockers.None;
        if (r.Residents < tier.Upgrade.MinResidents) blockers |= UpgradeBlockers.NotEnoughResidents;
        if (r.Happiness < tier.Upgrade.MinHappiness) blockers |= UpgradeBlockers.LowHappiness;
        foreach (var need in tier.Needs)
            if (need.RequiredForUpgrade && !IsNeedMet(sim, r, need.Target)) { blockers |= UpgradeBlockers.NeedsUnmet; break; }
        var cost = tier.Upgrade.Cost;
        if (sim.State.Players.TryGetValue(b.OwnerId, out var player) && player.Treasury < cost.Coins) blockers |= UpgradeBlockers.InsufficientFunds;
        if (sim.State.Settlements.TryGetValue(b.SettlementId, out var settlement))
        {
            if (settlement.BuildingMaterialLocked && cost.Goods.Count > 0) blockers |= UpgradeBlockers.MaterialLocked;
            foreach (var g in cost.Goods)
                if (ConstructionRules.Available(settlement, g.Resource) < g.Amount) { blockers |= UpgradeBlockers.MissingGoods; break; }
        }
        else blockers |= UpgradeBlockers.MissingGoods;
        return blockers;
    }

    /// <summary>Upgrades in place (validated before): pays the cost, swaps definition + tier, keeps id.</summary>
    public static void Upgrade(GameSimulation sim, BuildingState b)
    {
        var r = b.Residence!;
        var tier = sim.Content.GetTier(r.TierId);
        var next = sim.Content.GetTier(tier.UpgradeToTierId!);
        var nextDef = sim.Content.GetBuilding(next.ResidenceBuildingId);
        var settlement = sim.State.Settlements[b.SettlementId];
        ConstructionRules.PayCost(sim, b.OwnerId, settlement, tier.Upgrade!.Cost);

        b.DefId = nextDef.Id;
        r.TierId = next.Id;
        r.MaxResidents = next.MaxResidentsPerResidence;
        r.Residents = Math.Min(r.MaxResidents, Math.Max(r.Residents, next.InitialResidents));
        r.UnmetNeedsTicks = 0;
        r.UnmetEntryTicks = 0;
        r.UpgradeEligible = false;
        r.NeedSatisfaction.Clear();
        r.ConsumptionRemainder.Clear();
        sim.Grid.BuildingConditionChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ResidenceUpgraded, b.OwnerId) { EntityId = b.Id, Message = nextDef.Id });
    }

    /// <summary>DD-047: the tier that upgrades into <paramref name="tierId"/> (null for the lowest tier).</summary>
    public static PopulationTierDefinition? PreviousTier(GameSimulation sim, string tierId)
    {
        foreach (var t in sim.Content.Tiers)
            if (t.UpgradeToTierId == tierId) return t;
        return null;
    }

    /// <summary>DD-047: true if all entry requirements of the residence's current tier are met (see class summary).
    /// Uses the need satisfaction of the last population interval; services within <paramref name="services"/>.</summary>
    public static bool EntryRequirementsMet(GameSimulation sim, BuildingState b, PopulationTierDefinition previous, IEnumerable<BuildingState> services)
    {
        var r = b.Residence!;
        var threshold = sim.Content.Balance.NeedMetThreshold;
        foreach (var need in previous.Needs)
        {
            if (!need.RequiredForUpgrade) continue;
            if (need.Kind == NeedKind.Service)
            {
                var covered = r.NeedSatisfaction.TryGetValue(need.Target, out var v) ? v >= threshold : IsCovered(sim, b, need.Target, services);
                if (!covered) return false;
                continue;
            }
            if (r.NeedSatisfaction.TryGetValue(need.Target, out var sat))
            {
                if (sat < threshold) return false;
                continue;
            }
            if (!need.IsEitherOr) continue; // good not consumed by the current tier: not checked
            var tracked = false;
            var met = false;
            foreach (var alt in need.Targets)
            {
                if (!r.NeedSatisfaction.TryGetValue(alt, out var altSat)) continue;
                tracked = true;
                if (altSat >= threshold) { met = true; break; }
            }
            if (tracked && !met) return false;
        }
        return true;
    }

    /// <summary>DD-047: drops the residence one tier in place (keeps id; residents clamped; no refund).</summary>
    public static void Downgrade(GameSimulation sim, BuildingState b, PopulationTierDefinition previous)
    {
        var r = b.Residence!;
        var prevDef = sim.Content.GetBuilding(previous.ResidenceBuildingId);
        b.DefId = prevDef.Id;
        r.TierId = previous.Id;
        r.MaxResidents = previous.MaxResidentsPerResidence;
        r.Residents = Math.Min(r.Residents, r.MaxResidents);
        r.UnmetNeedsTicks = 0;
        r.UnmetEntryTicks = 0;
        r.UpgradeEligible = false;
        r.NeedSatisfaction.Clear();
        r.ConsumptionRemainder.Clear();
        sim.Grid.BuildingConditionChanged();
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ResidenceDowngraded, b.OwnerId) { EntityId = b.Id, Message = prevDef.Id });
    }

    /// <summary>Same footprint required for an in-place upgrade.</summary>
    public static bool UpgradeKeepsFootprint(GameSimulation sim, BuildingState b)
    {
        var tier = sim.Content.FindTier(b.Residence?.TierId ?? "");
        if (tier?.UpgradeToTierId is null) return false;
        var next = sim.Content.FindTier(tier.UpgradeToTierId);
        var from = sim.Content.FindBuilding(b.DefId);
        var to = next is null ? null : sim.Content.FindBuilding(next.ResidenceBuildingId);
        return from is not null && to is not null && from.Footprint == to.Footprint;
    }

    /// <summary>DD-059: residents leaving per interval from a residence with <paramref name="residents"/>.</summary>
    public static int EmigrationLoss(GameSimulation sim, int residents)
    {
        if (residents <= 0) return 0;
        var fraction = sim.Content.Balance.EmigrationFractionPerInterval;
        return Math.Min(residents, Math.Max(1, (int)Math.Ceiling(residents * fraction)));
    }

    /// <summary>DD-059: true while residents of the residence emigrate (unhappy longer than the delay).</summary>
    public static bool IsEmigrating(GameSimulation sim, ResidenceState r) =>
        r.UnhappyTicks > 0 && r.UnhappyTicks >= SimTime.SecondsToTicks(sim.Content.Balance.EmigrationDelaySeconds);

    /// <summary>DD-059: true if a completed goods supply building (Marketplace, disabled ones included) of the
    /// settlement is among <paramref name="candidates"/>. Until then the settlement is still being founded and nobody
    /// emigrates.</summary>
    public static bool HasGoodsSupply(GameSimulation sim, int settlementId, IEnumerable<BuildingState> candidates)
    {
        var service = sim.Content.Balance.GoodsSupplyServiceId;
        foreach (var s in candidates)
            if (s.SettlementId == settlementId && s.Construction == ConstructionState.Completed && !s.IsRuin
                && sim.Content.FindBuilding(s.DefId)?.ServiceId == service) return true;
        return false;
    }

    /// <summary>DD-059: seconds until an empty residence decays (null if it is not decaying).</summary>
    public static double? DecaySecondsLeft(GameSimulation sim, BuildingState b)
    {
        if (b.IsRuin || b.Residence is not { Residents: 0, PlagueTicks: 0 } r || b.Construction != ConstructionState.Completed) return null;
        var left = SimTime.SecondsToTicks(sim.Content.Balance.ResidenceDecaySeconds) - r.EmptyTicks;
        return Math.Max(0, left) / (double)SimConstants.TicksPerSecond;
    }

    /// <summary>DD-059 emigration and decay, once per population interval after growth, decline and plague.
    /// Happiness below the threshold accumulates <see cref="ResidenceState.UnhappyTicks"/>; once it reaches the delay,
    /// <see cref="EmigrationLoss"/> residents leave each interval, down to 0. A residence that was already empty at
    /// the start of the interval and still is accumulates <see cref="ResidenceState.EmptyTicks"/> and becomes a ruin
    /// after residenceDecaySeconds. Infected residences (DD-049) are exempt: both timers pause. Residences of a
    /// <paramref name="founding"/> settlement (no completed goods supply building yet, see <see cref="HasGoodsSupply"/>)
    /// do not emigrate. Returns true if the residence decayed.</summary>
    internal static bool UpdateEmigrationAndDecay(GameSimulation sim, BuildingState b, int intervalTicks, bool wasEmpty, bool founding)
    {
        var r = b.Residence!;
        var balance = sim.Content.Balance;
        if (r.PlagueTicks > 0) return false;
        if (founding) r.UnhappyTicks = 0;
        else if (r.Happiness < balance.EmigrationHappinessThreshold)
        {
            r.UnhappyTicks += intervalTicks;
            if (IsEmigrating(sim, r) && EmigrationLoss(sim, r.Residents) is var loss and > 0)
            {
                r.Residents -= loss;
                sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ResidentsEmigrated, b.OwnerId) { EntityId = b.Id, Value = loss, Message = b.DefId });
            }
        }
        else r.UnhappyTicks = 0;

        if (r.Residents > 0 || !wasEmpty)
        {
            r.EmptyTicks = 0;
            return false;
        }
        r.EmptyTicks += intervalTicks;
        if (r.EmptyTicks < SimTime.SecondsToTicks(balance.ResidenceDecaySeconds)) return false;
        FireRules.MakeRuin(sim, b);
        sim.Emit(new SimEvent(sim.State.Tick, SimEventType.ResidenceDecayed, b.OwnerId) { EntityId = b.Id, Message = b.DefId });
        return true;
    }

    /// <summary>Happiness change from the tier's tax rate (positive below default).</summary>
    public static double TaxHappiness(GameSimulation sim, PlayerState? player, string tierId)
    {
        var tax = sim.Content.Balance.TaxRate;
        var rate = player is not null && player.TaxRates.TryGetValue(tierId, out var p) ? p : tax.DefaultPercent;
        var happiness = (tax.DefaultPercent - rate) * tax.HappinessPerPercent;
        // DD-063: palace/cathedral tax tolerance only cancels a penalty, it never adds happiness.
        if (happiness < 0 && player is not null) happiness = Math.Min(0, happiness + MonumentRules.TaxToleranceBonus(sim, player, tierId));
        return happiness;
    }
}

/// <summary>Pipeline step 5: population (every balance.populationIntervalSeconds). Rules: <see cref="PopulationRules"/>.
/// Settlements in ascending id, residences in ascending id.</summary>
public sealed class PopulationSystem : ISimulationSystem
{
    private readonly List<BuildingState> _residences = [];
    // Per-interval buckets (one pass over all buildings instead of one pass per settlement and per residence):
    // settlement id → completed residences / service providers, each in building iteration (ascending id) order.
    private readonly Dictionary<int, List<BuildingState>> _residencesBySettlement = [];
    private readonly Dictionary<int, List<BuildingState>> _servicesBySettlement = [];
    private readonly List<BuildingState> _services = [];
    // DD-033: per residence in _residences (same index), covered by the goods supply service.
    private readonly List<bool> _supplied = [];
    private static readonly List<BuildingState> Empty = [];
    /// <summary>Working provider of a service: centre and radius in doubled tiles and the road networks it touches.</summary>
    private readonly record struct Provider(int X2, int Y2, long RadiusSquared, int[] Networks);
    // Coverage is asked per residence and need. Same rule as PopulationRules.IsCovered, prepared once per settlement.
    private readonly Dictionary<string, List<Provider>> _providers = new(StringComparer.Ordinal);
    private readonly List<int> _networks = [];
    private readonly SortedStringMap<double> _demand = new();
    private readonly SortedStringMap<double> _ratio = new();
    private readonly SortedStringMap<int> _consumed = new();
    // DD-040 either-or needs, keyed by need key ("a|b"): demand of the supplied residences, alternatives, the share
    // of the demand each alternative covers (same order as the alternatives) and the summed supply ratio.
    private readonly SortedStringMap<double> _groupDemand = new();
    private readonly SortedStringMap<IReadOnlyList<string>> _groupAlternatives = new();
    private readonly SortedStringMap<double[]> _groupShares = new();
    private readonly SortedStringMap<double> _groupRatio = new();
    // Stock per good left after the single-good demand (and earlier either-or groups) is served.
    private readonly SortedStringMap<double> _left = new();

    public string Name => "Population";

    public void Update(GameSimulation sim)
    {
        var interval = SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds);
        if (!SimTime.IsDue(sim.State.Tick, interval)) return;
        foreach (var list in _residencesBySettlement.Values) list.Clear();
        foreach (var list in _servicesBySettlement.Values) list.Clear();
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.Residence is not null)
            {
                // DD-049: ruins have no residents and neither grow nor upgrade.
                if (b.Construction == ConstructionState.Completed && !b.IsRuin) Bucket(_residencesBySettlement, b.SettlementId).Add(b);
            }
            else if (!b.IsRuin && sim.Content.FindBuilding(b.DefId) is { ServiceId: not null })
                Bucket(_servicesBySettlement, b.SettlementId).Add(b);
        }
        MonumentRules.PruneTaxTolerances(sim);
        foreach (var settlement in sim.State.Settlements.Values) UpdateSettlement(sim, settlement, interval);
        MonumentRules.UpdateMonumentProgress(sim, interval);
    }

    /// <summary>DD-040: serves each either-or group (ordinal key order) from the stock left after the single-good
    /// demand, taking from the alternatives in listed order. Share[a] = part of the group demand covered by
    /// alternative a; ratio = Σ shares (≤ 1).</summary>
    private void AllocateEitherOr(SettlementState settlement)
    {
        _groupShares.Clear();
        _groupRatio.Clear();
        foreach (var (key, demand) in _groupDemand)
        {
            var alternatives = _groupAlternatives[key];
            var shares = new double[alternatives.Count];
            var remaining = demand;
            var ratio = 0.0;
            for (var a = 0; a < alternatives.Count; a++)
            {
                var good = alternatives[a];
                if (!_left.TryGetValue(good, out var left)) _left[good] = left = ConstructionRules.Available(settlement, good);
                if (demand <= 0)
                {
                    if (left > 0) ratio = 1.0;
                    continue;
                }
                var take = Math.Min(remaining, left);
                if (take <= 0) continue;
                shares[a] = take / demand;
                remaining -= take;
                _left[good] = left - take;
                ratio += shares[a];
            }
            _groupShares[key] = shares;
            _groupRatio[key] = Math.Min(1.0, ratio);
        }
    }

    private int _x2, _y2;

    /// <summary>Sets the residence that <see cref="Covers"/> asks about.</summary>
    private void Locate(GameSimulation sim, BuildingState residence)
    {
        var def = sim.Content.GetBuilding(residence.DefId);
        var (w, h) = EconomyUtil.Size(def, residence);
        (_x2, _y2) = (2 * residence.Origin.X + w, 2 * residence.Origin.Y + h);
        EconomyUtil.CollectNetworks(sim, def, residence, _networks);
    }

    /// <summary>Whether the service reaches the residence.</summary>
    private bool Covers(string service)
    {
        foreach (var p in Providers(service))
        {
            long dx = p.X2 - _x2, dy = p.Y2 - _y2;
            if (dx * dx + dy * dy > p.RadiusSquared) continue;
            foreach (var n in p.Networks)
                if (_networks.Contains(n)) return true;
        }
        return false;
    }

    private List<Provider> Providers(string service)
    {
        if (!_providers.TryGetValue(service, out var list)) _providers[service] = list = [];
        return list;
    }

    private static List<BuildingState> Bucket(Dictionary<int, List<BuildingState>> buckets, int settlementId)
    {
        if (!buckets.TryGetValue(settlementId, out var list)) buckets[settlementId] = list = [];
        return list;
    }

    private void UpdateSettlement(GameSimulation sim, SettlementState settlement, int intervalTicks)
    {
        var content = sim.Content;
        var minutes = intervalTicks / (double)SimConstants.TicksPerMinute;
        _residences.Clear();
        _residences.AddRange(_residencesBySettlement.GetValueOrDefault(settlement.Id) ?? Empty);
        if (_residences.Count == 0) return;
        _services.Clear();
        _services.AddRange(_servicesBySettlement.GetValueOrDefault(settlement.Id) ?? Empty);
        foreach (var list in _providers.Values) list.Clear();
        foreach (var s in _services)
        {
            if (s.Construction != ConstructionState.Completed || !s.Enabled) continue;
            var def = content.GetBuilding(s.DefId);
            if (def.RequiresRoad && !s.IsRoadConnected) continue;
            EconomyUtil.CollectNetworks(sim, def, s, _networks);
            var (w, h) = EconomyUtil.Size(def, s);
            var provider = new Provider(2 * s.Origin.X + w, 2 * s.Origin.Y + h, 4L * def.ServiceRadius * def.ServiceRadius, _networks.ToArray());
            Providers(def.ServiceId!).Add(provider);
            foreach (var extra in def.ExtraServiceIds)
                if (extra != def.ServiceId) Providers(extra).Add(provider);
        }

        // 1. Goods access (DD-033), demand per good of the supplied residences and settlement-wide supply ratio.
        _supplied.Clear();
        var supplyService = content.Balance.GoodsSupplyServiceId;
        // DD-069/DD-083: pirate and native huts take their goods straight from the faction stock (no marketplace).
        var faction = SimConstants.IsPirate(settlement.OwnerId) || SimConstants.IsNative(settlement.OwnerId);
        foreach (var b in _residences)
        {
            if (faction)
            {
                _supplied.Add(true);
                continue;
            }
            Locate(sim, b);
            _supplied.Add(Covers(supplyService));
        }
        _demand.Clear();
        _groupDemand.Clear();
        _groupAlternatives.Clear();
        for (var i = 0; i < _residences.Count; i++)
        {
            if (!_supplied[i]) continue;
            var b = _residences[i];
            var tier = content.GetTier(b.Residence!.TierId);
            foreach (var need in tier.Needs)
            {
                if (need.Kind != NeedKind.Good) continue;
                var demand = b.Residence.Residents * need.ConsumptionPerResidentPerMinute * minutes;
                if (need.IsEitherOr)
                {
                    _groupDemand[need.Target] = _groupDemand.GetOrDefault(need.Target) + demand;
                    _groupAlternatives[need.Target] = need.Targets;
                }
                else _demand[need.Target] = _demand.GetOrDefault(need.Target) + demand;
            }
        }
        _ratio.Clear();
        _left.Clear();
        foreach (var (good, demand) in _demand)
        {
            var available = ConstructionRules.Available(settlement, good);
            _ratio[good] = demand > 0 ? Math.Min(1.0, available / demand) : available > 0 ? 1.0 : 0.0;
            _left[good] = Math.Max(0.0, available - demand);
        }
        AllocateEitherOr(settlement);

        // 2. Consumption, needs, happiness, growth/decline per residence.
        _consumed.Clear();
        sim.State.Players.TryGetValue(settlement.OwnerId, out var player);
        var founding = !faction && !PopulationRules.HasGoodsSupply(sim, settlement.Id, _services);
        for (var i = 0; i < _residences.Count; i++)
        {
            var b = _residences[i];
            var supplied = _supplied[i];
            var r = b.Residence!;
            var wasEmpty = r.Residents == 0;
            var tier = content.GetTier(r.TierId);
            Locate(sim, b);
            double happiness = tier.BaseHappiness + PopulationRules.TaxHappiness(sim, player, tier.Id);
            var growthNeedsMet = true;
            foreach (var need in tier.Needs)
            {
                double satisfaction;
                if (need.IsEitherOr)
                {
                    // Supplied residences always contributed demand to their group, so shares exist for them.
                    double[]? shares = null;
                    var groupSupplied = supplied && _groupShares.TryGetValue(need.Target, out shares);
                    satisfaction = groupSupplied ? _groupRatio.GetOrDefault(need.Target) : 0.0;
                    for (var a = 0; a < need.Targets.Count; a++)
                    {
                        var good = need.Targets[a];
                        var owed = r.ConsumptionRemainder.GetOrDefault(good) + (groupSupplied ? r.Residents * need.ConsumptionPerResidentPerMinute * minutes * shares![a] : 0.0);
                        var whole = (int)Math.Floor(owed);
                        r.ConsumptionRemainder[good] = owed - whole;
                        if (whole > 0) _consumed[good] = _consumed.GetOrDefault(good) + whole;
                    }
                }
                else if (need.Kind == NeedKind.Good)
                {
                    satisfaction = supplied ? _ratio.GetOrDefault(need.Target) : 0.0;
                    var owed = r.ConsumptionRemainder.GetOrDefault(need.Target) + r.Residents * need.ConsumptionPerResidentPerMinute * minutes * satisfaction;
                    var whole = (int)Math.Floor(owed);
                    r.ConsumptionRemainder[need.Target] = owed - whole;
                    if (whole > 0) _consumed[need.Target] = _consumed.GetOrDefault(need.Target) + whole;
                }
                else
                {
                    satisfaction = Covers(need.Target) ? 1.0 : 0.0;
                }
                r.NeedSatisfaction[need.Target] = satisfaction;
                happiness += need.HappinessWeight * satisfaction;
                if (need.RequiredForGrowth && satisfaction < content.Balance.NeedMetThreshold) growthNeedsMet = false;
            }
            // DD-049: plague lowers happiness, stops growth and costs residents (see PlagueRules).
            var plague = r.PlagueTicks > 0;
            if (plague) happiness -= content.Balance.PlagueHappinessPenalty;
            r.Happiness = Math.Clamp((int)Math.Round(happiness, MidpointRounding.AwayFromZero), 0, 100);

            if (growthNeedsMet)
            {
                r.UnmetNeedsTicks = 0;
                if (!plague && r.Happiness >= tier.MinHappinessForGrowth && r.Residents < r.MaxResidents)
                    r.Residents = Math.Min(r.MaxResidents, r.Residents + tier.GrowthPerInterval);
            }
            else
            {
                r.UnmetNeedsTicks += intervalTicks;
                if (r.UnmetNeedsTicks > SimTime.SecondsToTicks(tier.DeclineToleranceSeconds) && r.Residents > 1)
                    r.Residents = Math.Max(1, r.Residents - tier.DeclinePerInterval);
            }
            if (plague) r.Residents -= PlagueRules.ResidentLoss(sim, r.Residents);

            if (PopulationRules.UpdateEmigrationAndDecay(sim, b, intervalTicks, wasEmpty, founding)) continue;

            // DD-047: downgrade after the entry requirements stayed unmet longer than the tolerance.
            if (PopulationRules.PreviousTier(sim, tier.Id) is { } previous)
            {
                if (PopulationRules.EntryRequirementsMet(sim, b, previous, _services)) r.UnmetEntryTicks = 0;
                else
                {
                    r.UnmetEntryTicks += intervalTicks;
                    if (r.UnmetEntryTicks > SimTime.SecondsToTicks(tier.DowngradeToleranceSeconds))
                        PopulationRules.Downgrade(sim, b, previous);
                }
            }
            else r.UnmetEntryTicks = 0;
        }

        // Remove consumed goods (capped by what is actually available; never negative).
        foreach (var (good, amount) in _consumed)
        {
            var take = Math.Min(amount, ConstructionRules.Available(settlement, good));
            if (take > 0) ConstructionRules.RemoveFromInventory(settlement, good, take);
        }

        // 3. Upgrade eligibility + auto-upgrade (ascending id; earlier residences get the materials first).
        foreach (var b in _residences)
        {
            var blockers = PopulationRules.GetUpgradeBlockers(sim, b);
            const UpgradeBlockers costBlockers = UpgradeBlockers.MissingGoods | UpgradeBlockers.InsufficientFunds | UpgradeBlockers.MaterialLocked;
            b.Residence!.UpgradeEligible = (blockers & ~costBlockers) == UpgradeBlockers.None;
            if (b.Residence.AutoUpgrade && blockers == UpgradeBlockers.None && PopulationRules.UpgradeKeepsFootprint(sim, b))
                PopulationRules.Upgrade(sim, b);
        }
    }
}

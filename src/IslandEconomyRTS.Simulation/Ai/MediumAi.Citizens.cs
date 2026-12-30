using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>WP-3 (AI economy): settlers → citizens. Cash crops from tiers.json (alcohol, spices or tobacco products),
/// grown at home where the island is fertile and on a colony chosen by the crops the home island lacks; the trade
/// route cargo follows the colony's crops; a supply gate decides which houses may upgrade; supply estimates count
/// the real pasture efficiency of sheep farms.</summary>
public sealed partial class MediumAi
{
    /// <summary>Highest tier order the AI plans for (aristocrats, order 4). Houses below it plan the goods of their next tier;
    /// upgrades beyond it stay off until its goods are produced (the gate finds no supply).</summary>
    public const int MaxPlannedTierOrder = 4;
    /// <summary>Planning cap while no citizens exist yet; it then follows the highest own resident tier.</summary>
    public const int BasePlannedTierOrder = 2;

    /// <summary>Tier order the AI plans up to: one above its highest own residence tier, between
    /// <see cref="BasePlannedTierOrder"/> and <see cref="MaxPlannedTierOrder"/>, so early play stays unchanged and
    /// higher tiers add their chains progressively.</summary>
    private static int PlanCap(GameSimulation sim, int ownerId, int maxTierOrder)
    {
        var highest = 0;
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.OwnerId != ownerId || b.IsRuin || b.Residence is not { } r || r.Residents <= 0) continue;
            if (sim.Content.FindTier(r.TierId) is { } tier && tier.Order > highest) highest = tier.Order;
        }
        var limit = Math.Min(MaxPlannedTierOrder, maxTierOrder);
        var cap = Math.Min(limit, Math.Clamp(highest + 1, BasePlannedTierOrder, MaxPlannedTierOrder));
        // Ratchet: a downgrade must not drop the chains the higher tier already needed.
        if (sim.State.AiStates.TryGetValue(ownerId, out var ai))
        {
            if (ai.Memory.TryGetValue("planCap", out var stored) && stored > cap) cap = Math.Min(limit, (int)stored);
            else ai.Memory["planCap"] = cap;
        }
        return cap;
    }

    internal int PlanCap() => PlanCap(_sim, _pid, TierLimit);

    private Census CensusOf(SettlementState s) => new(_sim, s, TierLimit);

    /// <summary>DD-133: highest tier order this difficulty upgrades to. DD-134: a goal of a higher tier lifts it.</summary>
    internal int TierLimit => _diff.MaxTierOrder >= MaxPlannedTierOrder ? _diff.MaxTierOrder : Math.Max(_diff.MaxTierOrder, GoalTierOrder);

    /// <summary>True if the difficulty stops below the highest tier the AI plans for.</summary>
    private bool TierCapped => TierLimit < MaxPlannedTierOrder;

    private bool AboveTierLimit(PopulationTierDefinition tier) => TierCapped && tier.Order > TierLimit;

    private bool NeededBelowTierLimit(string serviceId)
    {
        foreach (var tier in _sim.Content.Tiers)
        {
            if (tier.Order >= TierLimit) continue;
            foreach (var need in tier.Needs)
                if (need.Kind == NeedKind.Service && need.Target == serviceId) return true;
        }
        return false;
    }

    private int _cropGroupsCap;
    /// <summary>Sheep farms a settlement gets at most (poor pasture needs more farms per weaver).</summary>
    public const int MaxSheepFarms = SheepFarmsPerWeaver * MaxWeavers * 2;
    /// <summary>Share of its pasture minimum a new sheep farm's site needs (efficiency 0.5 or better).</summary>
    public const double MinPastureShare = 0.5;
    /// <summary>Stonemasons the home settlement gets at most (the second one only after a brick shortage).</summary>
    public const int MaxStonemasons = 2;
    /// <summary>Auto-upgrade switches (on or off) per decision.</summary>
    public const int MaxUpgradeTogglesPerDecision = 4;
    /// <summary>Further residences the home settlement may build once it has citizens.</summary>
    public const int CitizenExtraResidences = 6;
    /// <summary>The upgrade gate counts the stock of a good as this many minutes of extra supply.</summary>
    public const double UpgradeStockBufferMinutes = 60;
    /// <summary>A house already set to upgrade keeps its switch while the load stays within supply × this.</summary>
    public const double UpgradeKeepFactor = 1.1;
    /// <summary>Chain units (processors) a cash crop gets at least, before any house asks for it.</summary>
    public const double MinCropUnits = 0.5;

    /// <summary>One cash crop chain: the good, the chain head (processor or plantation) and where it is grown.</summary>
    private readonly record struct CropChoice(string Good, BuildingDefinition Head, int SettlementId);

    private List<string[]>? _cropGroups;
    private List<CropChoice>? _cropPlan;

    private double ClothPerWeaverRecipe =>
        AiEconomyModel.RatePerMinute(Def(AiContentIds.Weaver), AiContentIds.Cloth) * WeaverPlanningEfficiency;

    private bool RecentlyShort(string good, double seconds) =>
        _ai.Memory.TryGetValue("short:" + good, out var t) && Tick - t < SimTime.SecondsToTicks(seconds);

    /// <summary>Residences of the home settlement: <see cref="MaxHomeResidences"/>, plus
    /// <see cref="CitizenExtraResidences"/> once it has houses at <see cref="MaxPlannedTierOrder"/> or above.</summary>
    private int HomeResidenceCap(Census c)
    {
        // DD-133: a late expansion threshold needs room for that many houses of the first cloth tier.
        var cap = MaxHomeResidences;
        foreach (var tier in _sim.Content.Tiers)
        {
            if (tier.Order >= BasePlannedTierOrder && c.HappinessByTier.ContainsKey(tier.Id)) return Math.Max(cap, MaxHomeResidences + CitizenExtraResidences);
            if (tier.Order < BasePlannedTierOrder && tier.MaxResidentsPerResidence > 0 && ClothPerHouse(tier.Id) > 0)
                cap = Math.Max(cap, (_diff.SecondSettlementMinResidents + tier.MaxResidentsPerResidence - 1) / tier.MaxResidentsPerResidence);
        }
        return cap;
    }

    // ---------------------------------------------------------------- supply estimates

    /// <summary>The player's buildings (all settlements, no ruins) by definition id, in id order.</summary>
    private Dictionary<string, List<BuildingState>> OwnBuildingsByDef()
    {
        var own = new Dictionary<string, List<BuildingState>>(StringComparer.Ordinal);
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (b.OwnerId != _pid || b.IsRuin) continue;
            if (!own.TryGetValue(b.DefId, out var list)) own[b.DefId] = list = [];
            list.Add(b);
        }
        return own;
    }

    /// <summary>Goods per minute the player's producers of <paramref name="good"/> make in the AI's planning (all
    /// settlements; the trade route brings colony goods home). Buildings with a natural resource or a mine count their
    /// real efficiency (under construction: the efficiency at their site), others <see cref="ChainEfficiency"/>; a
    /// processor is capped by the supply of its non-material inputs.</summary>
    private double SupplyOf(string good, bool includeConstruction) =>
        Supply(OwnBuildingsByDef(), good, includeConstruction, 0);

    private double Supply(Dictionary<string, List<BuildingState>> own, string good, bool includeConstruction, int depth)
    {
        var total = 0.0;
        foreach (var def in Model.ProducersOf(good))
        {
            if (!own.TryGetValue(def.Id, out var list)) continue;
            var rate = AiEconomyModel.RatePerMinute(def, good);
            var cap = 0.0;
            foreach (var b in list)
            {
                var done = b.Construction == ConstructionState.Completed;
                if (!done && !includeConstruction) continue;
                cap += rate * PlanningEfficiency(def, b, done);
            }
            if (cap <= 0 || def.Recipe is not { } recipe || depth >= 4)
            {
                total += cap;
                continue;
            }
            foreach (var input in recipe.Inputs)
            {
                if (Model.IsMaterial(input.Resource)) continue;
                var inRate = AiEconomyModel.RatePerMinute(def, input.Resource, input: true);
                if (inRate > 0) cap = Math.Min(cap, Supply(own, input.Resource, includeConstruction, depth + 1) * rate / inRate);
            }
            total += cap;
        }
        return total;
    }

    private double PlanningEfficiency(BuildingDefinition def, BuildingState b, bool completed)
    {
        if (def.NaturalResource is null && def.Mining is null) return ChainEfficiency;
        if (MineRules.IsDepleted(_sim, def, b)) return 0;
        return completed ? b.Efficiency : ProductionRules.ComputeEfficiency(_sim, def, b);
    }

    /// <summary>Cloth per minute the sheep farms' wool makes (real pasture efficiency) at the weaver's recipe ratio,
    /// times <see cref="WeaverPlanningEfficiency"/>, without the weaver limit.</summary>
    private double WoolCloth(bool includeConstruction)
    {
        var weaver = Def(AiContentIds.Weaver);
        var woolIn = AiEconomyModel.RatePerMinute(weaver, AiContentIds.Wool, input: true);
        if (woolIn <= 0) return 0;
        return SupplyOf(AiContentIds.Wool, includeConstruction) * AiEconomyModel.RatePerMinute(weaver, AiContentIds.Cloth) / woolIn
            * WeaverPlanningEfficiency;
    }

    /// <summary>Cloth per minute in the AI's planning: weavers at <see cref="ClothPerWeaverRecipe"/>, capped by
    /// <see cref="WoolCloth"/>.</summary>
    private double ClothSupply(bool includeConstruction)
    {
        var weavers = 0;
        foreach (var b in _sim.State.Buildings.Values)
            if (b.OwnerId == _pid && b.DefId == AiContentIds.Weaver && !b.IsRuin
                && (includeConstruction || b.Construction == ConstructionState.Completed)) weavers++;
        return Math.Min(weavers * ClothPerWeaverRecipe, WoolCloth(includeConstruction));
    }

    // ---------------------------------------------------------------- cash crops and colony choice

    /// <summary>Upgrade goods of the tiers below <see cref="MaxPlannedTierOrder"/> (tiers.json, tier and need order)
    /// that only fertility-bound chains make: one entry per need, its alternatives in listed order (alcohol;
    /// spices or tobacco products). Food and cloth have chains without fertility and are planned elsewhere.</summary>
    private List<string[]> CropGroups
    {
        get
        {
            var cap = PlanCap();
            if (_cropGroups is null || _cropGroupsCap != cap)
            {
                _cropGroups = BuildCropGroups(cap);
                _cropGroupsCap = cap;
                _cropPlan = null;
                _missingCrops = null;
            }
            return _cropGroups;
        }
    }

    private List<string[]> BuildCropGroups(int cap)
    {
        var groups = new List<string[]>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tier in _sim.Content.Tiers)
        {
            if (tier.Order >= cap) continue;
            foreach (var need in tier.Needs)
            {
                if (need.Kind != NeedKind.Good || !need.RequiredForUpgrade) continue;
                var alternatives = need.IsEitherOr ? need.Targets.ToArray() : [need.Target];
                if (!seen.Add(string.Join("|", alternatives))) continue;
                if (alternatives.All(IsCropGood)) groups.Add(alternatives);
            }
        }
        return groups;
    }

    /// <summary>Chain heads of a good, then its producers without inputs (a vineyard, a spice plantation).</summary>
    private IEnumerable<BuildingDefinition> ProducerOptions(string good)
    {
        foreach (var head in Model.ChainHeadsOf(good)) yield return head;
        foreach (var d in Model.ProducersOf(good))
            if (d.Recipe is { Inputs.Count: 0 }) yield return d;
    }

    /// <summary>True if the good has producers and every one of them needs a fertile island somewhere in its chain.</summary>
    private bool IsCropGood(string good)
    {
        var any = false;
        foreach (var option in ProducerOptions(good))
        {
            any = true;
            if (!Model.ChainMembers(option).Any(d => d.RequiredFertility is not null || d.Mining is not null)) return false;
        }
        return any;
    }

    /// <summary>The first producer option of <paramref name="good"/> whose whole chain the island supports.</summary>
    private BuildingDefinition? OptionOn(IslandDefinition island, string good)
    {
        foreach (var option in ProducerOptions(good))
            if (Model.ChainMembers(option).All(d => AiEconomyModel.IslandSupports(island, d))) return option;
        return null;
    }

    private IslandDefinition? HomeIsland() =>
        Settlement(_ai.HomeSettlementId) is { } home ? _sim.Map.GetIsland(home.IslandId) : null;

    /// <summary>Where each crop group is grown: the first alternative supported by the home or an already selected
    /// production settlement, in stable founding order. Unlocks do not affect the choice.</summary>
    private List<CropChoice> CropPlan()
    {
        if (_cropPlan is not null) return _cropPlan;
        var plan = new List<CropChoice>();
        foreach (var group in CropGroups)
        {
            CropChoice? choice = null;
            foreach (var settlement in ProductionSettlements(includeHome: true))
            {
                if (_sim.Map.GetIsland(settlement.IslandId) is not { } island) continue;
                foreach (var good in group)
                    if (OptionOn(island, good) is { } head) { choice = new CropChoice(good, head, settlement.Id); break; }
                if (choice is not null) break;
            }
            if (choice is { } found) plan.Add(found);
        }
        // A saturated crop group is grown on every further production island that supports it as well.
        foreach (var group in CropGroups)
        {
            if (!_ai.Memory.ContainsKey(SaturatedKey(group))) continue;
            foreach (var settlement in ProductionSettlements(includeHome: true))
            {
                if (plan.Any(p => p.SettlementId == settlement.Id && group.Contains(p.Good))) continue;
                if (_sim.Map.GetIsland(settlement.IslandId) is not { } island) continue;
                foreach (var good in group)
                    if (OptionOn(island, good) is { } head) { plan.Add(new CropChoice(good, head, settlement.Id)); break; }
            }
        }
        return _cropPlan = plan;
    }

    private static string SaturatedKey(string[] group) => "saturated:" + group[0];

    /// <summary>Production settlements whose island grows one of the group's goods.</summary>
    private int GroupSettlements(string[] group) =>
        ProductionSettlements(includeHome: true).Count(s =>
            _sim.Map.GetIsland(s.IslandId) is { } island && group.Any(good => OptionOn(island, good) is not null));

    /// <summary>Coins above the reserve before a saturated crop group calls for a further production island.</summary>
    private const int SaturationCoins = 10000;
    /// <summary>Seconds a crop good's home stock must stay short before its group counts as saturated.</summary>
    private const double SaturationShortSeconds = 300;

    /// <summary>DD-052: a crop group is saturated when the home stock of its good has stayed short
    /// (<see cref="NeedLowKey"/>) for <see cref="SaturationShortSeconds"/>, a chain member found no site on every
    /// production island growing it and the treasury is well filled. It then counts as missing until one more
    /// production island grows it (the AI memory holds the island count at marking time).</summary>
    private void MarkSaturatedCropGroups()
    {
        if (SavingForWealth || _player.Treasury < _diff.ReserveCoins + SaturationCoins) return;
        foreach (var group in CropGroups)
        {
            var key = SaturatedKey(group);
            var count = GroupSettlements(group);
            if (count == 0 || _ai.Memory.TryGetValue(key, out var marked) && marked >= count) continue;
            if (!group.Any(good => _ai.Memory.TryGetValue(NeedLowKey(good), out var since)
                    && Tick - since >= SimTime.SecondsToTicks(SaturationShortSeconds))) continue;
            var crops = CropPlan().Where(crop => group.Contains(crop.Good)).ToList();
            if (crops.Count == 0 || !crops.All(crop => Settlement(crop.SettlementId) is { } s
                    && Model.ChainMembers(crop.Head).Any(d => SiteCoolingDown(s, d.Id)))) continue;
            _ai.Memory[key] = count;
            _cropPlan = null;
            _missingCrops = null;
            Log($"{string.Join("/", group)} short and no free site: planning a further production island.");
        }
    }

    /// <summary>Goods a production settlement makes for the home route.</summary>
    private List<string> ColonyGoods(SettlementState colony)
    {
        var goods = new List<string>();
        foreach (var crop in CropPlan())
        {
            if (crop.SettlementId != colony.Id) continue;
            if (!HeadAtHome(crop)) goods.Add(crop.Good);
            else
                foreach (var input in crop.Head.Recipe!.Inputs)
                    if (!goods.Contains(input.Resource)) goods.Add(input.Resource);
        }
        if (ToolChainSettlementId() == colony.Id && !goods.Contains(AiContentIds.Tools)) goods.Add(AiContentIds.Tools);
        return goods;
    }

    /// <summary>Colony ranking: crop groups the island can grow among those the home island cannot (all crop groups
    /// if home grows every one).</summary>
    private int ColonyCropScore(IslandDefinition island)
    {
        var missing = MissingCropGroups();
        var n = 0;
        foreach (var group in missing)
            if (group.Any(good => OptionOn(island, good) is not null)) n++;
        return n;
    }

    /// <summary>Crop groups none of the selected production islands can grow.</summary>
    private List<string[]> MissingCropGroups()
    {
        if (_missingCrops is not null) return _missingCrops;
        var islands = ProductionSettlements(includeHome: true)
            .Select(s => _sim.Map.GetIsland(s.IslandId)).Where(i => i is not null).Cast<IslandDefinition>().ToList();
        return _missingCrops = CropGroups
            .Where(g => !islands.Any(i => g.Any(good => OptionOn(i, good) is not null))
                || _ai.Memory.TryGetValue(SaturatedKey(g), out var marked) && GroupSettlements(g) <= marked).ToList();
    }

    /// <summary>Crop groups no production island grows at all (saturated groups left out).</summary>
    private int UngrownCropGroups()
    {
        var islands = ProductionSettlements(includeHome: true)
            .Select(s => _sim.Map.GetIsland(s.IslandId)).Where(i => i is not null).Cast<IslandDefinition>().ToList();
        return CropGroups.Count(g => !islands.Any(i => g.Any(good => OptionOn(i, good) is not null)));
    }

    private List<string[]>? _missingCrops;

    /// <summary>Chain units for a crop: the home town's planned demand (<see cref="Census.PlannedDemand"/>) over the
    /// head's rate at <see cref="ChainEfficiency"/>, at least <see cref="MinCropUnits"/>, at most
    /// <see cref="MaxChainHeads"/>.</summary>
    private static double CropUnits(Census home, CropChoice crop)
    {
        var rate = AiEconomyModel.RatePerMinute(crop.Head, crop.Good) * ChainEfficiency;
        if (rate <= 0) return 0;
        return Math.Min(MaxChainHeads, Math.Max(MinCropUnits, home.PlannedDemand.GetValueOrDefault(crop.Good) / rate));
    }

    /// <summary>Cargo instructions per route stop (route command validation).</summary>
    private const int MaxRouteInstructions = 8;
    /// <summary>Seconds between two cargo updates of an AI colony route.</summary>
    public const double RouteUpdateSeconds = 60;

    /// <summary>Supplies the home sends to a colony: good, load amount, stock kept at home, stock wanted at the colony.</summary>
    private static readonly (string Good, int Amount, int KeepAtHome, int Wanted)[] ColonySupplies =
    [
        (AiContentIds.Wood, 15, 30, 40),
        (AiContentIds.Tools, 5, 15, 20),
        (AiContentIds.Bricks, 10, 20, 30),
        (AiContentIds.Food, 15, 20, 40),
    ];

    /// <summary>DD-054: supplies the colony is short of (stock below what it wants, capped by its storage), lowest
    /// stock share first (ties: <see cref="ColonySupplies"/> order), at most <paramref name="slots"/>. A load with an
    /// amount keeps its cargo slot filled, so the supplies leave the slots the colony goods need free.</summary>
    private static List<(string Good, int Amount, int KeepAtHome, int Wanted)> NeededSupplies(SettlementState colony,
        IReadOnlyList<(string Good, int Amount, int KeepAtHome, int Wanted)> all, int slots)
    {
        var list = new List<((string Good, int Amount, int KeepAtHome, int Wanted) Supply, double Share, int Order)>();
        for (var i = 0; i < all.Count; i++)
        {
            var supply = all[i];
            var wanted = Math.Min(supply.Wanted, colony.Capacity - 5);
            if (wanted <= 0) continue;
            var stock = colony.GetAmount(supply.Good);
            if (stock >= wanted) continue;
            list.Add((supply with { Wanted = wanted }, stock / (double)wanted, i));
        }
        list.Sort((a, b) => a.Share != b.Share ? a.Share.CompareTo(b.Share) : a.Order.CompareTo(b.Order));
        return list.Take(Math.Max(0, slots)).Select(x => x.Supply).ToList();
    }

    /// <summary>Route stops of an AI colony route: the home unloads the colony goods and the supplies it no longer sends
    /// (leftovers), and loads the needed supplies (<see cref="NeededSupplies"/>, keeping a stock); the colony unloads
    /// the supplies (up to the stock it wants) and loads its goods.</summary>
    private List<RouteStopSpec> RouteStops(SettlementState home, SettlementState colony)
    {
        var city = IsCity(colony);
        var goods = city ? CityExports(colony, home) : ColonyGoods(colony);
        var cityNeeds = city ? CityGoods(colony) : [];
        var all = city ? CitySupplies(colony) : ColonySupplies.ToList();
        var ship = _sim.Content.GetShip(AiContentIds.Ship);
        var supplies = NeededSupplies(colony, all, Math.Max(1, ship.CargoSlots - goods.Count));
        // Leftovers the route's ships still carry are unloaded at home first (a stop holds few instructions), before the loads.
        var carried = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in _sim.State.Ships.Values)
            if (s.OwnerId == _pid && s.TradeRouteId != 0 && _sim.State.TradeRoutes.TryGetValue(s.TradeRouteId, out var r)
                && r.Stops.Any(st => st.TargetId == colony.Id) && r.Stops.Any(st => st.TargetId == home.Id))
                foreach (var supply in all)
                    if (s.CargoAmount(supply.Good) > 0) carried.Add(supply.Good);
        all = all.OrderBy(x => supplies.Any(y => y.Good == x.Good) ? 1 : carried.Contains(x.Good) ? 0 : 2).ToList();
        var homeStop = new List<CargoInstructionSpec>();
        var colonyStop = new List<CargoInstructionSpec>();
        foreach (var good in goods)
        {
            homeStop.Add(new CargoInstructionSpec(good, CargoAction.Unload));
            // One slot per good: a good the full home cannot take must not crowd out the others.
            colonyStop.Add(new CargoInstructionSpec(good, CargoAction.Load, ship.SlotCapacity,
                MinSourceStock: cityNeeds.Contains(good) ? CityGoodKeepAtHome : 0));
        }
        foreach (var supply in all)
        {
            if (goods.Contains(supply.Good) || homeStop.Count >= MaxRouteInstructions) continue;
            var chosen = supplies.FirstOrDefault(x => x.Good == supply.Good);
            if (chosen.Good is null)
            {
                homeStop.Add(new CargoInstructionSpec(supply.Good, CargoAction.Unload));
                continue;
            }
            homeStop.Add(new CargoInstructionSpec(supply.Good, CargoAction.Load, chosen.Amount, MinSourceStock: chosen.KeepAtHome));
            colonyStop.Add(new CargoInstructionSpec(supply.Good, CargoAction.Unload, MaxDestinationStock: chosen.Wanted));
        }
        return
        [
            new RouteStopSpec(RouteStopKind.Settlement, home.Id, homeStop),
            new RouteStopSpec(RouteStopKind.Settlement, colony.Id, colonyStop),
        ];
    }

    private static bool SameStops(TradeRouteState route, List<RouteStopSpec> stops)
    {
        if (route.Stops.Count != stops.Count) return false;
        for (var i = 0; i < stops.Count; i++)
        {
            var a = route.Stops[i];
            var b = stops[i];
            if (a.Kind != b.Kind || a.TargetId != b.TargetId || a.Instructions.Count != b.Instructions.Count) return false;
            for (var j = 0; j < b.Instructions.Count; j++)
            {
                var x = a.Instructions[j];
                var y = b.Instructions[j];
                if (x.Resource != y.Resource || x.Action != y.Action || x.Amount != y.Amount
                    || x.MinSourceStock != y.MinSourceStock || x.MaxDestinationStock != y.MaxDestinationStock) return false;
            }
        }
        return true;
    }

    /// <summary>The route's stops with every colony good added where it is missing (unload at the home stop, load at
    /// the colony stop); other instructions stay as they are (a player-made or scenario route keeps its cargo). Null
    /// if nothing is missing or the route lacks a home or colony stop.</summary>
    private List<RouteStopSpec>? MergedRouteStops(TradeRouteState route, SettlementState home, SettlementState colony)
    {
        if (!route.Stops.Any(st => st.Kind == RouteStopKind.Settlement && st.TargetId == home.Id)
            || !route.Stops.Any(st => st.Kind == RouteStopKind.Settlement && st.TargetId == colony.Id)) return null;
        var goods = ColonyGoods(colony);
        var changed = false;
        var result = new List<RouteStopSpec>(route.Stops.Count);
        foreach (var stop in route.Stops)
        {
            var instructions = stop.Instructions
                .Select(i => new CargoInstructionSpec(i.Resource, i.Action, i.Amount, i.MinSourceStock, i.MaxDestinationStock)).ToList();
            if (stop.Kind == RouteStopKind.Settlement && (stop.TargetId == home.Id || stop.TargetId == colony.Id))
            {
                var action = stop.TargetId == home.Id ? CargoAction.Unload : CargoAction.Load;
                foreach (var good in goods)
                {
                    if (instructions.Any(i => i.Resource == good)) continue;
                    instructions.Add(new CargoInstructionSpec(good, action));
                    changed = true;
                }
            }
            result.Add(new RouteStopSpec(stop.Kind, stop.TargetId, instructions));
        }
        return changed ? result : null;
    }

    // ---------------------------------------------------------------- upgrade gate

    /// <summary>True for the step into the first cloth tier (handled by <see cref="FirstStepUpgrades"/>).</summary>
    private bool IsFirstStep(PopulationTierDefinition from, PopulationTierDefinition to) =>
        ClothPerHouse(from.Id) <= 0 && ClothPerHouse(to.Id) > 0;

    private static double Consumption(PopulationTierDefinition tier, string good)
    {
        foreach (var need in tier.Needs)
            if (need.Kind == NeedKind.Good && need.Target == good) return need.ConsumptionPerResidentPerMinute * tier.MaxResidentsPerResidence;
        return 0;
    }

    private static void AddLoad(Dictionary<string, double> load, PopulationTierDefinition tier, double sign)
    {
        foreach (var need in tier.Needs)
            if (need.Kind == NeedKind.Good)
                load[need.Target] = load.GetValueOrDefault(need.Target) + sign * need.ConsumptionPerResidentPerMinute * tier.MaxResidentsPerResidence;
    }

    /// <summary>WP-3 generic upgrade gate for every step after the first cloth tier (settlers → citizens, and
    /// citizens → merchants, which finds no supply yet). Load = goods per minute every house needs when full at its
    /// tier (houses set to upgrade at the next tier). A house may upgrade while, for each good the next tier needs for
    /// growth and each upgrade good the house does not consume yet (one alternative of an either-or need is enough),
    /// production exists and load + the house's extra need ≤ production + stock / <see cref="UpgradeStockBufferMinutes"/>;
    /// it also needs every upgrade service covering it. Houses already switched on keep the switch up to
    /// <see cref="UpgradeKeepFactor"/> × production. Lowest id first; switches go on or off with normal commands.</summary>
    private void GateUpgrades(SettlementState home, Census c, Census? city, List<BuildingState> houses, int issued)
    {
        var content = _sim.Content;
        var load = new Dictionary<string, double>(StringComparer.Ordinal);
        var candidates = new List<(BuildingState B, PopulationTierDefinition From, PopulationTierDefinition To)>();
        foreach (var b in houses)
        {
            if (b.Residence is not { } r || content.FindTier(r.TierId) is not { } tier) continue;
            var next = tier.UpgradeToTierId is { } id ? content.FindTier(id) : null;
            var counted = tier;
            if (next is not null && IsFirstStep(tier, next))
            {
                if (r.AutoUpgrade) counted = next;
            }
            else if (next is not null && b.Construction == ConstructionState.Completed && tier.Upgrade is not null)
                candidates.Add((b, tier, next));
            AddLoad(load, counted, 1);
        }
        if (candidates.Count == 0) return;

        var production = new Dictionary<string, double>(StringComparer.Ordinal);
        double Production(string good)
        {
            if (production.TryGetValue(good, out var v)) return v;
            v = good == AiContentIds.Food ? FoodSupply(c) + (city is null ? 0 : FoodSupply(city)) : good == AiContentIds.Cloth ? ClothSupply(includeConstruction: false) : SupplyOf(good, false);
            return production[good] = v;
        }
        bool GoodFits(string good, PopulationTierDefinition from, PopulationTierDefinition to, double factor)
        {
            var p = Production(good) + TraderSupply(good);
            if (p <= 0) return false;
            var extra = Consumption(to, good) - Consumption(from, good);
            return load.GetValueOrDefault(good) + extra <= p * factor + ConstructionRules.Available(home, good) / UpgradeStockBufferMinutes;
        }
        string? limiting = null;
        bool Fits(PopulationTierDefinition from, PopulationTierDefinition to, double factor)
        {
            foreach (var need in to.Needs)
                if (need.Kind == NeedKind.Good && !need.IsEitherOr && need.RequiredForGrowth && need.ConsumptionPerResidentPerMinute > 0
                    && !GoodFits(need.Target, from, to, factor))
                {
                    limiting = need.Target;
                    return false;
                }
            foreach (var need in from.Needs)
            {
                if (need.Kind != NeedKind.Good || !need.RequiredForUpgrade) continue;
                if (!need.IsEitherOr && Consumption(from, need.Target) > 0) continue;
                var alternatives = need.IsEitherOr ? need.Targets : [need.Target];
                if (alternatives.Any(a => GoodFits(a, from, to, factor))) continue;
                limiting = need.Target;
                return false;
            }
            return true;
        }
        bool ServicesReady(BuildingState b, PopulationTierDefinition from)
        {
            foreach (var need in from.Needs)
                if (need.Kind == NeedKind.Service && need.RequiredForUpgrade && !PopulationRules.IsNeedMet(_sim, b.Residence!, need.Target))
                {
                    limiting = need.Target + " coverage";
                    return false;
                }
            return true;
        }

        var want = new Dictionary<int, bool>();
        for (var pass = 0; pass < 2; pass++)
        {
            var keep = pass == 0;
            foreach (var (b, from, to) in candidates)
            {
                if (b.Residence!.AutoUpgrade != keep) continue;
                if (AboveTierLimit(to) || SavingForWealth)
                {
                    want[b.Id] = false;
                    continue;
                }
                var ok = Fits(from, to, keep ? UpgradeKeepFactor : 1.0) && (keep || ServicesReady(b, from));
                want[b.Id] = ok;
                if (!ok)
                {
                    if (limiting is not null) LogThrottled("gate:" + to.Id, $"Holding upgrades to {to.Name}: not enough {limiting}.", 120);
                    limiting = null;
                    continue;
                }
                AddLoad(load, from, -1);
                AddLoad(load, to, 1);
            }
        }

        string? logged = null;
        foreach (var (b, from, to) in candidates)
        {
            var on = want[b.Id];
            // Committed houses that wait only for materials mark them short (stonemasons, trader purchases).
            if (on && b.Residence!.UpgradeEligible && from.Upgrade is { } upgrade)
                foreach (var g in upgrade.Cost.Goods)
                    if (ConstructionRules.Available(home, g.Resource) < g.Amount) _ai.Memory["short:" + g.Resource] = Tick;
            if (on == b.Residence!.AutoUpgrade || issued >= MaxUpgradeTogglesPerDecision) continue;
            var cmd = new SetAutoUpgradeCommand(b.Id, on);
            if (!_sim.Validate(_pid, cmd).Success || !Issue(cmd)) continue;
            issued++;
            if (on && logged != to.Id)
            {
                logged = to.Id;
                Log($"Enabled auto-upgrade to {to.Name}.");
            }
        }
    }
}

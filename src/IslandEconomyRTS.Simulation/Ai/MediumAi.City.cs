using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.Ai;

/// <summary>DD-054: second city. Once the home island has no room left to grow (its territory is full and no further
/// Marketplace finds land), the main ship founds a city on the free island with the most open land. The city builds a
/// Marketplace, fishermen, residences and every tier service; a trade route from home brings construction materials
/// and the goods its houses need, and its houses upgrade through the same gate as the home town's.</summary>
public sealed partial class MediumAi
{
    private const string TaskCity = "FoundCity";
    private const string CityKey = "city2";
    /// <summary>Residences of the second city.</summary>
    public const int MaxCityResidences = 24;
    /// <summary>Fishermen's huts of the second city (the route brings the rest of its food).</summary>
    public const int MaxCityFishers = 4;
    /// <summary>Foresters of the second city (houses and services need wood the home keeps for itself).</summary>
    public const int MaxCityForesters = 2;
    /// <summary>Stock of a consumer good the home keeps when it supplies the city, and the most the city wants.</summary>
    private const int CityGoodKeepAtHome = 20;
    private const int CityGoodWanted = 60;
    private const int CityGoodLoad = 25;

    /// <summary>The second city, or null.</summary>
    private SettlementState? City() =>
        _ai.Memory.TryGetValue(CityKey, out var id) ? Settlement((int)id) : null;

    private bool IsCity(SettlementState s) => _ai.Memory.TryGetValue(CityKey, out var id) && id == s.Id;

    /// <summary>The home town has citizens, no further Marketplace can grow its territory, and its land is short or a
    /// residence or tier service finds no site.</summary>
    private bool CityDue(SettlementState home, Census c)
    {
        if (!_diff.BuildsSecondCity || City() is not null || PlanCap() < BasePlannedTierOrder + 1) return false;
        if (_ai.Memory.TryGetValue("cityRetry", out var retry) && Tick < retry) return false;
        if (c.Count(AiContentIds.Marketplace) < MaxMarketplaces && !SiteCoolingDown(home, AiContentIds.Marketplace)) return false;
        return LandShort(home) || SiteCoolingDown(home, AiContentIds.PioneerResidence) || EconomyWaitsForSite(home);
    }

    private void StartCityFounding(SettlementState home, ShipState ship)
    {
        StartTask(TaskCity, ship, "Home island is full: preparing a second city.");
        Issue(new MoveShipCommand([ship.Id], 0, 0, home.Id));
    }

    /// <summary>Builds one thing per decision in the second city: Marketplace, fishermen, tier services, residences,
    /// and a further Marketplace when the residences run out of sites.</summary>
    private void BuildCity(SettlementState city, Census c, Census home)
    {
        _ruinsCleared += ClearRuins(c, MaxRuinDemolitionsPerDecision - _ruinsCleared);
        if (c.UnderConstruction >= _diff.MaxParallelConstructions) return;
        bool Can(string id) => !SiteCoolingDown(city, id) && Unlocked(city, Def(id));
        bool Affordable(string id) => _player.Treasury - Def(id).BuildCost.Coins >= _diff.ReserveCoins / 2;
        var market = c.FirstOf(AiContentIds.Marketplace);
        SiteRequest? next = null;
        if (market is null)
        {
            if (Can(AiContentIds.Marketplace)) next = new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7);
        }
        else if (c.Count(AiContentIds.Fisherman) < Math.Min(MaxCityFishers, 1 + c.Residences / 6) && Can(AiContentIds.Fisherman))
            next = new SiteRequest(AiContentIds.Fisherman);
        else if (c.Count(AiContentIds.Forester) < (SavingForWealth ? 1 : Math.Min(MaxCityForesters, 1 + c.Residences / 8)) && Can(AiContentIds.Forester))
            next = new SiteRequest(AiContentIds.Forester);
        else if (CityClothChain(city, c, home) is { } cloth)
            next = cloth;
        else if (CityProcessor(city, c, home, out var wait) is { } processor)
            next = processor;
        else if (wait)
            return;
        else
        {
            _serviceHouse = null;
            next = NextService(city, c);
            _serviceHouse = null;
            if (SavingForWealth)
            {
                if (next is { } essential && TryBuild(city, essential)) c.Add(essential.BuildingId);
                return;
            }
            if (next is null && c.Residences < MaxCityResidences && Can(AiContentIds.PioneerResidence)
                && Affordable(AiContentIds.PioneerResidence))
                next = new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1));
            else if (next is null && c.Residences < MaxCityResidences && SiteCoolingDown(city, AiContentIds.PioneerResidence)
                && c.Count(AiContentIds.Marketplace) < MaxMarketplaces && !MarketUnderConstruction(c)
                && Can(AiContentIds.Marketplace) && Affordable(AiContentIds.Marketplace))
                next = new SiteRequest(AiContentIds.Marketplace, SiteFocus.Expand);
        }
        if (next is { } request && TryBuild(city, request)) c.Add(request.BuildingId);
    }

    /// <summary>The city's open land takes the cloth chain the full home island cannot grow: while the player's cloth
    /// (all settlements) is below the planned demand of both towns and the tailors, a sheep farm next to the city's
    /// newest weaver when wool is short, else a weaver next to its newest farm.</summary>
    private SiteRequest? CityClothChain(SettlementState city, Census c, Census home)
    {
        if (!Unlocked(city, Def(AiContentIds.Weaver)) || !Unlocked(city, Def(AiContentIds.SheepFarm))) return null;
        var demand = (SavingForWealth ? home.CommittedClothDemand + c.CommittedClothDemand
            : home.PlannedDemand.GetValueOrDefault(AiContentIds.Cloth) + c.PlannedDemand.GetValueOrDefault(AiContentIds.Cloth))
            + ProcessorDemand(home, AiContentIds.Cloth);
        if (ClothSupply(includeConstruction: true) >= demand) return null;
        bool Ready(string id) => !SiteCoolingDown(city, id) && _player.Treasury - Def(id).BuildCost.Coins >= _diff.ReserveCoins / 2
            && Def(id).BuildCost.Goods.All(g => ConstructionRules.Available(city, g.Resource) >= g.Amount);
        // The city's wool stays on its island, so its farms pair with its own weavers.
        var weavers = c.Count(AiContentIds.Weaver);
        if (weavers > 0 && c.Count(AiContentIds.SheepFarm) < weavers * SheepFarmsPerWeaver)
        {
            if (!Ready(AiContentIds.SheepFarm)) return null;
            return Newest(c, AiContentIds.Weaver) is { } weaver
                ? new SiteRequest(AiContentIds.SheepFarm, SiteFocus.Tile, weaver.Origin, MinResourceShare: MinPastureShare)
                : new SiteRequest(AiContentIds.SheepFarm, MinResourceShare: MinPastureShare);
        }
        if (c.Count(AiContentIds.Weaver) >= MaxWeavers || !Ready(AiContentIds.Weaver)) return null;
        return Newest(c, AiContentIds.SheepFarm) is { } farm
            ? new SiteRequest(AiContentIds.Weaver, SiteFocus.Tile, farm.Origin)
            : new SiteRequest(AiContentIds.Weaver);
    }

    /// <summary>A home processor (<see cref="HomeProcessors"/>) that finds no site on the full home island goes to the
    /// city when both towns' planned demand needs another one; the city route brings its inputs and takes its goods home.
    /// <paramref name="wait"/>: one is due but its coins or goods are missing, so the city saves them for it.</summary>
    private SiteRequest? CityProcessor(SettlementState city, Census c, Census home, out bool wait)
    {
        wait = false;
        if (Settlement(_ai.HomeSettlementId) is not { } homeTown) return null;
        var market = c.FirstOf(AiContentIds.Marketplace);
        foreach (var (good, head) in HomeProcessors(homeTown))
        {
            if (!SiteCoolingDown(homeTown, head.Id) || !Unlocked(city, head) || SiteCoolingDown(city, head.Id)) continue;
            var demand = SavingForWealth ? CommittedDemandOf(home, good) + CommittedDemandOf(c, good)
                : home.PlannedDemand.GetValueOrDefault(good) + c.PlannedDemand.GetValueOrDefault(good);
            if (SavingForWealth && demand <= 0 || !ProcessorShort(good, head, demand)) continue;
            wait = _player.Treasury - head.BuildCost.Coins < _diff.ReserveCoins / 2
                || head.BuildCost.Goods.Any(g => ConstructionRules.Available(city, g.Resource) < g.Amount);
            if (wait) return null;
            return market is null ? new SiteRequest(head.Id) : new SiteRequest(head.Id, SiteFocus.Tile, market.Origin);
        }
        return null;
    }

    private bool CityProduces(SettlementState city, string good) =>
        _sim.State.Buildings.Values.Any(b => b.SettlementId == city.Id && !b.IsRuin
            && Def(b.DefId).Recipe is { } r && r.Outputs.Any(o => o.Resource == good));

    private bool IsHouseGood(string good) =>
        _sim.Content.Tiers.Any(t => t.Needs.Any(n => n.Kind == NeedKind.Good && (n.Target == good || n.Targets.Contains(good))));

    /// <summary>Goods the city makes that the home town needs (not the construction materials and food it is sent, nor
    /// intermediates its own processors take),
    /// lowest home stock first, at most half the cargo slots.</summary>
    private List<string> CityExports(SettlementState city, SettlementState home)
    {
        var h = CensusOf(home);
        var c = CensusOf(city);
        var goods = new List<string>();
        foreach (var good in _sim.Content.Goods)
        {
            if (ColonySupplies.Any(x => x.Good == good.Id) || !CityProduces(city, good.Id)
                || (ProcessorDemand(c, good.Id) > 0 && !IsHouseGood(good.Id))) continue;
            if (h.PlannedDemand.GetValueOrDefault(good.Id) > 0 || h.Demand.GetValueOrDefault(good.Id) > 0
                || ProcessorDemand(h, good.Id) > 0) goods.Add(good.Id);
        }
        var slots = _sim.Content.GetShip(AiContentIds.Ship).CargoSlots / 2;
        return goods.OrderBy(g => home.GetAmount(g)).ThenBy(g => goods.IndexOf(g)).Take(slots).ToList();
    }

    /// <summary>Goods the city's houses consume at their tier and the tier they aim for, then the inputs of its
    /// processors it does not make itself (tiers.json, then goods order).</summary>
    private List<string> CityGoods(SettlementState city)
    {
        var c = CensusOf(city);
        var goods = new List<string>();
        foreach (var good in _sim.Content.Goods)
            if (c.Demand.GetValueOrDefault(good.Id) > 0 || c.PlannedDemand.GetValueOrDefault(good.Id) > 0) goods.Add(good.Id);
        foreach (var good in _sim.Content.Goods)
            if (!goods.Contains(good.Id) && ProcessorDemand(c, good.Id) > 0 && !CityProduces(city, good.Id)) goods.Add(good.Id);
        return goods;
    }

    /// <summary>Supplies of the city route: the colony supplies, then every good its houses and processors need.</summary>
    private List<(string Good, int Amount, int KeepAtHome, int Wanted)> CitySupplies(SettlementState city)
    {
        var list = ColonySupplies.ToList();
        foreach (var good in CityGoods(city))
            if (!list.Any(x => x.Good == good)) list.Add((good, CityGoodLoad, CityGoodKeepAtHome, CityGoodWanted));
        return list;
    }
}

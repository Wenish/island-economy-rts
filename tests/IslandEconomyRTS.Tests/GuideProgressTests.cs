using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;

namespace IslandEconomyRTS.Tests;

/// <summary>DD-118: the beginner guide follows a real match.</summary>
public class GuideProgressTests
{
    private const int Player = 1;

    private readonly GameSimulation _sim;
    private readonly ScenarioBuilder _build;

    public GuideProgressTests()
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.DevMode = true;
        _sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in _sim.State.AiStates.Values) ai.Paused = true;
        _build = new ScenarioBuilder(_sim);
    }

    private GuideProgress Guide(GuideStep start = GuideStep.Settle) => new(() => _sim, Player, start);

    private SettlementState Found() => _build.FoundNearShip(Player, _build.FirstShip(Player));

    /// <summary>Everything up to the Marketplace.</summary>
    private (SettlementState Home, BuildingState Market) Basics()
    {
        var home = Found();
        _build.Place(Player, home, new SiteRequest(AiContentIds.Forester));
        _build.Place(Player, home, new SiteRequest(AiContentIds.Fisherman));
        var market = _build.Place(Player, home, new SiteRequest(AiContentIds.Marketplace, SiteFocus.Ring, RingDistance: 7))!;
        _build.CompleteConstruction();
        return (home, market);
    }

    private SettlementState WithHouses(int count = GuideProgress.HouseGoal)
    {
        var (home, market) = Basics();
        _build.PlaceMany(Player, home, new SiteRequest(AiContentIds.PioneerResidence, SiteFocus.Tile, market.Origin.Offset(1, 1)), count);
        _build.CompleteConstruction();
        return home;
    }

    private void Run(double seconds)
    {
        for (var i = 0; i < SimTime.SecondsToTicks(seconds); i++) _sim.Tick();
    }

    [Fact]
    public void StartsWithTheShipAndMovesOnOnceTheSettlementStands()
    {
        var guide = Guide();
        Assert.False(guide.Update());
        Assert.Equal(GuideStep.Settle, guide.Current);
        Assert.Equal(new GuideTarget(GuideTargetKind.Found, Entity: _build.FirstShip(Player).Id), guide.Describe().Target);

        Found();
        Assert.True(guide.Update());
        Assert.Equal(GuideStep.Wood, guide.Current);
        Assert.Equal(new GuideTarget(GuideTargetKind.Build, "forester"), guide.Describe().Target);
    }

    [Fact]
    public void ABuildingCountsOnlyWhenItIsReadyAndOnTheRoad()
    {
        var home = Found();
        var guide = Guide();
        guide.Update();
        var forester = _build.Place(Player, home, new SiteRequest(AiContentIds.Forester))!;
        _sim.Tick();
        Assert.True(forester.IsRoadConnected);
        guide.Update();
        Assert.Equal(GuideStep.Wood, guide.Current);
        Assert.StartsWith("Ready in", guide.Describe().Hint);

        forester.IsRoadConnected = false;
        Assert.Equal(new GuideTarget(GuideTargetKind.Road, Entity: forester.Id), guide.Describe().Target);

        forester.IsRoadConnected = true;
        _build.CompleteConstruction();
        Assert.True(guide.Update());
        Assert.Equal(GuideStep.Food, guide.Current);
    }

    [Fact]
    public void StepsDoneEarlyAreSkippedOver()
    {
        Basics();
        var guide = Guide();
        guide.Update();
        Assert.Equal(GuideStep.Homes, guide.Current);
    }

    [Fact]
    public void AFinishedStepStaysFinished()
    {
        var home = Found();
        var forester = _build.Place(Player, home, new SiteRequest(AiContentIds.Forester))!;
        _build.CompleteConstruction();
        var guide = Guide();
        guide.Update();
        Assert.Equal(GuideStep.Food, guide.Current);
        _build.Run(Player, new DemolishBuildingCommand(forester.Id));
        Assert.False(guide.Update());
        Assert.Equal(GuideStep.Food, guide.Current);
    }

    [Fact]
    public void HousesCountOnlyWithAMarketplaceInReach()
    {
        WithHouses(GuideProgress.HouseGoal - 1);
        var guide = Guide();
        guide.Update();
        Assert.Equal(GuideStep.Homes, guide.Current);
        Assert.Equal("9 / 10", guide.Describe().Tasks[1].Value);
    }

    [Fact]
    public void TaxesNeedResidentsAndALookAtFinance()
    {
        var home = WithHouses();
        var guide = Guide();
        guide.Update();
        Assert.Equal(GuideStep.Taxes, guide.Current);
        Assert.Equal(GuideTargetKind.Finance, guide.Describe().Target.Kind);
        guide.FinanceSeen = true;
        Assert.False(guide.Update());
        _build.FillResidences(home);
        Assert.True(guide.Update());
        Assert.Equal(GuideStep.Tools, guide.Current);
    }

    /// <summary>The goal of ten houses is chosen so that their taxes pay for everything the guide built before.</summary>
    [Fact]
    public void TenFullHousesPayForTheBasics()
    {
        var home = WithHouses();
        _build.FillResidences(home);
        var rates = FinanceRules.GetRates(_sim, Player);
        Assert.True(rates.Taxes >= rates.BuildingUpkeep + rates.ShipUpkeep, $"{rates}");
    }

    [Fact]
    public void ABuyOfferForToolsMustLieAboveTheStock()
    {
        var home = Found();
        var guide = Guide(GuideStep.Tools);
        var stock = home.GetAmount("tools");
        Assert.True(TradeOfferRules.TryPriceRange(_sim.Content, "tools", out var min, out _));
        _build.Run(Player, new SetTradeOfferCommand(home.Id, "tools", TradeOfferMode.Buy, stock, min));
        Assert.False(guide.Update());
        Assert.StartsWith("Raise the limit", guide.Describe().Hint);
        _build.Run(Player, new SetTradeOfferCommand(home.Id, "tools", TradeOfferMode.Buy, stock + 1, min));
        Assert.True(guide.Update());
        Assert.Equal(GuideStep.Upgrade, guide.Current);
    }

    [Fact]
    public void ToolsBoughtByShipCountToo()
    {
        var guide = Guide(GuideStep.Tools);
        guide.OnEvent(new SimEvent(1, SimEventType.TradeExecuted, Player) { Message = "tools", Value = 5 });
        guide.OnEvent(new SimEvent(1, SimEventType.TradeExecuted, Player) { Message = "wood", Value = -5 });
        guide.OnEvent(new SimEvent(1, SimEventType.TradeExecuted, Player + 1) { Message = "tools", Value = -5 });
        Assert.False(guide.Update());
        guide.OnEvent(new SimEvent(1, SimEventType.TradeExecuted, Player) { Message = "tools", Value = -5 });
        Assert.True(guide.Update());
    }

    [Fact]
    public void WithoutATraderTheToolsStepIsLeftOut()
    {
        _sim.State.Traders.Clear();
        var guide = Guide(GuideStep.Tools);
        Assert.DoesNotContain(GuideStep.Tools, guide.Steps);
        Assert.Equal(GuideStep.Upgrade, guide.Current);
    }

    [Fact]
    public void WoodLeftOnTheShipIsPointedOut()
    {
        var home = Found();
        var ship = _build.FirstShip(Player);
        Assert.True(ship.CargoAmount("wood") > 0, "the island store is smaller than the first cargo");
        home.Inventory["wood"] = 0;
        var guide = Guide(GuideStep.Food);
        Assert.Equal(new GuideTarget(GuideTargetKind.Unload, Entity: ship.Id), guide.Describe().Target);
        Assert.Contains("Unload all", guide.Describe().Hint);
    }

    [Fact]
    public void TheFirstUpgradeLeadsToTheNewNeedsAndTheEnd()
    {
        var home = WithHouses();
        _build.FillResidences(home);
        _build.EnsureGood(Player, home, "food", 30);
        Run(_sim.Content.Balance.PopulationIntervalSeconds + 1);
        var guide = Guide(GuideStep.Upgrade);
        Assert.False(guide.Update());
        // The houses used up the store, the rest of the material still lies on the ship.
        Assert.Equal(GuideTargetKind.Unload, guide.Describe().Target.Kind);
        foreach (var good in new[] { "wood", "tools" }) _build.EnsureGood(Player, home, good, 20);
        var view = guide.Describe();
        Assert.Equal(GuideTargetKind.Upgrade, view.Target.Kind);
        Assert.Equal("This house is ready. Select it and press Upgrade.", view.Hint);

        _build.Run(Player, new UpgradeResidenceCommand(view.Target.Entity));
        Assert.True(guide.Update());
        Assert.Equal(GuideStep.Needs, guide.Current);
        view = guide.Describe();
        Assert.Contains(view.Tasks, t => t.Text == "Cloth");
        Assert.Contains(view.Tasks, t => t.Text == "Chapel");
        Assert.DoesNotContain(view.Tasks, t => t.Text == "Food");
        Assert.False(guide.Update());
        guide.Skip();
        Assert.True(guide.Finished);
    }

    /// <summary>A player who does what the guide points to reaches the first Settler house, with the start cargo, real building
    /// times and without dev commands (they throw here). The Free Trader's ship then answers the buy offer.</summary>
    [Fact]
    public void FollowingTheGuideReachesTheEndInANormalMatch()
    {
        _sim.State.Match.DevMode = false;
        var guide = Guide();
        var minutes = new Dictionary<GuideStep, double>();
        var second = 0;
        for (; second < 25 * 60 && guide.Current != GuideStep.Needs; second++)
        {
            guide.Update();
            minutes.TryAdd(guide.Current, second / 60.0);
            Follow(guide.Describe().Target, guide);
            Run(1);
        }
        var log = string.Join(", ", minutes.Select(m => $"{m.Key} {m.Value:0.0}")) + $"; {guide.Describe()}";
        Assert.True(guide.Current == GuideStep.Needs, log);
        Assert.True(_sim.State.Players[Player].Treasury > 1000, log);

        var home = _sim.State.Settlements.Values.First(s => s.OwnerId == Player);
        var tools = home.GetAmount("tools");
        for (; second < 40 * 60 && home.GetAmount("tools") <= tools; second++) Run(1);
        Assert.True(home.GetAmount("tools") > tools, $"no tools from the trader, {log}");
    }

    private void Follow(GuideTarget target, GuideProgress guide)
    {
        var home = _sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == Player);
        switch (target.Kind)
        {
            case GuideTargetKind.Found:
                Found();
                break;
            case GuideTargetKind.Build:
                var market = _sim.State.Buildings.Values.FirstOrDefault(b => b.OwnerId == Player && b.DefId == AiContentIds.Marketplace);
                _build.Place(Player, home!, target.DefId switch
                {
                    AiContentIds.Marketplace => new SiteRequest(target.DefId, SiteFocus.Ring, RingDistance: 7),
                    AiContentIds.PioneerResidence => new SiteRequest(target.DefId, SiteFocus.Tile, market!.Origin.Offset(1, 1)),
                    _ => new SiteRequest(target.DefId),
                });
                break;
            case GuideTargetKind.Unload:
                var ship = _sim.State.Ships[target.Entity];
                if (MaritimeRules.DockedOwnSettlement(_sim, ship, Player) is null)
                {
                    if (ship.Orders.Count == 0) _build.Run(Player, new MoveShipCommand([ship.Id], ship.X, ship.Y, home!.Id));
                }
                else
                    foreach (var good in ship.Cargo.Where(c => c.Amount > 0).Select(c => c.Resource!).Distinct().ToList())
                        _sim.ExecuteNow(Player, new UnloadCargoCommand(ship.Id, good, Math.Min(ship.CargoAmount(good), home!.Capacity - home.GetAmount(good))));
                break;
            case GuideTargetKind.Finance:
                guide.FinanceSeen = true;
                break;
            case GuideTargetKind.ToolsOffer:
                var price = TradeOfferRules.DefaultPrice(_sim.Content, "tools", TradeOfferMode.Buy);
                _build.Run(Player, new SetTradeOfferCommand(home!.Id, "tools", TradeOfferMode.Buy, home.Capacity, price));
                break;
            case GuideTargetKind.Upgrade:
                _sim.ExecuteNow(Player, new UpgradeResidenceCommand(target.Entity)); // rejected until the house is ready
                break;
        }
    }

    /// <summary>No step shows an empty text or a raw id.</summary>
    [Fact]
    public void EveryStepHasATextAndSkippingEndsTheGuide()
    {
        var guide = Guide();
        var seen = 0;
        while (!guide.Finished)
        {
            var view = guide.Describe();
            Assert.NotEmpty(view.Body);
            Assert.NotEmpty(guide.Title(guide.Current));
            Assert.DoesNotContain("_", view.Body + view.Hint + string.Concat(view.Tasks.Select(t => t.Text)));
            guide.Skip();
            seen++;
        }
        Assert.Equal(guide.Steps.Count, seen);
        Assert.Equal(9, seen);
    }

    /// <summary>Wood, tools and coins of the standard start pay for all buildings of the guide and the upgrade.</summary>
    [Fact]
    public void TheStartCargoPaysForTheWholeGuide()
    {
        var content = _sim.Content;
        var tier = content.GetTier("pioneers");
        var costs = new[] { content.SettlementCoreBuilding, content.GetBuilding("forester"), content.GetBuilding("fishermans_hut"), content.GetBuilding("marketplace") }
            .Select(b => b.BuildCost).Concat(Enumerable.Repeat(content.GetBuilding(tier.ResidenceBuildingId).BuildCost, GuideProgress.HouseGoal)).Append(tier.Upgrade!.Cost).ToList();
        var ship = _build.FirstShip(Player);
        foreach (var good in new[] { "wood", "tools" })
            Assert.True(costs.Sum(c => c.Goods.Where(g => g.Resource == good).Sum(g => g.Amount)) <= ship.CargoAmount(good), good);
        Assert.True(costs.Sum(c => c.Coins) < _sim.State.Players[Player].Treasury);
    }
}

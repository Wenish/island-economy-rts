using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class ScoreTests
{
    [Fact]
    public void Score_CountsBuildingsResidentsAndProducedGoods()
    {
        var sim = TestUtil.NewQuickPlay();
        var start = ScoreRules.ComputeAll(sim)[1];
        Assert.Equal(0, start.Area);
        Assert.Equal(start.Money, start.Total); // only the starting coins count before founding

        sim.Submit(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        for (var i = 0; i < 400; i++) sim.Tick();
        var post = sim.State.Buildings.Values.Single(b => b.OwnerId == 1 && b.DefId == "trading_post");
        Assert.Equal(ConstructionState.Completed, post.Construction);
        var postPoints = ScoreRules.BuildingPoints(sim.Content.GetBuilding("trading_post"));
        Assert.Equal(postPoints, ScoreRules.ComputeAll(sim)[1].Buildings);

        // 100 residents of a higher tier are worth more than the same number of pioneers.
        var pioneers = sim.Content.FindTier("pioneers")!;
        var settlers = sim.Content.FindTier("settlers")!;
        Assert.Equal(1, pioneers.ScorePerResident);
        Assert.Equal(2, settlers.ScorePerResident);

        sim.State.Players[1].GoodsProduced = 7;
        Assert.Equal(7, ScoreRules.ComputeAll(sim)[1].Goods);

        post.IsRuin = true;
        Assert.Equal(0, ScoreRules.ComputeAll(sim)[1].Buildings);
    }

    [Fact]
    public void ProducedGoods_AreCountedPerCycle()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.Submit(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        sim.Tick();
        Sites.ToLargeStorage(sim, Sites.Settlement(sim), Sites.Ship(sim, 1));
        sim.Submit(1, new PlaceRoadCommand(Eco.MainRoad()));
        sim.Tick();
        sim.Submit(1, new PlaceBuildingCommand("fishermans_hut", Eco.Fisherman));
        Eco.RunSeconds(sim, 240);
        Assert.True(sim.State.Players[1].GoodsProduced > 0);
    }
}

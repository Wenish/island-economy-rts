using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class ProductionLogisticsTests
{
    [Fact]
    public void TradingPost_SpawnsIdleCartsOnItsCentreTile()
    {
        var sim = Eco.WithRoads();
        sim.Tick();
        var carts = sim.State.Carts.Values.ToList();
        Assert.Equal(2, carts.Count);
        Assert.All(carts, c =>
        {
            Assert.Equal(CartActivity.Idle, c.Activity);
            Assert.Equal(new TilePos(57, 41), c.HomeTile);
            Assert.Equal(57.5, c.X);
            Assert.Equal(41.5, c.Y);
        });
    }

    [Fact]
    public void Forester_ProducesWood_AndCartsCollectIt()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Build(sim, "forester", Eco.Forester);
        Assert.True(f.IsRoadConnected);
        sim.Tick();
        Assert.Equal(ProductionStatus.Producing, f.Status);
        Assert.Equal(1.0, f.Efficiency);
        var wood = Eco.Inv(sim, "wood");
        Eco.RunSeconds(sim, 15);
        Assert.InRange(ProductionRules.Progress(sim, f), 0.4, 0.6);
        Eco.RunSeconds(sim, 16); // first cycle done (30 s)
        Assert.True(f.OutputStorage.GetOrDefault("wood") + sim.State.Carts.Values.Sum(c => c.CargoAmount) + Eco.Inv(sim, "wood") - wood >= 1);
        Eco.RunSeconds(sim, 90); // allow time for cart delivery after cycle three
        Assert.True(Eco.Inv(sim, "wood") >= wood + 3, $"wood {Eco.Inv(sim, "wood")} vs {wood}");
    }

    [Fact]
    public void Producer_WithoutRoad_ReportsNoRoad()
    {
        var sim = Sites.Founded();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        sim.Tick();
        Assert.False(f.IsRoadConnected);
        Assert.Equal(ProductionStatus.NoRoad, f.Status);
        Eco.RunSeconds(sim, 30);
        Assert.Empty(f.OutputStorage);
    }

    [Fact]
    public void Producer_WithFullStorage_StopsWithOutputFull()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        var f = Eco.Force(sim, "forester", Eco.Forester);
        s.Capacity = s.GetAmount("wood"); // inventory full for wood → carts cannot pick up
        Eco.RunSeconds(sim, 30 * 10 + 5);
        Assert.Equal(10, f.OutputStorage.GetOrDefault("wood"));
        Assert.Equal(ProductionStatus.OutputFull, f.Status);
        Assert.Empty(sim.State.TransportJobs);
    }

    [Fact]
    public void DisabledBuilding_DoesNotProduce()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Eco.Ok(sim, new SetBuildingEnabledCommand(f.Id, false));
        Eco.RunSeconds(sim, 30);
        Assert.Equal(ProductionStatus.Disabled, f.Status);
        Assert.Empty(f.OutputStorage);
        Eco.Ok(sim, new SetBuildingEnabledCommand(f.Id, true));
        sim.Tick();
        Assert.Equal(ProductionStatus.Producing, f.Status);
    }

    [Fact]
    public void SetBuildingEnabled_RejectsResidenceWarehouseAndForeignBuildings()
    {
        var sim = Eco.WithRoads();
        var tp = sim.State.Buildings.Values.First(b => b.DefId == "trading_post");
        var res = Eco.Force(sim, "pioneer_residence", Eco.LeftResidences[0]);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetBuildingEnabledCommand(tp.Id, false)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetBuildingEnabledCommand(res.Id, false)).Reason);
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new SetBuildingEnabledCommand(f.Id, false)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new SetBuildingEnabledCommand(999999, false)).Reason);
        Assert.True(f.Enabled);
    }

    [Fact]
    public void Weaver_GetsWoolDelivered_AndCartsBringClothBack()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        s.Inventory["wool"] = 10;
        var w = Eco.Force(sim, "weaver", Eco.Weaver);
        Eco.RunSeconds(sim, 5);
        Assert.True(w.InputStorage.GetOrDefault("wool") + w.IncomingReserved.GetOrDefault("wool") > 0);
        Eco.RunSeconds(sim, 120);
        Assert.True(Eco.Inv(sim, "cloth") >= 2, $"cloth {Eco.Inv(sim, "cloth")}");
        // Wool is either still around or turned into cloth 2:1.
        Assert.Equal(10, Eco.Total(sim, "wool") + 2 * Eco.Total(sim, "cloth"));
    }

    [Fact]
    public void Transport_ConservesGoods()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        Eco.RunSeconds(sim, 125); // ~6 cycles
        Eco.Ok(sim, new SetBuildingEnabledCommand(f.Id, false));
        sim.Tick();
        var total = Eco.Total(sim, "wood");
        for (var i = 0; i < 400; i++)
        {
            sim.Tick();
            Assert.Equal(total, Eco.Total(sim, "wood"));
        }
        Eco.RunUntilCartsIdle(sim);
        Assert.Equal(total, Eco.Total(sim, "wood"));
        Assert.Empty(f.OutputStorage);
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void MovingCart_ExposesInterpolatablePosition()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        s.Inventory["wool"] = 5;
        Eco.Force(sim, "weaver", Eco.Weaver);
        for (var i = 0; i < 20 && sim.State.Carts.Values.All(c => c.Activity == CartActivity.Idle); i++) sim.Tick();
        var cart = sim.State.Carts.Values.First(c => c.Activity != CartActivity.Idle);
        Assert.Equal(CartActivity.ToDestination, cart.Activity);
        Assert.Equal("wool", cart.CargoResource);
        sim.RunTicks(3);
        Assert.InRange(cart.Progress, 0.0, 1.0);
        Assert.Equal(1, cart.CurrentTile.ManhattanDistance(cart.NextTile));
        var expectedX = cart.CurrentTile.X + 0.5 + (cart.NextTile.X - cart.CurrentTile.X) * cart.Progress;
        Assert.Equal(expectedX, cart.X, 6);
    }

    [Fact]
    public void DemolishProducer_WhileCartEnRoute_CancelsJobAndReleasesReservations()
    {
        var sim = Eco.WithRoads();
        var f = Eco.Force(sim, "forester", Eco.Forester);
        f.OutputStorage["wood"] = 4;
        for (var i = 0; i < 20 && sim.State.TransportJobs.Count == 0; i++) sim.Tick();
        var job = Assert.Single(sim.State.TransportJobs.Values);
        Assert.Equal(TransportJobStatus.PickingUp, job.Status);
        Assert.Equal(4, Sites.Settlement(sim).ReservedIn.GetOrDefault("wood"));
        var before = Eco.Total(sim, "wood");

        Eco.Ok(sim, new DemolishBuildingCommand(f.Id));
        sim.Tick();
        Assert.Empty(sim.State.TransportJobs);
        Eco.RunUntilCartsIdle(sim);
        Eco.AssertNoReservations(sim);
        // Demolition moved the 4 stored wood (foresters cost no wood) into the inventory; nothing duplicated.
        Assert.Equal(before, Eco.Total(sim, "wood"));
    }

    [Fact]
    public void DemolishProcessor_WhileCartCarriesInput_ReturnsGoodsToInventory()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        s.Inventory["wool"] = 5;
        var w = Eco.Force(sim, "weaver", Eco.Weaver);
        for (var i = 0; i < 20 && sim.State.TransportJobs.Count == 0; i++) sim.Tick();
        var cart = sim.State.Carts.Values.Single(c => c.CargoAmount > 0);
        Assert.Equal(5, cart.CargoAmount);
        Assert.Equal(0, Eco.Inv(sim, "wool"));
        sim.RunTicks(10);

        Eco.Ok(sim, new DemolishBuildingCommand(w.Id));
        sim.Tick();
        Assert.Equal(CartActivity.Returning, cart.Activity);
        Assert.Equal(5, cart.CargoAmount);
        Eco.RunUntilCartsIdle(sim);
        Assert.Equal(5, Eco.Inv(sim, "wool"));
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void RemovingRoad_StrandsNoGoods()
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        s.Inventory["wool"] = 5;
        var w = Eco.Force(sim, "weaver", Eco.Weaver);
        for (var i = 0; i < 20 && sim.State.TransportJobs.Count == 0; i++) sim.Tick();
        sim.RunTicks(10);
        // Cut the road between the Trading Post and the weaver.
        Eco.Ok(sim, new RemoveRoadCommand([new TilePos(55, 45), new TilePos(55, 46), new TilePos(55, 47)]));
        Eco.RunUntilCartsIdle(sim);
        Assert.Equal(5, Eco.Total(sim, "wool"));
        Assert.Equal(0, w.InputStorage.GetOrDefault("wool"));
        Eco.AssertNoReservations(sim);
        Assert.False(w.IsRoadConnected);
    }

    [Fact]
    public void SaveLoad_MidTransport_ContinuesIdentically()
    {
        var sim = Eco.WithRoads();
        Sites.Settlement(sim).Inventory["wool"] = 8;
        Eco.Force(sim, "weaver", Eco.Weaver);
        Eco.Force(sim, "forester", Eco.Forester);
        Eco.RunSeconds(sim, 40);
        for (var i = 0; i < 2000 && sim.State.Carts.Values.All(c => c.Activity == CartActivity.Idle); i++) sim.Tick();
        sim.RunTicks(7);
        Assert.Contains(sim.State.Carts.Values, c => c.Activity != CartActivity.Idle);

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        sim.RunTicks(1200);
        loaded.RunTicks(1200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void SameSeedSameCommands_SameState()
    {
        static GameSimulation Run()
        {
            var sim = Eco.WithRoads(7);
            Sites.Settlement(sim).Inventory["wool"] = 8;
            Eco.Ok(sim, new PlaceBuildingCommand("forester", Eco.Forester));
            Eco.Ok(sim, new PlaceBuildingCommand("pioneer_residence", Eco.LeftResidences[0]));
            Eco.Force(sim, "weaver", Eco.Weaver);
            sim.RunTicks(3000);
            return sim;
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(Run().State), SaveGameSerializer.SerializeStateJson(Run().State));
    }
}

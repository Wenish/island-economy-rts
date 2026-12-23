using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-009: processors fetch their inputs with a walking carrier from producers (preferred) or
/// warehouses inside their square catchment.</summary>
public class CarrierTests
{
    /// <summary>2×2 grass away from the road column x=55 (no road connection), 5 tiles west of the weaver.</summary>
    private static readonly TilePos OffRoadSheep = Sites.InlandGrass;
    /// <summary>Weaver right below the Trading Post: the Trading Post is one step away.</summary>
    private static readonly TilePos WeaverNextToPost = new(56, 44);

    private static GameSimulation NewSim(int inventoryWool = 0)
    {
        var sim = Eco.WithRoads();
        var s = Sites.Settlement(sim);
        s.Inventory.Remove("wool");
        if (inventoryWool > 0) s.Inventory["wool"] = inventoryWool;
        return sim;
    }

    private static int Wool(SortedStringMap<int> map) => ProductionRules.Amount(map, "wool");

    private static void RunUntil(GameSimulation sim, Func<bool> done, int maxTicks = 3000)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (done()) return;
            sim.Tick();
        }
        Assert.Fail("condition not reached");
    }

    [Fact]
    public void FindSource_CanReportAnEmptyProducerInReach_ForWaitingHints()
    {
        var sim = NewSim();
        var def = sim.Content.GetBuilding("weaver");
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        Assert.Equal(0, Wool(sheep.OutputStorage));
        Assert.Null(CarrierRules.FindSource(sim, 1, def, Eco.Weaver, 0, "wool"));
        Assert.Equal(sheep.Id, CarrierRules.FindSource(sim, 1, def, Eco.Weaver, 0, "wool", requireStock: false)?.Id);
        Assert.Null(CarrierRules.FindSource(sim, 1, def, Eco.Weaver, 0, "sugarcane", requireStock: false));
    }

    [Fact]
    public void Carrier_FetchesFromProducerWithoutRoad()
    {
        var sim = NewSim();
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 5;
        Assert.False(sheep.IsRoadConnected);
        sim.Tick();
        Assert.NotEqual(ProductionStatus.NoRoad, sheep.Status);

        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        Assert.Equal(sheep.Id, weaver.CarrierSourceId);
        Assert.Equal("wool", weaver.CarrierResource);
        Assert.Equal(4, weaver.CarrierAmount);
        Assert.Equal(4, Wool(sheep.OutgoingReserved));
        Assert.Equal(4, Wool(weaver.IncomingReserved));
        Assert.True(CarrierRules.InReach(sim.Content.GetBuilding("weaver"), weaver.Origin, 0, weaver.CarrierPath![^1]));
        var walker = CarrierRules.GetCarrier(sim, weaver)!;
        Assert.False(walker.Returning);
        Assert.Equal(sheep.Id, walker.SourceId);

        RunUntil(sim, () => weaver.CarrierReturning);
        Assert.Equal(1, Wool(sheep.OutputStorage));
        Assert.Equal(0, Wool(sheep.OutgoingReserved));
        Assert.True(CarrierRules.GetCarrier(sim, weaver)!.Returning);
        Assert.Equal(5, Eco.Total(sim, "wool"));

        RunUntil(sim, () => weaver.CarrierPath is null);
        Assert.Equal(4, Wool(weaver.InputStorage));
        Assert.Null(CarrierRules.GetCarrier(sim, weaver));
        Assert.Equal(5, Eco.Total(sim, "wool"));
        Assert.Empty(sim.State.TransportJobs);
    }

    [Fact]
    public void Carrier_FallsBackToWarehouse_TakingGoodsOnArrival()
    {
        var sim = NewSim(inventoryWool: 5);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        Assert.Equal(Sites.Settlement(sim).Id, sim.State.Buildings[weaver.CarrierSourceId].SettlementId);
        Assert.True(sim.Content.GetBuilding(sim.State.Buildings[weaver.CarrierSourceId].DefId).IsWarehouse);
        Assert.Equal(5, Eco.Inv(sim, "wool"));

        RunUntil(sim, () => weaver.CarrierReturning);
        Assert.Equal(1, Eco.Inv(sim, "wool"));
        Assert.Equal(4, weaver.CarrierAmount);
        RunUntil(sim, () => Wool(weaver.InputStorage) > 0);
        Assert.Equal(4, Wool(weaver.InputStorage));
        Assert.Equal(0, Wool(weaver.IncomingReserved) - (weaver.CarrierPath is null ? 0 : weaver.CarrierAmount));
    }

    [Fact]
    public void Carrier_PrefersProducer_OverCloserWarehouse()
    {
        var sim = NewSim(inventoryWool: 5);
        var weaver = Eco.Force(sim, "weaver", WeaverNextToPost);
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 5;
        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        Assert.Equal(sheep.Id, weaver.CarrierSourceId);
        Assert.Equal(4, weaver.CarrierAmount);

        var def = sim.Content.GetBuilding("weaver");
        Assert.Same(sheep, CarrierRules.FindSource(sim, 1, def, new TilePos(56, 48), 0, "wool"));
    }

    [Fact]
    public void SourcesOutsideTheCatchment_AreIgnored()
    {
        var sim = NewSim();
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 5;
        var def = sim.Content.GetBuilding("weaver");
        Assert.Same(sheep, CarrierRules.FindSource(sim, 1, def, Eco.Weaver, 0, "wool"));
        var narrow = def with { FetchRadius = 3 };
        Assert.Null(CarrierRules.FindSource(sim, 1, narrow, Eco.Weaver, 0, "wool"));
        Assert.Null(CarrierRules.FindSource(sim, 2, def, Eco.Weaver, 0, "wool"));
        Assert.Null(CarrierRules.FindSource(sim, 1, def, Eco.Weaver, 0, "sugarcane"));

        // Square catchment: Chebyshev distance to the footprint (56..57, 48..49).
        Assert.True(CarrierRules.InReach(def, Eco.Weaver, 0, new TilePos(57 + 15, 49 + 15)));
        Assert.False(CarrierRules.InReach(def, Eco.Weaver, 0, new TilePos(57 + 16, 48)));
        Assert.False(CarrierRules.InReach(def, Eco.Weaver, 0, new TilePos(56, 48 - 16)));
    }

    [Fact]
    public void TwoProcessors_OneUnit_OnlyFirstReserves()
    {
        var sim = NewSim();
        var first = Eco.Force(sim, "weaver", Eco.Weaver);
        var second = Eco.Force(sim, "weaver", WeaverNextToPost);
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 1;
        RunUntil(sim, () => first.CarrierPath is not null || second.CarrierPath is not null, 40);
        Assert.Equal(sheep.Id, first.CarrierSourceId);
        Assert.Null(second.CarrierPath);
        Assert.Equal(1, Wool(sheep.OutgoingReserved));

        RunUntil(sim, () => first.CarrierPath is null);
        Assert.Equal(1, Wool(first.InputStorage));
        Assert.Equal(0, Wool(second.InputStorage));
        Assert.Equal(1, Eco.Total(sim, "wool"));
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void DemolishedSource_MidTrip_CarrierReturnsEmptyAndReleasesReservations()
    {
        var sim = NewSim();
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 5;
        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        sim.RunTicks(5);
        Eco.Ok(sim, new DemolishBuildingCommand(sheep.Id));
        Assert.Equal(5, Eco.Total(sim, "wool"));
        sim.Tick();
        Assert.True(weaver.CarrierReturning);
        Assert.Equal(0, weaver.CarrierAmount);
        Assert.Equal(0, weaver.CarrierSourceId);
        Assert.Equal(0, Wool(weaver.IncomingReserved));
        RunUntil(sim, () => weaver.CarrierPath is null);
        Assert.Equal(0, Wool(weaver.InputStorage));
        Assert.Equal(5, Eco.Total(sim, "wool"));
    }

    [Fact]
    public void DemolishedProcessor_WhileCarrying_PutsGoodsIntoInventory()
    {
        var sim = NewSim(inventoryWool: 5);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        RunUntil(sim, () => weaver.CarrierReturning);
        sim.RunTicks(3);
        Assert.Equal(4, weaver.CarrierAmount);
        Assert.Equal(1, Eco.Inv(sim, "wool"));
        Eco.Ok(sim, new DemolishBuildingCommand(weaver.Id));
        Assert.Equal(5, Eco.Inv(sim, "wool"));
        sim.RunTicks(100);
        Assert.Equal(5, Eco.Inv(sim, "wool"));
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void DemolishedProcessor_OnTheWayOut_ReleasesProducerReservation()
    {
        var sim = NewSim();
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 5;
        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        Eco.Ok(sim, new DemolishBuildingCommand(weaver.Id));
        Assert.Equal(0, Wool(sheep.OutgoingReserved));
        Assert.Equal(5, Wool(sheep.OutputStorage));
    }

    [Fact]
    public void BlockedRouteHome_LoadedCarrierTakesDetour()
    {
        var sim = NewSim(inventoryWool: 5);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        RunUntil(sim, () => weaver.CarrierReturning);
        var blocked = weaver.CarrierPath![0];
        Eco.Force(sim, "fishermans_hut", blocked);
        sim.Tick();
        Assert.True(weaver.CarrierReturning);
        Assert.Equal(4, weaver.CarrierAmount);
        Assert.DoesNotContain(blocked, weaver.CarrierPath!);
        Assert.Equal(5, Eco.Total(sim, "wool"));

        RunUntil(sim, () => weaver.CarrierPath is null, 400);
        Assert.Equal(4, Wool(weaver.InputStorage));
        Assert.Equal(5, Eco.Total(sim, "wool"));
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void LoadedCarrier_CutOffFromHome_HandsGoodsOverInsteadOfWaitingForever()
    {
        var sim = NewSim(inventoryWool: 5);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        RunUntil(sim, () => weaver.CarrierReturning);
        var around = Footprint.AdjacentTiles(weaver.Origin, 2, 2, 0);
        var roads = around.Where(sim.Grid.HasRoad).ToList();
        if (roads.Count > 0) Eco.Ok(sim, new RemoveRoadCommand(roads));
        foreach (var tile in around)
            if (sim.Grid.IsWalkableGround(tile) && sim.Grid.BuildingAt(tile) == 0)
                Eco.Force(sim, "fishermans_hut", tile);

        sim.Tick();
        Assert.Null(weaver.CarrierPath);
        Assert.Equal(4, Wool(weaver.InputStorage));
        Assert.Equal(5, Eco.Total(sim, "wool"));
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void Carts_DoNotDeliverToFetchingProcessors()
    {
        var sim = NewSim(inventoryWool: 20);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        Assert.True(weaver.IsRoadConnected);
        for (var i = 0; i < 400; i++)
        {
            sim.Tick();
            Assert.DoesNotContain(sim.State.TransportJobs.Values, j => j.DestinationBuildingId == weaver.Id);
        }
        Assert.True(Wool(weaver.InputStorage) > 0);
    }

    [Fact]
    public void Carts_StillCollectFromRoadConnectedProducerWithoutRoadRequirement()
    {
        var sim = NewSim();
        var sheep = Eco.Force(sim, "sheep_farm", Eco.SheepFarm);
        Assert.False(sim.Content.GetBuilding("sheep_farm").RequiresRoad);
        Assert.True(sheep.IsRoadConnected);
        sheep.OutputStorage["wool"] = 4;
        RunUntil(sim, () => sim.State.TransportJobs.Values.Any(j => j.SourceBuildingId == sheep.Id), 40);
        Eco.RunUntilCartsIdle(sim);
        Assert.Equal(4, Eco.Inv(sim, "wool"));
        Eco.AssertNoReservations(sim);
    }

    [Fact]
    public void SaveDuringTrip_ContinuesIdentically()
    {
        var sim = NewSim(inventoryWool: 4);
        var weaver = Eco.Force(sim, "weaver", Eco.Weaver);
        var sheep = Eco.Force(sim, "sheep_farm", OffRoadSheep);
        sheep.OutputStorage["wool"] = 5;
        RunUntil(sim, () => weaver.CarrierPath is not null, 40);
        sim.RunTicks(20);
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        var copy = loaded.State.Buildings[weaver.Id];
        Assert.Equal(weaver.CarrierPath, copy.CarrierPath);
        Assert.Equal(weaver.CarrierTicks, copy.CarrierTicks);
        Assert.Equal(CarrierRules.GetCarrier(sim, weaver), CarrierRules.GetCarrier(loaded, copy));
        foreach (var game in new[] { sim, loaded }) game.RunTicks(1500);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Content_RejectsFetchRadiusWithoutInputs()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string path = "Content/Data/buildings.json";
        files[path] = files[path].Replace("\"id\": \"forester\",", "\"id\": \"forester\", \"fetchRadius\": 5,");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, msg => msg.Contains("forester") && msg.Contains("fetchRadius"));
    }
}

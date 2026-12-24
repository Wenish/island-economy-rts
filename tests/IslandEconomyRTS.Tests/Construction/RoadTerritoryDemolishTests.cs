using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Construction;

public class RoadTests
{
    private static List<TilePos> Path(TilePos a, TilePos b)
    {
        var list = new List<TilePos>();
        GridShapes.LPath(a, b, list);
        return list;
    }

    [Fact]
    public void PlaceRoad_CostsPerTileAndConnectsResidence()
    {
        var sim = Sites.Founded();
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence)).Success);
        var res = Sites.LastBuilding(sim);
        sim.Tick();
        Assert.False(res.IsRoadConnected);

        var treasury = sim.State.Players[1].Treasury;
        var r = sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(56, 42), new TilePos(52, 42))));
        Assert.True(r.Success, r.ToString());
        Assert.Equal(treasury - 5 * 5, sim.State.Players[1].Treasury);
        Assert.Equal(5, sim.State.Roads.Count);
        Assert.True(sim.Grid.IsConnected(res));
        sim.Tick();
        Assert.True(res.IsRoadConnected);
        var tp = sim.State.Buildings[Sites.Settlement(sim).TradingPostBuildingId];
        Assert.True(tp.IsRoadConnected);
    }

    [Fact]
    public void RemoveRoad_DisconnectsAndReconnects()
    {
        var sim = Sites.Founded();
        sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence));
        var res = Sites.LastBuilding(sim);
        sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(56, 42), new TilePos(52, 42))));
        sim.Tick();
        Assert.True(res.IsRoadConnected);

        var treasury = sim.State.Players[1].Treasury;
        Assert.True(sim.ExecuteNow(1, new RemoveRoadCommand([new TilePos(53, 42)])).Success);
        Assert.Equal(treasury, sim.State.Players[1].Treasury); // refund fraction 0
        sim.Tick();
        Assert.False(res.IsRoadConnected);

        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(53, 42)])).Success);
        sim.Tick();
        Assert.True(res.IsRoadConnected);
    }

    [Fact]
    public void ExistingRoadsAreFree_AllExistingRejected()
    {
        var sim = Sites.Founded();
        sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(55, 42), new TilePos(53, 42))));
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckRoads(sim, 1, Path(new TilePos(55, 42), new TilePos(50, 42)), preview));
        Assert.Equal(3, preview.NewTileCount);
        Assert.Equal(15, preview.TotalCoins);
        Assert.Equal(PlacementTileStatus.ExistingRoad, preview.Tiles[0].Status);
        Assert.True(preview.AllValid);

        var r = sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(55, 42), new TilePos(53, 42))));
        Assert.Equal(CommandRejectReason.InvalidPlacement, r.Reason);
    }

    [Fact]
    public void RoadDrag_SkipsInvalidTilesAndReportsThem()
    {
        var sim = Sites.Founded();
        sim.DrainEvents();
        // (57,45)..(60,45): 57 grass, 58 beach (needs a Kai, DD-015), 59..60 water.
        var r = sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(57, 45), new TilePos(60, 45))));
        Assert.True(r.Success);
        Assert.Single(sim.State.Roads);
        Assert.Equal(3, sim.DrainEvents().Count(e => e.Type == SimEventType.CommandRejected));
    }

    [Fact]
    public void Road_BlockedByBuildingsAndOtherRules()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        PlacementCheck.CheckRoads(sim, 1, [new TilePos(57, 42), Sites.Rock, new TilePos(32, 45), new TilePos(50, 50), new TilePos(50, 50)], preview);
        Assert.Equal(PlacementTileStatus.OccupiedByBuilding, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.UnbuildableTerrain, preview.Tiles[1].Status);
        Assert.Equal(PlacementTileStatus.NotInTerritory, preview.Tiles[2].Status);
        Assert.Equal(PlacementTileStatus.Valid, preview.Tiles[3].Status);
        Assert.Equal(PlacementTileStatus.OverlapsPlanned, preview.Tiles[4].Status);
        Assert.Equal(1, preview.NewTileCount);
    }

    [Fact]
    public void Road_AffordabilityLimitsTiles()
    {
        var sim = Sites.Founded();
        sim.State.Players[1].Treasury = 12;
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(55, 42), new TilePos(50, 42)))).Success);
        Assert.Equal(2, sim.State.Roads.Count);
        Assert.Equal(2, sim.State.Players[1].Treasury);
    }

    [Fact]
    public void Building_CannotBePlacedOnRoad()
    {
        var sim = Sites.Founded();
        sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(50, 41)]));
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", Sites.Residence, 0, preview));
        Assert.Equal(PlacementTileStatus.OccupiedByRoad, preview.Tiles[0].Status);
    }

    [Fact]
    public void Road_OnForestClearsTrees()
    {
        var sim = Sites.Founded();
        Assert.True(sim.Grid.IsStandingForest(Sites.ForestSite));
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([Sites.ForestSite])).Success);
        Assert.False(sim.Grid.IsStandingForest(Sites.ForestSite));
    }

    [Fact]
    public void RemoveRoad_RejectsForeignAndMissingRoads()
    {
        var sim = Sites.Founded();
        sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(50, 50)]));
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(2, new RemoveRoadCommand([new TilePos(50, 50)])).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new RemoveRoadCommand([new TilePos(50, 51)])).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new RemoveRoadCommand([])).Reason);
        Assert.Single(sim.State.Roads);
    }

    [Fact]
    public void MultipleNetworks_OnlyWarehouseNetworkConnects()
    {
        var sim = Sites.Founded();
        sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(56, 42), new TilePos(53, 42))));
        sim.ExecuteNow(1, new PlaceRoadCommand(Path(new TilePos(48, 50), new TilePos(50, 50))));
        var a = sim.Grid.NetworkAt(new TilePos(54, 42));
        var b = sim.Grid.NetworkAt(new TilePos(49, 50));
        Assert.NotEqual(0, a);
        Assert.NotEqual(0, b);
        Assert.NotEqual(a, b);
        Assert.Equal(a, sim.Grid.NetworkAt(new TilePos(57, 42))); // TP footprint is part of its network
        Assert.True(sim.Grid.NetworkHasWarehouse(a));
        Assert.False(sim.Grid.NetworkHasWarehouse(b));

        // A building next to the isolated road is not connected.
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", new TilePos(48, 48))).Success);
        sim.Tick();
        Assert.False(Sites.LastBuilding(sim).IsRoadConnected);
    }
}

public class TerritoryAndDemolishTests
{
    [Fact]
    public void Marketplace_ExtendsTerritoryOnCompletion_AndDemolishShrinksIt()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var far = new TilePos(38, 50);
        Assert.Equal(0, sim.Grid.TerritoryAt(far));
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", new TilePos(47, 48))).Success);
        var market = Sites.LastBuilding(sim);
        Assert.Equal(0, sim.Grid.TerritoryAt(far)); // under construction: no territory yet
        Sites.CompleteAll(sim);
        Assert.Equal(ConstructionState.Completed, market.Construction);
        Assert.Equal(s.Id, sim.Grid.TerritoryAt(far));

        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(market.Id)).Success);
        Assert.Equal(0, sim.Grid.TerritoryAt(far));
        Assert.Equal(s.Id, sim.Grid.TerritoryAt(new TilePos(50, 42))); // TP territory stays
    }

    [Fact]
    public void Marketplace_DoesNotTakeOtherPlayersTiles()
    {
        var sim = Sites.Founded();
        var ship2 = Sites.Ship(sim, 2);
        ship2.X = 45.5; ship2.Y = 66.5;
        Assert.True(sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation)).Success);
        var p2 = Sites.Settlement(sim, 2);
        var p2Tile = new TilePos(45, 59); // outside P1's Trading Post range (DD-035)
        Assert.Equal(p2.Id, sim.Grid.TerritoryAt(p2Tile));
        // P1 marketplace whose radius covers P2's tile; first owner keeps it.
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", new TilePos(47, 48))).Success);
        Sites.CompleteAll(sim);
        Assert.Equal(p2.Id, sim.Grid.TerritoryAt(p2Tile));
    }

    /// <summary>First 4x3 site at player 1's border with exactly <paramref name="own"/> tiles in the territory and the
    /// rest on free, unclaimed land; the origin itself lies outside.</summary>
    private static TilePos BorderSite(GameSimulation sim, int own)
    {
        var preview = new PlacementPreview();
        for (var i = 0; i < sim.Map.TileCount; i++)
        {
            var origin = new TilePos(i % sim.Map.Width, i / sim.Map.Width);
            if (sim.Grid.TerritoryAt(origin) != 0) continue;
            var tiles = Footprint.Tiles(origin, 4, 3, 0).ToList();
            if (tiles.Count(t => sim.Grid.TerritoryOwnerAt(t) == 1) != own) continue;
            PlacementCheck.CheckBuilding(sim, 1, "marketplace", origin, 0, preview);
            if (preview.Tiles.All(t => t.Status is PlacementTileStatus.Valid or PlacementTileStatus.NotInTerritory)) return origin;
        }
        throw new InvalidOperationException($"no border site with {own} own tiles");
    }

    [Fact]
    public void Marketplace_ThreeOwnTilesAreEnough_AndCompletionClaimsTheRest()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var origin = BorderSite(sim, own: 3);
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "marketplace", origin, 0, preview));
        Assert.All(preview.Tiles, t => Assert.Equal(PlacementTileStatus.Valid, t.Status));
        Assert.Equal(s.Id, preview.Items[0].SettlementId);

        var wood = s.GetAmount("wood");
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", origin)).Success);
        Assert.Equal(wood - 10, s.GetAmount("wood"));
        Assert.Equal(s.Id, Sites.LastBuilding(sim).SettlementId);
        Assert.Equal(0, sim.Grid.TerritoryAt(origin)); // under construction: no territory yet

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var run in new[] { sim, loaded })
        {
            Sites.CompleteAll(run);
            Assert.All(Footprint.Tiles(origin, 4, 3, 0), t => Assert.Equal(s.Id, run.Grid.TerritoryAt(t)));
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Marketplace_TwoOwnTilesAreNotEnough()
    {
        var sim = Sites.Founded();
        var result = sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", BorderSite(sim, own: 2)));
        Assert.Equal(CommandRejectReason.NotInTerritory, result.Reason);
    }

    [Fact]
    public void Marketplace_OverTheBorder_RejectsForeignAndOccupiedTiles()
    {
        var sim = Sites.Founded();
        var origin = BorderSite(sim, own: 3);
        var idx = sim.Map.Index(origin);
        var preview = new PlacementPreview();

        sim.Grid.AddRoad(origin, 2, 0);
        PlacementCheck.CheckBuilding(sim, 1, "marketplace", origin, 0, preview);
        Assert.Equal(PlacementTileStatus.OccupiedByRoad, preview.Tiles[0].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", origin)).Reason);
        sim.Grid.RemoveRoad(origin);

        var ship2 = Sites.Ship(sim, 2);
        ship2.X = 45.5; ship2.Y = 66.5;
        Assert.True(sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation)).Success);
        sim.State.TerritorySettlement[idx] = Sites.Settlement(sim, 2).Id;
        PlacementCheck.CheckBuilding(sim, 1, "marketplace", origin, 0, preview);
        Assert.Equal(PlacementTileStatus.ForeignTerritory, preview.Tiles[0].Status);
        Assert.Equal(CommandRejectReason.NotInTerritory, sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", origin)).Reason);
    }

    [Fact]
    public void OtherBuildings_StillNeedTheWholeFootprintInTerritory()
    {
        var sim = Sites.Founded();
        var market = BorderSite(sim, own: 3);
        var house = Footprint.Tiles(market, 3, 2, 0).First(o =>
            Footprint.Tiles(o, 2, 2, 0).Count(t => sim.Grid.TerritoryOwnerAt(t) == 1) is > 0 and < 4);
        Assert.Equal(CommandRejectReason.NotInTerritory, sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", house)).Reason);
    }

    [Fact]
    public void Demolish_UnderConstructionRefundsFully()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var treasury = sim.State.Players[1].Treasury;
        sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence));
        var b = Sites.LastBuilding(sim);
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(b.Id)).Success);
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        Assert.Equal(30, s.GetAmount("wood"));
        Assert.False(sim.State.Buildings.ContainsKey(b.Id));
        Assert.Equal(0, sim.Grid.BuildingAt(Sites.Residence));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingDemolished && e.EntityId == b.Id);
    }

    [Fact]
    public void Demolish_CompletedRefundsFractionAndStoredGoods()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Sites.CoastalSite));
        var b = Sites.LastBuilding(sim);
        Sites.CompleteAll(sim);
        b.OutputStorage["food"] = 4;
        var treasury = sim.State.Players[1].Treasury;
        var wood = s.GetAmount("wood");
        var tools = s.GetAmount("tools");
        var food = s.GetAmount("food");
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(b.Id)).Success);
        Assert.Equal(treasury + 50, sim.State.Players[1].Treasury); // 100 × 0.5
        Assert.Equal(wood + 2, s.GetAmount("wood")); // floor(5 × 0.5)
        Assert.Equal(tools + 1, s.GetAmount("tools")); // floor(3 × 0.5)
        Assert.Equal(food + 4, s.GetAmount("food"));
        // Tiles free again.
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Sites.CoastalSite)).Success);
    }

    [Fact]
    public void Demolish_RejectsTradingPostForeignAndUnknown()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence));
        // DD-026: only blocked while other buildings exist (see TradingPostDemolishTests).
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new DemolishBuildingCommand(s.TradingPostBuildingId)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new DemolishBuildingCommand(Sites.LastBuilding(sim).Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new DemolishBuildingCommand(99999)).Reason);
    }

    [Fact]
    public void StorageExtension_RaisesCapacityWhenCompleted()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        PlacementTests.SetPioneers(sim, sim.Content.GetBuilding("storage_extension").Unlock!.MinResidents);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("storage_extension", Sites.InlandGrass)).Success);
        var ext = Sites.LastBuilding(sim);
        Assert.Equal(30, s.Capacity);
        Sites.CompleteAll(sim);
        Assert.Equal(80, s.Capacity);
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(ext.Id)).Success);
        Assert.Equal(30, s.Capacity);
    }
}

public class GridShapeTests
{
    [Fact]
    public void LPath_HorizontalThenVertical()
    {
        var list = new List<TilePos>();
        GridShapes.LPath(new TilePos(0, 0), new TilePos(3, 2), list);
        Assert.Equal([new(0, 0), new(1, 0), new(2, 0), new(3, 0), new(3, 1), new(3, 2)], list);
        GridShapes.LPath(new TilePos(3, 2), new TilePos(0, 0), list, horizontalFirst: false);
        Assert.Equal([new(3, 2), new(3, 1), new(3, 0), new(2, 0), new(1, 0), new(0, 0)], list);
        GridShapes.LPath(new TilePos(5, 5), new TilePos(5, 5), list);
        Assert.Equal([new TilePos(5, 5)], list);
    }

    [Fact]
    public void RectangleFill_StepsByFootprintInDragDirection()
    {
        var list = new List<TilePos>();
        GridShapes.RectangleFill(new TilePos(10, 10), new TilePos(7, 7), 2, 2, 0, list);
        Assert.Equal([new(10, 10), new(8, 10), new(10, 8), new(8, 8)], list);
        GridShapes.RectangleFill(new TilePos(0, 0), new TilePos(5, 1), 2, 3, 1, list); // rotated 3×2
        Assert.Equal([new(0, 0), new(3, 0)], list);
        GridShapes.RectangleFill(new TilePos(0, 0), new TilePos(0, 0), 2, 2, 0, list);
        Assert.Single(list);
    }
}

public class ConstructionPersistenceTests
{
    [Fact]
    public void SaveLoad_RebuildsGridCachesAndContinuesIdentically()
    {
        var sim = Sites.Founded(seed: 9);
        sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence));
        sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.ForestSite));
        var path = new List<TilePos>();
        GridShapes.LPath(new TilePos(56, 42), new TilePos(52, 42), path);
        sim.ExecuteNow(1, new PlaceRoadCommand(path));
        sim.ExecuteNow(1, new PlaceBuildingCommand("marketplace", new TilePos(47, 48)));
        sim.RunTicks(30);

        var bytes = SaveGameSerializer.SerializeState(sim.State);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(bytes));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        for (var i = 0; i < sim.Map.TileCount; i++)
        {
            Assert.Equal(sim.Grid.BuildingAt(i), loaded.Grid.BuildingAt(i));
            Assert.Equal(sim.Grid.HasRoad(i), loaded.Grid.HasRoad(i));
            Assert.Equal(sim.Grid.IsStandingForest(i), loaded.Grid.IsStandingForest(i));
        }
        Assert.False(loaded.Grid.IsStandingForest(Sites.ForestSite));
        Assert.True(loaded.Grid.IsConnected(loaded.State.Buildings.Values.First(b => b.Origin == Sites.Residence)));

        sim.RunTicks(500);
        loaded.RunTicks(500);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void ConstructionCommands_SerializeRoundTrip()
    {
        IGameCommand[] commands =
        [
            new FoundSettlementCommand(3, new TilePos(56, 41), 1),
            new PlaceBuildingCommand("forester", new TilePos(4, 5), 2),
            new PlaceBuildingsCommand("pioneer_residence", [new TilePos(1, 2), new TilePos(3, 2)], 0),
            new PlaceRoadCommand([new TilePos(1, 1), new TilePos(2, 1)]),
            new RemoveRoadCommand([new TilePos(1, 1)]),
            new DemolishBuildingCommand(17),
        ];
        foreach (var cmd in commands)
        {
            var json = CommandSerializer.Serialize(cmd);
            var back = CommandSerializer.Deserialize(json);
            Assert.Equal(cmd.GetType(), back.GetType());
            Assert.Equal(json, CommandSerializer.Serialize(back));
        }
    }

    [Fact]
    public void QueuedCommands_SameInputsSameState()
    {
        string Run()
        {
            var sim = Sites.NewSim(seed: 5);
            sim.Submit(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
            sim.Tick();
            var origins = new List<TilePos>();
            GridShapes.RectangleFill(new TilePos(46, 46), new TilePos(51, 49), 2, 2, 0, origins);
            sim.Submit(1, new PlaceBuildingsCommand("pioneer_residence", origins));
            var path = new List<TilePos>();
            GridShapes.LPath(new TilePos(55, 44), new TilePos(45, 50), path);
            sim.Submit(1, new PlaceRoadCommand(path));
            sim.RunTicks(300);
            return System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeStateJson(sim.State));
        }
        Assert.Equal(Run(), Run());
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Construction;

public class PlacementTests
{
    [Fact]
    public void PlaceResidence_PaysCostsAndStartsConstruction()
    {
        var sim = Sites.Founded();
        var s = Sites.Settlement(sim);
        var treasury = sim.State.Players[1].Treasury;
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence));
        Assert.True(r.Success, r.ToString());
        var b = Sites.LastBuilding(sim);
        Assert.Equal(ConstructionState.UnderConstruction, b.Construction);
        Assert.Equal(ProductionStatus.UnderConstruction, b.Status);
        Assert.Equal(SimTime.SecondsToTicks(sim.Content.GetBuilding(b.DefId).BuildTimeSeconds), b.ConstructionTicksRemaining);
        Assert.Equal(0, b.Residence!.Residents);
        Assert.Equal(treasury - 20, sim.State.Players[1].Treasury);
        Assert.Equal(27, s.GetAmount("wood")); // 30 stored (Trading Post I) - 3
        Assert.Equal(b.Id, sim.Grid.BuildingAt(new TilePos(51, 42)));
    }

    [Fact]
    public void Construction_CompletesAfterBuildTime()
    {
        var sim = Sites.Founded();
        sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence));
        var b = Sites.LastBuilding(sim);
        sim.RunTicks(b.ConstructionTicksRemaining - 1);
        Assert.Equal(ConstructionState.UnderConstruction, b.Construction);
        sim.Tick();
        Assert.Equal(ConstructionState.Completed, b.Construction);
        Assert.Equal(1, b.Residence!.Residents); // DD-045: a new pioneer house starts with 1 of 2 residents
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingCompleted && e.EntityId == b.Id);
    }

    [Fact]
    public void PerTileStatus_ReportsEachTile()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        // 2×2 at (58,44): x=58 beach (reserved for coastal buildings, DD-015), x=59 water.
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(58, 44), 0, preview));
        Assert.Equal(4, preview.Tiles.Count);
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.Water, preview.Tiles[1].Status);
        Assert.Equal(CommandRejectReason.InvalidPlacement, preview.PrimaryReason);
        Assert.Equal(20, preview.RequestedCoins);
        Assert.Equal(0, preview.TotalCoins);

        // Overlapping the Trading Post.
        PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(56, 40), 0, preview);
        Assert.Equal(PlacementTileStatus.OccupiedByBuilding, preview.Tiles[3].Status);

        // Rock tile.
        PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", Sites.Rock, 0, preview);
        Assert.Equal(PlacementTileStatus.UnbuildableTerrain, preview.Tiles[0].Status);

        // Out of bounds.
        PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(-1, 0), 0, preview);
        Assert.Equal(PlacementTileStatus.OutOfBounds, preview.Tiles[0].Status);

        // Outside any territory.
        PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(32, 45), 0, preview);
        Assert.All(preview.Tiles, t => Assert.Equal(PlacementTileStatus.NotInTerritory, t.Status));
        Assert.Equal(CommandRejectReason.NotInTerritory, preview.PrimaryReason);
    }

    [Fact]
    public void ValidPreview_ReportsCostAndConnection()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", Sites.Residence, 0, preview));
        Assert.True(preview.AllValid);
        Assert.Equal(20, preview.TotalCoins);
        var s = Sites.Settlement(sim);
        Assert.Equal(new GoodAmount(s.Id, "wood", 3), Assert.Single(preview.TotalGoods));
        Assert.False(preview.WouldBeConnected);
        // Directly adjacent to the Trading Post (warehouse) counts as connected.
        PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(55, 41), 0, preview);
        Assert.True(preview.WouldBeConnected);
    }

    [Fact]
    public void Rotation_SwapsFootprint()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        // Chapel is 2×1; rotated it is 1×2.
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "chapel", new TilePos(48, 46), 1, preview), preview.PrimaryReason.ToString());
        Assert.Equal(2, preview.Tiles.Count);
        Assert.Contains(preview.Tiles, t => t.Pos == new TilePos(48, 47));
        Assert.DoesNotContain(preview.Tiles, t => t.Pos == new TilePos(48, 48));
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("chapel", new TilePos(48, 46), 5)).Success);
        var chapel = Sites.LastBuilding(sim);
        Assert.Equal(1, chapel.Rotation);
        Assert.Equal(chapel.Id, sim.Grid.BuildingAt(new TilePos(48, 47)));
        Assert.Equal(0, sim.Grid.BuildingAt(new TilePos(48, 48)));
    }

    [Fact]
    public void Coastal_RequiredForFishermansHut()
    {
        var sim = Sites.Founded();
        Assert.Equal(CommandRejectReason.NotCoastal, sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Sites.InlandGrass)).Reason);
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("fishermans_hut", Sites.CoastalSite)).Success);
    }

    [Fact]
    public void Fertility_SugarcaneNotOnWestIsle()
    {
        var sim = Sites.Founded();
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand("sugarcane_plantation", Sites.InlandGrass));
        Assert.Equal(CommandRejectReason.MissingFertility, r.Reason);
    }

    [Fact]
    public void Unlock_RequiresResidents()
    {
        var sim = Sites.Founded();
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlaceBuildingCommand("storage_extension", Sites.InlandGrass)).Reason);
        SetPioneers(sim, sim.Content.GetBuilding("storage_extension").Unlock!.MinResidents);
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand("storage_extension", Sites.InlandGrass));
        Assert.True(r.Success, r.ToString());
    }

    [Fact]
    public void Forester_PlaceableWithoutTrees_PreviewCountsTreesInRange()
    {
        // DD-011: trees can be planted after building, so a forester is not tied to existing forest.
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "forester", Sites.InlandGrass, 0, preview));
        Assert.Equal(-1, preview.NaturalResourceTiles);
        var bare = preview.HarvestTiles;
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "forester", Sites.ForestSite, 0, preview));
        Assert.True(preview.HarvestTiles >= 8, preview.HarvestTiles.ToString());
        Assert.Equal(preview.HarvestTiles, preview.HarvestReadyTiles);
        Assert.True(preview.HarvestTiles > bare);
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "sheep_farm", Sites.InlandGrass, 0, preview));
        Assert.Equal(-1, preview.HarvestTiles);
    }

    [Fact]
    public void Forest_BuildingClearsTreesAndReducesForesterCount()
    {
        var sim = Sites.Founded();
        var forest = sim.Content.FindNaturalResource("forest")!;
        var probe = new TilePos(46, 38); // grass next to the forest belt
        var before = sim.Grid.CountNaturalResource(forest, probe, 2, 2, 4);
        Assert.True(sim.Grid.IsStandingForest(Sites.ForestSite));

        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.ForestSite)).Success);
        Assert.False(sim.Grid.IsStandingForest(Sites.ForestSite));
        Assert.Contains(sim.Map.Index(Sites.ForestSite), sim.State.ClearedForestTiles);
        var after = sim.Grid.CountNaturalResource(forest, probe, 2, 2, 4);
        Assert.Equal(before - 4, after);

        // Trees do not regrow after demolishing.
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(Sites.LastBuilding(sim).Id)).Success);
        Assert.Equal(after, sim.Grid.CountNaturalResource(forest, probe, 2, 2, 4));
    }

    [Fact]
    public void Costs_InsufficientFundsAndResources()
    {
        var sim = Sites.Founded();
        sim.State.Players[1].Treasury = 10;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence)).Reason);
        sim.State.Players[1].Treasury = 1000;
        var s = Sites.Settlement(sim);
        s.Inventory["wood"] = 5;
        s.ReservedOut["wood"] = 3; // reserved goods are not available
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence)).Reason);
        Assert.Equal(5, s.GetAmount("wood"));
        Assert.Equal(1000, sim.State.Players[1].Treasury);
    }

    [Fact]
    public void NonPlaceableAndUnknownBuildingsRejected()
    {
        var sim = Sites.Founded();
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new PlaceBuildingCommand("trading_post", Sites.Residence)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new PlaceBuildingCommand("settler_residence", Sites.Residence)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new PlaceBuildingCommand("triumphal_arch", Sites.Residence)).Reason);
    }

    [Fact]
    public void Occupied_SecondBuildingOnSameTilesRejected()
    {
        var sim = Sites.Founded();
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence)).Success);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Sites.Residence.Offset(1, 1))).Reason);
    }

    [Fact]
    public void Batch_RectanglePlacesNonOverlappingResidences()
    {
        var sim = Sites.Founded();
        var origins = new List<TilePos>();
        GridShapes.RectangleFill(new TilePos(47, 46), new TilePos(52, 49), 2, 2, 0, origins);
        Assert.Equal(6, origins.Count);
        var r = sim.ExecuteNow(1, new PlaceBuildingsCommand("pioneer_residence", origins));
        Assert.True(r.Success, r.ToString());
        Assert.Equal(6, sim.State.Buildings.Values.Count(b => b.DefId == "pioneer_residence"));
        Assert.Equal(30 - 18, Sites.Settlement(sim).GetAmount("wood"));
    }

    [Fact]
    public void Batch_PartialSuccess_ReportsFailedItems()
    {
        var sim = Sites.Founded();
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(48, 47)])).Success); // blocks item 1
        sim.State.Players[1].Treasury = 20 * 3 + 5; // enough coins for 3 residences only
        sim.DrainEvents();
        var origins = new List<TilePos>();
        GridShapes.RectangleFill(new TilePos(46, 46), new TilePos(53, 47), 2, 2, 0, origins); // 4 in a row
        Assert.Equal(4, origins.Count);

        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuildings(sim, 1, "pioneer_residence", origins, 0, preview));
        Assert.Equal(3, preview.ValidCount);
        Assert.Equal(CommandRejectReason.InvalidPlacement, preview.Items[1].Reason);
        Assert.Equal(60, preview.TotalCoins);
        Assert.Equal(80, preview.RequestedCoins);

        Assert.True(sim.ExecuteNow(1, new PlaceBuildingsCommand("pioneer_residence", origins)).Success);
        Assert.Equal(3, sim.State.Buildings.Values.Count(b => b.DefId == "pioneer_residence"));
        var events = sim.DrainEvents();
        var rejected = Assert.Single(events, e => e.Type == SimEventType.CommandRejected);
        Assert.Equal(1, rejected.Value);
        Assert.Equal(5, sim.State.Players[1].Treasury);

        // Now coins only allow none: remaining items fail with InsufficientFunds.
        GridShapes.RectangleFill(new TilePos(46, 44), new TilePos(49, 45), 2, 2, 0, origins);
        Assert.False(PlacementCheck.CheckBuildings(sim, 1, "pioneer_residence", origins, 0, preview));
        Assert.All(preview.Items, i => Assert.Equal(CommandRejectReason.InsufficientFunds, i.Reason));
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new PlaceBuildingsCommand("pioneer_residence", origins)).Reason);
    }

    [Fact]
    public void Batch_OverlappingItemsMarkedPlanned()
    {
        var sim = Sites.Founded();
        var preview = new PlacementPreview();
        PlacementCheck.CheckBuildings(sim, 1, "pioneer_residence", [new TilePos(46, 46), new TilePos(47, 46)], 0, preview);
        Assert.True(preview.Items[0].IsValid);
        Assert.False(preview.Items[1].IsValid);
        Assert.Contains(preview.Tiles, t => t.ItemIndex == 1 && t.Status == PlacementTileStatus.OverlapsPlanned);
    }

    [Fact]
    public void Batch_CumulativeGoodsLimitItems()
    {
        var sim = Sites.Founded();
        Sites.Settlement(sim).Inventory["wood"] = 7; // 2 residences
        var origins = new List<TilePos>();
        GridShapes.RectangleFill(new TilePos(46, 46), new TilePos(51, 47), 2, 2, 0, origins);
        var preview = new PlacementPreview();
        PlacementCheck.CheckBuildings(sim, 1, "pioneer_residence", origins, 0, preview);
        Assert.Equal(2, preview.ValidCount);
        Assert.Equal(CommandRejectReason.InsufficientResources, preview.Items[2].Reason);
    }

    [Fact]
    public void Preview_IsReusableAndDoesNotMutateState()
    {
        var sim = Sites.Founded();
        var before = IslandEconomyRTS.Simulation.Save.SaveGameSerializer.SerializeStateJson(sim.State);
        var preview = new PlacementPreview();
        for (var i = 0; i < 50; i++)
        {
            PlacementCheck.CheckBuilding(sim, 1, "pioneer_residence", new TilePos(40 + i % 20, 40), i, preview);
            Assert.Equal(4, preview.Tiles.Count);
        }
        Assert.Equal(before, IslandEconomyRTS.Simulation.Save.SaveGameSerializer.SerializeStateJson(sim.State));
    }

    [Fact]
    public void LimitPerSettlement_TradingPostCannotBePlaced_ShipyardOnCoast()
    {
        var sim = Sites.Founded();
        SetPioneers(sim, 120);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.Validate(1, new PlaceBuildingCommand("small_shipyard", new TilePos(56, 48))).Reason);
        sim.State.Buildings.Values.Single(b => b.Residence is not null).Residence!.TierId = "settlers";
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.Validate(1, new PlaceBuildingCommand("small_shipyard", new TilePos(56, 48))).Reason);
        Sites.Settlement(sim).Inventory["bricks"] = 3;
        Assert.Equal(CommandRejectReason.NotCoastal, sim.ExecuteNow(1, new PlaceBuildingCommand("small_shipyard", Sites.InlandGrass)).Reason);
        var r = sim.ExecuteNow(1, new PlaceBuildingCommand("small_shipyard", new TilePos(56, 48)));
        Assert.True(r.Success, r.ToString());
        Assert.NotNull(Sites.LastBuilding(sim).Shipyard);
    }

    /// <summary>Places a residence and sets its residents (test setup for unlocks).</summary>
    internal static void SetPioneers(GameSimulation sim, int residents)
    {
        var s = Sites.Settlement(sim);
        var res = sim.State.Buildings.Values.FirstOrDefault(b => b.SettlementId == s.Id && b.Residence is not null);
        if (res is null)
        {
            Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", new TilePos(52, 38))).Success);
            res = Sites.LastBuilding(sim);
        }
        res.Residence!.Residents = residents;
    }
}

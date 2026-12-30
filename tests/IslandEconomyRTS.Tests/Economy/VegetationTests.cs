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

/// <summary>DD-011 tile vegetation: planting trees and crop fields, clearing, construction clearing, saves.</summary>
public class VegetationTests
{
    private static readonly TilePos Grass = Sites.Residence;          // (50,41) grass in P1 territory
    private static readonly TilePos Grass2 = new(51, 41);
    private static readonly TilePos Grass3 = new(53, 41);
    private static readonly TilePos Beach = new(58, 44);
    private static readonly TilePos Outside = new(32, 45);            // west_isle, unclaimed

    private static int Idx(GameSimulation sim, TilePos p) => sim.Map.Index(p);

    [Fact]
    public void Fixture_TilesHaveExpectedTerrain()
    {
        var sim = Sites.Founded();
        Assert.Equal(TerrainType.Grass, sim.Map.GetTerrain(Idx(sim, Grass)));
        Assert.Equal(TerrainType.Grass, sim.Map.GetTerrain(Idx(sim, Grass2)));
        Assert.Equal(TerrainType.Grass, sim.Map.GetTerrain(Idx(sim, Grass3)));
        Assert.Equal(TerrainType.Beach, sim.Map.GetTerrain(Idx(sim, Beach)));
        Assert.Equal(TerrainType.Forest, sim.Map.GetTerrain(Idx(sim, Sites.ForestSite)));
    }

    [Fact]
    public void PlantTree_OnGrass_PaysAndGrowsOverTime()
    {
        var sim = Sites.Founded();
        var treasury = sim.State.Players[1].Treasury;
        var version = sim.Grid.Version;
        var r = sim.ExecuteNow(1, new PlantCommand([Grass, Grass3], null));
        Assert.True(r.Success, r.ToString());
        Assert.Equal(treasury - 2 * sim.Content.Balance.TreePlantCost.Coins, sim.State.Players[1].Treasury);
        Assert.True(sim.Grid.Version > version);

        var growth = SimTime.SecondsToTicks(sim.Content.Balance.TreeGrowthSeconds);
        foreach (var p in new[] { Grass, Grass3 })
        {
            var tree = sim.Grid.TreeAt(Idx(sim, p));
            Assert.NotNull(tree);
            Assert.Equal(VegetationKind.Tree, tree!.Kind);
            Assert.Null(tree.Crop);
            Assert.Equal(1, tree.OwnerId);
            Assert.Equal(sim.State.Tick + growth, tree.ReadyTick);
            Assert.True(sim.Grid.HasTree(Idx(sim, p)));
            Assert.False(sim.Grid.HasGrownTree(Idx(sim, p), sim.State.Tick));
            Assert.True(sim.Grid.HasGrownTree(Idx(sim, p), tree.ReadyTick));
            Assert.Same(tree, sim.State.Vegetation[Idx(sim, p)]);
        }
    }

    [Fact]
    public void PlantField_OnGrass_RipensAfterCropGrowth()
    {
        var sim = Sites.Founded();
        var treasury = sim.State.Players[1].Treasury;
        var crop = sim.Content.FindCrop("grain")!;
        Assert.True(Eco.PlantField(sim, [Grass], "grain").Success);
        Assert.Equal(treasury - crop.PlantCost.Coins, sim.State.Players[1].Treasury);
        var field = sim.Grid.FieldAt(Grass)!;
        Assert.Equal(VegetationKind.Field, field.Kind);
        Assert.Equal("grain", field.Crop);
        Assert.Null(sim.Grid.TreeAt(Idx(sim, Grass)));
        var ready = sim.State.Tick + SimTime.SecondsToTicks(crop.GrowthSeconds);
        Assert.Equal(ready, field.ReadyTick);
        Assert.False(sim.Grid.IsRipeField(Idx(sim, Grass), "grain", ready - 1));
        Assert.True(sim.Grid.IsRipeField(Idx(sim, Grass), "grain", ready));
        Assert.False(sim.Grid.IsRipeField(Idx(sim, Grass), "sugarcane", ready));
        Assert.False(sim.Grid.HasGrownTree(Idx(sim, Grass), ready));
    }

    [Fact]
    public void Plant_Rejections()
    {
        var sim = Sites.Founded();
        // Outside territory.
        Assert.Equal(CommandRejectReason.NotInTerritory, sim.ExecuteNow(1, new PlantCommand([Outside], null)).Reason);
        // Another player has no territory here.
        Assert.Equal(CommandRejectReason.NotInTerritory, sim.ExecuteNow(2, new PlantCommand([Grass], null)).Reason);
        // Island lacks sugarcane fertility.
        Assert.Equal(CommandRejectReason.MissingFertility, sim.ExecuteNow(1, new PlantCommand([Grass], "sugarcane")).Reason);
        // Unknown crop.
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new PlantCommand([Grass], "rice")).Reason);
        // Fields need grass: not beach, not (standing or cleared) forest.
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Beach], "grain")).Reason);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Sites.ForestSite], "grain")).Reason);
        // DD-020: no trees on the beach.
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Beach], null)).Reason);
        // Standing natural forest already has a tree.
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Sites.ForestSite], null)).Reason);
        // Occupied by a building or road.
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Sites.TradingPost], null)).Reason);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([Grass2])).Success);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Grass2], null)).Reason);
        // Occupied by vegetation.
        Assert.True(Eco.PlantField(sim, [Grass], "grain").Success);
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlantCommand([Grass], null)).Reason);
        // No coins.
        sim.State.Players[1].Treasury = 4;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new PlantCommand([Grass3], null)).Reason);
        // Empty list.
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new PlantCommand([], null)).Reason);

        var preview = new PlacementPreview();
        PlacementCheck.CheckPlanting(sim, 1, [Beach, Sites.ForestSite, Grass], "grain", preview);
        Assert.Equal(PlacementTileStatus.UnsuitableTerrain, preview.Tiles[0].Status);
        Assert.Equal(PlacementTileStatus.OccupiedByVegetation, preview.Tiles[1].Status);
        Assert.Equal(PlacementTileStatus.OccupiedByVegetation, preview.Tiles[2].Status);
        PlacementCheck.CheckPlanting(sim, 1, [Beach], null, preview);
        Assert.Equal(PlacementTileStatus.BeachReserved, preview.Tiles[0].Status);
    }

    /// <summary>DD-121: fields unlock together with the building that harvests them, trees are always open.</summary>
    [Fact]
    public void PlantField_LockedUntilItsFarmIsUnlocked()
    {
        var sim = Sites.Founded();
        var farm = sim.Content.FindCropFarm("grain")!;
        Assert.Equal("grain_farm", farm.Id);
        var treasury = sim.State.Players[1].Treasury;
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlantCommand([Grass], "grain")).Reason);
        Assert.Null(sim.Grid.FieldAt(Grass));
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Grass3], null)).Success);

        var house = Eco.Force(sim, "settler_residence", Sites.InlandGrass);
        house.Residence!.Residents = farm.Unlock!.MinResidents - 1;
        Assert.False(ConstructionRules.IsUnlocked(sim, 1, farm));
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new PlantCommand([Grass], "grain")).Reason);
        house.Residence.Residents = farm.Unlock.MinResidents;
        Assert.True(ConstructionRules.IsUnlocked(sim, 1, farm));
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Grass], "grain")).Success);
    }

    [Fact]
    public void PlantField_RemainsAvailableAfterDemolitionBeforeFirstTick()
    {
        var sim = Sites.Founded();
        var house = Eco.Force(sim, "aristocrat_residence", Sites.InlandGrass);
        house.Residence!.Residents = sim.Content.FindCropFarm("grain")!.Unlock!.MinResidents;
        Assert.True(sim.ExecuteNow(1, new DemolishBuildingCommand(house.Id)).Success);
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Grass], "grain")).Success);
    }

    [Fact]
    public void EveryCrop_HasAPlayerFarmThatUnlocksIt()
    {
        var content = Sites.NewSim().Content;
        Assert.All(content.Crops, c => Assert.NotNull(content.FindCropFarm(c.Id)?.Unlock));
    }

    [Fact]
    public void Plant_PartialSuccess_ChargesOnlyValidTilesAndStopsWhenBroke()
    {
        var sim = Sites.Founded();
        var cost = sim.Content.Balance.TreePlantCost.Coins;
        sim.State.Players[1].Treasury = cost; // enough for one tree
        sim.DrainEvents();
        var r = sim.ExecuteNow(1, new PlantCommand([Outside, Grass, Grass, Grass3], null));
        Assert.True(r.Success, r.ToString());
        Assert.Equal(0, sim.State.Players[1].Treasury);
        Assert.NotNull(sim.Grid.TreeAt(Idx(sim, Grass)));
        Assert.Null(sim.Grid.VegetationAt(Grass3));
        Assert.Single(sim.State.Vegetation);
        var rejected = sim.PendingEvents.Where(e => e.Type == SimEventType.CommandRejected).Select(e => (e.Value, e.Reason)).ToList();
        Assert.Equal([(0, CommandRejectReason.NotInTerritory), (2, CommandRejectReason.InvalidPlacement),
            (3, CommandRejectReason.InsufficientFunds)], rejected);
    }

    [Fact]
    public void PlantTree_OnClearedForest_RestoresForest_ClearKeepsItCleared()
    {
        var sim = Sites.Founded();
        var idx = Idx(sim, Sites.ForestSite);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([Sites.ForestSite])).Success);
        Assert.Contains(idx, sim.State.ClearedForestTiles);
        Assert.True(sim.ExecuteNow(1, new RemoveRoadCommand([Sites.ForestSite])).Success);
        Assert.False(sim.Grid.HasTree(idx));

        Assert.True(sim.ExecuteNow(1, new PlantCommand([Sites.ForestSite], null)).Success);
        Assert.DoesNotContain(idx, sim.State.ClearedForestTiles);
        Assert.True(sim.Grid.IsStandingForest(idx));
        Assert.True(sim.Grid.HasTree(idx));
        Assert.False(sim.Grid.HasGrownTree(idx, sim.State.Tick));

        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite])).Success);
        Assert.Null(sim.Grid.VegetationAt(idx));
        Assert.Contains(idx, sim.State.ClearedForestTiles);
        Assert.False(sim.Grid.HasTree(idx));
    }

    [Fact]
    public void ClearVegetation_OnlyOwnPlanted_NoRefund()
    {
        var sim = Sites.Founded();
        Assert.True(Eco.PlantField(sim, [Grass, Grass2], "grain").Success);
        var treasury = sim.State.Players[1].Treasury;
        // Other player cannot clear; bare tiles and natural forest outside own territory cannot be cleared.
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(2, new ClearVegetationCommand([Grass])).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new ClearVegetationCommand([UnclaimedForest(sim), Beach])).Reason);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new ClearVegetationCommand([])).Reason);

        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Grass, Beach])).Success);
        Assert.Null(sim.Grid.VegetationAt(Grass));
        Assert.NotNull(sim.Grid.FieldAt(Grass2));
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        Assert.True(sim.Grid.IsStandingForest(Sites.ForestSite));
    }

    /// <summary>A standing natural forest tile on the map that no settlement claims.</summary>
    private static TilePos UnclaimedForest(GameSimulation sim)
    {
        for (var i = 0; i < sim.Map.Width * sim.Map.Height; i++)
        {
            var p = sim.Map.PosOf(i);
            if (sim.Grid.IsStandingForest(i) && sim.Grid.TerritoryAt(p) == 0) return p;
        }
        throw new InvalidOperationException("map has no unclaimed forest");
    }

    [Fact]
    public void ClearVegetation_NaturalForestInOwnTerritory_StaysClearedAndSaves()
    {
        // DD-012: natural trees in own territory can be cleared for free; they do not regrow until replanted.
        var sim = Sites.Founded();
        var idx = Idx(sim, Sites.ForestSite);
        Assert.Equal(1, sim.Grid.TerritoryOwnerAt(Sites.ForestSite));
        var treasury = sim.State.Players[1].Treasury;
        var version = sim.Grid.Version;

        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(2, new ClearVegetationCommand([Sites.ForestSite])).Reason);
        var r = sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite]));
        Assert.True(r.Success, r.ToString());
        Assert.False(sim.Grid.IsStandingForest(idx));
        Assert.False(sim.Grid.HasTree(idx));
        Assert.Contains(idx, sim.State.ClearedForestTiles);
        Assert.Equal(treasury, sim.State.Players[1].Treasury);
        Assert.True(sim.Grid.Version > version);
        // Nothing left to clear on the tile.
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite])).Reason);

        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var game in new[] { sim, loaded })
        {
            game.RunTicks(SimTime.SecondsToTicks(game.Content.Balance.TreeGrowthSeconds) + 20);
            Assert.False(game.Grid.HasTree(idx));
            Assert.True(game.ExecuteNow(1, new PlantCommand([Sites.ForestSite], null)).Success);
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void ClearVegetation_MixedTiles_ClearsNaturalAndOwnPlanted()
    {
        var sim = Sites.Founded();
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Grass], null)).Success);
        var unclaimed = UnclaimedForest(sim);
        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Grass, Sites.ForestSite, unclaimed])).Success);
        Assert.Null(sim.Grid.VegetationAt(Grass));
        Assert.False(sim.Grid.IsStandingForest(Sites.ForestSite));
        Assert.True(sim.Grid.IsStandingForest(unclaimed));
    }

    [Fact]
    public void BuildingAndRoad_ClearVegetation()
    {
        var sim = Sites.Founded();
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Grass, new TilePos(51, 42), Grass3], null)).Success);
        // Vegetation does not block construction; the residence footprint (50..51, 41..42) clears it.
        Assert.True(sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", Grass)).Success);
        Assert.Null(sim.Grid.VegetationAt(Grass));
        Assert.Null(sim.Grid.VegetationAt(new TilePos(51, 42)));
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([Grass3])).Success);
        Assert.Null(sim.Grid.VegetationAt(Grass3));
        Assert.Empty(sim.State.Vegetation);
    }

    [Fact]
    public void ResetGrowth_FellsNaturalTreeAndRegrows()
    {
        var sim = Sites.Founded();
        var idx = Idx(sim, Sites.ForestSite);
        Assert.True(sim.Grid.HasGrownTree(idx, sim.State.Tick));
        var ready = sim.State.Tick + 100;
        Assert.True(sim.Grid.ResetGrowth(idx, ready));
        var tree = sim.Grid.TreeAt(idx)!;
        Assert.Null(tree.OwnerId);
        Assert.False(sim.Grid.HasGrownTree(idx, ready - 1));
        Assert.True(sim.Grid.HasGrownTree(idx, ready));
        Assert.True(sim.Grid.IsStandingForest(idx));
        // Bare tiles cannot be reset. A felled natural tree in own territory can be cleared (DD-012), not by others.
        Assert.False(sim.Grid.ResetGrowth(Idx(sim, Beach), ready));
        Assert.False(sim.ExecuteNow(2, new ClearVegetationCommand([Sites.ForestSite])).Success);
        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite])).Success);
        Assert.Null(sim.Grid.VegetationAt(idx));
        Assert.False(sim.Grid.IsStandingForest(idx));
    }

    [Fact]
    public void Save_RoundTripRestoresVegetationAndContinuesIdentically()
    {
        var sim = Sites.Founded();
        Assert.True(Eco.PlantField(sim, [Grass], "grain").Success);
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Grass3], null)).Success);
        sim.Grid.ResetGrowth(Idx(sim, Sites.ForestSite), sim.State.Tick + 50);
        sim.RunTicks(20);

        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(3, loaded.State.Vegetation.Count);
        Assert.Equal("grain", loaded.Grid.FieldAt(Grass)!.Crop);
        Assert.Equal(sim.Grid.FieldAt(Grass)!.ReadyTick, loaded.Grid.FieldAt(Grass)!.ReadyTick);
        Assert.Equal(1, loaded.Grid.TreeAt(Idx(loaded, Grass3))!.OwnerId);
        Assert.Null(loaded.Grid.TreeAt(Idx(loaded, Sites.ForestSite))!.OwnerId);

        foreach (var game in new[] { sim, loaded })
        {
            game.RunTicks(100);
            Assert.True(game.ExecuteNow(1, new ClearVegetationCommand([Grass3])).Success);
            Assert.True(Eco.PlantField(game, [Grass2], "grain").Success);
            game.RunTicks(100);
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void ClearedForest_BecomesGrass_ForFieldsAndPasture_UntilReplanted()
    {
        // DD-014: a forest tile without trees is grass for gameplay; a planted tree makes it forest again.
        var sim = Sites.Founded();
        var idx = Idx(sim, Sites.ForestSite);
        var pasture = sim.Content.FindNaturalResource("pasture")!;
        var probe = new TilePos(46, 38);
        Assert.Equal(TerrainType.Forest, sim.Grid.TerrainAt(idx));
        Assert.False(sim.Grid.IsUsableResourceTile(pasture, probe, 2, 2, 4, Sites.ForestSite));
        var r = Eco.PlantField(sim, [Sites.ForestSite], "grain");
        Assert.False(r.Success); // standing natural tree

        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite])).Success);
        Assert.Equal(TerrainType.Grass, sim.Grid.TerrainAt(idx));
        Assert.Equal(TerrainType.Forest, sim.Map.GetTerrain(idx));
        Assert.True(sim.Grid.IsUsableResourceTile(pasture, probe, 2, 2, 4, Sites.ForestSite));

        // A field on cleared forest, and after removing it the tile is still grass.
        r = Eco.PlantField(sim, [Sites.ForestSite], "grain");
        Assert.True(r.Success, r.ToString());
        Assert.NotNull(sim.Grid.FieldAt(Sites.ForestSite));
        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite])).Success);
        Assert.Equal(TerrainType.Grass, sim.Grid.TerrainAt(idx));

        // Replanting a tree turns it back into forest: no fields, no pasture.
        Assert.True(sim.ExecuteNow(1, new PlantCommand([Sites.ForestSite], null)).Success);
        Assert.Equal(TerrainType.Forest, sim.Grid.TerrainAt(idx));
        Assert.False(sim.Grid.IsUsableResourceTile(pasture, probe, 2, 2, 4, Sites.ForestSite));

        // Saves keep the distinction (ClearedForestTiles is part of the state).
        Assert.True(sim.ExecuteNow(1, new ClearVegetationCommand([Sites.ForestSite])).Success);
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(TerrainType.Grass, loaded.Grid.TerrainAt(idx));
    }

    [Fact]
    public void Commands_SerializeRoundTrip()
    {
        IGameCommand plant = new PlantCommand([Grass, Beach], "grain");
        var back = (PlantCommand)CommandSerializer.Deserialize(CommandSerializer.Serialize(plant));
        Assert.Equal("grain", back.Crop);
        Assert.Equal([Grass, Beach], back.Tiles);
        var tree = (PlantCommand)CommandSerializer.Deserialize(CommandSerializer.Serialize(new PlantCommand([Grass], null)));
        Assert.Null(tree.Crop);
        var clear = (ClearVegetationCommand)CommandSerializer.Deserialize(CommandSerializer.Serialize(new ClearVegetationCommand([Grass])));
        Assert.Equal([Grass], clear.Tiles);
    }

    // ---- content ----

    [Fact]
    public void Content_CropsAndTreeBalanceLoad()
    {
        var db = TestUtil.Content;
        Assert.Equal(["grain", "sugarcane", "tobacco", "spices", "cotton", "grapes", "cocoa"], db.Crops.Select(c => c.Id));
        Assert.Equal("sugarcane", db.FindCrop("sugarcane")!.Fertility);
        Assert.True(db.Balance.TreePlantCost.Coins > 0);
        Assert.True(db.Balance.TreeGrowthSeconds > 0);
    }

    private static Dictionary<string, string> Files() => new(ContentLoader.ReadEmbeddedFiles());

    [Fact]
    public void Content_ForesterAndCropFarmsUseHarvest()
    {
        var db = TestUtil.Content;
        Assert.Equal(HarvestTarget.Tree, db.GetBuilding("forester").Harvest!.Target);
        Assert.Equal("grain", db.GetBuilding("grain_farm").Harvest!.Crop);
        Assert.Equal(HarvestTarget.Field, db.GetBuilding("sugarcane_plantation").Harvest!.Target);
        Assert.Null(db.GetBuilding("sheep_farm").Harvest);
    }

    [Fact]
    public void Content_RejectsInvalidHarvestAndCrops()
    {
        var files = Files();
        const string buildings = "Content/Data/buildings.json";
        files[buildings] = files[buildings]
            .Replace("\"crop\": \"grain\"", "\"crop\": \"sugarcane\"")
            .Replace("\"id\": \"forester\",", "\"id\": \"forester\", \"naturalResource\": { \"resource\": \"forest\", \"radius\": 4, \"minTiles\": 8 },");
        const string crops = "Content/Data/crops.json";
        files[crops] = files[crops].Replace("\"fertility\": \"grain\"", "\"fertility\": \"rice\"");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, m => m.Contains("grain_farm") && m.Contains("fertility"));
        Assert.Contains(ex.Errors, m => m.Contains("forester") && m.Contains("harvest cannot be combined"));
        Assert.Contains(ex.Errors, m => m.Contains("crop 'grain'") && m.Contains("unknown fertility"));
    }
}

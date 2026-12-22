using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class MiningTests
{
    private static readonly TilePos IronSite = new(45, 36);
    private const int EastRot = 3; // 2x1 along (45,36)-(45,37), facing east onto (46,36)-(46,37)
    private static readonly TilePos AccessTile = new(46, 36);

    private static GameSimulation Unlocked()
    {
        var sim = Eco.WithRoads();
        Sites.SetResidents(sim, Eco.Force(sim, "settler_residence", new TilePos(53, 40)), 120);
        Sites.Settlement(sim).Inventory["bricks"] = 5;
        return sim;
    }

    [Fact]
    public void QuarryAcceptsOrdinaryMountain_IronMineRejectsItWithoutSpending()
    {
        var sim = Unlocked();
        Eco.Force(sim, "marketplace", new TilePos(48, 48));
        var site = new TilePos(45, 51);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(CommandRejectReason.MissingNaturalResource,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", site, EastRot)).Reason);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
        Eco.Ok(sim, new PlaceBuildingCommand("quarry", site, EastRot));
        Assert.Equal(Sites.LastBuilding(sim).Id, sim.Grid.BuildingAt(site));
        Assert.Equal(Sites.LastBuilding(sim).Id, sim.Grid.BuildingAt(site.Offset(0, 1)));
    }

    [Theory]
    [InlineData("quarry")]
    [InlineData("iron_mine")]
    public void RejectsWrongTerrain_AndPlannerCanFindValidFace(string id)
    {
        var sim = Unlocked();
        Assert.Equal(CommandRejectReason.InvalidPlacement, sim.ExecuteNow(1, new PlaceBuildingCommand(id, AccessTile)).Reason);
        var plan = SettlementPlanner.For(sim).FindSite(1, Sites.Settlement(sim), new SiteRequest(id));
        Assert.NotNull(plan);
        Assert.True(plan.IsValid);
        if (plan.Roads.Count > 0) Eco.Ok(sim, new PlaceRoadCommand(plan.Roads));
        Eco.Ok(sim, new PlaceBuildingCommand(id, plan.Origin, plan.Rotation));
        if (id == "quarry") Assert.Empty(plan.Roads);
        else Assert.True(sim.Grid.IsConnected(Sites.LastBuilding(sim)));
    }

    [Fact]
    public void OnlyMountainSitesCanOccupyRock_AndItsPortalReservesTheRoadSiteUntilDemolition()
    {
        var sim = Unlocked();
        var preview = new PlacementPreview();
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "stonemason", IronSite, 0, preview));
        Assert.Equal(PlacementTileStatus.UnbuildableTerrain, preview.Tiles[0].Status);
        Assert.False(PlacementCheck.CheckBuilding(sim, 1, "iron_mine", IronSite, 1, preview)); // faces rock
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "iron_mine", IronSite, EastRot, preview));
        Assert.Equal(2, preview.Tiles.Count);
        Assert.False(preview.WouldBeConnected);
        Eco.Ok(sim, new PlaceBuildingCommand("iron_mine", IronSite, EastRot));
        var mine = Sites.LastBuilding(sim);
        Assert.Equal(mine.Id, sim.Grid.BuildingAt(IronSite));
        Assert.Equal(mine.Id, sim.Grid.BuildingAt(IronSite.Offset(0, 1)));
        Assert.Equal(0, sim.Grid.BuildingAt(AccessTile));
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("pioneer_residence", AccessTile)).Reason);
        Assert.True(sim.Validate(1, new PlaceRoadCommand([AccessTile])).Success);
        Eco.Ok(sim, new DemolishBuildingCommand(mine.Id));
        Eco.Ok(sim, new PlaceBuildingCommand("pioneer_residence", AccessTile));
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", IronSite, EastRot)).Reason);
    }

    [Fact]
    public void PortalNeedsOwnLand_AndCanFaceAnExistingRoad()
    {
        var sim = Unlocked();
        var index = sim.Map.Index(AccessTile);
        var oldSettlement = sim.State.TerritorySettlement[index];
        sim.State.TerritorySettlement[index] = 0;
        Assert.Equal(CommandRejectReason.NotInTerritory,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", IronSite, EastRot)).Reason);
        sim.State.TerritorySettlement[index] = oldSettlement;
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(46, 9).Select(x => new TilePos(x, 36)).ToList()));
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "iron_mine", IronSite, EastRot, preview));
        Assert.True(preview.WouldBeConnected);
        Eco.Ok(sim, new PlaceBuildingCommand("iron_mine", IronSite, EastRot));
    }

    [Fact]
    public void UnsurveyedOreAndFertilityRemainHidden()
    {
        var sim = Unlocked();
        var mine = sim.Content.GetBuilding("iron_mine");
        Assert.NotNull(MiningRules.FindTarget(sim, 1, mine, IronSite, EastRot));
        sim.State.Players[1].ExploredIslands.Clear();
        Assert.Null(MiningRules.FindTarget(sim, 1, mine, IronSite, EastRot));
        Assert.Equal(CommandRejectReason.MissingNaturalResource,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", IronSite, EastRot)).Reason);
        Assert.Equal(CommandRejectReason.MissingFertility,
            sim.ExecuteNow(1, new PlaceBuildingCommand("grain_farm", Sites.InlandGrass)).Reason);
    }

    [Fact]
    public void ExtractionOnlyDeliversOnReturn_AndResumesAfterLoad()
    {
        const string id = "iron_mine", good = "iron_ore";
        var sim = Eco.WithRoads();
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(46, 9).Select(x => new TilePos(x, 38)).ToList()));
        Eco.Ok(sim, new PlaceRoadCommand([AccessTile.Offset(0, 1), AccessTile]));
        var b = Eco.Force(sim, id, IronSite, rotation: EastRot);
        var def = sim.Content.GetBuilding(id);
        var walk = SimTime.SecondsToTicks(def.Mining!.WalkSeconds);
        sim.RunTicks(walk / 2);
        var outbound = MiningRules.GetWorker(sim, b)!.Value;
        Assert.False(outbound.Extracting || outbound.Returning);
        Assert.Equal(new TilePos(45, 36), outbound.Target);
        sim.RunTicks(walk);
        var working = MiningRules.GetWorker(sim, b)!.Value;
        Assert.True(working.Extracting);
        Assert.True(working.X < outbound.X);
        sim.RunTicks(ProductionRules.CycleTicks(def, b) - b.ProductionTicks - walk / 2);
        var returning = MiningRules.GetWorker(sim, b)!.Value;
        Assert.True(returning.Returning);
        Assert.Equal(outbound.X, returning.X);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(returning, MiningRules.GetWorker(loaded, loaded.State.Buildings[b.Id]));
        sim.RunTicks(walk / 2 - 1);
        Assert.Equal(0, Eco.Total(sim, good));
        sim.Tick();
        Assert.Equal(1, Eco.Total(sim, good));
        loaded.RunTicks(walk / 2);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void CycleMustAllowTimeToMineBetweenWalks()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string path = "Content/Data/buildings.json";
        files[path] = files[path].Replace("\"walkSeconds\": 3", "\"walkSeconds\": 40");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, msg => msg.Contains("iron_mine") && msg.Contains("walking time"));
    }

    [Fact]
    public void MountainSite2x1_RequiresTwoRockTiles_AndConnectsViaEitherFrontTile()
    {
        var sim = Unlocked();
        // (45, 36) with rot 0 occupies (45,36) rock and (46,36) grass -> rejected.
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", IronSite, 0)).Reason);
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("quarry", IronSite, 0)).Reason);

        // Connect only the second front tile (46, 37) to the main road at (54, 38).
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(46, 9).Select(x => new TilePos(x, 38)).Append(new TilePos(46, 37)).ToList()));
        var preview = new PlacementPreview();
        Assert.True(PlacementCheck.CheckBuilding(sim, 1, "iron_mine", IronSite, EastRot, preview));
        Assert.True(preview.WouldBeConnected);
        Eco.Ok(sim, new PlaceBuildingCommand("iron_mine", IronSite, EastRot));
        Assert.True(sim.Grid.IsConnected(Sites.LastBuilding(sim)));
    }
}

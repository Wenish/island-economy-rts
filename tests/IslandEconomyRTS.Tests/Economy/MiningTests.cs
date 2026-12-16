using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

public class MiningTests
{
    private static readonly TilePos IronSite = new(46, 36);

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
        var site = new TilePos(46, 51);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(CommandRejectReason.MissingNaturalResource,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", site)).Reason);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
        Eco.Ok(sim, new PlaceBuildingCommand("quarry", site));
    }

    [Theory]
    [InlineData("quarry")]
    [InlineData("iron_mine")]
    public void MustTouchMountain_AndPlannerCanFindValidFace(string id)
    {
        var sim = Unlocked();
        // One empty tile between the entrance and the mountain.
        Assert.Equal(CommandRejectReason.MissingNaturalResource,
            sim.ExecuteNow(1, new PlaceBuildingCommand(id, IronSite.Offset(1, 0))).Reason);
        var plan = SettlementPlanner.For(sim).FindSite(1, Sites.Settlement(sim), new SiteRequest(id));
        Assert.True(plan?.IsValid);
        Eco.Ok(sim, new PlaceBuildingCommand(id, plan.Origin, plan.Rotation));
    }

    [Fact]
    public void UnsurveyedOreAndFertilityRemainHidden()
    {
        var sim = Unlocked();
        var mine = sim.Content.GetBuilding("iron_mine");
        Assert.NotNull(MiningRules.FindTarget(sim, 1, mine, IronSite, 0));
        sim.State.Players[1].ExploredIslands.Clear();
        Assert.Null(MiningRules.FindTarget(sim, 1, mine, IronSite, 0));
        Assert.Equal(CommandRejectReason.MissingNaturalResource,
            sim.ExecuteNow(1, new PlaceBuildingCommand("iron_mine", IronSite)).Reason);
        Assert.Equal(CommandRejectReason.MissingFertility,
            sim.ExecuteNow(1, new PlaceBuildingCommand("grain_farm", Sites.InlandGrass)).Reason);
    }

    [Theory]
    [InlineData("quarry", "stone")]
    [InlineData("iron_mine", "iron_ore")]
    public void ExtractionOnlyDeliversOnReturn_AndResumesAfterLoad(string id, string good)
    {
        var sim = Eco.WithRoads();
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(46, 9).Select(x => new TilePos(x, 38)).ToList()));
        var b = Eco.Force(sim, id, IronSite);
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
        files[path] = files[path].Replace("\"walkSeconds\": 3", "\"walkSeconds\": 10");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, msg => msg.Contains("quarry") && msg.Contains("walking time"));
    }
}

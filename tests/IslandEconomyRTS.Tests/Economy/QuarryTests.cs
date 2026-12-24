using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-008: a quarry on the mountain offers two workplaces for masons from nearby workshops.</summary>
public class QuarryTests
{
    private static readonly TilePos Rock = new(45, 36);
    private const int RockRotation = 3; // 2x1 along (45,36)-(45,37), facing east onto (46,36)-(46,37)
    private static readonly TilePos Entrance = new(46, 36);
    private static readonly TilePos Entrance2 = new(46, 37);
    private static readonly TilePos[] Workshops = [new(48, 35), new(48, 37), new(48, 39)];

    private static (GameSimulation Sim, BuildingState Quarry, BuildingState[] Masons) Setup()
    {
        var sim = Eco.WithRoads();
        var road = Enumerable.Range(35, 6).Select(y => new TilePos(50, y))
            .Concat(Enumerable.Range(51, 4).Select(x => new TilePos(x, 40))).ToList();
        Eco.Ok(sim, new PlaceRoadCommand(road));
        var quarry = Eco.Force(sim, "quarry", Rock, rotation: RockRotation);
        var masons = Workshops.Select(p => Eco.Force(sim, "stonemason", p)).ToArray();
        Assert.All(masons, m => Assert.True(m.IsRoadConnected));
        return (sim, quarry, masons);
    }

    private static int Bricks(BuildingState b) => ProductionRules.Amount(b.OutputStorage, "bricks");

    [Fact]
    public void TwoMasonsWorkTheQuarry_ThirdWaitsForAFreeWorkplace()
    {
        var (sim, quarry, masons) = Setup();
        Eco.RunSeconds(sim, 2);
        Assert.Equal(quarry.Id, masons[0].QuarryId);
        Assert.Equal(quarry.Id, masons[1].QuarryId);
        Assert.Equal(0, masons[2].QuarryId);
        Assert.Equal(ProductionStatus.MissingResource, masons[2].Status);
        Assert.Equal(2, QuarryRules.Occupancy(sim, quarry));
        Assert.Null(QuarryRules.GetWorker(sim, masons[2]));
        Assert.Contains(masons[0].QuarryPath![^1], new[] { Entrance, Entrance2 });
        Assert.Equal(Rock, QuarryRules.GetWorker(sim, masons[0])!.Value.Target);

        // Nothing is produced until the mason is back with the stone.
        Eco.RunSeconds(sim, 16);
        Assert.All(masons, m => Assert.Equal(0, Bricks(m)));
        Eco.RunSeconds(sim, 4);
        Assert.Equal(1, Bricks(masons[0]));
        Assert.Equal(1, Bricks(masons[1]));

        // The waiting workshop has been waiting longest and gets the released workplace.
        Eco.RunSeconds(sim, 1);
        Assert.Equal(quarry.Id, masons[2].QuarryId);
        Assert.Equal(2, QuarryRules.Occupancy(sim, quarry));
    }

    [Fact]
    public void DisabledQuarry_SendsWalkersHome_ButReturningMasonKeepsHisLoad()
    {
        var (sim, quarry, masons) = Setup();
        Eco.RunSeconds(sim, 1.5);
        var walker = masons[0];
        Assert.False(QuarryRules.GetWorker(sim, walker)!.Value.Extracting);
        Eco.Ok(sim, new SetBuildingEnabledCommand(quarry.Id, false));
        sim.Tick();
        Assert.Equal(0, walker.QuarryId);
        Assert.Null(walker.QuarryPath);
        Assert.Equal(0, QuarryRules.Occupancy(sim, quarry));
        Eco.RunSeconds(sim, 30);
        Assert.All(masons, m => Assert.Equal(0, Bricks(m)));

        Eco.Ok(sim, new SetBuildingEnabledCommand(quarry.Id, true));
        Eco.RunSeconds(sim, 18.5);
        var returning = masons.First(m => QuarryRules.GetWorker(sim, m) is { Returning: true });
        Eco.Ok(sim, new SetBuildingEnabledCommand(quarry.Id, false));
        Eco.RunSeconds(sim, 3);
        Assert.Equal(1, Bricks(returning));
    }

    [Fact]
    public void WorkshopBeyondWalkingRange_FindsNoQuarry()
    {
        var sim = Eco.WithRoads();
        Eco.Force(sim, "quarry", Rock, rotation: RockRotation);
        var def = sim.Content.GetBuilding("stonemason");
        Assert.NotNull(QuarryRules.FindQuarry(sim, 1, def, Workshops[0], 0));
        Assert.Null(QuarryRules.FindQuarry(sim, 1, def, new TilePos(48, 47), 0));
        Assert.Null(QuarryRules.FindQuarry(sim, 2, def, Workshops[0], 0));

        // Buildings are not walkable: a workshop wall between them cuts every route within the range.
        var near = Eco.Force(sim, "stonemason", new TilePos(48, 35));
        Assert.NotNull(QuarryRules.FindQuarry(sim, 1, def, new TilePos(48, 37), 0));
        Eco.Force(sim, "stonemason", new TilePos(48, 33));
        Eco.Force(sim, "stonemason", new TilePos(46, 37));
        Assert.Null(QuarryRules.FindQuarry(sim, 1, def, new TilePos(48, 37), 0));
        Assert.NotNull(QuarryRules.FindQuarry(sim, 1, def, near.Origin, 0));
    }

    // DD-107: 10 walking tiles, and the longest trip still fits into the recipe cycle.
    [Fact]
    public void WorkshopAtTheEdgeOfTheRange_WorksAtFullRate()
    {
        var sim = Eco.WithRoads();
        Eco.Ok(sim, new PlaceRoadCommand(Enumerable.Range(40, 8).Select(y => new TilePos(50, y))
            .Concat(Enumerable.Range(51, 4).Select(x => new TilePos(x, 40))).ToList()));
        var quarry = Eco.Force(sim, "quarry", Rock, rotation: RockRotation);
        var mason = Eco.Force(sim, "stonemason", new TilePos(48, 46));
        Assert.True(mason.IsRoadConnected);
        Eco.RunSeconds(sim, 2);
        Assert.Equal(quarry.Id, mason.QuarryId);
        Assert.InRange(FootPaths.Cost(mason.QuarryPath!), 9 * FootPaths.Straight, 10 * FootPaths.Straight);
        Eco.RunSeconds(sim, 20.5);
        Assert.Equal(1, Bricks(mason) + Eco.Inv(sim, "bricks"));
    }

    [Fact]
    public void SaveDuringTrip_ContinuesIdentically()
    {
        var (sim, quarry, masons) = Setup();
        Eco.RunSeconds(sim, 9);
        Assert.Equal(2, QuarryRules.Occupancy(sim, quarry));
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(masons[0].QuarryPath, loaded.State.Buildings[masons[0].Id].QuarryPath);
        foreach (var game in new[] { sim, loaded }) Eco.RunSeconds(game, 45);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(masons.Sum(Bricks) + Eco.Inv(sim, "bricks") > 0);
    }

    [Fact]
    public void MasonWalksDiagonally_AndTripTimeFollowsThePathCost()
    {
        var sim = Eco.WithRoads();
        Eco.Force(sim, "quarry", Rock, rotation: RockRotation);
        var mason = Eco.Force(sim, "stonemason", Workshops[2]);
        var def = sim.Content.GetBuilding("stonemason");
        var quarry = QuarryRules.Search(sim, 1, def, mason.Origin, 0, true, new Dictionary<int, int>(), out var path);
        Assert.NotNull(quarry);
        Assert.Contains(Enumerable.Range(1, path!.Count - 1), i => FootPaths.IsDiagonal(path[i - 1], path[i]));
        Assert.True(FootPaths.Cost(path) < path.Count * FootPaths.Straight + FootPaths.Straight);
        Assert.Contains(path[^1], new[] { Entrance, Entrance2 });
        Assert.Equal(FootPaths.Ticks(FootPaths.Cost(path), SimConstants.TicksPerSecond), QuarryRules.WalkTicks(path));
    }

    [Fact]
    public void QuarryNeedsRockButNoRoad()
    {
        var sim = Eco.WithRoads();
        Sites.SetResidents(sim, Eco.Force(sim, "settler_residence", new TilePos(53, 40)), 120);
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("quarry", Entrance, RockRotation)).Reason);
        Eco.Ok(sim, new PlaceBuildingCommand("quarry", Rock, RockRotation));
        Assert.Equal(Sites.LastBuilding(sim).Id, sim.Grid.BuildingAt(Rock));
        Assert.Equal(Sites.LastBuilding(sim).Id, sim.Grid.BuildingAt(Rock.Offset(0, 1)));
        Assert.Equal(CommandRejectReason.InvalidPlacement,
            sim.ExecuteNow(1, new PlaceBuildingCommand("stonemason", Entrance)).Reason);
    }
}

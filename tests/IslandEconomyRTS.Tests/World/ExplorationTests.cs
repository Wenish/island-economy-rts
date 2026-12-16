using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.World;

public class ExplorationTests
{
    [Fact]
    public void SailingSurveysOnlyForTheOwnerAndSurvivesDepartureAndReload()
    {
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(multiplayer: true));
        var ship = Sites.Ship(sim, 1);
        var known = sim.State.Players[1].ExploredIslands;
        Assert.Equal(0, known["west_isle"]);
        Assert.False(known.ContainsKey("east_isle"));
        Assert.False(known.ContainsKey("sugar_isle"));
        var sail = new MoveShipCommand([ship.Id], Sea.SugarApproachX, Sea.SugarApproachY);
        Assert.False(sim.ExecuteNow(2, sail).Success);
        Sea.Ok(sim, 1, sail);
        Assert.False(known.ContainsKey("sugar_isle"));
        Assert.True(Sea.RunUntil(sim, () => known.ContainsKey("sugar_isle"), 3000));
        var firstVisit = known["sugar_isle"];
        Assert.True(firstVisit > 0);
        Assert.False(ExplorationRules.IsExplored(sim, 2, "sugar_isle"));
        Sea.MoveTo(sim, 1, ship, 64.5, 42.5);
        Assert.Equal(firstVisit, known["sugar_isle"]);

        using var stream = new MemoryStream();
        SaveGameSerializer.Write(stream, SaveGameSerializer.CreateHeader(sim.State, "Survey", DateTime.UnixEpoch), sim.State);
        stream.Position = 0;
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.Read(stream, sim.Content).State);
        Assert.Equal(firstVisit, loaded.State.Players[1].ExploredIslands["sugar_isle"]);
        Assert.False(ExplorationRules.IsExplored(loaded, 2, "sugar_isle"));
        Sea.Ok(sim, 1, sail);
        Sea.Ok(loaded, 1, sail);
        sim.RunTicks(800);
        loaded.RunTicks(800);
        Assert.Equal(firstVisit, loaded.State.Players[1].ExploredIslands["sugar_isle"]);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void PreSurveySaveIsRejectedEvenWithContentOverride()
    {
        var sim = TestUtil.NewQuickPlay();
        var header = SaveGameSerializer.CreateHeader(sim.State, "Old", DateTime.UnixEpoch);
        header.FormatVersion = 1;
        var error = Assert.Throws<SaveGameException>(() =>
            SaveGameSerializer.CheckCompatibility(header, sim.Content, allowContentMismatch: true));
        Assert.Equal(SaveErrorKind.UnsupportedVersion, error.Kind);
    }
}

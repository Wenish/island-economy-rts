using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 12 "pirates" (DD-069): the first crew arrives at once near its nest site, founds the nest
/// quickly and starts building; the player has an armed and an unarmed ship and a stocked colony.</summary>
public class PiratesScenarioTests(ITestOutputHelper output)
{
    [Fact]
    public void Crew_arrives_founds_its_nest_and_builds_within_a_few_minutes_and_save_continues()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "pirates");
        Assert.True(sim.State.Match.PiratesEnabled);
        Assert.False(sim.State.Match.DisastersEnabled);
        var crew = sim.State.PirateCrews[0];
        Assert.Equal(PirateCrewStatus.Active, crew.Status);
        Assert.Contains(sim.State.Ships.Values, s => s.OwnerId == crew.Id && s.DefId == sim.Content.Pirates.Wave.PirateShipId);
        Assert.Contains(sim.State.Ships.Values, s => s.OwnerId == 1 && s.MountedCannons > 0);
        Assert.Contains(sim.State.Ships.Values, s => s.OwnerId == 1 && s.MountedCannons == 0 && s.AutoSurrenders && s.Cargo.Any(c => c.Amount > 0));
        Assert.Contains(sim.State.Ships.Values, s => s.HomeTraderId > 0);
        Assert.Equal(2, sim.State.Settlements.Values.Count(s => s.OwnerId == 1));

        var founded = -1L;
        var events = new List<SimEvent>();
        for (var s = 0; s < 240 && !PirateBuildingPlaced(sim, crew); s++)
        {
            sim.RunTicks(SimConstants.TicksPerSecond);
            events.AddRange(sim.DrainEvents());
            if (founded < 0 && crew.NestBuildingId != 0) founded = sim.State.Tick;
        }
        output.WriteLine($"nest founded at {founded / SimConstants.TicksPerSecond} s, first building by {sim.State.Tick / SimConstants.TicksPerSecond} s");
        Assert.NotEqual(0, crew.NestBuildingId);
        Assert.True(PirateBuildingPlaced(sim, crew), "no pirate building within 4 minutes");
        Assert.Contains(events, e => e.Type == SimEventType.PirateNestFounded && e.Value == crew.Id);
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        sim.RunTicks(SimConstants.TicksPerMinute);
        loaded.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    private static bool PirateBuildingPlaced(GameSimulation sim, PirateCrewState crew) =>
        sim.State.Buildings.Values.Any(b => b.OwnerId == crew.Id && b.Id != crew.NestBuildingId && !b.IsRuin);
}

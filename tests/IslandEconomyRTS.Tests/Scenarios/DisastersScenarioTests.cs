using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>DD-049 dev scenario "disasters": the two starting fires inside the fire station's reach are put out one after
/// the other (DD-129), the one outside burns down to a ruin, and the plague house inside the doctor's reach is healed (DD-050: plague houses are
/// citizens, the doctor is unlocked).</summary>
public sealed class DisastersScenarioTests(ITestOutputHelper output)
{
    [Fact]
    public void Disasters_scenario_shows_extinguishing_burn_down_and_healing()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "disasters");
        Assert.True(sim.State.Match.DisastersEnabled);
        var buildings = sim.State.Buildings.Values;
        var station = Assert.Single(buildings, b => b.DefId == "fire_station");
        Assert.Single(buildings, b => b.DefId == "doctor");

        var burning = buildings.Where(FireRules.IsBurning).ToList();
        var coveredFires = burning.Where(b => FireRules.Covers(sim, station, b)).ToList();
        Assert.Equal(2, coveredFires.Count);
        var uncoveredFire = Assert.Single(burning, b => !FireRules.Covers(sim, station, b));
        var infected = buildings.Where(PlagueRules.IsInfected).ToList();
        var coveredPlague = Assert.Single(infected, b => PopulationRules.IsCovered(sim, b, "doctor"));
        var uncoveredPlague = Assert.Single(infected, b => !PopulationRules.IsCovered(sim, b, "doctor"));
        // DD-050: the plague houses are citizens of a player with the doctor unlocked, so it can spread.
        Assert.True(PlagueRules.DoctorUnlocked(sim, 1));
        Assert.All(infected, b => Assert.True(PlagueRules.IsSusceptible(sim, b)));
        Assert.Contains(buildings, b => b != uncoveredPlague && PlagueRules.IsSusceptible(sim, b) && !PopulationRules.IsCovered(sim, b, "doctor"));

        sim.RunTicks(SimTime.SecondsToTicks(90));
        var events = sim.DrainEvents();
        output.WriteLine(string.Join(", ", events.Where(e => e.Type is SimEventType.BuildingCaughtFire or SimEventType.FireExtinguished
            or SimEventType.BuildingBurnedDown or SimEventType.PlagueOutbreak or SimEventType.PlagueEnded).Select(e => $"{e.Tick}:{e.Type}:{e.EntityId}")));

        foreach (var fire in coveredFires)
        {
            Assert.Contains(events, e => e.Type == SimEventType.FireExtinguished && e.EntityId == fire.Id && e.Value == station.Id);
            Assert.False(fire.IsRuin);
        }
        Assert.True(uncoveredFire.IsRuin);
        Assert.Contains(events, e => e.Type == SimEventType.PlagueEnded && e.EntityId == coveredPlague.Id && e.Value == 1);
        Assert.Equal(0, coveredPlague.Residence!.PlagueTicks);
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);
    }
}

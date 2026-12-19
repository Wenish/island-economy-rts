using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-049: the medium AI clears ruins and protects its town with fire stations (and doctors).</summary>
public class AiDisasterTests(ITestOutputHelper output)
{
    [Fact]
    public void Medium_ai_demolishes_a_ruin_within_two_decisions_without_rejection()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        BuildingState? target = null;
        for (var m = 0; m < 15 && target is null; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            target = sim.State.Buildings.Values.FirstOrDefault(b => b.OwnerId == 1 && b.Residence is not null
                && b.Construction == ConstructionState.Completed && b.Residence.Residents > 0);
        }
        Assert.NotNull(target);
        Assert.True(FireRules.Ignite(sim, target));
        FireRules.BurnDown(sim, target);
        Assert.True(target.IsRuin);
        var rejectedBefore = ai.CommandsRejected;

        var difficulty = MatchFactory.EffectiveAiDifficulty(sim.Content, ai.DifficultyId);
        sim.RunTicks(2 * SimTime.SecondsToTicks(difficulty.DecisionIntervalSeconds) + 1);

        foreach (var e in ai.Log.TakeLast(10)) output.WriteLine($"{e.Tick / 20}s {e.Text}");
        Assert.False(sim.State.Buildings.ContainsKey(target.Id), "ruin still standing");
        Assert.Contains(ai.Log, e => e.Text.Contains($"Cleared the ruin of") && e.Text.Contains($" {target.Id}."));
        Assert.Equal(rejectedBefore, ai.CommandsRejected);
    }

    [Fact]
    public void Medium_ai_with_disasters_on_builds_fire_stations_that_cover_its_settler_houses()
    {
        var config = MatchConfigs.AiOnly(1, seed: 3);
        config.DisastersEnabled = true;
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var fires = 0;
        var ruins = 0;
        var plagues = 0;
        for (var m = 0; m < 30; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            foreach (var e in sim.DrainEvents())
            {
                if (e.Type == SimEventType.BuildingCaughtFire) fires++;
                if (e.Type == SimEventType.BuildingBurnedDown) ruins++;
                if (e.Type == SimEventType.PlagueOutbreak) plagues++;
            }
        }
        var ai = sim.State.AiStates[1];
        foreach (var e in ai.Log.TakeLast(20)) output.WriteLine($"{e.Tick / 20}s {e.Text}");
        var residents = sim.State.Buildings.Values.Where(b => b.OwnerId == 1 && b.Residence is not null)
            .GroupBy(b => b.Residence!.TierId).Select(g => $"{g.Key} {g.Sum(b => b.Residence!.Residents)}");
        output.WriteLine($"fires {fires}, burned down {ruins}, plague outbreaks {plagues}, residents {string.Join(", ", residents)}, issued {ai.CommandsIssued}, rejected {ai.CommandsRejected}");

        var home = sim.State.Settlements[ai.HomeSettlementId];
        var buildings = sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id).ToList();
        var stations = buildings.Where(b => b.DefId == "fire_station" && b.Construction == ConstructionState.Completed && !b.IsRuin).ToList();
        Assert.NotEmpty(stations);
        var settlerHouses = buildings.Where(b => b.Residence is { TierId: "settlers" } && b.Construction == ConstructionState.Completed && !b.IsRuin).ToList();
        Assert.NotEmpty(settlerHouses);
        var uncovered = settlerHouses.Where(h => !stations.Any(s => FireRules.Covers(sim, s, h))).Select(h => h.Id).ToList();
        Assert.True(uncovered.Count == 0, $"settler houses without fire station: {string.Join(", ", uncovered)}");
        // Ruins do not linger: the AI clears them (at most a few decisions old).
        Assert.True(buildings.Count(b => b.IsRuin) <= MediumAi.MaxRuinDemolitionsPerDecision, "ruins not cleared");
        Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-052/DD-054: the medium AI moves production to its colonies, builds a second city once the home
/// island is full and reaches aristocrats.</summary>
public class AiAristocratTests(ITestOutputHelper output)
{
    private static int Residents(GameSimulation sim, int player, string tier) =>
        sim.State.Buildings.Values.Where(b => b.OwnerId == player && !b.IsRuin && b.Residence is { } r && r.TierId == tier)
            .Sum(b => b.Residence!.Residents);

    private static bool HasCityRoute(GameSimulation sim, int player)
    {
        var ai = sim.State.AiStates[player];
        if (!ai.Memory.TryGetValue("city2", out var city)) return false;
        return ai.TradeRouteIds.Any(id => sim.State.TradeRoutes.TryGetValue(id, out var r)
            && r.Stops.Any(s => s.TargetId == city) && r.Stops.Any(s => s.TargetId == ai.HomeSettlementId));
    }

    [Fact]
    public void Medium_ai_reaches_aristocrats_on_the_standard_map_within_240_minutes()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        int downgrades = 0, rejected = 0, reachedAt = -1;
        for (var m = 1; m <= 240 && reachedAt < 0; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            foreach (var e in sim.DrainEvents())
            {
                if (e.PlayerId != 1) continue;
                if (e.Type == SimEventType.ResidenceDowngraded) downgrades++;
                if (e.Type == SimEventType.CommandRejected) rejected++;
            }
            if (Residents(sim, 1, "aristocrats") > 0) reachedAt = m;
        }
        output.WriteLine($"aristocrats at minute {reachedAt}, downgrades {downgrades}, rejected {rejected}, issued {ai.CommandsIssued}");
        foreach (var entry in ai.Log.TakeLast(20)) output.WriteLine($"[{entry.Tick / SimConstants.TicksPerMinute}m] {entry.Text}");

        Assert.True(reachedAt > 0, "no aristocrats within 240 minutes");
        Assert.True(ai.Memory.ContainsKey("city2"), "no second city");
        Assert.Equal(0, rejected);
        Assert.True(downgrades <= 6, $"{downgrades} downgrades");
    }

    [Fact]
    public void Second_city_and_its_route_survive_save_and_load()
    {
        var content = TestUtil.Content;
        var direct = MatchFactory.Create(content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        for (var minute = 0; minute < 160 && !HasCityRoute(direct, 1); minute++)
            direct.RunTicks(SimConstants.TicksPerMinute);
        Assert.True(HasCityRoute(direct, 1), "no second city with a supply route within 160 minutes");

        var loaded = GameSimulation.FromState(content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(direct.State)));
        direct.RunTicks(SimConstants.TicksPerMinute * 3);
        loaded.RunTicks(SimConstants.TicksPerMinute * 3);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State),
            SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(HasCityRoute(loaded, 1));
    }
}

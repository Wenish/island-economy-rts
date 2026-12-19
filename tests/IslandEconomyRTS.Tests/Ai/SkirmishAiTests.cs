using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>Medium AI reaches the Economic Skirmish target (default 140 Settlers, DD-045 houses, DD-047 downgrades)
/// within 35 game minutes: cloth planning follows the real weaver/sheep-farm rate, so upgrades never outrun the cloth.</summary>
public class SkirmishAiTests
{
    private const int TargetMinutes = 35;

    [Fact]
    public void Cloth_per_weaver_follows_the_recipe_and_wool_supply()
    {
        // DD-048: weaver 1 cloth / 31 s from 2 wool; 2 sheep farms 1 wool / 31 s each → 1.94/min, planned at 90 %.
        Assert.Equal(60.0 / 31 * MediumAi.WeaverPlanningEfficiency, MediumAi.ClothPerWeaverFor(TestUtil.Content), 6);
    }

    [Fact]
    public void Medium_ai_wins_the_skirmish_scenario_within_35_minutes_without_downgrades()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "skirmish");
        var ai = sim.State.AiStates.Keys.Single();
        Assert.Equal(140, sim.State.Victory.Target);
        var downgrades = RunUntilEnded(sim);
        Assert.True(sim.State.Victory.IsEnded, "skirmish not decided within 35 min");
        Assert.Equal(ai, sim.State.Victory.WinnerPlayerId);
        Assert.Equal(0, downgrades);
    }

    [Theory]
    [InlineData(IslesMode.Fair, 3333)]
    [InlineData(IslesMode.Random, 222)]
    public void Medium_ais_reach_the_settler_target_on_generated_maps(IslesMode mode, int seed)
    {
        var config = MatchConfigs.AiOnly(2, "economic_skirmish").Calm();
        config.MapId = ProceduralMaps.IslesMapId(mode, 2, seed);
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var downgrades = RunUntilEnded(sim);
        Assert.True(sim.State.Victory.IsEnded, "no AI reached the settler target within 35 min");
        Assert.Contains(sim.State.Victory.WinnerPlayerId, sim.State.AiStates.Keys);
        Assert.Equal(0, downgrades);
    }

    private static int RunUntilEnded(GameSimulation sim)
    {
        var downgrades = 0;
        for (var m = 0; m < TargetMinutes && !sim.State.Victory.IsEnded; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            downgrades += sim.DrainEvents().Count(e => e.Type == SimEventType.ResidenceDowngraded);
        }
        return downgrades;
    }
}

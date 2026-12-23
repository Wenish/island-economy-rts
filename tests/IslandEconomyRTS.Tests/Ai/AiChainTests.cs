using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>WP-2 (AI economy): production chains derived from content, food and tool chains, tier services.</summary>
public class AiChainTests(ITestOutputHelper output)
{
    [Fact]
    public void Economy_model_derives_chains_from_content_in_content_order()
    {
        var content = TestUtil.Content;
        var model = AiEconomyModel.For(content);
        Assert.Same(model, AiEconomyModel.For(content));

        Assert.Equal(["fishermans_hut", "bakery", "butcher", "hunting_lodge"], model.ProducersOf(AiContentIds.Food).Select(d => d.Id));
        Assert.Equal(["butcher", "bakery"], model.ChainHeadsOf(AiContentIds.Food).Select(d => d.Id));
        Assert.Equal(["tool_smith"], model.ChainHeadsOf(AiContentIds.Tools).Select(d => d.Id));
        Assert.Equal(["butcher", "cattle_farm"], model.ChainMembers(content.GetBuilding("butcher")).Select(d => d.Id));
        Assert.Equal(["bakery", "windmill", "grain_farm"], model.ChainMembers(content.GetBuilding("bakery")).Select(d => d.Id));
        // Wood is a construction material: the smelter gets a forester in carrier reach, not a chain member.
        Assert.True(model.IsMaterial(AiContentIds.Wood));
        Assert.False(model.IsMaterial("iron_ore"));
        Assert.Equal(["tool_smith", "iron_smelter", "iron_mine"], model.ChainMembers(content.GetBuilding("tool_smith")).Select(d => d.Id));

        Assert.Equal(2.4, AiEconomyModel.RatePerMinute(content.GetBuilding("butcher"), AiContentIds.Food), 6);
        Assert.Equal(4.8, AiEconomyModel.RatePerMinute(content.GetBuilding("butcher"), "cattle", input: true), 6);
        Assert.Equal(0, AiEconomyModel.UnitsFor(0));
        Assert.Equal(1, AiEconomyModel.UnitsFor(0.1));
        Assert.Equal(2, AiEconomyModel.UnitsFor(2.08)); // cattle farms per butcher
        Assert.Equal(3, AiEconomyModel.UnitsFor(2.3));
    }

    [Fact]
    public void Medium_ai_builds_a_tool_chain_tavern_and_school_within_50_minutes_and_a_food_chain_later()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        var model = AiEconomyModel.For(sim.Content);
        var foodHeads = model.ChainHeadsOf(AiContentIds.Food).Select(d => d.Id).ToHashSet();
        var toolHeads = model.ChainHeadsOf(AiContentIds.Tools).Select(d => d.Id).ToHashSet();
        string? foodChain = null;
        var toolsProduced = false;
        var rejected = 0;
        // DD-060: loaded ships sail slower, which delays the founding and errand trips by a few minutes.
        // DD-092: with slower carts it prefers more fishing huts as long as there is free coast; the butcher follows in minute 115.
        for (var half = 0; half < 260 && (half < 100 || foodChain is null); half++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute / 2);
            rejected += sim.DrainEvents().Count(e => e.Type == SimEventType.CommandRejected && e.PlayerId == 1);
            foreach (var b in sim.State.Buildings.Values)
            {
                if (b.OwnerId != 1 || b.Construction != ConstructionState.Completed) continue;
                if (foodHeads.Contains(b.DefId) && (b.Status == ProductionStatus.Producing || b.OutputStorage.GetOrDefault(AiContentIds.Food) > 0))
                    foodChain ??= b.DefId;
                if (half < 100 && toolHeads.Contains(b.DefId) && (b.Status == ProductionStatus.Producing || b.OutputStorage.GetOrDefault(AiContentIds.Tools) > 0))
                    toolsProduced = true;
            }
            if (half == 99)
                foreach (var id in new[] { "tavern", "school" })
                    Assert.Contains(sim.State.Buildings.Values, b => b.DefId == id && b.Construction == ConstructionState.Completed);
        }
        foreach (var e in ai.Log.TakeLast(25)) output.WriteLine($"{e.Tick / 20}s {e.Text}");
        var home = sim.State.Settlements[ai.HomeSettlementId];
        var buildings = sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id && !b.IsRuin).ToList();
        output.WriteLine(string.Join(" ", buildings.Where(b => b.Residence is null).GroupBy(b => b.DefId).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}")));
        output.WriteLine($"food chain {foodChain}, tools produced {toolsProduced}, issued {ai.CommandsIssued}, rejected {ai.CommandsRejected}");

        Assert.NotEqual(0, ai.ColonySettlementId);
        Assert.True(foodChain is not null, "no butcher or bakery produced food");
        // The home island of seed 3 has iron, so the AI mines it and makes its own tools.
        Assert.NotEmpty(sim.Map.GetIsland(home.IslandId)!.IronDeposits);
        Assert.Contains(buildings, b => b.DefId == "iron_mine" && b.Construction == ConstructionState.Completed);
        Assert.Contains(buildings, b => b.DefId == "iron_smelter" && b.Construction == ConstructionState.Completed);
        Assert.True(toolsProduced, "no tool maker produced");
        // Settler houses need a tavern and a school (tiers.json); the AI builds both once they are unlocked.
        Assert.Contains(buildings, b => b.DefId == "tavern" && b.Construction == ConstructionState.Completed);
        Assert.Contains(buildings, b => b.DefId == "school" && b.Construction == ConstructionState.Completed);
        Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
        Assert.Equal(0, rejected);
    }

    [Fact]
    public void Medium_ai_economy_is_deterministic_and_survives_save_and_load_with_disasters_on()
    {
        static GameSimulation Create()
        {
            var config = MatchConfigs.AiOnly(1, seed: 3);
            config.DisastersEnabled = true;
            return MatchFactory.Create(TestUtil.Content, config);
        }
        var direct = Create();
        var twin = Create();
        direct.RunTicks(SimConstants.TicksPerMinute * 28 + 13);
        twin.RunTicks(SimConstants.TicksPerMinute * 28 + 13);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(twin.State));

        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(direct.State)));
        direct.RunTicks(SimConstants.TicksPerMinute * 8);
        loaded.RunTicks(SimConstants.TicksPerMinute * 8);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        var ai = direct.State.AiStates[1];
        Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
    }
}

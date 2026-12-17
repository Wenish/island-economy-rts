using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-016 gate for generated maps: two Medium AIs found and develop a settlement on fair and random
/// archipelagos (20 sim minutes per seed), runs are deterministic and saves reload the map from its id.</summary>
public class GeneratedMapAiTests(ITestOutputHelper output)
{
    private static GameSimulation Match(string mapId, int ais = 2, ulong seed = 7)
    {
        var config = MatchConfigs.AiOnly(ais, seed: seed);
        config.MapId = mapId;
        return MatchFactory.Create(TestUtil.Content, config);
    }

    private static int Residents(GameSimulation sim, int player) =>
        sim.State.Buildings.Values.Where(b => b.OwnerId == player && b.Residence is not null).Sum(b => b.Residence!.Residents);

    [Theory]
    [InlineData(IslesMode.Fair, 11)]
    [InlineData(IslesMode.Fair, 222)]
    [InlineData(IslesMode.Fair, 3333)]
    [InlineData(IslesMode.Random, 11)]
    [InlineData(IslesMode.Random, 222)]
    [InlineData(IslesMode.Random, 3333)]
    public void Two_medium_ais_build_an_economy_on_generated_maps(IslesMode mode, int seed)
    {
        var sim = Match(ProceduralMaps.IslesMapId(mode, 2, seed));
        var rejected = 0;
        for (var m = 0; m < 20; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            rejected += sim.DrainEvents().Count(e => e.Type == SimEventType.CommandRejected);
        }
        foreach (var ai in sim.State.AiStates.Values)
        {
            foreach (var e in ai.Log.TakeLast(5)) output.WriteLine($"AI {ai.PlayerId} {e.Tick / 20}s {e.Text}");
            Assert.Equal(AiPhases.Develop, ai.Phase);
            var home = sim.State.Settlements[ai.HomeSettlementId];
            var buildings = sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id).ToList();
            Assert.Contains(buildings, b => b.DefId == AiContentIds.Forester && b.Construction == ConstructionState.Completed);
            Assert.Contains(buildings, b => b.DefId == AiContentIds.Fisherman && b.Construction == ConstructionState.Completed);
            Assert.True(sim.State.Roads.Values.Count(r => r.OwnerId == ai.PlayerId) > 10, $"AI {ai.PlayerId} roads");
            Assert.True(Residents(sim, ai.PlayerId) > 40, $"AI {ai.PlayerId} residents {Residents(sim, ai.PlayerId)}");
            Assert.True(ai.CommandsRejected <= ai.CommandsIssued / 50, $"AI {ai.PlayerId}: {ai.CommandsRejected}/{ai.CommandsIssued} rejected");
            output.WriteLine($"AI {ai.PlayerId}: {buildings.Count} buildings, {Residents(sim, ai.PlayerId)} residents on {home.IslandId}");
        }
        Assert.True(rejected <= 5, $"{rejected} rejected commands");
        var homes = sim.State.AiStates.Values.Select(a => sim.State.Settlements[a.HomeSettlementId].IslandId).ToList();
        Assert.Equal(homes.Count, homes.Distinct().Count());
    }

    [Fact]
    public void Ai_match_on_a_generated_map_is_deterministic_and_survives_save_and_load()
    {
        var id = ProceduralMaps.IslesMapId(IslesMode.Random, 3, 4242);
        static byte[] Run(string mapId)
        {
            var s = Match(mapId, 3, seed: 5);
            s.RunTicks(SimConstants.TicksPerMinute * 4);
            return SaveGameSerializer.SerializeStateJson(s.State);
        }
        Assert.Equal(Run(id), Run(id));

        var direct = Match(id, 3, seed: 5);
        direct.RunTicks(SimConstants.TicksPerMinute * 3 + 11);
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(direct.State)));
        Assert.Equal(id, loaded.Map.Id);
        direct.RunTicks(SimConstants.TicksPerMinute * 2);
        loaded.RunTicks(SimConstants.TicksPerMinute * 2);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }
}

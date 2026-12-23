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
        var config = MatchConfigs.AiOnly(ais, seed: seed).Calm();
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
    public void Two_medium_ais_build_an_economy_on_generated_maps(IslesMode mode, int seed) =>
        RunGate(output, ProceduralMaps.IslesMapId(mode, 2, seed), 2);

    /// <summary>DD-018 gate: Medium AIs on a shared continent (fair 2 players, random 4 players: every AI next to
    /// rivals on the same island), on several mainlands (fair 6 players) and on Medium start islands (largest class
    /// Medium).</summary>
    [Theory]
    [InlineData("proc_isles_g6_fair_ns_2_11_a_shj", 2)]
    [InlineData("proc_isles_g6_rand_ns_4_222_a_lhj", 4)]
    [InlineData("proc_isles_g6_fair_ns_2_3333_a_mm", 2)]
    [InlineData("proc_isles_g6_fair_ns_6_44_a_thj", 6)] // DD-019: three two-player mainlands on the fair ring
    public void Medium_ais_build_on_shared_continents_and_medium_islands(string mapId, int ais) => RunGate(output, mapId, ais);

    [Fact]
    public void Ship_errand_timeout_scales_with_the_map_diagonal()
    {
        Assert.Equal(MediumAi.ShipTaskTimeoutSeconds, MediumAi.ShipTaskTimeoutFor(300, 300, 3));
        Assert.Equal(MediumAi.ShipTaskTimeoutSeconds, MediumAi.ShipTaskTimeoutFor(100, 100, 0));
        var big = MediumAi.ShipTaskTimeoutFor(1000, 1000, 3);
        Assert.InRange(big, 700, 710); // 1.5 × 1414 / 3
        Assert.True(big > 1000 * Math.Sqrt(2) / 3, "a full diagonal voyage fits");
    }

    [Fact]
    public void Far_colony_islands_cost_extra_but_home_islands_do_not()
    {
        Assert.Equal(600, MediumAi.IslandDistancePenalty(200, colony: true));
        Assert.Equal(900, MediumAi.IslandDistancePenalty(300, colony: false));
        Assert.Equal(900 + 100 * MediumAi.ColonyFarPenaltyPerTile, MediumAi.IslandDistancePenalty(300, colony: true));
    }

    internal static void RunGate(ITestOutputHelper output, string mapId, int ais)
    {
        var sim = Match(mapId, ais);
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
        Assert.True(rejected <= 5 * ais / 2, $"{rejected} rejected commands");
        // Homes on distinct islands, or (shared continent) trading posts at least 40 tiles apart.
        var posts = sim.State.AiStates.Values.Select(a => sim.State.Settlements[a.HomeSettlementId])
            .Select(s => (s.IslandId, Post: sim.State.Buildings[s.TradingPostBuildingId].Origin)).ToList();
        for (var a = 0; a < posts.Count; a++)
        for (var b = a + 1; b < posts.Count; b++)
            Assert.True(posts[a].IslandId != posts[b].IslandId || posts[a].Post.DistanceSquared(posts[b].Post) >= 40 * 40,
                $"homes {posts[a]} and {posts[b]} too close");
        // Every AI builds its home on its own start island, also next to a neutral Huge island (DD-019); shared start:
        // on its own start mainland (several mainlands, ≤ 4 players each).
        foreach (var ai in sim.State.AiStates.Values)
        {
            var start = sim.Map.Definition.StartPositions.Single(sp => sp.Index == sim.State.Players[ai.PlayerId].StartPositionIndex);
            if (mapId.EndsWith('j')) Assert.StartsWith("mainland_", start.HomeIslandId);
            Assert.Equal(start.HomeIslandId, sim.State.Settlements[ai.HomeSettlementId].IslandId);
        }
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

/// <summary>DD-019 gate on large generated maps, in its own class so xUnit runs it in parallel with the other gates.</summary>
public class LargeGeneratedMapAiTests(ITestOutputHelper output)
{
    /// <summary>DD-019 gate: a single AI on a solo map (60 islands), AIs on Large start islands next to neutral Huge
    /// islands (they stay on their start island) and ten AIs on random 10-player maps (also on shared mainlands).</summary>
    [Theory]
    [InlineData("proc_isles_g6_rand_ns_1_9_a_tl", 1)]
    [InlineData("proc_isles_g6_rand_ns_4_7_a_lh", 4)]
    [InlineData("proc_isles_g6_rand_ns_10_3_a_tl", 10)]
    [InlineData("proc_isles_g6_rand_ns_10_5_a_thj", 10)]
    public void Medium_ais_build_on_solo_and_ten_player_maps(string mapId, int ais) => GeneratedMapAiTests.RunGate(output, mapId, ais);
}

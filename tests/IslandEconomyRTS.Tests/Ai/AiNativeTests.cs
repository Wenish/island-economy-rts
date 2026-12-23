using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-083 Medium AI with natives (WP-8): plays generated maps with tribes without exceptions or wars and
/// barters surplus cloth for the tribe's good by ship.</summary>
public class AiNativeTests(ITestOutputHelper output)
{
    private const string MidMap = "proc_isles_g6_rand_ns_2_5_a_tl";

    private static GameSimulation Match(string mapId, int ais, ulong seed = 7)
    {
        var config = MatchConfigs.AiOnly(ais, seed: seed).Calm();
        config.NativeMode = NativeMode.Normal;
        config.MapId = mapId;
        return MatchFactory.Create(TestUtil.Content, config);
    }

    [Theory]
    [InlineData(MidMap, 2)]
    [InlineData("proc_isles_g6_rand_ns_4_7_a_lh", 4)]
    public void Ai_only_match_with_natives_runs_without_war(string mapId, int ais)
    {
        var sim = Match(mapId, ais);
        Assert.NotEmpty(sim.State.NativeTribes);
        var events = new List<SimEvent>();
        for (var m = 0; m < 20; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            events.AddRange(sim.DrainEvents());
        }
        Assert.DoesNotContain(events, e => e.Type is SimEventType.NativeWarDeclared or SimEventType.NativeVillageDestroyed);
        var nativeIslands = sim.State.NativeTribes.Select(t => t.IslandId).ToHashSet();
        Assert.DoesNotContain(sim.State.Settlements.Values, s => s.OwnerId > 0 && nativeIslands.Contains(s.IslandId));
        foreach (var tribe in sim.State.NativeTribes)
        {
            Assert.Equal(NativeTribeStatus.Active, tribe.Status);
            Assert.All(tribe.Relations.Values, r => Assert.False(r.AtWar));
        }
        foreach (var ai in sim.State.AiStates.Values)
        {
            foreach (var e in ai.Log.Where(e => e.Text.Contains("trade with the") || e.Text.Contains("Bartered") || e.Text.Contains("nothing to trade")))
                output.WriteLine($"AI {ai.PlayerId} {e.Tick / 20}s {e.Text}");
            Assert.Equal(AiPhases.Develop, ai.Phase);
            Assert.True(ai.CommandsRejected <= ai.CommandsIssued / 50, $"AI {ai.PlayerId}: {ai.CommandsRejected}/{ai.CommandsIssued} rejected");
        }
    }

    [Fact]
    public void Ai_barters_surplus_cloth_for_the_tribe_good_by_ship()
    {
        var sim = Match(MidMap, 2);
        sim.RunTicks(SimConstants.TicksPerMinute * 4);
        var ai = sim.State.AiStates.Values.First(a => a.Phase == AiPhases.Develop);
        var pid = ai.PlayerId;
        var home = sim.State.Settlements[ai.HomeSettlementId];
        var tribe = sim.State.NativeTribes.First(t => t.Coastal);
        var village = NativeVillageRules.Village(sim.State, tribe)!;
        var relation = tribe.Relation(pid);
        relation.Discovered = true;
        // Some credit and stock so the pickup is certain; the cloth surplus is delivered up to the village's demand.
        relation.Credit = 8;
        ConstructionRules.AddToInventory(village, tribe.OfferResource, 10);
        var start = sim.State.Tick;

        for (var m = 0; m < 25 && relation.PickedUpTons == 0; m++)
        {
            ConstructionRules.AddToInventory(home, "cloth", MediumAi.NativeSurplusReserve + 20 - home.GetAmount("cloth"));
            sim.RunTicks(SimConstants.TicksPerMinute);
        }
        foreach (var e in ai.Log.Where(e => e.Tick >= start && e.Text.Contains(tribe.Name))) output.WriteLine($"{e.Tick / 20}s {e.Text}");
        Assert.True(relation.PickedUpTons >= MediumAi.NativeMinBarter, $"picked up {relation.PickedUpTons}");
        Assert.False(relation.AtWar);
    }
}

using System.Security.Cryptography;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

/// <summary>Dev scenario 14 "lategame" (DD-094), the performance reference: big enough, complete and identical on every
/// build, otherwise benchmark results could not be compared.</summary>
public class LateGameScenarioTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Late_game_fills_every_island_and_is_identical_twice()
    {
        // The seed option must not change the reference match either.
        var builds = await Task.WhenAll(
            Task.Run(() => ScenarioCatalog.Build(TestUtil.Content, "lategame")),
            Task.Run(() => ScenarioCatalog.Build(TestUtil.Content, "14", new ScenarioOptions { Seed = 99 })));
        var (sim, state) = (builds[0], builds[0].State);
        Assert.Equal(Hash(state), Hash(builds[1].State));

        output.WriteLine($"{state.Buildings.Count} buildings, {state.Carts.Count} carts, {state.Ships.Count} ships, {state.Units.Count} units");
        Assert.Equal(ScenarioCatalog.LateGamePlayers, state.Players.Count);
        Assert.Equal(ScenarioCatalog.LateGamePlayers - 1, state.AiStates.Count);
        Assert.All(state.AiStates.Values, ai => Assert.True(state.Settlements.ContainsKey(ai.HomeSettlementId)));
        Assert.Equal(sim.Map.Islands.Where(i => i.Settleable).Select(i => i.Id).Order(),
            state.Settlements.Values.Select(s => s.IslandId).Distinct().Order());

        Assert.InRange(state.Buildings.Count, 2800, 3600);
        Assert.True(state.Carts.Count >= 300);
        Assert.True(state.Ships.Count >= 110);
        Assert.True(state.Units.Count >= 250);
        Assert.True(state.TradeRoutes.Count >= 35);
        Assert.Contains(state.Buildings.Values, b => b.FireTicks > 0);
        Assert.Contains(state.Buildings.Values, b => b.Construction == ConstructionState.UnderConstruction);
        foreach (var tier in new[] { "pioneers", "settlers", "citizens", "merchants", "aristocrats" })
            Assert.Contains(state.Buildings.Values, b => b.Residence?.TierId == tier);
        foreach (var id in new[] { "castle", "wall", "church", "iron_mine", "windmill", "large_shipyard", "cattle_farm", "sheep_farm", "quarry" })
            Assert.Contains(state.Buildings.Values, b => b.DefId == id);
    }

    private static string Hash(GameState state) => Convert.ToHexString(SHA256.HashData(SaveGameSerializer.SerializeStateJson(state)));
}

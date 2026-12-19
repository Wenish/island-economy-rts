using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Integration;

/// <summary>Scope integration tests 7 (save/restore an active simulation) and 8 (skirmish completion).</summary>
public class GameModeIntegrationTests(ITestOutputHelper output)
{
    /// <summary>Every unit of a good owned by anyone: settlement inventories, building storages, carts, ship cargo.</summary>
    private static long WorldTotal(GameSimulation sim, string good)
    {
        long total = 0;
        foreach (var s in sim.State.Settlements.Values) total += s.GetAmount(good);
        foreach (var b in sim.State.Buildings.Values) total += b.InputStorage.GetOrDefault(good) + b.OutputStorage.GetOrDefault(good);
        foreach (var c in sim.State.Carts.Values) if (c.CargoResource == good) total += c.CargoAmount;
        foreach (var sh in sim.State.Ships.Values) total += sh.CargoAmount(good);
        return total;
    }

    [Fact]
    public void T7_save_and_restore_active_simulation_conserves_goods_and_continues_identically()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "save_resume", new ScenarioOptions { WarmupSeconds = 75 });
        // The scenario is mid-action: production, carts, consumption and ship cargo on a route.
        Assert.Contains(sim.State.Buildings.Values, b => b.Status == ProductionStatus.Producing);
        Assert.True(sim.State.TransportJobs.Count > 0 || sim.State.Carts.Values.Any(c => c.Activity != CartActivity.Idle), "no active carts");
        Assert.Contains(sim.State.Ships.Values, s => s.TradeRouteId != 0);
        Assert.Contains(sim.State.Buildings.Values, b => b.Residence is { Residents: > 0 });
        // Make sure some cargo is in transit on the route ship.
        for (var i = 0; i < 6000 && !sim.State.Ships.Values.Any(s => s.TradeRouteId != 0 && s.Cargo.Any(c => c.Amount > 0) && s.DockedAtId == 0); i++) sim.Tick();
        Assert.Contains(sim.State.Ships.Values, s => s.TradeRouteId != 0 && s.Cargo.Any(c => c.Amount > 0));

        var dir = Path.Combine(Path.GetTempPath(), "ierts-t7-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "resume.save");
            SaveGameSerializer.SaveToFile(sim, path, "T7", new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc));
            var loaded = SaveGameSerializer.LoadFromFile(path, TestUtil.Content);

            foreach (var good in TestUtil.Content.Goods)
                Assert.Equal(WorldTotal(sim, good.Id), WorldTotal(loaded, good.Id));
            Assert.Equal(sim.State.Players[1].Treasury, loaded.State.Players[1].Treasury);
            Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));

            const int k = SimConstants.TicksPerMinute * 3;
            for (var t = 0; t < k; t++)
            {
                sim.Tick();
                loaded.Tick();
            }
            Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
            output.WriteLine($"save size {new FileInfo(path).Length} bytes, tick {sim.State.Tick}");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void T8_economic_skirmish_completes_with_a_winner()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(2, "economic_skirmish", 120, seed: 21).Calm());
        var maxTicks = SimConstants.TicksPerMinute * 30;
        for (var t = 0; t < maxTicks && !sim.State.Victory.IsEnded; t++)
        {
            sim.Tick();
            if (t % 1000 == 0) sim.DrainEvents();
        }
        var v = sim.State.Victory;
        Assert.True(v.IsEnded, $"no winner after 30 min, progress {string.Join(",", v.Progress)}");
        Assert.Contains(v.WinnerPlayerId, sim.State.Players.Keys);
        Assert.True(v.Progress[v.WinnerPlayerId] >= 120);
        Assert.All(sim.State.Players.Values.Where(p => p.Id != v.WinnerPlayerId), p => Assert.True(p.IsDefeated));
        Assert.True(v.DurationSeconds > 0);
        Assert.False(string.IsNullOrEmpty(v.EndReason));
        output.WriteLine($"{v.EndReason} after {v.DurationSeconds:F0} s");

        // The result survives save/load and the match stays frozen.
        var loaded = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.True(loaded.State.Victory.IsEnded);
        Assert.False(loaded.Tick());
    }

    [Fact]
    public void Human_vs_medium_ai_skirmish_scenario_ai_progresses_while_human_idles()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "skirmish", new ScenarioOptions { VictoryTarget = 60 });
        Assert.Equal(PlayerKind.Human, sim.State.Players[1].Kind);
        Assert.Equal(PlayerKind.Ai, sim.State.Players[2].Kind);
        for (var t = 0; t < SimConstants.TicksPerMinute * 20 && !sim.State.Victory.IsEnded; t++) sim.Tick();
        Assert.True(sim.State.Victory.IsEnded);
        Assert.Equal(2, sim.State.Victory.WinnerPlayerId);
        Assert.True(sim.State.Players[1].IsDefeated);
    }
}

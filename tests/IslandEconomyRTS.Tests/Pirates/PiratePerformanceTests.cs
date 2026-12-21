using System.Diagnostics;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>WP-11 budget check: four crews with about 24 armed pirate ships must stay far below the 50 ms tick.</summary>
[Collection(TimingCollection.Name)]
public class PiratePerformanceTests(ITestOutputHelper output)
{
    private const string MapId = "proc_isles_g5_rand_ns_4_7_a_lh";
    private const int ShipsPerCrew = 6;
    private static readonly string[] PirateSystems = ["NavalCombat", "PirateWaves", "PirateNests", "PirateShips", "PirateIntel"];

    private sealed class Timed(ISimulationSystem inner) : ISimulationSystem
    {
        public readonly Stopwatch Watch = new();
        public string Name => inner.Name;
        public void Initialize(GameSimulation sim) => inner.Initialize(sim);
        public void Update(GameSimulation sim)
        {
            Watch.Start();
            inner.Update(sim);
            Watch.Stop();
        }
    }

    [Fact]
    public void Four_crews_with_two_dozen_ships_stay_within_the_tick_budget()
    {
        var config = MatchConfigs.AiOnly(4, seed: 7).Calm();
        config.MapId = MapId;
        config.PirateMode = PirateMode.Plague;
        var systems = SystemPipeline.CreateDefault().Select(s => PirateSystems.Contains(s.Name) ? new Timed(s) : s).ToList();
        var sim = GameSimulation.CreateNew(TestUtil.Content, config, systems);
        sim.State.PirateCrews.Clear();
        PirateRules.EnsureCrews(sim.State, sim.Content, 800);
        Assert.Equal(4, sim.State.PirateCrews.Count);

        sim.RunTicks(3 * SimConstants.TicksPerMinute);
        foreach (var crew in sim.State.PirateCrews) crew.ArrivalRequested = true;
        sim.RunTicks(SimConstants.TicksPerMinute);
        TopUpFleets(sim);
        var pirateShips = sim.State.Ships.Values.Count(s => SimConstants.IsPirate(s.OwnerId));
        Assert.True(pirateShips >= 20, $"only {pirateShips} pirate ships");

        var timed = systems.OfType<Timed>().ToList();
        foreach (var t in timed) t.Watch.Reset();
        var total = Stopwatch.StartNew();
        const int ticks = 3 * SimConstants.TicksPerMinute;
        sim.RunTicks(ticks);
        total.Stop();

        var pirateMs = timed.Sum(t => t.Watch.Elapsed.TotalMilliseconds) / ticks;
        output.WriteLine($"{sim.State.PirateCrews.Count} crews, {pirateShips} pirate ships, {ticks} ticks: " +
            $"whole tick {total.Elapsed.TotalMilliseconds / ticks:0.000} ms, pirate systems {pirateMs:0.000} ms");
        foreach (var t in timed) output.WriteLine($"  {t.Name}: {t.Watch.Elapsed.TotalMilliseconds / ticks:0.000} ms/tick");
        // Generous for slow CI machines in Debug (measured about 0.35 ms locally).
        Assert.True(pirateMs < 5, $"pirate systems take {pirateMs:0.000} ms per tick");
    }

    private static void TopUpFleets(GameSimulation sim)
    {
        var nav = WaterNavigation.For(sim);
        var def = sim.Content.GetShip(sim.Content.Pirates.Wave.PirateShipId);
        foreach (var crew in sim.State.PirateCrews)
        {
            var anchor = sim.State.Ships.Values.FirstOrDefault(s => s.OwnerId == crew.Id);
            if (anchor is null) continue;
            var centre = new TilePos((int)anchor.X, (int)anchor.Y);
            var component = nav.ComponentOf(centre);
            var have = sim.State.Ships.Values.Count(s => s.OwnerId == crew.Id && s.DefId == def.Id);
            for (var k = have; k < ShipsPerCrew; k++)
            {
                var at = nav.NearestNavigable(new TilePos(centre.X + (k % 3) * 3 - 3, centre.Y + (k / 3) * 3 - 3), 6, component) ?? centre;
                var ship = GameSimulation.CreateShip(sim.State, def, crew.Id, at.X + 0.5, at.Y + 0.5, 0);
                ship.MountedCannons = def.MaxCannons;
            }
        }
    }
}

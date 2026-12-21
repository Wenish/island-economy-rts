using System.Globalization;
using System.Text;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-070 WP-1 diagnosis: four crews (Plague, dev spawn) arrive one after another. Logs every crew's nest site
/// ranking (tier, home and revier distances, edge spawn, water body) so the rule that stops a crew is visible.</summary>
public class PirateNestDiagnosisTests(ITestOutputHelper output)
{
    /// <summary>Large generated maps: the circle rules only push later crews down to tier 2 (next to other nests);
    /// every crew still founds.</summary>
    [Theory]
    [InlineData("proc_isles_g5_rand_ns_4_7_a_lh", 4)]
    [InlineData("proc_isles_g5_rand_ns_10_1_80_lh", 4)]
    [InlineData("proc_isles_g5_rand_ns_2_5_a_tl", 2)]
    public void Forced_crews_on_generated_maps_all_found_nests(string mapId, int players)
    {
        var (sim, founded) = RunSequential(mapId, players);
        Assert.Equal(sim.State.PirateCrews.Count, founded);
    }

    /// <summary>Small map: once the free islands are used up, later crews have no candidate at all and stay waiting with
    /// a silent retry (no event, no reason).</summary>
    [Fact]
    public void Forced_crews_without_free_islands_wait_silently()
    {
        var (sim, founded) = RunSequential("archipelago_01", 2);
        Assert.Equal(2, founded);
        foreach (var crew in sim.State.PirateCrews.Where(c => c.NestBuildingId == 0))
        {
            Assert.Empty(PirateNestRules.RankSites(sim, crew));
            Assert.Equal(PirateCrewStatus.Waiting, crew.Status);
            Assert.NotEqual(long.MaxValue, crew.NextWaveTick); // the arrival only scheduled a retry
            Assert.False(crew.HasRevier);
        }
    }

    private (GameSimulation Sim, int Founded) RunSequential(string mapId, int players)
    {
        var config = MatchConfigs.AiOnly(players, seed: 7).Calm();
        config.MapId = mapId;
        config.PirateMode = PirateMode.Plague;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        sim.State.PirateCrews.Clear();
        PirateRules.EnsureCrews(sim.State, sim.Content, 800);
        foreach (var crew in sim.State.PirateCrews) crew.NextWaveTick = long.MaxValue;
        sim.RunTicks(3 * SimConstants.TicksPerMinute);
        output.WriteLine($"{mapId}: {sim.Map.Width}x{sim.Map.Height}, {sim.Map.Islands.Count} islands, {sim.State.PirateCrews.Count} crews");

        var founded = 0;
        foreach (var crew in sim.State.PirateCrews)
        {
            output.WriteLine(Describe(sim, crew));
            crew.ArrivalRequested = true;
            for (var s = 0; s < 240 && crew.NestBuildingId == 0; s++) sim.RunTicks(SimConstants.TicksPerSecond);
            if (crew.NestBuildingId != 0) founded++;
            output.WriteLine($"  -> {crew.Status}, nest {(crew.NestBuildingId != 0 ? "founded" : "none")}, " +
                $"revier {(crew.HasRevier ? $"({crew.RevierX:0},{crew.RevierY:0})" : "-")}");
        }
        output.WriteLine($"founded {founded}/{sim.State.PirateCrews.Count}");
        return (sim, founded);
    }

    private static string Describe(GameSimulation sim, PirateCrewState crew)
    {
        var p = sim.Content.Pirates;
        var map = sim.Map;
        var nav = WaterNavigation.For(sim);
        var settled = sim.State.Settlements.Values.Select(s => s.IslandId).ToHashSet(StringComparer.Ordinal);
        var ranked = PirateNestRules.RankSites(sim, crew);
        var minNest = p.NestSite.MinNestDistanceFactor * p.RevierRadius;
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"crew {crew.Id}: settleable {map.Islands.Count(i => i.Settleable)}, unsettled {map.Islands.Count(i => i.Settleable && !settled.Contains(i.Id))}, " +
            $"with site {ranked.Count}, min home {p.NestSite.MinDistanceFromHomes}, min nest {minNest:0}");
        var tiers = new int[3];
        var edgeOk = 0;
        foreach (var site in ranked)
        {
            var (x, y) = PirateNestRules.SiteCentre(sim, site);
            var home = PirateNestRules.HomeDistance(sim, x, y);
            var nest = double.MaxValue;
            foreach (var other in sim.State.PirateCrews)
                if (other.Id != crew.Id && other.HasRevier)
                    nest = Math.Min(nest, Math.Sqrt((other.RevierX - x) * (other.RevierX - x) + (other.RevierY - y) * (other.RevierY - y)));
            var nestOk = nest >= minNest;
            var tier = home >= p.NestSite.MinDistanceFromHomes && nestOk ? 0 : nestOk ? 1 : 2;
            tiers[tier]++;
            var edge = PirateNestRules.EdgeSpawn(sim, site.Water);
            if (edge is not null) edgeOk++;
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"  {map.Islands[site.IslandIndex].Id,-12} tier {tier} home {home,6:0} nest {(nest == double.MaxValue ? "inf" : nest.ToString("0", CultureInfo.InvariantCulture)),6} " +
                $"water body {nav.ComponentOf(site.Water)} edge {(edge is { } e ? $"({e.X},{e.Y})" : "none")}");
        }
        sb.Append(CultureInfo.InvariantCulture, $"  tiers 0/1/2: {tiers[0]}/{tiers[1]}/{tiers[2]}, edge spawn ok {edgeOk}/{ranked.Count}");
        return sb.ToString();
    }
}

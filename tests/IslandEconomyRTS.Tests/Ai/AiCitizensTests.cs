using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>WP-3 (AI economy): the medium AI moves from settlers to citizens with alcohol and spices or tobacco
/// products, grown on a colony chosen by the crops its home island lacks; with disasters on it builds a doctor.</summary>
public class AiCitizensTests(ITestOutputHelper output)
{
    private static ContentDatabase SplitCropContent()
    {
        var source = TestUtil.Content;
        var baseMap = source.Maps.Single(m => m.Id == "archipelago_01");
        var islands = baseMap.Islands.Select(i => i.Id switch
        {
            "sugar_isle" => i with { Fertilities = ["grain", "sugarcane", "grapes"] },
            "timber_isle" => i with { Fertilities = ["grain", "spices", "cotton", "cocoa"] },
            _ => i
        }).ToList();
        var map = baseMap with { Id = "ai_split_crops", Islands = islands };
        return new ContentDatabase
        {
            Resources = source.Resources,
            Fertilities = source.Fertilities,
            NaturalResources = source.NaturalResources,
            Crops = source.Crops,
            Tiers = source.Tiers,
            Buildings = source.Buildings,
            Ships = source.Ships,
            Traders = source.Traders,
            AiDifficulties = source.AiDifficulties,
            StartingConditions = source.StartingConditions,
            VictoryConditions = source.VictoryConditions,
            Balance = source.Balance,
            Pirates = source.Pirates,
            Natives = source.Natives,
            Maps = [map, .. source.Maps],
            ContentHash = source.ContentHash
        };
    }

    private sealed record RunResult(int Citizens, int PeakCitizens, int Downgrades, int Rejected, int DoctorAtCitizens);

    private static int CitizenResidents(GameSimulation sim, int player) =>
        sim.State.Buildings.Values.Where(b => b.OwnerId == player && !b.IsRuin && b.Residence is { TierId: "citizens" }).Sum(b => b.Residence!.Residents);

    private RunResult Run(GameSimulation sim, int minutes)
    {
        var ai = sim.State.AiStates[1];
        int peak = 0, downgrades = 0, rejected = 0, doctorAt = -1;
        for (var m = 1; m <= minutes; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            foreach (var e in sim.DrainEvents())
            {
                if (e.PlayerId != 1) continue;
                if (e.Type == SimEventType.ResidenceDowngraded) downgrades++;
                if (e.Type == SimEventType.CommandRejected) rejected++;
            }
            var citizens = CitizenResidents(sim, 1);
            peak = Math.Max(peak, citizens);
            if (doctorAt < 0 && sim.State.Buildings.Values.Any(b => b.OwnerId == 1 && b.DefId == "doctor" && !b.IsRuin)) doctorAt = citizens;
            if (m % 10 == 0)
            {
                var tiers = sim.State.Buildings.Values.Where(b => b.OwnerId == 1 && b.Residence is not null && !b.IsRuin)
                    .GroupBy(b => b.Residence!.TierId).Select(g => $"{g.Key} {g.Count()}h/{g.Sum(b => b.Residence!.Residents)}");
                output.WriteLine($"min {m}: {string.Join(", ", tiers)}, coins {sim.State.Players[1].Treasury}");
            }
        }
        foreach (var s in sim.State.Settlements.Values.Where(s => s.OwnerId == 1))
            output.WriteLine($"{s.Name} ({s.IslandId}): " + string.Join(" ", sim.State.Buildings.Values
                .Where(b => b.SettlementId == s.Id && b.Residence is null && !b.IsRuin).GroupBy(b => b.DefId).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}")));
        output.WriteLine($"citizens {CitizenResidents(sim, 1)} (peak {peak}), downgrades {downgrades}, issued {ai.CommandsIssued}, rejected {ai.CommandsRejected}, doctor at {doctorAt} citizens");
        return new RunResult(CitizenResidents(sim, 1), peak, downgrades, rejected, doctorAt);
    }

    [Fact]
    public void Medium_ai_reaches_60_citizens_on_the_standard_map_within_60_minutes()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var result = Run(sim, 60);
        var ai = sim.State.AiStates[1];

        Assert.True(result.Citizens >= 60, $"only {result.Citizens} citizens");
        Assert.Equal(0, result.Downgrades);
        Assert.Equal(0, result.Rejected);
        Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
        // The home island (grain only) lacks every cash crop: the colony grows alcohol and tobacco, and the route brings
        // both home.
        var colony = sim.State.Settlements[ai.ColonySettlementId];
        var colonyBuildings = sim.State.Buildings.Values.Where(b => b.SettlementId == colony.Id).Select(b => b.DefId).ToHashSet();
        Assert.Contains("distillery", colonyBuildings);
        Assert.Contains("tobacco_workshop", colonyBuildings);
        var route = sim.State.TradeRoutes[ai.TradeRouteId];
        var homeStop = route.Stops.Single(s => s.TargetId == ai.HomeSettlementId);
        Assert.Contains(homeStop.Instructions, i => i.Resource == "alcohol" && i.Action == CargoAction.Unload);
        Assert.Contains(homeStop.Instructions, i => i.Resource == "tobacco_products" && i.Action == CargoAction.Unload);
    }

    [Fact]
    public void Medium_ai_settles_a_third_island_for_the_crops_its_citizens_need_on_the_standard_map()
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var result = Run(sim, 100);
        var ai = sim.State.AiStates[1];

        // Only the timber island grows the spices citizens need, so a third own settlement gets its own route.
        var own = sim.State.Settlements.Values.Where(s => s.OwnerId == 1).ToList();
        Assert.True(own.Count >= 3, $"only {own.Count} settlements");
        var spiceIsland = own.Single(s => s.IslandId == "timber_isle");
        Assert.Contains(sim.State.Buildings.Values, b => b.SettlementId == spiceIsland.Id && b.DefId == "spice_plantation");
        Assert.True(ai.TradeRouteIds.Count >= 2, $"{ai.TradeRouteIds.Count} routes");
        Assert.Equal(0, result.Rejected);
    }
    [Fact]
    public void Medium_ai_with_disasters_on_builds_a_doctor_and_keeps_its_citizens()
    {
        var config = MatchConfigs.AiOnly(1, seed: 3);
        config.DisastersEnabled = true;
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var result = Run(sim, 70);
        var ai = sim.State.AiStates[1];

        // DD-050: the doctor unlocks at 50 citizens and the plague only hits citizen houses from then on.
        Assert.True(result.DoctorAtCitizens >= 0, "no doctor built");
        var home = sim.State.Buildings.Values.Where(b => b.SettlementId == ai.HomeSettlementId && !b.IsRuin).ToList();
        Assert.Contains(home, b => b.DefId == "doctor" && b.Construction == ConstructionState.Completed);
        Assert.True(result.Citizens >= 60, $"only {result.Citizens} citizens left (peak {result.PeakCitizens})");
        Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
    }

    [Fact]
    public void Medium_ais_settle_their_colonies_on_islands_with_a_crop_their_homes_lack_on_a_north_south_map()
    {
        // Generated north/south map: AI 1's home grows cotton only (no alcohol, no spices or tobacco), AI 2's home
        // sugarcane (alcohol) but neither spices nor tobacco.
        var config = MatchConfigs.AiOnly(2).Calm();
        config.MapId = ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 2, 222));
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var ais = sim.State.AiStates.Values.ToList();
        for (var m = 0; m < 45 && ais.Any(a => a.ColonySettlementId == 0); m++) sim.RunTicks(SimConstants.TicksPerMinute);

        // Crop groups of the settler upgrade (tiers.json): alcohol from sugarcane or grapes; spices or tobacco products.
        string[][] groups = [["sugarcane", "grapes"], ["spices", "tobacco"]];
        foreach (var ai in ais)
        {
            Assert.NotEqual(0, ai.ColonySettlementId);
            var home = sim.Map.GetIsland(sim.State.Settlements[ai.HomeSettlementId].IslandId)!;
            var colony = sim.Map.GetIsland(sim.State.Settlements[ai.ColonySettlementId].IslandId)!;
            output.WriteLine($"AI {ai.PlayerId}: home {home.Id} [{string.Join(",", home.Fertilities)}], colony {colony.Id} [{string.Join(",", colony.Fertilities)}]");
            var missing = groups.Where(g => !g.Any(home.Fertilities.Contains)).ToList();
            Assert.NotEmpty(missing);
            Assert.Contains(missing, g => g.Any(colony.Fertilities.Contains));
            Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
        }
        // AI 1 lacks both groups and its colony grows both.
        var first = sim.Map.GetIsland(sim.State.Settlements[ais[0].ColonySettlementId].IslandId)!;
        Assert.All(groups, g => Assert.Contains(g, first.Fertilities.Contains));
    }

    [Fact]
    public void Medium_ai_selects_three_production_islands_and_continues_after_load()
    {
        var content = SplitCropContent();
        var config = MatchConfigs.AiOnly(1, seed: 17).Calm();
        config.MapId = "ai_split_crops";
        var direct = MatchFactory.Create(content, config);
        var ai = direct.State.AiStates[1];
        for (var minute = 0; minute < 120
                            && (ai.ProductionSettlementIds.Count < 2 || ai.TradeRouteIds.Count < 2); minute++)
            direct.RunTicks(SimConstants.TicksPerMinute);

        Assert.Equal(2, ai.ProductionSettlementIds.Count);
        var production = direct.State.Settlements.Values
            .Where(s => s.OwnerId == 1 && (s.Id == ai.HomeSettlementId || ai.ProductionSettlementIds.Contains(s.Id))).ToList();
        Assert.Equal(3, production.Count);
        Assert.Equal(3, production.Select(s => s.IslandId).Distinct().Count());
        Assert.True(ai.TradeRouteIds.Count >= 2, "AI did not persist/create both production routes");
        Assert.All(ai.TradeRouteIds, id => Assert.True(direct.State.TradeRoutes.ContainsKey(id)));

        var loaded = GameSimulation.FromState(content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(direct.State)));
        direct.RunTicks(SimConstants.TicksPerMinute * 2);
        loaded.RunTicks(SimConstants.TicksPerMinute * 2);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State),
            SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Equal(2, loaded.State.AiStates[1].ProductionSettlementIds.Count);
        Assert.Equal(2, loaded.State.AiStates[1].TradeRouteIds.Count);
    }
}

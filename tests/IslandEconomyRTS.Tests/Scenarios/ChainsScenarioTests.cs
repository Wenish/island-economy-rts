using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Scenarios;

public class ChainsScenarioTests(ITestOutputHelper output)
{
    private static readonly string[] HomeBuildings =
    [
        "forester", "fishermans_hut", "marketplace", "chapel", "sheep_farm", "weaver", "quarry", "stonemason",
        "grain_farm", "windmill", "bakery", "cattle_farm", "butcher", "iron_mine", "iron_smelter", "tool_smith",
        "tavern", "school", "citizen_residence", "hunting_lodge", "tailor", "swordsmith", "gunsmith", "cannon_foundry",
        "church", "public_bath", "college", "theatre", "merchant_residence", "aristocrat_residence",
    ];

    /// <summary>End-of-chain processors and the good each must have produced.</summary>
    private static readonly (string Building, string Output)[] EndGoods =
    [
        ("weaver", "cloth"), ("stonemason", "bricks"), ("windmill", "flour"), ("bakery", "food"), ("butcher", "food"),
        ("iron_smelter", "iron"), ("tool_smith", "tools"), ("tobacco_workshop", "tobacco_products"),
        ("spice_plantation", "spices"), ("hunting_lodge", "food"), ("vineyard", "alcohol"),
        ("cotton_plantation", "wool"), ("cocoa_plantation", "cocoa"), ("tailor", "clothes"), ("swordsmith", "swords"),
        ("gunsmith", "muskets"), ("cannon_foundry", "cannons"), ("gold_mine", "gold"), ("goldsmith", "jewelry"),
    ];

    private static GameSimulation Build() => ScenarioCatalog.Build(TestUtil.Content, "chains");

    private void Dump(GameSimulation sim)
    {
        foreach (var b in sim.State.Buildings.Values.OrderBy(b => b.OwnerId).ThenBy(b => b.Id))
            if (b.Residence is null)
                output.WriteLine($"p{b.OwnerId} s{b.SettlementId} {b.DefId} {b.Origin} rot{b.Rotation} {b.Construction} {b.Status} road={b.IsRoadConnected}");
    }

    [Fact]
    public void Chains_scenario_gives_human_and_ai_every_chain_with_sources_in_reach()
    {
        var sim = Build();
        Dump(sim);
        Assert.Equal(PlayerKind.Ai, sim.State.Players[2].Kind);
        var ai = sim.State.AiStates[2];
        Assert.Equal("Develop", ai.Phase);

        foreach (var pid in new[] { 1, 2 })
        {
            var home = sim.State.Settlements[sim.State.AiStates.ContainsKey(pid) ? sim.State.AiStates[pid].HomeSettlementId : sim.State.Settlements.Values.First(s => s.OwnerId == 1).Id];
            Assert.Equal(pid, home.OwnerId);
            var defs = sim.State.Buildings.Values.Where(b => b.SettlementId == home.Id).Select(b => b.DefId).ToList();
            foreach (var id in HomeBuildings) Assert.Contains(id, defs);
            Assert.Equal(2, defs.Count(d => d == "stonemason"));
            Assert.True(ConstructionRules.PlayerResidentsAtOrAbove(sim, pid, "settlers") >= 120);
        }
        // Both players have the sugar chain on a colony; the AI knows its colony.
        foreach (var pid in new[] { 1, 2 })
        {
            var colony = sim.State.Settlements.Values.Single(s => s.OwnerId == pid && s.IslandId == "sugar_isle");
            var colonyDefs = sim.State.Buildings.Values.Where(b => b.SettlementId == colony.Id).Select(b => b.DefId).ToList();
            Assert.Contains("sugarcane_plantation", colonyDefs);
            Assert.Contains("distillery", colonyDefs);
            Assert.Contains("tobacco_plantation", colonyDefs);
            Assert.Contains("tobacco_workshop", colonyDefs);
            Assert.Contains("vineyard", colonyDefs);
            Assert.Contains("gold_mine", colonyDefs);
            Assert.Contains("goldsmith", colonyDefs);
            var spice = sim.State.Settlements.Values.Single(s => s.OwnerId == pid && s.IslandId == "timber_isle");
            var spiceDefs = sim.State.Buildings.Values.Where(b => b.SettlementId == spice.Id).Select(b => b.DefId).ToList();
            foreach (var id in new[] { "spice_plantation", "cotton_plantation", "weaver", "cocoa_plantation" }) Assert.Contains(id, spiceDefs);
            if (pid == 2) Assert.Equal(colony.Id, ai.ColonySettlementId);
            // One route per colony, each with its own ship, bringing the colony goods home; the first ship stays free.
            var routes = sim.State.TradeRoutes.Values.Where(r => r.OwnerId == pid).OrderBy(r => r.Id).ToList();
            Assert.Equal(2, routes.Count);
            Assert.Equal([colony.Id, spice.Id], routes.Select(r => r.Stops[1].TargetId));
            Assert.All(routes, r => Assert.Single(r.ShipIds));
            Assert.Equal(0, sim.State.Ships.Values.Where(s => s.OwnerId == pid).MinBy(s => s.Id)!.TradeRouteId);
            if (pid == 2) Assert.Equal(routes[0].Id, ai.TradeRouteId);
        }

        Assert.All(sim.State.Buildings.Values, b => Assert.Equal(ConstructionState.Completed, b.Construction));
        Assert.All(sim.State.Buildings.Values, b =>
            Assert.True(b.IsRoadConnected || !sim.Content.GetBuilding(b.DefId).RequiresRoad, $"{b.DefId} {b.Id} p{b.OwnerId}"));

        // Every carrier processor has a producer of each input in its catchment (warehouses only for wood).
        foreach (var b in sim.State.Buildings.Values)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            if (def.FetchRadius <= 0 || def.Recipe is not { Inputs.Count: > 0 } recipe) continue;
            foreach (var input in recipe.Inputs)
            {
                var producer = sim.State.Buildings.Values.Any(p => p.SettlementId == b.SettlementId && p.Id != b.Id
                    && sim.Content.GetBuilding(p.DefId).Recipe is { } r && r.Outputs.Any(o => o.Resource == input.Resource)
                    && FootprintTiles(sim, p).Any(t => CarrierRules.InReach(def, b.Origin, b.Rotation, t)));
                var warehouse = CarrierRules.FindSource(sim, b.OwnerId, def, b.Origin, b.Rotation, input.Resource) is not null;
                Assert.True(producer || (input.Resource == "wood" && warehouse), $"{b.DefId} {b.Id} p{b.OwnerId}: no source of {input.Resource}");
            }
        }

        // DD-011: scenario-planted fields/trees start ripe; every harvest building has enough in range.
        foreach (var b in sim.State.Buildings.Values)
        {
            var def = sim.Content.GetBuilding(b.DefId);
            if (def.Harvest is null) continue;
            var ripe = HarvestRules.CountTargets(sim, b.OwnerId, def, b.Origin, b.Rotation, readyOnly: true);
            output.WriteLine($"p{b.OwnerId} {b.DefId} {b.Id}: {ripe} ready plants (wanted {SettlementPlanner.WantedPlants(sim, def)})");
            Assert.True(ripe >= SettlementPlanner.WantedPlants(sim, def) / 2, $"{b.DefId} {b.Id} p{b.OwnerId}: only {ripe} ready plants");
        }
        Assert.Contains(sim.State.Vegetation.Values, v => v.Kind == VegetationKind.Field && v.Crop == "grain" && v.OwnerId == 2);
        Assert.Contains(sim.State.Vegetation.Values, v => v.Kind == VegetationKind.Field && v.Crop == "sugarcane" && v.OwnerId == 1);
        foreach (var crop in new[] { "tobacco", "spices", "grapes", "cotton", "cocoa" })
        foreach (var pid in new[] { 1, 2 })
            Assert.Contains(sim.State.Vegetation.Values, v => v.Kind == VegetationKind.Field && v.Crop == crop && v.OwnerId == pid);
        // DD-046: enough citizens and merchants per player for the Anno unlocks (tailor 200 citizens, gunsmith 400 merchants).
        foreach (var pid in new[] { 1, 2 })
        {
            Assert.True(ConstructionRules.PlayerResidentsAtOrAbove(sim, pid, "citizens") >= 200, $"p{pid} citizens");
            Assert.True(ConstructionRules.PlayerResidentsAtOrAbove(sim, pid, "merchants") >= 400, $"p{pid} merchants");
        }
        // DD-047: every residence starts with all service entry requirements of its tier (else it would drop a tier).
        foreach (var house in sim.State.Buildings.Values.Where(b => b.Residence is not null))
        {
            if (PopulationRules.PreviousTier(sim, house.Residence!.TierId) is not { } previous) continue;
            foreach (var need in previous.Needs.Where(n => n.Kind == NeedKind.Service && n.RequiredForUpgrade))
                Assert.True(PopulationRules.IsCovered(sim, house, need.Target), $"p{house.OwnerId} {house.DefId} {house.Id}: no {need.Target}");
        }

        // Every stonemason reaches the quarry.
        foreach (var b in sim.State.Buildings.Values.Where(b => b.DefId == "stonemason"))
            Assert.NotNull(QuarryRules.FindQuarry(sim, b.OwnerId, sim.Content.GetBuilding(b.DefId), b.Origin, b.Rotation, requireFreeSlot: false));
    }

    [Fact]
    public void Chains_scenario_produces_every_end_good_and_the_ai_keeps_playing()
    {
        var sim = Build();
        var startTiers = sim.State.Buildings.Values.Where(b => b.Residence is not null)
            .ToDictionary(b => b.Id, b => sim.Content.GetTier(b.Residence!.TierId).Order);
        var produced = new HashSet<(int Player, string Building)>();
        var alcohol = new HashSet<int>();
        var before = sim.State.Buildings.Count(b => b.Value.OwnerId == 2);
        // The AI log is bounded (64 entries; tax steps fill it), so the upgrade entry is looked for during the run.
        var upgradeLogged = false;
        for (var second = 0; second < 180; second++)
        {
            sim.RunTicks(SimTime.SecondsToTicks(1));
            upgradeLogged |= sim.State.AiStates[2].Log.Any(l => l.Text == "Enabled auto-upgrade to Citizens." || l.Text.StartsWith("Holding upgrades to Citizens:"));
            foreach (var b in sim.State.Buildings.Values)
            {
                foreach (var (building, good) in EndGoods)
                    if (b.DefId == building && b.OutputStorage.TryGetValue(good, out var n) && n > 0) produced.Add((b.OwnerId, building));
                if (b.DefId == "distillery" && b.OutputStorage.TryGetValue("alcohol", out var a) && a > 0) alcohol.Add(b.OwnerId);
            }
        }
        var events = sim.DrainEvents();
        foreach (var line in sim.State.AiStates[2].Log) output.WriteLine($"{line.Tick}: {line.Text}");
        foreach (var pid in new[] { 1, 2 })
        foreach (var (building, _) in EndGoods)
            Assert.True(produced.Contains((pid, building)), $"p{pid} {building} produced nothing in 3 minutes");
        Assert.Equal([1, 2], alcohol.Order());

        var ai = sim.State.AiStates[2];
        Assert.True(ai.Decisions > 0);
        Assert.Equal(0, ai.CommandsRejected);
        Assert.Equal("Develop", ai.Phase);
        // Settler houses auto-upgrade towards citizens, or (WP-3 upgrade gate) wait for the supply or services the
        // citizens need; the log names the target tier.
        Assert.True(upgradeLogged, "no auto-upgrade to Citizens logged");
        Assert.True(sim.State.Players[2].Treasury >= 0, $"AI treasury {sim.State.Players[2].Treasury}");
        Assert.DoesNotContain(events, e => e.Type == SimEventType.CommandRejected);
        output.WriteLine($"AI buildings {before} -> {sim.State.Buildings.Count(b => b.Value.OwnerId == 2)}, commands {ai.CommandsIssued}");

        // DD-047: the seeded stock, the colony goods the routes ship home and the services keep every house at its tier
        // for 15 game minutes (the home stock alone ran out after about 12; the colony stock lasts until about minute 20).
        var homes = new[] { 1, 2 }.Select(pid => sim.State.Settlements.Values.Where(s => s.OwnerId == pid).MinBy(s => s.Id)!).ToList();
        var peak = new Dictionary<(int, string), int>();
        for (var second = 180; second < 900; second += 10)
        {
            sim.RunTicks(SimTime.SecondsToTicks(10));
            foreach (var home in homes)
            foreach (var good in new[] { "spices", "jewelry" })
                peak[(home.OwnerId, good)] = Math.Max(peak.GetValueOrDefault((home.OwnerId, good)), home.GetAmount(good));
        }
        events.AddRange(sim.DrainEvents());
        Assert.DoesNotContain(events, e => e.Type == SimEventType.ResidenceDowngraded);
        // Colony goods arrived home: more than the home stock was seeded with (200 spices, 40 jewelry).
        foreach (var pid in new[] { 1, 2 })
        {
            Assert.True(peak[(pid, "spices")] > 200, $"p{pid} spices peak {peak[(pid, "spices")]}");
            Assert.True(peak[(pid, "jewelry")] > 40, $"p{pid} jewelry peak {peak[(pid, "jewelry")]}");
        }
        Assert.DoesNotContain(sim.State.AiStates[2].Log, l => l.Text.StartsWith("Created trade route"));
        foreach (var (id, order) in startTiers)
        {
            // DD-054: the AI may clear a block of houses for a tier service its full town has no site for.
            if (!sim.State.Buildings.TryGetValue(id, out var house)) continue;
            Assert.True(sim.Content.GetTier(house.Residence!.TierId).Order >= order, $"p{house.OwnerId} residence {id} dropped to {house.Residence.TierId}");
        }
    }

    private static IEnumerable<TilePos> FootprintTiles(GameSimulation sim, BuildingState b)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            yield return b.Origin.Offset(x, y);
    }
}

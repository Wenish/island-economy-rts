using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-056: the medium AI keeps its ore flowing when its iron mountain runs dry.</summary>
public class AiMineTests(ITestOutputHelper output)
{
    /// <summary>Content where the mine upgrades unlock right away, so the test needs no citizen town.</summary>
    private static readonly Lazy<ContentDatabase> EarlyUpgrades = new(() =>
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        const string path = "Content/Data/buildings.json";
        var buildings = JsonNode.Parse(files[path])!.AsArray();
        foreach (var b in buildings)
            if ((string?)b!["id"] is "large_iron_mine" or "deep_iron_mine")
                b["unlock"] = JsonNode.Parse("{ \"tierId\": \"pioneers\", \"minResidents\": 1 }");
        files[path] = buildings.ToJsonString();
        return ContentLoader.LoadFromFiles(files);
    });

    private static void Supply(GameSimulation sim, BuildingState mine)
    {
        sim.State.Players[1].Treasury = Math.Max(sim.State.Players[1].Treasury, 30000);
        var s = sim.State.Settlements[mine.SettlementId];
        foreach (var good in new[] { "wood", "bricks", "tools" })
            s.Inventory[good] = Math.Max(s.GetAmount(good), 40);
    }

    private static void Exhaust(GameSimulation sim, BuildingState mine) =>
        sim.State.MineReserves[MineRules.MountainAt(sim, mine.Origin)!.Key] = new MineReserveState { Remaining = 0, Expanded = true };

    [Fact]
    public void Medium_ai_upgrades_its_depleted_iron_mine_to_large_then_deep()
    {
        var sim = MatchFactory.Create(EarlyUpgrades.Value, MatchConfigs.AiOnly(1, seed: 3).Calm());
        BuildingState? mine = null;
        for (var m = 0; m < 60 && mine is null; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            mine = sim.State.Buildings.Values.FirstOrDefault(b => b.OwnerId == 1 && b.DefId == "iron_mine" && b.Construction == ConstructionState.Completed);
        }
        Assert.NotNull(mine);
        var key = MineRules.MountainAt(sim, mine.Origin)!.Key;
        sim.State.MineReserves[key] = new MineReserveState { Remaining = 0 };
        for (var s = 0; s < 300 && mine.DefId == "iron_mine"; s += 5)
        {
            Supply(sim, mine);
            sim.RunTicks(SimConstants.TicksPerSecond * 5);
        }
        foreach (var e in sim.State.AiStates[1].Log.TakeLast(10)) output.WriteLine($"{e.Tick / 20}s {e.Text}");
        Assert.Equal("large_iron_mine", mine.DefId);
        Assert.Equal(120, MineRules.Remaining(sim, MineRules.MountainAt(sim, mine.Origin)!));

        Exhaust(sim, mine);
        for (var s = 0; s < 300 && mine.DefId == "large_iron_mine"; s += 5)
        {
            Supply(sim, mine);
            sim.RunTicks(SimConstants.TicksPerSecond * 5);
        }
        Assert.Equal("deep_iron_mine", mine.DefId);
        sim.RunTicks(SimConstants.TicksPerMinute * 3);
        Assert.NotEqual(ProductionStatus.Depleted, mine.Status);
        // The upgraded mine still counts as the chain's mine: no second one on the exhausted mountain.
        Assert.DoesNotContain(sim.State.Buildings.Values, b => b.OwnerId == 1 && b.DefId == "iron_mine");
    }
}

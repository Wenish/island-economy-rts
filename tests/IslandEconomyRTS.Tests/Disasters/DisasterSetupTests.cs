using System.Text.Json;
using System.Text.Json.Nodes;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Disasters;

/// <summary>DD-049 WP-1: fire station and doctor content, balance values, the disasters switch and the disaster RNG.</summary>
public sealed class DisasterSetupTests
{
    private static ContentDatabase Db => TestUtil.Content;

    [Theory]
    [InlineData("fire_station", 150, 5, 0, 3, 15, "settlers", 15)]
    [InlineData("doctor", 450, 4, 9, 4, 16, "citizens", 50)]
    public void FireStationAndDoctor_HaveAnnoValues(string id, int coins, int wood, int bricks, int tools, int radius, string tier, int residents)
    {
        var b = Db.GetBuilding(id);
        Assert.Equal(BuildingCategory.Public, b.Category);
        Assert.Equal(new FootprintDefinition { Width = 2, Height = 2 }, b.Footprint);
        Assert.Equal(coins, b.BuildCost.Coins);
        int Amount(string r) => b.BuildCost.Goods.FirstOrDefault(g => g.Resource == r)?.Amount ?? 0;
        Assert.Equal((wood, bricks, tools), (Amount("wood"), Amount("bricks"), Amount("tools")));
        Assert.Equal(id, b.ServiceId);
        Assert.Equal(radius, b.ServiceRadius);
        Assert.Equal(new UnlockRequirement { TierId = tier, MinResidents = residents }, b.Unlock);
        Assert.True(b.RequiresRoad);
        Assert.True(b.Workers > 0);
        Assert.Equal("building_" + id, b.VisualId);
        // No tier needs these services: they protect, they do not satisfy a need.
        Assert.DoesNotContain(Db.Tiers.SelectMany(t => t.Needs), n => n.Target == id);
    }

    [Fact]
    public void Balance_HasFireAndPlagueValues()
    {
        var bal = Db.Balance;
        Assert.Equal(10, bal.FireCheckIntervalSeconds);
        Assert.Equal(0.001, bal.FireIgnitionChancePerBuildingPerMinute);
        Assert.Equal(30, bal.FireSpreadSeconds);
        Assert.Equal(60, bal.FireBurnDownSeconds);
        Assert.Equal(5, bal.FireExtinguishSeconds);
        Assert.Equal("fire_station", bal.FireStationServiceId);
        Assert.Equal(10, bal.PlagueCheckIntervalSeconds);
        Assert.Equal(0.0003, bal.PlagueOutbreakChancePerResidencePerMinute);
        Assert.Equal(6, bal.PlagueSpreadRadius);
        Assert.Equal(0.05, bal.PlagueSpreadChance);
        Assert.Equal(20, bal.PlagueHealSecondsWithDoctor);
        Assert.Equal(240, bal.PlagueDurationSeconds);
        Assert.Equal(900, bal.PlagueImmunitySeconds);
        Assert.Equal(20, bal.PlagueHappinessPenalty);
        Assert.Equal(0.1, bal.PlagueResidentLossFraction);
        Assert.Equal("doctor", bal.DoctorServiceId);
    }

    [Fact]
    public void Validation_RejectsBurnDownBeforeSpread()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/balance.json"] = files["Content/Data/balance.json"].Replace("\"fireBurnDownSeconds\": 60", "\"fireBurnDownSeconds\": 20");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("fireBurnDownSeconds"));
    }

    [Fact]
    public void Validation_RejectsExtinguishingInNoTime()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/balance.json"] = files["Content/Data/balance.json"].Replace("\"fireExtinguishSeconds\": 5", "\"fireExtinguishSeconds\": 0");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("fireExtinguishSeconds"));
    }

    [Fact]
    public void Validation_RejectsUnknownDoctorService()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files["Content/Data/balance.json"] = files["Content/Data/balance.json"].Replace("\"doctorServiceId\": \"doctor\"", "\"doctorServiceId\": \"healer\"");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("doctorServiceId"));
    }

    [Fact]
    public void Disasters_DefaultOn_DevScenariosOff()
    {
        Assert.True(new MatchConfig().DisastersEnabled);
        Assert.True(MatchConfigs.QuickPlay().DisastersEnabled);
        var scenario = ScenarioCatalog.Build(Db, "population");
        Assert.False(scenario.State.Match.DisastersEnabled);
    }

    [Fact]
    public void DisasterRng_IsSeparateSeededStream()
    {
        var a = GameSimulation.CreateNew(Db, MatchConfigs.QuickPlay("Tester", 42));
        var b = GameSimulation.CreateNew(Db, MatchConfigs.QuickPlay("Tester", 42).Calm());
        Assert.NotEqual(0UL, a.State.DisasterRng.State);
        Assert.Equal(a.State.DisasterRng.State, b.State.DisasterRng.State);
        Assert.NotEqual(a.State.Rng.State, a.State.DisasterRng.State);
        Assert.Equal(a.State.Rng.State, b.State.Rng.State);
    }

    [Fact]
    public void SaveRoundTrip_KeepsDisastersOffAndDisasterRng()
    {
        var sim = TestUtil.NewQuickPlay();
        Assert.False(sim.State.Match.DisastersEnabled);
        sim.RunTicks(100);
        var loaded = GameSimulation.FromState(Db, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.False(loaded.State.Match.DisastersEnabled);
        Assert.Equal(sim.State.DisasterRng.State, loaded.State.DisasterRng.State);
        Assert.Equal(sim.State.DisasterRng.Increment, loaded.State.DisasterRng.Increment);
        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void OldSaveWithoutDisasterFields_LoadsWithDefaults()
    {
        var sim = TestUtil.NewQuickPlay();
        var node = JsonNode.Parse(SaveGameSerializer.SerializeStateJson(sim.State))!;
        node.AsObject().Remove("disasterRng");
        node["match"]!.AsObject().Remove("disastersEnabled");
        var state = JsonSerializer.Deserialize<GameState>(node.ToJsonString(), SaveGameSerializer.JsonOptions)!;
        var loaded = GameSimulation.FromState(Db, state);
        Assert.True(loaded.State.Match.DisastersEnabled);
        Assert.Equal(GameSimulation.CreateDisasterRng(sim.State.Match.Seed).State, loaded.State.DisasterRng.State);
    }

    [Fact]
    public void FireAndPlagueFields_AreOmittedWhenDefault()
    {
        var json = System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeStateJson(TestUtil.NewQuickPlay().State));
        foreach (var field in new[] { "fireTicks", "isRuin", "fireCartTargetId", "fireCartPath", "fireCartTicks", "fireCartWorkTicks", "fireCartReturning", "plagueTicks" })
            Assert.DoesNotContain($"\"{field}\"", json);
    }
}

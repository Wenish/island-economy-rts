using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-063: monument unlock, palace and cathedral (once per player, cathedral = church + chapel, tax tolerance)
/// and the money and area score parts.</summary>
public sealed class MonumentTests
{
    private static int Interval(GameSimulation sim) => SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds);

    private static void NextInterval(GameSimulation sim)
    {
        var interval = Interval(sim);
        do sim.Tick(); while (sim.State.Tick % interval != 0);
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    /// <summary>Test setup: a house counted as the given tier with that many residents, plenty of coins and goods.</summary>
    private static BuildingState Rich(GameSimulation sim, string tierId, int residents, int happiness = 50)
    {
        var house = Eco.Force(sim, "citizen_residence", Eco.LeftResidences[0]);
        house.Residence!.TierId = tierId;
        house.Residence.Residents = residents;
        house.Residence.Happiness = happiness;
        sim.State.Players[1].Treasury = 100_000;
        var s = Sites.Settlement(sim);
        foreach (var good in new[] { "wood", "bricks", "tools" }) s.Inventory[good] = 100;
        return house;
    }

    /// <summary>First origin (rotation 0, row by row) where the building may be placed now.</summary>
    private static TilePos? Site(GameSimulation sim, string defId, Func<TilePos, bool>? accept = null)
    {
        var map = sim.Map;
        var settlement = Sites.Settlement(sim).Id;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            var p = new TilePos(x, y);
            if (sim.State.TerritorySettlement[map.Index(p)] != settlement) continue;
            if (accept is not null && !accept(p)) continue;
            if (PlacementCheck.CheckBuilding(sim, 1, defId, p, 0, new PlacementPreview())) return p;
        }
        return null;
    }

    [Fact]
    public void Monument_UnlocksAfterThirtyMinutesOfHappyCitizens_AndABreakResetsTheClock()
    {
        var sim = Eco.WithRoads();
        var house = Rich(sim, "citizens", 200, happiness: 80);
        var player = sim.State.Players[1];
        var interval = Interval(sim);
        var intervals = (int)(sim.Content.Balance.MonumentUnlock.Seconds / sim.Content.Balance.PopulationIntervalSeconds);
        Assert.Equal(30, intervals);
        Assert.Null(Site(sim, "monument"));
        var locked = sim.ExecuteNow(1, new PlaceBuildingCommand("monument", Eco.LeftResidences[3]));
        Assert.Equal(CommandRejectReason.NotUnlocked, locked.Reason);

        for (var i = 0; i < 10; i++) MonumentRules.UpdateMonumentProgress(sim, interval);
        Assert.Equal(10L * interval, player.MonumentProgressTicks);
        // Happiness below 70 (or too few citizens) for one interval resets the clock.
        house.Residence!.Happiness = 69;
        MonumentRules.UpdateMonumentProgress(sim, interval);
        Assert.Equal(0, player.MonumentProgressTicks);
        house.Residence.Happiness = 80;
        house.Residence.Residents = 199;
        MonumentRules.UpdateMonumentProgress(sim, interval);
        Assert.Equal(0, player.MonumentProgressTicks);

        house.Residence.Residents = 200;
        sim.DrainEvents();
        for (var i = 0; i < intervals - 1; i++) MonumentRules.UpdateMonumentProgress(sim, interval);
        Assert.False(player.MonumentUnlocked);
        Assert.Equal(60, MonumentRules.SecondsUntilUnlock(sim, player));
        MonumentRules.UpdateMonumentProgress(sim, interval);
        Assert.True(player.MonumentUnlocked);
        Assert.Equal(0, MonumentRules.SecondsUntilUnlock(sim, player));
        Assert.Single(sim.DrainEvents(), e => e.Type == SimEventType.MonumentUnlocked && e.PlayerId == 1);

        // Stays unlocked after the citizens leave; other players are unaffected.
        house.Residence.Residents = 0;
        MonumentRules.UpdateMonumentProgress(sim, interval);
        Assert.True(player.MonumentUnlocked);
        Assert.False(MonumentRules.IsMonumentUnlocked(sim, 2));
        var site = Site(sim, "monument");
        Assert.NotNull(site);
        Eco.Ok(sim, new PlaceBuildingCommand("monument", site.Value));
    }

    [Fact]
    public void PopulationSystem_TracksMonumentProgress_AndResetsWithoutHappyCitizens()
    {
        var sim = Eco.WithRoads();
        var player = sim.State.Players[1];
        player.MonumentProgressTicks = 1000;
        NextInterval(sim);
        Assert.Equal(0, player.MonumentProgressTicks);
        Assert.False(player.MonumentUnlocked);
    }

    [Fact]
    public void Palace_NeedsAristocrats_AndIsOncePerPlayer()
    {
        var sim = Eco.WithRoads();
        var house = Rich(sim, "aristocrats", 1499);
        var palace = sim.Content.GetBuilding("palace");
        Assert.Equal((5, 7), (palace.Footprint.Width, palace.Footprint.Height));
        Assert.Null(Site(sim, "palace"));

        house.Residence!.Residents = 1500;
        var site = Site(sim, "palace");
        Assert.NotNull(site);
        var other = Site(sim, "palace", p => p.X >= site.Value.X + 5 || p.Y >= site.Value.Y + 7);
        Assert.NotNull(other);
        Assert.Null(Site(sim, "cathedral")); // 2500 aristocrats
        Eco.Ok(sim, new PlaceBuildingCommand("palace", site.Value));
        var placed = Sites.LastBuilding(sim);
        Assert.Equal(ConstructionState.UnderConstruction, placed.Construction);

        // A second one is rejected even while the first is unfinished.
        var again = sim.ExecuteNow(1, new PlaceBuildingCommand("palace", other.Value));
        Assert.Equal(CommandRejectReason.LimitReached, again.Reason);
        Assert.Equal(1, MonumentRules.CountForPlayer(sim, 1, "palace"));

        // Ruins do not count: the burned-down palace may be rebuilt.
        placed.IsRuin = true;
        Assert.Equal(0, MonumentRules.CountForPlayer(sim, 1, "palace"));
    }

    [Fact]
    public void PlacingTwoPalacesInOneCommandBatch_RejectsTheSecond()
    {
        var sim = Eco.WithRoads();
        Rich(sim, "aristocrats", 1500);
        var first = Site(sim, "palace")!.Value;
        var second = Site(sim, "palace", p => p.X >= first.X + 5 || p.Y >= first.Y + 7);
        Assert.NotNull(second);
        var preview = new PlacementPreview();
        PlacementCheck.CheckBuildings(sim, 1, "palace", [first, second.Value], 0, preview);
        Assert.Equal(1, preview.ValidCount);
        Assert.Equal(CommandRejectReason.LimitReached, preview.Items[1].Reason);
    }

    [Theory]
    [InlineData("church", "church", "chapel", 20)]
    [InlineData("cathedral", "church", "chapel", 22)]
    [InlineData("college", "college", "school", 14)]
    public void HigherService_CoversBothNeeds(string building, string primary, string basic, int radius)
    {
        var sim = Eco.WithRoads();
        Rich(sim, "aristocrats", 2500);
        var def = sim.Content.GetBuilding(building);
        Assert.Equal(radius, def.ServiceRadius);
        Assert.False(sim.Content.GetBuilding(basic).ProvidesService(primary));

        var house = Eco.Force(sim, "citizen_residence", Eco.LeftResidences[2]);
        Assert.False(PopulationRules.IsCovered(sim, house, basic));
        // Place the only provider next to the main road (x = 55).
        var site = Site(sim, building, p => (p.X == 56 || p.X + def.Footprint.Width == 55) && p.Y >= 34 && p.Y + def.Footprint.Height <= 55);
        Assert.NotNull(site);
        var provider = Eco.Force(sim, building, site.Value);
        Assert.True(provider.IsRoadConnected, $"{building} at {site.Value}");
        Assert.True(PopulationRules.IsCovered(sim, house, primary));
        Assert.True(PopulationRules.IsCovered(sim, house, basic));
        Assert.False(PopulationRules.IsCovered(sim, house, basic == "chapel" ? "school" : "chapel"));
    }

    [Fact]
    public void TaxTolerance_CancelsTheAristocratTaxPenalty_AndDecaysOverThirtyMinutes()
    {
        var sim = Eco.WithRoads();
        Rich(sim, "aristocrats", 1500);
        var player = sim.State.Players[1];
        var max = sim.Content.Balance.TaxRate.MaxPercent;
        Eco.Ok(sim, new SetTaxRateCommand("aristocrats", max));
        Eco.Ok(sim, new SetTaxRateCommand("citizens", max));
        Assert.Equal(-20, PopulationRules.TaxHappiness(sim, player, "aristocrats"), 6);

        var site = Site(sim, "palace")!.Value;
        Eco.Force(sim, "palace", site);
        var grant = Assert.Single(player.TaxTolerances!);
        Assert.Equal("aristocrats", grant.TierId);
        Assert.Equal(0, PopulationRules.TaxHappiness(sim, player, "aristocrats"), 6);
        Assert.Equal(-20, PopulationRules.TaxHappiness(sim, player, "citizens"), 6); // other tiers unaffected

        Eco.RunSeconds(sim, 900);
        Assert.Equal(-10, PopulationRules.TaxHappiness(sim, player, "aristocrats"), 6);
        Assert.Equal(900, MonumentRules.TaxToleranceSecondsLeft(sim, player), 6);

        // A second grant stacks; the bonus never turns into extra happiness.
        Eco.Ok(sim, new SetTaxRateCommand("aristocrats", 120));
        MonumentRules.GrantTaxTolerance(sim, 1, sim.Content.GetBuilding("cathedral").TaxTolerance!);
        Assert.Equal(30, MonumentRules.TaxToleranceBonus(sim, player, "aristocrats"), 6);
        Assert.Equal(0, PopulationRules.TaxHappiness(sim, player, "aristocrats"), 6);
        Eco.Ok(sim, new SetTaxRateCommand("aristocrats", sim.Content.Balance.TaxRate.MinPercent));
        Assert.Equal(20, PopulationRules.TaxHappiness(sim, player, "aristocrats"), 6);

        Eco.RunSeconds(sim, 1800);
        NextInterval(sim);
        Assert.Null(player.TaxTolerances);
        Eco.Ok(sim, new SetTaxRateCommand("aristocrats", max));
        Assert.Equal(-20, PopulationRules.TaxHappiness(sim, player, "aristocrats"), 6);
    }

    [Fact]
    public void SaveWithTaxToleranceAndMonumentProgress_ContinuesIdentically()
    {
        var sim = Eco.WithRoads();
        Rich(sim, "aristocrats", 1500);
        Eco.Ok(sim, new SetTaxRateCommand("aristocrats", sim.Content.Balance.TaxRate.MaxPercent));
        Eco.Ok(sim, new PlaceBuildingCommand("palace", Site(sim, "palace")!.Value));
        var palace = Sites.LastBuilding(sim);
        Eco.RunSeconds(sim, sim.Content.GetBuilding("palace").BuildTimeSeconds + 5);
        Assert.Equal(ConstructionState.Completed, palace.Construction);
        var player = sim.State.Players[1];
        Assert.NotNull(player.TaxTolerances);
        player.MonumentProgressTicks = 12_000;
        Eco.RunSeconds(sim, 200);

        var loaded = Reload(sim);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.Single(loaded.State.Players[1].TaxTolerances!);
        Assert.Equal(PopulationRules.TaxHappiness(sim, player, "aristocrats"),
            PopulationRules.TaxHappiness(loaded, loaded.State.Players[1], "aristocrats"));
        Eco.RunSeconds(sim, 600);
        Eco.RunSeconds(loaded, 600);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Score_CountsMoneyAndSettledArea()
    {
        var sim = Eco.WithRoads();
        var player = sim.State.Players[1];
        player.Treasury = 12_999;
        var score = ScoreRules.ComputeAll(sim)[1];
        Assert.Equal(12, score.Money);
        player.Treasury = -3000;
        Assert.Equal(0, ScoreRules.ComputeAll(sim)[1].Money);

        var settlement = Sites.Settlement(sim);
        var tiles = sim.State.TerritorySettlement.Count(s => s == settlement.Id);
        Assert.True(tiles >= 100, $"territory {tiles}");
        Assert.Equal(tiles, ScoreRules.TerritoryTiles(sim, 1));
        score = ScoreRules.ComputeAll(sim)[1];
        Assert.Equal(tiles / 100, score.Area);
        Assert.Equal(score.Buildings + score.Residents + score.Goods + score.Money + score.Area, score.Total);
        Assert.Equal(0, ScoreRules.TerritoryTiles(sim, 2));

        // The cached count follows territory changes.
        var post = sim.State.Buildings[settlement.TradingPostBuildingId];
        post.IsRuin = true;
        post.Construction = ConstructionState.UnderConstruction;
        sim.Grid.RecomputeTerritory();
        Assert.True(ScoreRules.TerritoryTiles(sim, 1) < tiles);
    }
}

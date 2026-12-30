using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-133: the four AI difficulties and their economic differences.</summary>
public class AiDifficultyTests(ITestOutputHelper output)
{
    private static AiDifficultyDefinition Level(string id) => TestUtil.Content.FindAiDifficulty(id)!;

    private static (GameSimulation Sim, AiState Ai, SettlementState Home) Fixture(string difficulty)
    {
        var sim = Sites.Founded();
        var home = Sites.Settlement(sim);
        var ai = new AiState { PlayerId = 1, DifficultyId = difficulty, HomeSettlementId = home.Id, Phase = AiPhases.Develop };
        sim.State.AiStates[1] = ai;
        return (sim, ai, home);
    }

    private static BuildingState House(GameSimulation sim, string tierId, TilePos at)
    {
        var tier = sim.Content.GetTier(tierId);
        var b = Eco.Force(sim, tier.ResidenceBuildingId, at);
        b.Residence!.TierId = tier.Id;
        b.Residence.MaxResidents = tier.MaxResidentsPerResidence;
        b.Residence.Residents = tier.MaxResidentsPerResidence;
        return b;
    }

    private static GameSimulation AiOnly(string difficulty)
    {
        var config = MatchConfigs.AiOnly(1, seed: 3).Calm();
        config.Slots[0].AiDifficultyId = difficulty;
        return MatchFactory.Create(TestUtil.Content, config);
    }

    [Fact]
    public void Medium_keeps_its_economy_and_matches_the_defaults()
    {
        var medium = Level("medium");
        var expected = new AiDifficultyDefinition
        {
            Id = "medium", Name = "Medium", Description = medium.Description, Implemented = true,
            DecisionIntervalSeconds = 10, MaxParallelConstructions = 2, TargetTaxRatePercent = 100, ReserveCoins = 800,
            SecondSettlementMinResidents = 120, ReactionDelaySeconds = 8,
        };
        Assert.Equal(expected, medium);
        Assert.Equal(MediumAi.MaxPlannedTierOrder, medium.MaxTierOrder);
    }

    [Fact]
    public void Easy_hard_and_unbeatable_carry_their_values()
    {
        var easy = Level("easy");
        Assert.Equal((20.0, 1, 90, 1500, 200, 20.0), (easy.DecisionIntervalSeconds, easy.MaxParallelConstructions, easy.TargetTaxRatePercent,
            easy.ReserveCoins, easy.SecondSettlementMinResidents, easy.ReactionDelaySeconds));
        Assert.Equal(TestUtil.Content.GetTier("citizens").Order, easy.MaxTierOrder);
        Assert.Equal(2, easy.MaxProductionIslands);
        Assert.False(easy.BuildsSecondCity);
        Assert.Equal((0, 0, 0.75), (easy.UltimatumOpinion, easy.AttackForceSize, easy.GarrisonScale));

        var hard = Level("hard");
        Assert.Equal((6.0, 3, 110, 500, 80, 4.0), (hard.DecisionIntervalSeconds, hard.MaxParallelConstructions, hard.TargetTaxRatePercent,
            hard.ReserveCoins, hard.SecondSettlementMinResidents, hard.ReactionDelaySeconds));
        Assert.Equal((1, 35, 1.25, 180.0, 9, 480.0, 1), (hard.ExtraTradeShips, hard.UltimatumOpinion, hard.GarrisonScale,
            hard.AttackDelaySeconds, hard.AttackForceSize, hard.AttackCooldownSeconds, hard.Warships));
        Assert.True(hard is { DeclaresWarForLand: true, StandingArmy: true, AdaptiveTaxes: true, AdaptiveUnitMix: false });

        var unbeatable = Level("unbeatable");
        Assert.Equal((4.0, 4, 120, 300, 60, 1.0), (unbeatable.DecisionIntervalSeconds, unbeatable.MaxParallelConstructions,
            unbeatable.TargetTaxRatePercent, unbeatable.ReserveCoins, unbeatable.SecondSettlementMinResidents, unbeatable.ReactionDelaySeconds));
        Assert.Equal((1, 40, 1.5, 120.0, 12, 360.0, 2), (unbeatable.ExtraTradeShips, unbeatable.UltimatumOpinion, unbeatable.GarrisonScale,
            unbeatable.AttackDelaySeconds, unbeatable.AttackForceSize, unbeatable.AttackCooldownSeconds, unbeatable.Warships));
        Assert.True(unbeatable is { DeclaresWarForLand: true, StandingArmy: true, AdaptiveTaxes: true, AdaptiveUnitMix: true });
    }

    [Theory]
    [InlineData("\"maxTierOrder\": 2", "\"maxTierOrder\": 9", "maxTierOrder")]
    [InlineData("\"maxProductionIslands\": 2", "\"maxProductionIslands\": -1", "maxProductionIslands")]
    [InlineData("\"garrisonScale\": 0.75", "\"garrisonScale\": 0", "garrisonScale")]
    [InlineData("\"attackForceSize\": 0", "\"attackForceSize\": -1", "attackForceSize")]
    [InlineData("\"ultimatumOpinion\": 0", "\"ultimatumOpinion\": 101", "ultimatumOpinion")]
    [InlineData("\"warships\": 2", "\"warships\": -1", "warships")]
    public void Validation_rejects_out_of_range_difficulty_values(string from, string to, string error)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var key = ContentLoader.DataPrefix + "ai_difficulties.json";
        Assert.Contains(from, files[key]);
        files[key] = files[key].Replace(from, to);
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Easy_stays_at_citizens_and_locks_building_material()
    {
        var (sim, ai, home) = Fixture("easy");
        var citizen = House(sim, "citizens", Sites.Residence);
        citizen.Residence!.AutoUpgrade = true;
        ai.Memory["planCap"] = 4;

        var brain = new MediumAi(sim, ai, Level("easy"));
        Assert.Equal(2, brain.PlanCap());
        brain.ManageUpgrades(home);
        Assert.False(citizen.Residence.AutoUpgrade);
        Assert.True(home.BuildingMaterialLocked);

        // A pioneer house waiting to upgrade unlocks the material again.
        var pioneer = House(sim, "pioneers", Sites.InlandGrass);
        pioneer.Residence!.AutoUpgrade = true;
        new MediumAi(sim, ai, Level("easy")).ManageUpgrades(home);
        Assert.False(home.BuildingMaterialLocked);

        pioneer.Residence.AutoUpgrade = false;
        new MediumAi(sim, ai, Level("easy")).ManageUpgrades(home);
        Assert.True(home.BuildingMaterialLocked);

        // Lifting the cap releases the lock.
        new MediumAi(sim, ai, Level("medium")).ManageUpgrades(home);
        Assert.False(home.BuildingMaterialLocked);
        Assert.Equal(0, ai.CommandsRejected);
    }

    [Fact]
    public void Medium_plans_beyond_citizens_and_leaves_building_material_alone()
    {
        var (sim, ai, home) = Fixture("medium");
        House(sim, "citizens", Sites.Residence);
        var brain = new MediumAi(sim, ai, Level("medium"));
        Assert.Equal(3, brain.PlanCap());
        brain.ManageUpgrades(home);
        Assert.False(home.BuildingMaterialLocked);
    }

    [Fact]
    public void Easy_settles_at_most_two_production_islands()
    {
        var (sim, ai, home) = Fixture("easy");
        Assert.True(new MediumAi(sim, ai, Level("easy")).ProductionNeedsExpansion());

        // Production islands that cover none of the missing crops.
        void AddColony(int id)
        {
            sim.State.Settlements[id] = new SettlementState { Id = id, OwnerId = 1, IslandId = home.IslandId, Name = "Colony" };
            ai.ProductionSettlementIds.Add(id);
        }
        AddColony(1000);
        Assert.True(new MediumAi(sim, ai, Level("easy")).ProductionNeedsExpansion());
        AddColony(1001);
        Assert.False(new MediumAi(sim, ai, Level("easy")).ProductionNeedsExpansion());
        Assert.True(new MediumAi(sim, ai, Level("medium")).ProductionNeedsExpansion());
    }

    [Fact]
    public void Adaptive_taxes_follow_happiness_up_to_the_target()
    {
        var (sim, ai, home) = Fixture("hard");
        var house = House(sim, "settlers", Sites.Residence);
        sim.State.Players[1].Treasury = 50_000;
        var taxes = sim.State.Players[1].TaxRates;
        var interval = SimTime.SecondsToTicks(sim.Content.Balance.PopulationIntervalSeconds);
        void Decide(int happiness)
        {
            house.Residence!.Happiness = happiness;
            new MediumAi(sim, ai, Level("hard")).ManageTaxes(home);
            sim.State.Tick += interval;
        }

        Decide(60);
        Assert.Equal(90, taxes["settlers"]);
        Decide(80);
        Assert.Equal(90, taxes["settlers"]);
        Decide(90);
        Assert.Equal(100, taxes["settlers"]);
        Decide(90);
        Assert.Equal(110, taxes["settlers"]);
        Decide(90);
        Assert.Equal(110, taxes["settlers"]);
        Assert.Equal(0, ai.CommandsRejected);
    }

    [Fact]
    public void Warships_and_transports_stay_out_of_the_trade_fleet()
    {
        var (sim, ai, _) = Fixture("medium");
        var trader = Sites.Ship(sim, 1);
        var warship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip("small_warship"), 1, trader.X, trader.Y, 0);
        var transport = GameSimulation.CreateShip(sim.State, sim.Content.GetShip("troop_transport"), 1, trader.X, trader.Y, 0);
        ai.Memory["mainShip"] = warship.Id;

        var brain = new MediumAi(sim, ai, Level("medium"));
        Assert.True(brain.IsTradeShip(trader));
        Assert.False(brain.IsTradeShip(warship));
        Assert.False(brain.IsTradeShip(transport));
        Assert.Equal(1, brain.OwnShipCount());
        Assert.Same(trader, brain.MainShip());
    }

    [Theory]
    [InlineData("hard")]
    [InlineData("unbeatable")]
    public void Harder_levels_develop_without_rejected_commands(string difficulty)
    {
        var sim = AiOnly(difficulty);
        sim.RunTicks(SimConstants.TicksPerMinute * 10);
        var ai = sim.State.AiStates[1];
        Assert.Equal(difficulty, ai.EffectiveDifficultyId);
        Assert.Equal(AiPhases.Develop, ai.Phase);
        Assert.True(sim.State.Buildings.Values.Where(b => b.OwnerId == 1).Sum(b => b.Residence?.Residents ?? 0) >= 40);
        Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
    }

    [Fact]
    public void Easy_develops_slower_than_medium()
    {
        (int Buildings, int Residents) Develop(string difficulty)
        {
            var sim = AiOnly(difficulty);
            sim.RunTicks(SimConstants.TicksPerMinute * 12);
            var ai = sim.State.AiStates[1];
            Assert.Equal(AiPhases.Develop, ai.Phase);
            Assert.True(ai.CommandsRejected * 50 <= ai.CommandsIssued, $"{difficulty}: rejected {ai.CommandsRejected} of {ai.CommandsIssued}");
            var own = sim.State.Buildings.Values.Where(b => b.OwnerId == 1 && !b.IsRuin).ToList();
            var residents = own.Sum(b => b.Residence?.Residents ?? 0);
            output.WriteLine($"{difficulty}: {own.Count} buildings, {residents} residents");
            return (own.Count, residents);
        }

        var easy = Develop("easy");
        var medium = Develop("medium");
        Assert.True(easy.Buildings < medium.Buildings, $"easy {easy.Buildings}, medium {medium.Buildings} buildings");
        Assert.True(easy.Residents < medium.Residents, $"easy {easy.Residents}, medium {medium.Residents} residents");
    }
}

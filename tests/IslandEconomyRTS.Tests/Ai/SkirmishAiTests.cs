using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;
using IslandEconomyRTS.Tests.Military;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>Medium AI reaches the Economic Skirmish target (default 140 Settlers, DD-045 houses, DD-047 downgrades)
/// within 35 game minutes: cloth planning follows the real weaver/sheep-farm rate, so upgrades never outrun the cloth.</summary>
public class SkirmishAiTests
{
    private const int TargetMinutes = 35;

    [Fact]
    public void Cloth_per_weaver_follows_the_recipe_and_wool_supply()
    {
        // DD-048: weaver 1 cloth / 31 s from 2 wool; 2 sheep farms 1 wool / 31 s each → 1.94/min, planned at 90 %.
        Assert.Equal(60.0 / 31 * MediumAi.WeaverPlanningEfficiency, MediumAi.ClothPerWeaverFor(TestUtil.Content), 6);
    }

    [Fact]
    public void Medium_ai_wins_the_skirmish_scenario_within_35_minutes_without_downgrades()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "skirmish");
        var ai = sim.State.AiStates.Keys.Single();
        Assert.Equal(140, sim.State.Victory.Target);
        var downgrades = RunUntilEnded(sim);
        Assert.True(sim.State.Victory.IsEnded, "skirmish not decided within 35 min");
        Assert.Equal(ai, sim.State.Victory.WinnerPlayerId);
        Assert.Equal(0, downgrades);
    }

    [Theory]
    [InlineData(IslesMode.Fair, 3333)]
    [InlineData(IslesMode.Random, 222)]
    public void Medium_ais_reach_the_settler_target_on_generated_maps(IslesMode mode, int seed)
    {
        var config = MatchConfigs.AiOnly(2, "economic_skirmish").Calm();
        config.MapId = ProceduralMaps.IslesMapId(mode, 2, seed);
        var sim = MatchFactory.Create(TestUtil.Content, config);
        var downgrades = RunUntilEnded(sim);
        Assert.True(sim.State.Victory.IsEnded, "no AI reached the settler target within 35 min");
        Assert.Contains(sim.State.Victory.WinnerPlayerId, sim.State.AiStates.Keys);
        Assert.Equal(0, downgrades);
    }

    // ---------------------------------------------------------------- DD-134 victory behaviour

    private sealed class Goal
    {
        public required GameSimulation Sim { get; init; }
        public required AiState Ai { get; init; }
        public required AiDifficultyDefinition Diff { get; init; }
        public SettlementState Home => Sim.State.Settlements[Ai.HomeSettlementId];
        public PlayerState Player => Sim.State.Players[1];
        public MediumAi Brain() => new(Sim, Ai, Diff);
        public DiplomaticRelationState Rel(int other = 2) => DiplomacyRules.GetRelation(Sim, 1, other)!;
    }

    /// <summary>Player 1 is the AI under test on west_isle; the other players are passive humans.</summary>
    private static Goal Setup(string victory, string difficulty = "medium", int players = 2)
    {
        var slots = new List<PlayerSlotConfig> { new() { SlotIndex = 0, Kind = SlotKind.Ai, Name = "P1", AiDifficultyId = difficulty } };
        for (var i = 1; i < players; i++) slots.Add(new PlayerSlotConfig { SlotIndex = i, Kind = SlotKind.Human, Name = $"P{i + 1}" });
        var sim = GameSimulation.CreateNew(TestUtil.Content, new MatchConfig { Seed = 42, Slots = slots }.Calm());
        sim.State.Match.DevMode = true;
        var condition = sim.Content.FindVictoryCondition(victory)!;
        sim.State.Victory.ConditionId = condition.Id;
        sim.State.Victory.Target = condition.DefaultTarget;
        Sea.Ok(sim, 1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        var ai = sim.State.AiStates[1];
        ai.Paused = true;
        ai.HomeSettlementId = Sites.Settlement(sim).Id;
        ai.Phase = AiPhases.Develop;
        sim.DrainEvents();
        return new Goal { Sim = sim, Ai = ai, Diff = sim.Content.FindAiDifficulty(difficulty)! };
    }

    private static SettlementState Found(GameSimulation sim, int player, double x, double y, TilePos? origin = null, int rotation = 0)
    {
        var ship = Sea.Spawn(sim, player, x, y);
        ship.Cargo[0].Resource = "wood"; ship.Cargo[0].Amount = 30;
        ship.Cargo[1].Resource = "tools"; ship.Cargo[1].Amount = 10;
        var site = origin is { } o ? (o, rotation) : Sea.SugarSite(sim, player, ship);
        sim.State.Players[player].Treasury = Math.Max(sim.State.Players[player].Treasury, 5000);
        Sea.Ok(sim, player, new FoundSettlementCommand(ship.Id, site.Item1, site.Item2));
        sim.State.Ships.Remove(ship.Id);
        return Sites.Settlement(sim, player);
    }

    private static SettlementState FoundSouth(GameSimulation sim, int player) =>
        Found(sim, player, 45.5, 66.5, Sites.SouthTradingPost, Sites.SouthTradingPostRotation);

    private static SettlementState FoundSugar(GameSimulation sim, int player) =>
        Found(sim, player, Sea.SugarApproachX, Sea.SugarApproachY);

    private static BuildingState House(GameSimulation sim, string tierId, int residents, TilePos at)
    {
        var tier = sim.Content.GetTier(tierId);
        var b = Eco.Force(sim, tier.ResidenceBuildingId, at);
        b.Residence!.TierId = tier.Id;
        b.Residence.MaxResidents = Math.Max(residents, tier.MaxResidentsPerResidence);
        b.Residence.Residents = residents;
        return b;
    }

    /// <summary>A military match 45 minutes in, with a castle and an enemy home on the same island.</summary>
    private static Goal Military(string difficulty = "medium", int players = 2)
    {
        var g = Setup("military", difficulty, players);
        House(g.Sim, "settlers", 200, Sites.Residence);
        Eco.Force(g.Sim, MediumAi.CastleId, Sites.InlandGrass);
        g.Player.Treasury = 50_000;
        FoundSouth(g.Sim, 2);
        g.Sim.State.Tick = SimTime.SecondsToTicks(MediumAi.MilitaryWarAfterSeconds);
        g.Sim.DrainEvents();
        return g;
    }

    [Fact]
    public void A_medium_ai_in_a_military_match_declares_war_and_attacks()
    {
        var g = Military();
        var target = Sites.Settlement(g.Sim, 2);
        g.Sim.State.Tick -= 1;
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.Peace, g.Rel().Status);
        g.Rel().LastAiProposalTick = 0;

        g.Sim.State.Tick += 1;
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.War, g.Rel().Status);
        Assert.Equal(2, g.Ai.Memory[MediumAi.MilitaryWarKey]);

        Troops.Spawn(g.Sim, MediumAi.InfantryId, g.Brain().GarrisonTarget() + g.Diff.AttackForceSize, Troops.WestX, Troops.RowY);
        g.Sim.State.Tick += SimTime.SecondsToTicks(g.Diff.AttackDelaySeconds + g.Diff.ReactionDelaySeconds);
        g.Brain().ManageMilitary(g.Home);
        Assert.Equal(OffenseStage.Gather, MediumAi.OffenseStageOf(g.Ai));
        Assert.Equal(target.Id, g.Ai.Memory[MediumAi.OffTargetKey]);
        g.Brain().ManageMilitary(g.Home);
        Assert.Equal(OffenseStage.Siege, MediumAi.OffenseStageOf(g.Ai));
        Assert.Contains(g.Sim.PendingEvents, e => e.Type == SimEventType.AiInvasionLaunched && e.PlayerId == 2);
        Assert.Equal(0, g.Ai.CommandsRejected);
    }

    [Theory]
    [InlineData("easy", false)]
    [InlineData("medium", true)]
    [InlineData("hard", true)]
    [InlineData("unbeatable", true)]
    public void Every_level_but_easy_keeps_a_standing_army_in_a_military_match(string difficulty, bool army)
    {
        var g = Military(difficulty);
        g.Sim.State.Tick = 0;
        g.Home.Inventory[MediumAi.SwordsId] = 20;
        g.Brain().ManageMilitary(g.Home);
        Assert.Equal(army, g.Sim.State.Buildings.Values.Any(b => b.Training is { Count: > 0 }));

        g.Sim.State.Tick = SimTime.SecondsToTicks(MediumAi.MilitaryWarAfterSeconds);
        g.Brain().StepDiplomacy();
        Assert.Equal(army, g.Rel().Status == DiplomaticStatus.War);
    }

    [Fact]
    public void The_weakest_opponent_is_attacked_and_never_a_teammate()
    {
        var g = Military(players: 3);
        FoundSugar(g.Sim, 3);
        var post = g.Sim.State.Buildings[Sites.Settlement(g.Sim, 2).TradingPostBuildingId];
        Troops.Spawn(g.Sim, MediumAi.InfantryId, 2, post.Origin.X + 0.5, post.Origin.Y + 0.5, owner: 2);
        Assert.Equal(3, g.Brain().WeakestOpponent());

        g.Player.Team = 1;
        g.Sim.State.Players[3].Team = 1;
        Assert.Equal(2, g.Brain().WeakestOpponent());
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.War, g.Rel(2).Status);
        Assert.NotEqual(DiplomaticStatus.War, g.Rel(3).Status);
        Assert.Equal(0, g.Ai.CommandsRejected);
    }

    [Fact]
    public void Military_peace_is_only_offered_when_clearly_losing()
    {
        var g = Military();
        Sea.Ok(g.Sim, 2, new DeclareWarCommand(1));
        g.Brain().StepDiplomacy();
        Assert.Null(g.Rel().PendingOffer);

        var post = g.Sim.State.Buildings[Sites.Settlement(g.Sim, 2).TradingPostBuildingId];
        Troops.Spawn(g.Sim, MediumAi.InfantryId, 20, post.Origin.X + 0.5, post.Origin.Y + 0.5, owner: 2);
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticOfferKind.TreatyProposal, g.Rel().PendingOffer?.Kind);
        Assert.Equal(DiplomaticStatus.Peace, g.Rel().PendingOffer!.ProposedStatus);
    }

    [Fact]
    public void A_peace_holds_off_the_next_military_war()
    {
        var g = Military();
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.War, g.Rel().Status);
        DiplomacyRules.SetStatus(g.Sim, 1, 2, DiplomaticStatus.Peace, 2);
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.Peace, g.Rel().Status);
        g.Sim.State.Tick = g.Ai.Memory[MediumAi.MilitaryWarNextKey];
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.War, g.Rel().Status);
    }

    [Theory]
    [InlineData("aristocrats", false, 4)]
    [InlineData("aristocrats", true, 2)]
    [InlineData("economic_skirmish", false, 2)]
    [InlineData("continuous", false, 2)]
    [InlineData("population", false, 2)]
    public void Only_the_aristocrats_goal_lifts_the_easy_tier_cap(string victory, bool continued, int limit)
    {
        var g = Setup(victory, "easy");
        g.Sim.State.Victory.Continued = continued;
        House(g.Sim, "citizens", 15, Sites.Residence);
        var brain = g.Brain();
        Assert.Equal(limit, brain.TierLimit);
        Assert.Equal(Math.Min(limit, 3), brain.PlanCap());
        brain.ManageUpgrades(g.Home);
        Assert.Equal(limit < 4, g.Home.BuildingMaterialLocked);
    }

    [Fact]
    public void Wealth_raises_the_reserve_gradually_from_60_percent()
    {
        var g = Setup("wealth");
        g.Sim.State.Victory.Target = 100_000;
        House(g.Sim, "settlers", 200, Sites.Residence);
        int At(int treasury)
        {
            g.Player.Treasury = treasury;
            return g.Brain().Reserve;
        }
        Assert.Equal(g.Diff.ReserveCoins, At(59_999));
        Assert.Equal(g.Diff.ReserveCoins, At(60_000));
        Assert.True(g.Brain().SavingForWealth);
        var mid = At(80_000);
        Assert.InRange(mid, 50_000, 51_000);
        Assert.True(At(90_000) > mid);

        g.Sim.State.Victory.Continued = true;
        Assert.Equal(g.Diff.ReserveCoins, At(90_000));
        g.Sim.State.Victory.Continued = false;

        // A negative balance ends the saving.
        foreach (var b in g.Sim.State.Buildings.Values)
            if (b.Residence is { } r) r.Residents = 0;
        Assert.Equal(g.Diff.ReserveCoins, At(90_000));
        Assert.False(g.Brain().SavingForWealth);
    }

    [Fact]
    public void A_saving_ai_builds_only_essentials_and_holds_upgrades()
    {
        var g = Setup("wealth");
        g.Sim.State.Victory.Target = 100_000;
        Eco.Force(g.Sim, AiContentIds.Forester, Sites.ForestSite);
        Eco.Force(g.Sim, AiContentIds.Fisherman, Sites.CoastalSite);
        Eco.Force(g.Sim, AiContentIds.Marketplace, Sites.InlandGrass);
        var houses = new[] { new TilePos(50, 41), new TilePos(52, 41), new TilePos(54, 41) }
            .Select(at => House(g.Sim, "pioneers", 2, at)).ToList();
        foreach (var res in new[] { "wood", "bricks", "tools", "cloth" }) g.Home.Inventory[res] = 50;
        g.Player.Treasury = 80_000;
        g.Player.Finance.LastWindow.TradeIncome = 10_000;

        g.Sim.State.Victory.ConditionId = "continuous";
        var usual = g.Brain().NextHomeBuildingId(g.Home);
        Assert.NotNull(usual);

        g.Sim.State.Victory.ConditionId = "wealth";
        Assert.True(g.Brain().SavingForWealth);
        Assert.Null(g.Brain().NextHomeBuildingId(g.Home));

        houses[0].Residence!.AutoUpgrade = true;
        g.Brain().ManageUpgrades(g.Home);
        Assert.False(houses[0].Residence!.AutoUpgrade);
    }

    [Fact]
    public void After_keep_playing_the_ai_ignores_the_military_goal()
    {
        var g = Military();
        g.Sim.State.Victory.Continued = true;
        g.Home.Inventory[MediumAi.SwordsId] = 20;
        g.Brain().ManageMilitary(g.Home);
        Assert.DoesNotContain(g.Sim.State.Buildings.Values, b => b.Training is { Count: > 0 });
        g.Brain().StepDiplomacy();
        Assert.Equal(DiplomaticStatus.Peace, g.Rel().Status);
    }

    private static int RunUntilEnded(GameSimulation sim)
    {
        var downgrades = 0;
        for (var m = 0; m < TargetMinutes && !sim.State.Victory.IsEnded; m++)
        {
            sim.RunTicks(SimConstants.TicksPerMinute);
            downgrades += sim.DrainEvents().Count(e => e.Type == SimEventType.ResidenceDowngraded);
        }
        return downgrades;
    }
}

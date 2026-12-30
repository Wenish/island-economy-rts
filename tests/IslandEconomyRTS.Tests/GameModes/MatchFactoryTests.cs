using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.GameModes;

public class MatchFactoryTests
{
    [Fact]
    public void Presets_are_valid_and_create_matches()
    {
        foreach (var config in new[] { MatchConfigs.QuickPlay(), MatchConfigs.Singleplayer(), MatchConfigs.EconomicSkirmish(target: 50), MatchConfigs.AiOnly(2) })
        {
            Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
            var sim = MatchFactory.Create(TestUtil.Content, config);
            Assert.Equal(config.Slots.Count(s => s.Kind is SlotKind.Human or SlotKind.Ai), sim.State.Players.Count);
        }
        var skirmish = MatchFactory.Create(TestUtil.Content, MatchConfigs.EconomicSkirmish(target: 50));
        Assert.Equal("economic_skirmish", skirmish.State.Victory.ConditionId);
        Assert.Equal(50, skirmish.State.Victory.Target);
        Assert.Equal(TestUtil.Content.FindVictoryCondition("economic_skirmish")!.DefaultTarget, MatchFactory.Create(TestUtil.Content, MatchConfigs.EconomicSkirmish()).State.Victory.Target);
    }

    [Fact]
    public void Invalid_configs_report_every_problem()
    {
        var config = MatchConfigs.Singleplayer(aiCount: 3);
        config.MapId = "archipelago_01";
        config.InitialSpeed = 3;
        config.VictoryConditionId = "nope";
        config.Slots[1].AiDifficultyId = "godlike";
        config.Slots[1].StartPositionIndex = 0;
        config.Slots[2].StartPositionIndex = 0;
        var errors = MatchFactory.Validate(TestUtil.Content, config);
        Assert.Contains(errors, e => e.Contains("supports 3 players"));
        Assert.Contains(errors, e => e.Contains("Speed 3"));
        Assert.Contains(errors, e => e.Contains("victory condition"));
        Assert.Contains(errors, e => e.Contains("godlike"));
        Assert.Contains(errors, e => e.Contains("same start position"));
        Assert.Throws<ArgumentException>(() => MatchFactory.Create(TestUtil.Content, config));

        var empty = new MatchConfig { Slots = [new PlayerSlotConfig { Kind = SlotKind.Open }, new PlayerSlotConfig { SlotIndex = 1, Kind = SlotKind.Closed }] };
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, empty), e => e.Contains("At least one"));
        var mp = MatchConfigs.QuickPlay();
        mp.IsMultiplayer = true;
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, mp), e => e.Contains("host"));
    }

    [Fact]
    public void Victory_targets_must_be_inside_their_range()
    {
        foreach (var v in TestUtil.Content.VictoryConditions.Where(v => v.HasTargetRange))
        {
            var config = MatchConfigs.Singleplayer(victoryConditionId: v.Id);
            config.StartingTreasuryOverride = 0;
            Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
            foreach (var ok in new[] { v.MinTarget, v.MaxTarget })
            {
                config.VictoryTargetOverride = ok;
                Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
            }
            foreach (var bad in new[] { v.MinTarget - 1, v.MaxTarget + 1 })
            {
                config.VictoryTargetOverride = bad;
                Assert.Contains(MatchFactory.Validate(TestUtil.Content, config), e => e.Contains("Victory target must be between"));
            }
        }
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, MatchConfigs.EconomicSkirmish(target: 1)));
    }

    [Fact]
    public void Wealth_target_must_exceed_the_starting_treasury()
    {
        var config = MatchConfigs.Singleplayer(victoryConditionId: "wealth", victoryTarget: 20000);
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
        config.StartingConditionsId = "rich";
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, config), e => e.Contains("starting treasury"));
        config.StartingTreasuryOverride = 19999;
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
        config.StartingTreasuryOverride = 30000;
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, config), e => e.Contains("starting treasury"));
    }

    [Fact]
    public void Military_victory_needs_war_and_two_sides()
    {
        var config = MatchConfigs.Singleplayer(aiCount: 2, victoryConditionId: "military");
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
        config.PeacefulMode = true;
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, config), e => e.Contains("peaceful"));
        config.PeacefulMode = false;
        foreach (var slot in config.Slots) slot.Team = 1;
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, config), e => e.Contains("two opposing sides"));
        config.Slots[0].Team = 0;
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
        var solo = MatchConfigs.Singleplayer(aiCount: 0, victoryConditionId: "military");
        Assert.Contains(MatchFactory.Validate(TestUtil.Content, solo), e => e.Contains("two opposing sides"));
    }

    [Fact]
    public void Ai_difficulty_choices_are_all_playable_and_described()
    {
        var choices = MatchFactory.AiDifficulties(TestUtil.Content);
        Assert.Equal(["easy", "medium", "hard", "unbeatable"], choices.Select(c => c.Id));
        Assert.All(choices, c =>
        {
            Assert.True(c.Implemented);
            Assert.Null(c.Note);
            Assert.Equal(TestUtil.Content.FindAiDifficulty(c.Id)!.Description, c.Description);
            Assert.NotEmpty(c.Description);
            Assert.Equal(c.Id, MatchFactory.EffectiveAiDifficulty(TestUtil.Content, c.Id).Id);
        });
        Assert.Equal("medium", MatchFactory.EffectiveAiDifficulty(TestUtil.Content, null).Id);
    }

    [Fact]
    public void Open_and_closed_slots_do_not_become_players()
    {
        var config = MatchConfigs.QuickPlay();
        config.Slots.Insert(1, new PlayerSlotConfig { SlotIndex = 5, Kind = SlotKind.Open });
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 6, Kind = SlotKind.Closed });
        var sim = MatchFactory.Create(TestUtil.Content, config);
        Assert.Equal([1, 2], sim.State.Players.Keys);
        Assert.Equal("#C04030", sim.State.Players[2].Color);
        Assert.Equal(1, sim.State.Players[2].Team);
    }

    /// <summary>DD-019: up to 10 players get 10 distinct colours by slot order.</summary>
    [Fact]
    public void Ten_players_get_distinct_colours()
    {
        Assert.Equal(10, MatchConfigs.PlayerColors.Length);
        Assert.Equal(10, MatchConfigs.PlayerColors.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(MatchConfigs.PlayerColors, c => Assert.Matches("^#[0-9A-F]{6}$", c));
        Assert.Equal(10, MatchConfigs.AiOnly(10).Slots.Select(s => s.Color).Distinct().Count());
        Assert.Equal(10, MatchConfigs.Singleplayer(aiCount: 9).Slots.Select(s => s.Color).Distinct().Count());
    }

    /// <summary>DD-019 solo: one human and no AI on a generated solo map (60 islands) creates and runs.</summary>
    [Fact]
    public void Solo_match_without_ai_runs_on_a_generated_solo_map()
    {
        var config = MatchConfigs.Singleplayer(aiCount: 0);
        config.MapId = ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 1, 9));
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
        var sim = MatchFactory.Create(TestUtil.Content, config);
        Assert.Single(sim.State.Players);
        Assert.Empty(sim.State.AiStates);
        Assert.Single(sim.Map.Definition.StartPositions);
        Assert.Contains(sim.State.Ships.Values, s => s.OwnerId == sim.State.Players.Keys.Single());
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(SimConstants.TicksPerMinute, sim.State.Tick);
    }

    /// <summary>DD-019: ten Medium AIs on a generated 10-player map create a match with ten distinct starts and run.</summary>
    [Fact]
    public void Ten_ai_match_creates_and_runs_on_a_generated_ten_player_map()
    {
        var config = MatchConfigs.AiOnly(10);
        config.MapId = ProceduralMaps.IslesMapId(new IslesMapSpec(IslesMode.Random, 10, 3));
        Assert.Empty(MatchFactory.Validate(TestUtil.Content, config));
        var sim = MatchFactory.Create(TestUtil.Content, config);
        Assert.Equal(10, sim.State.Players.Count);
        Assert.Equal(10, sim.State.AiStates.Count);
        Assert.Equal(10, sim.State.Players.Values.Select(p => p.StartPositionIndex).Distinct().Count());
        Assert.Equal(10, sim.State.Players.Values.Select(p => p.Color).Distinct().Count());
        sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.All(sim.State.AiStates.Values, ai => Assert.True(ai.Decisions > 0, $"AI {ai.PlayerId} never decided"));
    }
}

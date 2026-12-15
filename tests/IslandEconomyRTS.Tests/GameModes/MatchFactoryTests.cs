using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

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
    public void Ai_difficulty_choices_mark_unimplemented_ones()
    {
        var choices = MatchFactory.AiDifficulties(TestUtil.Content);
        Assert.Equal(["easy", "medium", "hard", "unbeatable"], choices.Select(c => c.Id));
        var medium = choices.Single(c => c.Id == "medium");
        Assert.True(medium.Implemented);
        Assert.Null(medium.Note);
        Assert.All(choices.Where(c => c.Id != "medium"), c => { Assert.False(c.Implemented); Assert.Contains("Medium", c.Note); });
        Assert.Equal("medium", MatchFactory.EffectiveAiDifficulty(TestUtil.Content, "unbeatable").Id);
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
}

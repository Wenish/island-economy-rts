using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.GameModes;

public class VictoryTests
{
    private static GameSimulation Match(string condition, int? target)
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.VictoryConditionId = condition;
        config.VictoryTargetOverride = target;
        var sim = MatchFactory.Create(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        return sim;
    }

    /// <summary>Test setup: a completed residence of the given definition with residents.</summary>
    private static BuildingState Residence(GameSimulation sim, string defId, TilePos origin, int residents)
    {
        var def = sim.Content.GetBuilding(defId);
        var b = ConstructionRules.CreateBuilding(sim, def, 1, Sites.Settlement(sim).Id, origin, 0);
        if (b.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, b, def, emit: false);
        b.Residence!.Residents = residents;
        return b;
    }

    [Fact]
    public void Continuous_game_tracks_settler_progress_but_never_ends()
    {
        var sim = Match("continuous", null);
        Residence(sim, "settler_residence", new TilePos(50, 41), 15);
        Residence(sim, "pioneer_residence", new TilePos(50, 44), 8);
        sim.RunTicks(VictorySystem.IntervalTicks * 3);
        Assert.False(sim.State.Victory.IsEnded);
        Assert.Equal(15, sim.State.Victory.Progress[1]);
        Assert.Equal(0, sim.State.Victory.Progress[2]);
        Assert.Equal(0, sim.State.Victory.DurationSeconds);
    }

    [Fact]
    public void Economic_skirmish_ends_with_winner_defeats_others_and_freezes_the_match()
    {
        var sim = Match("economic_skirmish", 20);
        Assert.Equal(20, sim.State.Victory.Target);
        Residence(sim, "settler_residence", new TilePos(50, 41), 12);
        Residence(sim, "pioneer_residence", new TilePos(50, 44), 8); // pioneers do not count
        sim.RunTicks(VictorySystem.IntervalTicks * 2);
        Assert.False(sim.State.Victory.IsEnded);
        Assert.Equal(12, sim.State.Victory.Progress[1]);

        Residence(sim, "settler_residence", new TilePos(50, 47), 8);
        sim.DrainEvents();
        sim.RunTicks(VictorySystem.IntervalTicks);
        var v = sim.State.Victory;
        Assert.True(v.IsEnded);
        Assert.Equal(1, v.WinnerPlayerId);
        Assert.Equal(sim.State.Tick, v.EndedTick);
        Assert.True(v.DurationSeconds > 0);
        Assert.Contains("20", v.EndReason);
        Assert.False(sim.State.Players[1].IsDefeated);
        Assert.True(sim.State.Players[2].IsDefeated);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.MatchEnded && e.EntityId == 1);

        var tick = sim.State.Tick;
        Assert.False(sim.Tick());
        Assert.Equal(tick, sim.State.Tick);
        Assert.Equal(CommandRejectReason.MatchEnded, sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(55, 40)])).Reason);
        Assert.Equal(CommandRejectReason.PlayerDefeated, sim.ExecuteNow(2, new StopShipCommand([Sites.Ship(sim, 2).Id])).Reason);
        Assert.True(sim.ExecuteNow(1, new SetGameSpeedCommand(0)).Success);
    }

    [Fact]
    public void Simultaneous_targets_pick_highest_progress()
    {
        var sim = Match("economic_skirmish", 8);
        // Player 2 gets a settlement too (test setup) with more settlers.
        var ship2 = Sites.Ship(sim, 2);
        var (site, rotation) = FindSite(sim, 2, ship2);
        Assert.True(sim.ExecuteNow(2, new FoundSettlementCommand(ship2.Id, site, rotation)).Success);
        var s2 = sim.State.Settlements.Values.Single(s => s.OwnerId == 2);
        Residence(sim, "settler_residence", new TilePos(50, 41), 8);
        var def = sim.Content.GetBuilding("settler_residence");
        var b2 = ConstructionRules.CreateBuilding(sim, def, 2, s2.Id, sim.Map.GetIsland(s2.IslandId)!.Anchor, 0);
        b2.Residence!.Residents = 12;
        VictorySystem.Evaluate(sim);
        Assert.True(sim.State.Victory.IsEnded);
        Assert.Equal(2, sim.State.Victory.WinnerPlayerId);
        Assert.True(sim.State.Players[1].IsDefeated);
    }

    /// <summary>Economic skirmish with target 20 that player 1 has just won.</summary>
    private static GameSimulation WonMatch()
    {
        var sim = Match("economic_skirmish", 20);
        Residence(sim, "settler_residence", new TilePos(50, 41), 12);
        Residence(sim, "settler_residence", new TilePos(50, 47), 8);
        sim.RunTicks(VictorySystem.IntervalTicks);
        Assert.True(sim.State.Victory.IsEnded);
        return sim;
    }

    [Fact]
    public void Continue_match_resumes_ticks_keeps_the_result_and_revives_players_that_still_own_something()
    {
        var sim = WonMatch();
        var endedTick = sim.State.Victory.EndedTick;
        Assert.True(sim.State.Players[2].IsDefeated);
        sim.DrainEvents();

        Assert.True(sim.ExecuteNow(1, new ContinueMatchCommand()).Success);
        var v = sim.State.Victory;
        Assert.False(v.IsEnded);
        Assert.True(v.Continued);
        Assert.True(v.HasResult);
        Assert.Equal(1, v.WinnerPlayerId);
        Assert.Equal(endedTick, v.EndedTick);
        Assert.True(v.DurationSeconds > 0);
        Assert.False(sim.State.Players[2].IsDefeated); // still owns its ship
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.MatchContinued && e.PlayerId == 1);

        var tick = sim.State.Tick;
        Assert.True(sim.Tick());
        Assert.Equal(tick + 1, sim.State.Tick);
        Assert.True(sim.ExecuteNow(1, new PlaceRoadCommand([new TilePos(55, 40)])).Success);
        // More settlers do not end the match a second time.
        Residence(sim, "settler_residence", new TilePos(50, 44), 8);
        sim.RunTicks(VictorySystem.IntervalTicks * 2);
        Assert.False(sim.State.Victory.IsEnded);
        Assert.Equal(28, sim.State.Victory.Progress[1]);
        Assert.Equal(endedTick, sim.State.Victory.EndedTick);
    }

    [Fact]
    public void Continue_match_is_rejected_while_running_for_ai_and_for_multiplayer_guests()
    {
        var running = Match("economic_skirmish", 20);
        Assert.Equal(CommandRejectReason.InvalidState, running.ExecuteNow(1, new ContinueMatchCommand()).Reason);

        var sim = WonMatch();
        Assert.Equal(CommandRejectReason.NotAuthorized, sim.Validate(2, new ContinueMatchCommand()).Reason); // AI
        sim.State.Match.IsMultiplayer = true;
        sim.State.Match.HostPlayerId = 1;
        sim.State.Players[2].Kind = PlayerKind.Human;
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        Assert.Equal(CommandRejectReason.NotAuthorized, sim.ExecuteNow(2, new ContinueMatchCommand()).Reason);
        Assert.True(sim.State.Victory.IsEnded);
        Assert.False(sim.State.Victory.Continued);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
        Assert.True(sim.ExecuteNow(1, new ContinueMatchCommand()).Success);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new ContinueMatchCommand()).Reason);
    }

    [Fact]
    public void Continued_match_survives_save_and_load_and_continues_identically()
    {
        var direct = WonMatch();
        Assert.True(direct.ExecuteNow(1, new ContinueMatchCommand()).Success);
        direct.RunTicks(5);
        var loaded = GameSimulation.FromState(TestUtil.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(direct.State)));
        Assert.True(loaded.State.Victory.Continued);
        Assert.False(loaded.State.Victory.IsEnded);
        direct.RunTicks(VictorySystem.IntervalTicks * 2);
        loaded.RunTicks(VictorySystem.IntervalTicks * 2);
        Assert.False(loaded.State.Victory.IsEnded);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Continue_match_round_trips_as_a_command()
    {
        IGameCommand cmd = new ContinueMatchCommand();
        Assert.Equal(cmd, CommandSerializer.Deserialize(CommandSerializer.SerializeToUtf8(cmd)));
    }

    private static (TilePos Origin, int Rotation) FindSite(GameSimulation sim, int player, ShipState ship)
    {
        var preview = new IslandEconomyRTS.Simulation.World.PlacementPreview();
        for (var y = (int)ship.Y - 12; y <= (int)ship.Y + 12; y++)
        for (var x = (int)ship.X - 12; x <= (int)ship.X + 12; x++)
            if (IslandEconomyRTS.Simulation.World.PlacementCheck.FoundingRotation(sim, player, ship.Id, new TilePos(x, y), preview) is var r and >= 0)
                return (new TilePos(x, y), r);
        throw new InvalidOperationException("no site");
    }
}

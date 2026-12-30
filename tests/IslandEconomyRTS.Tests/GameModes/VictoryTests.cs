using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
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

    /// <summary>Three players with paused AIs; player 1 has founded a settlement.</summary>
    private static GameSimulation ThreePlayers(string condition, int? target, params int[] teams)
    {
        var config = MatchConfigs.Singleplayer("Tester", 2, victoryConditionId: condition, victoryTarget: target, seed: 42).Calm();
        for (var i = 0; i < teams.Length; i++) config.Slots[i].Team = teams[i];
        var sim = MatchFactory.Create(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        return sim;
    }

    private static SettlementState Found(GameSimulation sim, int player)
    {
        var ship = Sites.Ship(sim, player);
        var (site, rotation) = FindSite(sim, player, ship);
        Assert.True(sim.ExecuteNow(player, new FoundSettlementCommand(ship.Id, site, rotation)).Success);
        return sim.State.Settlements.Values.Single(s => s.OwnerId == player);
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    [Fact]
    public void Victory_conditions_have_their_defaults_and_ranges()
    {
        var c = TestUtil.Content;
        Assert.Equal(["continuous", "economic_skirmish", "population", "aristocrats", "wealth", "score", "military"],
            c.VictoryConditions.Select(v => v.Id));
        Assert.False(c.FindVictoryCondition("continuous")!.HasTarget);
        Assert.False(c.FindVictoryCondition("military")!.HasTarget);
        Assert.False(c.FindVictoryCondition("economic_skirmish")!.HasTargetRange);
        foreach (var (id, type, target, min, max) in new[]
                 {
                     ("population", VictoryType.Population, 1000, 100, 20000),
                     ("aristocrats", VictoryType.SettlerResidents, 500, 40, 5000),
                     ("wealth", VictoryType.Wealth, 100000, 20000, 1000000),
                     ("score", VictoryType.Score, 20000, 1000, 200000),
                 })
        {
            var v = c.FindVictoryCondition(id)!;
            Assert.True(v.HasTarget);
            Assert.Equal((type, target, min, max), (v.Type, v.DefaultTarget, v.MinTarget, v.MaxTarget));
            Assert.True(v.TargetStep > 0);
            Assert.NotEmpty(v.Unit);
        }
        Assert.Equal("aristocrats", c.FindVictoryCondition("aristocrats")!.TierId);
    }

    [Fact]
    public void Population_counts_every_tier()
    {
        var sim = Match("population", 100);
        Residence(sim, "pioneer_residence", new TilePos(50, 41), 60);
        var settlers = Residence(sim, "settler_residence", new TilePos(50, 44), 39);
        VictorySystem.Evaluate(sim);
        Assert.Equal(99, sim.State.Victory.Progress[1]);
        Assert.False(sim.State.Victory.IsEnded);

        settlers.Residence!.Residents = 40;
        VictorySystem.Evaluate(sim);
        Assert.Equal(1, sim.State.Victory.WinnerPlayerId);
        Assert.Contains("100 residents", sim.State.Victory.EndReason);
    }

    [Fact]
    public void Aristocrats_count_only_aristocrats()
    {
        var sim = Match("aristocrats", 40);
        Residence(sim, "settler_residence", new TilePos(50, 41), 50);
        var aristocrats = Residence(sim, "aristocrat_residence", new TilePos(50, 44), 30);
        VictorySystem.Evaluate(sim);
        Assert.Equal(30, sim.State.Victory.Progress[1]);
        Assert.False(sim.State.Victory.IsEnded);

        aristocrats.Residence!.Residents = 40;
        VictorySystem.Evaluate(sim);
        Assert.Equal(1, sim.State.Victory.WinnerPlayerId);
        Assert.Contains("40 Aristocrats", sim.State.Victory.EndReason);
    }

    [Fact]
    public void Wealth_counts_the_treasury()
    {
        var sim = Match("wealth", 20000);
        sim.State.Players[2].Treasury = 19999;
        VictorySystem.Evaluate(sim);
        Assert.Equal(19999, sim.State.Victory.Progress[2]);
        Assert.Equal(sim.State.Players[1].Treasury, sim.State.Victory.Progress[1]);
        Assert.False(sim.State.Victory.IsEnded);

        sim.State.Players[2].Treasury = 20000;
        VictorySystem.Evaluate(sim);
        Assert.Equal(2, sim.State.Victory.WinnerPlayerId);
        Assert.Contains("20000 coins", sim.State.Victory.EndReason);
    }

    [Fact]
    public void Score_uses_the_ranking_score_and_clamps_to_int()
    {
        var sim = Match("score", 1000);
        VictorySystem.Evaluate(sim);
        Assert.Equal(ScoreRules.ComputeAll(sim)[1].Total, sim.State.Victory.Progress[1]);
        Assert.False(sim.State.Victory.IsEnded);

        sim.State.Players[1].GoodsProduced = 1000;
        sim.State.Players[2].GoodsProduced = long.MaxValue / 2;
        VictorySystem.Evaluate(sim);
        Assert.Equal(int.MaxValue, sim.State.Victory.Progress[2]);
        Assert.Equal(2, sim.State.Victory.WinnerPlayerId);
        Assert.Contains("points", sim.State.Victory.EndReason);
    }

    [Fact]
    public void Equal_progress_goes_to_the_lowest_player_id()
    {
        var sim = Match("wealth", 20000);
        sim.State.Players[1].Treasury = 25000;
        sim.State.Players[2].Treasury = 25000;
        VictorySystem.Evaluate(sim);
        Assert.Equal(1, sim.State.Victory.WinnerPlayerId);
        Assert.True(sim.State.Players[2].IsDefeated);
    }

    [Fact]
    public void Military_does_not_defeat_players_before_their_first_founding()
    {
        var sim = Match("military", null);
        sim.RunTicks(VictorySystem.IntervalTicks * 3);
        Assert.True(sim.State.Players[1].HadSettlement);
        Assert.False(sim.State.Players[2].HadSettlement);
        Assert.False(sim.State.Players[2].IsDefeated);
        Assert.False(sim.State.Victory.IsEnded);
    }

    [Fact]
    public void Military_defeats_a_player_without_settlements_and_removes_their_forces()
    {
        var sim = ThreePlayers("military", null);
        var s2 = Found(sim, 2);
        VictorySystem.Evaluate(sim);
        Assert.True(sim.State.Players[2].HadSettlement);

        var ship = Sites.Ship(sim, 2);
        var infantry = sim.Content.GetUnit("infantry");
        var onLand = GameSimulation.CreateUnit(sim.State, infantry, 2, ship.X, ship.Y, 0);
        var aboard = GameSimulation.CreateUnit(sim.State, infantry, 2, ship.X, ship.Y, 0);
        EmbarkRules.Board(sim, ship, aboard);
        var hunter = GameSimulation.CreateUnit(sim.State, infantry, 1, ship.X, ship.Y, 0);
        hunter.AttackTargetUnitId = onLand.Id;
        var gunner = GameSimulation.CreateUnit(sim.State, infantry, 1, ship.X, ship.Y, 0);
        gunner.AttackTargetShipId = ship.Id;
        var ownShip = Sites.Ship(sim, 1);
        ownShip.AttackTargetShipId = ship.Id;
        var route = new TradeRouteState { Id = 9000, OwnerId = 2, ShipIds = [ship.Id] };
        sim.State.TradeRoutes[route.Id] = route;

        SettlementTransfer.Transfer(sim, s2, 1);
        sim.DrainEvents();
        VictorySystem.Evaluate(sim);

        Assert.True(sim.State.Players[2].IsDefeated);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.PlayerDefeated && e.PlayerId == 2);
        Assert.DoesNotContain(sim.State.Ships.Values, s => s.OwnerId == 2);
        Assert.DoesNotContain(sim.State.Units.Values, u => u.OwnerId == 2);
        Assert.Equal(0, hunter.AttackTargetUnitId);
        Assert.Equal(0, gunner.AttackTargetShipId);
        Assert.Equal(0, ownShip.AttackTargetShipId);
        Assert.Empty(route.ShipIds);
        Assert.Equal(1, sim.State.Victory.Progress[1]);
        Assert.False(sim.State.Victory.IsEnded);

        // Lost before any check saw it: still once owned.
        SettlementTransfer.Transfer(sim, Found(sim, 3), 1);
        VictorySystem.Evaluate(sim);
        Assert.True(sim.State.Victory.IsEnded);
        Assert.Equal(1, sim.State.Victory.WinnerPlayerId);
        Assert.Contains("defeated all opponents", sim.State.Victory.EndReason);
    }

    [Fact]
    public void Other_modes_keep_players_alive_with_only_a_ship()
    {
        var sim = Match("wealth", 20000);
        var s2 = Found(sim, 2);
        VictorySystem.Evaluate(sim);
        SettlementTransfer.Transfer(sim, s2, 1);
        VictorySystem.Evaluate(sim);
        Assert.False(sim.State.Players[2].HadSettlement);
        Assert.False(sim.State.Players[2].IsDefeated);
        Assert.Contains(sim.State.Ships.Values, s => s.OwnerId == 2);
    }

    [Fact]
    public void The_winners_team_wins_too()
    {
        var sim = ThreePlayers("wealth", 20000, 1, 1, 2);
        sim.State.Players[1].Treasury = 12000;
        sim.State.Players[2].Treasury = 12000;
        VictorySystem.Evaluate(sim);
        Assert.False(sim.State.Victory.IsEnded); // targets stay per player

        sim.State.Players[2].Treasury = 20000;
        VictorySystem.Evaluate(sim);
        var v = sim.State.Victory;
        Assert.Equal(2, v.WinnerPlayerId);
        Assert.Equal(1, v.WinnerTeam);
        Assert.True(v.IsWinner(sim.State.Players[1]));
        Assert.True(v.IsWinner(sim.State.Players[2]));
        Assert.False(v.IsWinner(sim.State.Players[3]));
        Assert.False(sim.State.Players[1].IsDefeated);
        Assert.True(sim.State.Players[3].IsDefeated);

        var loaded = Reload(sim);
        Assert.Equal(1, loaded.State.Victory.WinnerTeam);
        Assert.True(loaded.State.Victory.IsWinner(loaded.State.Players[1]));

        Assert.True(loaded.ExecuteNow(1, new ContinueMatchCommand()).Success);
        loaded.RunTicks(VictorySystem.IntervalTicks * 2);
        Assert.False(loaded.State.Victory.IsEnded);
        Assert.False(loaded.State.Players[3].IsDefeated);
        Assert.True(loaded.State.Victory.IsWinner(loaded.State.Players[1]));
        Assert.False(loaded.State.Victory.IsWinner(loaded.State.Players[3]));
    }

    [Fact]
    public void The_last_team_standing_wins()
    {
        var sim = ThreePlayers("military", null, 1, 1, 0);
        var s3 = Found(sim, 3);
        VictorySystem.Evaluate(sim);
        Assert.False(sim.State.Victory.IsEnded);

        SettlementTransfer.Transfer(sim, s3, 2);
        VictorySystem.Evaluate(sim);
        var v = sim.State.Victory;
        Assert.True(v.IsEnded);
        Assert.Equal(2, v.WinnerPlayerId);
        Assert.True(v.IsWinner(sim.State.Players[1]));
        Assert.False(sim.State.Players[1].IsDefeated);
    }

    [Fact]
    public void A_single_team_match_is_not_decided_by_last_standing()
    {
        var sim = ThreePlayers("wealth", 20000, 1, 1, 1);
        VictorySystem.Evaluate(sim);
        Assert.False(sim.State.Victory.IsEnded);
    }

    [Fact]
    public void Military_survives_save_and_load_and_keep_playing()
    {
        var direct = ThreePlayers("military", null);
        var s2 = Found(direct, 2);
        Found(direct, 3);
        VictorySystem.Evaluate(direct);
        var loaded = Reload(direct);
        Assert.True(loaded.State.Players[2].HadSettlement);

        foreach (var sim in new[] { direct, loaded })
        {
            SettlementTransfer.Transfer(sim, sim.State.Settlements[s2.Id], 1);
            sim.RunTicks(VictorySystem.IntervalTicks * 2);
        }
        Assert.True(loaded.State.Players[2].IsDefeated);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(direct.State), SaveGameSerializer.SerializeStateJson(loaded.State));

        var s3 = direct.State.Settlements.Values.Single(s => s.OwnerId == 3);
        direct.State.Players[3].IsDefeated = true;
        VictorySystem.Evaluate(direct);
        Assert.True(direct.State.Victory.IsEnded);
        Assert.True(direct.ExecuteNow(1, new ContinueMatchCommand()).Success);
        Assert.False(direct.State.Players[3].IsDefeated);
        Assert.True(direct.State.Players[2].IsDefeated);

        // After Keep playing the normal defeat rules apply again.
        SettlementTransfer.Transfer(direct, s3, 1);
        direct.RunTicks(VictorySystem.IntervalTicks * 2);
        Assert.False(direct.State.Players[3].IsDefeated);
        Assert.False(direct.State.Victory.IsEnded);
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

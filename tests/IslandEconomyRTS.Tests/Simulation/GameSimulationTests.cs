using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Simulation;

public class GameSimulationTests
{
    [Fact]
    public void CreateNew_SetsUpPlayersShipsTraderAndVictory()
    {
        var sim = TestUtil.NewQuickPlay();
        var s = sim.State;
        var start = TestUtil.Content.FindStartingConditions("standard")!;

        Assert.Equal([1, 2], s.Players.Keys);
        Assert.Equal(PlayerKind.Human, s.Players[1].Kind);
        Assert.Equal(PlayerKind.Ai, s.Players[2].Kind);
        Assert.Equal("medium", s.Players[2].AiDifficultyId);
        Assert.True(s.AiStates.ContainsKey(2));
        Assert.All(s.Players.Values, p => Assert.Equal(start.Treasury, p.Treasury));
        Assert.All(s.Players.Values, p => Assert.Equal(100, p.TaxRates["pioneers"]));

        var playerShips = s.Ships.Values.Where(sh => sh.OwnerId != 0).ToList();
        Assert.Equal(2, playerShips.Count);
        foreach (var ship in playerShips)
        {
            Assert.True(sim.Map.IsWater(new IslandEconomyRTS.Simulation.Core.TilePos((int)ship.X, (int)ship.Y)));
            Assert.Equal(start.ShipCargo.Where(c => c.Resource == "wood").Sum(c => c.Amount), ship.CargoAmount("wood"));
            Assert.Equal(start.ShipCargo.Where(c => c.Resource == "tools").Sum(c => c.Amount), ship.CargoAmount("tools"));
            Assert.True(ship.Health > 0);
        }
        Assert.Equal([1, 2], playerShips.Select(sh => sh.OwnerId).Order());
        var traderShip = Assert.Single(s.Ships.Values, sh => sh.HomeTraderId > 0);
        Assert.Equal(0, traderShip.OwnerId);
        Assert.Empty(s.Settlements);

        var trader = Assert.Single(s.Traders.Values);
        Assert.True(trader.Stock["tools"] > 0);
        Assert.Equal("continuous", s.Victory.ConditionId);
        Assert.Equal(sim.Map.TileCount, s.TerritorySettlement.Length);
        Assert.Equal(TestUtil.Content.ContentHash, s.ContentHash);
    }

    [Fact]
    public void EntityIds_AreUniqueAndIncreasing()
    {
        var sim = TestUtil.NewQuickPlay();
        var ids = sim.State.Ships.Keys.Concat(sim.State.Traders.Keys).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        var next = sim.State.NextEntityId;
        Assert.True(ids.All(id => id > 0 && id < next));
        var a = sim.State.AllocateEntityId();
        var b = sim.State.AllocateEntityId();
        Assert.Equal(next, a);
        Assert.Equal(a + 1, b);
    }

    [Fact]
    public void Tick_AdvancesTickCounter()
    {
        var sim = TestUtil.NewQuickPlay();
        Assert.Equal(0, sim.CurrentTick);
        Assert.True(sim.Tick());
        sim.RunTicks(99);
        Assert.Equal(100, sim.CurrentTick);
        Assert.Equal(20, sim.TicksPerRealSecond);
    }

    [Fact]
    public void Paused_DoesNotAdvanceTime_ButProcessesCommands()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.Submit(1, new SetGameSpeedCommand(0));
        sim.Tick(); // command processed, then paused => no advance
        Assert.True(sim.IsPaused);
        Assert.Equal(0, sim.CurrentTick);
        sim.RunTicks(10);
        Assert.Equal(0, sim.CurrentTick);

        sim.Submit(1, new SetGameSpeedCommand(2));
        Assert.True(sim.Tick());
        Assert.Equal(1, sim.CurrentTick);
        Assert.Equal(40, sim.TicksPerRealSecond);
    }

    [Fact]
    public void SetGameSpeed_ChangesSpeedAndEmitsEvent()
    {
        var sim = TestUtil.NewQuickPlay();
        var result = sim.ExecuteNow(1, new SetGameSpeedCommand(4));
        Assert.True(result.Success);
        Assert.Equal(4, sim.State.Speed);
        var ev = Assert.Single(sim.DrainEvents());
        Assert.Equal(SimEventType.GameSpeedChanged, ev.Type);
        Assert.Equal(4, ev.Value);
        Assert.Empty(sim.PendingEvents);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData(8)]
    public void SetGameSpeed_InvalidSpeedRejected_StateUnchanged(int speed)
    {
        var sim = TestUtil.NewQuickPlay();
        var before = SaveGameSerializer.SerializeStateJson(sim.State);
        var seq = sim.Submit(1, new SetGameSpeedCommand(speed));
        sim.Tick();
        var ev = Assert.Single(sim.DrainEvents());
        Assert.Equal(SimEventType.CommandRejected, ev.Type);
        Assert.Equal(CommandRejectReason.InvalidArgument, ev.Reason);
        Assert.Equal(seq, ev.CommandSequence);
        Assert.Equal(1, ev.PlayerId);
        Assert.Equal(1, sim.State.Speed);

        // Apart from the tick counter nothing changed.
        var after = TestUtil.NewQuickPlay();
        after.Tick();
        Assert.Equal(SaveGameSerializer.SerializeStateJson(after.State), SaveGameSerializer.SerializeStateJson(sim.State));
        Assert.NotEqual(before, SaveGameSerializer.SerializeStateJson(sim.State));
    }

    [Fact]
    public void UnknownPlayer_Rejected()
    {
        var sim = TestUtil.NewQuickPlay();
        var r = sim.ExecuteNow(99, new SetGameSpeedCommand(2));
        Assert.False(r.Success);
        Assert.Equal(CommandRejectReason.UnknownPlayer, r.Reason);
        Assert.Equal(1, sim.State.Speed);
    }

    [Fact]
    public void AiPlayer_CannotChangeSpeed()
    {
        var sim = TestUtil.NewQuickPlay();
        var r = sim.ExecuteNow(2, new SetGameSpeedCommand(4));
        Assert.Equal(CommandRejectReason.NotAuthorized, r.Reason);
    }

    [Fact]
    public void Multiplayer_OnlyHostControlsSpeed()
    {
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(multiplayer: true));
        Assert.Equal(CommandRejectReason.NotAuthorized, sim.ExecuteNow(2, new SetGameSpeedCommand(4)).Reason);
        Assert.True(sim.ExecuteNow(1, new SetGameSpeedCommand(4)).Success);
        Assert.Equal(1002UL, sim.State.Players[2].SteamId);
    }

    [Fact]
    public void Validate_IsDryRun()
    {
        var sim = TestUtil.NewQuickPlay();
        Assert.True(sim.Validate(1, new SetGameSpeedCommand(4)).Success);
        Assert.Equal(1, sim.State.Speed);
        Assert.Empty(sim.PendingEvents);
    }

    [Fact]
    public void MatchEnded_RejectsGameplayButAllowsMeta()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.Victory.IsEnded = true;
        Assert.False(sim.Tick());
        Assert.True(sim.ExecuteNow(1, new SetGameSpeedCommand(2)).Success);
        Assert.Equal(CommandRejectReason.MatchEnded, sim.Validate(1, new TestGameplayCommand()).Reason);
    }

    [Fact]
    public void ThirdStart_AllowsAiToFoundAlongsideTwoHumans()
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Ai });
        var sim = MatchFactory.Create(TestUtil.Content, config);
        Assert.Equal(3, sim.State.Players.Count);
        for (int i = 0; i < 2400 && sim.State.Settlements.Count == 0; i++) sim.Tick();
        Assert.Contains(sim.State.Settlements.Values, s => s.OwnerId == 3 && s.IslandId == "timber_isle");
    }

    [Fact]
    public void CreateNew_RejectsTooManyPlayers()
    {
        var config = TestUtil.TwoHumans();
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Ai });
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 3, Kind = SlotKind.Ai });
        Assert.Throws<ArgumentException>(() => GameSimulation.CreateNew(TestUtil.Content, config));
    }

    [Fact]
    public void CreateNew_IgnoresOpenAndClosedSlots_AndHonoursStartIndex()
    {
        var config = TestUtil.TwoHumans();
        config.Slots[1].Kind = SlotKind.Closed;
        config.Slots[0].StartPositionIndex = 1;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        var p = Assert.Single(sim.State.Players.Values);
        Assert.Equal(1, p.StartPositionIndex);
    }

    [Fact]
    public void SameSeedAndCommands_GiveIdenticalState()
    {
        static byte[] Run()
        {
            var sim = TestUtil.NewQuickPlay(seed: 1234);
            sim.Submit(1, new SetGameSpeedCommand(2));
            sim.RunTicks(50);
            sim.State.Rng.NextUInt();
            return SaveGameSerializer.SerializeStateJson(sim.State);
        }
        Assert.Equal(Run(), Run());
    }
}

/// <summary>Non-meta command used to test the processor's common checks. Registered for serialization.</summary>
[GameCommand("test.gameplay")]
internal sealed record TestGameplayCommand : IGameCommand
{
    public CommandResult Validate(GameSimulation sim, int playerId) => CommandResult.Ok;

    public void Execute(GameSimulation sim, int playerId)
    {
    }
}

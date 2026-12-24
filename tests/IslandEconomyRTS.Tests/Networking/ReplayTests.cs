using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Networking;

public class ReplayTests
{
    private static ClientSession Join(HostSession host, InProcessTransport wire, ulong id = 1002, Func<double>? clock = null)
    {
        var guest = new ClientSession(InProcessTransport.ConnectClient(wire, id),
            new ClientSessionOptions { Clock = clock ?? NetClock.Now, Content = TestUtil.Content, ContentHash = TestUtil.Content.ContentHash });
        guest.Poll();
        host.Poll();
        guest.Poll();
        Assert.NotNull(guest.Replica);
        return guest;
    }

    private static void Same(HostSession host, ClientSession guest) =>
        Assert.Equal(SaveGameSerializer.SerializeStateJson(host.Simulation.State),
            SaveGameSerializer.SerializeStateJson(guest.Replica!.State));

    [Fact]
    public void OrdersAreSequencedEvenWhenPausedAndRejectedCommandsAreExcluded()
    {
        using var wire = new InProcessTransport();
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(true));
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        using var guest = Join(host, wire);
        var before = 0;
        guest.BeforeReplayTick += () => before++;
        sim.Submit(1, new SetGameSpeedCommand(0));
        host.TickOnce();
        guest.Poll();
        Assert.True(guest.Replica!.IsPaused);
        guest.SubmitCommand(new SetGameSpeedCommand(4));
        guest.SubmitCommand(new SetTaxRateCommand("pioneers", 110));
        guest.SubmitCommand(new SetTaxRateCommand("pioneers", 90));
        host.Poll();
        host.TickOnce();
        guest.Poll();
        Assert.Equal(new[] { false, true, true }, guest.DrainCommandAcks().Select(a => a.Success));
        Assert.Equal(0, guest.Replica.CurrentTick);
        Assert.Equal(90, guest.Replica.State.Players[2].TaxRates["pioneers"]);
        host.SubmitLocal(new SetGameSpeedCommand(2));
        host.TickOnce();
        guest.Poll();
        Assert.Equal(3, before);
        Assert.Equal(0, guest.ResyncRequests);
        Same(host, guest);
    }

    [Fact]
    public void AiAndSavedStateReplayWithoutDoubleExecutingOrWaitingForLateGuest()
    {
        var config = TestUtil.TwoHumans(true);
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Ai });
        var sim = MatchFactory.Create(TestUtil.Content, config);
        sim.RunTicks(300);
        sim = GameSimulation.FromState(TestUtil.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        using var wire = new InProcessTransport();
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        using var guest = Join(host, wire);
        for (var i = 0; i < 1000; i++)
        {
            host.TickOnce();
            if (i >= 20) guest.Poll();
        }
        Assert.Equal(1300, sim.CurrentTick);
        Assert.Equal(1000, guest.ReplaySteps);
        Assert.Equal(1, host.Stats.SnapshotsSent);
        Assert.Equal(0, guest.ResyncRequests);
        Same(host, guest);
    }

    [Fact]
    public void CatchUpIsVisibleBrieflyAfterBusyPoll()
    {
        double now = 0;
        using var wire = new InProcessTransport();
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(true));
        using var host = new HostSession(sim, wire, new() { UseReplay = true, ChecksumIntervalTicks = 40, ChecksumParts = 1, Clock = () => now });
        using var guest = Join(host, wire, clock: () => now);
        for (var i = 0; i < 12; i++) host.TickOnce();
        host.Poll();
        guest.Poll();
        Assert.Equal(SyncStatus.CatchUp, guest.SyncStatus);
        Assert.Equal(SyncStatus.CatchUp, host.SyncStatus);
        now = 2.1;
        Assert.Equal(SyncStatus.Ok, guest.SyncStatus);
        Assert.Equal(SyncStatus.Ok, host.SyncStatus);
    }

    [Fact]
    public void CatchingUpExactlyAtThePollLimitDoesNotRequestAnotherSnapshot()
    {
        using var wire = new InProcessTransport();
        var sim = GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(true));
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        using var guest = Join(host, wire);
        host.SubmitLocal(new SetGameSpeedCommand(4));
        for (var i = 0; i < 60; i++) host.TickOnce();
        for (var i = 0; i < 5; i++) guest.Poll();
        Same(host, guest);
        Assert.Equal(0, guest.ResyncRequests);
        Assert.Null(guest.LastResync);
        host.TickOnce();
        guest.Poll();
        Same(host, guest);
    }

    [Fact]
    public void DivergenceAndBacklogResyncOnlyTheAffectedPeer()
    {
        var config = TestUtil.TwoHumans(true);
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Human, SteamId = 1003 });
        using var wire = new InProcessTransport();
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        double now = 0;
        using var host = new HostSession(sim, wire, new() { UseReplay = true, ChecksumIntervalTicks = 40, ChecksumParts = 1, Clock = () => now });
        using var healthy = Join(host, wire);
        host.TickOnce();
        healthy.Poll();
        using var damaged = Join(host, wire, 1003, () => now);
        damaged.Replica!.State.Players[1].Treasury++;
        for (var i = 1; i < 40; i++)
        {
            host.TickOnce();
            healthy.Poll();
            damaged.Poll();
        }
        Assert.Equal(1, damaged.ResyncRequests);
        Assert.Equal(ResyncReason.Checksum, damaged.LastResync!.Reason);
        Assert.Equal(SyncStatus.Resync, damaged.SyncStatus);
        host.Poll();
        damaged.Poll();
        Same(host, damaged);
        Assert.Equal(2, damaged.Stats.SnapshotsReceived);
        Assert.Equal(1, host.ResyncRequests);
        Assert.Equal(SyncStatus.Resync, host.SyncStatus);
        Assert.Equal(SyncStatus.Resync, damaged.SyncStatus);
        now = 2;
        Assert.Equal(SyncStatus.Ok, damaged.SyncStatus);
        Assert.Equal(40, damaged.LastResync.Tick);
        Assert.Equal(SyncStatus.Ok, host.SyncStatus);
        for (var i = 0; i < 320; i++)
        {
            host.TickOnce();
            healthy.Poll();
        }
        Assert.Equal(360, healthy.Replica!.CurrentTick);
        Assert.Equal(1, healthy.Stats.SnapshotsReceived);
        Assert.Equal(0, healthy.ResyncRequests);
        Same(host, healthy);
        for (var i = 0; i < 25; i++) damaged.Poll();
        Assert.Equal(2, damaged.ResyncRequests);
        Assert.Equal(ResyncReason.Backlog, damaged.LastResync.Reason);
        Assert.Equal(341, damaged.LastResync.Tick);
        host.Poll();
        damaged.Poll();
        Same(host, damaged);
        Assert.True(host.Peers.Single(p => p.PlayerId == 3).SnapshotOnly);
        for (var i = 0; i < 20; i++)
        {
            host.TickOnce();
            healthy.Poll();
        }
        damaged.Poll();
        Same(host, healthy);
        Same(host, damaged);
        Assert.Equal(1, healthy.Stats.SnapshotsReceived);
        Assert.Equal(4, damaged.Stats.SnapshotsReceived);
        Assert.Equal(2, host.ResyncRequests);
        Assert.Equal(SyncStatus.Fallback, damaged.SyncStatus);
        Assert.Equal(SyncStatus.Fallback, host.SyncStatus);
        host.BroadcastSnapshot();
        damaged.Poll();
        healthy.Poll();
        Assert.Equal(SyncStatus.Fallback, damaged.SyncStatus);
        Assert.Equal(SyncStatus.Ok, healthy.SyncStatus);
    }

    [Fact]
    public void RenamedTownsAndShipsReachEveryPlayer()
    {
        var config = TestUtil.TwoHumans(true);
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Human, Name = "Third", SteamId = 1003 });
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        var hostShip = Sites.Ship(sim, 1);
        var guestShip = Sites.Ship(sim, 2);
        guestShip.X = 45.5;
        guestShip.Y = 66.5;
        Assert.True(sim.ExecuteNow(1, new FoundSettlementCommand(hostShip.Id, Sites.TradingPost, Sites.TradingPostRotation)).Success);
        Assert.True(sim.ExecuteNow(2, new FoundSettlementCommand(guestShip.Id, Sites.SouthTradingPost, Sites.SouthTradingPostRotation)).Success);
        var hostTown = Sites.Settlement(sim, 1).Id;
        var guestTown = Sites.Settlement(sim, 2).Id;
        using var wire = new InProcessTransport();
        using var host = new HostSession(sim, wire, new() { UseReplay = true });
        using var guest = Join(host, wire);
        using var third = Join(host, wire, 1003);

        host.SubmitLocal(new RenameSettlementCommand(hostTown, "Port Royal"));
        host.SubmitLocal(new RenameShipCommand(hostShip.Id, "Seagull"));
        guest.SubmitCommand(new RenameSettlementCommand(guestTown, "Zürich"));
        guest.SubmitCommand(new RenameShipCommand(guestShip.Id, "Albatross"));
        host.Poll();
        host.TickOnce();
        guest.Poll();
        third.Poll();

        foreach (var state in new[] { host.Simulation.State, guest.Replica!.State, third.Replica!.State })
        {
            Assert.Equal("Port Royal", state.Settlements[hostTown].Name);
            Assert.Equal("Seagull", state.Ships[hostShip.Id].Name);
            Assert.Equal("Zürich", state.Settlements[guestTown].Name);
            Assert.Equal("Albatross", state.Ships[guestShip.Id].Name);
        }
        Assert.Equal(0, guest.ResyncRequests);
        Assert.Equal(0, third.ResyncRequests);
        Same(host, guest);
        Same(host, third);
    }
}

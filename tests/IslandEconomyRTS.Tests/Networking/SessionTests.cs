using System.Net;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Save;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>Host + client sessions over the in-process and the TCP (localhost) transport (scope test 9).</summary>
public class SessionTests
{
    public enum Kind
    {
        InProcess,
        Tcp,
    }

    public static TheoryData<Kind> Transports() => new() { Kind.InProcess, Kind.Tcp };

    private sealed class FakeClock
    {
        public double Now;
        public double Get() => Now;
    }

    /// <summary>Host transport plus a factory for client transports, for either transport kind.</summary>
    private sealed class Net : IDisposable
    {
        private readonly InProcessTransport? _inProcHost;
        private readonly TcpTransport? _tcpHost;
        private readonly List<ITransport> _clients = [];

        public Net(Kind kind)
        {
            Kind = kind;
            if (kind == Kind.InProcess) _inProcHost = new InProcessTransport();
            else _tcpHost = TcpTransport.Listen(0, IPAddress.Loopback);
        }

        public Kind Kind { get; }
        public ITransport Host => (ITransport?)_inProcHost ?? _tcpHost!;

        public ITransport NewClient(ulong steamId = 0)
        {
            ITransport t = _inProcHost is not null
                ? InProcessTransport.ConnectClient(_inProcHost, steamId)
                : TcpTransport.Connect("127.0.0.1", _tcpHost!.LocalPort);
            _clients.Add(t);
            return t;
        }

        public void Dispose()
        {
            foreach (var c in _clients) c.Dispose();
            Host.Dispose();
        }
    }

    /// <summary>Pumps until <paramref name="done"/> or a real-time deadline (TCP needs a few loop turns).</summary>
    private static void PumpUntil(Func<bool> done, params Action[] pumps)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("condition not reached");
            foreach (var pump in pumps) pump();
            Thread.Sleep(1);
        }
    }

    /// <summary>Two human players (Steam ids 1001, 1002).</summary>
    private static GameSimulation NewSim(bool multiplayer) =>
        GameSimulation.CreateNew(TestUtil.Content, TestUtil.TwoHumans(multiplayer));

    private static ClientSession NewClient(ITransport transport, FakeClock? clock = null, string? contentHash = null) =>
        new(transport, new ClientSessionOptions
        {
            PlayerName = "Remote",
            ContentHash = contentHash ?? TestUtil.Content.ContentHash,
            Clock = clock is null ? NetClock.Now : clock.Get,
        });

    private static (HostSession Host, ClientSession Client) Connect(Net net, GameSimulation sim, FakeClock? clock = null, int localPlayerId = 1)
    {
        var host = new HostSession(sim, net.Host, new HostSessionOptions { LocalPlayerId = localPlayerId, Clock = clock is null ? NetClock.Now : clock.Get });
        var client = NewClient(net.NewClient(), clock);
        PumpUntil(() => client.State == ClientConnectionState.Connected && client.Latest is not null, host.Poll, client.Poll);
        return (host, client);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public void RemoteSurveyReachesSnapshotsWithoutSharingDiscoveryWithHost(Kind kind)
    {
        using var net = new Net(kind);
        var sim = NewSim(multiplayer: true);
        var ship = sim.State.Ships.Values.Single(s => s.OwnerId == 2);
        // Start the test just before the first survey tick at the west coast of Cane Key.
        ship.X = Maritime.Sea.SugarApproachX;
        ship.Y = Maritime.Sea.SugarApproachY;
        var (host, client) = Connect(net, sim);
        Assert.False(client.Latest!.State.Players[2].ExploredIslands.ContainsKey("sugar_isle"));
        host.TickOnce();
        host.BroadcastSnapshot();
        PumpUntil(() => client.Latest!.Tick == 1, host.Poll, client.Poll);
        var players = client.Latest!.State.Players;
        Assert.Equal(1, players[2].ExploredIslands["sugar_isle"]);
        Assert.False(players[1].ExploredIslands.ContainsKey("sugar_isle"));
    }

    [Fact]
    public void Tcp_saved_match_distributes_restored_ai_and_player_state_before_resuming()
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        foreach (var slot in config.Slots) slot.SteamId = null;
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Ai });
        var sim = MatchFactory.Create(TestUtil.Content, config);
        sim.RunTicks(2400);
        Assert.Contains(sim.State.Settlements.Values, settlement => settlement.OwnerId == 3);
        using var save = new MemoryStream();
        using (var original = new Net(Kind.Tcp))
        {
            var (host, guest) = Connect(original, sim);
            guest.SubmitCommand(new SetTaxRateCommand("pioneers", 110));
            PumpUntil(() => sim.Commands.PendingCount > 0, host.Poll, guest.Poll);
            host.TickOnce();
            Assert.Equal(110, sim.State.Players[2].TaxRates["pioneers"]);
            SaveGameSerializer.Write(save, SaveGameSerializer.CreateHeader(sim.State, "TCP", DateTime.UtcNow), sim.State);
            host.Shutdown("saved");
        }
        save.Position = 0;
        var restored = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.Read(save, TestUtil.Content).State);
        using var resumed = new Net(Kind.Tcp);
        var (rehost, returning) = Connect(resumed, restored);
        Assert.Equal(2, returning.PlayerId);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(returning.Latest!.State));
        returning.SubmitCommand(new SetTaxRateCommand("pioneers", 90));
        PumpUntil(() => restored.Commands.PendingCount > 0, rehost.Poll, returning.Poll);
        rehost.TickOnce();
        PumpUntil(() => returning.Latest!.Tick > sim.CurrentTick, rehost.Poll, returning.Poll);
        Assert.Equal(90, returning.Latest!.State.Players[2].TaxRates["pioneers"]);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public void Client_command_is_executed_by_host_and_reflected_in_snapshot(Kind kind)
    {
        using var net = new Net(kind);
        // Singleplayer speed rules (any human may change speed) so a remote command can succeed with the
        // commands that exist today.
        var sim = NewSim(multiplayer: false);
        var (host, client) = Connect(net, sim);

        Assert.Equal(2, client.PlayerId);
        Assert.Equal(1, client.HostPlayerId);
        Assert.Equal(1, client.Latest!.Speed);

        var before = client.Latest.Sequence;
        var seq = client.SubmitCommand(new SetGameSpeedCommand(2));
        PumpUntil(() => host.Simulation.Commands.PendingCount > 0, host.Poll, client.Poll);
        host.TickOnce();
        PumpUntil(() => client.Latest!.State.Speed == 2, host.Poll, client.Poll);
        var ack = Assert.Single(client.DrainCommandAcks());
        Assert.True(ack.Success);
        Assert.Equal(seq, ack.ClientSequence);
        Assert.Equal(before, ack.LastSnapshotSequence);
        Assert.True(client.Latest.Sequence > ack.LastSnapshotSequence);

        // Executed as the connection's player (identity from the session, not the payload).
        var changed = host.DrainLocalEvents().Single(e => e.Type == SimEventType.GameSpeedChanged);
        Assert.Equal(2, changed.PlayerId);
        Assert.Equal(2, sim.State.Speed);
        Assert.True(client.Latest!.Sequence > 1);
        Assert.True(host.Stats.BytesSent > 0 && client.Stats.BytesReceived > 0);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public void Unauthorized_command_is_rejected_and_changes_nothing(Kind kind)
    {
        using var net = new Net(kind);
        var sim = NewSim(multiplayer: true); // host player 1 owns speed
        var (host, client) = Connect(net, sim);

        var seq = client.SubmitCommand(new SetGameSpeedCommand(4));
        PumpUntil(() => sim.Commands.PendingCount > 0, host.Poll, client.Poll);
        host.TickOnce();

        var acks = new List<CommandAck>();
        PumpUntil(() => { acks.AddRange(client.DrainCommandAcks()); return acks.Count > 0; }, host.Poll, client.Poll);
        var ack = Assert.Single(acks);
        Assert.Equal(seq, ack.ClientSequence);
        Assert.False(ack.Success);
        Assert.Equal(CommandRejectReason.NotAuthorized, ack.Reason);
        Assert.Equal(1, sim.State.Speed);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public void Protocol_version_mismatch_is_rejected(Kind kind)
    {
        using var net = new Net(kind);
        var host = new HostSession(NewSim(true), net.Host, new HostSessionOptions { LocalPlayerId = 1 });
        var raw = net.NewClient();
        int connection = -1;
        var received = new List<NetMessage>();
        var disconnected = false;

        void PollRaw()
        {
            raw.Poll();
            while (raw.TryReceive(out var e))
            {
                if (e.Type == TransportEventType.Connected)
                {
                    connection = e.ConnectionId;
                    raw.Send(connection, MessageCodec.Encode(new HelloMessage("0.0.1", TestUtil.Content.ContentHash, "old"), 999));
                }
                else if (e.Type == TransportEventType.Data)
                {
                    received.Add(MessageCodec.TryDecode(e.Data).Message!);
                }
                else
                {
                    disconnected = true;
                }
            }
        }

        PumpUntil(() => disconnected, host.Poll, PollRaw);
        var reject = Assert.IsType<RejectMessage>(Assert.Single(received));
        Assert.Equal(RejectReason.ProtocolMismatch, reject.Reason);
        Assert.Empty(host.Peers);
    }

    [Fact]
    public void Content_mismatch_is_rejected()
    {
        using var net = new Net(Kind.InProcess);
        var host = new HostSession(NewSim(true), net.Host, new HostSessionOptions { LocalPlayerId = 1 });
        var client = NewClient(net.NewClient(), contentHash: "different");
        PumpUntil(() => client.State == ClientConnectionState.Rejected, host.Poll, client.Poll);
        Assert.Equal(RejectReason.ContentMismatch, client.RejectReason);
        Assert.Empty(host.Peers);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public void Malformed_message_disconnects_only_that_client(Kind kind)
    {
        using var net = new Net(kind);
        var sim = NewSim(true);
        var (host, good) = Connect(net, sim, localPlayerId: 0); // dedicated host: both humans remote

        var badTransport = net.NewClient();
        var bad = NewClient(badTransport);
        PumpUntil(() => bad.State == ClientConnectionState.Connected, host.Poll, good.Poll, bad.Poll);
        Assert.Equal(2, host.Peers.Count(p => p.State == PeerState.Connected));

        // Garbage on the wire from the second client.
        Assert.True(badTransport.Send(1, [0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 3, 4]));
        PumpUntil(() => bad.State == ClientConnectionState.Disconnected, host.Poll, good.Poll, bad.Poll);

        Assert.Equal(DisconnectReason.ProtocolError, bad.DisconnectReason);
        Assert.Equal(1, host.Stats.MalformedMessages);
        var remaining = Assert.Single(host.Peers);
        Assert.Equal(good.PlayerId, remaining.PlayerId);

        // Host and the good client keep working.
        var before = good.Latest!.Sequence;
        for (var i = 0; i < 5; i++) host.TickOnce();
        PumpUntil(() => good.Latest!.Sequence > before, host.Poll, good.Poll);
        Assert.Equal(ClientConnectionState.Connected, good.State);
    }

    [Fact]
    public void Unreadable_command_is_refused_without_reaching_the_simulation()
    {
        using var net = new Net(Kind.InProcess);
        var sim = NewSim(false);
        var host = new HostSession(sim, net.Host, new HostSessionOptions { LocalPlayerId = 1 });
        var raw = net.NewClient();
        var acks = new List<CommandAckMessage>();
        raw.Send(1, MessageCodec.Encode(new HelloMessage(IslandEconomyRTS.Simulation.Save.SaveGameSerializer.GameVersion, TestUtil.Content.ContentHash, "x")));
        host.Poll();
        raw.Send(1, MessageCodec.Encode(new CommandMessage(5, """{"$type":"dev.unknownCheat","amount":100}"""u8.ToArray())));
        host.Poll();
        while (raw.TryReceive(out var e))
            if (e.Type == TransportEventType.Data && MessageCodec.TryDecode(e.Data).Message is CommandAckMessage ack) acks.Add(ack);

        var refused = Assert.Single(acks);
        Assert.False(refused.Success);
        Assert.Equal(CommandRejectReason.InvalidArgument, refused.Reason);
        Assert.Equal(0, sim.Commands.PendingCount);
    }

    [GameCommand("dev.testCheat")]
    private sealed record TestDevCommand : IGameCommand
    {
        public CommandResult Validate(GameSimulation sim, int playerId) => CommandResult.Ok;
        public void Execute(GameSimulation sim, int playerId) { }
    }

    private sealed record MarkedDevCommand : IDevCommand
    {
        public CommandResult Validate(GameSimulation sim, int playerId) => CommandResult.Ok;
        public void Execute(GameSimulation sim, int playerId) { }
    }

    [Fact]
    public void Dev_commands_are_classified_as_not_allowed_from_remote_clients()
    {
        Assert.True(RemoteCommandPolicy.IsDevCommand(new TestDevCommand()));
        Assert.True(RemoteCommandPolicy.IsDevCommand(new MarkedDevCommand()));
        Assert.True(RemoteCommandPolicy.IsDevCommand(new DevAddCoinsCommand(100)));
        Assert.False(RemoteCommandPolicy.IsDevCommand(new SetGameSpeedCommand(1)));
    }

    [Fact]
    public void Full_match_rejects_extra_client_and_leaving_keeps_the_slot_for_its_player()
    {
        using var net = new Net(Kind.InProcess);
        var sim = NewSim(true);
        var (host, first) = Connect(net, sim);
        var left = new List<int>();
        host.PeerLeft += (peer, _) => left.Add(peer.PlayerId);

        var second = NewClient(net.NewClient());
        PumpUntil(() => second.State == ClientConnectionState.Rejected, host.Poll, second.Poll);
        Assert.Equal(RejectReason.MatchFull, second.RejectReason);

        first.Disconnect();
        PumpUntil(() => left.Count == 1, host.Poll);
        Assert.Equal([2], left);
        Assert.Empty(host.Peers);

        // DD-078: the slot stays reserved for the player who left; their token brings them back.
        var stranger = NewClient(net.NewClient());
        PumpUntil(() => stranger.State == ClientConnectionState.Rejected, host.Poll, stranger.Poll);
        var back = new ClientSession(net.NewClient(), new ClientSessionOptions
        {
            ContentHash = TestUtil.Content.ContentHash,
            ReconnectToken = first.ReconnectToken,
        });
        PumpUntil(() => back.State == ClientConnectionState.Connected, host.Poll, back.Poll);
        Assert.Equal(2, back.PlayerId);
    }

    [Fact]
    public void Verified_steam_id_reclaims_its_own_slot()
    {
        using var net = new Net(Kind.InProcess);
        var sim = NewSim(true); // player 2 has SteamId 1002
        var host = new HostSession(sim, net.Host, new HostSessionOptions { LocalPlayerId = 0 });
        var client = NewClient(net.NewClient(steamId: 1002));
        PumpUntil(() => client.State == ClientConnectionState.Connected, host.Poll, client.Poll);
        Assert.Equal(2, client.PlayerId); // not the lowest free slot (1)
    }

    [Fact]
    public void Snapshots_follow_host_ticks_and_keep_previous_for_interpolation()
    {
        using var net = new Net(Kind.InProcess);
        var clock = new FakeClock();
        var sim = NewSim(true);
        var (host, client) = Connect(net, sim, clock);

        // 1 s of real time at speed 1 = 20 ticks = 4 snapshots at the default interval of 5.
        for (var i = 0; i < 8; i++)
        {
            clock.Now += 0.125;
            host.Update(0.125);
            client.Poll();
        }
        host.Poll(); // pongs for the pings exchanged at t = 1 s
        client.Poll();

        Assert.Equal(20, sim.CurrentTick);
        Assert.Equal(20, client.Latest!.Tick);
        Assert.Equal(15, client.Previous!.Tick);
        Assert.Equal(sim.CurrentTick, client.Latest.State.Tick);
        Assert.InRange(client.GetInterpolationAlpha(client.Latest.ReceivedAt + 0.125), 0.49, 0.51);
        Assert.True(client.Stats.RttMs >= 0, "client measured round-trip time");
        Assert.True(host.Peers.Single().RttMs >= 0, "host measured round-trip time");
    }

    [Fact]
    public void Jitter_requires_two_pongs_and_ordinary_snapshots_do_not_indicate_fallback()
    {
        using var net = new Net(Kind.InProcess);
        var clock = new FakeClock();
        var (host, client) = Connect(net, NewSim(true), clock);
        void Exchange(double start, double delay)
        {
            clock.Now = start;
            host.Poll();
            client.Poll();
            clock.Now += delay;
            host.Poll();
            client.Poll();
        }

        Exchange(1, 0.025);
        Assert.Equal(-1, client.JitterMs);
        Assert.Equal(-1, host.JitterMs);
        Exchange(2, 0.015);
        Assert.Equal(10, client.JitterMs, 6);
        Assert.Equal(10, host.JitterMs, 6);
        host.BroadcastSnapshot();
        client.Poll();
        Assert.Equal(SyncStatus.Ok, host.SyncStatus);
        Assert.Equal(SyncStatus.Ok, client.SyncStatus);
        client.Dispose();
        host.Poll();
        Assert.Equal(SyncStatus.Offline, client.SyncStatus);
        Assert.Equal(SyncStatus.Offline, host.SyncStatus);
        Assert.Equal(-1, host.JitterMs);
    }

    [Fact]
    public void Silent_client_times_out()
    {
        using var net = new Net(Kind.InProcess);
        var clock = new FakeClock();
        var (host, client) = Connect(net, NewSim(true), clock);
        var left = new List<string>();
        host.PeerLeft += (_, reason) => left.Add(reason);

        clock.Now += 16; // client never polls again
        host.Poll();

        Assert.Single(left);
        Assert.Contains("Timeout", left[0]);
        Assert.Empty(host.Peers);
        client.Poll();
        Assert.Equal(ClientConnectionState.Disconnected, client.State);
        Assert.Equal(DisconnectReason.Timeout, client.DisconnectReason);
    }

    [Fact]
    public void Host_shutdown_notifies_clients()
    {
        using var net = new Net(Kind.InProcess);
        var (host, client) = Connect(net, NewSim(true));
        host.Shutdown("closing");
        client.Poll();
        Assert.Equal(ClientConnectionState.Disconnected, client.State);
        Assert.Equal(DisconnectReason.HostShutdown, client.DisconnectReason);
        Assert.Equal("closing", client.StatusDetail);
    }
}

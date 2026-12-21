using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-078 reconnect: reserved slots, reconnect tokens, the disconnect policy hold and the host's
/// decisions, over the in-process and the TCP transport.</summary>
public class ReconnectTests
{
    private static GameSimulation ThreeHumans(DisconnectPolicy policy = DisconnectPolicy.PauseAndWait)
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        foreach (var slot in config.Slots) slot.SteamId = null;
        config.DisconnectPolicy = policy;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        sim.State.Players[3] = new PlayerState { Id = 3, SlotIndex = 2, Name = "Third", Kind = PlayerKind.Human, Team = 3 };
        return sim;
    }

    private static PresenceState StateOf(HostSession host, int playerId) => host.Presence.Single(p => p.PlayerId == playerId).State;

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Dropped_players_reclaim_their_own_slots_and_the_host_holds_meanwhile(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewHost(ThreeHumans());
        var a = net.Join(host, "A");
        var b = net.Join(host, "B");
        Assert.Equal((2, 3), (a.PlayerId, b.PlayerId));
        Assert.NotNull(a.ReconnectToken);
        Assert.False(a.ReconnectToken.AsSpan().SequenceEqual(b.ReconnectToken));
        Assert.Equal(1, host.Update(1.0 / 20));

        net.Kill(a);
        net.Kill(b);
        SessionHarness.PumpUntil(() => StateOf(host, 2) == PresenceState.Reconnecting && StateOf(host, 3) == PresenceState.Reconnecting, host.Poll);
        Assert.True(host.IsHoldingForReconnect);
        Assert.Equal(0, host.Update(1.0));

        var stranger = net.Join(host, "Stranger");
        Assert.Equal(ClientConnectionState.Rejected, stranger.State);
        Assert.Equal(RejectReason.MatchFull, stranger.RejectReason);

        // Rejoin in the opposite order: tokens, not join order, decide the slot.
        var b2 = net.Join(host, "B", b.ReconnectToken);
        Assert.Equal(3, b2.PlayerId);
        Assert.True(host.IsHoldingForReconnect);
        var a2 = net.Join(host, "A", a.ReconnectToken);
        Assert.Equal(2, a2.PlayerId);
        Assert.False(host.IsHoldingForReconnect);
        Assert.True(host.Update(1.0 / 20) > 0);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Host_can_extend_the_wait_or_continue_without_the_player(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewHost(ThreeHumans());
        var a = net.Join(host, "A");
        var b = net.Join(host, "B");
        net.Kill(b);
        SessionHarness.PumpUntil(() => host.IsHoldingForReconnect, host.Poll, a.Poll);
        Assert.Equal(MatchConfig.DefaultDisconnectWaitSeconds, host.HoldSecondsRemaining);

        SessionHarness.PumpUntil(() => a.LatestStatus is { HoldingForReconnect: true } s &&
            s.Entries.Any(e => e.PlayerId == 3 && e.State == PresenceState.Reconnecting), host.Poll, a.Poll);

        net.Now += MatchConfig.DefaultDisconnectWaitSeconds + 1;
        Assert.Equal(0, host.HoldSecondsRemaining);
        Assert.True(host.IsHoldingForReconnect);
        Assert.True(host.ExtendWait(3));
        Assert.Equal(MatchConfig.DefaultDisconnectWaitSeconds, host.HoldSecondsRemaining);

        Assert.True(host.ContinueWithout(3));
        Assert.False(host.IsHoldingForReconnect);
        Assert.Equal(PresenceState.Away, StateOf(host, 3));
        Assert.True(host.Update(1.0 / 20) > 0);
        SessionHarness.PumpUntil(() => a.DrainChat().Any(c => c.SenderPlayerId == 0 && c.Text.StartsWith("Continuing without")), host.Poll, a.Poll);

        var stranger = net.Join(host, "Stranger");
        Assert.Equal(ClientConnectionState.Rejected, stranger.State);
        var back = net.Join(host, "B", b.ReconnectToken);
        Assert.Equal(3, back.PlayerId);
        Assert.Equal(PresenceState.Connected, StateOf(host, 3));
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Keep_running_policy_does_not_hold_but_reserves_the_slot(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewHost(ThreeHumans(DisconnectPolicy.KeepRunning));
        var a = net.Join(host, "A");
        net.Kill(a);
        SessionHarness.PumpUntil(() => StateOf(host, 2) == PresenceState.Reconnecting, host.Poll);
        Assert.False(host.IsHoldingForReconnect);
        Assert.True(host.Update(1.0 / 20) > 0);
        Assert.Equal(3, net.Join(host, "Other").PlayerId);
        Assert.Equal(2, net.Join(host, "A", a.ReconnectToken).PlayerId);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Leaving_voluntarily_never_holds_and_kicking_revokes_the_token(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewHost(ThreeHumans());
        var a = net.Join(host, "A");
        var b = net.Join(host, "B");

        a.Disconnect();
        Assert.False(a.CanReconnect);
        SessionHarness.PumpUntil(() => StateOf(host, 2) == PresenceState.Left, host.Poll);
        Assert.False(host.IsHoldingForReconnect);
        Assert.True(host.Presence.Single(p => p.PlayerId == 2).Reserved);

        host.Kick(3);
        SessionHarness.PumpUntil(() => b.State == ClientConnectionState.Disconnected, host.Poll, b.Poll);
        Assert.False(b.CanReconnect);
        Assert.False(host.Presence.Single(p => p.PlayerId == 3).Reserved);
        Assert.False(host.IsHoldingForReconnect);
        // Slot 3 is free again for anyone; slot 2 stays reserved for A.
        Assert.Equal(3, net.Join(host, "New").PlayerId);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Reconnect_replaces_a_stale_connection_that_the_host_has_not_noticed_yet(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewHost(ThreeHumans());
        var a = net.Join(host, "A");
        var again = net.Join(host, "A", a.ReconnectToken);
        Assert.Equal(2, again.PlayerId);
        Assert.Single(host.Peers, p => p.PlayerId == 2);
        SessionHarness.PumpUntil(() => a.State == ClientConnectionState.Disconnected, host.Poll, a.Poll, again.Poll);
        Assert.False(host.IsHoldingForReconnect);
        Assert.Equal(PresenceState.Connected, StateOf(host, 2));
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Client_can_reconnect_after_network_loss_but_not_after_host_shutdown(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewHost(ThreeHumans());
        var a = net.Join(host, "A");
        net.Kill(a);
        SessionHarness.PumpUntil(() => a.State == ClientConnectionState.Disconnected, host.Poll, a.Poll);
        Assert.True(a.CanReconnect);

        var a2 = net.Join(host, "A", a.ReconnectToken);
        host.Shutdown();
        SessionHarness.PumpUntil(() => a2.State == ClientConnectionState.Disconnected, host.Poll, a2.Poll);
        Assert.Equal(DisconnectReason.HostShutdown, a2.DisconnectReason);
        Assert.False(a2.CanReconnect);
    }
}

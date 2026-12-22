using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-079 pre-match lobby over the in-process and the TCP transport: joining as spectator, auto-assign,
/// switching slots, max connections, live settings, start with players and spectators.</summary>
public class LobbyTests
{
    private static MatchConfig Config()
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        foreach (var slot in config.Slots) slot.SteamId = null;
        return config;
    }

    private static int SlotOf(ClientSession client, int memberId) => client.Lobby!.Members.Single(m => m.MemberId == memberId).SlotIndex;

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Joiners_are_auto_assigned_wait_as_spectators_and_can_switch(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var lobby = new LobbyState(Config(), "Host", maxConnections: 4);
        var host = net.NewLobbyHost(lobby);
        Assert.Equal(0, lobby.Host.SlotIndex);

        var a = net.JoinLobby(host, "A");
        Assert.Equal(ClientConnectionState.InLobby, a.State);
        Assert.Equal(1, SlotOf(a, a.MemberId));
        var b = net.JoinLobby(host, "B");
        Assert.Equal(-1, SlotOf(b, b.MemberId));

        // A frees the slot: B, who is waiting, gets it; A stays a spectator.
        Assert.True(a.LeaveSlot());
        SessionHarness.PumpUntil(() => SlotOf(b, b.MemberId) == 1 && SlotOf(b, a.MemberId) == -1, host.Poll, a.Poll, b.Poll);

        // Taking an occupied slot is refused with an explanation for A only.
        a.TakeSlot(1);
        SessionHarness.PumpUntil(() => a.DrainChat().Any(m => m.SenderPlayerId == 0 && m.Text.Contains("already taken")), host.Poll, a.Poll, b.Poll);

        // The host turns slot 1 into an AI: B becomes a spectator, everyone sees the new settings.
        var config = Config();
        config.Slots[1].Kind = SlotKind.Ai;
        host.SetLobbyConfig(config);
        SessionHarness.PumpUntil(() => a.Lobby!.Config.Slots[1].Kind == SlotKind.Ai && SlotOf(a, b.MemberId) == -1, host.Poll, a.Poll, b.Poll);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Guests_report_ready_and_pick_their_colour(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var lobby = new LobbyState(Config(), "Host", maxConnections: 4);
        var host = net.NewLobbyHost(lobby);
        var a = net.JoinLobby(host, "A");
        var b = net.JoinLobby(host, "B");
        bool Ready(int memberId) => a.Lobby!.Members.Single(m => m.MemberId == memberId).IsReady;

        Assert.True(a.SetReady(true));
        SessionHarness.PumpUntil(() => Ready(a.MemberId), host.Poll, a.Poll, b.Poll);
        Assert.True(Ready(lobby.HostMemberId));
        Assert.Empty(lobby.NotReadyMembers());

        // Spectators cannot be ready; the refusal goes to B only.
        b.SetReady(true);
        SessionHarness.PumpUntil(() => b.DrainChat().Any(m => m.SenderPlayerId == 0 && m.Text.Contains("slot")), host.Poll, a.Poll, b.Poll);

        var free = Enumerable.Range(0, MatchConfigs.PlayerColors.Length)
            .First(i => !lobby.Config.Slots.Any(s => s.Color == MatchConfigs.PlayerColors[i]));
        Assert.True(a.SetColor(free));
        SessionHarness.PumpUntil(() => b.Lobby!.Config.Slots[1].Color == MatchConfigs.PlayerColors[free], host.Poll, a.Poll, b.Poll);

        // A slot change clears the flag.
        Assert.True(a.LeaveSlot());
        SessionHarness.PumpUntil(() => SlotOf(a, a.MemberId) == -1 && !Ready(a.MemberId), host.Poll, a.Poll, b.Poll);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Lobby_refuses_connections_beyond_the_hosts_limit(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewLobbyHost(new LobbyState(Config(), "Host", maxConnections: 2));
        Assert.Equal(ClientConnectionState.InLobby, net.JoinLobby(host, "A").State);
        var b = net.JoinLobby(host, "B");
        Assert.Equal(ClientConnectionState.Rejected, b.State);
        Assert.Equal(RejectReason.LobbyFull, b.RejectReason);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Host_can_move_members_to_spectators_and_kick_them(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var lobby = new LobbyState(Config(), "Host", maxConnections: 4);
        var host = net.NewLobbyHost(lobby);
        var a = net.JoinLobby(host, "A");
        Assert.True(host.MoveToSpectators(a.MemberId));
        SessionHarness.PumpUntil(() => SlotOf(a, a.MemberId) == -1, host.Poll, a.Poll);
        Assert.Null(host.TakeSlot(1));
        Assert.Equal(1, lobby.Host.SlotIndex);

        host.KickMember(a.MemberId);
        SessionHarness.PumpUntil(() => a.State == ClientConnectionState.Disconnected, host.Poll, a.Poll);
        Assert.Equal(DisconnectReason.Kicked, a.DisconnectReason);
        Assert.Single(lobby.Members);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Guests_see_the_lobby_name_the_host_gave(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var lobby = new LobbyState(Config(), "Host", maxConnections: 4) { Name = "  Friday archipelago  " };
        Assert.Equal("Friday archipelago", lobby.Name);
        var host = net.NewLobbyHost(lobby);
        var a = net.JoinLobby(host, "A");
        SessionHarness.PumpUntil(() => a.Lobby?.LobbyName == "Friday archipelago", host.Poll, a.Poll);

        lobby.Name = new string('x', 80);
        Assert.Equal(LobbyState.MaxNameChars, lobby.Name.Length);
        SessionHarness.PumpUntil(() => a.Lobby?.LobbyName.Length == LobbyState.MaxNameChars, host.Poll, a.Poll);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Host_can_seat_a_spectator_in_a_free_slot(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var lobby = new LobbyState(Config(), "Host", maxConnections: 4);
        var host = net.NewLobbyHost(lobby);
        var a = net.JoinLobby(host, "A");
        var b = net.JoinLobby(host, "B");
        Assert.Equal(-1, SlotOf(b, b.MemberId));

        // Taken slot, the host's own slot, an unknown member and a slot that is no player slot are refused.
        Assert.Contains("already taken", host.SeatMember(b.MemberId, 1));
        Assert.Contains("already taken", host.SeatMember(b.MemberId, 0));
        Assert.NotNull(host.SeatMember(9999, 1));
        Assert.NotNull(host.SeatMember(b.MemberId, 7));

        // B opts out of auto-assignment, A is moved to the spectators, so slot 1 stays free. The host seats B there:
        // both guests see it and B gets the system line.
        Assert.True(b.LeaveSlot());
        SessionHarness.Pump(20, host.Poll, a.Poll, b.Poll);
        Assert.True(host.MoveToSpectators(a.MemberId));
        SessionHarness.PumpUntil(() => SlotOf(a, a.MemberId) == -1, host.Poll, a.Poll, b.Poll);
        Assert.Equal(-1, lobby.Find(b.MemberId)!.SlotIndex);
        b.DrainChat();
        Assert.Null(host.SeatMember(b.MemberId, 1));
        SessionHarness.PumpUntil(() => SlotOf(a, b.MemberId) == 1 && SlotOf(b, b.MemberId) == 1, host.Poll, a.Poll, b.Poll);
        SessionHarness.PumpUntil(() => b.DrainChat().Any(m => m.SenderPlayerId == 0 && m.Text.Contains("seated B in slot 2")), host.Poll, a.Poll, b.Poll);

        // Seating a member in the slot it already has changes nothing.
        Assert.Null(host.SeatMember(b.MemberId, 1));
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Lobby_chat_reaches_members_and_spectators_have_their_own_team_channel(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var host = net.NewLobbyHost(new LobbyState(Config(), "Host", maxConnections: 4));
        var a = net.JoinLobby(host, "A");
        var b = net.JoinLobby(host, "B");
        var c = net.JoinLobby(host, "C");
        a.DrainChat();
        b.DrainChat();
        c.DrainChat();
        host.DrainLocalChat();

        b.SendChat(ChatChannel.Team, 0, "spectators only");
        SessionHarness.PumpUntil(() => c.DrainChat().Any(m => m.Text == "spectators only" && m.SenderPlayerId == b.MemberId), host.Poll, a.Poll, b.Poll, c.Poll);
        SessionHarness.Pump(20, host.Poll, a.Poll);
        Assert.DoesNotContain(a.DrainChat(), m => m.Text == "spectators only");
        Assert.DoesNotContain(host.DrainLocalChat(), m => m.Text == "spectators only");

        host.SendLocalChat(ChatChannel.All, 0, "welcome");
        SessionHarness.PumpUntil(() => a.DrainChat().Any(m => m.Text == "welcome" && m.SenderPlayerId == host.LocalChatId), host.Poll, a.Poll);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Start_seats_players_and_turns_the_rest_into_spectators(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var config = Config();
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Human, Name = "Open" });
        var lobby = new LobbyState(config, "Host", maxConnections: 5);
        var host = net.NewLobbyHost(lobby);
        var a = net.JoinLobby(host, "A");
        var b = net.JoinLobby(host, "B");
        Assert.True(b.LeaveSlot());
        SessionHarness.PumpUntil(() => SlotOf(b, b.MemberId) == -1, host.Poll, b.Poll);
        Assert.Equal(1, lobby.EmptyPlayerSlots);

        var plan = lobby.BuildStart();
        Assert.Equal(SlotKind.Closed, plan.Config.Slots[2].Kind);
        Assert.Equal("A", plan.Config.Slots[1].Name);
        var sim = MatchFactory.Create(TestUtil.Content, plan.Config);
        host.StartMatch(sim, plan);
        Assert.False(host.InLobby);
        Assert.Equal(1, host.LocalPlayerId);

        SessionHarness.PumpUntil(() => a.Latest is not null && b.Latest is not null, host.Poll, a.Poll, b.Poll);
        Assert.Equal((ClientConnectionState.Connected, 2), (a.State, a.PlayerId));
        Assert.NotNull(a.ReconnectToken);
        Assert.True(b.IsSpectator);
        Assert.Null(b.ReconnectToken);
        Assert.Equal(2, sim.State.Players.Count);
        Assert.Equal("A", sim.State.Players[2].Name);

        // Spectators cannot give orders; players can.
        var tier = TestUtil.Content.Tiers[0].Id;
        var seq = b.SubmitCommand(new SetTaxRateCommand(tier, 120));
        SessionHarness.PumpUntil(() => b.DrainCommandAcks().Any(x => x.ClientSequence == seq && !x.Success && x.Reason == CommandRejectReason.NotAuthorized),
            () => host.Update(1.0 / 20), a.Poll, b.Poll);
    }

    [Theory]
    [MemberData(nameof(SessionTests.Transports), MemberType = typeof(SessionTests))]
    public void Running_match_accepts_spectators_up_to_max_connections_but_never_hands_out_free_slots(SessionTests.Kind kind)
    {
        using var net = new SessionHarness(kind);
        var config = Config();
        config.Slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Human, Name = "Open" });
        var lobby = new LobbyState(config, "Host", maxConnections: 3);
        var host = net.NewLobbyHost(lobby);
        var a = net.JoinLobby(host, "A");
        var plan = lobby.BuildStart();
        host.StartMatch(MatchFactory.Create(TestUtil.Content, plan.Config), plan);
        SessionHarness.PumpUntil(() => a.Latest is not null, host.Poll, a.Poll);

        var late = net.Join(host, "Late");
        Assert.True(late.IsSpectator);
        Assert.True(late.MemberId >= ProtocolConstants.MemberIdBase);
        SessionHarness.PumpUntil(() => a.LatestStatus?.Entries.Any(e => e.PlayerId == late.MemberId) == true, host.Poll, a.Poll, late.Poll);

        var full = net.Join(host, "Full");
        Assert.Equal(ClientConnectionState.Rejected, full.State);
        Assert.Equal(RejectReason.LobbyFull, full.RejectReason);

        // Spectators chat in All and see who sent it.
        late.SendChat(ChatChannel.All, 0, "nice base");
        SessionHarness.PumpUntil(() => a.DrainChat().Any(m => m.Text == "nice base" && m.SenderPlayerId == late.MemberId), host.Poll, a.Poll, late.Poll);
    }
}

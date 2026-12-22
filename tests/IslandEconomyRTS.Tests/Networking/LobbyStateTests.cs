using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>DD-079 lobby rules without a transport: saved-match seats, seat assignment and save continuation.</summary>
public class LobbyStateTests
{
    private static GameSimulation SavedMatch()
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        config.Slots[0].SteamId = 11;
        config.Slots[0].Name = "Ann";
        config.Slots[1].SteamId = 22;
        config.Slots[1].Name = "Bob";
        return MatchFactory.Create(TestUtil.Content, config);
    }

    [Fact]
    public void Save_lobby_seats_the_saved_owner_by_steam_id_then_by_name()
    {
        var sim = SavedMatch();
        var lobby = LobbyState.ForSave(sim.State, "Bob", hostSteamId: 22);
        Assert.True(lobby.IsSave);
        Assert.Equal(1, lobby.Host.SlotIndex);

        var ann = lobby.AddMember("ann", 0, 5);
        Assert.Equal(0, ann.SlotIndex);
        Assert.Throws<InvalidOperationException>(() => lobby.SetConfig(sim.State.Match));
    }

    [Fact]
    public void Placeholder_seat_goes_back_to_the_saved_owner_when_they_join()
    {
        var sim = SavedMatch();
        var lobby = LobbyState.ForSave(sim.State, "Host", hostSteamId: 0);
        Assert.Equal(0, lobby.Host.SlotIndex); // no match: first free slot as placeholder
        var carl = lobby.AddMember("Carl", 0, 5);
        Assert.Equal(1, carl.SlotIndex);

        var bob = lobby.AddMember("Bob", 22, 6);
        Assert.Equal(1, bob.SlotIndex);
        Assert.True(carl.IsSpectator);

        // A member who chose its slot keeps it.
        Assert.Null(lobby.TakeSlot(lobby.HostMemberId, 0));
        var ann = lobby.AddMember("Ann", 11, 7);
        Assert.Equal(0, lobby.Host.SlotIndex);
        Assert.True(ann.IsSpectator);
    }

    [Fact]
    public void Defeated_saved_players_cannot_be_chosen()
    {
        var sim = SavedMatch();
        sim.State.Players[2].IsDefeated = true;
        var lobby = LobbyState.ForSave(sim.State, "Ann", hostSteamId: 11);
        Assert.False(lobby.IsPlayerSlot(1));
        Assert.NotNull(lobby.TakeSlot(lobby.AddMember("Bob", 22, 5).MemberId, 1));
    }

    [Fact]
    public void Seats_from_the_lobby_take_over_the_saved_players_and_survive_save_and_load()
    {
        var sim = SavedMatch();
        var lobby = LobbyState.ForSave(sim.State, "Dora", hostSteamId: 0);
        var eve = lobby.AddMember("Eve", 0, 5);
        Assert.Equal((0, 1), (lobby.Host.SlotIndex, eve.SlotIndex));
        Assert.True(lobby.LeaveSlot(eve.MemberId));
        Assert.Null(lobby.TakeSlot(lobby.HostMemberId, 1));
        Assert.Null(lobby.TakeSlot(eve.MemberId, 0));

        var plan = lobby.BuildStart();
        Assert.Equal(2, plan.HostPlayerId);
        Assert.Equal(1, plan.PlayerByMember[eve.MemberId]);
        SeatAssignment.Apply(sim.State, plan.SeatsByPlayer, plan.HostPlayerId);
        Assert.Equal(("Eve", (ulong?)null), (sim.State.Players[1].Name, sim.State.Players[1].SteamId));
        Assert.Equal("Dora", sim.State.Match.Slots[1].Name);
        Assert.Equal(2, sim.State.Match.HostPlayerId);

        sim.Tick();
        using var ms = new MemoryStream();
        SaveGameSerializer.Write(ms, SaveGameSerializer.CreateHeader(sim.State, "t", DateTime.UnixEpoch), sim.State);
        ms.Position = 0;
        var restored = SaveGameSerializer.Read(ms, TestUtil.Content).State;
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(restored));
        Assert.Equal(2, restored.Match.HostPlayerId);
    }

    [Fact]
    public void Seat_assignment_rejects_an_unseated_host()
    {
        var sim = SavedMatch();
        Assert.Throws<ArgumentException>(() => SeatAssignment.Apply(sim.State, new Dictionary<int, PlayerSeat>(), 1));
    }

    [Fact]
    public void Max_connections_never_drop_below_the_current_members()
    {
        var lobby = new LobbyState(TestUtil.TwoHumans(multiplayer: true), "Host", maxConnections: 8);
        lobby.AddMember("A", 0, 1);
        lobby.AddMember("B", 0, 2);
        lobby.SetMaxConnections(2);
        Assert.Equal(3, lobby.MaxConnections);
        lobby.SetMaxConnections(99);
        Assert.Equal(ProtocolConstants.MaxConnections, lobby.MaxConnections);
    }

    [Fact]
    public void Host_must_hold_a_slot_to_start()
    {
        var lobby = new LobbyState(TestUtil.TwoHumans(multiplayer: true), "Host");
        lobby.LeaveSlot(lobby.HostMemberId);
        Assert.NotNull(lobby.StartBlocker());
        Assert.Throws<InvalidOperationException>(() => lobby.BuildStart());
    }

    [Fact]
    public void Ready_needs_a_seat_and_resets_on_slot_change_but_not_on_settings_change()
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        config.Slots[1].Kind = SlotKind.Human;
        var lobby = new LobbyState(config, "Host");
        var a = lobby.AddMember("A", 0, 1);
        var b = lobby.AddMember("B", 0, 2);
        Assert.True(b.IsSpectator);
        Assert.NotNull(lobby.SetReady(b.MemberId, true));
        Assert.Equal([a.MemberId], lobby.NotReadyMembers().Select(m => m.MemberId));

        var version = lobby.Version;
        Assert.Null(lobby.SetReady(a.MemberId, true));
        Assert.True(a.IsReady);
        Assert.NotEqual(version, lobby.Version);
        Assert.Empty(lobby.NotReadyMembers());
        Assert.True(lobby.ToMessage().Members.Single(m => m.MemberId == a.MemberId).IsReady);
        Assert.True(lobby.ToMessage().Members.Single(m => m.MemberId == lobby.HostMemberId).IsReady);

        var changed = LobbyState.Clone(lobby.Config);
        changed.PeacefulMode = !changed.PeacefulMode;
        lobby.SetConfig(changed);
        Assert.True(a.IsReady);

        Assert.True(lobby.LeaveSlot(a.MemberId));
        Assert.False(a.IsReady);
        Assert.Equal(1, b.SlotIndex);
        Assert.False(b.IsReady);
        Assert.NotNull(lobby.TakeSlot(a.MemberId, 1));
    }

    [Fact]
    public void Guests_pick_a_free_colour_for_their_own_slot_only()
    {
        var config = TestUtil.TwoHumans(multiplayer: true);
        config.Slots[0].Color = MatchConfigs.PlayerColors[0];
        config.Slots[1].Color = MatchConfigs.PlayerColors[1];
        var lobby = new LobbyState(config, "Host");
        var a = lobby.AddMember("A", 0, 1);
        var spectator = lobby.AddMember("S", 0, 2);
        var hostColor = Array.IndexOf(MatchConfigs.PlayerColors, lobby.Config.Slots[0].Color);
        var free = Enumerable.Range(0, MatchConfigs.PlayerColors.Length)
            .First(i => !lobby.Config.Slots.Any(s => s.Color == MatchConfigs.PlayerColors[i]));

        Assert.NotNull(lobby.SetColor(a.MemberId, hostColor));
        Assert.NotNull(lobby.SetColor(spectator.MemberId, free));
        Assert.NotNull(lobby.SetColor(a.MemberId, MatchConfigs.PlayerColors.Length));
        Assert.NotNull(lobby.SetColor(a.MemberId, -1));

        Assert.Null(lobby.SetColor(a.MemberId, free));
        Assert.Equal(MatchConfigs.PlayerColors[free], lobby.Config.Slots.Single(s => s.SlotIndex == a.SlotIndex).Color);
        Assert.True(lobby.ColorTaken(0, MatchConfigs.PlayerColors[free]));
        Assert.False(lobby.ColorTaken(a.SlotIndex, MatchConfigs.PlayerColors[free]));
        Assert.Equal(MatchConfigs.PlayerColors[free], lobby.BuildStart().Config.Slots.Single(s => s.SlotIndex == a.SlotIndex).Color);
    }

    [Fact]
    public void Saved_match_colours_are_locked()
    {
        var sim = SavedMatch();
        var lobby = LobbyState.ForSave(sim.State, "Ann", hostSteamId: 11);
        var bob = lobby.AddMember("Bob", 22, 5);
        Assert.NotNull(lobby.SetColor(bob.MemberId, MatchConfigs.PlayerColors.Length - 1));
    }
}

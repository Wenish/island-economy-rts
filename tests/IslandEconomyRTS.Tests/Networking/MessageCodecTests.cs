using System.Buffers.Binary;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Networking;

public class MessageCodecTests
{
    private static NetMessage[] Samples() =>
    [
        new HelloMessage("0.0.1", "abc123", "Jöns"),
        new WelcomeMessage(2, 1, "0.0.1", 5),
        new RejectMessage(RejectReason.ContentMismatch, "data differs", ProtocolConstants.ProtocolVersion),
        new CommandMessage(7, CommandSerializer.SerializeToUtf8(new SetGameSpeedCommand(2))),
        new CommandAckMessage(7, false, CommandRejectReason.NotAuthorized, "only the host"),
        new SnapshotMessage(1234, 9, 2, [1, 2, 3, 4, 5]),
        new ReplayMessage(1235, 10, 2, [new ReplayCommand(2, [1, 2]), new ReplayCommand(1, [3])], new byte[32]) { ChecksumPart = 3, ChecksumParts = 10 },
        new ReplayMessage(1235, 11, 0, [], []),
        new ResyncRequestMessage(),
        new EventsMessage([
            new SimEvent(10, SimEventType.GameSpeedChanged, 1) { Value = 2 },
            new SimEvent(11, SimEventType.CommandRejected, 2) { Reason = CommandRejectReason.InvalidArgument, Message = "x", CommandType = "SetGameSpeedCommand", CommandSequence = 3 },
        ]),
        new PingMessage(123456789),
        new PongMessage(987654321),
        new DisconnectMessage(DisconnectReason.Kicked, "bye"),
        new HelloMessage("0.0.1", "abc123", "Jöns", Enumerable.Range(1, 16).Select(i => (byte)i).ToArray()),
        new WelcomeMessage(2, 1, "0.0.1", 0, new byte[16]),
        new ChatSendMessage(ChatChannel.Private, 3, "hallo ä"),
        new ChatMessage(2, ChatChannel.Team, 0, "go west"),
        new ChatMessage(0, ChatChannel.All, 0, "Jonas lost connection"),
        new SessionStatusMessage([new PresenceEntry(1, "Host", PresenceState.Connected, 0), new PresenceEntry(2, "Jöns", PresenceState.Reconnecting, 42)], true, 75),
        new SessionStatusMessage([], false, 0),
        new WelcomeMessage(0, 1, "0.0.1", 0, [], 1003),
        new LobbyWelcomeMessage(1002, "0.0.1"),
        new LobbyStateMessage([new LobbyMemberEntry(1000, "Host", 0, 0, true), new LobbyMemberEntry(1001, "Jöns", -1, 33)], 1000, 6, false, "{\"mapId\":\"x\"}"u8.ToArray(), "Jöns' archipelago"),
        new LobbyStateMessage([], 1000, 2, true, []),
        new LobbyActionMessage(LobbyActionKind.TakeSlot, 3),
        new LobbyActionMessage(LobbyActionKind.LeaveSlot, -1),
        new LobbyActionMessage(LobbyActionKind.SetReady, 1),
        new LobbyActionMessage(LobbyActionKind.SetColor, 9),
    ];

    public static TheoryData<NetMessage> AllMessages() => new(Samples());

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void Every_message_type_round_trips(NetMessage message)
    {
        var bytes = MessageCodec.Encode(message);
        var result = MessageCodec.TryDecode(bytes);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(message.Type, result.Message!.Type);
        Assert.Equal(bytes, MessageCodec.Encode(result.Message));
    }

    [Fact]
    public void Events_round_trip_field_by_field()
    {
        var e = new SimEvent(11, SimEventType.CommandRejected, 2)
        {
            EntityId = 44, Reason = CommandRejectReason.NotOwner, Message = null, CommandType = "PlaceBuilding", CommandSequence = 3, Value = -5,
        };
        var decoded = (EventsMessage)MessageCodec.TryDecode(MessageCodec.Encode(new EventsMessage([e]))).Message!;
        Assert.Equal(e, Assert.Single(decoded.Events));
    }

    [Fact]
    public void Chat_status_and_tokens_round_trip_field_by_field()
    {
        var token = Enumerable.Range(10, 16).Select(i => (byte)i).ToArray();
        var hello = (HelloMessage)MessageCodec.TryDecode(MessageCodec.Encode(new HelloMessage("v", "h", "n", token))).Message!;
        Assert.Equal(token, hello.ReconnectToken);
        var welcome = (WelcomeMessage)MessageCodec.TryDecode(MessageCodec.Encode(new WelcomeMessage(3, 1, "v", 5))).Message!;
        Assert.Empty(welcome.ReconnectToken!);

        var chat = (ChatMessage)MessageCodec.TryDecode(MessageCodec.Encode(new ChatMessage(4, ChatChannel.Private, 2, "psst"))).Message!;
        Assert.Equal(new ChatMessage(4, ChatChannel.Private, 2, "psst"), chat);

        var status = (SessionStatusMessage)MessageCodec.TryDecode(MessageCodec.Encode(
            new SessionStatusMessage([new PresenceEntry(2, "B", PresenceState.Away, 17)], true, 9))).Message!;
        Assert.True(status.HoldingForReconnect);
        Assert.Equal(9, status.SecondsRemaining);
        Assert.Equal(new PresenceEntry(2, "B", PresenceState.Away, 17), Assert.Single(status.Entries));
    }

    [Fact]
    public void Lobby_messages_round_trip_field_by_field()
    {
        var welcome = (WelcomeMessage)MessageCodec.TryDecode(MessageCodec.Encode(new WelcomeMessage(0, 2, "v", 0, null, 1004))).Message!;
        Assert.Equal(0, welcome.PlayerId);
        Assert.Equal(1004, welcome.MemberId);

        var config = "{\"seed\":7}"u8.ToArray();
        var state = (LobbyStateMessage)MessageCodec.TryDecode(MessageCodec.Encode(
            new LobbyStateMessage([new LobbyMemberEntry(1001, "Ann", 2, 15)], 1000, 9, true, config))).Message!;
        Assert.Equal(new LobbyMemberEntry(1001, "Ann", 2, 15), Assert.Single(state.Members));
        Assert.Equal(1000, state.HostMemberId);
        Assert.Equal(9, state.MaxConnections);
        Assert.True(state.IsSave);
        Assert.Equal(config, state.ConfigJson);
        Assert.Equal("", state.LobbyName);

        var named = (LobbyStateMessage)MessageCodec.TryDecode(MessageCodec.Encode(
            new LobbyStateMessage([], 1000, 4, false, config, "Friday archipelago"))).Message!;
        Assert.Equal("Friday archipelago", named.LobbyName);

        var action = (LobbyActionMessage)MessageCodec.TryDecode(MessageCodec.Encode(new LobbyActionMessage(LobbyActionKind.TakeSlot, 4))).Message!;
        Assert.Equal(new LobbyActionMessage(LobbyActionKind.TakeSlot, 4), action);
    }

    [Fact]
    public void Oversized_lobby_member_lists_and_configs_are_refused()
    {
        var members = Enumerable.Range(0, ProtocolConstants.MaxConnections + 1).Select(i => new LobbyMemberEntry(1000 + i, "m", -1, 0)).ToArray();
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(new LobbyStateMessage(members, 1000, 16, false, [])));
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(
            new LobbyStateMessage([], 1000, 16, false, new byte[ProtocolConstants.MaxLobbyConfigBytes + 1])));
    }

    [Fact]
    public void Oversized_tokens_and_status_lists_are_refused()
    {
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(new HelloMessage("v", "h", "n", new byte[17])));
        var entries = Enumerable.Range(1, ProtocolConstants.MaxStatusEntries + 1).Select(i => new PresenceEntry(i, "p", PresenceState.Connected, 0)).ToArray();
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(new SessionStatusMessage(entries, false, 0)));
    }

    [Fact]
    public void Command_payload_round_trips_through_command_serializer()
    {
        var bytes = MessageCodec.Encode(new CommandMessage(1, CommandSerializer.SerializeToUtf8(new SetGameSpeedCommand(4))));
        var decoded = (CommandMessage)MessageCodec.TryDecode(bytes).Message!;
        Assert.Equal(new SetGameSpeedCommand(4), CommandSerializer.Deserialize(decoded.CommandJson));
    }

    [Fact]
    public void Snapshot_of_real_state_round_trips()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.RunTicks(10);
        var payload = SaveGameSerializer.SerializeState(sim.State);
        var bytes = MessageCodec.Encode(new SnapshotMessage(sim.CurrentTick, 1, (byte)sim.State.Speed, payload));

        var decoded = (SnapshotMessage)MessageCodec.TryDecode(bytes).Message!;
        var state = SaveGameSerializer.DeserializeState(decoded.StatePayload);

        Assert.Equal(sim.CurrentTick, decoded.Tick);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(state));
    }

    [Fact]
    public void Snapshot_round_trips_land_units_and_embarked_troops()
    {
        var sim = ScenarioCatalog.Build(TestUtil.Content, "military");
        var units = sim.State.Units.Values.Where(u => u.OwnerId == 1).Select(u => u.Id).OrderBy(i => i).ToList();
        var transport = sim.State.Ships.Values.Single(s => s.OwnerId == 1 && s.DefId == ScenarioCatalog.MilitaryTransport);
        Sea.Ok(sim, 1, new EmbarkUnitsCommand(units, transport.Id));
        Assert.True(Sea.RunUntil(sim, () => transport.EmbarkedCount > 0 && transport.EmbarkedCount < units.Count,
            SimTime.SecondsToTicks(120)));

        var payload = SaveGameSerializer.SerializeState(sim.State);
        var bytes = MessageCodec.Encode(new SnapshotMessage(sim.CurrentTick, 1, (byte)sim.State.Speed, payload));
        var state = SaveGameSerializer.DeserializeState(((SnapshotMessage)MessageCodec.TryDecode(bytes).Message!).StatePayload);

        Assert.Equal(sim.State.Units.Keys, state.Units.Keys);
        Assert.Equal(transport.EmbarkedUnitIds, state.Ships[transport.Id].EmbarkedUnitIds);
        Assert.All(transport.EmbarkedUnitIds!, id => Assert.Equal(transport.Id, state.Units[id].EmbarkedShipId));
        Assert.Contains(state.Units.Values, u => u.OwnerId == 1 && u.IsOnLand && u.Orders.Count > 0);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(state));
    }

    [Fact]
    public void Replay_limits_are_enforced_in_both_directions()
    {
        var command = new ReplayCommand(1, [1]);
        var max = new ReplayMessage(12, 3, 1, Enumerable.Repeat(command, ProtocolConstants.MaxReplayCommands).ToArray(), []);
        Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(max)).Ok);
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(max with { Commands = [.. max.Commands, command] }));
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(max with { Checksum = new byte[31] }));
        Assert.Throws<ArgumentException>(() => MessageCodec.Encode(max with
        {
            Commands = [new ReplayCommand(1, new byte[ProtocolConstants.MaxCommandBytes + 1])]
        }));

        const int countOffset = ProtocolConstants.HeaderSize + 8 + 4 + 1;
        var bytes = MessageCodec.Encode(max);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(countOffset), ProtocolConstants.MaxReplayCommands + 1);
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(bytes).Status);

        bytes = MessageCodec.Encode(max with { Commands = [command] });
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(countOffset + 2 + 4), ProtocolConstants.MaxCommandBytes + 1);
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(bytes).Status);

        bytes = MessageCodec.Encode(max with { Commands = [] });
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(countOffset + 2), 1);
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode([.. bytes, 0]).Status);
    }

    [Fact]
    public void Snapshot_fallback_flag_is_explicit_and_validated()
    {
        var message = new SnapshotMessage(123, 1, 2, [4]) { Fallback = true };
        var bytes = MessageCodec.Encode(message);
        Assert.True(Assert.IsType<SnapshotMessage>(MessageCodec.TryDecode(bytes).Message).Fallback);
        bytes[^1] = 2;
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(bytes).Status);
        Assert.Equal(DecodeStatus.VersionMismatch, MessageCodec.TryDecode(MessageCodec.Encode(message, 2)).Status);
    }

    [Fact]
    public void Wrong_magic_is_rejected()
    {
        var bytes = MessageCodec.Encode(new PingMessage(1));
        bytes[0] ^= 0xFF;
        Assert.Equal(DecodeStatus.BadMagic, MessageCodec.TryDecode(bytes).Status);
    }

    [Fact]
    public void Other_protocol_version_is_rejected_but_reject_message_stays_readable()
    {
        var hello = MessageCodec.TryDecode(MessageCodec.Encode(new HelloMessage("0.0.1", "h", "p"), 999));
        Assert.Equal(DecodeStatus.VersionMismatch, hello.Status);
        Assert.Equal(999, hello.RemoteVersion);

        var reject = MessageCodec.TryDecode(MessageCodec.Encode(new RejectMessage(RejectReason.ProtocolMismatch, "old", 999), 999));
        Assert.True(reject.Ok);
        Assert.Equal(RejectReason.ProtocolMismatch, ((RejectMessage)reject.Message!).Reason);
    }

    [Fact]
    public void Every_truncation_is_rejected_without_throwing()
    {
        foreach (var message in Samples())
        {
            var bytes = MessageCodec.Encode(message);
            for (var length = 0; length < bytes.Length; length++)
                Assert.False(MessageCodec.TryDecode(bytes.AsSpan(0, length)).Ok, $"{message.Type} truncated to {length}");
        }
    }

    [Fact]
    public void Oversized_length_fields_are_rejected_before_allocating()
    {
        var bytes = MessageCodec.Encode(new SnapshotMessage(1, 1, 1, [1, 2, 3]));
        // Blob length field follows header + tick (8) + sequence (4) + speed (1).
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(ProtocolConstants.HeaderSize + 13), int.MaxValue);
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(bytes).Status);

        var command = MessageCodec.Encode(new CommandMessage(1, [1]));
        BinaryPrimitives.WriteInt32LittleEndian(command.AsSpan(ProtocolConstants.HeaderSize + 4), ProtocolConstants.MaxCommandBytes + 1);
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(command).Status);

        var events = MessageCodec.Encode(new EventsMessage([]));
        BinaryPrimitives.WriteUInt16LittleEndian(events.AsSpan(ProtocolConstants.HeaderSize), ushort.MaxValue);
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(events).Status);
    }

    [Fact]
    public void Trailing_bytes_and_unknown_types_are_rejected()
    {
        var bytes = MessageCodec.Encode(new PingMessage(5)).Append((byte)0).ToArray();
        Assert.Equal(DecodeStatus.Malformed, MessageCodec.TryDecode(bytes).Status);

        var unknown = MessageCodec.Encode(new PingMessage(5));
        unknown[6] = 200;
        Assert.Equal(DecodeStatus.UnknownType, MessageCodec.TryDecode(unknown).Status);
    }

    [Fact]
    public void Random_garbage_never_throws()
    {
        var rng = new Random(1234);
        var template = MessageCodec.Encode(new HelloMessage("0.0.1", "hash", "name"));
        for (var i = 0; i < 2000; i++)
        {
            var bytes = (byte[])template.Clone();
            // Keep the header valid half of the time so the body parser is exercised.
            var start = i % 2 == 0 ? ProtocolConstants.HeaderSize : 0;
            for (var j = 0; j < 3; j++) bytes[rng.Next(start, bytes.Length)] = (byte)rng.Next(256);
            _ = MessageCodec.TryDecode(bytes.AsSpan(0, rng.Next(bytes.Length + 1)));
        }
    }
}

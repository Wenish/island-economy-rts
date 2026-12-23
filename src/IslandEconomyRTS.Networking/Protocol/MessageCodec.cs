using System.Buffers.Binary;
using System.Text;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Networking;

public enum DecodeStatus
{
    Ok,
    TooShort,
    TooLarge,
    BadMagic,
    VersionMismatch,
    UnknownType,
    Malformed,
}

/// <summary>Result of <see cref="MessageCodec.TryDecode"/>. <see cref="RemoteVersion"/> is set whenever the
/// header could be read (also on <see cref="DecodeStatus.VersionMismatch"/>).</summary>
public readonly record struct DecodeResult(DecodeStatus Status, NetMessage? Message, ushort RemoteVersion, string? Error)
{
    public bool Ok => Status == DecodeStatus.Ok;
}

/// <summary>Explicit little-endian binary encoding: header (magic u32, version u16, type u8) followed by
/// the message fields in a fixed order. Strings: u16 byte length + UTF-8. Blobs: i32 length + bytes.
/// The decoder checks every length against the remaining bytes and the protocol limits before
/// allocating and never throws for malformed input.</summary>
public static class MessageCodec
{
    public static byte[] Encode(NetMessage message) => Encode(message, ProtocolConstants.ProtocolVersion);

    /// <summary>Encodes with an explicit header version (tests use this to simulate old/new peers).</summary>
    public static byte[] Encode(NetMessage message, ushort protocolVersion)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var ms = new MemoryStream(64);
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(ProtocolConstants.Magic);
            w.Write(protocolVersion);
            w.Write((byte)message.Type);
            switch (message)
            {
                case HelloMessage m:
                    WriteString(w, m.GameVersion);
                    WriteString(w, m.ContentHash);
                    WriteString(w, m.PlayerName);
                    WriteToken(w, m.ReconnectToken);
                    break;
                case WelcomeMessage m:
                    w.Write(m.PlayerId);
                    w.Write(m.HostPlayerId);
                    WriteString(w, m.HostGameVersion);
                    w.Write(m.SnapshotIntervalTicks);
                    WriteToken(w, m.ReconnectToken);
                    w.Write(m.MemberId);
                    break;
                case RejectMessage m:
                    w.Write((byte)m.Reason);
                    WriteString(w, m.Detail);
                    w.Write(m.HostProtocolVersion);
                    break;
                case CommandMessage m:
                    if (m.CommandJson.Length > ProtocolConstants.MaxCommandBytes)
                        throw new ArgumentException($"Command payload exceeds {ProtocolConstants.MaxCommandBytes} bytes.");
                    w.Write(m.ClientSequence);
                    WriteBlob(w, m.CommandJson);
                    break;
                case CommandAckMessage m:
                    w.Write(m.ClientSequence);
                    w.Write(m.Success);
                    w.Write((ushort)m.Reason);
                    WriteString(w, m.Detail);
                    break;
                case SnapshotMessage m:
                    w.Write(m.Tick);
                    w.Write(m.Sequence);
                    w.Write(m.Speed);
                    WriteBlob(w, m.StatePayload);
                    w.Write(m.Fallback);
                    break;
                case ReplayMessage m:
                    if (m.Commands.Length > ProtocolConstants.MaxReplayCommands)
                        throw new ArgumentException($"At most {ProtocolConstants.MaxReplayCommands} commands per replay.");
                    if (m.Checksum.Length is not (0 or 32))
                        throw new ArgumentException("Replay checksum must be empty or 32 bytes.");
                    w.Write(m.Tick);
                    w.Write(m.Sequence);
                    w.Write(m.Speed);
                    w.Write((ushort)m.Commands.Length);
                    foreach (var command in m.Commands)
                    {
                        if (command.CommandJson.Length > ProtocolConstants.MaxCommandBytes)
                            throw new ArgumentException($"Command payload exceeds {ProtocolConstants.MaxCommandBytes} bytes.");
                        w.Write(command.PlayerId);
                        WriteBlob(w, command.CommandJson);
                    }
                    WriteBlob(w, m.Checksum);
                    w.Write(m.ChecksumPart);
                    w.Write(m.ChecksumParts);
                    break;
                case ResyncRequestMessage:
                    break;
                case EventsMessage m:
                    if (m.Events.Count > ProtocolConstants.MaxEventsPerMessage)
                        throw new ArgumentException($"At most {ProtocolConstants.MaxEventsPerMessage} events per message.");
                    w.Write((ushort)m.Events.Count);
                    foreach (var e in m.Events) WriteEvent(w, e);
                    break;
                case PingMessage m:
                    w.Write(m.Timestamp);
                    break;
                case PongMessage m:
                    w.Write(m.Timestamp);
                    break;
                case DisconnectMessage m:
                    w.Write((byte)m.Reason);
                    WriteString(w, m.Detail);
                    break;
                case ChatSendMessage m:
                    w.Write((byte)m.Channel);
                    w.Write(m.TargetPlayerId);
                    WriteString(w, m.Text);
                    break;
                case ChatMessage m:
                    w.Write(m.SenderPlayerId);
                    w.Write((byte)m.Channel);
                    w.Write(m.TargetPlayerId);
                    WriteString(w, m.Text);
                    break;
                case SessionStatusMessage m:
                    if (m.Entries.Count > ProtocolConstants.MaxStatusEntries)
                        throw new ArgumentException($"At most {ProtocolConstants.MaxStatusEntries} status entries.");
                    w.Write(m.HoldingForReconnect);
                    w.Write(m.SecondsRemaining);
                    w.Write((byte)m.Entries.Count);
                    foreach (var e in m.Entries)
                    {
                        w.Write(e.PlayerId);
                        WriteString(w, e.Name);
                        w.Write((byte)e.State);
                        w.Write(e.RttMs);
                    }
                    break;
                case LobbyWelcomeMessage m:
                    w.Write(m.MemberId);
                    WriteString(w, m.HostGameVersion);
                    break;
                case LobbyStateMessage m:
                    if (m.Members.Count > ProtocolConstants.MaxConnections)
                        throw new ArgumentException($"At most {ProtocolConstants.MaxConnections} lobby members.");
                    if (m.ConfigJson.Length > ProtocolConstants.MaxLobbyConfigBytes)
                        throw new ArgumentException($"Lobby config exceeds {ProtocolConstants.MaxLobbyConfigBytes} bytes.");
                    w.Write(m.HostMemberId);
                    w.Write(m.MaxConnections);
                    w.Write(m.IsSave);
                    w.Write((byte)m.Members.Count);
                    foreach (var e in m.Members)
                    {
                        w.Write(e.MemberId);
                        WriteString(w, e.Name);
                        w.Write(e.SlotIndex);
                        w.Write(e.RttMs);
                        w.Write(e.IsReady);
                    }
                    WriteBlob(w, m.ConfigJson);
                    WriteString(w, m.LobbyName);
                    break;
                case LobbyActionMessage m:
                    w.Write((byte)m.Kind);
                    w.Write(m.SlotIndex);
                    break;
                default:
                    throw new ArgumentException($"Unsupported message {message.GetType().Name}.");
            }
        }
        if (ms.Length > ProtocolConstants.MaxMessageBytes)
            throw new ArgumentException($"Message exceeds {ProtocolConstants.MaxMessageBytes} bytes.");
        return ms.ToArray();
    }

    /// <summary>Decodes one message. Never throws for malformed input. A <see cref="RejectMessage"/> is
    /// decoded even if the header version differs (its layout is frozen).</summary>
    public static DecodeResult TryDecode(ReadOnlySpan<byte> data)
    {
        if (data.Length < ProtocolConstants.HeaderSize) return new(DecodeStatus.TooShort, null, 0, "shorter than header");
        if (data.Length > ProtocolConstants.MaxMessageBytes) return new(DecodeStatus.TooLarge, null, 0, "message too large");
        if (BinaryPrimitives.ReadUInt32LittleEndian(data) != ProtocolConstants.Magic) return new(DecodeStatus.BadMagic, null, 0, "bad magic");
        var version = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
        var type = (MessageType)data[6];
        if (version != ProtocolConstants.ProtocolVersion && type != MessageType.Reject)
            return new(DecodeStatus.VersionMismatch, null, version, $"protocol version {version}, expected {ProtocolConstants.ProtocolVersion}");

        var r = new SpanReader(data[ProtocolConstants.HeaderSize..]);
        NetMessage? message = type switch
        {
            MessageType.Hello => new HelloMessage(r.String(), r.String(), r.String(), r.Blob(ProtocolConstants.ReconnectTokenBytes)),
            MessageType.Welcome => new WelcomeMessage(r.Int32(), r.Int32(), r.String(), r.Int32(), r.Blob(ProtocolConstants.ReconnectTokenBytes), r.Int32()),
            MessageType.Reject => new RejectMessage((RejectReason)r.Byte(), r.String(), r.UInt16()),
            MessageType.Command => new CommandMessage(r.UInt32(), r.Blob(ProtocolConstants.MaxCommandBytes)),
            MessageType.CommandAck => new CommandAckMessage(r.UInt32(), r.Bool(), (CommandRejectReason)r.UInt16(), r.String()),
            MessageType.Snapshot => new SnapshotMessage(r.Int64(), r.UInt32(), r.Byte(), r.Blob(ProtocolConstants.MaxMessageBytes)) { Fallback = r.Bool() },
            MessageType.Replay => ReadReplay(ref r),
            MessageType.ResyncRequest => new ResyncRequestMessage(),
            MessageType.Events => ReadEvents(ref r),
            MessageType.Ping => new PingMessage(r.UInt64()),
            MessageType.Pong => new PongMessage(r.UInt64()),
            MessageType.Disconnect => new DisconnectMessage((DisconnectReason)r.Byte(), r.String()),
            MessageType.ChatSend => new ChatSendMessage((ChatChannel)r.Byte(), r.Int32(), r.String()),
            MessageType.Chat => new ChatMessage(r.Int32(), (ChatChannel)r.Byte(), r.Int32(), r.String()),
            MessageType.SessionStatus => ReadStatus(ref r),
            MessageType.LobbyWelcome => new LobbyWelcomeMessage(r.Int32(), r.String()),
            MessageType.LobbyState => ReadLobbyState(ref r),
            MessageType.LobbyAction => new LobbyActionMessage((LobbyActionKind)r.Byte(), r.Int32()),
            _ => null,
        };
        if (message is null && r.Error is null) return new(DecodeStatus.UnknownType, null, version, $"unknown message type {(byte)type}");
        if (r.Error is not null) return new(DecodeStatus.Malformed, null, version, r.Error);
        if (!r.AtEnd) return new(DecodeStatus.Malformed, null, version, "trailing bytes");
        return new(DecodeStatus.Ok, message, version, null);
    }

    private static ReplayMessage? ReadReplay(ref SpanReader r)
    {
        var tick = r.Int64();
        var sequence = r.UInt32();
        var speed = r.Byte();
        int count = r.UInt16();
        // At minimum, each command has a player id and blob length, followed by the checksum length and part.
        if (count > ProtocolConstants.MaxReplayCommands || r.Remaining < count * 8 + 6)
        {
            r.Fail("invalid replay command count");
            return null;
        }
        var commands = new ReplayCommand[count];
        for (int i = 0; i < count && r.Error is null; i++)
            commands[i] = new ReplayCommand(r.Int32(), r.Blob(ProtocolConstants.MaxCommandBytes));
        var checksum = r.Blob(32);
        if (checksum.Length is not (0 or 32)) r.Fail("invalid replay checksum length");
        var (part, parts) = (r.Byte(), r.Byte());
        if (r.Error is null && part >= parts) r.Fail("invalid replay checksum part");
        return r.Error is null ? new ReplayMessage(tick, sequence, speed, commands, checksum) { ChecksumPart = part, ChecksumParts = parts } : null;
    }

    private static EventsMessage? ReadEvents(ref SpanReader r)
    {
        int count = r.UInt16();
        if (count > ProtocolConstants.MaxEventsPerMessage)
        {
            r.Fail("too many events");
            return null;
        }
        var list = new List<SimEvent>(Math.Min(count, 64));
        for (var i = 0; i < count && r.Error is null; i++)
        {
            var tick = r.Int64();
            var type = (SimEventType)r.Byte();
            var playerId = r.Int32();
            list.Add(new SimEvent(tick, type, playerId)
            {
                EntityId = r.Int32(),
                Reason = (CommandRejectReason)r.UInt16(),
                Message = r.NullableString(),
                CommandType = r.NullableString(),
                CommandSequence = r.Int64(),
                Value = r.Int64(),
            });
        }
        return r.Error is null ? new EventsMessage(list) : null;
    }

    private static SessionStatusMessage? ReadStatus(ref SpanReader r)
    {
        var holding = r.Bool();
        var seconds = r.Int32();
        int count = r.Byte();
        if (count > ProtocolConstants.MaxStatusEntries)
        {
            r.Fail("too many status entries");
            return null;
        }
        var entries = new List<PresenceEntry>(count);
        for (var i = 0; i < count && r.Error is null; i++)
            entries.Add(new PresenceEntry(r.Int32(), r.String(), (PresenceState)r.Byte(), r.Int32()));
        return r.Error is null ? new SessionStatusMessage(entries, holding, seconds) : null;
    }

    private static LobbyStateMessage? ReadLobbyState(ref SpanReader r)
    {
        var host = r.Int32();
        var max = r.Int32();
        var isSave = r.Bool();
        int count = r.Byte();
        if (count > ProtocolConstants.MaxConnections)
        {
            r.Fail("too many lobby members");
            return null;
        }
        var members = new List<LobbyMemberEntry>(count);
        for (var i = 0; i < count && r.Error is null; i++)
            members.Add(new LobbyMemberEntry(r.Int32(), r.String(), r.Int32(), r.Int32(), r.Bool()));
        var config = r.Blob(ProtocolConstants.MaxLobbyConfigBytes);
        var name = r.String();
        return r.Error is null ? new LobbyStateMessage(members, host, max, isSave, config, name) : null;
    }

    private static void WriteToken(BinaryWriter w, byte[]? token)
    {
        token ??= [];
        if (token.Length > ProtocolConstants.ReconnectTokenBytes)
            throw new ArgumentException($"Reconnect token exceeds {ProtocolConstants.ReconnectTokenBytes} bytes.");
        WriteBlob(w, token);
    }

    private static void WriteEvent(BinaryWriter w, SimEvent e)
    {
        w.Write(e.Tick);
        w.Write((byte)e.Type);
        w.Write(e.PlayerId);
        w.Write(e.EntityId);
        w.Write((ushort)e.Reason);
        WriteNullableString(w, e.Message);
        WriteNullableString(w, e.CommandType);
        w.Write(e.CommandSequence);
        w.Write(e.Value);
    }

    private static void WriteString(BinaryWriter w, string? value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? "");
        if (bytes.Length > ProtocolConstants.MaxStringBytes)
            throw new ArgumentException($"String exceeds {ProtocolConstants.MaxStringBytes} bytes.");
        w.Write((ushort)bytes.Length);
        w.Write(bytes);
    }

    private static void WriteNullableString(BinaryWriter w, string? value)
    {
        w.Write(value is not null);
        if (value is not null) WriteString(w, value);
    }

    private static void WriteBlob(BinaryWriter w, byte[] data)
    {
        w.Write(data.Length);
        w.Write(data);
    }

    /// <summary>Bounds-checked reader. On the first error it records <see cref="Error"/> and returns
    /// defaults from then on, so decoding never throws.</summary>
    private ref struct SpanReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _pos;

        public string? Error { get; private set; }
        public readonly int Remaining => _data.Length - _pos;
        public readonly bool AtEnd => _pos == _data.Length;

        public void Fail(string error) => Error ??= error;

        private ReadOnlySpan<byte> Take(int count)
        {
            if (Error is not null) return default;
            if (count < 0 || _data.Length - _pos < count)
            {
                Fail("truncated");
                return default;
            }
            var span = _data.Slice(_pos, count);
            _pos += count;
            return span;
        }

        public byte Byte()
        {
            var s = Take(1);
            return s.IsEmpty ? (byte)0 : s[0];
        }

        public bool Bool()
        {
            var b = Byte();
            if (b > 1) Fail("invalid bool");
            return b == 1;
        }

        public ushort UInt16()
        {
            var s = Take(2);
            return s.IsEmpty ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(s);
        }

        public int Int32()
        {
            var s = Take(4);
            return s.IsEmpty ? 0 : BinaryPrimitives.ReadInt32LittleEndian(s);
        }

        public uint UInt32()
        {
            var s = Take(4);
            return s.IsEmpty ? 0u : BinaryPrimitives.ReadUInt32LittleEndian(s);
        }

        public long Int64()
        {
            var s = Take(8);
            return s.IsEmpty ? 0L : BinaryPrimitives.ReadInt64LittleEndian(s);
        }

        public ulong UInt64()
        {
            var s = Take(8);
            return s.IsEmpty ? 0UL : BinaryPrimitives.ReadUInt64LittleEndian(s);
        }

        public string String()
        {
            int length = UInt16();
            if (length > ProtocolConstants.MaxStringBytes)
            {
                Fail("string too long");
                return "";
            }
            var s = Take(length);
            if (Error is not null) return "";
            try
            {
                return new UTF8Encoding(false, true).GetString(s);
            }
            catch (DecoderFallbackException)
            {
                Fail("invalid UTF-8");
                return "";
            }
        }

        public string? NullableString() => Bool() ? String() : null;

        public byte[] Blob(int maxLength)
        {
            var length = Int32();
            if (Error is not null) return [];
            if (length < 0 || length > maxLength || length > _data.Length - _pos)
            {
                Fail("invalid blob length");
                return [];
            }
            return Take(length).ToArray();
        }
    }
}

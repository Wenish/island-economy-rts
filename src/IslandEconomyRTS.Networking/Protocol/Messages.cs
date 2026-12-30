using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Networking;

/// <summary>Wire constants. Any change to a message layout or to an enum value sent over the wire bumps
/// <see cref="ProtocolVersion"/> (netcode skill). The <see cref="RejectMessage"/> layout is frozen across
/// versions so a peer with another version can still read why it was refused.</summary>
public static class ProtocolConstants
{
    /// <summary>"IERN" little-endian.</summary>
    public const uint Magic = 0x4E524549;

    /// <summary>15: setPickupBlocked and setBuildingMaterialLock commands, save format 12 snapshots (DD-055).
    /// 18: attackBuilding and repairBuilding commands, building combat events, save format 14 snapshots (DD-069).
    /// 19: save format 15 snapshots, free land navigation for market carts (DD-074), land units and unit commands (DD-071),
    /// trainUnits, cancelTraining, healUnits, dismissUnits and setGateOpen commands, UnitTrained event (DD-071);
    /// attackUnit and attackBuildingUnits commands, UnitAttacked and UnitKilled events (DD-071);
    /// embarkUnits and disembarkUnits commands, EmbarkShipFull event, troop_transport ship (DD-072);
    /// Trading Post capture, SettlementConquered, SettlementLost and PlayerDefeated events (DD-073).
    /// 20: save format 16 snapshots, attackShipUnits command, triumphal arch and TriumphalArchUnlocked event (DD-077).
    /// 21: save format 17 snapshots, chat, session status and reconnect tokens in hello and welcome (DD-078).
    /// 22: pre-match lobby (lobby welcome, lobby state, lobby action), member id in welcome, spectators (DD-079).
    /// 23: save format 18 snapshots, NativeMode in the lobby config, native tribes (DD-083).
    /// 24: lobby ready flag per member, SetReady and SetColor lobby actions (DD-085).
    /// 25: continueMatch command (Keep playing after victory), MatchContinued event, VictoryState.Continued in snapshots.
    /// 26: lobby name in the lobby state.
    /// 27: save format 19 snapshots, placeRoad builds bridges on river tiles for every road kind (DD-093).
    /// 28: replay checksums cover one part of the state each (part and number of parts in the replay message, DD-094).
    /// 29: services reach a building as soon as one of its tiles lies in their area (DD-099), so replays differ from 28.
    /// 30: recent trades per good in the state for the market rate (DD-100).
    /// 31: trader stock refills to half and drains surplus (DD-104), so replays differ from 30.
    /// 32: a Marketplace needs only 3 footprint tiles in its own territory (DD-106).
    /// 33: totals per trade offer in the state (DD-108).
    /// 34: save format 20 snapshots, foundSettlement out of range sends the ship to the site (DD-109).
    /// 35: mountCannons takes missing cannons from the island stock of the own Trading Post the ship is docked at (DD-111).
    /// 36: plants are felled, harvested and planted at the end of the work instead of on arrival (DD-124), so replays differ from 35.
    /// 37: Free Trader ships pick targets, waiting times and courses at random from their own stream (DD-125), so replays differ from 36.
    /// 38: fire carts go from fire to fire and work at each one for a while (DD-129), so replays differ from 37.
    /// 39: AI difficulty levels, AI attacks and wars for land (DD-133), so replays differ from 38.
    /// 40: more victory conditions, military defeat and team victories (DD-134), so replays differ from 39.
    /// 41: permanent building unlocks (DD-145) change replay state and placement validation.
    /// 42: save format 21 snapshots, setUnitStance command, new target choice of land units (DD-154); setShipStance and
    /// attackMoveShips commands, warships chase on their own (DD-155).
    /// 43: save format 22 snapshots, cannonballs do their damage on impact, CannonFired event (DD-156).</summary>
    public const ushort ProtocolVersion = 43;

    /// <summary>magic (4) + version (2) + type (1).</summary>
    public const int HeaderSize = 7;

    /// <summary>Upper bound for any single message (snapshots of large worlds included).</summary>
    public const int MaxMessageBytes = 32 * 1024 * 1024;

    public const int MaxStringBytes = 4096;
    public const int MaxCommandBytes = 64 * 1024;
    public const int MaxReplayCommands = 256;
    public const int MaxEventsPerMessage = 1024;
    public const int ReconnectTokenBytes = 16;
    /// <summary>Chat text limit in characters after normalization (DD-078).</summary>
    public const int MaxChatChars = 200;
    public const int MaxStatusEntries = 32;
    /// <summary>DD-079: lobby members and spectators have ids from here on, so they never collide with player ids
    /// (1..10) in chat and session status.</summary>
    public const int MemberIdBase = 1000;
    public const int MinConnections = 2;
    public const int MaxConnections = 16;
    public const int MaxLobbyConfigBytes = 256 * 1024;
}

/// <summary>Message type byte. Append only; values are part of the wire format.</summary>
public enum MessageType : byte
{
    Hello = 1,
    Welcome = 2,
    Reject = 3,
    Command = 4,
    CommandAck = 5,
    Snapshot = 6,
    Events = 7,
    Ping = 8,
    Pong = 9,
    Disconnect = 10,
    Replay = 11,
    ResyncRequest = 12,
    ChatSend = 13,
    Chat = 14,
    SessionStatus = 15,
    LobbyWelcome = 16,
    LobbyState = 17,
    LobbyAction = 18,
}

/// <summary>What a lobby member asks the host to do with its own seat (DD-079). Append only.</summary>
public enum LobbyActionKind : byte
{
    TakeSlot = 0,
    /// <summary>Back to the spectators; the member is not auto-assigned again until it takes a slot itself.</summary>
    LeaveSlot = 1,
    /// <summary>DD-085: value 1 = ready, 0 = not ready. Only seated members.</summary>
    SetReady = 2,
    /// <summary>DD-085: value = index into <c>MatchConfigs.PlayerColors</c> for the member's own slot.</summary>
    SetColor = 3,
}

/// <summary>Chat channel (DD-078). Append only.</summary>
public enum ChatChannel : byte
{
    All = 0,
    Team = 1,
    Private = 2,
}

/// <summary>Connection state of a human player slot as shown to everyone (DD-078). Append only.</summary>
public enum PresenceState : byte
{
    Connected = 0,
    /// <summary>Connection dropped unexpectedly; slot reserved, the client is expected to come back.</summary>
    Reconnecting = 1,
    /// <summary>Not connected yet, or the host continued without this player; slot reserved.</summary>
    Away = 2,
    /// <summary>Left voluntarily; slot reserved and rejoinable.</summary>
    Left = 3,
}

/// <summary>Why the host refused a connection. Append only.</summary>
public enum RejectReason : byte
{
    Unknown = 0,
    ProtocolMismatch = 1,
    GameVersionMismatch = 2,
    ContentMismatch = 3,
    MatchFull = 4,
    ProtocolError = 5,
    HandshakeTimeout = 6,
    /// <summary>DD-079: the host's "Max connections" is reached.</summary>
    LobbyFull = 7,
}

/// <summary>Why a session ended. Append only.</summary>
public enum DisconnectReason : byte
{
    Unknown = 0,
    ClientLeft = 1,
    HostShutdown = 2,
    Kicked = 3,
    Timeout = 4,
    ProtocolError = 5,
    TransportClosed = 6,
}

public abstract record NetMessage
{
    public abstract MessageType Type { get; }
}

/// <summary>Client → host, first message. The protocol version travels in the header. The player name is
/// only a display hint; identity and slot come from the connection. <see cref="ReconnectToken"/> is empty on
/// the first join and the token from the last <see cref="WelcomeMessage"/> when rejoining.</summary>
public sealed record HelloMessage(string GameVersion, string ContentHash, string PlayerName, byte[]? ReconnectToken = null) : NetMessage
{
    public override MessageType Type => MessageType.Hello;
}

/// <summary>Host → client when the match starts (or on joining a running match): the slot the host assigned
/// (<see cref="PlayerId"/> 0 = spectator, DD-079), the secret that reclaims it after a dropped connection and
/// the member id that identifies spectators in chat and session status.</summary>
public sealed record WelcomeMessage(int PlayerId, int HostPlayerId, string HostGameVersion, int SnapshotIntervalTicks,
    byte[]? ReconnectToken = null, int MemberId = 0) : NetMessage
{
    public override MessageType Type => MessageType.Welcome;
}

/// <summary>Host → client, connection refused. Layout frozen across protocol versions.</summary>
public sealed record RejectMessage(RejectReason Reason, string Detail, ushort HostProtocolVersion) : NetMessage
{
    public override MessageType Type => MessageType.Reject;
}

/// <summary>Client → host: one command as <see cref="CommandSerializer"/> JSON. Carries no player id.</summary>
public sealed record CommandMessage(uint ClientSequence, byte[] CommandJson) : NetMessage
{
    public override MessageType Type => MessageType.Command;
}

/// <summary>Host → client: outcome of a client command (after the tick that processed it, or immediately
/// when refused before reaching the simulation).</summary>
public sealed record CommandAckMessage(uint ClientSequence, bool Success, CommandRejectReason Reason, string Detail) : NetMessage
{
    public override MessageType Type => MessageType.CommandAck;
}

/// <summary>Host → client: full authoritative state (gzip JSON from <c>SaveGameSerializer.SerializeState</c>).
/// A later protocol version can add a delta message type next to it.</summary>
public sealed record SnapshotMessage(long Tick, uint Sequence, byte Speed, byte[] StatePayload) : NetMessage
{
    public override MessageType Type => MessageType.Snapshot;
    /// <summary>This peer was downgraded from replay for the rest of this connection.</summary>
    public bool Fallback { get; init; }
}

/// <summary>Player identity assigned by the host, paired with one serialized command.</summary>
public sealed record ReplayCommand(int PlayerId, byte[] CommandJson);

/// <summary>Host → client: ordered commands for one simulation step and an optional state checksum.</summary>
public sealed record ReplayMessage(long Tick, uint Sequence, byte Speed, ReplayCommand[] Commands, byte[] Checksum) : NetMessage
{
    /// <summary>Which part of the state <see cref="Checksum"/> covers.</summary>
    public byte ChecksumPart { get; init; }
    public byte ChecksumParts { get; init; } = 1;
    public override MessageType Type => MessageType.Replay;
}

/// <summary>Client → host: request a fresh authoritative snapshot to resume replay.</summary>
public sealed record ResyncRequestMessage() : NetMessage
{
    public override MessageType Type => MessageType.ResyncRequest;
}

/// <summary>Host → client: simulation feedback events relevant to that player (or to everyone).</summary>
public sealed record EventsMessage(IReadOnlyList<SimEvent> Events) : NetMessage
{
    public override MessageType Type => MessageType.Events;
}

public sealed record PingMessage(ulong Timestamp) : NetMessage
{
    public override MessageType Type => MessageType.Ping;
}

public sealed record PongMessage(ulong Timestamp) : NetMessage
{
    public override MessageType Type => MessageType.Pong;
}

public sealed record DisconnectMessage(DisconnectReason Reason, string Detail) : NetMessage
{
    public override MessageType Type => MessageType.Disconnect;
}

/// <summary>Client → host: chat text. Carries no sender; the host takes it from the connection.
/// <see cref="TargetPlayerId"/> is only used for <see cref="ChatChannel.Private"/>.</summary>
public sealed record ChatSendMessage(ChatChannel Channel, int TargetPlayerId, string Text) : NetMessage
{
    public override MessageType Type => MessageType.ChatSend;
}

/// <summary>Host → client: one routed chat line. <see cref="SenderPlayerId"/> 0 is a system line.</summary>
public sealed record ChatMessage(int SenderPlayerId, ChatChannel Channel, int TargetPlayerId, string Text) : NetMessage
{
    public override MessageType Type => MessageType.Chat;
}

public sealed record PresenceEntry(int PlayerId, string Name, PresenceState State, int RttMs);

/// <summary>Host → client: connection state of every human slot and whether the host holds the match for a
/// dropped player. Sent on change and once per second while holding.</summary>
public sealed record SessionStatusMessage(IReadOnlyList<PresenceEntry> Entries, bool HoldingForReconnect, int SecondsRemaining) : NetMessage
{
    public override MessageType Type => MessageType.SessionStatus;
}

/// <summary>Host → client: joined the pre-match lobby (DD-079). The client stays a lobby member until the host
/// starts the match and sends a <see cref="WelcomeMessage"/>.</summary>
public sealed record LobbyWelcomeMessage(int MemberId, string HostGameVersion) : NetMessage
{
    public override MessageType Type => MessageType.LobbyWelcome;
}

/// <summary>One lobby member. <see cref="SlotIndex"/> is a <c>MatchConfig</c> slot index, -1 = spectator.
/// <see cref="IsReady"/> is the DD-085 ready flag (the host always counts as ready).</summary>
public sealed record LobbyMemberEntry(int MemberId, string Name, int SlotIndex, int RttMs, bool IsReady = false);

/// <summary>Host → client: the whole lobby, sent on every change. <see cref="ConfigJson"/> is the host's
/// <c>MatchConfig</c> as JSON (same serializer options as snapshots); for saves it lists the saved players.
/// <see cref="LobbyName"/> is the title the host gave the lobby (protocol 26), empty if none.</summary>
public sealed record LobbyStateMessage(IReadOnlyList<LobbyMemberEntry> Members, int HostMemberId, int MaxConnections, bool IsSave,
    byte[] ConfigJson, string LobbyName = "") : NetMessage
{
    public override MessageType Type => MessageType.LobbyState;
}

/// <summary>Client → host: take a free player slot, go back to the spectators, set the ready flag or the own slot
/// colour. The member is the connection. <see cref="SlotIndex"/> carries the value of SetReady (0/1) and SetColor
/// (colour index).</summary>
public sealed record LobbyActionMessage(LobbyActionKind Kind, int SlotIndex) : NetMessage
{
    public override MessageType Type => MessageType.LobbyAction;
}

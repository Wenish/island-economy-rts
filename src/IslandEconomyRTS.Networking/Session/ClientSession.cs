using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using System.Text.Json;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

/// <summary>Local diagnosis of a repair request, retained after recovery. No change to wire data.</summary>
public enum ResyncReason { Backlog, SequenceGap, Command, Tick, Speed, Checksum, ReplayError }

public sealed record ResyncInfo(ResyncReason Reason, long Tick, uint Sequence, string? Detail);

public sealed class ClientSessionOptions
{
    public ContentDatabase? Content { get; init; }
    public string PlayerName { get; init; } = "Player";

    /// <summary>Must equal the host's content hash (<c>ContentDatabase.ContentHash</c>).</summary>
    public required string ContentHash { get; init; }

    public string GameVersion { get; init; } = SaveGameSerializer.GameVersion;
    /// <summary>Token from the previous session's welcome; reclaims the same player slot (DD-078).</summary>
    public byte[]? ReconnectToken { get; init; }
    public double PingIntervalSeconds { get; init; } = 1.0;
    public double TimeoutSeconds { get; init; } = 15.0;
    public double HandshakeTimeoutSeconds { get; init; } = 10.0;
    public Func<double> Clock { get; init; } = NetClock.Now;
}

public enum ClientConnectionState
{
    /// <summary>Waiting for the transport connection.</summary>
    Connecting,
    /// <summary>Hello sent, waiting for welcome.</summary>
    Handshaking,
    /// <summary>In the match: snapshots arrive, commands can be sent.</summary>
    Connected,
    /// <summary>The host refused the connection (see <see cref="ClientSession.RejectReason"/>).</summary>
    Rejected,
    Disconnected,
    /// <summary>DD-079: in the host's pre-match lobby (see <see cref="ClientSession.Lobby"/>); a welcome follows when
    /// the host starts the match.</summary>
    InLobby,
}

/// <summary>The host's lobby as last received (DD-079). <see cref="Config"/> is the host's live match settings.</summary>
public sealed record LobbyView(IReadOnlyList<LobbyMemberEntry> Members, int HostMemberId, int MaxConnections, bool IsSave, MatchConfig Config,
    string LobbyName = "");

/// <summary>A received authoritative state. <see cref="ReceivedAt"/> is the local clock (seconds).</summary>
public sealed record SnapshotFrame(long Tick, uint Sequence, int Speed, GameState State, double ReceivedAt, int PayloadBytes);

public readonly record struct CommandAck(uint ClientSequence, bool Success, CommandRejectReason Reason, string Detail)
{
    // Local receive ordering only. The corresponding snapshot can arrive in a later Poll.
    public uint LastSnapshotSequence { get; init; }
}

/// <summary>Remote client. Snapshot-only mode retains the previous frame. In replay mode Latest
/// is a live view of the replica, valid until the next Poll. Presentation captures poses before each step.</summary>
public sealed class ClientSession : IDisposable
{
    private readonly ITransport _transport;
    private readonly ClientSessionOptions _options;
    private readonly List<CommandAck> _acks = [];
    private readonly List<SimEvent> _events = [];
    private readonly List<ChatMessage> _chat = [];
    private readonly double _startedAt;
    private int _connectionId = -1;
    private uint _nextCommandSequence = 1;
    private double _lastReceivedAt;
    private double _lastPingSentAt;
    private bool _awaitingSnapshot;
    private bool _fallback;
    private double _resyncUntil;
    private double _catchUpUntil;
    private int _stepsThisPoll;
    private int _saturatedPolls;
    private const int MaxStepsPerPoll = 12;
    private const int MaxBusyPolls = 25;

    public ClientSession(ITransport transport, ClientSessionOptions options)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _startedAt = _options.Clock();
    }

    public ClientConnectionState State { get; private set; } = ClientConnectionState.Connecting;
    public int PlayerId { get; private set; }
    /// <summary>DD-079: lobby member / spectator id assigned by the host.</summary>
    public int MemberId { get; private set; }
    /// <summary>DD-079: in the match without a player slot.</summary>
    public bool IsSpectator => State == ClientConnectionState.Connected && PlayerId == 0;
    /// <summary>The id this client's chat lines carry: the player id, or the member id in the lobby and as spectator.</summary>
    public int ChatId => PlayerId != 0 ? PlayerId : MemberId;
    /// <summary>Latest lobby state from the host (DD-079); null before the lobby welcome.</summary>
    public LobbyView? Lobby { get; private set; }
    /// <summary>Raised when a new lobby state arrived.</summary>
    public event Action<LobbyView>? LobbyChanged;
    public int HostPlayerId { get; private set; }
    public int SnapshotIntervalTicks { get; private set; }
    public GameSimulation? Replica { get; private set; }
    public event Action? BeforeReplayTick;
    public double JitterMs { get; private set; } = -1;
    public SyncStatus SyncStatus
    {
        get
        {
            if (State != ClientConnectionState.Connected) return SyncStatus.Offline;
            if (_fallback) return SyncStatus.Fallback;
            var now = _options.Clock();
            if (_awaitingSnapshot || now < _resyncUntil) return SyncStatus.Resync;
            return now < _catchUpUntil ? SyncStatus.CatchUp : SyncStatus.Ok;
        }
    }

    public ResyncInfo? LastResync { get; private set; }
    public int ResyncRequests { get; private set; }
    public long ReplaySteps { get; private set; }
    public SnapshotFrame? Latest { get; private set; }
    public SnapshotFrame? Previous { get; private set; }
    public RejectReason? RejectReason { get; private set; }
    public DisconnectReason? DisconnectReason { get; private set; }
    /// <summary>Secret from the host's welcome; pass it as <see cref="ClientSessionOptions.ReconnectToken"/> to
    /// reclaim this slot after a dropped connection (DD-078).</summary>
    public byte[]? ReconnectToken { get; private set; }
    /// <summary>Latest connection state of all human slots as reported by the host.</summary>
    public SessionStatusMessage? LatestStatus { get; private set; }

    /// <summary>The session ended in a way that an automatic reconnect can recover from (network loss, timeout),
    /// as opposed to the host ending the match, a kick or an incompatible version.</summary>
    public bool CanReconnect => State switch
    {
        ClientConnectionState.Disconnected => DisconnectReason is null or Networking.DisconnectReason.Timeout
            or Networking.DisconnectReason.TransportClosed or Networking.DisconnectReason.Unknown,
        ClientConnectionState.Rejected => RejectReason is Networking.RejectReason.HandshakeTimeout or Networking.RejectReason.Unknown,
        _ => false,
    };
    /// <summary>Human-readable reason for rejection or disconnect.</summary>
    public string? StatusDetail { get; private set; }
    public NetStats Stats { get; } = new();
    public TransportStats TransportStats => _transport.Stats;

    public event Action<SnapshotFrame>? SnapshotReceived;

    /// <summary>Sends a command to the host. Returns its client sequence (matches <see cref="CommandAck"/>),
    /// or 0 if not connected.</summary>
    public uint SubmitCommand(IGameCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (State != ClientConnectionState.Connected) return 0;
        var sequence = _nextCommandSequence++;
        Send(new CommandMessage(sequence, CommandSerializer.SerializeToUtf8(command)));
        return sequence;
    }

    /// <summary>Sends a chat line; the host routes it and decides who sees it. False if not connected.</summary>
    public bool SendChat(ChatChannel channel, int targetPlayerId, string text)
    {
        if (State is not (ClientConnectionState.Connected or ClientConnectionState.InLobby)) return false;
        var normalized = ChatRouter.Normalize(text);
        if (normalized.Length == 0) return false;
        Send(new ChatSendMessage(channel, targetPlayerId, normalized));
        return true;
    }

    /// <summary>DD-079: asks the host for a free player slot. False if not in the lobby.</summary>
    public bool TakeSlot(int slotIndex)
    {
        if (State != ClientConnectionState.InLobby) return false;
        Send(new LobbyActionMessage(LobbyActionKind.TakeSlot, slotIndex));
        return true;
    }

    /// <summary>DD-079: back to the spectators. False if not in the lobby.</summary>
    public bool LeaveSlot()
    {
        if (State != ClientConnectionState.InLobby) return false;
        Send(new LobbyActionMessage(LobbyActionKind.LeaveSlot, -1));
        return true;
    }

    /// <summary>DD-085: reports ready (or takes it back). False if not in the lobby.</summary>
    public bool SetReady(bool ready)
    {
        if (State != ClientConnectionState.InLobby) return false;
        Send(new LobbyActionMessage(LobbyActionKind.SetReady, ready ? 1 : 0));
        return true;
    }

    /// <summary>DD-085: picks the colour (index into <c>MatchConfigs.PlayerColors</c>) of the own slot.</summary>
    public bool SetColor(int colorIndex)
    {
        if (State != ClientConnectionState.InLobby) return false;
        Send(new LobbyActionMessage(LobbyActionKind.SetColor, colorIndex));
        return true;
    }

    /// <summary>Chat lines received since the last call, in arrival order.</summary>
    public List<ChatMessage> DrainChat()
    {
        var copy = new List<ChatMessage>(_chat);
        _chat.Clear();
        return copy;
    }

    public List<CommandAck> DrainCommandAcks()
    {
        var copy = new List<CommandAck>(_acks);
        _acks.Clear();
        return copy;
    }

    public List<SimEvent> DrainEvents()
    {
        var copy = new List<SimEvent>(_events);
        _events.Clear();
        return copy;
    }

    /// <summary>Blend factor 0..1 from <see cref="Previous"/> to <see cref="Latest"/> at local time
    /// <paramref name="now"/> (rendering runs one snapshot behind). 1 if there is nothing to blend.</summary>
    public double GetInterpolationAlpha(double? now = null)
    {
        if (Replica is not null && Previous is null && Latest is { Speed: > 0 } frame)
            return Math.Clamp(((now ?? _options.Clock()) - frame.ReceivedAt) * Replica.TicksPerRealSecond, 0, 1);
        if (Latest is null || Previous is null || Latest.Speed <= 0 || Latest.Tick <= Previous.Tick) return 1;
        var interval = (Latest.Tick - Previous.Tick) / (double)(SimConstants.TicksPerSecond * Latest.Speed);
        var t = ((now ?? _options.Clock()) - Latest.ReceivedAt) / interval;
        return Math.Clamp(t, 0, 1);
    }

    /// <summary>Pumps the transport and processes incoming messages. Call every frame.</summary>
    public void Poll()
    {
        if (State is ClientConnectionState.Rejected or ClientConnectionState.Disconnected) return;
        _transport.Poll();
        var now = _options.Clock();
        _stepsThisPoll = 0;
        // On the last catch-up poll, look past control messages for an actual pending step.
        // Consuming the full budget alone doesn't mean that any work remains.
        var checkBacklog = _saturatedPolls == MaxBusyPolls - 1;
        while ((_stepsThisPoll < MaxStepsPerPoll || (checkBacklog && !_awaitingSnapshot)) &&
               _transport.TryReceive(out var e))
        {
            switch (e.Type)
            {
                case TransportEventType.Connected when State == ClientConnectionState.Connecting:
                    _connectionId = e.ConnectionId;
                    _lastReceivedAt = now;
                    State = ClientConnectionState.Handshaking;
                    Send(new HelloMessage(_options.GameVersion, _options.ContentHash, _options.PlayerName, _options.ReconnectToken));
                    break;
                case TransportEventType.Data when e.ConnectionId == _connectionId:
                    _lastReceivedAt = now;
                    HandleData(e.Data!, now);
                    break;
                case TransportEventType.Disconnected when e.ConnectionId == _connectionId || _connectionId < 0:
                    if (State is not (ClientConnectionState.Rejected or ClientConnectionState.Disconnected))
                    {
                        State = ClientConnectionState.Disconnected;
                        DisconnectReason ??= Networking.DisconnectReason.TransportClosed;
                        StatusDetail ??= e.Reason;
                    }
                    break;
            }
            if (State is ClientConnectionState.Rejected or ClientConnectionState.Disconnected) return;
        }

        _saturatedPolls = _stepsThisPoll == MaxStepsPerPoll ? _saturatedPolls + 1 : 0;
        if (_saturatedPolls > 0) _catchUpUntil = now + SyncDiagnostics.HoldSeconds;
        if (checkBacklog) _saturatedPolls = 0;

        if (State is ClientConnectionState.Connecting or ClientConnectionState.Handshaking
            && now - _startedAt > _options.HandshakeTimeoutSeconds)
        {
            Close(Networking.DisconnectReason.Timeout, "could not connect to host (timeout)", notifyHost: false);
        }
        else if (State is ClientConnectionState.Connected or ClientConnectionState.InLobby)
        {
            if (now - _lastReceivedAt > _options.TimeoutSeconds)
            {
                Close(Networking.DisconnectReason.Timeout, "host timed out", notifyHost: false);
            }
            else if (now - _lastPingSentAt >= _options.PingIntervalSeconds)
            {
                _lastPingSentAt = now;
                Send(new PingMessage(HostSession.ToTimestamp(now)));
            }
        }
        _transport.Poll();
    }

    /// <summary>Leaves the match (tells the host, then closes).</summary>
    public void Disconnect(string detail = "left the match") =>
        Close(Networking.DisconnectReason.ClientLeft, detail, notifyHost: true);

    public void Dispose()
    {
        if (State is not (ClientConnectionState.Rejected or ClientConnectionState.Disconnected)) Disconnect();
    }

    private void HandleData(byte[] data, double now)
    {
        Stats.BytesReceived += data.Length;
        Stats.MessagesReceived++;
        var result = MessageCodec.TryDecode(data);
        if (!result.Ok)
        {
            Stats.MalformedMessages++;
            var detail = result.Status == DecodeStatus.VersionMismatch
                ? $"host protocol {result.RemoteVersion}, client protocol {ProtocolConstants.ProtocolVersion}"
                : "malformed message from host: " + result.Error;
            Close(Networking.DisconnectReason.ProtocolError, detail, notifyHost: true);
            return;
        }

        switch (result.Message)
        {
            case RejectMessage reject:
                RejectReason = reject.Reason;
                StatusDetail = reject.Detail;
                State = ClientConnectionState.Rejected;
                _transport.Disconnect(_connectionId, "rejected");
                break;
            case LobbyWelcomeMessage lobbyWelcome when State == ClientConnectionState.Handshaking:
                MemberId = lobbyWelcome.MemberId;
                State = ClientConnectionState.InLobby;
                _lastPingSentAt = now;
                break;
            case LobbyStateMessage lobby when State == ClientConnectionState.InLobby:
                MatchConfig? config;
                try
                {
                    config = JsonSerializer.Deserialize<MatchConfig>(lobby.ConfigJson, SaveGameSerializer.JsonOptions);
                }
                catch (JsonException)
                {
                    config = null;
                }
                if (config is null)
                {
                    Stats.MalformedMessages++;
                    Close(Networking.DisconnectReason.ProtocolError, "unreadable lobby settings from host", notifyHost: true);
                    break;
                }
                Lobby = new LobbyView(lobby.Members, lobby.HostMemberId, lobby.MaxConnections, lobby.IsSave, config, lobby.LobbyName);
                LobbyChanged?.Invoke(Lobby);
                break;
            case WelcomeMessage welcome when State is ClientConnectionState.Handshaking or ClientConnectionState.InLobby:
                if (welcome.MemberId != 0) MemberId = welcome.MemberId;
                PlayerId = welcome.PlayerId;
                HostPlayerId = welcome.HostPlayerId;
                SnapshotIntervalTicks = welcome.SnapshotIntervalTicks;
                ReconnectToken = welcome.ReconnectToken is { Length: > 0 } token ? token : null;
                State = ClientConnectionState.Connected;
                _lastPingSentAt = now;
                break;
            case SnapshotMessage snapshot when State == ClientConnectionState.Connected:
                HandleSnapshot(snapshot, now, data.Length);
                break;
            case ReplayMessage replay when State == ClientConnectionState.Connected && Replica != null:
                HandleReplay(replay, now, data.Length);
                break;
            case CommandAckMessage ack:
                _acks.Add(new CommandAck(ack.ClientSequence, ack.Success, ack.Reason, ack.Detail) { LastSnapshotSequence = Latest?.Sequence ?? 0 });
                break;
            case EventsMessage events:
                _events.AddRange(events.Events);
                break;
            case ChatMessage chat:
                _chat.Add(chat with { Text = ChatRouter.Normalize(chat.Text) });
                break;
            case SessionStatusMessage status:
                LatestStatus = status;
                break;
            case PingMessage ping:
                Send(new PongMessage(ping.Timestamp));
                break;
            case PongMessage pong:
                var rtt = Math.Max(0, (now - HostSession.FromTimestamp(pong.Timestamp)) * 1000.0);
                JitterMs = SyncDiagnostics.Jitter(Stats.RttMs, rtt);
                Stats.RttMs = rtt;
                break;
            case DisconnectMessage bye:
                DisconnectReason = bye.Reason;
                StatusDetail = bye.Detail;
                State = ClientConnectionState.Disconnected;
                _transport.Disconnect(_connectionId, "host closed");
                break;
            default:
                Stats.MalformedMessages++;
                Close(Networking.DisconnectReason.ProtocolError, $"unexpected {result.Message!.Type} in state {State}", notifyHost: true);
                break;
        }
    }

    private void RequestResync(ReplayMessage frame, ResyncReason reason, string? detail = null)
    {
        if (_awaitingSnapshot) return;
        _awaitingSnapshot = true;
        LastResync = new ResyncInfo(reason, frame.Tick, frame.Sequence, detail);
        ResyncRequests++;
        Send(new ResyncRequestMessage());
    }

    private void HandleReplay(ReplayMessage frame, double now, int bytes)
    {
        if (_awaitingSnapshot || frame.Sequence <= Latest!.Sequence) return;
        if (frame.Sequence != Latest.Sequence + 1)
        {
            RequestResync(frame, ResyncReason.SequenceGap, $"expected sequence {Latest.Sequence + 1}");
            return;
        }
        if (_stepsThisPoll >= MaxStepsPerPoll)
        {
            RequestResync(frame, ResyncReason.Backlog);
            return;
        }
        var sim = Replica!;
        _stepsThisPoll++;
        BeforeReplayTick?.Invoke();
        try
        {
            // Apply only the host's ordered, accepted external inputs. AI runs inside Tick.
            foreach (var input in frame.Commands)
            {
                var command = CommandSerializer.Deserialize(input.CommandJson);
                if (command is IDevCommand || !sim.ExecuteNow(input.PlayerId, command).Success)
                {
                    RequestResync(frame, ResyncReason.Command, command.GetType().Name);
                    return;
                }
            }
            sim.Tick();
            sim.DrainEvents(); // UI consumes the host's filtered events exactly once.
            if (sim.CurrentTick != frame.Tick)
            {
                RequestResync(frame, ResyncReason.Tick, $"guest tick {sim.CurrentTick}");
                return;
            }
            if (sim.State.Speed != frame.Speed)
            {
                RequestResync(frame, ResyncReason.Speed, $"host {frame.Speed}, guest {sim.State.Speed}");
                return;
            }
            if (frame.Checksum.Length != 0 && !frame.Checksum.AsSpan().SequenceEqual(ReplayChecksum.Compute(sim.State, frame.ChecksumPart, frame.ChecksumParts)))
            {
                RequestResync(frame, ResyncReason.Checksum);
                return;
            }
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or
            InvalidOperationException or KeyNotFoundException or OverflowException or IndexOutOfRangeException or NullReferenceException)
        {
            RequestResync(frame, ResyncReason.ReplayError, ex.GetType().Name);
            return;
        }
        Previous = null;
        ReplaySteps++;
        Latest = new SnapshotFrame(frame.Tick, frame.Sequence, frame.Speed, sim.State, now, bytes);
    }

    private void HandleSnapshot(SnapshotMessage snapshot, double now, int bytes)
    {
        if (Latest is not null && (snapshot.Sequence < Latest.Sequence ||
            (snapshot.Sequence == Latest.Sequence && !_awaitingSnapshot))) return; // stale / duplicate
        GameState state;
        try
        {
            state = SaveGameSerializer.DeserializeState(snapshot.StatePayload);
        }
        catch (SaveGameException ex)
        {
            Stats.MalformedMessages++;
            Close(Networking.DisconnectReason.ProtocolError, "corrupt snapshot: " + ex.Message, notifyHost: true);
            return;
        }
        if (SnapshotIntervalTicks == 0)
        {
            try
            {
                Replica = GameSimulation.FromState(_options.Content ?? ContentLoader.Default, state);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
            {
                Close(Networking.DisconnectReason.ProtocolError, "invalid replay snapshot: " + ex.Message, notifyHost: true);
                return;
            }
            _fallback = snapshot.Fallback;
            if (_awaitingSnapshot) _resyncUntil = now + SyncDiagnostics.HoldSeconds;
            _awaitingSnapshot = false;
        }
        Previous = Latest;
        Latest = new SnapshotFrame(snapshot.Tick, snapshot.Sequence, snapshot.Speed, state, now, bytes);
        Stats.SnapshotsReceived++;
        Stats.LastSnapshotBytes = bytes;
        SnapshotReceived?.Invoke(Latest);
    }

    private void Close(DisconnectReason reason, string detail, bool notifyHost)
    {
        if (State is ClientConnectionState.Rejected or ClientConnectionState.Disconnected) return;
        if (notifyHost && _connectionId >= 0) Send(new DisconnectMessage(reason, detail));
        DisconnectReason = reason;
        StatusDetail = detail;
        State = ClientConnectionState.Disconnected;
        if (_connectionId >= 0) _transport.Disconnect(_connectionId, detail);
        _transport.Poll();
    }

    private void Send(NetMessage message)
    {
        var data = MessageCodec.Encode(message);
        if (!_transport.Send(_connectionId, data)) return;
        Stats.BytesSent += data.Length;
        Stats.MessagesSent++;
    }
}

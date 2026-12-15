using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

public sealed class ClientSessionOptions
{
    public string PlayerName { get; init; } = "Player";

    /// <summary>Must equal the host's content hash (<c>ContentDatabase.ContentHash</c>).</summary>
    public required string ContentHash { get; init; }

    public string GameVersion { get; init; } = SaveGameSerializer.GameVersion;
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
}

/// <summary>A received authoritative state. <see cref="ReceivedAt"/> is the local clock (seconds).</summary>
public sealed record SnapshotFrame(long Tick, uint Sequence, int Speed, GameState State, double ReceivedAt, int PayloadBytes);

public readonly record struct CommandAck(uint ClientSequence, bool Success, CommandRejectReason Reason, string Detail)
{
    // Local receive ordering only. The corresponding snapshot can arrive in a later Poll.
    public uint LastSnapshotSequence { get; init; }
}

/// <summary>Remote client: sends commands, receives the host's snapshots/events. Never simulates.
/// Keeps the latest and previous snapshot so the renderer can interpolate between them.</summary>
public sealed class ClientSession : IDisposable
{
    private readonly ITransport _transport;
    private readonly ClientSessionOptions _options;
    private readonly List<CommandAck> _acks = [];
    private readonly List<SimEvent> _events = [];
    private readonly double _startedAt;
    private int _connectionId = -1;
    private uint _nextCommandSequence = 1;
    private double _lastReceivedAt;
    private double _lastPingSentAt;

    public ClientSession(ITransport transport, ClientSessionOptions options)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _startedAt = _options.Clock();
    }

    public ClientConnectionState State { get; private set; } = ClientConnectionState.Connecting;
    public int PlayerId { get; private set; }
    public int HostPlayerId { get; private set; }
    public int SnapshotIntervalTicks { get; private set; }
    public SnapshotFrame? Latest { get; private set; }
    public SnapshotFrame? Previous { get; private set; }
    public RejectReason? RejectReason { get; private set; }
    public DisconnectReason? DisconnectReason { get; private set; }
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
        while (_transport.TryReceive(out var e))
        {
            switch (e.Type)
            {
                case TransportEventType.Connected when State == ClientConnectionState.Connecting:
                    _connectionId = e.ConnectionId;
                    _lastReceivedAt = now;
                    State = ClientConnectionState.Handshaking;
                    Send(new HelloMessage(_options.GameVersion, _options.ContentHash, _options.PlayerName));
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

        if (State is ClientConnectionState.Connecting or ClientConnectionState.Handshaking
            && now - _startedAt > _options.HandshakeTimeoutSeconds)
        {
            Close(Networking.DisconnectReason.Timeout, "could not connect to host (timeout)", notifyHost: false);
        }
        else if (State == ClientConnectionState.Connected)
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
            case WelcomeMessage welcome when State == ClientConnectionState.Handshaking:
                PlayerId = welcome.PlayerId;
                HostPlayerId = welcome.HostPlayerId;
                SnapshotIntervalTicks = welcome.SnapshotIntervalTicks;
                State = ClientConnectionState.Connected;
                _lastPingSentAt = now;
                break;
            case SnapshotMessage snapshot when State == ClientConnectionState.Connected:
                HandleSnapshot(snapshot, now, data.Length);
                break;
            case CommandAckMessage ack:
                _acks.Add(new CommandAck(ack.ClientSequence, ack.Success, ack.Reason, ack.Detail) { LastSnapshotSequence = Latest?.Sequence ?? 0 });
                break;
            case EventsMessage events:
                _events.AddRange(events.Events);
                break;
            case PingMessage ping:
                Send(new PongMessage(ping.Timestamp));
                break;
            case PongMessage pong:
                Stats.RttMs = Math.Max(0, (now - HostSession.FromTimestamp(pong.Timestamp)) * 1000.0);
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

    private void HandleSnapshot(SnapshotMessage snapshot, double now, int bytes)
    {
        if (Latest is not null && snapshot.Sequence <= Latest.Sequence) return; // stale / duplicate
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

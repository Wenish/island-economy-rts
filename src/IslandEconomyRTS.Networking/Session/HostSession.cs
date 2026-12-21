using System.Text.Json;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

public sealed class HostSessionOptions
{
    /// <summary>Player id of the host's local human; defaults to <c>MatchConfig.HostPlayerId</c>.</summary>
    public int? LocalPlayerId { get; init; }

    /// <summary>Full snapshot every N advanced ticks (plus right after any tick that processed commands).</summary>
    public int SnapshotIntervalTicks { get; init; } = 5;
    /// <summary>How often (in simulation ticks) the host attaches a full-state checksum to replay frames.</summary>
    public int ChecksumIntervalTicks { get; init; } = 200;

    /// <summary>Send ordered accepted commands each tick instead of periodic full snapshots.</summary>
    public bool UseReplay { get; init; }

    public double PingIntervalSeconds { get; init; } = 1.0;
    public double TimeoutSeconds { get; init; } = 15.0;
    public double HandshakeTimeoutSeconds { get; init; } = 10.0;

    /// <summary>Catch-up cap per <see cref="HostSession.Update"/> call (avoids spiral of death after hitches).</summary>
    public int MaxTicksPerUpdate { get; init; } = 10;

    /// <summary>Monotonic seconds; inject for tests. Only used for ping/timeouts/tick pacing, never by the sim.</summary>
    public Func<double> Clock { get; init; } = NetClock.Now;
}

public enum PeerState
{
    Handshaking,
    Connected,
}

/// <summary>A remote client as seen by the host.</summary>
public sealed class RemotePeer
{
    internal RemotePeer(int connectionId, ulong steamId, double now)
    {
        ConnectionId = connectionId;
        SteamId = steamId;
        ConnectedAt = now;
        LastReceivedAt = now;
        LastPingSentAt = now;
    }

    public int ConnectionId { get; }
    /// <summary>Transport-verified Steam id (0 for TCP / in-process).</summary>
    public ulong SteamId { get; }
    public PeerState State { get; internal set; } = PeerState.Handshaking;
    /// <summary>Simulation player assigned by the host (0 while handshaking).</summary>
    public int PlayerId { get; internal set; }
    public string Name { get; internal set; } = "";
    public double ConnectedAt { get; }
    internal double JitterMs { get; set; } = -1;
    public double RttMs { get; internal set; } = -1;
    public long BytesSent { get; internal set; }
    public long BytesReceived { get; internal set; }
    internal double LastResyncAt { get; set; } = double.NegativeInfinity;
    /// <summary>Repeated divergence or overload degrades only this peer to authoritative snapshots.</summary>
    public bool SnapshotOnly { get; internal set; }
    internal bool ResyncPending { get; set; }
    /// <summary>The client said goodbye before the connection closed (DD-078: no reconnect hold).</summary>
    internal bool LeavingVoluntarily { get; set; }
    internal double LastReceivedAt { get; set; }
    internal double LastPingSentAt { get; set; }
}

/// <summary>Host-authoritative session (GDD §28.7): owns the <see cref="GameSimulation"/>, assigns remote
/// connections to human player slots, turns remote command messages into <see cref="GameSimulation.Submit"/>
/// calls with the player id of the connection, and sends ordered inputs or full snapshots. The host alone paces ticks
/// and therefore owns game speed. Single-threaded: call <see cref="Update"/> from the game loop.</summary>
public sealed class HostSession : IDisposable
{
    private readonly ITransport _transport;
    private readonly HostSessionOptions _options;
    private readonly SortedDictionary<int, RemotePeer> _peers = new();
    private readonly Dictionary<long, (int ConnectionId, uint ClientSequence)> _pendingAcks = new();
    private readonly List<SimEvent> _localEvents = [];
    private double _tickAccumulator;
    private double _lastUpdateAt = double.NaN;
    private int _ticksSinceSnapshot;
    private int _ticksSincePoll;
    private double _catchUpUntil;
    private uint _snapshotSequence;
    private readonly List<ReplayCommand> _accepted = [];
    private readonly ChatRouter _chat;
    private readonly List<ChatMessage> _localChat = [];
    private readonly PresenceTracker _presence = new();
    private bool _statusDirty = true;
    private double _lastStatusAt = double.NegativeInfinity;
    private bool _shuttingDown;
    private bool _snapshotRequired;
    private bool _disposed;

    public HostSession(GameSimulation simulation, ITransport transport, HostSessionOptions? options = null)
    {
        Simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? new HostSessionOptions();
        if (_options.SnapshotIntervalTicks <= 0) throw new ArgumentOutOfRangeException(nameof(options));
        LocalPlayerId = _options.LocalPlayerId ?? simulation.State.Match.HostPlayerId;
        _chat = new ChatRouter(_options.Clock);
        foreach (var player in simulation.State.Players.Values.Where(p => p.Kind == PlayerKind.Human).OrderBy(p => p.Id))
        {
            if (player.Id == LocalPlayerId) _presence.Seat(player.Id, player.Name);
            else _presence.Ensure(player.Id, player.Name);
        }
    }

    /// <summary>Connection state of every human slot, host included (DD-078).</summary>
    public IEnumerable<PlayerPresence> Presence => _presence.Players;

    /// <summary>The match is held because a dropped player is expected back (lobby option "Pause and wait").
    /// The game loop must not tick while this is true.</summary>
    public bool IsHoldingForReconnect => _presence.AnyHolding;

    /// <summary>Seconds left of the reconnect countdown; 0 when it ran out and the host has to decide.</summary>
    public int HoldSecondsRemaining => _presence.SecondsRemaining(_options.Clock());

    /// <summary>Raised whenever a slot's connection state changes.</summary>
    public event Action? PresenceChanged;

    /// <summary>Restarts the reconnect countdown for a held player.</summary>
    public bool ExtendWait(int playerId)
    {
        var seconds = WaitSeconds;
        if (!_presence.ExtendWait(playerId, _options.Clock() + seconds)) return false;
        PostSystemChat($"Waiting {seconds} s more for {NameOf(playerId)}.");
        MarkPresenceChanged();
        return true;
    }

    /// <summary>Stops holding the match for a dropped player; their slot stays reserved for a later return.</summary>
    public bool ContinueWithout(int playerId)
    {
        if (!_presence.ContinueWithout(playerId)) return false;
        PostSystemChat($"Continuing without {NameOf(playerId)}. They can still rejoin.");
        if (!_presence.AnyHolding) PostSystemChat("Game resumed.");
        MarkPresenceChanged();
        return true;
    }

    private int WaitSeconds => Math.Max(10, Simulation.State.Match.DisconnectWaitSeconds);

    private string NameOf(int playerId) =>
        _presence.Find(playerId)?.Name ?? Simulation.State.Players.GetValueOrDefault(playerId)?.Name ?? $"Player {playerId}";

    private void MarkPresenceChanged()
    {
        _statusDirty = true;
        PresenceChanged?.Invoke();
    }

    private void BroadcastStatus(double now)
    {
        _statusDirty = false;
        _lastStatusAt = now;
        if (!_peers.Values.Any(p => p.State == PeerState.Connected)) return;
        var entries = _presence.Players.Take(ProtocolConstants.MaxStatusEntries).Select(p =>
        {
            var peer = _peers.Values.FirstOrDefault(x => x.State == PeerState.Connected && x.PlayerId == p.PlayerId);
            return new PresenceEntry(p.PlayerId, p.Name, p.State, peer is null ? 0 : (int)Math.Max(0, peer.RttMs));
        }).ToList();
        var bytes = MessageCodec.Encode(new SessionStatusMessage(entries, _presence.AnyHolding, _presence.SecondsRemaining(now)));
        foreach (var peer in _peers.Values.Where(p => p.State == PeerState.Connected).ToList()) SendEncoded(peer, bytes);
    }

    public GameSimulation Simulation { get; }
    public int LocalPlayerId { get; }
    public NetStats Stats { get; } = new();
    public TransportStats TransportStats => _transport.Stats;
    public IEnumerable<RemotePeer> Peers => _peers.Values;
    public int ResyncRequests { get; private set; }

    public double JitterMs
    {
        get
        {
            double worst = -1;
            foreach (var peer in _peers.Values)
                if (peer.State == PeerState.Connected) worst = Math.Max(worst, peer.JitterMs);
            return worst;
        }
    }

    public SyncStatus SyncStatus
    {
        get
        {
            var now = _options.Clock();
            var status = SyncStatus.Offline;
            foreach (var peer in _peers.Values)
            {
                if (peer.State != PeerState.Connected) continue;
                if (peer.SnapshotOnly) return SyncStatus.Fallback;
                if (peer.ResyncPending || now - peer.LastResyncAt < SyncDiagnostics.HoldSeconds)
                    status = SyncStatus.Resync;
                else if (status == SyncStatus.Offline)
                    status = now < _catchUpUntil ? SyncStatus.CatchUp : SyncStatus.Ok;
            }
            return status;
        }
    }

    public uint SnapshotSequence => _snapshotSequence;

    /// <summary>Raised when a peer completed the handshake and got a player slot.</summary>
    public event Action<RemotePeer>? PeerJoined;

    /// <summary>Raised when a connected peer left (slot becomes free again). Second arg: reason.</summary>
    public event Action<RemotePeer, string>? PeerLeft;

    /// <summary>Queues a command from the host's own player.</summary>
    public long SubmitLocal(IGameCommand command) => Simulation.Submit(LocalPlayerId, command);

    /// <summary>All simulation events since the last call (the host UI filters by player).</summary>
    public List<SimEvent> DrainLocalEvents()
    {
        var copy = new List<SimEvent>(_localEvents);
        _localEvents.Clear();
        return copy;
    }

    /// <summary>Chat lines for the host's own player since the last call, in arrival order.</summary>
    public List<ChatMessage> DrainLocalChat()
    {
        var copy = new List<ChatMessage>(_localChat);
        _localChat.Clear();
        return copy;
    }

    /// <summary>Sends a chat line from the host's own player (same rules as remote players).</summary>
    public void SendLocalChat(ChatChannel channel, int targetPlayerId, string text) =>
        Deliver(_chat.Route(Simulation.State, LocalPlayerId, channel, targetPlayerId, text));

    /// <summary>Posts a system line (sender 0) to every human player.</summary>
    public void PostSystemChat(string text) => Deliver(ChatRouter.SystemLine(Simulation.State, text));

    private void Deliver(ChatRoute? route)
    {
        if (route is null || route.Message.Text.Length == 0) return;
        byte[]? encoded = null;
        foreach (var playerId in route.Recipients)
        {
            if (playerId == LocalPlayerId)
            {
                _localChat.Add(route.Message);
                continue;
            }
            var peer = _peers.Values.FirstOrDefault(p => p.State == PeerState.Connected && p.PlayerId == playerId);
            if (peer is not null) SendEncoded(peer, encoded ??= MessageCodec.Encode(route.Message));
        }
    }

    /// <summary>Game loop entry: pumps the network and runs as many ticks as real time and game speed
    /// require (20 Hz while paused so queued commands such as unpause still run). Returns ticks run.</summary>
    public int Update()
    {
        var now = _options.Clock();
        var delta = double.IsNaN(_lastUpdateAt) ? 0 : Math.Max(0, now - _lastUpdateAt);
        _lastUpdateAt = now;
        return Update(delta);
    }

    /// <summary>Same as <see cref="Update()"/> with an explicit real-time delta in seconds.</summary>
    public int Update(double realDeltaSeconds)
    {
        Poll();
        if (IsHoldingForReconnect)
        {
            _tickAccumulator = 0;
            return 0;
        }
        var rate = Simulation.IsPaused ? SimConstants.TicksPerSecond : Simulation.TicksPerRealSecond;
        _tickAccumulator += realDeltaSeconds * rate;
        var ticks = 0;
        while (_tickAccumulator >= 1 && ticks < _options.MaxTicksPerUpdate)
        {
            _tickAccumulator -= 1;
            TickOnce();
            ticks++;
        }
        if (ticks == _options.MaxTicksPerUpdate) _tickAccumulator = Math.Min(_tickAccumulator, 1);
        Poll();
        return ticks;
    }

    /// <summary>Runs one simulation tick, answers remote commands and sends events and (if due) a snapshot.</summary>
    public void TickOnce()
    {
        _ticksSincePoll++;
        var hadCommands = Simulation.Commands.PendingCount > 0;
        _accepted.Clear();
        _snapshotRequired = false;
        var advanced = Simulation.Tick(_options.UseReplay && hadCommands ? RecordInput : null);
        var events = Simulation.DrainEvents();
        _localEvents.AddRange(events);
        ResolveAcks(events);
        SendEvents(events);

        if (_options.UseReplay)
        {
            if (_snapshotRequired) BroadcastSnapshot();
            else if (advanced || hadCommands) BroadcastReplay(advanced);
            return;
        }
        if (advanced) _ticksSinceSnapshot++;
        if (hadCommands || _ticksSinceSnapshot >= _options.SnapshotIntervalTicks)
            BroadcastSnapshot();
    }

    private void RecordInput(int player, IGameCommand command)
    {
        if (_snapshotRequired) return;
        // Developer tools may edit the world outside the normal deterministic command set.
        if (command is IDevCommand || _accepted.Count >= ProtocolConstants.MaxReplayCommands)
        {
            _snapshotRequired = true;
            return;
        }
        var json = CommandSerializer.SerializeToUtf8(command);
        if (json.Length > ProtocolConstants.MaxCommandBytes) _snapshotRequired = true;
        else _accepted.Add(new ReplayCommand(player, json));
    }

    private void BroadcastReplay(bool advanced)
    {
        if (!_peers.Values.Any(p => p.State == PeerState.Connected)) return;
        var checksum = advanced && _options.ChecksumIntervalTicks > 0 && Simulation.CurrentTick % _options.ChecksumIntervalTicks == 0 &&
            _peers.Values.Any(p => p.State == PeerState.Connected && !p.SnapshotOnly)
            ? ReplayChecksum.Compute(Simulation.State) : Array.Empty<byte>();
        var message = new ReplayMessage(Simulation.CurrentTick, ++_snapshotSequence,
            (byte)Simulation.State.Speed, _accepted.ToArray(), checksum);
        var bytes = MessageCodec.Encode(message);
        byte[]? snapshot = null;
        var fallbackInterval = Math.Max(_options.SnapshotIntervalTicks, 20);
        foreach (var peer in _peers.Values)
        {
            if (peer.State != PeerState.Connected) continue;
            if (!peer.SnapshotOnly) SendEncoded(peer, bytes);
            else if (!advanced || _accepted.Count != 0 || Simulation.CurrentTick % fallbackInterval == 0)
            {
                snapshot ??= MessageCodec.Encode(CreateSnapshot() with { Fallback = true });
                SendEncoded(peer, snapshot);
                Stats.SnapshotsSent++;
                Stats.LastSnapshotBytes = snapshot.Length;
            }
        }
    }

    /// <summary>Sends a full snapshot to all connected peers now.</summary>
    public void BroadcastSnapshot()
    {
        _ticksSinceSnapshot = 0;
        if (!_peers.Values.Any(p => p.State == PeerState.Connected)) return;
        ++_snapshotSequence;
        var snapshot = CreateSnapshot();
        byte[]? normal = null, fallback = null;
        foreach (var peer in _peers.Values.Where(p => p.State == PeerState.Connected).ToList())
        {
            var message = peer.SnapshotOnly
                ? fallback ??= MessageCodec.Encode(snapshot with { Fallback = true })
                : normal ??= MessageCodec.Encode(snapshot);
            SendEncoded(peer, message);
            Stats.SnapshotsSent++;
            Stats.LastSnapshotBytes = message.Length;
        }
    }

    /// <summary>Pumps the transport: handshakes, messages, pings, timeouts. Does not tick the simulation.</summary>
    public void Poll()
    {
        if (_disposed) return;
        _transport.Poll();
        var now = _options.Clock();
        if (_ticksSincePoll >= _options.MaxTicksPerUpdate) _catchUpUntil = now + SyncDiagnostics.HoldSeconds;
        _ticksSincePoll = 0;
        while (_transport.TryReceive(out var e))
        {
            switch (e.Type)
            {
                case TransportEventType.Connected:
                    _peers[e.ConnectionId] = new RemotePeer(e.ConnectionId, e.RemoteSteamId, now);
                    break;
                case TransportEventType.Data:
                    if (_peers.TryGetValue(e.ConnectionId, out var peer)) HandleData(peer, e.Data!, now);
                    break;
                case TransportEventType.Disconnected:
                    RemovePeer(e.ConnectionId, e.Reason ?? "disconnected");
                    break;
            }
        }

        foreach (var peer in _peers.Values.ToList())
        {
            if (peer.State == PeerState.Handshaking && now - peer.ConnectedAt > _options.HandshakeTimeoutSeconds)
            {
                Reject(peer, RejectReason.HandshakeTimeout, "no hello received");
            }
            else if (peer.State == PeerState.Connected)
            {
                // Coalesce repeated requests per peer. Never wait for a guest to acknowledge a tick.
                if (peer.ResyncPending && now - peer.LastResyncAt >= 1)
                {
                    if (now - peer.LastResyncAt < 10) peer.SnapshotOnly = true;
                    SendSnapshot(peer);
                    peer.ResyncPending = false;
                    peer.LastResyncAt = now;
                }
                if (now - peer.LastReceivedAt > _options.TimeoutSeconds)
                {
                    Kick(peer, DisconnectReason.Timeout, "timed out");
                }
                else if (now - peer.LastPingSentAt >= _options.PingIntervalSeconds)
                {
                    peer.LastPingSentAt = now;
                    Send(peer, new PingMessage(ToTimestamp(now)));
                }
            }
        }
        if (_statusDirty || (_presence.AnyHolding && now - _lastStatusAt >= 1) || now - _lastStatusAt >= 5)
            BroadcastStatus(now);
        _transport.Poll();
    }

    /// <summary>Disconnects the peer controlling <paramref name="playerId"/>.</summary>
    public void Kick(int playerId, string detail = "kicked by host")
    {
        var peer = _peers.Values.FirstOrDefault(p => p.PlayerId == playerId && p.State == PeerState.Connected);
        if (peer is not null) Kick(peer, DisconnectReason.Kicked, detail);
    }

    /// <summary>Tells all peers the host is leaving and closes their connections.</summary>
    public void Shutdown(string detail = "host left")
    {
        _shuttingDown = true;
        foreach (var peer in _peers.Values.ToList()) Kick(peer, DisconnectReason.HostShutdown, detail);
        _transport.Poll();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Shutdown();
        _disposed = true;
    }

    private SnapshotMessage CreateSnapshot()
    {
        var payload = SaveGameSerializer.SerializeState(Simulation.State);
        return new SnapshotMessage(Simulation.CurrentTick, _snapshotSequence, (byte)Simulation.State.Speed, payload);
    }

    private void HandleData(RemotePeer peer, byte[] data, double now)
    {
        peer.LastReceivedAt = now;
        peer.BytesReceived += data.Length;
        Stats.BytesReceived += data.Length;
        Stats.MessagesReceived++;

        var result = MessageCodec.TryDecode(data);
        if (!result.Ok)
        {
            Stats.MalformedMessages++;
            if (result.Status == DecodeStatus.VersionMismatch)
                Reject(peer, RejectReason.ProtocolMismatch, $"client protocol {result.RemoteVersion}, host protocol {ProtocolConstants.ProtocolVersion}");
            else if (peer.State == PeerState.Handshaking)
                Reject(peer, RejectReason.ProtocolError, result.Error ?? "malformed message");
            else
                Kick(peer, DisconnectReason.ProtocolError, result.Error ?? "malformed message");
            return;
        }

        var message = result.Message!;
        if (peer.State == PeerState.Handshaking)
        {
            if (message is HelloMessage hello) HandleHello(peer, hello);
            else Reject(peer, RejectReason.ProtocolError, $"expected hello, got {message.Type}");
            return;
        }

        switch (message)
        {
            case ResyncRequestMessage when _options.UseReplay:
                ResyncRequests++;
                if (!peer.SnapshotOnly) peer.ResyncPending = true;
                break;
            case CommandMessage command:
                HandleCommand(peer, command);
                break;
            case ChatSendMessage chat:
                Deliver(_chat.Route(Simulation.State, peer.PlayerId, chat.Channel, chat.TargetPlayerId, chat.Text));
                break;
            case PingMessage ping:
                Send(peer, new PongMessage(ping.Timestamp));
                break;
            case PongMessage pong:
                var rtt = Math.Max(0, (now - FromTimestamp(pong.Timestamp)) * 1000.0);
                peer.JitterMs = SyncDiagnostics.Jitter(peer.RttMs, rtt);
                peer.RttMs = rtt;
                break;
            case DisconnectMessage bye:
                peer.LeavingVoluntarily = bye.Reason == DisconnectReason.ClientLeft;
                _transport.Disconnect(peer.ConnectionId, "client left: " + bye.Detail);
                RemovePeer(peer.ConnectionId, "left: " + bye.Detail);
                break;
            default:
                Stats.MalformedMessages++;
                Kick(peer, DisconnectReason.ProtocolError, $"unexpected {message.Type}");
                break;
        }
    }

    private void HandleHello(RemotePeer peer, HelloMessage hello)
    {
        if (hello.GameVersion != SaveGameSerializer.GameVersion)
        {
            Reject(peer, RejectReason.GameVersionMismatch, $"client {hello.GameVersion}, host {SaveGameSerializer.GameVersion}");
            return;
        }
        if (hello.ContentHash != Simulation.Content.ContentHash)
        {
            Reject(peer, RejectReason.ContentMismatch, "game data differs from the host");
            return;
        }
        var player = FindFreeSlot(peer.SteamId, hello.ReconnectToken);
        if (player is null)
        {
            Reject(peer, RejectReason.MatchFull, "no free player slot");
            return;
        }

        // A reconnect can arrive before the host noticed that the old connection died: replace it quietly.
        foreach (var stale in _peers.Values.Where(p => p != peer && p.State == PeerState.Connected && p.PlayerId == player.Id).ToList())
        {
            _transport.Disconnect(stale.ConnectionId, "replaced by reconnect");
            _peers.Remove(stale.ConnectionId);
        }

        var presence = _presence.Find(player.Id);
        var returning = presence is { Reserved: true };
        var wasHolding = _presence.AnyHolding;
        peer.PlayerId = player.Id;
        peer.Name = ChatRouter.Normalize(hello.PlayerName) is { Length: > 0 } name ? name[..Math.Min(name.Length, 32)] : player.Name;
        peer.State = PeerState.Connected;
        var token = _presence.Seat(player.Id, peer.Name);
        Send(peer, new WelcomeMessage(player.Id, LocalPlayerId, SaveGameSerializer.GameVersion,
            _options.UseReplay ? 0 : _options.SnapshotIntervalTicks, token));
        SendSnapshot(peer);
        PostSystemChat(returning ? $"{peer.Name} reconnected." : $"{peer.Name} joined the match.");
        if (wasHolding && !_presence.AnyHolding) PostSystemChat("Game resumed.");
        MarkPresenceChanged();
        PeerJoined?.Invoke(peer);
    }

    private void SendSnapshot(RemotePeer peer)
    {
        // Unicast joins and repairs must not create gaps in the shared broadcast sequence.
        if (_snapshotSequence == 0) _snapshotSequence = 1;
        var snapshot = MessageCodec.Encode(CreateSnapshot() with { Fallback = peer.SnapshotOnly });
        SendEncoded(peer, snapshot);
        Stats.SnapshotsSent++;
        Stats.LastSnapshotBytes = snapshot.Length;
    }

    /// <summary>Slot assignment by the host. A valid reconnect token reclaims its own slot, even while a stale
    /// connection still holds it (DD-078). A transport-verified Steam id reclaims its own slot (multiplayer
    /// saves). Otherwise: the lowest free human player id that is neither the host's, taken by a connected peer,
    /// reserved for a dropped player of this session, nor reserved for another Steam id.</summary>
    private PlayerState? FindFreeSlot(ulong steamId, byte[]? token)
    {
        var players = Simulation.State.Players;
        if (_presence.SlotForToken(token) is { } tokenSlot && tokenSlot != LocalPlayerId &&
            players.TryGetValue(tokenSlot, out var reclaimed) && !reclaimed.IsDefeated)
            return reclaimed;

        var taken = _peers.Values.Where(p => p.State == PeerState.Connected).Select(p => p.PlayerId).ToHashSet();
        var free = players.Values
            .Where(p => p.Kind == PlayerKind.Human && p.Id != LocalPlayerId && !p.IsDefeated && !taken.Contains(p.Id))
            .OrderBy(p => p.Id)
            .ToList();
        if (steamId != 0)
        {
            var own = free.FirstOrDefault(p => p.SteamId == steamId);
            if (own is not null) return own;
            return free.FirstOrDefault(p => p.SteamId is null or 0 && _presence.Find(p.Id)?.Reserved != true);
        }
        return free.FirstOrDefault(p => _presence.Find(p.Id)?.Reserved != true);
    }

    private void HandleCommand(RemotePeer peer, CommandMessage message)
    {
        IGameCommand command;
        try
        {
            command = CommandSerializer.Deserialize(message.CommandJson);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            Stats.MalformedMessages++;
            Send(peer, new CommandAckMessage(message.ClientSequence, false, CommandRejectReason.InvalidArgument, "unreadable command: " + ex.Message));
            return;
        }

        if (RemoteCommandPolicy.IsDevCommand(command))
        {
            Send(peer, new CommandAckMessage(message.ClientSequence, false, CommandRejectReason.DevOnly, "dev commands are not accepted from remote clients"));
            return;
        }

        // Identity comes from the connection: the command payload has no player id.
        var sequence = Simulation.Submit(peer.PlayerId, command);
        _pendingAcks[sequence] = (peer.ConnectionId, message.ClientSequence);
    }

    private void ResolveAcks(List<SimEvent> events)
    {
        if (_pendingAcks.Count == 0) return;
        foreach (var e in events)
        {
            if (e.Type != SimEventType.CommandRejected || !_pendingAcks.Remove(e.CommandSequence, out var pending)) continue;
            if (_peers.TryGetValue(pending.ConnectionId, out var peer))
                Send(peer, new CommandAckMessage(pending.ClientSequence, false, e.Reason, e.Message ?? ""));
        }
        foreach (var (_, pending) in _pendingAcks.OrderBy(kv => kv.Key))
        {
            if (_peers.TryGetValue(pending.ConnectionId, out var peer))
                Send(peer, new CommandAckMessage(pending.ClientSequence, true, CommandRejectReason.None, ""));
        }
        _pendingAcks.Clear();
    }

    private void SendEvents(List<SimEvent> events)
    {
        if (events.Count == 0) return;
        foreach (var peer in _peers.Values.Where(p => p.State == PeerState.Connected).ToList())
        {
            // Rejections of this peer's own commands already went out as CommandAck.
            var relevant = events.Where(e => (e.PlayerId == 0 || e.PlayerId == peer.PlayerId) && e.Type != SimEventType.CommandRejected).ToList();
            for (var i = 0; i < relevant.Count; i += ProtocolConstants.MaxEventsPerMessage)
                Send(peer, new EventsMessage(relevant.GetRange(i, Math.Min(ProtocolConstants.MaxEventsPerMessage, relevant.Count - i))));
        }
    }

    private void Reject(RemotePeer peer, RejectReason reason, string detail)
    {
        Send(peer, new RejectMessage(reason, detail, ProtocolConstants.ProtocolVersion));
        _transport.Disconnect(peer.ConnectionId, $"rejected: {reason}");
        _peers.Remove(peer.ConnectionId);
    }

    private void Kick(RemotePeer peer, DisconnectReason reason, string detail)
    {
        Send(peer, new DisconnectMessage(reason, detail));
        _transport.Disconnect(peer.ConnectionId, $"{reason}: {detail}");
        RemovePeer(peer.ConnectionId, $"{reason}: {detail}", kicked: reason == DisconnectReason.Kicked);
    }

    private void RemovePeer(int connectionId, string reason, bool kicked = false)
    {
        if (!_peers.Remove(connectionId, out var peer)) return;
        if (peer.State != PeerState.Connected) return;
        if (!_shuttingDown) UpdatePresenceAfterLeave(peer, kicked);
        PeerLeft?.Invoke(peer, reason);
    }

    private void UpdatePresenceAfterLeave(RemotePeer peer, bool kicked)
    {
        var name = peer.Name;
        if (kicked)
        {
            _presence.Revoke(peer.PlayerId);
            _chat.Forget(peer.PlayerId);
            PostSystemChat($"{name} was removed by the host.");
        }
        else if (peer.LeavingVoluntarily)
        {
            _presence.Drop(peer.PlayerId, PresenceState.Left, null);
            PostSystemChat($"{name} left the match. They can rejoin.");
        }
        else
        {
            var match = Simulation.State.Match;
            var defeated = Simulation.State.Players.GetValueOrDefault(peer.PlayerId)?.IsDefeated == true;
            var hold = match.DisconnectPolicy == DisconnectPolicy.PauseAndWait && !defeated;
            _presence.Drop(peer.PlayerId, PresenceState.Reconnecting, hold ? _options.Clock() + WaitSeconds : null);
            PostSystemChat(hold
                ? $"{name} lost connection. Game paused for up to {WaitSeconds} s while they reconnect."
                : $"{name} lost connection. The match continues; they can rejoin.");
        }
        MarkPresenceChanged();
    }

    private void Send(RemotePeer peer, NetMessage message) => SendEncoded(peer, MessageCodec.Encode(message));

    private void SendEncoded(RemotePeer peer, byte[] data)
    {
        if (!_transport.Send(peer.ConnectionId, data)) return;
        peer.BytesSent += data.Length;
        Stats.BytesSent += data.Length;
        Stats.MessagesSent++;
    }

    internal static ulong ToTimestamp(double seconds) => (ulong)Math.Max(0, seconds * 1_000_000.0);

    internal static double FromTimestamp(ulong timestamp) => timestamp / 1_000_000.0;
}

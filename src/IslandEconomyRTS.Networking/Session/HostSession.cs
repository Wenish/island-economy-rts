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
    /// <summary>The state is checked in this many parts spread over the interval, so no tick hashes all of it.</summary>
    public byte ChecksumParts { get; init; } = 10;

    /// <summary>Send ordered accepted commands each tick instead of periodic full snapshots.</summary>
    public bool UseReplay { get; init; }

    public double PingIntervalSeconds { get; init; } = 1.0;
    public double TimeoutSeconds { get; init; } = 15.0;
    public double HandshakeTimeoutSeconds { get; init; } = 10.0;

    /// <summary>Catch-up cap per <see cref="HostSession.Update"/> call (avoids spiral of death after hitches).</summary>
    public int MaxTicksPerUpdate { get; init; } = 10;

    /// <summary>Monotonic seconds; inject for tests. Only used for ping/timeouts/tick pacing, never by the sim.</summary>
    public Func<double> Clock { get; init; } = NetClock.Now;

    /// <summary>DD-079: total connections including the host; above the player count the rest may spectate a
    /// running match. 0 = players only (no spectators). A lobby session uses the lobby's value.</summary>
    public int MaxConnections { get; init; }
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
    /// <summary>Simulation player assigned by the host (0 while handshaking, in the lobby and for spectators).</summary>
    public int PlayerId { get; internal set; }
    /// <summary>DD-079: lobby member / spectator id (from <see cref="ProtocolConstants.MemberIdBase"/>), 0 if none.</summary>
    public int MemberId { get; internal set; }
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
    private readonly string _contentHash;
    private GameSimulation? _simulation;
    private int _maxConnections;
    private bool _seatsFromLobby;
    private int _nextMemberId = ProtocolConstants.MemberIdBase + 1;
    private int _lobbyVersionSent = -1;
    private double _lastLobbyAt = double.NegativeInfinity;

    public HostSession(GameSimulation simulation, ITransport transport, HostSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? new HostSessionOptions();
        if (_options.SnapshotIntervalTicks <= 0) throw new ArgumentOutOfRangeException(nameof(options));
        _contentHash = simulation.Content.ContentHash;
        _chat = new ChatRouter(_options.Clock);
        _maxConnections = _options.MaxConnections;
        BeginMatch(simulation, _options.LocalPlayerId ?? simulation.State.Match.HostPlayerId);
    }

    /// <summary>DD-079: opens the pre-match lobby. Clients join as lobby members; <see cref="StartMatch"/> creates the
    /// match from the lobby's seats on the same connections.</summary>
    public HostSession(string contentHash, ITransport transport, LobbyState lobby, HostSessionOptions? options = null)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _options = options ?? new HostSessionOptions();
        if (_options.SnapshotIntervalTicks <= 0) throw new ArgumentOutOfRangeException(nameof(options));
        _contentHash = contentHash;
        _chat = new ChatRouter(_options.Clock);
        Lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _maxConnections = lobby.MaxConnections;
    }

    private void BeginMatch(GameSimulation simulation, int localPlayerId)
    {
        _simulation = simulation;
        LocalPlayerId = localPlayerId;
        foreach (var player in simulation.State.Players.Values.Where(p => p.Kind == PlayerKind.Human).OrderBy(p => p.Id))
        {
            if (player.Id == LocalPlayerId) _presence.Seat(player.Id, player.Name);
            else _presence.Ensure(player.Id, player.Name);
        }
    }

    /// <summary>The pre-match lobby; null once the match runs (DD-079).</summary>
    public LobbyState? Lobby { get; private set; }
    public bool InLobby => _simulation is null;

    /// <summary>Raised when the match started from the lobby.</summary>
    public event Action? MatchStarted;

    /// <summary>DD-079: starts the match from the lobby on the existing connections. Seated members receive their
    /// player id and reconnect token, everyone else becomes a spectator (player id 0).</summary>
    public void StartMatch(GameSimulation simulation, LobbyStartPlan plan)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        ArgumentNullException.ThrowIfNull(plan);
        if (Lobby is not { } lobby) throw new InvalidOperationException("The match already started.");
        if (simulation.Content.ContentHash != _contentHash) throw new ArgumentException("Simulation content differs from the lobby.");
        if (simulation.State.Match.HostPlayerId != plan.HostPlayerId) throw new ArgumentException("Host player differs from the lobby plan.");
        _maxConnections = lobby.MaxConnections;
        _seatsFromLobby = true;
        _nextMemberId = lobby.Members.Max(m => m.MemberId) + 1;
        Lobby = null;
        BeginMatch(simulation, plan.HostPlayerId);
        foreach (var peer in _peers.Values.Where(p => p.State == PeerState.Connected).ToList())
        {
            var playerId = plan.PlayerByMember.GetValueOrDefault(peer.MemberId);
            if (playerId != 0 && !simulation.State.Players.ContainsKey(playerId)) playerId = 0;
            peer.PlayerId = playerId;
            var token = playerId != 0 ? _presence.Seat(playerId, peer.Name) : null;
            Send(peer, new WelcomeMessage(playerId, LocalPlayerId, SaveGameSerializer.GameVersion,
                _options.UseReplay ? 0 : _options.SnapshotIntervalTicks, token, peer.MemberId));
            SendSnapshot(peer);
        }
        MarkPresenceChanged();
        MatchStarted?.Invoke();
    }

    /// <summary>Host only: replaces the lobby settings (new matches).</summary>
    public void SetLobbyConfig(MatchConfig config) => RequireLobby().SetConfig(config);

    /// <summary>Host only: total connections including the host and spectators.</summary>
    public void SetMaxConnections(int value) => RequireLobby().SetMaxConnections(value);

    /// <summary>The host takes a free player slot itself. Returns an explanation if that is not possible.</summary>
    public string? TakeSlot(int slotIndex) => RequireLobby().TakeSlot(RequireLobby().HostMemberId, slotIndex);

    /// <summary>The host goes back to the spectators (it needs a slot again before it can start).</summary>
    public bool LeaveSlot() => RequireLobby().LeaveSlot(RequireLobby().HostMemberId);

    /// <summary>Host only: sends a lobby member (or the host itself) to the spectators.</summary>
    public bool MoveToSpectators(int memberId)
    {
        var lobby = RequireLobby();
        if (lobby.Find(memberId) is not { IsSpectator: false } member || !lobby.LeaveSlot(memberId)) return false;
        if (memberId != lobby.HostMemberId) PostSystemChat($"The host moved {member.Name} to the spectators.");
        return true;
    }

    /// <summary>Host only: seats a lobby member (usually a spectator) in a free player slot. Returns an explanation
    /// if that is not possible. The member can still leave or switch the slot itself.</summary>
    public string? SeatMember(int memberId, int slotIndex)
    {
        var lobby = RequireLobby();
        if (lobby.Find(memberId) is not { } member) return "Unknown lobby member.";
        if (member.SlotIndex == slotIndex) return null;
        var error = lobby.TakeSlot(memberId, slotIndex);
        if (error is null && memberId != lobby.HostMemberId) PostSystemChat($"The host seated {member.Name} in slot {slotIndex + 1}.");
        return error;
    }

    /// <summary>Disconnects a lobby member or spectator.</summary>
    public void KickMember(int memberId, string detail = "kicked by host")
    {
        var peer = _peers.Values.FirstOrDefault(p => p.MemberId == memberId && p.State == PeerState.Connected);
        if (peer is not null) Kick(peer, DisconnectReason.Kicked, detail);
    }

    private LobbyState RequireLobby() => Lobby ?? throw new InvalidOperationException("The match already started.");

    /// <summary>The id the host's own chat lines use: its member id in the lobby, its player id in the match.</summary>
    public int LocalChatId => Lobby?.HostMemberId ?? LocalPlayerId;

    private int ChatIdOf(RemotePeer peer) => InLobby || peer.PlayerId == 0 ? peer.MemberId : peer.PlayerId;

    // DD-079: lobby members (team of their slot, spectators share one), or the match's human players plus spectators.
    private List<ChatParticipant> Participants()
    {
        if (Lobby is { } lobby)
        {
            return lobby.Members.Select(m => new ChatParticipant(m.MemberId,
                m.SlotIndex >= 0 && lobby.Config.Slots.FirstOrDefault(s => s.SlotIndex == m.SlotIndex) is { } slot ? slot.Team : ChatParticipant.SpectatorTeam))
                .ToList();
        }
        var list = ChatRouter.Humans(Simulation.State);
        list.AddRange(Spectators.Select(p => new ChatParticipant(p.MemberId, ChatParticipant.SpectatorTeam)));
        return list;
    }

    /// <summary>Connected spectators of the running match (DD-079).</summary>
    public IEnumerable<RemotePeer> Spectators =>
        InLobby ? [] : _peers.Values.Where(p => p.State == PeerState.Connected && p.PlayerId == 0 && p.MemberId != 0);

    private bool CanSpectate => _maxConnections > 0 && _peers.Values.Count(p => p.State == PeerState.Connected) + 1 < _maxConnections;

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
        foreach (var spectator in Spectators.Take(ProtocolConstants.MaxStatusEntries - entries.Count))
            entries.Add(new PresenceEntry(spectator.MemberId, spectator.Name, PresenceState.Connected, (int)Math.Max(0, spectator.RttMs)));
        var bytes = MessageCodec.Encode(new SessionStatusMessage(entries, _presence.AnyHolding, _presence.SecondsRemaining(now)));
        foreach (var peer in _peers.Values.Where(p => p.State == PeerState.Connected).ToList()) SendEncoded(peer, bytes);
    }

    /// <summary>The running match; throws while the session is still in the lobby (<see cref="InLobby"/>).</summary>
    public GameSimulation Simulation => _simulation ?? throw new InvalidOperationException("The match has not started yet.");
    /// <summary>The host's own player (0 while in the lobby).</summary>
    public int LocalPlayerId { get; private set; }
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
    public void SendLocalChat(ChatChannel channel, int targetId, string text) =>
        Deliver(_chat.Route(Participants(), LocalChatId, channel, targetId, text));

    /// <summary>Posts a system line (sender 0) to everyone: lobby members, or human players and spectators.</summary>
    public void PostSystemChat(string text) => Deliver(ChatRouter.SystemLine(Participants(), text));

    private void Deliver(ChatRoute? route)
    {
        if (route is null || route.Message.Text.Length == 0) return;
        byte[]? encoded = null;
        var local = LocalChatId;
        foreach (var id in route.Recipients)
        {
            if (id == local)
            {
                _localChat.Add(route.Message);
                continue;
            }
            var peer = _peers.Values.FirstOrDefault(p => p.State == PeerState.Connected && ChatIdOf(p) == id);
            if (peer is not null) SendEncoded(peer, encoded ??= MessageCodec.Encode(route.Message));
        }
    }

    private void Reply(RemotePeer peer, string text)
    {
        var id = ChatIdOf(peer);
        Deliver(new ChatRoute(new ChatMessage(0, ChatChannel.Private, id, text), [id]));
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
        if (InLobby || IsHoldingForReconnect)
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
        var parts = Math.Max(_options.ChecksumParts, (byte)1);
        var step = Math.Max(_options.ChecksumIntervalTicks / parts, 1);
        var part = (byte)(Simulation.CurrentTick / step % parts);
        var checksum = advanced && _options.ChecksumIntervalTicks > 0 && Simulation.CurrentTick % step == 0 &&
            _peers.Values.Any(p => p.State == PeerState.Connected && !p.SnapshotOnly)
            ? ReplayChecksum.Compute(Simulation.State, part, parts) : Array.Empty<byte>();
        var message = new ReplayMessage(Simulation.CurrentTick, ++_snapshotSequence,
            (byte)Simulation.State.Speed, _accepted.ToArray(), checksum) { ChecksumPart = part, ChecksumParts = parts };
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
        if (Lobby is { } lobby)
        {
            if (lobby.Version != _lobbyVersionSent || now - _lastLobbyAt >= 2) BroadcastLobby(lobby, now);
        }
        else if (_statusDirty || (_presence.AnyHolding && now - _lastStatusAt >= 1) || now - _lastStatusAt >= 5)
        {
            BroadcastStatus(now);
        }
        _transport.Poll();
    }

    /// <summary>Raised when the lobby changed (members, seats, settings); the host UI refreshes.</summary>
    public event Action? LobbyChanged;

    private void BroadcastLobby(LobbyState lobby, double now)
    {
        var changed = lobby.Version != _lobbyVersionSent;
        _lobbyVersionSent = lobby.Version;
        _lastLobbyAt = now;
        foreach (var peer in _peers.Values.Where(p => p.State == PeerState.Connected))
            lobby.SetRtt(peer.MemberId, (int)Math.Max(0, peer.RttMs));
        var connected = _peers.Values.Where(p => p.State == PeerState.Connected).ToList();
        if (connected.Count > 0)
        {
            var bytes = MessageCodec.Encode(lobby.ToMessage());
            foreach (var peer in connected) SendEncoded(peer, bytes);
        }
        if (changed) LobbyChanged?.Invoke();
    }

    /// <summary>Disconnects the peer controlling <paramref name="playerId"/>.</summary>
    public void Kick(int playerId, string detail = "kicked by host")
    {
        if (playerId <= 0) return;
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
            case LobbyActionMessage action:
                if (Lobby is not { } lobby) break; // late action after the start: harmless
                var error = action.Kind switch
                {
                    LobbyActionKind.TakeSlot => lobby.TakeSlot(peer.MemberId, action.SlotIndex),
                    LobbyActionKind.LeaveSlot => lobby.LeaveSlot(peer.MemberId) ? null : "You are not in the lobby.",
                    LobbyActionKind.SetReady => lobby.SetReady(peer.MemberId, action.SlotIndex != 0),
                    LobbyActionKind.SetColor => lobby.SetColor(peer.MemberId, action.SlotIndex),
                    _ => "Unknown lobby action.",
                };
                if (error is not null) Reply(peer, error);
                break;
            case ResyncRequestMessage or CommandMessage when InLobby:
                break;
            case ResyncRequestMessage when _options.UseReplay:
                ResyncRequests++;
                if (!peer.SnapshotOnly) peer.ResyncPending = true;
                break;
            case CommandMessage command:
                HandleCommand(peer, command);
                break;
            case ChatSendMessage chat:
                Deliver(_chat.Route(Participants(), ChatIdOf(peer), chat.Channel, chat.TargetPlayerId, chat.Text));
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
        if (hello.ContentHash != _contentHash)
        {
            Reject(peer, RejectReason.ContentMismatch, "game data differs from the host");
            return;
        }
        if (Lobby is { } lobby)
        {
            JoinLobby(peer, hello, lobby);
            return;
        }
        var player = FindFreeSlot(peer.SteamId, hello.ReconnectToken);
        if (player is null)
        {
            if (CanSpectate) JoinAsSpectator(peer, hello);
            else Reject(peer, _maxConnections > 0 ? RejectReason.LobbyFull : RejectReason.MatchFull, "no free player slot");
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
        peer.MemberId = _nextMemberId++;
        peer.Name = CleanName(hello.PlayerName, player.Name);
        peer.State = PeerState.Connected;
        var token = _presence.Seat(player.Id, peer.Name);
        Send(peer, new WelcomeMessage(player.Id, LocalPlayerId, SaveGameSerializer.GameVersion,
            _options.UseReplay ? 0 : _options.SnapshotIntervalTicks, token, peer.MemberId));
        SendSnapshot(peer);
        PostSystemChat(returning ? $"{peer.Name} reconnected." : $"{peer.Name} joined the match.");
        if (wasHolding && !_presence.AnyHolding) PostSystemChat("Game resumed.");
        MarkPresenceChanged();
        PeerJoined?.Invoke(peer);
    }

    private static string CleanName(string? name, string fallback) =>
        ChatRouter.Normalize(name) is { Length: > 0 } clean ? clean[..Math.Min(clean.Length, 32)] : fallback;

    // DD-079: everyone enters the lobby as a spectator; the lobby auto-assigns a free player slot if possible.
    private void JoinLobby(RemotePeer peer, HelloMessage hello, LobbyState lobby)
    {
        if (lobby.IsFull)
        {
            Reject(peer, RejectReason.LobbyFull, $"the lobby is full ({lobby.MaxConnections} connections)");
            return;
        }
        var name = CleanName(hello.PlayerName, "Player");
        var unique = name;
        for (var n = 2; lobby.Members.Any(m => string.Equals(m.Name, unique, StringComparison.OrdinalIgnoreCase)); n++)
            unique = $"{name} ({n})";
        peer.Name = unique;
        var member = lobby.AddMember(unique, peer.SteamId, peer.ConnectionId);
        peer.MemberId = member.MemberId;
        peer.State = PeerState.Connected;
        Send(peer, new LobbyWelcomeMessage(member.MemberId, SaveGameSerializer.GameVersion));
        PostSystemChat($"{unique} joined the lobby.");
        PeerJoined?.Invoke(peer);
    }

    // DD-079: a running match accepts spectators up to the host's max connections. They get no player slot.
    private void JoinAsSpectator(RemotePeer peer, HelloMessage hello)
    {
        peer.PlayerId = 0;
        peer.MemberId = _nextMemberId++;
        peer.Name = CleanName(hello.PlayerName, "Spectator");
        peer.State = PeerState.Connected;
        Send(peer, new WelcomeMessage(0, LocalPlayerId, SaveGameSerializer.GameVersion,
            _options.UseReplay ? 0 : _options.SnapshotIntervalTicks, null, peer.MemberId));
        SendSnapshot(peer);
        PostSystemChat($"{peer.Name} is now spectating.");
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
            if (_seatsFromLobby) return null;
            return free.FirstOrDefault(p => p.SteamId is null or 0 && _presence.Find(p.Id)?.Reserved != true);
        }
        // DD-079: after a lobby, slots are only chosen in the lobby; newcomers spectate.
        if (_seatsFromLobby) return null;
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

        if (peer.PlayerId == 0)
        {
            Send(peer, new CommandAckMessage(message.ClientSequence, false, CommandRejectReason.NotAuthorized, "spectators cannot give orders"));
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
        if (Lobby is { } lobby)
        {
            lobby.Remove(peer.MemberId);
            _chat.Forget(peer.MemberId);
            if (!_shuttingDown) PostSystemChat(kicked ? $"{peer.Name} was removed by the host." : $"{peer.Name} left the lobby.");
        }
        else if (peer.PlayerId == 0)
        {
            _chat.Forget(peer.MemberId);
            if (!_shuttingDown)
            {
                PostSystemChat(kicked ? $"{peer.Name} was removed by the host." : $"{peer.Name} stopped spectating.");
                MarkPresenceChanged();
            }
        }
        else if (!_shuttingDown)
        {
            UpdatePresenceAfterLeave(peer, kicked);
        }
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
                : $"{name} lost connection. The match goes on and they can rejoin.");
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

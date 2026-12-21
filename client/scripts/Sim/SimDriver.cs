using System.Diagnostics;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Sim;

public enum DriverMode
{
    /// <summary>Singleplayer: the local simulation is ticked here.</summary>
    Local,
    /// <summary>Multiplayer host: local simulation ticked through <see cref="HostSession.TickOnce"/>.</summary>
    Host,
    /// <summary>Guest replica paced by the ordered stream of host decisions.</summary>
    Client,
}

/// <summary>Match driver. Local/Host: advances the authoritative simulation with a fixed 20 Hz accumulator scaled
/// by the game speed (pause/1x/2x/4x); while paused it still ticks at 20 Hz so queued commands (e.g. unpause) are
/// processed. The guest replays confirmed ticks. Local prediction affects rendering only.</summary>
public sealed partial class SimDriver : Node
{
    /// <summary>Max ticks per rendered frame; beyond that the sim slows down instead of spiralling.</summary>
    public const int MaxCatchUpTicks = 12;

    private double _accumulator;
    private int _gridVersion;
    private readonly Stopwatch _tickWatch = new();
    private double _tpsWindow;
    private long _tpsTicks;
    private ClientSession? _client;
    private HostSession? _host;
    private uint _appliedSequence;

    public DriverMode Mode { get; private set; } = DriverMode.Local;
    public GameSimulation Sim { get; private set; } = null!;
    public ContentDatabase Content => Sim.Content;
    public int LocalPlayerId { get; private set; }
    public ShipPrediction? Prediction { get; private set; }
    public HostSession? Host => _host;
    public ClientSession? Client => _client;

    /// <summary>DD-079: watching someone else's match (player id 0); no commands, no own build UI.</summary>
    public bool IsSpectator => Mode == DriverMode.Client && LocalPlayerId == 0;

    /// <summary>Id of the local sender in chat: the player id, or the member id (>= 1000) for spectators.</summary>
    public int LocalChatId => IsSpectator ? _client!.MemberId : LocalPlayerId;

    /// <summary>Exploration for display: spectators see every island.</summary>
    public bool IsExplored(string islandId) => IsSpectator || Simulation.Systems.ExplorationRules.IsExplored(Sim, LocalPlayerId, islandId);

    /// <summary>0..1 position between the previous and the current state (tick or snapshot).</summary>
    public float InterpolationAlpha { get; private set; } = 1f;

    /// <summary>Changes whenever buildings/roads/territory/forest change (renderers rebuild on change). Local and
    /// host: the sim's <c>Grid.Version</c>; guests follow the replica grid and invalidate on replacement.</summary>
    public int GridVersion => Mode == DriverMode.Client ? _gridVersion : Sim.Grid.Version;

    /// <summary>Like <see cref="GridVersion"/>, but unchanged when only a plant's regrowth time changes (felled tree,
    /// harvested field). Renderers of buildings, roads, territory and the minimap key on this.</summary>
    public int LayoutVersion => Mode == DriverMode.Client ? _layoutVersion : Sim.Grid.LayoutVersion;
    private int _layoutVersion;

    /// <summary>Total ticks driven by this node (including paused ticks) / snapshots applied on clients.</summary>
    public long DrivenTicks { get; private set; }

    /// <summary>Set if a tick threw; the driver stops ticking (smoke test reports it).</summary>
    public string? FatalError { get; private set; }

    /// <summary>Set when the network session ended (client: host gone / kicked / timeout).</summary>
    public string? ConnectionLost { get; private set; }

    /// <summary>Debug stats: average and max tick time (ms) over the last second, ticks per real second.</summary>
    public double TickMsAvg { get; private set; }
    public double TickMsMax { get; private set; }
    public double TicksPerSecondMeasured { get; private set; }
    private double _tickMsSum, _tickMsMaxWindow;
    private int _tickMsCount;

    /// <summary>The local player may change the game speed (singleplayer, or the multiplayer host).</summary>
    public bool CanControlSpeed => Mode != DriverMode.Client;

    /// <summary>The local process owns the authoritative state (can save).</summary>
    public bool IsAuthoritative => Mode != DriverMode.Client;

    /// <summary>Raised right before each tick / snapshot swap (renderers capture previous positions).</summary>
    public event Action? BeforeTick;

    /// <summary>Raised after a client snapshot replaced <see cref="Sim"/>.</summary>
    public event Action? SnapshotApplied;

    /// <summary>Sim events after each processed frame, in emission order.</summary>
    public event Action<SimEvent>? EventRaised;

    /// <summary>Host: a remote player joined (name) / left (name, reason).</summary>
    public event Action<string>? PeerJoined;
    public event Action<string, string>? PeerLeft;

    public void Initialize(GameSimulation sim, int localPlayerId)
    {
        Sim = sim;
        LocalPlayerId = localPlayerId;
        Mode = DriverMode.Local;
        ProcessPriority = -100; // tick before renderers read state
    }

    public bool WaitingForPlayers { get; private set; }

    /// <summary>DD-078: chat lines for the local player (host and guest alike), raised once per line.</summary>
    public event Action<ChatMessage>? ChatReceived;

    public bool IsNetworked => Mode != DriverMode.Local;

    /// <summary>Sends a chat line; the host routes it. False if the line was not sent (offline, empty).</summary>
    public bool SendChat(ChatChannel channel, int targetPlayerId, string text)
    {
        if (_host is not null)
        {
            _host.SendLocalChat(channel, targetPlayerId, text);
            return true;
        }
        return _client?.SendChat(channel, targetPlayerId, text) == true;
    }

    /// <summary>Connection state of all human slots (host: live; guest: last status from the host).</summary>
    public IReadOnlyList<PresenceEntry> Presence
    {
        get
        {
            if (_host is not null)
                return _host.Presence.Select(p => new PresenceEntry(p.PlayerId, p.Name, p.State,
                    (int)Math.Max(0, _host.Peers.FirstOrDefault(x => x.PlayerId == p.PlayerId && x.State == PeerState.Connected)?.RttMs ?? 0)))
                    .Concat(_host.Spectators.Select(s => new PresenceEntry(s.MemberId, s.Name, PresenceState.Connected, (int)Math.Max(0, s.RttMs))))
                    .ToList();
            return _client?.LatestStatus?.Entries ?? [];
        }
    }

    /// <summary>The host holds the match for a dropped player (lobby option "Pause and wait").</summary>
    public bool HoldingForReconnect => _host?.IsHoldingForReconnect ?? _client?.LatestStatus?.HoldingForReconnect ?? false;

    public int HoldSecondsRemaining => _host?.HoldSecondsRemaining ?? _client?.LatestStatus?.SecondsRemaining ?? 0;

    private void DrainChat()
    {
        var lines = _host?.DrainLocalChat() ?? _client?.DrainChat();
        if (lines is null) return;
        foreach (var line in lines) ChatReceived?.Invoke(line);
    }

    public void InitializeHost(HostSession host)
    {
        Initialize(host.Simulation, host.LocalPlayerId);
        Mode = DriverMode.Host;
        _host = host;
        WaitingForPlayers = true;
        host.PeerJoined += p => PeerJoined?.Invoke(p.Name);
        host.PeerLeft += (p, reason) => PeerLeft?.Invoke(p.Name, reason);
    }

    /// <summary>Client mode; requires a received snapshot (<see cref="ClientSession.Latest"/>).</summary>
    public void InitializeClient(ClientSession client, ContentDatabase content)
    {
        var latest = client.Latest ?? throw new InvalidOperationException("Client session has no snapshot yet.");
        _client = client;
        Mode = DriverMode.Client;
        LocalPlayerId = client.PlayerId;
        Prediction = new ShipPrediction(LocalPlayerId);
        ProcessPriority = -100;
        Sim = client.Replica ?? GameSimulation.FromState(content, latest.State);
        client.BeforeReplayTick += CaptureReplica;
        client.SnapshotReceived += ApplySnapshot;
        _appliedSequence = latest.Sequence;
        _gridVersion = 1;
        _layoutVersion = 1;
    }

    /// <summary>DD-078: swaps in a reconnected client session (same player slot) and replaces the world with its
    /// first snapshot. Renderers rebuild because grid and layout versions change.</summary>
    public void ReattachClient(ClientSession client)
    {
        var latest = client.Latest ?? throw new InvalidOperationException("Client session has no snapshot yet.");
        if (_client is not null)
        {
            _client.BeforeReplayTick -= CaptureReplica;
            _client.SnapshotReceived -= ApplySnapshot;
        }
        BeforeTick?.Invoke();
        _client = client;
        LocalPlayerId = client.PlayerId;
        Prediction = new ShipPrediction(LocalPlayerId);
        Sim = client.Replica ?? GameSimulation.FromState(Content, latest.State);
        client.BeforeReplayTick += CaptureReplica;
        client.SnapshotReceived += ApplySnapshot;
        _appliedSequence = latest.Sequence;
        _gridVersion++;
        _layoutVersion++;
        ConnectionLost = null;
        SnapshotApplied?.Invoke();
    }

    /// <summary>Submits a command for the local player (host: into the sim queue; client: to the host).</summary>
    public long Submit(IGameCommand command)
    {
        if (IsSpectator) return 0;
        if (Mode == DriverMode.Client)
        {
            var sequence = _client!.SubmitCommand(command);
            Prediction?.Submit(Sim, sequence, command);
            return sequence;
        }
        return Sim.Submit(LocalPlayerId, command);
    }

    /// <summary>Dry-run validation for immediate UI feedback (never mutates state; clients validate against
    /// the latest snapshot, the host re-validates authoritatively).</summary>
    public CommandResult Validate(IGameCommand command) => Sim.Validate(LocalPlayerId, command);

    public void SetSpeed(int speed)
    {
        if (CanControlSpeed) Submit(new SetGameSpeedCommand(speed));
    }

    public override void _Process(double delta)
    {
        if (Sim is null || FatalError is not null) return;
        FrameProfile.Frame(delta, GridVersion, () => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"\"mode\":\"{Mode}\",\"tick\":{Sim.CurrentTick},\"speed\":{(int)Sim.State.Speed},\"buildings\":{Sim.State.Buildings.Count},\"vegetation\":{Sim.State.Vegetation.Count},\"carts\":{Sim.State.Carts.Count},\"ships\":{Sim.State.Ships.Count}"));
        var profileStart = FrameProfile.Now();
        if (Mode == DriverMode.Client) ProcessClient(delta);
        else ProcessAuthoritative(delta);
        DrainChat();
        UpdateStats(delta);
        FrameProfile.Add("SimDriver", profileStart);
    }

    private void ProcessAuthoritative(double delta)
    {
        _host?.Poll();
        if (WaitingForPlayers && _host is not null)
        {
            if (MatchLauncher.Current?.RequiredRemotePlayers.Any(id => !_host.Peers.Any(p => p.PlayerId == id)) == true) return;
            WaitingForPlayers = false;
        }
        // DD-078: lobby option "Pause and wait" holds the match while a dropped player reconnects.
        if (_host?.IsHoldingForReconnect == true)
        {
            _accumulator = 0;
            InterpolationAlpha = 1f;
            foreach (var e in _host.DrainLocalEvents()) EventRaised?.Invoke(e);
            return;
        }
        var rate = Sim.IsPaused ? SimConstants.TicksPerSecond : Sim.TicksPerRealSecond;
        _accumulator += delta * rate;
        var ticks = (int)_accumulator;
        if (ticks > MaxCatchUpTicks)
        {
            ticks = MaxCatchUpTicks;
            _accumulator = ticks + (_accumulator - Math.Floor(_accumulator));
        }

        for (var i = 0; i < ticks; i++)
        {
            BeforeTick?.Invoke();
            _tickWatch.Restart();
            try
            {
                if (_host is not null) _host.TickOnce();
                else Sim.Tick();
            }
            catch (Exception e)
            {
                FatalError = e.ToString();
                GD.PushError($"Simulation tick failed: {e}");
                return;
            }
            var ms = _tickWatch.Elapsed.TotalMilliseconds;
            FrameProfile.AddMs("sim.tick", ms);
            _tickMsSum += ms;
            _tickMsCount++;
            if (ms > _tickMsMaxWindow) _tickMsMaxWindow = ms;
            DrivenTicks++;
            _tpsTicks++;
        }
        _accumulator -= ticks;
        InterpolationAlpha = Sim.IsPaused ? 1f : (float)Math.Clamp(_accumulator, 0, 1);
        _host?.Poll();

        if (_host is not null)
        {
            foreach (var e in _host.DrainLocalEvents()) EventRaised?.Invoke(e);
        }
        else if (Sim.PendingEvents.Count > 0)
        {
            foreach (var e in Sim.DrainEvents()) EventRaised?.Invoke(e);
        }
    }

    public override void _ExitTree()
    {
        if (_client == null) return;
        _client.BeforeReplayTick -= CaptureReplica;
        _client.SnapshotReceived -= ApplySnapshot;
    }

    private void CaptureReplica() => BeforeTick?.Invoke();

    private void ApplySnapshot(SnapshotFrame frame)
    {
        BeforeTick?.Invoke();
        // Compare the live pre-repair state. It may have changed since the last full snapshot.
        if (GridFingerprint(Sim.State) != GridFingerprint(frame.State))
        {
            _gridVersion++;
            _layoutVersion++;
        }
        Sim = _client!.Replica ?? GameSimulation.FromState(Content, frame.State);
        SnapshotApplied?.Invoke();
    }

    private void ProcessClient(double delta)
    {
        var client = _client!;
        var grid = Sim.Grid.Version;
        var layout = Sim.Grid.LayoutVersion;
        var steps = client.ReplaySteps;
        var snapshots = client.Stats.SnapshotsReceived;
        var requests = client.ResyncRequests;
        _tickWatch.Restart();
        try
        {
            client.Poll();
        }
        catch (Exception e)
        {
            FatalError = "Network state could not be applied: " + e;
            GD.PushError(FatalError);
            return;
        }
        if (client.State is ClientConnectionState.Disconnected or ClientConnectionState.Rejected)
        {
            Prediction = null;
            ConnectionLost ??= client.StatusDetail ?? client.DisconnectReason?.ToString() ?? "connection closed";
            return;
        }

        if (requests != client.ResyncRequests && client.LastResync is { } info)
            GD.Print($"Network resync #{client.ResyncRequests}: {info.Reason} at host tick {info.Tick}, sequence {info.Sequence} {info.Detail}");

        var updates = client.ReplaySteps - steps + client.Stats.SnapshotsReceived - snapshots;
        if (updates > 0)
        {
            if (Sim.Grid.Version != grid) _gridVersion++;
            if (Sim.Grid.LayoutVersion != layout) _layoutVersion++;
            var ms = _tickWatch.Elapsed.TotalMilliseconds;
            _tickMsSum += ms;
            _tickMsCount += (int)updates;
            _tickMsMaxWindow = Math.Max(_tickMsMaxWindow, ms);
            _appliedSequence = client.Latest!.Sequence;
            DrivenTicks += updates;
            _tpsTicks += updates;
        }
        InterpolationAlpha = (float)client.GetInterpolationAlpha();

        foreach (var ack in client.DrainCommandAcks())
        {
            Prediction?.Acknowledge(ack.ClientSequence, ack.Success, ack.LastSnapshotSequence);
            if (ack.Success) continue;
            EventRaised?.Invoke(new SimEvent(Sim.CurrentTick, SimEventType.CommandRejected, LocalPlayerId) { Reason = ack.Reason, Message = ack.Detail });
        }
        Prediction?.Update(Sim, _appliedSequence, delta);
        foreach (var e in client.DrainEvents()) EventRaised?.Invoke(e);
    }

    private void UpdateStats(double delta)
    {
        _tpsWindow += delta;
        if (_tpsWindow < 1.0) return;
        TicksPerSecondMeasured = _tpsTicks / _tpsWindow;
        TickMsAvg = _tickMsCount > 0 ? _tickMsSum / _tickMsCount : 0;
        TickMsMax = _tickMsMaxWindow;
        _tpsWindow = 0;
        _tpsTicks = 0;
        _tickMsSum = 0;
        _tickMsCount = 0;
        _tickMsMaxWindow = 0;
    }

    /// <summary>Cheap hash of everything the static world renderers draw (buildings, construction state, roads,
    /// territory, cleared forest, vegetation). Order-stable: state collections are sorted.</summary>
    public static long GridFingerprint(GameState s)
    {
        var h = new HashCode();
        h.Add(s.Buildings.Count);
        foreach (var b in s.Buildings.Values)
        {
            h.Add(b.Id);
            h.Add(b.DefId);
            h.Add(b.Origin.X);
            h.Add(b.Origin.Y);
            h.Add(b.Rotation);
            h.Add((int)b.Construction);
            h.Add(b.OwnerId);
            h.Add(b.IsRoadConnected);
        }
        h.Add(s.Roads.Count);
        foreach (var (id, road) in s.Roads)
        {
            h.Add(id);
            h.Add((byte)road.Kind);
        }
        h.Add(s.ClearedForestTiles.Count);
        // DD-011 vegetation: plant/fell/harvest/clear change entries or ReadyTick (growth itself is implicit).
        h.Add(s.Vegetation.Count);
        foreach (var (idx, v) in s.Vegetation)
        {
            h.Add(idx);
            h.Add((int)v.Kind);
            h.Add(v.Crop);
            h.Add(v.ReadyTick);
        }
        var t = s.TerritorySettlement;
        for (var i = 0; i < t.Length; i++)
            if (t[i] != 0) { h.Add(i); h.Add(t[i]); }
        return h.ToHashCode();
    }
}

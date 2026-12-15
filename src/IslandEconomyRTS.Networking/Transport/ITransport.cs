namespace IslandEconomyRTS.Networking;

public enum TransportEventType
{
    /// <summary>A connection is established (accepted on the host, connected on the client).</summary>
    Connected,
    /// <summary>One complete message arrived.</summary>
    Data,
    /// <summary>The connection is gone (remote closed, error, or local <see cref="ITransport.Disconnect"/>).</summary>
    Disconnected,
}

/// <summary>Transport notification, consumed via <see cref="ITransport.TryReceive"/>.
/// <see cref="RemoteSteamId"/> is the peer identity verified by the transport itself (Steam), never a
/// value from a payload; 0 if the transport has no verified identity (TCP, in-process).</summary>
public readonly record struct TransportEvent(TransportEventType Type, int ConnectionId, byte[]? Data = null, string? Reason = null, ulong RemoteSteamId = 0);

/// <summary>Running byte/message counters for the debug panel.</summary>
public sealed class TransportStats
{
    public long BytesSent { get; set; }
    public long BytesReceived { get; set; }
    public long MessagesSent { get; set; }
    public long MessagesReceived { get; set; }
}

/// <summary>Message-oriented, reliable, ordered transport. Single-threaded poll model: call
/// <see cref="Poll"/> from the game loop (e.g. Godot <c>_Process</c>), then drain events with
/// <see cref="TryReceive"/>. No callbacks or threads reach the simulation.</summary>
public interface ITransport : IDisposable
{
    TransportStats Stats { get; }

    /// <summary>Pumps I/O without blocking (accept, connect progress, send, receive).</summary>
    void Poll();

    bool TryReceive(out TransportEvent transportEvent);

    /// <summary>Queues one message. Returns false if the connection is unknown or closed.</summary>
    bool Send(int connectionId, ReadOnlySpan<byte> message);

    /// <summary>Flushes queued data, then closes. A <see cref="TransportEventType.Disconnected"/> event
    /// follows locally.</summary>
    void Disconnect(int connectionId, string reason);
}

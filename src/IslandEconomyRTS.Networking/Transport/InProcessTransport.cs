namespace IslandEconomyRTS.Networking;

/// <summary>In-memory transport for local tests and same-process host/client. Create the host side with
/// <c>new InProcessTransport()</c> and connect clients with <see cref="ConnectClient"/>. Messages are
/// copied and delivered in order; events become visible to the receiver immediately.</summary>
public sealed class InProcessTransport : ITransport
{
    private readonly Queue<TransportEvent> _events = new();
    private readonly SortedDictionary<int, Link> _links = new();
    private int _nextConnectionId = 1;
    private bool _disposed;

    public TransportStats Stats { get; } = new();

    /// <summary>Optional identity the remote side sees for this endpoint (simulates Steam ids in tests).</summary>
    public ulong LocalSteamId { get; init; }

    /// <summary>Creates a client transport connected to <paramref name="host"/>. Both sides receive a
    /// <see cref="TransportEventType.Connected"/> event.</summary>
    public static InProcessTransport ConnectClient(InProcessTransport host, ulong clientSteamId = 0)
    {
        ArgumentNullException.ThrowIfNull(host);
        var client = new InProcessTransport { LocalSteamId = clientSteamId };
        var hostId = host._nextConnectionId++;
        var clientId = client._nextConnectionId++;
        host._links[hostId] = new Link(client, clientId);
        client._links[clientId] = new Link(host, hostId);
        host._events.Enqueue(new TransportEvent(TransportEventType.Connected, hostId, RemoteSteamId: clientSteamId));
        client._events.Enqueue(new TransportEvent(TransportEventType.Connected, clientId, RemoteSteamId: host.LocalSteamId));
        return client;
    }

    public void Poll()
    {
    }

    public bool TryReceive(out TransportEvent transportEvent) => _events.TryDequeue(out transportEvent);

    public bool Send(int connectionId, ReadOnlySpan<byte> message)
    {
        if (_disposed || !_links.TryGetValue(connectionId, out var link)) return false;
        if (message.Length > ProtocolConstants.MaxMessageBytes) return false;
        var copy = message.ToArray();
        Stats.BytesSent += copy.Length;
        Stats.MessagesSent++;
        var remote = link.Remote;
        if (remote._disposed) return false;
        remote.Stats.BytesReceived += copy.Length;
        remote.Stats.MessagesReceived++;
        remote._events.Enqueue(new TransportEvent(TransportEventType.Data, link.RemoteConnectionId, copy, RemoteSteamId: LocalSteamId));
        return true;
    }

    public void Disconnect(int connectionId, string reason)
    {
        if (!_links.Remove(connectionId, out var link)) return;
        _events.Enqueue(new TransportEvent(TransportEventType.Disconnected, connectionId, Reason: reason));
        if (link.Remote._links.Remove(link.RemoteConnectionId))
            link.Remote._events.Enqueue(new TransportEvent(TransportEventType.Disconnected, link.RemoteConnectionId, Reason: "remote closed: " + reason));
    }

    public void Dispose()
    {
        if (_disposed) return;
        foreach (var id in _links.Keys.ToList()) Disconnect(id, "transport disposed");
        _disposed = true;
    }

    private sealed record Link(InProcessTransport Remote, int RemoteConnectionId);
}

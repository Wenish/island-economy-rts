using System.Runtime.InteropServices;
using IslandEconomyRTS.Networking;
using Steamworks;

namespace IslandEconomyRTS.Steam;

/// <summary><see cref="ITransport"/> over Steam Networking (ISteamNetworkingMessages, P2P by Steam id with
/// relay/NAT traversal by Steam). Reliable, ordered, channel 0. Messages larger than Steam's per-message
/// limit are split into fragments (1-byte header: 0 = last fragment, 1 = more follow) and reassembled.
/// Peer identity in <see cref="TransportEvent.RemoteSteamId"/> is authenticated by Steam.
/// Poll from the main thread after <see cref="SteamService.RunCallbacks"/>.</summary>
public sealed class SteamTransport : ITransport
{
    private const int Channel = 0;
    private const int FragmentPayload = 256 * 1024;
    private const int ReceiveBatch = 64;
    private const double CloseLingerSeconds = 1.0;

    private readonly bool _isHost;
    private readonly Func<ulong, bool> _acceptPeer;
    private readonly ulong _hostSteamId;
    private readonly Dictionary<ulong, int> _connectionBySteamId = new();
    private readonly SortedDictionary<int, Peer> _peers = new();
    private readonly Queue<TransportEvent> _events = new();
    private readonly List<(ulong SteamId, double At)> _pendingCloses = [];
    private readonly IntPtr[] _receiveBuffer = new IntPtr[ReceiveBatch];
    private readonly Callback<SteamNetworkingMessagesSessionRequest_t> _sessionRequest;
    private readonly Callback<SteamNetworkingMessagesSessionFailed_t> _sessionFailed;
    private int _nextConnectionId = 1;
    private bool _disposed;

    private SteamTransport(bool isHost, ulong hostSteamId, Func<ulong, bool> acceptPeer)
    {
        _isHost = isHost;
        _hostSteamId = hostSteamId;
        _acceptPeer = acceptPeer;
        _sessionRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
        _sessionFailed = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(OnSessionFailed);
    }

    public TransportStats Stats { get; } = new();

    /// <summary>Host side. <paramref name="acceptPeer"/> decides which Steam ids may connect (e.g. current
    /// lobby members); others are ignored.</summary>
    public static SteamTransport CreateHost(Func<ulong, bool> acceptPeer) =>
        new(true, 0, acceptPeer ?? throw new ArgumentNullException(nameof(acceptPeer)));

    /// <summary>Client side: talks only to <paramref name="hostSteamId"/>. Reports Connected immediately
    /// (sessions are established on first send); the client session's handshake timeout covers an
    /// unreachable host.</summary>
    public static SteamTransport ConnectToHost(ulong hostSteamId)
    {
        var transport = new SteamTransport(false, hostSteamId, id => id == hostSteamId);
        transport.AddPeer(hostSteamId);
        return transport;
    }

    public void Poll()
    {
        if (_disposed) return;
        while (true)
        {
            var count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, _receiveBuffer, ReceiveBatch);
            if (count <= 0) break;
            for (var i = 0; i < count; i++)
            {
                var ptr = _receiveBuffer[i];
                try
                {
                    var message = SteamNetworkingMessage_t.FromIntPtr(ptr);
                    HandleFragment(message.m_identityPeer.GetSteamID64(), message.m_pData, message.m_cbSize);
                }
                finally
                {
                    SteamNetworkingMessage_t.Release(ptr);
                }
            }
            if (count < ReceiveBatch) break;
        }

        var now = NetClock.Now();
        for (var i = _pendingCloses.Count - 1; i >= 0; i--)
        {
            if (now - _pendingCloses[i].At < CloseLingerSeconds) continue;
            CloseSession(_pendingCloses[i].SteamId);
            _pendingCloses.RemoveAt(i);
        }
    }

    public bool TryReceive(out TransportEvent transportEvent) => _events.TryDequeue(out transportEvent);

    public unsafe bool Send(int connectionId, ReadOnlySpan<byte> message)
    {
        if (_disposed || !_peers.TryGetValue(connectionId, out var peer)) return false;
        if (message.Length > ProtocolConstants.MaxMessageBytes) return false;
        var identity = Identity(peer.SteamId);
        var chunk = new byte[Math.Min(message.Length, FragmentPayload) + 1];
        var offset = 0;
        do
        {
            var size = Math.Min(FragmentPayload, message.Length - offset);
            chunk[0] = (byte)(offset + size < message.Length ? 1 : 0);
            message.Slice(offset, size).CopyTo(chunk.AsSpan(1));
            EResult result;
            fixed (byte* data = chunk)
            {
                result = SteamNetworkingMessages.SendMessageToUser(ref identity, (IntPtr)data, (uint)(size + 1),
                    Constants.k_nSteamNetworkingSend_Reliable | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession, Channel);
            }
            if (result != EResult.k_EResultOK)
            {
                Drop(peer, $"send failed: {result}");
                return false;
            }
            Stats.BytesSent += size + 1;
            offset += size;
        } while (offset < message.Length);
        Stats.MessagesSent++;
        return true;
    }

    /// <summary>Closes the session after a short linger so the final (disconnect/reject) message is delivered.</summary>
    public void Disconnect(int connectionId, string reason)
    {
        if (!_peers.TryGetValue(connectionId, out var peer)) return;
        RemovePeer(peer, reason);
        _pendingCloses.Add((peer.SteamId, NetClock.Now()));
    }

    public void Dispose()
    {
        if (_disposed) return;
        foreach (var peer in _peers.Values.ToList())
        {
            RemovePeer(peer, "transport disposed");
            CloseSession(peer.SteamId);
        }
        foreach (var (steamId, _) in _pendingCloses) CloseSession(steamId);
        _pendingCloses.Clear();
        _sessionRequest.Dispose();
        _sessionFailed.Dispose();
        _disposed = true;
    }

    private void HandleFragment(ulong steamId, IntPtr data, int size)
    {
        if (size < 1) return;
        if (!_connectionBySteamId.TryGetValue(steamId, out var connectionId))
        {
            if (!_isHost || !_acceptPeer(steamId)) return;
            connectionId = AddPeer(steamId);
        }
        var peer = _peers[connectionId];
        var bytes = new byte[size];
        Marshal.Copy(data, bytes, 0, size);
        Stats.BytesReceived += size;

        var more = bytes[0] == 1;
        if (bytes[0] > 1 || peer.Assembly.Length + size - 1 > ProtocolConstants.MaxMessageBytes)
        {
            Drop(peer, "invalid fragment");
            return;
        }
        peer.Assembly.Write(bytes, 1, size - 1);
        if (more) return;
        var message = peer.Assembly.ToArray();
        peer.Assembly.SetLength(0);
        Stats.MessagesReceived++;
        _events.Enqueue(new TransportEvent(TransportEventType.Data, connectionId, message, RemoteSteamId: steamId));
    }

    private int AddPeer(ulong steamId)
    {
        var id = _nextConnectionId++;
        _peers[id] = new Peer(steamId);
        _connectionBySteamId[steamId] = id;
        _events.Enqueue(new TransportEvent(TransportEventType.Connected, id, RemoteSteamId: steamId));
        return id;
    }

    private void RemovePeer(Peer peer, string reason)
    {
        if (!_connectionBySteamId.Remove(peer.SteamId, out var id)) return;
        _peers.Remove(id);
        _events.Enqueue(new TransportEvent(TransportEventType.Disconnected, id, Reason: reason, RemoteSteamId: peer.SteamId));
    }

    private void Drop(Peer peer, string reason)
    {
        RemovePeer(peer, reason);
        CloseSession(peer.SteamId);
    }

    private void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t request)
    {
        var identity = request.m_identityRemote;
        var steamId = identity.GetSteamID64();
        var allowed = _isHost ? _acceptPeer(steamId) : steamId == _hostSteamId;
        if (allowed) SteamNetworkingMessages.AcceptSessionWithUser(ref identity);
    }

    private void OnSessionFailed(SteamNetworkingMessagesSessionFailed_t failure)
    {
        var steamId = failure.m_info.m_identityRemote.GetSteamID64();
        if (!_connectionBySteamId.TryGetValue(steamId, out var id)) return;
        RemovePeer(_peers[id], $"Steam session failed ({failure.m_info.m_eEndReason}): {failure.m_info.m_szEndDebug}");
    }

    private static void CloseSession(ulong steamId)
    {
        var identity = Identity(steamId);
        SteamNetworkingMessages.CloseSessionWithUser(ref identity);
    }

    private static SteamNetworkingIdentity Identity(ulong steamId)
    {
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID64(steamId);
        return identity;
    }

    private sealed class Peer(ulong steamId)
    {
        public ulong SteamId { get; } = steamId;
        public MemoryStream Assembly { get; } = new();
    }
}

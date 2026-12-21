using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace IslandEconomyRTS.Networking;

/// <summary>Direct TCP transport for development (no NAT traversal, no encryption). Frames are a
/// little-endian i32 length followed by the message. All sockets are non-blocking and only touched
/// inside <see cref="Poll"/>/<see cref="Send"/>, so no threads are involved.</summary>
public sealed class TcpTransport : ITransport
{
    private const int LengthPrefix = 4;

    private readonly Socket? _listener;
    private readonly SortedDictionary<int, Connection> _connections = new();
    private readonly Queue<TransportEvent> _events = new();
    private readonly int _maxFrameBytes;
    private int _nextConnectionId = 1;
    private bool _disposed;

    public TransportStats Stats { get; } = new();

    /// <summary>Port the listener is bound to (useful with port 0), or 0 for client transports.</summary>
    public int LocalPort { get; }

    private TcpTransport(Socket? listener, int maxFrameBytes)
    {
        _listener = listener;
        _maxFrameBytes = maxFrameBytes;
        if (listener?.LocalEndPoint is IPEndPoint ep) LocalPort = ep.Port;
    }

    /// <summary>Host side: listens on <paramref name="port"/> (0 = any free port) on all interfaces, or on
    /// <paramref name="address"/> if given.</summary>
    public static TcpTransport Listen(int port, IPAddress? address = null, int maxFrameBytes = ProtocolConstants.MaxMessageBytes)
    {
        address ??= IPAddress.Any;
        var listener = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            listener.Bind(new IPEndPoint(address, port));
            listener.Listen(16);
            listener.Blocking = false;
        }
        catch
        {
            listener.Dispose();
            throw;
        }
        return new TcpTransport(listener, maxFrameBytes);
    }

    /// <summary>Client side: starts a non-blocking connect. Connection id 1 reports
    /// <see cref="TransportEventType.Connected"/> or <see cref="TransportEventType.Disconnected"/> from
    /// <see cref="Poll"/>. Host names are resolved synchronously (dev use: IPs / localhost).</summary>
    public static TcpTransport Connect(string host, int port, int maxFrameBytes = ProtocolConstants.MaxMessageBytes)
    {
        var transport = new TcpTransport(null, maxFrameBytes);
        var id = transport._nextConnectionId++;
        IPAddress address;
        try
        {
            address = IPAddress.TryParse(host, out var parsed)
                ? parsed
                : Dns.GetHostAddresses(host).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).First();
        }
        catch (Exception ex) when (ex is SocketException or InvalidOperationException or ArgumentException)
        {
            transport._events.Enqueue(new TransportEvent(TransportEventType.Disconnected, id, Reason: $"cannot resolve '{host}': {ex.Message}"));
            return transport;
        }

        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { Blocking = false, NoDelay = true };
        var connection = new Connection(id, socket) { Connecting = true };
        transport._connections[id] = connection;
        try
        {
            socket.Connect(new IPEndPoint(address, port));
            transport.MarkConnected(connection);
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.WouldBlock or SocketError.InProgress or SocketError.AlreadyInProgress)
        {
            // Completes in Poll.
        }
        catch (SocketException ex)
        {
            transport.Close(connection, "connect failed: " + ex.SocketErrorCode);
        }
        return transport;
    }

    public void Poll()
    {
        if (_disposed) return;
        AcceptPending();
        foreach (var connection in _connections.Values.ToList())
        {
            if (connection.Connecting)
            {
                PollConnect(connection);
                if (connection.Connecting || connection.Closed) continue;
            }
            Flush(connection);
            if (!connection.Closed) Receive(connection);
            if (!connection.Closed && connection.CloseAfterFlush && connection.SendCount == 0)
                Close(connection, connection.CloseReason ?? "closed");
        }
    }

    public bool TryReceive(out TransportEvent transportEvent) => _events.TryDequeue(out transportEvent);

    public bool Send(int connectionId, ReadOnlySpan<byte> message)
    {
        if (_disposed || !_connections.TryGetValue(connectionId, out var c) || c.Closed || c.CloseAfterFlush) return false;
        if (message.Length > _maxFrameBytes) return false;
        c.EnsureSendCapacity(LengthPrefix + message.Length);
        BinaryPrimitives.WriteInt32LittleEndian(c.SendBuffer.AsSpan(c.SendCount), message.Length);
        message.CopyTo(c.SendBuffer.AsSpan(c.SendCount + LengthPrefix));
        c.SendCount += LengthPrefix + message.Length;
        Stats.MessagesSent++;
        if (!c.Connecting) Flush(c);
        return true;
    }

    public void Disconnect(int connectionId, string reason)
    {
        if (!_connections.TryGetValue(connectionId, out var c) || c.Closed) return;
        c.CloseAfterFlush = true;
        c.CloseReason = reason;
        if (!c.Connecting) Flush(c);
        if (c.SendCount == 0 || c.Connecting) Close(c, reason);
    }

    public void Dispose()
    {
        if (_disposed) return;
        foreach (var c in _connections.Values.ToList())
        {
            if (!c.Connecting) Flush(c);
            Close(c, "transport disposed");
        }
        _listener?.Dispose();
        _disposed = true;
    }

    private void AcceptPending()
    {
        if (_listener is null) return;
        while (true)
        {
            Socket accepted;
            try
            {
                if (!_listener.Poll(0, SelectMode.SelectRead)) return;
                accepted = _listener.Accept();
            }
            catch (SocketException)
            {
                return;
            }
            accepted.Blocking = false;
            accepted.NoDelay = true;
            var c = new Connection(_nextConnectionId++, accepted);
            _connections[c.Id] = c;
            _events.Enqueue(new TransportEvent(TransportEventType.Connected, c.Id));
        }
    }

    private void PollConnect(Connection c)
    {
        try
        {
            var error = (int)(c.Socket.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error) ?? 0);
            if (error != 0 || c.Socket.Poll(0, SelectMode.SelectError))
            {
                Close(c, "connect failed: " + (SocketError)error);
                return;
            }
            if (c.Socket.Poll(0, SelectMode.SelectWrite)) MarkConnected(c);
        }
        catch (SocketException ex)
        {
            Close(c, "connect failed: " + ex.SocketErrorCode);
        }
    }

    private void MarkConnected(Connection c)
    {
        c.Connecting = false;
        _events.Enqueue(new TransportEvent(TransportEventType.Connected, c.Id));
        if (c.CloseAfterFlush && c.SendCount == 0) Close(c, c.CloseReason ?? "closed");
    }

    private void Flush(Connection c)
    {
        var offset = 0;
        while (offset < c.SendCount)
        {
            var sent = c.Socket.Send(c.SendBuffer, offset, c.SendCount - offset, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) break;
            if (error != SocketError.Success || sent <= 0)
            {
                Close(c, "send failed: " + error);
                return;
            }
            offset += sent;
            Stats.BytesSent += sent;
        }
        if (offset > 0)
        {
            Buffer.BlockCopy(c.SendBuffer, offset, c.SendBuffer, 0, c.SendCount - offset);
            c.SendCount -= offset;
        }
    }

    private void Receive(Connection c)
    {
        while (!c.Closed)
        {
            if (c.ReceiveBuffer.Length - c.ReceiveCount < 4096)
                Array.Resize(ref c.ReceiveBuffer, Math.Min(Math.Max(c.ReceiveBuffer.Length * 2, 8192), _maxFrameBytes + LengthPrefix + 4096));
            var space = c.ReceiveBuffer.Length - c.ReceiveCount;
            if (space <= 0) return;
            var read = c.Socket.Receive(c.ReceiveBuffer, c.ReceiveCount, space, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) return;
            if (error != SocketError.Success)
            {
                Close(c, "receive failed: " + error);
                return;
            }
            if (read == 0)
            {
                Close(c, "remote closed");
                return;
            }
            c.ReceiveCount += read;
            Stats.BytesReceived += read;
            ExtractFrames(c);
        }
    }

    private void ExtractFrames(Connection c)
    {
        var offset = 0;
        while (c.ReceiveCount - offset >= LengthPrefix)
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(c.ReceiveBuffer.AsSpan(offset));
            if (length < 0 || length > _maxFrameBytes)
            {
                Close(c, $"invalid frame length {length}");
                return;
            }
            if (c.ReceiveCount - offset - LengthPrefix < length) break;
            var frame = c.ReceiveBuffer.AsSpan(offset + LengthPrefix, length).ToArray();
            offset += LengthPrefix + length;
            Stats.MessagesReceived++;
            _events.Enqueue(new TransportEvent(TransportEventType.Data, c.Id, frame));
        }
        if (offset > 0)
        {
            Buffer.BlockCopy(c.ReceiveBuffer, offset, c.ReceiveBuffer, 0, c.ReceiveCount - offset);
            c.ReceiveCount -= offset;
        }
    }

    private void Close(Connection c, string reason)
    {
        if (c.Closed) return;
        c.Closed = true;
        _connections.Remove(c.Id);
        try
        {
            // Closing with unread input sends a reset, and the peer may then discard our last frames
            // (for example the goodbye that tells the host this was a voluntary leave).
            if (!c.Connecting)
            {
                var scratch = c.ReceiveBuffer;
                while (c.Socket.Available > 0 && c.Socket.Receive(scratch, 0, scratch.Length, SocketFlags.None, out var error) > 0 && error == SocketError.Success) { }
                c.Socket.Shutdown(SocketShutdown.Both);
            }
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        c.Socket.Dispose();
        _events.Enqueue(new TransportEvent(TransportEventType.Disconnected, c.Id, Reason: reason));
    }

    private sealed class Connection(int id, Socket socket)
    {
        public int Id { get; } = id;
        public Socket Socket { get; } = socket;
        public bool Connecting { get; set; }
        public bool Closed { get; set; }
        public bool CloseAfterFlush { get; set; }
        public string? CloseReason { get; set; }
        public byte[] SendBuffer = new byte[8192];
        public int SendCount;
        public byte[] ReceiveBuffer = new byte[8192];
        public int ReceiveCount;

        public void EnsureSendCapacity(int extra)
        {
            if (SendBuffer.Length - SendCount >= extra) return;
            var size = SendBuffer.Length;
            while (size - SendCount < extra) size *= 2;
            Array.Resize(ref SendBuffer, size);
        }
    }
}

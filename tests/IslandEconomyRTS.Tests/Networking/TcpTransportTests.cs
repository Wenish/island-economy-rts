using System.Net;
using System.Net.Sockets;
using IslandEconomyRTS.Networking;

namespace IslandEconomyRTS.Tests.Networking;

public class TcpTransportTests
{
    private static List<TransportEvent> PumpUntil(ITransport a, ITransport b, Func<List<TransportEvent>, bool> done)
    {
        var events = new List<TransportEvent>();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!done(events))
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("condition not reached");
            a.Poll();
            b.Poll();
            while (b.TryReceive(out var e)) events.Add(e);
            Thread.Sleep(1);
        }
        return events;
    }

    [Fact]
    public void Large_messages_arrive_intact_and_in_order()
    {
        using var host = TcpTransport.Listen(0, IPAddress.Loopback);
        using var client = TcpTransport.Connect("127.0.0.1", host.LocalPort);
        var hostEvents = PumpUntil(client, host, ev => ev.Any(e => e.Type == TransportEventType.Connected));
        var hostConnection = hostEvents.Single().ConnectionId;

        var big = new byte[3 * 1024 * 1024];
        new Random(5).NextBytes(big);
        Assert.True(client.Send(1, [1, 2, 3]));
        Assert.True(client.Send(1, big));
        Assert.True(client.Send(1, [4]));

        var data = PumpUntil(client, host, ev => ev.Count(e => e.Type == TransportEventType.Data) == 3)
            .Where(e => e.Type == TransportEventType.Data).ToList();
        Assert.All(data, e => Assert.Equal(hostConnection, e.ConnectionId));
        Assert.Equal(new byte[] { 1, 2, 3 }, data[0].Data);
        Assert.Equal(big, data[1].Data);
        Assert.Equal(new byte[] { 4 }, data[2].Data);
        Assert.Equal(client.Stats.BytesSent, host.Stats.BytesReceived);
    }

    [Fact]
    public void Oversized_frame_header_closes_the_connection()
    {
        using var host = TcpTransport.Listen(0, IPAddress.Loopback, maxFrameBytes: 1024);
        using var raw = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        raw.Connect(IPAddress.Loopback, host.LocalPort);
        raw.Send(BitConverter.GetBytes(int.MaxValue));

        var events = new List<TransportEvent>();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!events.Any(e => e.Type == TransportEventType.Disconnected))
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException();
            host.Poll();
            while (host.TryReceive(out var e)) events.Add(e);
            Thread.Sleep(1);
        }
        Assert.Contains("invalid frame length", events.Last().Reason);
        Assert.DoesNotContain(events, e => e.Type == TransportEventType.Data);
    }

    [Fact]
    public void Connect_to_closed_port_reports_disconnect()
    {
        int port;
        using (var probe = TcpTransport.Listen(0, IPAddress.Loopback)) port = probe.LocalPort;
        using var client = TcpTransport.Connect("127.0.0.1", port);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        TransportEvent e = default;
        while (!client.TryReceive(out e))
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException();
            client.Poll();
            Thread.Sleep(1);
        }
        Assert.Equal(TransportEventType.Disconnected, e.Type);
    }
}

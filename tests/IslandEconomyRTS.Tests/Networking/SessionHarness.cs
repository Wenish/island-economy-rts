using System.Net;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;

namespace IslandEconomyRTS.Tests.Networking;

/// <summary>Host transport plus client transports for the in-process and TCP (localhost) transports, a
/// controllable clock and a real-time bounded pump loop.</summary>
internal sealed class SessionHarness : IDisposable
{
    private readonly InProcessTransport? _inProcHost;
    private readonly TcpTransport? _tcpHost;
    private readonly List<ITransport> _clients = [];

    public SessionHarness(SessionTests.Kind kind)
    {
        if (kind == SessionTests.Kind.InProcess) _inProcHost = new InProcessTransport();
        else _tcpHost = TcpTransport.Listen(0, IPAddress.Loopback);
    }

    public double Now;
    public double Clock() => Now;

    public ITransport HostTransport => (ITransport?)_inProcHost ?? _tcpHost!;

    public ITransport NewClientTransport(ulong steamId = 0)
    {
        ITransport t = _inProcHost is not null
            ? InProcessTransport.ConnectClient(_inProcHost, steamId)
            : TcpTransport.Connect("127.0.0.1", _tcpHost!.LocalPort);
        _clients.Add(t);
        return t;
    }

    public HostSession NewHost(GameSimulation sim, int localPlayerId = 1) =>
        new(sim, HostTransport, new HostSessionOptions { LocalPlayerId = localPlayerId, Clock = Clock, TimeoutSeconds = 1e6 });

    /// <summary>DD-079: a host session in the pre-match lobby.</summary>
    public HostSession NewLobbyHost(LobbyState lobby) =>
        new(TestUtil.Content.ContentHash, HostTransport, lobby, new HostSessionOptions { Clock = Clock, TimeoutSeconds = 1e6, UseReplay = true });

    /// <summary>Connects a client into the host's lobby and waits for the first lobby state (or a rejection).</summary>
    public ClientSession JoinLobby(HostSession host, string name = "Remote", ulong steamId = 0)
    {
        var client = NewClient(name, null, steamId);
        PumpUntil(() => client.State == ClientConnectionState.Rejected ||
            (client.State == ClientConnectionState.InLobby && client.Lobby?.Members.Any(m => m.MemberId == client.MemberId) == true),
            host.Poll, client.Poll);
        return client;
    }

    private readonly Dictionary<ClientSession, ITransport> _transportOf = new();

    public ClientSession NewClient(string name = "Remote", byte[]? token = null, ulong steamId = 0)
    {
        var transport = NewClientTransport(steamId);
        var client = new ClientSession(transport, new ClientSessionOptions
        {
            PlayerName = name,
            ContentHash = TestUtil.Content.ContentHash,
            Clock = Clock,
            TimeoutSeconds = 1e6,
            ReconnectToken = token,
        });
        _transportOf[client] = transport;
        return client;
    }

    /// <summary>Drops the client's connection without a goodbye (crash, cable pulled).</summary>
    public void Kill(ClientSession client) => _transportOf[client].Dispose();

    public ClientSession Join(HostSession host, string name = "Remote", byte[]? token = null, ulong steamId = 0)
    {
        var client = NewClient(name, token, steamId);
        PumpUntil(() => client.State is ClientConnectionState.Connected or ClientConnectionState.Rejected && (client.State != ClientConnectionState.Connected || client.Latest is not null),
            host.Poll, client.Poll);
        return client;
    }

    public static void PumpUntil(Func<bool> done, params Action[] pumps)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("condition not reached");
            foreach (var pump in pumps) pump();
            Thread.Sleep(1);
        }
    }

    /// <summary>Pumps a few rounds without a condition (lets messages in flight arrive).</summary>
    public static void Pump(int rounds, params Action[] pumps)
    {
        for (var i = 0; i < rounds; i++)
        {
            foreach (var pump in pumps) pump();
            Thread.Sleep(1);
        }
    }

    public void Dispose()
    {
        foreach (var c in _clients) c.Dispose();
        HostTransport.Dispose();
    }
}

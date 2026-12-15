using System.Diagnostics;
using System.Security.Cryptography;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;

/// <summary>One host and one guest, sequential execution with a virtual 1x clock.
/// Timings include in-memory transport and simulation, excluding rendering and actual socket I/O.</summary>
internal static class Hybrid
{
    private const int Hz = SimConstants.TicksPerSecond;
    private const int Seconds = 10;
    private const int Warmup = 2 * Hz;

    public static int Run()
    {
        Console.WriteLine("In-process, 200 ships, 20 routes, 2 guest orders/s. 2 s warmup, 10 s measured, then 1 s guest stall.");
        Console.WriteLine("buildings | mode | host total/p95/max ms | guest total/p95/max ms | host B/s | guest B/s | catchup polls/ms");
        foreach (var count in new[] { 500, 2000, 8000 })
        {
            var sim = ScenarioCatalog.Build(ContentLoader.Default, "performance",
                new ScenarioOptions { PerfBuildings = count, PerfShips = 200, PerfRoutes = 20 });
            // The performance sandbox is single-player. Give a guest one unassigned ship.
            sim.State.Match.IsMultiplayer = true;
            sim.State.Match.HostPlayerId = 1;
            sim.State.Match.Slots.Add(new PlayerSlotConfig { SlotIndex = 1, Name = "Guest", Team = 1 });
            sim.State.Players.Add(2, new PlayerState { Id = 2, SlotIndex = 1, Name = "Guest", Team = 1, Treasury = 10000 });
            sim.State.Ships.Values.Last(s => s.OwnerId == 1 && s.TradeRouteId == 0).OwnerId = 2;
            var initial = SaveGameSerializer.SerializeState(sim.State);
            var baseline = Measure(initial, false);
            var replay = Measure(initial, true);
            if (!baseline.SequenceEqual(replay)) throw new InvalidOperationException("Different final states across modes");
        }
        return 0;
    }

    private static byte[] Measure(byte[] initial, bool replay)
    {
        var content = ContentLoader.Default;
        var sim = GameSimulation.FromState(content, SaveGameSerializer.DeserializeState(initial));
        var ship = sim.State.Ships.Values.Single(s => s.OwnerId == 2);
        var orders = sim.State.Ships.Values.Where(s => s.OwnerId == 1).TakeLast(2)
            .Select(s => new MoveShipCommand([ship.Id], s.X, s.Y)).ToArray();
        double now = 0;
        using var transport = new InProcessTransport();
        using var host = new HostSession(sim, transport, new HostSessionOptions { UseReplay = replay, Clock = () => now });
        using var guest = new ClientSession(InProcessTransport.ConnectClient(transport),
            new ClientSessionOptions { Content = content, ContentHash = content.ContentHash, Clock = () => now });
        GameSimulation? mirror = null;
        uint applied = 0;
        int accepted = 0;
        void Receive()
        {
            guest.Poll();
            if (guest.State != ClientConnectionState.Connected)
                throw new InvalidOperationException($"Guest disconnected: {guest.StatusDetail}");
            if (replay) mirror = guest.Replica;
            else if (guest.Latest is { } frame && frame.Sequence != applied)
            {
                mirror = GameSimulation.FromState(content, frame.State);
                applied = frame.Sequence;
            }
            foreach (var ack in guest.DrainCommandAcks())
            {
                if (!ack.Success) throw new InvalidOperationException($"Guest command rejected: {ack.Detail}");
                accepted++;
            }
            guest.DrainEvents();
        }
        void Advance()
        {
            now += SimConstants.FixedDeltaSeconds;
            host.Poll();
            host.TickOnce();
            host.DrainLocalEvents();
        }
        byte[] CheckState()
        {
            var state = SaveGameSerializer.SerializeStateJson(sim.State);
            if (mirror == null || !state.SequenceEqual(SaveGameSerializer.SerializeStateJson(mirror.State)))
                throw new InvalidOperationException($"State mismatch at tick {sim.CurrentTick}, replay={replay}");
            if (replay && host.Stats.SnapshotsSent != 1)
                throw new InvalidOperationException("Unexpected fallback snapshot during replay");
            return SHA256.HashData(state);
        }

        guest.Poll();
        host.Poll();
        Receive();
        var hostMs = new double[Seconds * Hz];
        var guestMs = new double[Seconds * Hz];
        long hostBytes = 0, guestBytes = 0;
        for (int i = 0; i < Warmup + hostMs.Length; i++)
        {
            if (i == Warmup)
            {
                hostBytes = host.TransportStats.BytesSent;
                guestBytes = guest.TransportStats.BytesSent;
            }
            var start = Stopwatch.GetTimestamp();
            // Align orders with the normal snapshot cadence so commands do not penalize the baseline.
            if ((i + 1) % (Hz / 2) == 0) guest.SubmitCommand(orders[i / (Hz / 2) % 2]);
            var sent = Stopwatch.GetTimestamp();
            Advance();
            var advanced = Stopwatch.GetTimestamp();
            Receive();
            if (i < Warmup) continue;
            guestMs[i - Warmup] = (Stopwatch.GetElapsedTime(start, sent) + Stopwatch.GetElapsedTime(advanced)).TotalMilliseconds;
            hostMs[i - Warmup] = Stopwatch.GetElapsedTime(sent, advanced).TotalMilliseconds;
        }
        hostBytes = host.TransportStats.BytesSent - hostBytes;
        guestBytes = guest.TransportStats.BytesSent - guestBytes;
        if (accepted != (Warmup + hostMs.Length) / (Hz / 2)) throw new InvalidOperationException("Missing order acknowledgement");
        CheckState();

        var before = sim.CurrentTick;
        for (int i = 0; i < Hz; i++) Advance();
        if (sim.CurrentTick != before + Hz) throw new InvalidOperationException("Host stalled");
        var catchup = Stopwatch.StartNew();
        int polls = 0;
        while (mirror?.CurrentTick != sim.CurrentTick && polls < Hz)
        {
            Receive();
            polls++;
        }
        catchup.Stop();
        var digest = CheckState();
        static string Times(double[] ms)
        {
            Array.Sort(ms);
            return FormattableString.Invariant($"{ms.Sum():F1}/{ms[ms.Length * 95 / 100 - 1]:F2}/{ms[^1]:F2}");
        }
        Console.WriteLine(FormattableString.Invariant(
            $"{sim.State.Buildings.Count,9} | {(replay ? "replay" : "full"),6} | {Times(hostMs),21} | {Times(guestMs),22} | {hostBytes / Seconds,8} | {guestBytes / Seconds,9} | {polls}/{catchup.Elapsed.TotalMilliseconds:F2}"));
        return digest;
    }
}

using System.Diagnostics;
using System.Security.Cryptography;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;

/// <summary>Per-peer costs at 1x. Input bytes are a lockstep lower bound excluding turn metadata,
/// checksums, resyncs and transport framing. CPU excludes rendering and socket I/O.</summary>
internal static class NetworkLoad
{
    public static int Run()
    {
        Console.WriteLine("2 ship orders/s, 200 ships, 20 routes. Mean elapsed time in ms, p95 tick in ms.");
        Console.WriteLine("buildings | tick avg/p95 | encode/snapshot | decode+rebuild/snapshot | snapshots B/s | inputs B/s | replay SHA256 (prefix)");
        foreach (var count in new[] { 500, 2000, 8000 }) Measure(count);
        return 0;
    }

    private static void Measure(int count)
    {
        const int seconds = 5;
        const int commandPeriod = SimConstants.TicksPerSecond / 2;
        var interval = new HostSessionOptions().SnapshotIntervalTicks;
        var content = ContentLoader.Default;
        var sim = ScenarioCatalog.Build(content, "performance", new ScenarioOptions
            { PerfBuildings = count, PerfShips = 200, PerfRoutes = 20 });
        sim.RunTicks(100);
        sim.DrainEvents();
        var replay = GameSimulation.FromState(content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        var ships = sim.State.Ships.Values.Where(s => s.OwnerId == 1).ToArray();
        var orders = new[] { ships[^2], ships[^3] }.Select(target =>
            new MoveShipCommand([ships[^1].Id], target.X, target.Y)).ToArray();

        // Warm up the codec and world rebuild before collecting timings.
        byte[] Encode(uint id) => MessageCodec.Encode(new SnapshotMessage(sim.CurrentTick, id,
            (byte)sim.State.Speed, SaveGameSerializer.SerializeState(sim.State)));
        void Rebuild(byte[] packet)
        {
            var snapshot = (SnapshotMessage)MessageCodec.TryDecode(packet).Message!;
            _ = GameSimulation.FromState(content, SaveGameSerializer.DeserializeState(snapshot.StatePayload));
        }
        for (uint i = 0; i < 5; i++) Rebuild(Encode(i));

        var ticks = new double[seconds * SimConstants.TicksPerSecond];
        var encode = new Stopwatch();
        var decode = new Stopwatch();
        long inputs = 0, snapshots = 0;
        uint sequence = 0;
        var sinceSnapshot = 0;
        for (int i = 0; i < ticks.Length; i++)
        {
            bool issue = (i + 1) % commandPeriod == 0;
            if (issue)
            {
                var order = orders[i / commandPeriod % orders.Length];
                if (!order.Validate(sim, 1).Success) throw new InvalidOperationException("Invalid benchmark ship order");
                var bytes = MessageCodec.Encode(new CommandMessage((uint)i, CommandSerializer.SerializeToUtf8(order)));
                inputs += bytes.Length;
                var command = (CommandMessage)MessageCodec.TryDecode(bytes).Message!;
                sim.Submit(1, order);
                replay.Submit(1, CommandSerializer.Deserialize(command.CommandJson));
            }
            var start = Stopwatch.GetTimestamp();
            sim.Tick();
            ticks[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            replay.Tick();
            sim.DrainEvents();
            replay.DrainEvents();

            // HostSession.TickOnce broadcasts immediately after commands and resets the interval.
            if (++sinceSnapshot < interval && !issue) continue;
            sinceSnapshot = 0;
            encode.Start();
            var packet = Encode(++sequence);
            encode.Stop();
            snapshots += packet.Length;
            decode.Start();
            Rebuild(packet);
            decode.Stop();
        }

        static string Digest(GameSimulation game) =>
            Convert.ToHexString(SHA256.HashData(SaveGameSerializer.SerializeStateJson(game.State)));
        var digest = Digest(sim);
        if (Digest(replay) != digest) throw new InvalidOperationException($"Replay diverged at tick {sim.CurrentTick}");
        Array.Sort(ticks);
        Console.WriteLine(FormattableString.Invariant(
            $"{sim.State.Buildings.Count,9} | {ticks.Average(),6:F2}/{ticks[(int)Math.Ceiling(ticks.Length * .95) - 1],5:F2} | {encode.Elapsed.TotalMilliseconds / sequence,15:F2} | {decode.Elapsed.TotalMilliseconds / sequence,23:F2} | {snapshots / seconds,13} | {inputs / seconds,10} | {digest[..12]}"));
    }
}

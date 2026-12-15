using IslandEconomyRTS.Simulation.Core;

/// <summary>Discrete timing model, not a transport measurement. 1x speed, input at a frame boundary.
/// Both host approaches execute on the same tick. Lockstep waits for all inputs via a player host.
/// No added input buffer, CPU cost, retransmission or rollback. Prediction is local visual feedback only.</summary>
internal static class Latency
{
    public static int Run()
    {
        const double frame = 1000.0 / 60;
        const double tick = 1000.0 / SimConstants.TicksPerSecond;
        Console.WriteLine("Model ms p50/p95 | RTT ± one-way jitter | host reply + interpolation start | local prediction | lockstep barrier");
        foreach (var (rtt, jitter, slow) in new[] { (2, 0, 0), (80, 15, 0), (160, 40, 0), (80, 15, 180) })
        {
            var rng = new Random(42);
            double Leg() => rtt / 2.0 + (2 * rng.NextDouble() - 1) * jitter;
            double Render(double ms) => (Math.Floor(ms / frame) + 1) * frame;
            var baseline = new List<double>();
            var predicted = new List<double>();
            var lockstep = new List<double>();
            for (int i = 0; i < 10000; i++)
            {
                double up = Leg(), down = Leg(), phase = rng.NextDouble() * tick;
                double TickAfter(double ready) => Math.Ceiling((ready + phase) / tick) * tick - phase;
                // The first frame receiving the snapshot has alpha zero. Movement starts on the next.
                baseline.Add(Render(TickAfter(up) + down) + frame);
                predicted.Add(frame);
                // Other participant delivers its tick input late in the fourth scenario.
                lockstep.Add(Render(TickAfter(Math.Max(up, slow)) + down));
            }
            static string Stats(List<double> times)
            {
                times.Sort();
                return $"{times[4999]:F1}/{times[9499]:F1}";
            }
            Console.WriteLine($"{rtt} ± {jitter} (other input {slow}) | {Stats(baseline)} | {Stats(predicted)} | {Stats(lockstep)}");
        }
        return 0;
    }
}

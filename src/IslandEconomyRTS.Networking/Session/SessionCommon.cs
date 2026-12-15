using System.Diagnostics;
using System.Reflection;
using IslandEconomyRTS.Simulation.Commands;

namespace IslandEconomyRTS.Networking;

public enum SyncStatus { Ok, CatchUp, Resync, Fallback, Offline }

internal static class SyncDiagnostics
{
    public const double HoldSeconds = 2;

    // Absolute change between consecutive pong samples on the same connection.
    public static double Jitter(double previous, double current) =>
        previous < 0 ? -1 : Math.Abs(current - previous);
}

/// <summary>Session-level counters for the debug panel (message payload bytes, excluding transport framing).</summary>
public sealed class NetStats
{
    public long BytesSent { get; internal set; }
    public long BytesReceived { get; internal set; }
    public long MessagesSent { get; internal set; }
    public long MessagesReceived { get; internal set; }
    public long MalformedMessages { get; internal set; }
    public long SnapshotsSent { get; internal set; }
    public long SnapshotsReceived { get; internal set; }
    public int LastSnapshotBytes { get; internal set; }
    /// <summary>Last measured round-trip time in milliseconds (-1 = not measured yet).</summary>
    public double RttMs { get; internal set; } = -1;
}

/// <summary>Monotonic real-time clock in seconds. Networking only (timeouts, ping); never used by the simulation.</summary>
public static class NetClock
{
    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    public static double Now() => Watch.Elapsed.TotalSeconds;
}

/// <summary>Which commands a remote client may send. Dev-only commands (debug cheats such as add goods,
/// spawn ship, reveal) are never accepted from remote clients, regardless of the match's dev mode.</summary>
public static class RemoteCommandPolicy
{
    /// <summary>A command is dev-only if it implements <see cref="IDevCommand"/> or its
    /// <see cref="GameCommandAttribute"/> id starts with "dev.".</summary>
    public static bool IsDevCommand(IGameCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command is IDevCommand) return true;
        var type = command.GetType();
        var id = type.GetCustomAttribute<GameCommandAttribute>()?.Id;
        return id is not null && id.StartsWith("dev.", StringComparison.Ordinal);
    }
}

using System.Text.Json;
using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.Core;

/// <summary>One leaderboard row. <see cref="Date"/> is the local system date, for display only.</summary>
public sealed record LeaderboardEntry(string Name, long Score, string MapId, ulong Seed, double GameSeconds, bool Won, string Date);

/// <summary>DD-063: local best-of list of the last matches' final scores (<see cref="Capacity"/> entries, highest
/// score first) in <c>user://leaderboard.json</c>. Written by the client when a match ends or is left; the simulation
/// never reads it.</summary>
public static class Leaderboard
{
    public const int Capacity = 12;
    public static string FilePath => ProjectSettings.GlobalizePath("user://leaderboard.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static List<LeaderboardEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            return JsonSerializer.Deserialize<List<LeaderboardEntry>>(File.ReadAllText(FilePath), Json) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning("Leaderboard unreadable: " + e.Message);
            return [];
        }
    }

    /// <summary>The local player's entry for the match as it stands now.</summary>
    public static LeaderboardEntry? FromMatch(GameSimulation sim, int playerId)
    {
        if (!sim.State.Players.TryGetValue(playerId, out var player)) return null;
        var score = ScoreRules.ComputeAll(sim).GetValueOrDefault(playerId).Total;
        var v = sim.State.Victory;
        return new LeaderboardEntry(player.Name, score, sim.State.MapId, sim.State.Match.Seed,
            SimTime.TicksToSeconds(v.IsEnded ? v.EndedTick : sim.State.Tick), v.IsEnded && v.WinnerPlayerId == playerId,
            DateTime.Now.ToString("yyyy-MM-dd"));
    }

    /// <summary>Inserts the entry and keeps the best <see cref="Capacity"/>. Returns its rank (1-based) or 0 when it
    /// did not make the list (or writing failed).</summary>
    public static int Record(LeaderboardEntry entry)
    {
        var list = Load();
        list.Add(entry);
        list = list.OrderByDescending(e => e.Score).ThenBy(e => e.GameSeconds).Take(Capacity).ToList();
        var rank = list.IndexOf(entry) + 1;
        if (rank == 0) return 0;
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, Json));
            File.Move(tmp, FilePath, overwrite: true);
            return rank;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("Leaderboard not saved: " + e.Message);
            return 0;
        }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("Leaderboard not cleared: " + e.Message);
        }
    }
}

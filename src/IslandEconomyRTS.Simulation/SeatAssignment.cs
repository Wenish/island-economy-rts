using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation;

/// <summary>Who plays a human slot after the lobby (DD-079). A null Steam id is a direct-connect player.</summary>
public sealed record PlayerSeat(string Name, ulong? SteamId);

/// <summary>DD-079: applies the lobby's slot choice to a restored multiplayer save before its first tick, the same
/// way <see cref="MatchFactory"/> applies a new match config. Seated players take over name and Steam id; unseated
/// human players keep theirs and stay reserved. Not a gameplay rule and never called while the match runs.</summary>
public static class SeatAssignment
{
    public static void Apply(GameState state, IReadOnlyDictionary<int, PlayerSeat> seats, int hostPlayerId)
    {
        if (!state.Players.TryGetValue(hostPlayerId, out var host) || host.Kind != PlayerKind.Human || !seats.ContainsKey(hostPlayerId))
            throw new ArgumentException($"Host player {hostPlayerId} must be a seated human player.");
        var slotByPlayer = MatchConfigs.PlayerIdsBySlot(state.Match).ToDictionary(kv => kv.Value, kv => kv.Key);
        foreach (var (playerId, seat) in seats.OrderBy(kv => kv.Key))
        {
            if (!state.Players.TryGetValue(playerId, out var player) || player.Kind != PlayerKind.Human)
                throw new ArgumentException($"Player {playerId} is not a human player.");
            player.Name = seat.Name;
            player.SteamId = seat.SteamId;
            if (slotByPlayer.TryGetValue(playerId, out var slotIndex) && state.Match.Slots.FirstOrDefault(s => s.SlotIndex == slotIndex) is { } slot)
            {
                slot.Name = seat.Name;
                slot.SteamId = seat.SteamId;
            }
        }
        state.Match.IsMultiplayer = true;
        state.Match.HostPlayerId = hostPlayerId;
    }
}

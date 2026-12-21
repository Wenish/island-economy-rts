using System.Security.Cryptography;

namespace IslandEconomyRTS.Networking;

/// <summary>Host-side connection state of one human player slot (DD-078).</summary>
public sealed class PlayerPresence
{
    internal PlayerPresence(int playerId, string name)
    {
        PlayerId = playerId;
        Name = name;
    }

    public int PlayerId { get; }
    public string Name { get; internal set; }
    public PresenceState State { get; internal set; } = PresenceState.Away;
    /// <summary>Secret that reclaims this slot; null until someone joined it, and again after a kick.</summary>
    internal byte[]? Token { get; set; }
    /// <summary>Real-time deadline of the reconnect countdown while the host holds the match for this player.</summary>
    public double? Deadline { get; internal set; }
    /// <summary>Somebody joined this slot during this session and was not kicked: nobody else may take it.</summary>
    public bool Reserved => Token is not null;
    /// <summary>The host currently holds the match for this player (countdown running or expired, no decision yet).</summary>
    public bool Holding => State == PresenceState.Reconnecting && Deadline is not null;
}

/// <summary>Tracks every human slot for the host session: who is connected, who dropped and is expected back,
/// and the reconnect tokens that reclaim slots (DD-078). Session data only; it never touches the simulation
/// and uses the session clock, never the simulation tick.</summary>
public sealed class PresenceTracker
{
    private readonly SortedDictionary<int, PlayerPresence> _players = new();

    public IEnumerable<PlayerPresence> Players => _players.Values;

    public PlayerPresence? Find(int playerId) => _players.GetValueOrDefault(playerId);

    public PlayerPresence Ensure(int playerId, string name)
    {
        if (!_players.TryGetValue(playerId, out var presence))
            _players[playerId] = presence = new PlayerPresence(playerId, name);
        return presence;
    }

    /// <summary>The slot this token reclaims, if any.</summary>
    public int? SlotForToken(byte[]? token)
    {
        if (token is not { Length: ProtocolConstants.ReconnectTokenBytes }) return null;
        foreach (var p in _players.Values)
            if (p.Token is not null && CryptographicOperations.FixedTimeEquals(p.Token, token)) return p.PlayerId;
        return null;
    }

    /// <summary>Marks the player connected and returns their token (issued on the first join).</summary>
    public byte[] Seat(int playerId, string name)
    {
        var p = Ensure(playerId, name);
        p.Name = name;
        p.State = PresenceState.Connected;
        p.Deadline = null;
        p.Token ??= RandomNumberGenerator.GetBytes(ProtocolConstants.ReconnectTokenBytes);
        return p.Token;
    }

    /// <summary>The connection ended. <paramref name="holdUntil"/> starts the reconnect countdown (pause policy).</summary>
    public void Drop(int playerId, PresenceState state, double? holdUntil)
    {
        if (!_players.TryGetValue(playerId, out var p)) return;
        p.State = state;
        p.Deadline = state == PresenceState.Reconnecting ? holdUntil : null;
    }

    /// <summary>Kick: the token is revoked and the slot no longer reserved.</summary>
    public void Revoke(int playerId)
    {
        if (!_players.TryGetValue(playerId, out var p)) return;
        p.Token = null;
        p.State = PresenceState.Away;
        p.Deadline = null;
    }

    public bool ExtendWait(int playerId, double until)
    {
        if (!_players.TryGetValue(playerId, out var p) || !p.Holding) return false;
        p.Deadline = until;
        return true;
    }

    /// <summary>Stops holding for this player; the slot stays reserved for a later return.</summary>
    public bool ContinueWithout(int playerId)
    {
        if (!_players.TryGetValue(playerId, out var p) || !p.Holding) return false;
        p.State = PresenceState.Away;
        p.Deadline = null;
        return true;
    }

    public bool AnyHolding => _players.Values.Any(p => p.Holding);

    /// <summary>Whole seconds left of the shortest running countdown; 0 once any countdown expired (the host
    /// decides) or nothing is held.</summary>
    public int SecondsRemaining(double now)
    {
        var holding = _players.Values.Where(p => p.Holding).ToList();
        if (holding.Count == 0) return 0;
        var left = holding.Min(p => p.Deadline!.Value - now);
        return left <= 0 ? 0 : (int)Math.Ceiling(left);
    }
}

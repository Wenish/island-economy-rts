using System.Text.Json;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Networking;

/// <summary>Someone connected to the pre-match lobby (DD-079): the host or a remote client.</summary>
public sealed class LobbyMember
{
    internal LobbyMember(int memberId, string name, ulong steamId, int connectionId, long joinOrder)
    {
        MemberId = memberId;
        Name = name;
        SteamId = steamId;
        ConnectionId = connectionId;
        JoinOrder = joinOrder;
    }

    public int MemberId { get; }
    public string Name { get; }
    /// <summary>Transport-verified Steam id, 0 for direct connections.</summary>
    public ulong SteamId { get; }
    /// <summary>Transport connection; -1 for the host itself.</summary>
    public int ConnectionId { get; }
    /// <summary><c>MatchConfig</c> slot index, -1 = spectator. Every change clears <see cref="IsReady"/> (DD-085).</summary>
    public int SlotIndex
    {
        get => _slotIndex;
        internal set
        {
            if (_slotIndex == value) return;
            _slotIndex = value;
            IsReady = false;
        }
    }
    private int _slotIndex = -1;
    public bool IsSpectator => SlotIndex < 0;
    /// <summary>DD-085: guest reported ready. Only seated members can be ready.</summary>
    public bool IsReady { get; internal set; }
    public int RttMs { get; internal set; }
    /// <summary>Auto-assign this member when a slot frees up; false after it chose to spectate.</summary>
    internal bool WantsSlot { get; set; } = true;
    /// <summary>Seated by auto-assign without matching the saved owner; the owner may take the slot back.</summary>
    internal bool Placeholder { get; set; }
    internal long JoinOrder { get; }
}

/// <summary>Everything the host needs to start the match from the lobby: the final config (empty open slots
/// closed for new matches), which member plays which player and the seats for <see cref="SeatAssignment"/>.</summary>
public sealed record LobbyStartPlan(MatchConfig Config, IReadOnlyDictionary<int, int> PlayerByMember, int HostPlayerId,
    IReadOnlyDictionary<int, PlayerSeat> SeatsByPlayer);

/// <summary>Host-side pre-match lobby (DD-079): settings, max connections, members and their seats. Everyone joins
/// as a spectator and is auto-assigned to a free player slot (Human slot) when possible; members can switch to
/// another free slot or back to spectating. For saves the settings are locked, the slots are the saved human
/// players and auto-assign prefers the saved owner (Steam id, then name). Session data only.</summary>
public sealed class LobbyState
{
    private readonly List<LobbyMember> _members = [];
    private readonly HashSet<int> _lockedSlots;
    private int _nextMemberId = ProtocolConstants.MemberIdBase;
    private long _joinOrder;

    public LobbyState(MatchConfig config, string hostName, ulong hostSteamId = 0, int maxConnections = 8, bool isSave = false,
        IEnumerable<int>? lockedSlots = null)
    {
        Config = Clone(config);
        IsSave = isSave;
        _lockedSlots = lockedSlots?.ToHashSet() ?? [];
        MaxConnections = Math.Clamp(maxConnections, ProtocolConstants.MinConnections, ProtocolConstants.MaxConnections);
        HostMemberId = AddMember(hostName, hostSteamId, -1).MemberId;
    }

    /// <summary>Lobby for a restored multiplayer save: slots named after the saved players, defeated players locked.</summary>
    public static LobbyState ForSave(GameState state, string hostName, ulong hostSteamId = 0, int maxConnections = 8)
    {
        var config = Clone(state.Match);
        var ids = MatchConfigs.PlayerIdsBySlot(config);
        var locked = new List<int>();
        foreach (var slot in config.Slots)
        {
            if (!ids.TryGetValue(slot.SlotIndex, out var playerId) || !state.Players.TryGetValue(playerId, out var player)) continue;
            slot.Name = player.Name;
            slot.SteamId = player.SteamId;
            if (slot.Kind == SlotKind.Human && player.IsDefeated) locked.Add(slot.SlotIndex);
        }
        return new LobbyState(config, hostName, hostSteamId, maxConnections, true, locked);
    }

    public MatchConfig Config { get; private set; }
    public bool IsSave { get; }

    /// <summary>Lobby title shown to every member (protocol 26), at most <see cref="MaxNameChars"/> characters.</summary>
    public string Name
    {
        get => _name;
        set
        {
            var trimmed = (value ?? "").Trim();
            if (trimmed.Length > MaxNameChars) trimmed = trimmed[..MaxNameChars];
            if (trimmed == _name) return;
            _name = trimmed;
            Changed();
        }
    }

    public const int MaxNameChars = 48;
    private string _name = "";
    public int MaxConnections { get; private set; }
    public int HostMemberId { get; }
    public IReadOnlyList<LobbyMember> Members => _members;
    public bool IsFull => _members.Count >= MaxConnections;
    /// <summary>Increments on every change; the host session broadcasts when it moved.</summary>
    public int Version { get; private set; }

    public LobbyMember Host => Find(HostMemberId)!;
    public LobbyMember? Find(int memberId) => _members.FirstOrDefault(m => m.MemberId == memberId);
    public LobbyMember? Occupant(int slotIndex) => _members.FirstOrDefault(m => m.SlotIndex == slotIndex);

    /// <summary>A Human slot the host offers to players (and, for saves, whose player is not defeated).</summary>
    public bool IsPlayerSlot(int slotIndex) =>
        !_lockedSlots.Contains(slotIndex) && Config.Slots.Any(s => s.SlotIndex == slotIndex && s.Kind == SlotKind.Human);

    public List<int> FreeSlots() =>
        Config.Slots.Where(s => IsPlayerSlot(s.SlotIndex) && Occupant(s.SlotIndex) is null).Select(s => s.SlotIndex).OrderBy(i => i).ToList();

    public LobbyMember AddMember(string name, ulong steamId, int connectionId)
    {
        var member = new LobbyMember(_nextMemberId++, name, steamId, connectionId, _joinOrder++);
        _members.Add(member);
        if (IsSave && OwnedSlot(member) is { } own && Occupant(own) is { Placeholder: true } placeholder)
        {
            placeholder.SlotIndex = -1;
            member.SlotIndex = own;
        }
        Fill();
        Changed();
        return member;
    }

    public bool Remove(int memberId)
    {
        if (memberId == HostMemberId || Find(memberId) is not { } member) return false;
        _members.Remove(member);
        Fill();
        Changed();
        return true;
    }

    /// <summary>Seats the member in a free player slot. Returns an explanation when that is not possible.</summary>
    public string? TakeSlot(int memberId, int slotIndex)
    {
        if (Find(memberId) is not { } member) return "Unknown lobby member.";
        if (!IsPlayerSlot(slotIndex)) return "That is not an open player slot.";
        var occupant = Occupant(slotIndex);
        if (occupant == member)
        {
            if (member.Placeholder)
            {
                member.Placeholder = false;
                Changed();
            }
            return null;
        }
        if (occupant is not null) return $"That slot is already taken by {occupant.Name}.";
        member.SlotIndex = slotIndex;
        member.WantsSlot = true;
        member.Placeholder = false;
        Fill();
        Changed();
        return null;
    }

    /// <summary>Back to the spectators; the member is not auto-assigned again until it takes a slot itself.</summary>
    public bool LeaveSlot(int memberId)
    {
        if (Find(memberId) is not { } member) return false;
        member.WantsSlot = false;
        member.Placeholder = false;
        if (member.SlotIndex >= 0)
        {
            member.SlotIndex = -1;
            Fill();
        }
        Changed();
        return true;
    }

    /// <summary>DD-085: a seated member reports ready (or takes it back). The host always counts as ready.</summary>
    public string? SetReady(int memberId, bool ready)
    {
        if (Find(memberId) is not { } member) return "Unknown lobby member.";
        if (member.IsSpectator) return "Take a player slot first.";
        if (member.IsReady == ready) return null;
        member.IsReady = ready;
        Changed();
        return null;
    }

    /// <summary>The host or a member who reported ready.</summary>
    public bool CountsAsReady(LobbyMember member) => member.MemberId == HostMemberId || member.IsReady;

    /// <summary>Seated guests who have not reported ready (the host may still start, DD-085).</summary>
    public List<LobbyMember> NotReadyMembers() =>
        _members.Where(m => !m.IsSpectator && !CountsAsReady(m)).OrderBy(m => m.SlotIndex).ToList();

    /// <summary>True when another slot that is not closed already uses <paramref name="color"/>.</summary>
    public bool ColorTaken(int slotIndex, string color) =>
        Config.Slots.Any(s => s.SlotIndex != slotIndex && s.Kind != SlotKind.Closed && string.Equals(s.Color, color, StringComparison.OrdinalIgnoreCase));

    /// <summary>DD-085: a seated member picks the colour of its own slot. Colours of other active slots are locked;
    /// saves keep their colours.</summary>
    public string? SetColor(int memberId, int colorIndex)
    {
        if (Find(memberId) is not { } member) return "Unknown lobby member.";
        if (IsSave) return "Colours of a saved match cannot be changed.";
        if (member.IsSpectator) return "Take a player slot first.";
        if (colorIndex < 0 || colorIndex >= MatchConfigs.PlayerColors.Length) return "Unknown colour.";
        var color = MatchConfigs.PlayerColors[colorIndex];
        var slot = Config.Slots.FirstOrDefault(s => s.SlotIndex == member.SlotIndex);
        if (slot is null) return "That is not an open player slot.";
        if (string.Equals(slot.Color, color, StringComparison.OrdinalIgnoreCase)) return null;
        if (ColorTaken(slot.SlotIndex, color)) return "That colour is already taken.";
        slot.Color = color;
        Changed();
        return null;
    }

    /// <summary>Host only: replaces the match settings (not for saves). Members whose slot is no longer a player
    /// slot become spectators and are auto-assigned elsewhere if possible.</summary>
    public void SetConfig(MatchConfig config)
    {
        if (IsSave) throw new InvalidOperationException("The settings of a saved match cannot be changed.");
        Config = Clone(config);
        foreach (var member in _members.Where(m => m.SlotIndex >= 0 && !IsPlayerSlot(m.SlotIndex)))
            member.SlotIndex = -1;
        Fill();
        Changed();
    }

    /// <summary>Host only: total connections including the host and spectators, never below the current members.</summary>
    public void SetMaxConnections(int value)
    {
        var clamped = Math.Clamp(value, Math.Max(ProtocolConstants.MinConnections, _members.Count), ProtocolConstants.MaxConnections);
        if (clamped == MaxConnections) return;
        MaxConnections = clamped;
        Changed();
    }

    internal void SetRtt(int memberId, int rttMs)
    {
        if (Find(memberId) is { } member) member.RttMs = rttMs;
    }

    /// <summary>Why the host cannot start yet, or null.</summary>
    public string? StartBlocker() => Host.IsSpectator ? "Take a player slot before starting the match." : null;

    public int EmptyPlayerSlots => FreeSlots().Count;

    /// <summary>The final config and seats. New matches close empty player slots; saves keep them (reserved).</summary>
    public LobbyStartPlan BuildStart()
    {
        if (StartBlocker() is { } blocker) throw new InvalidOperationException(blocker);
        var config = Clone(Config);
        config.IsMultiplayer = true;
        var seated = _members.Where(m => m.SlotIndex >= 0).ToDictionary(m => m.SlotIndex);
        if (!IsSave)
        {
            foreach (var slot in config.Slots.Where(s => s.Kind == SlotKind.Human))
            {
                if (seated.TryGetValue(slot.SlotIndex, out var member))
                {
                    slot.Name = member.Name;
                    slot.SteamId = member.SteamId == 0 ? null : member.SteamId;
                }
                else
                {
                    slot.Kind = SlotKind.Closed;
                }
            }
        }
        var ids = MatchConfigs.PlayerIdsBySlot(config);
        var playerByMember = new Dictionary<int, int>();
        var seats = new Dictionary<int, PlayerSeat>();
        foreach (var (slotIndex, member) in seated.OrderBy(kv => kv.Key))
        {
            var playerId = ids[slotIndex];
            playerByMember[member.MemberId] = playerId;
            seats[playerId] = new PlayerSeat(member.Name, member.SteamId == 0 ? null : member.SteamId);
        }
        var host = playerByMember[HostMemberId];
        config.HostPlayerId = host;
        return new LobbyStartPlan(config, playerByMember, host, seats);
    }

    public LobbyStateMessage ToMessage() => new(
        _members.Select(m => new LobbyMemberEntry(m.MemberId, m.Name, m.SlotIndex, m.RttMs, CountsAsReady(m) && !m.IsSpectator)).ToList(),
        HostMemberId, MaxConnections, IsSave, JsonSerializer.SerializeToUtf8Bytes(Config, SaveGameSerializer.JsonOptions), Name);

    public static MatchConfig Clone(MatchConfig config) =>
        JsonSerializer.Deserialize<MatchConfig>(JsonSerializer.SerializeToUtf8Bytes(config, SaveGameSerializer.JsonOptions), SaveGameSerializer.JsonOptions)
        ?? throw new InvalidOperationException("Match config could not be copied.");

    private void Changed() => Version++;

    // Waiting members in join order take the slot they would pick (saved owner first, then the first free one).
    private void Fill()
    {
        foreach (var member in _members.Where(m => m.WantsSlot && m.SlotIndex < 0).OrderBy(m => m.JoinOrder).ToList())
        {
            var free = FreeSlots();
            if (free.Count == 0) return;
            var own = IsSave ? OwnedSlot(member) : null;
            if (own is not null && free.Contains(own.Value))
            {
                member.SlotIndex = own.Value;
                member.Placeholder = false;
            }
            else
            {
                member.SlotIndex = free[0];
                member.Placeholder = IsSave;
            }
        }
    }

    // The saved slot this member owned: same Steam id, else same name.
    private int? OwnedSlot(LobbyMember member)
    {
        var slots = Config.Slots.Where(s => IsPlayerSlot(s.SlotIndex)).OrderBy(s => s.SlotIndex).ToList();
        if (member.SteamId != 0 && slots.FirstOrDefault(s => s.SteamId == member.SteamId) is { } bySteam) return bySteam.SlotIndex;
        return slots.FirstOrDefault(s => string.Equals(s.Name, member.Name, StringComparison.OrdinalIgnoreCase))?.SlotIndex;
    }
}

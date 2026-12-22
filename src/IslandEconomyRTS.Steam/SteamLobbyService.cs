using System.Globalization;
using IslandEconomyRTS.Networking;
using Steamworks;

namespace IslandEconomyRTS.Steam;

/// <summary>Lobby as listed by the browser (data read from lobby metadata). DD-085: map, victory, mode
/// ("new"/"save"), seated players of <see cref="PlayerSlots"/>, <see cref="Seats"/> ("1:Ann;2:(free)"), the match
/// config JSON (empty if missing or too big), <see cref="IncompatibleReason"/> (null when joinable by this build)
/// and the estimated ping (-1 unknown).</summary>
public sealed record SteamLobbyInfo(
    ulong LobbyId,
    string Name,
    ulong HostSteamId,
    int Members,
    int MaxMembers,
    int ProtocolVersion,
    string ContentHash,
    string GameVersion,
    string State,
    string Map,
    string Victory,
    string Mode,
    int Seated,
    int PlayerSlots,
    string Seats,
    string ConfigJson,
    string? IncompatibleReason,
    int PingMs)
{
    public bool IsCompatible => IncompatibleReason is null;
    public bool IsFull => MaxMembers > 0 && Members >= MaxMembers;
    public bool IsSave => Mode == SteamLobbyService.ModeSave;
}

public sealed record SteamLobbyMember(ulong SteamId, string Name, bool IsReady, bool IsOwner);

/// <summary>One lobby chat line. <see cref="IsSystem"/> lines (joined/left) have no typed text from a member.</summary>
public sealed record SteamLobbyChatLine(ulong SenderSteamId, string SenderName, string Text, bool IsSystem);

/// <summary>Steam lobbies for match setup: create, browse (lobbies of this game, incompatible ones flagged), join,
/// leave, member list, invites, ready flags (member data), match details for the browser (lobby data, owner only)
/// and match start. All events are raised from <see cref="SteamService.RunCallbacks"/> on the main thread.
/// Gameplay traffic does not go through the lobby; it uses <see cref="SteamTransport"/>.</summary>
public sealed class SteamLobbyService : IDisposable
{
    public const string GameKey = "game";
    public const string GameId = "islandeconomyrts";
    public const string ProtocolKey = "protocol";
    public const string ContentKey = "content";
    public const string VersionKey = "version";
    public const string NameKey = "name";
    public const string HostKey = "host";
    public const string StateKey = "state";
    public const string ReadyKey = "ready";
    public const string StateLobby = "lobby";
    public const string StateStarted = "started";
    public const string MapKey = "map";
    public const string VictoryKey = "victory";
    public const string ModeKey = "mode";
    public const string SeatedKey = "seated";
    public const string SlotsKey = "slots";
    public const string SeatsKey = "seats";
    public const string ConfigKey = "config";
    public const string PingLocationKey = "pingloc";
    public const string ModeNew = "new";
    public const string ModeSave = "save";
    /// <summary>Steam limits one lobby data value to 8 KB; a bigger config is not published.</summary>
    public const int MaxLobbyDataBytes = 8192;

    private readonly SteamService _steam;
    private readonly string _contentHash;
    private readonly string _gameVersion;
    private readonly CallResult<LobbyCreated_t> _createResult;
    private readonly CallResult<LobbyMatchList_t> _listResult;
    private readonly CallResult<LobbyEnter_t> _enterResult;
    private readonly Callback<LobbyChatUpdate_t> _chatUpdate;
    private readonly Callback<LobbyDataUpdate_t> _dataUpdate;
    private readonly Callback<GameLobbyJoinRequested_t> _joinRequested;
    private readonly Callback<LobbyChatMsg_t> _chatMessage;
    private readonly byte[] _chatBuffer = new byte[4096];
    private string _pendingLobbyName = "";
    private bool _matchStartRaised;

    /// <param name="contentHash">Content hash of this build; only lobbies with the same hash are listed/joined.</param>
    /// <param name="gameVersion">Game version shown in the lobby (informational; the handshake enforces it).</param>
    public SteamLobbyService(SteamService steam, string contentHash, string gameVersion)
    {
        _steam = steam ?? throw new ArgumentNullException(nameof(steam));
        if (!steam.IsRunning) throw new InvalidOperationException("Steam is not running: " + steam.StatusMessage);
        _contentHash = contentHash;
        _gameVersion = gameVersion;
        _createResult = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
        _listResult = CallResult<LobbyMatchList_t>.Create(OnLobbyList);
        _enterResult = CallResult<LobbyEnter_t>.Create(OnLobbyEntered);
        _chatUpdate = Callback<LobbyChatUpdate_t>.Create(OnChatUpdate);
        _dataUpdate = Callback<LobbyDataUpdate_t>.Create(OnDataUpdate);
        _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
        _chatMessage = Callback<LobbyChatMsg_t>.Create(OnChatMessage);
    }

    public ulong CurrentLobbyId { get; private set; }
    public bool InLobby => CurrentLobbyId != 0;
    public ulong OwnerSteamId => InLobby ? SteamMatchmaking.GetLobbyOwner(Lobby).m_SteamID : 0;
    public bool IsOwner => InLobby && OwnerSteamId == _steam.LocalSteamId;
    public IReadOnlyList<SteamLobbyMember> Members { get; private set; } = [];

    public event Action<ulong>? LobbyEntered;
    public event Action<string>? LobbyError;
    public event Action<IReadOnlyList<SteamLobbyInfo>>? LobbyListReceived;
    public event Action? MembersChanged;
    public event Action? LobbyDataChanged;
    /// <summary>A friend invite was accepted in the Steam overlay; the menu handles joining.
    /// Args: lobby id, inviting friend.</summary>
    public event Action<ulong, ulong>? InviteAccepted;
    /// <summary>The owner started the match. Arg: host Steam id to connect the <see cref="SteamTransport"/> to.</summary>
    public event Action<ulong>? MatchStarted;
    /// <summary>DD-078: a lobby chat line (own lines arrive back through Steam too) or a joined/left notice.</summary>
    public event Action<SteamLobbyChatLine>? ChatReceived;

    private CSteamID Lobby => new(CurrentLobbyId);

    public void CreateLobby(string name, int maxMembers, bool friendsOnly = false)
    {
        LeaveLobby();
        _pendingLobbyName = string.IsNullOrWhiteSpace(name) ? $"{_steam.PersonaName}'s match" : name;
        var type = friendsOnly ? ELobbyType.k_ELobbyTypeFriendsOnly : ELobbyType.k_ELobbyTypePublic;
        _createResult.Set(SteamMatchmaking.CreateLobby(type, Math.Clamp(maxMembers, 1, 250)));
    }

    /// <summary>Requests open lobbies of this game. DD-085: lobbies of other versions stay in the list with
    /// <see cref="SteamLobbyInfo.IncompatibleReason"/> set; joining them is still refused.</summary>
    public void RequestLobbyList()
    {
        SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, GameId, ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListStringFilter(StateKey, StateLobby, ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
        _listResult.Set(SteamMatchmaking.RequestLobbyList());
    }

    public void JoinLobby(ulong lobbyId)
    {
        if (lobbyId == CurrentLobbyId) return;
        LeaveLobby();
        _enterResult.Set(SteamMatchmaking.JoinLobby(new CSteamID(lobbyId)));
    }

    public void LeaveLobby()
    {
        _createResult.Cancel();
        _enterResult.Cancel();
        if (!InLobby) return;
        SteamMatchmaking.LeaveLobby(Lobby);
        CurrentLobbyId = 0;
        _matchStartRaised = false;
        Members = [];
        MembersChanged?.Invoke();
    }

    /// <summary>Opens the Steam overlay friend invite dialog for the current lobby.</summary>
    public void OpenInviteOverlay()
    {
        if (InLobby) SteamFriends.ActivateGameOverlayInviteDialog(Lobby);
    }

    public void SetReady(bool ready)
    {
        if (InLobby) SteamMatchmaking.SetLobbyMemberData(Lobby, ReadyKey, ready ? "1" : "0");
    }

    /// <summary>True while the owner's lobby has no ping location yet (relay network still starting); the host keeps
    /// calling <see cref="SetMatchInfo"/> until it is published.</summary>
    public bool PingLocationPending => IsOwner && GetLobbyData(PingLocationKey).Length == 0;

    /// <summary>Owner only (DD-085): match details for the lobby browser. <paramref name="seats"/> lists the slots as
    /// "1:Ann;2:(free)"; <paramref name="configJson"/> (match config for the details view) is dropped when it exceeds
    /// the Steam value limit. Only changed values are written.</summary>
    public void SetMatchInfo(string map, string victory, bool isSave, int seated, int playerSlots, string seats, string? configJson)
    {
        if (!IsOwner) return;
        SetIfChanged(MapKey, map);
        SetIfChanged(VictoryKey, victory);
        SetIfChanged(ModeKey, isSave ? ModeSave : ModeNew);
        SetIfChanged(SeatedKey, seated.ToString(CultureInfo.InvariantCulture));
        SetIfChanged(SlotsKey, playerSlots.ToString(CultureInfo.InvariantCulture));
        SetIfChanged(SeatsKey, seats);
        var config = configJson ?? "";
        SetIfChanged(ConfigKey, System.Text.Encoding.UTF8.GetByteCount(config) < MaxLobbyDataBytes ? config : "");
        if (GetLobbyData(PingLocationKey).Length == 0 && LocalPingLocation() is { } ping) SetIfChanged(PingLocationKey, ping);
    }

    private void SetIfChanged(string key, string value)
    {
        if (SteamMatchmaking.GetLobbyData(Lobby, key) != value) SteamMatchmaking.SetLobbyData(Lobby, key, value);
    }

    /// <summary>This machine's relay ping location as a string, or null while the relay network is not ready.</summary>
    private static string? LocalPingLocation()
    {
        if (SteamNetworkingUtils.GetLocalPingLocation(out var location) < 0) return null;
        SteamNetworkingUtils.ConvertPingLocationToString(ref location, out var text, 1024);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static int EstimatePing(string pingLocation)
    {
        if (pingLocation.Length == 0 || !SteamNetworkingUtils.ParsePingLocationString(pingLocation, out var location)) return -1;
        var ms = SteamNetworkingUtils.EstimatePingTimeFromLocalHost(ref location);
        return ms < 0 ? -1 : ms;
    }

    public string GetLobbyData(string key) => InLobby ? SteamMatchmaking.GetLobbyData(Lobby, key) : "";

    /// <summary>Owner only: the Steam lobby size follows the session's max connections (DD-079).</summary>
    public bool SetMemberLimit(int maxMembers) => IsOwner && SteamMatchmaking.SetLobbyMemberLimit(Lobby, Math.Clamp(maxMembers, 1, 250));

    /// <summary>Sends a lobby chat line to all members (normalized and capped like in-match chat).</summary>
    public bool SendChat(string text)
    {
        var line = ChatRouter.Normalize(text);
        if (!InLobby || line.Length == 0) return false;
        var bytes = System.Text.Encoding.UTF8.GetBytes(line);
        return SteamMatchmaking.SendLobbyChatMsg(Lobby, bytes, bytes.Length);
    }

    public bool AllMembersReady => Members.Count > 0 && Members.All(m => m.IsOwner || m.IsReady);

    /// <summary>Owner only: marks the lobby started and closes it for new joins. Members receive
    /// <see cref="MatchStarted"/> and connect to the owner via <see cref="SteamTransport"/>.</summary>
    public bool StartMatch()
    {
        if (!IsOwner) return false;
        if (!SteamMatchmaking.SetLobbyJoinable(Lobby, false)) return false;
        if (SteamMatchmaking.SetLobbyData(Lobby, HostKey, _steam.LocalSteamId.ToString(CultureInfo.InvariantCulture))
            && SteamMatchmaking.SetLobbyData(Lobby, StateKey, StateStarted)) return true;
        SteamMatchmaking.SetLobbyJoinable(Lobby, true);
        return false;
    }

    public void Dispose()
    {
        LeaveLobby();
        _createResult.Dispose();
        _listResult.Dispose();
        _enterResult.Dispose();
        _chatUpdate.Dispose();
        _dataUpdate.Dispose();
        _joinRequested.Dispose();
        _chatMessage.Dispose();
    }

    private void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
    {
        if (ioFailure || result.m_eResult != EResult.k_EResultOK)
        {
            LobbyError?.Invoke($"Could not create lobby ({(ioFailure ? "I/O failure" : result.m_eResult.ToString())}).");
            return;
        }
        CurrentLobbyId = result.m_ulSteamIDLobby;
        _matchStartRaised = false;
        SteamMatchmaking.SetLobbyData(Lobby, GameKey, GameId);
        SteamMatchmaking.SetLobbyData(Lobby, ProtocolKey, ProtocolConstants.ProtocolVersion.ToString(CultureInfo.InvariantCulture));
        SteamMatchmaking.SetLobbyData(Lobby, ContentKey, _contentHash);
        SteamMatchmaking.SetLobbyData(Lobby, VersionKey, _gameVersion);
        SteamMatchmaking.SetLobbyData(Lobby, NameKey, _pendingLobbyName);
        SteamMatchmaking.SetLobbyData(Lobby, HostKey, _steam.LocalSteamId.ToString(CultureInfo.InvariantCulture));
        SteamMatchmaking.SetLobbyData(Lobby, StateKey, StateLobby);
        if (LocalPingLocation() is { } ping) SteamMatchmaking.SetLobbyData(Lobby, PingLocationKey, ping);
        SetReady(true);
        RefreshMembers();
        LobbyEntered?.Invoke(CurrentLobbyId);
    }

    private void OnLobbyList(LobbyMatchList_t result, bool ioFailure)
    {
        if (ioFailure)
        {
            LobbyError?.Invoke("Lobby search failed (I/O failure).");
            return;
        }
        var list = new List<SteamLobbyInfo>();
        for (var i = 0; i < (int)result.m_nLobbiesMatching; i++)
        {
            var id = SteamMatchmaking.GetLobbyByIndex(i);
            list.Add(ReadInfo(id));
        }
        LobbyListReceived?.Invoke(list);
    }

    private void OnLobbyEntered(LobbyEnter_t result, bool ioFailure)
    {
        // 1 = k_EChatRoomEnterResponseSuccess
        if (ioFailure || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
        {
            LobbyError?.Invoke(ioFailure ? "Could not join lobby (I/O failure)." : $"Could not join lobby ({(EChatRoomEnterResponse)result.m_EChatRoomEnterResponse}).");
            return;
        }
        var lobby = new CSteamID(result.m_ulSteamIDLobby);
        var info = ReadInfo(lobby);
        if (SteamMatchmaking.GetLobbyData(lobby, GameKey) != GameId || info.GameVersion != _gameVersion || info.ProtocolVersion != ProtocolConstants.ProtocolVersion || info.ContentHash != _contentHash)
        {
            SteamMatchmaking.LeaveLobby(lobby);
            LobbyError?.Invoke($"Lobby is incompatible (protocol {info.ProtocolVersion}, game {info.GameVersion}); this game uses protocol {ProtocolConstants.ProtocolVersion}, version {_gameVersion}.");
            return;
        }
        CurrentLobbyId = result.m_ulSteamIDLobby;
        _matchStartRaised = false;
        SetReady(false);
        RefreshMembers();
        LobbyEntered?.Invoke(CurrentLobbyId);
        CheckMatchStarted();
    }

    private void OnChatUpdate(LobbyChatUpdate_t update)
    {
        if (update.m_ulSteamIDLobby != CurrentLobbyId) return;
        RefreshMembers();
        var who = update.m_ulSteamIDUserChanged;
        var change = (EChatMemberStateChange)update.m_rgfChatMemberStateChange;
        var text = change.HasFlag(EChatMemberStateChange.k_EChatMemberStateChangeEntered) ? "joined the lobby."
            : change.HasFlag(EChatMemberStateChange.k_EChatMemberStateChangeDisconnected) ? "lost connection to the lobby."
            : change.HasFlag(EChatMemberStateChange.k_EChatMemberStateChangeKicked) || change.HasFlag(EChatMemberStateChange.k_EChatMemberStateChangeBanned) ? "was removed from the lobby."
            : "left the lobby.";
        var name = _steam.GetPersonaName(who);
        ChatReceived?.Invoke(new SteamLobbyChatLine(who, name, $"{name} {text}", true));
    }

    private void OnChatMessage(LobbyChatMsg_t message)
    {
        if (message.m_ulSteamIDLobby != CurrentLobbyId || message.m_eChatEntryType != (byte)EChatEntryType.k_EChatEntryTypeChatMsg) return;
        var length = SteamMatchmaking.GetLobbyChatEntry(Lobby, (int)message.m_iChatID, out var sender, _chatBuffer, _chatBuffer.Length, out _);
        if (length <= 0) return;
        var text = ChatRouter.Normalize(System.Text.Encoding.UTF8.GetString(_chatBuffer, 0, length));
        if (text.Length == 0) return;
        ChatReceived?.Invoke(new SteamLobbyChatLine(sender.m_SteamID, _steam.GetPersonaName(sender.m_SteamID), text, false));
    }

    private void OnDataUpdate(LobbyDataUpdate_t update)
    {
        if (update.m_ulSteamIDLobby != CurrentLobbyId || update.m_bSuccess == 0) return;
        if (update.m_ulSteamIDMember == update.m_ulSteamIDLobby)
        {
            LobbyDataChanged?.Invoke();
            CheckMatchStarted();
        }
        else
        {
            RefreshMembers();
        }
    }

    private void OnJoinRequested(GameLobbyJoinRequested_t request)
    {
        InviteAccepted?.Invoke(request.m_steamIDLobby.m_SteamID, request.m_steamIDFriend.m_SteamID);

    }

    private void CheckMatchStarted()
    {
        if (_matchStartRaised || IsOwner || GetLobbyData(StateKey) != StateStarted) return;
        if (!ulong.TryParse(GetLobbyData(HostKey), NumberStyles.None, CultureInfo.InvariantCulture, out var host) || host == 0)
            host = OwnerSteamId;
        _matchStartRaised = true;
        MatchStarted?.Invoke(host);
    }

    private void RefreshMembers()
    {
        if (!InLobby)
        {
            Members = [];
            MembersChanged?.Invoke();
            return;
        }
        var owner = OwnerSteamId;
        var count = SteamMatchmaking.GetNumLobbyMembers(Lobby);
        var members = new List<SteamLobbyMember>(count);
        for (var i = 0; i < count; i++)
        {
            var id = SteamMatchmaking.GetLobbyMemberByIndex(Lobby, i).m_SteamID;
            var ready = SteamMatchmaking.GetLobbyMemberData(Lobby, new CSteamID(id), ReadyKey) == "1";
            members.Add(new SteamLobbyMember(id, _steam.GetPersonaName(id), ready, id == owner));
        }
        Members = members;
        MembersChanged?.Invoke();
    }

    private SteamLobbyInfo ReadInfo(CSteamID id)
    {
        int.TryParse(SteamMatchmaking.GetLobbyData(id, ProtocolKey), NumberStyles.None, CultureInfo.InvariantCulture, out var protocol);
        ulong.TryParse(SteamMatchmaking.GetLobbyData(id, HostKey), NumberStyles.None, CultureInfo.InvariantCulture, out var host);
        int.TryParse(SteamMatchmaking.GetLobbyData(id, SeatedKey), NumberStyles.None, CultureInfo.InvariantCulture, out var seated);
        int.TryParse(SteamMatchmaking.GetLobbyData(id, SlotsKey), NumberStyles.None, CultureInfo.InvariantCulture, out var slots);
        var content = SteamMatchmaking.GetLobbyData(id, ContentKey);
        var version = SteamMatchmaking.GetLobbyData(id, VersionKey);
        return new SteamLobbyInfo(
            id.m_SteamID,
            SteamMatchmaking.GetLobbyData(id, NameKey),
            host,
            SteamMatchmaking.GetNumLobbyMembers(id),
            SteamMatchmaking.GetLobbyMemberLimit(id),
            protocol,
            content,
            version,
            SteamMatchmaking.GetLobbyData(id, StateKey),
            SteamMatchmaking.GetLobbyData(id, MapKey),
            SteamMatchmaking.GetLobbyData(id, VictoryKey),
            SteamMatchmaking.GetLobbyData(id, ModeKey),
            seated,
            slots,
            SteamMatchmaking.GetLobbyData(id, SeatsKey),
            SteamMatchmaking.GetLobbyData(id, ConfigKey),
            IncompatibleReason(version, protocol, content),
            EstimatePing(SteamMatchmaking.GetLobbyData(id, PingLocationKey)));
    }

    /// <summary>Why this build cannot join a lobby of this game, or null when it can.</summary>
    private string? IncompatibleReason(string version, int protocol, string content)
    {
        if (version != _gameVersion) return $"Different game version ({(version.Length > 0 ? version : "unknown")}, you have {_gameVersion})";
        if (protocol != ProtocolConstants.ProtocolVersion) return $"Different network protocol ({protocol}, you have {ProtocolConstants.ProtocolVersion})";
        if (content != _contentHash) return "Different game data (content mismatch)";
        return null;
    }
}

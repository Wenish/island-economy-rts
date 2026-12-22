using System.Net.Sockets;
using System.Text.Json;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>DD-079 pre-match lobby on the match setup screen. The host opens the lobby (TCP or Steam), keeps
/// editing every setting (new matches) and starts the match; guests see the settings read-only. Everyone joins as
/// a spectator, is auto-assigned to a free "Player" slot and can take another free slot or leave it. Saves lock
/// the settings; their slots are the saved players.</summary>
public sealed partial class MatchSetupScreen
{
    private GameSimulation? _save;
    private HostSession? _host;
    private ClientSession? _guest;
    private ITransport? _transport;
    private string _label = "";
    private string? _address;
    private ulong _hostSteamId;
    private bool _entered;
    private bool _settingsLocked;
    private bool _confirmStart;
    private string? _publishedJson;
    private string? _appliedJson;
    private LobbyView? _lastView;
    private string _seatSignature = "";
    private string _memberSignature = "";
    private readonly Dictionary<int, string> _configNames = [];

    /// <summary>Status strip above the columns (lobby state, connections, max connections, invite).</summary>
    private PanelContainer? _lobbyStrip;
    private HBoxContainer _stripRow = null!;
    /// <summary>Members and chat card in the left column.</summary>
    private PanelContainer _lobbyCard = null!;
    private VBoxContainer _lobbyLive = null!;
    private Label _lobbyHint = null!;
    private Label _lobbyInfo = null!;
    private Label _lobbySummary = null!;
    private SpinBox _maxConnections = null!;
    private VBoxContainer _memberList = null!;
    private RichTextLabel _chatLog = null!;

    /// <summary>Guest in a host's lobby (after <see cref="ConnectDialog"/> received the lobby welcome).</summary>
    public MatchSetupScreen(ClientSession guest, ITransport transport, string label, string? address, ulong hostSteamId)
        : this(MatchSetupMode.LobbyGuest)
    {
        _guest = guest;
        _transport = transport;
        _label = label;
        _address = address;
        _hostSteamId = hostSteamId;
    }

    /// <summary>Hosts a restored multiplayer save: settings locked, players reclaim their saved slots.</summary>
    public MatchSetupScreen(GameSimulation save, MatchSetupMode mode, int port = 0) : this(mode, port) => _save = save;

    /// <summary>Create lobby dialog (WP-2): Steam lobby name, empty = "&lt;name&gt;'s match".</summary>
    public string? LobbyName { get; set; }

    /// <summary>Create lobby dialog: Steam lobby only visible to friends.</summary>
    public bool FriendsOnly { get; set; }

    /// <summary>Create lobby dialog: max. connections the lobby opens with (2 to 16).</summary>
    public int InitialMaxConnections { get; set; } = 8;

    /// <summary>Dev start (<c>--direct-host</c>): these settings instead of the defaults.</summary>
    public MatchConfig? Preset { get; init; }

    /// <summary>Dev start: opens the lobby right away and starts once every player slot is taken.</summary>
    public bool AutoStart { get; init; }

    private bool LobbyOpen => _host?.InLobby == true || _guest?.State == ClientConnectionState.InLobby;
    private LobbyMemberEntry? Me => Members.FirstOrDefault(m => m.MemberId == MyMemberId);
    private bool GuestSeated => _guest is not null && LobbyOpen && Me is { SlotIndex: >= 0 };
    private string _colorSignature = "";
    private bool IsSaveLobby => _save is not null || _guest?.Lobby?.IsSave == true;
    private int MyMemberId => _host?.Lobby?.HostMemberId ?? _guest?.MemberId ?? 0;
    private int HostMemberId => _host?.Lobby?.HostMemberId ?? _guest?.Lobby?.HostMemberId ?? 0;

    private IReadOnlyList<LobbyMemberEntry> Members =>
        _host?.Lobby is { } lobby ? lobby.Members.Select(m => new LobbyMemberEntry(m.MemberId, m.Name, m.SlotIndex, m.RttMs, !m.IsSpectator && lobby.CountsAsReady(m))).ToList()
        : _guest?.State == ClientConnectionState.InLobby ? _guest.Lobby?.Members ?? []
        : [];

    private void BuildLobby()
    {
        if (!Multiplayer) return;
        _lobbyStrip = Card(null, out var strip);
        Body.AddChild(_lobbyStrip);
        Body.MoveChild(_lobbyStrip, 0);
        _stripRow = new HBoxContainer();
        _stripRow.AddThemeConstantOverride("separation", 10);
        strip.AddChild(_stripRow);
        var status = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        status.AddThemeConstantOverride("separation", 2);
        _stripRow.AddChild(status);
        _lobbyInfo = Note(_mode == MatchSetupMode.LobbyGuest
            ? "Pick a free player slot or watch as a spectator. The host starts the match."
            : "Open the lobby so players can join. Everyone joins as a spectator and takes a free player slot; you can keep changing the settings.");
        _lobbyInfo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        status.AddChild(_lobbyInfo);
        _lobbySummary = UiTheme.Label("", 14, Palette.UiText);
        _lobbySummary.Visible = false;
        status.AddChild(_lobbySummary);
        _maxConnections = Spin(ProtocolConstants.MinConnections, ProtocolConstants.MaxConnections, InitialMaxConnections);
        _maxConnections.TooltipText = "Total connections including you and spectators";
        _maxConnections.Editable = _mode != MatchSetupMode.LobbyGuest;
        _maxConnections.ValueChanged += v =>
        {
            if (_host?.Lobby is not { } lobby) return;
            _host.SetMaxConnections((int)v);
            _maxConnections.SetValueNoSignal(lobby.MaxConnections);
            _steamLobby?.SetMemberLimit(lobby.MaxConnections);
        };
        var maxRow = Row("Max connections", _maxConnections, 120);
        _maxConnections.CustomMinimumSize = new Vector2(100, 0);
        maxRow.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _stripRow.AddChild(maxRow);

        _lobbyCard = Card("Lobby", out var lobbyContent);
        _leftCol.AddChild(_lobbyCard);
        _lobbyHint = Note("Members and chat appear here once the lobby is open.");
        lobbyContent.AddChild(_lobbyHint);
        _lobbyLive = new VBoxContainer { Visible = false };
        _lobbyLive.AddThemeConstantOverride("separation", 6);
        lobbyContent.AddChild(_lobbyLive);
        _memberList = new VBoxContainer();
        _memberList.AddThemeConstantOverride("separation", 2);
        _lobbyLive.AddChild(_memberList);
        _lobbyLive.AddChild(new HSeparator());
        _lobbyLive.AddChild(UiTheme.Label("Chat", 14, Palette.UiTextDim));
        _chatLog = new RichTextLabel
        {
            BbcodeEnabled = true, ScrollFollowing = true, FitContent = false, SelectionEnabled = true,
            CustomMinimumSize = new Vector2(0, 160), SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _chatLog.AddThemeColorOverride("default_color", Palette.UiText);
        _lobbyLive.AddChild(_chatLog);
        var chatRow = new HBoxContainer();
        chatRow.AddThemeConstantOverride("separation", 6);
        var input = new LineEdit
        {
            PlaceholderText = "Type a message, Enter to send", MaxLength = ProtocolConstants.MaxChatChars,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        void Send()
        {
            if (input.Text.Trim().Length == 0) return;
            if (_host is not null) _host.SendLocalChat(ChatChannel.All, 0, input.Text);
            else _guest?.SendChat(ChatChannel.All, 0, input.Text);
            input.Clear();
        }
        input.TextSubmitted += _ => Send();
        chatRow.AddChild(input);
        chatRow.AddChild(MenuButton("Send", Send, "Send to everyone in the lobby"));
        _lobbyLive.AddChild(chatRow);

        if (_save is not null)
        {
            ApplyConfig(_save.State.Match);
            LockSettings();
        }
        else if (Preset is not null)
        {
            ApplyConfig(Preset);
        }
        if (_guest is not null)
        {
            LockSettings();
            ShowLive();
            if (_guest.Lobby is { } view) ApplyLobbyView(view);
        }
        if (AutoStart) OpenLobby();
    }

    private void ShowLive()
    {
        _lobbyLive.Visible = true;
        _lobbyHint.Visible = false;
        _lobbySummary.Visible = true;
        RefreshLobby();
    }

    // ---- Host ----

    private void OpenLobby()
    {
        var name = AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        LobbyState lobby;
        try
        {
            lobby = _save is not null
                ? LobbyState.ForSave(_save.State, name, SteamManager.LocalSteamId, (int)_maxConnections.Value)
                : new LobbyState(BuildConfig(), name, SteamManager.LocalSteamId, (int)_maxConnections.Value);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException)
        {
            ShowStatus(e.Message);
            return;
        }
        var transport = CreateHostTransport(lobby, out var label, out var error);
        if (transport is null)
        {
            ShowStatus(error ?? "The lobby could not be opened.");
            GD.PushError("Lobby: " + (error ?? "could not be opened"));
            if (AutoStart && LaunchOptions.SmokeTest) GetTree().Quit(1);
            return;
        }
        _transport = transport;
        _label = label;
        _host = new HostSession(Content.ContentHash, transport, lobby, new HostSessionOptions { UseReplay = true });
        _publishedJson = _save is null ? JsonSerializer.Serialize(lobby.Config, SaveGameSerializer.JsonOptions) : null;
        _startButton.Text = "Start Match";
        _startButton.TooltipText = "Start the match with everyone in the lobby";
        _lobbyInfo.Text = $"Lobby open ({label}). Players join as spectators and take a free player slot."
            + (IsSaveLobby ? " Saved players get their old slot back automatically when they join." : " You can keep changing the settings.");
        ShowStatus("", false);
        GD.Print($"Lobby: open on {label}");
        ShowLive();
    }

    private ITransport? CreateHostTransport(LobbyState lobby, out string label, out string? error)
    {
        label = "";
        error = null;
        if (_mode == MatchSetupMode.SteamHost) return CreateSteamTransport(lobby, out label, out error);
        if (_port is < 1 or > 65535)
        {
            error = "Invalid TCP port.";
            return null;
        }
        try
        {
            var tcp = TcpTransport.Listen(_port);
            AppSettings.DirectPort = _port;
            AppSettings.Save();
            label = $"Direct TCP :{tcp.LocalPort}";
            GD.Print($"Direct connect: hosting on TCP port {tcp.LocalPort}");
            return tcp;
        }
        catch (SocketException e)
        {
            error = $"Cannot listen on TCP port {_port}: {e.Message}";
            return null;
        }
    }

    // DD-079: the Steam lobby only advertises the match and carries invites; its members connect right away and
    // the transport accepts whoever is in the Steam lobby at that moment.
    private ITransport? CreateSteamTransport(LobbyState lobby, out string label, out string? error)
    {
        label = "Steam lobby";
        error = null;
        if (SteamManager.GetLobby() is not { } steamLobby)
        {
            error = "Steam is not running.";
            return null;
        }
        _steamLobby = steamLobby;
        steamLobby.LobbyError += SteamLobbyError;
        steamLobby.CreateLobby(LobbyName is { Length: > 0 } named ? named
                : $"{SteamManager.PersonaName}, {(lobby.IsSave ? "saved match" : GameText.MapName(Content, lobby.Config.MapId))}",
            lobby.MaxConnections, friendsOnly: FriendsOnly);
        var invite = MenuButton("Invite Friends", steamLobby.OpenInviteOverlay, "Open the Steam invite dialog");
        invite.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _stripRow.AddChild(invite);
        try
        {
            return SteamTransport.CreateHost(id => steamLobby.InLobby && steamLobby.Members.Any(m => m.SteamId == id && !m.IsOwner));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            error = e.Message;
            return null;
        }
    }

    private SteamLobbyService? _steamLobby;

    private void SteamLobbyError(string reason) => ShowStatus(reason);

    private string _steamInfoSignature = "";
    private string? _steamSaveJson;

    /// <summary>DD-085: Steam host keeps the browser details (map, victory, seats, config) of its Steam lobby current;
    /// writes only when they changed or the ping location is still missing.</summary>
    private void PublishSteamInfo(IReadOnlyList<LobbyMemberEntry> members)
    {
        if (_mode != MatchSetupMode.SteamHost || _steamLobby is not { IsOwner: true } steam || _host?.Lobby is not { } lobby) return;
        var config = lobby.Config;
        var seats = new List<string>();
        var playerSlots = 0;
        foreach (var slot in config.Slots.OrderBy(s => s.SlotIndex))
        {
            string name;
            if (lobby.IsPlayerSlot(slot.SlotIndex))
            {
                playerSlots++;
                name = members.FirstOrDefault(m => m.SlotIndex == slot.SlotIndex)?.Name ?? "(free)";
            }
            else if (slot.Kind == SlotKind.Ai) name = $"{slot.Name} (AI)";
            else continue;
            seats.Add($"{slot.SlotIndex + 1}:{name.Replace(';', ',')}");
        }
        var seatText = string.Join(";", seats);
        var seated = members.Count(m => m.SlotIndex >= 0);
        var signature = $"{steam.CurrentLobbyId}|{seated}|{seatText}|{_publishedJson}";
        if (signature == _steamInfoSignature && !steam.PingLocationPending) return;
        _steamInfoSignature = signature;
        var json = _publishedJson ?? (_steamSaveJson ??= JsonSerializer.Serialize(config, SaveGameSerializer.JsonOptions));
        var victory = Content.VictoryConditions.FirstOrDefault(v => v.Id == config.VictoryConditionId)?.Name ?? config.VictoryConditionId;
        steam.SetMatchInfo(GameText.MapName(Content, config.MapId), victory, lobby.IsSave, seated, playerSlots, seatText, json);
    }

    private void PublishLobbyConfig()
    {
        if (_host?.Lobby is not { IsSave: false }) return;
        var config = BuildConfig();
        var json = JsonSerializer.Serialize(config, SaveGameSerializer.JsonOptions);
        if (json == _publishedJson) return;
        _publishedJson = json;
        _host.SetLobbyConfig(config);
        RefreshLobby();
    }

    private void StartFromLobby()
    {
        if (_host?.Lobby is not { } lobby) return;
        if (lobby.StartBlocker() is { } blocker)
        {
            ShowStatus(blocker);
            return;
        }
        if (!_confirmStart)
        {
            var seated = lobby.Members.Count(m => !m.IsSpectator);
            var watching = lobby.Members.Count - seated;
            var empty = lobby.EmptyPlayerSlots;
            var notReady = lobby.NotReadyMembers();
            var parts = new List<string> { $"{seated} player{(seated == 1 ? "" : "s")}" };
            if (notReady.Count > 0) parts.Add($"not ready yet: {string.Join(", ", notReady.Select(m => m.Name))}");
            if (watching > 0) parts.Add($"{watching} spectator{(watching == 1 ? "" : "s")}");
            if (empty > 0) parts.Add(lobby.IsSave ? $"{empty} saved slot{(empty == 1 ? "" : "s")} stay unclaimed" : $"{empty} open slot{(empty == 1 ? "" : "s")} will be closed");
            _confirmStart = true;
            _startButton.Text = notReady.Count > 0 ? "Start Anyway" : "Confirm Start";
            ShowStatus($"Start the match now? {string.Join(", ", parts)}. Nobody can take a free slot once it runs.", false);
            return;
        }
        PublishLobbyConfig();
        try
        {
            var plan = lobby.BuildStart();
            GameSimulation sim;
            if (_save is not null)
            {
                SeatAssignment.Apply(_save.State, plan.SeatsByPlayer, plan.HostPlayerId);
                sim = _save;
            }
            else
            {
                var errors = MatchFactory.Validate(Content, plan.Config);
                if (errors.Count > 0)
                {
                    ResetConfirm();
                    ShowStatus(string.Join(" ", errors));
                    return;
                }
                sim = MatchFactory.Create(Content, plan.Config);
            }
            _host.StartMatch(sim, plan);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            ResetConfirm();
            ShowStatus(e.Message);
            return;
        }
        _entered = true;
        GD.Print($"Lobby: match started with {lobby.Members.Count} member(s)");
        MatchLauncher.StartHost(GetTree(), _host, _transport!, _label, _mode == MatchSetupMode.SteamHost);
    }

    private void ResetConfirm()
    {
        _confirmStart = false;
        if (_host is not null) _startButton.Text = "Start Match";
    }

    // ---- Guest ----

    private void ApplyLobbyView(LobbyView view)
    {
        var json = JsonSerializer.Serialize(view.Config, SaveGameSerializer.JsonOptions);
        if (json != _appliedJson)
        {
            _appliedJson = json;
            ApplyConfig(view.Config);
            LockSettings();
        }
        _maxConnections.SetValueNoSignal(view.MaxConnections);
    }

    private void EnterAsGuest()
    {
        _entered = true;
        GD.Print(_guest!.IsSpectator ? "Lobby: match started, spectating" : $"Lobby: match started as player {_guest.PlayerId}");
        var steam = _address is null;
        MatchLauncher.StartClient(GetTree(), _guest, _transport!, _label, steam, _address, _hostSteamId);
    }

    private void LostConnection()
    {
        var text = ConnectionText.Describe(_guest!);
        CloseLobbySession();
        _lobbyCard.Visible = false;
        _lobbySummary.Visible = false;
        _startButton.Text = "Disconnected";
        _startButton.Disabled = true;
        ShowStatus(text);
        GD.PushWarning("Lobby: " + text);
        if (LaunchOptions.SmokeTest)
        {
            GD.Print("SMOKE TEST FAILED: " + text);
            GetTree().Quit(1);
        }
    }

    // ---- Shared ----

    private void LobbyTick()
    {
        if (_entered || _lobbyStrip is null) return;
        if (_host is not null)
        {
            _host.Poll();
            if (!_host.InLobby) return;
        }
        if (_guest is not null)
        {
            _guest.Poll();
            if (_guest.State == ClientConnectionState.Connected && _guest.Latest is not null)
            {
                EnterAsGuest();
                return;
            }
            if (_guest.State is ClientConnectionState.Rejected or ClientConnectionState.Disconnected)
            {
                LostConnection();
                return;
            }
            if (_guest.Lobby is { } view && !ReferenceEquals(view, _lastView))
            {
                _lastView = view;
                ApplyLobbyView(view);
            }
        }
        if (!LobbyOpen) return;
        DrainLobbyChat();
        if (_host?.Lobby is { IsSave: false } hosted)
        {
            var colors = string.Join(",", hosted.Config.Slots.Select(s => s.Color));
            if (colors != _colorSignature)
            {
                _colorSignature = colors;
                AdoptLobbyColors(hosted.Config);
            }
        }
        var members = Members;
        var seats = string.Join(";", members.Select(m => $"{m.MemberId}:{m.SlotIndex}:{m.IsReady}")) + $"|{_publishedJson?.Length}|{_appliedJson?.Length}";
        var all = seats + string.Concat(members.Select(m => $"{m.Name}{m.RttMs / 10}"));
        if (seats != _seatSignature)
        {
            _seatSignature = seats;
            ResetConfirm();
        }
        PublishSteamInfo(members);
        if (all != _memberSignature)
        {
            _memberSignature = all;
            RefreshLobby();
        }
        if (AutoStart && _host?.Lobby is { } lobby && lobby.Members.Count > 1 && lobby.EmptyPlayerSlots == 0 && lobby.StartBlocker() is null)
        {
            _confirmStart = true;
            StartFromLobby();
        }
    }

    private void DrainLobbyChat()
    {
        var lines = _host is not null ? _host.DrainLocalChat() : _guest?.DrainChat() ?? [];
        if (lines.Count == 0) return;
        var members = Members;
        static string Escape(string s) => s.Replace("[", "[lb]");
        foreach (var line in lines)
        {
            if (line.SenderPlayerId == 0)
            {
                _chatLog.AppendText($"\n[color=#8c96a0]• {Escape(line.Text)}[/color]");
                continue;
            }
            var name = members.FirstOrDefault(m => m.MemberId == line.SenderPlayerId)?.Name ?? $"#{line.SenderPlayerId}";
            var channel = line.Channel == ChatChannel.Team ? "[team] " : line.Channel == ChatChannel.Private ? "[private] " : "";
            _chatLog.AppendText($"\n{channel}[b]{Escape(name)}:[/b] {Escape(line.Text)}");
            if (line.SenderPlayerId != MyMemberId) SoundFx.Play(Sfx.Click);
        }
    }

    private void RefreshLobby()
    {
        for (var i = 0; i < _slots.Count; i++)
        {
            if (KindOf(i) == SlotKind.Human) _slots[i].Name.Text = SeatLabel(i);
            SyncSeatButton(i);
        }
        SyncColorControls();
        SyncGuestButton();
        if (!_lobbyLive.Visible) return;
        if (_host?.Lobby is { } lobby) _maxConnections.SetValueNoSignal(lobby.MaxConnections);
        foreach (var c in _memberList.GetChildren()) c.QueueFree();
        var members = Members;
        foreach (var m in members.OrderBy(m => m.SlotIndex < 0).ThenBy(m => m.SlotIndex).ThenBy(m => m.MemberId))
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var tags = (m.MemberId == HostMemberId ? " (host)" : "") + (m.MemberId == MyMemberId ? " (you)" : "");
            var seat = m.SlotIndex < 0 ? "spectator"
                : m.MemberId == HostMemberId ? $"slot {m.SlotIndex + 1}"
                : $"slot {m.SlotIndex + 1}, {(m.IsReady ? "ready" : "not ready")}";
            var label = UiTheme.Label($"{m.Name}{tags}  -  {seat}{(m.RttMs > 0 ? $"  -  {m.RttMs} ms" : "")}", 14,
                m.SlotIndex >= 0 ? Palette.UiText : Palette.UiTextDim);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            if (_host is not null && m.MemberId != HostMemberId)
            {
                var id = m.MemberId;
                if (m.SlotIndex >= 0) row.AddChild(MenuButton("Move to spectators", () => _host.MoveToSpectators(id), "Free this player's slot", 26));
                row.AddChild(MenuButton("Kick", () => _host.KickMember(id), "Remove this member from the lobby", 26));
            }
            _memberList.AddChild(row);
        }
        var free = _slots.Count(s => s.Seat.Visible && s.Seat.Text == "Take");
        var spectators = members.Count(m => m.SlotIndex < 0);
        var seated = members.Count(m => m.SlotIndex >= 0);
        _lobbySummary.Text = $"{members.Count} / {(_host?.Lobby?.MaxConnections ?? _guest?.Lobby?.MaxConnections ?? 0)} connections"
            + $"  ·  {members.Count(m => m.SlotIndex >= 0 && m.IsReady)} / {seated} ready"
            + $"  ·  {free} free player slot{(free == 1 ? "" : "s")}"
            + (spectators > 0 ? $"  ·  {spectators} spectator{(spectators == 1 ? "" : "s")}" : "");
    }

    private string SeatLabel(int index)
    {
        if (Members.FirstOrDefault(m => m.SlotIndex == index) is { } occupant)
            return occupant.MemberId != HostMemberId && occupant.IsReady ? $"{occupant.Name} (ready)" : occupant.Name;
        if (IsSaveLobby && _configNames.TryGetValue(index, out var saved)) return $"(free, was {saved})";
        return LobbyOpen ? "(free)" : "(player)";
    }

    private void SyncSeatButton(int index)
    {
        var button = _slots[index].Seat;
        var playerSlot = _host?.Lobby is { } lobby ? lobby.IsPlayerSlot(index) : KindOf(index) == SlotKind.Human;
        if (!LobbyOpen || !playerSlot)
        {
            button.Visible = false;
            return;
        }
        var occupant = Members.FirstOrDefault(m => m.SlotIndex == index);
        var mine = occupant is not null && occupant.MemberId == MyMemberId;
        button.Visible = occupant is null || mine;
        button.Text = mine ? "Leave" : "Take";
        button.TooltipText = mine ? "Watch as a spectator instead" : "Play in this slot";
    }

    // DD-085: seated guests report ready; clicking again takes it back. Spectators just wait for the host.
    private void SyncGuestButton()
    {
        if (_mode != MatchSetupMode.LobbyGuest || _guest is null || !LobbyOpen) return;
        var ready = Me?.IsReady == true;
        _startButton.Disabled = !GuestSeated;
        _startButton.Text = !GuestSeated ? "Waiting for the host..." : ready ? "Not Ready" : "I'm Ready";
        _startButton.TooltipText = !GuestSeated ? "Take a player slot to report ready; the host starts the match"
            : ready ? "Take back your ready state" : "Tell the host you are ready to start";
    }

    private void ToggleReady()
    {
        if (!GuestSeated) return;
        _guest!.SetReady(Me?.IsReady != true);
    }

    private bool IsMySlot(int index) => LobbyOpen && Members.FirstOrDefault(m => m.SlotIndex == index)?.MemberId == MyMemberId;

    /// <summary>DD-085: the host edits every colour (new matches), a guest only the one of its own slot; colours
    /// used by another slot that is not closed are locked.</summary>
    private void SyncColorControls()
    {
        for (var i = 0; i < _slots.Count; i++)
        {
            var active = KindOf(i) is SlotKind.Human or SlotKind.Ai;
            var editable = _save is null && (_guest is null ? !_settingsLocked : !IsSaveLobby && IsMySlot(i));
            var dropdown = _slots[i].Color;
            dropdown.Disabled = !active || !editable;
            for (var c = 0; c < Colors.Length; c++)
            {
                var taken = false;
                for (var j = 0; j < _slots.Count && !taken; j++)
                    taken = j != i && KindOf(j) != SlotKind.Closed && _slots[j].Color.Selected == c;
                dropdown.SetItemDisabled(c, taken);
            }
        }
    }

    private void ColorPicked(int index, long color)
    {
        if (_syncing) return;
        if (_guest is not null)
        {
            if (IsMySlot(index) && _guest.SetColor((int)color)) _appliedJson = null; // the next lobby state resyncs, also after a refusal
            return;
        }
        Validate();
    }

    /// <summary>Host: takes over colours guests picked in the lobby so the next published config keeps them.</summary>
    private void AdoptLobbyColors(MatchConfig config)
    {
        var changed = false;
        _syncing = true;
        try
        {
            foreach (var slot in config.Slots)
            {
                if (slot.SlotIndex < 0 || slot.SlotIndex >= _slots.Count) continue;
                var color = Array.IndexOf(Colors, slot.Color);
                if (color < 0 || _slots[slot.SlotIndex].Color.Selected == color) continue;
                _slots[slot.SlotIndex].Color.Select(color);
                changed = true;
            }
        }
        finally
        {
            _syncing = false;
        }
        SyncColorControls();
        if (changed) Validate();
    }

    private void SeatPressed(int index)
    {
        var mine = Members.FirstOrDefault(m => m.SlotIndex == index)?.MemberId == MyMemberId;
        if (_host is not null)
        {
            var error = mine ? (_host.LeaveSlot() ? null : "You are not in a slot.") : _host.TakeSlot(index);
            if (error is not null) ShowStatus(error);
        }
        else if (_guest is not null)
        {
            if (mine) _guest.LeaveSlot();
            else _guest.TakeSlot(index);
        }
        RefreshLobby();
    }

    /// <summary>Read-only settings (guests, saves): every control except the seat buttons.</summary>
    private void LockSettings()
    {
        _settingsLocked = true;
        LockControls(Body);
        SyncColorControls();
    }

    private void LockControls(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child == _lobbyStrip || child == _lobbyCard) continue;
            if (child is Button seat && _slots.Any(s => s.Seat == seat)) continue;
            if (child is OptionButton color && _slots.Any(s => s.Color == color)) continue;
            switch (child)
            {
                case BaseButton b: b.Disabled = true; break;
                case SpinBox s: s.Editable = false; break;
                case LineEdit l: l.Editable = false; break;
            }
            LockControls(child);
        }
    }

    /// <summary>Shows <paramref name="c"/> in the controls (guests mirror the host, saves show their settings).</summary>
    private void ApplyConfig(MatchConfig c)
    {
        _configNames.Clear();
        foreach (var s in c.Slots) _configNames[s.SlotIndex] = s.Name;
        _syncing = true;
        try
        {
            var embedded = _maps.FindIndex(m => m.Id == c.MapId);
            if (embedded >= 0)
            {
                _map.Select(embedded);
            }
            else if (ProceduralMaps.TryParseIslesMapId(c.MapId, out IslesMapSpec spec))
            {
                _map.Select(_maps.Count + Math.Max(0, Array.FindIndex(Generated, g => g.Mode == spec.Mode)));
                _islandsAuto.SetPressedNoSignal(spec.Islands == ProceduralMaps.IslesAutoIslands);
                _islands.Editable = false;
                if (spec.Islands != ProceduralMaps.IslesAutoIslands) _islands.SetValueNoSignal(spec.Islands);
                _minClass.Select(Math.Max(0, Array.IndexOf(MinClasses, spec.Min)));
                _maxClass.Select(Math.Max(0, Array.IndexOf(MaxClasses, spec.Max)));
                _shared.SetPressedNoSignal(spec.Shared);
                _shared.Visible = spec.Max == IslandSizeClass.Huge;
                _climate.Select(Math.Max(0, Array.FindIndex(Climates, x => x.Mode == spec.Climate)));
            }
            _seed.SetValueNoSignal(Math.Clamp((double)c.Seed, ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed));
        }
        finally
        {
            _syncing = false;
        }
        RebuildSlots();
        _syncing = true;
        try
        {
            for (var i = 0; i < _slots.Count; i++)
            {
                var row = _slots[i];
                var slot = c.Slots.FirstOrDefault(s => s.SlotIndex == i);
                var kind = slot?.Kind ?? SlotKind.Closed;
                var kindName = kind switch { SlotKind.Human => "Player", SlotKind.Ai => "AI", SlotKind.Open => "Open", _ => "Closed" };
                var k = Array.IndexOf(KindNames, kindName);
                if (k >= 0) row.Kind.Select(k);
                if (slot is null) continue;
                row.Name.Text = slot.Name;
                row.AiName = kind == SlotKind.Ai ? slot.Name : null;
                var color = Array.IndexOf(Colors, slot.Color);
                if (color >= 0) row.Color.Select(color);
                row.Team.SetValueNoSignal(slot.Team);
                var diff = _difficulties.FindIndex(d => d.Id == slot.AiDifficultyId);
                if (diff >= 0) row.Difficulty.Select(diff);
            }
            var start = Content.StartingConditions.ToList().FindIndex(s => s.Id == c.StartingConditionsId);
            if (start >= 0) _start.Select(start);
            _treasuryOverride.SetPressedNoSignal(c.StartingTreasuryOverride is not null);
            _treasury.SetValueNoSignal(c.StartingTreasuryOverride ?? Content.StartingConditions[Math.Max(0, start)].Treasury);
            var speed = Content.Balance.GameSpeeds.Where(s => s > 0).ToList().IndexOf(c.InitialSpeed);
            if (speed >= 0) _speed.Select(speed);
            _disasters.SetPressedNoSignal(c.DisastersEnabled);
            _peaceful.SetPressedNoSignal(c.PeacefulMode);
            _pirates.Select(Math.Clamp((int)c.PirateMode, 0, 2));
            _pirateReturns.Select(c.PirateReturns == PirateReturns.Always ? 0 : 1);
            _pirateReturnLimit.SetValueNoSignal(c.PirateReturnLimit);
            _natives.Select(Math.Clamp((int)c.NativeMode, 0, (int)NativeMode.Many));
            _onDisconnect?.Select(c.DisconnectPolicy == DisconnectPolicy.KeepRunning ? 1 : 0);
            var victory = Content.VictoryConditions.ToList().FindIndex(v => v.Id == c.VictoryConditionId);
            if (victory >= 0) _victory.Select(victory);
        }
        finally
        {
            _syncing = false;
        }
        for (var i = 0; i < _slots.Count; i++) SyncSlot(_slots[i], i);
        SyncPirates();
        SyncVictory();
        if (c.VictoryTargetOverride is { } target) _target.SetValueNoSignal(target);
        if (_settingsLocked) LockControls(Body);
        Validate();
        SyncColorControls();
    }

    public override void OnClosed()
    {
        if (_steamLobby is not null) _steamLobby.LobbyError -= SteamLobbyError;
        if (_entered) return;
        CloseLobbySession();
        _steamLobby?.LeaveLobby();
    }

    private void CloseLobbySession()
    {
        try
        {
            _host?.Shutdown("the host closed the lobby");
            _guest?.Disconnect("left the lobby");
            _guest?.Dispose();
            _transport?.Dispose();
        }
        catch (Exception e)
        {
            GD.PushWarning("Closing the lobby failed: " + e.Message);
        }
        _host = null;
        _guest = null;
        _transport = null;
    }
}

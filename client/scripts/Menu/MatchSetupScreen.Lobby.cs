using System.Net.Sockets;
using System.Text.Json;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>DD-079 / DD-085 pre-match lobby on the match setup screen. The lobby opens as soon as the host created it
/// (TCP or Steam). The host keeps editing every setting of a new match and starts it through the start confirmation
/// (frame 09). Guests see the settings as read-only text, pick their own colour, report ready and can watch as a
/// spectator. Everyone joins as a spectator, is seated in a free open slot and can take another free slot or leave
/// it. Saves lock the settings; their slots are the saved players. Chat follows the newest line only while the
/// player is at the bottom, otherwise a "3 new messages" button appears (rule 9).</summary>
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
    private string? _publishedJson;
    private string? _appliedJson;
    private LobbyView? _lastView;
    private string _memberSignature = "";
    private string? _lobbyError;
    private int _listenPort;
    private readonly Dictionary<int, string> _configNames = [];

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

    /// <summary>Create lobby dialog: lobby name (Steam), empty = "&lt;name&gt;'s match".</summary>
    public string? LobbyName { get; set; }

    /// <summary>Create lobby dialog: Steam lobby only visible to friends.</summary>
    public bool FriendsOnly { get; set; }

    /// <summary>Create lobby dialog: max. connections the lobby opens with (2 to 16).</summary>
    public int InitialMaxConnections { get; set; } = 8;

    /// <summary>Dev start (<c>--direct-host</c>): these settings instead of the defaults.</summary>
    public MatchConfig? Preset { get; init; }

    /// <summary>Dev start: starts once every player slot is taken, without the confirmation.</summary>
    public bool AutoStart { get; init; }

    /// <summary>Dev screenshots: fills the lobby with <see cref="MenuDemo"/> members and chat, no network.</summary>
    public bool DemoLobby { get; init; }

    private List<LobbyMemberEntry>? _demoMembers;
    private int _demoHost, _demoMe;
    private bool DemoActive => _demoMembers is not null;

    private bool LobbyOpen => DemoActive || _host?.InLobby == true || _guest?.State == ClientConnectionState.InLobby;
    private LobbyMemberEntry? Me => Members.FirstOrDefault(m => m.MemberId == MyMemberId);
    private bool GuestSeated => IsGuest && LobbyOpen && Me is { SlotIndex: >= 0 };
    private bool IsSaveLobby => _save is not null || _guest?.Lobby?.IsSave == true;
    private int MyMemberId => DemoActive ? _demoMe : _host?.Lobby?.HostMemberId ?? _guest?.MemberId ?? 0;
    private int HostMemberId => DemoActive ? _demoHost : _host?.Lobby?.HostMemberId ?? _guest?.Lobby?.HostMemberId ?? 0;
    private int MaxConnections => _host?.Lobby?.MaxConnections ?? _guest?.Lobby?.MaxConnections ?? _maxConnections?.Value ?? InitialMaxConnections;

    private IReadOnlyList<LobbyMemberEntry> Members =>
        _demoMembers is { } demo ? demo
        : _host?.Lobby is { } lobby ? lobby.Members.Select(m => new LobbyMemberEntry(m.MemberId, m.Name, m.SlotIndex, m.RttMs, !m.IsSpectator && lobby.CountsAsReady(m))).ToList()
        : _guest?.State == ClientConnectionState.InLobby ? _guest.Lobby?.Members ?? []
        : [];

    private LobbyMemberEntry? Occupant(int slotIndex) => IsLobbyMode && LobbyOpen ? Members.FirstOrDefault(m => m.SlotIndex == slotIndex) : null;

    private bool IsMySlot(int index) => LobbyOpen && Occupant(index)?.MemberId == MyMemberId;

    private string LobbyTitle()
    {
        if (LobbyName is { Length: > 0 } name) return name;
        if (IsGuest && _guest?.Lobby?.LobbyName is { Length: > 0 } shared) return shared;
        var host = IsGuest
            ? Members.FirstOrDefault(m => m.MemberId == HostMemberId)?.Name ?? "Host"
            : AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        return IsSaveLobby ? $"{host}'s saved match" : $"{host}'s match";
    }

    // ---- Setup ---------------------------------------------------------------------------------------------

    private Pill? _accessPill;
    private KitLabel? _connections;

    private void BuildLobby()
    {
        if (!IsLobbyMode) return;
        BuildLobbyHeader();
        if (DemoLobby)
        {
            var (members, host, me) = MenuDemo.LobbyMembers(IsGuest);
            _demoMembers = members;
            _demoHost = host;
            _demoMe = me;
            LobbyName ??= "Friday archipelago";
            SetTitle(LobbyTitle());
            ApplyConfig(MenuDemo.LobbyConfig());
            if (IsGuest) LockSettings();
            foreach (var (name, slot, text) in MenuDemo.LobbyChat(IsGuest))
                AddChat(new ChatEntry(name, name is null ? UiTokens.Text3 : ChatColor(slot), text, false));
            RefreshLobby();
            return;
        }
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
            if (_guest.Lobby is { } view) ApplyLobbyView(view);
            SetTitle(LobbyTitle());
        }
        if (IsHost && !MenuDemo.Active) OpenLobby();
        RefreshLobby();
    }

    /// <summary>Header right side: how the lobby is reached, connections, Invite friends (Steam) or Copy address.</summary>
    private void BuildLobbyHeader()
    {
        _accessPill = Ui.Status("", Tone.Neutral, 24);
        HeaderRight.AddChild(_accessPill);
        _connections = Ui.Text("", TextStyle.Secondary, UiTokens.Text2);
        _connections.Tip = MaxConnectionsTip;
        _connections.MouseFilter = MouseFilterEnum.Pass;
        _connections.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        HeaderRight.AddChild(_connections);
        KitButton? action = null;
        var steam = _mode == MatchSetupMode.SteamHost || IsGuest && _address is null && !DemoLobby || DemoLobby;
        if (steam)
            action = Ui.Btn("Invite friends", ButtonKind.Secondary, InviteFriends, tip: new TooltipSpec("Invite friends", "Opens the Steam overlay with your friends list."));
        else if (_mode == MatchSetupMode.DirectHost)
            action = Ui.Btn("Copy address", ButtonKind.Secondary, CopyAddress,
                tip: new TooltipSpec("Copy address", "Copies this computer's address and port so friends can use Direct connect.", "TCP, unencrypted. LAN or port forwarding needed."));
        if (action is not null)
        {
            action.CustomMinimumSize = new Vector2(200, UiTokens.InputHeight);
            action.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            HeaderRight.AddChild(action);
        }
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        if (_accessPill is null || _connections is null) return;
        var open = LobbyOpen;
        _accessPill.Text = !open ? "Not open"
            : DemoActive ? "Steam, public"
            : _mode switch
            {
                MatchSetupMode.SteamHost => FriendsOnly ? "Steam, friends" : "Steam, public",
                MatchSetupMode.DirectHost => $"Direct, port {_listenPort}",
                _ => _address is null ? "Steam" : "Direct connect",
            } + (IsSaveLobby ? ", saved match" : "");
        _accessPill.Tone = open ? Tone.Neutral : Tone.Warning;
        _connections.Text = $"{Members.Count} / {MaxConnections} connections";
        _connections.Visible = open;
    }

    private void InviteFriends()
    {
        if (DemoActive) return;
        var lobby = _steamLobby ?? SteamManager.GetLobby();
        if (lobby is { InLobby: true }) lobby.OpenInviteOverlay();
        else ShowStatus("Steam is not running. Invites need the Steam overlay.");
    }

    private void CopyAddress()
    {
        var ip = DirectConnect.LocalAddresses().Select(a => a.Address).FirstOrDefault() ?? "127.0.0.1";
        var text = $"{ip}:{_listenPort}";
        DisplayServer.ClipboardSet(text);
        ShowStatus($"Copied {text}. Friends enter it under Direct connect.", false);
    }

    // ---- Host ------------------------------------------------------------------------------------------------

    private void OpenLobby()
    {
        var name = AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        var max = _maxConnections?.Value ?? InitialMaxConnections;
        LobbyState lobby;
        try
        {
            lobby = _save is not null
                ? LobbyState.ForSave(_save.State, name, SteamManager.LocalSteamId, max)
                : new LobbyState(BuildConfig(), name, SteamManager.LocalSteamId, max);
            lobby.Name = LobbyTitle();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException)
        {
            _lobbyError = e.Message;
            RefreshPrimary();
            return;
        }
        var transport = CreateHostTransport(lobby, out var label, out var error);
        if (transport is null)
        {
            _lobbyError = error ?? "The lobby could not be opened.";
            GD.PushError("Lobby: " + _lobbyError);
            if (AutoStart && LaunchOptions.SmokeTest) GetTree().Quit(1);
            RefreshLobby();
            return;
        }
        _lobbyError = null;
        _transport = transport;
        _label = label;
        _host = new HostSession(Content.ContentHash, transport, lobby, new HostSessionOptions { UseReplay = true });
        _publishedJson = _save is null ? JsonSerializer.Serialize(lobby.Config, SaveGameSerializer.JsonOptions) : null;
        _announced = _save is null ? DescribeRules() : null;
        SetFooterNote("");
        GD.Print($"Lobby: open on {label}");
        RefreshLobby();
        Validate();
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
            _listenPort = tcp.LocalPort;
            label = $"Direct TCP :{tcp.LocalPort}";
            GD.Print($"Direct connect: hosting on TCP port {tcp.LocalPort}");
            return tcp;
        }
        catch (SocketException e)
        {
            error = $"Port {_port} is in use or blocked. Close the other program or pick another port. ({e.Message})";
            return null;
        }
    }

    // DD-079: the Steam lobby only advertises the match and carries invites. Its members connect right away and
    // the transport accepts whoever is in the Steam lobby at that moment.
    private ITransport? CreateSteamTransport(LobbyState lobby, out string label, out string? error)
    {
        label = "Steam lobby";
        error = null;
        if (SteamManager.GetLobby() is not { } steamLobby)
        {
            error = "Steam is not running. Start Steam or use Direct connect.";
            return null;
        }
        _steamLobby = steamLobby;
        steamLobby.LobbyError += SteamLobbyError;
        steamLobby.CreateLobby(LobbyName is { Length: > 0 } named ? named : LobbyTitle(), lobby.MaxConnections, friendsOnly: FriendsOnly);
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

    /// <summary>DD-085: the Steam host keeps the browser details (map, victory, seats, config) of its Steam lobby
    /// current. Writes only when they changed or the ping location is still missing.</summary>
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
            // Lobby data format (not shown as is): "slot:name" entries separated by ';'.
            seats.Add($"{slot.SlotIndex + 1}:{name.Replace(';', ',')}");
        }
        var seatText = string.Join(";", seats);
        var seated = members.Count(m => m.SlotIndex >= 0);
        var signature = $"{steam.CurrentLobbyId}|{seated}|{seatText}|{_publishedJson}";
        if (signature == _steamInfoSignature && !steam.PingLocationPending) return;
        _steamInfoSignature = signature;
        var json = _publishedJson ?? (_steamSaveJson ??= JsonSerializer.Serialize(config, SaveGameSerializer.JsonOptions));
        var victory = MenuText.Victory(Content, config.VictoryConditionId, config.VictoryTargetOverride);
        steam.SetMatchInfo(MenuText.MapLong(Content, config.MapId), victory, lobby.IsSave, seated, playerSlots, seatText, json);
    }

    private void PublishLobbyConfig()
    {
        if (_host?.Lobby is not { IsSave: false }) return;
        var config = BuildConfig();
        var json = JsonSerializer.Serialize(config, SaveGameSerializer.JsonOptions);
        if (json == _publishedJson) return;
        _publishedJson = json;
        _host.SetLobbyConfig(config);
        QueueAnnouncement();
        RefreshLobby();
    }

    // ---- Rule change announcements ("announced in chat") ------------------------------------------------

    private List<(string Label, string Value)>? _announced, _pendingAnnounce;
    private double _announceIn = -1;

    /// <summary>Label and read-only value of every visible rule and map row (what guests see).</summary>
    private List<(string, string)> DescribeRules() => _settingRows
        .Where(r => (r.Shown?.Invoke() ?? true) && r.Label != "Max. connections")
        .Select(r => (r.Label, r.ReadOnly()))
        .ToList();

    /// <summary>Collects changes and posts them after 1.5 s of quiet, so a stepper click series is one line.</summary>
    private void QueueAnnouncement()
    {
        if (_announced is null) { _announced = DescribeRules(); return; }
        _pendingAnnounce = DescribeRules();
        _announceIn = 1.5;
    }

    private void TickAnnouncement(double delta)
    {
        if (_announceIn < 0) return;
        _announceIn -= delta;
        if (_announceIn > 0 || _pendingAnnounce is null || _announced is null) return;
        _announceIn = -1;
        var before = _announced.ToDictionary(x => x.Label, x => x.Value);
        var changes = _pendingAnnounce.Where(x => !before.TryGetValue(x.Label, out var v) || v != x.Value)
            .Select(x => $"{x.Label} to {x.Value}").ToList();
        _announced = _pendingAnnounce;
        _pendingAnnounce = null;
        if (changes.Count == 0 || _host is null) return;
        var shown = changes.Take(3).ToList();
        if (changes.Count > 3) shown.Add($"{changes.Count - 3} more settings");
        _host.PostSystemChat($"The host changed {JoinAnd(shown)}.");
    }

    // ---- Start ---------------------------------------------------------------------------------------------

    private ModalDialog? _startDialog;
    private string _startDialogSignature = "";

    private string? HostStartBlocker()
    {
        if (DemoActive) return Me is { SlotIndex: < 0 } ? "Take a player slot before starting the match." : null;
        return _host?.Lobby?.StartBlocker();
    }

    /// <summary>Who plays, who is not ready, which open slots close and who keeps watching.</summary>
    private (List<string> Players, List<string> NotReady, List<int> OpenSlots, List<string> Spectators) StartSummary()
    {
        var members = Members;
        var players = new List<string>();
        var open = new List<int>();
        foreach (var s in _slots)
        {
            if (s.Kind == SlotKind.Ai) players.Add($"{SlotDisplayName(s)} (AI)");
            else if (s.Kind == SlotKind.Human)
            {
                if (Occupant(s.Index) is { } o) players.Add(o.Name);
                else open.Add(s.Index);
            }
        }
        var notReady = members.Where(m => m.SlotIndex >= 0 && m.MemberId != HostMemberId && !m.IsReady).Select(m => m.Name).ToList();
        var spectators = members.Where(m => m.SlotIndex < 0).Select(m => m.Name).ToList();
        return (players, notReady, open, spectators);
    }

    private static string SlotList(IReadOnlyList<int> slots) => JoinAnd(slots.Select(i => (i + 1).ToString(En)).ToList());

    /// <summary>Footer line next to Start match: "Teun is not ready. Open slot 5 will be closed."</summary>
    private string HostSummaryLine()
    {
        var (_, notReady, open, _) = StartSummary();
        var parts = new List<string>();
        if (notReady.Count > 0) parts.Add($"{JoinAnd(notReady)} {(notReady.Count == 1 ? "is" : "are")} not ready.");
        if (open.Count > 0)
            parts.Add(IsSaveLobby
                ? $"Saved slot{(open.Count == 1 ? "" : "s")} {SlotList(open)} stay{(open.Count == 1 ? "s" : "")} unclaimed."
                : $"Open slot{(open.Count == 1 ? "" : "s")} {SlotList(open)} will be closed.");
        if (parts.Count == 0) parts.Add(Members.Count > 1 ? "Everyone is ready." : "Everyone is seated.");
        return string.Join(" ", parts);
    }

    /// <summary>Frame 09: sums up the start, updates live while open. Enter confirms, Esc cancels.</summary>
    private void OpenStartDialog()
    {
        if (_startDialog is not null) return;
        var dialog = new ModalDialog("Start the match?", 600);
        dialog.SetCancel("Cancel");
        dialog.SetPrimary("Start match", () => StartFromLobby(true));
        dialog.Closed += () => _startDialog = null;
        _startDialog = dialog;
        FillStartDialog();
        dialog.Open();
    }

    private string StartDialogSignature()
    {
        var (p, n, o, s) = StartSummary();
        return string.Join("|", p) + "#" + string.Join("|", n) + "#" + string.Join("|", o) + "#" + string.Join("|", s) + "#" + HostStartBlocker();
    }

    private void FillStartDialog()
    {
        if (_startDialog is not { } dialog) return;
        _startDialogSignature = StartDialogSignature();
        foreach (var c in dialog.Body.GetChildren()) { dialog.Body.RemoveChild(c); c.QueueFree(); }
        var (players, notReady, open, spectators) = StartSummary();
        dialog.Body.AddChild(Ui.Paragraph("Nobody can take a free slot once the match runs.", TextStyle.BodyMenu, UiTokens.Text2));
        dialog.Body.AddChild(Ui.Gap(0, 8));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        void Row(string label, Control value)
        {
            var l = Ui.Text(label, TextStyle.Secondary, UiTokens.Text3);
            l.CustomMinimumSize = new Vector2(120, 36);
            l.VerticalAlignment = VerticalAlignment.Center;
            grid.AddChild(l);
            value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(value);
        }
        Control Value(string text, Color? color = null)
        {
            var v = Ui.Paragraph(text, TextStyle.Body, color ?? UiTokens.Text);
            v.VerticalAlignment = VerticalAlignment.Center;
            v.CustomMinimumSize = new Vector2(360, 36);
            return v;
        }
        Row("Players", Value(players.Count > 0 ? string.Join(", ", players) : "Nobody"));
        if (notReady.Count > 0)
        {
            var warn = Ui.HBox(8, Ui.Icon("warning", 16, UiTokens.Warning),
                Value($"{JoinAnd(notReady)} {(notReady.Count == 1 ? "has" : "have")} not confirmed yet.", UiTokens.Warning));
            Row("Not ready", warn);
        }
        if (open.Count > 0)
            Row(open.Count == 1 ? "Open slot" : "Open slots", Value(IsSaveLobby
                ? $"Slot{(open.Count == 1 ? "" : "s")} {SlotList(open)} stay{(open.Count == 1 ? "s" : "")} unclaimed."
                : $"Slot{(open.Count == 1 ? "" : "s")} {SlotList(open)} will be closed."));
        if (spectators.Count > 0)
            Row("Spectators", Value($"{JoinAnd(spectators)} keep{(spectators.Count == 1 ? "s" : "")} watching."));
        dialog.Body.AddChild(grid);
        if (notReady.Count > 0)
        {
            dialog.Body.AddChild(Ui.Gap(0, 4));
            dialog.Body.AddChild(Ui.Divider());
            dialog.Body.AddChild(Ui.Paragraph("Players who are not ready start with everyone else. Check in chat that they are at their desk.",
                TextStyle.Small, UiTokens.Text3));
        }
        var blocker = HostStartBlocker();
        if (blocker is not null) dialog.SetPrimary("Start match", () => StartFromLobby(true), blocker);
    }

    private void StartFromLobby(bool confirmed)
    {
        _startDialog?.Close();
        if (DemoActive || !confirmed) return;
        if (_host?.Lobby is not { } lobby) return;
        if (lobby.StartBlocker() is { } blocker)
        {
            ShowStatus(blocker);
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
                    ShowStatus(Plain(string.Join(" ", errors)));
                    return;
                }
                sim = MatchFactory.Create(Content, plan.Config);
            }
            _host.StartMatch(sim, plan);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            ShowStatus(Plain(e.Message));
            return;
        }
        _entered = true;
        GD.Print($"Lobby: match started with {lobby.Members.Count} member(s)");
        MatchLauncher.StartHost(GetTree(), _host, _transport!, _label, _mode == MatchSetupMode.SteamHost);
    }

    // ---- Guest ---------------------------------------------------------------------------------------------

    private void ApplyLobbyView(LobbyView view)
    {
        var json = JsonSerializer.Serialize(view.Config, SaveGameSerializer.JsonOptions);
        if (json != _appliedJson)
        {
            _appliedJson = json;
            ApplyConfig(view.Config);
            LockSettings();
        }
        if (_maxConnections is not null) _maxConnections.Value = view.MaxConnections;
        SetTitle(LobbyTitle());
        RefreshReadOnly();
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
        UpdatePrimary("I'm ready", PrimaryPressed, "You left the lobby.");
        ShowStatus(text);
        AddChat(new ChatEntry(null, UiTokens.Text3, "Connection to the host lost. " + text, false));
        RefreshHeader();
        GD.PushWarning("Lobby: " + text);
        if (LaunchOptions.SmokeTest)
        {
            GD.Print("SMOKE TEST FAILED: " + text);
            GetTree().Quit(1);
        }
    }

    // DD-085: seated guests report ready, pressing again takes it back. Spectators just wait for the host.
    private void RefreshGuestPrimary()
    {
        if (!LobbyOpen)
        {
            UpdatePrimary("I'm ready", PrimaryPressed, "You are not in the lobby any more.");
            return;
        }
        var members = Members;
        var guests = members.Where(m => m.SlotIndex >= 0 && m.MemberId != HostMemberId).ToList();
        if (!GuestSeated)
        {
            const string reason = "You are watching. Take an open slot to play.";
            UpdatePrimary("I'm ready", PrimaryPressed, reason);
            SetFooterNote(reason, UiTokens.Text2);
            return;
        }
        var ready = Me?.IsReady == true;
        UpdatePrimary(ready ? "Not ready" : "I'm ready", PrimaryPressed);
        SetFooterNote($"{guests.Count(m => m.IsReady)} of {guests.Count} guest{(guests.Count == 1 ? "" : "s")} ready. The host starts the match.", UiTokens.Text2);
    }

    private void ToggleReady()
    {
        if (!GuestSeated) return;
        if (DemoActive)
        {
            var i = _demoMembers!.FindIndex(m => m.MemberId == _demoMe);
            _demoMembers[i] = _demoMembers[i] with { IsReady = !_demoMembers[i].IsReady };
            RefreshLobby();
            return;
        }
        _guest!.SetReady(Me?.IsReady != true);
    }

    // ---- Shared --------------------------------------------------------------------------------------------

    private void LobbyTick(double delta)
    {
        if (_entered || !IsLobbyMode) return;
        TickChat();
        TickAnnouncement(delta);
        if (DemoActive) return;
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
        if (_host?.Lobby is { IsSave: false } hosted) AdoptLobbyColors(hosted.Config);
        var members = Members;
        var all = string.Join(";", members.Select(m => $"{m.MemberId}:{m.SlotIndex}:{m.IsReady}:{m.Name}:{m.RttMs / 10}"))
                  + $"|{_publishedJson?.Length}|{_appliedJson?.Length}|{MaxConnections}";
        PublishSteamInfo(members);
        if (all != _memberSignature)
        {
            _memberSignature = all;
            RefreshLobby();
        }
        if (_startDialog is not null && StartDialogSignature() != _startDialogSignature) FillStartDialog();
        if (AutoStart && _host?.Lobby is { } lobby && lobby.Members.Count > 1 && lobby.EmptyPlayerSlots == 0 && lobby.StartBlocker() is null)
            StartFromLobby(true);
    }

    private void RefreshLobby()
    {
        if (!_built) return;
        RefreshPlayers();
        RefreshHeader();
        RefreshPrimary();
        RefreshMarks();
    }

    /// <summary>Host: takes over colours guests picked in the lobby so the next published config keeps them.</summary>
    private void AdoptLobbyColors(MatchConfig config)
    {
        var changed = false;
        foreach (var slot in config.Slots)
        {
            if (slot.SlotIndex < 0 || slot.SlotIndex >= _slots.Count) continue;
            var color = Array.IndexOf(Colors, slot.Color);
            if (color < 0 || _slots[slot.SlotIndex].Color == color) continue;
            _slots[slot.SlotIndex].Color = color;
            changed = true;
        }
        if (!changed) return;
        RebuildPlayers();
        Validate();
    }

    private void SeatPressed(int index)
    {
        if (DemoActive) return;
        var mine = Occupant(index)?.MemberId == MyMemberId;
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

    /// <summary>Read-only settings (guests, saves): text instead of controls.</summary>
    private void LockSettings()
    {
        _settingsLocked = true;
        _islandsAuto.Disabled = true;
        _shared.Disabled = true;
        RefreshEditability();
        RebuildPlayers();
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
                _map.Selected = embedded;
            }
            else if (ProceduralMaps.TryParseIslesMapId(c.MapId, out IslesMapSpec spec))
            {
                _map.Selected = _maps.Count + Math.Max(0, Array.FindIndex(Generated, g => g.Mode == spec.Mode));
                _islandsAuto.SetPressedNoSignal(spec.Islands == ProceduralMaps.IslesAutoIslands);
                if (spec.Islands != ProceduralMaps.IslesAutoIslands) _islands.Value = spec.Islands;
                _minClass.Selected = Math.Max(0, Array.IndexOf(MinClasses, spec.Min));
                _maxClass.Selected = Math.Max(0, Array.IndexOf(MaxClasses, spec.Max));
                _shared.SetPressedNoSignal(spec.Shared);
                _climate.Selected = Math.Max(0, Array.FindIndex(Climates, x => x.Mode == spec.Climate));
            }
            _seed.Value = (int)Math.Clamp((long)c.Seed, ProceduralMaps.IslesMinSeed, ProceduralMaps.IslesMaxSeed);

            ResizeSlots(Math.Max(SlotCountForMap(), c.Slots.Count == 0 ? 0 : c.Slots.Max(s => s.SlotIndex) + 1));
            foreach (var row in _slots)
            {
                var slot = c.Slots.FirstOrDefault(s => s.SlotIndex == row.Index);
                if (slot is null)
                {
                    row.Kind = SlotKind.Closed;
                    continue;
                }
                // Lobbies have no "open, AI-less" kind: Open in a lobby config is an open player slot.
                row.Kind = slot.Kind == SlotKind.Open ? (IsLobbyMode ? SlotKind.Human : SlotKind.Closed) : slot.Kind;
                if (slot.Kind == SlotKind.Ai || !IsLobbyMode && slot.Kind == SlotKind.Human) row.Name = slot.Name;
                var color = Array.IndexOf(Colors, slot.Color);
                if (color >= 0) row.Color = color;
                row.Team = Math.Clamp(slot.Team, 1, ProceduralMaps.IslesMaxPlayers);
                var diff = _difficulties.FindIndex(d => d.Id == slot.AiDifficultyId);
                if (diff >= 0) row.Difficulty = diff;
            }

            var conditions = Content.StartingConditions.ToList();
            var start = conditions.FindIndex(s => s.Id == c.StartingConditionsId);
            _resources.Selected = c.StartingTreasuryOverride is not null ? conditions.Count : Math.Max(0, start);
            _treasury.Value = c.StartingTreasuryOverride ?? conditions[Math.Max(0, start)].Treasury;
            var speed = Speeds.IndexOf(c.InitialSpeed);
            if (speed >= 0) _speed.Selected = speed;
            _disasters.SetPressedNoSignal(c.DisastersEnabled);
            _disasters.Text = DisastersText(c.DisastersEnabled);
            _peaceful.SetPressedNoSignal(c.PeacefulMode);
            _peaceful.Text = PeacefulText(c.PeacefulMode);
            _pirates.Selected = Math.Clamp((int)c.PirateMode, 0, 2);
            _pirateReturns.Selected = c.PirateReturns == PirateReturns.Always ? 0 : Math.Clamp(c.PirateReturnLimit, 1, MatchConfig.MaxPirateReturnLimit);
            _natives.Selected = Math.Clamp((int)c.NativeMode, 0, (int)NativeMode.Many);
            if (_onDisconnect is not null) _onDisconnect.Selected = c.DisconnectPolicy == DisconnectPolicy.KeepRunning ? 1 : 0;
            var victory = Content.VictoryConditions.ToList().FindIndex(v => v.Id == c.VictoryConditionId);
            if (victory >= 0) _victory.Selected = victory;
            SyncClasses(minChanged: true);
            SyncPirates();
            SyncVictory();
            SyncSharedLabel();
            var v = SelectedVictory;
            if (v.HasTarget)
            {
                var target = c.VictoryTargetOverride ?? v.DefaultTarget;
                // Saves and hosts may carry a target outside the stepper's fallback range.
                if (!v.HasTargetRange && target > 0)
                {
                    _target.Min = Math.Min(_target.Min, target);
                    _target.Max = Math.Max(_target.Max, target);
                }
                _target.Value = target;
            }
        }
        finally
        {
            _syncing = false;
        }
        _islands.Editable = !_settingsLocked && !_islandsAuto.ButtonPressed;
        RebuildPlayers();
        Validate();
    }

    /// <inheritdoc/>
    protected override bool InterceptBack(Action leave)
    {
        if (GetViewport()?.GuiGetFocusOwner() is LineEdit)
        {
            GetViewport().GuiReleaseFocus();
            return true;
        }
        if (!IsHost || DemoActive || !LobbyOpen) return false;
        var others = Members.Where(m => m.MemberId != MyMemberId).Select(m => m.Name).ToList();
        if (others.Count == 0) return false;
        var dialog = new ModalDialog("Close the lobby?", 560);
        dialog.Body.AddChild(Ui.Paragraph($"{JoinAnd(others)} {(others.Count == 1 ? "goes" : "go")} back to the multiplayer menu. The lobby and its chat are gone.",
            TextStyle.BodyMenu, UiTokens.Text2));
        dialog.SetCancel("Stay");
        dialog.SetPrimary("Close lobby", leave);
        dialog.Open();
        return true;
    }

    public override void OnClosed()
    {
        _startDialog?.Close();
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

    // ---- Chat ----------------------------------------------------------------------------------------------

    private sealed record ChatEntry(string? Name, Color NameColor, string Text, bool Team);

    private const int MaxChatLines = 200;
    private const string ChatPlaceholder = "Message to everyone (Enter to send, /t for team)";
    private PanelContainer _chatPanel = null!;
    private ScrollRegion _chatScroll = null!;
    private LineEdit _chatInput = null!;
    private KitButton _newMessages = null!;
    private SegmentedControl _chatChannel = null!;
    private Control _chatChannelRow = null!;
    private readonly List<ChatEntry> _chatEntries = [];
    private int _unread;
    private bool _chatWide;
    /// <summary>Frames left in which the log keeps snapping to the newest line (layout settles over a few frames).</summary>
    private int _chatFollowFrames;

    private void BuildChat()
    {
        _chatPanel = TitledPanel("Chat", out var content, out _, UiTokens.S12);
        var log = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 56), ClipContents = true };
        _chatScroll = new ScrollRegion(10);
        _chatScroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _chatScroll.OffsetLeft = 8;
        log.AddChild(_chatScroll);
        _newMessages = Ui.Btn("", ButtonKind.Secondary, () =>
        {
            FollowChat();
            _unread = 0;
            _newMessages!.Visible = false;
        }, size: ButtonSize.Compact);
        _newMessages.CustomMinimumSize = new Vector2(180, 32);
        _newMessages.Visible = false;
        log.AddChild(_newMessages);
        _newMessages.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom);
        _newMessages.GrowHorizontal = GrowDirection.Both;
        _newMessages.GrowVertical = GrowDirection.Begin;
        _newMessages.OffsetTop = -40;
        _newMessages.OffsetBottom = -8;
        _newMessages.OffsetLeft = -90;
        _newMessages.OffsetRight = 90;
        content.AddChild(log);
        _chatChannel = new SegmentedControl(["All", "Team"], 0, 80) { CustomMinimumSize = new Vector2(160, UiTokens.InputHeight) };
        _chatChannel.SelectionChanged += _ => _chatInput.PlaceholderText = _chatChannel.Selected == 1 ? "Message to your team (Enter to send)" : "Message (Enter to send)";
        _chatChannelRow = Ui.Pad(Ui.HBox(0, _chatChannel, Ui.Spacer()), 8, 0, 8, 0);
        _chatChannelRow.Visible = false;
        content.AddChild(_chatChannelRow);
        _chatInput = Ui.Input("", ChatPlaceholder, ProtocolConstants.MaxChatChars);
        _chatInput.TextSubmitted += _ => SendChat();
        content.AddChild(Ui.Pad(_chatInput, 8, 0, 8, 8));
    }

    private void ApplyChatLayout(bool wide)
    {
        _chatWide = wide;
        _chatChannelRow.Visible = wide;
        _chatInput.PlaceholderText = wide ? (_chatChannel.Selected == 1 ? "Message to your team (Enter to send)" : "Message (Enter to send)") : ChatPlaceholder;
        _chatScroll.Clear();
        foreach (var e in _chatEntries) _chatScroll.Content.AddChild(ChatLine(e));
        FollowChat();
        _unread = 0;
        _newMessages.Visible = false;
    }

    private void FollowChat()
    {
        _chatScroll.ScrollToBottom();
        _chatFollowFrames = 3;
    }

    private void AddChat(ChatEntry entry)
    {
        _chatEntries.Add(entry);
        var atBottom = _chatScroll.Content.GetChildCount() == 0 || _chatScroll.IsAtBottom;
        if (_chatEntries.Count > MaxChatLines)
        {
            _chatEntries.RemoveAt(0);
            if (_chatScroll.Content.GetChildCount() > 0)
            {
                var first = _chatScroll.Content.GetChild(0);
                _chatScroll.Content.RemoveChild(first);
                first.QueueFree();
            }
        }
        _chatScroll.Content.AddChild(ChatLine(entry));
        if (atBottom)
        {
            FollowChat();
            return;
        }
        _unread++;
        _newMessages.Text = _unread == 1 ? "1 new message" : $"{_unread} new messages";
        _newMessages.Visible = true;
    }

    /// <summary>Hides the new messages button once the player scrolled down by hand.</summary>
    private void TickChat()
    {
        if (_chatFollowFrames > 0)
        {
            _chatFollowFrames--;
            _chatScroll.ScrollVertical = (int)_chatScroll.GetVScrollBar().MaxValue;
        }
        if (_unread == 0 || !_chatScroll.IsAtBottom) return;
        _unread = 0;
        _newMessages.Visible = false;
    }

    /// <summary>System lines in text3, player lines with the name in the player's colour. 21:9 puts the name above.</summary>
    private Control ChatLine(ChatEntry e)
    {
        if (e.Name is null) return Ui.Paragraph(e.Text, TextStyle.Secondary, UiTokens.Text3);
        var name = Ui.Text(e.Team ? $"{e.Name} (team)" : e.Name, TextStyle.CardTitle, e.NameColor);
        var text = Ui.Paragraph(e.Text, TextStyle.Secondary, UiTokens.Text);
        if (_chatWide) return Ui.VBox(2, name, text);
        name.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return Ui.HBox(12, name, text);
    }

    private Color ChatColor(int slotIndex) =>
        slotIndex >= 0 && slotIndex < _slots.Count ? ColorOf(_slots[slotIndex].Color).Lightened(0.3f) : UiTokens.Text2;

    private void SendChat()
    {
        var text = _chatInput.Text.Trim();
        if (text.Length == 0) return;
        var channel = ChatChannel.All;
        if (text.StartsWith("/t ", StringComparison.OrdinalIgnoreCase))
        {
            channel = ChatChannel.Team;
            text = text[3..].Trim();
        }
        else if (_chatWide && _chatChannel.Selected == 1) channel = ChatChannel.Team;
        _chatInput.Clear();
        if (text.Length == 0) return;
        if (DemoActive)
        {
            var me = Me;
            AddChat(new ChatEntry(me?.Name ?? "You", ChatColor(me?.SlotIndex ?? -1), text, channel == ChatChannel.Team));
            return;
        }
        if (_host is not null) _host.SendLocalChat(channel, 0, text);
        else _guest?.SendChat(channel, 0, text);
    }

    private void DrainLobbyChat()
    {
        var lines = _host is not null ? _host.DrainLocalChat() : _guest?.DrainChat() ?? [];
        if (lines.Count == 0) return;
        var members = Members;
        foreach (var line in lines)
        {
            if (line.SenderPlayerId == 0)
            {
                AddChat(new ChatEntry(null, UiTokens.Text3, line.Text, false));
                continue;
            }
            var sender = members.FirstOrDefault(m => m.MemberId == line.SenderPlayerId);
            AddChat(new ChatEntry(sender?.Name ?? $"Player {line.SenderPlayerId}", ChatColor(sender?.SlotIndex ?? -1), line.Text,
                line.Channel == ChatChannel.Team));
            if (line.SenderPlayerId != MyMemberId) SoundFx.Play(Sfx.Click);
        }
    }

    // ---- Dev screenshots -----------------------------------------------------------------------------------

    /// <summary>Dev screenshots: opens the start confirmation of the demo lobby.</summary>
    internal void DemoStartDialog() => OpenStartDialog();

    /// <summary>Dev screenshots: shows the Rules tab.</summary>
    internal void DemoRulesTab()
    {
        _tabs?.Tabs[1].EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>Dev screenshots: opens the own colour list.</summary>
    internal void DemoColorList() => _myPicker?.Open();

    /// <summary>Dev screenshots: closes the start confirmation.</summary>
    internal void DemoCloseDialogs() => _startDialog?.Close();
}

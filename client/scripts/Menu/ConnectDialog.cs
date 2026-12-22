using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Connecting dialog (frames 05 and 06): joins a host (direct TCP, a Steam lobby or a rejoin with the
/// reconnect token) and shows three steps so the player sees where it hangs: Reach host, Check game version and
/// content, Enter lobby. Only action Cancel (Esc). When a step fails it stays visible with what to do next, the
/// primary becomes Try again (Back for a version mismatch). On success the guest lobby opens through
/// <see cref="EnterLobby"/>, a running match (rejoin) starts directly. Add the node to the screen that opened it.</summary>
public sealed partial class ConnectDialog : Node
{
    private const double TimeoutSeconds = 30;

    private enum Phase { JoiningSteam, Connecting, Handshaking, Receiving, Done, Failed }

    private readonly string? _address;
    private readonly ulong _steamLobbyId;
    private readonly string _targetName;
    private readonly byte[]? _token;
    private readonly bool _rejoining;
    private ulong _hostSteamId;
    private string _host = "";
    private int _port;
    private ITransport? _transport;
    private ClientSession? _client;
    private SteamLobbyService? _steamLobby;
    private ModalDialog? _dialog;
    private readonly StepRow[] _steps = new StepRow[3];
    private Phase _phase;
    private double _elapsed, _phaseStart, _reachMs = -1;
    private bool _entered;

    /// <summary>Opens the guest lobby screen (the opening screen's Push).</summary>
    public Action<MenuScreen>? EnterLobby { get; set; }

    /// <summary>Raised when the dialog closes without entering (cancel, back after a failure).</summary>
    public event Action? Closed;

    private ConnectDialog(string? address, ulong steamLobbyId, ulong hostSteamId, string targetName, byte[]? token, bool rejoining)
    {
        _address = address;
        _steamLobbyId = steamLobbyId;
        _hostSteamId = hostSteamId;
        _targetName = targetName;
        _token = token;
        _rejoining = rejoining;
    }

    /// <summary>Direct TCP join to "host:port" (uses a stored rejoin token for that address).</summary>
    public static ConnectDialog Direct(string address)
    {
        var token = MatchLauncher.StoredRejoin(address)?.Token;
        return new ConnectDialog(address, 0, 0, DisplayAddress(address), token, token is not null);
    }

    /// <summary>Joins a Steam lobby (browser, invite, <c>+connect_lobby</c>) and connects to its owner (DD-079).</summary>
    public static ConnectDialog SteamLobby(ulong lobbyId, string lobbyName) =>
        new(null, lobbyId, 0, lobbyName.Length > 0 ? lobbyName : "the Steam lobby", null, false);

    /// <summary>DD-078: rejoin a match this guest dropped out of, reclaiming its slot with the token.</summary>
    public static ConnectDialog Rejoin(RejoinTarget target) =>
        new(target.Address, 0, target.HostSteamId, target.Address is { } a ? DisplayAddress(a) : "the Steam host", target.Token, true);

    /// <summary>"192.168.1.20 : 27960" style address for texts.</summary>
    public static string DisplayAddress(string address) =>
        DirectConnect.TryParse(address, out var host, out var port) ? $"{host} : {port}" : address;

    /// <summary>Opens the dialog and starts connecting.</summary>
    public void Start()
    {
        _elapsed = 0;
        _reachMs = -1;
        OpenProgress();
        try { Connect(); }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or InvalidOperationException or ArgumentException or IOException)
        {
            Fail(0, "Could not reach the host", e.Message);
        }
    }

    // ---- Dialog -------------------------------------------------------------------------------------------

    private sealed class StepRow
    {
        public required StepIndicator Mark;
        public required KitLabel Title;
        public required KitLabel Sub;
    }

    private string StepTitle(int i) => i switch
    {
        0 => "Reach host",
        1 => "Check game version and content",
        _ => _rejoining ? "Take back your slot" : "Enter lobby",
    };

    private void OpenProgress()
    {
        CloseDialog();
        var title = _rejoining ? $"Rejoining {_targetName}" : $"Joining {_targetName}";
        _dialog = new ModalDialog(title, 560);
        BuildSteps(_dialog.Body);
        var timeout = Ui.Text($"Times out after {TimeoutSeconds:0} s.", TextStyle.Small, UiTokens.Text3);
        _dialog.Body.AddChild(timeout);
        _dialog.SetCancel("Cancel", Cancel, ButtonKind.Secondary).CustomMinimumSize = new Vector2(160, UiTokens.ButtonHeightDialog);
        Watch(_dialog);
        _dialog.Open();
    }

    private void BuildSteps(VBoxContainer body)
    {
        var list = Ui.VBox(UiTokens.S16);
        for (var i = 0; i < 3; i++)
        {
            var row = Ui.HBox(14);
            var mark = new StepIndicator { SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
            row.AddChild(mark);
            var col = Ui.VBox(2);
            col.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var t = Ui.Text(StepTitle(i), TextStyle.BodyStrong);
            t.AddThemeFontSizeOverride("font_size", 16);
            col.AddChild(t);
            var sub = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
            col.AddChild(sub);
            row.AddChild(col);
            list.AddChild(row);
            _steps[i] = new StepRow { Mark = mark, Title = t, Sub = sub };
        }
        body.AddChild(list);
    }

    private void SetStep(int i, StepState state, string sub = "")
    {
        var s = _steps[i];
        if (s is null || !IsInstanceValid(s.Mark)) return;
        s.Mark.State = state;
        s.Sub.Text = sub;
        s.Sub.Visible = sub.Length > 0;
        Ui.Tint(s.Title, state == StepState.Pending && _phase == Phase.Failed ? UiTokens.Text3 : UiTokens.Text);
        Ui.Tint(s.Sub, state == StepState.Failed ? UiTokens.DangerLabel : UiTokens.Text3);
    }

    private void CloseDialog()
    {
        var d = _dialog;
        _dialog = null;
        if (d is not null && IsInstanceValid(d)) d.Close();
    }

    /// <summary>Esc or a footer button closed the dialog itself: end like Cancel.</summary>
    private void Watch(ModalDialog d) => d.Closed += () =>
    {
        if (_dialog != d) return;
        _dialog = null;
        Cancel();
    };

    // ---- Connecting -----------------------------------------------------------------------------------

    private void Connect()
    {
        var name = AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        if (_address is not null)
        {
            if (!DirectConnect.TryParse(_address, out _host, out _port))
            {
                Fail(0, $"{_address} is not an address", "Enter an IPv4 address or host name and a port from 1024 to 65535.");
                return;
            }
            AppSettings.LastDirectHost = _host;
            AppSettings.Save();
            SetPhase(Phase.Connecting);
            _transport = TcpTransport.Connect(_host, _port);
        }
        else if (_steamLobbyId != 0)
        {
            _steamLobby = SteamManager.GetLobby();
            if (_steamLobby is null)
            {
                Fail(0, "Steam is not running", "Start Steam and restart the game, or join over Direct connect.");
                return;
            }
            SetPhase(Phase.JoiningSteam);
            _steamLobby.LobbyError += SteamFailed;
            _steamLobby.LobbyEntered += SteamEntered;
            _steamLobby.JoinLobby(_steamLobbyId);
            return;
        }
        else
        {
            if (!SteamManager.IsRunning)
            {
                Fail(0, "Steam is not running", "Start Steam and restart the game to rejoin a Steam match.");
                return;
            }
            SetPhase(Phase.Connecting);
            _transport = SteamTransport.ConnectToHost(_hostSteamId);
        }
        StartSession(name);
    }

    private void StartSession(string name)
    {
        _client = new ClientSession(_transport!, new ClientSessionOptions
        {
            Content = MatchLauncher.Content, ContentHash = MatchLauncher.Content.ContentHash, PlayerName = name, ReconnectToken = _token,
        });
        GD.Print($"Client: connecting to {_targetName}");
    }

    private void SteamEntered(ulong id)
    {
        if (_steamLobby is null || _phase != Phase.JoiningSteam) return;
        if (_steamLobby.IsOwner)
        {
            Fail(0, "This is your own lobby", "Pick another lobby from the list.");
            return;
        }
        _hostSteamId = _steamLobby.OwnerSteamId;
        try
        {
            _transport = SteamTransport.ConnectToHost(_hostSteamId);
            SetPhase(Phase.Connecting);
            StartSession(AppSettings.EffectivePlayerName(SteamManager.PersonaName));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            Fail(0, "Could not reach the host through Steam", e.Message);
        }
    }

    private void SteamFailed(string reason) => Fail(0, reason, "The host may have closed the lobby. Refresh the list and try again.");

    private void SetPhase(Phase phase)
    {
        _phase = phase;
        _phaseStart = _elapsed;
        UpdateSteps();
    }

    private void UpdateSteps()
    {
        var wait = (int)(_elapsed - _phaseStart);
        switch (_phase)
        {
            case Phase.JoiningSteam:
                SetStep(0, StepState.Active, "Joining the Steam lobby");
                SetStep(1, StepState.Pending);
                SetStep(2, StepState.Pending);
                break;
            case Phase.Connecting:
                SetStep(0, StepState.Active, _address is not null ? $"Connecting to {_host} : {_port}" : "Connecting through Steam");
                SetStep(1, StepState.Pending);
                SetStep(2, StepState.Pending);
                break;
            case Phase.Handshaking:
                SetStep(0, StepState.Done, ReachText());
                SetStep(1, StepState.Active, $"Waiting for the host ({wait} s)");
                SetStep(2, StepState.Pending);
                break;
            case Phase.Receiving:
                SetStep(0, StepState.Done, ReachText());
                SetStep(1, StepState.Done, $"Version {SaveGameSerializer.GameVersion}, content matches");
                SetStep(2, StepState.Active, $"Receiving the game state ({wait} s)");
                break;
        }
    }

    private string ReachText() => _reachMs >= 0 ? $"{_reachMs:0} ms" : "Connected";

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_phase is Phase.Done or Phase.Failed || _dialog is null) return;
        _elapsed += delta;
        if (_elapsed > TimeoutSeconds)
        {
            var step = _phase is Phase.JoiningSteam or Phase.Connecting ? 0 : _phase == Phase.Handshaking ? 1 : 2;
            Fail(step, step == 0 && _address is not null ? $"No answer from {_host} : {_port} within {TimeoutSeconds:0} s" : $"No answer within {TimeoutSeconds:0} s",
                step == 0 ? ReachHelp() : "The host did not answer in time. Try again in a moment.");
            return;
        }
        if (_client is null) { UpdateSteps(); return; }
        _client.Poll();
        switch (_client.State)
        {
            case ClientConnectionState.Connecting:
                break;
            case ClientConnectionState.Handshaking:
                if (_phase != Phase.Handshaking)
                {
                    _reachMs = (_elapsed - _phaseStart) * 1000;
                    SetPhase(Phase.Handshaking);
                }
                break;
            case ClientConnectionState.InLobby when _client.Lobby is not null:
                EnterGuestLobby();
                return;
            case ClientConnectionState.Connected when _client.Latest is not null:
                EnterMatch();
                return;
            case ClientConnectionState.Connected:
                if (_phase != Phase.Receiving)
                {
                    if (_reachMs < 0) _reachMs = (_elapsed - _phaseStart) * 1000;
                    SetPhase(Phase.Receiving);
                }
                break;
            case ClientConnectionState.Rejected:
            case ClientConnectionState.Disconnected:
                if (_rejoining && !_client.CanReconnect) MatchLauncher.LastRejoin = null;
                FailFromClient(_client);
                return;
        }
        UpdateSteps();
    }

    private void EnterGuestLobby()
    {
        _phase = Phase.Done;
        _entered = true;
        GD.Print($"Client: joined the lobby as member {_client!.MemberId}");
        if (_address is not null)
        {
            var lobby = _client.Lobby!;
            var hostName = lobby.Members.FirstOrDefault(m => m.MemberId == lobby.HostMemberId)?.Name;
            AppSettings.RememberHost(_host, _port, DirectConnect.IsLocalHost(_host) ? "This PC" : hostName);
            AppSettings.Save();
        }
        UnhookSteam();
        CloseDialog();
        var label = _address is not null ? $"Direct TCP {_address}" : "Steam";
        EnterLobby?.Invoke(new MatchSetupScreen(_client, _transport!, label, _address, _hostSteamId));
        QueueFree();
    }

    private void EnterMatch()
    {
        _phase = Phase.Done;
        _entered = true;
        GD.Print($"Client: joined as player {_client!.PlayerId}, snapshot tick {_client.Latest!.Tick}");
        if (_address is not null)
        {
            AppSettings.RememberHost(_host, _port, DirectConnect.IsLocalHost(_host) ? "This PC" : null);
            AppSettings.Save();
        }
        UnhookSteam();
        CloseDialog();
        var label = _address is not null ? $"Direct TCP {_address}" : "Steam";
        // The match owns the session from here on. Changing the scene dismisses this dialog right away, which must
        // not dispose the client of the running match (spectators and rejoins enter the match from here).
        var client = _client;
        var transport = _transport!;
        _client = null;
        _transport = null;
        MatchLauncher.StartClient(GetTree(), client, transport, label, steamLobby: _address is null, _address, _hostSteamId);
    }

    private string ReachHelp() => _address is not null
        ? $"Check the address and that the host has created a Direct connect lobby. Outside your network the host must forward port {_port}."
        : "The host may have closed the lobby or lost the connection to Steam. Refresh the list and try again.";

    private void FailFromClient(ClientSession c)
    {
        var help = ConnectionText.Describe(c);
        if (c.State == ClientConnectionState.Rejected)
        {
            switch (c.RejectReason)
            {
                case RejectReason.ProtocolMismatch or RejectReason.GameVersionMismatch:
                    Fail(1, "The host runs a different game version", help, versionMismatch: true);
                    return;
                case RejectReason.ContentMismatch:
                    Fail(1, "The host has different game data", help, versionMismatch: true);
                    return;
                case RejectReason.MatchFull:
                    Fail(2, "No free player slot", help);
                    return;
                default:
                    Fail(_phase == Phase.Handshaking ? 1 : 2, "The host refused the connection", help);
                    return;
            }
        }
        if (_phase is Phase.Connecting or Phase.JoiningSteam)
            Fail(0, _address is not null ? $"Could not reach {_host} : {_port}" : "Could not reach the host", ReachHelp());
        else Fail(2, "The connection ended", help);
    }

    private void Fail(int step, string sub, string help, bool versionMismatch = false)
    {
        if (_phase == Phase.Failed) return;
        _phase = Phase.Failed;
        GD.PushWarning($"Client: {sub}. {help}");
        CloseSession();
        CloseDialog();
        _dialog = new ModalDialog(_rejoining ? "Could not rejoin" : "Could not join", 560);
        BuildSteps(_dialog.Body);
        for (var i = 0; i < 3; i++)
        {
            if (i < step) SetStep(i, StepState.Done, i == 0 ? ReachText() : $"Version {SaveGameSerializer.GameVersion}, content matches");
            else if (i == step) SetStep(i, StepState.Failed, sub);
            else SetStep(i, StepState.Pending);
        }
        _dialog.Body.AddChild(Ui.Gap(0, 4));
        _dialog.Body.AddChild(Ui.Paragraph(help, TextStyle.Secondary, UiTokens.Text2));
        if (versionMismatch) _dialog.SetPrimary("Back", Cancel);
        else
        {
            _dialog.SetCancel("Back", Cancel);
            _dialog.SetPrimary("Try again", Retry);
        }
        Watch(_dialog);
        _dialog.Open();
        if (LaunchOptions.SmokeTest)
        {
            GD.Print($"SMOKE TEST FAILED: {sub}. {help}");
            GetTree().Quit(1);
        }
    }

    private void Retry()
    {
        CloseSession();
        _phase = Phase.Connecting;
        Start();
    }

    private void Cancel()
    {
        if (IsQueuedForDeletion()) return;
        _phase = Phase.Failed;
        CloseSession();
        CloseDialog();
        Closed?.Invoke();
        QueueFree();
    }

    private void UnhookSteam()
    {
        if (_steamLobby is null) return;
        _steamLobby.LobbyError -= SteamFailed;
        _steamLobby.LobbyEntered -= SteamEntered;
    }

    private void CloseSession()
    {
        UnhookSteam();
        if (!_entered && _steamLobby is { InLobby: true } && MatchLauncher.Current?.UsesSteamLobby != true) _steamLobby.LeaveLobby();
        _client?.Dispose();
        _transport?.Dispose();
        _client = null;
        _transport = null;
    }

    /// <summary>Dev screenshots (frames 05 and 06): the dialog in a fixed state without a network session.</summary>
    public static ConnectDialog Demo(Node parent, bool failed)
    {
        var d = new ConnectDialog("192.168.1.20:27960", 0, 0, "192.168.1.20", null, false) { _host = "192.168.1.20", _port = 27960 };
        parent.AddChild(d);
        if (failed)
        {
            d._phase = Phase.Connecting;
            d.Fail(0, "No answer from 192.168.1.20 : 27960 within 30 s", d.ReachHelp());
            return d;
        }
        d.OpenProgress();
        d._phase = Phase.Handshaking;
        d.SetStep(0, StepState.Done, "12 ms");
        d.SetStep(1, StepState.Done, $"Version {SaveGameSerializer.GameVersion}, content matches");
        d.SetStep(2, StepState.Active, "Waiting for the host (3 s)");
        d._phase = Phase.Done;
        return d;
    }

    /// <summary>Closes a demo or running dialog without callbacks.</summary>
    public void Dismiss()
    {
        CloseSession();
        CloseDialog();
        QueueFree();
    }
}

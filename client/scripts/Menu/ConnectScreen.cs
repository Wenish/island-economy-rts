using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Connects a <see cref="ClientSession"/> (direct TCP or Steam) and enters the match as soon as the
/// welcome and the first snapshot arrived. Shows rejection reasons (version/content mismatch, full, ...).</summary>
public sealed partial class ConnectScreen : MenuScreen
{
    private readonly string? _address;
    private readonly ulong _hostSteamId;
    private readonly byte[]? _token;
    private readonly bool _rejoining;
    private ITransport? _transport;
    private ClientSession? _client;
    private Label _state = null!;
    private bool _entered;
    private double _elapsed;

    /// <summary>Direct TCP join to "host:port".</summary>
    public ConnectScreen(string address)
    {
        _address = address;
        _token = MatchLauncher.StoredRejoin(address)?.Token;
        _rejoining = _token is not null;
    }

    /// <summary>Steam join to the lobby owner (right after entering its Steam lobby, DD-079).</summary>
    public ConnectScreen(ulong hostSteamId) => _hostSteamId = hostSteamId;

    /// <summary>DD-078: rejoin a match this guest dropped out of, reclaiming its slot with the token.</summary>
    public ConnectScreen(RejoinTarget target)
    {
        _address = target.Address;
        _hostSteamId = target.HostSteamId;
        _token = target.Token;
        _rejoining = true;
    }

    public override string Title => "Connecting";
    public override float PreferredWidth => 460;

    protected override void Build()
    {
        _state = UiTheme_Label();
        Body.AddChild(_state);
        Footer.AddChild(MenuButton("Cancel", Cancel, "Stop connecting"));
        try { Connect(); }
        catch (Exception e) { Fail(e.Message); }
    }

    private static Label UiTheme_Label()
    {
        var l = Note("", Core.Palette.UiText);
        l.AddThemeFontSizeOverride("font_size", 16);
        return l;
    }

    private void Connect()
    {
        var name = AppSettings.EffectivePlayerName(SteamManager.PersonaName);
        if (_address is not null)
        {
            if (!DirectConnect.TryParse(_address, out var host, out var port))
            {
                ShowStatus($"Invalid address '{_address}' (expected host:port).");
                return;
            }
            AppSettings.LastDirectHost = host;
            AppSettings.DirectPort = port;
            AppSettings.Save();
            _transport = TcpTransport.Connect(host, port);
            _state.Text = $"Connecting to {host}:{port} ...";
        }
        else
        {
            if (!SteamManager.IsRunning)
            {
                ShowStatus("Steam is not running.");
                return;
            }
            _transport = SteamTransport.ConnectToHost(_hostSteamId);
            _state.Text = $"Connecting to {SteamManager.Service!.GetPersonaName(_hostSteamId)} via Steam ...";
        }
        _client = new ClientSession(_transport, new ClientSessionOptions
        {
            Content = MatchLauncher.Content, ContentHash = MatchLauncher.Content.ContentHash, PlayerName = name, ReconnectToken = _token,
        });
        GD.Print("Client: " + _state.Text);
    }

    public override void Tick(double delta)
    {
        if (_client is null || _entered) return;
        _elapsed += delta;
        if (_elapsed > 30) { Fail("No response from the host within 30 seconds."); return; }
        _client.Poll();
        switch (_client.State)
        {
            case ClientConnectionState.Connecting:
                break;
            case ClientConnectionState.Handshaking:
                _state.Text = _rejoining ? "Connected, reclaiming your slot ..." : "Connected, waiting for the host ...";
                break;
            case ClientConnectionState.InLobby when _client.Lobby is not null:
                // DD-079: the match has not started yet; the lobby screen takes over the session.
                _entered = true;
                GD.Print($"Client: joined the lobby as member {_client.MemberId}");
                _state.Text = "In the lobby.";
                var lobbyLabel = _address is not null ? $"Direct TCP {_address}" : "Steam";
                Push?.Invoke(new MatchSetupScreen(_client, _transport!, lobbyLabel, _address, _hostSteamId));
                break;
            case ClientConnectionState.Connected when _client.Latest is not null:
                _entered = true;
                GD.Print($"Client: joined as player {_client.PlayerId}, snapshot tick {_client.Latest.Tick}");
                var label = _address is not null ? $"Direct TCP {_address}" : "Steam";
                MatchLauncher.StartClient(GetTree(), _client, _transport!, label, steamLobby: _address is null, _address, _hostSteamId);
                break;
            case ClientConnectionState.Connected:
                _state.Text = "Joined, receiving the game state ...";
                break;
            case ClientConnectionState.Rejected:
            case ClientConnectionState.Disconnected:
                if (_rejoining && !_client.CanReconnect) MatchLauncher.LastRejoin = null;
                Fail(ConnectionText.Describe(_client));
                break;
        }
    }

    private void Fail(string message)
    {
        ShowStatus(message);
        _state.Text = "Not connected.";
        GD.PushWarning("Client: " + message);
        CloseSession();
        if (LaunchOptions.SmokeTest)
        {
            GD.Print("SMOKE TEST FAILED: " + message);
            GetTree().Quit(1);
        }
    }

    private void Cancel()
    {
        CloseSession();
        Back?.Invoke();
    }

    private void CloseSession()
    {
        _client?.Dispose();
        _transport?.Dispose();
        _client = null;
        _transport = null;
    }

    public override void OnClosed()
    {
        if (!_entered) CloseSession();
    }
}

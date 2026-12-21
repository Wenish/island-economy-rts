using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Menu;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Game;

/// <summary>DD-078: shown to a guest whose connection to the host dropped. Dims the frozen world, retries
/// automatically with a growing delay and the slot's reconnect token, and explains in plain words what happens.
/// Unrecoverable endings (host left, kicked, version mismatch) show the reason and a way back to the menu.</summary>
public sealed partial class ReconnectOverlay : Control
{
    public const int MaxAttempts = 20;
    private const double AttemptTimeoutSeconds = 12;
    private static readonly double[] Delays = [1, 2, 4];

    private SimDriver _driver = null!;
    private MatchSession _session = null!;
    private Label _title = null!;
    private Label _body = null!;
    private Label _progress = null!;
    private Button _retry = null!;
    private ITransport? _transport;
    private ClientSession? _client;
    private int _attempt;
    private double _wait;
    private double _attemptElapsed;
    private bool _failed;
    /// <summary>The slot is still ours: leaving offers "Rejoin last match".</summary>
    private bool _recoverable;
    private string _reason = "";

    /// <summary>Raised after the guest is back in its slot.</summary>
    public event Action? Reconnected;

    public bool Active => Visible;

    public override void _Ready()
    {
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(dim);
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(440, 0) };
        center.AddChild(panel);
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 10);
        panel.AddChild(list);
        _title = UiTheme.Label("", 22);
        _body = UiTheme.Label("", 15);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _progress = UiTheme.Label("", 14, Palette.UiTextDim);
        _progress.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        list.AddChild(_title);
        list.AddChild(_body);
        list.AddChild(_progress);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 8);
        list.AddChild(buttons);
        _retry = new Button { Text = "Retry now" };
        _retry.Pressed += RetryNow;
        buttons.AddChild(_retry);
        var leave = new Button { Text = "Leave to main menu" };
        leave.Pressed += Leave;
        buttons.AddChild(leave);
    }

    /// <summary>Starts the reconnect flow (or shows the final reason when it cannot be recovered).</summary>
    public void Begin(SimDriver driver, MatchSession session)
    {
        _driver = driver;
        _session = session;
        Visible = true;
        var old = session.Client;
        _reason = old is null ? "The connection to the host was lost." : ConnectionText.Describe(old);
        if (old is null || !old.CanReconnect || session.Rejoin is null)
        {
            ShowFailure(_reason, canRetry: false);
            return;
        }
        GD.Print($"Reconnect: connection lost ({old.StatusDetail}), retrying {session.Rejoin.Describe}");
        _attempt = 0;
        _failed = false;
        _recoverable = true;
        ScheduleNext();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _failed) return;
        if (_client is null)
        {
            _wait -= delta;
            _progress.Text = $"Reconnecting in {Math.Max(1, (int)Math.Ceiling(_wait))} s (attempt {_attempt + 1} of {MaxAttempts}).";
            if (_wait <= 0) StartAttempt();
            return;
        }

        _attemptElapsed += delta;
        _client.Poll();
        switch (_client.State)
        {
            case ClientConnectionState.Connected when _client.Latest is not null:
                Succeed();
                return;
            case ClientConnectionState.Rejected:
            case ClientConnectionState.Disconnected:
                var client = _client;
                CloseAttempt();
                if (!client.CanReconnect)
                {
                    ShowFailure(ConnectionText.Describe(client), canRetry: false);
                    return;
                }
                ScheduleNext();
                return;
        }
        if (_attemptElapsed > AttemptTimeoutSeconds)
        {
            CloseAttempt();
            ScheduleNext();
        }
    }

    private void ScheduleNext()
    {
        if (_attempt >= MaxAttempts)
        {
            ShowFailure("Could not reconnect to the host. The host may have closed the match, or your network is down.", canRetry: true);
            return;
        }
        _wait = _attempt < Delays.Length ? Delays[_attempt] : 5;
        _title.Text = "Connection lost";
        _body.Text = $"{_reason}\nYour slot is kept for you. Reconnecting automatically…";
        _retry.Visible = true;
        _retry.Text = "Retry now";
    }

    private void StartAttempt()
    {
        _attempt++;
        _attemptElapsed = 0;
        var target = _session.Rejoin!;
        _progress.Text = $"Connecting to {target.Describe} (attempt {_attempt} of {MaxAttempts})…";
        try
        {
            if (target.Address is not null)
            {
                if (!DirectConnect.TryParse(target.Address, out var host, out var port))
                {
                    ShowFailure($"Invalid host address '{target.Address}'.", canRetry: false);
                    return;
                }
                _transport = TcpTransport.Connect(host, port);
            }
            else
            {
                if (!SteamManager.IsRunning)
                {
                    _progress.Text = "Steam is not running. Waiting for Steam…";
                    ScheduleNext();
                    return;
                }
                _transport = SteamTransport.ConnectToHost(target.HostSteamId);
            }
            _client = new ClientSession(_transport, new ClientSessionOptions
            {
                Content = MatchLauncher.Content,
                ContentHash = MatchLauncher.Content.ContentHash,
                PlayerName = AppSettings.EffectivePlayerName(SteamManager.PersonaName),
                ReconnectToken = target.Token,
            });
        }
        catch (Exception e)
        {
            GD.PushWarning("Reconnect attempt failed: " + e.Message);
            CloseAttempt();
            ScheduleNext();
        }
    }

    private void Succeed()
    {
        var client = _client!;
        var transport = _transport!;
        _client = null;
        _transport = null;
        try
        {
            _session.Client?.Dispose();
            _session.Transport?.Dispose();
        }
        catch (Exception e)
        {
            GD.PushWarning("Closing the old connection failed: " + e.Message);
        }
        _session.Client = client;
        _session.Transport = transport;
        _session.Rejoin = _session.Rejoin! with { Token = client.ReconnectToken ?? _session.Rejoin.Token };
        _driver.ReattachClient(client);
        GD.Print($"Reconnect: back in slot {client.PlayerId} after {_attempt} attempt(s)");
        Visible = false;
        Reconnected?.Invoke();
    }

    private void RetryNow()
    {
        if (_failed) _attempt = 0;
        _failed = false;
        CloseAttempt();
        ScheduleNext();
        _wait = 0;
    }

    private void Leave()
    {
        CloseAttempt();
        var rejoin = _recoverable ? _session?.Rejoin : null;
        var message = !_recoverable ? _body.Text
            : "You left while reconnecting. Your slot stays reserved: use \"Rejoin last match\" to return.";
        MatchLauncher.ReturnToMenu(GetTree(), message);
        MatchLauncher.LastRejoin = rejoin;
    }

    private void ShowFailure(string text, bool canRetry)
    {
        CloseAttempt();
        _failed = true;
        _recoverable = canRetry;
        _title.Text = canRetry ? "Could not reconnect" : "Disconnected";
        _body.Text = text;
        _progress.Text = canRetry ? "You can keep trying, or leave and use \"Rejoin last match\" in the main menu later." : "";
        _retry.Visible = canRetry;
        _retry.Text = "Try again";
        if (LaunchOptions.SmokeTest) GD.Print("SMOKE TEST: connection ended: " + text);
    }

    private void CloseAttempt()
    {
        _client?.Dispose();
        _transport?.Dispose();
        _client = null;
        _transport = null;
    }

    public override void _ExitTree() => CloseAttempt();
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Menu;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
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
    private TextureRect _statusIcon = null!;
    private Label _statusTitle = null!;
    private Label _statusText = null!;
    private ThinBar _bar = null!;
    private Label _policy = null!;
    private KitButton _retry = null!;
    private KitButton _leave = null!;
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

    /// <summary>O04: scrim over the frozen match, a 480 px dialog with the attempt card (next attempt, attempt n of 20,
    /// host name), a progress line, the policy line for "Pause and wait", Retry now (primary) and Leave.</summary>
    public override void _Ready()
    {
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddChild(Ui.Scrim(0.70f));
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.DialogPanel, CustomMinimumSize = new Vector2(480, 0) };
        center.AddChild(panel);
        var col = Ui.VBox(0);
        panel.AddChild(Ui.Pad(col, UiTokens.DialogPadding, 28, UiTokens.DialogPadding, 32));
        _title = Ui.Text("Connection lost", TextStyle.ModalTitle);
        col.AddChild(_title);
        col.AddChild(Ui.Gap(0, 10));
        _body = Ui.Paragraph("", TextStyle.Body, UiTokens.Text2);
        col.AddChild(_body);
        col.AddChild(Ui.Gap(0, 30));

        var card = new PanelContainer { CustomMinimumSize = new Vector2(0, 72) };
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 16, 12));
        var row = Ui.HBox(16);
        card.AddChild(row);
        _statusIcon = Ui.Icon("clock", 24, UiTokens.Focus);
        _statusIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_statusIcon);
        var lines = Ui.VBox(2);
        lines.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        lines.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _statusTitle = Ui.Text("", TextStyle.BodyStrong);
        _statusTitle.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        _statusText = GoodsStock.Cut(Ui.Text("", TextStyle.Small, UiTokens.Text3));
        lines.AddChild(_statusTitle);
        lines.AddChild(_statusText);
        row.AddChild(lines);
        col.AddChild(card);
        col.AddChild(Ui.Gap(0, 16));
        _bar = new ThinBar(0, UiTokens.Focus);
        col.AddChild(_bar);
        col.AddChild(Ui.Gap(0, 16));
        _policy = Ui.Paragraph("", TextStyle.Small, UiTokens.Text3);
        col.AddChild(_policy);
        col.AddChild(Ui.Gap(0, 30));

        var buttons = Ui.HBox(16);
        col.AddChild(buttons);
        _retry = Ui.Btn("Retry now", ButtonKind.Primary, RetryNow, size: ButtonSize.Regular);
        _retry.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        buttons.AddChild(_retry);
        _leave = Ui.Btn("Leave to main menu", ButtonKind.Secondary, Leave, size: ButtonSize.Regular);
        _leave.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        buttons.AddChild(_leave);
    }

    private string? KnownHost =>
        _driver?.Sim is { } sim && sim.State.Players.TryGetValue(sim.State.Match.HostPlayerId, out var h) ? h.Name : null;

    private string HostName => KnownHost ?? "the host";

    private string HostSuffix => KnownHost is { } n ? $", host {n}" : "";

    /// <summary>Attempt card and policy line while retrying.</summary>
    private void ShowRetrying(string status)
    {
        _title.Text = "Connection lost";
        _body.Text = "Your place in the match is kept for you. The game reconnects on its own.";
        _statusIcon.Texture = UiIcons.Icon("clock", 24, Colors.White);
        _statusIcon.SelfModulate = UiTokens.Focus;
        _statusTitle.Text = status;
        _statusText.Text = $"Attempt {Math.Min(MaxAttempts, _attempt + 1)} of {MaxAttempts}{HostSuffix}";
        _bar.Visible = true;
        _bar.Value = (float)_attempt / MaxAttempts;
        var wait = _driver?.Sim?.State.Match;
        var pause = wait?.DisconnectPolicy == Simulation.State.DisconnectPolicy.PauseAndWait;
        _policy.Text = pause ? $"{Capital(Possessive(HostName))} game is paused and waits {Math.Max(10, wait!.DisconnectWaitSeconds)} s for you. After that the host decides." : "";
        _policy.Visible = pause;
        _retry.Visible = true;
        _retry.Text = "Retry now";
        _retry.Kind = ButtonKind.Primary;
        _leave.Kind = ButtonKind.Secondary;
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Possessive(string name) => name.EndsWith('s') ? name + "'" : name + "'s";

    /// <summary>Starts the reconnect flow (or shows the final reason when it cannot be recovered).</summary>
    public void Begin(SimDriver driver, MatchSession session)
    {
        _driver = driver;
        _session = session;
        Visible = true;
        var old = session.Client;
        _reason = old is null ? "The connection to the host was lost." : ConnectionText.Describe(old);
        ShowRetrying("Reconnecting");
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
            ShowRetrying($"Next attempt in {Math.Max(1, (int)Math.Ceiling(_wait))} s");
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
        ShowRetrying($"Next attempt in {(int)Math.Ceiling(_wait)} s");
    }

    private void StartAttempt()
    {
        _attempt++;
        _attemptElapsed = 0;
        var target = _session.Rejoin!;
        ShowRetrying($"Connecting to {HostName}");
        _statusText.Text = $"Attempt {_attempt} of {MaxAttempts}{HostSuffix}";
        try
        {
            if (target.Address is not null)
            {
                if (!DirectConnect.TryParse(target.Address, out var host, out var port))
                {
                    ShowFailure($"The host address {target.Address} is not valid.", canRetry: false);
                    return;
                }
                _transport = TcpTransport.Connect(host, port);
            }
            else
            {
                if (!SteamManager.IsRunning)
                {
                    ScheduleNext();
                    _statusTitle.Text = "Waiting for Steam";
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
            : "You left while reconnecting. Your place stays reserved. Choose Rejoin in the main menu to return.";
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
        _statusIcon.Texture = UiIcons.Icon("warning", 24, Colors.White);
        _statusIcon.SelfModulate = UiTokens.DangerText;
        _statusTitle.Text = canRetry ? $"No answer after {MaxAttempts} attempts" : "The match cannot be resumed";
        _statusText.Text = canRetry ? $"Host {HostName}" : "Your place in this match is gone.";
        _bar.Visible = false;
        _policy.Text = canRetry ? "Keep trying, or leave and choose Rejoin in the main menu later." : "";
        _policy.Visible = canRetry;
        _retry.Visible = canRetry;
        _retry.Text = "Try again";
        // Without a retry, leaving is the next useful step.
        _leave.Kind = canRetry ? ButtonKind.Secondary : ButtonKind.Primary;
        if (LaunchOptions.SmokeTest) GD.Print("SMOKE TEST: connection ended: " + text);
    }

    /// <summary>Dev screenshots: the retry state with sample values.</summary>
    internal void Preview(SimDriver driver, int attempt, int secondsToNext)
    {
        _driver = driver;
        _attempt = attempt - 1;
        Visible = true;
        _client = null;
        _failed = true;
        ShowRetrying($"Next attempt in {secondsToNext} s");
    }

    /// <summary>Dev screenshots: hides the preview.</summary>
    internal void HidePreview()
    {
        Visible = false;
        _failed = false;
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

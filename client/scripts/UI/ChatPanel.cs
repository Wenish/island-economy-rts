using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI;

/// <summary>DD-078 multiplayer chat, bottom left. Closed: new lines appear for a few seconds and fade, with a hint
/// "Enter: chat". Open (Enter): full scrollable history, player list with connection state and ping, channel
/// switch (Tab cycles All / Team / private) and the input line. Enter sends and closes, Esc closes. Shortcuts:
/// <c>/a</c> all, <c>/t</c> team, <c>/w name</c> whisper, <c>/r</c> reply to the last whisper.</summary>
public sealed partial class ChatPanel : VBoxContainer
{
    private const int MaxHistory = 200;
    private const double LineSeconds = 10;
    private const double FadeSeconds = 2;
    private const float Width = 440;
    private static readonly Color TeamColor = new(0.56f, 0.82f, 1f);
    private static readonly Color PrivateColor = new(0.88f, 0.64f, 1f);
    private static readonly Color SystemColor = new(0.80f, 0.74f, 0.60f);

    private sealed record Line(string Bbcode, double Time);

    private SimDriver _driver = null!;
    private readonly List<Line> _history = [];
    private PanelContainer _frame = null!;
    private HFlowContainer _players = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _log = null!;
    private VBoxContainer _recent = null!;
    private HBoxContainer _inputRow = null!;
    private Button _channelButton = null!;
    private OptionButton _target = null!;
    private LineEdit _input = null!;
    private Label _hint = null!;
    private ChatChannel _channel = ChatChannel.All;
    private int _lastWhisperFrom;
    private double _now;
    private double _playersRefresh;
    private bool _open;

    public bool IsOpen => _open;

    public void Initialize(SimDriver driver)
    {
        _driver = driver;
        Visible = driver.IsNetworked;
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = AnchorRight = 0;
        AnchorTop = AnchorBottom = 1;
        OffsetLeft = 12;
        OffsetRight = 12 + Width;
        OffsetBottom = -12;
        OffsetTop = -12;
        GrowVertical = GrowDirection.Begin;
        Alignment = AlignmentMode.End;
        AddThemeConstantOverride("separation", 4);

        _recent = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _recent.AddThemeConstantOverride("separation", 1);
        AddChild(_recent);

        _frame = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(Width, 0) };
        AddChild(_frame);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        _frame.AddChild(col);
        _players = new HFlowContainer();
        _players.AddThemeConstantOverride("h_separation", 12);
        col.AddChild(_players);
        col.AddChild(new HSeparator());
        _scroll = new ScrollContainer { CustomMinimumSize = new Vector2(Width - 16, 180), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(_scroll);
        _log = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _log.AddThemeConstantOverride("separation", 1);
        _scroll.AddChild(_log);

        _inputRow = new HBoxContainer();
        _inputRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(_inputRow);
        _channelButton = new Button { CustomMinimumSize = new Vector2(70, 0), FocusMode = FocusModeEnum.None };
        _channelButton.Pressed += () => { CycleChannel(); _input.GrabFocus(); };
        _inputRow.AddChild(_channelButton);
        _target = new OptionButton { Visible = false, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(110, 0) };
        _target.ItemSelected += _ => { SyncChannel(); _input.GrabFocus(); };
        _inputRow.AddChild(_target);
        _input = new LineEdit
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MaxLength = ProtocolConstants.MaxChatChars,
            PlaceholderText = "Message   (Tab: channel, /w name: whisper)",
            ContextMenuEnabled = false,
        };
        _input.TextSubmitted += Submit;
        _input.GuiInput += OnInputKey;
        _inputRow.AddChild(_input);

        _hint = UiTheme.Label("Enter: chat", 12, Palette.UiTextDim);
        _hint.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_hint);

        _driver.ChatReceived += OnChat;
        SyncChannel();
    }

    public override void _ExitTree()
    {
        if (_driver is not null) _driver.ChatReceived -= OnChat;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Visible || _open) return;
        if (e is InputEventKey { Pressed: true, Echo: false } key && key.Keycode is Key.Enter or Key.KpEnter)
        {
            Open();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open()
    {
        _open = true;
        _frame.Visible = true;
        _recent.Visible = false;
        _hint.Visible = false;
        RefreshTargets();
        RefreshPlayers();
        SyncChannel();
        _input.GrabFocus();
        ScrollToEnd();
    }

    public void Close()
    {
        _open = false;
        _frame.Visible = false;
        _recent.Visible = true;
        _hint.Visible = true;
        _input.Text = "";
        _input.ReleaseFocus();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _now += delta;
        if (_open)
        {
            _playersRefresh -= delta;
            if (_playersRefresh <= 0)
            {
                _playersRefresh = 0.5;
                RefreshPlayers();
            }
            return;
        }
        foreach (var child in _recent.GetChildren())
        {
            if (child is not RichTextLabel label || !label.HasMeta("t")) continue;
            var age = _now - label.GetMeta("t").AsDouble();
            if (age > LineSeconds) label.QueueFree();
            else label.Modulate = new Color(1, 1, 1, (float)Math.Clamp((LineSeconds - age) / FadeSeconds, 0, 1));
        }
    }

    // ---------------------------------------------------------------- input

    private void OnInputKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key) return;
        if (key.Keycode == Key.Escape)
        {
            Close();
            _input.AcceptEvent();
        }
        else if (key.Keycode == Key.Tab)
        {
            CycleChannel(key.ShiftPressed ? -1 : 1);
            _input.AcceptEvent();
        }
    }

    private void Submit(string text)
    {
        var line = text.Trim();
        if (line.Length > 0 && !TrySlashCommand(line)) Send(_channel, SelectedTarget(), line);
        Close();
    }

    private bool TrySlashCommand(string line)
    {
        if (!line.StartsWith('/')) return false;
        var space = line.IndexOf(' ');
        var command = (space < 0 ? line : line[..space]).ToLowerInvariant();
        var rest = space < 0 ? "" : line[(space + 1)..].Trim();
        switch (command)
        {
            case "/a" or "/all":
                Send(ChatChannel.All, 0, rest);
                return true;
            case "/t" or "/team":
                Send(ChatChannel.Team, 0, rest);
                return true;
            case "/r" or "/reply":
                if (_lastWhisperFrom == 0) Local("Nobody has whispered to you yet.");
                else Send(ChatChannel.Private, _lastWhisperFrom, rest);
                return true;
            case "/w" or "/whisper" or "/msg":
                var match = OtherHumans()
                    .Where(p => rest.StartsWith(p.Name, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(p => p.Name.Length).FirstOrDefault();
                if (match is null)
                {
                    Local($"No player found. Use /w <name> <message>. Players: {string.Join(", ", OtherHumans().Select(p => p.Name))}");
                    return true;
                }
                Send(ChatChannel.Private, match.Id, rest[match.Name.Length..].Trim());
                return true;
            case "/help" or "/?":
                Local("Enter: send   Tab: switch channel   /a all   /t team   /w name: whisper   /r reply   Esc: close");
                return true;
            default:
                return false;
        }
    }

    private void Send(ChatChannel channel, int target, string text)
    {
        if (text.Trim().Length == 0) return;
        if (channel == ChatChannel.Team && Teammates().Count == 0)
        {
            Local("You have no teammates in this match. Use All or a private message.");
            return;
        }
        if (channel == ChatChannel.Private && target == 0)
        {
            Local("Choose a player for the private message.");
            return;
        }
        if (!_driver.SendChat(channel, target, text)) Local("Not connected: the message was not sent.");
    }

    // ---------------------------------------------------------------- channels

    private void CycleChannel(int step = 1)
    {
        var options = new List<ChatChannel> { ChatChannel.All };
        if (Teammates().Count > 0) options.Add(ChatChannel.Team);
        if (OtherHumans().Count > 0) options.Add(ChatChannel.Private);
        var i = options.IndexOf(_channel);
        _channel = options[((i < 0 ? 0 : i) + step + options.Count) % options.Count];
        SyncChannel();
    }

    private void SyncChannel()
    {
        if (_channel == ChatChannel.Team && Teammates().Count == 0) _channel = ChatChannel.All;
        if (_channel == ChatChannel.Private && OtherHumans().Count == 0) _channel = ChatChannel.All;
        _target.Visible = _channel == ChatChannel.Private;
        (_channelButton.Text, var color) = _channel switch
        {
            ChatChannel.Team => ("Team", TeamColor),
            ChatChannel.Private => ("To:", PrivateColor),
            _ => ("All", Palette.UiText),
        };
        _channelButton.AddThemeColorOverride("font_color", color);
        _channelButton.TooltipText = Teammates().Count == 0
            ? "Tab: switch between All and private messages (you have no teammates)"
            : "Tab: switch between All, Team and private messages";
    }

    private void RefreshTargets()
    {
        var selected = SelectedTarget();
        _target.Clear();
        foreach (var p in OtherHumans())
        {
            _target.AddItem(p.Name, p.Id);
            if (p.Id == selected) _target.Select(_target.ItemCount - 1);
        }
    }

    private int SelectedTarget() => _target.ItemCount == 0 || _target.Selected < 0 ? 0 : _target.GetItemId(_target.Selected);

    private void WhisperTo(int playerId)
    {
        RefreshTargets();
        for (var i = 0; i < _target.ItemCount; i++)
            if (_target.GetItemId(i) == playerId) _target.Select(i);
        _channel = ChatChannel.Private;
        SyncChannel();
    }

    private List<PlayerState> OtherHumans() => _driver.Sim.State.Players.Values
        .Where(p => p.Kind == PlayerKind.Human && p.Id != _driver.LocalPlayerId).OrderBy(p => p.Id).ToList();

    private List<PlayerState> Teammates()
    {
        var me = _driver.Sim.State.Players.GetValueOrDefault(_driver.LocalPlayerId);
        return me is null ? [] : OtherHumans().Where(p => p.Team == me.Team).ToList();
    }

    // ---------------------------------------------------------------- players

    private void RefreshPlayers()
    {
        foreach (var child in _players.GetChildren()) child.QueueFree();
        var presence = _driver.Presence.ToDictionary(e => e.PlayerId);
        foreach (var p in _driver.Sim.State.Players.Values.Where(p => p.Kind == PlayerKind.Human).OrderBy(p => p.Id))
        {
            var entry = presence.GetValueOrDefault(p.Id);
            var (status, statusColor) = entry?.State switch
            {
                PresenceState.Connected => (p.Id == _driver.LocalPlayerId ? "you" : entry.RttMs > 0 ? $"{entry.RttMs} ms" : "online", Palette.UiGood),
                PresenceState.Reconnecting => (_driver.HoldingForReconnect ? $"reconnecting {Countdown()}" : "reconnecting", new Color(1f, 0.8f, 0.35f)),
                PresenceState.Left => ("left", Palette.UiTextDim),
                PresenceState.Away => ("away", Palette.UiTextDim),
                _ => (p.Id == _driver.LocalPlayerId ? "you" : "", Palette.UiTextDim),
            };
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
            row.AddThemeConstantOverride("separation", 4);
            var dot = UiTheme.Label("●", 13, statusColor);
            var name = UiTheme.Label(p.Name, 14, Color.FromHtml(p.Color));
            var state = UiTheme.Label(status, 12, Palette.UiTextDim);
            row.AddChild(dot);
            row.AddChild(name);
            row.AddChild(state);
            if (p.Id != _driver.LocalPlayerId)
            {
                row.TooltipText = $"Click to whisper to {p.Name}";
                var id = p.Id;
                row.GuiInput += e =>
                {
                    if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                    {
                        WhisperTo(id);
                        _input.GrabFocus();
                    }
                };
            }
            _players.AddChild(row);
        }
        foreach (var watcher in presence.Values.Where(e => e.PlayerId >= ProtocolConstants.MemberIdBase).OrderBy(e => e.PlayerId))
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 4);
            row.AddChild(UiTheme.Label("●", 13, Palette.UiTextDim));
            row.AddChild(UiTheme.Label(watcher.Name, 14, Palette.UiText));
            row.AddChild(UiTheme.Label(watcher.PlayerId == _driver.LocalChatId ? "spectator, you" : "spectator", 12, Palette.UiTextDim));
            _players.AddChild(row);
        }
    }

    private string Countdown()
    {
        var s = _driver.HoldSecondsRemaining;
        return s <= 0 ? "" : $"{s / 60}:{s % 60:00}";
    }

    // ---------------------------------------------------------------- lines

    private void OnChat(ChatMessage message)
    {
        var players = _driver.Sim.State.Players;
        string NameOf(int id) => players.GetValueOrDefault(id)?.Name
            ?? (id >= ProtocolConstants.MemberIdBase ? $"{_driver.Presence.FirstOrDefault(e => e.PlayerId == id)?.Name ?? "Someone"} (spectator)" : $"Player {id}");
        string ColorOf(int id) => players.GetValueOrDefault(id)?.Color ?? "#FFFFFF";
        var text = Escape(message.Text);
        string bbcode;
        if (message.SenderPlayerId == 0)
        {
            bbcode = $"[color=#{SystemColor.ToHtml(false)}]• {text}[/color]";
        }
        else
        {
            var name = $"[color={ColorOf(message.SenderPlayerId)}]{Escape(NameOf(message.SenderPlayerId))}[/color]";
            bbcode = message.Channel switch
            {
                ChatChannel.Team => $"[color=#{TeamColor.ToHtml(false)}][lb]Team[rb][/color] {name}: {text}",
                ChatChannel.Private when message.SenderPlayerId == _driver.LocalChatId =>
                    $"[color=#{PrivateColor.ToHtml(false)}][lb]To {Escape(NameOf(message.TargetPlayerId))}[rb][/color] {text}",
                ChatChannel.Private => $"[color=#{PrivateColor.ToHtml(false)}][lb]From[rb][/color] {name}: {text}",
                _ => $"{name}: {text}",
            };
            if (message.Channel == ChatChannel.Private && message.SenderPlayerId != _driver.LocalChatId)
                _lastWhisperFrom = message.SenderPlayerId;
        }
        if (message.SenderPlayerId != _driver.LocalChatId) SoundFx.Play(Sfx.Click);
        AddLine(bbcode);
    }

    private void Local(string text) => AddLine($"[color=#{SystemColor.ToHtml(false)}]• {Escape(text)}[/color]");

    private void AddLine(string bbcode)
    {
        _history.Add(new Line(bbcode, _now));
        if (_history.Count > MaxHistory)
        {
            _history.RemoveAt(0);
            if (_log.GetChildCount() > 0) _log.GetChild(0).QueueFree();
        }
        _log.AddChild(MakeLabel(bbcode));
        var recent = MakeLabel(bbcode);
        recent.SetMeta("t", _now);
        recent.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.9f));
        recent.AddThemeConstantOverride("outline_size", 4);
        _recent.AddChild(recent);
        while (_recent.GetChildCount() > 8) _recent.GetChild(0).Free();
        if (_open) ScrollToEnd();
    }

    private static RichTextLabel MakeLabel(string bbcode) => new()
    {
        BbcodeEnabled = true,
        Text = bbcode,
        FitContent = true,
        ScrollActive = false,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(Width - 24, 0),
        MouseFilter = MouseFilterEnum.Ignore,
        SelectionEnabled = false,
    };

    private void ScrollToEnd() => Callable.From(() => _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue).CallDeferred();

    /// <summary>Player text must never become markup.</summary>
    private static string Escape(string text) => text.Replace("[", "[lb]");
}

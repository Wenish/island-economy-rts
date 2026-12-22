using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Networking;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.UI;

/// <summary>DD-078 multiplayer chat (frame O05), bottom left where the selection panel sits. Closed: new lines show
/// for a few seconds and fade. Open (Enter): 460 px panel with the tabs All, Team and Private, the history with the
/// newest line next to the input, system lines grey with the game time, private lines blue, and the input with its
/// channel tag ("To All") and a character counter near the 200 limit. New lines only follow the bottom while the
/// player is at the bottom, otherwise a "3 new messages" button appears. Enter sends and closes, Esc closes, Tab
/// switches the channel. Shortcuts: <c>/a</c> all, <c>/t</c> team, <c>/w name</c> whisper, <c>/r</c> reply.</summary>
public sealed partial class ChatPanel : VBoxContainer
{
    private const int MaxHistory = 200;
    private const double LineSeconds = 10;
    private const double FadeSeconds = 2;
    private const float Width = 460;
    private const int CounterFrom = 150;

    private sealed record Line(int Sender, ChatChannel Channel, int Target, string Text, long Tick, bool System);

    private SimDriver _driver = null!;
    private readonly List<Line> _history = [];
    private PanelContainer _frame = null!;
    private TabStrip _tabs = null!;
    private ScrollRegion _log = null!;
    private KitButton _newLines = null!;
    private VBoxContainer _recent = null!;
    private PanelContainer _inputBox = null!;
    private KitButton _channelChip = null!;
    private LineEdit _input = null!;
    private Label _counter = null!;
    private Label _hint = null!;
    private ChatChannel _channel = ChatChannel.All;
    private int _target;
    private int _lastWhisperFrom;
    private int _unseen;
    private double _now;
    private bool _open;

    public bool IsOpen => _open;

    /// <summary>Raised when the chat opens (true) or closes (false). The HUD hides the selection panel while open.</summary>
    public event Action<bool>? OpenChanged;

    public void Initialize(SimDriver driver)
    {
        _driver = driver;
        Visible = driver.IsNetworked;
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = AnchorRight = 0;
        AnchorTop = AnchorBottom = 1;
        OffsetLeft = 16;
        OffsetRight = 16 + Width;
        OffsetBottom = -96;
        OffsetTop = -96;
        GrowVertical = GrowDirection.Begin;
        Alignment = AlignmentMode.End;
        AddThemeConstantOverride("separation", 4);

        _recent = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _recent.AddThemeConstantOverride("separation", 2);
        AddChild(_recent);
        _hint = Ui.Text("Press Enter to reply", TextStyle.Caption, UiTokens.Text2);
        _hint.MouseFilter = MouseFilterEnum.Ignore;
        _hint.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        _hint.AddThemeConstantOverride("outline_size", 4);
        _hint.Visible = false;
        AddChild(_hint);

        _frame = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(Width, 381), MouseFilter = MouseFilterEnum.Stop };
        _frame.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.96f), UiTokens.Line, 1, UiTokens.RadiusPanel));
        AddChild(_frame);
        var col = Ui.VBox(0);
        _frame.AddChild(col);

        var head = Ui.HBox(8);
        _tabs = new TabStrip(["All", "Team", "Private"], 0) { SizeFlagsVertical = SizeFlags.ShrinkEnd };
        _tabs.ShowDivider = false;
        _tabs.TabChanged += i => SetChannel(i switch { 1 => ChatChannel.Team, 2 => ChatChannel.Private, _ => ChatChannel.All }, true);
        head.AddChild(_tabs);
        head.AddChild(Ui.Spacer());
        var enter = Ui.Text("Enter", TextStyle.Caption, UiTokens.Text3);
        enter.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        enter.TooltipText = "Enter sends the message, Esc closes the chat";
        head.AddChild(enter);
        var close = Ui.IconBtn("close", "Close chat", Close, "Esc", bare: true, iconSize: 20);
        close.FocusMode = FocusModeEnum.None;
        close.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(close);
        col.AddChild(Ui.Pad(head, 16, 6, 12, 0));
        col.AddChild(Ui.Divider());

        var logArea = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        col.AddChild(logArea);
        _log = new ScrollRegion(UiTokens.S8);
        logArea.AddChild(_log);
        _log.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _log.OffsetLeft = 16;
        _log.OffsetRight = -10;
        _log.OffsetTop = 12;
        _log.OffsetBottom = -4;
        _log.GetVScrollBar().ValueChanged += _ => { if (_log.IsAtBottom) HideNewLines(); };
        _newLines = Ui.Btn("", ButtonKind.Secondary, () => { _log.ScrollToBottom(); HideNewLines(); }, size: ButtonSize.Compact);
        _newLines.Visible = false;
        _newLines.FocusMode = FocusModeEnum.None;
        logArea.AddChild(_newLines);
        _newLines.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom, LayoutPresetMode.KeepSize);
        _newLines.GrowHorizontal = GrowDirection.Both;
        _newLines.GrowVertical = GrowDirection.Begin;
        _newLines.OffsetBottom = -8;

        _inputBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 48) };
        _inputBox.AddThemeStyleboxOverride("panel", InputStyle(false));
        var inputRow = Ui.HBox(10);
        _inputBox.AddChild(inputRow);
        _channelChip = Ui.Btn("To All", ButtonKind.Secondary, () => { CycleChannel(1); _input.GrabFocus(); }, size: ButtonSize.Compact);
        _channelChip.FocusMode = FocusModeEnum.None;
        _channelChip.CustomMinimumSize = new Vector2(64, 32);
        _channelChip.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _channelChip.AddThemeFontOverride("font", UiFonts.Bold);
        _channelChip.AddThemeFontSizeOverride("font_size", 13);
        _channelChip.Ellipsis = true;
        inputRow.AddChild(_channelChip);
        _input = new LineEdit
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MaxLength = ProtocolConstants.MaxChatChars,
            PlaceholderText = "Write a message",
            ContextMenuEnabled = false,
            Flat = true,
        };
        _input.AddThemeStyleboxOverride("normal", UiStyles.Empty());
        _input.AddThemeStyleboxOverride("focus", UiStyles.Empty());
        _input.AddThemeFontOverride("font", UiFonts.Regular);
        _input.AddThemeFontSizeOverride("font_size", 15);
        _input.TextSubmitted += Submit;
        _input.TextChanged += _ => UpdateCounter();
        _input.GuiInput += OnInputKey;
        _input.FocusEntered += () => _inputBox.AddThemeStyleboxOverride("panel", InputStyle(true));
        _input.FocusExited += () => _inputBox.AddThemeStyleboxOverride("panel", InputStyle(false));
        inputRow.AddChild(_input);
        _counter = Ui.Text("", TextStyle.Caption, UiTokens.Text3);
        _counter.AddThemeFontOverride("font", UiFonts.RegularTabular);
        _counter.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        inputRow.AddChild(_counter);
        col.AddChild(Ui.Pad(_inputBox, 12, 8, 12, 12));

        _driver.ChatReceived += OnChat;
        SyncChannel();
        UpdateCounter();
    }

    private static StyleBoxFlat InputStyle(bool focused) =>
        UiStyles.Box(UiTokens.Surface2, focused ? UiTokens.Focus : UiTokens.LineStrong, focused ? 2 : 1, UiTokens.RadiusCard, 6, 6);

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
        if (_open) return;
        _open = true;
        _frame.Visible = true;
        _recent.Visible = false;
        _hint.Visible = false;
        SyncChannel();
        Rebuild();
        _input.GrabFocus();
        OpenChanged?.Invoke(true);
    }

    public void Close()
    {
        if (!_open) return;
        _open = false;
        _frame.Visible = false;
        _recent.Visible = true;
        _input.Text = "";
        _input.ReleaseFocus();
        UpdateCounter();
        OpenChanged?.Invoke(false);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _now += delta;
        if (_open) return;
        var any = false;
        foreach (var child in _recent.GetChildren())
        {
            if (child is not Control line || !line.HasMeta("t")) continue;
            var age = _now - line.GetMeta("t").AsDouble();
            if (age > LineSeconds) line.QueueFree();
            else
            {
                any = true;
                line.Modulate = new Color(1, 1, 1, (float)Math.Clamp((LineSeconds - age) / FadeSeconds, 0, 1));
            }
        }
        _hint.Visible = any;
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

    private void UpdateCounter()
    {
        var n = _input.Text.Length;
        _counter.Visible = n > 0;
        _counter.Text = $"{n} / {ProtocolConstants.MaxChatChars}";
        Ui.Tint(_counter, n >= ProtocolConstants.MaxChatChars ? UiTokens.DangerText : n >= CounterFrom ? UiTokens.Warning : UiTokens.Text3);
    }

    private void Submit(string text)
    {
        var line = text.Trim();
        if (line.Length > 0 && !TrySlashCommand(line)) Send(_channel, _target, line);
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
                if (_lastWhisperFrom == 0) Local("Nobody has written to you privately yet.");
                else Send(ChatChannel.Private, _lastWhisperFrom, rest);
                return true;
            case "/w" or "/whisper" or "/msg":
                var match = OtherHumans()
                    .Where(p => rest.StartsWith(p.Name, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(p => p.Name.Length).FirstOrDefault();
                if (match is null)
                {
                    Local($"No player with that name. Write /w and the name, then the message. Players are {string.Join(", ", OtherHumans().Select(p => p.Name))}.");
                    return true;
                }
                Send(ChatChannel.Private, match.Id, rest[match.Name.Length..].Trim());
                return true;
            case "/help" or "/?":
                Local("Enter sends. Tab switches the channel. /a writes to all, /t to your team, /w name privately, /r replies. Esc closes.");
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
            Local("You have no teammates in this match. Write to all or privately.");
            return;
        }
        if (channel == ChatChannel.Private && target == 0)
        {
            Local("Choose a player for the private message.");
            return;
        }
        if (!_driver.SendChat(channel, target, text)) Local("Not connected. The message was not sent.");
    }

    // ---------------------------------------------------------------- channels

    private List<(ChatChannel Channel, int Target)> ChannelOptions()
    {
        var options = new List<(ChatChannel, int)> { (ChatChannel.All, 0) };
        if (Teammates().Count > 0) options.Add((ChatChannel.Team, 0));
        foreach (var p in OtherHumans()) options.Add((ChatChannel.Private, p.Id));
        return options;
    }

    private void CycleChannel(int step)
    {
        var options = ChannelOptions();
        var i = options.IndexOf((_channel, _channel == ChatChannel.Private ? _target : 0));
        var next = options[((i < 0 ? 0 : i) + step + options.Count) % options.Count];
        _channel = next.Channel;
        _target = next.Target;
        SyncChannel();
        SyncTab();
    }

    /// <summary>A tab click filters the history and sets where the next message goes.</summary>
    private void SetChannel(ChatChannel channel, bool fromTab)
    {
        _channel = channel;
        if (channel == ChatChannel.Private && (_target == 0 || OtherHumans().All(p => p.Id != _target)))
            _target = _lastWhisperFrom != 0 ? _lastWhisperFrom : OtherHumans().FirstOrDefault()?.Id ?? 0;
        SyncChannel();
        if (!fromTab) SyncTab();
        Rebuild();
        if (_open) _input.GrabFocus();
    }

    private void SyncTab()
    {
        var tab = _channel switch { ChatChannel.Team => 1, ChatChannel.Private => 2, _ => 0 };
        if (_tabs.Selected == tab) return;
        _tabs.Selected = tab;
        Rebuild();
    }

    private void SyncChannel()
    {
        var team = Teammates().Count > 0;
        var others = OtherHumans();
        if (_tabs.Tabs.Count >= 3)
        {
            _tabs.Tabs[1].DisabledReason = team ? null : "You have no teammates in this match.";
            _tabs.Tabs[2].DisabledReason = others.Count > 0 ? null : "No other player to write to.";
        }
        if (_channel == ChatChannel.Team && !team) _channel = ChatChannel.All;
        if (_channel == ChatChannel.Private && others.Count == 0) _channel = ChatChannel.All;
        var name = others.FirstOrDefault(p => p.Id == _target)?.Name;
        var (text, color) = _channel switch
        {
            ChatChannel.Team => ("To Team", UiTokens.Success),
            ChatChannel.Private => ($"To {name ?? "player"}", UiTokens.Focus),
            _ => ("To All", UiTokens.Text2),
        };
        _channelChip.Text = text;
        _channelChip.AddThemeColorOverride("font_color", color);
        _channelChip.AddThemeColorOverride("font_hover_color", color);
        _channelChip.Tip = new TooltipSpec("Channel", "Tab or a click switches between all players, your team and private messages.", null, "Tab");
    }

    private List<PlayerState> OtherHumans() => _driver.Sim.State.Players.Values
        .Where(p => p.Kind == PlayerKind.Human && p.Id != _driver.LocalPlayerId).OrderBy(p => p.Id).ToList();

    private List<PlayerState> Teammates()
    {
        var me = _driver.Sim.State.Players.GetValueOrDefault(_driver.LocalPlayerId);
        return me is null || me.Team <= 0 ? [] : OtherHumans().Where(p => p.Team == me.Team).ToList();
    }

    // ---------------------------------------------------------------- lines

    private void OnChat(ChatMessage message)
    {
        if (message.Channel == ChatChannel.Private && message.SenderPlayerId != _driver.LocalChatId && message.SenderPlayerId != 0)
            _lastWhisperFrom = message.SenderPlayerId;
        if (message.SenderPlayerId != _driver.LocalChatId) SoundFx.Play(Sfx.Click);
        AddLine(new Line(message.SenderPlayerId, message.Channel, message.TargetPlayerId, message.Text, _driver.Sim.CurrentTick, message.SenderPlayerId == 0));
    }

    private void Local(string text) => AddLine(new Line(0, ChatChannel.All, 0, text, _driver.Sim.CurrentTick, true));

    private bool Shows(Line line) => _tabs.Selected switch
    {
        1 => line.System || line.Channel == ChatChannel.Team,
        2 => line.System || line.Channel == ChatChannel.Private,
        _ => true,
    };

    private void AddLine(Line line)
    {
        _history.Add(line);
        if (_history.Count > MaxHistory)
        {
            _history.RemoveAt(0);
            if (_log.Content.GetChildCount() > MaxHistory) _log.Content.GetChild(0).QueueFree();
        }
        if (_open && Shows(line))
        {
            var follow = _log.IsAtBottom;
            _log.Content.AddChild(MakeLine(line));
            if (follow) _log.ScrollToBottom();
            else ShowNewLines(1);
        }
        else if (!_open) _log.Content.AddChild(MakeLine(line));
        var recent = MakeLine(line, outline: true);
        recent.SetMeta("t", _now);
        _recent.AddChild(recent);
        while (_recent.GetChildCount() > 6) _recent.GetChild(0).Free();
    }

    private void ShowNewLines(int added)
    {
        _unseen += added;
        _newLines.Text = _unseen == 1 ? "1 new message" : $"{_unseen} new messages";
        _newLines.Visible = true;
    }

    private void HideNewLines()
    {
        _unseen = 0;
        _newLines.Visible = false;
    }

    private void Rebuild()
    {
        if (_log is null) return;
        _log.Clear();
        foreach (var line in _history)
            if (Shows(line)) _log.Content.AddChild(MakeLine(line));
        HideNewLines();
        _log.ScrollToBottom();
    }

    private string NameOf(int id) => _driver.Sim.State.Players.GetValueOrDefault(id)?.Name
        ?? (id >= ProtocolConstants.MemberIdBase ? $"{_driver.Presence.FirstOrDefault(e => e.PlayerId == id)?.Name ?? "Someone"} (watching)" : $"Player {id}");

    private Color ColorOf(int id) => _driver.Sim.State.Players.GetValueOrDefault(id) is { } p ? Palette.FromHex(p.Color) : UiTokens.Text2;

    private Control MakeLine(Line line, bool outline = false)
    {
        Control result;
        if (line.System)
        {
            var row = Ui.HBox(8);
            var text = Ui.Paragraph(line.Text, TextStyle.Small, outline ? UiTokens.Text2 : UiTokens.Text3);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(text);
            var time = Ui.Text(Clock(line.Tick), TextStyle.Small, UiTokens.Text3);
            time.AddThemeFontOverride("font", UiFonts.RegularTabular);
            time.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(time);
            result = row;
        }
        else if (line.Channel == ChatChannel.Private)
        {
            var mine = line.Sender == _driver.LocalChatId;
            var col = Ui.VBox(1);
            var head = Ui.Text(mine ? $"You to {NameOf(line.Target)}" : $"{NameOf(line.Sender)} to you", TextStyle.SmallStrong, UiTokens.Focus);
            head.AddThemeFontOverride("font", UiFonts.Bold);
            col.AddChild(head);
            col.AddChild(Ui.Paragraph(line.Text, TextStyle.Secondary, UiTokens.Text));
            if (!mine) Clickable(col, line.Sender);
            result = col;
        }
        else
        {
            var label = new RichTextLabel
            {
                BbcodeEnabled = true,
                FitContent = true,
                ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
                SelectionEnabled = false,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            label.AddThemeFontOverride("normal_font", UiFonts.Regular);
            label.AddThemeFontOverride("bold_font", UiFonts.Bold);
            label.AddThemeFontSizeOverride("normal_font_size", 14);
            label.AddThemeFontSizeOverride("bold_font_size", 14);
            label.AddThemeColorOverride("default_color", UiTokens.Text);
            var tag = line.Channel == ChatChannel.Team ? $"[color=#{UiTokens.Success.ToHtml(false)}]Team[/color]  " : "";
            label.Text = $"{tag}[b][color=#{ColorOf(line.Sender).ToHtml(false)}]{Escape(NameOf(line.Sender))}[/color][/b]   {Escape(line.Text)}";
            if (line.Sender != _driver.LocalChatId) Clickable(label, line.Sender);
            result = label;
        }
        if (outline)
        {
            var back = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Width, 0) };
            back.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Bg, 0.72f), null, 0, UiTokens.RadiusInput, 10, 4));
            back.AddChild(result);
            SetIgnore(result);
            return back;
        }
        return result;
    }

    private static void SetIgnore(Control c)
    {
        c.MouseFilter = MouseFilterEnum.Ignore;
        foreach (var child in c.GetChildren()) if (child is Control cc) SetIgnore(cc);
    }

    /// <summary>Click on a line from another player: reply privately.</summary>
    private void Clickable(Control c, int playerId)
    {
        if (_driver.Sim.State.Players.GetValueOrDefault(playerId) is not { Kind: PlayerKind.Human }) return;
        c.MouseFilter = MouseFilterEnum.Stop;
        c.MouseDefaultCursorShape = CursorShape.PointingHand;
        c.TooltipText = $"Click to write to {NameOf(playerId)} privately";
        c.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            _channel = ChatChannel.Private;
            _target = playerId;
            SyncChannel();
            _input.GrabFocus();
        };
    }

    private static string Clock(long tick)
    {
        var s = (long)SimTime.TicksToSeconds(tick);
        return $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
    }

    /// <summary>Player text must never become markup.</summary>
    private static string Escape(string text) => text.Replace("[", "[lb]");

    // ---------------------------------------------------------------- dev screenshots

    /// <summary>Dev screenshots: shows the chat in a local match with sample lines.</summary>
    internal void Preview(IEnumerable<(int Sender, ChatChannel Channel, int Target, string Text)> lines, string draft)
    {
        Visible = true;
        foreach (var (sender, channel, target, text) in lines)
            AddLine(new Line(sender, channel, target, text, _driver.Sim.CurrentTick, sender == 0));
        Open();
        _input.Text = draft;
        _input.CaretColumn = draft.Length;
        UpdateCounter();
    }

    /// <summary>Dev screenshots: closes and hides the preview again.</summary>
    internal void HidePreview()
    {
        Close();
        Visible = _driver.IsNetworked;
    }
}

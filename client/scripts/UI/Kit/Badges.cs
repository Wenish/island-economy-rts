using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Keycap: the hotkey wherever the action appears (tooltips, buttons, rows). 20 px high, bg fill,
/// lineStrong outline, r3, Source Sans 3 Bold 11 in text2.</summary>
public sealed partial class Keycap : PanelContainer
{
    private readonly Label _label;

    /// <summary>Creates a keycap showing <paramref name="key"/> ("Esc", "B", "F5", "Enter").</summary>
    public Keycap(string key)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Bg, UiTokens.LineStrong, 1, 3, 5, 1));
        CustomMinimumSize = new Vector2(20, 20);
        _label = new Label { Text = key, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Ui.Style(_label, TextStyle.Keycap);
        AddChild(_label);
    }

    /// <summary>The key text.</summary>
    public string Key { get => _label.Text; set => _label.Text = value; }
}

/// <summary>Pill: a status in one or two words (Friendly, Waits for Wool, Urgent, Ready, Host). Rounded r11,
/// tone ground and tone text, Bold 12. Colour never stands alone, the word carries the meaning.</summary>
public sealed partial class Pill : PanelContainer
{
    private readonly Label _label;
    private TextureRect? _icon;
    private Tone _tone;

    /// <summary>Creates a pill. <paramref name="height"/> 22 (default) or 24 (lobby status).</summary>
    public Pill(string text, Tone tone = Tone.Neutral, int height = 22, string? icon = null)
    {
        MouseFilter = MouseFilterEnum.Pass;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        CustomMinimumSize = new Vector2(0, height);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 4);
        AddChild(row);
        if (icon is not null)
        {
            _icon = Ui.Icon(icon, 14);
            row.AddChild(_icon);
        }
        _label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        Ui.Style(_label, TextStyle.Pill);
        row.AddChild(_label);
        Tone = tone;
    }

    /// <summary>Pill text.</summary>
    public string Text { get => _label.Text; set => _label.Text = value; }

    /// <summary>Tone (ground and text colour).</summary>
    public Tone Tone
    {
        get => _tone;
        set
        {
            _tone = value;
            var h = (int)CustomMinimumSize.Y;
            AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.ToneFill(value), null, 0, h / 2, 10, 0));
            _label.AddThemeColorOverride("font_color", UiTokens.ToneText(value));
            if (_icon is not null) _icon.SelfModulate = UiTokens.ToneText(value);
        }
    }

    /// <summary>Optional tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }
    private TooltipSpec? _tip;

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);
}

/// <summary>16 px "i" circle that opens a mechanic tooltip (rules, settings). Focusable so keyboard users reach it.</summary>
public sealed partial class InfoDot : Control
{
    private readonly TooltipSpec _tip;

    /// <summary>Creates the trigger for <paramref name="tip"/>.</summary>
    public InfoDot(TooltipSpec tip)
    {
        _tip = tip;
        TooltipText = tip.PlainText;
        CustomMinimumSize = new Vector2(16, 16);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Help;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var c = Size / 2;
        DrawArc(c, 7.5f, 0, Mathf.Tau, 32, HasFocus() ? UiTokens.Focus : UiTokens.Text3, 1f, true);
        var font = UiFonts.Bold;
        var s = font.GetStringSize("i", HorizontalAlignment.Left, -1, 11);
        DrawString(font, new Vector2(c.X - s.X / 2, c.Y + font.GetAscent(11) / 2 - 1), "i", HorizontalAlignment.Left, -1, 11, UiTokens.Text3);
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => RichTooltip.Build(_tip);
}

/// <summary>State of a <see cref="StepIndicator"/>.</summary>
public enum StepState
{
    /// <summary>Not started yet (empty ring).</summary>
    Pending,
    /// <summary>Running (ring with rotating arc).</summary>
    Active,
    /// <summary>Done (green disc with check).</summary>
    Done,
    /// <summary>Failed (red disc with "!").</summary>
    Failed,
}

/// <summary>20 px step marker for progress lists (Connecting dialog: Reach host, Check version, Enter lobby).</summary>
public sealed partial class StepIndicator : Control
{
    private StepState _state;
    private float _spin;

    /// <summary>Creates a step marker.</summary>
    public StepIndicator(StepState state = StepState.Pending)
    {
        _state = state;
        CustomMinimumSize = new Vector2(20, 20);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>Current state.</summary>
    public StepState State { get => _state; set { _state = value; QueueRedraw(); } }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_state != StepState.Active) return;
        _spin = (_spin + (float)delta * 5f) % Mathf.Tau;
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var c = Size / 2;
        switch (_state)
        {
            case StepState.Done:
                DrawCircle(c, 10, UiTokens.Success, true, -1, true);
                DrawPolyline(new[] { c + new Vector2(-4.5f, 0), c + new Vector2(-1.5f, 3), c + new Vector2(4.5f, -3) }, UiTokens.Bg, 2, true);
                break;
            case StepState.Failed:
                DrawCircle(c, 10, UiTokens.Danger, true, -1, true);
                DrawLine(c + new Vector2(0, -5), c + new Vector2(0, 1.5f), UiTokens.Bg, 2.2f, true);
                DrawCircle(c + new Vector2(0, 4.5f), 1.3f, UiTokens.Bg, true, -1, true);
                break;
            case StepState.Active:
                DrawArc(c, 9, 0, Mathf.Tau, 32, UiTokens.LineStrong, 2, true);
                DrawArc(c, 5, _spin, _spin + Mathf.Pi * 1.4f, 16, UiTokens.Text, 2.5f, true);
                break;
            default:
                DrawArc(c, 9, 0, Mathf.Tau, 32, UiTokens.LineStrong, 2, true);
                break;
        }
    }
}

/// <summary>Thin progress / fill bar (4 px default): goods cells, cycle progress, health, unlock progress.</summary>
public sealed partial class ThinBar : Control
{
    private float _value;
    private Color _fill = UiTokens.BarNeutral;
    private Color _track = UiTokens.Bg;

    /// <summary>Creates a bar of <paramref name="height"/> px. Width comes from the layout (or CustomMinimumSize.X).</summary>
    public ThinBar(float value = 0, Color? fill = null, int height = 4)
    {
        _value = Math.Clamp(value, 0, 1);
        if (fill is { } f) _fill = f;
        CustomMinimumSize = new Vector2(0, height);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>Fill fraction 0..1.</summary>
    public float Value { get => _value; set { _value = Math.Clamp(value, 0, 1); QueueRedraw(); } }

    /// <summary>Fill colour (state colour of the value).</summary>
    public Color Fill { get => _fill; set { _fill = value; QueueRedraw(); } }

    /// <summary>Track colour (default bg).</summary>
    public Color Track { get => _track; set { _track = value; QueueRedraw(); } }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var r = Size.Y / 2;
        DrawStyleBox(UiStyles.Box(_track, null, 0, (int)r), new Rect2(Vector2.Zero, Size));
        if (_value <= 0) return;
        var w = Math.Max(Size.Y, Size.X * _value);
        DrawStyleBox(UiStyles.Box(_fill, null, 0, (int)r), new Rect2(0, 0, w, Size.Y));
    }
}

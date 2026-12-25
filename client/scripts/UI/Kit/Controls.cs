using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Named scroll region (rule 9): vertical only, 6 px bar visible while content overflows. Add children to
/// <see cref="Content"/>. Pages never scroll, only regions like this inside panels.</summary>
public sealed partial class ScrollRegion : ScrollContainer
{
    /// <summary>The scrolling column.</summary>
    public VBoxContainer Content { get; }

    /// <summary>Creates a region; <paramref name="gap"/> is the row separation.</summary>
    public ScrollRegion(int gap = 4)
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        VerticalScrollMode = ScrollMode.Auto;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        FollowFocus = true;
        Content = Ui.VBox(gap);
        Content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(Content);
    }

    /// <summary>True when the view shows the last line (chat follows new lines only then).</summary>
    public bool IsAtBottom
    {
        get
        {
            var bar = GetVScrollBar();
            return bar.Value + bar.Page >= bar.MaxValue - 4;
        }
    }

    /// <summary>Scrolls to the end after the next layout pass.</summary>
    public void ScrollToBottom() => Callable.From(() => ScrollVertical = (int)GetVScrollBar().MaxValue).CallDeferred();

    /// <summary>Removes all rows.</summary>
    public void Clear()
    {
        foreach (var c in Content.GetChildren()) { Content.RemoveChild(c); c.QueueFree(); }
    }
}

/// <summary>Scrolls once to each control the beginner guide marks (DD-130), so the player can scroll away again.</summary>
internal sealed class RevealOnce
{
    private ulong _control, _since;
    private bool _done;

    /// <summary><paramref name="control"/> while it is in view, else null. A new control has its place only after the next layout pass.</summary>
    public Control? In(ScrollContainer scroll, Control control)
    {
        if (_control != control.GetInstanceId()) (_control, _since, _done) = (control.GetInstanceId(), Engine.GetProcessFrames(), false);
        if (!_done)
        {
            if (Engine.GetProcessFrames() < _since + 2) return null;
            _done = true;
            scroll.EnsureControlVisible(control);
        }
        return scroll.GetGlobalRect().Grow(4).Encloses(control.GetGlobalRect()) ? control : null;
    }
}

/// <summary>Segmented control (Continuous / Skirmish, 1x 2x 4x): input well with toggle segments, one selected.</summary>
public sealed partial class SegmentedControl : PanelContainer
{
    private readonly HBoxContainer _row;
    private readonly ButtonGroup _group = new();
    private readonly List<KitButton> _segments = new();

    /// <summary>Raised when the player picks another segment (index).</summary>
    public event Action<int>? SelectionChanged;

    /// <summary>Creates the control. <paramref name="segmentWidth"/> 0 = equal share of the available width.</summary>
    public SegmentedControl(IEnumerable<string> labels, int selected = 0, int segmentWidth = 0, int height = UiTokens.InputHeight)
    {
        ThemeTypeVariation = UiTheme.InsetPanel;
        CustomMinimumSize = new Vector2(0, height);
        _row = Ui.HBox(0);
        AddChild(_row);
        foreach (var label in labels) AddSegment(label, null, segmentWidth);
        Selected = selected;
    }

    /// <summary>Adds a segment with optional UI icon and tooltip; returns it.</summary>
    public KitButton AddSegment(string label, string? icon = null, int width = 0, TooltipSpec? tip = null)
    {
        var index = _segments.Count;
        var b = new KitButton(label) { ThemeTypeVariation = UiTheme.SegmentButton, ToggleMode = true, ButtonGroup = _group, Tip = tip };
        b.CustomMinimumSize = new Vector2(width, 0);
        b.SizeFlagsHorizontal = width > 0 ? SizeFlags.Fill : SizeFlags.ExpandFill;
        if (icon is not null) b.SetUiIcon(icon, 18);
        b.Pressed += () => SelectionChanged?.Invoke(index);
        _segments.Add(b);
        _row.AddChild(b);
        return b;
    }

    /// <summary>Selected index (setting it does not raise <see cref="SelectionChanged"/>).</summary>
    public int Selected
    {
        get => _segments.FindIndex(s => s.ButtonPressed);
        set
        {
            for (var i = 0; i < _segments.Count; i++) _segments[i].SetPressedNoSignal(i == value);
        }
    }

    /// <summary>Segment buttons, e.g. to disable one with a reason.</summary>
    public IReadOnlyList<KitButton> Segments => _segments;
}

/// <summary>Stepper (minus, number, plus) for integer ranges (max connections 2 to 16). The number is a
/// <see cref="NumberEdit"/>: it can be typed in and, while focused, steps with the mouse wheel and the up and down keys (DD-113).
/// Buttons disable at the range ends.</summary>
public sealed partial class Stepper : PanelContainer
{
    private readonly KitButton _minus, _plus;

    /// <summary>Raised with the new value.</summary>
    public event Action<int>? ValueChanged;

    /// <summary>The number between the buttons.</summary>
    internal NumberEdit Field { get; }

    /// <summary>Minimum (setting it clamps the value without raising <see cref="ValueChanged"/>).</summary>
    public int Min { get => Field.Min; set { Field.Min = value; SyncButtons(); } }
    /// <summary>Maximum (setting it clamps the value without raising <see cref="ValueChanged"/>).</summary>
    public int Max { get => Field.Max; set { Field.Max = value; SyncButtons(); } }
    /// <summary>Step per click, wheel notch or key press.</summary>
    public int Step { get => Field.Step; set => Field.Step = value; }

    /// <summary>False: both buttons and the number off and the well dimmed to 40 % (an option that is switched off,
    /// e.g. island count while Auto is on). The value stays readable.</summary>
    public bool Editable
    {
        get => Field.Enabled;
        set
        {
            Field.Enabled = value;
            Modulate = new Color(1, 1, 1, value ? 1f : 0.4f);
            SyncButtons();
        }
    }
    /// <summary>Formats the value for display (default: plain number). While typing the plain number is shown.</summary>
    public Func<int, string> Format { get => Field.Format; set => Field.Format = value; }

    /// <summary>Creates a stepper 140 x 40.</summary>
    public Stepper(int min, int max, int value, int step = 1, int width = 140)
    {
        AddThemeStyleboxOverride("panel", UiStyles.Input(null, 0, 0));
        CustomMinimumSize = new Vector2(width, UiTokens.InputHeight);
        var row = Ui.HBox(0);
        AddChild(row);
        Field = new NumberEdit(min, max, value, step)
        {
            Alignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = Vector2.Zero,
        };
        // The well and the focus outline belong to the whole stepper.
        foreach (var box in new[] { "normal", "focus", "read_only" }) Field.AddThemeStyleboxOverride(box, UiStyles.Empty(2, 0));
        Field.AddThemeConstantOverride("minimum_character_width", 0);
        Field.AddThemeFontOverride("font", UiFonts.SemiBoldTabular);
        Field.AddThemeColorOverride("font_uneditable_color", UiTokens.Text);
        _minus = Ui.IconBtn("minus", "Less", () => Field.StepBy(-1), null, true, 16);
        _minus.CustomMinimumSize = new Vector2(36, 0);
        _plus = Ui.IconBtn("plus", "More", () => Field.StepBy(1), null, true, 16);
        _plus.CustomMinimumSize = new Vector2(36, 0);
        row.AddChild(_minus);
        row.AddChild(Ui.VDivider(24));
        row.AddChild(Field);
        row.AddChild(Ui.VDivider(24));
        row.AddChild(_plus);
        SyncButtons();
        Field.ValueChanged += v => { SyncButtons(); ValueChanged?.Invoke(v); };
        Field.FocusEntered += () => AddThemeStyleboxOverride("panel", UiStyles.Input(UiTokens.Focus, 0, 0));
        Field.FocusExited += () => AddThemeStyleboxOverride("panel", UiStyles.Input(null, 0, 0));
    }

    /// <summary>Current value.</summary>
    public int Value { get => Field.Value; set { Field.Value = value; SyncButtons(); } }

    private void SyncButtons()
    {
        _minus.Disabled = !Editable || Value <= Min;
        _plus.Disabled = !Editable || Value >= Max;
    }
}

/// <summary>Tab strip with the brass active line (menus: Map / Rules, windows: Goods / Population). Text tabs with an
/// optional count; the strip draws its own divider below.</summary>
public sealed partial class TabStrip : VBoxContainer
{
    private readonly HBoxContainer _row;
    private readonly List<KitButton> _tabs = new();
    private readonly bool _window;
    private readonly ColorRect? _divider;

    /// <summary>Menu style only: hide the strip's own divider when the screen draws one across the whole column
    /// (tabs with a search field on the same line).</summary>
    public bool ShowDivider { get => _divider?.Visible ?? false; set { if (_divider is not null) _divider.Visible = value; } }
    private int _selected = -1;

    /// <summary>Raised when the player selects a tab (index).</summary>
    public event Action<int>? TabChanged;

    /// <summary>Creates a strip. <paramref name="windowStyle"/>: in-game window header (2 px line, inactive text2, no
    /// divider); otherwise the menu style (3 px line, inactive text3, divider below).</summary>
    public TabStrip(IEnumerable<string> tabs, int selected = 0, bool windowStyle = false)
    {
        _window = windowStyle;
        AddThemeConstantOverride("separation", 0);
        _row = Ui.HBox(windowStyle ? 26 : 8);
        AddChild(_row);
        if (!windowStyle) { _divider = Ui.Divider(); AddChild(_divider); }
        foreach (var t in tabs) AddTab(t);
        Selected = selected;
    }

    /// <summary>Adds a tab; returns its button (set DisabledReason for locked tabs).</summary>
    public KitButton AddTab(string text)
    {
        var index = _tabs.Count;
        var b = new KitButton(text, ButtonKind.Ghost) { FocusMode = FocusModeEnum.All };
        b.CustomMinimumSize = new Vector2(0, _window ? 52 : 40);
        b.Pressed += () => { if (_selected != index) { Selected = index; TabChanged?.Invoke(index); } };
        _tabs.Add(b);
        _row.AddChild(b);
        return b;
    }

    /// <summary>Selected index (setting it does not raise <see cref="TabChanged"/>).</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            for (var i = 0; i < _tabs.Count; i++) Paint(_tabs[i], i == value);
        }
    }

    /// <summary>Tab buttons.</summary>
    public IReadOnlyList<KitButton> Tabs => _tabs;

    private void Paint(KitButton b, bool active)
    {
        var pad = _window ? 0 : 12;
        var line = _window ? 2 : 3;
        StyleBoxFlat Style(Color lineColor)
        {
            var sb = UiStyles.Box(Colors.Transparent, null, 0, 0, pad, 0);
            sb.DrawCenter = false;
            sb.BorderColor = lineColor;
            sb.BorderWidthBottom = line;
            return sb;
        }
        var normal = Style(active ? UiTokens.Brass : Colors.Transparent);
        var hover = Style(active ? UiTokens.Brass : UiTokens.Line);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("pressed", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("hover_pressed", hover);
        b.AddThemeStyleboxOverride("disabled", normal);
        var color = active ? UiTokens.Text : _window ? UiTokens.Text2 : UiTokens.Text3;
        foreach (var n in new[] { "font_color", "font_focus_color", "font_pressed_color" }) b.AddThemeColorOverride(n, color);
        b.AddThemeColorOverride("font_hover_color", active ? UiTokens.Text : UiTokens.Text2);
        b.AddThemeColorOverride("font_disabled_color", new Color(UiTokens.Text3, 0.7f));
        b.AddThemeFontOverride("font", active && _window ? UiFonts.Bold : UiFonts.SemiBold);
    }
}

/// <summary>Radio card (Steam, public / Direct connect): radio mark, title, one-line description. The selected card
/// gets the raised fill and outline. Group cards with <see cref="RadioCard.Group"/>.</summary>
public sealed partial class RadioCard : Button
{
    private readonly Control _mark;

    /// <summary>Creates a card. Cards sharing one <paramref name="group"/> are mutually exclusive.</summary>
    public RadioCard(string title, string description, ButtonGroup group, bool selected = false)
    {
        ToggleMode = true;
        ButtonGroup = group;
        CustomMinimumSize = new Vector2(0, 64);
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var r = UiTokens.RadiusInput;
        AddThemeStyleboxOverride("normal", UiStyles.Empty(14, 10));
        AddThemeStyleboxOverride("hover", UiStyles.Box(new Color(UiTokens.Raised, 0.5f), null, 0, r, 14, 10));
        AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, r, 14, 10));
        AddThemeStyleboxOverride("hover_pressed", UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, r, 14, 10));
        AddThemeStyleboxOverride("focus", UiStyles.FocusRing(r));
        var row = Ui.HBox(12);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 14; row.OffsetRight = -14; row.OffsetTop = 10; row.OffsetBottom = -10;
        AddChild(row);
        _mark = new RadioMark(this) { CustomMinimumSize = new Vector2(18, 18), SizeFlagsVertical = SizeFlags.ShrinkBegin, MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(_mark);
        var col = Ui.VBox(2);
        col.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(Ui.Text(title, TextStyle.Control));
        col.AddChild(Ui.Text(description, TextStyle.Small));
        row.AddChild(col);
        ButtonPressed = selected;
        Toggled += _ => _mark.QueueRedraw();
    }

    /// <summary>Convenience: a new exclusive group.</summary>
    public static ButtonGroup Group() => new();

    private sealed partial class RadioMark : Control
    {
        private readonly RadioCard _card;
        public RadioMark(RadioCard card) => _card = card;

        public override void _Draw()
        {
            var c = Size / 2;
            var on = _card.ButtonPressed;
            DrawArc(c, 8, 0, Mathf.Tau, 32, on ? UiTokens.Brass : UiTokens.LineStrong, 2, true);
            if (on) DrawCircle(c, 4, UiTokens.Brass, true, -1, true);
        }
    }
}

/// <summary>Toggle switch with the label on the right (DS "Toggle"): 36 x 20, brass track with dark knob when on,
/// raised track with grey knob when off. Behaves like a CheckButton (<c>ButtonPressed</c>, <c>Toggled</c>).</summary>
public sealed partial class ToggleSwitch : Button
{
    private const float TrackW = 36, TrackH = 20;

    /// <summary>Creates a switch.</summary>
    public ToggleSwitch(string label = "", bool on = false)
    {
        Text = label;
        ToggleMode = true;
        ButtonPressed = on;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Alignment = HorizontalAlignment.Left;
        var pad = UiStyles.Empty(0, 4);
        pad.ContentMarginLeft = string.IsNullOrEmpty(label) ? TrackW : TrackW + 12;
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" }) AddThemeStyleboxOverride(s, pad);
        AddThemeFontOverride("font", UiFonts.Regular);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" }) AddThemeColorOverride(c, UiTokens.Text);
        AddThemeColorOverride("font_disabled_color", UiTokens.Text3);
        CustomMinimumSize = new Vector2(TrackW, 28);
        Toggled += _ => QueueRedraw();
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        var y = (Size.Y - TrackH) / 2;
        var track = new Rect2(0, y, TrackW, TrackH);
        var on = ButtonPressed;
        var alpha = Disabled ? 0.45f : 1f;
        var hover = IsHovered() && !Disabled;
        var fill = on ? (hover ? UiTokens.BrassHover : UiTokens.Brass) : (hover ? UiTokens.RaisedHover : UiTokens.Raised);
        DrawStyleBox(UiStyles.Box(new Color(fill, alpha), on ? null : new Color(UiTokens.LineStrong, alpha), 1, 10), track);
        var knob = new Vector2(on ? TrackW - 10 : 10, y + TrackH / 2);
        DrawCircle(knob, 7, new Color(on ? UiTokens.OnBrass : UiTokens.Text2, alpha), true, -1, true);
        if (HasFocus()) DrawStyleBox(UiStyles.FocusRing(10), track);
    }
}

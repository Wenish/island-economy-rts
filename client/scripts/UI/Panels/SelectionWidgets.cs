using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Retained list of controls for code that rebuilds its content every refresh (selection panels).
/// Call <see cref="Begin"/>, then <see cref="Take{T}"/> in display order with a stable key per item, then
/// <see cref="End"/>. Items with the same key keep their node (hover, focus and open tooltips survive), new keys are
/// inserted in place and keys that are no longer taken are freed.</summary>
public sealed class NodeList
{
    private readonly Container _host;
    private readonly List<(string Key, Control Node)> _items = new();
    private int _cursor;

    /// <summary>Creates a list that owns every child of <paramref name="host"/>.</summary>
    public NodeList(Container host) => _host = host;

    /// <summary>Host container.</summary>
    public Container Host => _host;

    /// <summary>Starts a pass.</summary>
    public void Begin() => _cursor = 0;

    /// <summary>The node for <paramref name="key"/> at the current position, created with <paramref name="create"/>
    /// when it does not exist yet.</summary>
    public T Take<T>(string key, Func<T> create) where T : Control
    {
        for (var i = _cursor; i < _items.Count; i++)
        {
            if (_items[i].Key != key || _items[i].Node is not T found) continue;
            for (var j = i - 1; j >= _cursor; j--) Free(j);
            _cursor++;
            return found;
        }
        var node = create();
        _host.AddChild(node);
        _host.MoveChild(node, _cursor);
        _items.Insert(_cursor, (key, node));
        _cursor++;
        return node;
    }

    /// <summary>Ends a pass: frees every item that was not taken.</summary>
    public void End()
    {
        for (var i = _items.Count - 1; i >= _cursor; i--) Free(i);
    }

    /// <summary>Frees everything.</summary>
    public void Clear()
    {
        Begin();
        End();
    }

    private void Free(int index)
    {
        var node = _items[index].Node;
        _items.RemoveAt(index);
        _host.RemoveChild(node);
        node.QueueFree();
    }
}

/// <summary>Kit button whose action can be swapped on every refresh without rewiring the signal.</summary>
public partial class ActionButton : KitButton
{
    /// <summary>Runs on press.</summary>
    public Action? OnClick { get; set; }

    /// <summary>Creates an empty secondary button.</summary>
    public ActionButton() : this("", ButtonKind.Secondary) { }

    /// <summary>Creates a button of <paramref name="kind"/>.</summary>
    public ActionButton(string text, ButtonKind kind, ButtonSize size = ButtonSize.Compact, string? icon = null) : base(text, kind, size)
    {
        _iconName = icon;
        if (icon is not null) SetUiIcon(icon);
        Pressed += () => OnClick?.Invoke();
    }

    private string? _iconName;

    /// <summary>Swaps the UI icon when it changed (a reused footer button can switch from Upgrade to Trade menu).</summary>
    public ActionButton SetIcon(string? icon)
    {
        if (icon == _iconName) return this;
        _iconName = icon;
        SetUiIcon(icon);
        return this;
    }

    /// <summary>Updates label, action, tooltip and disabled reason (only what changed).</summary>
    public ActionButton Set(string text, Action? onClick, string? disabledReason = null, TooltipSpec? tip = null)
    {
        if (Text != text)
        {
            Text = text;
            if (_iconName is not null) SetUiIcon(_iconName); // re-centres icon and label
        }
        OnClick = onClick;
        if (tip != Tip) Tip = tip;
        if (disabledReason != DisabledReason) DisabledReason = disabledReason;
        return this;
    }
}

/// <summary>Small helpers shared by the selection panels.</summary>
public static class Sel
{
    /// <summary>Inner width of a selection panel (420 minus 2 x 16 padding).</summary>
    public const int Inner = 388;

    /// <summary>Width of the label column of a fact row.</summary>
    public const int FactLabelWidth = 104;

    /// <summary>Number with invariant culture (no thousands separator under 10 000).</summary>
    public static string N(double v) => Math.Abs(v) >= 100 ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Integer with thousands separators ("12,480").</summary>
    public static string Int(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Seconds as "14 s" or "2 min".</summary>
    public static string Time(double seconds) => seconds >= 120 ? $"{Math.Round(seconds / 60):0} min" : $"{Math.Max(0, Math.Round(seconds)):0} s";

    /// <summary>Sets a label's text only when it changed.</summary>
    public static void SetText(Label label, string text)
    {
        if (label is KitLabel { Ellipsis: true } k)
        {
            if (k.FullText == text) return;
            // KitLabel refits from its stored full text when a resize arrives before its next _Process, which can
            // wipe a text set from outside. Re-enabling the cut stores the new text as the full text first.
            var filter = k.MouseFilter;
            k.Ellipsis = false;
            k.Text = text;
            k.Ellipsis = true;
            k.MouseFilter = filter;
            return;
        }
        if (label.Text != text) label.Text = text;
    }

    private static readonly bool Headless = DisplayServer.GetName() == "headless";

    /// <summary>First keyboard key bound to an input action ("V"), or <paramref name="fallback"/>.</summary>
    public static string KeyOf(string action, string fallback)
    {
        if (!InputMap.HasAction(action)) return fallback;
        foreach (var e in InputMap.ActionGetEvents(action))
        {
            if (e is not InputEventKey k) continue;
            // The headless display server cannot map physical keys (tests), the plain key name is fine there.
            var code = k.PhysicalKeycode == Key.None ? k.Keycode
                : Headless ? k.PhysicalKeycode : DisplayServer.KeyboardGetKeycodeFromPhysical(k.PhysicalKeycode);
            if (code != Key.None) return OS.GetKeycodeString(code);
        }
        return fallback;
    }

    private static readonly string[] ButtonStates = { "normal", "hover", "pressed", "hover_pressed", "disabled" };

    /// <summary>Keeps icon and label of a button with a key hint centred (S05 Attack move); the kit left aligns
    /// buttons with a hint. Recomputed when the button resizes.</summary>
    public static void CenterWithHint(KitButton b, int iconSize = 18)
    {
        void Apply()
        {
            if (b.Size.X <= 0) return;
            var font = b.GetThemeFont("font");
            var size = b.GetThemeFontSize("font_size");
            var group = (b.Icon is null ? 0 : iconSize + b.GetThemeConstant("h_separation")) + font.GetStringSize(b.Text, HorizontalAlignment.Left, -1, size).X;
            var left = Math.Max(16, (b.Size.X - group) / 2);
            foreach (var state in ButtonStates)
            {
                if (b.GetThemeStylebox(state).Duplicate() is not StyleBox box || Math.Abs(box.ContentMarginLeft - left) < 0.5f) continue;
                box.ContentMarginLeft = left;
                b.AddThemeStyleboxOverride(state, box);
            }
        }
        b.Resized += Apply;
        Apply();
    }

    /// <summary>Sets a button's text only when it changed.</summary>
    public static void SetText(Button button, string text)
    {
        if (button.Text != text) button.Text = text;
    }

    /// <summary>Sets a label's colour.</summary>
    public static void SetColor(Label label, Color color) => label.AddThemeColorOverride("font_color", color);

    /// <summary>Text label with font, size and colour.</summary>
    public static KitLabel Label(string text, Font font, int size, Color color, bool ellipsis = false)
    {
        var l = new KitLabel { Text = text };
        l.AddThemeFontOverride("font", font);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        if (ellipsis) l.Ellipsis = true;
        return l;
    }

    /// <summary>Card ground (surface2, r6) with content padding.</summary>
    public static StyleBoxFlat Card(int padH = 12, int padV = 10) => UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, padH, padV);

    /// <summary>Colour of a share 0..1 (green from 85 %, amber from 50 %, red below).</summary>
    public static Color ShareColor(double share) => share >= 0.85 ? UiTokens.Success : share >= 0.5 ? UiTokens.Warning : UiTokens.DangerText;

    /// <summary>Bar colour of a share 0..1.</summary>
    public static Color ShareBar(double share) => share >= 0.85 ? UiTokens.Success : share >= 0.5 ? UiTokens.Warning : UiTokens.Danger;

    /// <summary>Joins names as "A, B and C".</summary>
    public static string And(IReadOnlyList<string> parts) => parts.Count switch
    {
        0 => "",
        1 => parts[0],
        _ => string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1],
    };
}

/// <summary>Overline section title with an optional caption on the right ("CARGO ... 2 of 4 holds").</summary>
public sealed partial class SectionHead : HBoxContainer
{
    private readonly KitLabel _title, _caption;

    /// <summary>Creates the head.</summary>
    public SectionHead()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _title = Ui.Overline("", small: true);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_title);
        _caption = Ui.Text("", TextStyle.Caption);
        _caption.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_caption);
    }

    /// <summary>Updates title and caption.</summary>
    public SectionHead Set(string title, string caption = "", Color? captionColor = null)
    {
        Sel.SetText(_title, title);
        Sel.SetText(_caption, caption);
        Sel.SetColor(_caption, captionColor ?? UiTokens.Text3);
        return this;
    }
}

/// <summary>Fact row: quiet label in a fixed column, value on the right of it ("Upkeep   10 coins / min").</summary>
public sealed partial class FactRow : HBoxContainer
{
    private readonly KitLabel _label, _value;

    /// <summary>Creates the row.</summary>
    public FactRow()
    {
        AddThemeConstantOverride("separation", 0);
        MouseFilter = MouseFilterEnum.Pass;
        _label = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        _label.CustomMinimumSize = new Vector2(Sel.FactLabelWidth, 0);
        _label.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        AddChild(_label);
        _value = Ui.Text("", TextStyle.Small, UiTokens.Text2);
        _value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _value.CustomMinimumSize = new Vector2(40, 0);
        AddChild(_value);
    }

    /// <summary>Updates the row.</summary>
    public FactRow Set(string label, string value, Color? color = null, TooltipSpec? tip = null)
    {
        Sel.SetText(_label, label);
        Sel.SetText(_value, value);
        Sel.SetColor(_value, color ?? UiTokens.Text2);
        if (_value.Tip != tip) _value.Tip = tip;
        return this;
    }
}

/// <summary>Plain wrapping line (notes, hints, reasons).</summary>
public sealed partial class NoteLine : KitLabel
{
    /// <summary>Creates the line.</summary>
    public NoteLine()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        CustomMinimumSize = new Vector2(40, 0);
        Ui.Style(this, TextStyle.Small, UiTokens.Text2);
    }

    /// <summary>Updates text and colour (13 px, or 12 px caption when <paramref name="caption"/>).</summary>
    public NoteLine Set(string text, Color? color = null, bool caption = false, TooltipSpec? tip = null)
    {
        Sel.SetText(this, text);
        AddThemeFontSizeOverride("font_size", caption ? 12 : 13);
        Sel.SetColor(this, color ?? (caption ? UiTokens.Text3 : UiTokens.Text2));
        if (Tip != tip) Tip = tip;
        return this;
    }
}

/// <summary>Status line under the header: pill on the left, a value on the right ("Waiting for Wool ... Efficiency 48 %").</summary>
public sealed partial class StatusLine : HBoxContainer
{
    private readonly Pill _pill;
    private readonly KitLabel _value;

    /// <summary>Creates the line.</summary>
    public StatusLine()
    {
        MouseFilter = MouseFilterEnum.Pass;
        _pill = new Pill("", Tone.Neutral);
        AddChild(_pill);
        AddChild(Ui.Spacer());
        _value = Sel.Label("", UiFonts.SemiBoldTabular, 14, UiTokens.Text2);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_value);
    }

    /// <summary>Updates pill and value.</summary>
    public StatusLine Set(string status, Tone tone, string value = "", Color? valueColor = null, TooltipSpec? pillTip = null, TooltipSpec? valueTip = null)
    {
        if (_pill.Text != status) _pill.Text = status;
        if (_pill.Tone != tone) _pill.Tone = tone;
        if (_pill.Tip != pillTip) _pill.Tip = pillTip;
        Sel.SetText(_value, value);
        Sel.SetColor(_value, valueColor ?? UiTokens.Text2);
        if (_value.Tip != valueTip) _value.Tip = valueTip;
        return this;
    }
}

/// <summary>Label with a value right and a thin bar below ("Happiness ... 64 / 100", track and fill).</summary>
public sealed partial class MeterRow : VBoxContainer
{
    private readonly KitLabel _label, _value;
    private readonly ThinBar _bar;

    /// <summary>Creates the meter.</summary>
    public MeterRow()
    {
        AddThemeConstantOverride("separation", 6);
        MouseFilter = MouseFilterEnum.Pass;
        var head = Ui.HBox(8);
        head.MouseFilter = MouseFilterEnum.Pass;
        _label = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        _label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_label);
        _value = Sel.Label("", UiFonts.BoldTabular, 14, UiTokens.Text);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        head.AddChild(_value);
        AddChild(head);
        _bar = new ThinBar(0, null, 6) { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(_bar);
    }

    /// <summary>Updates the meter (<paramref name="share"/> 0..1).</summary>
    public MeterRow Set(string label, string value, float share, Color color, TooltipSpec? tip = null)
    {
        Sel.SetText(_label, label);
        Sel.SetText(_value, value);
        Sel.SetColor(_value, color);
        _bar.Value = share;
        _bar.Fill = color;
        if (_value.Tip != tip) _value.Tip = tip;
        if (_label.Tip != tip) _label.Tip = tip;
        return this;
    }
}

/// <summary>Checklist row that can change state: plus (met), cross (missing) or lock (needs an unlock first), text and a
/// value on the right. Mutable twin of the kit <see cref="ConditionRow"/>.</summary>
public sealed partial class CheckLine : HBoxContainer
{
    private readonly TextureRect _icon;
    private readonly KitLabel _text, _value;
    private ConditionState? _state;

    /// <summary>Creates the row.</summary>
    public CheckLine()
    {
        AddThemeConstantOverride("separation", 10);
        MouseFilter = MouseFilterEnum.Pass;
        _icon = Ui.Icon("plus", 16);
        AddChild(_icon);
        _text = Ui.Text("", TextStyle.Small, UiTokens.Text, ellipsis: true);
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(_text);
        _value = Ui.Text("", TextStyle.SmallStrong);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_value);
    }

    /// <summary>Updates the row.</summary>
    public CheckLine Set(string text, string value, ConditionState state, TooltipSpec? tip = null)
    {
        Sel.SetText(_text, text);
        Sel.SetText(_value, value);
        if (_state != state)
        {
            _state = state;
            var (icon, color, textColor) = state switch
            {
                ConditionState.Met => ("plus", UiTokens.Success, UiTokens.Text2),
                ConditionState.Missing => ("close", UiTokens.DangerText, UiTokens.Text),
                _ => ("lock", UiTokens.Text3, UiTokens.Text),
            };
            _icon.Texture = UiIcons.Icon(icon, 16, Colors.White);
            _icon.SelfModulate = color;
            Sel.SetColor(_text, textColor);
            Sel.SetColor(_value, state == ConditionState.Locked ? UiTokens.Text3 : color);
        }
        if (_text.Tip != tip) _text.Tip = tip;
        return this;
    }
}

/// <summary>Panel that reacts to hover and clicks (supplier rows, unit groups, route card). Hover raises the ground
/// and draws a quiet outline.</summary>
public partial class ClickCard : PanelContainer
{
    private readonly StyleBoxFlat _normal, _hover;
    private bool _clickable = true;
    private TooltipSpec? _tip;

    /// <summary>Left click with the event (Shift, Ctrl).</summary>
    public Action<InputEventMouseButton>? Clicked { get; set; }

    /// <summary>Mouse entered (true) or left (false).</summary>
    public Action<bool>? Hovered { get; set; }

    /// <summary>Creates the card.</summary>
    public ClickCard() : this(12, 10) { }

    /// <summary>Creates the card with content padding.</summary>
    public ClickCard(int padH, int padV)
    {
        _normal = Sel.Card(padH, padV);
        _hover = UiStyles.Box(UiTokens.Raised, UiTokens.Text3, 1, UiTokens.RadiusCard, padH, padV);
        AddThemeStyleboxOverride("panel", _normal);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () => { if (_clickable) AddThemeStyleboxOverride("panel", _hover); Hovered?.Invoke(true); };
        MouseExited += () => { AddThemeStyleboxOverride("panel", _normal); Hovered?.Invoke(false); };
    }

    /// <summary>False shows a plain card without hover and click.</summary>
    public bool Clickable
    {
        get => _clickable;
        set
        {
            _clickable = value;
            MouseDefaultCursorShape = value ? CursorShape.PointingHand : CursorShape.Arrow;
            if (!value) AddThemeStyleboxOverride("panel", _normal);
        }
    }

    /// <summary>Rich tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { if (_tip == value) return; _tip = value; TooltipText = value?.PlainText ?? ""; } }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent e)
    {
        if (!_clickable || e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } mb) return;
        Clicked?.Invoke(mb);
        AcceptEvent();
    }
}

/// <summary>20 px checkbox with a label on the right (Upgrade automatically, Keep building material). Off: bg well with
/// lineStrong outline, on: brass with a dark check.</summary>
public sealed partial class CheckBoxRow : Button
{
    private TooltipSpec? _tip;
    private const float Box = 20;

    /// <summary>Toggled by the player (not by <see cref="SetChecked"/>).</summary>
    public Action<bool>? Changed { get; set; }

    /// <summary>Creates the row.</summary>
    public CheckBoxRow() : this("") { }

    /// <summary>Creates the row with a label.</summary>
    public CheckBoxRow(string label)
    {
        Text = label;
        ToggleMode = true;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Alignment = HorizontalAlignment.Left;
        var pad = UiStyles.Empty(0, 4);
        pad.ContentMarginLeft = Box + 10;
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" }) AddThemeStyleboxOverride(s, pad);
        AddThemeFontOverride("font", UiFonts.Regular);
        AddThemeFontSizeOverride("font_size", 13);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" }) AddThemeColorOverride(c, UiTokens.Text);
        AddThemeColorOverride("font_disabled_color", UiTokens.Text3);
        CustomMinimumSize = new Vector2(Box, 28);
        Toggled += on => { QueueRedraw(); Changed?.Invoke(on); };
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    /// <summary>Sets the state without raising <see cref="Changed"/>.</summary>
    public void SetChecked(bool on)
    {
        if (ButtonPressed == on) return;
        SetPressedNoSignal(on);
        QueueRedraw();
    }

    /// <summary>Rich tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { if (_tip == value) return; _tip = value; TooltipText = value?.PlainText ?? ""; } }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);

    /// <inheritdoc/>
    public override void _Draw()
    {
        var y = (Size.Y - Box) / 2;
        var rect = new Rect2(0, y, Box, Box);
        var alpha = Disabled ? 0.45f : 1f;
        var hover = IsHovered() && !Disabled;
        if (ButtonPressed)
        {
            DrawStyleBox(UiStyles.Box(new Color(hover ? UiTokens.BrassHover : UiTokens.Brass, alpha), null, 0, 3), rect);
            var c = rect.GetCenter();
            DrawPolyline(new[] { c + new Vector2(-5, 0), c + new Vector2(-1.5f, 3.5f), c + new Vector2(5, -3.5f) }, UiTokens.OnBrass, 2, true);
        }
        else DrawStyleBox(UiStyles.Box(new Color(UiTokens.Bg, alpha), new Color(hover ? UiTokens.Text3 : UiTokens.LineStrong, alpha), 1, 3), rect);
        if (HasFocus()) DrawStyleBox(UiStyles.FocusRing(3), rect);
    }
}

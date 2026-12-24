using System.Globalization;
using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Whole number field (DD-110). The player types the number, or steps it with the mouse wheel (while the
/// field is hovered or focused) and the up and down keys. Typed text counts once it is committed: Enter, focus lost or
/// a click elsewhere. Esc discards it. While focused the plain number is shown, otherwise <see cref="Format"/>.</summary>
public sealed partial class NumberEdit : LineEdit
{
    private int _min, _max, _current;
    private string _shown = "";
    private TooltipSpec? _tip;
    private Func<int, string> _format = Plain;

    /// <summary>True while the text holds uncommitted typing. Compared directly, because Godot raises TextChanged only
    /// at the end of the frame, which can be after Enter.</summary>
    private bool Typing => Text != _shown;

    /// <summary>Raised with the new value when the player changed it (not by setting <see cref="Value"/>).</summary>
    public event Action<int>? ValueChanged;

    /// <summary>Creates a field for <paramref name="min"/> to <paramref name="max"/>.</summary>
    public NumberEdit(int min, int max, int value, int step = 1)
    {
        _min = min;
        _max = max;
        Step = step;
        CustomMinimumSize = new Vector2(0, UiTokens.InputHeight);
        SelectAllOnFocus = true;
        ContextMenuEnabled = false;
        _current = Clamp(value);
        ShowValue();
        SetProcessInput(false);
        TextChanged += _ => FilterText();
        TextSubmitted += _ => LeaveField();
        FocusEntered += () =>
        {
            SetProcessInput(true);
            ShowValue();
            // The click that focuses the field places the caret afterwards.
            Callable.From(() => { if (IsInstanceValid(this) && HasFocus() && !Typing) SelectAll(); }).CallDeferred();
        };
        FocusExited += () =>
        {
            SetProcessInput(false);
            Commit();
            ShowValue();
        };
    }

    /// <summary>Minimum (setting it clamps the value without raising <see cref="ValueChanged"/>).</summary>
    public int Min { get => _min; set { _min = value; Value = _current; } }

    /// <summary>Maximum (setting it clamps the value without raising <see cref="ValueChanged"/>).</summary>
    public int Max { get => _max; set { _max = value; Value = _current; } }

    /// <summary>Change per wheel notch or key press.</summary>
    public int Step { get; set; }

    /// <summary>Text while the field is not focused (default: plain number). An empty text shows the placeholder.</summary>
    public Func<int, string> Format { get => _format; set { _format = value; if (!Typing) ShowValue(); } }

    /// <summary>Rich tooltip.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; TooltipText = value?.PlainText ?? ""; } }

    /// <summary>Committed value. Setting it raises no event. Setting the same value keeps half typed text, because
    /// screens write their resolved value back while the player types.</summary>
    public int Value
    {
        get => _current;
        set
        {
            var v = Clamp(value);
            if (v == _current && Typing) return;
            _current = v;
            ShowValue();
        }
    }

    /// <summary>False: no typing, no wheel, no focus. Half typed text is dropped.</summary>
    public bool Enabled
    {
        get => Editable;
        set
        {
            if (Editable == value) return;
            if (!value)
            {
                ShowValue();
                if (IsInsideTree() && HasFocus()) ReleaseFocus();
            }
            Editable = value;
            FocusMode = value ? FocusModeEnum.All : FocusModeEnum.None;
        }
    }

    /// <summary>Takes over typed text, then moves the value by <paramref name="steps"/> steps.</summary>
    public void StepBy(int steps)
    {
        if (!Editable) return;
        var before = _current;
        if (Typing) _current = Typed();
        _current = Clamp((long)_current + (long)steps * Step);
        ShowValue();
        if (_current != before) ValueChanged?.Invoke(_current);
    }

    /// <summary>Steps on a wheel event. False when <paramref name="e"/> is something else or the field is locked, so
    /// the list behind may scroll. At the end of the range the event still counts as used.</summary>
    internal bool HandleWheel(InputEvent e)
    {
        if (!Editable || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel) return false;
        StepBy(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
        return true;
    }

    /// <inheritdoc/>
    public override void _GuiInput(InputEvent e)
    {
        if (HandleWheel(e)) AcceptEvent();
        else if (Editable && e is InputEventKey { Pressed: true, Keycode: Key.Up or Key.Down } k)
        {
            StepBy(k.Keycode == Key.Up ? 1 : -1);
            AcceptEvent();
        }
    }

    /// <summary>Only runs while the field is focused: wheel and clicks outside of it, and Esc before a dialog sees it.</summary>
    public override void _Input(InputEvent e)
    {
        if (!HasFocus()) return;
        var viewport = GetViewport();
        switch (e)
        {
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                ShowValue();
                ReleaseFocus();
                viewport.SetInputAsHandled();
                break;
            // Window buttons take no focus: without this "Set offer" would send the value from before the typing.
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } when !OwnsHovered():
                ReleaseFocus();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } when HoveredField() is null:
                HandleWheel(e);
                viewport.SetInputAsHandled();
                break;
        }
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText) => _tip is null ? null : RichTooltip.Build(_tip);

    /// <summary>The usable number field under the mouse, also when the mouse is on a stepper's buttons.</summary>
    private NumberEdit? HoveredField()
    {
        for (Node? node = GetViewport().GuiGetHoveredControl(); node is not null; node = node.GetParent())
        {
            if (node is NumberEdit { Editable: true } field) return field;
            if (node is Stepper { Editable: true } stepper) return stepper.Field;
        }
        return null;
    }

    private bool OwnsHovered() => HoveredField() == this;

    private void LeaveField()
    {
        Commit();
        if (HasFocus()) ReleaseFocus();
    }

    private void Commit()
    {
        if (Typing) StepBy(0);
    }

    /// <summary>Drops every character that is no digit (a leading minus stays where negative numbers are allowed).</summary>
    private string Clean() => new(Text.Where((c, i) => char.IsAsciiDigit(c) || (c == '-' && i == 0 && _min < 0)).ToArray());

    private void FilterText()
    {
        if (!Typing) return;
        var text = Text;
        var clean = Clean();
        if (clean == text) return;
        var caret = CaretColumn - (text.Length - clean.Length);
        Text = clean;
        CaretColumn = Math.Clamp(caret, 0, clean.Length);
    }

    /// <summary>The typed number inside the range. An empty field means 0 where 0 is allowed ("Fill", "max"),
    /// otherwise it keeps the old value.</summary>
    private int Typed()
    {
        var text = Clean();
        if (text.Length == 0 && _min <= 0 && _max >= 0) return 0;
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v)) return Clamp(v);
        // Only digits get through the filter: a long run of them is above every maximum.
        return text.Length > 10 ? (text[0] == '-' ? _min : Math.Max(_min, _max)) : _current;
    }

    private int Clamp(long v) => (int)Math.Clamp(v, _min, Math.Max(_min, _max));

    private void ShowValue()
    {
        var focused = IsInsideTree() && HasFocus();
        // A field whose format hides 0 behind the placeholder stays empty while focused, too.
        var text = focused && _format(_current).Length > 0 ? Plain(_current) : _format(_current);
        _shown = text;
        if (Text == text) return;
        Text = text;
        if (focused) SelectAll();
    }

    private static string Plain(int v) => v.ToString(CultureInfo.InvariantCulture);
}

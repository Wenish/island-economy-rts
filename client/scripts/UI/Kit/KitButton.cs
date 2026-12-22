using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Button kinds (README rule 2).</summary>
public enum ButtonKind
{
    /// <summary>Brass fill. Exactly one per view, names the next useful step. Enter triggers it.</summary>
    Primary,
    /// <summary>Raised fill with lineStrong outline. Other useful actions.</summary>
    Secondary,
    /// <summary>Text only. Navigation (Back) and jumps inside lists.</summary>
    Ghost,
    /// <summary>Outline only, danger text. Always followed by a confirmation.</summary>
    Danger,
}

/// <summary>Button heights.</summary>
public enum ButtonSize
{
    /// <summary>36 px, panels and rows.</summary>
    Compact,
    /// <summary>44 px, default in game.</summary>
    Regular,
    /// <summary>48 px, dialog and screen footers (primary label 16 px).</summary>
    Dialog,
    /// <summary>52 px, main menu entries (label 16 px).</summary>
    Menu,
}

/// <summary>The kit button: kind, optional UI icon, key hint on the right, rich tooltip and a disabled reason.
/// Create it with <see cref="Ui.Btn"/>. Disabled buttons stay visible and their tooltip says why.</summary>
public partial class KitButton : Button
{
    private ButtonKind _kind;
    private string? _keyHint;
    private Label? _hint;
    private TooltipSpec? _tip;
    private string? _disabledReason;

    /// <summary>Creates a button of <paramref name="kind"/>; see <see cref="Ui.Btn"/> for the usual factory.</summary>
    public KitButton(string text = "", ButtonKind kind = ButtonKind.Secondary, ButtonSize size = ButtonSize.Regular)
    {
        Text = text;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        Kind = kind;
        SizeClass = size;
    }

    /// <summary>Kind; switches the theme type variation.</summary>
    public ButtonKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            ThemeTypeVariation = value switch
            {
                ButtonKind.Primary => UiTheme.PrimaryButton,
                ButtonKind.Ghost => UiTheme.GhostButton,
                ButtonKind.Danger => UiTheme.DangerButton,
                _ => UiTheme.SecondaryButton,
            };
            RefreshHint();
        }
    }

    /// <summary>Height class (sets CustomMinimumSize.Y and the label size).</summary>
    public ButtonSize SizeClass
    {
        get => _size;
        set
        {
            _size = value;
            CustomMinimumSize = new Vector2(CustomMinimumSize.X, value switch
            {
                ButtonSize.Compact => UiTokens.ButtonHeightCompact,
                ButtonSize.Dialog => UiTokens.ButtonHeightDialog,
                ButtonSize.Menu => UiTokens.ButtonHeightMenu,
                _ => UiTokens.ButtonHeight,
            });
            var big = value is ButtonSize.Dialog or ButtonSize.Menu;
            if (big && _kind == ButtonKind.Primary) AddThemeFontSizeOverride("font_size", 16);
            else RemoveThemeFontSizeOverride("font_size");
        }
    }
    private ButtonSize _size;

    /// <summary>Hotkey shown at the right edge in the label's quiet colour ("Enter", "Esc", "F5").</summary>
    public string? KeyHint { get => _keyHint; set { _keyHint = string.IsNullOrEmpty(value) ? null : value; RefreshHint(); } }

    /// <summary>Rich tooltip. Without it the button shows a label tooltip with its text and key hint.</summary>
    public TooltipSpec? Tip { get => _tip; set { _tip = value; RefreshTooltipText(); } }

    /// <summary>Why the action is unavailable. Setting a reason disables the button, null enables it.</summary>
    public string? DisabledReason
    {
        get => _disabledReason;
        set
        {
            _disabledReason = string.IsNullOrWhiteSpace(value) ? null : value;
            Disabled = _disabledReason is not null;
            if (_hint is not null) _hint.Modulate = new Color(1, 1, 1, Disabled ? 0.45f : 1f);
            RefreshTooltipText();
        }
    }

    /// <summary>Cut the label with three dots when the button is narrower than its text (rows, long names). The
    /// full text shows in the tooltip. Off by default: buttons grow with their text (DS "Text growth").</summary>
    public bool Ellipsis
    {
        get => _ellipsis;
        set
        {
            _ellipsis = value;
            ClipText = value;
            if (value) _full = Text;
            SetProcess(value);
            Refit();
        }
    }
    private bool _ellipsis;
    private string _full = "";
    private string _shown = "";

    /// <summary>Full label text, also while it is shown cut.</summary>
    public string FullText => _ellipsis ? _full : Text;

    /// <inheritdoc/>
    public override void _Ready() => SetProcess(_ellipsis);

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_ellipsis && Text != _shown) { _full = Text; Refit(); }
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (_ellipsis && (what == NotificationResized || what == NotificationThemeChanged)) Refit();
        if (what == NotificationResized && Icon is not null && _keyHint is null) CenterIconGroup();
    }

    private void Refit()
    {
        if (!_ellipsis || Size.X <= 0) return;
        var box = GetThemeStylebox("normal");
        var avail = Size.X - box.GetMinimumSize().X;
        if (Icon is not null) avail -= GetThemeConstant("icon_max_width") + GetThemeConstant("h_separation");
        var fitted = TextFit.Fit(_full, GetThemeFont("font"), GetThemeFontSize("font_size"), avail);
        _shown = fitted;
        if (Text != fitted) Text = fitted;
    }

    /// <summary>Sets a UI icon (white raster, tinted by the theme's icon colours).</summary>
    public void SetUiIcon(string? name, int size = 18)
    {
        Icon = name is null ? null : UiIcons.Icon(name, size, Colors.White);
        _iconSize = size;
        CenterIconGroup();
    }
    private int _iconSize;

    /// <summary>Godot puts a left icon at the button edge and centres only the text. The design keeps icon and label
    /// together in the middle, so the left padding is set to centre the pair.</summary>
    private void CenterIconGroup()
    {
        if (Icon is null || _keyHint is not null || string.IsNullOrEmpty(Text) || IconAlignment != HorizontalAlignment.Left) return;
        var font = GetThemeFont("font");
        var size = GetThemeFontSize("font_size");
        var group = _iconSize + GetThemeConstant("h_separation") + font.GetStringSize(Text, HorizontalAlignment.Left, -1, size).X;
        var left = Size.X > 0 ? Math.Max(16, (Size.X - group) / 2) : 16;
        SetPadding(left, 16);
        Alignment = HorizontalAlignment.Left;
    }

    private void SetPadding(float left, float right)
    {
        var theme = UiTheme.Get();
        foreach (var s in States)
        {
            if (theme.GetStylebox(s, ThemeTypeVariation).Duplicate() is not StyleBox box) continue;
            box.ContentMarginLeft = left;
            box.ContentMarginRight = right;
            AddThemeStyleboxOverride(s, box);
        }
    }

    /// <inheritdoc/>
    public override string _GetTooltip(Vector2 atPosition)
    {
        if (_ellipsis && _shown != _full && _tip is null && _disabledReason is null) return _full;
        return TooltipText;
    }

    private void RefreshTooltipText()
    {
        TooltipText = _disabledReason is not null ? Text + "\n" + _disabledReason : _tip?.PlainText ?? "";
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        if (_disabledReason is not null) return RichTooltip.Build(RichTooltip.Disabled(_tip?.Title ?? Text, _disabledReason, _keyHint));
        if (_tip is not null) return RichTooltip.Build(_tip);
        if (_ellipsis && _shown != _full) return RichTooltip.Build(TooltipSpec.Label(_full, _keyHint));
        return string.IsNullOrEmpty(forText) ? null : RichTooltip.FromText(forText);
    }

    private void RefreshHint()
    {
        if (_keyHint is null)
        {
            if (_hint is not null) { _hint.QueueFree(); _hint = null; }
            foreach (var s in States) RemoveThemeStyleboxOverride(s);
            return;
        }
        if (_hint is null)
        {
            _hint = new Label { MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _hint.AddThemeFontOverride("font", UiFonts.SemiBold);
            _hint.AddThemeFontSizeOverride("font_size", 13);
            AddChild(_hint, false, InternalMode.Front);
            _hint.SetAnchorsPreset(LayoutPreset.RightWide);
        }
        _hint.Text = _keyHint;
        _hint.AddThemeColorOverride("font_color", _kind == ButtonKind.Primary ? UiTokens.OnBrassHint : UiTokens.Text3);
        var w = UiFonts.SemiBold.GetStringSize(_keyHint, HorizontalAlignment.Left, -1, 13).X;
        _hint.OffsetLeft = -(w + 16);
        _hint.OffsetRight = -16;
        // Reserve the hint's width on the right so long labels cut with dots instead of running under it.
        SetPadding(20, 16 + w + 16);
        Alignment = HorizontalAlignment.Left;
    }

    private static readonly string[] States = { "normal", "hover", "pressed", "hover_pressed", "disabled" };
}

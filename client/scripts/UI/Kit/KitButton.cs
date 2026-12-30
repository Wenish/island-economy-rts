using Godot;
using IslandEconomyRTS.Client.Audio;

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
    private HorizontalAlignment? _contentAlignment;
    private int _iconSize;
    private string _laidOutText = "";
    private bool _kitAligned;
    // Stylebox overrides the kit set for its padding, and overrides set from outside that the padding builds on.
    private readonly Dictionary<string, StyleBox> _kitBoxes = new();
    private readonly Dictionary<string, StyleBox> _outsideBoxes = new();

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
            var changed = _kind != value || string.IsNullOrEmpty(ThemeTypeVariation);
            _kind = value;
            ThemeTypeVariation = value switch
            {
                ButtonKind.Primary => UiTheme.PrimaryButton,
                ButtonKind.Ghost => UiTheme.GhostButton,
                ButtonKind.Danger => UiTheme.DangerButton,
                _ => UiTheme.SecondaryButton,
            };
            // The kit's own padding boxes were copied from the old kind: rebuild them from the new one.
            if (changed) DropKitBoxes();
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
    public string? KeyHint { get => _keyHint; set { _keyHint = string.IsNullOrWhiteSpace(value) ? null : value; RefreshHint(); } }

    /// <summary>Where icon and label sit. Default: centred, except buttons with a key hint and no icon (menu entries and
    /// footer primaries), whose label starts at the left. Left puts icon and label at the left edge (order lists),
    /// Center keeps them centred next to a key hint (O02 Resume, S05 Attack move).</summary>
    public HorizontalAlignment ContentAlignment
    {
        get => _contentAlignment ?? (_keyHint is not null && Icon is null ? HorizontalAlignment.Left : HorizontalAlignment.Center);
        set { _contentAlignment = value; ApplyLayout(); }
    }

    /// <summary>Sound of a press (null = none). An interface sound that the press itself plays replaces it.</summary>
    public SoundId? ClickSound { get; set; } = SoundId.Click;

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
            UpdateProcessing();
            Refit();
        }
    }
    private bool _ellipsis;
    private string _full = "";
    private string _shown = "";

    /// <summary>Full label text, also while it is shown cut.</summary>
    public string FullText => _ellipsis ? (Text != _shown ? Text : _full) : Text;

    /// <inheritdoc/>
    public override void _Ready() => UpdateProcessing();

    // Text set from outside is noticed here: the cut takes it as the new full text, the icon group re-centres.
    private void UpdateProcessing() => SetProcess(_ellipsis || Icon is not null);

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_ellipsis && Text != _shown) { _full = Text; Refit(); }
        if (Icon is not null && Text != _laidOutText) ApplyLayout();
    }

    /// <inheritdoc/>
    public override void _Notification(int what)
    {
        if (_ellipsis && (what == NotificationResized || what == NotificationThemeChanged)) Refit();
        if (what == NotificationResized && Icon is not null) ApplyLayout();
    }

    private void Refit()
    {
        if (!_ellipsis || Size.X <= 0) return;
        // Text set from outside since the last fit (a resize can come before _Process sees it).
        if (Text != _shown) _full = Text;
        var box = GetThemeStylebox("normal");
        var avail = Size.X - box.GetMinimumSize().X;
        if (Icon is not null) avail -= IconWidth() + GetThemeConstant("h_separation");
        var fitted = TextFit.Fit(_full, GetThemeFont("font"), GetThemeFontSize("font_size"), avail);
        _shown = fitted;
        if (Text != fitted) Text = fitted;
    }

    /// <summary>Sets a UI icon (white raster, tinted by the theme's icon colours).</summary>
    public void SetUiIcon(string? name, int size = 18)
    {
        Icon = name is null ? null : UiIcons.Icon(name, size, Colors.White);
        _iconSize = name is null ? 0 : size;
        UpdateProcessing();
        ApplyLayout();
    }

    /// <summary>Pads the label so it sits where <see cref="ContentAlignment"/> says, next to the key hint. Godot puts a
    /// left icon at the button edge and centres only the text, so a centred icon group is padded from the left.</summary>
    private void ApplyLayout()
    {
        _laidOutText = Text;
        var hintWidth = _keyHint is null ? 0f : UiFonts.SemiBold.GetStringSize(_keyHint, HorizontalAlignment.Left, -1, 13).X;
        var reserve = _keyHint is null ? 0f : 16 + hintWidth + 16;
        var right = Math.Max(16f, reserve);
        // A plain button that someone else left aligned (rows, tiles) keeps that.
        if (_contentAlignment is null && !_kitAligned && Alignment == HorizontalAlignment.Left && _keyHint is null)
            _contentAlignment = HorizontalAlignment.Left;
        var align = ContentAlignment;
        var hasIcon = Icon is not null && IconAlignment == HorizontalAlignment.Left;

        if (align == HorizontalAlignment.Left)
        {
            if (_keyHint is null && !hasIcon) { DropKitBoxes(); return; }
            SetPadding(_keyHint is null ? 16 : 20, right);
            SetAlignment(HorizontalAlignment.Left);
        }
        else if (hasIcon && !string.IsNullOrEmpty(Text))
        {
            var font = GetThemeFont("font");
            var size = GetThemeFontSize("font_size");
            var group = IconWidth() + GetThemeConstant("h_separation") + font.GetStringSize(Text, HorizontalAlignment.Left, -1, size).X;
            var left = Size.X > 0 ? (Size.X - group) / 2 : 16;
            if (Size.X > 0 && left + group > Size.X - right) left = Size.X - right - group;
            SetPadding(Math.Max(16, left), right);
            SetAlignment(HorizontalAlignment.Left);
        }
        else if (reserve > 0)
        {
            // Symmetric padding keeps the label in the middle and clear of the hint.
            SetPadding(reserve, reserve);
            SetAlignment(HorizontalAlignment.Center);
        }
        else
        {
            DropKitBoxes();
            if (_kitAligned) SetAlignment(HorizontalAlignment.Center);
            _kitAligned = false;
        }
    }

    private float IconWidth()
    {
        if (Icon is null) return 0;
        if (_iconSize > 0) return _iconSize;
        var max = GetThemeConstant("icon_max_width");
        return max > 0 ? Math.Min(max, Icon.GetWidth()) : Icon.GetWidth();
    }

    private void SetAlignment(HorizontalAlignment a)
    {
        _kitAligned = a != HorizontalAlignment.Center || _kitAligned;
        if (Alignment != a) Alignment = a;
    }

    private void SetPadding(float left, float right)
    {
        var theme = UiTheme.Get();
        foreach (var s in States)
        {
            // An override that the kit did not set came from outside: keep its look, only change the padding.
            if (HasThemeStyleboxOverride(s) && (!_kitBoxes.TryGetValue(s, out var own) || !ReferenceEquals(own, GetThemeStylebox(s))))
                _outsideBoxes[s] = GetThemeStylebox(s);
            var source = _outsideBoxes.TryGetValue(s, out var outside) ? outside : theme.GetStylebox(s, ThemeTypeVariation);
            if (_kitBoxes.TryGetValue(s, out var current) && ReferenceEquals(current, GetThemeStylebox(s))
                && Math.Abs(current.ContentMarginLeft - left) < 0.5f && Math.Abs(current.ContentMarginRight - right) < 0.5f) continue;
            if (source.Duplicate() is not StyleBox box) continue;
            box.ContentMarginLeft = left;
            box.ContentMarginRight = right;
            _kitBoxes[s] = box;
            AddThemeStyleboxOverride(s, box);
        }
    }

    /// <summary>Removes only the padding overrides the kit set (outside overrides come back).</summary>
    private void DropKitBoxes()
    {
        foreach (var (s, box) in _kitBoxes)
        {
            if (!HasThemeStyleboxOverride(s) || !ReferenceEquals(GetThemeStylebox(s), box)) continue;
            if (_outsideBoxes.TryGetValue(s, out var outside)) AddThemeStyleboxOverride(s, outside);
            else RemoveThemeStyleboxOverride(s);
        }
        _kitBoxes.Clear();
    }

    /// <inheritdoc/>
    public override string _GetTooltip(Vector2 atPosition)
    {
        if (_ellipsis && _shown != _full && _tip is null && _disabledReason is null) return _full;
        return TooltipText;
    }

    private void RefreshTooltipText()
    {
        var details = _tip?.PlainText;
        TooltipText = _disabledReason is null ? details ?? "" : (details ?? Text) + "\n" + _disabledReason;
    }

    /// <inheritdoc/>
    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        if (_disabledReason is not null)
        {
            var tip = _tip ?? new TooltipSpec(Text);
            return RichTooltip.Build(tip with { Hotkey = tip.Hotkey ?? _keyHint }, _disabledReason);
        }
        if (_tip is not null) return RichTooltip.Build(_tip);
        if (_ellipsis && _shown != _full) return RichTooltip.Build(TooltipSpec.Label(_full, _keyHint));
        return string.IsNullOrEmpty(forText) ? null : RichTooltip.FromText(forText);
    }

    private void RefreshHint()
    {
        if (_keyHint is null)
        {
            if (_hint is not null) { _hint.QueueFree(); _hint = null; }
        }
        else
        {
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
            _hint.Modulate = new Color(1, 1, 1, Disabled ? 0.45f : 1f);
            var w = UiFonts.SemiBold.GetStringSize(_keyHint, HorizontalAlignment.Left, -1, 13).X;
            _hint.OffsetLeft = -(w + 16);
            _hint.OffsetRight = -16;
        }
        // Reserve the hint's width on the right so long labels cut with dots instead of running under it.
        ApplyLayout();
    }

    private static readonly string[] States = { "normal", "hover", "pressed", "hover_pressed", "disabled" };
}

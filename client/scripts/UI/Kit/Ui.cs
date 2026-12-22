using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Short static factories for building views in code. Everything returned is themed by
/// <see cref="UiTheme"/>; root nodes still need <c>Theme = UiTheme.Get()</c>. See Kit/README.md.</summary>
public static class Ui
{
    // ---- Text -----------------------------------------------------------------------------------------

    /// <summary>Label in a <see cref="TextStyle"/>. <paramref name="color"/> overrides the style's default colour.
    /// Single-line labels cut with three dots when <paramref name="ellipsis"/> is set and show the full text in a
    /// tooltip.</summary>
    public static KitLabel Text(string text, TextStyle style = TextStyle.Body, Color? color = null, bool ellipsis = false)
    {
        var l = new KitLabel { Text = text, Ellipsis = ellipsis };
        Style(l, style, color);
        return l;
    }

    /// <summary>Multi-line text that wraps (never cuts). Give it a width through the layout.</summary>
    public static KitLabel Paragraph(string text, TextStyle style = TextStyle.Small, Color? color = null)
    {
        var l = Text(text, style, color);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        l.CustomMinimumSize = new Vector2(40, 0);
        return l;
    }

    /// <summary>Overline: uppercase, tracking 1.2, text3. Section labels ("HOST ADDRESS") and table headers
    /// (<paramref name="small"/> = 11 px).</summary>
    public static KitLabel Overline(string text, bool small = false)
    {
        var l = Text(text, small ? TextStyle.OverlineSmall : TextStyle.Overline);
        l.Uppercase = true;
        return l;
    }

    /// <summary>Applies font, size and colour of <paramref name="style"/> to any label.</summary>
    public static void Style(Label label, TextStyle style, Color? color = null)
    {
        var (font, size) = UiFonts.Of(style);
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? UiFonts.ColorOf(style));
        if (style is TextStyle.Overline or TextStyle.OverlineSmall) label.Uppercase = true;
    }

    /// <summary>Sets only the colour of a label.</summary>
    public static void Tint(Label label, Color color) => label.AddThemeColorOverride("font_color", color);

    // ---- Buttons --------------------------------------------------------------------------------------

    /// <summary>Button of a kind. <paramref name="onPressed"/> may be null (wire later).
    /// <paramref name="key"/> shows the hotkey at the right edge. <paramref name="icon"/> is a UI icon name.
    /// <paramref name="tip"/> is the tooltip, <paramref name="disabledReason"/> disables it and says why.</summary>
    public static KitButton Btn(string text, ButtonKind kind = ButtonKind.Secondary, Action? onPressed = null,
        string? key = null, string? icon = null, TooltipSpec? tip = null, string? disabledReason = null,
        ButtonSize size = ButtonSize.Regular)
    {
        var b = new KitButton(text, kind, size) { KeyHint = key, Tip = tip };
        if (icon is not null) b.SetUiIcon(icon);
        if (onPressed is not null) b.Pressed += onPressed;
        if (disabledReason is not null) b.DisabledReason = disabledReason;
        return b;
    }

    /// <summary>Brass primary button. One per view.</summary>
    public static KitButton Primary(string text, Action? onPressed = null, string? key = "Enter", string? icon = null,
        ButtonSize size = ButtonSize.Regular) => Btn(text, ButtonKind.Primary, onPressed, key, icon, size: size);

    /// <summary>Secondary button.</summary>
    public static KitButton Secondary(string text, Action? onPressed = null, string? key = null, string? icon = null,
        ButtonSize size = ButtonSize.Regular) => Btn(text, ButtonKind.Secondary, onPressed, key, icon, size: size);

    /// <summary>Ghost button (Back, Show on map).</summary>
    public static KitButton Ghost(string text, Action? onPressed = null, string? key = null, string? icon = null,
        ButtonSize size = ButtonSize.Regular) => Btn(text, ButtonKind.Ghost, onPressed, key, icon, size: size);

    /// <summary>Danger outline button. Always open a confirmation from <paramref name="onPressed"/>.</summary>
    public static KitButton Danger(string text, Action? onPressed = null, string? key = null, string? icon = null,
        ButtonSize size = ButtonSize.Regular) => Btn(text, ButtonKind.Danger, onPressed, key, icon, size: size);

    /// <summary>40 x 36 icon button with a label tooltip (name + hotkey). <paramref name="bare"/> drops the ground
    /// (close X, row menu).</summary>
    public static KitButton IconBtn(string icon, string label, Action? onPressed = null, string? hotkey = null,
        bool bare = false, int iconSize = 20)
    {
        var b = new KitButton("", ButtonKind.Secondary, ButtonSize.Compact)
        {
            ThemeTypeVariation = bare ? UiTheme.BareIconButton : UiTheme.IconButton,
            Tip = TooltipSpec.Label(label, hotkey),
            IconAlignment = HorizontalAlignment.Center,
            ExpandIcon = false,
        };
        b.AddThemeConstantOverride("icon_max_width", iconSize);
        b.SetUiIcon(icon, iconSize);
        b.CustomMinimumSize = bare ? new Vector2(iconSize + 8, iconSize + 8) : new Vector2(40, 36);
        if (onPressed is not null) b.Pressed += onPressed;
        return b;
    }

    /// <summary>Filter chip (All, Deficit, Raw). Toggle; put several in one ButtonGroup for single choice.</summary>
    public static KitButton Chip(string text, bool pressed = false, ButtonGroup? group = null)
    {
        var b = new KitButton(text) { ThemeTypeVariation = UiTheme.ChipButton, ToggleMode = true, ButtonPressed = pressed, ButtonGroup = group };
        b.CustomMinimumSize = new Vector2(0, 28);
        return b;
    }

    /// <summary>Transparent full-width row button for lists; toggle mode shows the selected state.</summary>
    public static KitButton Row(string text = "", int height = UiTokens.RowHeightCompact)
    {
        var b = new KitButton(text) { ThemeTypeVariation = UiTheme.RowButton, Alignment = HorizontalAlignment.Left };
        b.CustomMinimumSize = new Vector2(0, height);
        b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return b;
    }

    // ---- Icons ----------------------------------------------------------------------------------------

    /// <summary>UI icon as TextureRect, <paramref name="size"/> px square, tinted (default text colour).</summary>
    public static TextureRect Icon(string name, int size = 20, Color? tint = null) =>
        IconRect(UiIcons.Icon(name, size, Colors.White), size, tint ?? UiTokens.Text);

    /// <summary>Goods icon (full colour) as TextureRect. Unknown ids show an empty square of the same size.</summary>
    public static TextureRect Goods(string resourceId, int size = 32) => IconRect(UiIcons.Goods(resourceId, size), size, null);

    private static TextureRect IconRect(Texture2D? tex, int size, Color? tint)
    {
        var r = new TextureRect
        {
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        if (tint is { } c) r.SelfModulate = c;
        return r;
    }

    // ---- Small widgets --------------------------------------------------------------------------------

    /// <summary>Keycap ("Esc", "B").</summary>
    public static Keycap Key(string key) => new(key);

    /// <summary>Status pill ("Ready", "Waits for Wool").</summary>
    public static Pill Status(string text, Tone tone = Tone.Neutral, int height = 22) => new(text, tone, height);

    /// <summary>"i" tooltip trigger.</summary>
    public static InfoDot Info(string title, string body, string? footer = null) => new(new TooltipSpec(title, body, footer));

    /// <summary>Toggle switch with the label on its right.</summary>
    public static ToggleSwitch Toggle(string label, bool on = false, Action<bool>? onToggled = null)
    {
        var t = new ToggleSwitch(label, on);
        if (onToggled is not null) t.Toggled += v => onToggled(v);
        return t;
    }

    /// <summary>Toggle row: switch, label and an optional info dot with a mechanic tooltip.</summary>
    public static HBoxContainer ToggleRow(string label, bool on, Action<bool>? onToggled = null, TooltipSpec? info = null)
    {
        var row = HBox(12);
        row.AddChild(Toggle(label, on, onToggled));
        if (info is not null) row.AddChild(new InfoDot(info));
        return row;
    }

    /// <summary>Text field (40 px, bg well). <paramref name="placeholder"/> in text3.</summary>
    public static LineEdit Input(string text = "", string placeholder = "", int maxLength = 0)
    {
        var e = new LineEdit { Text = text, PlaceholderText = placeholder, MaxLength = maxLength, CustomMinimumSize = new Vector2(0, UiTokens.InputHeight) };
        e.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return e;
    }

    /// <summary>Marks a text field as invalid (danger outline) or valid again.</summary>
    public static void SetError(LineEdit input, bool error) => input.ThemeTypeVariation = error ? UiTheme.LineEditError : "";

    /// <summary>Slider with the brass fill. Pair it with a value label right of it.</summary>
    public static HSlider Slider(double min, double max, double value, double step = 1)
    {
        var s = new HSlider { MinValue = min, MaxValue = max, Step = step, Value = value, CustomMinimumSize = new Vector2(0, 24) };
        s.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        s.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return s;
    }

    // ---- Layout ---------------------------------------------------------------------------------------

    /// <summary>Horizontal box with <paramref name="gap"/> px separation.</summary>
    public static HBoxContainer HBox(int gap = UiTokens.S8, params Control[] children)
    {
        var b = new HBoxContainer();
        b.AddThemeConstantOverride("separation", gap);
        foreach (var c in children) b.AddChild(c);
        return b;
    }

    /// <summary>Vertical box with <paramref name="gap"/> px separation.</summary>
    public static VBoxContainer VBox(int gap = UiTokens.S8, params Control[] children)
    {
        var b = new VBoxContainer();
        b.AddThemeConstantOverride("separation", gap);
        foreach (var c in children) b.AddChild(c);
        return b;
    }

    /// <summary>Padding container (left, top, right, bottom; pass one value for all sides).</summary>
    public static MarginContainer Pad(Control child, int left, int? top = null, int? right = null, int? bottom = null)
    {
        var m = new MarginContainer();
        m.AddThemeConstantOverride("margin_left", left);
        m.AddThemeConstantOverride("margin_top", top ?? left);
        m.AddThemeConstantOverride("margin_right", right ?? left);
        m.AddThemeConstantOverride("margin_bottom", bottom ?? top ?? left);
        m.AddChild(child);
        return m;
    }

    /// <summary>Panel of a theme kind (<see cref="UiTheme.SurfacePanel"/>, <see cref="UiTheme.CardPanel"/>, ...).</summary>
    public static PanelContainer Panel(string kind = UiTheme.SurfacePanel, Control? child = null)
    {
        var p = new PanelContainer { ThemeTypeVariation = kind };
        if (child is not null) p.AddChild(child);
        return p;
    }

    /// <summary>Surface panel with a Spectral 20 title and a content box.</summary>
    public static PanelContainer TitledPanel(string title, out VBoxContainer content, int gap = UiTokens.S12)
    {
        content = VBox(gap);
        content.AddChild(Text(title, TextStyle.PanelTitle));
        return Panel(UiTheme.SurfacePanel, content);
    }

    /// <summary>Flexible spacer that eats free space in a box.</summary>
    public static Control Spacer() => new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>Fixed gap.</summary>
    public static Control Gap(int w, int h = 0) => new() { CustomMinimumSize = new Vector2(w, h), MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>1 px horizontal divider in line colour.</summary>
    public static ColorRect Divider() => new() { Color = UiTokens.Line, CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

    /// <summary>1 px vertical divider, <paramref name="height"/> px tall (top bar groups).</summary>
    public static ColorRect VDivider(int height = 24) => new() { Color = UiTokens.Line, CustomMinimumSize = new Vector2(1, height), MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };

    /// <summary>Full-rect scrim for modals (scrim colour at <paramref name="alpha"/>), stops clicks.</summary>
    public static ColorRect Scrim(float alpha = UiTokens.ScrimAlpha)
    {
        var r = new ColorRect { Color = new Color(UiTokens.Scrim, alpha), MouseFilter = Control.MouseFilterEnum.Stop };
        r.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return r;
    }

    /// <summary>Line of text explaining why the primary next to it is disabled (rule 2), text3 13.</summary>
    public static KitLabel Reason(string text) => Text(text, TextStyle.Small, UiTokens.Text3);
}

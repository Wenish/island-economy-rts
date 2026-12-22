using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Code-built theme from the Penpot design system (docs/ui-design, DD-087). Every root UI node sets
/// <c>Theme = UiTheme.Get()</c>. Button kinds and panel kinds are theme type variations, set them through the kit
/// (<see cref="Ui.Btn"/>, <see cref="Ui.Panel"/>) or with <c>ThemeTypeVariation = UiTheme.PrimaryButton</c>.</summary>
public static class UiTheme
{
    /// <summary>Brass primary button, exactly one per view.</summary>
    public const string PrimaryButton = "PrimaryButton";
    /// <summary>Raised secondary button (same as a plain Button).</summary>
    public const string SecondaryButton = "SecondaryButton";
    /// <summary>Text-only ghost button (Back, jumps inside lists).</summary>
    public const string GhostButton = "GhostButton";
    /// <summary>Outline danger button, always followed by a confirmation.</summary>
    public const string DangerButton = "DangerButton";
    /// <summary>40 x 36 icon button (top bar, dock, window buttons).</summary>
    public const string IconButton = "IconButton";
    /// <summary>Transparent icon button without ground (close X, row menu).</summary>
    public const string BareIconButton = "BareIconButton";
    /// <summary>Full-width list row button: transparent, raised on hover and when pressed (toggle = selected).</summary>
    public const string RowButton = "RowButton";
    /// <summary>Filter chip (r14, surface2, raised + outline when pressed).</summary>
    public const string ChipButton = "ChipButton";
    /// <summary>Segment inside a <see cref="SegmentedControl"/>.</summary>
    public const string SegmentButton = "SegmentButton";
    /// <summary>Dropdown / select trigger (input well with chevron).</summary>
    public const string SelectButton = "SelectButton";
    /// <summary>Text field with the error outline.</summary>
    public const string LineEditError = "LineEditError";
    /// <summary>Surface panel (menus, chat, details): surface, line border, r6, padding 16.</summary>
    public const string SurfacePanel = "SurfacePanel";
    /// <summary>Card: surface2, r6, padding 12, no border.</summary>
    public const string CardPanel = "CardPanel";
    /// <summary>In-game window frame: surface, line border, r10, shadow, no padding.</summary>
    public const string WindowPanel = "WindowPanel";
    /// <summary>Dialog frame: surface, lineStrong border, r6, shadow, no padding.</summary>
    public const string DialogPanel = "DialogPanel";
    /// <summary>Input well panel: bg fill, line border, r4.</summary>
    public const string InsetPanel = "InsetPanel";
    /// <summary>Transparent panel with no padding (layout only).</summary>
    public const string ClearPanel = "ClearPanel";
    /// <summary>Tooltip / popup ground (custom tooltips and dropdown lists).</summary>
    public const string PopupPanelKind = "PopupSurface";
    /// <summary>Top bar ground: surface at 97 % with a bottom line.</summary>
    public const string TopBarPanel = "TopBarPanel";

    private static Theme? _theme;

    /// <summary>The shared theme instance.</summary>
    public static Theme Get() => _theme ??= Create();

    private static Theme Create()
    {
        var t = new Theme { DefaultFont = UiFonts.Regular, DefaultFontSize = 15 };
        Labels(t);
        Buttons(t);
        Inputs(t);
        Toggles(t);
        Tabs(t);
        Panels(t);
        Scroll(t);
        Bars(t);
        Popups(t);
        return t;
    }

    private static void Labels(Theme t)
    {
        t.SetColor("font_color", "Label", UiTokens.Text);
        t.SetColor("font_shadow_color", "Label", Colors.Transparent);
        t.SetColor("default_color", "RichTextLabel", UiTokens.Text);
        t.SetFont("normal_font", "RichTextLabel", UiFonts.Regular);
        t.SetFont("bold_font", "RichTextLabel", UiFonts.Bold);
        t.SetFont("mono_font", "RichTextLabel", UiFonts.RegularTabular);
        t.SetColor("font_color", "LinkButton", UiTokens.Focus);
        t.SetColor("font_hover_color", "LinkButton", UiTokens.Text);
        t.SetFont("font", "LinkButton", UiFonts.Bold);
        t.SetFontSize("font_size", "LinkButton", 13);
    }

    private static void ButtonColors(Theme t, string type, Color normal, Color hover, Color disabled, Color? pressed = null)
    {
        foreach (var (prefix, c) in new[] { ("font", normal), ("icon", normal) })
        {
            t.SetColor($"{prefix}_color", type, c);
            t.SetColor($"{prefix}_normal_color", type, c);
            t.SetColor($"{prefix}_focus_color", type, c);
        }
        foreach (var prefix in new[] { "font", "icon" })
        {
            t.SetColor($"{prefix}_hover_color", type, hover);
            t.SetColor($"{prefix}_pressed_color", type, pressed ?? hover);
            t.SetColor($"{prefix}_hover_pressed_color", type, pressed ?? hover);
            t.SetColor($"{prefix}_disabled_color", type, disabled);
        }
        t.SetColor("font_outline_color", type, Colors.Transparent);
    }

    private static void ButtonStyles(Theme t, string type, StyleBox normal, StyleBox hover, StyleBox pressed, StyleBox disabled, int radius = UiTokens.RadiusInput)
    {
        t.SetStylebox("normal", type, normal);
        t.SetStylebox("hover", type, hover);
        t.SetStylebox("pressed", type, pressed);
        t.SetStylebox("hover_pressed", type, pressed);
        t.SetStylebox("disabled", type, disabled);
        t.SetStylebox("focus", type, UiStyles.FocusRing(radius));
    }

    private static void Buttons(Theme t)
    {
        const int padH = 16, padV = 8;
        var r = UiTokens.RadiusInput;

        // Plain Button = secondary.
        foreach (var type in new[] { "Button", SecondaryButton })
        {
            if (type != "Button") t.SetTypeVariation(type, "Button");
            ButtonStyles(t, type,
                UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, r, padH, padV),
                UiStyles.Box(UiTokens.RaisedHover, UiTokens.LineStrong, 1, r, padH, padV),
                UiStyles.Box(UiTokens.Surface2, UiTokens.Text3, 1, r, padH, padV),
                UiStyles.Box(new Color(UiTokens.Raised, 0.45f), new Color(UiTokens.LineStrong, 0.45f), 1, r, padH, padV));
            ButtonColors(t, type, UiTokens.Text, UiTokens.Text, new Color(UiTokens.Text, 0.45f));
        }
        t.SetFont("font", "Button", UiFonts.SemiBold);
        t.SetFontSize("font_size", "Button", 15);
        t.SetConstant("h_separation", "Button", 8);
        t.SetConstant("icon_max_width", "Button", 20);

        t.SetTypeVariation(PrimaryButton, "Button");
        ButtonStyles(t, PrimaryButton,
            UiStyles.Box(UiTokens.Brass, null, 0, r, padH, padV),
            UiStyles.Box(UiTokens.BrassHover, null, 0, r, padH, padV),
            UiStyles.Box(UiTokens.BrassPressed, null, 0, r, padH, padV),
            UiStyles.Box(UiTokens.BrassDisabled, null, 0, r, padH, padV));
        ButtonColors(t, PrimaryButton, UiTokens.OnBrass, UiTokens.OnBrass, UiTokens.OnBrassDisabled);
        t.SetFont("font", PrimaryButton, UiFonts.Bold);

        t.SetTypeVariation(GhostButton, "Button");
        ButtonStyles(t, GhostButton,
            UiStyles.Empty(padH, padV),
            UiStyles.Box(UiTokens.Raised, null, 0, r, padH, padV),
            UiStyles.Box(UiTokens.Surface2, null, 0, r, padH, padV),
            UiStyles.Empty(padH, padV));
        ButtonColors(t, GhostButton, UiTokens.Text2, UiTokens.Text, new Color(UiTokens.Text2, 0.45f));

        t.SetTypeVariation(DangerButton, "Button");
        ButtonStyles(t, DangerButton,
            UiStyles.Outline(UiTokens.Danger, 1, r, padH, padV),
            UiStyles.Box(new Color(UiTokens.Danger, 0.12f), UiTokens.Danger, 1, r, padH, padV),
            UiStyles.Box(new Color(UiTokens.Danger, 0.22f), UiTokens.Danger, 1, r, padH, padV),
            UiStyles.Outline(new Color(UiTokens.Danger, 0.45f), 1, r, padH, padV));
        ButtonColors(t, DangerButton, UiTokens.DangerLabel, UiTokens.DangerLabel, new Color(UiTokens.DangerLabel, 0.45f));

        t.SetTypeVariation(IconButton, "Button");
        ButtonStyles(t, IconButton,
            UiStyles.Box(UiTokens.Surface2, null, 0, r, 10, 8),
            UiStyles.Box(UiTokens.Raised, null, 0, r, 10, 8),
            UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, r, 10, 8),
            UiStyles.Box(new Color(UiTokens.Surface2, 0.5f), null, 0, r, 10, 8));
        ButtonColors(t, IconButton, UiTokens.Text, UiTokens.Text, UiTokens.Text3);

        t.SetTypeVariation(BareIconButton, "Button");
        ButtonStyles(t, BareIconButton,
            UiStyles.Empty(4, 4),
            UiStyles.Box(UiTokens.Raised, null, 0, r, 4, 4),
            UiStyles.Box(UiTokens.Surface2, null, 0, r, 4, 4),
            UiStyles.Empty(4, 4));
        ButtonColors(t, BareIconButton, UiTokens.Text2, UiTokens.Text, UiTokens.Text3);

        t.SetTypeVariation(RowButton, "Button");
        ButtonStyles(t, RowButton,
            UiStyles.Empty(16, 0),
            UiStyles.Box(new Color(UiTokens.Raised, 0.6f), null, 0, r, 16, 0),
            UiStyles.Box(UiTokens.Raised, null, 0, r, 16, 0),
            UiStyles.Empty(16, 0));
        ButtonColors(t, RowButton, UiTokens.Text, UiTokens.Text, UiTokens.Text3);
        t.SetConstant("align_to_largest_stylebox", RowButton, 1);

        t.SetTypeVariation(ChipButton, "Button");
        ButtonStyles(t, ChipButton,
            UiStyles.Box(UiTokens.Surface2, null, 0, 14, 12, 4),
            UiStyles.Box(UiTokens.Raised, null, 0, 14, 12, 4),
            UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, 14, 12, 4),
            UiStyles.Box(new Color(UiTokens.Surface2, 0.5f), null, 0, 14, 12, 4), 14);
        ButtonColors(t, ChipButton, UiTokens.Text2, UiTokens.Text, UiTokens.Text3, UiTokens.Text);
        t.SetFontSize("font_size", ChipButton, 13);

        t.SetTypeVariation(SegmentButton, "Button");
        ButtonStyles(t, SegmentButton,
            UiStyles.Empty(12, 4),
            UiStyles.Box(new Color(UiTokens.Raised, 0.5f), null, 0, 3, 12, 4),
            UiStyles.Box(UiTokens.Raised, UiTokens.LineStrong, 1, 3, 12, 4),
            UiStyles.Empty(12, 4), 3);
        ButtonColors(t, SegmentButton, UiTokens.Text3, UiTokens.Text2, new Color(UiTokens.Text3, 0.5f), UiTokens.Text);
        t.SetFontSize("font_size", SegmentButton, 14);

        t.SetTypeVariation(SelectButton, "Button");
        ButtonStyles(t, SelectButton,
            UiStyles.Input(),
            UiStyles.Input(UiTokens.LineStrong),
            UiStyles.Input(UiTokens.Focus),
            UiStyles.Box(new Color(UiTokens.Bg, 0.6f), new Color(UiTokens.Line, 0.6f), 1, r, 12, 9));
        ButtonColors(t, SelectButton, UiTokens.Text, UiTokens.Text, UiTokens.Text3);
        t.SetFont("font", SelectButton, UiFonts.Regular);
    }

    private static void Inputs(Theme t)
    {
        foreach (var type in new[] { "LineEdit", "TextEdit" })
        {
            t.SetStylebox("normal", type, UiStyles.Input());
            t.SetStylebox("focus", type, UiStyles.Outline(UiTokens.Focus, 1, UiTokens.RadiusInput));
            t.SetStylebox("read_only", type, UiStyles.Box(new Color(UiTokens.Bg, 0.6f), new Color(UiTokens.Line, 0.6f), 1, UiTokens.RadiusInput, 12, 9));
            t.SetColor("font_color", type, UiTokens.Text);
            t.SetColor("font_readonly_color", type, UiTokens.Text2);
            t.SetColor("font_placeholder_color", type, UiTokens.Text3);
            t.SetColor("caret_color", type, UiTokens.Text);
            t.SetColor("selection_color", type, new Color(UiTokens.Focus, 0.3f));
            t.SetColor("font_selected_color", type, UiTokens.Text);
            t.SetFont("font", type, UiFonts.Regular);
            t.SetFontSize("font_size", type, 15);
        }
        t.SetTypeVariation(LineEditError, "LineEdit");
        t.SetStylebox("normal", LineEditError, UiStyles.Input(UiTokens.Danger));
        t.SetStylebox("focus", LineEditError, UiStyles.Outline(UiTokens.Danger, 1, UiTokens.RadiusInput));

        // OptionButton (legacy selects; new code uses Dropdown).
        t.SetStylebox("normal", "OptionButton", UiStyles.Input());
        t.SetStylebox("hover", "OptionButton", UiStyles.Input(UiTokens.LineStrong));
        t.SetStylebox("pressed", "OptionButton", UiStyles.Input(UiTokens.Focus));
        t.SetStylebox("hover_pressed", "OptionButton", UiStyles.Input(UiTokens.Focus));
        t.SetStylebox("disabled", "OptionButton", UiStyles.Box(new Color(UiTokens.Bg, 0.6f), new Color(UiTokens.Line, 0.6f), 1, UiTokens.RadiusInput, 12, 9));
        t.SetStylebox("focus", "OptionButton", UiStyles.FocusRing());
        ButtonColors(t, "OptionButton", UiTokens.Text, UiTokens.Text, UiTokens.Text3);
        t.SetFont("font", "OptionButton", UiFonts.Regular);
        if (UiIcons.Icon("chevronDown", 18, UiTokens.Text2) is { } arrow) t.SetIcon("arrow", "OptionButton", arrow);
        t.SetConstant("arrow_margin", "OptionButton", 12);

        // SpinBox keeps the LineEdit look; the design's stepper is Kit.Stepper.
        if (UiIcons.Icon("chevronDown", 14, UiTokens.Text2) is { } down) t.SetIcon("updown", "SpinBox", down);
    }

    private static void Toggles(Theme t)
    {
        // Toggle switch (CheckButton): 36 x 20, brass on with dark knob, raised off with grey knob.
        var on = """<svg xmlns="http://www.w3.org/2000/svg" width="36" height="20"><rect width="36" height="20" rx="10" fill="#C9A24A"/><circle cx="26" cy="10" r="7" fill="#1B150A"/></svg>""";
        var off = """<svg xmlns="http://www.w3.org/2000/svg" width="36" height="20"><rect x="0.5" y="0.5" width="35" height="19" rx="9.5" fill="#22343E" stroke="#3D5662"/><circle cx="10" cy="10" r="7" fill="#AEB6B2"/></svg>""";
        var onDis = on.Replace("#C9A24A", "#5A4D2E");
        var offDis = off.Replace("#AEB6B2", "#5C6764");
        SetIcon(t, "checked", "CheckButton", UiIcons.FromSvg("toggle_on", on, 36, 36));
        SetIcon(t, "unchecked", "CheckButton", UiIcons.FromSvg("toggle_off", off, 36, 36));
        SetIcon(t, "checked_disabled", "CheckButton", UiIcons.FromSvg("toggle_on_d", onDis, 36, 36));
        SetIcon(t, "unchecked_disabled", "CheckButton", UiIcons.FromSvg("toggle_off_d", offDis, 36, 36));

        // Checkbox and radio (CheckBox).
        var boxOff = """<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18"><rect x="1" y="1" width="16" height="16" rx="3" fill="#0E171C" stroke="#3D5662" stroke-width="2"/></svg>""";
        var boxOn = """<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18"><rect width="18" height="18" rx="4" fill="#C9A24A"/><path d="M4.5 9.5l3 3 6-7" fill="none" stroke="#1B150A" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/></svg>""";
        var radioOff = """<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18"><circle cx="9" cy="9" r="8" fill="none" stroke="#3D5662" stroke-width="2"/></svg>""";
        var radioOn = """<svg xmlns="http://www.w3.org/2000/svg" width="18" height="18"><circle cx="9" cy="9" r="8" fill="none" stroke="#C9A24A" stroke-width="2"/><circle cx="9" cy="9" r="4" fill="#C9A24A"/></svg>""";
        SetIcon(t, "unchecked", "CheckBox", UiIcons.FromSvg("check_off", boxOff, 18, 18));
        SetIcon(t, "checked", "CheckBox", UiIcons.FromSvg("check_on", boxOn, 18, 18));
        SetIcon(t, "unchecked_disabled", "CheckBox", UiIcons.FromSvg("check_off", boxOff, 18, 18));
        SetIcon(t, "checked_disabled", "CheckBox", UiIcons.FromSvg("check_on", boxOn, 18, 18));
        SetIcon(t, "radio_unchecked", "CheckBox", UiIcons.FromSvg("radio_off", radioOff, 18, 18));
        SetIcon(t, "radio_checked", "CheckBox", UiIcons.FromSvg("radio_on", radioOn, 18, 18));
        SetIcon(t, "radio_unchecked_disabled", "CheckBox", UiIcons.FromSvg("radio_off", radioOff, 18, 18));
        SetIcon(t, "radio_checked_disabled", "CheckBox", UiIcons.FromSvg("radio_on", radioOn, 18, 18));
        foreach (var type in new[] { "CheckBox", "CheckButton" })
        {
            var empty = UiStyles.Empty(0, 4);
            foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) t.SetStylebox(state, type, empty);
            t.SetStylebox("focus", type, UiStyles.FocusRing());
            ButtonColors(t, type, UiTokens.Text, UiTokens.Text, UiTokens.Text3);
            t.SetFont("font", type, UiFonts.Regular);
            t.SetConstant("h_separation", type, 12);
            t.SetConstant("icon_max_width", type, 0);
        }
    }

    private static void SetIcon(Theme t, string name, string type, Texture2D? tex)
    {
        if (tex is not null) t.SetIcon(name, type, tex);
    }

    private static void Tabs(Theme t)
    {
        var selected = UiStyles.Box(Colors.Transparent, null, 0, 0, 14, 9);
        selected.BorderColor = UiTokens.Brass;
        selected.BorderWidthBottom = 3;
        selected.DrawCenter = false;
        var plain = UiStyles.Empty(14, 9);
        plain.ContentMarginBottom = 12;
        selected.ContentMarginBottom = 9;
        foreach (var type in new[] { "TabBar", "TabContainer" })
        {
            t.SetStylebox("tab_selected", type, selected);
            t.SetStylebox("tab_unselected", type, plain);
            t.SetStylebox("tab_hovered", type, plain);
            t.SetStylebox("tab_disabled", type, plain);
            t.SetStylebox("tab_focus", type, UiStyles.FocusRing());
            t.SetColor("font_selected_color", type, UiTokens.Text);
            t.SetColor("font_unselected_color", type, UiTokens.Text3);
            t.SetColor("font_hovered_color", type, UiTokens.Text2);
            t.SetColor("font_disabled_color", type, new Color(UiTokens.Text3, 0.5f));
            t.SetColor("font_outline_color", type, Colors.Transparent);
            t.SetFont("font", type, UiFonts.SemiBold);
            t.SetFontSize("font_size", type, 15);
            t.SetConstant("h_separation", type, 8);
        }
        t.SetStylebox("panel", "TabContainer", UiStyles.Empty(0, 12));
        t.SetStylebox("tabbar_background", "TabContainer", UiStyles.BottomLine(Colors.Transparent, UiTokens.Line));
    }

    private static void Panels(Theme t)
    {
        t.SetStylebox("panel", "PanelContainer", UiStyles.Box(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 1, UiTokens.RadiusPanel, 12, 10));
        t.SetStylebox("panel", "Panel", UiStyles.Box(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 1, UiTokens.RadiusPanel));
        Variation(t, SurfacePanel, UiStyles.Surface());
        Variation(t, CardPanel, UiStyles.Card());
        Variation(t, WindowPanel, UiStyles.Window());
        Variation(t, DialogPanel, UiStyles.Dialog());
        Variation(t, InsetPanel, UiStyles.Input(null, 4, 4));
        Variation(t, ClearPanel, UiStyles.Empty());
        Variation(t, PopupPanelKind, UiStyles.Popup());
        Variation(t, TopBarPanel, UiStyles.BottomLine(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 12, 6));

        var line = new StyleBoxLine { Color = UiTokens.Line, Thickness = 1 };
        t.SetStylebox("separator", "HSeparator", line);
        t.SetConstant("separation", "HSeparator", 1);
        t.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = UiTokens.Line, Thickness = 1, Vertical = true });
        t.SetConstant("separation", "VSeparator", 1);

        t.SetConstant("separation", "HBoxContainer", 8);
        t.SetConstant("separation", "VBoxContainer", 8);
    }

    private static void Variation(Theme t, string name, StyleBox box)
    {
        t.SetTypeVariation(name, "PanelContainer");
        t.SetStylebox("panel", name, box);
    }

    private static void Scroll(Theme t)
    {
        t.SetStylebox("panel", "ScrollContainer", UiStyles.Empty());
        foreach (var (type, vertical) in new[] { ("VScrollBar", true), ("HScrollBar", false) })
        {
            StyleBoxFlat Bar(Color c)
            {
                var b = UiStyles.Box(c, null, 0, 3);
                if (vertical) { b.ContentMarginLeft = 3; b.ContentMarginRight = 3; }
                else { b.ContentMarginTop = 3; b.ContentMarginBottom = 3; }
                return b;
            }
            t.SetStylebox("scroll", type, Bar(UiTokens.Bg));
            t.SetStylebox("scroll_focus", type, Bar(UiTokens.Bg));
            t.SetStylebox("grabber", type, Bar(UiTokens.LineStrong));
            t.SetStylebox("grabber_highlight", type, Bar(UiTokens.Text3));
            t.SetStylebox("grabber_pressed", type, Bar(UiTokens.Text3));
        }

        t.SetStylebox("panel", "ItemList", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 4, 4));
        t.SetStylebox("focus", "ItemList", UiStyles.Empty());
        t.SetStylebox("selected", "ItemList", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        t.SetStylebox("selected_focus", "ItemList", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        t.SetStylebox("hovered", "ItemList", UiStyles.Box(new Color(UiTokens.Raised, 0.6f), null, 0, UiTokens.RadiusInput));
        t.SetStylebox("hovered_selected", "ItemList", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        t.SetStylebox("cursor", "ItemList", UiStyles.Empty());
        t.SetStylebox("cursor_unfocused", "ItemList", UiStyles.Empty());
        t.SetColor("font_color", "ItemList", UiTokens.Text2);
        t.SetColor("font_hovered_color", "ItemList", UiTokens.Text);
        t.SetColor("font_selected_color", "ItemList", UiTokens.Text);
        t.SetColor("guide_color", "ItemList", Colors.Transparent);
        t.SetConstant("v_separation", "ItemList", 12);
        t.SetConstant("h_separation", "ItemList", 12);
        t.SetConstant("line_separation", "ItemList", 4);

        t.SetStylebox("panel", "Tree", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 4, 4));
        t.SetStylebox("selected", "Tree", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        t.SetStylebox("selected_focus", "Tree", UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput));
        t.SetColor("font_color", "Tree", UiTokens.Text2);
        t.SetColor("font_selected_color", "Tree", UiTokens.Text);
    }

    private static void Bars(Theme t)
    {
        t.SetStylebox("background", "ProgressBar", UiStyles.Box(UiTokens.Bg, null, 0, 2));
        t.SetStylebox("fill", "ProgressBar", UiStyles.Box(UiTokens.BarNeutral, null, 0, 2));
        t.SetColor("font_color", "ProgressBar", UiTokens.Text);
        t.SetFont("font", "ProgressBar", UiFonts.SemiBoldTabular);
        t.SetFontSize("font_size", "ProgressBar", 12);

        var track = UiStyles.Box(UiTokens.Raised, null, 0, 2);
        track.ContentMarginTop = 2;
        track.ContentMarginBottom = 2;
        var area = UiStyles.Box(UiTokens.Brass, null, 0, 2);
        area.ContentMarginTop = 2;
        area.ContentMarginBottom = 2;
        t.SetStylebox("slider", "HSlider", track);
        t.SetStylebox("grabber_area", "HSlider", area);
        t.SetStylebox("grabber_area_highlight", "HSlider", area);
        var knob = """<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><circle cx="8" cy="8" r="8" fill="#ECE5D5"/></svg>""";
        var knobHover = """<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><circle cx="8" cy="8" r="8" fill="#FFFFFF"/><circle cx="8" cy="8" r="7" fill="#ECE5D5"/></svg>""";
        var knobDis = knob.Replace("#ECE5D5", "#5C6764");
        SetIcon(t, "grabber", "HSlider", UiIcons.FromSvg("slider_knob", knob, 16, 16));
        SetIcon(t, "grabber_highlight", "HSlider", UiIcons.FromSvg("slider_knob_h", knobHover, 16, 16));
        SetIcon(t, "grabber_disabled", "HSlider", UiIcons.FromSvg("slider_knob_d", knobDis, 16, 16));
        t.SetStylebox("focus", "HSlider", UiStyles.FocusRing());
    }

    private static void Popups(Theme t)
    {
        // Built-in tooltip (plain TooltipText). Kit controls use RichTooltip instead.
        t.SetStylebox("panel", "TooltipPanel", UiStyles.Popup(14, 10));
        t.SetColor("font_color", "TooltipLabel", UiTokens.Text);
        t.SetColor("font_shadow_color", "TooltipLabel", Colors.Transparent);
        t.SetFont("font", "TooltipLabel", UiFonts.Regular);
        t.SetFontSize("font_size", "TooltipLabel", 14);

        foreach (var type in new[] { "PopupMenu", "PopupPanel" })
            t.SetStylebox("panel", type, UiStyles.Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusInput, 4, 4));
        t.SetStylebox("hover", "PopupMenu", UiStyles.Box(UiTokens.Raised, null, 0, 3));
        t.SetStylebox("separator", "PopupMenu", new StyleBoxLine { Color = UiTokens.Line, Thickness = 1 });
        t.SetColor("font_color", "PopupMenu", UiTokens.Text);
        t.SetColor("font_hover_color", "PopupMenu", UiTokens.Text);
        t.SetColor("font_disabled_color", "PopupMenu", UiTokens.Text3);
        t.SetColor("font_accelerator_color", "PopupMenu", UiTokens.Text3);
        t.SetFont("font", "PopupMenu", UiFonts.Regular);
        t.SetFontSize("font_size", "PopupMenu", 15);
        t.SetConstant("v_separation", "PopupMenu", 18);
        t.SetConstant("item_start_padding", "PopupMenu", 12);
        t.SetConstant("item_end_padding", "PopupMenu", 12);

        // Native dialogs that still exist in old code.
        t.SetStylebox("embedded_border", "Window", UiStyles.Dialog());
        t.SetStylebox("embedded_unfocused_border", "Window", UiStyles.Dialog());
        t.SetColor("title_color", "Window", UiTokens.Text);
        t.SetFont("title_font", "Window", UiFonts.SpectralSemiBold);
        t.SetFontSize("title_font_size", "Window", 20);
        t.SetStylebox("panel", "AcceptDialog", UiStyles.Box(UiTokens.Surface, null, 0, UiTokens.RadiusCard, 24, 20));
    }

    /// <summary>Legacy label helper kept for older views: Source Sans 3 at <paramref name="size"/>, colour defaults
    /// to <see cref="UiTokens.Text"/>. New code uses <see cref="Ui.Text"/> with a <see cref="TextStyle"/>.</summary>
    public static Label Label(string text, int size = 15, Color? color = null)
    {
        var l = new Label { Text = text };
        if (size != 15) l.AddThemeFontSizeOverride("font_size", size);
        if (size >= 20) l.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        return l;
    }
}

using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Code-built theme: dark wood panels with brass borders and parchment text.</summary>
public static class UiTheme
{
    private static Theme? _theme;

    public static Theme Get() => _theme ??= Create();

    private static StyleBoxFlat Box(Color bg, Color border, int borderWidth = 1, int radius = 4, int padH = 8, int padV = 5)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            CornerDetail = 4,
        };
        sb.SetBorderWidthAll(borderWidth);
        sb.SetCornerRadiusAll(radius);
        sb.ContentMarginLeft = padH;
        sb.ContentMarginRight = padH;
        sb.ContentMarginTop = padV;
        sb.ContentMarginBottom = padV;
        return sb;
    }

    private static Theme Create()
    {
        var t = new Theme { DefaultFontSize = 15 };
        t.SetStylebox("panel", "PanelContainer", Box(Palette.UiPanel, Palette.UiBorder, 1, 6, 10, 6));
        t.SetStylebox("panel", "Panel", Box(Palette.UiPanel, Palette.UiBorder, 1, 6));
        t.SetStylebox("panel", "TooltipPanel", Box(Palette.UiPanel, Palette.UiBorder, 1, 4, 8, 6));
        t.SetColor("font_color", "TooltipLabel", Palette.UiText);

        var normal = Box(Palette.UiPanelLight, Palette.UiBorder.Darkened(0.35f));
        var hover = Box(Palette.UiPanelLight.Lightened(0.12f), Palette.UiBorder);
        var pressed = Box(new Color(0.45f, 0.33f, 0.18f, 0.98f), Palette.UiBorder.Lightened(0.2f), 2);
        var disabled = Box(new Color(0.2f, 0.16f, 0.12f, 0.8f), new Color(0.35f, 0.3f, 0.25f));
        var focus = Box(new Color(0, 0, 0, 0), Palette.UiBorder.Lightened(0.3f));
        t.SetStylebox("normal", "Button", normal);
        t.SetStylebox("hover", "Button", hover);
        t.SetStylebox("pressed", "Button", pressed);
        t.SetStylebox("hover_pressed", "Button", pressed);
        t.SetStylebox("disabled", "Button", disabled);
        t.SetStylebox("focus", "Button", focus);
        t.SetColor("font_color", "Button", Palette.UiText);
        t.SetColor("font_hover_color", "Button", Colors.White);
        t.SetColor("font_pressed_color", "Button", new Color(1f, 0.93f, 0.7f));
        t.SetColor("font_hover_pressed_color", "Button", new Color(1f, 0.93f, 0.7f));
        t.SetColor("font_disabled_color", "Button", new Color(0.55f, 0.5f, 0.42f));
        t.SetColor("font_color", "Label", Palette.UiText);
        t.SetColor("font_color", "CheckBox", Palette.UiText);
        t.SetColor("font_hover_color", "CheckBox", Colors.White);
        t.SetColor("font_pressed_color", "CheckBox", Palette.UiText);
        return t;
    }

    public static Label Label(string text, int size = 15, Color? color = null)
    {
        var l = new Label { Text = text };
        if (size != 15) l.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        return l;
    }
}

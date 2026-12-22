using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>StyleBox factory on top of <see cref="UiTokens"/>. Use these instead of hand-made StyleBoxFlat so
/// radius, borders and shadows stay consistent.</summary>
public static class UiStyles
{
    /// <summary>Flat box. <paramref name="padH"/> / <paramref name="padV"/> are content margins.</summary>
    public static StyleBoxFlat Box(Color fill, Color? border = null, int borderWidth = 1, int radius = UiTokens.RadiusInput,
        int padH = 0, int padV = 0)
    {
        var sb = new StyleBoxFlat { BgColor = fill, CornerDetail = 6, AntiAliasing = true };
        if (border is { } b)
        {
            sb.BorderColor = b;
            sb.SetBorderWidthAll(borderWidth);
        }
        sb.SetCornerRadiusAll(radius);
        sb.ContentMarginLeft = padH;
        sb.ContentMarginRight = padH;
        sb.ContentMarginTop = padV;
        sb.ContentMarginBottom = padV;
        return sb;
    }

    /// <summary>Outline only (no fill), e.g. danger buttons, focus rings and empty holds.</summary>
    public static StyleBoxFlat Outline(Color border, int borderWidth = 1, int radius = UiTokens.RadiusInput, int padH = 0, int padV = 0)
    {
        var sb = Box(Colors.Transparent, border, borderWidth, radius, padH, padV);
        sb.DrawCenter = false;
        return sb;
    }

    /// <summary>Keyboard focus ring: 2 px <see cref="UiTokens.Focus"/> drawn outside the control.</summary>
    public static StyleBoxFlat FocusRing(int radius = UiTokens.RadiusInput)
    {
        var sb = Outline(UiTokens.Focus, 2, radius + 2);
        sb.SetExpandMarginAll(2);
        return sb;
    }

    /// <summary>Adds the standard elevation shadow (windows, banners, tooltips, dialogs).</summary>
    public static StyleBoxFlat WithShadow(this StyleBoxFlat sb, int size = 12, int offsetY = 8)
    {
        sb.ShadowColor = UiTokens.ShadowColor;
        sb.ShadowSize = size;
        sb.ShadowOffset = new Vector2(0, offsetY);
        return sb;
    }

    /// <summary>Empty style with content margins (transparent rows, ghost states).</summary>
    public static StyleBoxEmpty Empty(int padH = 0, int padV = 0) => new()
    {
        ContentMarginLeft = padH, ContentMarginRight = padH, ContentMarginTop = padV, ContentMarginBottom = padV,
    };

    /// <summary>A 1 px line at the bottom (top bar, table header, tab strip).</summary>
    public static StyleBoxFlat BottomLine(Color fill, Color line, int padH = 0, int padV = 0)
    {
        var sb = Box(fill, null, 0, 0, padH, padV);
        sb.BorderColor = line;
        sb.BorderWidthBottom = 1;
        return sb;
    }

    /// <summary>Surface panel (r6, line border, panel padding 16): menu panels, chat, details.</summary>
    public static StyleBoxFlat Surface(int pad = UiTokens.PanelPadding) => Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusCard, pad, pad);

    /// <summary>Card (surface2, r6, no border): rows, cells, cards inside panels.</summary>
    public static StyleBoxFlat Card(int pad = UiTokens.S12) => Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, pad, pad);

    /// <summary>In-game window frame (surface, line border, r10, shadow). Padding is handled by <see cref="WindowFrame"/>.</summary>
    public static StyleBoxFlat Window() => Box(UiTokens.Surface, UiTokens.Line, 1, UiTokens.RadiusWindow).WithShadow();

    /// <summary>Dialog frame (surface, lineStrong border, r6, deep shadow).</summary>
    public static StyleBoxFlat Dialog() => Box(UiTokens.Surface, UiTokens.LineStrong, 1, UiTokens.RadiusCard).WithShadow(16, 12);

    /// <summary>Tooltip and popup list ground.</summary>
    public static StyleBoxFlat Popup(int padH = 14, int padV = 12) =>
        Box(UiTokens.Popup, UiTokens.LineStrong, 1, UiTokens.RadiusCard, padH, padV).WithShadow();

    /// <summary>Input well (bg fill, line border, r4): text fields, selects, segmented, stepper.</summary>
    public static StyleBoxFlat Input(Color? border = null, int padH = 12, int padV = 9) =>
        Box(UiTokens.Bg, border ?? UiTokens.Line, 1, UiTokens.RadiusInput, padH, padV);
}

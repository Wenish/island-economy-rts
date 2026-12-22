using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Fonts of the design system: Spectral (titles) and Source Sans 3 (everything else, variable weight).
/// Numbers that change or line up use the tabular variants (<c>tnum</c>) so digits do not jump.</summary>
public static class UiFonts
{
    private const string Dir = "res://assets/fonts/";
    private static Font? _spectralRegular, _spectralMedium, _spectralSemiBold;
    private static readonly Dictionary<(int Weight, bool Tabular, int Spacing), FontVariation> Sans = new();

    /// <summary>Spectral Regular (window titles, detail headings, Victory).</summary>
    public static Font SpectralRegular => _spectralRegular ??= Load("Spectral-Regular.ttf");
    /// <summary>Spectral Medium (section and panel titles).</summary>
    public static Font SpectralMedium => _spectralMedium ??= Load("Spectral-Medium.ttf");
    /// <summary>Spectral SemiBold (display, screen, window and dialog titles).</summary>
    public static Font SpectralSemiBold => _spectralSemiBold ??= Load("Spectral-SemiBold.ttf");

    /// <summary>Source Sans 3 Regular 400 (body, secondary).</summary>
    public static Font Regular => SansWeight(400);
    /// <summary>Source Sans 3 SemiBold 600 (UI controls, row names, overlines).</summary>
    public static Font SemiBold => SansWeight(600);
    /// <summary>Source Sans 3 Bold 700 (primary button, pills, titles in tooltips and notifications).</summary>
    public static Font Bold => SansWeight(700);
    /// <summary>Source Sans 3 400 with tabular figures.</summary>
    public static Font RegularTabular => SansWeight(400, true);
    /// <summary>Source Sans 3 600 with tabular figures (counts, money, clock).</summary>
    public static Font SemiBoldTabular => SansWeight(600, true);
    /// <summary>Source Sans 3 700 with tabular figures.</summary>
    public static Font BoldTabular => SansWeight(700, true);

    /// <summary>Source Sans 3 at any weight of the variable axis (200 to 900), optionally with tabular figures and
    /// extra letter spacing in px (overlines use 1).</summary>
    public static Font SansWeight(int weight, bool tabular = false, int letterSpacing = 0)
    {
        var key = (weight, tabular, letterSpacing);
        if (Sans.TryGetValue(key, out var cached)) return cached;
        var ts = TextServerManager.GetPrimaryInterface();
        var v = new FontVariation { BaseFont = Load("SourceSans3.ttf") };
        v.VariationOpentype = new Godot.Collections.Dictionary { { ts.NameToTag("wght"), weight } };
        if (tabular) v.OpentypeFeatures = new Godot.Collections.Dictionary { { ts.NameToTag("tnum"), 1 } };
        if (letterSpacing != 0) v.SetSpacing(TextServer.SpacingType.Glyph, letterSpacing);
        Sans[key] = v;
        return v;
    }

    /// <summary>Font and size of a <see cref="TextStyle"/>.</summary>
    public static (Font Font, int Size) Of(TextStyle style) => style switch
    {
        TextStyle.Display => (SpectralSemiBold, 56),
        TextStyle.Victory => (SpectralRegular, 44),
        TextStyle.ScreenTitle => (SpectralSemiBold, 32),
        TextStyle.WindowTitle => (SpectralSemiBold, 26),
        TextStyle.ModalTitle => (SpectralSemiBold, 26),
        TextStyle.DetailHeading => (SpectralRegular, 24),
        TextStyle.SectionTitle => (SpectralMedium, 22),
        TextStyle.PanelTitle => (SpectralMedium, 20),
        TextStyle.BodyMenu => (Regular, 16),
        TextStyle.Body => (Regular, 15),
        TextStyle.BodyStrong => (SemiBold, 15),
        TextStyle.Control => (SemiBold, 15),
        TextStyle.BannerTitle => (Bold, 16),
        TextStyle.CardTitle => (Bold, 14),
        TextStyle.Secondary => (Regular, 14),
        TextStyle.Small => (Regular, 13),
        TextStyle.SmallStrong => (SemiBold, 13),
        TextStyle.Caption => (Regular, 12),
        TextStyle.Overline => (SansWeight(600, false, 1), 12),
        TextStyle.OverlineSmall => (SansWeight(600, false, 1), 11),
        TextStyle.Number => (SemiBoldTabular, 15),
        TextStyle.NumberLarge => (SemiBoldTabular, 17),
        TextStyle.NumberSmall => (RegularTabular, 14),
        TextStyle.Keycap => (BoldTabular, 11),
        TextStyle.Pill => (Bold, 12),
        _ => (Regular, 15),
    };

    /// <summary>Default text colour of a <see cref="TextStyle"/>.</summary>
    public static Color ColorOf(TextStyle style) => style switch
    {
        TextStyle.Secondary or TextStyle.Small => UiTokens.Text2,
        TextStyle.Caption or TextStyle.Overline or TextStyle.OverlineSmall => UiTokens.Text3,
        TextStyle.Keycap or TextStyle.Pill => UiTokens.Text2,
        _ => UiTokens.Text,
    };

    private static Font Load(string file)
    {
        var font = GD.Load<Font>(Dir + file);
        if (font is null) GD.PushError($"UI font missing: {Dir}{file}");
        return font ?? ThemeDB.FallbackFont;
    }
}

/// <summary>Type scale of the design (README "Type scale"). Use with <see cref="Ui.Text"/> or
/// <see cref="Ui.Style(Label, TextStyle)"/>.</summary>
public enum TextStyle
{
    /// <summary>Spectral SemiBold 56, menu title.</summary>
    Display,
    /// <summary>Spectral 44, victory and defeat titles.</summary>
    Victory,
    /// <summary>Spectral SemiBold 32, menu screen title.</summary>
    ScreenTitle,
    /// <summary>Spectral SemiBold 26, in-game window title (Economy, Fleet).</summary>
    WindowTitle,
    /// <summary>Spectral SemiBold 26, dialog title (Create lobby, Joining).</summary>
    ModalTitle,
    /// <summary>Spectral 24, detail heading (selected ship, player, building).</summary>
    DetailHeading,
    /// <summary>Spectral Medium 22, section title.</summary>
    SectionTitle,
    /// <summary>Spectral Medium 20, panel title inside a screen (Chat, Lobbies, Join by address).</summary>
    PanelTitle,
    /// <summary>Source Sans 3 Regular 16, menu body.</summary>
    BodyMenu,
    /// <summary>Source Sans 3 Regular 15, in-game body, rows.</summary>
    Body,
    /// <summary>Source Sans 3 SemiBold 15, row names, emphasised body.</summary>
    BodyStrong,
    /// <summary>Source Sans 3 SemiBold 15, control labels.</summary>
    Control,
    /// <summary>Source Sans 3 Bold 16, banner titles.</summary>
    BannerTitle,
    /// <summary>Source Sans 3 Bold 14, tooltip and notification titles.</summary>
    CardTitle,
    /// <summary>Source Sans 3 Regular 14, secondary lines (text2).</summary>
    Secondary,
    /// <summary>Source Sans 3 Regular 13, hints, secondary lines in game (text2).</summary>
    Small,
    /// <summary>Source Sans 3 SemiBold 13, small emphasised values.</summary>
    SmallStrong,
    /// <summary>Source Sans 3 Regular 12, captions and timestamps (text3). Use sparingly, 13 is the body minimum.</summary>
    Caption,
    /// <summary>Source Sans 3 SemiBold 12, uppercase, tracking 1.2, text3. Section labels in menus.</summary>
    Overline,
    /// <summary>Source Sans 3 SemiBold 11, uppercase, tracking 1.2, text3. Table headers and in-game overlines.</summary>
    OverlineSmall,
    /// <summary>Source Sans 3 SemiBold 15 tabular, counts in rows and chips.</summary>
    Number,
    /// <summary>Source Sans 3 SemiBold 17 tabular, treasury and big values.</summary>
    NumberLarge,
    /// <summary>Source Sans 3 Regular 14 tabular, table numbers.</summary>
    NumberSmall,
    /// <summary>Source Sans 3 Bold 11, keycap labels.</summary>
    Keycap,
    /// <summary>Source Sans 3 Bold 12, pill labels.</summary>
    Pill,
}

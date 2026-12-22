using Godot;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Design tokens of the Penpot design system (docs/ui-design/README.md, "Tokens"). Every colour,
/// spacing, radius and size used by the UI comes from here. Values are UI pixels at 1920 x 1080 and 100 %
/// UI scale; the canvas stretch scales them with the UI scale setting.</summary>
public static class UiTokens
{
    // ---- Surfaces -------------------------------------------------------------------------------------

    /// <summary>#0E171C screen background, window scrims, keycaps, input and track fill.</summary>
    public static readonly Color Bg = Hex("0E171C");
    /// <summary>#15222A windows, top bar, dock, panels.</summary>
    public static readonly Color Surface = Hex("15222A");
    /// <summary>#1B2B34 rows, cards, cells.</summary>
    public static readonly Color Surface2 = Hex("1B2B34");
    /// <summary>#22343E hover, selected row, secondary button fill.</summary>
    public static readonly Color Raised = Hex("22343E");
    /// <summary>#2A3F4A secondary button hover (one step above <see cref="Raised"/>).</summary>
    public static readonly Color RaisedHover = Hex("2A3F4A");
    /// <summary>#2D424D dividers, quiet borders.</summary>
    public static readonly Color Line = Hex("2D424D");
    /// <summary>#3D5662 inputs, secondary button outline, scrollbar thumb.</summary>
    public static readonly Color LineStrong = Hex("3D5662");
    /// <summary>#0A1216 tooltip and dropdown list fill (darker than <see cref="Bg"/> so popups read as a layer).</summary>
    public static readonly Color Popup = Hex("0A1216");

    // ---- Text -----------------------------------------------------------------------------------------

    /// <summary>#ECE5D5 main text and icons.</summary>
    public static readonly Color Text = Hex("ECE5D5");
    /// <summary>#AEB6B2 secondary text.</summary>
    public static readonly Color Text2 = Hex("AEB6B2");
    /// <summary>#7C8885 hints, labels, overlines, hover outline.</summary>
    public static readonly Color Text3 = Hex("7C8885");

    // ---- Action and state -----------------------------------------------------------------------------

    /// <summary>#C9A24A the one primary action per view.</summary>
    public static readonly Color Brass = Hex("C9A24A");
    /// <summary>#D9B562 primary hover.</summary>
    public static readonly Color BrassHover = Hex("D9B562");
    /// <summary>#B48E3C primary pressed.</summary>
    public static readonly Color BrassPressed = Hex("B48E3C");
    /// <summary>#1B150A text and icons on brass.</summary>
    public static readonly Color OnBrass = Hex("1B150A");
    /// <summary>#6B5828 key hint on a brass button.</summary>
    public static readonly Color OnBrassHint = Hex("6B5828");
    /// <summary>#3A3628 disabled primary fill.</summary>
    public static readonly Color BrassDisabled = Hex("3A3628");
    /// <summary>#857D6A disabled primary text.</summary>
    public static readonly Color OnBrassDisabled = Hex("857D6A");
    /// <summary>#8CC3D6 keyboard focus ring, info, full storage, links in notifications.</summary>
    public static readonly Color Focus = Hex("8CC3D6");
    /// <summary>#7DB07E positive balance, met condition, ready.</summary>
    public static readonly Color Success = Hex("7DB07E");
    /// <summary>#D9A441 risk, running low.</summary>
    public static readonly Color Warning = Hex("D9A441");
    /// <summary>#C8573F loss soon, destructive (fills, outlines, bars).</summary>
    public static readonly Color Danger = Hex("C8573F");
    /// <summary>#E07A62 danger as text or icon on dark ground (readable variant of <see cref="Danger"/>).</summary>
    public static readonly Color DangerText = Hex("E07A62");
    /// <summary>#E58A76 danger button label and input error text.</summary>
    public static readonly Color DangerLabel = Hex("E58A76");
    /// <summary>#070B0E modal backdrop colour, use with <see cref="ScrimAlpha"/>.</summary>
    public static readonly Color Scrim = Hex("070B0E");
    /// <summary>Modal scrim opacity (design range 0.55 to 0.72).</summary>
    public const float ScrimAlpha = 0.72f;
    /// <summary>Window scrim opacity in game (windows keep the world readable).</summary>
    public const float WindowScrimAlpha = 0.55f;
    /// <summary>#5E7A86 neutral bar fill (goods cell at normal state).</summary>
    public static readonly Color BarNeutral = Hex("5E7A86");

    /// <summary>Ping colours (README design system): green under 80 ms, amber under 150 ms, red above.</summary>
    public static Color Ping(int ms) => ms < 80 ? Success : ms < 150 ? Warning : DangerText;

    // ---- Tones (pills, notifications) -----------------------------------------------------------------

    /// <summary>Pill / status ground per tone (from the DS pills: Friendly, Waits for Wool, Urgent, Peace, Trade agreement).</summary>
    public static Color ToneFill(Tone tone) => tone switch
    {
        Tone.Success => Hex("1F3A27"),
        Tone.Warning => Hex("3A3020"),
        Tone.Danger => Hex("3D221D"),
        Tone.Info => Hex("1E3540"),
        Tone.Brass => Hex("3A3424"),
        _ => Raised,
    };

    /// <summary>Pill / status text colour per tone.</summary>
    public static Color ToneText(Tone tone) => tone switch
    {
        Tone.Success => Success,
        Tone.Warning => Warning,
        Tone.Danger => DangerText,
        Tone.Info => Focus,
        Tone.Brass => Brass,
        _ => Text2,
    };

    /// <summary>Urgent notification ground (#251B19 at 98 %) and outline (#5A2F27).</summary>
    public static readonly Color UrgentFill = new(Hex("251B19"), 0.98f);
    /// <summary>Urgent notification outline.</summary>
    public static readonly Color UrgentLine = Hex("5A2F27");

    // ---- Player colours -------------------------------------------------------------------------------

    /// <summary>Player colours 1 to 8 (index 0 = slot 1). Always shown with name and slot number.</summary>
    public static readonly Color[] PlayerColors =
    {
        Hex("3E7CC4"), Hex("C24A3C"), Hex("4F9A58"), Hex("D1B43A"),
        Hex("8A5AB8"), Hex("D27A35"), Hex("3FA5A5"), Hex("B8B8B0"),
    };

    /// <summary>English colour names matching <see cref="PlayerColors"/>.</summary>
    public static readonly string[] PlayerColorNames = { "Blue", "Red", "Green", "Yellow", "Purple", "Orange", "Teal", "Grey" };

    /// <summary>Player colour for a 1-based slot number (wraps after 8).</summary>
    public static Color PlayerColor(int slot) => PlayerColors[((slot - 1) % 8 + 8) % 8];

    // ---- Spacing --------------------------------------------------------------------------------------

    /// <summary>Spacing scale 4.</summary>
    public const int S4 = 4;
    /// <summary>Spacing scale 8.</summary>
    public const int S8 = 8;
    /// <summary>Spacing scale 12.</summary>
    public const int S12 = 12;
    /// <summary>Spacing scale 16 (panel padding).</summary>
    public const int S16 = 16;
    /// <summary>Spacing scale 24.</summary>
    public const int S24 = 24;
    /// <summary>Spacing scale 28 (window padding).</summary>
    public const int S28 = 28;
    /// <summary>Spacing scale 32 (dialog padding).</summary>
    public const int S32 = 32;

    /// <summary>Window inner padding.</summary>
    public const int WindowPadding = 28;
    /// <summary>Dialog inner padding.</summary>
    public const int DialogPadding = 32;
    /// <summary>Panel inner padding.</summary>
    public const int PanelPadding = 16;

    // ---- Radius ---------------------------------------------------------------------------------------

    /// <summary>Radius 4: inputs, keycaps, buttons.</summary>
    public const int RadiusInput = 4;
    /// <summary>Radius 6: cards, rows, tooltips, dialogs.</summary>
    public const int RadiusCard = 6;
    /// <summary>Radius 8: panels, banners, notifications.</summary>
    public const int RadiusPanel = 8;
    /// <summary>Radius 10: windows.</summary>
    public const int RadiusWindow = 10;
    /// <summary>Radius 11: pills.</summary>
    public const int RadiusPill = 11;

    // ---- Sizes ----------------------------------------------------------------------------------------

    /// <summary>List row height (menu lists, saves, lobbies).</summary>
    public const int RowHeight = 60;
    /// <summary>Compact table row height (players table, dialogs, chat lists).</summary>
    public const int RowHeightCompact = 48;
    /// <summary>Primary / regular button height in game.</summary>
    public const int ButtonHeight = 44;
    /// <summary>Dialog and menu footer button height.</summary>
    public const int ButtonHeightDialog = 48;
    /// <summary>Menu main entry button height.</summary>
    public const int ButtonHeightMenu = 52;
    /// <summary>Compact button height.</summary>
    public const int ButtonHeightCompact = 36;
    /// <summary>Input, dropdown, segmented and stepper height.</summary>
    public const int InputHeight = 40;
    /// <summary>Top bar height in game.</summary>
    public const int TopBarHeight = 48;
    /// <summary>Scrollbar width.</summary>
    public const int ScrollbarWidth = 6;
    /// <summary>Tooltip maximum width.</summary>
    public const int TooltipMaxWidth = 380;
    /// <summary>Distance popups keep to every screen edge.</summary>
    public const int PopupEdge = 16;
    /// <summary>Dropdown lists show at most this many items, then scroll.</summary>
    public const int DropdownMaxItems = 8;
    /// <summary>Dropdown item height.</summary>
    public const int DropdownItemHeight = 38;
    /// <summary>Dialogs never get taller than the screen minus this.</summary>
    public const int DialogScreenMargin = 128;
    /// <summary>Content column maximum width in menus (21:9 keeps it centred).</summary>
    public const int ContentMaxWidth = 1600;
    /// <summary>Minimum side margin of the content column.</summary>
    public const int ContentMinMargin = 64;

    /// <summary>Standard drop shadow of windows, banners and tooltips (0, 8, 24 at 45 %).</summary>
    public static readonly Color ShadowColor = new(0, 0, 0, 0.45f);

    /// <summary>Parses "RRGGBB" or "#RRGGBB".</summary>
    public static Color Hex(string hex) => Color.FromHtml(hex.StartsWith('#') ? hex : "#" + hex);
}

/// <summary>Semantic tone of a pill, notification or status text. Colour never carries meaning alone, always pair
/// the tone with a word or an icon.</summary>
public enum Tone
{
    /// <summary>Plain status (Peace, Host).</summary>
    Neutral,
    /// <summary>Positive (Ready, Friendly, met).</summary>
    Success,
    /// <summary>Risk, waiting, running low.</summary>
    Warning,
    /// <summary>Loss soon, urgent, hostile.</summary>
    Danger,
    /// <summary>Information, agreements, full storage.</summary>
    Info,
    /// <summary>Highlighted primary-related state (Placing, You).</summary>
    Brass,
}

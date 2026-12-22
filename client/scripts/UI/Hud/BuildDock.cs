using Godot;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.UI;

/// <summary>H01 build dock, bottom centre, 368 x 64, always visible for players: Build (primary, opens the build
/// menu), Road T, Quay K, Bridge B, Demolish X. Tool buttons are toggles that show the active tool. WP-4b turns the
/// build menu into the 1000 x 212 build panel; this dock stays.</summary>
public sealed partial class BuildDock : PanelContainer
{
    private readonly HBoxContainer _tools;

    /// <summary>The Build button (toggle, pressed while the build menu is open).</summary>
    public KitButton Build { get; }

    public BuildDock()
    {
        Name = "BuildDock";
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.97f), UiTokens.Line, 1, UiTokens.RadiusPanel, 8, 8));
        SetAnchorsPreset(LayoutPreset.CenterBottom);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Begin;
        OffsetLeft = -184;
        OffsetRight = 184;
        OffsetTop = -(64 + 16);
        OffsetBottom = -16;
        var row = Ui.HBox(0);
        row.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(row);
        Build = Ui.Btn("Build", ButtonKind.Primary, null, null, "build");
        Build.ToggleMode = true;
        Build.FocusMode = FocusModeEnum.None;
        Build.CustomMinimumSize = new Vector2(132, 48);
        Build.AddThemeFontSizeOverride("font_size", 17);
        Build.AddThemeConstantOverride("icon_max_width", 24);
        Build.SetUiIcon("build", 24);
        Build.Tip = new TooltipSpec("Build", "Opens the build menu with every building you can place.", null, null, TooltipKind.Label);
        row.AddChild(Build);
        row.AddChild(Ui.Gap(10));
        row.AddChild(Ui.VDivider(36));
        row.AddChild(Ui.Gap(8));
        _tools = Ui.HBox(4);
        _tools.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(_tools);
    }

    /// <summary>Adds a 48 x 48 tool toggle with its key letter in the corner and a tooltip (name, key, what it does).</summary>
    public KitButton AddTool(string icon, string name, string key, string body, Action onPressed)
    {
        var b = new KitButton("", ButtonKind.Secondary, ButtonSize.Compact)
        {
            ThemeTypeVariation = UiTheme.IconButton,
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            IconAlignment = HorizontalAlignment.Center,
            ExpandIcon = false,
            Tip = new TooltipSpec(name, body, null, key),
        };
        b.AddThemeConstantOverride("icon_max_width", 24);
        b.SetUiIcon(icon, 24);
        b.CustomMinimumSize = new Vector2(48, 48);
        b.AddThemeStyleboxOverride("pressed", UiStyles.Box(UiTokens.Raised, UiTokens.Brass, 1, UiTokens.RadiusInput, 10, 8));
        b.AddThemeStyleboxOverride("hover_pressed", UiStyles.Box(UiTokens.Raised, UiTokens.Brass, 1, UiTokens.RadiusInput, 10, 8));
        var letter = new Label { Text = key, MouseFilter = MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Right };
        letter.AddThemeFontOverride("font", UiFonts.Bold);
        letter.AddThemeFontSizeOverride("font_size", 11);
        letter.AddThemeColorOverride("font_color", UiTokens.Text3);
        letter.SetAnchorsPreset(LayoutPreset.BottomRight);
        letter.OffsetLeft = -16;
        letter.OffsetRight = -4;
        letter.OffsetTop = -17;
        letter.OffsetBottom = -1;
        b.AddChild(letter);
        b.Pressed += onPressed;
        _tools.AddChild(b);
        return b;
    }
}

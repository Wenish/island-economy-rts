using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Main menu. Quick Play and Exit work; entries backed by later features are visibly disabled
/// (no fake functionality). Steam status is a placeholder until Steam is wired into the client.</summary>
public sealed partial class MainMenu : Control
{
    private const string NotYet = "Not available in this build yet";

    public override void _Ready()
    {
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = new Color(0.10f, 0.20f, 0.27f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(380, 0) };
        center.AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        var title = UiTheme.Label("Island Economy RTS", 32, new Color(1f, 0.88f, 0.6f));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(title);
        var sub = UiTheme.Label("Vertical Slice", 14, Palette.UiTextDim);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(sub);
        col.AddChild(new HSeparator());

        AddButton(col, "Continue", null, "No saved game yet (save/load arrives with the gameplay UI)");
        var quick = AddButton(col, "Quick Play", () => MatchLauncher.StartQuickPlay(GetTree()), "Start a match on the default map right away");
        AddButton(col, "Singleplayer", null, NotYet);
        AddButton(col, "Multiplayer", null, NotYet);
        AddButton(col, "Load Game", null, NotYet);
        AddButton(col, "Development Scenarios", null, NotYet);
        AddButton(col, "Settings", null, NotYet);
        AddButton(col, "Exit", () => GetTree().Quit(), "Quit to desktop");
        quick.CallDeferred(Control.MethodName.GrabFocus);

        var version = UiTheme.Label($"Version {AppInfo.Version}", 13, Palette.UiTextDim);
        version.SetAnchorsPreset(LayoutPreset.BottomRight);
        version.GrowHorizontal = GrowDirection.Begin;
        version.GrowVertical = GrowDirection.Begin;
        version.Position = new Vector2(-12, -10);
        AddChild(version);
        var steam = UiTheme.Label("Steam: not initialized", 13, Palette.UiTextDim);
        steam.SetAnchorsPreset(LayoutPreset.BottomLeft);
        steam.GrowVertical = GrowDirection.Begin;
        steam.Position = new Vector2(12, -10);
        AddChild(steam);

        if (LaunchOptions.SmokeTest) CallDeferred(MethodName.StartSmoke);
    }

    private void StartSmoke() => MatchLauncher.StartQuickPlay(GetTree());

    private static Button AddButton(VBoxContainer parent, string text, Action? onPressed, string tooltip)
    {
        var b = new Button { Text = text, TooltipText = tooltip, CustomMinimumSize = new Vector2(0, 38), Disabled = onPressed is null };
        if (onPressed is not null) b.Pressed += onPressed;
        parent.AddChild(b);
        return b;
    }
}

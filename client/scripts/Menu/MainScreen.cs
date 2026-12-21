using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Top-level menu: Continue, Quick Play, Singleplayer, Multiplayer, Load Game, Leaderboard, Development
/// Scenarios, Settings, Exit.</summary>
public sealed partial class MainScreen : MenuScreen
{
    private Label _message = null!;
    private string? _pendingMessage;

    public override string Title => "Island Economy RTS";
    public override float PreferredWidth => 380;

    protected override void Build()
    {
        var sub = UiTheme.Label("Vertical Slice", 14, Palette.UiTextDim);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        Body.AddChild(sub);

        // DD-078: the slot stays reserved after a dropped connection; one click brings the guest back.
        if (MatchLauncher.LastRejoin is { } rejoin)
        {
            var back = MenuButton("Rejoin last match", () => Push?.Invoke(new ConnectScreen(rejoin)),
                $"Reconnect to {rejoin.Describe} and take back your slot");
            Body.AddChild(back);
            back.CallDeferred(Control.MethodName.GrabFocus);
        }

        var latest = SaveManager.Latest(MatchLauncher.Content);
        var cont = MenuButton("Continue", latest is null ? null : () => Load(latest.Path),
            latest is null ? "No compatible save yet" : $"Load \"{latest.DisplayName}\" ({latest.Header!.CreatedUtc.ToLocalTime():g})");
        Body.AddChild(cont);
        var quick = MenuButton("Quick Play", () => MatchLauncher.StartQuickPlay(GetTree()), "Start right away: you vs. a Medium AI on the default map");
        Body.AddChild(quick);
        Body.AddChild(MenuButton("Singleplayer", () => Push?.Invoke(new MatchSetupScreen(MatchSetupMode.Singleplayer)), "Configure map, opponents, start resources and victory condition"));
        Body.AddChild(MenuButton("Multiplayer", () => Push?.Invoke(new MultiplayerScreen()), "Steam lobbies, saved multiplayer matches and direct connect"));
        Body.AddChild(MenuButton("Load Game", () => Push?.Invoke(new LoadGameScreen()), "Load a saved game"));
        Body.AddChild(MenuButton("Leaderboard", () => Push?.Invoke(new LeaderboardScreen()), "Your best final scores"));
        Body.AddChild(MenuButton("Development Scenarios", () => Push?.Invoke(new ScenariosScreen()), "Prepared test scenarios (dev sessions)"));
        Body.AddChild(MenuButton("Settings", () => Push?.Invoke(new SettingsScreen()), "Camera, display, autosave, Steam"));
        Body.AddChild(MenuButton("Exit", () => GetTree().Quit(), "Quit to desktop"));
        if (MatchLauncher.LastRejoin is null) (latest is null ? quick : cont).CallDeferred(Control.MethodName.GrabFocus);

        Body.AddChild(new HSeparator());
        var steam = UiTheme.Label(SteamManager.IsRunning ? $"Signed in as {SteamManager.PersonaName}" : "Steam offline: multiplayer via direct connect only", 13, Palette.UiTextDim);
        steam.HorizontalAlignment = HorizontalAlignment.Center;
        Body.AddChild(steam);
        _message = Note("", new Color(1f, 0.7f, 0.55f));
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        _message.CustomMinimumSize = new Vector2(PreferredWidth, 0);
        _message.Visible = false;
        Body.AddChild(_message);
        if (_pendingMessage is not null) Message(_pendingMessage);
    }

    public void Message(string text)
    {
        if (_message is null) { _pendingMessage = text; return; }
        _message.Text = text;
        _message.Visible = true;
    }

    private void Load(string path)
    {
        var error = MatchLauncher.LoadAndStart(GetTree(), path);
        if (error is not null) Message(error);
    }
}

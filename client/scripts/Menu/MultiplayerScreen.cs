using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Multiplayer hub: Steam (create lobby, browse, join friends via overlay, host a saved match) and the
/// development direct connect (TCP host/join).</summary>
public sealed partial class MultiplayerScreen : MenuScreen
{
    public override string Title => "Multiplayer";
    public override float PreferredWidth => 520;

    protected override void Build()
    {
        var steam = SteamManager.IsRunning;
        var offline = SteamManager.StatusText;
        Body.AddChild(Section("Steam"));
        Body.AddChild(Note(steam ? $"Signed in as {SteamManager.PersonaName}." : offline));
        Body.AddChild(MenuButton("Create Steam Lobby", steam ? () => Push?.Invoke(new MatchSetupScreen(MatchSetupMode.SteamHost)) : null,
            steam ? "Create a lobby, invite friends, start when everyone is ready" : "Steam is not running"));
        Body.AddChild(MenuButton("Browse Steam Lobbies", steam ? () => Push?.Invoke(new SteamBrowserScreen()) : null,
            steam ? "Open lobbies of this game version" : "Steam is not running"));
        Body.AddChild(MenuButton("Join Friends", steam ? SteamManager.OpenFriendsOverlay : null,
            steam ? "Open the Steam overlay friends list: join a friend's lobby or accept an invite" : "Steam is not running"));
        Body.AddChild(MenuButton("Join Saved Match", () => Push?.Invoke(new SavedMatchScreen()),
            "Host a saved multiplayer match (Steam lobby or direct connect). Players rejoin through the lobby / direct connect and get their old slot back."));

        if (!MatchLauncher.DevBuild) return;
        Body.AddChild(new HSeparator());
        Body.AddChild(Section("Direct Connect (development)"));
        Body.AddChild(Note("Plain TCP for LAN / localhost testing. No NAT traversal, no encryption."));
        var port = Spin(1024, 65535, AppSettings.DirectPort);
        Body.AddChild(Row("Host on port", port));
        Body.AddChild(MenuButton("Host Direct Match", () => Push?.Invoke(new MatchSetupScreen(MatchSetupMode.DirectHost, (int)port.Value)),
            "Set up a match and wait for players to connect"));
        var address = new LineEdit { Text = $"{AppSettings.LastDirectHost}:{AppSettings.DirectPort}", PlaceholderText = "host:port" };
        Body.AddChild(Row("Join address", address));
        Body.AddChild(MenuButton("Join Direct Match", () => Push?.Invoke(new ConnectScreen(address.Text)), "Connect to a direct-connect host"));
    }
}

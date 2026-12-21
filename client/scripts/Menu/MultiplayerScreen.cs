using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Multiplayer hub: Steam (create lobby, browse, join friends via overlay, host a saved match) and the
/// direct connect (TCP host/join).</summary>
public sealed partial class MultiplayerScreen : MenuScreen
{
    public override string Title => "Multiplayer";
    public override float PreferredWidth => 520;

    protected override void Build()
    {
        if (MatchLauncher.LastRejoin is { } rejoin)
        {
            Body.AddChild(MenuButton("Rejoin last match", () => Push?.Invoke(new ConnectScreen(rejoin)),
                $"Reconnect to {rejoin.Describe} and take back your slot"));
            Body.AddChild(new HSeparator());
        }
        Body.AddChild(Section("Direct Connect"));
        Body.AddChild(Note("No Steam required. On the same PC, join 127.0.0.1. On a trusted LAN, use the host's IPv4 address. Both players use the same port."));
        var port = Spin(1024, 65535, AppSettings.DirectPort);
        Body.AddChild(Row("TCP port", port));
        Body.AddChild(MenuButton("Host Direct Match", () => Push?.Invoke(new MatchSetupScreen(MatchSetupMode.DirectHost, (int)port.Value)),
            "Set up a match and wait for players to connect"));
        var address = new LineEdit { Text = AppSettings.LastDirectHost, PlaceholderText = "127.0.0.1" };
        Body.AddChild(Row("Host IP or name", address));
        Body.AddChild(MenuButton("Join Direct Match", () =>
        {
            var host = address.Text.Trim();
            if (Uri.CheckHostName(host) is not (UriHostNameType.IPv4 or UriHostNameType.Dns))
            {
                ShowStatus("Enter an IPv4 address or host name. Set the port in the TCP port field.");
                return;
            }
            Push?.Invoke(new ConnectScreen($"{host}:{(int)port.Value}"));
        }, "Connect to the host using the TCP port above"));
        Body.AddChild(Note("Hosting listens on all network interfaces. TCP has no authentication or encryption."));
        Body.AddChild(new HSeparator());
        Body.AddChild(MenuButton("Join Saved Match", () => Push?.Invoke(new SavedMatchScreen()),
            "Host a saved multiplayer match (Steam lobby or direct connect). Players rejoin through the lobby / direct connect and get their old slot back."));

        Body.AddChild(new HSeparator());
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
    }
}

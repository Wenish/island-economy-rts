using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>DD-079: joins a Steam lobby (browser, invite, <c>+connect_lobby</c>) and connects to its owner right
/// away. The Steam lobby is only discovery and invites; settings, seats and chat live in the shared session lobby
/// (<see cref="MatchSetupScreen"/>), the same as for direct connect.</summary>
public sealed partial class SteamLobbyScreen : MenuScreen
{
    private readonly ulong _joinId;
    private SteamLobbyService? _lobby;
    private bool _connecting;

    public SteamLobbyScreen(ulong joinId) => _joinId = joinId;

    public override string Title => "Steam Lobby";
    public override float PreferredWidth => 460;

    protected override void Build()
    {
        Body.AddChild(Note("Joining the Steam lobby ..."));
        _lobby = SteamManager.GetLobby();
        if (_lobby is null)
        {
            ShowStatus("Steam is not running.");
            return;
        }
        _lobby.LobbyError += Failed;
        _lobby.LobbyEntered += Entered;
        _lobby.JoinLobby(_joinId);
    }

    private void Failed(string reason) => ShowStatus(reason);

    private void Entered(ulong id)
    {
        if (_connecting || _lobby is null) return;
        if (_lobby.IsOwner)
        {
            ShowStatus("This is your own lobby.");
            return;
        }
        _connecting = true;
        Push?.Invoke(new ConnectScreen(_lobby.OwnerSteamId));
    }

    public override void OnClosed()
    {
        if (_lobby is null) return;
        _lobby.LobbyError -= Failed;
        _lobby.LobbyEntered -= Entered;
        if (MatchLauncher.Current?.UsesSteamLobby != true) _lobby.LeaveLobby();
    }
}

using Godot;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

public sealed partial class SteamBrowserScreen : MenuScreen
{
    public override string Title => "Browse Steam Lobbies";
    private SteamLobbyService _lobby = null!;

    protected override void Build()
    {
        _lobby = SteamManager.GetLobby()!;
        _lobby.LobbyListReceived += Results;
        _lobby.LobbyError += ErrorMessage;
        Footer.AddChild(MenuButton("Refresh", Search));
        Search();
    }

    private void Search()
    {
        ShowStatus("Looking for compatible games…", false);
        _lobby.RequestLobbyList();
    }

    private void Results(IReadOnlyList<SteamLobbyInfo> matches)
    {
        foreach (var child in Body.GetChildren()) child.QueueFree();
        ShowStatus(matches.Count == 0 ? "No compatible matches found." : "", false);
        foreach (var match in matches)
            Body.AddChild(MenuButton($"{match.Name}   {match.Members}/{match.MaxMembers}",
                () => Push?.Invoke(new SteamLobbyScreen(joinId: match.LobbyId))));
    }

    private void ErrorMessage(string error) => ShowStatus(error);

    public override void OnClosed()
    {
        _lobby.LobbyListReceived -= Results;
        _lobby.LobbyError -= ErrorMessage;
    }
}

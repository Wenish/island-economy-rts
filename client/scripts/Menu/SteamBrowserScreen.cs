using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>DD-085 Steam lobby browser: one row per open lobby of this game with map, victory, players and ping.
/// Lobbies of another version are greyed with the reason and cannot be opened; a click opens the details.</summary>
public sealed partial class SteamBrowserScreen : MenuScreen
{
    public override string Title => "Browse Steam Lobbies";
    public override float PreferredWidth => 820;
    private SteamLobbyService _lobby = null!;

    private const float MapWidth = 190, VictoryWidth = 150, PlayersWidth = 70, PingWidth = 64;

    protected override void Build()
    {
        _lobby = SteamManager.GetLobby()!;
        _lobby.LobbyListReceived += Results;
        _lobby.LobbyError += ErrorMessage;
        Footer.AddChild(MenuButton("Refresh", Search, "Search for lobbies again"));
        Search();
    }

    private void Search()
    {
        ShowStatus("Looking for games...", false);
        _lobby.RequestLobbyList();
    }

    private void Results(IReadOnlyList<SteamLobbyInfo> matches)
    {
        foreach (var child in Body.GetChildren()) child.QueueFree();
        ShowStatus(matches.Count == 0 ? "No open matches found." : "", false);
        if (matches.Count == 0) return;
        Body.AddChild(HeaderRow());
        var sorted = matches
            .OrderBy(m => m.IsCompatible ? 0 : 1)
            .ThenBy(m => HasFreeSlot(m) ? 0 : 1)
            .ThenBy(m => m.PingMs < 0 ? int.MaxValue : m.PingMs)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.LobbyId);
        foreach (var match in sorted) Body.AddChild(LobbyRow(match));
    }

    private static bool HasFreeSlot(SteamLobbyInfo m) => !m.IsFull && (m.PlayerSlots <= 0 || m.Seated < m.PlayerSlots);

    private static MarginContainer HeaderRow()
    {
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 6);
        margin.AddThemeConstantOverride("margin_right", 6);
        margin.AddChild(Columns("Match", "Map", "Victory", "Players", "Ping", Palette.UiTextDim));
        return margin;
    }

    private Button LobbyRow(SteamLobbyInfo m)
    {
        var players = m.PlayerSlots > 0 ? $"{m.Seated}/{m.PlayerSlots}" : $"{m.Members}/{m.MaxMembers}";
        var ping = m.PingMs < 0 ? "?" : $"{m.PingMs} ms";
        var name = m.Name.Length > 0 ? m.Name : "Unnamed match";
        var map = m.Map.Length > 0 ? m.Map + (m.IsSave ? " (save)" : "") : m.IsSave ? "Saved match" : "?";
        var victory = m.Victory.Length > 0 ? m.Victory : "?";
        var content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        content.AddThemeConstantOverride("separation", 0);
        content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.KeepSize, 6);
        content.AddChild(Columns(name, map, victory, players, ping, m.IsCompatible ? Palette.UiText : Palette.UiTextDim));
        var tooltip = "Show the match details";
        if (!m.IsCompatible)
        {
            content.AddChild(Hint($"Not joinable: {m.IncompatibleReason}."));
            tooltip = $"Not joinable: {m.IncompatibleReason}.";
        }
        else if (m.IsFull)
        {
            content.AddChild(Hint("Lobby is full."));
            tooltip = "Lobby is full. Show the match details";
        }
        var button = new Button
        {
            CustomMinimumSize = new Vector2(0, m.IsCompatible && !m.IsFull ? 38 : 54),
            TooltipText = tooltip,
            Disabled = !m.IsCompatible,
        };
        if (!m.IsCompatible) button.Modulate = new Color(1, 1, 1, 0.55f);
        else button.Pressed += () => Push?.Invoke(new SteamLobbyDetailsScreen(m));
        button.AddChild(content);
        return button;
    }

    private static Label Hint(string text)
    {
        var l = UiTheme.Label(text, 13, new Color(1f, 0.7f, 0.55f));
        l.MouseFilter = MouseFilterEnum.Ignore;
        return l;
    }

    private static HBoxContainer Columns(string name, string map, string victory, string players, string ping, Color color)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        row.AddChild(Cell(name, 0, color, true));
        row.AddChild(Cell(map, MapWidth, color));
        row.AddChild(Cell(victory, VictoryWidth, color));
        row.AddChild(Cell(players, PlayersWidth, color));
        row.AddChild(Cell(ping, PingWidth, color));
        return row;
    }

    private static Label Cell(string text, float width, Color color, bool expand = false)
    {
        var l = UiTheme.Label(text, 14, color);
        l.MouseFilter = MouseFilterEnum.Ignore;
        l.ClipText = true;
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.CustomMinimumSize = new Vector2(width, 0);
        if (expand) l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    private void ErrorMessage(string error) => ShowStatus(error);

    public override void OnClosed()
    {
        _lobby.LobbyListReceived -= Results;
        _lobby.LobbyError -= ErrorMessage;
    }
}

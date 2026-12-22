using System.Globalization;
using System.Text.Json;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Steam;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Tabs of the multiplayer hub.</summary>
public enum MultiplayerTab
{
    /// <summary>Steam lobby browser (frame 02).</summary>
    Steam,
    /// <summary>Join friends through the Steam overlay.</summary>
    Friends,
    /// <summary>Direct connect by address (frame 04).</summary>
    Direct,
}

/// <summary>Multiplayer hub (frames 02 to 06). One screen replaces Multiplayer, Browse, Steam lobby and Connecting:
/// tabs Steam lobbies (list with map, victory, players and ping, details with every rule before joining), Friends and
/// Direct connect (address, recent hosts, own addresses to share). Create lobby (Ctrl N) opens the dialog of frame 03,
/// joining opens the connecting dialog of frames 05 and 06 on top. Tabs, search and footer stay fixed, the lobby list
/// scrolls under its sticky header and the details panel scrolls on its own.</summary>
public sealed partial class MultiplayerScreen : MenuScreen
{
    private MultiplayerTab _tab;
    private TabStrip _tabs = null!;
    private Control _steamPage = null!, _friendsPage = null!, _directPage = null!;
    private LineEdit _search = null!;
    private KitButton _refresh = null!;
    private HBoxContainer _tools = null!;

    // Steam lobbies
    private SteamLobbyService? _lobby;
    private List<SteamLobbyInfo> _lobbies = new();
    private bool _searching;
    private string? _listError;
    private DataTable _table = null!;
    private VBoxContainer _listState = null!;
    private VBoxContainer _details = null!;
    private ulong _selected;

    // Direct connect
    private LineEdit _address = null!, _port = null!;
    private KitLabel _addressHint = null!;
    private VBoxContainer _recent = null!;

    private ConnectDialog? _connect;

    public MultiplayerScreen(MultiplayerTab tab = MultiplayerTab.Steam) => _tab = tab;

    public override string Title => "Multiplayer";

    private static bool SteamOn => SteamManager.IsRunning || MenuDemo.Active;

    protected override void Build()
    {
        Body.AddThemeConstantOverride("separation", 0);
        var top = Ui.HBox(UiTokens.S16);
        top.CustomMinimumSize = new Vector2(0, UiTokens.InputHeight);
        _tabs = new TabStrip(new[] { "Steam lobbies", "Friends", "Direct connect" }, (int)_tab) { ShowDivider = false };
        _tabs.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _tabs.TabChanged += i => ShowTab((MultiplayerTab)i);
        top.AddChild(_tabs);
        top.AddChild(Ui.Spacer());
        _tools = Ui.HBox(UiTokens.S16);
        _search = Ui.Input("", "Search host or map");
        _search.CustomMinimumSize = new Vector2(300, UiTokens.InputHeight);
        _search.SizeFlagsHorizontal = SizeFlags.Fill;
        _search.TextChanged += _ => FillTable();
        _tools.AddChild(_search);
        _refresh = Ui.Btn("Refresh", ButtonKind.Secondary, RefreshLobbies, "F5");
        _refresh.CustomMinimumSize = new Vector2(200, UiTokens.InputHeight);
        _tools.AddChild(_refresh);
        top.AddChild(_tools);
        Body.AddChild(top);
        Body.AddChild(Ui.Gap(0, 4));
        Body.AddChild(Ui.Divider());

        var pages = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        Body.AddChild(pages);
        _steamPage = BuildSteamPage();
        _friendsPage = BuildFriendsPage();
        _directPage = BuildDirectPage();
        pages.AddChild(_steamPage);
        pages.AddChild(_friendsPage);
        pages.AddChild(_directPage);

        AddFooterButton("Create lobby", () => OpenCreateLobby(), "Ctrl N");
        SetPrimary("Join lobby", JoinSelected);

        _lobby = SteamManager.GetLobby();
        if (_lobby is not null)
        {
            _lobby.LobbyListReceived += Results;
            _lobby.LobbyError += ListError;
        }
        if (MenuDemo.Active) { _lobbies = MenuDemo.Lobbies(); FillTable(); }
        else RefreshLobbies();
        ShowTab(_tab);
    }

    public override void OnShown()
    {
        // Back from a guest lobby that was joined through Steam: leave that Steam lobby too.
        if (_lobby is { InLobby: true } l && MatchLauncher.Current?.UsesSteamLobby != true && _connect is null) l.LeaveLobby();
        if (_recent is not null) FillRecent();
        base.OnShown();
    }

    public override void OnClosed()
    {
        _connect?.Dismiss();
        if (_lobby is null) return;
        _lobby.LobbyListReceived -= Results;
        _lobby.LobbyError -= ListError;
        if (_lobby.InLobby && MatchLauncher.Current?.UsesSteamLobby != true) _lobby.LeaveLobby();
    }

    private void ShowTab(MultiplayerTab tab)
    {
        _tab = tab;
        _tabs.Selected = (int)tab;
        _steamPage.Visible = tab == MultiplayerTab.Steam;
        _friendsPage.Visible = tab == MultiplayerTab.Friends;
        _directPage.Visible = tab == MultiplayerTab.Direct;
        _tools.Visible = tab == MultiplayerTab.Steam;
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        switch (_tab)
        {
            case MultiplayerTab.Steam:
                var sel = _lobbies.FirstOrDefault(l => l.LobbyId == _selected);
                string? reason = !SteamOn ? "Steam is not running."
                    : sel is null ? "Pick a lobby first."
                    : !sel.IsCompatible ? ShortReason(sel) + "."
                    : sel.IsFull ? "The lobby is full." : null;
                UpdatePrimary("Join lobby", JoinSelected, reason);
                SetFooterNote(reason is not null && sel is not null ? reason : "");
                break;
            case MultiplayerTab.Friends:
                UpdatePrimary("Open Steam friends", SteamManager.OpenFriendsOverlay, SteamOn ? null : "Steam is not running.");
                SetFooterNote("");
                break;
            default:
                UpdatePrimary("Connect", ConnectFromFields);
                SetFooterNote("");
                break;
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } k && IsVisibleInTree())
        {
            if (k.Keycode == Key.N && k.CtrlPressed) { GetViewport().SetInputAsHandled(); OpenCreateLobby(); return; }
            if (k.Keycode == Key.F5 && _tab == MultiplayerTab.Steam) { GetViewport().SetInputAsHandled(); RefreshLobbies(); return; }
        }
        base._UnhandledKeyInput(e);
    }

    /// <summary>Opens the Create lobby dialog (frame 03).</summary>
    public ModalDialog OpenCreateLobby() => CreateLobbyDialog.Open(s => Push?.Invoke(s));

    // ---- Steam lobbies (frame 02) --------------------------------------------------------------------

    private Control BuildSteamPage()
    {
        var page = Ui.HBox(UiTokens.S24);
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        var left = Ui.VBox(0);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.AddChild(Ui.Gap(0, 20));
        _table = new DataTable(new[]
        {
            new DataColumn("Lobby"), new DataColumn("Map", 214), new DataColumn("Victory", 164),
            new DataColumn("Players", 104), new DataColumn("Ping", 60),
        }, 52);
        _table.RowSelected += key => { _selected = (ulong)key; ShowDetails(); UpdateFooter(); };
        _table.RowActivated += key => { _selected = (ulong)key; JoinSelected(); };
        _table.SizeFlagsVertical = SizeFlags.ExpandFill;
        left.AddChild(_table);
        _listState = Ui.VBox(0);
        _listState.SizeFlagsVertical = SizeFlags.ExpandFill;
        left.AddChild(_listState);
        page.AddChild(left);

        var right = Ui.VBox(0);
        right.CustomMinimumSize = new Vector2(636, 0);
        right.AddChild(Ui.Gap(0, 24));
        var scroll = new ScrollRegion(0);
        _details = scroll.Content;
        var panel = DetailsPanel(scroll);
        panel.SizeFlagsVertical = SizeFlags.ExpandFill;
        right.AddChild(panel);
        page.AddChild(right);
        return page;
    }

    private void RefreshLobbies()
    {
        if (MenuDemo.Active) return;
        _listError = null;
        if (_lobby is null) { FillTable(); return; }
        _searching = true;
        FillTable();
        _lobby.RequestLobbyList();
    }

    private void Results(IReadOnlyList<SteamLobbyInfo> list)
    {
        _searching = false;
        _lobbies = list.ToList();
        FillTable();
    }

    private void ListError(string error)
    {
        if (_connect is not null) return;
        _searching = false;
        _listError = error;
        FillTable();
    }

    private static string HostName(SteamLobbyInfo m) =>
        MenuDemo.Active ? MenuDemo.HostName(m) : SteamManager.Service?.GetPersonaName(m.HostSteamId) ?? "";

    private static string ShortReason(SteamLobbyInfo m) =>
        m.GameVersion != SaveGameSerializer.GameVersion && m.GameVersion.Length > 0 ? $"Needs version {m.GameVersion}" : "Different game data";

    private static string LobbyName(SteamLobbyInfo m) => m.Name.Length > 0 ? m.Name : "Unnamed lobby";

    private static string MapLabel(SteamLobbyInfo m, MatchConfig? c)
    {
        if (c is not null) return MenuText.MapShort(MatchLauncher.Content, c.MapId) + (m.IsSave ? " (saved)" : "");
        return m.Map.Length > 0 ? m.Map + (m.IsSave ? " (saved)" : "") : m.IsSave ? "Saved match" : "Unknown";
    }

    private static string VictoryLabel(SteamLobbyInfo m, MatchConfig? c) =>
        c is not null ? MenuText.Victory(MatchLauncher.Content, c.VictoryConditionId, c.VictoryTargetOverride) : m.Victory.Length > 0 ? m.Victory : "Unknown";

    private static string PlayersLabel(SteamLobbyInfo m) => m.PlayerSlots > 0 ? $"{m.Seated} / {m.PlayerSlots}" : $"{m.Members} / {m.MaxMembers}";

    private void FillTable()
    {
        foreach (var c in _listState.GetChildren()) { _listState.RemoveChild(c); c.QueueFree(); }
        var tabText = _lobbies.Count > 0 && SteamOn ? $"Steam lobbies  {_lobbies.Count}" : "Steam lobbies";
        if (_tabs.Tabs.Count > 0) _tabs.Tabs[0].Text = tabText;
        Control? state = null;
        if (!SteamOn)
        {
            state = MenuParts.EmptyState("warning", "Steam is not running",
                "Start Steam and restart the game to browse lobbies. You can still play over Direct connect.",
                Ui.Btn("Go to Direct connect", ButtonKind.Secondary, () => ShowTab(MultiplayerTab.Direct)));
        }
        else if (_searching && _lobbies.Count == 0)
            state = MenuParts.EmptyState("search", "Looking for lobbies", "This takes a few seconds.", busy: true);
        else if (_listError is not null && _lobbies.Count == 0)
            state = MenuParts.EmptyState("warning", "The lobby list did not load", _listError, Ui.Btn("Try again", ButtonKind.Secondary, RefreshLobbies, "F5"));
        else if (_lobbies.Count == 0)
            state = MenuParts.EmptyState("population", "No open lobbies right now", "Create one and invite friends, or refresh in a moment.");

        var query = _search.Text.Trim();
        var shown = _lobbies
            .Where(m => query.Length == 0 || Contains(LobbyName(m), query) || Contains(HostName(m), query) || Contains(MapLabel(m, Config(m)), query))
            .OrderBy(m => m.IsCompatible ? 0 : 1)
            .ThenBy(m => !m.IsFull && (m.PlayerSlots <= 0 || m.Seated < m.PlayerSlots) ? 0 : 1)
            .ThenBy(m => m.PingMs < 0 ? int.MaxValue : m.PingMs)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.LobbyId)
            .ToList();
        if (state is null && shown.Count == 0)
            state = MenuParts.EmptyState("search", $"No lobby matches \"{query}\"", "Search looks at lobby names, hosts and maps.",
                Ui.Btn("Clear search", ButtonKind.Secondary, () => { _search.Text = ""; FillTable(); }));
        _table.Visible = state is null;
        _listState.Visible = state is not null;
        if (state is not null)
        {
            _listState.AddChild(state);
            _selected = 0;
        }
        _table.SetRows(shown.Select(Row));
        if (shown.All(m => m.LobbyId != _selected)) _selected = shown.FirstOrDefault(m => m.IsCompatible)?.LobbyId ?? 0;
        _table.Selected = _selected == 0 ? null : _selected;
        ShowDetails();
        UpdateFooter();
    }

    private static bool Contains(string text, string query) => text.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static DataRow Row(SteamLobbyInfo m)
    {
        var c = Config(m);
        var ok = m.IsCompatible;
        KitLabel Cell(string text, TextStyle style, Color color) => Ui.Text(text, style, color, ellipsis: true);
        var name = Cell(LobbyName(m), TextStyle.BodyStrong, ok ? UiTokens.Text : UiTokens.Text3);
        var victory = ok ? Cell(VictoryLabel(m, c), TextStyle.Secondary, UiTokens.Text2) : Cell(ShortReason(m), TextStyle.Secondary, UiTokens.DangerLabel);
        if (!ok) victory.Tip = new TooltipSpec("Cannot join", m.IncompatibleReason + ".");
        var ping = Cell(m.PingMs < 0 ? "Unknown" : $"{m.PingMs} ms", TextStyle.NumberSmall, ok ? (m.PingMs < 0 ? UiTokens.Text3 : UiTokens.Ping(m.PingMs)) : UiTokens.Text3);
        return new DataRow(m.LobbyId, new object[]
        {
            name, Cell(MapLabel(m, c), TextStyle.Secondary, ok ? UiTokens.Text2 : UiTokens.Text3), victory,
            Cell(PlayersLabel(m), TextStyle.NumberSmall, ok ? UiTokens.Text2 : UiTokens.Text3), ping,
        });
    }

    private static MatchConfig? Config(SteamLobbyInfo m)
    {
        if (m.ConfigJson.Length == 0) return null;
        try { return JsonSerializer.Deserialize<MatchConfig>(m.ConfigJson, SaveGameSerializer.JsonOptions); }
        catch (JsonException) { return null; }
    }

    private void ShowDetails()
    {
        foreach (var child in _details.GetChildren()) { _details.RemoveChild(child); child.QueueFree(); }
        var m = _lobbies.FirstOrDefault(l => l.LobbyId == _selected);
        if (m is null)
        {
            var empty = MenuParts.EmptyState("map", SteamOn ? "Pick a lobby" : "No lobby selected",
                "Its map, rules and players show here before you join.");
            empty.CustomMinimumSize = new Vector2(0, 600);
            _details.AddChild(empty);
            return;
        }
        var content = MatchLauncher.Content;
        var c = Config(m);
        var head = Ui.HBox(UiTokens.S24);
        var preview = new MapPreviewBox();
        preview.Show(c?.MapId);
        if (c is not null) preview.SetMarks(StartMarks(c, m.Seats));
        head.AddChild(preview);
        var info = Ui.VBox(0);
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        info.AddChild(MenuParts.DetailTitle(LobbyName(m)));
        info.AddChild(Ui.Gap(0, 12));
        var host = HostName(m);
        info.AddChild(Ui.Text((host.Length > 0 ? $"Hosted by {host}" : "Hosted") + (m.IsSave ? ", saved match" : "") + " on Steam", TextStyle.Secondary, UiTokens.Text2, ellipsis: true));
        info.AddChild(Ui.Gap(0, 18));
        var kv = new KeyValueList();
        if (c is not null)
        {
            kv.Add("Map", MenuText.MapLong(content, c.MapId));
            if (MenuText.IslandSizes(c.MapId) is { } sizes) kv.Add("Island sizes", sizes);
            if (MenuText.Climate(c.MapId) is { } climate) kv.Add("Climate", climate);
            kv.Add("Start", MenuText.Start(content, c));
            kv.Add("Victory", VictoryLabel(m, c));
            kv.Add("Pirates", MenuText.Pirates(c));
            kv.Add("Natives", c.NativeMode.ToString());
            kv.Add("Disasters", c.DisastersEnabled ? "On" : "Off");
            kv.Add("Speed", $"{c.InitialSpeed}x");
        }
        else
        {
            kv.Add("Map", MapLabel(m, null));
            kv.Add("Victory", VictoryLabel(m, null));
            kv.Add("Rules", "The host has not shared them yet");
        }
        if (!m.IsCompatible) kv.Add("Version", m.IncompatibleReason ?? "", UiTokens.DangerLabel);
        info.AddChild(kv);
        head.AddChild(info);
        _details.AddChild(head);
        _details.AddChild(Ui.Gap(0, 24));
        _details.AddChild(Ui.Divider());
        _details.AddChild(Ui.Gap(0, 20));
        var spectators = Math.Max(0, m.Members - m.Seated);
        _details.AddChild(Ui.Overline($"Players {PlayersLabel(m)}" + (spectators > 0 ? $", {spectators} spectator{(spectators == 1 ? "" : "s")}" : "")));
        _details.AddChild(Ui.Gap(0, 12));
        var seats = Seats(m.Seats);
        if (seats.Count == 0) _details.AddChild(Ui.Text("The host has not shared the slots yet.", TextStyle.Secondary, UiTokens.Text3));
        foreach (var (slot, name) in seats)
        {
            var open = name == "(free)";
            var index = int.TryParse(slot, out var n) ? n : 0;
            var slotColor = c?.Slots.FirstOrDefault(s => s.SlotIndex == index - 1)?.Color;
            _details.AddChild(MenuParts.PlayerLine(index, open ? null : MenuText.PlayerColor(slotColor, index - 1),
                open ? "Open slot" : name, !open && name == host ? "Host" : "", open, 40));
        }
        _details.AddChild(Ui.Gap(0, 24));
        _details.AddChild(Ui.Paragraph(m.IsCompatible
            ? "You join as a spectator and are seated in the first open slot. You can switch slots in the lobby."
            : $"{m.IncompatibleReason}. Both players need the same game version to play together.", TextStyle.Secondary, UiTokens.Text2));
    }

    /// <summary>Start harbour colours as the lobby shows them: the k-th active slot (human or AI) gets the k-th start, open
    /// seats stay white, unused starts grey (same rule as <c>MatchSetupScreen.RefreshMarks</c>).</summary>
    private static List<Color?> StartMarks(MatchConfig config, string seats)
    {
        var free = Seats(seats).Where(e => e.Name == "(free)").Select(e => e.Slot).ToHashSet();
        var colors = new List<Color?>();
        foreach (var slot in config.Slots.OrderBy(s => s.SlotIndex))
        {
            if (slot.Kind is not (SlotKind.Human or SlotKind.Ai)) continue;
            var open = slot.Kind == SlotKind.Human && free.Contains((slot.SlotIndex + 1).ToString(CultureInfo.InvariantCulture));
            colors.Add(open ? null : MenuText.PlayerColor(slot.Color, slot.SlotIndex));
        }
        while (colors.Count < 16) colors.Add(UiTokens.Hex("3A4A52")); // more than any map has starts
        return colors;
    }

    /// <summary>Parses "1:Ann;2:(free)" into (slot number, name) pairs; malformed entries are skipped.</summary>
    private static List<(string Slot, string Name)> Seats(string seats)
    {
        var list = new List<(string, string)>();
        foreach (var entry in seats.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = entry.IndexOf(':');
            if (colon <= 0 || colon == entry.Length - 1) continue;
            list.Add((entry[..colon], entry[(colon + 1)..]));
        }
        return list;
    }

    private void JoinSelected()
    {
        var m = _lobbies.FirstOrDefault(l => l.LobbyId == _selected);
        if (m is null || !m.IsCompatible || m.IsFull || !SteamOn || MenuDemo.Active) return;
        JoinSteamLobby(m.LobbyId, LobbyName(m));
    }

    /// <summary>Joins a Steam lobby (browser row, invite, <c>+connect_lobby</c>) with the connecting dialog.</summary>
    public void JoinSteamLobby(ulong lobbyId, string name = "")
    {
        ShowTab(MultiplayerTab.Steam);
        StartConnect(ConnectDialog.SteamLobby(lobbyId, name));
    }

    // ---- Friends ------------------------------------------------------------------------------------

    private Control BuildFriendsPage()
    {
        var page = Ui.VBox(0);
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.AddChild(MenuParts.EmptyState("chat", SteamOn ? "Play with Steam friends" : "Steam is not running",
            SteamOn
                ? "Lobbies for friends only do not show in the list. Join a friend from the Steam overlay or accept their invite. The lobby then opens here."
                : "Start Steam and restart the game to join friends. You can still play over Direct connect."));
        return page;
    }

    // ---- Direct connect (frame 04) ------------------------------------------------------------------

    private Control BuildDirectPage()
    {
        var page = Ui.HBox(40);
        page.SizeFlagsVertical = SizeFlags.ExpandFill;
        var leftCol = Ui.VBox(0);
        leftCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        leftCol.AddChild(Ui.Gap(0, 39));
        var join = Ui.VBox(0);
        join.AddChild(Ui.Text("Join by address", TextStyle.PanelTitle));
        join.AddChild(Ui.Gap(0, 12));
        join.AddChild(Ui.Paragraph("For LAN parties or when Steam is not running. Both sides need the same game version.", TextStyle.Secondary, UiTokens.Text2));
        join.AddChild(Ui.Gap(0, 32));
        var fields = Ui.HBox(UiTokens.S24);
        var addressCol = Ui.VBox(UiTokens.S8);
        addressCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        addressCol.AddChild(Ui.Overline("Host address"));
        var lastPort = AppSettings.RecentHosts.FirstOrDefault()?.Port ?? AppSettings.DirectPort;
        _address = Ui.Input(MenuDemo.Active ? "192.168.1.20" : AppSettings.LastDirectHost, "192.168.1.20");
        _address.TextSubmitted += _ => ConnectFromFields();
        _address.TextChanged += _ => ClearAddressError();
        addressCol.AddChild(_address);
        fields.AddChild(addressCol);
        var portCol = Ui.VBox(UiTokens.S8);
        portCol.AddChild(Ui.Overline("Port"));
        var portRow = Ui.HBox(UiTokens.S12);
        _port = Ui.Input(lastPort.ToString(CultureInfo.InvariantCulture), "27960", 5);
        _port.SizeFlagsHorizontal = SizeFlags.Fill;
        _port.CustomMinimumSize = new Vector2(140, UiTokens.InputHeight);
        _port.TextSubmitted += _ => ConnectFromFields();
        _port.TextChanged += _ => ClearAddressError();
        portRow.AddChild(_port);
        var portInfo = Ui.Info("Port", "Network port the host listens on. Only change it if the host told you a different one.", "Default 27960. TCP, unencrypted.");
        portInfo.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        portRow.AddChild(portInfo);
        portCol.AddChild(portRow);
        fields.AddChild(portCol);
        join.AddChild(fields);
        join.AddChild(Ui.Gap(0, 10));
        _addressHint = Ui.Text("", TextStyle.Small, UiTokens.Text3);
        ClearAddressError();
        join.AddChild(_addressHint);
        join.AddChild(Ui.Gap(0, 34));
        join.AddChild(Ui.Overline("Recent"));
        join.AddChild(Ui.Gap(0, 10));
        _recent = Ui.VBox(UiTokens.S4);
        join.AddChild(_recent);
        FillRecent();
        var joinPanel = DetailsPanel(join);
        joinPanel.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        leftCol.AddChild(joinPanel);
        page.AddChild(leftCol);

        var rightCol = Ui.VBox(0);
        rightCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightCol.AddChild(Ui.Gap(0, 39));
        var host = Ui.VBox(0);
        host.AddChild(Ui.Text("Hosting yourself?", TextStyle.PanelTitle));
        host.AddChild(Ui.Gap(0, 12));
        host.AddChild(Ui.Paragraph("Create a lobby with Direct connect (LAN or IP), then share one of these addresses with your players:", TextStyle.Secondary, UiTokens.Text2));
        host.AddChild(Ui.Gap(0, 30));
        var port = AppSettings.DirectPort;
        var addresses = MenuDemo.Active ? new List<(string, string)> { ("192.168.1.14", "Ethernet (LAN)"), ("10.8.0.3", "VPN adapter") } : DirectConnect.LocalAddresses();
        if (addresses.Count == 0)
            host.AddChild(Ui.Paragraph("No network address found. Check that this PC is connected to a network.", TextStyle.Secondary, UiTokens.Text3));
        var list = new ScrollRegion(UiTokens.S8) { CustomMinimumSize = new Vector2(0, Math.Min(addresses.Count, 4) * 52 - (addresses.Count > 0 ? 8 : 0)) };
        foreach (var (address, adapter) in addresses)
        {
            var row = Ui.HBox(UiTokens.S16);
            row.CustomMinimumSize = new Vector2(0, 44);
            var a = Ui.Text($"{address} : {port}", TextStyle.BodyStrong);
            a.AddThemeFontSizeOverride("font_size", 16);
            a.CustomMinimumSize = new Vector2(280, 0);
            row.AddChild(a);
            row.AddChild(Ui.Text(adapter, TextStyle.Small, UiTokens.Text3, ellipsis: true));
            KitButton? copy = null;
            copy = Ui.Btn("Copy", ButtonKind.Secondary, () =>
            {
                DisplayServer.ClipboardSet($"{address}:{port}");
                copy!.Text = "Copied";
                GetTree().CreateTimer(1.5).Timeout += () => { if (IsInstanceValid(copy)) copy.Text = "Copy"; };
            }, size: ButtonSize.Compact);
            copy.CustomMinimumSize = new Vector2(116, 40);
            copy.Tip = TooltipSpec.Label($"Copy {address}:{port}");
            row.AddChild(copy);
            list.Content.AddChild(row);
        }
        if (addresses.Count > 0) host.AddChild(list);
        host.AddChild(Ui.Gap(0, 24));
        host.AddChild(Ui.Paragraph($"Players outside your network need port {port} forwarded on your router.", TextStyle.Small, UiTokens.Text3));
        var hostPanel = DetailsPanel(host);
        hostPanel.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        rightCol.AddChild(hostPanel);
        page.AddChild(rightCol);
        return page;
    }

    private void ClearAddressError()
    {
        if (_addressHint is null) return;
        Ui.SetError(_address, false);
        Ui.SetError(_port, false);
        _addressHint.Text = "IPv4 address or host name. On the same PC use 127.0.0.1.";
        Ui.Tint(_addressHint, UiTokens.Text3);
    }

    private void AddressError(LineEdit field, string text)
    {
        Ui.SetError(field, true);
        _addressHint.Text = text;
        Ui.Tint(_addressHint, UiTokens.DangerLabel);
        field.GrabFocus();
    }

    private void FillRecent()
    {
        foreach (var c in _recent.GetChildren()) { _recent.RemoveChild(c); c.QueueFree(); }
        var hosts = MenuDemo.Active ? MenuDemo.RecentHosts() : AppSettings.RecentHosts;
        if (hosts.Count == 0)
        {
            _recent.AddChild(Ui.Text("Addresses you join show here.", TextStyle.Secondary, UiTokens.Text3));
            return;
        }
        foreach (var r in hosts)
        {
            var row = Ui.Row("", 48);
            var line = Ui.HBox(UiTokens.S12);
            line.MouseFilter = MouseFilterEnum.Ignore;
            line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            line.OffsetLeft = 16; line.OffsetRight = -16;
            var a = Ui.Text($"{r.Host} : {r.Port}", TextStyle.BodyStrong, ellipsis: true);
            a.MouseFilter = MouseFilterEnum.Ignore;
            line.AddChild(a);
            var when = MenuText.Ago(DateTimeOffset.FromUnixTimeSeconds(r.UnixSeconds).UtcDateTime);
            var note = Ui.Text(r.Label.Length > 0 ? $"{r.Label}, {when}" : char.ToUpperInvariant(when[0]) + when[1..], TextStyle.Small, UiTokens.Text3);
            note.HorizontalAlignment = HorizontalAlignment.Right;
            note.MouseFilter = MouseFilterEnum.Ignore;
            line.AddChild(note);
            row.AddChild(line);
            row.Tip = TooltipSpec.Label("Fill in this address, double click to connect");
            var host = r.Host;
            var port = r.Port;
            row.Pressed += () =>
            {
                _address.Text = host;
                _port.Text = port.ToString(CultureInfo.InvariantCulture);
                ClearAddressError();
            };
            row.GuiInput += e =>
            {
                if (e is InputEventMouseButton { DoubleClick: true, ButtonIndex: MouseButton.Left }) ConnectFromFields();
            };
            _recent.AddChild(row);
        }
    }

    private void ConnectFromFields()
    {
        var host = _address.Text.Trim();
        if (!DirectConnect.IsValidHost(host))
        {
            AddressError(_address, host.Length == 0 ? "Enter the host's address first." : "Enter an IPv4 address or host name, without the port.");
            return;
        }
        if (!int.TryParse(_port.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            AddressError(_port, "Enter a port from 1 to 65535. The default is 27960.");
            return;
        }
        if (MenuDemo.Active) return;
        StartConnect(ConnectDialog.Direct($"{host}:{port}"));
    }

    /// <summary>Direct join to "host:port" (<c>--direct-join</c>): fills the fields and connects.</summary>
    public void ConnectTo(string address)
    {
        ShowTab(MultiplayerTab.Direct);
        if (DirectConnect.TryParse(address, out var host, out var port))
        {
            _address.Text = host;
            _port.Text = port.ToString(CultureInfo.InvariantCulture);
        }
        StartConnect(ConnectDialog.Direct(address));
    }

    /// <summary>DD-078: rejoin the match whose slot is kept for this player.</summary>
    public void Rejoin(RejoinTarget target)
    {
        if (target.Address is { } a && DirectConnect.TryParse(a, out var host, out var port))
        {
            _address.Text = host;
            _port.Text = port.ToString(CultureInfo.InvariantCulture);
        }
        StartConnect(ConnectDialog.Rejoin(target));
    }

    private void StartConnect(ConnectDialog dialog)
    {
        _connect?.Dismiss();
        _connect = dialog;
        dialog.EnterLobby = s => { _connect = null; Push?.Invoke(s); };
        dialog.Closed += () => { _connect = null; FillRecent(); };
        AddChild(dialog);
        dialog.Start();
    }
}

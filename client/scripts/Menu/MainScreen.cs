using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI.Kit;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Main menu (frame 01, 21:9 variant). One brass primary: Continue loads the latest compatible save, Rejoin
/// takes its place while a multiplayer match keeps the player's slot, Singleplayer when there is no save. Every entry
/// says where it leads on the right, Steam status sits once bottom left, the version bottom right. Development
/// scenarios only show in debug builds.</summary>
public sealed partial class MainScreen : MenuScreen
{
    private const int ColumnWidth = 440;
    private VBoxContainer _menu = null!;
    private Control _topGap = null!, _titleGap = null!;
    private KitButton? _primaryButton;
    private string? _message;

    public override string Title => "Island Economy RTS";
    public override string? Breadcrumb => null;
    protected override bool ShowHeader => false;
    protected override bool ShowFooter => false;
    protected override bool Opaque => false;

    protected override void Build()
    {
        Body.AddThemeConstantOverride("separation", 0);
        _topGap = Ui.Gap(0, 160);
        Body.AddChild(_topGap);
        var title = Ui.Text(Title, TextStyle.Display);
        Body.AddChild(title);
        _titleGap = Ui.Gap(0, 84);
        Body.AddChild(_titleGap);
        _menu = Ui.VBox(0);
        _menu.CustomMinimumSize = new Vector2(ColumnWidth, 0);
        _menu.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Body.AddChild(_menu);
        Body.AddChild(Ui.Spacer());

        var bottom = Ui.HBox(UiTokens.S8);
        bottom.CustomMinimumSize = new Vector2(0, 24);
        var running = SteamManager.IsRunning;
        var dot = new MenuParts.Dot(running ? UiTokens.Success : UiTokens.Text3, false)
        {
            CustomMinimumSize = new Vector2(8, 8), SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        bottom.AddChild(dot);
        bottom.AddChild(Ui.Text(SteamLine(), TextStyle.Small, UiTokens.Text3));
        bottom.AddChild(Ui.Spacer());
        var version = Ui.Text($"Version {AppInfo.Version}", TextStyle.Small, UiTokens.Text3);
        version.HorizontalAlignment = HorizontalAlignment.Right;
        bottom.AddChild(version);
        Body.AddChild(bottom);
        Body.AddChild(Ui.Gap(0, 38));
        Refresh();
    }

    /// <summary>Shows a one-line message above the menu (connection lost, scenario errors).</summary>
    public void Message(string text)
    {
        _message = text;
        if (_menu is not null) Refresh();
    }

    public override void OnShown()
    {
        if (_menu is null) return;
        Refresh();
        base.OnShown();
    }

    /// <inheritdoc/>
    protected override BaseButton? EnterTarget => _primaryButton;

    private static string SteamLine()
    {
        if (SteamManager.IsRunning) return $"Steam: signed in as {SteamManager.PersonaName}";
        if (SteamManager.Service is null) return LaunchOptions.NoSteam ? "Steam: off for this session" : "Steam: not set up, multiplayer through direct connect";
        return "Steam: not running, multiplayer through direct connect";
    }

    private void Refresh()
    {
        foreach (var c in _menu.GetChildren()) { _menu.RemoveChild(c); c.QueueFree(); }
        var content = MatchLauncher.Content;
        var saves = MenuDemo.Active ? MenuDemo.Saves() : SaveManager.List(content);
        var playable = saves.Where(e => e.Compatible && e.Header?.IsMultiplayer == false).ToList();
        var latest = playable.FirstOrDefault();
        var rejoin = MenuDemo.Active ? null : MatchLauncher.LastRejoin;

        if (_message is { Length: > 0 } msg)
        {
            var note = Ui.HBox(UiTokens.S8);
            var icon = Ui.Icon("warning", 18, UiTokens.Warning);
            icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            note.AddChild(icon);
            note.AddChild(Ui.Paragraph(msg, TextStyle.Secondary, UiTokens.Text2));
            _menu.AddChild(note);
            _menu.AddChild(Ui.Gap(0, 20));
        }

        Action primaryAction;
        string primaryText;
        if (rejoin is not null)
        {
            // DD-078: the slot stays reserved after a dropped connection; one click brings the guest back.
            _menu.AddChild(Ui.Overline("Rejoin"));
            _menu.AddChild(Ui.Gap(0, 13));
            _menu.AddChild(Card($"Match on {rejoin.Describe}", rejoin.SteamLobby ? "Steam lobby" : "Direct connect",
                "Your slot is kept for you while the match runs."));
            primaryText = "Rejoin match";
            primaryAction = () => OpenHub(hub => hub.Rejoin(rejoin));
        }
        else if (latest?.Header is { } h)
        {
            var local = MenuText.LocalPlayer(h);
            _menu.AddChild(Ui.Overline("Continue"));
            _menu.AddChild(Ui.Gap(0, 13));
            _menu.AddChild(Card(latest.DisplayName + (latest.IsAutosave ? " (autosave)" : ""),
                $"{MenuText.MapShort(content, h.MapId)}, {MenuText.GameTime(h.Tick)} played, saved {MenuText.Saved(h.CreatedUtc, true).ToLowerInvariant()}",
                local?.Population is null ? "" : $"{MenuText.Population(content, local)}, {MenuText.Coins(local.Treasury)}"));
            primaryText = "Continue";
            primaryAction = () => Load(latest.Path);
        }
        else
        {
            primaryText = "Singleplayer";
            primaryAction = OpenSingleplayer;
        }
        if (rejoin is not null || latest is not null) _menu.AddChild(Ui.Gap(0, 16));
        _primaryButton = Ui.Btn(primaryText, ButtonKind.Primary, primaryAction, "Enter", size: ButtonSize.Menu);
        _primaryButton.AddThemeFontSizeOverride("font_size", 17);
        _menu.AddChild(_primaryButton);
        _menu.AddChild(Ui.Gap(0, 36));

        var entries = Ui.VBox(UiTokens.S4);
        _menu.AddChild(entries);
        if (primaryText != "Singleplayer") entries.AddChild(new MenuEntry("Singleplayer", "Map, opponents and rules", OpenSingleplayer));
        entries.AddChild(new MenuEntry("Quick play", "You vs. one Medium AI", () => MatchLauncher.StartQuickPlay(GetTree())));
        entries.AddChild(new MenuEntry("Multiplayer", SteamManager.IsRunning ? "Steam lobbies, direct connect" : "Direct connect, Steam offline",
            () => OpenHub(null)));
        var count = saves.Count(e => e.Header?.IsMultiplayer != true);
        entries.AddChild(new MenuEntry("Load game", count switch { 0 => "No saves yet", 1 => "1 save", _ => $"{count} saves" },
            () => Push?.Invoke(new LoadGameScreen())));
        entries.AddChild(new MenuEntry("Records", "Your best final scores", () => Push?.Invoke(new LeaderboardScreen())));
        if (OS.IsDebugBuild())
            entries.AddChild(new MenuEntry("Scenarios", "Development test maps", () => Push?.Invoke(new ScenariosScreen())));
        entries.AddChild(new MenuEntry("Settings", null, () => Push?.Invoke(new SettingsScreen())));
        _menu.AddChild(Ui.Gap(0, 12));
        _menu.AddChild(Ui.Divider());
        _menu.AddChild(Ui.Gap(0, 11));
        _menu.AddChild(new MenuEntry("Quit to desktop", null, () => GetTree().Quit(), quiet: true));
        FitHeight();
    }

    private void OpenSingleplayer() => Push?.Invoke(new MatchSetupScreen(MatchSetupMode.Singleplayer));

    private void OpenHub(Action<MultiplayerScreen>? then)
    {
        var hub = new MultiplayerScreen(then is null ? MultiplayerTab.Steam : MultiplayerTab.Direct);
        Push?.Invoke(hub);
        then?.Invoke(hub);
    }

    private static PanelContainer Card(string title, string line2, string line3)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(new Color(UiTokens.Surface, 0.92f), UiTokens.Line, 1, UiTokens.RadiusCard, 20, 16));
        var col = Ui.VBox(4);
        var t = Ui.Text(title, TextStyle.BodyStrong, ellipsis: true);
        t.AddThemeFontSizeOverride("font_size", 17);
        col.AddChild(t);
        col.AddChild(Ui.Text(line2, TextStyle.Secondary, UiTokens.Text2, ellipsis: true));
        if (line3.Length > 0) col.AddChild(Ui.Text(line3, TextStyle.Secondary, UiTokens.Text3, ellipsis: true));
        card.AddChild(col);
        card.CustomMinimumSize = new Vector2(ColumnWidth, 0);
        return card;
    }

    private void Load(string path)
    {
        if (MenuDemo.Active) return;
        var error = MatchLauncher.LoadAndStart(GetTree(), path);
        if (error is not null) Message(error);
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationResized) FitHeight();
    }

    /// <summary>Frame 01 spacing at 1080 (title at 160, menu block at 312); smaller screens shrink the two gaps first
    /// so the whole menu stays on screen at 1280 x 720 (1600 x 900 logical).</summary>
    private void FitHeight()
    {
        if (_topGap is null) return;
        var h = Size.Y > 0 ? Size.Y : 1080;
        _topGap.CustomMinimumSize = new Vector2(0, Math.Clamp(h - 920, 32, 160));
        _titleGap.CustomMinimumSize = new Vector2(0, Math.Clamp(h - 996, 28, 84));
    }
}

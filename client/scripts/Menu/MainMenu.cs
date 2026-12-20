using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Simulation.Scenarios;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Main menu scene: a stack of <see cref="MenuScreen"/> pages in a centred panel, with version and Steam
/// status in the corners. Also runs the start-up actions from the command line (<c>--scenario</c>,
/// <c>--direct-host</c>, <c>--direct-join</c>, <c>--smoke-test</c>).</summary>
public sealed partial class MainMenu : Control
{
    private PanelContainer _panel = null!;
    private readonly Stack<MenuScreen> _stack = new();
    private Label _steam = null!;
    private double _steamRefresh;

    public MenuScreen? CurrentScreen => _stack.Count > 0 ? _stack.Peek() : null;

    public override void _Ready()
    {
        Theme = UiTheme.Get();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = new Color(0.10f, 0.20f, 0.27f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        AddChild(new MenuBackdrop { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(center);
        _panel = new PanelContainer();
        center.AddChild(_panel);

        var version = UiTheme.Label($"Version {AppInfo.Version}", 13, Palette.UiTextDim);
        version.SetAnchorsPreset(LayoutPreset.BottomRight);
        version.GrowHorizontal = GrowDirection.Begin;
        version.GrowVertical = GrowDirection.Begin;
        version.Position = new Vector2(-12, -10);
        AddChild(version);
        _steam = UiTheme.Label(SteamManager.StatusText, 13, Palette.UiTextDim);
        _steam.SetAnchorsPreset(LayoutPreset.BottomLeft);
        _steam.GrowVertical = GrowDirection.Begin;
        _steam.Position = new Vector2(12, -10);
        AddChild(_steam);

        Show(new MainScreen());
        if (SteamManager.GetLobby() is { } lobby) lobby.InviteAccepted += JoinInvite;
        if (MatchLauncher.MenuMessage is { } msg)
        {
            MatchLauncher.MenuMessage = null;
            ((MainScreen)CurrentScreen!).Message(msg);
        }

        if (LaunchOptions.ConsumeStartupAction()) CallDeferred(MethodName.RunStartupAction);
    }

    /// <summary>Replaces the whole stack with <paramref name="screen"/>.</summary>
    public void Show(MenuScreen screen)
    {
        while (_stack.Count > 0) PopInternal();
        PushScreen(screen, root: true);
    }

    public void PushScreen(MenuScreen screen, bool root = false)
    {
        if (CurrentScreen is { } top)
        {
            _panel.RemoveChild(top);
        }
        if (!root) screen.Back = Pop;
        screen.Push = s => PushScreen(s);
        _stack.Push(screen);
        _panel.AddChild(screen);
        screen.CustomMinimumSize = new Vector2(0, Mathf.Min(GetViewportRect().Size.Y - 120, root ? 600 : 640));
    }

    public void Pop()
    {
        if (_stack.Count <= 1) return;
        PopInternal();
        if (CurrentScreen is { } top) _panel.AddChild(top);
    }

    private void PopInternal()
    {
        var s = _stack.Pop();
        s.OnClosed();
        if (s.GetParent() == _panel) _panel.RemoveChild(s);
        s.QueueFree();
    }

    public override void _Process(double delta)
    {
        CurrentScreen?.Tick(delta);
        _steamRefresh -= delta;
        if (_steamRefresh <= 0)
        {
            _steamRefresh = 1;
            var text = SteamManager.StatusText;
            if (_steam.Text != text) _steam.Text = text;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } && e.IsActionPressed("cancel") && _stack.Count > 1)
        {
            Pop();
            GetViewport().SetInputAsHandled();
        }
    }

    private void JoinInvite(ulong id, ulong friend)
    {
        while (_stack.Count > 1) Pop();
        PushScreen(new SteamLobbyScreen(joinId: id));
    }

    public override void _ExitTree()
    {
        if (SteamManager.Lobby is { } lobby) lobby.InviteAccepted -= JoinInvite;
        while (_stack.Count > 0)
        {
            var page = _stack.Pop();
            page.OnClosed();
            if (page.GetParent() is null) page.QueueFree();
        }
    }

    private void RunStartupAction()
    {
        if (SteamManager.IsRunning && ulong.TryParse(LaunchOptions.SteamLobby, out var lobbyId) && lobbyId != 0)
        {
            PushScreen(new SteamLobbyScreen(joinId: lobbyId));
            return;
        }
        if (LaunchOptions.LoadSave is { } savePath)
        {
            MatchLauncher.StartLocal(GetTree(), SaveManager.Load(savePath, MatchLauncher.Content));
            return;
        }
        if (LaunchOptions.Scenario is { } scenario)
        {
            var error = MatchLauncher.StartScenario(GetTree(), scenario, new ScenarioOptions());
            if (error is null) return;
            GD.PushError(error);
            ((MainScreen)CurrentScreen!).Message(error);
            if (LaunchOptions.SmokeTest || LaunchOptions.ScenarioTest) GetTree().Quit(1);
            return;
        }
        if (LaunchOptions.DirectHost is { } port)
        {
            if (!int.TryParse(port, out var p))
            {
                ((MainScreen)CurrentScreen!).Message("Invalid TCP port.");
                return;
            }
            var error = DirectConnect.HostQuickPlay(GetTree(), p);
            if (error is not null)
            {
                GD.PushError(error);
                ((MainScreen)CurrentScreen!).Message(error);
                if (LaunchOptions.SmokeTest) GetTree().Quit(1);
            }
            return;
        }
        if (LaunchOptions.DirectJoin is { } address)
        {
            PushScreen(new ConnectScreen(address));
            return;
        }
        if (LaunchOptions.CameraShots != null && !LaunchOptions.SmokeTest)
        {
            MatchLauncher.StartQuickPlay(GetTree());
            return;
        }
        if (LaunchOptions.SmokeTest)
        {
            // Construct the real screens to catch layout/configuration failures before starting Quick Play.
            foreach (var page in new MenuScreen[]
            {
                new MatchSetupScreen(MatchSetupMode.Singleplayer),
                new MatchSetupScreen(MatchSetupMode.DirectHost, AppSettings.DirectPort),
                new MultiplayerScreen(), new SavedMatchScreen(), new ScenariosScreen(),
                new LoadGameScreen(), new SettingsScreen(), new LeaderboardScreen(),
            })
            {
                PushScreen(page);
                if (page is MatchSetupScreen setup && setup.BuildConfig().Slots.Count < 2)
                {
                    GD.PushError("Missing match setup slots");
                    GetTree().Quit(1);
                    return;
                }
                Pop();
            }
            MatchLauncher.StartQuickPlay(GetTree());
        }
    }
}

/// <summary>Decorative islands behind the menu (drawn, no assets).</summary>
public sealed partial class MenuBackdrop : Control
{
    public override void _Draw()
    {
        var size = Size;
        var sand = new Color(0.80f, 0.72f, 0.50f, 0.35f);
        var green = new Color(0.30f, 0.52f, 0.30f, 0.35f);
        var rng = new RandomNumberGenerator { Seed = 7 };
        for (var i = 0; i < 9; i++)
        {
            var c = new Vector2(rng.RandfRange(0, size.X), rng.RandfRange(0, size.Y));
            var r = rng.RandfRange(40, 140);
            DrawCircle(c, r * 1.12f, sand);
            DrawCircle(c, r, green);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) QueueRedraw();
    }
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Steam;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Scenarios;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Main menu scene: the backdrop (sea, islands and the legibility scrim, frame 01) and a stack of full-screen
/// <see cref="MenuScreen"/>s. Esc goes back on the top screen (dialogs and popups close first, they sit on their own
/// layers). Also runs the start-up actions from the command line (<c>--scenario</c>, <c>--direct-host</c>,
/// <c>--direct-join</c>, <c>--smoke-test</c>, <c>--ui-gallery</c>, <c>--menu-shots</c>).</summary>
public sealed partial class MainMenu : Control
{
	private Control _host = null!;
	private MenuBackdrop _backdrop = null!;
	private readonly Stack<MenuScreen> _stack = new();

	private static bool _introShown;

	public MenuScreen? CurrentScreen => _stack.Count > 0 ? _stack.Peek() : null;

	public override void _Ready()
	{
		Theme = UiTheme.Get();
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_backdrop = new MenuBackdrop { MouseFilter = MouseFilterEnum.Ignore };
		_backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_backdrop);
		_host = new Control { MouseFilter = MouseFilterEnum.Ignore };
		_host.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_host);

		var main = new MainScreen();
		if (MatchLauncher.MenuMessage is { } msg)
		{
			MatchLauncher.MenuMessage = null;
			main.Message(msg);
		}
		Show(main);
		if (SteamManager.GetLobby() is { } lobby) lobby.InviteAccepted += JoinInvite;

		if (!_introShown && !LaunchOptions.Automated) FadeFromSplash();
		_introShown = true;

		if (LaunchOptions.ConsumeStartupAction()) CallDeferred(MethodName.RunStartupAction);
	}

	/// <summary>The boot splash shows the same chart: it stays for the first frame and fades into the menu.</summary>
	private void FadeFromSplash()
	{
		var chart = new SeaChart();
		AddChild(chart);
		var fade = chart.CreateTween();
		fade.TweenInterval(0.15);
		fade.TweenProperty(chart, "modulate:a", 0f, 0.6);
		fade.TweenCallback(Callable.From(chart.QueueFree));
	}

	/// <summary>Replaces the whole stack with <paramref name="screen"/>.</summary>
	public void Show(MenuScreen screen)
	{
		while (_stack.Count > 0) PopInternal();
		PushScreen(screen, root: true);
	}

	/// <summary>Puts <paramref name="screen"/> on top. Non-root screens get a Back that pops them.</summary>
	public void PushScreen(MenuScreen screen, bool root = false)
	{
		if (CurrentScreen is { } top && top.GetParent() == _host) _host.RemoveChild(top);
		if (!root) screen.Back = Pop;
		screen.Push = s => PushScreen(s);
		_stack.Push(screen);
		_host.AddChild(screen);
		screen.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		screen.OnShown();
	}

	/// <summary>Closes the top screen and shows the one below.</summary>
	public void Pop()
	{
		if (_stack.Count <= 1) return;
		PopInternal();
		if (CurrentScreen is { } top)
		{
			_host.AddChild(top);
			top.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			top.OnShown();
		}
	}

	private void PopInternal()
	{
		var s = _stack.Pop();
		s.OnClosed();
		if (s.GetParent() == _host) _host.RemoveChild(s);
		s.QueueFree();
	}

	public override void _Process(double delta) => CurrentScreen?.Tick(delta);

	public override void _UnhandledInput(InputEvent e)
	{
		if (e is InputEventKey { Pressed: true, Echo: false } && (e.IsActionPressed("cancel") || e.IsActionPressed("ui_cancel")) && _stack.Count > 1)
		{
			GetViewport().SetInputAsHandled();
			CurrentScreen?.RequestBack();
		}
	}

	private void JoinInvite(ulong id, ulong friend)
	{
		while (_stack.Count > 1) Pop();
		var hub = new MultiplayerScreen();
		PushScreen(hub);
		hub.JoinSteamLobby(id);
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
		if (LaunchOptions.UiGallery)
		{
			GetTree().Root.AddChild(new UiGallery());
			return;
		}
		if (LaunchOptions.MenuShots is { } shots)
		{
			_ = MenuShots.Run(this, shots);
			return;
		}
		if (LaunchOptions.PaintSky is { } sky)
		{
			System.IO.Directory.CreateDirectory(sky);
			using var clouds = World.SkyPainter.Paint();
			using var deck = World.SkyPainter.PaintDeck();
			GD.Print($"SKY: {clouds.SavePng(System.IO.Path.Combine(sky, "clouds.png"))} {deck.SavePng(System.IO.Path.Combine(sky, "deck.png"))}");
			GetTree().Quit();
			return;
		}
		if (LaunchOptions.SplashShots is { } splash)
		{
			_ = SplashShots.Run(this, splash);
			return;
		}
		if (SteamManager.IsRunning && ulong.TryParse(LaunchOptions.SteamLobby, out var lobbyId) && lobbyId != 0)
		{
			JoinInvite(lobbyId, 0);
			return;
		}
		if (LaunchOptions.LoadSave is { } savePath)
		{
			MatchLauncher.StartLocal(GetTree(), SaveManager.Load(savePath, MatchLauncher.Content));
			return;
		}
		if (LaunchOptions.Scenario is { } scenario)
		{
			var error = MatchLauncher.StartScenario(GetTree(), scenario,
				new ScenarioOptions { Seed = LaunchOptions.ScenarioSeed, LateGameBuildings = LaunchOptions.BenchBuildings ?? ScenarioCatalog.LateGameStandardBuildings });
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
			PushScreen(DirectConnect.QuickPlayLobby(p));
			return;
		}
		if (LaunchOptions.DirectJoin is { } address)
		{
			var hub = new MultiplayerScreen(MultiplayerTab.Direct);
			PushScreen(hub);
			hub.ConnectTo(address);
			return;
		}
		if (LaunchOptions.ArtLab is { } lab)
		{
			try { MatchLauncher.StartArtLab(GetTree(), lab); }
			catch (Exception e)
			{
				GD.PushError(e.ToString());
				GetTree().Quit(1); // do not wait for a picture that never comes
			}
			return;
		}
		if ((LaunchOptions.CameraShots != null || LaunchOptions.PhotoShots != null || LaunchOptions.PhotoPath != null || LaunchOptions.OverlayShots != null || LaunchOptions.ShipShots != null || LaunchOptions.GuideShots != null) && !LaunchOptions.SmokeTest)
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
				new MultiplayerScreen(), new MultiplayerScreen(MultiplayerTab.Direct), new ScenariosScreen(),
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
				if (page is ScenariosScreen scenarios && !scenarios.OptionsSurviveSwitching())
				{
					GD.PushError("Scenario options are freed when another scenario is selected");
					GetTree().Quit(1);
					return;
				}
				if (page is MultiplayerScreen hub) hub.OpenCreateLobby().Close();
				Pop();
			}
			MatchLauncher.StartQuickPlay(GetTree());
		}
	}
}

/// <summary>Menu backdrop (frame 01 "Backdrop", a stand-in for a live view of the world): dark sea with a lighter
/// centre, a few islands (<see cref="SeaIslands"/>), and the legibility scrim that darkens the
/// left part behind the menu column. Drawn in code, scales with the screen, the column stays readable on 21:9.</summary>
public sealed partial class MenuBackdrop : Control
{
	private readonly TextureRect _sea;
	private readonly TextureRect _scrim;
	private readonly IslandLayer _islands;

	public MenuBackdrop()
	{
		_sea = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore };
		_sea.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_sea.Texture = SeaIslands.Sea();
		AddChild(_sea);
		_islands = new IslandLayer { MouseFilter = MouseFilterEnum.Ignore };
		_islands.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_islands);
		_scrim = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore };
		var fade = new Gradient();
		fade.SetColor(0, new Color(UiTokens.Bg, 0.96f));
		fade.SetColor(1, new Color(UiTokens.Bg, 0f));
		fade.AddPoint(0.55f, new Color(UiTokens.Bg, 0.82f));
		_scrim.Texture = new GradientTexture2D { Gradient = fade, Width = 256, Height = 4 };
		AddChild(_scrim);
	}

	public override void _Notification(int what)
	{
		if (what != NotificationResized) return;
		// The scrim covers the column and fades out about 900 px right of its left edge (frame 01: 1056 at 1920,
		// 1500 at 2560).
		var left = MenuScreen.ColumnMargin(Size.X);
		_scrim.Position = Vector2.Zero;
		_scrim.Size = new Vector2(Math.Min(Size.X, left + 920), Size.Y);
		_islands.QueueRedraw();
	}

	private sealed partial class IslandLayer : Control
	{
		public override void _Draw() => SeaIslands.Paint(GetCanvasItem(), Vector2.Zero, Size / new Vector2(1920, 1080));
	}
}

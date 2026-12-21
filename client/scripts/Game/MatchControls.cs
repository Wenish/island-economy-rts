using Godot;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Menu;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Local presentation only. Opening the menu leaves the synchronized clock running.</summary>
public sealed partial class MatchControls : Control
{
    private GameRoot _game = null!;
    private SimDriver Driver => _game.Driver;
    private readonly CenterContainer _modal = new() { Visible = false };
    private readonly ReconnectOverlay _reconnect = new();
    private MatchSession? _session;
    private Label _banner = null!;
    private DebugPanel? _debug;
    private double _elapsed;
    private bool _ended;
    private bool _scoreRecorded;
    private string _name = "";

    public void Initialize(GameRoot game, MatchSession? session)
    {
        _game = game;
        Theme = UiTheme.Get();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _banner = UiTheme.Label("", 17, Palette.UiText);
        _banner.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(_banner);
        _banner.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        _banner.Position = new Vector2(0, 50);
        _banner.MouseFilter = MouseFilterEnum.Ignore;
        if (MatchLauncher.DevBuild || Driver.Sim.State.Match.DevMode)
        {
            _debug = new DebugPanel { Visible = false };
            AddChild(_debug);
            _debug.Initialize(game, session);
        }
        AddChild(_modal);
        _modal.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _session = session;
        AddChild(_reconnect);
        _reconnect.Reconnected += () =>
        {
            _game.CameraRig.SetProcess(!_modal.Visible);
            _game.Hud.Toast("Reconnected. Welcome back!", Palette.UiGood);
        };
        game.Hud.MenuRequested += OpenMenu;
        Driver.PeerJoined += name => game.Hud.Toast($"{name} joined", Palette.UiGood);
        Driver.PeerLeft += (name, reason) => game.Hud.Toast($"{name} left ({reason})", Palette.UiText);
        AppSettings.Changed += ApplyCamera;
        ApplyCamera();
    }

    private void ApplyCamera()
    {
        _game.CameraRig.PanSpeed = AppSettings.CameraPanSpeed;
        _game.CameraRig.EdgeScrollEnabled = AppSettings.EdgeScroll;
    }

    public override void _ExitTree() => AppSettings.Changed -= ApplyCamera;

    public override void _UnhandledInput(InputEvent e)
    {
        if (_reconnect.Active)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Escape)
            {
                var hud = _game.Hud;
                if (_modal.Visible) CloseMenu();
                else if (hud.LargeMap.Visible) hud.LargeMap.Toggle();
                else if (_game.Tool.Mode != ToolMode.None) return;
                else if (_debug?.Visible == true) _debug.Hide();
                else if (new UiWindow[] { hud.Routes, hud.Trader, hud.Cargo, hud.Finance }.FirstOrDefault(w => w.Visible) is { } window)
                    window.Close();
                else OpenMenu();
            }
            else if (!_modal.Visible && key.Keycode == Key.F7) _game.Hud.Performance.Toggle();
            else if (!_modal.Visible && key.Keycode == Key.F8 && _debug != null) _debug.Visible = !_debug.Visible;
            else if (!_modal.Visible && key.Keycode == Key.F5 && Driver.IsAuthoritative) Save(false);
            else if (!_modal.Visible) return;
        }
        else if (!_modal.Visible) return;
        GetViewport().SetInputAsHandled();
    }

    private void CloseMenu()
    {
        _modal.Hide();
        _game.CameraRig.SetProcess(true);
    }

    private void Display(Control page)
    {
        foreach (var child in _modal.GetChildren())
        {
            _modal.RemoveChild(child);
            child.QueueFree();
        }
        var frame = new PanelContainer();
        frame.AddChild(page);
        _modal.AddChild(frame);
        _modal.Show();
        _game.CameraRig.SetProcess(false);
    }

    /// <summary>Victory progress unit: residents of the condition's tier and all higher tiers (citizens count
    /// towards a settlers target), e.g. "Settlers+".</summary>
    private string ProgressLabel
    {
        get
        {
            var sim = Driver.Sim;
            var tierId = sim.Content.FindVictoryCondition(sim.State.Victory.ConditionId)?.TierId ?? "settlers";
            var tier = sim.Content.FindTier(tierId);
            var higher = tier is not null && tier.UpgradeToTierId is not null;
            return (tier?.Name ?? tierId) + (higher ? "+" : "");
        }
    }

    private void OpenMenu()
    {
        var v = Driver.Sim.State.Victory;
        var list = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0) };
        list.AddThemeConstantOverride("separation", 8);
        var title = v.IsEnded ? (v.WinnerPlayerId == Driver.LocalPlayerId ? "Victory" : "Defeat") : "Match menu";
        list.AddChild(UiTheme.Label(title, 24));
        list.AddChild(UiTheme.Label(MatchLauncher.Current?.TransportLabel ?? "Local"));
        if (v.IsEnded)
        {
            list.AddChild(UiTheme.Label(v.EndReason ?? "Match ended"));
            list.AddChild(UiTheme.Label($"Duration  {TimeSpan.FromSeconds(v.DurationSeconds):g}"));
            foreach (var (id, score) in v.Progress)
                list.AddChild(UiTheme.Label($"{Driver.Sim.State.Players[id].Name}    {score} / {v.Target} {ProgressLabel}"));
        }
        void Add(string text, Action action)
        {
            var button = new Button { Text = text };
            list.AddChild(button);
            button.Pressed += action;
        }
        Add(v.IsEnded ? "View map" : "Resume", CloseMenu);
        if (Driver.IsAuthoritative)
        {
            var edit = new LineEdit { Text = _name, PlaceholderText = "Optional save name", MaxLength = 48 };
            edit.TextChanged += text => _name = text.Trim();
            list.AddChild(edit);
            Add("Save game   F5", () => { CloseMenu(); Save(false); });
        }
        else list.AddChild(UiTheme.Label("Only the host can save or change speed."));
        Add("Settings", () => Display(new SettingsScreen { Back = OpenMenu, CustomMinimumSize = new Vector2(0, Math.Min(550, Size.Y - 50)) }));
        if (_debug != null) Add("Development tools   F8", () => { CloseMenu(); _debug.Show(); });
        Add(Driver.IsAuthoritative ? "Leave match without saving" : "Leave match", () =>
        {
            RecordScore();
            var rejoin = Driver.IsAuthoritative || v.IsEnded ? null : _session?.Rejoin;
            MatchLauncher.ReturnToMenu(GetTree());
            MatchLauncher.LastRejoin = rejoin;
        });
        Display(list);
    }

    /// <summary>DD-063: puts the local player's final score on the local leaderboard (once per match; never in
    /// automated test runs).</summary>
    private int RecordScore()
    {
        if (_scoreRecorded || LaunchOptions.SmokeTest || LaunchOptions.ScenarioTest) return 0;
        _scoreRecorded = true;
        return Leaderboard.FromMatch(Driver.Sim, Driver.LocalPlayerId) is { } entry ? Leaderboard.Record(entry) : 0;
    }

    private void Save(bool automatic)
    {
        try
        {
            if (automatic) SaveManager.Autosave(Driver.Sim);
            else SaveManager.Save(Driver.Sim, _name.Length > 0 ? _name : $"Match {DateTime.Now:yyyy-MM-dd HH-mm-ss}");
            _game.Hud.Toast(automatic ? "Autosaved" : "Game saved", Palette.UiGood);
        }
        catch (Exception ex) { _game.Hud.Toast($"Save failed: {ex.Message}", Palette.UiText); }
    }

    public override void _Process(double delta)
    {
        if (Driver.ConnectionLost is { } reason)
        {
            if (_reconnect.Active) return;
            if (_session is null || LaunchOptions.SmokeTest)
            {
                MatchLauncher.ReturnToMenu(GetTree(), $"Connection lost: {reason}");
                return;
            }
            CloseMenu();
            _game.CameraRig.SetProcess(false);
            _reconnect.Begin(Driver, _session);
            return;
        }
        var v = Driver.Sim.State.Victory;
        _banner.Text = Driver.FatalError != null ? "Simulation stopped. Check logs." :
            Driver.WaitingForPlayers ? "Waiting for remote players…" :
            v.Target > 0 ? $"{ProgressLabel}   {v.Progress.GetValueOrDefault(Driver.LocalPlayerId)} / {v.Target}" : "";
        if (v.IsEnded && !_ended)
        {
            _ended = true;
            var rank = RecordScore();
            if (rank > 0) _game.Hud.Toast($"Leaderboard: rank {rank}", Palette.UiGood);
            OpenMenu();
        }
        if (Driver.IsAuthoritative && !_ended && !Driver.WaitingForPlayers && !Driver.Sim.IsPaused &&
            AppSettings.AutosaveMinutes > 0 && (_elapsed += delta) >= AppSettings.AutosaveMinutes * 60)
        {
            _elapsed = 0;
            Save(true);
        }
    }
}

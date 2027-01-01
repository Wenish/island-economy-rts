using System.Globalization;
using Godot;
using IslandEconomyRTS.Client.Audio;
using IslandEconomyRTS.Client.Build;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Menu;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Match level overlays (frames O02 to O05): the match menu on Esc (O02), the victory and defeat screen (O03),
/// the player lost banner and the waiting banner (O05), settings and load game full screen, and the reconnect overlay
/// (O04, <see cref="ReconnectOverlay"/>). Presentation only: in singleplayer the menu stops advancing the local
/// clock while it is open, in multiplayer the game keeps running and only the host can pause everyone or save.</summary>
public sealed partial class MatchControls : Control
{
    private GameRoot _game = null!;
    private SimDriver Driver => _game.Driver;
    private readonly ReconnectOverlay _reconnect = new();
    private MatchSession? _session;
    private Control _menuLayer = null!;
    private Control _resultLayer = null!;
    private Control _screenHost = null!;
    private MenuScreen? _screen;
    private PanelContainer _banner = null!;
    private TextureRect _bannerIcon = null!;
    private Label _bannerTitle = null!;
    private Label _bannerText = null!;
    private KitButton _waitButton = null!;
    private KitButton _continueButton = null!;
    private int _decisionPlayer;
    private DebugPanel? _debug;
    private AudioDebugPanel? _audioDebug;
    internal DebugPanel? Debug => _debug;
    private double _elapsed;
    private bool _ended;
    private bool _defeatShown;
    private bool _scoreRecorded;
    private bool _localPause;
    private int _resumeSpeed = 1;
    private long _lastSaveTick = -1;
    private ulong _lastSaveMsec;
    private ModalDialog? _confirm, _guidePrompt;

    /// <summary>True while the match menu, the result screen or a full screen page is open.</summary>
    public bool MenuOpen => _menuLayer.Visible || _resultLayer.Visible || _screen is not null;

    /// <summary>Something here needs the player: menu, result, banner or a lost connection. The UI must not stay hidden (DD-131).</summary>
    public bool NeedsPlayer => MenuOpen || _banner.Visible || _reconnect.Active;

    public void Initialize(GameRoot game, MatchSession? session)
    {
        _game = game;
        Theme = UiTheme.Get();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildBanner();
        if (MatchLauncher.DevBuild || Driver.Sim.State.Match.DevMode)
        {
            _debug = new DebugPanel { Visible = false };
            AddChild(_debug);
            _debug.Initialize(game, session);
            _audioDebug = new AudioDebugPanel { Visible = false };
            AddChild(_audioDebug);
            _audioDebug.Initialize(game);
            _debug.Audio = _audioDebug;
        }
        _menuLayer = Layer();
        _resultLayer = Layer();
        _screenHost = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        AddChild(_screenHost);
        _screenHost.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _session = session;
        AddChild(_reconnect);
        _reconnect.Reconnected += () =>
        {
            _game.CameraRig.SetProcess(!MenuOpen);
            _game.Hud.Toast("Reconnected. Welcome back", Palette.UiGood);
        };
        game.Hud.MenuRequested += OpenMenu;
        AppSettings.Changed += ApplyCamera;
        ApplyCamera();
        // A loaded match counts as saved at its start tick.
        if (Driver.Sim.CurrentTick > 0 && Driver.IsAuthoritative)
        {
            _lastSaveTick = Driver.Sim.CurrentTick;
            _lastSaveMsec = Time.GetTicksMsec();
        }
        OfferGuide();
    }

    /// <summary>DD-118: a guide that ran in this match goes on, a new match asks. Alone the match waits for the answer, with
    /// others it runs on. Tests, pictures and scenarios are never asked.</summary>
    private void OfferGuide()
    {
        var guide = _game.Hud.Guide;
        if (Driver.IsSpectator) return;
        if (LaunchOptions.Guide) guide.Start(Enum.TryParse<UI.Guide.GuideStep>(LaunchOptions.GuideStep, out var step) ? step : UI.Guide.GuideStep.Settle);
        else if (!LaunchOptions.Automated && !LaunchOptions.NoGui && _session?.ScenarioId is null && LaunchOptions.Scenario is null
            && !guide.Resume() && AppSettings.OfferGuide && guide.IsNewMatch) AskForGuide();
    }

    /// <summary>Opens the question of the beginner guide.</summary>
    internal ModalDialog AskForGuide()
    {
        if (!Driver.IsNetworked) SetLocalPause(true);
        _game.CameraRig.SetProcess(false);
        _guidePrompt = GuidePrompt.Open(() => _game.Hud.Guide.Start());
        _guidePrompt.Closed += () =>
        {
            _guidePrompt = null;
            if (!IsInsideTree() || MenuOpen) return;
            SetLocalPause(false);
            _game.CameraRig.SetProcess(true);
        };
        return _guidePrompt;
    }

    private Control Layer()
    {
        var layer = new Control { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        AddChild(layer);
        layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        return layer;
    }

    private void ApplyCamera()
    {
        _game.CameraRig.PanSpeed = AppSettings.CameraPanSpeed;
        _game.CameraRig.EdgeScrollEnabled = AppSettings.EdgeScroll;
    }

    public override void _ExitTree()
    {
        AppSettings.Changed -= ApplyCamera;
        _audioDebug?.Close();
        AudioDebug.End();
        SetLocalPause(false);
        _guidePrompt?.Close(); // lives on the modal layer of the window, not in this match
        // Leaving the match while an autosave is written: the menu lists saves right after.
        if (_autosave is { } writing) Task.WaitAny([writing], 5000);
    }

    // ---------------------------------------------------------------- input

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
                // Design rule 6: tooltip, menu, tool, window, then the match menu (Hud.Escape knows what is open).
                if (_screen is not null) _screen.RequestBack();
                else if (_resultLayer.Visible) { }
                else if (_menuLayer.Visible) CloseMenu();
                else if (hud.Escape.CloseTop(EscLayer.Popup)) { }
                else if (_game.Tool.Mode != ToolMode.None) return;
                else if (_audioDebug?.Visible == true) _audioDebug.Close();
                else if (_debug?.Visible == true) _debug.Hide();
                else if (hud.Escape.CloseTop(EscLayer.Window)) { }
                else OpenMenu();
            }
            else if (_menuLayer.Visible && _screen is null && key.Keycode is Key.Enter or Key.KpEnter) CloseMenu();
            else if (key.Keycode == Key.F5 && Driver.IsAuthoritative && _screen is null && !_resultLayer.Visible) Save(false);
            else if (!MenuOpen && key.Keycode == Key.F7) _game.Hud.Performance.Toggle();
            else if (!MenuOpen && key.Keycode == Key.F8 && _debug != null) _debug.Visible = !_debug.Visible;
            else if (!MenuOpen && key.Keycode == Key.F9 && _audioDebug != null) _audioDebug.Toggle();
            else if (!MenuOpen) return;
        }
        else if (!MenuOpen) return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Photo mode (DD-170): the match can stand still, in singleplayer only.</summary>
    public bool CanHold => !Driver.IsNetworked;
    public bool Held { get => _localPause; set { if (CanHold) SetLocalPause(value); } }

    // ---------------------------------------------------------------- match menu (O02)

    private void SetLocalPause(bool paused)
    {
        if (_localPause == paused || _game?.Driver is null) return;
        _localPause = paused;
        // Singleplayer only: the local driver stops advancing ticks. No command, so a save keeps the chosen speed.
        Driver.SetProcess(!paused);
    }

    private void ShowModal(Control layer)
    {
        _game.CameraRig.SetProcess(false);
        layer.Show();
    }

    private void CloseMenu()
    {
        _menuLayer.Hide();
        Clear(_menuLayer);
        SetLocalPause(false);
        _game.CameraRig.SetProcess(!MenuOpen);
    }

    private static void Clear(Node node)
    {
        foreach (var c in node.GetChildren())
        {
            node.RemoveChild(c);
            c.QueueFree();
        }
    }

    /// <summary>Esc, the menu button and the end of the match open this. After the match ended it shows the result.</summary>
    private void OpenMenu()
    {
        if (_resultLayer.Visible || _screen is not null) return;
        if (Driver.Sim.State.Victory.IsEnded)
        {
            ShowResult();
            return;
        }
        BuildMenu();
    }

    private void BuildMenu()
    {
        Clear(_menuLayer);
        var networked = Driver.IsNetworked;
        if (!networked) SetLocalPause(true);
        _menuLayer.AddChild(Ui.Scrim(0.70f));
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _menuLayer.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.DialogPanel, CustomMinimumSize = new Vector2(480, 0) };
        center.AddChild(panel);
        var col = Ui.VBox(0);
        panel.AddChild(Ui.Pad(col, UiTokens.DialogPadding, 28, UiTokens.DialogPadding, 28));

        var host = Driver.IsAuthoritative;
        var spectator = Driver.IsSpectator;
        var title = !networked ? "Game paused" : Driver.Sim.IsPaused ? "Game paused for everyone" : "Match menu";
        col.AddChild(Ui.Text(title, TextStyle.ModalTitle));
        col.AddChild(Ui.Gap(0, 6));
        var place = _game.Hud.CurrentSettlement()?.Name;
        var played = $"{Clock(Driver.Sim.CurrentTick)} played";
        var sub = networked && !Driver.Sim.IsPaused ? $"{played}. The game keeps running while this menu is open." : place is null ? played : $"{place}, {played}";
        col.AddChild(Ui.Paragraph(sub, TextStyle.Secondary, UiTokens.Text3));
        col.AddChild(Ui.Gap(0, 24));

        var buttons = Ui.VBox(12);
        col.AddChild(buttons);
        var resume = Ui.Btn("Resume", ButtonKind.Primary, CloseMenu, "Esc", "play", size: ButtonSize.Dialog);
        buttons.AddChild(resume);
        buttons.AddChild(Ui.Gap(0, 8));
        if (networked && host)
        {
            var paused = Driver.Sim.IsPaused;
            buttons.AddChild(Ui.Btn(paused ? "Resume for everyone" : "Pause for everyone", ButtonKind.Secondary, () =>
            {
                if (Driver.Sim.IsPaused) Driver.SetSpeed(Math.Max(1, _resumeSpeed));
                else
                {
                    _resumeSpeed = Math.Max(1, Driver.Sim.State.Speed);
                    Driver.SetSpeed(0);
                }
                CloseMenu();
            }, "Space", paused ? "play" : "pause", new TooltipSpec(paused ? "Resume for everyone" : "Pause for everyone",
                paused ? "The game runs again for all players." : "Stops the game for all players until you resume it.", null)));
        }
        if (host)
            buttons.AddChild(Ui.Btn("Save game", ButtonKind.Secondary, () => { Save(false); BuildMenu(); }, "F5"));
        if (!networked)
            buttons.AddChild(Ui.Btn("Load game", ButtonKind.Secondary, () => ShowScreen(new LoadGameScreen())));
        if (_game.PhotoMode is { } photo)
            buttons.AddChild(Ui.Btn("Photo mode", ButtonKind.Secondary, () => { CloseMenu(); photo.Enter(); }, "F6"));
        buttons.AddChild(Ui.Btn("Settings", ButtonKind.Secondary, () => ShowScreen(new SettingsScreen())));
        buttons.AddChild(Ui.Btn("Controls and hotkeys", ButtonKind.Secondary, () => ShowScreen(SettingsScreen.OnControls())));
        if (!spectator)
        {
            var guide = _game.Hud.Guide;
            buttons.AddChild(guide.Active
                ? Ui.Btn("Stop guide", ButtonKind.Secondary, () => { guide.Stop(); CloseMenu(); })
                : Ui.Btn("Start guide", ButtonKind.Secondary, () => { guide.Start(); CloseMenu(); }));
        }
        if (_debug != null)
            buttons.AddChild(Ui.Btn("Development tools", ButtonKind.Ghost, () => { CloseMenu(); _debug.Show(); }, "F8"));

        col.AddChild(Ui.Gap(0, 16));
        if (host) col.AddChild(Ui.Text(SaveLine(), TextStyle.Small, UiTokens.Text3));
        else col.AddChild(Ui.Paragraph(spectator ? "You are watching this match." : "Only the host can pause everyone or save.", TextStyle.Small, UiTokens.Text3));
        col.AddChild(Ui.Gap(0, 20));
        col.AddChild(Ui.Divider());
        col.AddChild(Ui.Gap(0, 20));
        col.AddChild(Ui.Btn(spectator ? "Stop watching" : "Leave match", ButtonKind.Danger, ConfirmLeave));
        col.AddChild(Ui.Gap(0, 10));
        col.AddChild(Ui.Paragraph(LeaveNote(), TextStyle.Small, UiTokens.Text3));
        ShowModal(_menuLayer);
    }

    private string SaveLine()
    {
        if (_lastSaveTick < 0) return "Not saved yet in this session.";
        var minutes = (int)((Time.GetTicksMsec() - _lastSaveMsec) / 60000);
        var ago = minutes < 1 ? "just now" : minutes == 1 ? "1 min ago" : $"{minutes} min ago";
        return $"Last saved at {Clock(_lastSaveTick)}, {ago}";
    }

    private string LeaveNote()
    {
        if (Driver.IsSpectator) return "You can watch again from the lobby browser.";
        if (!Driver.IsAuthoritative) return "Your place stays reserved. Rejoin from the main menu.";
        if (Driver.IsNetworked) return "Leaving ends the match for everyone. Save first to continue it later.";
        return _lastSaveTick < 0 ? "Progress since the start is lost. You can save first."
            : $"Unsaved progress since {Clock(_lastSaveTick)} is lost. You can save first.";
    }

    private void ConfirmLeave()
    {
        if (_confirm is not null && IsInstanceValid(_confirm)) return;
        var host = Driver.IsAuthoritative;
        var spectator = Driver.IsSpectator;
        var dialog = new ModalDialog(spectator ? "Stop watching?" : "Leave the match?", 560);
        dialog.Body.AddChild(Ui.Paragraph(LeaveNote(), TextStyle.Body, UiTokens.Text2));
        if (host)
        {
            dialog.SetPrimary("Save and leave", () => { Save(false); Leave(); });
            dialog.AddSecondary("Leave without saving", () => { dialog.Close(); Leave(); });
        }
        else dialog.SetPrimary(spectator ? "Stop watching" : "Leave match", Leave);
        dialog.SetCancel("Stay");
        dialog.Closed += () => _confirm = null;
        _confirm = dialog.Open();
    }

    private void Leave()
    {
        if (_confirm is not null && IsInstanceValid(_confirm)) _confirm.Close();
        RecordScore();
        SetLocalPause(false);
        var v = Driver.Sim.State.Victory;
        var rejoin = Driver.IsAuthoritative || Driver.IsSpectator || v.IsEnded ? null : _session?.Rejoin;
        MatchLauncher.ReturnToMenu(GetTree());
        MatchLauncher.LastRejoin = rejoin;
    }

    /// <summary>The graphics page of the settings; closing it leads to the match menu.</summary>
    public void OpenGraphicsSettings()
    {
        BuildMenu();
        ShowScreen(SettingsScreen.OnGraphics());
    }

    /// <summary>Settings and Load game full screen on top of the match (the menu shell of WP-2).</summary>
    private void ShowScreen(MenuScreen screen)
    {
        _menuLayer.Hide();
        Clear(_screenHost);
        screen.BreadcrumbOverride = "Match menu";
        screen.Back = CloseScreen;
        _screen = screen;
        _screenHost.AddChild(screen);
        _screenHost.Show();
        screen.OnShown();
    }

    private void CloseScreen()
    {
        _screen?.OnClosed();
        _screen = null;
        Clear(_screenHost);
        _screenHost.Hide();
        BuildMenu();
    }

    // ---------------------------------------------------------------- result (O03)

    /// <summary>Victory or defeat: HUD hidden, standings sorted by goal value then score, own row marked "you".</summary>
    private void ShowResult(bool defeatOnly = false, int? previewWinner = null)
    {
        Clear(_resultLayer);
        CloseMenuSilently();
        var sim = Driver.Sim;
        var v = sim.State.Victory;
        var me = Driver.LocalPlayerId;
        var winnerId = previewWinner ?? v.WinnerPlayerId;
        sim.State.Players.TryGetValue(winnerId, out var winner);
        bool Wins(PlayerState p) => previewWinner is not null
            ? winner is not null && VictoryText.SameSide(winner, p) : v.IsWinner(p);
        var won = !defeatOnly && sim.State.Players.TryGetValue(me, out var self) && Wins(self);
        var spectator = Driver.IsSpectator;
        var host = Driver.IsAuthoritative;
        _game.Hud.Visible = false;

        _resultLayer.AddChild(Ui.Scrim(UiTokens.ScrimAlpha));
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _resultLayer.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.DialogPanel, CustomMinimumSize = new Vector2(720, 0) };
        center.AddChild(panel);
        var col = Ui.VBox(0);
        panel.AddChild(Ui.Pad(col, 48, 36, 48, 32));

        var icon = Ui.Icon("score", 48, won ? UiTokens.Brass : UiTokens.Text3);
        icon.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        col.AddChild(icon);
        col.AddChild(Ui.Gap(0, 10));
        var title = Ui.Text(spectator ? "Match over" : won ? "Victory" : "Defeat", TextStyle.Victory);
        title.AddThemeFontOverride("font", UiFonts.SpectralSemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(title);
        col.AddChild(Ui.Gap(0, 4));
        var reason = Ui.Paragraph(ResultLine(won, defeatOnly, winnerId), TextStyle.BodyMenu, UiTokens.Text2);
        reason.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(reason);
        col.AddChild(Ui.Gap(0, 28));

        var condition = sim.Content.FindVictoryCondition(v.ConditionId);
        var type = condition?.Type ?? VictoryType.None;
        var goalLabel = VictoryText.StatLabel(sim.Content, condition);
        var scores = ScoreRules.ComputeAll(sim);
        long Score(int id) => scores.TryGetValue(id, out var s) ? s.Total : 0;
        var focus = spectator ? winnerId : me;
        var stats = Ui.HBox(16);
        stats.AddChild(Stat(VictoryText.Number(v.Progress.GetValueOrDefault(focus)), goalLabel));
        // The goal value takes the first card; the others skip whatever it already shows.
        var others = new List<(long Value, string Label)>();
        if (type != VictoryType.Population) others.Add((Residents(focus), "Residents"));
        if (type != VictoryType.Wealth)
            others.Add((sim.State.Players.TryGetValue(focus, out var fp) ? fp.Treasury : 0, "Coins"));
        others.Add((sim.State.Ships.Values.Count(s => s.OwnerId == focus), "Ships"));
        others.Add((sim.State.Settlements.Values.Count(s => s.OwnerId == focus), "Settlements"));
        foreach (var (value, label) in others.Take(3)) stats.AddChild(Stat(VictoryText.Number(value), label));
        col.AddChild(stats);
        col.AddChild(Ui.Gap(0, 28));

        var scoreGoal = type == VictoryType.Score;
        var head = Ui.HBox(0);
        var overline = Ui.Overline("Final standings", true);
        overline.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(overline);
        head.AddChild(HeaderCell(goalLabel, 100));
        head.AddChild(HeaderCell(scoreGoal ? "Residents" : "Score", 152));
        col.AddChild(head);
        col.AddChild(Ui.Gap(0, 8));
        var ranked = sim.State.Players.Values
            .OrderByDescending(p => !defeatOnly && Wins(p))
            .ThenByDescending(p => !defeatOnly && p.Id == winnerId)
            .ThenByDescending(p => v.Progress.GetValueOrDefault(p.Id))
            .ThenByDescending(p => Score(p.Id))
            .ThenBy(p => p.Id).ToList();
        var rows = new ScrollRegion(4) { CustomMinimumSize = new Vector2(0, Math.Min(ranked.Count, 5) * 44) };
        for (var i = 0; i < ranked.Count; i++)
        {
            var p = ranked[i];
            rows.Content.AddChild(StandingRow(i + 1, p.Name, Palette.FromHex(p.Color), v.Progress.GetValueOrDefault(p.Id),
                scoreGoal ? Residents(p.Id) : Score(p.Id), p.Id == me, p.IsDefeated && !Wins(p)));
        }
        col.AddChild(rows);
        col.AddChild(Ui.Gap(0, 28));

        var primary = Ui.Btn("Return to main menu", ButtonKind.Primary, Leave, size: ButtonSize.Dialog);
        col.AddChild(primary);
        col.AddChild(Ui.Gap(0, 12));
        var second = Ui.HBox(16);
        var canContinue = !defeatOnly && (v.IsEnded || previewWinner is not null) && host;
        if (defeatOnly)
            second.AddChild(Grow(Ui.Btn("Keep watching", ButtonKind.Secondary, HideResult)));
        else if (canContinue)
            second.AddChild(Grow(Ui.Btn("Keep playing", ButtonKind.Secondary, KeepPlaying)));
        second.AddChild(Grow(Ui.Btn("Show statistics", ButtonKind.Secondary, () =>
        {
            HideResult();
            _game.Hud.Statistics.Open();
        }, "G")));
        col.AddChild(second);
        col.AddChild(Ui.Gap(0, 16));
        var note = defeatOnly ? "The others play on. You can watch until the match ends."
            : canContinue ? "Keep playing continues this match without a goal." + (_scoreRecorded ? " The result is already saved." : "")
            : spectator ? "The match is over."
            : "The host decides if the match goes on.";
        var noteLabel = Ui.Paragraph(note, TextStyle.Small, UiTokens.Text3);
        noteLabel.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(noteLabel);
        ShowModal(_resultLayer);
    }

    private static KitButton Grow(KitButton b)
    {
        b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return b;
    }

    private string ResultLine(bool won, bool defeatOnly, int winnerId)
    {
        var sim = Driver.Sim;
        var v = sim.State.Victory;
        var after = Clock(v.EndedTick > 0 ? v.EndedTick : sim.CurrentTick);
        var condition = sim.Content.FindVictoryCondition(v.ConditionId);
        if (defeatOnly)
            return condition?.Type == VictoryType.Military
                ? $"You lost your last settlement after {after}." : $"You lost every settlement, ship and unit after {after}.";
        var winner = sim.State.Players.TryGetValue(winnerId, out var w) ? w.Name : "Nobody";
        var byGoal = condition is { HasTarget: true } && v.Target > 0 && (v.Progress.GetValueOrDefault(winnerId) >= v.Target || !v.IsEnded);
        var team = w is not null && sim.State.Players.Values.Any(p => p.Id != w.Id && VictoryText.SameSide(w, p));
        var who = won && winnerId == Driver.LocalPlayerId ? "You" : winner;
        if (team && !byGoal) who = won ? "Your team" : $"Team {w!.Team}";
        var line = $"{VictoryText.Achievement(sim.Content, condition, who, v.Target, byGoal)}, after {after}.";
        if (team && byGoal) line += won ? " Your team wins." : $" Team {w!.Team} wins.";
        return line;
    }

    private int Residents(int playerId)
    {
        var n = 0;
        foreach (var b in Driver.Sim.State.Buildings.Values)
            if (b.OwnerId == playerId && b.Residence is { } r) n += r.Residents;
        return n;
    }

    private static Control Stat(string value, string label)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 72) };
        card.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface2, null, 0, UiTokens.RadiusCard, 8, 10));
        var col = Ui.VBox(2);
        col.Alignment = BoxContainer.AlignmentMode.Center;
        var v = Ui.Text(value, TextStyle.NumberLarge);
        v.AddThemeFontOverride("font", UiFonts.BoldTabular);
        v.AddThemeFontSizeOverride("font_size", 22);
        v.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(v);
        var l = Ui.Text(label, TextStyle.Small, UiTokens.Text3, ellipsis: true);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(l);
        card.AddChild(col);
        return card;
    }

    private static Control HeaderCell(string text, int width)
    {
        var l = Ui.Overline(text, true);
        l.HorizontalAlignment = HorizontalAlignment.Right;
        l.CustomMinimumSize = new Vector2(width, 0);
        return l;
    }

    private static Control StandingRow(int rank, string name, Color color, int progress, long score, bool you, bool defeated)
    {
        var row = new PanelContainer { CustomMinimumSize = new Vector2(0, 40) };
        row.AddThemeStyleboxOverride("panel", you ? UiStyles.Box(UiTokens.Raised, null, 0, UiTokens.RadiusInput, 12, 0) : UiStyles.Empty(12, 0));
        var box = Ui.HBox(12);
        row.AddChild(box);
        var r = Ui.Text(rank.ToString(CultureInfo.InvariantCulture), TextStyle.Body, UiTokens.Text3);
        r.CustomMinimumSize = new Vector2(16, 0);
        box.AddChild(r);
        var swatch = new ColorRect { Color = color, CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        box.AddChild(swatch);
        var n = Ui.Text(you ? $"{name}  (you)" : defeated ? $"{name}, defeated" : name, TextStyle.Body, defeated ? UiTokens.Text2 : UiTokens.Text, ellipsis: true);
        if (you) n.AddThemeFontOverride("font", UiFonts.Bold);
        n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.AddChild(n);
        var p = Ui.Text(progress.ToString("N0", CultureInfo.InvariantCulture), TextStyle.Body);
        p.AddThemeFontOverride("font", UiFonts.RegularTabular);
        p.HorizontalAlignment = HorizontalAlignment.Right;
        p.CustomMinimumSize = new Vector2(100, 0);
        box.AddChild(p);
        var s = Ui.Text(score.ToString("N0", CultureInfo.InvariantCulture), TextStyle.Body);
        s.AddThemeFontOverride("font", you ? UiFonts.BoldTabular : UiFonts.RegularTabular);
        s.HorizontalAlignment = HorizontalAlignment.Right;
        s.CustomMinimumSize = new Vector2(140, 0);
        box.AddChild(s);
        return row;
    }

    private void HideResult()
    {
        _resultLayer.Hide();
        Clear(_resultLayer);
        _game.Hud.Visible = true;
        _game.CameraRig.SetProcess(!MenuOpen);
    }

    private void CloseMenuSilently()
    {
        if (!_menuLayer.Visible) return;
        _menuLayer.Hide();
        Clear(_menuLayer);
        SetLocalPause(false);
    }

    /// <summary>Gap decision 1: host only. The simulation keeps the result and runs on as a continuous game.</summary>
    private void KeepPlaying()
    {
        Driver.Submit(new ContinueMatchCommand());
        HideResult();
    }

    /// <summary>DD-063: puts the local player's final score on the local leaderboard (once per match; never in
    /// automated test runs).</summary>
    private int RecordScore()
    {
        if (_scoreRecorded || LaunchOptions.SmokeTest || LaunchOptions.ScenarioTest || Driver.IsSpectator) return 0;
        _scoreRecorded = true;
        return Leaderboard.FromMatch(Driver.Sim, Driver.LocalPlayerId) is { } entry ? Leaderboard.Record(entry) : 0;
    }

    /// <summary>Autosave that is being written.</summary>
    private Task? _autosave;

    private void ReportAutosave()
    {
        if (_autosave is not { IsCompleted: true } done) return;
        _autosave = null;
        if (done.Exception?.InnerException is { } ex) _game.Hud.Toast($"Save failed. {ex.Message}", Palette.UiBad);
        else _game.Hud.Toast("Autosaved", Palette.UiGood);
    }

    private void Save(bool automatic)
    {
        try
        {
            if (automatic) _autosave = SaveManager.Autosave(Driver.Sim);
            else SaveManager.Save(Driver.Sim, $"{_game.Hud.CurrentSettlement()?.Name ?? "Match"} {DateTime.Now:yyyy-MM-dd HH-mm}");
            _lastSaveTick = Driver.Sim.CurrentTick;
            _lastSaveMsec = Time.GetTicksMsec();
            if (!automatic) _game.Hud.Toast("Game saved", Palette.UiGood);
        }
        catch (Exception ex) { _game.Hud.Toast($"Save failed. {ex.Message}", Palette.UiBad); }
    }

    // ---------------------------------------------------------------- banners (O05)

    private void BuildBanner()
    {
        _banner = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(880, 76) };
        _banner.AddThemeStyleboxOverride("panel", UiStyles.Box(UiTokens.Surface, UiTokens.LineStrong, 1, UiTokens.RadiusPanel, 20, 12).WithShadow(12, 8));
        AddChild(_banner);
        _banner.SetAnchorsPreset(LayoutPreset.CenterTop);
        _banner.GrowHorizontal = GrowDirection.Both;
        _banner.OffsetLeft = -440;
        _banner.OffsetRight = 440;
        _banner.OffsetTop = UiTokens.TopBarHeight + 16;
        var row = Ui.HBox(16);
        _banner.AddChild(row);
        _bannerIcon = Ui.Icon("pause", 24, UiTokens.Brass);
        _bannerIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_bannerIcon);
        var text = Ui.VBox(2);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _bannerTitle = GoodsStock.Cut(Ui.Text("", TextStyle.BannerTitle));
        _bannerText = GoodsStock.Cut(Ui.Text("", TextStyle.Small, UiTokens.Text3));
        text.AddChild(_bannerTitle);
        text.AddChild(_bannerText);
        row.AddChild(text);
        _continueButton = Ui.Btn("", ButtonKind.Secondary, () => { if (Driver.Host is { } h) h.ContinueWithout(_decisionPlayer); });
        _continueButton.CustomMinimumSize = new Vector2(200, UiTokens.ButtonHeight);
        _continueButton.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_continueButton);
        _waitButton = Ui.Btn("", ButtonKind.Primary, () => { if (Driver.Host is { } h) h.ExtendWait(_decisionPlayer); });
        _waitButton.CustomMinimumSize = new Vector2(180, UiTokens.ButtonHeight);
        _waitButton.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_waitButton);
    }

    private void SetBanner(string icon, Color tint, string title, string text, bool buttons)
    {
        _bannerIcon.Texture = UiIcons.Icon(icon, 24, Colors.White);
        _bannerIcon.SelfModulate = tint;
        _bannerTitle.Text = title;
        _bannerText.Text = text;
        _bannerText.Visible = text.Length > 0;
        _continueButton.Visible = buttons;
        _waitButton.Visible = buttons;
        _banner.Visible = true;
    }

    private string HoldNames() =>
        string.Join(" and ", Driver.Presence.Where(p => p.State == Networking.PresenceState.Reconnecting).Select(p => p.Name));

    private void UpdateBanner()
    {
        if (MenuOpen)
        {
            _banner.Visible = false;
            return;
        }
        if (Driver.FatalError != null)
        {
            SetBanner("warning", UiTokens.DangerText, "The simulation stopped", "Something went wrong. The log file has the details.", false);
            return;
        }
        if (Driver.WaitingForPlayers)
        {
            var required = MatchLauncher.Current?.RequiredRemotePlayers ?? [];
            var joined = required.Count(id => Driver.Host?.Peers.Any(p => p.PlayerId == id) == true);
            SetBanner("clock", UiTokens.Focus, "Waiting for players",
                required.Count == 0 ? "The match starts when everyone is here." : $"{joined} of {required.Count} joined. The match starts when everyone is here.", false);
            return;
        }
        if (Driver.HoldingForReconnect)
        {
            var names = HoldNames();
            if (names.Length == 0) names = "a player";
            var left = Driver.HoldSecondsRemaining;
            var wait = Math.Max(10, Driver.Sim.State.Match.DisconnectWaitSeconds);
            if (left > 0)
            {
                SetBanner("pause", UiTokens.Brass, $"{names} lost the connection",
                    $"Game paused for everyone, waiting {left / 60}:{left % 60:00} for them to come back.", false);
                return;
            }
            var held = Driver.Host?.Presence.FirstOrDefault(p => p.Holding);
            if (held is not null && Driver.IsAuthoritative)
            {
                _decisionPlayer = held.PlayerId;
                _continueButton.Text = $"Continue without {held.Name}";
                _waitButton.Text = $"Wait {wait} s longer";
                SetBanner("pause", UiTokens.Brass, $"{held.Name} has not come back after {wait} s",
                    "Game paused for everyone. Their place stays reserved either way.", true);
                return;
            }
            SetBanner("pause", UiTokens.Brass, $"{names} has not come back yet", "Game paused for everyone. The host decides how to go on.", false);
            return;
        }
        _banner.Visible = false;
    }

    public override void _Process(double delta)
    {
        ReportAutosave();
        if (Driver.ConnectionLost is { } reason)
        {
            if (_reconnect.Active) return;
            if (_session is null || LaunchOptions.SmokeTest || Driver.IsSpectator)
            {
                MatchLauncher.ReturnToMenu(GetTree(), $"Connection lost. {reason}");
                return;
            }
            CloseMenuSilently();
            _banner.Visible = false;
            _game.CameraRig.SetProcess(false);
            _reconnect.Begin(Driver, _session);
            return;
        }
        var v = Driver.Sim.State.Victory;
        UpdateBanner();
        if (v.IsEnded && !_ended)
        {
            _ended = true;
            var rank = RecordScore();
            if (rank > 0) _game.Hud.Toast($"New record, rank {rank} on your leaderboard", Palette.UiGood);
            _screen?.RequestBack();
            if (_screen is null) ShowResult();
        }
        // The host chose Keep playing: guests get the match back as well.
        if (_resultLayer.Visible && !v.IsEnded && v.Continued && !_defeatShownNow) HideResult();
        if (!v.IsEnded && !_defeatShown && !Driver.IsSpectator && Driver.Sim.State.Players.TryGetValue(Driver.LocalPlayerId, out var me) && me.IsDefeated
            && !v.Continued)
        {
            _defeatShown = true;
            _defeatShownNow = true;
            ShowResult(defeatOnly: true);
        }
        if (!_resultLayer.Visible) _defeatShownNow = false;
        if (Driver.IsAuthoritative && !_ended && !Driver.WaitingForPlayers && !Driver.Sim.IsPaused && !_localPause &&
            AppSettings.AutosaveMinutes > 0 && (_elapsed += delta) >= AppSettings.AutosaveMinutes * 60)
        {
            _elapsed = 0;
            Save(true);
        }
    }

    private bool _defeatShownNow;

    private static string Clock(long tick)
    {
        var s = (long)SimTime.TicksToSeconds(tick);
        return string.Create(CultureInfo.InvariantCulture, $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}");
    }

    // ---------------------------------------------------------------- dev screenshots

    /// <summary>Dev screenshots: opens the match menu.</summary>
    internal void PreviewMenu() => OpenMenu();

    /// <summary>Dev screenshots: the result screen with the current standings (no simulation change).</summary>
    internal void PreviewResult()
    {
        CloseMenuSilently();
        ShowResult(previewWinner: Driver.LocalPlayerId);
    }

    /// <summary>Dev screenshots: the host decision banner of O05 with sample names.</summary>
    internal void PreviewBanner(string name, int waitSeconds)
    {
        _continueButton.Text = $"Continue without {name}";
        _waitButton.Text = $"Wait {waitSeconds} s longer";
        SetBanner("pause", UiTokens.Brass, $"{name} has not come back after {waitSeconds} s", "Game paused for everyone. Their place stays reserved either way.", true);
        SetProcess(false);
    }

    /// <summary>Dev screenshots: closes every overlay of this node.</summary>
    internal void PreviewClear()
    {
        SetProcess(true);
        CloseMenuSilently();
        HideResult();
        _banner.Visible = false;
    }

    /// <summary>Dev screenshots: the F8 panel, if this match has one.</summary>
    internal void PreviewDebug(bool show)
    {
        if (_debug is not null) _debug.Visible = show;
    }

    internal ReconnectOverlay Reconnect => _reconnect;
}

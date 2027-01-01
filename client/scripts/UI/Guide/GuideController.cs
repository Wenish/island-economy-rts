using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.UI.Panels;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-118: runs the beginner guide of the local player. Holds the <see cref="GuideProgress"/>, feeds the
/// <see cref="Card"/> five times a second and remembers the step in the settings, so the guide goes on after loading or
/// rejoining the same match. Reads the simulation only.</summary>
public sealed partial class GuideController : Node
{
    /// <summary>A match is new for this long (ticks) as long as the player has no settlement.</summary>
    private const long NewMatchTicks = 5 * 60 * 20;
    /// <summary>The first seconds always belong to a new match, even when its map and seed were played before.</summary>
    private const long RestartTicks = 10 * 20;

    private readonly Hud _hud;
    private GuideProgress? _progress;
    private double _refresh;

    public GuideCard Card { get; } = new();

    /// <summary>Rules and state of the running guide, null while it is off.</summary>
    public GuideProgress? Progress => _progress;

    public bool Active => _progress is not null;

    /// <summary>What the current step leads to.</summary>
    public GuideTarget Target { get; private set; }

    public GuideController(Hud hud)
    {
        _hud = hud;
        Name = "Guide";
        Card.NextRequested += Next;
        Card.StopRequested += () =>
        {
            Stop();
            _hud.Toast("Guide stopped\nYou can start it again in the match menu.", Palette.UiText);
        };
        _hud.Driver.EventRaised += OnSimEvent;
    }

    public override void _ExitTree() => _hud.Driver.EventRaised -= OnSimEvent;

    private void OnSimEvent(SimEvent e) => _progress?.OnEvent(e);

    // ---------------------------------------------------------------- start and end

    /// <summary>Names this match and player in the settings.</summary>
    private string MatchKey
    {
        get
        {
            var match = _hud.GameSim.State.Match;
            return $"{match.MapId}|{match.Seed}|{_hud.LocalPlayer}";
        }
    }

    private bool HasSettlement => _hud.GameSim.State.Settlements.Values.Any(s => s.OwnerId == _hud.LocalPlayer);

    /// <summary>True at the start of a match, when the guide may offer itself.</summary>
    public bool IsNewMatch => !HasSettlement && _hud.GameSim.CurrentTick < NewMatchTicks;

    /// <summary>Goes on with the guide that ran in this match (after loading or rejoining). False when there was none.</summary>
    public bool Resume()
    {
        if (AppSettings.GuideMatch != MatchKey) return false;
        if (!HasSettlement && _hud.GameSim.CurrentTick <= RestartTicks)
        {
            Remember(false);
            return false;
        }
        Start(Enum.TryParse<GuideStep>(AppSettings.GuideStep, out var step) ? step : GuideStep.Settle);
        return true;
    }

    public void Start(GuideStep step = GuideStep.Settle)
    {
        if (_hud.Driver.IsSpectator) return;
        _progress = new GuideProgress(() => _hud.GameSim, _hud.LocalPlayer, step);
        _hud.Suggest(_progress.Sites);
        Card.Collapsed = false;
        Card.Visible = true;
        Remember(true);
        Refresh();
    }

    public void Stop()
    {
        if (!Active) return;
        _progress = null;
        _hud.Suggest(null);
        Target = default;
        Card.Visible = false;
        Remember(false);
    }

    /// <summary>Skip step, Continue at the end of part 1, and Finish on the last step.</summary>
    public void Next()
    {
        if (_progress is not { } p) return;
        p.Skip();
        if (p.Finished)
        {
            End();
            return;
        }
        Remember(true);
        Refresh();
    }

    private void End()
    {
        Stop();
        _hud.Toast("Guide finished\nYou know the basics now. Good luck!", Palette.UiGood);
    }

    private void Remember(bool running)
    {
        var (match, step) = running && _progress is { } p ? (MatchKey, p.Current.ToString()) : ("", "");
        if (AppSettings.GuideMatch == match && AppSettings.GuideStep == step) return;
        AppSettings.GuideMatch = match;
        AppSettings.GuideStep = step;
        if (!LaunchOptions.Automated) AppSettings.Save();
    }

    // ---------------------------------------------------------------- updates

    public override void _Process(double delta)
    {
        if (!Active || (_refresh -= delta) > 0) return;
        _refresh = 0.2;
        var started = FrameProfile.Now();
        Refresh();
        FrameProfile.Add("Guide", started);
    }

    /// <summary>Checks the step and updates the card.</summary>
    public void Refresh()
    {
        if (_progress is not { } p || _hud.Driver.Sim is not { } sim || !sim.State.Players.TryGetValue(_hud.LocalPlayer, out var me)) return;
        if (me.IsDefeated)
        {
            Stop();
            return;
        }
        if (_hud.Economy is { Visible: true, Tab: EconomyTab.Finance }) p.FinanceSeen = true;
        if (p.Update())
        {
            SoundFx.Play(Sfx.Coin);
            Remember(true);
        }
        var view = p.Describe();
        Target = view.Target;
        Card.Show(Math.Min(p.Index, p.Steps.Count - 1), p.Steps.Count, p.PartTwoIndex, p.Steps.Take(p.Index).Select(p.Title).ToList(), view);
    }
}

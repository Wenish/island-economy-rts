using Godot;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Dev screenshots of the D01 diplomacy window, its dialogs and the native village and pirate nest windows
/// (<c>--window-shots=&lt;dir&gt;</c>, windowed runs, e.g. with <c>--scenario chains</c> or <c>--scenario pirates</c>).
/// Proposes a trade agreement to the first AI so an offer banner shows, saves one PNG per view and quits.
/// Presentation only, apart from that one proposal submitted as a normal command.</summary>
public sealed partial class WindowShots : Node
{
    private readonly Queue<(double Wait, Action Step)> _steps = new();
    private Hud _hud = null!;
    private DiplomacyWindow _diplomacy = null!;
    private double _wait;

    private static string? Dir => Arg("--window-shots=");

    /// <summary>Seconds of play before the first shot (<c>--window-shots-wait=120</c>, default 5), e.g. until the
    /// pirate scenario has founded its nest.</summary>
    private static double StartWait =>
        double.TryParse(Arg("--window-shots-wait="), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 5;

    private static string? Arg(string prefix)
    {
        foreach (var args in new[] { OS.GetCmdlineUserArgs(), OS.GetCmdlineArgs() })
            foreach (var a in args)
                if (a.StartsWith(prefix, StringComparison.Ordinal)) return a[prefix.Length..];
        return null;
    }

    /// <summary>Adds the shot runner next to the window when the option is given.</summary>
    public static void Attach(DiplomacyWindow window)
    {
        if (Dir is null || DisplayServer.GetName() == "headless") return;
        Callable.From(() =>
        {
            if (window.GetParent() is Hud hud) hud.AddChild(new WindowShots { Name = "WindowShots", _hud = hud, _diplomacy = window });
        }).CallDeferred();
    }

    public override void _Ready()
    {
        _steps.Enqueue((StartWait, Plan));
        _wait = _steps.Peek().Wait;
    }

    private void Plan()
    {
        var sim = _hud.GameSim;
        var me = _hud.LocalPlayer;
        var ai = sim.State.Players.Values.Where(p => p.Id != me && p.IsAi).OrderBy(p => p.Id).FirstOrDefault();
        var tribe = sim.State.NativeTribes.FirstOrDefault(t => t.Status != NativeTribeStatus.Destroyed);
        var crew = sim.State.PirateCrews.FirstOrDefault(c => c.NestBuildingId != 0);
        GD.Print($"WINDOW SHOTS: ai={ai?.Id} tribe={tribe?.Id} crew={crew?.Id}");

        _steps.Enqueue((0.1, () =>
        {
            if (ai is not null && DiplomacyRules.GetStatus(sim, me, ai.Id) == DiplomaticStatus.Peace)
                _hud.Driver.Submit(new ProposeDiplomacyCommand(ai.Id, DiplomaticStatus.TradeAgreement));
        }));
        _steps.Enqueue((1, () =>
        {
            _hud.OpenWindow(HudWindow.Diplomacy);
            if (ai is not null) _diplomacy.SelectParty(0, ai.Id);
        }));
        _steps.Enqueue((1.5, () => Shot("d01_diplomacy")));
        if (ai is not null)
        {
            _steps.Enqueue((0.2, () => _diplomacy.OpenReview(ai.Id)));
            _steps.Enqueue((0.8, () => Shot("d01_review")));
            _steps.Enqueue((0.2, () => _diplomacy.OpenTribute(ai.Id)));
            _steps.Enqueue((0.8, () => Shot("d01_tribute")));
            _steps.Enqueue((0.2, () => _diplomacy.ConfirmWar(ai.Id)));
            _steps.Enqueue((0.8, () => Shot("d01_war")));
            _steps.Enqueue((0.2, () => _diplomacy.CloseDialog()));
        }
        if (tribe is not null)
        {
            _steps.Enqueue((0.2, () => _diplomacy.SelectParty(1, tribe.Id)));
            _steps.Enqueue((0.8, () => Shot("d01_natives")));
            _steps.Enqueue((0.2, () => _hud.NativeVillage.OpenFor(tribe.Id)));
            _steps.Enqueue((1.0, () => Shot("natives_window")));
            _steps.Enqueue((0.2, () => _hud.NativeVillage.Close()));
        }
        if (crew is not null)
        {
            _steps.Enqueue((0.2, () => _diplomacy.SelectParty(2, crew.Id)));
            _steps.Enqueue((0.8, () => Shot("d01_pirates")));
            _steps.Enqueue((0.2, () => _hud.PirateNest.OpenFor(crew.Id)));
            _steps.Enqueue((1.0, () => Shot("pirate_window")));
        }
        _steps.Enqueue((0.5, () =>
        {
            GD.Print("WINDOW SHOTS: done");
            GetTree().Quit();
        }));
    }

    public override void _Process(double delta)
    {
        _wait -= delta;
        if (_wait > 0 || _steps.Count == 0) return;
        var (_, step) = _steps.Dequeue();
        step();
        _wait = _steps.Count > 0 ? _steps.Peek().Wait : 0;
    }

    private void Shot(string name)
    {
        var dir = Dir!;
        System.IO.Directory.CreateDirectory(dir);
        var size = GetViewport().GetVisibleRect().Size;
        var path = System.IO.Path.Combine(dir, $"{name}_{(int)size.X}x{(int)size.Y}.png");
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"WINDOW SHOTS: {path} ({image.SavePng(path)})");
    }
}

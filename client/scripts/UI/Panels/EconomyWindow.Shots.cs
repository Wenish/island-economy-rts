using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Panels;

/// <summary>Dev screenshots of the Economy window: <c>--economy-shots=&lt;dir&gt;</c> together with a scenario
/// (<c>--scenario chains</c>, windowed, size with <c>--shot-size</c>). Runs the match at 4x until a few minutes of history exist, then saves
/// <c>economy_goods.png</c>, <c>economy_population.png</c>, <c>economy_finance.png</c> (with a tax preview) and
/// <c>economy_statistics.png</c> and quits. Presentation only, the speed goes through the normal speed command.</summary>
public sealed partial class EconomyShots : Node
{
    private readonly EconomyWindow _window;
    private readonly string _dir;
    private double _time;
    private int _step;
    private double _stepTime;

    /// <summary>The shot directory from the command line, null when not requested.</summary>
    public static string? Requested()
    {
        foreach (var a in OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()))
            if (a.StartsWith("--economy-shots=", StringComparison.Ordinal)) return a["--economy-shots=".Length..];
        return null;
    }

    public EconomyShots(EconomyWindow window, string dir)
    {
        _window = window;
        _dir = dir;
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Log($"started, saving into {_dir}");
        if (LaunchOptions.ShotSize is not { } size || DisplayServer.GetName() == "headless") return;
        GetWindow().Mode = Window.ModeEnum.Windowed;
        GetWindow().Size = size;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if ((int)(_time / 10) != (int)((_time - delta) / 10)) Log($"step {_step}, {_window.History.Samples.Count} samples, sim {(_window.Driver?.Sim is null ? "none" : "ok")}");
        _stepTime += delta;
        if (_window.Driver?.Sim is not { } sim) return;
        switch (_step)
        {
            case 0:
                if (_time < 3) return;
                _window.Driver.SetSpeed(4);
                Next();
                break;
            case 1:
                // About four minutes of game time for the history.
                if (_window.History.Samples.Count < 24 && _stepTime < 120) return;
                _window.Driver.SetSpeed(1);
                _window.Open(EconomyTab.Goods);
                Next();
                break;
            case 2: Shot("economy_goods", EconomyTab.Population); break;
            case 3: Shot("economy_population", EconomyTab.Finance, preview: true); break;
            case 4: Shot("economy_finance", EconomyTab.Statistics); break;
            case 5:
                if (_stepTime < 1.5) return;
                Save("economy_statistics");
                _window.Close();
                GetTree().Quit();
                Next();
                break;
        }
    }

    private void Shot(string name, EconomyTab next, bool preview = false)
    {
        if (_stepTime < 1.5) return;
        Save(name);
        _window.Open(next);
        if (preview) _window.PreviewTaxForShots();
        Next();
    }

    private void Next()
    {
        Log($"step {_step} done");
        _step++;
        _stepTime = 0;
    }

    private void Log(string text)
    {
        GD.Print("ECONOMY SHOTS: " + text);
        try { System.IO.Directory.CreateDirectory(_dir); System.IO.File.AppendAllText(System.IO.Path.Combine(_dir, "shots.log"), text + "\n"); }
        catch (System.IO.IOException) { }
    }

    private void Save(string name)
    {
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        var path = System.IO.Path.Combine(_dir, name + ".png");
        using var image = GetViewport().GetTexture().GetImage();
        Log($"{path} ({image.SavePng(path)})");
    }
}

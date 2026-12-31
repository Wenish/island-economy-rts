using System.Text.Json;
using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Performance test (<c>--bench</c>, DD-094): the same camera tour on every PC through the late game scenario (or a
/// loaded save), without VSync and frame limit. Measures frame, GPU and CPU time per section, then shows a verdict and
/// writes a <see cref="BenchmarkResult"/> without any personal data. Nothing is sent. Presentation only, no commands.</summary>
public sealed partial class Benchmark : Node
{
    private const double SettleSeconds = 0.7;
    private const float FarZoom = 85f, WidestZoom = 140f, NearestZoom = 7f;

    /// <summary>One leg of the tour: the camera moves from one tile and zoom to the other. Zoom changes evenly in ratio.</summary>
    private sealed record Leg(string Name, Vector3 From, Vector3 To, float ZoomFrom, float ZoomTo, double Seconds, bool ThereAndBack = false,
        GraphicsPreset? Quality = null);

    private readonly List<Leg> _legs = [];
    private readonly List<BenchmarkSection> _results = [];
    private readonly List<double> _frameMs = [], _gpuMs = [], _cpuMs = [];
    private readonly List<double> _draws = [], _prims = [];
    private GameRoot _root = null!;
    private Rid _viewport;
    private int _index;
    private double _time = -2 * SettleSeconds;
    private ulong _lastFrame;
    private readonly ScriptClock _scripts = new();
    private double _scriptMs, _videoMiB;
    private long _pipelines;
    private bool _done;

    public override void _Ready()
    {
        _root = GetParent<GameRoot>();
        ProcessPriority = int.MaxValue;
        AddChild(_scripts);
        AppSettings.AutosaveMinutes = 0;
        AppSettings.ZoomMin = NearestZoom;
        AppSettings.ZoomMax = WidestZoom;
        _root.CameraRig.EdgeScrollEnabled = false;
        if (DisplayServer.GetName() != "headless")
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            var size = LaunchOptions.ShotSize ?? new Vector2I(1920, 1080);
            var screen = DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());
            // A laptop with a 1080p screen cannot show a 1080p window with its frame: use the whole screen there.
            if (screen.X > size.X && screen.Y > size.Y)
            {
                GetWindow().Mode = Window.ModeEnum.Windowed;
                GetWindow().Size = size;
            }
            else GetWindow().Mode = Window.ModeEnum.Fullscreen;
        }
        Engine.MaxFps = 0;
        foreach (var name in LaunchOptions.BenchHide)
            if (_root.FindChild(name, true, false) is Node3D node)
            {
                node.Visible = false;
                // Several renderers decide by the zoom whether they are visible, they would come back in the next frame.
                node.SetProcess(false);
            }
            else GD.PushWarning($"BENCH: no renderer {name}");
        _viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);
        PlanTour();
        Begin(_legs[0]);
    }

    private void Begin(Leg leg)
    {
        if (leg.Quality is { } quality)
        {
            GraphicsSettings.Options = GraphicsOptions.Of(quality);
            GraphicsSettings.Apply(GetWindow());
        }
        Place(leg, 0);
    }

    // ---- tour ----

    /// <summary>Spots come from the match itself (densest town, most trees, rock, beach, the fight), so the tour also works
    /// with any save.</summary>
    private void PlanTour()
    {
        var sim = _root.Driver.Sim;
        var map = sim.Map;
        var state = sim.State;
        var town = Densest(state.Buildings.Values.Where(b => b.Residence is not null).Select(b => b.Origin));
        var forest = Densest(Tiles(map, TerrainType.Forest));
        var rock = Densest(Tiles(map, TerrainType.Rock));
        var beach = Densest(Tiles(map, TerrainType.Beach));
        var harbour = Densest(state.Ships.Values.Select(s => new TilePos((int)s.X, (int)s.Y)));
        // The fight: where units of players at war stand closest together.
        var battle = Densest(state.Units.Values.Where(u => u.OwnerId == 3 && !state.Settlements.Values.Any(s => s.OwnerId == 3 && s.IslandId == map.GetIsland(new TilePos((int)u.X, (int)u.Y))?.Id)).Select(u => new TilePos((int)u.X, (int)u.Y))) ?? town;
        if (LaunchOptions.ArtLab is not null) (town, forest, rock, beach, battle) = (null, null, null, null, null);
        void Pan(string name, TilePos? at, float zoom, double seconds)
        {
            if (at is not { } p) return;
            var centre = new Vector3(p.X + 0.5f, 0, p.Y + 0.5f);
            var half = new Vector3(zoom * 0.35f, 0, zoom * 0.2f);
            _legs.Add(new Leg(name, centre - half, centre + half, zoom, zoom, seconds));
        }
        Pan("battle", battle, 15f, 3); // first: the fight does not last
        Pan("town", town, 13f, 4);
        Pan("town_wide", town, 34f, 4);
        Pan("forest", forest, 26f, 4);
        Pan("mountain", rock, 26f, 3);
        Pan("coast", beach, 26f, 3);
        Pan("harbour", harbour, 20f, 3);
        var c = town ?? new TilePos(map.Width / 2, map.Height / 2);
        var at = new Vector3(c.X + 0.5f, 0, c.Y + 0.5f);
        _legs.Add(new Leg("zoom", at, at, NearestZoom, WidestZoom, 12, ThereAndBack: true));
        Pan("far", c, FarZoom, 5);
        Pan("widest", c, WidestZoom, 3);
        if (LaunchOptions.ArtLab is not null)
        {
            // A fleet on the open sea (--art-lab=ships:fleet50): nothing else in the picture.
            _legs.Clear();
            var middle = new TilePos(map.Width / 2, map.Height / 2);
            foreach (var zoom in new[] { 13f, 26f, 45f }) Pan($"fleet_{zoom:0}", middle, zoom, 3);
        }
        if (LaunchOptions.BenchSections is { } only) _legs.RemoveAll(l => !only.Contains(l.Name));
        if (LaunchOptions.Quality == "all")
        {
            // All presets at one spot before moving on, so they see the same moment of the match.
            GraphicsPreset[] presets = [GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High, GraphicsPreset.Ultra];
            var all = _legs.Where(l => l.Name is not "battle").SelectMany(l => presets.Select(p => l with { Name = $"{l.Name}/{p}".ToLowerInvariant(), Quality = p, Seconds = Math.Min(l.Seconds, 3) })).ToList();
            _legs.Clear();
            _legs.AddRange(all);
        }
        foreach (var l in _legs)
        {
            var m = (l.From + l.To) / 2;
            GD.Print(FormattableString.Invariant($"BENCH tour {l.Name}: --camera={m.X:F0},{m.Z:F0},{l.ZoomTo:F0}"));
        }
    }

    private static IEnumerable<TilePos> Tiles(Simulation.World.TileMap map, TerrainType terrain)
    {
        for (var i = 0; i < map.Width * map.Height; i++)
            if (map.GetTerrain(i) == terrain) yield return map.PosOf(i);
    }

    /// <summary>Middle of the 16-tile square with the most tiles of the set (first one on ties).</summary>
    private static TilePos? Densest(IEnumerable<TilePos> tiles)
    {
        const int cell = 16;
        var best = tiles.GroupBy(t => (X: t.X / cell, Y: t.Y / cell)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Y).ThenBy(g => g.Key.X).FirstOrDefault();
        return best is null ? null : new TilePos((int)best.Average(t => t.X), (int)best.Average(t => t.Y));
    }

    private void Place(Leg leg, double t)
    {
        var k = Mathf.Clamp((float)(t / leg.Seconds), 0, 1);
        if (leg.ThereAndBack) k = k < 0.5f ? 2 * k : 2 - 2 * k;
        _root.CameraRig.JumpTo(leg.From.Lerp(leg.To, k), leg.ZoomFrom * Mathf.Pow(leg.ZoomTo / leg.ZoomFrom, k));
    }

    // ---- measuring ----

    public override void _Process(double delta)
    {
        if (_done) return;
        var now = Time.GetTicksUsec();
        _scriptMs = _scripts.ElapsedMs;
        var frame = _lastFrame == 0 ? 0 : (now - _lastFrame) / 1000.0;
        _lastFrame = now;
        var leg = _legs[_index];
        var measuring = _time > 0;
        _time += frame / 1000.0;
        if (_time > 0 && !measuring)
        {
            FrameProfile.Drain();
            _pipelines = Pipelines();
        }
        else if (measuring)
        {
            _frameMs.Add(frame);
            _gpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport));
            _cpuMs.Add(_scriptMs + RenderingServer.ViewportGetMeasuredRenderTimeCpu(_viewport) + RenderingServer.GetFrameSetupTimeCpu());
            _draws.Add(Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));
            _prims.Add(Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame));
            _videoMiB = Math.Max(_videoMiB, Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576.0);
        }
        if (_time >= leg.Seconds)
        {
            FinishLeg(leg);
            _index++;
            _time = -SettleSeconds;
            if (_index >= _legs.Count) { Finish(); return; }
            leg = _legs[_index];
            Begin(leg);
        }
        Place(leg, _time);
    }

    private static long Pipelines() => (long)(Performance.GetMonitor(Performance.Monitor.PipelineCompilationsSurface)
        + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsDraw) + Performance.GetMonitor(Performance.Monitor.PipelineCompilationsMesh));

    private void FinishLeg(Leg leg)
    {
        var frames = _frameMs.Count;
        var scripts = FrameProfile.Drain();
        _results.Add(new BenchmarkSection
        {
            Name = leg.Name,
            Frames = frames,
            FrameMs = BenchmarkStat.Of(_frameMs),
            GpuMs = BenchmarkStat.Of(_gpuMs),
            CpuMs = BenchmarkStat.Of(_cpuMs),
            Hitches = _frameMs.Count(f => f > 50),
            DrawCalls = (int)_draws.Average(),
            Triangles = (int)_prims.Average(),
            NewPipelines = (int)(Pipelines() - _pipelines),
            Scripts = scripts.OrderByDescending(s => s.Value.TotalMs)
                .ToDictionary(s => s.Key, s => new BenchmarkScript(Math.Round(s.Value.TotalMs / frames, 3), Math.Round(s.Value.MaxMs, 2))),
        });
        _frameMs.Clear(); _gpuMs.Clear(); _cpuMs.Clear(); _draws.Clear(); _prims.Clear();
    }

    private void Finish()
    {
        _done = true;
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, false);
        var state = _root.Driver.Sim.State;
        var lateGame = state.Match.ScenarioId == "lategame";
        var result = new BenchmarkResult
        {
            GameVersion = ProjectSettings.GetSetting("application/config/version").AsString(),
            Match = lateGame ? "lategame" : "other",
            ScenarioVersion = lateGame ? ScenarioCatalog.LateGameVersion : 0,
            ContentHash = _root.Driver.Sim.Content.ContentHash,
            Buildings = state.Buildings.Count,
            Quality = LaunchOptions.Quality == "all" ? "all" : GraphicsSettings.Options.Preset is var preset and not GraphicsPreset.Custom ? preset.ToString() : GraphicsSettings.Options.Serialize(),
            Gpu = RenderingServer.GetVideoAdapterName(),
            GpuType = RenderingServer.GetVideoAdapterType().ToString(),
            GpuApi = RenderingServer.GetVideoAdapterApiVersion(),
            Cpu = OS.GetProcessorName(),
            CpuThreads = OS.GetProcessorCount(),
            System = OS.GetName(),
            DebugBuild = OS.IsDebugBuild(),
            Width = GetWindow().Size.X,
            Height = GetWindow().Size.Y,
            VideoMemoryMiB = Math.Round(_videoMiB),
            Sections = _results,
        };
        var path = LaunchOptions.BenchOut ?? ProjectSettings.GlobalizePath($"user://benchmarks/benchmark-{Time.GetDatetimeStringFromSystem().Replace(':', '-')}.json");
        try
        {
            if (System.IO.Path.GetDirectoryName(path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(result, BenchmarkResult.Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PushError($"BENCH: could not write {path}: {e.Message}"); }

        var lines = result.Report();
        var failed = false;
        if (LaunchOptions.BenchCompare is { } old)
        {
            try
            {
                var before = JsonSerializer.Deserialize<BenchmarkResult>(File.ReadAllText(old), BenchmarkResult.Json)!;
                var (text, worse) = result.CompareWith(before);
                lines.Add("");
                lines.AddRange(text);
                failed = worse;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { GD.PushError($"BENCH: could not read {old}: {e.Message}"); failed = true; }
        }
        foreach (var line in lines) GD.Print("BENCH ", line);
        GD.Print($"BENCH result {path}");
        if (LaunchOptions.BenchQuit || DisplayServer.GetName() == "headless") GetTree().Quit(failed ? 1 : 0);
        else ShowResult(result, lines, path, failed);
    }

    private void ShowResult(BenchmarkResult result, List<string> lines, string path, bool failed)
    {
        _root.Driver.ProcessMode = ProcessModeEnum.Disabled;
        Engine.MaxFps = 30;
        var layer = new CanvasLayer { Layer = 50 };
        AddChild(layer);
        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.55f) };
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(shade);
        var centre = new CenterContainer();
        centre.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(centre);
        var panel = new PanelContainer();
        centre.AddChild(panel);
        var box = Ui.VBox(UiTokens.S16);
        panel.AddChild(box);
        box.AddChild(Ui.Text(result.Verdict, TextStyle.ModalTitle));
        box.AddChild(Ui.Paragraph(string.Join("\n", lines.Skip(1)), TextStyle.Body, UiTokens.Text2));
        box.AddChild(Ui.Paragraph($"Result file (no personal data): {path}", TextStyle.Caption, UiTokens.Text2));
        var close = new Button { Text = "Close" };
        close.Pressed += () => GetTree().Quit(failed ? 1 : 0);
        box.AddChild(close);
    }
}

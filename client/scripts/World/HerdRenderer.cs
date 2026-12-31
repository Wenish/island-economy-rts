using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-091: sheep and cows on the pasture and in the yard of their farms (<see cref="Herd"/>), drawn by
/// <see cref="AnimalBatch"/>. Presentation only: nothing here reaches the simulation.</summary>
public sealed partial class HerdRenderer : Node3D
{
    private const double CheckSeconds = 1.0;
    /// <summary>Animals do not run faster than this at high game speed.</summary>
    private const float MaxPace = 2f;

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<int, Herd> _herds = [];
    private readonly HashSet<int> _taken = [];
    private readonly Dictionary<int, WorkerFigure> _shepherds = [];
    private readonly List<int> _gone = [];
    private AnimalBatch _animals = null!;
    private int _layout = int.MinValue;
    private double _check;
    private bool _started;

    /// <summary>Set before the first shepherd comes out.</summary>
    public PuffRenderer? Puffs { get; init; }

    private GameSimulation Sim => _driver.Sim;
    internal IReadOnlyDictionary<int, Herd> Herds => _herds;

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        (_driver, _heights) = (driver, heights);
        _animals = new AnimalBatch(this, heights, Species.Sheep, Species.Cow);
        Check();
    }

    /// <summary>Follows the farms: new and removed ones, changed pasture, yield, pause and fire.</summary>
    private void Check()
    {
        _check = CheckSeconds;
        var moved = _layout != _driver.LayoutVersion;
        _layout = _driver.LayoutVersion;
        foreach (var b in Sim.State.Buildings.Values)
        {
            var fresh = false;
            if (!_herds.TryGetValue(b.Id, out var herd))
            {
                if (Sim.Content.FindBuilding(b.DefId) is not { } def || BuildingModels.YardOf(BuildingMeshFactory.VisualIdFor(def)) is not { } yard) continue;
                herd = new Herd(b, def, yard, BuildingRenderer.BuildingTransform(_heights, def, b.Origin, b.Rotation), _taken, Sim.Map.Width);
                _herds.Add(b.Id, herd);
                fresh = true;
            }
            if (fresh || moved) herd.FindPasture(Sim);
            herd.Adjust(b, !_started);
        }
        _started = true;
        _gone.Clear();
        foreach (var id in _herds.Keys)
            if (!Sim.State.Buildings.ContainsKey(id)) _gone.Add(id);
        foreach (var id in _gone)
        {
            _herds[id].Clear();
            _herds.Remove(id);
            if (_shepherds.Remove(id, out var shepherd)) shepherd.Free();
        }
    }

    /// <summary>Looks at the farms again if it is time to, then lets time pass for all herds.</summary>
    public void Advance(double seconds)
    {
        if (_check <= 0 || _layout != _driver.LayoutVersion) Check();
        foreach (var herd in _herds.Values) herd.Advance((float)seconds);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null) return;
        var t = FrameProfile.Now();
        ViewDetail.Update(this);
        Visible = !ViewDetail.Animals.Gone;
        // Farms are checked in real time, so a paused game still notices new buildings.
        _check -= delta;
        var seconds = Math.Min(delta, 0.1) * Math.Min(Sim.IsPaused ? 0f : (float)Sim.State.Speed, MaxPace);
        Advance(seconds);
        if (Visible) Draw();
        foreach (var herd in _herds.Values) if (herd.HasShepherd) DrawShepherd(herd, (float)seconds);
        FrameProfile.Add("Herds", t);
    }

    private void DrawShepherd(Herd herd, float seconds)
    {
        _shepherds.TryGetValue(herd.BuildingId, out var figure);
        if (herd.Shepherd == Herd.ShepherdState.Home)
        {
            figure?.Hide();
            return;
        }
        var at = herd.ShepherdAt;
        if (!Visible || !ViewDetail.Sees(at.X, at.Y, 2f)) return;
        if (figure is null) _shepherds.Add(herd.BuildingId, figure = new WorkerFigure(this, Trade.Shepherd) { Puffs = Puffs });
        var shearing = herd.Shepherd == Herd.ShepherdState.Shearing;
        figure.Pose(new MiningWorker(at.X, at.Y, default, shearing, herd.Shepherd == Herd.ShepherdState.Back),
            new WorkTime(Trade.Shepherd, herd.Shorn, Herd.ShearSeconds), shearing ? herd.ToSheep : null, _heights.HeightAt(at.X, at.Y) - 0.02f, -1,
            new FrameTime(1f, seconds), herd.CarriesWool, Doorstep.Presence(Sim.Grid, at.X, at.Y));
    }

    private void Draw()
    {
        int sheep = 0, cows = 0;
        foreach (var herd in _herds.Values)
            if (herd.Species == Species.Sheep) sheep += herd.Animals.Count; else cows += herd.Animals.Count;
        _animals.Begin(Species.Sheep, sheep);
        _animals.Begin(Species.Cow, cows);
        foreach (var herd in _herds.Values)
        {
            if (!ViewDetail.Sees(herd.Centre.X, herd.Centre.Y, 10f)) continue;
            foreach (var a in herd.Animals) _animals.Put(herd.Species, a);
        }
        _animals.End();
    }
}

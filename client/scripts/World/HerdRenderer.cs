using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-091: sheep and cows on the pasture and in the yard of their farms (<see cref="Herd"/>). One MultiMesh per body, head and
/// leg of each coat, no node per animal. Presentation only: nothing here reaches the simulation.</summary>
public sealed partial class HerdRenderer : Node3D
{
    private const double CheckSeconds = 1.0;
    /// <summary>Animals do not run faster than this at high game speed.</summary>
    private const float MaxPace = 2f;

    private sealed class Batch
    {
        public required MultiMesh Body, Head, Leg;
        /// <summary>Body under the fleece, only drawn where the wool is short.</summary>
        public MultiMesh? Shorn;
        public int Count, Bare;
    }

    private SimDriver _driver = null!;
    private TerrainHeights _heights = null!;
    private readonly Dictionary<int, Herd> _herds = [];
    private readonly HashSet<int> _taken = [];
    private readonly Dictionary<int, WorkerFigure> _shepherds = [];
    private readonly List<int> _gone = [];
    private readonly Batch[][] _batches = new Batch[2][];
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
        foreach (var species in new[] { Species.Sheep, Species.Cow })
        {
            _batches[(int)species] = new Batch[AnimalModels.Coats(species)];
            for (var coat = 0; coat < _batches[(int)species].Length; coat++)
                _batches[(int)species][coat] = new Batch
                {
                    Body = NewPart($"{species}Body{coat}", AnimalModels.Body(species, coat)),
                    Head = NewPart($"{species}Head{coat}", AnimalModels.Head(species, coat)),
                    Leg = NewPart($"{species}Legs{coat}", AnimalModels.Leg(species, coat)),
                    Shorn = species == Species.Sheep ? NewPart($"SheepShorn{coat}", AnimalModels.ShornBody(coat)) : null,
                };
        }
        Check();
    }

    private MultiMesh NewPart(string name, Mesh mesh)
    {
        var parts = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = parts,
            // The animals move all the time: one box for the map is cheaper than measuring them every frame.
            CustomAabb = new Aabb(new Vector3(0, -2, 0), new Vector3(_heights.Width, 12, _heights.Height)),
        });
        return parts;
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
        for (var species = 0; species < _batches.Length; species++)
            foreach (var batch in _batches[species])
            {
                batch.Count = batch.Bare = 0;
                // Growing empties the buffer, so it happens before anybody is drawn.
                var room = species == (int)Species.Sheep ? sheep : cows;
                if (batch.Body.InstanceCount >= room) continue;
                room = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)room);
                (batch.Body.InstanceCount, batch.Head.InstanceCount, batch.Leg.InstanceCount) = (room, room, room * 4);
                if (batch.Shorn is { } shorn) shorn.InstanceCount = room;
            }
        foreach (var herd in _herds.Values)
        {
            if (!ViewDetail.Sees(herd.Centre.X, herd.Centre.Y, 10f)) continue;
            foreach (var a in herd.Animals) Put(herd.Species, a);
        }
        foreach (var species in _batches)
            foreach (var batch in species)
            {
                batch.Body.VisibleInstanceCount = batch.Head.VisibleInstanceCount = batch.Count;
                batch.Leg.VisibleInstanceCount = batch.Count * 4;
                if (batch.Shorn is { } shorn) shorn.VisibleInstanceCount = batch.Bare;
            }
    }

    private void Put(Species species, Animal a)
    {
        var kept = ViewDetail.Animals.Size(a.Size * 53.7f % 1f);
        if (kept <= 0f) return;
        var batch = _batches[(int)species][a.Coat];
        var i = batch.Count++;
        var joints = AnimalModels.Of(species);
        var size = a.Size * a.Grown * kept;
        var stride = Mathf.Sin(a.Gait) * 0.55f * a.Swing;
        // The body rises twice per step, lambs leap.
        var bounce = Mathf.Abs(Mathf.Sin(a.Gait)) * a.Swing * (a.Young && a.Hurry ? 0.050f : 0.008f);
        var sink = a.Lie * joints.Hip * 0.72f;
        var ground = _heights.HeightAt(a.At.X, a.At.Y);
        var body = new Transform3D(new Basis(Vector3.Up, a.Yaw).Scaled(Vector3.One * size), new Vector3(a.At.X, ground + (bounce - sink) * size, a.At.Y));
        // Nibbling with the head down, chewing and looking round with the head up.
        var nibble = Mathf.Sin(a.Age * 5.5f) * 0.07f * a.Nod;
        var look = Mathf.Sin(a.Age * 0.7f + a.Size * 40f) * Mathf.Sin(a.Age * 0.31f) * 0.55f * (1f - a.Nod) * (1f - 0.7f * a.Swing);
        var head = new Basis(Vector3.Up, look) * new Basis(Vector3.Right, Mathf.Lerp(Mathf.Sin(a.Age * 1.3f) * 0.04f, joints.Nod + nibble, a.Nod));
        if (a.Young) head = head.Scaled(Vector3.One * 1.22f);
        var tint = a.Tint;
        var fleece = body;
        if (a.Wool < 1f && batch.Shorn is { } shorn)
        {
            // The fleece shrinks into the thin body, and comes out of it again.
            var wool = Mathf.Max(0.01f, a.Wool <= 0f ? 0f : 0.50f + 0.50f * a.Wool);
            fleece = body * new Transform3D(Basis.FromScale(Vector3.One * wool), AnimalModels.FleeceCore * (1f - wool));
            shorn.SetInstanceTransform(batch.Bare, body);
            shorn.SetInstanceColor(batch.Bare++, tint);
        }
        batch.Body.SetInstanceTransform(i, fleece);
        batch.Body.SetInstanceColor(i, tint);
        batch.Head.SetInstanceTransform(i, body * new Transform3D(head, joints.Head.Lerp(joints.Graze, a.Nod)));
        batch.Head.SetInstanceColor(i, tint);
        for (var leg = 0; leg < 4; leg++)
        {
            var (x, z) = (leg % 2 == 0 ? -1f : 1f, leg < 2 ? 1f : -1f);
            // Diagonal legs swing together. Lying down they fold under the belly.
            var angle = (x * z > 0 ? stride : -stride) + a.Lie * (z > 0 ? -1.35f : 1.35f);
            var hip = new Vector3(x * joints.HipX, joints.Hip - bounce * 0.4f + a.Lie * 0.012f, z * joints.HipZ);
            batch.Leg.SetInstanceTransform(i * 4 + leg, body * new Transform3D(new Basis(Vector3.Right, angle).Scaled(Vector3.One * (1f - 0.35f * a.Lie)), hip));
            batch.Leg.SetInstanceColor(i * 4 + leg, tint);
        }
    }
}

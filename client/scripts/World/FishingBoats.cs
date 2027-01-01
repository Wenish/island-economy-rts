using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Boats of the fishing huts that are in view in this frame (DD-151). The huts report them, <see cref="ShipRenderer"/> comes later
/// and draws their dark edge, rings and wakes together with those of the ships, in the same meshes.</summary>
public sealed class FishingBoats
{
    /// <summary>From further away the wake of a small boat, and then its rings, are too fine to see. Beyond <see cref="WorkerFigure.FarZoom"/>
    /// boats report in every third frame only, so their rings must have ended there or they flicker.</summary>
    private const float WakeZoom = 32f, WaterZoom = WorkerFigure.FarZoom;
    /// <summary>Seconds after which the foam of a boat is gone.</summary>
    private const float WakeSeconds = 4f;

    private readonly record struct Report(int Id, ShipModels.Model Model, Vector2 At, float Heading, float Speed, bool Rests);

    private readonly List<Report> _reports = [];
    private readonly List<(int Id, Vector2 At, float Heading, float Length, float Beam, float Speed)> _foam = [];
    /// <summary>When a boat rowed last.</summary>
    private readonly Dictionary<int, float> _rowed = [];
    private float _clock;
    private int _frames;

    /// <summary>Night and storms keep the boats in (DD-153). Set by the game root; null in previews.</summary>
    public Atmosphere? Air { get; set; }

    /// <summary>Boats that were shown on a trip so far (tests).</summary>
    internal HashSet<int> Out { get; } = [];

    /// <summary>Game time that all players share, for everything that rocks.</summary>
    internal static double Clock(GameSimulation sim, FrameTime time) => (sim.CurrentTick - 1 + time.Alpha) / (double)SimConstants.TicksPerSecond;

    internal void Track(int id, ShipModels.Model model, Vector2 at, float heading, float speed, bool rests)
    {
        if (!rests) Out.Add(id);
        if (ViewDetail.Zoom < WaterZoom) _reports.Add(new Report(id, model, at, heading, speed, rests));
    }

    /// <summary>Foam of something that swims and is no boat (DD-171), with a negative id of its own.</summary>
    internal void Foam(int id, Vector2 at, float heading, float length, float beam, float speed)
    {
        if (ViewDetail.Zoom < WakeZoom) _foam.Add((id, at, heading, length, beam, speed));
    }

    /// <summary>Whether a boat may still have foam behind it.</summary>
    internal bool HasWake(int id) => _rowed.ContainsKey(id);

    /// <summary>Hands the boats of this frame on. Buildings and ships have ids from the same counter, so they never mix.</summary>
    /// <returns>True if some wakes can be forgotten.</returns>
    internal bool Show(WakeRenderer wakes, HullWaterRenderer water, float gameDelta)
    {
        _clock += gameDelta;
        foreach (var r in _reports)
        {
            water.Track(r.Id, r.Model, r.At, r.Heading, ViewDetail.Sees(r.At.X, r.At.Y, 2f), rests: r.Rests);
            if (ViewDetail.Zoom >= WakeZoom) continue;
            if (r.Speed > 0f) _rowed[r.Id] = _clock;
            if (HasWake(r.Id)) wakes.Track(r.Id, r.At, r.Heading, r.Model.Length, r.Model.Beam, r.Speed, 0f);
        }
        _reports.Clear();
        foreach (var f in _foam)
        {
            _rowed[f.Id] = _clock;
            wakes.Track(f.Id, f.At, f.Heading, f.Length, f.Beam, f.Speed, 0f);
        }
        _foam.Clear();
        if (++_frames % 30 != 0) return false;
        var before = _rowed.Count;
        foreach (var (id, last) in _rowed)
            if (_clock - last > WakeSeconds) _rowed.Remove(id);
        return _rowed.Count < before;
    }
}

/// <summary>Boat of one fishing hut with oars and catch. Where it is comes from <see cref="FishingTrips"/> alone, so every player sees the
/// same. While the hut does not work it lies empty at the landing.</summary>
internal sealed class FishingBoat
{
    /// <summary>Tiles per stroke of the oars.</summary>
    private const float Stroke = 0.85f;
    /// <summary>A boat this far away from its last place was called home (hut stopped), it did not row there.</summary>
    private const float Jump = 1f;

    private readonly ShipModels.Boat _boat;
    private readonly FishingBoats _water;
    private readonly MeshInstance3D _hull, _starboard, _haul;
    private readonly MeshInstance3D? _port;
    private readonly int _facing;
    private (GridIndex Grid, int Layout, ulong Seed)? _found;
    private FishingTrip? _trip;
    private FishingMoment? _home;
    private Vector2? _last;
    private (long From, long To)? _cycle;
    /// <summary>Night or storm at some moment of the current cycle.</summary>
    private (bool Night, bool Storm) _rough;
    private bool _hauled;

    public FishingBoat(Node3D parent, BoatKind kind, int facing, FishingBoats water)
    {
        (_boat, _facing, _water) = (ShipModels.GetBoat(kind), facing, water);
        _hull = new MeshInstance3D { Name = "Boat", Mesh = _boat.Hull.Mesh, Visible = false };
        parent.AddChild(_hull);
        _starboard = new MeshInstance3D { Name = "Oar", Mesh = _boat.Oar };
        _hull.AddChild(_starboard);
        if (!_boat.Paddle) _hull.AddChild(_port = new MeshInstance3D { Name = "Oar2", Mesh = _boat.Oar });
        _hull.AddChild(_haul = new MeshInstance3D { Name = "Catch", Mesh = _boat.Catch, Visible = false, Position = new Vector3(-0.17f, ShipModels.BoatFloor, 0) });
    }

    /// <summary>He looks ahead with a paddle and back with oars.</summary>
    public bool RowsForward => _boat.Paddle;
    /// <summary>Fishing places of the current trip.</summary>
    public int Places => _trip?.Places ?? 0;
    /// <summary>Middle of the floor in this frame.</summary>
    public Vector3 Floor => _hull.GlobalPosition + Vector3.Up * ShipModels.BoatFloor;
    /// <summary>Strokes since the hut.</summary>
    public static float Strokes(in FishingMoment now) => (float)now.Rowed / Stroke;

    /// <summary>Decided for whole cycles, so that no boat has to turn back on its way.</summary>
    private bool StaysIn(GameSimulation sim, BuildingState b)
    {
        if (_water.Air is not { } air) return false;
        var cycle = FishingTrips.Cycle(sim, b);
        if (_cycle != cycle)
        {
            _cycle = cycle;
            var (from, to) = (AtmosphereSchedule.MinutesAt(cycle.From), AtmosphereSchedule.MinutesAt(cycle.To));
            _rough = (AtmosphereSchedule.NightWithin(from, to), AtmosphereSchedule.StormWithin(sim.State.Match.Seed, from, to));
        }
        return air.KeepsBoatsIn(_rough.Night, _rough.Storm);
    }

    /// <summary>Shows the boat; null if the fisher works on the landing in this cycle.</summary>
    public FishingMoment? Update(GameSimulation sim, BuildingState b, double behind, FrameTime time, PuffRenderer? puffs)
    {
        var key = (sim.Grid, sim.Grid.LayoutVersion, FishingTrips.Seed(sim, b));
        // Something was built somewhere, which rarely concerns this boat: the huts look again one after the other within a few frames.
        var elsewhere = _found is { } found && found.Grid == key.Grid && found.Seed == key.Item3 && time.Seconds >= 0f && !ViewDetail.Turn(b.Id);
        if (_found != key && !elsewhere)
        {
            _found = key;
            _home = FishingTrips.Moored(sim, b, _facing);
            _trip = FishingTrips.Find(sim, b, _facing);
        }
        FishingMoment? trip = b.Status == ProductionStatus.Producing && _trip is not null && !StaysIn(sim, b) ? FishingTrips.At(sim, b, _trip, behind) : null;
        if ((trip ?? _home) is not { } now)
        {
            _hull.Visible = false;
            _last = null;
            return null;
        }
        _hull.Visible = true;
        var at = new Vector2((float)now.X, (float)now.Y);
        var heading = Mathf.Atan2((float)now.DirY, (float)now.DirX);
        var way = _last is { } last ? at.DistanceTo(last) : 0f;
        if (way > Jump && time.Seconds > 0f)
        {
            puffs?.Add(new Vector3(_last!.Value.X, TerrainHeights.WaterLevel + 0.04f, _last.Value.Y));
            puffs?.Add(new Vector3(at.X, TerrainHeights.WaterLevel + 0.04f, at.Y));
        }
        _last = at;
        var clock = FishingBoats.Clock(sim, time);
        var bob = (float)Math.Sin(clock * 1.9 + b.Id) * 0.012f;
        var roll = (float)Math.Sin(clock * 1.4 + b.Id * 2) * 0.045f;
        var pitch = (float)Math.Sin(clock * 1.7 + b.Id * 3) * 0.020f;
        _hull.GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(roll, -heading, pitch)), new Vector3(at.X, TerrainHeights.WaterLevel + bob + 0.01f, at.Y));
        var rows = now.Phase == FishingPhase.Rowing;
        MoveOars(rows, now);
        var hauled = trip is not null && now.HasCatch && !(now.Phase == FishingPhase.Unloading && now.Seconds > now.Length * 0.5);
        if (hauled != _hauled) _haul.Visible = _hauled = hauled;
        var speed = rows ? (float)(FishingTrips.Speed * Math.Clamp(Math.Min(now.Seconds, now.Length - now.Seconds), 0, 1)) : 0f;
        _water.Track(b.Id, _boat.Hull, at, heading, speed * 1.6f, now.Phase is FishingPhase.Ashore or FishingPhase.Unloading);
        return trip;
    }

    private void MoveOars(bool rows, in FishingMoment now)
    {
        var strokes = Strokes(now);
        var phase = Mathf.PosMod(strokes, 1f) * Mathf.Tau;
        // Into the water at the bow, through it to the stern, back above it. They come out and in softly at both ends of the way.
        var share = rows ? Mathf.SmoothStep(0f, 0.5f, (float)Math.Min(now.Seconds, now.Length - now.Seconds)) : 0f;
        var (sweep, dip) = (0.55f * Mathf.Cos(phase), 0.30f - 0.26f * Mathf.Sin(-phase));
        var lock_ = _boat.Rowlock;
        if (_port is null)
        {
            // Two strokes on each side; a paddle that is not used lies in the canoe.
            var side = Mathf.PosMod(strokes, 4f) < 2f ? 1f : -1f;
            var inUse = new Transform3D(new Basis(Vector3.Up, side > 0 ? 0f : Mathf.Pi) * Basis.FromEuler(new Vector3(1.05f, 0, 0)), new Vector3(lock_.X + 0.13f * Mathf.Cos(phase), lock_.Y + 0.06f + 0.05f * Mathf.Sin(phase), side * lock_.Z));
            var laid = new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2f), new Vector3(0.05f, 0.10f, 0.05f));
            _starboard.Transform = share > 0.5f ? inUse : laid;
            return;
        }
        Place(_starboard, 1f);
        Place(_port, -1f);

        void Place(MeshInstance3D oar, float side)
        {
            // Shipped oars lie along the rail with the blade astern.
            var yaw = Mathf.Lerp(-1.35f, sweep, share);
            var pitch = Mathf.Lerp(-0.05f, dip, share);
            var basis = Basis.FromEuler(new Vector3(pitch, yaw, 0f));
            var turn = side > 0 ? basis : new Basis(Vector3.Up, Mathf.Pi) * Basis.FromEuler(new Vector3(pitch, -yaw, 0f));
            oar.Transform = new Transform3D(turn, new Vector3(lock_.X, lock_.Y, side * lock_.Z));
        }
    }
}

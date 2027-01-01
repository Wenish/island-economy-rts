using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using M = IslandEconomyRTS.Client.World.LegendModels;

namespace IslandEconomyRTS.Client.World;

/// <summary>Shows Bigfoot and the monster in the sea (DD-171). <see cref="LegendSightings"/> says when and where; the pose follows from that
/// moment and, for the monster, from the ships around it. Presentation only, nothing here reaches the simulation. While nobody is out, which
/// is almost always, a frame costs two comparisons.</summary>
public sealed partial class LegendRenderer : Node3D
{
    /// <summary>Tiles for two steps of Bigfoot, and how far his foot goes ahead of the hip.</summary>
    private const float Stride = 0.72f, Reach = 0.18f;
    /// <summary>As high as the crowns, so that he shows between them.</summary>
    private const float Tall = 1.2f;
    /// <summary>A ship this close keeps the monster below, from further away than the second it does not mind.</summary>
    private const float ShipNear = 2.5f, ShipFar = 5f;
    /// <summary>How deep the monster dives: no part shows above the sea then.</summary>
    private const float Depth = 1.3f;
    /// <summary>Its foam, apart from all ships and huts.</summary>
    private const int WakeId = -171;
    /// <summary>Tiles between the front of the monster and the middle of its body.</summary>
    private const float Middle = 1.2f;

    private SimDriver? _driver;
    private Func<GameSimulation> _sim = null!;
    private TerrainHeights _heights = null!;
    private UnitBatch _batch = null!;
    /// <summary>Whether the land lets the sighting of a slot happen, asked again after something was built.</summary>
    private (long Slot, int Layout, bool Happens) _checked = (-1, 0, false);
    private bool _drawn;
    private Vector3? _walker;

    public PuffRenderer? Puffs { get; init; }
    /// <summary>Carries the foam of the monster to the wakes of the ships.</summary>
    public FishingBoats? Water { get; init; }
    public LegendSightings Sightings { get; private set; } = null!;

    /// <summary>Test hook (smoke test, art lab): draws out of view too.</summary>
    internal bool Everywhere { get; set; }
    /// <summary>Stills of the art lab: a sighting at the seconds after it began.</summary>
    internal List<(LegendSighting Sighting, double Seconds)> Shown { get; } = [];
    /// <summary>Test hook: takes the place of every part that is drawn.</summary>
    internal List<Transform3D>? Drawn { get; set; }

    private GameSimulation Sim => _sim();

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        Settle(() => driver.Sim, heights);
        // While the match loads: finding the woods and making the figures would hold up a frame later.
        foreach (var who in Enum.GetValues<Legend>()) Sightings.Find(who, LegendSightings.SlotAt(Sim.CurrentTick));
    }

    internal void Settle(Func<GameSimulation> sim, TerrainHeights heights)
    {
        (_sim, _heights) = (sim, heights);
        Sightings = new LegendSightings(Sim.Map, Sim.State.Match.Seed, (x, y, k) => NatureRenderer.Trunk(x, y, k) is var p ? (p.X, p.Y) : default);
        _batch = new UnitBatch(this, new Vector2(heights.Width, heights.Height));
        foreach (var mesh in new[] { M.Torso, M.Head, M.Arm, M.Leg, M.SeaNeck, M.SeaHump, M.SeaTail }) _batch.Register(mesh, true);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is not { } sim) return;
        var t = FrameProfile.Now();
        ViewDetail.Update(this);
        Draw(Math.Max(0, sim.CurrentTick - 1 + (sim.IsPaused ? 1f : _driver.InterpolationAlpha)), _driver.LayoutVersion);
        FrameProfile.Add("Legends", t);
    }

    internal void Draw(double ticks, int layout)
    {
        var bigfoot = Sightings.Current(Legend.Bigfoot, ticks);
        var monster = Sightings.Current(Legend.SeaMonster, ticks);
        if (bigfoot is not null)
        {
            if (_checked.Slot != bigfoot.Slot || _checked.Layout != layout) _checked = (bigfoot.Slot, layout, LegendSightings.TakesPlace(Sim, bigfoot));
            if (!_checked.Happens)
            {
                // Somebody builds on his way.
                if (_walker is { } last) Puffs?.Add(last, 1.8f);
                bigfoot = null;
            }
        }
        _walker = null;
        if (bigfoot is null && monster is null && Shown.Count == 0 && !_drawn) return;
        Drawn?.Clear();
        _batch.Begin();
        _drawn = false;
        if (bigfoot is not null) Show(bigfoot, ticks);
        if (monster is not null) Show(monster, ticks);
        foreach (var (sighting, seconds) in Shown) Show(sighting, sighting.From + seconds * SimConstants.TicksPerSecond);
        _batch.End();
    }

    private void Show(LegendSighting sighting, double ticks)
    {
        if (LegendSightings.At(sighting, ticks) is not { } now) return;
        if (!Everywhere && !ViewDetail.Sees((float)now.X, (float)now.Y, 5f)) return;
        var size = ViewDetail.Animals.Size(1f);
        if (size <= 0.01f) return;
        _drawn = true;
        if (sighting.Who == Legend.Bigfoot) Walk(sighting, now, size);
        else Swim(sighting, now, ticks, size);
    }

    private void Put(ArrayMesh mesh, in Transform3D at)
    {
        _batch.Add(mesh, at);
        Drawn?.Add(at);
    }

    private static float Smooth(double from, double to, double x) => Mathf.SmoothStep((float)from, (float)to, (float)x);

    // ---------------------------------------------------------------- Bigfoot

    /// <summary>Foot ahead of the hip and above the ground. On the ground it goes back as fast as he goes ahead, so it does not slide.</summary>
    private static (float Ahead, float Lift) Foot(float phase)
    {
        phase = Mathf.PosMod(phase, 1f);
        if (phase < 0.5f) return (Reach * (1f - 4f * phase), 0f);
        var swing = (phase - 0.5f) * 2f;
        return (Mathf.Lerp(-Reach, Reach, Mathf.SmoothStep(0f, 1f, swing)), 0.07f * Mathf.Sin(swing * Mathf.Pi));
    }

    private void Walk(LegendSighting sighting, in LegendMoment now, float size)
    {
        var (x, z) = ((float)now.X, (float)now.Y);
        var at = new Vector3(x, _heights.HeightAt(x, z), z);
        _walker = at;
        // Steps out of the shade of the trees and back into it.
        size *= Tall * Mathf.Max(0.02f, Smooth(0, 1, now.Presence));
        var phase = (float)now.Walked / (Stride * Tall);
        var (right, left) = (Foot(phase), Foot(phase + 0.5f));
        var standing = right.Lift > 0f ? left.Ahead : right.Ahead;
        var hip = Mathf.Sqrt(M.Hip * M.Hip - standing * standing);
        var beat = Mathf.Cos(phase * Mathf.Tau);
        // Half way he turns his head to the side and looks back at whoever watches, and walks on.
        var share = now.Seconds / sighting.Seconds;
        var look = Smooth(0.40, 0.46, share) - Smooth(0.58, 0.64, share);
        var root = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2((float)now.DirX, (float)now.DirY)).Scaled(Vector3.One * size), at);
        Put(M.Leg, root * UnitFigure.Leg(-M.HipSide, 0f, right.Ahead, right.Lift, M.Hip));
        Put(M.Leg, root * UnitFigure.Leg(M.HipSide, 0f, left.Ahead, left.Lift, M.Hip));
        var twist = -0.16f * beat - 0.30f * look;
        var body = root * new Transform3D(new Basis(Vector3.Up, twist) * new Basis(Vector3.Right, 0.24f - 0.08f * look) * new Basis(Vector3.Back, 0.05f * Mathf.Sin(phase * Mathf.Tau)), new Vector3(0, hip, 0));
        Put(M.Torso, body);
        Put(M.Head, body * new Transform3D(new Basis(Vector3.Up, -0.5f * twist - 1.05f * look) * new Basis(Vector3.Right, -0.14f), new Vector3(0, M.Neck, 0.055f)));
        // The arms go against the legs and stay a little bent ahead.
        Put(M.Arm, body * new Transform3D(Basis.FromEuler(new Vector3(-0.28f + 0.55f * beat, 0, -0.05f)), new Vector3(-M.ShoulderSide, M.Shoulder, 0)));
        Put(M.Arm, body * new Transform3D(Basis.FromEuler(new Vector3(-0.28f - 0.55f * beat, 0, 0.05f)), new Vector3(M.ShoulderSide, M.Shoulder, 0)));
    }

    // ---------------------------------------------------------------- monster

    /// <summary>1 with open water around it, 0 beside a ship. Follows from where the ships are now, so it is the same for everybody.</summary>
    private float Undisturbed(in LegendMoment middle)
    {
        var closest = double.MaxValue;
        foreach (var ship in Sim.State.Ships.Values)
            closest = Math.Min(closest, (ship.X - middle.X) * (ship.X - middle.X) + (ship.Y - middle.Y) * (ship.Y - middle.Y));
        return Smooth(ShipNear, ShipFar, Math.Min(Math.Sqrt(closest), 1000));
    }

    private void Swim(LegendSighting sighting, in LegendMoment now, double ticks, float size)
    {
        var middle = LegendSightings.At(sighting, ticks, Middle)!.Value;
        var presence = (float)now.Presence * Undisturbed(middle);
        if (presence <= 0f) return;
        var t = (float)now.Seconds;
        // The neck comes first and the tail last, and they go in the same order.
        var coming = now.Seconds < sighting.Seconds / 2;
        void Part(ArrayMesh mesh, float behind, float scale, float sway, float pitch)
        {
            var p = LegendSightings.At(sighting, ticks, behind)!.Value;
            var late = behind * 0.14f;
            var up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(coming ? presence * 1.45f - late : presence * 1.45f - (0.45f - late), 0f, 1f));
            if (up <= 0f) return;
            var wave = Mathf.Sin(t * 1.7f - behind * 2.1f);
            var turn = new Basis(Vector3.Up, Mathf.Atan2((float)p.DirX, (float)p.DirY) + sway) * new Basis(Vector3.Right, pitch + 0.05f * wave + 0.35f * (1f - up));
            Put(mesh, new Transform3D(turn.Scaled(Vector3.One * scale * size), new Vector3((float)p.X, TerrainHeights.WaterLevel + 0.055f * wave - Depth * scale * (1f - up), (float)p.Y)));
        }
        Part(M.SeaNeck, 0f, 1.10f, 0.28f * Mathf.Sin(t * 0.55f), 0.04f);
        Part(M.SeaHump, 0.85f, 1.00f, 0f, 0f);
        Part(M.SeaHump, 1.72f, 0.82f, 0f, 0f);
        Part(M.SeaHump, 2.42f, 0.62f, 0f, 0f);
        Part(M.SeaTail, 3.00f, 0.90f, 0.35f * Mathf.Sin(t * 1.3f), 0f);
        if (presence > 0.45f) Water?.Foam(WakeId, new Vector2((float)middle.X, (float)middle.Y), Mathf.Atan2((float)middle.DirY, (float)middle.DirX), 2.6f, 0.5f, (float)sighting.Speed * 1.5f);
    }
}

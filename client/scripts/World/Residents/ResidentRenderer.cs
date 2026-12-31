using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using K = IslandEconomyRTS.Client.World.FigureKit;

namespace IslandEconomyRTS.Client.World;

/// <summary>Residents and dogs in front of the houses (DD-165). <see cref="StreetLife"/> says who is out and where, <see cref="ResidentMotion"/>
/// how they move; here they are only drawn, one MultiMesh per part and no node per person. Presentation only: nothing here reaches the
/// simulation. Houses out of view cost one comparison per frame.</summary>
public sealed partial class ResidentRenderer : Node3D
{
    private const double CheckSeconds = 1.0;
    private const float ShoulderSide = 0.112f, LegSide = 0.052f, Ground = 0.03f;
    /// <summary>How fast the legs of a dog turn per tile.</summary>
    private const float DogStride = 17f;

    /// <summary>One house, or the dog of a house.</summary>
    private sealed class Spot
    {
        public required BuildingState House;
        public required Vector2 Centre;
        public bool Dog;
        // What the scene was chosen for: it is looked for again when one of these changes.
        public long Slot = long.MinValue;
        public double SlotFrom, SlotTo;
        public int Layout;
        public StreetMood Match, Mood;
        public bool Home;
        public string Tier = "";
        public StreetScene? Scene;
        public Animal? Animal;
        /// <summary>Places of the actors that were out in the last frame, for the dust when they come and go.</summary>
        public Vector3?[] Out = [];
    }

    private SimDriver? _driver;
    private Func<GameSimulation> _sim = null!;
    private TerrainHeights _heights = null!;
    private UnitBatch _batch = null!;
    private AnimalBatch _dogs = null!;
    private readonly HashSet<ArrayMesh> _registered = [];
    private readonly List<Spot> _spots = [];
    /// <summary>Middles of <see cref="_spots"/> side by side in memory: most houses are out of view, and all are looked at in every frame.</summary>
    private Vector2[] _centres = [];
    private readonly List<Animal> _running = [];
    private int _layout = int.MinValue;
    private double _check;
    private bool _drawn;

    /// <summary>Dust in front of the houses; night and weather. Null in tests.</summary>
    public PuffRenderer? Puffs { get; init; }
    public Atmosphere? Air { get; set; }

    /// <summary>Test hook (smoke test, art lab): draws houses out of view too, and another moment than the present one.</summary>
    internal bool Everywhere { get; set; }
    internal double? Ticks { get; set; }
    /// <summary>Scenes of the art lab, always shown.</summary>
    internal List<(StreetScene Scene, double Seconds)> Shown { get; } = [];
    /// <summary>People and dogs drawn in the last frame.</summary>
    internal int People { get; private set; }
    internal int Dogs { get; private set; }
    /// <summary>Test hook: takes the place of everybody who is drawn.</summary>
    internal List<Transform3D>? Drawn { get; set; }

    private GameSimulation Sim => _sim();

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        Settle(() => driver.Sim, heights);
        // Made while the match loads: a new figure in the middle of the game would hold up a frame.
        K.PrepareResidents();
    }

    internal void Settle(Func<GameSimulation> sim, TerrainHeights heights)
    {
        (_sim, _heights) = (sim, heights);
        _batch = new UnitBatch(this, new Vector2(heights.Width, heights.Height));
        _dogs = new AnimalBatch(this, heights, Species.Dog);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is not { } sim) return;
        var t = FrameProfile.Now();
        ViewDetail.Update(this);
        Visible = !ViewDetail.Residents.Gone;
        if ((_check -= delta) <= 0 || _layout != _driver.LayoutVersion) FindHouses(_driver.LayoutVersion);
        if (Visible) Draw(Ticks ?? Math.Max(0, sim.CurrentTick - 1 + (sim.IsPaused ? 1f : _driver.InterpolationAlpha)));
        FrameProfile.Add("Residents", t);
    }

    /// <summary>Keeps the list of the houses. A client gets new objects with every full snapshot, so it is also done now and then.</summary>
    internal void FindHouses(int layout)
    {
        (_check, _layout) = (CheckSeconds, layout);
        var n = 0;
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (b.Residence is null) continue;
            Keep(b, false);
            if (StreetLife.HasDog(b.Id)) Keep(b, true);
        }
        _spots.RemoveRange(n, _spots.Count - n);
        if (_centres.Length != n) _centres = new Vector2[n];
        for (var i = 0; i < n; i++) _centres[i] = _spots[i].Centre;

        void Keep(BuildingState b, bool dog)
        {
            // Buildings are sorted by id: most stay where they are in the list.
            if (n < _spots.Count && _spots[n] is var old && old.House.Id == b.Id && old.Dog == dog) old.House = b;
            else
            {
                var at = n;
                while (at < _spots.Count && (_spots[at].House.Id < b.Id || _spots[at].House.Id == b.Id && !_spots[at].Dog && dog)) at++;
                if (at > n) _spots.RemoveRange(n, at - n); // torn down
                if (n < _spots.Count && _spots[n].House.Id == b.Id && _spots[n].Dog == dog) _spots[n].House = b;
                else
                {
                    var def = Sim.Content.GetBuilding(b.DefId);
                    _spots.Insert(n, new Spot { House = b, Dog = dog, Centre = new Vector2(b.Origin.X + def.Footprint.Width / 2f, b.Origin.Y + def.Footprint.Height / 2f) });
                }
            }
            n++;
        }
    }

    /// <summary>The scene of a house at a moment. Nothing is looked for twice in a slot.</summary>
    private StreetScene? SceneOf(Spot s, double ticks)
    {
        var b = s.House;
        var fresh = s.Slot == long.MinValue || ticks < s.SlotFrom || ticks >= s.SlotTo;
        if (fresh)
        {
            s.Slot = StreetLife.SlotAt(b.Id, ticks);
            (s.SlotFrom, s.SlotTo) = (StreetLife.StartOf(b.Id, s.Slot), StreetLife.StartOf(b.Id, s.Slot + 1));
            s.Match = StreetLife.MoodOf(Sim.State.Match.Seed, b.Id, s.Slot);
        }
        var mood = Air?.StreetMood(s.Match) ?? s.Match;
        var home = StreetLife.IsHome(b);
        if (!fresh && s.Layout == _layout && s.Mood == mood && s.Home == home && s.Tier == b.Residence!.TierId) return s.Scene;
        (s.Layout, s.Mood, s.Home, s.Tier) = (_layout, mood, home, b.Residence!.TierId);
        return s.Scene = StreetLife.Find(Sim, b, s.Slot, mood, s.Dog);
    }

    internal void Draw(double ticks)
    {
        _batch.Begin();
        _running.Clear();
        (People, Dogs) = (0, 0);
        Drawn?.Clear();
        for (var i = 0; i < _centres.Length; i++)
        {
            // Walkers go up to a dozen tiles away.
            if (!Everywhere && !ViewDetail.Sees(_centres[i].X, _centres[i].Y, 12f)) continue;
            var s = _spots[i];
            var scene = SceneOf(s, ticks);
            if (scene is null && s.Out.Length == 0) continue;
            Show(scene, s, ticks);
        }
        foreach (var (scene, seconds) in Shown) Show(scene, null, StreetLife.StartOf(scene.House, scene.Slot) + (scene.From + seconds) * SimConstants.TicksPerSecond);
        _batch.End();
        if (_running.Count == 0 && !_drawn) return;
        _drawn = _running.Count > 0;
        _dogs.Begin(Species.Dog, _running.Count);
        foreach (var dog in _running) _dogs.Put(Species.Dog, dog);
        _dogs.End();
    }

    private void Show(StreetScene? scene, Spot? spot, double ticks)
    {
        var count = scene?.Actors.Length ?? 0;
        if (spot is not null && spot.Out.Length != count)
        {
            // Called home in the middle of a scene: something was built, or the house burns.
            foreach (var last in spot.Out) if (last is { } at) Puffs?.Add(at, 0.8f);
            spot.Out = count == 0 ? [] : new Vector3?[count];
        }
        if (scene is null) return;
        StreetMoment? first = null;
        for (var i = 0; i < count; i++)
        {
            var moment = StreetLife.At(scene, i, ticks);
            if (i == 0) first = moment;
            if (spot is not null)
            {
                var before = spot.Out[i];
                var now = moment is { } m ? new Vector3((float)m.X, _heights.HeightAt((float)m.X, (float)m.Y) + Ground, (float)m.Y) : (Vector3?)null;
                // Somebody who is there with a larger presence was only out of view.
                if (before is null && moment is { Presence: < 0.7 }) Puffs?.Add(now!.Value, 0.8f);
                if (before is { } gone && now is null) Puffs?.Add(gone, 0.8f);
                spot.Out[i] = now;
            }
            if (moment is not { } here || !Everywhere && !ViewDetail.Sees((float)here.X, (float)here.Y, 1.5f)) continue;
            if (scene.Actors[i].Who == Who.Dog) Run(scene, spot, scene.Actors[i], here);
            else Person(scene, scene.Actors[i], here);
        }
        if (first is not { } now0) return;
        if (scene.Fire is { } fire) Camp(fire, now0);
        if (scene.Actors[0].Does == Pastime.Ball && count == 2) Ball(scene, now0);
    }

    /// <summary>Size of small things in front of the houses at this zoom.</summary>
    private static float Kept(ulong seed) => ViewDetail.Residents.Size((float)StreetLife.Unit(seed, 9));

    private void Put(ArrayMesh mesh, in Transform3D at, bool shadow = false)
    {
        // Made when somebody needs it for the first time: most matches never show all peoples.
        if (_registered.Add(mesh)) _batch.Register(mesh, shadow);
        _batch.Add(mesh, at);
    }

    private static Transform3D Placed(Vector3 euler, Vector3 at) => new(Basis.FromEuler(euler), at);

    private void Person(StreetScene scene, in StreetActor actor, in StreetMoment now)
    {
        var size = Kept(actor.Seed);
        if (size <= 0f) return;
        if (actor.Who == Who.Child) size *= K.ChildSize;
        var parts = K.Resident(scene.People, actor.Who, actor.Look);
        var pose = ResidentMotion.Pose(actor, now);
        var body = pose.Body;
        var (scale, lift) = Doorstep.Pose((float)now.Presence, Doorstep.WalkerHop);
        var (x, z) = ((float)now.X, (float)now.Y);
        var ground = new Vector3(x, _heights.HeightAt(x, z) + Ground, z);
        var yaw = Mathf.Atan2((float)now.DirX, (float)now.DirY);
        var place = new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(scale * size), ground + Vector3.Up * lift);
        People++;
        Drawn?.Add(place);

        if (ResidentMotion.Furniture(actor.Seat) is not StreetProp.None and var seat) Put(K.Prop(seat), place, true);
        var root = place * new Transform3D(new Basis(Vector3.Up, pose.Turn), new Vector3(0, pose.Hop, 0));
        if (actor.Seat == Seat.Lying)
        {
            // On the side along the wall, the bottle in front of him.
            var side = (actor.Seed & 1) == 0 ? 1f : -1f;
            Put(K.Prop(StreetProp.Bottle), place * Placed(new Vector3(1.45f, 0.8f, 0), new Vector3(-side * 0.05f, 0.030f, 0.20f)));
            root = place * new Transform3D(new Basis(Vector3.Back, side * 1.48f), new Vector3(side * 0.26f, 0.095f, 0.02f));
        }
        var hips = K.Hip - body.Sink;
        var seated = hips < 0.8f * K.Hip || actor.Seat == Seat.Barrel;
        Put(parts.Leg, root * UnitFigure.Leg(-LegSide, 0f, body.FootRight, body.LiftRight, K.Hip));
        Put(parts.Leg, root * UnitFigure.Leg(LegSide, 0f, body.FootLeft, body.LiftLeft, K.Hip));
        if ((seated ? parts.Lap : parts.Skirt) is { } gown)
            // Sways with the steps.
            Put(gown, root * Placed(new Vector3(seated ? 0f : 0.5f * body.Lean, 0f, 0.25f * (body.LiftRight - body.LiftLeft)), new Vector3(0, hips, 0)), true);
        var upper = root * new Transform3D(UnitMotion.Torso(body.Lean, body.Twist, body.Roll), new Vector3(0, hips, body.Ahead));
        Put(parts.Upper, upper, true);
        var right = upper * Placed(body.Right, new Vector3(-ShoulderSide, K.Shoulder - K.Hip, 0));
        var left = upper * Placed(body.Left, new Vector3(ShoulderSide, K.Shoulder - K.Hip, 0));
        Put(parts.Arm, right);
        Put(parts.Arm, left);
        if (actor.Does != Pastime.Sleep && ResidentMotion.Held(actor.Does, actor.Seat) is not StreetProp.None and var held)
            Put(K.Prop(held), new Transform3D(root.Basis * Basis.FromEuler(pose.Tilt), right * K.Hand));
        if (ResidentMotion.HeldLeft(actor.Does) is not StreetProp.None and var other) Put(K.Prop(other), new Transform3D(root.Basis, left * K.Hand));
        if (ResidentMotion.Before(actor.Does) is { Prop: not StreetProp.None } front)
        {
            // Things in the hands move with the body, a drum stands on the ground.
            var on = front.Prop == StreetProp.Drum ? place : upper;
            Put(K.Prop(front.Prop), on * Placed(new Vector3(front.Tilt, 0, 0), front.At));
        }
        if (actor.Does == Pastime.Hoop)
        {
            var roll = (float)now.Walked / size / K.HoopRadius;
            Put(K.Prop(StreetProp.Hoop), place * Placed(new Vector3(roll, 0, 0), new Vector3(-0.10f, K.HoopRadius, 0.30f)));
        }
        if (pose.Smokes) Smoke(upper * new Vector3(0.01f, 0.29f, 0.14f), actor.Seed, (float)now.Seconds, scale.Y * size, 3);
    }

    /// <summary>Little clouds that rise and fade by getting small.</summary>
    private void Smoke(Vector3 from, ulong seed, float t, float size, int puffs)
    {
        const float Life = 2.7f;
        for (var i = 0; i < puffs; i++)
        {
            var at = t / Life + i / (float)puffs + (float)StreetLife.Unit(seed, 60);
            var age = at - Mathf.Floor(at);
            var drift = (float)StreetLife.Unit(seed, 61 + (int)(Mathf.Floor(at) % 7)) - 0.5f;
            var grown = Mathf.Sin(Mathf.Sqrt(age) * Mathf.Pi) * size;
            if (grown <= 0.02f) continue;
            Put(K.Prop(StreetProp.Smoke), new Transform3D(Basis.Identity.Scaled(Vector3.One * grown), from + new Vector3(0.05f * age + 0.05f * drift, 0.26f * age, 0.06f * drift * age) * size));
        }
    }

    private void Camp((double X, double Y) fire, in StreetMoment now)
    {
        var (x, z) = ((float)fire.X, (float)fire.Y);
        var size = Doorstep.Pose((float)now.Presence, 0f).Scale * Kept(3);
        if (size.Y <= 0.02f) return;
        var at = new Transform3D(Basis.Identity.Scaled(size), new Vector3(x, _heights.HeightAt(x, z) + 0.01f, z));
        Put(K.Prop(StreetProp.Fire), at);
        Put(K.Prop(StreetProp.Flames), at);
        Smoke(at.Origin + Vector3.Up * 0.20f, 7, (float)now.Seconds, 1.5f * size.Y, 3);
    }

    private void Ball(StreetScene scene, in StreetMoment now)
    {
        var (a, b) = (scene.Actors[0], scene.Actors[1]);
        var way = ResidentMotion.BallAt((float)now.Seconds, true).Way;
        var size = Kept(a.Seed) * (float)now.Presence;
        if (size <= 0.02f) return;
        var (x0, x1, z0, z1) = ((float)(a.X + a.DirX * 0.12), (float)(b.X + b.DirX * 0.12), (float)(a.Y + a.DirY * 0.12), (float)(b.Y + b.DirY * 0.12));
        var (x, z) = (Mathf.Lerp(x0, x1, way), Mathf.Lerp(z0, z1, way));
        var y = _heights.HeightAt(x, z) + 0.24f + 0.95f * way * (1f - way);
        Put(K.Prop(StreetProp.Ball), new Transform3D(new Basis(Vector3.Right, way * 5f).Scaled(Vector3.One * size), new Vector3(x, y, z)));
    }

    private void Run(StreetScene scene, Spot? spot, in StreetActor actor, in StreetMoment now)
    {
        var dog = spot?.Animal;
        if (dog is null)
        {
            // Coat and size belong to the house.
            var look = StreetLife.Mix((uint)scene.House ^ 0x434F4154UL);
            dog = new Animal { Number = 0, Coat = (int)(look % (ulong)AnimalModels.Coats(Species.Dog)), Tint = Colors.White, Size = 0.92f + 0.22f * (float)StreetLife.Unit(look, 1) };
            if (spot is not null) spot.Animal = dog;
        }
        var speed = (float)now.Speed;
        dog.At = new Vector2((float)now.X, (float)now.Y);
        dog.Yaw = Mathf.Atan2((float)now.DirX, (float)now.DirY);
        dog.Gait = (float)now.Walked * DogStride / dog.Size;
        dog.Swing = Mathf.SmoothStep(0.02f, 0.35f, speed);
        dog.Gallop = Mathf.SmoothStep(1.15f, 1.45f, speed);
        dog.Age = (float)now.Seconds;
        // At a stop it sniffs at the ground or lies down, with time to do so and to get up again.
        var calm = Mathf.SmoothStep(0f, 0.45f, (float)now.Rested) * (1f - Mathf.SmoothStep((float)now.Rest - 0.45f, (float)now.Rest, (float)now.Rested));
        if (now.Rest <= 0) calm = 0f;
        var lies = now.Rest > 4.0;
        (dog.Nod, dog.Lie) = lies ? (0f, calm) : (calm, 0f);
        dog.Grown = Mathf.Max(0.02f, Doorstep.Pose((float)now.Presence, 0f).Scale.Y) * Kept(actor.Seed);
        if (dog.Grown <= 0.02f) return;
        Dogs++;
        Drawn?.Add(new Transform3D(new Basis(Vector3.Up, dog.Yaw), new Vector3(dog.At.X, 0, dog.At.Y)));
        _running.Add(dog);
    }
}

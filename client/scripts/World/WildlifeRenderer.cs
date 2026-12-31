using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-163: deer and wild boar in the woods (<see cref="WildGroup"/>), rare and for the atmosphere only. Knows the people around
/// and the hunters who are after an animal. Nothing here reaches the simulation, the yield of a hunting lodge follows from its wood
/// alone. Only groups in view move.</summary>
public sealed partial class WildlifeRenderer : Node3D
{
    /// <summary>One natural forest tile in this many belongs to a group. A little below the 150 of DD-163, because groups that would
    /// be too close to another one are left out.</summary>
    private const int TilesPerGroup = 125;
    private const int GroupDistance = 10;
    private const float MaxPace = 2f;
    /// <summary>A hunter notices game this far from the place where he shoots, and hits it from this near.</summary>
    private const float HuntReach = 20f, ShotReach = 3.4f;
    /// <summary>Real seconds after which a hunter who does not report any more has given up (his lodge is gone or paused). He is at home
    /// for up to one production cycle between two trips.</summary>
    private const double GivesUp = 40.0;

    private sealed class Hunt
    {
        public WildGroup? Group;
        public Animal? Animal;
        public bool Shot;
        public double Idle;
    }

    private SimDriver? _driver;
    private Func<GameSimulation> _sim = null!;
    private AnimalBatch? _animals;
    private readonly List<WildGroup> _groups = [];
    /// <summary>Groups whose animals may be in view in this frame, and whether anybody was drawn in the last one.</summary>
    private readonly List<WildGroup> _shown = [];
    private bool _drawn;
    private readonly List<int> _checked = [];
    private readonly Dictionary<int, Hunt> _hunts = [];
    private readonly List<int> _over = [];
    /// <summary>Everybody game could be afraid of, and the workers who reported since the last frame.</summary>
    private readonly List<Vector2> _people = [], _workers = [];
    private TerrainHeights _heights = null!;

    public PuffRenderer? Puffs { get; init; }
    internal WildGround Ground { get; private set; } = null!;
    internal IReadOnlyList<WildGroup> Groups => _groups;
    /// <summary>Single animals of the art lab.</summary>
    internal List<(Species Species, Animal Animal)> Shown { get; } = [];

    /// <summary>Test hook (smoke test, art lab): every group counts as seen.</summary>
    internal bool Everywhere { get; set; }

    private GameSimulation Sim => _sim();
    private bool Sees(Vector2 at, float margin) => Everywhere || Visible && ViewDetail.Sees(at.X, at.Y, margin);

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        Settle(() => driver.Sim, heights);
        _animals = new AnimalBatch(this, heights, Species.Deer, Species.Boar);
    }

    /// <summary>Finds the groups of the map. They are the same for every client.</summary>
    internal void Settle(Func<GameSimulation> sim, TerrainHeights heights)
    {
        (_sim, _heights) = (sim, heights);
        Ground = new WildGround(sim);
        var map = Sim.Map;
        var seats = new Dictionary<(int, int), List<(int X, int Y)>>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (map.GetTerrain(x, y) != TerrainType.Forest || TerrainHeights.Hash01(x, y, 691) * TilesPerGroup >= 1f) continue;
            var (cx, cy) = (x / GroupDistance, y / GroupDistance);
            var near = false;
            for (var i = 0; i < 9 && !near; i++)
                near = seats.TryGetValue((cx - 1 + i % 3, cy - 1 + i / 3), out var others)
                    && others.Exists(o => (o.X - x) * (o.X - x) + (o.Y - y) * (o.Y - y) < GroupDistance * GroupDistance);
            if (near) continue;
            if (!seats.TryGetValue((cx, cy), out var here)) seats.Add((cx, cy), here = []);
            here.Add((x, y));
            _groups.Add(new WildGroup(Ground, x, y));
            _checked.Add(int.MinValue);
        }
    }

    // ---------------------------------------------------------------- people

    /// <summary>A worker walks or works here.</summary>
    internal void Notice(Vector2 at)
    {
        if (_groups.Count > 0) _workers.Add(at);
    }

    private void FindPeople()
    {
        _people.Clear();
        _people.AddRange(_workers);
        _workers.Clear();
        var state = Sim.State;
        void Add(double x, double y)
        {
            var at = new Vector2((float)x, (float)y);
            if (Sees(at, 12f)) _people.Add(at);
        }
        foreach (var u in state.Units.Values) Add(u.X, u.Y);
        foreach (var c in state.Carts.Values) Add(c.X, c.Y);
        foreach (var c in state.MarketCarts.Values) Add(c.X, c.Y);
    }

    // ---------------------------------------------------------------- hunters

    /// <summary>The hunter of a lodge is on his way to <paramref name="stand"/>: an adult of the closest group comes in front of him.
    /// Asked once per trip.</summary>
    internal void Stalk(int lodge, Vector2 stand)
    {
        if (_hunts.TryGetValue(lodge, out var hunt))
        {
            hunt.Idle = 0;
            return;
        }
        _hunts.Add(lodge, hunt = new Hunt());
        if (!Sees(stand, 4f)) return;
        WildGroup? closest = null;
        foreach (var g in _groups)
            if (g.CanHunt && g.Home.DistanceTo(stand) < Math.Min(HuntReach, closest?.Home.DistanceTo(stand) ?? HuntReach)) closest = g;
        if (closest?.Lure(stand) == true) (hunt.Group, hunt.Animal) = (closest, closest.Quarry);
    }

    /// <summary>Where the hunter aims, null if no animal is in front of him.</summary>
    internal Vector2? Aim(int lodge, Vector2 stand)
    {
        if (!_hunts.TryGetValue(lodge, out var hunt)) return null;
        hunt.Idle = 0;
        if (hunt is not { Group: { } group, Animal: { } animal } || (hunt.Shot ? group.Carcass : group.Quarry) != animal) return null;
        var p = animal.At;
        return p.DistanceTo(stand) < ShotReach && Ground.Sight(stand, p) ? p : null;
    }

    /// <summary>The shot: hits the animal in front of the hunter, all others in earshot flee.</summary>
    internal void Shoot(int lodge, Vector2 stand)
    {
        if (Aim(lodge, stand) is not null && _hunts[lodge] is { Shot: false, Group: { } group } hunt)
        {
            group.Kill();
            hunt.Shot = true;
            group.Flee(stand);
        }
        // An animal that is still on its way comes in front of him on his next trip, so the shot does not chase it away.
        var coming = _hunts.TryGetValue(lodge, out var own) && own is { Shot: false, Group: { } late } && late.Quarry == own.Animal ? late : null;
        foreach (var g in _groups)
            if (g != coming && g.State == WildGroup.Mood.Here && g.Home.DistanceTo(stand) < WildGroup.Earshot) g.Flee(stand);
    }

    /// <summary>The hunter goes home. Returns what he carries if he shot something that could be seen; it is gone from the ground then.</summary>
    internal Species? Take(int lodge)
    {
        if (!_hunts.TryGetValue(lodge, out var hunt)) return null;
        hunt.Idle = 0;
        if (hunt is not { Shot: true, Group: { } group }) return null;
        hunt.Group = null;
        return End(group, hunt) ? group.Species : null;
    }

    /// <summary>A new trip begins.</summary>
    internal void Forget(int lodge)
    {
        if (_hunts.Remove(lodge, out var hunt) && hunt.Group is { } group) End(group, hunt);
    }

    private bool End(WildGroup group, Hunt hunt)
    {
        if (!hunt.Shot)
        {
            // It may have fled, and another hunter may be after somebody else by now.
            if (group.Quarry == hunt.Animal) group.Release();
            return false;
        }
        if (group.Carcass is not { } dead || dead != hunt.Animal) return false;
        Puffs?.Add(new Vector3(dead.At.X, _heights.HeightAt(dead.At.X, dead.At.Y) + 0.04f, dead.At.Y), 0.8f);
        group.TakeCarcass();
        return true;
    }

    // ---------------------------------------------------------------- frames

    public override void _Process(double delta)
    {
        if (_driver?.Sim is null || _animals is null) return;
        var t = FrameProfile.Now();
        ViewDetail.Update(this);
        Visible = !ViewDetail.Animals.Gone;
        var speed = Sim.IsPaused ? 0f : (float)Sim.State.Speed;
        Advance((float)Math.Min(delta, 0.1) * Math.Min(speed, MaxPace), _driver.LayoutVersion);
        if (speed > 0f) ForgetIdle(delta);
        if (Visible) Draw();
        FrameProfile.Add("Wildlife", t);
    }

    private void ForgetIdle(double delta)
    {
        if (_hunts.Count == 0) return;
        _over.Clear();
        foreach (var (lodge, hunt) in _hunts) if ((hunt.Idle += delta) > GivesUp) _over.Add(lodge);
        foreach (var lodge in _over) Forget(lodge);
    }

    /// <summary>Lets time pass. Groups come into being shortly before they are seen for the first time.</summary>
    internal void Advance(float seconds, int layout)
    {
        _shown.Clear();
        // Nobody to frighten in view: no need to look for people.
        var watched = false;
        foreach (var g in _groups) watched |= g.State != WildGroup.Mood.Alarmed && g.State != WildGroup.Mood.Fleeing && Sees(g.Home, 16f);
        if (watched) FindPeople();
        else
        {
            _people.Clear();
            _workers.Clear();
        }
        for (var i = 0; i < _groups.Count; i++)
        {
            var g = _groups[i];
            var near = Sees(g.Home, 24f);
            if (near) _shown.Add(g);
            var seen = near && Sees(g.Home, 5f);
            near = near && Sees(g.Home, 16f);
            if (_checked[i] == int.MinValue)
            {
                if (!near) continue;
                _checked[i] = layout;
                g.Come(true, _people);
            }
            if (seen && _checked[i] != layout)
            {
                _checked[i] = layout;
                g.CheckLand();
            }
            if (seen && g.State == WildGroup.Mood.Here && Danger(g) is { } threat) g.Alarm(threat);
            g.Advance(seconds, seen, near, _people);
        }
    }

    private Vector2? Danger(WildGroup g)
    {
        foreach (var p in _people)
        {
            if (p.DistanceSquaredTo(g.Home) > 400f) continue;
            foreach (var a in g.Animals)
                if (p.DistanceSquaredTo(a.At) < WildGroup.Shyness * WildGroup.Shyness) return p;
        }
        return null;
    }

    private void Draw()
    {
        int deer = Shown.Count, boar = Shown.Count;
        _shown.RemoveAll(g => g.Animals.Count == 0 && g.Carcass is null && g.Quarry is null);
        var any = _shown.Count + Shown.Count > 0;
        if (!any && !_drawn) return;
        _drawn = any;
        foreach (var g in _shown)
        {
            if (g.Species == Species.Deer) deer += g.Size + 1; else boar += g.Size + 1;
        }
        _animals!.Begin(Species.Deer, deer);
        _animals.Begin(Species.Boar, boar);
        foreach (var g in _shown)
        {
            foreach (var a in g.Animals) _animals.Put(g.Species, a);
            if ((g.Carcass ?? g.Quarry) is { } apart) _animals.Put(g.Species, apart);
        }
        foreach (var (species, a) in Shown) _animals.Put(species, a);
        _animals.End();
    }
}

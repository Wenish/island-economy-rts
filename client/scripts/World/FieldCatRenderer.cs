using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>Cats on the fields of crop farms (DD-178). <see cref="FieldCats"/> says who is out, where and when; here they are only drawn by
/// <see cref="AnimalBatch"/>. Presentation only: nothing here reaches the simulation. There is one cat for every sixth farm, and out of
/// view only the clock of the sleeping ones is looked at, so that they are woken at the same moment for everybody.</summary>
public sealed partial class FieldCatRenderer : Node3D
{
    private const double CheckSeconds = 1.0;
    /// <summary>Ways that are looked for in one frame at most.</summary>
    private const int PlansPerFrame = 2;
    /// <summary>How fast the legs turn per tile.</summary>
    private const float Stride = 34f;
    /// <summary>Cats go this far from the middle of their farm.</summary>
    private const float Reach = 7f;

    private sealed class Cat
    {
        public required BuildingState Farm;
        public required Vector2 Centre;
        public required Animal Animal;
        // What the way was looked for with: it is looked for again when one of these changes.
        public long Slot = long.MinValue;
        public double SlotFrom, SlotTo;
        public int Layout;
        public StreetMood Match, Mood;
        public bool Burns;
        public CatTrip? Trip;
        /// <summary>Workers who can wake it, found when it falls asleep.</summary>
        public List<int>? Workers;
        /// <summary>Place in the last frame, for the dust when it comes and goes.</summary>
        public Vector3? Out;
    }

    private SimDriver? _driver;
    private Func<GameSimulation> _sim = null!;
    private TerrainHeights _heights = null!;
    private AnimalBatch _batch = null!;
    private readonly List<Cat> _cats = [];
    private readonly Dictionary<int, Cat> _byFarm = [];
    private readonly List<BuildingState> _workplaces = [];
    private readonly List<Animal> _shown = [];
    private int _layout = int.MinValue;
    private double _check;
    private bool _drawn;

    /// <summary>Dust at the farms; night and weather. Null in tests.</summary>
    public PuffRenderer? Puffs { get; init; }
    public Atmosphere? Air { get; set; }

    /// <summary>Test hook (smoke test, art lab): draws farms out of view too, and another moment than the present one.</summary>
    internal bool Everywhere { get; set; }
    internal double? Ticks { get; set; }
    /// <summary>Single cats of the art lab.</summary>
    internal List<Animal> Shown { get; } = [];
    /// <summary>Test hook: takes place, sleep and sitting of every cat that is drawn.</summary>
    internal List<(Transform3D At, float Curl, float Sit)>? Drawn { get; set; }

    /// <summary>Tiles with a cat on the whole map, for pictures.</summary>
    internal string Places => string.Join(" ", _cats.Where(c => c.Out is not null).Select(c => $"{Mathf.FloorToInt(c.Out!.Value.X)},{Mathf.FloorToInt(c.Out.Value.Z)}"));

    private GameSimulation Sim => _sim();

    public void Initialize(SimDriver driver, TerrainHeights heights)
    {
        _driver = driver;
        Settle(() => driver.Sim, heights);
        // All ways at once while the match loads, later only a few per frame.
        FindFarms(driver.LayoutVersion);
        var plans = int.MaxValue;
        foreach (var cat in _cats) Plan(cat, driver.Sim.CurrentTick, true, ref plans);
    }

    internal void Settle(Func<GameSimulation> sim, TerrainHeights heights)
    {
        (_sim, _heights) = (sim, heights);
        _batch = new AnimalBatch(this, heights, Species.Cat);
    }

    public override void _Process(double delta)
    {
        if (_driver?.Sim is not { } sim) return;
        var t = FrameProfile.Now();
        ViewDetail.Update(this);
        Visible = !ViewDetail.Animals.Gone;
        // Not at once after every change of the map: in a battle there is one every few frames.
        if ((_check -= delta) <= 0) FindFarms(_driver.LayoutVersion);
        Draw(Ticks ?? Math.Max(0, sim.CurrentTick - 1 + (sim.IsPaused ? 1f : _driver.InterpolationAlpha)));
        FrameProfile.Add("Cats", t);
    }

    /// <summary>Keeps the list of the farms. A client gets new objects with every full snapshot, so it is also done now and then.</summary>
    internal void FindFarms(int layout)
    {
        (_check, _layout) = (CheckSeconds, layout);
        _workplaces.Clear();
        foreach (var b in Sim.State.Buildings.Values)
        {
            if (Sim.Content.FindBuilding(b.DefId) is not { Harvest: not null } def) continue;
            _workplaces.Add(b);
            if (!FieldCats.HasCat(b.Id) || !FieldCats.IsCropFarm(def)) continue;
            if (_byFarm.TryGetValue(b.Id, out var cat))
            {
                cat.Farm = b;
                continue;
            }
            var look = FieldCats.LookOf(b.Id);
            cat = new Cat
            {
                Farm = b, Centre = new Vector2(b.Origin.X + def.Footprint.Width / 2f, b.Origin.Y + def.Footprint.Height / 2f),
                Animal = new Animal { Number = 0, Coat = (int)(look % (ulong)AnimalModels.Coats(Species.Cat)), Tint = Colors.White, Size = 1.15f + 0.16f * (float)StreetLife.Unit(look, 1) },
            };
            _byFarm.Add(b.Id, cat);
            _cats.Add(cat);
        }
        for (var i = _cats.Count - 1; i >= 0; i--)
        {
            if (Sim.State.Buildings.ContainsKey(_cats[i].Farm.Id)) continue;
            if (_cats[i].Out is { } at) Puffs?.Add(at, 0.6f);
            _byFarm.Remove(_cats[i].Farm.Id);
            _cats.RemoveAt(i);
        }
    }

    /// <summary>Looks for the way of a cat if a slot begins, or if something on its way may have changed. That does not matter before it is
    /// <paramref name="seen"/>.</summary>
    private void Plan(Cat cat, double ticks, bool seen, ref int plans)
    {
        var fresh = cat.Slot == long.MinValue || ticks < cat.SlotFrom || ticks >= cat.SlotTo;
        var slot = fresh ? FieldCats.SlotAt(cat.Farm.Id, ticks) : cat.Slot;
        var burns = cat.Farm.FireTicks > 0 || cat.Farm.IsRuin;
        // Somebody built or planted: only a way that is not over yet can be in the way of it.
        if (fresh) cat.Match = FieldCats.MoodOf(Sim.State.Match.Seed, cat.Farm.Id, slot);
        var mood = Air?.StreetMood(cat.Match) ?? cat.Match;
        if (!fresh && cat.Burns == burns && (cat.Layout == _layout || cat.Trip is null || !seen) && cat.Mood == mood) return;
        if (!Everywhere && plans-- <= 0)
        {
            if (fresh) cat.Trip = null;
            return;
        }
        var anew = fresh || cat.Mood != mood;
        (cat.Slot, cat.Layout, cat.Mood, cat.Burns) = (slot, _layout, mood, burns);
        (cat.SlotFrom, cat.SlotTo) = (FieldCats.StartOf(cat.Farm.Id, slot), FieldCats.StartOf(cat.Farm.Id, slot + 1));
        var trip = FieldCats.Find(Sim, cat.Farm, slot, mood);
        cat.Workers = null;
        if (trip is not null && trip.Equals(cat.Trip)) return;
        // Its way is blocked: it is gone for the rest of the slot instead of jumping to another one.
        cat.Trip = anew || cat.Out is null ? trip : null;
    }

    internal void Draw(double ticks)
    {
        _shown.Clear();
        Drawn?.Clear();
        var plans = PlansPerFrame;
        foreach (var cat in _cats)
        {
            var seen = Everywhere || Visible && ViewDetail.Sees(cat.Centre.X, cat.Centre.Y, Reach);
            Plan(cat, ticks, seen, ref plans);
            if (!seen && cat.Trip is not { Woken: null })
            {
                // Out of view nothing but the sleep counts.
                cat.Out = null;
                continue;
            }
            var now = cat.Trip is { } trip ? FieldCats.At(trip, ticks) : null;
            if (now is { Sleep: >= 1 } && cat.Trip!.Woken is null)
            {
                cat.Trip.Listen(Sim, cat.Workers ??= FieldCats.Neighbours(Sim, cat.Trip, _workplaces));
                now = FieldCats.At(cat.Trip, ticks);
            }
            var before = cat.Out;
            cat.Out = now is { } m ? new Vector3((float)m.X, _heights.HeightAt((float)m.X, (float)m.Y) + 0.03f, (float)m.Y) : null;
            if (!seen) continue;
            // A cat that is there with a larger presence was only out of view.
            if (before is null && now is { Presence: < 0.7 } || before is not null && now is null) Puffs?.Add((before ?? cat.Out)!.Value, 0.6f);
            if (now is not { } here) continue;
            Pose(cat.Animal, here);
            _shown.Add(cat.Animal);
            Drawn?.Add((new Transform3D(new Basis(Vector3.Up, cat.Animal.Yaw), cat.Out!.Value), cat.Animal.Curl, cat.Animal.Sit));
        }
        _shown.AddRange(Shown);
        if (_shown.Count == 0 && !_drawn) return;
        _drawn = _shown.Count > 0;
        _batch.Begin(Species.Cat, _shown.Count);
        foreach (var a in _shown) _batch.Put(Species.Cat, a);
        _batch.End();
    }

    /// <summary>The pose follows only from the moment: right while paused, at every speed and after loading.</summary>
    internal static void Pose(Animal a, in CatMoment now)
    {
        a.At = new Vector2((float)now.X, (float)now.Y);
        a.Yaw = (float)now.Yaw;
        a.Gait = (float)now.Walked * Stride / a.Size;
        a.Swing = Mathf.SmoothStep(0.02f, 0.20f, (float)now.Speed);
        a.Age = (float)now.Seconds;
        a.Sit = (float)now.Sit;
        // First it lies down, then it curls up.
        a.Lie = Mathf.SmoothStep(0f, 0.6f, (float)now.Sleep);
        a.Curl = Mathf.SmoothStep(0.5f, 1f, (float)now.Sleep);
        a.Grown = Mathf.Max(0.02f, Doorstep.Pose((float)now.Presence, 0f).Scale.Y);
    }
}

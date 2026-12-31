using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-163: two to four deer or wild boar at the edge of a wood. They graze until somebody comes close, flee into the wood and
/// come back later somewhere else. Presentation only: who belongs to a group and how they look follows from the map and is the same for
/// every client, where they walk and who was shot is not.</summary>
internal sealed class WildGroup
{
    public enum Mood { Away, Here, Alarmed, Fleeing }

    /// <summary>Somebody this close makes them flee.</summary>
    public const float Shyness = 4f;
    /// <summary>A shot is heard this far.</summary>
    public const float Earshot = 7f;
    /// <summary>Seconds between two animals shot in one group.</summary>
    public const float RestSeconds = 180f;
    /// <summary>A group never has fewer adults than this because of a hunter.</summary>
    public const int KeptAdults = 2;
    private const float Roam = 2.4f;

    private readonly WildGround _ground;
    private readonly Random _random;
    private readonly int _x, _y, _size, _young;
    private readonly bool _buck;
    /// <summary>Numbers of the animals that were shot, and the seconds until another one takes their place.</summary>
    private readonly Dictionary<int, float> _missing = [];
    private float _timer, _wander, _panic, _rest, _lured;
    private Vector2 _threat;

    public Species Species { get; }
    public List<Animal> Animals { get; } = [];
    /// <summary>Lies where it was shot until the hunter takes it along.</summary>
    public Animal? Carcass { get; private set; }
    /// <summary>The animal a hunter is after. It has left the others (<see cref="Animals"/>) and does not notice when they flee.</summary>
    public Animal? Quarry { get; private set; }
    public Mood State { get; private set; } = Mood.Away;
    /// <summary>Middle of the place where they graze, before the first time the tile they belong to.</summary>
    public Vector2 Home { get; private set; }
    public int Size => _size;
    public int Missing => _missing.Count;
    public float Rest => _rest;

    public WildGroup(WildGround ground, int x, int y)
    {
        (_ground, _x, _y) = (ground, x, y);
        _random = new Random(y * 7919 + x);
        Home = new Vector2(x + 0.5f, y + 0.5f);
        Species = Look(0, 0) < 0.7f ? Species.Deer : Species.Boar;
        var size = Look(0, 1);
        _size = size < 0.25f ? 2 : size < 0.60f ? 3 : 4;
        _young = _size == 2 ? 0 : Species == Species.Deer ? Look(0, 2) < 0.45f ? 1 : 0 : Look(0, 2) < 0.5f ? _size - 2 : 0;
        _buck = Look(0, 3) < 0.6f;
    }

    private float Look(int number, int salt) => TerrainHeights.Hash01(_x, _y, 700 + number * 16 + salt);
    private float Next(float from, float to) => from + (to - from) * _random.NextSingle();

    private Animal Create(int number)
    {
        var young = number >= _size - _young;
        return new Animal
        {
            Number = number,
            Young = young,
            Coat = Species == Species.Boar ? young ? AnimalModels.Piglet : AnimalModels.Sow
                : young ? AnimalModels.Fawn : number == 0 && _buck ? AnimalModels.Buck : AnimalModels.Hind,
            Tint = Colors.White.Darkened(0.14f * Look(number, 4)),
            Size = 1.15f * (young ? 0.60f : 1f) * (0.94f + 0.12f * Look(number, 5)),
        };
    }

    // ---------------------------------------------------------------- coming and going

    /// <summary>Lets them appear at a quiet edge: they step out of the wood, or stand there already (<paramref name="unseen"/>).</summary>
    public void Come(bool unseen, IReadOnlyList<Vector2> people)
    {
        // No quiet place: in a grown town that does not change soon, and the search costs time.
        _timer = Next(60f, 120f);
        if (_ground.Edge(Home, Home.DistanceTo(new Vector2(_x + 0.5f, _y + 0.5f)) > 14f ? 26f : 20f, _random) is not { } home) return;
        _timer = Next(10f, 20f);
        foreach (var p in people) if (p.DistanceTo(home) < Shyness + Roam + 2f) return;
        Home = home;
        State = Mood.Here;
        _wander = Next(25f, 60f);
        for (var number = 0; number < _size; number++) if (!_missing.ContainsKey(number) && number != Quarry?.Number) Join(number, unseen);
        if (Animals.Count == 0) State = Mood.Away;
    }

    private void Join(int number, bool unseen)
    {
        var a = Create(number);
        a.Age = Next(0f, 60f);
        if (unseen)
        {
            if (Place(Home) is not { } at) return;
            (a.At, a.Yaw) = (at, Next(-Mathf.Pi, Mathf.Pi));
            Idle(a);
            a.Wait *= _random.NextSingle();
            a.Ease(10f);
        }
        else
        {
            var way = _ground.Route(Home, 9f, (x, y) => _ground.Wood(x, y) ? (_ground.Deep(x, y) ? 40f : 20f) - Home.DistanceTo(new Vector2(x + 0.5f, y + 0.5f)) + Next(0f, 4f) : 0f);
            if (way is null) return;
            way.Reverse();
            a.At = way[0];
            way.RemoveAt(0);
            a.Path.AddRange(way);
            a.Path.Add(Place(Home) ?? Home);
            var first = a.Path[0] - a.At;
            a.Yaw = Mathf.Atan2(first.X, first.Y);
            (a.Pose, a.Grown) = (Pose.Walk, 0.02f);
        }
        Animals.Add(a);
    }

    /// <summary>Somebody is close: heads up, then away.</summary>
    public void Alarm(Vector2 threat)
    {
        if (State != Mood.Here) return;
        (State, _threat, _panic) = (Mood.Alarmed, threat, Next(0.4f, 0.8f));
        foreach (var a in Animals)
        {
            a.Path.Clear();
            (a.Pose, a.Hurry) = (Pose.Look, false);
        }
    }

    public void Flee(Vector2 threat)
    {
        if (State is Mood.Away or Mood.Fleeing) return;
        (State, _threat, _panic) = (Mood.Fleeing, threat, 12f);
        foreach (var a in Animals) Run(a, threat);
    }

    private void Run(Animal a, Vector2 threat)
    {
        float Cover(int x, int y)
        {
            if (!_ground.Wood(x, y)) return 0f;
            var p = new Vector2(x + 0.5f, y + 0.5f);
            return (_ground.Deep(x, y) ? 30f : 10f) + Math.Min(p.DistanceTo(threat), 12f) - 0.5f * p.DistanceTo(a.At) + Next(0f, 1.5f);
        }
        a.Path.Clear();
        a.Path.AddRange(_ground.Route(a.At, 11f, Cover, (threat, 1.6f)) ?? _ground.Route(a.At, 11f, Cover) ?? [a.At]);
        (a.Pose, a.Hurry, a.Leaving, a.Held) = (Pose.Walk, true, true, false);
    }

    private void Vanish()
    {
        State = Mood.Away;
        _timer = Next(40f, 90f);
        Animals.Clear();
    }

    /// <summary>After something was built, planted or removed: leaves a place that is no longer quiet.</summary>
    public void CheckLand()
    {
        if (Quarry is { } q && !_ground.Open(q.Path.Count > 0 ? q.Path[^1] : q.At)) Release();
        if (State != Mood.Here) return;
        var noise = _ground.Noise(Home);
        if (noise is not null || !_ground.Open(Home) || Animals.Exists(a => !_ground.Open(a.At))) Flee(noise ?? Home);
        else
            foreach (var a in Animals)
            {
                var from = a.At;
                foreach (var to in a.Path)
                {
                    if (!_ground.Straight(from, to, 0f)) { a.Path.Clear(); break; }
                    from = to;
                }
            }
    }

    // ---------------------------------------------------------------- hunting

    public int Adults { get { var n = 0; foreach (var a in Animals) if (!a.Young) n++; return n; } }
    public bool CanHunt => State == Mood.Here && Quarry is null && Carcass is null && _rest <= 0f && Adults > KeptAdults;

    /// <summary>One adult walks to a place in front of the hunter. False if there is none.</summary>
    public bool Lure(Vector2 stand)
    {
        Animal? pick = null;
        foreach (var a in Animals)
            if (!a.Young && a.Grown >= 1f && (pick is null || a.At.DistanceSquaredTo(stand) < pick.At.DistanceSquaredTo(stand))) pick = a;
        var way = pick is null ? null : _ground.Route(pick.At, 22f, (x, y) =>
        {
            var spot = new Vector2(x + 0.5f, y + 0.5f);
            var d = spot.DistanceTo(stand);
            // Many hunters stand in the wood or squeezed in between houses: then a gap between the trunks right in front of them has to do.
            return d is < 0.9f or > 3.1f || !_ground.Sight(stand, _ground.Spot(x, y)) ? 0f : (_ground.Wood(x, y) ? 5f : 10f) - Math.Abs(d - 2.1f);
        }, (stand, 0.8f));
        if (way is null) return false;
        Quarry = pick;
        Animals.Remove(pick!);
        pick!.Path.Clear();
        pick.Path.AddRange(way);
        (pick.Pose, pick.Held) = (Pose.Walk, true);
        var (length, last) = (0f, pick.At);
        foreach (var p in way) { length += p.DistanceTo(last); last = p; }
        // The hunter needs about this long to his place and until he has aimed.
        _lured = Mathf.Clamp(length / 7f, 1.0f, 2.2f);
        return true;
    }

    /// <summary>The hunter went home without a shot.</summary>
    public void Release()
    {
        if (Quarry is not { } a) return;
        (a.Held, a.Wait, Quarry) = (false, 1f, null);
        Animals.Add(a);
        if (State == Mood.Here) return;
        // The others are gone: it goes after them.
        if (State == Mood.Away) (State, _panic) = (Mood.Fleeing, 12f);
        Run(a, _threat);
    }

    /// <summary>The quarry falls. The others flee, see <see cref="WildlifeRenderer.Shoot"/>.</summary>
    public void Kill()
    {
        if (Quarry is not { } a) return;
        a.Path.Clear();
        (a.Pose, a.Held, a.Hurry) = (Pose.Look, false, false);
        (Carcass, Quarry, _rest) = (a, null, RestSeconds);
        _missing[a.Number] = Next(120f, 240f);
    }

    public void TakeCarcass() => Carcass = null;

    // ---------------------------------------------------------------- every day

    /// <summary>Free place around a point, rather in the open than below the trees.</summary>
    private Vector2? Place(Vector2 around, Vector2? straightFrom = null)
    {
        for (var i = 0; i < 24; i++)
        {
            var p = around + Vector2.Right.Rotated(Next(0f, Mathf.Tau)) * Roam * Mathf.Sqrt(_random.NextSingle());
            if (!_ground.Open(p) || i < 16 && _ground.Wood(p) || _ground.ToTrunk(p) < 0.24f || !_ground.Straight(straightFrom ?? around, p, 0.09f)) continue;
            var free = true;
            foreach (var a in Animals) free &= p.DistanceTo(a.Path.Count > 0 ? a.Path[^1] : a.At) > 0.55f;
            if (free) return p;
        }
        return null;
    }

    private void Idle(Animal a)
    {
        a.Hurry = false;
        var roll = _random.NextSingle();
        (a.Pose, a.Wait) = roll < 0.60f ? (Pose.Graze, Next(4f, 11f)) : roll < 0.90f ? (Pose.Look, Next(1.5f, 4.5f)) : (Pose.Lie, Next(12f, 26f));
        if (a.Young) a.Wait *= 0.6f;
    }

    private void Decide(Animal a)
    {
        var far = a.At.DistanceTo(Home) > Roam + 0.6f;
        if (far || _random.NextSingle() < 0.45f)
        {
            if (Place(Home, a.At) is { } to) a.Path.Add(to);
            else if (far && _ground.Route(a.At, 18f, (x, y) => 30f - Home.DistanceTo(new Vector2(x + 0.5f, y + 0.5f))) is { } way) a.Path.AddRange(way);
            if (a.Path.Count > 0)
            {
                (a.Pose, a.Hurry) = (Pose.Walk, a.Young && _random.NextSingle() < 0.5f);
                return;
            }
        }
        Idle(a);
    }

    /// <summary>Time passes. Out of view (<paramref name="seen"/> false) only the clocks run, and nobody comes back before the view is
    /// <paramref name="near"/>.</summary>
    public void Advance(float dt, bool seen, bool near, IReadOnlyList<Vector2> people)
    {
        _rest = Math.Max(0f, _rest - dt);
        if (_missing.Count > 0)
            foreach (var number in _missing.Keys.ToArray())
            {
                var left = _missing[number] - dt;
                if (left > 0f || State is Mood.Alarmed or Mood.Fleeing) { _missing[number] = left; continue; }
                _missing.Remove(number);
                if (State == Mood.Here) Join(number, !seen);
            }
        if (Carcass is { } dead)
        {
            dead.Fallen = Math.Min(1f, dead.Fallen + (0.25f + dead.Fallen * 4f) * dt * 2f);
            dead.Ease(dt);
        }
        if (Quarry is { } quarry) Live(quarry, dt);
        if (State == Mood.Away)
        {
            if ((_timer -= dt) <= 0f && near) Come(!seen, people);
            return;
        }
        if (!seen)
        {
            if (State != Mood.Here) Vanish();
            return;
        }
        if (State == Mood.Alarmed && (_panic -= dt) <= 0f) Flee(_threat);
        else if (State == Mood.Fleeing && (Animals.Count == 0 || (_panic -= dt) <= 0f)) { Vanish(); return; }
        else if (State == Mood.Here && (_wander -= dt) <= 0f)
        {
            _wander = Next(25f, 60f);
            if (_ground.Edge(Home, 5f, _random) is { } next) Home = next;
        }
        for (var i = Animals.Count - 1; i >= 0; i--)
        {
            var a = Animals[i];
            Live(a, dt);
            if (a.Leaving && a.Path.Count == 0) Animals.RemoveAt(i);
        }
    }

    private void Live(Animal a, float dt)
    {
        a.Age += dt;
        if (a.Pose == Pose.Walk) Step(a, dt);
        else if (a.Held) a.Pose = Pose.Graze; // suspects nothing
        else if (State == Mood.Alarmed)
        {
            var to = _threat - a.At;
            a.Yaw += Mathf.Clamp(Mathf.AngleDifference(a.Yaw, Mathf.Atan2(to.X, to.Y)), -3f * dt, 3f * dt);
        }
        else if ((a.Wait -= dt) <= 0f) Decide(a);
        a.Ease(dt);
        Animal.Ease(ref a.Gallop, (a.Held ? _lured > 1.6f : State == Mood.Fleeing) && a.Pose == Pose.Walk ? Species == Species.Deer ? 1f : 0.6f : 0f, 8f, dt);
        Animal.Ease(ref a.Alert, State == Mood.Here || a.Held ? 0f : 1f, 12f, dt);
    }

    private void Step(Animal a, float dt)
    {
        if (a.Path.Count == 0)
        {
            if (!a.Leaving) Idle(a);
            return;
        }
        var deer = Species == Species.Deer;
        var flees = State == Mood.Fleeing && !a.Held;
        var speed = flees ? deer ? 2.4f : 1.9f : a.Held ? _lured : (deer ? 0.32f : 0.28f) * (a.Hurry ? 2f : 1f);
        var stride = (deer ? 15f : 34f) * (flees ? 0.55f : 1f);
        var (move, left) = a.Go(a.Path[0], dt, speed, flees ? 9f : a.Held ? 5f : 3f, stride);
        if (left < 0.03f || flees && left < 0.12f && a.Path.Count > 1)
        {
            a.Path.RemoveAt(0);
            return;
        }
        // Goes into the shade of the wood and comes out of it.
        if (a.Leaving && a.Path.Count == 1) a.Grown = Math.Min(a.Grown, Mathf.Clamp(left / 0.8f, 0.02f, 1f));
        else if (a.Grown < 1f && !a.Leaving) a.Grown = Math.Min(1f, a.Grown + move / 0.6f);
    }
}

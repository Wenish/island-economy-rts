using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>One animal of a farm or of the woods. Positions are world tiles (X, Z).</summary>
internal sealed class Animal
{
    /// <summary>Fixed place in the herd. The look follows from it and from the farm, so all clients see the same animals.</summary>
    public required int Number;
    public required int Coat;
    public required Color Tint;
    public required float Size;
    public bool Young, Yard;
    /// <summary>On the way into the barn, gone at the end of <see cref="Path"/>.</summary>
    public bool Leaving;
    public Vector2 At, Spot;
    public float Roam;
    public float Yaw;
    public Pose Pose = Pose.Look;
    /// <summary>Seconds left in the pose.</summary>
    public float Wait;
    public readonly List<Vector2> Path = [];
    public bool Hurry;
    /// <summary>Pasture tile it stands on or walks to (-1 = none). Each tile belongs to one animal.</summary>
    public int Tile = -1;
    // Shown movement, all eased: distance walked as angle, how much the legs swing, head down, lying down, size at the barn.
    public float Gait, Swing, Nod, Lie, Grown = 1f, Age;
    /// <summary>Only game (DD-163): runs in leaps, holds the head still towards a danger, shot and tipped over.</summary>
    public float Gallop, Alert, Fallen;
    /// <summary>Only cats (DD-178): sits on its hind legs, and curled up asleep.</summary>
    public float Sit, Curl;
    /// <summary>Length of the wool, 1 full to 0 shorn (DD-124).</summary>
    public float Wool = 1f;
    /// <summary>Stands still for the shepherd or in front of the hunter.</summary>
    public bool Held;

    /// <summary>Turns towards a point and goes there. <paramref name="stride"/>: how far the legs turn per tile. Returns the way made and
    /// what was left before.</summary>
    public (float Move, float Left) Go(Vector2 goal, float dt, float speed, float turning, float stride)
    {
        var to = goal - At;
        var left = to.Length();
        if (left < 0.03f) return (0f, left);
        var turn = Mathf.AngleDifference(Yaw, Mathf.Atan2(to.X, to.Y));
        Yaw += Mathf.Clamp(turn, -turning * dt, turning * dt);
        // Turn on the spot first, so nobody walks sideways.
        var move = Math.Min(left, speed * dt * Mathf.Clamp(1.4f - Mathf.Abs(turn) * 1.6f, 0f, 1f));
        At += to / left * move;
        Gait += move / Size * stride;
        return (move, left);
    }

    public void Ease(float dt)
    {
        Ease(ref Swing, Pose == Pose.Walk ? 1f : 0f, 9f, dt);
        Ease(ref Nod, Pose == Pose.Graze ? 1f : 0f, 4f, dt);
        Ease(ref Lie, Pose == Pose.Lie ? 1f : 0f, 3f, dt);
    }

    public static void Ease(ref float value, float goal, float rate, float dt) => value += (goal - value) * (1f - Mathf.Exp(-rate * dt));
}

internal enum Pose { Graze, Look, Walk, Lie }

/// <summary>DD-091: the animals of one farm. The better the pasture yield, the more of them are outside. Presentation only: how
/// many there are and how they look is the same for every client, where they walk is not.</summary>
internal sealed partial class Herd
{
    public const int MaxSheep = 6, MaxCows = 4;
    /// <summary>A herd never has more than one animal per this many tiles it can reach.</summary>
    private const int TilesPerAnimal = 4;
    /// <summary>From this yield on one animal of the herd is a lamb or calf.</summary>
    private const double YoungFrom = 0.8;
    private const float Reach = 3.2f;
    /// <summary>Numbers of the animals: adults outside from 0, the young one and those in the yard have their own.</summary>
    private const int YoungNumber = 10, YardNumber = 20;

    private readonly Random _random;
    private readonly HashSet<int> _taken;
    private readonly BuildingModels.Yard _yard;
    private readonly Transform3D _place;
    private readonly BuildingDefinition _def;
    private readonly TilePos _origin;
    private readonly int _w, _h, _width;
    /// <summary>Pasture tiles the animals can walk to → next tile on the way home (-1 = in front of the gate, -2 = beside the farm).</summary>
    private readonly Dictionary<int, int> _way = [];
    private readonly List<int> _tiles = [];
    private int _wanted;
    private bool _wantsYoung, _open;

    public int BuildingId { get; }
    public Species Species => _yard.Species;
    public Vector2 Centre { get; }
    public List<Animal> Animals { get; } = [];
    /// <summary>Animals that should graze outside at the moment.</summary>
    public int Wanted => _wanted;

    public Herd(BuildingState b, BuildingDefinition def, BuildingModels.Yard yard, Transform3D place, HashSet<int> taken, int mapWidth)
    {
        (BuildingId, _def, _yard, _place, _taken, _width, _origin) = (b.Id, def, yard, place, taken, mapWidth, b.Origin);
        _random = new Random(b.Id * 7919 + 17);
        (_w, _h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        Centre = new Vector2(_origin.X + _w / 2f, _origin.Y + _h / 2f);
        HasShepherd = yard.Species == Species.Sheep && def.Recipe?.Outputs.Any(o => o.Resource == "wool") == true;
        _rest = Next(8f, 50f);
    }

    private float Next(float from, float to) => from + (to - from) * _random.NextSingle();
    private int TileAt(Vector2 p) => Mathf.FloorToInt(p.Y) * _width + Mathf.FloorToInt(p.X);
    private Vector2 Middle(int tile) => new(tile % _width + 0.5f, tile / _width + 0.5f);
    private Vector2 World(Vector2 local) { var p = _place * new Vector3(local.X, 0, local.Y); return new Vector2(p.X, p.Z); }
    private float WorldYaw(float yaw) => yaw + _place.Basis.GetEuler().Y;
    public bool OnPasture(Vector2 p) => _way.ContainsKey(TileAt(p));

    // ---------------------------------------------------------------- pasture

    /// <summary>Finds the pasture again after something was built, planted or removed: the tiles that count for the yield and can be
    /// reached from the farm without crossing roads, fields, trees or water.</summary>
    public void FindPasture(GameSimulation sim)
    {
        _way.Clear();
        _tiles.Clear();
        if (_def.NaturalResource is { } need && sim.Content.FindNaturalResource(need.Resource) is { } pasture)
        {
            bool Free(int x, int y) => sim.Grid.IsUsableResourceTile(pasture, _origin, _w, _h, need.Radius, new TilePos(x, y));
            var queue = new Queue<int>();
            void Start(int x, int y, int home)
            {
                if (!Free(x, y) || !_way.TryAdd(y * _width + x, home)) return;
                _tiles.Add(y * _width + x);
                queue.Enqueue(y * _width + x);
                while (queue.TryDequeue(out var tile))
                    foreach (var (dx, dy) in Around)
                    {
                        var (nx, ny) = (tile % _width + dx, tile / _width + dy);
                        if (!Free(nx, ny) || !_way.TryAdd(ny * _width + nx, tile)) continue;
                        _tiles.Add(ny * _width + nx);
                        queue.Enqueue(ny * _width + nx);
                    }
            }
            // First through the gate, then whatever lies behind a road or fence on the other sides.
            var gate = World(_yard.WayIn[0]);
            Start(Mathf.FloorToInt(gate.X), Mathf.FloorToInt(gate.Y), -1);
            for (var x = _origin.X; x < _origin.X + _w; x++) { Start(x, _origin.Y + _h, -2); Start(x, _origin.Y - 1, -2); }
            for (var y = _origin.Y; y < _origin.Y + _h; y++) { Start(_origin.X + _w, y, -2); Start(_origin.X - 1, y, -2); }
        }
        foreach (var a in Animals)
        {
            if (a.Yard) continue;
            Release(a);
            a.Path.Clear();
            if (a.Leaving) GoHome(a);
            else if (OnPasture(a.At)) Settle(a, TileAt(a.At));
            else if (Nearest(a.At) is var tile and >= 0) { Settle(a, tile); Walk(a, Middle(tile), true); }
            else a.Grown = 0;
        }
        Animals.RemoveAll(a => a.Grown <= 0 && !a.Yard);
        CheckShepherd();
    }

    private static readonly (int, int)[] Around = [(0, 1), (1, 0), (0, -1), (-1, 0)];

    private int Nearest(Vector2 p)
    {
        var (best, at) = (float.MaxValue, -1);
        foreach (var tile in _tiles)
            if (!_taken.Contains(tile) && Middle(tile).DistanceSquaredTo(p) is var d && d < best) (best, at) = (d, tile);
        return at;
    }

    private void Settle(Animal a, int tile) { if (_taken.Add(tile)) a.Tile = tile; }
    private void Release(Animal a) { if (a.Tile >= 0) _taken.Remove(a.Tile); a.Tile = -1; }

    public void Clear()
    {
        foreach (var a in Animals) Release(a);
        Animals.Clear();
    }

    // ---------------------------------------------------------------- herd size

    /// <summary>How many animals a farm with this yield has outside.</summary>
    public static int SizeFor(Species species, double yield) =>
        yield <= 0 ? 0 : Math.Max(1, (int)Math.Round((species == Species.Sheep ? MaxSheep : MaxCows) * Math.Min(1, yield), MidpointRounding.AwayFromZero));

    /// <summary>Adjusts the herd to the state of the farm. <paramref name="spread"/>: the animals are out already (start of
    /// a match), otherwise they walk out one after the other.</summary>
    public void Adjust(BuildingState b, bool spread)
    {
        var built = b.Construction == ConstructionState.Completed && !b.IsRuin;
        _open = built && b.Enabled && b.FireTicks <= 0;
        _wanted = _open ? Math.Min(SizeFor(Species, b.Efficiency), (_tiles.Count + TilesPerAnimal - 1) / TilesPerAnimal) : 0;
        _wantsYoung = _wanted > 1 && b.Efficiency >= YoungFrom;
        if (!built) Animals.RemoveAll(a => a.Yard);
        else if (!Animals.Exists(a => a.Yard))
            for (var i = 0; i < _yard.Spots.Length; i++)
            {
                var (at, yaw, roam) = _yard.Spots[i];
                var a = Create(YardNumber + i, false);
                (a.Yard, a.Spot, a.At, a.Roam, a.Yaw) = (true, World(at), World(at), roam, WorldYaw(yaw));
                Idle(a);
                a.Wait *= _random.NextSingle();
                a.Ease(10f);
                Animals.Add(a);
            }
        for (var guard = 0; guard < MaxSheep + 2; guard++)
        {
            int adults = 0, young = 0;
            foreach (var a in Animals)
                if (!a.Yard && !a.Leaving) { if (a.Young) young++; else adults++; }
            var wantsYoung = _wantsYoung ? 1 : 0;
            if (young > wantsYoung) SendHome(true);
            else if (adults > _wanted - wantsYoung) SendHome(false);
            else if (adults < _wanted - wantsYoung) { if (!Add(false, spread) || !spread) return; }
            else if (young < wantsYoung) { if (!Add(true, spread) || !spread) return; }
            else return;
        }
    }

    /// <summary>Fixed random number 0..1 per animal. Farms often have consecutive ids, so the bits are mixed well: otherwise every farm
    /// gets the same brown sheep.</summary>
    private float Look(int number, int salt)
    {
        var h = unchecked((uint)BuildingId * 2654435761u + (uint)number * 40503u + (uint)salt * 97u);
        h = unchecked((h ^ (h >> 16)) * 0x85ebca6bu);
        h = unchecked((h ^ (h >> 13)) * 0xc2b2ae35u);
        return (h ^ (h >> 16)) / (float)uint.MaxValue;
    }

    /// <summary>About every seventh sheep is black.</summary>
    private static int SheepCoat(float look) => look < 0.86f ? 0 : AnimalModels.BlackSheep;

    /// <summary>Mostly brown, light or black and white ones, a plain dark cow is rare.</summary>
    private static int CowCoat(float look) => look switch
    {
        < 0.34f => AnimalModels.BrownCow,
        < 0.56f => AnimalModels.LightCow,
        < 0.76f => AnimalModels.BlackCowWhitePatches,
        < 0.93f => AnimalModels.WhiteCowBlackPatches,
        _ => AnimalModels.DraughtOx,
    };

    /// <summary>The last tint is the rare brown sheep.</summary>
    private static Color SheepTint(float look)
    {
        var tints = ArtStyle.SheepTints;
        return look > 0.92f ? tints[^1] : tints[(int)(look / 0.93f * (tints.Length - 1))];
    }

    private Animal Create(int number, bool young)
    {
        var look = Look(number, 1);
        var sheep = Species == Species.Sheep;
        var coat = sheep ? SheepCoat(look) : CowCoat(look);
        return new Animal
        {
            Number = number,
            Young = young,
            Coat = coat,
            Tint = sheep && coat != AnimalModels.BlackSheep ? SheepTint(Look(number, 3)) : Colors.White,
            Size = 1.15f * (young ? 0.62f : 1f) * (0.94f + 0.12f * Look(number, 2)),
        };
    }

    private bool Add(bool young, bool spread)
    {
        var tile = PickTile(young ? Mother()?.At ?? World(_yard.WayIn[0]) : World(_yard.WayIn[0]), spread ? float.MaxValue : 4f, false);
        if (tile < 0) return false;
        var a = Create(young ? YoungNumber : FreeNumber(), young);
        Settle(a, tile);
        if (spread)
        {
            a.At = Within(tile);
            a.Yaw = Next(-Mathf.Pi, Mathf.Pi);
            Idle(a);
            a.Wait *= _random.NextSingle();
            a.Ease(10f);
        }
        else
        {
            WayHome(tile, a.Path);
            a.Path.Reverse();
            a.At = a.Path[0];
            a.Path.RemoveAt(0);
            a.Path.Add(Within(tile));
            Shorten(a.At, a.Path);
            var first = a.Path[0] - a.At;
            a.Yaw = Mathf.Atan2(first.X, first.Y);
            a.Pose = Pose.Walk;
            a.Grown = 0.05f;
        }
        Animals.Add(a);
        return true;
    }

    /// <summary>Lowest number no adult outside has. Together with <see cref="SendHome"/> a herd of n adults always has the numbers
    /// 0 to n - 1, no matter when they came out. Animals on the way home do not count, that would depend on the frame rate.</summary>
    private int FreeNumber()
    {
        var number = 0;
        while (Animals.Exists(a => a is { Yard: false, Young: false, Leaving: false } && a.Number == number)) number++;
        return number;
    }

    /// <summary>The animal with the highest number goes first.</summary>
    private void SendHome(bool young)
    {
        Animal? last = null;
        foreach (var a in Animals)
            if (!a.Yard && !a.Leaving && a.Young == young && (last is null || a.Number > last.Number)) last = a;
        if (last is not null) GoHome(last);
    }

    private void GoHome(Animal a)
    {
        a.Leaving = true;
        a.Pose = Pose.Walk;
        a.Path.Clear();
        WayHome(TileAt(a.At), a.Path);
        Shorten(a.At, a.Path);
        Release(a);
    }

    /// <summary>Way from a tile over the pasture to the gate and into the barn, or to the wall where no gate is in reach.</summary>
    private void WayHome(int tile, List<Vector2> path)
    {
        var root = -2;
        for (var guard = 0; guard < 400 && _way.TryGetValue(tile, out var next); guard++)
        {
            path.Add(Middle(tile));
            root = next;
            if (next < 0) break;
            tile = next;
        }
        if (root == -1)
            foreach (var p in _yard.WayIn) path.Add(World(p));
        else
        {
            var from = path.Count > 0 ? path[^1] : Middle(tile);
            path.Add(new Vector2(Mathf.Clamp(from.X, _origin.X + 0.05f, _origin.X + _w - 0.05f), Mathf.Clamp(from.Y, _origin.Y + 0.05f, _origin.Y + _h - 0.05f)));
        }
    }

    /// <summary>Leaves out tile centres that can be skipped in a straight line over the pasture, otherwise the animals would walk in
    /// stairs.</summary>
    private void Shorten(Vector2 from, List<Vector2> path)
    {
        for (var i = 0; i < path.Count; from = path[i++])
            while (i + 1 < path.Count && OnPasture(path[i]) && Straight(from, path[i + 1])) path.RemoveAt(i);
    }

    // ---------------------------------------------------------------- behaviour

    private Animal? Mother()
    {
        foreach (var a in Animals) if (a is { Yard: false, Young: false, Leaving: false }) return a;
        return null;
    }

    private Vector2 Within(int tile) => Middle(tile) + new Vector2(Next(-0.2f, 0.2f), Next(-0.2f, 0.2f));

    /// <summary>Free pasture tile near a point, -1 if there is none. <paramref name="straight"/>: the straight way there stays on the
    /// pasture.</summary>
    private int PickTile(Vector2 from, float reach, bool straight)
    {
        if (_tiles.Count == 0) return -1;
        for (var i = 0; i < 14; i++)
        {
            var tile = _tiles[_random.Next(_tiles.Count)];
            var to = Middle(tile);
            if (_taken.Contains(tile) || from.DistanceTo(to) > reach || (straight && !Straight(from, to))) continue;
            return tile;
        }
        return -1;
    }

    private bool Straight(Vector2 from, Vector2 to)
    {
        var steps = Math.Max(1, Mathf.CeilToInt(from.DistanceTo(to) / 0.15f));
        for (var i = 1; i <= steps; i++)
            if (!OnPasture(from.Lerp(to, i / (float)steps))) return false;
        return true;
    }

    private void Walk(Animal a, Vector2 to, bool hurry = false)
    {
        a.Path.Clear();
        a.Path.Add(to);
        (a.Pose, a.Hurry) = (Pose.Walk, hurry);
    }

    private void Idle(Animal a)
    {
        a.Hurry = false;
        var roll = _random.NextSingle();
        (a.Pose, a.Wait) = roll < 0.58f ? (Pose.Graze, Next(4f, 10f)) : roll < 0.90f ? (Pose.Look, Next(1.5f, 4f)) : (Pose.Lie, Next(9f, 20f));
        if (a.Young) a.Wait *= 0.5f;
        if (a.Pose == Pose.Lie && a.Yard && a.Roam <= 0) a.Pose = Pose.Look;
    }

    private void Decide(Animal a)
    {
        if (a.Yard)
        {
            if (a.Roam > 0 && _random.NextSingle() < 0.4f) Walk(a, a.Spot + new Vector2(Next(-a.Roam, a.Roam), Next(-a.Roam, a.Roam)));
            else Idle(a);
            return;
        }
        // The young one keeps to its mother, and sooner than the others.
        var mother = a.Young ? Mother() : null;
        var goal = mother is null ? a.At : mother.Path.Count > 0 ? mother.Path[^1] : mother.At;
        var far = mother is not null && a.At.DistanceTo(goal) > 1.3f;
        if (far || _random.NextSingle() < 0.55f)
        {
            var best = -1;
            for (var i = 0; i < (mother is null ? 1 : 6); i++)
            {
                var tile = PickTile(a.At, far ? 6f : Reach, true);
                if (tile >= 0 && (best < 0 || Middle(tile).DistanceSquaredTo(goal) < Middle(best).DistanceSquaredTo(goal))) best = tile;
            }
            if (best >= 0)
            {
                Release(a);
                Settle(a, best);
                var to = Within(best);
                Walk(a, Straight(a.At, to) ? to : Middle(best), a.Young && _random.NextSingle() < 0.6f);
                return;
            }
        }
        Idle(a);
    }

    public void Advance(float dt)
    {
        for (var i = Animals.Count - 1; i >= 0; i--)
        {
            var a = Animals[i];
            a.Age += dt;
            if (a.Pose == Pose.Walk) Step(a, dt);
            else if (a.Held) a.Pose = Pose.Look;
            else if ((a.Wait -= dt) <= 0) Decide(a);
            a.Ease(dt);
            if (a.Leaving && a.Path.Count == 0) Animals.RemoveAt(i);
        }
        AdvanceShepherd(dt);
    }

    private void Step(Animal a, float dt)
    {
        if (a.Path.Count == 0)
        {
            if (!a.Leaving) Idle(a);
            return;
        }
        var speed = (Species == Species.Sheep ? 0.27f : 0.22f) * (a.Hurry ? 2.2f : a.Leaving ? 1.5f : 1f);
        var (move, left) = a.Go(a.Path[0], dt, speed, 3.2f, Species == Species.Sheep ? 30f : 21f);
        if (left < 0.03f)
        {
            a.Path.RemoveAt(0);
            return;
        }
        // Grows out of the dark gate and shrinks back into it.
        if (a.Leaving && a.Path.Count == 1) a.Grown = Mathf.Clamp(left / 0.28f, 0.05f, 1f);
        else if (a.Grown < 1f) a.Grown = Math.Min(1f, a.Grown + move / 0.28f);
    }
}

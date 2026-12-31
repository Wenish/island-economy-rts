using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Whose clothes and habits somebody has: the five tiers, pirates and natives.</summary>
public enum People { Pioneers, Settlers, Citizens, Merchants, Aristocrats, Pirates, Natives }

public enum Who { Man, Woman, Child, Dog }

/// <summary>What somebody does. <see cref="Walk"/> and everything after it follows a <see cref="StreetWay"/>.</summary>
public enum Pastime
{
    Rest, Whittle, Drink, Pipe, Cigar, Read, News, Watch, Talk, Basket, Rum, Wine, Fan, Dance, Clap, Drum, Weave, Sleep, Ball,
    Walk, Cane, Parasol, Lantern, Hoop, Run, Dog,
}

public enum Seat { None, Ground, Bench, Log, Barrel, Lying }

/// <summary>Hour of the day and whether rain or a storm falls, for a whole slot.</summary>
public readonly record struct StreetMood(double Hour, bool Wet);

/// <summary>One person or dog of a scene. <paramref name="X"/>, <paramref name="Y"/> and the direction (length 1) are its place, or for
/// walkers unused. <paramref name="Behind"/> and <paramref name="Aside"/>: tiles after the first of the group and to its left.
/// <paramref name="Look"/> belongs to the house: the same people come out again.</summary>
public readonly record struct StreetActor(Who Who, Pastime Does, Seat Seat, int Look, ulong Seed, double X, double Y, double DirX, double DirY, double Behind = 0, double Aside = 0);

/// <summary>Where an actor is and how far it is with what it does. <paramref name="Presence"/> is 0 while it is at home and 1 outside,
/// <paramref name="Walked"/> counts tiles, <paramref name="Speed"/> tiles per second, <paramref name="Seconds"/> since it came out,
/// <paramref name="Rested"/> how long it stands (0 while it walks) out of <paramref name="Rest"/>.</summary>
public readonly record struct StreetMoment(double X, double Y, double DirX, double DirY, double Presence, double Walked, double Speed, double Seconds, double Rested, double Rest);

/// <summary>Round trip along the right side of the road and back to the house.</summary>
public sealed class StreetWay
{
    internal readonly record struct Point(double X, double Y, double Way);
    /// <summary>A walk from <paramref name="A"/> to <paramref name="B"/> (tiles) that begins at <paramref name="From"/> seconds.</summary>
    internal readonly record struct Leg(double From, double To, double A, double B, double Speed);

    internal Point[] Points { get; init; } = [];
    internal Leg[] Legs { get; set; } = [];
    public double Length => Points[^1].Way;
}

/// <summary>A few people in front of a house for a part of a slot.</summary>
public sealed class StreetScene
{
    public required int House { get; init; }
    public required People People { get; init; }
    public required long Slot { get; init; }
    public required StreetActor[] Actors { get; init; }
    /// <summary>Seconds from the start of the slot until they come out, and how long they stay.</summary>
    public required double From { get; init; }
    public required double Length { get; init; }
    public StreetWay? Way { get; init; }
    /// <summary>Camp fire in the middle of the group.</summary>
    public (double X, double Y)? Fire { get; init; }
}

/// <summary>DD-165: who passes the time in front of the houses, where, and what they do. A pure function of the match (seed, tick, houses,
/// roads): every client sees the same without a message, also after loading or joining late. The time of a house is cut into slots; the
/// match seed, the house and the number of the slot decide everything in it. Decisions use integer hashes and the four basic operations
/// only, whose results do not depend on the platform. Never ask the camera or the settings of the player here. This file does not use
/// Godot, the test project compiles it too.</summary>
public static class StreetLife
{
    public const double SlotSeconds = 90;
    private const int SlotTicks = (int)SlotSeconds * SimConstants.TicksPerSecond;
    /// <summary>Seconds of coming out and going in.</summary>
    public const double StepSeconds = 0.55;
    /// <summary>Distance of a place from the middle of the tile towards the wall, and of a walker from the middle of the road, where the
    /// carts drive.</summary>
    private const double ToWall = 0.31, RoadSide = 0.30;
    /// <summary>People are out for about this share of their slot.</summary>
    private const double MeanOut = 0.60;
    private const int LeastWay = 3;
    /// <summary>One house in this many has a dog.</summary>
    private const int HousesPerDog = 10;

    private enum Kind { Wall, Talk, Ring, Walk, Tag }

    private readonly record struct Role(Who Who, Pastime Does, Seat Seat = Seat.None);

    private sealed record Cast(int Weight, Kind Kind, params Role[] Roles);

    private static readonly Cast Chat = new(3, Kind.Talk, new Role(Who.Man, Pastime.Talk), new Role(Who.Woman, Pastime.Talk));
    private static readonly Cast Gossip = new(2, Kind.Talk, new Role(Who.Woman, Pastime.Basket), new Role(Who.Woman, Pastime.Talk));

    private static readonly Cast[][] ByDay =
    [
        [ // pioneers
            new(4, Kind.Wall, new Role(Who.Man, Pastime.Rest, Seat.Ground)), new(4, Kind.Wall, new Role(Who.Man, Pastime.Whittle, Seat.Log)),
            new(3, Kind.Wall, new Role(Who.Man, Pastime.Drink, Seat.Log)), new(2, Kind.Wall, new Role(Who.Woman, Pastime.Rest, Seat.Log)), Chat, Gossip,
        ],
        [ // settlers
            new(4, Kind.Wall, new Role(Who.Man, Pastime.Drink, Seat.Bench)), new(4, Kind.Wall, new Role(Who.Man, Pastime.Pipe, Seat.Bench)),
            new(2, Kind.Wall, new Role(Who.Man, Pastime.Drink, Seat.Bench), new Role(Who.Woman, Pastime.Rest, Seat.Bench)), Chat, Gossip,
            new(2, Kind.Walk, new Role(Who.Woman, Pastime.Basket)),
        ],
        [ // citizens
            new(4, Kind.Wall, new Role(Who.Man, Pastime.Read, Seat.Bench)), new(3, Kind.Wall, new Role(Who.Man, Pastime.Pipe)),
            new(2, Kind.Wall, new Role(Who.Woman, Pastime.Read, Seat.Bench)), Chat, new(3, Kind.Walk, new Role(Who.Man, Pastime.Walk), new Role(Who.Woman, Pastime.Walk)),
        ],
        [ // merchants
            new(4, Kind.Wall, new Role(Who.Man, Pastime.Cigar)), new(3, Kind.Wall, new Role(Who.Man, Pastime.News, Seat.Bench)), new(2, Kind.Wall, new Role(Who.Man, Pastime.News)),
            new(2, Kind.Wall, new Role(Who.Man, Pastime.Watch)), new(3, Kind.Walk, new Role(Who.Man, Pastime.Cane)),
            new(3, Kind.Talk, new Role(Who.Man, Pastime.Cigar), new Role(Who.Man, Pastime.Talk)), new(2, Kind.Talk, new Role(Who.Woman, Pastime.Fan), new Role(Who.Man, Pastime.Talk)),
        ],
        [ // aristocrats
            new(4, Kind.Wall, new Role(Who.Man, Pastime.Cigar)), new(4, Kind.Talk, new Role(Who.Man, Pastime.Wine), new Role(Who.Woman, Pastime.Wine)),
            new(2, Kind.Wall, new Role(Who.Woman, Pastime.Fan, Seat.Bench)), new(4, Kind.Walk, new Role(Who.Man, Pastime.Cane), new Role(Who.Woman, Pastime.Parasol)),
            new(2, Kind.Walk, new Role(Who.Woman, Pastime.Parasol)),
        ],
        [ // pirates
            new(4, Kind.Wall, new Role(Who.Man, Pastime.Rum, Seat.Barrel)), new(3, Kind.Talk, new Role(Who.Man, Pastime.Rum), new Role(Who.Woman, Pastime.Rum)),
            new(3, Kind.Ring, new Role(Who.Man, Pastime.Dance), new Role(Who.Man, Pastime.Clap)), new(3, Kind.Wall, new Role(Who.Man, Pastime.Sleep, Seat.Lying)),
            new(2, Kind.Wall, new Role(Who.Woman, Pastime.Pipe, Seat.Barrel)),
        ],
        [ // natives
            new(4, Kind.Ring, new Role(Who.Man, Pastime.Rest, Seat.Ground), new Role(Who.Woman, Pastime.Rest, Seat.Ground)),
            new(3, Kind.Ring, new Role(Who.Man, Pastime.Drum, Seat.Ground), new Role(Who.Man, Pastime.Dance), new Role(Who.Woman, Pastime.Dance)),
            new(3, Kind.Wall, new Role(Who.Woman, Pastime.Weave, Seat.Ground)), Chat,
        ],
    ];

    private static readonly Cast NightWalk = new(3, Kind.Walk, new Role(Who.Man, Pastime.Lantern));
    private static readonly Cast[] NightPipe = [NightWalk, new(3, Kind.Wall, new Role(Who.Man, Pastime.Pipe, Seat.Bench))];
    private static readonly Cast[] NightCigar = [NightWalk, new(3, Kind.Wall, new Role(Who.Man, Pastime.Cigar))];

    private static readonly Cast[] Games =
    [
        new(4, Kind.Talk, new Role(Who.Child, Pastime.Ball), new Role(Who.Child, Pastime.Ball)), new(3, Kind.Walk, new Role(Who.Child, Pastime.Hoop)),
        new(4, Kind.Tag, new Role(Who.Child, Pastime.Run), new Role(Who.Child, Pastime.Run)),
    ];

    private static readonly Cast Dog = new(1, Kind.Tag, new Role(Who.Dog, Pastime.Dog));
    private static readonly Cast ChasedDog = new(1, Kind.Tag, new Role(Who.Dog, Pastime.Dog), new Role(Who.Child, Pastime.Run));

    // ---------------------------------------------------------------- when

    /// <summary>Number of the slot of a house at a moment (ticks since the start of the match, with fractions). Every house changes at
    /// another time.</summary>
    public static long SlotAt(int house, double ticks) => (long)Math.Floor((ticks + Shift(house)) / SlotTicks);

    /// <summary>Tick at which a slot begins.</summary>
    public static double StartOf(int house, long slot) => (double)slot * SlotTicks - Shift(house);

    private static int Shift(int house) => (int)(Mix((uint)house ^ 0x534C4F54UL) % SlotTicks);

    /// <summary>Time of day and weather of a slot by the clock of the match.</summary>
    public static StreetMood MoodOf(ulong seed, int house, long slot)
    {
        var from = AtmosphereSchedule.MinutesAt(StartOf(house, slot));
        var to = from + SlotSeconds / 60;
        return new StreetMood(AtmosphereSchedule.HourAt((from + to) / 2), AtmosphereSchedule.RainWithin(seed, from, to) || AtmosphereSchedule.StormWithin(seed, from, to));
    }

    /// <summary>How many scenes there are per house, by the hour.</summary>
    private static readonly (double Hour, double Share)[] Bustle =
        [(5, 0.010), (7, 0.045), (9, 0.095), (16, 0.100), (17.5, 0.125), (19.5, 0.125), (21.5, 0.030), (23, 0.010), (29, 0.010)];

    /// <summary>Scenes per house at this moment.</summary>
    public static double Share(People people, in StreetMood mood)
    {
        var hour = mood.Hour < Bustle[0].Hour ? mood.Hour + 24 : mood.Hour;
        var share = Bustle[^1].Share;
        for (var i = 1; i < Bustle.Length; i++)
        {
            if (hour > Bustle[i].Hour) continue;
            var ((h0, s0), (h1, s1)) = (Bustle[i - 1], Bustle[i]);
            share = s0 + (s1 - s0) * (hour - h0) / (h1 - h0);
            break;
        }
        // Their settlements are small, and the nights at the fire are long.
        if (people == People.Pirates) share = Math.Max(share * 2.5, 0.15);
        if (people == People.Natives) share = Math.Max(share * 2.5, 0.08);
        return mood.Wet ? share * 0.08 : share;
    }

    private static bool IsDark(double hour) => hour is >= 21 or < 5.5;
    private static bool IsPlayTime(double hour) => hour is >= 8 and < 19.5;

    // ---------------------------------------------------------------- who and where

    public static People? PeopleOf(string tier) => tier switch
    {
        "pioneers" => People.Pioneers, "settlers" => People.Settlers, "citizens" => People.Citizens, "merchants" => People.Merchants,
        "aristocrats" => People.Aristocrats, "pirates" => People.Pirates, "natives" => People.Natives, _ => null,
    };

    /// <summary>Somebody lives here who would go outside: no fire, plague, ruin or scaffold.</summary>
    public static bool IsHome(BuildingState b) =>
        b is { Construction: ConstructionState.Completed, IsRuin: false, FireTicks: 0, Residence: { Residents: > 0, PlagueTicks: 0 } };

    public static bool HasDog(int house) => Mix((uint)house ^ 0x444F47UL) % HousesPerDog == 0;

    /// <summary>The scene in front of a house in a slot, null if nobody is out. <paramref name="dog"/> asks for the dog of the house, which
    /// comes and goes on its own.</summary>
    public static StreetScene? Find(GameSimulation sim, BuildingState b, long slot, in StreetMood mood, bool dog = false)
    {
        if (!IsHome(b) || PeopleOf(b.Residence!.TierId) is not { } people || dog && !HasDog(b.Id)) return null;
        var seed = Mix(Mix(sim.State.Match.Seed ^ (uint)b.Id) ^ (ulong)slot * 2 ^ (dog ? 1UL : 0UL));
        Cast cast;
        if (dog)
        {
            if (Unit(seed, 0) >= (mood.Wet ? 0.0 : IsDark(mood.Hour) ? 0.12 : 0.25) / MeanOut) return null;
            cast = IsPlayTime(mood.Hour) && people != People.Pirates && Unit(seed, 1) < 0.4 ? ChasedDog : Dog;
        }
        else
        {
            if (Unit(seed, 0) >= Share(people, mood) / MeanOut) return null;
            cast = Pick(seed, people, mood);
        }
        return Stage(sim, b, people, slot, seed, cast) ?? (cast.Kind is Kind.Walk or Kind.Tag && !dog ? Stage(sim, b, people, slot, seed, cast.Roles[0].Who == Who.Child ? Games[0] : Chat) : null);
    }

    private static Cast Pick(ulong seed, People people, in StreetMood mood)
    {
        var casts = IsDark(mood.Hour) && people < People.Pirates ? people < People.Merchants ? NightPipe : NightCigar
            : IsPlayTime(mood.Hour) && !mood.Wet && people != People.Pirates && Unit(seed, 1) < 0.28 ? Games : ByDay[(int)people];
        var left = (int)(Mix(seed + 2) % (ulong)casts.Sum(c => c.Weight));
        foreach (var c in casts)
            if ((left -= c.Weight) < 0) return c;
        return casts[^1];
    }

    /// <summary>Ground where somebody may stand: a road, or grass without field, tree and building. No bridge and no beach.</summary>
    public static bool IsOpen(GameSimulation sim, TilePos p)
    {
        if (!sim.Map.InBounds(p) || sim.Grid.BuildingAt(p) != 0) return false;
        var i = sim.Map.Index(p);
        var terrain = sim.Map.GetTerrain(i);
        if (!TerrainInfo.IsBuildable(terrain) || terrain == TerrainType.Beach) return false;
        return sim.Grid.HasRoad(i) || sim.Grid.VegetationAt(i) is null && !sim.Grid.HasTree(i);
    }

    /// <summary>The first open tile at the walls, in an order that belongs to the scene: something built elsewhere changes nothing. Three
    /// times out of four the two sides come first that are not hidden behind the house in the usual view.</summary>
    private static (TilePos At, int WallX, int WallY)? Doorway(GameSimulation sim, BuildingState b, ulong seed, bool free)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        var places = new (TilePos At, int WallX, int WallY)[2 * (w + h)];
        var n = 0;
        for (var y = 0; y < h; y++) places[n++] = (b.Origin.Offset(w, y), -1, 0);
        for (var x = 0; x < w; x++) places[n++] = (b.Origin.Offset(x, h), 0, -1);
        for (var y = 0; y < h; y++) places[n++] = (b.Origin.Offset(-1, y), 1, 0);
        for (var x = 0; x < w; x++) places[n++] = (b.Origin.Offset(x, -1), 0, 1);
        var start = (int)(Mix(seed + 3) % (ulong)n);
        (TilePos, int, int)? road = null;
        for (var pass = Unit(seed, 4) < 0.75 ? 0 : 1; pass < 2; pass++)
            for (var i = 0; i < n; i++)
            {
                var at = (start + i) % n;
                if (pass == 0 && at >= n / 2 || !IsOpen(sim, places[at].At)) continue;
                if (!free || !sim.Grid.HasRoad(places[at].At)) return places[at];
                road ??= places[at];
            }
        return road;
    }

    private static StreetScene? Stage(GameSimulation sim, BuildingState b, People people, long slot, ulong seed, Cast cast)
    {
        if (Doorway(sim, b, seed, cast.Kind == Kind.Ring) is not { } door) return null;
        var actors = new StreetActor[cast.Roles.Length];
        if (cast.Kind is Kind.Walk or Kind.Tag)
        {
            if (Route(sim, door, seed, cast.Roles[0].Does == Pastime.Run) is not { } way) return null;
            var length = Walk(way, seed, cast);
            for (var i = 0; i < actors.Length; i++)
                actors[i] = Actor(i, 0, 0, 0, 1) with { Behind = cast.Kind == Kind.Tag ? i * 0.75 : 0, Aside = cast.Kind == Kind.Walk ? i * 0.21 : 0 };
            return new StreetScene { House = b.Id, People = people, Slot = slot, Actors = actors, From = (SlotSeconds - length) * Unit(seed, 5), Length = length, Way = way };
        }
        // Out of the wall and along it.
        var (outX, outY) = (-door.WallX, -door.WallY);
        var (alongX, alongY) = (outY, outX);
        var side = Unit(seed, 6) < 0.5 ? 1 : -1;
        var open = cast.Kind == Kind.Ring && !sim.Grid.HasRoad(door.At);
        var ball = cast.Roles[0].Does == Pastime.Ball;
        var shift = actors.Length > 1 ? 0 : 0.4 * (Unit(seed, 7) - 0.5);
        var depth = open ? 0.02 : ToWall;
        var x = door.At.X + 0.5 - outX * depth + alongX * shift;
        var y = door.At.Y + 0.5 - outY * depth + alongY * shift;
        for (var i = 0; i < actors.Length; i++)
        {
            // First to one side, second to the other, a third one ahead.
            var a = i == 0 ? side : i == 1 ? -side : 0;
            var (reach, ahead) = cast.Kind switch
            {
                Kind.Ring => (0.27, i == 2 ? 0.30 : 0),
                Kind.Talk => (ball ? 0.36 : 0.15, 0),
                _ => (actors.Length > 1 ? 0.105 : 0, 0.0),
            };
            var (dx, dy) = cast.Kind switch
            {
                Kind.Wall => ((double)outX, (double)outY),
                Kind.Ring => Unit2(-a * alongX * reach - outX * ahead, -a * alongY * reach - outY * ahead),
                _ => Unit2(-a * alongX + outX * (ball ? 0 : 0.55), -a * alongY + outY * (ball ? 0 : 0.55)),
            };
            actors[i] = Actor(i, x + a * alongX * reach + outX * ahead, y + a * alongY * reach + outY * ahead, dx, dy);
        }
        var stay = 58 + 16 * Unit(seed, 8);
        return new StreetScene
        {
            House = b.Id, People = people, Slot = slot, Actors = actors, From = (SlotSeconds - stay) * Unit(seed, 5), Length = stay,
            Fire = people == People.Natives && open ? (x, y) : null,
        };

        StreetActor Actor(int i, double px, double py, double dirX, double dirY)
        {
            var role = cast.Roles[i];
            // Children play in pairs and must not look alike, everybody else belongs to the house.
            var look = role.Who == Who.Child ? i : (int)(Mix((uint)b.Id * 8UL + (ulong)role.Who) >> 8 & 0xFF) + i;
            return new StreetActor(role.Who, role.Does, role.Seat, look, Mix(seed + 100 + (ulong)i), px, py, dirX, dirY);
        }
    }

    private static (double X, double Y) Unit2(double x, double y)
    {
        var length = Math.Sqrt(x * x + y * y);
        return length < 1e-6 ? (0, 1) : (x / length, y / length);
    }

    // ---------------------------------------------------------------- ways

    /// <summary>Along the road, at every crossing in the direction the scene chooses, and back on the other side. Walkers keep to the
    /// right, so they do not meet the carts in the middle.</summary>
    private static StreetWay? Route(GameSimulation sim, (TilePos At, int WallX, int WallY) door, ulong seed, bool game)
    {
        var road = sim.Grid.HasRoad(door.At);
        var wanted = game ? 3 + (int)(Mix(seed + 9) % 4) : 5 + (int)(Mix(seed + 9) % 8);
        var tiles = new List<TilePos>(wanted + 1) { door.At };
        var steps = new List<(int X, int Y)>(wanted);
        Span<(int X, int Y)> open = stackalloc (int, int)[4];
        while (steps.Count < wanted)
        {
            var count = 0;
            for (var d = 0; d < 4; d++)
            {
                var (dx, dy) = d switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
                var next = tiles[^1].Offset(dx, dy);
                if (IsOpen(sim, next) && sim.Grid.HasRoad(next) == road && !tiles.Contains(next)) open[count++] = (dx, dy);
            }
            if (count == 0) break;
            var step = open[(int)(Mix(seed + 200 + (ulong)steps.Count) % (ulong)count)];
            steps.Add(step);
            tiles.Add(tiles[^1].Offset(step.X, step.Y));
        }
        if (steps.Count < LeastWay) return null;

        var points = new List<StreetWay.Point>(2 * tiles.Count + 2);
        void Add(double x, double y)
        {
            var way = 0.0;
            if (points.Count > 0)
            {
                var (dx, dy) = (x - points[^1].X, y - points[^1].Y);
                var step = Math.Sqrt(dx * dx + dy * dy);
                if (step < 1e-6) return;
                way = points[^1].Way + step;
            }
            points.Add(new StreetWay.Point(x, y, way));
        }
        // The right side of a direction (x, y) is (-y, x). At a bend both sides count.
        void Pass(TilePos t, (int X, int Y) a, (int X, int Y) b) => Add(
            t.X + 0.5 + RoadSide * (a == b ? -a.Y : -a.Y - b.Y),
            t.Y + 0.5 + RoadSide * (a == b ? a.X : a.X + b.X));
        var (homeX, homeY) = (door.At.X + 0.5 + door.WallX * ToWall, door.At.Y + 0.5 + door.WallY * ToWall);
        var last = steps.Count - 1;
        Add(homeX, homeY);
        // Children run up and down several times.
        for (var laps = game ? 3 : 1; laps > 0; laps--)
        {
            for (var i = 0; i <= last; i++) Pass(tiles[i], steps[Math.Max(0, i - 1)], steps[i]);
            Pass(tiles[^1], steps[last], steps[last]);
            for (var i = last; i >= 0; i--) Pass(tiles[i + 1], Back(steps[Math.Min(last, i + 1)]), Back(steps[i]));
            Pass(tiles[0], Back(steps[0]), Back(steps[0]));
        }
        Add(homeX, homeY);
        return new StreetWay { Points = [.. points] };

        static (int X, int Y) Back((int X, int Y) d) => (-d.X, -d.Y);
    }

    /// <summary>Speed up and slow down for this long.</summary>
    private const double Ramp = 0.4;

    /// <summary>Cuts the way into walks and rests.</summary>
    /// <returns>Seconds until everybody is home.</returns>
    private static double Walk(StreetWay way, ulong seed, Cast cast)
    {
        var lead = cast.Roles[0].Does;
        var (slow, fast, rests, least, most) = lead switch
        {
            Pastime.Dog => cast.Roles.Length > 1 ? (1.1, 1.4, 4, 1.5, 5.0) : (0.8, 1.8, 5, 2.0, 7.0),
            Pastime.Run => (1.1, 1.35, 5, 1.0, 3.0),
            Pastime.Hoop => (0.9, 1.1, 1, 2.0, 5.0),
            Pastime.Lantern => (0.50, 0.60, 1, 4.0, 10.0),
            _ => (0.45, 0.58, 1, 5.0, 14.0),
        };
        var legs = new StreetWay.Leg[rests + 1];
        var (t, at) = (StepSeconds, 0.0);
        for (var i = 0; i <= rests; i++)
        {
            var to = i == rests ? way.Length : way.Length * (i + 0.7 + 0.6 * Unit(seed, 300 + i)) / (rests + 1);
            var speed = slow + (fast - slow) * Unit(seed, 320 + i);
            var time = (to - at) / speed + Ramp;
            legs[i] = new StreetWay.Leg(t, t + time, at, to, speed);
            t += time;
            at = to;
            if (i < rests) t += least + (most - least) * Unit(seed, 340 + i);
        }
        way.Legs = legs;
        return t + StepSeconds;
    }

    /// <summary>Way and speed at a moment of the walk, seconds of standing and how long that takes.</summary>
    private static (double Way, double Speed, double Rested, double Pause) Along(StreetWay way, double seconds)
    {
        var legs = way.Legs;
        for (var i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            if (seconds < leg.From) return (leg.A, 0, i == 0 ? 0 : seconds - legs[i - 1].To, i == 0 ? 0 : leg.From - legs[i - 1].To);
            if (seconds >= leg.To) continue;
            var (since, left) = (seconds - leg.From, leg.To - seconds);
            if (since < Ramp) return (leg.A + leg.Speed * since * since / (2 * Ramp), leg.Speed * since / Ramp, 0, 0);
            if (left < Ramp) return (leg.B - leg.Speed * left * left / (2 * Ramp), leg.Speed * left / Ramp, 0, 0);
            return (leg.A + leg.Speed * (since - Ramp / 2), leg.Speed, 0, 0);
        }
        return (way.Length, 0, 0, 0);
    }

    private static (double X, double Y) PointAt(StreetWay way, double at)
    {
        var points = way.Points;
        if (at <= 0) return (points[0].X, points[0].Y);
        for (var i = 1; i < points.Length; i++)
        {
            if (at > points[i].Way) continue;
            var (a, b) = (points[i - 1], points[i]);
            var f = (at - a.Way) / (b.Way - a.Way);
            return (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }
        return (points[^1].X, points[^1].Y);
    }

    // ---------------------------------------------------------------- moments

    /// <summary>An actor at a moment (ticks since the start of the match, with fractions), null while it is at home.</summary>
    public static StreetMoment? At(StreetScene scene, int actor, double ticks)
    {
        var seconds = (ticks - StartOf(scene.House, scene.Slot)) / SimConstants.TicksPerSecond - scene.From;
        if (seconds <= 0 || seconds >= scene.Length) return null;
        var presence = Math.Min(1, Math.Min(seconds, scene.Length - seconds) / StepSeconds);
        var who = scene.Actors[actor];
        if (scene.Way is not { } way) return new StreetMoment(who.X, who.Y, who.DirX, who.DirY, presence, 0, 0, seconds, seconds, scene.Length);
        var (at, speed, rested, rest) = Along(way, seconds);
        // Everybody starts and ends at the door.
        var behind = Math.Min(1, Math.Min(at, way.Length - at) / 1.5);
        at -= who.Behind * behind;
        // Two points close by round the bends off.
        const double Round = 0.13;
        var (a, b) = (PointAt(way, at - Round), PointAt(way, at + Round));
        var (dx, dy) = Unit2(b.X - a.X, b.Y - a.Y);
        var aside = who.Aside * behind;
        return new StreetMoment((a.X + b.X) / 2 + dy * aside, (a.Y + b.Y) / 2 - dx * aside, dx, dy, presence, at, speed, seconds, rested, rest);
    }

    // ---------------------------------------------------------------- samples

    /// <summary>Every activity of a people once, around the origin and looking to +X +Y, for the art lab and the tests. Walkers go straight on.</summary>
    internal static IEnumerable<StreetScene> Samples(People people)
    {
        var seen = new HashSet<(Who, Pastime, Seat)>();
        var casts = ByDay[(int)people].Concat(people < People.Pirates ? people < People.Merchants ? NightPipe : NightCigar : []);
        if (people != People.Pirates) casts = casts.Concat(Games);
        foreach (var role in casts.Append(Dog).SelectMany(c => c.Roles))
        {
            if (!seen.Add((role.Who, role.Does, role.Seat))) continue;
            var side = Math.Sqrt(0.5);
            var actor = new StreetActor(role.Who, role.Does, role.Seat, seen.Count % 2, Mix((ulong)seen.Count), 0, 0, side, side);
            var way = role.Does < Pastime.Walk ? null : new StreetWay { Points = [new(0, 0, 0), new(200 * side, 200 * side, 200)], Legs = [new(0, 1000, 0, 200, 0)] };
            if (way is not null)
            {
                var speed = role.Does switch { Pastime.Dog => 1.6, Pastime.Run or Pastime.Hoop => 1.2, _ => 0.52 };
                way.Legs = [new(0, 200 / speed + Ramp, 0, 200, speed)];
            }
            yield return new StreetScene { House = seen.Count, People = people, Slot = 0, Actors = [actor], From = 0, Length = 1000, Way = way };
        }
    }

    /// <summary>A group in front of a house for the art lab: the several people of a day who stay in one place, the last one is the ball of
    /// the children.</summary>
    internal static StreetScene? Group(GameSimulation sim, BuildingState b, People people, int number)
    {
        Cast[] groups = [.. ByDay[(int)people].Where(c => c.Roles.Length > 1 && c.Kind != Kind.Walk), Games[0]];
        return Stage(sim, b, people, 0, Mix((uint)b.Id), groups[Math.Min(number, groups.Length - 1)]);
    }

    /// <summary>A sample somewhere else. Walkers are at the place after <paramref name="after"/> seconds.</summary>
    internal static StreetScene Moved(StreetScene scene, double x, double y, double after = 0) => new()
    {
        House = scene.House, People = scene.People, Slot = scene.Slot, From = scene.From, Length = scene.Length, Fire = scene.Fire,
        Actors = [.. scene.Actors.Select(a => a with { X = a.X + x, Y = a.Y + y })],
        Way = scene.Way is not { } way ? null : Shifted(way, x, y, after),
    };

    private static StreetWay Shifted(StreetWay way, double x, double y, double after)
    {
        var at = PointAt(way, Along(way, after).Way);
        return new StreetWay { Points = [.. way.Points.Select(p => new StreetWay.Point(p.X + x - at.X, p.Y + y - at.Y, p.Way))], Legs = way.Legs };
    }

    // ---------------------------------------------------------------- dice

    /// <summary>Random share 0..1 for one question about a seed.</summary>
    public static double Unit(ulong seed, int question) => (Mix(seed + (ulong)(uint)question * 0xD1B54A32D192ED03UL) >> 11) * (1.0 / (1UL << 53));

    /// <summary>SplitMix64: the same numbers on every platform.</summary>
    public static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}

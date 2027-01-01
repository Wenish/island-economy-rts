using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

public enum Legend { Bigfoot, SeaMonster }

/// <summary>One appearance: when, and the way it takes. The first <see cref="Lead"/> tiles of the way are for a long body that follows.</summary>
public sealed class LegendSighting
{
    internal readonly record struct Point(double X, double Y, double Way);

    public required Legend Who { get; init; }
    public required long Slot { get; init; }
    public required ulong Seed { get; init; }
    /// <summary>Ticks since the start of the match.</summary>
    public required double From { get; init; }
    public required double Seconds { get; init; }
    /// <summary>Tiles per second.</summary>
    public required double Speed { get; init; }
    public required double Lead { get; init; }
    internal Point[] Points { get; init; } = [];
    /// <summary>Wood tiles on the way of Bigfoot.</summary>
    public required TilePos[] Tiles { get; init; }
    public double To => From + Seconds * SimConstants.TicksPerSecond;
}

/// <summary>Place and direction (length 1) at a moment. <paramref name="Presence"/> is 0 while hidden and 1 fully out,
/// <paramref name="Walked"/> counts tiles, <paramref name="Seconds"/> since it came out.</summary>
public readonly record struct LegendMoment(double X, double Y, double DirX, double DirY, double Presence, double Walked, double Seconds);

/// <summary>DD-171: when and where Bigfoot walks through the woods and the monster swims in the sea. Time is cut into slots of one day; each
/// has one sighting of each of the two. When and where follows from the match seed, the number of the slot and the fixed map alone, so every
/// client sees the same without a message, also after loading or joining late, and nobody jumps when the land changes. Decisions use integer
/// hashes, the four basic operations and square roots only, whose results do not depend on the platform. Never ask the camera or the
/// settings of the player here. This file does not use Godot, the test project compiles it too.</summary>
/// <param name="trunk">Place of the first (0) and second (1) tree of a wood tile, which Bigfoot walks round.</param>
public sealed class LegendSightings(TileMap map, ulong seed, Func<int, int, int, (double X, double Y)>? trunk = null)
{
    public const double SlotTicks = AtmosphereSchedule.DayMinutes * AtmosphereSchedule.TicksPerMinute;
    private const double SlotSeconds = SlotTicks / SimConstants.TicksPerSecond;
    public const double ShortestSeconds = 16, LongestSeconds = 24;
    /// <summary>Wood tiles among the 25 around a tile where Bigfoot begins, and around every tile of his way. Maps with small
    /// woods have no such way, there <see cref="DenseLeast"/> has to do.</summary>
    public const int DenseStart = 23, DenseWay = 21, DenseLeast = 15;
    /// <summary>Tiles between the monster and everything that is not open sea.</summary>
    public const int SeaRoom = 2;
    private const int Tries = 600;
    private const double BigfootSpeed = 0.62, MonsterSpeed = 0.55;
    /// <summary>Length of the monster behind its neck.</summary>
    private const double Body = 3.5;

    private static readonly (int X, int Y)[] Compass = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)];

    private readonly (long Slot, LegendSighting? Found)[] _last = [(-1, null), (-1, null)];
    private List<int>? _woods;

    /// <summary>Middles of the densest woods, in the order of the map.</summary>
    private List<int> Woods
    {
        get
        {
            if (_woods is not null) return _woods;
            _woods = [];
            for (var i = 0; i < map.TileCount; i++)
                if (map.GetTerrain(i) == TerrainType.Forest && Trees(i % map.Width, i / map.Width) >= DenseStart) _woods.Add(i);
            return _woods;
        }
    }

    /// <summary>Wood tiles of the map among the 25 around a tile.</summary>
    public int Trees(int x, int y)
    {
        var n = 0;
        for (var dy = -2; dy <= 2; dy++)
        for (var dx = -2; dx <= 2; dx++)
            if (map.InBounds(x + dx, y + dy) && map.GetTerrain(x + dx, y + dy) == TerrainType.Forest) n++;
        return n;
    }

    public static long SlotAt(double ticks) => Math.Max(0, (long)Math.Floor(ticks / SlotTicks));

    /// <summary>The sighting of a slot, null if the map has no place for it.</summary>
    public LegendSighting? Find(Legend who, long slot)
    {
        ref var last = ref _last[(int)who];
        if (last.Slot != slot) last = (slot, Search(who, slot));
        return last.Found;
    }

    /// <summary>The sighting that runs at a moment (ticks since the start of the match), null almost always. Only the present state of the
    /// land is asked beyond that, see <see cref="TakesPlace"/>.</summary>
    public LegendSighting? Current(Legend who, double ticks) => Find(who, SlotAt(ticks)) is { } s && ticks > s.From && ticks < s.To ? s : null;

    /// <summary>False if somebody has built, cleared or planted on the way: then nobody comes. He never looks for another way, or he would
    /// jump when it happens while he walks.</summary>
    public static bool TakesPlace(GameSimulation sim, LegendSighting sighting)
    {
        foreach (var t in sighting.Tiles)
            if (sim.Map.Index(t) is var i && !(sim.Grid.IsFree(i) && sim.Grid.HasTree(i))) return false;
        return true;
    }

    /// <summary>The next sighting that is not over yet, for the debug panel.</summary>
    public LegendSighting? Next(GameSimulation sim, Legend who, double ticks)
    {
        for (var slot = SlotAt(ticks); slot < SlotAt(ticks) + 20; slot++)
            if (Search(who, slot) is { } s && s.To > ticks && TakesPlace(sim, s)) return s;
        return null;
    }

    private LegendSighting? Search(Legend who, long slot)
    {
        var dice = StreetLife.Mix(StreetLife.Mix(seed ^ (who == Legend.Bigfoot ? 0x424947464F4F54UL : 0x4E4553534945UL)) ^ (ulong)slot);
        var seconds = ShortestSeconds + (LongestSeconds - ShortestSeconds) * StreetLife.Unit(dice, 1);
        var speed = who == Legend.Bigfoot ? BigfootSpeed : MonsterSpeed;
        var lead = who == Legend.Bigfoot ? 0 : Body;
        for (var n = 0; n < Tries; n++)
        {
            var roll = StreetLife.Mix(dice + 1000 + (ulong)n);
            var tiles = new List<TilePos>();
            var points = who == Legend.Bigfoot ? Walk(roll, seconds * speed, n < Tries / 2 ? DenseWay : DenseLeast, tiles) : Swim(roll, seconds * speed + lead);
            if (points is null) continue;
            return new LegendSighting
            {
                Who = who, Slot = slot, Seed = dice, Seconds = seconds, Speed = speed, Lead = lead, Points = points, Tiles = [.. tiles],
                From = slot * SlotTicks + (SlotSeconds - seconds) * StreetLife.Unit(dice, 2) * SimConstants.TicksPerSecond,
            };
        }
        return null;
    }

    private static LegendSighting.Point[] Measured(List<(double X, double Y)> line)
    {
        var points = new LegendSighting.Point[line.Count];
        var way = 0.0;
        for (var i = 0; i < points.Length; i++)
        {
            if (i > 0) way += Distance(line[i - 1], line[i]);
            points[i] = new LegendSighting.Point(line[i].X, line[i].Y, way);
        }
        return points;
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------------------------------------------------------------- woods

    /// <summary>Roughly in one direction through the dense wood, where the gaps between the trunks are widest.</summary>
    private LegendSighting.Point[]? Walk(ulong roll, double length, int dense, List<TilePos> tiles)
    {
        if (Woods.Count == 0) return null;
        var start = Woods[(int)(StreetLife.Mix(roll) % (ulong)Woods.Count)];
        var (x, y) = (start % map.Width, start / map.Width);
        var ahead = (int)(StreetLife.Mix(roll + 1) % 8);
        var line = new List<(double X, double Y)> { Gap(x, y) };
        tiles.Add(new TilePos(x, y));
        for (var way = 0.0; way < length;)
        {
            var (best, step) = (-1.0, (X: 0, Y: 0));
            for (var turn = -1; turn <= 1; turn++)
            {
                var d = Compass[(ahead + turn + 8) % 8];
                var (nx, ny) = (x + d.X, y + d.Y);
                if (!map.InBounds(nx, ny) || map.GetTerrain(nx, ny) != TerrainType.Forest || Trees(nx, ny) < dense) continue;
                var score = Room(line[^1], Gap(nx, ny)) + 0.12 * StreetLife.Unit(roll, 10 + tiles.Count * 3 + turn);
                if (score > best) (best, step) = (score, d);
            }
            if (best < 0) return null;
            (x, y) = (x + step.X, y + step.Y);
            tiles.Add(new TilePos(x, y));
            line.Add(Gap(x, y));
            way += Distance(line[^2], line[^1]);
        }
        return Measured(line);
    }

    /// <summary>Distance to the closest trunk, at most 1.</summary>
    private double ToTrunk(double px, double py)
    {
        if (trunk is null) return 1;
        var (tx, ty, best) = ((int)px, (int)py, 1.0);
        for (var y = ty - 1; y <= ty + 1; y++)
        for (var x = tx - 1; x <= tx + 1; x++)
        {
            if (!map.InBounds(x, y) || map.GetTerrain(x, y) != TerrainType.Forest) continue;
            for (var k = 0; k < 2; k++) best = Math.Min(best, Distance(trunk(x, y, k), (px, py)));
        }
        return best;
    }

    /// <summary>Place on a tile with the most room between the trunks.</summary>
    private (double X, double Y) Gap(int x, int y)
    {
        var (best, room) = ((x + 0.5, y + 0.5), ToTrunk(x + 0.5, y + 0.5));
        for (var i = 0; i < 25; i++)
        {
            var p = (X: x + 0.1 + i % 5 * 0.2, Y: y + 0.1 + i / 5 * 0.2);
            if (ToTrunk(p.X, p.Y) is var free && free > room) (best, room) = (p, free);
        }
        return best;
    }

    /// <summary>Smallest distance to a trunk along a line.</summary>
    private double Room((double X, double Y) from, (double X, double Y) to)
    {
        var room = 1.0;
        for (var i = 1; i <= 6; i++) room = Math.Min(room, ToTrunk(from.X + (to.X - from.X) * i / 6, from.Y + (to.Y - from.Y) * i / 6));
        return room;
    }

    // ---------------------------------------------------------------- sea

    /// <summary>A gentle bend through the open sea.</summary>
    private LegendSighting.Point[]? Swim(ulong roll, double length)
    {
        const double Step = 0.5;
        var (x, y) = (map.Width * StreetLife.Unit(roll, 1), map.Height * StreetLife.Unit(roll, 2));
        var (dx, dy) = (StreetLife.Unit(roll, 3) - 0.5, StreetLife.Unit(roll, 4) - 0.5);
        var size = Math.Sqrt(dx * dx + dy * dy);
        if (size < 0.05) return null;
        (dx, dy) = (dx / size, dy / size);
        // Turned by a fixed small angle in every step: sine and cosine of it.
        var sin = 0.09 * (StreetLife.Unit(roll, 5) - 0.5);
        var cos = Math.Sqrt(1 - sin * sin);
        var line = new List<(double X, double Y)>();
        for (var way = 0.0; way < length + Step; way += Step)
        {
            if (!IsOpenSea((int)x, (int)y)) return null;
            line.Add((x, y));
            (x, y) = (x + dx * Step, y + dy * Step);
            (dx, dy) = (dx * cos - dy * sin, dx * sin + dy * cos);
        }
        return Measured(line);
    }

    public bool IsOpenSea(int x, int y)
    {
        for (var dy = -SeaRoom; dy <= SeaRoom; dy++)
        for (var dx = -SeaRoom; dx <= SeaRoom; dx++)
            if (!map.InBounds(x + dx, y + dy) || map.GetTerrain(x + dx, y + dy) != TerrainType.Ocean) return false;
        return true;
    }

    // ---------------------------------------------------------------- moments

    /// <summary>Seconds of coming out and of going.</summary>
    public static double FadeSeconds(Legend who) => who == Legend.Bigfoot ? 1.2 : 3.0;

    /// <summary>Where it is at a moment (ticks since the start of the match, with fractions), or the part of its body
    /// <paramref name="behind"/> tiles behind the front. Null before and after.</summary>
    public static LegendMoment? At(LegendSighting sighting, double ticks, double behind = 0)
    {
        var seconds = (ticks - sighting.From) / SimConstants.TicksPerSecond;
        if (seconds <= 0 || seconds >= sighting.Seconds) return null;
        var presence = Math.Min(1, Math.Min(seconds, sighting.Seconds - seconds) / FadeSeconds(sighting.Who));
        var walked = seconds * sighting.Speed;
        var at = sighting.Lead + walked - behind;
        // Two points close by round the bends off.
        const double Round = 0.35;
        var (a, b) = (PointAt(sighting.Points, at - Round), PointAt(sighting.Points, at + Round));
        var length = Distance(a, b);
        return new LegendMoment((a.X + b.X) / 2, (a.Y + b.Y) / 2, length < 1e-6 ? 0 : (b.X - a.X) / length, length < 1e-6 ? 1 : (b.Y - a.Y) / length, presence, walked, seconds);
    }

    /// <summary>The line goes straight on beyond both ends.</summary>
    private static (double X, double Y) PointAt(LegendSighting.Point[] points, double at)
    {
        var i = 1;
        while (i < points.Length - 1 && at > points[i].Way) i++;
        var (a, b) = (points[i - 1], points[i]);
        var f = (at - a.Way) / (b.Way - a.Way);
        return (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
    }
}

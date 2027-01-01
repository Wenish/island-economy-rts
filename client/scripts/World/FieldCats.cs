using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Where a cat is and what it does. <paramref name="Yaw"/> is 0 towards +Y and grows towards +X. <paramref name="Presence"/> is 0 at
/// home and 1 outside, <paramref name="Walked"/> counts tiles, <paramref name="Speed"/> tiles per second. <paramref name="Sleep"/> goes from 0
/// (on its feet) to 1 (curled up), <paramref name="Sit"/> in the same way.</summary>
public readonly record struct CatMoment(double X, double Y, double Yaw, double Presence, double Walked, double Speed, double Seconds, double Sleep, double Sit);

/// <summary>One way of a cat from its farm over the fields and back, with stops. Times are seconds since it came out.</summary>
public sealed class CatTrip
{
    internal readonly record struct Leg((double X, double Y)[] Points, double Length, double From, double To, double Speed);

    public required int Farm { get; init; }
    public required long Slot { get; init; }
    /// <summary>Seconds from the start of the slot until the cat comes out, and how long it is out if nobody wakes it.</summary>
    public required double From { get; init; }
    public required double Length { get; init; }
    internal Leg[] Legs { get; init; } = [];
    /// <summary>The cat sleeps before the leg with this number.</summary>
    internal int Nap { get; init; }

    /// <summary>Place where it sleeps.</summary>
    public (double X, double Y) Bed => Legs[Nap].Points[0];
    /// <summary>Tick at which somebody woke it, and the seconds of sleep it lost.</summary>
    public (long Tick, double Lost)? Woken { get; private set; }
    /// <summary>Last tick for which <see cref="Listen"/> has looked at the farmers.</summary>
    private long _heard = long.MinValue;

    private double Start => FieldCats.StartOf(Farm, Slot) + From * SimConstants.TicksPerSecond;

    /// <summary>Seconds of the trip at a moment. Sleep that was lost is left out.</summary>
    internal double SecondsAt(double ticks) => (ticks - Start) / SimConstants.TicksPerSecond + (Woken is { } w && ticks >= w.Tick ? w.Lost : 0);

    /// <summary>Same way and same times.</summary>
    public bool Equals(CatTrip? other) => other is not null && (Farm, Slot, From, Length, Nap, Legs.Length) == (other.Farm, other.Slot, other.From, other.Length, other.Nap, other.Legs.Length)
        && Legs.Zip(other.Legs).All(l => l.First.Points.AsSpan().SequenceEqual(l.Second.Points));
    public override bool Equals(object? obj) => Equals(obj as CatTrip);
    public override int GetHashCode() => HashCode.Combine(Farm, Slot);

    /// <summary>Looks for workers who came close to the sleeping cat since the last call. The first one wakes it. The tick follows from the
    /// trips of the workers, not from how often somebody asks. <paramref name="farms"/>: see <see cref="FieldCats.Neighbours"/>.</summary>
    public void Listen(GameSimulation sim, IReadOnlyList<int> farms)
    {
        var now = sim.State.Tick;
        if (Woken is { } before)
        {
            if (before.Tick <= now) return;
            Woken = null; // an older state was loaded
        }
        _heard = Math.Min(_heard, now);
        var asleep = Start + (Legs[Nap - 1].To + FieldCats.FallAsleep) * SimConstants.TicksPerSecond;
        var awake = Start + (Legs[Nap].From - FieldCats.GetUp) * SimConstants.TicksPerSecond;
        var first = Math.Max(_heard + 1, (long)Math.Ceiling(asleep));
        var last = Math.Min(now, (long)Math.Floor(awake));
        _heard = now;
        if (first > last) return;
        var woken = long.MaxValue;
        foreach (var id in farms)
            if (sim.State.Buildings.TryGetValue(id, out var farm) && FieldCats.Passes(sim, farm, Bed, first, Math.Min(last, woken)) is { } tick) woken = Math.Min(woken, tick);
        if (woken != long.MaxValue) Woken = (woken, (awake - woken) / SimConstants.TicksPerSecond);
    }
}

/// <summary>DD-178: the cats of the crop farms. They stroll over the fields of their farm, sit down and sleep at the edge of a field until
/// a farmer comes too close. Like <see cref="StreetLife"/> a pure function of the match (seed, tick, farms, fields), so every client sees the
/// same without a message. Who loads or joins after a cat was woken sees it sleep on, until the slot is over. The growth of the fields must
/// not decide anything: it changes within a slot. Never ask the camera or the settings of the player here. This file does not use Godot, the
/// test project compiles it too.</summary>
public static class FieldCats
{
    public const double SlotSeconds = 200;
    private const int SlotTicks = (int)SlotSeconds * SimConstants.TicksPerSecond;
    /// <summary>One farm in this many has a cat, and it needs this many fields.</summary>
    public const int FarmsPerCat = 6, LeastFields = 4;
    /// <summary>A cat comes out in this share of its slots, by day and by night.</summary>
    private const double ByDay = 0.90, ByNight = 0.40;
    /// <summary>A worker this close wakes a cat: he needs about as long to its bed as it needs to get up.</summary>
    public const double Shyness = 1.5;
    /// <summary>Seconds from the last step until a cat is asleep, and from being woken until its first step.</summary>
    public const double FallAsleep = 2.0, GetUp = 1.5;
    private const double StepSeconds = 0.55, Ramp = 0.5;
    /// <summary>A cat turns on the spot for this long before it goes on.</summary>
    private const double TurnSeconds = 0.6;
    /// <summary>Ways keep this far away from closed tiles.</summary>
    private const double Room = 0.16;

    private static readonly (int X, int Y)[] Sides = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    // ---------------------------------------------------------------- when and who

    public static long SlotAt(int farm, double ticks) => (long)Math.Floor((ticks + Shift(farm)) / SlotTicks);

    /// <summary>Tick at which a slot begins.</summary>
    public static double StartOf(int farm, long slot) => (double)slot * SlotTicks - Shift(farm);

    private static int Shift(int farm) => (int)(StreetLife.Mix((uint)farm ^ 0x43534C4FUL) % SlotTicks);

    /// <summary>Time of day and weather of a slot by the clock of the match.</summary>
    public static StreetMood MoodOf(ulong seed, int farm, long slot)
    {
        var from = AtmosphereSchedule.MinutesAt(StartOf(farm, slot));
        var to = from + SlotSeconds / 60;
        return new StreetMood(AtmosphereSchedule.HourAt((from + to) / 2), AtmosphereSchedule.RainWithin(seed, from, to) || AtmosphereSchedule.StormWithin(seed, from, to));
    }

    public static bool HasCat(int farm) => StreetLife.Mix((uint)farm ^ 0x434154UL) % FarmsPerCat == 0;

    /// <summary>Number that decides the look of the cat of a farm.</summary>
    public static ulong LookOf(int farm) => StreetLife.Mix((uint)farm ^ 0x46555253UL);

    /// <summary>A farm that harvests fields.</summary>
    public static bool IsCropFarm(BuildingDefinition def) => def.Harvest is { Target: HarvestTarget.Field };

    private static bool IsQuiet(BuildingState b) => b is { Construction: ConstructionState.Completed, IsRuin: false, FireTicks: 0 };

    // ---------------------------------------------------------------- where

    private static bool IsField(GameSimulation sim, TilePos p) => sim.Grid.FieldAt(p) is not null && sim.Grid.BuildingAt(p) == 0;

    /// <summary>Ground for a cat: fields, grass and roads.</summary>
    public static bool IsOpen(GameSimulation sim, TilePos p) => IsField(sim, p) || StreetLife.IsOpen(sim, p);

    /// <summary>The way of the cat of a farm in a slot, null if it stays at home.</summary>
    public static CatTrip? Find(GameSimulation sim, BuildingState b, long slot, in StreetMood mood)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        if (!HasCat(b.Id) || !IsQuiet(b) || !IsCropFarm(def) || mood.Wet) return null;
        var seed = StreetLife.Mix(StreetLife.Mix(sim.State.Match.Seed ^ (uint)b.Id) ^ (ulong)slot * 2 ^ 0x4D494155UL);
        return StreetLife.Unit(seed, 0) < (mood.Hour is >= 21 or < 5.5 ? ByNight : ByDay) ? Plan(sim, b, def, slot, seed) : null;
    }

    private static CatTrip? Plan(GameSimulation sim, BuildingState b, BuildingDefinition def, long slot, ulong seed)
    {
        var harvest = def.Harvest!;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        // A little more than the fields, to get around what stands between them.
        var (x0, y0, x1, y1) = (b.Origin.X - harvest.Radius - 1, b.Origin.Y - harvest.Radius - 1, b.Origin.X + w + harvest.Radius, b.Origin.Y + h + harvest.Radius);
        bool Open(TilePos p) => p.X >= x0 && p.Y >= y0 && p.X <= x1 && p.Y <= y1 && IsOpen(sim, p);

        var fields = new List<TilePos>();
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var p = new TilePos(x, y);
            if (HarvestRules.InArea(sim, b.OwnerId, b.Origin, w, h, harvest.Radius, p) && IsField(sim, p) && HarvestRules.IsPlant(sim, harvest, sim.Map.Index(p))) fields.Add(p);
        }
        if (fields.Count < LeastFields || Door(b, w, h, seed, Open, fields) is not { } door) return null;
        fields.RemoveAll(p => !door.Ways.ContainsKey(p));

        // The smallest number wins: a field that is planted elsewhere rarely changes anything.
        ulong Draw(TilePos p, ulong salt) => StreetLife.Mix(seed + salt ^ (ulong)(uint)sim.Map.Index(p) * 0x9E3779B97F4A7C15UL);
        var bed = Bed(sim, fields, Draw);
        var stops = new List<(double X, double Y)>();
        var sits = StreetLife.Unit(seed, 1) < 0.5 ? 1 : 2;
        foreach (var p in fields.Where(p => p != bed.Tile).OrderBy(p => Draw(p, 11)).Take(sits))
            stops.Add((p.X + 0.5 + 0.3 * (StreetLife.Unit(Draw(p, 12), 0) - 0.5), p.Y + 0.5)); // between two rows, which run along X
        var nap = 1 + (int)(StreetLife.Mix(seed + 2) % (ulong)(stops.Count + 1));
        stops.Insert(nap - 1, (bed.X, bed.Y));

        var at = (X: door.X, Y: door.Y);
        var legs = new List<CatTrip.Leg>(stops.Count + 1);
        var t = StepSeconds;
        for (var i = 0; i <= stops.Count; i++)
        {
            var to = i < stops.Count ? stops[i] : (door.X, door.Y);
            if (Way(at, to, Open) is not { } points) return null;
            var length = 0.0;
            for (var k = 1; k < points.Length; k++) length += Distance(points[k - 1], points[k]);
            var speed = 0.30 + 0.10 * StreetLife.Unit(seed, 20 + i);
            var time = length / speed + Ramp;
            legs.Add(new CatTrip.Leg(points, length, t, t + time, speed));
            t += time;
            if (i == stops.Count) break;
            t += i == nap - 1 ? 40 + 40 * StreetLife.Unit(seed, 3) : 7 + 11 * StreetLife.Unit(seed, 30 + i);
            at = to;
        }
        t += StepSeconds;
        return t > SlotSeconds ? null : new CatTrip { Farm = b.Id, Slot = slot, From = (SlotSeconds - t) * StreetLife.Unit(seed, 5), Length = t, Legs = [.. legs], Nap = nap };
    }

    /// <summary>First place at the walls from where enough fields can be reached, and all tiles that can.</summary>
    private static (double X, double Y, Dictionary<TilePos, TilePos> Ways)? Door(BuildingState b, int w, int h, ulong seed, Func<TilePos, bool> open, List<TilePos> fields)
    {
        var places = new List<(TilePos At, int WallX, int WallY)>();
        for (var y = 0; y < h; y++) { places.Add((b.Origin.Offset(w, y), -1, 0)); places.Add((b.Origin.Offset(-1, y), 1, 0)); }
        for (var x = 0; x < w; x++) { places.Add((b.Origin.Offset(x, h), 0, -1)); places.Add((b.Origin.Offset(x, -1), 0, 1)); }
        var start = (int)(StreetLife.Mix(seed + 4) % (ulong)places.Count);
        for (var i = 0; i < places.Count; i++)
        {
            var (at, wallX, wallY) = places[(start + i) % places.Count];
            if (!open(at)) continue;
            var ways = Search(at, null, open);
            if (fields.Count(ways.ContainsKey) >= LeastFields) return (at.X + 0.5 + 0.28 * wallX, at.Y + 0.5 + 0.28 * wallY, ways);
        }
        return null;
    }

    /// <summary>Where the cat sleeps: on the border between a field and open land, because ripe grain is higher than a cat. First on the two
    /// sides that the field does not hide in the usual view.</summary>
    private static (TilePos Tile, double X, double Y) Bed(GameSimulation sim, List<TilePos> fields, Func<TilePos, ulong, ulong> draw)
    {
        for (var half = 0; half < 2; half++)
        {
            (TilePos Tile, double X, double Y)? best = null;
            var least = ulong.MaxValue;
            foreach (var p in fields)
                for (var d = 2 * half; d < 2 * half + 2; d++)
                {
                    var (dx, dy) = Sides[d];
                    var beside = p.Offset(dx, dy);
                    if (IsField(sim, beside) || !IsOpen(sim, beside) || draw(p, 40 + (ulong)d) is var n && n >= least) continue;
                    var along = 0.5 * (StreetLife.Unit(n, 0) - 0.5);
                    (best, least) = ((p, p.X + 0.5 + 0.49 * dx + along * dy, p.Y + 0.5 + 0.49 * dy + along * dx), n);
                }
            if (best is { } found) return found;
        }
        var middle = fields.MinBy(p => draw(p, 50));
        return (middle, middle.X + 0.5, middle.Y + 0.5);
    }

    private static TilePos Tile((double X, double Y) p) => new((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
    private static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Tile → tile before it on the shortest way from <paramref name="from"/>.</summary>
    private static Dictionary<TilePos, TilePos> Search(TilePos from, TilePos? to, Func<TilePos, bool> open)
    {
        var ways = new Dictionary<TilePos, TilePos> { [from] = from };
        var queue = new Queue<TilePos>([from]);
        while (queue.TryDequeue(out var p) && p != to)
            foreach (var (dx, dy) in Sides)
                if (p.Offset(dx, dy) is var next && !ways.ContainsKey(next) && open(next))
                {
                    ways.Add(next, p);
                    queue.Enqueue(next);
                }
        return ways;
    }

    private static (double X, double Y)[]? Way((double X, double Y) from, (double X, double Y) to, Func<TilePos, bool> open)
    {
        var (start, end) = (Tile(from), Tile(to));
        var ways = Search(start, end, open);
        if (!ways.ContainsKey(end)) return null;
        var points = new List<(double X, double Y)> { to };
        for (var p = end; ; p = ways[p])
        {
            points.Add((p.X + 0.5, p.Y + 0.5));
            if (p == start) break;
        }
        points.Add(from);
        points.Reverse();
        // Leaves out tiles that can be skipped in a straight line, otherwise the cat would walk in stairs.
        for (var i = 1; i < points.Count - 1;)
            if (IsStraight(points[i - 1], points[i + 1], open)) points.RemoveAt(i);
            else i++;
        return [.. points];
    }

    private static bool IsStraight((double X, double Y) a, (double X, double Y) b, Func<TilePos, bool> open)
    {
        var length = Distance(a, b);
        if (length < 1e-6) return true;
        var (sideX, sideY) = (Room * (b.Y - a.Y) / length, -Room * (b.X - a.X) / length);
        var steps = (int)Math.Ceiling(length / 0.1);
        for (var i = 0; i <= steps; i++)
        {
            var (x, y) = (a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps);
            if (!open(Tile((x, y))) || !open(Tile((x + sideX, y + sideY))) || !open(Tile((x - sideX, y - sideY)))) return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- farmers

    /// <summary>Farms and foresters whose workers can come close to the bed of a cat.</summary>
    public static List<int> Neighbours(GameSimulation sim, CatTrip trip, IEnumerable<BuildingState> buildings)
    {
        var found = new List<int>();
        foreach (var b in buildings)
        {
            if (sim.Content.FindBuilding(b.DefId) is not { Harvest: { } harvest } def) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            var reach = harvest.Radius + Shyness + 1;
            if (trip.Bed.X > b.Origin.X - reach && trip.Bed.X < b.Origin.X + w + reach && trip.Bed.Y > b.Origin.Y - reach && trip.Bed.Y < b.Origin.Y + h + reach) found.Add(b.Id);
        }
        return found;
    }

    /// <summary>First tick of a range at which the worker of a farm is close to a place. Only his present trip counts.</summary>
    internal static long? Passes(GameSimulation sim, BuildingState farm, (double X, double Y) at, long first, long last)
    {
        if (farm.Status != ProductionStatus.Producing || farm.HarvestPath is not { Count: > 0 } path) return null;
        // Most trips lead elsewhere. He is never further from a tile of his way than a diagonal step.
        var near = false;
        foreach (var p in path) near |= Distance((p.X + 0.5, p.Y + 0.5), at) < Shyness + 1.5;
        if (!near) return null;
        var now = sim.State.Tick;
        for (var tick = Math.Max(first, now - farm.ProductionTicks); tick <= last; tick++)
            if (HarvestRules.GetWorker(sim, farm, now - tick) is { } worker && Distance((worker.X, worker.Y), at) < Shyness) return tick;
        return null;
    }

    // ---------------------------------------------------------------- moments

    private static double Smooth(double x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);

    /// <summary>The cat at a moment (ticks since the start of the match, with fractions), null while it is at home.</summary>
    public static CatMoment? At(CatTrip trip, double ticks)
    {
        var seconds = trip.SecondsAt(ticks);
        if (seconds <= 0 || seconds >= trip.Length) return null;
        var presence = Math.Min(1, Math.Min(seconds, trip.Length - seconds) / StepSeconds);
        var walked = 0.0;
        for (var i = 0; i < trip.Legs.Length; i++)
        {
            var leg = trip.Legs[i];
            if (seconds < leg.From)
            {
                var (x, y) = leg.Points[0];
                var next = Along(leg, 0).Yaw;
                if (i == 0) return new CatMoment(x, y, next, presence, 0, 0, seconds, 0, 0);
                var (rested, left) = (seconds - trip.Legs[i - 1].To, leg.From - seconds);
                var before = Along(trip.Legs[i - 1], trip.Legs[i - 1].Length).Yaw;
                var yaw = before + Math.IEEERemainder(next - before, Math.Tau) * Smooth(1 - left / TurnSeconds);
                if (i == trip.Nap) return new CatMoment(x, y, yaw, presence, walked, 0, seconds, Smooth(Math.Min((rested - 0.5) / (FallAsleep - 0.5), (left - TurnSeconds) / (GetUp - TurnSeconds))), 0);
                return new CatMoment(x, y, yaw, presence, walked, 0, seconds, 0, Smooth(Math.Min((rested - 0.5) / 0.7, (left - TurnSeconds) / 0.6)));
            }
            if (seconds < leg.To)
            {
                var (since, left) = (seconds - leg.From, leg.To - seconds);
                var (way, speed) = since < Ramp ? (leg.Speed * since * since / (2 * Ramp), leg.Speed * since / Ramp)
                    : left < Ramp ? (leg.Length - leg.Speed * left * left / (2 * Ramp), leg.Speed * left / Ramp)
                    : (leg.Speed * (since - Ramp / 2), leg.Speed);
                var (x, y, yaw) = Along(leg, way);
                return new CatMoment(x, y, yaw, presence, walked + way, speed, seconds, 0, 0);
            }
            walked += leg.Length;
        }
        var last = trip.Legs[^1];
        var (endX, endY, endYaw) = Along(last, last.Length);
        return new CatMoment(endX, endY, endYaw, presence, walked, 0, seconds, 0, 0);
    }

    /// <summary>Two points close by round the bends off.</summary>
    private static (double X, double Y, double Yaw) Along(in CatTrip.Leg leg, double way)
    {
        var round = Math.Clamp(Math.Min(way, leg.Length - way), 0, 0.14);
        var (a, b) = (PointAt(leg, way - round), PointAt(leg, way + round));
        var (c, d) = round < 0.01 ? (PointAt(leg, way - 0.01), PointAt(leg, way + 0.01)) : (a, b);
        return ((a.X + b.X) / 2, (a.Y + b.Y) / 2, Math.Atan2(d.X - c.X, d.Y - c.Y));
    }

    private static (double X, double Y) PointAt(in CatTrip.Leg leg, double way)
    {
        var points = leg.Points;
        if (way <= 0) return points[0];
        for (var i = 1; i < points.Length; i++)
        {
            var step = Distance(points[i - 1], points[i]);
            if (way > step) { way -= step; continue; }
            var f = step < 1e-9 ? 0 : way / step;
            return (points[i - 1].X + (points[i].X - points[i - 1].X) * f, points[i - 1].Y + (points[i].Y - points[i - 1].Y) * f);
        }
        return points[^1];
    }
}

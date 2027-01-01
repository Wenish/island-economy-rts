using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>What the fisher of a hut with a boat does at the moment.</summary>
public enum FishingPhase { Ashore, Boarding, Rowing, Fishing, Landing, Unloading }

/// <summary>Where boat and fisher are. <paramref name="X"/>, <paramref name="Y"/> = middle of the boat, <paramref name="DirX"/>,
/// <paramref name="DirY"/> = its heading (length 1), <paramref name="Seconds"/> of <paramref name="Length"/> = how far the phase has come,
/// <paramref name="Leg"/> = number of the leg or fishing place, <paramref name="Rowed"/> = tiles since the hut.</summary>
public readonly record struct FishingMoment(FishingPhase Phase, double X, double Y, double DirX, double DirY, double Seconds, double Length, int Leg, double Rowed, bool HasCatch);

/// <summary>One throw of the line. <paramref name="At"/> of <paramref name="Length"/> seconds; before 0 he takes a break of <paramref name="Rest"/> seconds.</summary>
public readonly record struct FishingCast(int Index, double At, double Length, double Rest, bool Fish);

/// <summary>Round trip from the landing over some fishing places. Times are seconds.</summary>
public sealed class FishingTrip
{
    internal FishingTrip() { }

    internal readonly record struct Point(double X, double Y, double DirX, double DirY, double Way);

    /// <summary>One curve per leg; <see cref="Point.Way"/> counts from the start of the leg.</summary>
    internal Point[][] Legs { get; init; } = [];
    /// <summary>Share of the fishing time per place.</summary>
    internal double[] Shares { get; init; } = [];
    internal double Leave { get; init; }
    internal double Unload { get; init; }
    private double? _busy;

    public int Places => Shares.Length;
    /// <summary>Everything except the fishing.</summary>
    internal double Busy => _busy ??= Leave + 2 * FishingTrips.StepSeconds + Unload + Legs.Sum(l => FishingTrips.RowSeconds(l[^1].Way));
}

/// <summary>DD-151: how the fishers of the huts are shown, in a boat or on the landing. Only for showing them: nothing here changes or is
/// read by a rule. Every value follows from the building, its production clock and the map, which are the same for all players, so
/// everybody sees the same without a message. Routes are chosen with the four basic operations and square roots only, whose results do
/// not depend on the platform.</summary>
public static class FishingTrips
{
    /// <summary>Tiles a second, and seconds until a boat is at full speed.</summary>
    public const double Speed = 0.9;
    private const double Start = 0.9;
    /// <summary>Getting in or out of the boat.</summary>
    public const double StepSeconds = 0.9;
    /// <summary>Middle of the moored boat, in front of the middle of the hut.</summary>
    public const double Mooring = 0.75;
    internal const double HalfLength = 0.34, HalfBeam = 0.17;
    /// <summary>Radius of the tightest bend, and way between two points of a route.</summary>
    private const double LeastRadius = 0.28, Step = 0.08;
    private const int Attempts = 60;
    private const double LeastPerPlace = 10;

    public static bool IsFisher(BuildingDefinition def) => def.NaturalResource?.Resource == "fish" && def.Recipe is not null;

    /// <summary>Two huts out of three have a boat, always the same ones.</summary>
    public static bool HasBoat(BuildingState b) => Mix((ulong)(uint)b.Id ^ 0x424F4154UL) % 3 != 0;

    /// <summary>Decides everything in the current production cycle. The start of the cycle does not move while the clock runs. Without rum
    /// the clock of pirates runs at half speed (DD-069), so their huts always do the same.</summary>
    public static ulong Seed(GameSimulation sim, BuildingState b) =>
        Mix(Mix((uint)b.Id) ^ (SimConstants.IsPirate(b.OwnerId) ? 0UL : (ulong)(sim.State.Tick - b.ProductionTicks)));

    /// <summary>First and last tick of the current production cycle. They do not move while the clock runs, unless the efficiency or the rum
    /// supply changes: pirates without rum work in every other tick (DD-069).</summary>
    public static (long From, long To) Cycle(GameSimulation sim, BuildingState b)
    {
        var length = ProductionRules.CycleTicks(sim.Content.GetBuilding(b.DefId), b);
        var tick = sim.State.Tick;
        if (SimConstants.IsPirate(b.OwnerId) && sim.State.FindPirateCrew(b.OwnerId) is { RumShortage: true })
        {
            var start = tick - tick % 2 - 2L * b.ProductionTicks;
            return (start, start + 2L * length);
        }
        return (tick - b.ProductionTicks, tick - b.ProductionTicks + length);
    }

    /// <summary>Random share 0..1 for one question about a cycle.</summary>
    public static double Unit(ulong seed, int question) => (Mix(seed + (ulong)(uint)question * 0xD1B54A32D192ED03UL) >> 11) * (1.0 / (1UL << 53));

    private static double Between(ulong seed, int question, double from, double to) => from + (to - from) * Unit(seed, question);

    // ---------------------------------------------------------------- casts

    /// <summary>The throw after <paramref name="seconds"/> of <paramref name="total"/>: some long, some short, with breaks between them. The
    /// last one brings a fish if <paramref name="sure"/>, the others now and then.</summary>
    public static FishingCast Cast(ulong seed, double seconds, double total, bool sure = true)
    {
        var count = Math.Max(1, (int)Math.Round(total / Between(seed, 100, 14, 25)));
        double Weight(int i) => Between(seed, 200 + i, 0.6, 1.5);
        var sum = 0.0;
        for (var i = 0; i < count; i++) sum += Weight(i);
        var from = 0.0;
        for (var i = 0; ; i++)
        {
            var length = total * Weight(i) / sum;
            if (seconds >= from + length && i < count - 1)
            {
                from += length;
                continue;
            }
            var rest = length * Between(seed, 300 + i, 0.02, 0.22);
            var fish = i == count - 1 && sure || Unit(seed, 400 + i) < 0.45;
            return new FishingCast(i, Math.Min(seconds - from, length) - rest, length - rest, rest, fish);
        }
    }

    // ---------------------------------------------------------------- route

    /// <summary>Map directions of the front of a hut and of its right side (+X of its model).</summary>
    internal static ((int X, int Y) Front, (int X, int Y) Right) Axes(int facing) => Footprint.NormalizeRotation(facing) switch
    {
        0 => ((0, 1), (1, 0)), 1 => ((-1, 0), (0, 1)), 2 => ((0, -1), (-1, 0)), _ => ((1, 0), (0, -1)),
    };

    internal static bool Open(GameSimulation sim, int x, int y)
    {
        var tile = new TilePos(x, y);
        return sim.Map.InBounds(tile) && TerrainInfo.IsNavigable(sim.Map.GetTerrain(tile)) && sim.Grid.BuildingAt(tile) == 0 && !sim.Grid.HasRoad(tile);
    }

    /// <summary>The boat at the landing of a hut that looks to <paramref name="facing"/>, null if there is no water for it. It lies along the
    /// landing and points to a side on which it can leave.</summary>
    public static FishingMoment? Moored(GameSimulation sim, BuildingState b, int facing)
    {
        var (front, right) = Axes(facing);
        var (x, y) = (b.Origin.X + front.X, b.Origin.Y + front.Y);
        if (!Open(sim, x, y)) return null;
        var side = Mix((uint)b.Id ^ 0x53494445UL) % 2 == 0 ? 1 : -1;
        if (!Open(sim, x + side * right.X, y + side * right.Y) && Open(sim, x - side * right.X, y - side * right.Y)) side = -side;
        return new FishingMoment(FishingPhase.Ashore, b.Origin.X + 0.5 + Mooring * front.X, b.Origin.Y + 0.5 + Mooring * front.Y,
            side * right.X, side * right.Y, 0, 0, 0, 0, false);
    }

    /// <summary>Trip of the current cycle: the first of many possible ones that leads over free water only. Something new in the water
    /// changes it only if it is in the way. Null if there is none, then he fishes from the landing.</summary>
    public static FishingTrip? Find(GameSimulation sim, BuildingState b, int facing)
    {
        var def = sim.Content.GetBuilding(b.DefId);
        if (!IsFisher(def) || sim.Content.FindNaturalResource(def.NaturalResource!.Resource) is not { } fish) return null;
        if (Moored(sim, b, facing) is not { } home) return null;
        var seed = Seed(sim, b);
        var (front, _) = Axes(facing);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var q = 1000 + attempt * 12;
            // Shorter and shorter, and in the end also in shallow water.
            var most = 6.0 - 4.4 * attempt / (Attempts - 1);
            var places = 1 + (int)(Unit(seed, q) * 3);
            if (most < 3) places = 1;
            var stops = new (double X, double Y)[places + 2];
            stops[0] = stops[^1] = (home.X, home.Y);
            var ground = true;
            for (var i = 1; i <= places; i++)
            {
                // From the side of the bow around to the other one, so that he comes back in the same direction.
                var middle = places == 1 ? 0 : 1 - 2.0 * (i - 1) / (places - 1);
                var aside = most * (0.45 * middle + Between(seed, q + 2 * i, -0.22, 0.22));
                var ahead = most * Between(seed, q + 2 * i + 1, 0.55, 1.0);
                stops[i] = (home.X + aside * home.DirX + ahead * front.X, home.Y + aside * home.DirY + ahead * front.Y);
                var tile = new TilePos((int)Math.Floor(stops[i].X), (int)Math.Floor(stops[i].Y));
                ground &= sim.Map.InBounds(tile) && (attempt > Attempts * 2 / 3 || fish.Terrains.Contains(sim.Map.GetTerrain(tile)));
            }
            if (!ground || Route(sim, b, stops, home, front, seed, q) is not { } legs) continue;
            var shares = new double[places];
            for (var i = 0; i < places; i++) shares[i] = Between(seed, 20 + i, 0.6, 1.4);
            var sum = shares.Sum();
            for (var i = 0; i < places; i++) shares[i] /= sum;
            var trip = new FishingTrip { Legs = legs, Shares = shares, Leave = Between(seed, 1, 2, 14), Unload = Between(seed, 2, 2, 6) };
            if (def.Recipe!.CycleSeconds - trip.Busy >= places * LeastPerPlace) return trip;
        }
        return null;
    }

    /// <summary>Ways from stop to stop, null if the hull would touch anything. He leaves the landing along it and comes back along it. At a
    /// fishing place the boat drifts around into the direction of the next way.</summary>
    private static FishingTrip.Point[][]? Route(GameSimulation sim, BuildingState b, (double X, double Y)[] stops, in FishingMoment home,
        (int X, int Y) front, ulong seed, int q)
    {
        var legs = new FishingTrip.Point[stops.Length - 1][];
        for (var leg = 0; leg < legs.Length; leg++)
        {
            FishingTrip.Point[]? way;
            var radius = Between(seed, q + 8, LeastRadius, 0.8);
            if (leg == 0) way = Steer(stops[0], stops[1], (home.DirX, home.DirY), radius);
            else if (leg < legs.Length - 1)
            {
                // Sets out a bit beside the direct line, so it becomes a curve.
                double dx = stops[leg + 1].X - stops[leg].X, dy = stops[leg + 1].Y - stops[leg].Y;
                var beside = Between(seed, q + 8 + leg, -0.8, 0.8);
                var size = Length(dx, dy) * Math.Sqrt(1 + beside * beside);
                way = Steer(stops[leg], stops[leg + 1], ((dx - dy * beside) / size, (dy + dx * beside) / size), 1.6);
            }
            else
            {
                // Steered from the landing to the last place and rowed the other way round.
                way = Steer(stops[^1], stops[^2], (-home.DirX, -home.DirY), radius);
                if (way is not null)
                {
                    var length = way[^1].Way;
                    Array.Reverse(way);
                    for (var i = 0; i < way.Length; i++) way[i] = way[i] with { DirX = -way[i].DirX, DirY = -way[i].DirY, Way = length - way[i].Way };
                }
            }
            if (way is null) return null;
            foreach (var p in way)
                if (!HullFree(sim, b.Origin, front, p.X, p.Y, p.DirX, p.DirY)) return null;
            legs[leg] = way;
        }
        return legs;
    }

    /// <summary>Whether the hull of a boat touches neither land nor a building nor the own landing.</summary>
    internal static bool HullFree(GameSimulation sim, TilePos hut, (int X, int Y) front, double x, double y, double dirX, double dirY) =>
        Free(sim, hut, front, x + dirX * HalfLength, y + dirY * HalfLength) && Free(sim, hut, front, x - dirX * HalfLength, y - dirY * HalfLength)
        && Free(sim, hut, front, x - dirY * HalfBeam, y + dirX * HalfBeam) && Free(sim, hut, front, x + dirY * HalfBeam, y - dirX * HalfBeam);

    private static bool Free(GameSimulation sim, TilePos hut, (int X, int Y) front, double x, double y)
    {
        var (tx, ty) = ((int)Math.Floor(x), (int)Math.Floor(y));
        // The landing ends a little before the edge of the own tile.
        if (tx == hut.X && ty == hut.Y) return (x - tx - 0.5) * front.X + (y - ty - 0.5) * front.Y > 0.47;
        return Open(sim, tx, ty);
    }

    /// <summary>Way of a boat that sets out in a direction and turns towards its goal in a bend of <paramref name="radius"/>. Null if it would
    /// go around in circles.</summary>
    private static FishingTrip.Point[]? Steer((double X, double Y) from, (double X, double Y) to, (double X, double Y) direction, double radius)
    {
        const int most = 250;
        var points = new List<FishingTrip.Point>();
        var ((x, y), (dx, dy), way) = (from, direction, 0.0);
        while (points.Count < most)
        {
            points.Add(new FishingTrip.Point(x, y, dx, dy, way));
            var (gx, gy) = (to.X - x, to.Y - y);
            var left = Length(gx, gy);
            if (left < Step * 1.5)
            {
                points.Add(new FishingTrip.Point(to.X, to.Y, dx, dy, way + left));
                return [.. points];
            }
            (gx, gy) = (gx / left, gy / left);
            // Sine of the angle to the goal, and the largest turn of one step.
            var (side, turn) = (dx * gy - dy * gx, Step / radius);
            if (dx * gx + dy * gy > 0 && Math.Abs(side) <= turn) (dx, dy) = (gx, gy);
            else
            {
                if (side < 0) turn = -turn;
                var (nx, ny) = (dx - dy * turn, dy + dx * turn);
                var size = Length(nx, ny);
                (dx, dy) = (nx / size, ny / size);
            }
            (x, y, way) = (x + dx * Step, y + dy * Step, way + Step);
        }
        return null;
    }

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    // ---------------------------------------------------------------- moments

    internal static double RowSeconds(double way) => way < Speed * Start ? 2 * Math.Sqrt(way * Start / Speed) : way / Speed + Start;

    /// <summary>Way after some seconds of a leg: gathers speed, glides, slows down.</summary>
    private static double Way(double seconds, double way)
    {
        var total = RowSeconds(way);
        var t = Math.Clamp(seconds, 0, total);
        var ramp = Math.Min(Start, total / 2);
        var pull = Speed / Start;
        if (t < ramp) return pull * t * t / 2;
        if (t > total - ramp) return way - pull * (total - t) * (total - t) / 2;
        return pull * ramp * ramp / 2 + Speed * (t - ramp);
    }

    /// <summary>The trip <paramref name="behind"/> ticks ago.</summary>
    public static FishingMoment At(GameSimulation sim, BuildingState b, FishingTrip trip, double behind = 0) =>
        At(trip, Math.Max(0, b.ProductionTicks - behind) / SimConstants.TicksPerSecond,
            ProductionRules.CycleTicks(sim.Content.GetBuilding(b.DefId), b) / (double)SimConstants.TicksPerSecond);

    /// <summary>The trip after <paramref name="seconds"/> of a cycle of <paramref name="cycle"/> seconds. A longer cycle (few fishing grounds)
    /// means more time at the fishing places.</summary>
    public static FishingMoment At(FishingTrip trip, double seconds, double cycle)
    {
        var fishing = Math.Max(0, cycle - trip.Busy);
        var rowed = 0.0;
        var last = trip.Legs.Length - 1;
        if (Within(trip.Leave)) return On(FishingPhase.Ashore, 0, 0, seconds, trip.Leave);
        if (Within(StepSeconds)) return On(FishingPhase.Boarding, 0, 0, seconds, StepSeconds);
        for (var leg = 0; leg <= last; leg++)
        {
            var way = trip.Legs[leg][^1].Way;
            var row = RowSeconds(way);
            if (Within(row)) return On(FishingPhase.Rowing, leg, Way(seconds, way), seconds, row);
            rowed += way;
            if (leg == last) break;
            var stay = fishing * trip.Shares[leg];
            if (Within(stay)) return Drift(On(FishingPhase.Fishing, leg, way, seconds, stay) with { Rowed = rowed }, leg, seconds / stay);
        }
        if (Within(StepSeconds)) return On(FishingPhase.Landing, last, trip.Legs[last][^1].Way, seconds, StepSeconds) with { Rowed = rowed };
        return On(FishingPhase.Unloading, last, trip.Legs[last][^1].Way, Math.Min(seconds, trip.Unload), trip.Unload) with { Rowed = rowed };

        bool Within(double length)
        {
            if (seconds < length) return true;
            seconds -= length;
            return false;
        }

        FishingMoment On(FishingPhase phase, int leg, double way, double at, double length)
        {
            var points = trip.Legs[leg];
            var (low, high) = (0, points.Length - 1);
            while (high - low > 1)
            {
                var middle = (low + high) / 2;
                if (points[middle].Way <= way) low = middle;
                else high = middle;
            }
            var (p, n) = (points[low], points[high]);
            var share = Math.Clamp((way - p.Way) / (n.Way - p.Way), 0, 1);
            var (dx, dy) = (p.DirX + (n.DirX - p.DirX) * share, p.DirY + (n.DirY - p.DirY) * share);
            var size = Length(dx, dy);
            return new FishingMoment(phase, p.X + (n.X - p.X) * share, p.Y + (n.Y - p.Y) * share, dx / size, dy / size, at, length, leg, rowed + way, leg == last);
        }

        // Turns slowly from the direction in which he came to the one in which he goes on.
        FishingMoment Drift(in FishingMoment now, int leg, double share)
        {
            var next = trip.Legs[leg + 1][0];
            var angle = Math.Atan2(now.DirX * next.DirY - now.DirY * next.DirX, now.DirX * next.DirX + now.DirY * next.DirY);
            var (sin, cos) = Math.SinCos(angle * share * share * (3 - 2 * share));
            return now with { DirX = now.DirX * cos - now.DirY * sin, DirY = now.DirX * sin + now.DirY * cos };
        }
    }

    /// <summary>SplitMix64 finaliser.</summary>
    private static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}

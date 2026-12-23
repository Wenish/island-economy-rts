using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Simulation.Systems;

/// <summary>DD-010: pedestrians (stonemasons, processor carriers) walk in eight directions over free land.
/// A diagonal step needs both orthogonal corner tiles to be walkable (no squeezing between buildings) and
/// costs <see cref="Diagonal"/> against <see cref="Straight"/>, so walking speed looks equal in every
/// direction. Paths are tile lists; the first step leaves the building and always counts as straight.
/// DD-058: with a <see cref="GridIndex"/> (<c>roads</c>) a step between two paved road or plaza tiles is cheaper by
/// their speed factor (the slower tile counts); pass null when no fast road exists.
/// All rules use integers so they stay deterministic; doubles are only used for render positions.</summary>
public static class FootPaths
{
    public const int Straight = 10;
    public const int Diagonal = 14;

    /// <summary>Fixed neighbour order: orthogonal first (as <see cref="TilePos.Orthogonal"/>), then diagonals.</summary>
    private static readonly TilePos[] Directions =
        [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)];

    public static bool IsDiagonal(TilePos a, TilePos b) => a.X != b.X && a.Y != b.Y;

    public static int StepCost(TilePos a, TilePos b) => IsDiagonal(a, b) ? Diagonal : Straight;

    /// <summary>Step cost on the current roads (DD-058); equals <see cref="StepCost(TilePos, TilePos)"/> off fast roads.</summary>
    public static int StepCost(TilePos a, TilePos b, GridIndex? roads)
    {
        var cost = StepCost(a, b);
        if (roads is null) return cost;
        var percent = Math.Min(roads.RoadSpeedPercent(a), roads.RoadSpeedPercent(b));
        return percent <= 100 ? cost : Math.Max(1, (cost * 100 + percent / 2) / percent);
    }

    /// <summary>A step is legal when the target is walkable and, for a diagonal, both corner tiles too.</summary>
    public static bool StepAllowed(TilePos from, TilePos to, Func<TilePos, bool> walkable) =>
        walkable(to) && (!IsDiagonal(from, to) || walkable(new TilePos(from.X, to.Y)) && walkable(new TilePos(to.X, from.Y)));

    /// <summary>Walking cost of the whole path, including the straight step out of the building.</summary>
    public static int Cost(IReadOnlyList<TilePos> path, GridIndex? roads = null)
    {
        if (path.Count == 0) return 0;
        var cost = Straight;
        for (var i = 1; i < path.Count; i++) cost += StepCost(path[i - 1], path[i], roads);
        return cost;
    }

    /// <summary>Ticks to walk <paramref name="cost"/> units when one straight tile takes <paramref name="ticksPerTile"/>.</summary>
    public static int Ticks(int cost, int ticksPerTile) => (cost * ticksPerTile + Straight - 1) / Straight;

    /// <summary>Index of the path tile being walked towards after <paramref name="elapsed"/> ticks from the building.</summary>
    public static int IndexAt(IReadOnlyList<TilePos> path, int elapsed, int ticksPerTile, GridIndex? roads = null)
    {
        var walked = (long)Math.Max(0, elapsed) * Straight;
        long cost = 0;
        for (var i = 0; i < path.Count; i++)
        {
            cost += i == 0 ? Straight : StepCost(path[i - 1], path[i], roads);
            if (cost * ticksPerTile >= walked) return i;
        }
        return path.Count - 1;
    }

    /// <summary>True if the first <paramref name="count"/> tiles and the steps between them are still walkable.</summary>
    public static bool PrefixValid(IReadOnlyList<TilePos> path, int count, Func<TilePos, bool> walkable)
    {
        count = Math.Min(count, path.Count);
        for (var i = 0; i < count; i++)
            if (i == 0 ? !walkable(path[0]) : !StepAllowed(path[i - 1], path[i], walkable)) return false;
        return true;
    }

    /// <summary>Render position after <paramref name="elapsed"/> ticks walking out from the building.
    /// <paramref name="exit"/> is the building tile the walker starts from. Fractions of a tick give the positions between two ticks.</summary>
    public static (double X, double Y) Position(IReadOnlyList<TilePos> path, TilePos exit, double elapsed, int ticksPerTile,
        GridIndex? roads = null)
    {
        var walked = Math.Max(0, elapsed) * Straight / ticksPerTile;
        var from = exit;
        for (var i = 0; i < path.Count; i++)
        {
            var to = path[i];
            var step = i == 0 ? Straight : StepCost(from, to, roads);
            if (walked <= step || i == path.Count - 1)
            {
                var f = Math.Clamp(walked / step, 0, 1);
                return (from.X + 0.5 + (to.X - from.X) * f, from.Y + 0.5 + (to.Y - from.Y) * f);
            }
            walked -= step;
            from = to;
        }
        return (exit.X + 0.5, exit.Y + 0.5);
    }

    /// <summary>The footprint tile next to <paramref name="first"/>: where the walker leaves the building.</summary>
    public static TilePos Exit(TilePos origin, int width, int height, TilePos first) =>
        new(Math.Clamp(first.X, origin.X, origin.X + width - 1), Math.Clamp(first.Y, origin.Y, origin.Y + height - 1));

    /// <summary>Dijkstra over walkable tiles. Settled tiles are reported in ascending cost, ties in insertion
    /// order, which keeps the search deterministic. <paramref name="settled"/> returns true to stop.
    /// <paramref name="walkable"/> must reject tiles outside the map. Per-tile state lives in map-sized arrays
    /// reused across searches on the same thread (generation stamps instead of clearing), so <see cref="PathTo"/>
    /// must be called before the next search on that thread starts.</summary>
    internal sealed class Search(int width, int height)
    {
        public Search(TileMap map) : this(map.Width, map.Height) { }

        private readonly Area map = new(width, height);

        private readonly record struct Area(int Width, int Height)
        {
            public int TileCount => Width * Height;
            public bool InBounds(TilePos p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
            public int Index(TilePos p) => p.Y * Width + p.X;
            public TilePos PosOf(int index) => new(index % Width, index / Width);
        }

        private sealed class Buffers
        {
            public int[] Cost = [], Previous = [], CostStamp = [], DoneStamp = [], WalkStamp = [];
            public bool[] WalkValue = [];
            public int Generation;
            public readonly PriorityQueue<int, (int Cost, int Seq)> Queue = new();
        }

        [ThreadStatic] private static Buffers? _shared;
        private Buffers? _buffers;
        private int _generation;

        private static Buffers Acquire(int tiles)
        {
            var b = _shared ??= new Buffers();
            if (b.Cost.Length != tiles)
            {
                b.Cost = new int[tiles];
                b.Previous = new int[tiles];
                b.CostStamp = new int[tiles];
                b.DoneStamp = new int[tiles];
                b.WalkStamp = new int[tiles];
                b.WalkValue = new bool[tiles];
                b.Generation = 0;
            }
            if (b.Generation == int.MaxValue)
            {
                Array.Clear(b.CostStamp);
                Array.Clear(b.DoneStamp);
                Array.Clear(b.WalkStamp);
                b.Generation = 0;
            }
            b.Generation++;
            return b;
        }

        public void Run(IEnumerable<TilePos> starts, Func<TilePos, bool> walkable, Func<TilePos, int, bool> canEnter,
            Func<TilePos, int, bool> settled, GridIndex? roads = null)
        {
            var b = _buffers = Acquire(map.TileCount);
            var gen = _generation = b.Generation;
            var cost = b.Cost;
            var previous = b.Previous;
            var costStamp = b.CostStamp;
            var doneStamp = b.DoneStamp;
            var walkStamp = b.WalkStamp;
            var walkValue = b.WalkValue;
            var queue = b.Queue;
            queue.Clear();
            var seq = 0;
            // walkable is a pure grid query during one search, so each tile is asked once.
            bool Walk(TilePos t)
            {
                if (!map.InBounds(t)) return false;
                var i = map.Index(t);
                if (walkStamp[i] == gen) return walkValue[i];
                walkStamp[i] = gen;
                return walkValue[i] = walkable(t);
            }
            foreach (var s in starts)
            {
                if (!Walk(s) || !canEnter(s, Straight)) continue;
                var i = map.Index(s);
                if (costStamp[i] == gen) continue;
                costStamp[i] = gen;
                cost[i] = Straight;
                previous[i] = i;
                queue.Enqueue(i, (Straight, seq++));
            }
            while (queue.TryDequeue(out var ni, out var priority))
            {
                if (doneStamp[ni] == gen) continue;
                doneStamp[ni] = gen;
                if (priority.Cost != cost[ni]) continue;
                var node = map.PosOf(ni);
                if (settled(node, priority.Cost)) return;
                foreach (var d in Directions)
                {
                    var next = node.Offset(d.X, d.Y);
                    if (!map.InBounds(next)) continue;
                    var nj = map.Index(next);
                    if (doneStamp[nj] == gen || !Walk(next)) continue;
                    if (d.X != 0 && d.Y != 0 && (!Walk(new TilePos(node.X, next.Y)) || !Walk(new TilePos(next.X, node.Y)))) continue;
                    var c = priority.Cost + StepCost(node, next, roads);
                    if (!canEnter(next, c)) continue;
                    if (costStamp[nj] == gen && cost[nj] <= c) continue;
                    costStamp[nj] = gen;
                    cost[nj] = c;
                    previous[nj] = ni;
                    queue.Enqueue(nj, (c, seq++));
                }
            }
        }

        public List<TilePos> PathTo(TilePos end)
        {
            var b = _buffers;
            if (b is null || b.Generation != _generation || !map.InBounds(end) || b.CostStamp[map.Index(end)] != _generation)
                throw new InvalidOperationException("PathTo needs the result of the latest search on this thread.");
            var path = new List<TilePos>();
            for (var i = map.Index(end); ; i = b.Previous[i])
            {
                path.Add(map.PosOf(i));
                if (b.Previous[i] == i) break;
            }
            path.Reverse();
            return path;
        }
    }
}

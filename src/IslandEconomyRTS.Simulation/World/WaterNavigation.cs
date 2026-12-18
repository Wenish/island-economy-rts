using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Counters for the debug panel (derived, not saved).</summary>
public sealed class NavigationStats
{
    /// <summary>Path requests served since the simulation was created/loaded.</summary>
    public long RequestsTotal { get; internal set; }
    /// <summary>Requests served in the last tick.</summary>
    public int RequestsLastTick { get; internal set; }
    /// <summary>Requests still waiting for the per-tick budget.</summary>
    public int PendingRequests { get; internal set; }
    public long CacheHits { get; internal set; }
    public long CacheMisses { get; internal set; }
    public long FailedRequests { get; internal set; }
    public int CachedPaths { get; internal set; }
    /// <summary>A* nodes expanded (closed) since creation (benchmark / debug counter).</summary>
    public long ExpansionsTotal { get; internal set; }
}

/// <summary>Water pathfinding for ships (derived cache, never saved). Grid A* on navigable tiles with
/// 8 neighbours and no corner cutting; tiles next to land cost extra so ships keep ≥1 tile distance
/// where possible. Raw A* paths are cached by (start region anchor, goal tile); the result for a concrete
/// start is spliced and string-pulled, so <see cref="FindPath"/> is a pure function of (start, goal, map, blocked tiles):
/// cache state never changes the outcome (save/load determinism). DD-022: the simulation instance treats sea tiles
/// occupied by a building (Trading Post pier) as blocked; the overlay is derived from the buildings, never saved.</summary>
public sealed class WaterNavigation
{
    /// <summary>Path requests served per tick; further requests wait (in request order) for the next tick.</summary>
    public const int RequestsPerTick = 8;
    /// <summary>DD-019 WP-4: deterministic per-tick work budget as the sum of <see cref="RequestCost"/> (Chebyshev
    /// distance start→goal) of the requests served in one tick; the first request of a tick is always served. Long
    /// crossings of a 1000×1000 map cost ~1000 each, so at most one or two of them run per tick.</summary>
    public const int RequestDistancePerTick = 1500;
    /// <summary>Searches longer than this (Chebyshev tiles) use <see cref="LongPathHeuristicWeight"/>: up to 20 % longer
    /// raw paths (smoothed afterwards) for ~4× fewer A* expansions (1000×1000 map: 82k → 21k, 58 → 25 ms worst case).</summary>
    public const int LongPathTiles = 256;
    public const double LongPathHeuristicWeight = 1.2;
    /// <summary>Region size (tiles) used for the path cache start key.</summary>
    public const int RegionSize = 8;
    public const int MaxCachedPaths = 512;
    /// <summary>Extra cost for entering a tile that touches land (8-neighbourhood).</summary>
    public const double NearLandPenalty = 4.0;
    /// <summary>Waypoints of a cached path inspected when splicing in the real start.</summary>
    private const int SpliceSearch = 32;
    /// <summary>Half-width of the corridor checked by line of sight (ship clearance).</summary>
    private const double LosHalfWidth = 0.4;
    /// <summary>Max raw waypoints merged into one smoothed segment.</summary>
    private const int MaxSmoothSpan = 48;

    private static readonly ConditionalWeakTable<GameSimulation, WaterNavigation> Instances = new();

    private readonly TileMap _map;
    private readonly GridIndex? _grid;
    private readonly int _w;
    private readonly int _h;
    private readonly bool[] _navigable;
    private readonly bool[] _nearLand;
    private readonly int[] _component;
    private readonly int[] _regionAnchor;
    private readonly int _regionsX;
    private readonly int _regionsY;
    private readonly Dictionary<(int Anchor, int Goal), int[]> _cache = new();
    private readonly Queue<(int, int)> _cacheOrder = new();

    // A* scratch (reused, generation-stamped).
    private readonly double[] _g;
    private readonly int[] _parent;
    private readonly int[] _stamp;
    private readonly bool[] _closed;
    private int _generation;

    public NavigationStats Stats { get; } = new();

    /// <summary>The navigation instance of a simulation (created on first use).</summary>
    public static WaterNavigation For(GameSimulation sim) => Instances.GetValue(sim, s => new WaterNavigation(s.Map, s.Grid));

    /// <summary>DD-022: called after a building was added or removed. If its footprint covers map water and the
    /// simulation already has a navigation instance, the blocked tiles are recomputed (a lazily created instance reads
    /// them from the grid anyway). Returns true when navigation changed.</summary>
    public static bool OnFootprintChanged(GameSimulation sim, TilePos origin, int width, int height)
    {
        if (!Instances.TryGetValue(sim, out var nav)) return false;
        var map = sim.Map;
        for (var y = origin.Y; y < origin.Y + height; y++)
        for (var x = origin.X; x < origin.X + width; x++)
            if (map.InBounds(x, y) && map.IsNavigable(x, y)) { nav.RefreshBlockedTiles(); return true; }
        return false;
    }

    /// <summary>Recomputes the navigation overlay of an existing instance (e.g. after the grid was rebuilt).</summary>
    public static void OnGridRebuilt(GameSimulation sim)
    {
        if (Instances.TryGetValue(sim, out var nav)) nav.RefreshBlockedTiles();
    }

    /// <summary>Map-only navigation (no buildings block water).</summary>
    public WaterNavigation(TileMap map) : this(map, null) { }

    /// <summary>Navigation on <paramref name="map"/>; sea tiles occupied by a building in <paramref name="grid"/> are blocked.</summary>
    public WaterNavigation(TileMap map, GridIndex? grid)
    {
        _map = map;
        _grid = grid;
        _w = map.Width;
        _h = map.Height;
        var n = map.TileCount;
        _navigable = new bool[n];
        _nearLand = new bool[n];
        _component = new int[n];
        _g = new double[n];
        _parent = new int[n];
        _stamp = new int[n];
        _closed = new bool[n];
        _regionsX = (_w + RegionSize - 1) / RegionSize;
        _regionsY = (_h + RegionSize - 1) / RegionSize;
        _regionAnchor = new int[_regionsX * _regionsY];
        Recompute();
    }

    /// <summary>Recomputes navigable tiles (map water minus building footprints), near-land flags, water bodies and
    /// region anchors, and clears the path cache. Pure function of (map, buildings).</summary>
    public void RefreshBlockedTiles()
    {
        _cache.Clear();
        _cacheOrder.Clear();
        Stats.CachedPaths = 0;
        Recompute();
    }

    private void Recompute()
    {
        var map = _map;
        var n = map.TileCount;
        for (var i = 0; i < n; i++)
            _navigable[i] = map.IsNavigable(i % _w, i / _w) && (_grid is null || _grid.BuildingAt(i) == 0);
        Array.Clear(_nearLand);
        Array.Clear(_component);
        for (var y = 0; y < _h; y++)
        for (var x = 0; x < _w; x++)
        {
            var i = y * _w + x;
            if (!_navigable[i]) continue;
            foreach (var d in TilePos.AllNeighbours)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (map.InBounds(nx, ny) && !_navigable[ny * _w + nx]) { _nearLand[i] = true; break; }
            }
        }
        BuildComponents();
        BuildRegionAnchors(_regionsY);
    }

    public TileMap Map => _map;

    public bool IsNavigable(TilePos p) => _map.InBounds(p) && _navigable[_map.Index(p)];
    public bool IsNavigable(int x, int y) => _map.InBounds(x, y) && _navigable[y * _w + x];
    public bool IsNearLand(TilePos p) => _map.InBounds(p) && _nearLand[_map.Index(p)];

    /// <summary>Connected water body id (0 = not navigable). Two tiles are mutually reachable iff equal.</summary>
    public int ComponentOf(TilePos p) => _map.InBounds(p) ? _component[_map.Index(p)] : 0;

    public bool IsReachable(TilePos from, TilePos to)
    {
        var a = ComponentOf(from);
        return a != 0 && a == ComponentOf(to);
    }

    /// <summary>Tile containing a continuous position (tile units).</summary>
    public static TilePos TileAt(double x, double y) => new((int)Math.Floor(x), (int)Math.Floor(y));

    /// <summary>Nearest navigable tile to <paramref name="p"/> within <paramref name="maxRadius"/> (Chebyshev rings,
    /// then squared distance, then row-major), optionally restricted to a water component. Null if none.</summary>
    public TilePos? NearestNavigable(TilePos p, int maxRadius, int component = 0)
    {
        if (IsNavigable(p) && (component == 0 || ComponentOf(p) == component)) return p;
        for (var r = 1; r <= maxRadius; r++)
        {
            TilePos? best = null;
            var bestD = int.MaxValue;
            for (var y = p.Y - r; y <= p.Y + r; y++)
            for (var x = p.X - r; x <= p.X + r; x++)
            {
                if (Math.Max(Math.Abs(x - p.X), Math.Abs(y - p.Y)) != r || !IsNavigable(x, y)) continue;
                var t = new TilePos(x, y);
                if (component != 0 && ComponentOf(t) != component) continue;
                var d = t.DistanceSquared(p);
                if (d < bestD) { bestD = d; best = t; }
            }
            if (best is not null) return best;
        }
        return null;
    }

    /// <summary>Smoothed path from <paramref name="start"/> to <paramref name="goal"/> as tile waypoints
    /// (first = start tile, last = goal tile). Empty list if unreachable. Deterministic, independent of cache state.</summary>
    public List<TilePos> FindPath(TilePos start, TilePos goal)
    {
        var result = new List<TilePos>();
        if (!IsReachable(start, goal)) { Stats.FailedRequests++; return result; }
        if (start == goal) { result.Add(start); return result; }
        if (LineOfSight(start, goal, out var nl) && nl == 0)
        {
            result.Add(start);
            result.Add(goal);
            return result;
        }

        var startIdx = _map.Index(start);
        var goalIdx = _map.Index(goal);
        var anchor = RegionAnchorFor(start);
        int[]? raw = null;
        if (anchor >= 0)
        {
            var key = (anchor, goalIdx);
            if (_cache.TryGetValue(key, out var cached)) { raw = cached; Stats.CacheHits++; }
            else
            {
                Stats.CacheMisses++;
                raw = AStar(anchor, goalIdx);
                if (raw is not null) AddToCache(key, raw);
            }
        }

        List<int>? spliced = null;
        if (raw is not null)
        {
            // Join the real start to the furthest of the first waypoints it can see directly.
            var limit = Math.Min(raw.Length - 1, SpliceSearch);
            for (var i = limit; i >= 0; i--)
            {
                if (!LineOfSight(start, _map.PosOf(raw[i]), out _)) continue;
                spliced = new List<int>(raw.Length - i + 1) { startIdx };
                for (var k = i; k < raw.Length; k++)
                    if (raw[k] != startIdx) spliced.Add(raw[k]);
                break;
            }
        }
        if (spliced is null)
        {
            Stats.CacheMisses++;
            var direct = AStar(startIdx, goalIdx);
            if (direct is null) { Stats.FailedRequests++; return result; }
            spliced = [.. direct];
        }

        Smooth(spliced, result);
        return result;
    }

    /// <summary>Budget cost of a path request (pure function of start and goal, never of cache state).</summary>
    public static int RequestCost(TilePos start, TilePos goal) => Math.Max(Math.Abs(start.X - goal.X), Math.Abs(start.Y - goal.Y));

    // ---- A* ----

    private int[]? AStar(int startIdx, int goalIdx)
    {
        _generation++;
        if (_generation == int.MaxValue) { Array.Clear(_stamp); _generation = 1; }
        var gx = goalIdx % _w;
        var gy = goalIdx / _w;
        var weight = Math.Max(Math.Abs(startIdx % _w - gx), Math.Abs(startIdx / _w - gy)) > LongPathTiles ? LongPathHeuristicWeight : 1.0;
        var open = new PriorityQueue<int, (double F, long Seq)>(NodeComparer.Instance);
        long seq = 0;
        Touch(startIdx, 0, -1);
        open.Enqueue(startIdx, (weight * Heuristic(startIdx, gx, gy), seq++));
        while (open.TryDequeue(out var cur, out _))
        {
            if (_closed[cur]) continue;
            _closed[cur] = true;
            Stats.ExpansionsTotal++;
            if (cur == goalIdx) return Reconstruct(goalIdx);
            var cx = cur % _w;
            var cy = cur / _w;
            foreach (var d in TilePos.AllNeighbours)
            {
                var nx = cx + d.X;
                var ny = cy + d.Y;
                if (!IsNavigable(nx, ny)) continue;
                var diagonal = d.X != 0 && d.Y != 0;
                if (diagonal && (!IsNavigable(cx + d.X, cy) || !IsNavigable(cx, cy + d.Y))) continue;
                var ni = ny * _w + nx;
                var step = (diagonal ? Math.Sqrt(2) : 1.0) + (_nearLand[ni] ? NearLandPenalty : 0);
                var ng = _g[cur] + step;
                if (_stamp[ni] == _generation && (_closed[ni] || ng >= _g[ni])) continue;
                Touch(ni, ng, cur);
                open.Enqueue(ni, (ng + weight * Heuristic(ni, gx, gy), seq++));
            }
        }
        return null;
    }

    private void Touch(int i, double g, int parent)
    {
        if (_stamp[i] != _generation) { _stamp[i] = _generation; _closed[i] = false; }
        _g[i] = g;
        _parent[i] = parent;
    }

    private double Heuristic(int i, int gx, int gy)
    {
        var dx = Math.Abs(i % _w - gx);
        var dy = Math.Abs(i / _w - gy);
        return Math.Max(dx, dy) + (Math.Sqrt(2) - 1) * Math.Min(dx, dy);
    }

    private int[] Reconstruct(int goalIdx)
    {
        var list = new List<int>();
        for (var i = goalIdx; i >= 0; i = _parent[i]) list.Add(i);
        list.Reverse();
        return [.. list];
    }

    private sealed class NodeComparer : IComparer<(double F, long Seq)>
    {
        public static readonly NodeComparer Instance = new();

        public int Compare((double F, long Seq) a, (double F, long Seq) b)
        {
            var c = a.F.CompareTo(b.F);
            return c != 0 ? c : a.Seq.CompareTo(b.Seq);
        }
    }

    // ---- smoothing / line of sight ----

    /// <summary>String pulling: from each kept waypoint jump to the furthest later waypoint with line of sight
    /// that does not touch more near-land tiles than the raw path between them.</summary>
    private void Smooth(List<int> raw, List<TilePos> output)
    {
        var nearPrefix = new int[raw.Count + 1];
        for (var i = 0; i < raw.Count; i++) nearPrefix[i + 1] = nearPrefix[i] + (_nearLand[raw[i]] ? 1 : 0);
        var cur = 0;
        output.Add(_map.PosOf(raw[0]));
        while (cur < raw.Count - 1)
        {
            // Greedy forward: extend while the shortcut stays valid (bounded segment length).
            var next = cur + 1;
            for (var j = cur + 2; j < raw.Count && j - cur <= MaxSmoothSpan; j++)
            {
                if (!LineOfSight(_map.PosOf(raw[cur]), _map.PosOf(raw[j]), out var near)) break;
                if (near > nearPrefix[j + 1] - nearPrefix[cur]) break;
                next = j;
            }
            output.Add(_map.PosOf(raw[next]));
            cur = next;
        }
    }

    /// <summary>True when the corridor between two tile centres only crosses navigable tiles.
    /// <paramref name="nearLandTiles"/> counts distinct near-land tiles touched (approximate, sample based).</summary>
    public bool LineOfSight(TilePos a, TilePos b, out int nearLandTiles)
    {
        nearLandTiles = 0;
        double ax = a.X + 0.5, ay = a.Y + 0.5, bx = b.X + 0.5, by = b.Y + 0.5;
        var dx = bx - ax;
        var dy = by - ay;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-9) return IsNavigable(a);
        var px = -dy / len * LosHalfWidth;
        var py = dx / len * LosHalfWidth;
        var steps = (int)Math.Ceiling(len / 0.2);
        var last = -1;
        for (var s = 0; s <= steps; s++)
        {
            var t = (double)s / steps;
            var cx = ax + dx * t;
            var cy = ay + dy * t;
            for (var k = -1; k <= 1; k++)
            {
                var x = (int)Math.Floor(cx + px * k);
                var y = (int)Math.Floor(cy + py * k);
                if (!IsNavigable(x, y)) return false;
                var i = y * _w + x;
                if (k == 0 && i != last)
                {
                    last = i;
                    if (_nearLand[i]) nearLandTiles++;
                }
            }
        }
        return true;
    }

    // ---- cache / regions / components ----

    private void AddToCache((int, int) key, int[] path)
    {
        if (_cache.Count >= MaxCachedPaths && _cacheOrder.TryDequeue(out var oldest)) _cache.Remove(oldest);
        _cache[key] = path;
        _cacheOrder.Enqueue(key);
        Stats.CachedPaths = _cache.Count;
    }

    /// <summary>Anchor tile index of the start's region, or -1 if the region has no anchor in the start's water body.</summary>
    private int RegionAnchorFor(TilePos start)
    {
        var r = start.Y / RegionSize * _regionsX + start.X / RegionSize;
        var anchor = _regionAnchor[r];
        if (anchor < 0 || _component[anchor] != _component[_map.Index(start)]) return -1;
        return anchor;
    }

    private void BuildRegionAnchors(int regionsY)
    {
        for (var ry = 0; ry < regionsY; ry++)
        for (var rx = 0; rx < _regionsX; rx++)
        {
            var best = -1;
            var bestScore = double.MaxValue;
            var cx = rx * RegionSize + RegionSize / 2.0;
            var cy = ry * RegionSize + RegionSize / 2.0;
            for (var y = ry * RegionSize; y < Math.Min(_h, (ry + 1) * RegionSize); y++)
            for (var x = rx * RegionSize; x < Math.Min(_w, (rx + 1) * RegionSize); x++)
            {
                var i = y * _w + x;
                if (!_navigable[i]) continue;
                var score = (x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy) + (_nearLand[i] ? 1000 : 0);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            _regionAnchor[ry * _regionsX + rx] = best;
        }
    }

    private void BuildComponents()
    {
        var next = 0;
        var stack = new Stack<int>();
        for (var i = 0; i < _navigable.Length; i++)
        {
            if (!_navigable[i] || _component[i] != 0) continue;
            next++;
            _component[i] = next;
            stack.Push(i);
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                var x = c % _w;
                var y = c / _w;
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = x + d.X;
                    var ny = y + d.Y;
                    if (!IsNavigable(nx, ny)) continue;
                    var ni = ny * _w + nx;
                    if (_component[ni] != 0) continue;
                    _component[ni] = next;
                    stack.Push(ni);
                }
            }
        }
    }
}

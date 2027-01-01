using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-074: free land navigation for land units and market carts (derived cache, never saved).
/// <list type="bullet">
/// <item>Passable: buildable ground (grass, beach, forest, fields) and road tiles including quays, plazas and bridges
/// over rivers (<see cref="GridIndex.IsWalkableGround"/>). Blocked: rock, rivers without a bridge, lakes, water and
/// building footprints. Gate buildings (<see cref="Content.BuildingDefinition.Gate"/>) are passable for their owner and
/// its allies only (<see cref="IsGateOpenFor(BuildingState, int)"/>); the neutral owner 0 treats them as blocked. Only the middle column
/// of a wide gate is a passage (<see cref="Footprint.IsPassage"/>, DD-161). Ruins of walls, gates and
/// palisades (<see cref="Content.BuildingDefinition.RuinPassable"/>, DD-159) are a breach for everyone.</item>
/// <item>Grid A* over 8 neighbours without corner cutting; the step cost is the distance divided by the mean speed
/// factor of both tiles (<see cref="StepCostFactor"/>: roads by <see cref="GridIndex.RoadSpeedPercent(int)"/>, standing
/// forest 0.75). At most <see cref="MaxExpansions"/> nodes per search. Ties broken by insertion order.</item>
/// <item>The raw tile path is string-pulled with a radius corridor (<see cref="LineOfSight"/>) where the shortcut is
/// not slower than the raw path. Land never connects islands: components are flood-filled per island.</item>
/// <item>Raw paths are cached per (start tile, goal tile, owner, radius, off-road factor) and dropped whenever
/// <see cref="GridIndex.LayoutVersion"/> changes, so <see cref="FindPath"/> is a pure function of its inputs and the
/// map; searches that evaluated a gate (diplomacy dependent) are never cached.</item>
/// </list></summary>
public sealed class LandNavigation
{
    /// <summary>A* nodes closed per search before it gives up (path = null).</summary>
    public const int MaxExpansions = 20000;
    public const int MaxCachedPaths = 512;
    /// <summary>A blocked target snaps to the nearest passable tile of the start's component within this radius.</summary>
    public const int TargetSnapRadius = 4;
    /// <summary>A mover standing on a blocked tile (e.g. a building placed under it) leaves via the nearest passable
    /// tile within this radius.</summary>
    public const int StartSnapRadius = 2;
    /// <summary>Speed factor on standing forest (roads use their DD-058 speed, other ground 1.0).</summary>
    public const double ForestSpeedFactor = 0.75;
    /// <summary>Sample spacing (tiles) along lines for line of sight and segment costs.</summary>
    private const double SampleStep = 0.2;
    /// <summary>Half-width used by line of sight for a zero radius (keeps lines off exact tile corners).</summary>
    private const double MinHalfWidth = 0.05;
    /// <summary>Max raw waypoints merged into one smoothed segment.</summary>
    private const int MaxSmoothSpan = 48;
    private const double CostEpsilon = 1e-9;

    private static readonly ConditionalWeakTable<GameSimulation, LandNavigation> Instances = new();

    private readonly GameSimulation _sim;
    private readonly TileMap _map;
    private readonly int _w;
    private readonly int _h;
    /// <summary>Passable for everyone (gates excluded).</summary>
    private readonly bool[] _walkable;
    private readonly bool[] _road;
    /// <summary>Building id of a gate covering the tile (0 = none).</summary>
    private readonly int[] _gateAt;
    private readonly double[] _factor;
    private readonly int[] _component;
    /// <summary>Tiles that can ever be walked on, by island index + 1, in map order.</summary>
    private readonly int[][] _ground;
    /// <summary>Road speed in percent of passable tiles faster than open ground (else 0), and how many tiles have each speed.</summary>
    private readonly byte[] _fast;
    private readonly int[] _fastTiles = new int[256];
    /// <summary>Building tiles that are passable right now (open breach, gate): the state of the building decides.</summary>
    private readonly List<int> _changeable = [];
    private readonly List<int> _dirty = [];
    private readonly SortedSet<int> _dirtyIslands = [];
    private double _maxFactor = 1.0;
    private int _layoutVersion = int.MinValue;
    private readonly Dictionary<PathKey, int[]> _cache = new();
    private readonly Queue<PathKey> _cacheOrder = new();
    /// <summary>Set when a passability check consulted a gate (result depends on diplomacy, not cacheable).</summary>
    private bool _gateTouched;

    // A* / smoothing scratch (reused, generation-stamped).
    private readonly double[] _g;
    private readonly int[] _parent;
    private readonly int[] _stamp;
    private readonly bool[] _closed;
    private int _generation;
    private readonly PriorityQueue<int, (double F, long Seq)> _open = new(NodeComparer.Instance);
    private readonly Stack<int> _stack = new();
    private readonly List<int> _raw = [];
    private readonly List<(double X, double Y)> _points = [];
    private readonly List<double> _prefix = [];

    private readonly record struct PathKey(int Start, int Goal, int Owner, long RadiusBits, long OffRoadBits);

    public NavigationStats Stats { get; } = new();

    /// <summary>The land navigation of a simulation (created on first use, refreshed when the grid layout changed).</summary>
    public static LandNavigation For(GameSimulation sim)
    {
        var nav = Instances.GetValue(sim, s => new LandNavigation(s));
        nav.EnsureCurrent();
        return nav;
    }

    private LandNavigation(GameSimulation sim)
    {
        _sim = sim;
        _map = sim.Map;
        _w = _map.Width;
        _h = _map.Height;
        var n = _map.TileCount;
        _walkable = new bool[n];
        _road = new bool[n];
        _gateAt = new int[n];
        _factor = new double[n];
        _component = new int[n];
        _g = new double[n];
        _parent = new int[n];
        _stamp = new int[n];
        _closed = new bool[n];
        _fast = new byte[n];
        var ground = new List<int>[_map.Islands.Count + 1];
        for (var i = 0; i < ground.Length; i++) ground[i] = [];
        for (var i = 0; i < n; i++)
            if (_map.GetTerrain(i) is var t && (TerrainInfo.IsBuildable(t) || TerrainInfo.IsRiver(t))) ground[_map.GetIslandIndex(i) + 1].Add(i);
        _ground = [.. ground.Select(g => g.ToArray())];
    }

    /// <summary>Brings the tile caches up to date when <see cref="GridIndex.LayoutVersion"/> changed. Only the tiles that changed are
    /// looked at again: on a large map a full rebuild takes 10 to 50 ms, and ten building AIs change the layout all the time.</summary>
    private void EnsureCurrent()
    {
        var version = _sim.Grid.LayoutVersion;
        if (version == _layoutVersion) return;
        _layoutVersion = version;
        if (!_sim.Grid.TakeChangedTiles(_dirty)) Recompute();
        else if (!Refresh()) return; // same ground as before: the cached paths still hold
        _maxFactor = 1.0;
        for (var percent = _fastTiles.Length - 1; percent > 100; percent--)
            if (_fastTiles[percent] > 0) { _maxFactor = percent / 100.0; break; }
        _cache.Clear();
        _cacheOrder.Clear();
        Stats.CachedPaths = 0;
    }

    private void Recompute()
    {
        _changeable.Clear();
        for (var i = 0; i < _walkable.Length; i++) UpdateTile(i);
        for (var island = 0; island < _ground.Length; island++) BuildComponents(island);
    }

    /// <summary>Updates the changed tiles and every tile whose passability depends on the state of its building (gates, and walls
    /// that can become a breach). False when nothing changed for walkers.</summary>
    private bool Refresh()
    {
        _dirty.AddRange(_changeable);
        _changeable.Clear();
        foreach (var b in _sim.State.Buildings.Values)
        {
            if (_sim.Content.FindBuilding(b.DefId) is not { } def || !def.Gate && !(b.IsRuin && def.RuinPassable)) continue;
            var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
            for (var y = b.Origin.Y; y < b.Origin.Y + h; y++)
            for (var x = b.Origin.X; x < b.Origin.X + w; x++)
                if (_map.InBounds(x, y)) _dirty.Add(y * _w + x);
        }
        var changed = false;
        foreach (var i in _dirty)
        {
            var passable = PassableForAny(i);
            changed |= UpdateTile(i);
            if (PassableForAny(i) != passable) _dirtyIslands.Add(_map.GetIslandIndex(i) + 1);
        }
        foreach (var island in _dirtyIslands) BuildComponents(island);
        _dirtyIslands.Clear();
        return changed;
    }

    /// <summary>Reads one tile from the grid. True when something changed for walkers.</summary>
    private bool UpdateTile(int i)
    {
        var grid = _sim.Grid;
        var terrain = _map.GetTerrain(i);
        var road = grid.HasRoad(i);
        var ground = TerrainInfo.IsBuildable(terrain) || TerrainInfo.IsRiver(terrain) && road;
        var building = grid.BuildingAt(i);
        var gate = 0;
        var walkable = ground && building == 0;
        if (ground && building != 0)
        {
            if (grid.IsBreach(i)) walkable = true;
            else if (grid.PassageGate(i) is not null) gate = building;
            if (walkable || gate != 0) _changeable.Add(i);
        }
        var factor = road ? grid.RoadSpeedPercent(i) / 100.0 : grid.HasTree(i) ? ForestSpeedFactor : 1.0;
        var fast = (byte)(road && (walkable || gate != 0) && grid.RoadSpeedPercent(i) is > 100 and var percent ? percent : 0);
        if (_walkable[i] == walkable && _gateAt[i] == gate && _road[i] == road && _factor[i] == factor && _fast[i] == fast) return false;
        if (_fast[i] != 0) _fastTiles[_fast[i]]--;
        if (fast != 0) _fastTiles[fast]++;
        (_walkable[i], _gateAt[i], _road[i], _factor[i], _fast[i]) = (walkable, gate, road, factor, fast);
        return true;
    }

    /// <summary>Flood-fills the land areas of one island (<paramref name="island"/> = index + 1, 0 = land outside of all islands).
    /// An area is named after its first tile, so the names do not depend on the order of changes.</summary>
    private void BuildComponents(int island)
    {
        var tiles = _ground[island];
        foreach (var i in tiles) _component[i] = 0;
        foreach (var i in tiles)
        {
            if (!PassableForAny(i) || _component[i] != 0) continue;
            var name = i + 1;
            _component[i] = name;
            _stack.Push(i);
            while (_stack.Count > 0)
            {
                var c = _stack.Pop();
                var x = c % _w;
                var y = c / _w;
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = x + d.X;
                    var ny = y + d.Y;
                    if (!_map.InBounds(nx, ny)) continue;
                    var ni = ny * _w + nx;
                    if (_component[ni] != 0 || !PassableForAny(ni) || _map.GetIslandIndex(ni) != island - 1) continue;
                    _component[ni] = name;
                    _stack.Push(ni);
                }
            }
        }
    }

    /// <summary>Tests: the updated caches equal those of a navigation built from scratch.</summary>
    internal bool MatchesFullRebuild()
    {
        EnsureCurrent();
        var fresh = new LandNavigation(_sim);
        fresh.Recompute();
        return _walkable.AsSpan().SequenceEqual(fresh._walkable) && _gateAt.AsSpan().SequenceEqual(fresh._gateAt)
            && _road.AsSpan().SequenceEqual(fresh._road) && _factor.AsSpan().SequenceEqual(fresh._factor)
            && _component.AsSpan().SequenceEqual(fresh._component) && _fastTiles.AsSpan().SequenceEqual(fresh._fastTiles);
    }

    private bool PassableForAny(int i) => _walkable[i] || _gateAt[i] != 0;

    // ---- queries ----

    /// <summary>DD-071: an open gate lets its owner and the owner's allies pass, everybody else (including the neutral
    /// owner 0) is blocked; a closed gate (<see cref="BuildingState.GateClosed"/>) blocks everyone.</summary>
    public bool IsGateOpenFor(BuildingState gate, int ownerId) => IsGateOpenFor(_sim, gate, ownerId);

    /// <inheritdoc cref="IsGateOpenFor(BuildingState, int)"/>
    public static bool IsGateOpenFor(GameSimulation sim, BuildingState gate, int ownerId) =>
        !gate.GateClosed
        && ownerId != SimConstants.NoPlayer
        && (gate.OwnerId == ownerId || DiplomacyRules.GetStatus(sim, gate.OwnerId, ownerId) == DiplomaticStatus.Alliance);

    /// <summary>True when a mover of <paramref name="ownerId"/> (0 = neutral) may stand on the tile.</summary>
    public bool IsPassable(TilePos p, int ownerId)
    {
        EnsureCurrent();
        return _map.InBounds(p) && Passable(_map.Index(p), ownerId);
    }

    private bool Passable(int i, int ownerId)
    {
        if (_walkable[i]) return true;
        var gate = _gateAt[i];
        if (gate == 0) return false;
        _gateTouched = true;
        return _sim.State.Buildings.TryGetValue(gate, out var b) && IsGateOpenFor(b, ownerId);
    }

    private bool Passable(int x, int y, int ownerId) => _map.InBounds(x, y) && Passable(y * _w + x, ownerId);

    /// <summary>Connected land area id (0 = blocked). Gates count as passable, so equal ids mean "reachable unless a
    /// gate is closed to the mover"; different ids are never connected. Areas never span two islands.</summary>
    public int IslandComponentOf(TilePos p)
    {
        EnsureCurrent();
        return _map.InBounds(p) ? _component[_map.Index(p)] : 0;
    }

    /// <summary>Speed factor of a tile for movers (road speed, forest <see cref="ForestSpeedFactor"/>, else 1.0).</summary>
    public double StepCostFactor(TilePos p)
    {
        EnsureCurrent();
        return _map.InBounds(p) ? _factor[_map.Index(p)] : 1.0;
    }

    /// <summary>Speed factor at a continuous position (tile units).</summary>
    public double StepCostFactor(double x, double y) => StepCostFactor(TileAt(x, y));

    /// <summary>Tile containing a continuous position (tile units).</summary>
    public static TilePos TileAt(double x, double y) => new((int)Math.Floor(x), (int)Math.Floor(y));

    /// <summary>Nearest passable tile to the point within <paramref name="maxRadius"/> (Chebyshev rings around its tile,
    /// then squared distance to the tile centre, then row-major), optionally restricted to an island or component.</summary>
    public TilePos? NearestPassable(double x, double y, int maxRadius, int ownerId, int? islandIndex = null, int component = 0)
    {
        EnsureCurrent();
        return Nearest(x, y, maxRadius, ownerId, 0, islandIndex ?? -1, component);
    }

    private TilePos? Nearest(double px, double py, int maxRadius, int ownerId, double radius, int island, int component)
    {
        var c = TileAt(px, py);
        for (var r = 0; r <= maxRadius; r++)
        {
            TilePos? best = null;
            var bestD = double.MaxValue;
            for (var y = c.Y - r; y <= c.Y + r; y++)
            for (var x = c.X - r; x <= c.X + r; x++)
            {
                if (Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) != r || !_map.InBounds(x, y)) continue;
                var i = y * _w + x;
                if (island >= 0 && _map.GetIslandIndex(i) != island) continue;
                if (component != 0 && _component[i] != component) continue;
                if (!Passable(i, ownerId) || !HasClearance(x, y, ownerId, radius)) continue;
                var dx = x + 0.5 - px;
                var dy = y + 0.5 - py;
                var d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = new TilePos(x, y); }
            }
            if (best is not null) return best;
        }
        return null;
    }

    /// <summary>True when a mover of <paramref name="radius"/> centred on the tile touches no blocked tile. Radii up to
    /// 0.5 always fit into a passable tile.</summary>
    private bool HasClearance(int x, int y, int ownerId, double radius)
    {
        if (radius <= 0.5) return true;
        var k = (int)Math.Ceiling(radius - 0.5);
        var r2 = radius * radius;
        for (var dy = -k; dy <= k; dy++)
        for (var dx = -k; dx <= k; dx++)
        {
            if (dx == 0 && dy == 0 || Passable(x + dx, y + dy, ownerId)) continue;
            var ex = Math.Max(0, Math.Abs(dx) - 0.5);
            var ey = Math.Max(0, Math.Abs(dy) - 0.5);
            if (ex * ex + ey * ey < r2) return false;
        }
        return true;
    }

    // ---- paths ----

    /// <summary>Smoothed path from the position (tile units, tile centre = +0.5) to the target for a mover of
    /// <paramref name="ownerId"/> with <paramref name="radius"/>. The start position itself is not included; the last
    /// waypoint is exactly the target when its tile is passable, else the centre of the nearest passable tile within
    /// <see cref="TargetSnapRadius"/>. Empty when already there; null when unreachable or over budget.
    /// <paramref name="offRoadFactor"/> scales the speed off roads (market carts prefer roads).</summary>
    public List<(double X, double Y)>? FindPath(double fromX, double fromY, double toX, double toY, int ownerId, double radius,
        double offRoadFactor = 1.0)
    {
        EnsureCurrent();
        Stats.RequestsTotal++;
        var result = new List<(double X, double Y)>();
        var startTile = TileAt(fromX, fromY);
        double sx = fromX, sy = fromY;
        var snappedStart = false;
        if (!_map.InBounds(startTile) || !Passable(_map.Index(startTile), ownerId))
        {
            var island = _map.GetIslandIndex(startTile);
            if (island < 0 || Nearest(fromX, fromY, StartSnapRadius, ownerId, 0, island, 0) is not { } s)
            {
                Stats.FailedRequests++;
                return null;
            }
            startTile = s;
            sx = s.X + 0.5;
            sy = s.Y + 0.5;
            snappedStart = true;
        }
        var startIdx = _map.Index(startTile);
        var component = _component[startIdx];

        var goalTile = TileAt(toX, toY);
        double ex = toX, ey = toY;
        if (!_map.InBounds(goalTile) || _component[_map.Index(goalTile)] != component
            || !Passable(_map.Index(goalTile), ownerId) || !HasClearance(goalTile.X, goalTile.Y, ownerId, radius))
        {
            if (Nearest(toX, toY, TargetSnapRadius, ownerId, radius, -1, component) is not { } g)
            {
                Stats.FailedRequests++;
                return null;
            }
            goalTile = g;
            ex = g.X + 0.5;
            ey = g.Y + 0.5;
        }
        var goalIdx = _map.Index(goalTile);
        if (snappedStart) result.Add((sx, sy));

        if (startIdx == goalIdx || LineOfSight(sx, sy, ex, ey, ownerId, radius)
            && MinFactorAlong(sx, sy, ex, ey, offRoadFactor) >= HeuristicSpeed(offRoadFactor) - CostEpsilon)
        {
            if (ex != sx || ey != sy) result.Add((ex, ey));
            return result;
        }

        var key = new PathKey(startIdx, goalIdx, ownerId, radius <= 0.5 ? 0 : BitConverter.DoubleToInt64Bits(radius),
            BitConverter.DoubleToInt64Bits(offRoadFactor));
        if (_cache.TryGetValue(key, out var cached))
        {
            Stats.CacheHits++;
            _raw.Clear();
            _raw.AddRange(cached);
        }
        else
        {
            Stats.CacheMisses++;
            _gateTouched = false;
            if (!AStar(startIdx, goalIdx, component, ownerId, radius, offRoadFactor))
            {
                Stats.FailedRequests++;
                return null;
            }
            if (!_gateTouched) AddToCache(key, [.. _raw]);
        }

        _points.Clear();
        _points.Add((sx, sy));
        for (var i = 1; i < _raw.Count - 1; i++) _points.Add((_raw[i] % _w + 0.5, _raw[i] / _w + 0.5));
        _points.Add((ex, ey));
        Smooth(ownerId, radius, offRoadFactor, result);
        return result;
    }

    /// <summary>Fastest possible speed factor (admissible heuristic divisor).</summary>
    private double HeuristicSpeed(double offRoadFactor) => Math.Max(_maxFactor, offRoadFactor);

    private double Factor(int i, double offRoadFactor) => _road[i] ? _factor[i] : _factor[i] * offRoadFactor;

    // ---- A* ----

    /// <summary>Fills <see cref="_raw"/> with the tile indices start..goal. False when unreachable or over budget.</summary>
    private bool AStar(int startIdx, int goalIdx, int component, int ownerId, double radius, double offRoadFactor)
    {
        _generation++;
        if (_generation == int.MaxValue) { Array.Clear(_stamp); _generation = 1; }
        var gx = goalIdx % _w;
        var gy = goalIdx / _w;
        var speed = HeuristicSpeed(offRoadFactor);
        _open.Clear();
        long seq = 0;
        var expansions = 0;
        Touch(startIdx, 0, -1);
        _open.Enqueue(startIdx, (Heuristic(startIdx, gx, gy) / speed, seq++));
        while (_open.TryDequeue(out var cur, out _))
        {
            if (_closed[cur]) continue;
            _closed[cur] = true;
            Stats.ExpansionsTotal++;
            if (cur == goalIdx)
            {
                _raw.Clear();
                for (var i = goalIdx; i >= 0; i = _parent[i]) _raw.Add(i);
                _raw.Reverse();
                _open.Clear();
                return true;
            }
            if (++expansions > MaxExpansions) break;
            var cx = cur % _w;
            var cy = cur / _w;
            var curCost = 1.0 / Factor(cur, offRoadFactor);
            foreach (var d in TilePos.AllNeighbours)
            {
                var nx = cx + d.X;
                var ny = cy + d.Y;
                if (!_map.InBounds(nx, ny)) continue;
                var ni = ny * _w + nx;
                if (_component[ni] != component || !Passable(ni, ownerId)) continue;
                var diagonal = d.X != 0 && d.Y != 0;
                if (diagonal && (!Passable(cx + d.X, cy, ownerId) || !Passable(cx, cy + d.Y, ownerId))) continue;
                if (!HasClearance(nx, ny, ownerId, radius)) continue;
                var step = (diagonal ? Math.Sqrt(2) : 1.0) * 0.5 * (curCost + 1.0 / Factor(ni, offRoadFactor));
                var ng = _g[cur] + step;
                if (_stamp[ni] == _generation && (_closed[ni] || ng >= _g[ni])) continue;
                Touch(ni, ng, cur);
                _open.Enqueue(ni, (ng + Heuristic(ni, gx, gy) / speed, seq++));
            }
        }
        _open.Clear();
        return false;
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

    /// <summary>String pulling over <see cref="_points"/>: from each kept point jump to the furthest later point with line
    /// of sight whose straight segment is not slower than the raw path between them. Appends all points after the first.</summary>
    private void Smooth(int ownerId, double radius, double offRoadFactor, List<(double X, double Y)> output)
    {
        _prefix.Clear();
        _prefix.Add(0);
        for (var i = 1; i < _points.Count; i++)
            _prefix.Add(_prefix[i - 1] + SegmentCost(_points[i - 1], _points[i], offRoadFactor));
        var cur = 0;
        while (cur < _points.Count - 1)
        {
            var next = cur + 1;
            for (var j = cur + 2; j < _points.Count && j - cur <= MaxSmoothSpan; j++)
            {
                var (ax, ay) = _points[cur];
                var (bx, by) = _points[j];
                if (!LineOfSight(ax, ay, bx, by, ownerId, radius)) break;
                if (SegmentCost(_points[cur], _points[j], offRoadFactor) > _prefix[j] - _prefix[cur] + CostEpsilon) break;
                next = j;
            }
            output.Add(_points[next]);
            cur = next;
        }
    }

    /// <summary>Travel time of a straight segment in tile lengths at speed factor 1 (sampled, deterministic).</summary>
    private double SegmentCost((double X, double Y) a, (double X, double Y) b, double offRoadFactor)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-12) return 0;
        var steps = Math.Max(1, (int)Math.Ceiling(len / SampleStep));
        var part = len / steps;
        var cost = 0.0;
        for (var s = 0; s < steps; s++)
        {
            var t = (s + 0.5) / steps;
            var tile = TileAt(a.X + dx * t, a.Y + dy * t);
            var f = _map.InBounds(tile) ? Factor(_map.Index(tile), offRoadFactor) : 1.0;
            cost += part / (f > 0 ? f : 1.0);
        }
        return cost;
    }

    private double MinFactorAlong(double ax, double ay, double bx, double by, double offRoadFactor)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / SampleStep));
        var min = double.MaxValue;
        for (var s = 0; s <= steps; s++)
        {
            var t = (double)s / steps;
            var tile = TileAt(ax + dx * t, ay + dy * t);
            if (!_map.InBounds(tile)) return 0;
            min = Math.Min(min, Factor(_map.Index(tile), offRoadFactor));
        }
        return min;
    }

    /// <summary>True when a mover of <paramref name="radius"/> can walk straight from a to b (tile units): every sample of
    /// the corridor lies on a tile passable for <paramref name="ownerId"/>, and the centre line never squeezes
    /// diagonally between two blocked tiles.</summary>
    public bool LineOfSight(double ax, double ay, double bx, double by, int ownerId, double radius)
    {
        EnsureCurrent();
        var dx = bx - ax;
        var dy = by - ay;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-9) return Passable((int)Math.Floor(ax), (int)Math.Floor(ay), ownerId);
        var half = Math.Max(radius, MinHalfWidth);
        var lanes = Math.Max(1, (int)Math.Ceiling(half / SampleStep));
        var px = -dy / len * half / lanes;
        var py = dx / len * half / lanes;
        var steps = (int)Math.Ceiling(len / SampleStep);
        int lastX = int.MinValue, lastY = int.MinValue;
        for (var s = 0; s <= steps; s++)
        {
            var t = (double)s / steps;
            var cx = ax + dx * t;
            var cy = ay + dy * t;
            for (var k = -lanes; k <= lanes; k++)
                if (!Passable((int)Math.Floor(cx + px * k), (int)Math.Floor(cy + py * k), ownerId)) return false;
            var tx = (int)Math.Floor(cx);
            var ty = (int)Math.Floor(cy);
            if (lastX != int.MinValue && tx != lastX && ty != lastY
                && (!Passable(tx, lastY, ownerId) || !Passable(lastX, ty, ownerId))) return false;
            lastX = tx;
            lastY = ty;
        }
        return true;
    }

    // ---- cache ----

    private void AddToCache(PathKey key, int[] path)
    {
        if (_cache.Count >= MaxCachedPaths && _cacheOrder.TryDequeue(out var oldest)) _cache.Remove(oldest);
        _cache[key] = path;
        _cacheOrder.Enqueue(key);
        Stats.CachedPaths = _cache.Count;
    }
}

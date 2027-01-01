using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Where a river comes from (DD-166): no river starts or ends inland in nothing, and none crosses an island without a source.</summary>
public enum RiverKind
{
    /// <summary>Springs 4-adjacent to a plain (non-iron) mountain and flows to the sea.</summary>
    Mountain,
    /// <summary>Flows out of a lake to the sea.</summary>
    Lake,
}

/// <summary>One carved river system: the main course <paramref name="Path"/> from its head to the sea and, for
/// <see cref="RiverKind.Lake"/>, the lake tiles (empty otherwise).</summary>
public sealed record CarvedRiver(RiverKind Kind, int[] Path, int[] Lake)
{
    /// <summary>Further courses to the sea: other outflows of the lake, or a fork whose first tile lies beside a tile of <see cref="Path"/>.</summary>
    public IReadOnlyList<int[]> Arms { get; init; } = [];

    /// <summary>River from a mountain spring into the lake, empty if there is none.</summary>
    public int[] Inflow { get; init; } = [];

    /// <summary>Basic shape of the lake.</summary>
    public LakeShape? Shape { get; init; }

    public int Mouths => 1 + Arms.Count;

    /// <summary>All river tiles, lake excluded.</summary>
    public IEnumerable<int> Course => Path.Concat(Arms.SelectMany(a => a)).Concat(Inflow);

    public int WaterTiles => Path.Length + Lake.Length + Inflow.Length + Arms.Sum(a => a.Length);
}

/// <summary>Options for <see cref="RiverCarver.Carve"/>. Technical defaults (DD-016, DD-017, DD-166), not balance.</summary>
public sealed record RiverCarveOptions
{
    /// <summary>Lower bound of the random target of river mouths (the carved count may still be lower if no path fits).</summary>
    public int MinRivers { get; init; }

    /// <summary>Upper bound of river mouths, see <see cref="RiverCarver.MaxRiversFor"/>.</summary>
    public int MaxRivers { get; init; }

    /// <summary>Forced kinds (MapGen): when set, the carver tries exactly these rivers in this order (ignoring Min/MaxRivers and the
    /// weights) and skips a kind that does not fit instead of falling back.</summary>
    public IReadOnlyList<RiverKind>? Kinds { get; init; }

    /// <summary>Kind weights for the seeded pick among the feasible kinds.</summary>
    public double MountainWeight { get; init; } = 0.5;
    public double LakeWeight { get; init; } = 0.5;

    /// <summary>Most mouths of one river system: 1 = no forks and no second outflow.</summary>
    public int MaxMouths { get; init; } = 1;

    /// <summary>Chance of a second outflow of a lake, and of a third one after that.</summary>
    public double OutflowChance { get; init; } = 0.7;

    /// <summary>Chance that a river without a second outflow forks.</summary>
    public double ForkChance { get; init; } = 0.45;

    /// <summary>Chance that a river from a mountain nearby feeds the lake.</summary>
    public double InflowChance { get; init; }

    /// <summary>Most river and lake tiles of the island. Arms and inflows that do not fit are left out.</summary>
    public int MaxWaterTiles { get; init; } = int.MaxValue;

    /// <summary>Inflows must not cut any building land off the harbour (shared start islands).</summary>
    public bool KeepWhole { get; init; }

    /// <summary>Iron deposit markers (rock tiles). Their orthogonally connected mountain is the iron mountain;
    /// rivers and lakes keep one tile off it so every mine entrance stays.</summary>
    public IReadOnlyList<TilePos> IronMarkers { get; init; } = [];

    /// <summary>Discs rivers and lakes must not enter. The first one is the harbour: its land component must keep
    /// <see cref="HarbourShareMin"/> of the island's building land and the iron mine faces.</summary>
    public IReadOnlyList<(TilePos Centre, int Radius)> KeepClear { get; init; } = [];

    public int MinLength { get; init; } = 6;

    /// <summary>Longest course (every arm on its own).</summary>
    public int MaxLength { get; init; } = 48;

    /// <summary>Smallest land region a river may cut off.</summary>
    public int MinRegion { get; init; } = 60;

    public double HarbourShareMin { get; init; } = 0.55;

    /// <summary>Rivers with several mouths or an inflow may split the island: the harbour side keeps at least this share of the
    /// building land (and the ≥ 3 iron mine faces), every other side at least <see cref="SplitMinSideShare"/>.</summary>
    public double SplitHarbourShareMin { get; init; } = 0.5;
    public double SplitMinSideShare { get; init; } = 0.15;

    /// <summary>Lake size (tiles), see <see cref="LakeOutline"/>.</summary>
    public int LakeMinSize { get; init; } = 12;
    public int LakeMaxSize { get; init; } = 20;

    /// <summary>Smallest sea distance of a lake tile.</summary>
    public int LakeCoastMin { get; init; } = 4;

    /// <summary>DD-018 shared continents: only this region (true tiles) may hold rivers and lakes, 2 tiles off its
    /// border; harbour and cut-off rules count the region's land only. Null = the whole island.</summary>
    public bool[]? Domain { get; init; }

    /// <summary>Source attempts per wanted river and kind.</summary>
    public int SourceTries { get; init; } = 16;
}

/// <summary>DD-016/DD-017: deterministic river carver used by MapGen and the runtime map generator. Works on a
/// raw terrain char grid (legend chars <c>g f r w l</c>; anything outside <c>inIsland</c> counts as sea) before the
/// beach pass. Each river springs at a plain mountain or flows out of a lake (<see cref="RiverKind"/>). It may fork, a lake may have
/// several outflows and an inflow from a mountain (DD-166). Integer BFS, <see cref="SimRandom"/>, fixed neighbour order and
/// row-major scans only, so the result is identical on all platforms.</summary>
public static class RiverCarver
{
    public const char RiverChar = 'w';
    public const char LakeChar = 'l';
    private const char GrassChar = 'g', ForestChar = 'f', RockChar = 'r';
    private const int MaxEqualSteps = 2;
    private const int MaxStraight = 4;
    /// <summary>Tiles between a fork and the head or the sea.</summary>
    private const int ForkFromHead = 3, ForkFromSea = 4;
    /// <summary>Length of an inflow, and how far it ends from the outflows of the lake.</summary>
    private const int InflowMin = 3, InflowMax = 14, InflowApart = 4;
    private const int ArmTries = 10;

    /// <summary>Island size classes (land tiles): non-settleable or &lt;150 → 0, small &lt;500 → 1,
    /// medium &lt;1200 → 2, large &lt;3000 → 3, huge (DD-018 continents) → 5.</summary>
    public static int MaxRiversFor(int landTiles, bool settleable) => !settleable || landTiles < 150 ? 0
        : landTiles < 500 ? 1
        : landTiles < 1200 ? 2
        : landTiles < 3000 ? 3
        : 5;

    private sealed class Ctx
    {
        public required char[] Grid { get; init; }
        public required bool[] Mask { get; init; }
        public required bool[] Iron { get; init; }
        public required bool[] Forbidden { get; init; }
        public required int[] Dist { get; init; }
        public required int W { get; init; }
        public required int H { get; init; }
        public required RiverCarveOptions O { get; init; }
        public required SimRandom Rng { get; init; }
        public int MountainMinDist { get; init; }
        /// <summary>Middle of a lake: well inland, at least half the width of the smallest lake inside the coast margin.</summary>
        public int LakeMinDist { get; init; }
        public int HarbourTile { get; init; } = -1;
        public bool CheckIron { get; init; }
        /// <summary>River mouths and water tiles so far.</summary>
        public int Mouths { get; set; }
        public int Water { get; set; }
        public int WaterLeft => O.MaxWaterTiles - Water;
        public int MouthsLeft => O.Kinds is not null ? int.MaxValue : O.MaxRivers - Mouths;
    }

    /// <summary>Carves up to a random target in [MinRivers, MaxRivers] river mouths (or the forced
    /// <see cref="RiverCarveOptions.Kinds"/>) into <paramref name="grid"/> (writes <see cref="RiverChar"/> and
    /// <see cref="LakeChar"/>). Each river picks its kind by seeded weight among the kinds that still fit.</summary>
    public static IReadOnlyList<CarvedRiver> Carve(char[] grid, int w, int h, Func<int, bool> inIsland, RiverCarveOptions o, SimRandom rng)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Length != w * h) throw new ArgumentException("Grid size mismatch.", nameof(grid));
        var rivers = new List<CarvedRiver>();
        int target;
        if (o.Kinds is not null)
        {
            target = o.Kinds.Count;
        }
        else
        {
            if (o.MaxRivers <= 0) return rivers;
            target = rng.Next(Math.Max(0, o.MinRivers), Math.Max(o.MinRivers, o.MaxRivers) + 1);
        }
        if (target == 0) return rivers;

        var n = w * h;
        var mask = new bool[n];
        for (var i = 0; i < n; i++) mask[i] = inIsland(i);

        var dist = SeaDistance(mask, w, h);
        var iron = IronMask(grid, w, h, o.IronMarkers);
        var maxDist = 0;
        for (var i = 0; i < n; i++)
            if (dist[i] > maxDist && (o.Domain is null || o.Domain[i])) maxDist = dist[i];

        var harbourTile = -1;
        if (o.KeepClear.Count > 0)
        {
            var c = o.KeepClear[0].Centre;
            var best = int.MaxValue;
            for (var i = 0; i < n; i++)
            {
                if (!mask[i] || !IsLandChar(grid[i]) || (o.Domain is not null && !o.Domain[i])) continue;
                var p = new TilePos(i % w, i / w);
                var d = p.DistanceSquared(c);
                if (d < best) { best = d; harbourTile = i; }
            }
        }

        var ctx = new Ctx
        {
            Grid = grid,
            Mask = mask,
            Iron = iron,
            Forbidden = Forbidden(grid, mask, iron, w, h, o),
            Dist = dist,
            W = w,
            H = h,
            O = o,
            Rng = rng,
            MountainMinDist = Math.Max(4, maxDist / 3),
            LakeMinDist = Math.Max(Math.Max(4, maxDist / 2), o.LakeCoastMin + 1),
            HarbourTile = harbourTile,
            CheckIron = harbourTile >= 0 && o.IronMarkers.Count > 0,
        };

        if (o.Kinds is not null)
        {
            foreach (var kind in o.Kinds)
                if (TryKind(ctx, kind) is { } river) Commit(ctx, river, rivers);
            return rivers;
        }

        // Kinds that failed SourceTries times stay excluded: the island has no room for them.
        var available = new List<RiverKind>(2);
        if (o.MountainWeight > 0) available.Add(RiverKind.Mountain);
        if (o.LakeWeight > 0) available.Add(RiverKind.Lake);
        while (ctx.Mouths < target && available.Count > 0)
        {
            var kind = PickKind(available, o, rng);
            if (TryKind(ctx, kind) is { } river) Commit(ctx, river, rivers);
            else available.Remove(kind);
        }
        return rivers;
    }

    private static RiverKind PickKind(List<RiverKind> available, RiverCarveOptions o, SimRandom rng)
    {
        var sum = 0.0;
        foreach (var k in available) sum += Weight(k, o);
        var r = rng.NextDouble() * sum;
        foreach (var k in available)
        {
            r -= Weight(k, o);
            if (r < 0) return k;
        }
        return available[^1];
    }

    private static double Weight(RiverKind k, RiverCarveOptions o) => k == RiverKind.Mountain ? o.MountainWeight : o.LakeWeight;

    private static void Commit(Ctx c, CarvedRiver river, List<CarvedRiver> rivers)
    {
        foreach (var i in river.Lake) c.Grid[i] = LakeChar;
        foreach (var i in river.Course) c.Grid[i] = RiverChar;
        c.Mouths += river.Mouths;
        c.Water += river.WaterTiles;
        rivers.Add(river);
    }

    private static CarvedRiver? TryKind(Ctx c, RiverKind kind)
    {
        for (var attempt = 0; attempt < c.O.SourceTries; attempt++)
        {
            var source = PickTile(c, kind);
            if (source < 0) return null;
            var river = kind == RiverKind.Mountain ? MountainRiver(c, source) : LakeRiver(c, source);
            if (river is not null) return Extend(c, river);
        }
        return null;
    }

    private static bool IsLandChar(char c) => c is GrassChar or ForestChar;

    /// <summary>4-connected distance to the nearest tile outside the island (1 = touches the sea).</summary>
    private static int[] SeaDistance(bool[] mask, int w, int h)
    {
        var n = w * h;
        var dist = new int[n];
        var queue = new Queue<int>();
        for (var i = 0; i < n; i++)
        {
            if (!mask[i]) continue;
            if (TouchesSea(mask, i, w, h)) { dist[i] = 1; queue.Enqueue(i); }
        }
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            var x = i % w;
            var y = i / w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                var j = ny * w + nx;
                if (!mask[j] || dist[j] != 0) continue;
                dist[j] = dist[i] + 1;
                queue.Enqueue(j);
            }
        }
        return dist;
    }

    private static bool TouchesSea(bool[] mask, int i, int w, int h)
    {
        var x = i % w;
        var y = i / w;
        foreach (var d in TilePos.Orthogonal)
        {
            var nx = x + d.X;
            var ny = y + d.Y;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h || !mask[ny * w + nx]) return true;
        }
        return false;
    }

    /// <summary>Rock tiles orthogonally connected to an iron marker (same rule as TileMap).</summary>
    private static bool[] IronMask(char[] grid, int w, int h, IReadOnlyList<TilePos> markers)
    {
        var iron = new bool[w * h];
        var stack = new Stack<int>();
        foreach (var m in markers)
        {
            if (m.X < 0 || m.Y < 0 || m.X >= w || m.Y >= h) continue;
            var s = m.Y * w + m.X;
            if (grid[s] != RockChar || iron[s]) continue;
            iron[s] = true;
            stack.Push(s);
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = i % w + d.X;
                    var ny = i / w + d.Y;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    var j = ny * w + nx;
                    if (iron[j] || grid[j] != RockChar) continue;
                    iron[j] = true;
                    stack.Push(j);
                }
            }
        }
        return iron;
    }

    /// <summary>Rock, tiles 8-adjacent to the iron mountain, keep-clear discs and the map border.</summary>
    private static bool[] Forbidden(char[] grid, bool[] mask, bool[] iron, int w, int h, RiverCarveOptions o)
    {
        var n = w * h;
        var forbidden = new bool[n];
        for (var i = 0; i < n; i++)
        {
            var x = i % w;
            var y = i / w;
            if (!mask[i] || !IsLandChar(grid[i]) || x == 0 || y == 0 || x == w - 1 || y == h - 1) { forbidden[i] = true; continue; }
            if (o.Domain is { } dom && !InDomainCore(dom, mask, x, y, w, h)) { forbidden[i] = true; continue; }
            foreach (var d in TilePos.AllNeighbours)
            {
                var j = (y + d.Y) * w + x + d.X;
                if (iron[j]) { forbidden[i] = true; break; }
            }
            if (forbidden[i]) continue;
            var p = new TilePos(x, y);
            foreach (var (centre, radius) in o.KeepClear)
                if (p.DistanceSquared(centre) <= radius * radius) { forbidden[i] = true; break; }
        }
        return forbidden;
    }

    /// <summary>Tile in the domain with no other island land within Chebyshev distance 2.</summary>
    private static bool InDomainCore(bool[] dom, bool[] mask, int x, int y, int w, int h)
    {
        if (!dom[y * w + x]) return false;
        for (var dy = -2; dy <= 2; dy++)
        for (var dx = -2; dx <= 2; dx++)
        {
            var nx = x + dx;
            var ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
            var j = ny * w + nx;
            if (mask[j] && !dom[j]) return false;
        }
        return true;
    }

    /// <summary>Uniform pick among the source candidates of a kind (row-major), -1 if there is none.</summary>
    private static int PickTile(Ctx c, RiverKind kind)
    {
        var n = c.W * c.H;
        var count = 0;
        for (var i = 0; i < n; i++)
            if (IsCandidate(c, kind, i)) count++;
        if (count == 0) return -1;
        var pick = c.Rng.Next(count);
        for (var i = 0; i < n; i++)
        {
            if (!IsCandidate(c, kind, i)) continue;
            if (pick-- == 0) return i;
        }
        return -1;
    }

    private static bool IsCandidate(Ctx c, RiverKind kind, int i)
    {
        if (c.Forbidden[i] || IsCarved(c.Grid[i])) return false;
        var min = kind == RiverKind.Mountain ? c.MountainMinDist : c.LakeMinDist;
        if (c.Dist[i] < min || NearCarved(c.Grid, i, c.W, c.H, kind == RiverKind.Lake ? 3 : 2)) return false;
        return kind != RiverKind.Mountain || AtMountain(c, i);
    }

    /// <summary>Beside a plain mountain (forbidden tiles already exclude the iron mountains).</summary>
    private static bool AtMountain(Ctx c, int i)
    {
        var x = i % c.W;
        var y = i / c.W;
        foreach (var d in TilePos.Orthogonal)
        {
            var j = (y + d.Y) * c.W + x + d.X;
            if (c.Mask[j] && c.Grid[j] == RockChar) return true;
        }
        return false;
    }

    private static bool IsCarved(char ch) => ch is RiverChar or LakeChar;

    /// <summary>Any already carved river or lake within Chebyshev distance <paramref name="r"/>.</summary>
    private static bool NearCarved(char[] grid, int i, int w, int h, int r = 2)
    {
        var x = i % w;
        var y = i / w;
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
        {
            var nx = x + dx;
            var ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
            if (IsCarved(grid[ny * w + nx])) return true;
        }
        return false;
    }

    private static CarvedRiver? MountainRiver(Ctx c, int source)
    {
        var path = Walk(c, c.Dist, [source], [source], avoid: null);
        if (path is null || path.Length < c.O.MinLength || path.Length > c.WaterLeft) return null;
        var river = new CarvedRiver(RiverKind.Mountain, path, []);
        return Usable(c, river) ? river : null;
    }

    /// <summary>A lake around <paramref name="centre"/> (<see cref="LakeOutline"/>), then a river from a lake-side head to the sea.
    /// Only the head touches the lake (the river leaves it straight).</summary>
    private static CarvedRiver? LakeRiver(Ctx c, int centre)
    {
        var max = Math.Min(c.O.LakeMaxSize, c.WaterLeft - c.O.MinLength);
        if (max < c.O.LakeMinSize) return null;
        var lake = LakeOutline.Draw(c.Grid, c.W, c.H, centre, c.O.LakeMinSize, max, c.Dist, i => LakeTileOk(c, i), c.Rng, out var shape);
        return lake is null ? null : LakeOutflow(c, lake, shape);
    }

    /// <summary>River from a lake-side head to the sea (only the head touches the lake).</summary>
    private static CarvedRiver? LakeOutflow(Ctx c, HashSet<int> inLake, LakeShape shape)
    {
        var w = c.W;
        // Head: a free tile next to the lake, nearest to the sea (random among the nearest).
        var heads = new List<int>();
        var bestDist = int.MaxValue;
        var sortedLake = inLake.ToArray();
        Array.Sort(sortedLake);
        var seen = new HashSet<int>();
        foreach (var t in sortedLake)
        foreach (var d in TilePos.Orthogonal)
        {
            var j = t + d.Y * w + d.X;
            if (inLake.Contains(j) || !seen.Add(j) || c.Forbidden[j] || IsCarved(c.Grid[j]) || NearCarved(c.Grid, j, w, c.H)) continue;
            if (c.Dist[j] < bestDist) { bestDist = c.Dist[j]; heads.Clear(); }
            if (c.Dist[j] == bestDist) heads.Add(j);
        }
        if (heads.Count == 0) return null;
        heads.Sort();
        var head = heads[c.Rng.Next(heads.Count)];

        var avoid = new bool[c.Grid.Length];
        AvoidAround(avoid, sortedLake, w);
        avoid[head] = false;
        var path = Walk(c, c.Dist, [head], [head], avoid);
        if (path is null || path.Length < c.O.MinLength || path.Length + sortedLake.Length > c.WaterLeft) return null;
        var river = new CarvedRiver(RiverKind.Lake, path, sortedLake) { Shape = shape };
        return Usable(c, river) ? river : null;
    }

    private static bool LakeTileOk(Ctx c, int j) =>
        !c.Forbidden[j] && !IsCarved(c.Grid[j]) && c.Dist[j] >= c.O.LakeCoastMin && !NearCarved(c.Grid, j, c.W, c.H, 3);

    private static void AvoidAround(bool[] avoid, IEnumerable<int> tiles, int w)
    {
        foreach (var t in tiles)
        {
            avoid[t] = true;
            foreach (var d in TilePos.AllNeighbours) avoid[t + d.Y * w + d.X] = true;
        }
    }

    // ------------------------------------------------------------------ arms and inflows (DD-166)

    /// <summary>Gives a river that fits an inflow, further outflows or a fork, as far as rules, mouths and water tiles allow.</summary>
    private static CarvedRiver Extend(Ctx c, CarvedRiver river)
    {
        var o = c.O;
        if (river.Kind == RiverKind.Lake && o.InflowChance > 0 && c.Rng.Chance(o.InflowChance)) river = WithInflow(c, river) ?? river;
        while (river.Mouths < o.MaxMouths && river.Mouths < c.MouthsLeft)
        {
            var next = river.Kind == RiverKind.Lake && c.Rng.Chance(o.OutflowChance) ? WithArm(c, river, fork: false) : null;
            if (next is null) break;
            river = next;
        }
        if (river.Mouths == 1 && river.Mouths < o.MaxMouths && river.Mouths < c.MouthsLeft && c.Rng.Chance(o.ForkChance)) river = WithArm(c, river, fork: true) ?? river;
        return river;
    }

    /// <summary>A second course to another stretch of the coast, from the lake or from a tile of the main course.</summary>
    private static CarvedRiver? WithArm(Ctx c, CarvedRiver river, bool fork)
    {
        var w = c.W;
        for (var attempt = 0; attempt < ArmTries; attempt++)
        {
            int from;
            if (fork)
            {
                var last = river.Path.Length - 1 - ForkFromSea;
                if (last < ForkFromHead) return null;
                from = river.Path[c.Rng.Next(ForkFromHead, last + 1)];
            }
            else from = river.Lake[river.Lake.Length / 2];
            var (ux, uy) = Directions[c.Rng.Next(Directions.Length)];
            var apart = true;
            foreach (var mouth in river.Arms.Select(a => a[^1]).Append(river.Path[^1]))
            {
                // A second outflow leaves in another direction (≥ 90°), a third one ≥ 60° aside, forks ≥ 45°.
                long dx = mouth % w - from % w, dy = mouth / w - from / w;
                var dot = dx * ux + dy * uy;
                var min = fork ? 2 : river.Arms.Count > 0 ? 4 : 0;
                apart &= dot <= 0 || (min > 0 && min * dot * dot < (dx * dx + dy * dy) * (ux * ux + uy * uy));
            }
            if (!apart || ConeDistance(c, from, ux, uy) is not { } dist) continue;

            var avoid = new bool[c.Grid.Length];
            HashSet<int> onPath;
            int start;
            if (fork)
            {
                var at = Array.IndexOf(river.Path, from);
                for (var k = 0; k < river.Path.Length; k++)
                    if (Math.Abs(k - at) > 1) AvoidAround(avoid, [river.Path[k]], w);
                AvoidAround(avoid, river.Lake, w);
                foreach (var t in river.Path) avoid[t] = true;
                onPath = [.. river.Path];
                start = from;
            }
            else
            {
                AvoidAround(avoid, river.Course, w);
                start = Head(c, river.Lake, dist, avoid);
                if (start < 0) continue;
                AvoidAround(avoid, river.Lake, w);
                avoid[start] = false;
                onPath = [start];
            }
            if (Walk(c, dist, [start], onPath, avoid) is not { } arm) continue;
            if (fork) arm = arm[1..];
            if (arm.Length < Math.Min(c.O.MinLength, ForkFromSea) || river.WaterTiles + arm.Length > c.WaterLeft) continue;
            var next = river with { Arms = [.. river.Arms, arm] };
            if (Usable(c, next)) return next;
        }
        return null;
    }

    /// <summary>Free tile beside the lake with the shortest way on <paramref name="dist"/>, random among the best, -1 if there is none.</summary>
    private static int Head(Ctx c, int[] lake, int[] dist, bool[] avoid)
    {
        var w = c.W;
        var heads = new SortedSet<int>();
        var best = int.MaxValue;
        foreach (var t in lake)
        foreach (var d in TilePos.Orthogonal)
        {
            var j = t + d.Y * w + d.X;
            if (dist[j] == 0 || dist[j] > best || avoid[j] || c.Forbidden[j] || Array.BinarySearch(lake, j) >= 0 || NearCarved(c.Grid, j, w, c.H)) continue;
            if (dist[j] < best) { best = dist[j]; heads.Clear(); }
            heads.Add(j);
        }
        return heads.Count == 0 ? -1 : heads.ElementAt(c.Rng.Next(heads.Count));
    }

    /// <summary>A river from a spring at a plain mountain nearby into the lake, on another side than the outflow.</summary>
    private static CarvedRiver? WithInflow(Ctx c, CarvedRiver river)
    {
        var w = c.W;
        var avoid = new bool[c.Grid.Length];
        AvoidAround(avoid, river.Course, w);
        foreach (var t in river.Lake) avoid[t] = true;
        var head = new TilePos(river.Path[0] % w, river.Path[0] / w);

        // Distance to the lake over free ground, 1 = beside it.
        var dist = new int[c.Grid.Length];
        var queue = new Queue<int>();
        foreach (var t in river.Lake)
        foreach (var d in TilePos.Orthogonal)
        {
            var j = t + d.Y * w + d.X;
            if (dist[j] != 0 || !Open(j) || new TilePos(j % w, j / w).ManhattanDistance(head) < InflowApart) continue;
            dist[j] = 1;
            queue.Enqueue(j);
        }
        // Sides where no inflow may end still lie beside the lake: no river runs along them.
        AvoidBesideLake();
        var springs = new List<int>();
        while (queue.TryDequeue(out var i))
        {
            if (dist[i] >= InflowMin && AtMountain(c, i)) springs.Add(i);
            if (dist[i] >= InflowMax) continue;
            foreach (var d in TilePos.Orthogonal)
            {
                var j = i + d.Y * w + d.X;
                if (dist[j] != 0 || !Open(j) || c.Dist[j] < 3) continue;
                dist[j] = dist[i] + 1;
                queue.Enqueue(j);
            }
        }
        if (springs.Count == 0) return null;
        for (var i = 0; i < dist.Length; i++)
            if (dist[i] == 0) avoid[i] = true;
        for (var attempt = 0; attempt < ArmTries; attempt++)
        {
            var spring = springs[c.Rng.Next(springs.Count)];
            if (Walk(c, dist, [spring], [spring], avoid) is not { } path || path.Length < InflowMin || river.WaterTiles + path.Length > c.WaterLeft) continue;
            var next = river with { Inflow = path };
            if (Usable(c, next)) return next;
        }
        return null;

        bool Open(int j) => !avoid[j] && !c.Forbidden[j] && !NearCarved(c.Grid, j, w, c.H);

        void AvoidBesideLake()
        {
            foreach (var t in river.Lake)
            foreach (var d in TilePos.Orthogonal)
                if (dist[t + d.Y * w + d.X] == 0) avoid[t + d.Y * w + d.X] = true;
        }
    }

    /// <summary>Integer directions of arms (16 compass points, no trig).</summary>
    private static readonly (int X, int Y)[] Directions =
    [
        (1, 0), (2, 1), (1, 1), (1, 2), (0, 1), (-1, 2), (-1, 1), (-2, 1),
        (-1, 0), (-2, -1), (-1, -1), (-1, -2), (0, -1), (1, -2), (1, -1), (2, -1),
    ];

    /// <summary>4-connected distance inside the island to the coast tiles (sea distance 1) that lie in the 45°
    /// cone around (ux, uy) seen from <paramref name="from"/>; null if the cone holds no coast. Integer maths.</summary>
    private static int[]? ConeDistance(Ctx c, int from, int ux, int uy)
    {
        var w = c.W;
        var n = c.Grid.Length;
        var fx = from % w;
        var fy = from / w;
        long u2 = ux * ux + uy * uy;
        var dist = new int[n];
        var queue = new Queue<int>();
        for (var i = 0; i < n; i++)
        {
            if (c.Dist[i] != 1) continue;
            long dx = i % w - fx;
            long dy = i / w - fy;
            var dot = dx * ux + dy * uy;
            // cos(angle) ≥ √½  ⇔  dot > 0 and 2·dot² ≥ |d|²·|u|².
            if (dot <= 0 || 2 * dot * dot < (dx * dx + dy * dy) * u2) continue;
            dist[i] = 1;
            queue.Enqueue(i);
        }
        if (queue.Count == 0) return null;
        while (queue.TryDequeue(out var i))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % w + d.X;
                var ny = i / w + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= c.H) continue;
                var j = ny * w + nx;
                if (!c.Mask[j] || dist[j] != 0) continue;
                dist[j] = dist[i] + 1;
                queue.Enqueue(j);
            }
        }
        if (dist[from] == 0) return null;
        return dist;
    }

    /// <summary>Downhill walk on <paramref name="dist"/> (never rises, at most 2 level steps in a row, roulette
    /// over a heading bonus and jitter) from the last tile of <paramref name="start"/> until it reaches a target
    /// coast tile (dist 1); no other river tile touches the sea.</summary>
    private static int[]? Walk(Ctx c, int[] dist, List<int> start, HashSet<int> onPath, bool[]? avoid)
    {
        var w = c.W;
        var heading = -1;
        var straight = 0;
        var path = new List<int>(start);
        foreach (var t in start) onPath.Add(t);
        var equalSteps = 0;
        var cur = path[^1];
        Span<int> cand = stackalloc int[4];
        Span<double> weight = stackalloc double[4];
        while (dist[cur] != 1)
        {
            if (path.Count >= c.O.MaxLength) return null;
            var cx = cur % w;
            var cy = cur / w;
            var count = 0;
            var sum = 0.0;
            for (var k = 0; k < 4; k++)
            {
                var d = TilePos.Orthogonal[k];
                var j = (cy + d.Y) * w + cx + d.X;
                if (c.Forbidden[j] || avoid?[j] == true || onPath.Contains(j) || dist[j] > dist[cur]) continue;
                // Only the mouth touches the sea (cone fields: no river along a shore outside the cone).
                if (dist[j] != 1 && c.Dist[j] == 1) continue;
                var equal = dist[j] == dist[cur];
                if (equal && equalSteps >= MaxEqualSteps) continue;
                if (NearCarved(c.Grid, j, w, c.H) || TouchesOwnPath(onPath, j, cur, w)) continue;
                // Heading bonus keeps the course coherent; after MaxStraight steps it turns into a malus, so
                // rivers bend instead of running ruler-straight down the distance gradient.
                var tired = straight >= MaxStraight;
                var wgt = equal ? (tired ? 0.8 : 0.3)
                    : (k == heading ? (tired ? 0.35 : 1.8) : 1.0) + c.Rng.NextDouble() * 0.6;
                cand[count] = k;
                weight[count] = wgt;
                sum += wgt;
                count++;
            }
            if (count == 0) return null;
            var r = c.Rng.NextDouble() * sum;
            var chosen = count - 1;
            for (var q = 0; q < count; q++)
            {
                r -= weight[q];
                if (r < 0) { chosen = q; break; }
            }
            var dir = TilePos.Orthogonal[cand[chosen]];
            var next = (cy + dir.Y) * w + cx + dir.X;
            equalSteps = dist[next] == dist[cur] ? equalSteps + 1 : 0;
            straight = cand[chosen] == heading ? straight + 1 : 1;
            heading = cand[chosen];
            cur = next;
            path.Add(cur);
            onPath.Add(cur);
        }
        return path.ToArray();
    }

    /// <summary>Keeps the river one tile wide: the next tile may only touch the current tile of its own path.</summary>
    private static bool TouchesOwnPath(HashSet<int> onPath, int j, int cur, int w)
    {
        foreach (var d in TilePos.Orthogonal)
        {
            var k = j + d.Y * w + d.X;
            if (k != cur && onPath.Contains(k)) return true;
        }
        return false;
    }

    /// <summary>Simulates the river (and lake) on a scratch copy: no cut-off region below MinRegion, the harbour region keeps its share of
    /// the building land and at least 3 iron mine faces. Rivers with several mouths or an inflow may split the island: harbour side ≥
    /// <see cref="RiverCarveOptions.SplitHarbourShareMin"/>, every side ≥ <see cref="RiverCarveOptions.SplitMinSideShare"/>.</summary>
    private static bool Usable(Ctx c, CarvedRiver river)
    {
        var split = river.Mouths > 1 || river.Inflow.Length > 0;
        var w = c.W;
        var h = c.H;
        var n = w * h;
        var o = c.O;
        var mask = c.Mask;
        if (o.Domain is { } dom)
        {
            // Region land only: cut-off pieces and the harbour share are measured inside the region.
            mask = (bool[])mask.Clone();
            for (var i = 0; i < n; i++) mask[i] &= dom[i];
        }
        var scratch = (char[])c.Grid.Clone();
        foreach (var i in river.Lake) scratch[i] = LakeChar;
        foreach (var i in river.Course) scratch[i] = RiverChar;

        var comp = new int[n];
        Array.Fill(comp, -1);
        var sizes = new List<int>();
        var stack = new Stack<int>();
        var totalLand = 0;
        for (var s = 0; s < n; s++)
        {
            if (!mask[s] || !IsLandChar(scratch[s]) || comp[s] >= 0) continue;
            var id = sizes.Count;
            var size = 0;
            comp[s] = id;
            stack.Push(s);
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                size++;
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = i % w + d.X;
                    var ny = i / w + d.Y;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    var j = ny * w + nx;
                    if (comp[j] >= 0 || !mask[j] || !IsLandChar(scratch[j])) continue;
                    comp[j] = id;
                    stack.Push(j);
                }
            }
            sizes.Add(size);
            totalLand += size;
        }

        var minRegion = split ? Math.Max(o.MinRegion, o.SplitMinSideShare * totalLand) : o.MinRegion;
        foreach (var i in river.Course.Concat(river.Lake))
        foreach (var d in TilePos.Orthogonal)
        {
            var nx = i % w + d.X;
            var ny = i / w + d.Y;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
            var j = ny * w + nx;
            if (comp[j] < 0) continue;
            if (sizes[comp[j]] < minRegion) return false;
            if (o.KeepWhole && river.Inflow.Length > 0 && c.HarbourTile >= 0 && comp[j] != comp[c.HarbourTile]) return false;
        }

        if (c.HarbourTile < 0 || comp[c.HarbourTile] < 0) return true;
        var harbour = comp[c.HarbourTile];
        if (sizes[harbour] < (split ? o.SplitHarbourShareMin : o.HarbourShareMin) * totalLand) return false;
        if (!c.CheckIron) return true;

        // Iron faces: building tiles of the harbour region next to iron rock (mine entrances).
        var faces = 0;
        for (var i = 0; i < n; i++)
        {
            if (comp[i] != harbour) continue;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % w + d.X;
                var ny = i / w + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !c.Iron[ny * w + nx]) continue;
                faces++;
                break;
            }
        }
        return faces >= 3;
    }
}

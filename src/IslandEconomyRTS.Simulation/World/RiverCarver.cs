using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-017 river source kinds. Every river has a visible origin; none starts or ends inland in nothing.</summary>
public enum RiverKind
{
    /// <summary>Springs 4-adjacent to a plain (non-iron) mountain and flows to the sea.</summary>
    Mountain,
    /// <summary>Flows out of an inland lake to the sea (grown ponds 3–9 tiles; DD-018 round lakes 12–45 tiles by island class).</summary>
    Lake,
    /// <summary>Cuts the island from coast to coast (both ends at the sea).</summary>
    Through,
}

/// <summary>One carved river: tile indices along the river (Mountain/Lake: head to mouth, Through: mouth to
/// mouth) and, for <see cref="RiverKind.Lake"/>, the lake tiles (empty otherwise).</summary>
public sealed record CarvedRiver(RiverKind Kind, int[] Path, int[] Lake);

/// <summary>Options for <see cref="RiverCarver.Carve"/>. Technical defaults (DD-016, DD-017), not balance.</summary>
public sealed record RiverCarveOptions
{
    /// <summary>Lower bound of the random river target (the carved count may still be lower if no path fits).</summary>
    public int MinRivers { get; init; }

    /// <summary>Upper bound of the random river target, see <see cref="RiverCarver.MaxRiversFor"/>.</summary>
    public int MaxRivers { get; init; }

    /// <summary>Forced kinds (MapGen showcase): when set, the carver tries exactly these rivers in this order
    /// (ignoring Min/MaxRivers and the weights) and skips a kind that does not fit instead of falling back.</summary>
    public IReadOnlyList<RiverKind>? Kinds { get; init; }

    /// <summary>Kind weights for the seeded pick among the feasible kinds (DD-017 defaults 0.5 / 0.3 / 0.2).</summary>
    public double MountainWeight { get; init; } = 0.5;
    public double LakeWeight { get; init; } = 0.3;
    public double ThroughWeight { get; init; } = 0.2;

    /// <summary>Iron deposit markers (rock tiles). Their orthogonally connected mountain is the iron mountain;
    /// rivers and lakes keep one tile off it so every mine entrance stays.</summary>
    public IReadOnlyList<TilePos> IronMarkers { get; init; } = [];

    /// <summary>Discs rivers and lakes must not enter. The first one is the harbour: its land component must keep
    /// <see cref="HarbourShareMin"/> of the island's building land and the iron mine faces.</summary>
    public IReadOnlyList<(TilePos Centre, int Radius)> KeepClear { get; init; } = [];

    public int MinLength { get; init; } = 6;

    /// <summary>Longest river (a through river may use this for each half).</summary>
    public int MaxLength { get; init; } = 48;

    /// <summary>Smallest land region a river may cut off.</summary>
    public int MinRegion { get; init; } = 60;

    public double HarbourShareMin { get; init; } = 0.55;

    /// <summary>Through rivers split the island in two: the harbour side keeps at least this share of the
    /// building land (and the ≥ 3 iron mine faces), the far side at least <see cref="ThroughMinSideShare"/>.</summary>
    public double ThroughHarbourShareMin { get; init; } = 0.5;
    public double ThroughMinSideShare { get; init; } = 0.15;

    public int LakeMinSize { get; init; } = 3;
    public int LakeMaxSize { get; init; } = 9;

    /// <summary>DD-018 round organic lakes: a target size in [LakeMinSize, LakeMaxSize] filled by a disc outline
    /// with 2nd/3rd harmonic wobble (no bars, no tails). Default false keeps the grown ponds (MapGen, Four Isles).</summary>
    public bool RoundLakes { get; init; }

    /// <summary>Round lakes: smallest sea distance of the lake centre beyond the lake radius.</summary>
    public int LakeCoastMin { get; init; } = 4;

    /// <summary>DD-018 shared continents: only this region (true tiles) may hold rivers and lakes, 2 tiles off its
    /// border; harbour and cut-off rules count the region's land only. Null = the whole island.</summary>
    public bool[]? Domain { get; init; }

    /// <summary>Source attempts per wanted river and kind.</summary>
    public int SourceTries { get; init; } = 16;
}

/// <summary>DD-016/DD-017: deterministic river carver used by MapGen and the runtime map generator. Works on a
/// raw terrain char grid (legend chars <c>g f r w l</c>; anything outside <c>inIsland</c> counts as sea) before the
/// beach pass. Each river is a <see cref="RiverKind"/>: it springs at a plain mountain, flows out of a small lake
/// or crosses the island from coast to coast. Integer BFS, <see cref="SimRandom"/>, fixed neighbour order and
/// row-major scans only, so the result is identical on all platforms.</summary>
public static class RiverCarver
{
    public const char RiverChar = 'w';
    public const char LakeChar = 'l';
    private const char GrassChar = 'g', ForestChar = 'f', RockChar = 'r';
    private const int MaxEqualSteps = 2;
    private const int MaxStraight = 4;
    private const int LakeTileMinDist = 3;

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
        public int InteriorMinDist { get; init; }
        /// <summary>Lake centre: InteriorMinDist, for round lakes at least the smallest lake radius + coast margin.</summary>
        public int LakeMinDist { get; init; }
        public int ThroughMinDist { get; init; }
        public int HarbourTile { get; init; } = -1;
        public bool CheckIron { get; init; }
    }

    /// <summary>Carves up to a random target in [MinRivers, MaxRivers] rivers (or the forced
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
            InteriorMinDist = Math.Max(4, maxDist / 2),
            LakeMinDist = o.RoundLakes
                ? Math.Max(Math.Max(4, maxDist / 2), (int)Math.Ceiling(Math.Sqrt(o.LakeMinSize / Math.PI)) + o.LakeCoastMin)
                : Math.Max(4, maxDist / 2),
            ThroughMinDist = Math.Max(4, maxDist / 3),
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
        var available = new List<RiverKind>(3);
        if (o.MountainWeight > 0) available.Add(RiverKind.Mountain);
        if (o.LakeWeight > 0) available.Add(RiverKind.Lake);
        if (o.ThroughWeight > 0) available.Add(RiverKind.Through);
        while (rivers.Count < target && available.Count > 0)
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

    private static double Weight(RiverKind k, RiverCarveOptions o) => k switch
    {
        RiverKind.Mountain => o.MountainWeight,
        RiverKind.Lake => o.LakeWeight,
        _ => o.ThroughWeight,
    };

    private static void Commit(Ctx c, CarvedRiver river, List<CarvedRiver> rivers)
    {
        foreach (var i in river.Lake) c.Grid[i] = LakeChar;
        foreach (var i in river.Path) c.Grid[i] = RiverChar;
        rivers.Add(river);
    }

    private static CarvedRiver? TryKind(Ctx c, RiverKind kind)
    {
        for (var attempt = 0; attempt < c.O.SourceTries; attempt++)
        {
            var source = PickTile(c, kind);
            if (source < 0) return null;
            var river = kind switch
            {
                RiverKind.Mountain => MountainRiver(c, source),
                RiverKind.Lake => LakeRiver(c, source),
                _ => ThroughRiver(c, source),
            };
            if (river is not null) return river;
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
        var min = kind switch
        {
            RiverKind.Mountain => c.MountainMinDist,
            RiverKind.Lake => c.LakeMinDist,
            _ => c.ThroughMinDist,
        };
        if (c.Dist[i] < min || NearCarved(c.Grid, i, c.W, c.H, kind == RiverKind.Lake ? 3 : 2)) return false;
        if (kind != RiverKind.Mountain) return true;
        var x = i % c.W;
        var y = i / c.W;
        foreach (var d in TilePos.Orthogonal)
        {
            var j = (y + d.Y) * c.W + x + d.X;
            if (c.Mask[j] && c.Grid[j] == RockChar) return true; // forbidden already excludes tiles next to iron rock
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
        if (path is null || path.Length < c.O.MinLength) return null;
        return Usable(c, path, [], through: false) ? new CarvedRiver(RiverKind.Mountain, path, []) : null;
    }

    /// <summary>A lake around <paramref name="centre"/> (grown pond or DD-018 round lake), then a river from a
    /// lake-side head to the sea. Only the head touches the lake (the river leaves it straight).</summary>
    private static CarvedRiver? LakeRiver(Ctx c, int centre)
    {
        var inLake = c.O.RoundLakes ? RoundLake(c, centre) : GrownLake(c, centre);
        if (inLake is null) return null;
        return LakeOutflow(c, inLake);
    }

    /// <summary>DD-016 pond: grows tile by tile from <paramref name="centre"/> (corner-weighted), rejects bars and tails.</summary>
    private static HashSet<int>? GrownLake(Ctx c, int centre)
    {
        var w = c.W;
        var size = c.Rng.Next(c.O.LakeMinSize, c.O.LakeMaxSize + 1);
        var lake = new List<int> { centre };
        var inLake = new HashSet<int> { centre };
        var frontier = new List<int>();
        var frontierSeen = new HashSet<int>();
        var weights = new List<int>();
        while (lake.Count < size)
        {
            frontier.Clear();
            frontierSeen.Clear();
            weights.Clear();
            var total = 0;
            foreach (var t in lake)
            foreach (var d in TilePos.Orthogonal)
            {
                var j = t + d.Y * w + d.X;
                if (inLake.Contains(j) || !frontierSeen.Add(j) || !LakeTileOk(c, j)) continue;
                var touching = 0;
                foreach (var e in TilePos.Orthogonal)
                    if (inLake.Contains(j + e.Y * w + e.X)) touching++;
                var wgt = touching * touching; // 1, 4, 9: prefer corners (round ponds), the outline check drops tails
                frontier.Add(j);
                weights.Add(wgt);
                total += wgt;
            }
            if (total == 0) break;
            var pick = c.Rng.Next(total);
            for (var k = 0; k < frontier.Count; k++)
            {
                pick -= weights[k];
                if (pick >= 0) continue;
                lake.Add(frontier[k]);
                inLake.Add(frontier[k]);
                break;
            }
        }
        if (lake.Count < c.O.LakeMinSize) return null;
        int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
        foreach (var t in lake)
        {
            minX = Math.Min(minX, t % w);
            maxX = Math.Max(maxX, t % w);
            minY = Math.Min(minY, t / w);
            maxY = Math.Max(maxY, t / w);
        }
        if (maxX == minX || maxY == minY) return null; // straight bar
        // Compact pond: outline at most 2 edges longer than the shortest possible for this size (no tails).
        var perimeter = 0;
        foreach (var t in lake)
        foreach (var d in TilePos.Orthogonal)
            if (!inLake.Contains(t + d.Y * w + d.X)) perimeter++;
        var side = 0;
        while (side * side < 4 * lake.Count) side++;
        if (perimeter > 2 * side + 2) return null;
        return inLake;
    }

    /// <summary>River from a lake-side head to the sea (only the head touches the lake).</summary>
    private static CarvedRiver? LakeOutflow(Ctx c, HashSet<int> inLake)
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
        foreach (var t in inLake)
        {
            avoid[t] = true;
            foreach (var d in TilePos.AllNeighbours) avoid[t + d.Y * w + d.X] = true;
        }
        avoid[head] = false;
        var path = Walk(c, c.Dist, [head], [head], avoid);
        if (path is null || path.Length < c.O.MinLength) return null;
        return Usable(c, path, sortedLake, through: false) ? new CarvedRiver(RiverKind.Lake, path, sortedLake) : null;
    }

    private static bool LakeTileOk(Ctx c, int j) =>
        !c.Forbidden[j] && !IsCarved(c.Grid[j]) && c.Dist[j] >= LakeTileMinDist && !NearCarved(c.Grid, j, c.W, c.H, 3);

    /// <summary>DD-018 round organic lake: target T in [LakeMinSize, LakeMaxSize] (shrunk so the radius keeps
    /// <see cref="RiverCarveOptions.LakeCoastMin"/> tiles of land to the coast), outline r(θ) = r_L·(1 + a₂ sin(2θ+φ₂) +
    /// a₃ sin(3θ+φ₃)) by recurrence (no trig), tiles taken by d/r(θ) (index tie-break) while they pass the lake tile
    /// rules. Accepted only if 4-connected, every tile has ≥ 2 lake neighbours, bbox aspect ≤ 1.7 and the outline
    /// is at most 1.3 × that of a square of T tiles.</summary>
    private static HashSet<int>? RoundLake(Ctx c, int centre)
    {
        var w = c.W;
        var target = c.Rng.Next(c.O.LakeMinSize, c.O.LakeMaxSize + 1);
        var room = c.Dist[centre] - c.O.LakeCoastMin;
        if (room <= 0) return null;
        target = Math.Min(target, (int)Math.Floor(Math.PI * room * room));
        if (target < c.O.LakeMinSize) return null;
        var rl = Math.Sqrt(target / Math.PI);
        var a2 = c.Rng.NextDouble() * 0.15;
        var a3 = c.Rng.NextDouble() * 0.10;
        var (p2c, p2s) = IslandPainter.RandomUnit(c.Rng);
        var (p3c, p3s) = IslandPainter.RandomUnit(c.Rng);

        var cx = centre % w;
        var cy = centre / w;
        var reach = (int)Math.Ceiling(rl) + 3;
        var keyed = new List<(double Key, int Index)>();
        for (var y = Math.Max(1, cy - reach); y <= Math.Min(c.H - 2, cy + reach); y++)
        for (var x = Math.Max(1, cx - reach); x <= Math.Min(w - 2, cx + reach); x++)
        {
            var dx = (double)(x - cx);
            var dy = (double)(y - cy);
            var d2 = dx * dx + dy * dy;
            if (d2 > (rl + 3) * (rl + 3)) continue;
            var key = 0.0;
            if (d2 > 0)
            {
                var d = Math.Sqrt(d2);
                var co = dx / d;
                var si = dy / d;
                var c2 = co * co - si * si;
                var s2 = 2 * co * si;
                var c3 = co * c2 - si * s2;
                var s3 = si * c2 + co * s2;
                // sin(kθ + φ) = sin kθ cos φ + cos kθ sin φ, phases as unit vectors (cos φ, sin φ).
                var r = rl * (1 + a2 * (s2 * p2c + c2 * p2s) + a3 * (s3 * p3c + c3 * p3s));
                key = d / r;
            }
            keyed.Add((key, y * w + x));
        }
        keyed.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Index.CompareTo(b.Index));

        var lake = new HashSet<int>();
        foreach (var (_, i) in keyed)
        {
            if (lake.Count >= target) break;
            if (LakeTileOk(c, i)) lake.Add(i);
        }
        if (lake.Count < target || !lake.Contains(centre)) return null;
        return CompactLake(lake, w) ? lake : null;
    }

    /// <summary>Round lake shape rules: one 4-component, ≥ 2 lake neighbours per tile, bbox aspect ≤ 1.7,
    /// perimeter ≤ 1.3 · 2⌈2√T⌉.</summary>
    internal static bool CompactLake(HashSet<int> lake, int w)
    {
        int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
        var perimeter = 0;
        foreach (var t in lake)
        {
            minX = Math.Min(minX, t % w);
            maxX = Math.Max(maxX, t % w);
            minY = Math.Min(minY, t / w);
            maxY = Math.Max(maxY, t / w);
            var neighbours = 0;
            foreach (var d in TilePos.Orthogonal)
                if (lake.Contains(t + d.Y * w + d.X)) neighbours++;
            if (neighbours < 2) return false;
            perimeter += 4 - neighbours;
        }
        var bw = maxX - minX + 1;
        var bh = maxY - minY + 1;
        if (Math.Max(bw, bh) * 10 > 17 * Math.Min(bw, bh)) return false;
        if (perimeter * 10 > 13 * 2 * (int)Math.Ceiling(2 * Math.Sqrt(lake.Count))) return false;

        var first = lake.Min();
        var seen = new HashSet<int> { first };
        var stack = new Stack<int>();
        stack.Push(first);
        while (stack.TryPop(out var i))
        foreach (var d in TilePos.Orthogonal)
        {
            var j = i + d.Y * w + d.X;
            if (lake.Contains(j) && seen.Add(j)) stack.Push(j);
        }
        return seen.Count == lake.Count;
    }

    /// <summary>Integer directions for through rivers (16 compass points, no trig).</summary>
    private static readonly (int X, int Y)[] Directions =
    [
        (1, 0), (2, 1), (1, 1), (1, 2), (0, 1), (-1, 2), (-1, 1), (-2, 1),
        (-1, 0), (-2, -1), (-1, -1), (-1, -2), (0, -1), (1, -2), (1, -1), (2, -1),
    ];

    /// <summary>Coast to coast through <paramref name="centre"/> along a random direction u: each half walks
    /// downhill on the distance to the coast inside a 45° cone (+u, then -u), so the halves form one line across
    /// the island instead of both running to the nearest shore. Mouth → centre → mouth.</summary>
    private static CarvedRiver? ThroughRiver(Ctx c, int centre)
    {
        var w = c.W;
        var (ux, uy) = Directions[c.Rng.Next(Directions.Length)];
        var distA = ConeDistance(c, centre, ux, uy);
        if (distA is null) return null;
        var a = Walk(c, distA, [centre], [centre], avoid: null);
        if (a is null) return null;
        var distB = ConeDistance(c, centre, -ux, -uy);
        if (distB is null) return null;
        // The second half keeps one tile off the first half, except right at the centre.
        var avoid = new bool[c.Grid.Length];
        for (var k = 2; k < a.Length; k++)
        foreach (var d in TilePos.AllNeighbours)
            avoid[a[k] + d.Y * w + d.X] = true;
        foreach (var t in a) avoid[t] = true;
        var b = Walk(c, distB, [centre], new HashSet<int>(a), avoid);
        if (b is null) return null;
        var path = new int[a.Length + b.Length - 1];
        for (var k = 0; k < b.Length - 1; k++) path[k] = b[b.Length - 1 - k];
        Array.Copy(a, 0, path, b.Length - 1, a.Length);
        if (path.Length < c.O.MinLength) return null;
        return Usable(c, path, [], through: true) ? new CarvedRiver(RiverKind.Through, path, []) : null;
    }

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

    /// <summary>Simulates the river (and lake) on a scratch copy: no cut-off region below MinRegion, the harbour
    /// region keeps its share of the building land and at least 3 iron mine faces. Through rivers split the
    /// island: harbour side ≥ <see cref="RiverCarveOptions.ThroughHarbourShareMin"/>, every side ≥
    /// <see cref="RiverCarveOptions.ThroughMinSideShare"/>; the iron faces must stay on the harbour side.</summary>
    private static bool Usable(Ctx c, int[] path, int[] lake, bool through)
    {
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
        foreach (var i in lake) scratch[i] = LakeChar;
        foreach (var i in path) scratch[i] = RiverChar;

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

        var minRegion = through ? Math.Max(o.MinRegion, o.ThroughMinSideShare * totalLand) : o.MinRegion;
        foreach (var cut in new[] { path, lake })
        foreach (var i in cut)
        foreach (var d in TilePos.Orthogonal)
        {
            var nx = i % w + d.X;
            var ny = i / w + d.Y;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
            var j = ny * w + nx;
            if (comp[j] >= 0 && sizes[comp[j]] < minRegion) return false;
        }

        if (c.HarbourTile < 0 || comp[c.HarbourTile] < 0) return true;
        var harbour = comp[c.HarbourTile];
        if (sizes[harbour] < (through ? o.ThroughHarbourShareMin : o.HarbourShareMin) * totalLand) return false;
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

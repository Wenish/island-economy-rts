using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Options for <see cref="RiverCarver.Carve"/>. Technical defaults (DD-016), not balance.</summary>
public sealed record RiverCarveOptions
{
    /// <summary>Lower bound of the random river target (the carved count may still be lower if no path fits).</summary>
    public int MinRivers { get; init; }

    /// <summary>Upper bound of the random river target, see <see cref="RiverCarver.MaxRiversFor"/>.</summary>
    public int MaxRivers { get; init; }

    /// <summary>Iron deposit markers (rock tiles). Their orthogonally connected mountain is the iron mountain;
    /// rivers keep one tile off it so every mine entrance stays.</summary>
    public IReadOnlyList<TilePos> IronMarkers { get; init; } = [];

    /// <summary>Discs rivers must not enter. The first one is the harbour: its land component must keep
    /// <see cref="HarbourShareMin"/> of the island's building land and the iron mine faces.</summary>
    public IReadOnlyList<(TilePos Centre, int Radius)> KeepClear { get; init; } = [];

    public int MinLength { get; init; } = 6;
    public int MaxLength { get; init; } = 48;

    /// <summary>Smallest land region a river may cut off.</summary>
    public int MinRegion { get; init; } = 60;

    public double HarbourShareMin { get; init; } = 0.55;

    /// <summary>Source attempts per wanted river.</summary>
    public int SourceTries { get; init; } = 16;
}

/// <summary>DD-016: deterministic river carver used by MapGen and the runtime map generator. Works on a raw
/// terrain char grid (legend chars <c>g f r w</c>; anything outside <c>inIsland</c> counts as sea) before the
/// beach pass. Integer BFS, <see cref="SimRandom"/>, fixed neighbour order and row-major scans only, so the
/// result is identical on all platforms.</summary>
public static class RiverCarver
{
    public const char RiverChar = 'w';
    private const char GrassChar = 'g', ForestChar = 'f', RockChar = 'r';
    private const int MaxEqualSteps = 2;

    /// <summary>Island size classes (land tiles): non-settleable or &lt;150 → 0, small &lt;500 → 1,
    /// medium &lt;1200 → 2, large → 3.</summary>
    public static int MaxRiversFor(int landTiles, bool settleable) => !settleable || landTiles < 150 ? 0
        : landTiles < 500 ? 1
        : landTiles < 1200 ? 2
        : 3;

    /// <summary>Carves up to a random target in [MinRivers, MaxRivers] rivers into <paramref name="grid"/>
    /// (writes <see cref="RiverChar"/>) and returns each river as tile indices from source to mouth.</summary>
    public static IReadOnlyList<int[]> Carve(char[] grid, int w, int h, Func<int, bool> inIsland, RiverCarveOptions o, SimRandom rng)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Length != w * h) throw new ArgumentException("Grid size mismatch.", nameof(grid));
        var rivers = new List<int[]>();
        if (o.MaxRivers <= 0) return rivers;
        var target = rng.Next(Math.Max(0, o.MinRivers), Math.Max(o.MinRivers, o.MaxRivers) + 1);
        if (target == 0) return rivers;

        var n = w * h;
        var mask = new bool[n];
        for (var i = 0; i < n; i++) mask[i] = inIsland(i);

        var dist = SeaDistance(mask, w, h);
        var iron = IronMask(grid, w, h, o.IronMarkers);
        var forbidden = Forbidden(grid, mask, iron, w, h, o);
        var maxDist = 0;
        for (var i = 0; i < n; i++)
            if (dist[i] > maxDist) maxDist = dist[i];
        var minSourceDist = Math.Max(4, maxDist / 2);

        var harbourTile = -1;
        if (o.KeepClear.Count > 0)
        {
            var c = o.KeepClear[0].Centre;
            var best = int.MaxValue;
            for (var i = 0; i < n; i++)
            {
                if (!mask[i] || !IsLandChar(grid[i])) continue;
                var p = new TilePos(i % w, i / w);
                var d = p.DistanceSquared(c);
                if (d < best) { best = d; harbourTile = i; }
            }
        }
        var checkIron = harbourTile >= 0 && o.IronMarkers.Count > 0;

        var tries = target * o.SourceTries;
        for (var attempt = 0; attempt < tries && rivers.Count < target; attempt++)
        {
            var source = PickSource(grid, mask, forbidden, dist, minSourceDist, w, h, rng);
            if (source < 0) break;
            var path = Walk(grid, mask, forbidden, dist, source, w, h, o, rng);
            if (path is null) continue;
            if (!Usable(grid, mask, iron, path, w, h, o, harbourTile, checkIron)) continue;
            foreach (var i in path) grid[i] = RiverChar;
            rivers.Add(path);
        }
        return rivers;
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

    private static int PickSource(char[] grid, bool[] mask, bool[] forbidden, int[] dist, int minDist, int w, int h, SimRandom rng)
    {
        var total = 0;
        var n = w * h;
        var weights = new int[n];
        for (var i = 0; i < n; i++)
        {
            weights[i] = SourceWeight(grid, mask, forbidden, dist, minDist, i, w);
            total += weights[i];
        }
        if (total == 0) return -1;
        var pick = rng.Next(total);
        for (var i = 0; i < n; i++)
        {
            pick -= weights[i];
            if (pick < 0) return i;
        }
        return -1;
    }

    private static int SourceWeight(char[] grid, bool[] mask, bool[] forbidden, int[] dist, int minDist, int i, int w)
    {
        if (forbidden[i] || dist[i] < minDist || NearRiver(grid, i, w, grid.Length / w)) return 0;
        var x = i % w;
        var y = i / w;
        foreach (var d in TilePos.Orthogonal)
        {
            var j = (y + d.Y) * w + x + d.X;
            if (mask[j] && grid[j] == RockChar) return 3; // forbidden already excludes tiles next to iron rock
        }
        return 1;
    }

    /// <summary>Any already carved river within Chebyshev distance 2.</summary>
    private static bool NearRiver(char[] grid, int i, int w, int h)
    {
        var x = i % w;
        var y = i / w;
        for (var dy = -2; dy <= 2; dy++)
        for (var dx = -2; dx <= 2; dx++)
        {
            var nx = x + dx;
            var ny = y + dy;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
            var j = ny * w + nx;
            if (grid[j] == RiverChar) return true;
        }
        return false;
    }

    private static int[]? Walk(char[] grid, bool[] mask, bool[] forbidden, int[] dist, int source, int w, int h, RiverCarveOptions o, SimRandom rng)
    {
        var path = new List<int> { source };
        var onPath = new HashSet<int> { source };
        var heading = -1;
        var equalSteps = 0;
        var cur = source;
        Span<int> cand = stackalloc int[4];
        Span<double> weight = stackalloc double[4];
        while (!TouchesSea(mask, cur, w, h))
        {
            if (path.Count >= o.MaxLength) return null;
            var cx = cur % w;
            var cy = cur / w;
            var count = 0;
            var sum = 0.0;
            for (var k = 0; k < 4; k++)
            {
                var d = TilePos.Orthogonal[k];
                var j = (cy + d.Y) * w + cx + d.X;
                if (forbidden[j] || onPath.Contains(j) || dist[j] > dist[cur]) continue;
                var equal = dist[j] == dist[cur];
                if (equal && equalSteps >= MaxEqualSteps) continue;
                if (NearRiver(grid, j, w, h) || TouchesOwnPath(onPath, j, cur, w)) continue;
                var wgt = equal ? 0.3 : 1.0 + (k == heading ? 0.8 : 0.0) + rng.NextDouble() * 0.6;
                cand[count] = k;
                weight[count] = wgt;
                sum += wgt;
                count++;
            }
            if (count == 0) return null;
            var r = rng.NextDouble() * sum;
            var chosen = count - 1;
            for (var c = 0; c < count; c++)
            {
                r -= weight[c];
                if (r < 0) { chosen = c; break; }
            }
            var dir = TilePos.Orthogonal[cand[chosen]];
            var next = (cy + dir.Y) * w + cx + dir.X;
            equalSteps = dist[next] == dist[cur] ? equalSteps + 1 : 0;
            heading = cand[chosen];
            cur = next;
            path.Add(cur);
            onPath.Add(cur);
        }
        return path.Count < o.MinLength ? null : path.ToArray();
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

    /// <summary>Simulates the river on a scratch copy: no cut-off region below MinRegion, the harbour region keeps
    /// its share of the building land and at least 3 iron mine faces.</summary>
    private static bool Usable(char[] grid, bool[] mask, bool[] iron, int[] path, int w, int h, RiverCarveOptions o, int harbourTile, bool checkIron)
    {
        var n = w * h;
        var scratch = (char[])grid.Clone();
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

        foreach (var i in path)
        foreach (var d in TilePos.Orthogonal)
        {
            var nx = i % w + d.X;
            var ny = i / w + d.Y;
            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
            var j = ny * w + nx;
            if (comp[j] >= 0 && sizes[comp[j]] < o.MinRegion) return false;
        }

        if (harbourTile < 0 || comp[harbourTile] < 0) return true;
        var harbour = comp[harbourTile];
        if (sizes[harbour] < o.HarbourShareMin * totalLand) return false;
        if (!checkIron) return true;

        // Iron faces: building tiles of the harbour region next to iron rock (mine entrances).
        var faces = 0;
        for (var i = 0; i < n; i++)
        {
            if (comp[i] != harbour) continue;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % w + d.X;
                var ny = i / w + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !iron[ny * w + nx]) continue;
                faces++;
                break;
            }
        }
        return faces >= 3;
    }
}

using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Smooth lattice value noise in [0,1) on <see cref="SimRandom"/> (port of MapGen's ValueNoise).
/// Only + - * / and Math.Floor, so the result is bit-identical on every platform.</summary>
internal sealed class SimValueNoise
{
    private const int N = 32;
    private readonly double[] _grid = new double[N * N];
    private readonly int _cell;

    public SimValueNoise(SimRandom rng, int cell)
    {
        _cell = cell;
        for (var i = 0; i < _grid.Length; i++) _grid[i] = rng.NextDouble();
    }

    private double G(int x, int y) => _grid[((y % N + N) % N) * N + ((x % N + N) % N)];

    public double At(int x, int y)
    {
        var fx = (double)x / _cell;
        var fy = (double)y / _cell;
        var x0 = (int)Math.Floor(fx);
        var y0 = (int)Math.Floor(fy);
        var tx = Smooth(fx - x0);
        var ty = Smooth(fy - y0);
        var a = Lerp(G(x0, y0), G(x0 + 1, y0), tx);
        var b = Lerp(G(x0, y0 + 1), G(x0 + 1, y0 + 1), tx);
        return Lerp(a, b, ty);
    }

    private static double Smooth(double v) => v * v * (3 - 2 * v);
    private static double Lerp(double a, double b, double v) => a + (b - a) * v;
}

/// <summary>One island being generated in local coordinates (legend chars <c>~ g f r w</c>, '~' = sea).</summary>
internal sealed class IslandSketch
{
    public required int W { get; init; }
    public required int H { get; init; }
    /// <summary>Geometric island centre in local coordinates (placement, rotation, bound). Land for
    /// <see cref="IslandPainter.Shape"/>; may be water on bay/lagoon archetypes (use the anchor then).</summary>
    public required int Cx { get; init; }
    public required int Cy { get; init; }
    public required double Radius { get; init; }
    public required char[] T { get; init; }
    /// <summary>Largest distance of a land tile from the centre (rounded up).</summary>
    public int BoundRadius { get; set; }
    public int Land { get; set; }
    /// <summary>Unit vector from the centre towards the harbour coast.</summary>
    public double Hx { get; set; } = 1;
    public double Hy { get; set; }
    public List<TilePos> Iron { get; } = [];
    public int PlainRidges { get; set; }
    public int Rivers { get; set; }
    /// <summary>Flood-fill anchor: a building tile, the most inland one nearest the centre (DD-018).</summary>
    public int AnchorX { get; set; }
    public int AnchorY { get; set; }
    /// <summary>Explicit harbour point (DD-018 shapes); null = legacy centre + 0.75 R · H.</summary>
    public TilePos? HarbourPoint { get; set; }
    public IslandSizeClass SizeClass { get; set; }
    public IslandArchetype Archetype { get; set; }
    /// <summary>Building regions (shared continents); empty = the whole island is one region.</summary>
    public List<RegionFrame> Regions { get; } = [];

    public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public bool IsLand(int i) => T[i] != '~';

    /// <summary>Harbour point: <see cref="HarbourPoint"/> if set, else centre + harbour direction · 0.75 R (as MapGen).</summary>
    public TilePos Harbour => HarbourPoint ?? new(Cx + (int)Math.Round(Hx * Radius * 0.75), Cy + (int)Math.Round(Hy * Radius * 0.75));
}

/// <summary>DD-016 runtime island painter: a trig-free port of tools/MapGen's Paint/Ridge. Island outline from
/// radial harmonics (cos/sin of kθ by Chebyshev recurrence from c = dx/d, s = dy/d, phases as random unit vectors)
/// plus value-noise bays, hand-like ridges as random-walk row spans, forest by value noise. Uses only + - * /,
/// Sqrt, Floor and Round, <see cref="SimRandom"/> and row-major scans, so every peer generates the same tiles.</summary>
internal static class IslandPainter
{
    private const char Sea = '~', Grass = 'g', Forest = 'f', Rock = 'r';
    private const int Harmonics = 7;
    private const double HarmonicAmp = 0.22, BayNoise = 0.30, RippleNoise = 0.12;

    /// <summary>Random unit vector (rejection sampling in the unit disc, normalised with Sqrt).</summary>
    public static (double X, double Y) RandomUnit(SimRandom rng)
    {
        while (true)
        {
            var x = rng.NextDouble() * 2 - 1;
            var y = rng.NextDouble() * 2 - 1;
            var l2 = x * x + y * y;
            if (l2 is > 1 or < 0.01) continue;
            var l = Math.Sqrt(l2);
            return (x / l, y / l);
        }
    }

    /// <summary>Outline of a new island with nominal radius <paramref name="radius"/>: one 4-connected land
    /// mass of grass without lakes.</summary>
    public static IslandSketch Shape(double radius, SimRandom rng)
    {
        var amps = new double[Harmonics + 1];
        var pc = new double[Harmonics + 1];
        var ps = new double[Harmonics + 1];
        for (var k = 2; k <= Harmonics; k++)
        {
            amps[k] = rng.NextDouble() * HarmonicAmp / (k - 1);
            (pc[k], ps[k]) = RandomUnit(rng);
        }
        var bays = new SimValueNoise(rng, 7);
        var ripple = new SimValueNoise(rng, 3);
        var reach = (int)Math.Ceiling(radius * 1.6) + 4;
        var size = 2 * reach + 1;
        var t = new char[size * size];
        Array.Fill(t, Sea);

        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = (double)(x - reach);
            var dy = (double)(y - reach);
            var d2 = dx * dx + dy * dy;
            if (d2 == 0) { t[y * size + x] = Grass; continue; }
            var d = Math.Sqrt(d2);
            var c = dx / d;
            var s = dy / d;
            // cos/sin of kθ by recurrence, starting at k = 1.
            var ck = c;
            var sk = s;
            var r = radius;
            for (var k = 2; k <= Harmonics; k++)
            {
                var nc = ck * c - sk * s;
                var ns = sk * c + ck * s;
                ck = nc;
                sk = ns;
                r += radius * amps[k] * (sk * pc[k] + ck * ps[k]); // sin(kθ + φ)
            }
            r += radius * (BayNoise * (bays.At(x, y) - 0.5) + RippleNoise * (ripple.At(x, y) - 0.5));
            if (d < r) t[y * size + x] = Grass;
        }

        var sketch = new IslandSketch { W = size, H = size, Cx = reach, Cy = reach, Radius = radius, T = t, AnchorX = reach, AnchorY = reach };
        KeepCentreComponent(sketch);
        FillLakes(sketch);
        Measure(sketch);
        return sketch;
    }

    private static void KeepCentreComponent(IslandSketch s)
    {
        var keep = new bool[s.T.Length];
        var stack = new Stack<int>();
        var start = s.Cy * s.W + s.Cx;
        keep[start] = true;
        stack.Push(start);
        while (stack.TryPop(out var i))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % s.W + d.X;
                var ny = i / s.W + d.Y;
                if (!s.In(nx, ny)) continue;
                var j = ny * s.W + nx;
                if (keep[j] || !s.IsLand(j)) continue;
                keep[j] = true;
                stack.Push(j);
            }
        }
        for (var i = 0; i < s.T.Length; i++)
            if (!keep[i]) s.T[i] = Sea;
    }

    /// <summary>Sea tiles not 4-connected to the grid border become grass (no inland lakes).</summary>
    private static void FillLakes(IslandSketch s)
    {
        var open = new bool[s.T.Length];
        var stack = new Stack<int>();
        for (var i = 0; i < s.T.Length; i++)
        {
            var x = i % s.W;
            var y = i / s.W;
            if ((x == 0 || y == 0 || x == s.W - 1 || y == s.H - 1) && !s.IsLand(i)) { open[i] = true; stack.Push(i); }
        }
        while (stack.TryPop(out var i))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % s.W + d.X;
                var ny = i / s.W + d.Y;
                if (!s.In(nx, ny)) continue;
                var j = ny * s.W + nx;
                if (open[j] || s.IsLand(j)) continue;
                open[j] = true;
                stack.Push(j);
            }
        }
        for (var i = 0; i < s.T.Length; i++)
            if (!s.IsLand(i) && !open[i]) s.T[i] = Grass;
    }

    internal static void Measure(IslandSketch s)
    {
        var land = 0;
        var maxD2 = 0;
        for (var i = 0; i < s.T.Length; i++)
        {
            if (!s.IsLand(i)) continue;
            land++;
            var dx = i % s.W - s.Cx;
            var dy = i / s.W - s.Cy;
            maxD2 = Math.Max(maxD2, dx * dx + dy * dy);
        }
        s.Land = land;
        s.BoundRadius = (int)Math.Ceiling(Math.Sqrt(maxD2));
    }

    /// <summary>4-connected distance to the sea (1 = touches the sea, 0 = sea).</summary>
    public static int[] SeaDistance(IslandSketch s)
    {
        var dist = new int[s.T.Length];
        var queue = new Queue<int>();
        for (var i = 0; i < s.T.Length; i++)
        {
            if (!s.IsLand(i)) continue;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % s.W + d.X;
                var ny = i / s.W + d.Y;
                if (s.In(nx, ny) && s.IsLand(ny * s.W + nx)) continue;
                dist[i] = 1;
                queue.Enqueue(i);
                break;
            }
        }
        while (queue.TryDequeue(out var i))
        {
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = i % s.W + d.X;
                var ny = i / s.W + d.Y;
                if (!s.In(nx, ny)) continue;
                var j = ny * s.W + nx;
                if (!s.IsLand(j) || dist[j] != 0) continue;
                dist[j] = dist[i] + 1;
                queue.Enqueue(j);
            }
        }
        return dist;
    }

    /// <summary>Adds one mountain ridge (5–7 rows, 3–7 wide, random-walk edges, horizontal or vertical) at
    /// 0.35–0.6 R from the centre on the side facing away from the harbour (≥ 90°). Rock stays ≥ 3 tiles off the
    /// coast, ≥ 9 from the harbour point and keeps a grass ring to other ridges (separate mountains).
    /// Iron ridges get their deposit marker in the middle. Returns false if no spot fitted.</summary>
    public static bool AddRidge(IslandSketch s, int[] seaDist, bool iron, SimRandom rng, int maxRows = 7)
    {
        var harbour = s.Harbour;
        var tiles = new List<int>(64);
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var rows = rng.Next(5, maxRows + 1);
            var vertical = rng.Chance(0.5);
            var (ux, uy) = RandomUnit(rng);
            var rho = (0.35 + rng.NextDouble() * 0.25) * s.Radius;
            var width = rng.Next(3, 8);
            if (ux * s.Hx + uy * s.Hy > 0) continue;
            var cx = s.Cx + (int)Math.Round(ux * rho);
            var cy = s.Cy + (int)Math.Round(uy * rho);

            tiles.Clear();
            var shift = 0;
            for (var r = 0; r < rows; r++)
            {
                if (r > 0)
                {
                    width = Math.Clamp(width + rng.Next(-1, 2), 3, 7);
                    shift += rng.Next(-1, 2);
                }
                var w = r == 0 || r == rows - 1 ? Math.Max(2, width - 2) : width;
                var left = shift - w / 2;
                for (var a = left; a < left + w; a++)
                {
                    var along = r - rows / 2;
                    var x = vertical ? cx + a : cx + along;
                    var y = vertical ? cy + along : cy + a;
                    if (!s.In(x, y)) { tiles.Clear(); goto next; }
                    tiles.Add(y * s.W + x);
                }
            }
            if (Fits(s, seaDist, tiles, harbour))
            {
                foreach (var i in tiles) s.T[i] = Rock;
                if (iron)
                {
                    tiles.Sort();
                    var m = tiles[tiles.Count / 2];
                    s.Iron.Add(new TilePos(m % s.W, m / s.W));
                }
                else
                {
                    s.PlainRidges++;
                }
                return true;
            }
            next: ;
        }
        return false;
    }

    /// <summary>DD-018 ridge inside a building region: the ridge centre is drawn uniformly among region tiles with
    /// sea distance ≥ 5 on the side facing away from the region's harbour ((p − Centre)·H ≤ 0), ≥ 12 tiles from
    /// its harbour point and ≥ 3 tiles inside the region's domain; ridge rules otherwise as
    /// <see cref="AddRidge(IslandSketch, int[], bool, SimRandom, int)"/>. Works on any archetype (bays, lagoons)
    /// because it never assumes the geometric centre is land.</summary>
    public static bool AddRidge(IslandSketch s, int[] seaDist, bool iron, SimRandom rng, RegionFrame frame, int maxRows = 7)
    {
        var candidates = new List<int>();
        for (var y = 0; y < s.H; y++)
        for (var x = 0; x < s.W; x++)
        {
            var i = y * s.W + x;
            if (seaDist[i] < 5 || s.T[i] is not (Grass or Forest)) continue;
            if ((x - frame.Centre.X) * frame.Hx + (y - frame.Centre.Y) * frame.Hy > 0) continue;
            if (new TilePos(x, y).DistanceSquared(frame.HarbourPoint) < 144) continue;
            if (!InsideDomain(s, frame, x, y, 3)) continue;
            candidates.Add(i);
        }
        if (candidates.Count == 0) return false;

        var harbour = frame.HarbourPoint;
        var tiles = new List<int>(64);
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var rows = rng.Next(5, maxRows + 1);
            var vertical = rng.Chance(0.5);
            var width = rng.Next(3, 8);
            var centre = candidates[rng.Next(candidates.Count)];
            var cx = centre % s.W;
            var cy = centre / s.W;

            tiles.Clear();
            var shift = 0;
            var inside = true;
            for (var r = 0; r < rows && inside; r++)
            {
                if (r > 0)
                {
                    width = Math.Clamp(width + rng.Next(-1, 2), 3, 7);
                    shift += rng.Next(-1, 2);
                }
                var w = r == 0 || r == rows - 1 ? Math.Max(2, width - 2) : width;
                var left = shift - w / 2;
                for (var a = left; a < left + w; a++)
                {
                    var along = r - rows / 2;
                    var x = vertical ? cx + a : cx + along;
                    var y = vertical ? cy + along : cy + a;
                    // Shared continents: rock keeps 2 tiles off the region border (no mountain spans two regions).
                    if (!frame.Contains(s, x, y) || !InsideDomain(s, frame, x, y, 2)) { inside = false; break; }
                    tiles.Add(y * s.W + x);
                }
            }
            if (!inside || !Fits(s, seaDist, tiles, harbour)) continue;
            foreach (var i in tiles) s.T[i] = Rock;
            if (iron)
            {
                tiles.Sort();
                var m = tiles[tiles.Count / 2];
                s.Iron.Add(new TilePos(m % s.W, m / s.W));
            }
            else
            {
                s.PlainRidges++;
            }
            return true;
        }
        return false;
    }

    private static bool InsideDomain(IslandSketch s, RegionFrame frame, int x, int y, int margin)
    {
        if (frame.Domain is null) return true;
        for (var dy = -margin; dy <= margin; dy++)
        for (var dx = -margin; dx <= margin; dx++)
            if (!frame.Contains(s, x + dx, y + dy)) return false;
        return true;
    }

    private static bool Fits(IslandSketch s, int[] seaDist, List<int> tiles, TilePos harbour)
    {
        if (tiles.Count == 0) return false;
        foreach (var i in tiles)
        {
            if (seaDist[i] < 4) return false;
            var x = i % s.W;
            var y = i / s.W;
            if (new TilePos(x, y).DistanceSquared(harbour) <= 81) return false;
            // Grass ring (two tiles) to existing mountains: they stay separate and walkable between.
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
            {
                var nx = x + dx;
                var ny = y + dy;
                if (s.In(nx, ny) && s.T[ny * s.W + nx] == Rock) return false;
            }
        }
        return true;
    }

    /// <summary>Grass becomes forest where the noise is below <paramref name="share"/>, never within 9 tiles of
    /// the harbour point.</summary>
    public static void PaintForest(IslandSketch s, double share, SimRandom rng)
    {
        // Two octaves break up the axis-aligned blocks of single-lattice value noise.
        var coarse = new SimValueNoise(rng, 7);
        var fine = new SimValueNoise(rng, 3);
        if (share <= 0) return;
        var harbour = s.Harbour;
        for (var y = 0; y < s.H; y++)
        for (var x = 0; x < s.W; x++)
        {
            var i = y * s.W + x;
            if (s.T[i] != Grass || new TilePos(x, y).DistanceSquared(harbour) <= 81) continue;
            if (0.7 * coarse.At(x, y) + 0.3 * fine.At(x, y) < share) s.T[i] = Forest;
        }
    }

    /// <summary>DD-018 forest inside one region of a shared continent (harbour disc r 9 of the region kept clear).</summary>
    public static void PaintForest(IslandSketch s, double share, SimRandom rng, RegionFrame frame)
    {
        var coarse = new SimValueNoise(rng, 7);
        var fine = new SimValueNoise(rng, 3);
        if (share <= 0) return;
        var harbour = frame.HarbourPoint;
        for (var y = 0; y < s.H; y++)
        for (var x = 0; x < s.W; x++)
        {
            var i = y * s.W + x;
            if (s.T[i] != Grass || !frame.Contains(s, x, y) || new TilePos(x, y).DistanceSquared(harbour) <= 81) continue;
            if (0.7 * coarse.At(x, y) + 0.3 * fine.At(x, y) < share) s.T[i] = Forest;
        }
    }

    /// <summary>DD-018 rivers of one continent region: 1–2 rivers (user decision), no coast-to-coast rivers, only
    /// inside the region's domain (2 tiles off its border), the region's harbour kept clear; Huge round lakes.</summary>
    public static int CarveRivers(IslandSketch s, SimRandom rng, RegionFrame frame)
    {
        var (lakeWeight, lakeMin, lakeMax) = LakesFor(s.SizeClass);
        var options = new RiverCarveOptions
        {
            MinRivers = 1,
            MaxRivers = 2,
            ThroughWeight = 0,
            IronMarkers = s.Iron,
            KeepClear = [(frame.HarbourPoint, 8)],
            RoundLakes = true,
            LakeWeight = lakeWeight,
            LakeMinSize = Math.Max(1, lakeMin),
            LakeMaxSize = Math.Max(1, lakeMax),
            Domain = frame.Domain,
        };
        return RiverCarver.Carve(s.T, s.W, s.H, s.IsLand, options, rng).Count;
    }

    /// <summary>Carves <see cref="RiversFor"/> rivers with <see cref="RiverCarver"/> (harbour disc r 8 kept clear, iron
    /// mountains keep their faces). DD-019: round lakes sized by the island class (Tiny none, Small 12–18,
    /// Medium 15–25, Large 20–32, Huge 28–45).</summary>
    public static void CarveRivers(IslandSketch s, SimRandom rng)
    {
        var (lakeWeight, lakeMin, lakeMax) = LakesFor(s.SizeClass);
        var (minRivers, maxRivers) = RiversFor(s.SizeClass);
        var options = new RiverCarveOptions
        {
            MinRivers = minRivers,
            MaxRivers = maxRivers,
            IronMarkers = s.Iron,
            KeepClear = [(s.Harbour, 8)],
            RoundLakes = true,
            LakeWeight = lakeWeight,
            LakeMinSize = Math.Max(1, lakeMin),
            LakeMaxSize = Math.Max(1, lakeMax),
        };
        s.Rivers = RiverCarver.Carve(s.T, s.W, s.H, s.IsLand, options, rng).Count;
    }

    /// <summary>DD-019 lake weight and size range per island class.</summary>
    public static (double Weight, int Min, int Max) LakesFor(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => (0, 0, 0),
        IslandSizeClass.Small => (0.25, 12, 18),
        IslandSizeClass.Medium => (0.30, 15, 25),
        IslandSizeClass.Large => (0.35, 20, 32),
        _ => (0.40, 28, 45),
    };

    /// <summary>DD-019 river target range per island class of generated archipelagos (Tiny 0–1, Small 1–2, Medium
    /// 1–3, Large 2–3, Huge 3–5). <see cref="RiverCarver.MaxRiversFor"/> stays for the static maps.</summary>
    public static (int Min, int Max) RiversFor(IslandSizeClass c) => c switch
    {
        IslandSizeClass.Tiny => (0, 1),
        IslandSizeClass.Small => (1, 2),
        IslandSizeClass.Medium => (1, 3),
        IslandSizeClass.Large => (2, 3),
        _ => (3, 5),
    };
}

using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-019 island size classes like Anno 1602 (land pre-beach, including rivers and lakes): Tiny 350–550,
/// Small 700–1000, Medium 1200–1700, Large 2100–2900, Huge 4600–6200.</summary>
public enum IslandSizeClass
{
    Tiny,
    Small,
    Medium,
    Large,
    Huge,
}

/// <summary>DD-018 island outline archetypes (Anno-1602-like bays, headlands, double islands).</summary>
internal enum IslandArchetype
{
    Round,
    Bay,
    Peninsulas,
    Dumbbell,
    Crescent,
    Lagoon,
    Trefoil,
    Fjord,
}

/// <summary>Limits of one size class: land range, largest bounding radius, cleanup opening radius, narrowest
/// allowed neck (0 = no neck test) and the smallest allowed maximum sea distance.</summary>
internal sealed record SizeClassSpec(
    IslandSizeClass Class, int MinLand, int MaxLand, int MaxBound, int Opening, int NeckMin, int MinSeaDist);

/// <summary>A building region of an island (whole island or one player's part of a shared continent).
/// <see cref="Domain"/> null = the whole sketch.</summary>
internal sealed record RegionFrame(bool[]? Domain, TilePos Centre, double Radius, double Hx, double Hy, TilePos HarbourPoint)
{
    public static RegionFrame WholeIsland(IslandSketch s) => new(null, new TilePos(s.Cx, s.Cy), s.Radius, s.Hx, s.Hy, s.Harbour);

    public bool Contains(IslandSketch s, int x, int y) => s.In(x, y) && (Domain is null || Domain[y * s.W + x]);
}

/// <summary>DD-018 shape archetypes as signed fields (land where F &gt; 0): discs and capsules combined by max (union)
/// and min(F, −G) (cut), perturbed by trig-free radial harmonics and value noise as <see cref="IslandPainter.Shape"/>,
/// then cleaned (closing, opening, one component, no lakes) and checked by <see cref="Playability"/>. Only + − * /,
/// Sqrt, Floor, Ceiling, <see cref="SimRandom"/> and row-major scans: bit-identical on every peer.</summary>
internal static class IslandShapes
{
    private const char Sea = '~', Grass = 'g';
    private const int Harmonics = 7;
    private const double BayNoise = 0.30, RippleNoise = 0.12;
    /// <summary>Lower edge of the field perturbation in R units (harmonics + noise), used for the grid reach.</summary>
    private const double PerturbReach = 0.8;
    private const int Rerolls = 3;

    private static readonly SizeClassSpec[] Specs =
    [
        // DD-019: bounds above the design table (18/23/30/40) so elongated archetypes (peninsulas, dumbbells,
        // crescents) still reach the narrower land ranges; placement uses the actual bound of each outline.
        new(IslandSizeClass.Tiny, 350, 550, 20, 2, 0, 4),
        new(IslandSizeClass.Small, 700, 1000, 28, 2, 9, 5),
        new(IslandSizeClass.Medium, 1200, 1700, 36, 3, 11, 7),
        new(IslandSizeClass.Large, 2100, 2900, 48, 3, 13, 8),
        new(IslandSizeClass.Huge, 4600, 6200, 62, 3, 15, 10),
    ];

    public static SizeClassSpec Spec(IslandSizeClass c) => Specs[(int)c];

    /// <summary>Class of an island with <paramref name="land"/> tiles (gaps between ranges go to the lower class).</summary>
    public static IslandSizeClass ClassOf(int land) => land switch
    {
        < 700 => IslandSizeClass.Tiny,
        < 1200 => IslandSizeClass.Small,
        < 2100 => IslandSizeClass.Medium,
        < 4600 => IslandSizeClass.Large,
        _ => IslandSizeClass.Huge,
    };

    // Round, Bay, Peninsulas, Dumbbell, Crescent, Lagoon, Trefoil, Fjord.
    private static readonly int[][] ClassWeights =
    [
        [50, 15, 10, 0, 25, 0, 0, 0],
        [25, 20, 15, 10, 15, 0, 5, 10],
        [18, 20, 15, 12, 12, 8, 7, 8],
        [15, 20, 15, 12, 10, 10, 8, 10],
        [0, 20, 20, 20, 0, 10, 15, 15],
    ];
    private static readonly int[] StartWeights = [25, 35, 15, 0, 10, 0, 0, 15];

    /// <summary>Start islands use the start table restricted to the archetypes the class allows (DD-019: Tiny and
    /// Small start islands when the largest class is below Large).</summary>
    private static int[] Weights(IslandSizeClass c, bool start)
    {
        var cls = ClassWeights[(int)c];
        if (!start) return cls;
        var w = new int[StartWeights.Length];
        for (var i = 0; i < w.Length; i++) w[i] = cls[i] > 0 ? StartWeights[i] : 0;
        return w;
    }

    public static bool Allowed(IslandSizeClass c, bool start, IslandArchetype a) => Weights(c, start)[(int)a] > 0;

    /// <summary>Weighted archetype roll for a class (<paramref name="start"/>: start island table).</summary>
    public static IslandArchetype Pick(IslandSizeClass c, bool start, SimRandom rng)
    {
        var w = Weights(c, start);
        var roll = rng.Next(w.Sum());
        for (var i = 0; i < w.Length; i++)
        {
            if (roll < w[i]) return (IslandArchetype)i;
            roll -= w[i];
        }
        return IslandArchetype.Round;
    }

    // ------------------------------------------------------------------ rotation without trig

    /// <summary>cos/sin literals for the rotation angles the archetypes use (degrees, negative = clockwise).</summary>
    private static (double C, double S) Angle(int deg) => deg switch
    {
        0 => (1, 0),
        30 => (0.8660254037844387, 0.5),
        45 => (0.7071067811865476, 0.7071067811865476),
        60 => (0.5, 0.8660254037844387),
        90 => (0, 1),
        105 => (-0.25881904510252074, 0.9659258262890683),
        120 => (-0.5, 0.8660254037844387),
        135 => (-0.7071067811865476, 0.7071067811865476),
        150 => (-0.8660254037844387, 0.5),
        180 => (-1, 0),
        < 0 => Neg(Angle(-deg)),
        _ => throw new ArgumentOutOfRangeException(nameof(deg)),
    };

    private static (double C, double S) Neg((double C, double S) a) => (a.C, -a.S);

    private static (double X, double Y) Rot((double X, double Y) u, int deg)
    {
        var (c, s) = Angle(deg);
        return (u.X * c - u.Y * s, u.X * s + u.Y * c);
    }

    // ------------------------------------------------------------------ plans

    /// <summary>Capsule (disc when A == B) in R units; radius max(Rr·R, RMin) tiles.</summary>
    private readonly record struct Prim(double Ax, double Ay, double Bx, double By, double Rr, double RMin = 0);

    private sealed class Plan
    {
        public IslandArchetype Archetype;
        public double Kappa = 1, Extent = 1, Amp;
        public int ClosingR = 2;
        public readonly List<Prim> Add = [];
        public readonly List<Prim> Cut = [];
        /// <summary>Feature points in R units that must stay water (bays, lagoons, fjords) or land (lobes, tips).</summary>
        public readonly List<(double X, double Y)> Water = [];
        public readonly List<(double X, double Y)> Land = [];
        public readonly double[] Amps = new double[Harmonics + 1];
        public readonly double[] Pc = new double[Harmonics + 1];
        public readonly double[] Ps = new double[Harmonics + 1];
        public SimValueNoise Bays = null!;
        public SimValueNoise Ripple = null!;
    }

    private static Prim Disc((double X, double Y) c, double r) => new(c.X, c.Y, c.X, c.Y, r);

    private static Prim Capsule((double X, double Y) a, (double X, double Y) b, double r, double rMin = 0) =>
        new(a.X, a.Y, b.X, b.Y, r, rMin);

    private static (double X, double Y) Mul((double X, double Y) u, double f) => (u.X * f, u.Y * f);

    private static (double X, double Y) Add((double X, double Y) a, (double X, double Y) b) => (a.X + b.X, a.Y + b.Y);

    private static double Range(SimRandom rng, double lo, double hi) => lo + rng.NextDouble() * (hi - lo);

    private static Plan MakePlan(IslandArchetype a, SizeClassSpec spec, (double X, double Y) u, SimRandom rng)
    {
        var p = new Plan { Archetype = a };
        var v = (X: -u.Y, Y: u.X);
        var origin = (X: 0.0, Y: 0.0);
        switch (a)
        {
            case IslandArchetype.Round:
                p.Amp = 0.22;
                p.Add.Add(Disc(origin, 1));
                break;

            case IslandArchetype.Bay:
            {
                // A disc with a deep round bay opening towards u: horseshoe arms around a sheltered harbour.
                p.Kappa = 0.72;
                p.Amp = Range(rng, 0.08, 0.15);
                var rho = Range(rng, 0.42, 0.56);
                var beta = Math.Max(Range(rng, 0.45, 0.70), 1.12 - rho);
                p.Add.Add(Disc(origin, 1));
                p.Cut.Add(Disc(Mul(u, beta), rho));
                p.Water.Add(Mul(u, beta));
                p.Water.Add(Mul(u, beta - rho * 0.6));
                break;
            }

            case IslandArchetype.Peninsulas:
            {
                // Compact core with 2–3 (Huge 3–4) headlands ending in knobs; the knobs keep building land at the tips.
                var huge = spec.Class == IslandSizeClass.Huge;
                p.Kappa = huge ? 0.85 : 0.68;
                p.Extent = huge ? 1.24 : 1.3;
                p.Amp = Range(rng, 0.05, 0.09);
                p.Add.Add(Disc(origin, huge ? 0.72 : 0.62));
                var n = huge ? rng.Next(3, 5) : rng.Next(2, 4);
                int[] side = [105, 120, 135];
                // Headlands start 60° off the opening: the harbour direction looks into a bay, not along a headland.
                var dirs = new List<(double X, double Y)> { Rot(u, 60) };
                if (n == 2)
                {
                    var deg = side[rng.Next(3)];
                    dirs.Add(Rot(dirs[0], rng.Chance(0.5) ? deg : -deg));
                }
                else
                {
                    dirs.Add(Rot(dirs[0], side[rng.Next(3)]));
                    dirs.Add(Rot(dirs[0], -side[rng.Next(3)]));
                    if (n == 4) dirs.Add(Rot(dirs[0], 180));
                }
                var wMin = Math.Max(spec.NeckMin / 2.0 + 1, spec.Opening + 2.5);
                foreach (var d in dirs)
                {
                    var lambda = huge ? Range(rng, 0.88, 0.98) : Range(rng, 0.92, 1.02);
                    var w = Range(rng, 0.17, 0.21);
                    p.Add.Add(Capsule(Mul(d, 0.3), Mul(d, lambda), w, wMin));
                    p.Add.Add(new Prim(lambda * d.X, lambda * d.Y, lambda * d.X, lambda * d.Y, 1.3 * w, 1.3 * wMin));
                    p.Land.Add(Mul(d, lambda));
                }
                // Bays between neighbouring headlands stay water (Tiny: the opening rounds them off).
                if (spec.Class != IslandSizeClass.Tiny) p.Water.Add(Mul(Rot(dirs[0], 60), 0.85));
                break;
            }

            case IslandArchetype.Dumbbell:
            {
                // Two lobes joined by a buildable land bridge, the bridge slightly off-axis.
                p.Kappa = 0.85;
                p.Extent = 1.25;
                p.Amp = Range(rng, 0.06, 0.10);
                var delta = Range(rng, 0.50, 0.60);
                var ra = Range(rng, 0.55, 0.65);
                var rb = Range(rng, 0.55, 0.65);
                var off = Range(rng, -0.12, 0.12);
                var la = Mul(u, -delta);
                var lb = Mul(u, delta);
                p.Add.Add(Disc(la, ra));
                p.Add.Add(Disc(lb, rb));
                p.Add.Add(Capsule(Add(la, Mul(v, off)), Add(lb, Mul(v, off)), 0.24, spec.NeckMin / 2.0 + 1.5));
                p.Land.Add(la);
                p.Land.Add(lb);
                // The waist bays on both sides stay water.
                p.Water.Add(Mul(v, 0.62));
                p.Water.Add(Mul(v, -0.62));
                break;
            }

            case IslandArchetype.Crescent:
                // Thick back (≈ 0.78 R) so the horns stay buildable.
                p.Kappa = 0.58;
                p.Amp = Range(rng, 0.06, 0.10);
                p.Add.Add(Disc(origin, 1));
                p.Cut.Add(Disc(Mul(u, 0.5), 0.72));
                p.Water.Add(Mul(u, 0.5));
                p.Water.Add(Mul(u, 0.0));
                break;

            case IslandArchetype.Lagoon:
            {
                // Atoll-like: a round inner lagoon with a narrow navigable mouth.
                p.Kappa = 0.75;
                p.Amp = Range(rng, 0.06, 0.10);
                p.ClosingR = 1;
                var lagoon = Mul(u, 0.15);
                p.Add.Add(Disc(origin, 1));
                p.Cut.Add(Disc(lagoon, spec.Class == IslandSizeClass.Huge ? 0.36 : 0.42));
                p.Cut.Add(Capsule(lagoon, Mul(u, 1.3), 0.13, 3.5));
                p.Water.Add(lagoon);
                p.Water.Add(Mul(u, 0.75));
                break;
            }

            case IslandArchetype.Trefoil:
            {
                p.Kappa = 0.9;
                p.Extent = 1.1;
                p.Amp = Range(rng, 0.06, 0.10);
                p.Add.Add(Disc(origin, 0.45));
                // Huge: four separate lobes (adjacent lobe discs do not overlap) for deep bays between them.
                int[] lobes = spec.Class == IslandSizeClass.Huge ? [0, 90, 180, -90] : [0, 120, -120];
                var r = lobes.Length == 4 ? 0.40 : 0.5;
                var at = lobes.Length == 4 ? 0.62 : 0.58;
                foreach (var deg in lobes)
                {
                    var d = Rot(u, deg);
                    p.Add.Add(Disc(Mul(d, at), r));
                    p.Land.Add(Mul(d, at));
                }
                // Bays between the lobes.
                var half = lobes.Length == 4 ? 45 : 60;
                foreach (var deg in lobes)
                    p.Water.Add(Mul(Rot(Rot(u, deg), half), 0.85));
                break;
            }

            case IslandArchetype.Fjord:
            {
                // Round island cut by 1–3 narrow, kinked inlets reaching deep inland.
                p.Kappa = 0.9;
                p.Amp = 0.15;
                p.ClosingR = 1;
                p.Add.Add(Disc(origin, 1));
                var n = spec.Class <= IslandSizeClass.Small ? 1 : rng.Next(1, 4);
                // Inlets 60° off the opening: a start harbour never sits at the end of a narrow inlet.
                int[] at = [60, 180, -60];
                for (var i = 0; i < n; i++)
                {
                    var d = Rot(u, at[i]);
                    var perp = (X: -d.Y, Y: d.X);
                    var inner = n == 1 ? Range(rng, 0.15, 0.3) : Range(rng, 0.3, 0.45);
                    var bend = rng.Chance(0.5) ? 0.15 : -0.15;
                    var rad = spec.Class == IslandSizeClass.Huge ? Range(rng, 3.5, 5.0) : Range(rng, 2.5, 3.5);
                    var outer = Mul(d, 1.25);
                    var end = Mul(d, inner);
                    var mid = Add(Mul(d, (1.0 + inner) / 2), Mul(perp, bend));
                    p.Cut.Add(Capsule(outer, mid, 0, rad));
                    p.Cut.Add(Capsule(mid, end, 0, rad));
                    p.Water.Add(mid);
                    p.Water.Add(Mul(Add(mid, end), 0.5));
                }
                break;
            }
        }

        for (var k = 2; k <= Harmonics; k++)
        {
            p.Amps[k] = rng.NextDouble() * p.Amp / (k - 1);
            (p.Pc[k], p.Ps[k]) = IslandPainter.RandomUnit(rng);
        }
        var cell = spec.Class == IslandSizeClass.Huge ? 9 : 7;
        p.Bays = new SimValueNoise(rng, cell);
        p.Ripple = new SimValueNoise(rng, 3);
        return p;
    }

    // ------------------------------------------------------------------ build

    /// <summary>Island of archetype <paramref name="a"/> in class <paramref name="c"/> (land target uniform in
    /// <paramref name="land"/>, default the class range). <paramref name="opening"/> is the direction bays and
    /// crescents open to (start islands: the harbour direction); random when null. Up to 3 re-rolls of the
    /// parameters, then Round with the same target. Null if even Round fails.</summary>
    public static IslandSketch? Generate(IslandArchetype a, IslandSizeClass c, SimRandom rng,
        (double X, double Y)? opening = null, (int Min, int Max)? land = null) =>
        Generate(a, c, rng, opening, land, out _);

    public static IslandSketch? Generate(IslandArchetype a, IslandSizeClass c, SimRandom rng,
        (double X, double Y)? opening, (int Min, int Max)? land, out string? failure)
    {
        var spec = Spec(c);
        var range = land ?? (spec.MinLand, spec.MaxLand);
        var target = rng.Next(range.Min, range.Max + 1);
        var u = opening ?? IslandPainter.RandomUnit(rng);
        failure = null;
        for (var attempt = 0; attempt <= Rerolls; attempt++)
        {
            var s = Build(MakePlan(a, spec, u, rng), spec, target, range, out failure);
            if (s is not null) return s;
        }
        if (a == IslandArchetype.Round) return null;
        // failure keeps the archetype's last reason (diagnostics); the fallback's own reason only if it fails too.
        var round = Build(MakePlan(IslandArchetype.Round, spec, u, rng), spec, target, range, out var roundFailure);
        if (round is null) failure += $"; round: {roundFailure}";
        return round;
    }

    private static IslandSketch? Build(Plan p, SizeClassSpec spec, int target, (int Min, int Max) range, out string? failure)
    {
        // Elongated archetypes: cap R so the outline (incl. noise) stays inside the class bound.
        var rCap = spec.MaxBound / (p.Extent + 0.12);
        var r = Math.Min(Math.Sqrt(target / (p.Kappa * Math.PI)), rCap);
        var first = Rasterise(p, spec, r, out failure);
        if (first is null) return null;
        // One rescale towards the land target, shrinking further if the first outline overshot the class bound.
        r = Math.Min(Math.Min(r * Math.Sqrt((double)target / first.Land), rCap), r * (spec.MaxBound - 0.5) / Math.Max(1, first.BoundRadius));
        var s = Rasterise(p, spec, r, out failure);
        if (s is null) return null;
        failure = Playability.Check(s, spec, range);
        return failure is null ? s : null;
    }

    private static IslandSketch? Rasterise(Plan p, SizeClassSpec spec, double radius, out string? failure)
    {
        failure = null;
        var reach = (int)Math.Ceiling(radius * (p.Extent + PerturbReach)) + spec.Opening + 6;
        var size = 2 * reach + 1;
        var mask = new bool[size * size];
        var cuts = p.Cut.Select(c => (Prim: c, R: Math.Max(c.Rr * radius, c.RMin))).ToArray();
        var adds = p.Add.Select(c => (Prim: c, R: Math.Max(c.Rr * radius, c.RMin))).ToArray();
        // Upper bound of the perturbation (|sin| ≤ 1, noise in [0,1)) plus a rounding margin: tiles whose union
        // field stays below −bound end up sea whatever the noise and cuts do (cuts only lower the field).
        var bound = 0.0;
        for (var k = 2; k <= Harmonics; k++) bound += p.Amps[k];
        bound = radius * (bound * 1.000001 + 0.5 * (BayNoise + RippleNoise)) + 1e-6;
        // Only the bounding box of the primitives grown by r + bound can hold land.
        int x0 = size, y0 = size, x1 = -1, y1 = -1;
        foreach (var (prim, r) in adds)
        {
            var e = r + bound + 1;
            x0 = Math.Min(x0, (int)Math.Floor(Math.Min(prim.Ax, prim.Bx) * radius - e) + reach);
            y0 = Math.Min(y0, (int)Math.Floor(Math.Min(prim.Ay, prim.By) * radius - e) + reach);
            x1 = Math.Max(x1, (int)Math.Ceiling(Math.Max(prim.Ax, prim.Bx) * radius + e) + reach);
            y1 = Math.Max(y1, (int)Math.Ceiling(Math.Max(prim.Ay, prim.By) * radius + e) + reach);
        }
        x0 = Math.Max(0, x0);
        y0 = Math.Max(0, y0);
        x1 = Math.Min(size - 1, x1);
        y1 = Math.Min(size - 1, y1);
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var dx = (double)(x - reach);
            var dy = (double)(y - reach);
            var f = double.NegativeInfinity;
            foreach (var (prim, r) in adds)
                f = Math.Max(f, r - SegmentDistance(prim, radius, dx, dy));
            if (f < -bound) continue;
            var bays = p.Bays.At(x - reach + 512, y - reach + 512) - 0.5;
            var ripple = p.Ripple.At(x - reach + 512, y - reach + 512) - 0.5;
            var d2 = dx * dx + dy * dy;
            var harm = 0.0;
            if (d2 > 0)
            {
                var d = Math.Sqrt(d2);
                var c = dx / d;
                var s = dy / d;
                var ck = c;
                var sk = s;
                for (var k = 2; k <= Harmonics; k++)
                {
                    var nc = ck * c - sk * s;
                    var ns = sk * c + ck * s;
                    ck = nc;
                    sk = ns;
                    harm += p.Amps[k] * (sk * p.Pc[k] + ck * p.Ps[k]);
                }
            }
            f += radius * (harm + BayNoise * bays + RippleNoise * ripple);
            foreach (var (prim, r) in cuts)
            {
                var g = r - SegmentDistance(prim, radius, dx, dy) + Math.Min(0.25 * r, 0.12 * radius) * (bays + 0.4 * ripple);
                f = Math.Min(f, -g);
            }
            mask[y * size + x] = f > 0;
        }

        var cleaned = CleanWindow(mask, size, x0, y0, x1, y1, p.ClosingR, spec.Opening, reach, out failure);
        if (cleaned is null) return null;
        foreach (var w in p.Water)
            if (Probe(cleaned, size, reach, radius, w) is not false) { failure = "feature water"; return null; }
        foreach (var l in p.Land)
            if (Probe(cleaned, size, reach, radius, l) is not true) { failure = "feature land"; return null; }

        // Crop to a square around the centre: bound + 4 tiles of sea.
        var maxD2 = 0;
        for (var i = 0; i < cleaned.Length; i++)
        {
            if (!cleaned[i]) continue;
            var ex = i % size - reach;
            var ey = i / size - reach;
            maxD2 = Math.Max(maxD2, ex * ex + ey * ey);
        }
        var cr = Math.Min(reach, (int)Math.Ceiling(Math.Sqrt(maxD2)) + 4);
        var cs = 2 * cr + 1;
        var t = new char[cs * cs];
        for (var y = 0; y < cs; y++)
        for (var x = 0; x < cs; x++)
            t[y * cs + x] = cleaned[(y - cr + reach) * size + (x - cr + reach)] ? Grass : Sea;
        var sketch = new IslandSketch
        {
            W = cs, H = cs, Cx = cr, Cy = cr, Radius = radius, T = t, Archetype = p.Archetype, SizeClass = spec.Class,
        };
        IslandPainter.Measure(sketch);
        PickAnchor(sketch);
        return sketch;
    }

    private static bool? Probe(bool[] mask, int size, int reach, double radius, (double X, double Y) q)
    {
        var x = reach + (int)Math.Round(q.X * radius);
        var y = reach + (int)Math.Round(q.Y * radius);
        if (x < 0 || y < 0 || x >= size || y >= size) return false;
        return mask[y * size + x];
    }

    private static double SegmentDistance(Prim p, double radius, double x, double y)
    {
        var ax = p.Ax * radius;
        var ay = p.Ay * radius;
        var bx = p.Bx * radius - ax;
        var by = p.By * radius - ay;
        var px = x - ax;
        var py = y - ay;
        var l2 = bx * bx + by * by;
        if (l2 > 0)
        {
            var t = Math.Clamp((px * bx + py * by) / l2, 0, 1);
            px -= t * bx;
            py -= t * by;
        }
        return Math.Sqrt(px * px + py * py);
    }

    // ------------------------------------------------------------------ cleanup

    /// <summary>Playable mask: land closing (fills channels narrower than ~2r), land opening r_o (removes fringes
    /// and necks thinner than 2r_o+1), keeps the 4-component of the anchor (most inland tile nearest
    /// (<paramref name="cx"/>, <paramref name="cy"/>)), fills lakes. Null (with reason) if &gt; 10 % land is dropped.</summary>
    public static bool[]? Clean(bool[] mask, int w, int h, int closingR, int openingR, int cx, int cy, out string? failure)
    {
        failure = null;
        var m = closingR > 0 ? Erode(Dilate(mask, w, h, closingR), w, h, closingR) : (bool[])mask.Clone();
        m = Opening(m, w, h, openingR);
        var total = CountTrue(m);
        if (total == 0) { failure = "empty"; return null; }
        var dist = SeaDistance(m, w, h);
        var anchor = MostInland(dist, w, cx, cy);
        var keep = Component(m, w, h, anchor);
        var kept = CountTrue(keep);
        if (kept < 0.9 * total) { failure = "fragments"; return null; }
        FillLakes(keep, w, h);
        return keep;
    }

    /// <summary><see cref="Clean"/> on the window [x0, x1] × [y0, y1] grown by a sea margin wider than the
    /// structuring discs (land never reaches the window border, so every step equals the full-grid result);
    /// returns the full <paramref name="size"/>² mask.</summary>
    private static bool[]? CleanWindow(bool[] mask, int size, int x0, int y0, int x1, int y1, int closingR, int openingR, int centre, out string? failure)
    {
        var margin = closingR + openingR + 2;
        x0 = Math.Max(0, x0 - margin);
        y0 = Math.Max(0, y0 - margin);
        x1 = Math.Min(size - 1, x1 + margin);
        y1 = Math.Min(size - 1, y1 + margin);
        if (x1 < x0 || y1 < y0) { failure = "empty"; return null; }
        var w = x1 - x0 + 1;
        var h = y1 - y0 + 1;
        var win = new bool[w * h];
        for (var y = 0; y < h; y++) Array.Copy(mask, (y + y0) * size + x0, win, y * w, w);
        var cleaned = Clean(win, w, h, closingR, openingR, centre - x0, centre - y0, out failure);
        if (cleaned is null) return null;
        var full = new bool[size * size];
        for (var y = 0; y < h; y++) Array.Copy(cleaned, y * w, full, (y + y0) * size + x0, w);
        return full;
    }

    /// <summary>Morphological opening with the disc dx²+dy² ≤ r²+r (symmetric, so rotation-equivariant).</summary>
    public static bool[] Opening(bool[] mask, int w, int h, int r) => r <= 0 ? (bool[])mask.Clone() : Dilate(Erode(mask, w, h, r), w, h, r);

    /// <summary>Half widths of the disc dx²+dy² ≤ r²+r per row offset dy = −r..r.</summary>
    private static int[] DiscRows(int r)
    {
        var rows = new int[2 * r + 1];
        for (var dy = -r; dy <= r; dy++)
        {
            var a = 0;
            while ((a + 1) * (a + 1) + dy * dy <= r * r + r) a++;
            rows[dy + r] = a;
        }
        return rows;
    }

    private static int CountTrue(bool[] m)
    {
        var n = 0;
        foreach (var b in m)
            if (b) n++;
        return n;
    }

    /// <summary>Row prefix sums of a mask: p[y·(w+1) + x] = land tiles in row y left of x.</summary>
    private static int[] RowPrefix(bool[] m, int w, int h)
    {
        var p = new int[(w + 1) * h];
        for (var y = 0; y < h; y++)
        {
            var row = y * (w + 1);
            var src = y * w;
            for (var x = 0; x < w; x++) p[row + x + 1] = p[row + x] + (m[src + x] ? 1 : 0);
        }
        return p;
    }

    /// <summary>Dilation by the disc dx²+dy² ≤ r²+r (out-of-grid tiles ignored), row runs via prefix sums.</summary>
    private static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        var rows = DiscRows(r);
        var p = RowPrefix(m, w, h);
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
        {
            // Rows with no land within the disc reach stay sea.
            var y0 = Math.Max(0, y - r);
            var y1 = Math.Min(h - 1, y + r);
            var any = false;
            for (var ny = y0; ny <= y1 && !any; ny++) any = p[ny * (w + 1) + w] > 0;
            if (!any) continue;
            for (var x = 0; x < w; x++)
            {
                for (var ny = y0; ny <= y1; ny++)
                {
                    var a = rows[ny - y + r];
                    var lo = Math.Max(0, x - a);
                    var hi = Math.Min(w - 1, x + a);
                    var row = ny * (w + 1);
                    if (p[row + hi + 1] - p[row + lo] > 0) { o[y * w + x] = true; break; }
                }
            }
        }
        return o;
    }

    /// <summary>Erosion by the disc dx²+dy² ≤ r²+r (out-of-grid tiles count as sea), row runs via prefix sums.</summary>
    private static bool[] Erode(bool[] m, int w, int h, int r)
    {
        var rows = DiscRows(r);
        var p = RowPrefix(m, w, h);
        var o = new bool[m.Length];
        for (var y = r; y < h - r; y++)
        for (var x = 0; x < w; x++)
        {
            if (!m[y * w + x]) continue;
            var all = true;
            for (var dy = -r; dy <= r; dy++)
            {
                var a = rows[dy + r];
                if (x - a < 0 || x + a >= w) { all = false; break; }
                var row = (y + dy) * (w + 1);
                if (p[row + x + a + 1] - p[row + x - a] != 2 * a + 1) { all = false; break; }
            }
            o[y * w + x] = all;
        }
        return o;
    }

    /// <summary>4-connected distance to the sea or grid border (1 = coast, 0 = sea).</summary>
    public static int[] SeaDistance(bool[] m, int w, int h)
    {
        var dist = new int[m.Length];
        var queue = new Queue<int>();
        for (var i = 0; i < m.Length; i++)
        {
            if (!m[i]) continue;
            var x = i % w;
            var y = i / w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && m[ny * w + nx]) continue;
                dist[i] = 1;
                queue.Enqueue(i);
                break;
            }
        }
        while (queue.TryDequeue(out var i))
        {
            var x = i % w;
            var y = i / w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                var j = ny * w + nx;
                if (!m[j] || dist[j] != 0) continue;
                dist[j] = dist[i] + 1;
                queue.Enqueue(j);
            }
        }
        return dist;
    }

    /// <summary>Tile with the largest sea distance nearest (cx, cy), row-major tie-break; -1 if no land.</summary>
    private static int MostInland(int[] dist, int w, int cx, int cy)
    {
        var best = -1;
        var bestDist = 0;
        var bestD2 = int.MaxValue;
        for (var i = 0; i < dist.Length; i++)
        {
            if (dist[i] == 0) continue;
            var dx = i % w - cx;
            var dy = i / w - cy;
            var d2 = dx * dx + dy * dy;
            if (dist[i] > bestDist || (dist[i] == bestDist && d2 < bestD2))
            {
                best = i;
                bestDist = dist[i];
                bestD2 = d2;
            }
        }
        return best;
    }

    private static bool[] Component(bool[] m, int w, int h, int start)
    {
        var keep = new bool[m.Length];
        if (start < 0) return keep;
        var stack = new Stack<int>();
        keep[start] = true;
        stack.Push(start);
        while (stack.TryPop(out var i))
        {
            var x = i % w;
            var y = i / w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                var j = ny * w + nx;
                if (keep[j] || !m[j]) continue;
                keep[j] = true;
                stack.Push(j);
            }
        }
        return keep;
    }

    private static void FillLakes(bool[] m, int w, int h)
    {
        var open = new bool[m.Length];
        var stack = new Stack<int>();
        for (var i = 0; i < m.Length; i++)
        {
            var x = i % w;
            var y = i / w;
            if ((x == 0 || y == 0 || x == w - 1 || y == h - 1) && !m[i]) { open[i] = true; stack.Push(i); }
        }
        while (stack.TryPop(out var i))
        {
            var x = i % w;
            var y = i / w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                var j = ny * w + nx;
                if (open[j] || m[j]) continue;
                open[j] = true;
                stack.Push(j);
            }
        }
        for (var i = 0; i < m.Length; i++)
            if (!m[i] && !open[i]) m[i] = true;
    }

    public static bool[] LandMask(IslandSketch s)
    {
        var m = new bool[s.T.Length];
        for (var i = 0; i < m.Length; i++) m[i] = s.IsLand(i);
        return m;
    }

    // ------------------------------------------------------------------ continents (DD-018 §6)

    private const double Diag = 0.7071067811865476;

    /// <summary>Lobed continent outlines: 4 lobes clover/pinwheel, 3 lobes trefoil, 2 lobes dumbbell/twin bay/S-curve.</summary>
    internal enum ContinentShape { Clover, Pinwheel, Trefoil, Dumbbell, TwinBay, SCurve }

    /// <summary>Weighted continent outline for <paramref name="lobes"/> regions (design §6: fold 2 dumbbell 40 /
    /// twin bay 35 / S-curve 25, 4 lobes clover 60 / pinwheel 40, 3 lobes trefoil).</summary>
    internal static ContinentShape PickContinent(int lobes, SimRandom rng)
    {
        var roll = rng.Next(100);
        return lobes switch
        {
            2 => roll < 40 ? ContinentShape.Dumbbell : roll < 75 ? ContinentShape.TwinBay : ContinentShape.SCurve,
            3 => ContinentShape.Trefoil,
            _ => roll < 60 ? ContinentShape.Clover : ContinentShape.Pinwheel,
        };
    }

    /// <summary>Sketch index of the fold rotation k of tile i on an even S×S grid with the centre at ((S−1)/2,
    /// (S−1)/2): fold 4 k = 1 is (x, y) → (S−1−y, x) like the map rotation, fold 2 is the 180° turn.</summary>
    public static int RotIndex(int size, int fold, int k, int i)
    {
        var x = i % size;
        var y = i / size;
        for (var step = 0; step < k; step++)
            (x, y) = fold == 2 ? (size - 1 - x, size - 1 - y) : (size - 1 - y, x);
        return y * size + x;
    }

    private static Plan MakeContinentPlan(ContinentShape shape, IReadOnlyList<(double X, double Y)> dirs, SimRandom rng,
        List<(double X, double Y)> centres)
    {
        var p = new Plan { Archetype = IslandArchetype.Trefoil, Amp = Range(rng, 0.06, 0.10), Kappa = 0.85, Extent = 1.05 };
        var origin = (X: 0.0, Y: 0.0);
        centres.Clear();
        switch (shape)
        {
            case ContinentShape.Clover:
            case ContinentShape.Trefoil:
            {
                // Core with one round lobe per region; the gaps between the lobes become bays.
                p.Kappa = 0.78;
                var at = Range(rng, 0.58, 0.64);
                var lobe = Range(rng, 0.40, 0.44);
                p.Add.Add(Disc(origin, 0.46));
                foreach (var d in dirs)
                {
                    centres.Add(Mul(d, at));
                    p.Add.Add(Disc(Mul(d, at), lobe));
                }
                break;
            }
            case ContinentShape.Pinwheel:
            {
                // Lobes shifted sideways: every bay opens to the same turning sense.
                p.Kappa = 0.78;
                var shift = Range(rng, 0.16, 0.22);
                p.Add.Add(Disc(origin, 0.46));
                foreach (var d in dirs)
                {
                    var c = Add(Mul(d, 0.58), Mul((-d.Y, d.X), shift));
                    centres.Add(c);
                    p.Add.Add(Disc(c, 0.42));
                }
                break;
            }
            case ContinentShape.Dumbbell:
            {
                p.Extent = 1.2;
                var delta = Range(rng, 0.52, 0.6);
                foreach (var d in dirs)
                {
                    centres.Add(Mul(d, delta));
                    p.Add.Add(Disc(Mul(d, delta), 0.6));
                }
                p.Add.Add(Capsule(centres[0], centres[1], 0.34));
                break;
            }
            case ContinentShape.TwinBay:
            {
                // An elongated body, each end holding a sheltered harbour bay.
                p.Extent = 1.2;
                p.Kappa = 0.8;
                foreach (var d in dirs) centres.Add(Mul(d, 0.5));
                p.Add.Add(Capsule(centres[0], centres[1], 0.62));
                foreach (var d in dirs) p.Cut.Add(Disc(Mul(d, 1.12), Range(rng, 0.26, 0.32)));
                break;
            }
            default: // SCurve
            {
                p.Extent = 1.2;
                var off = Range(rng, 0.2, 0.28);
                foreach (var d in dirs)
                {
                    var c = Add(Mul(d, 0.52), Mul((-d.Y, d.X), off));
                    centres.Add(c);
                    p.Add.Add(Disc(c, 0.58));
                }
                p.Add.Add(Capsule(centres[0], centres[1], 0.34));
                break;
            }
        }
        foreach (var c in centres) p.Land.Add(c);
        for (var k = 2; k <= Harmonics; k++)
        {
            p.Amps[k] = rng.NextDouble() * p.Amp / (k - 1);
            (p.Pc[k], p.Ps[k]) = IslandPainter.RandomUnit(rng);
        }
        p.Bays = new SimValueNoise(rng, 9);
        p.Ripple = new SimValueNoise(rng, 3);
        return p;
    }

    /// <summary>DD-018 §6 huge continent split into <paramref name="lobes"/> building regions. <paramref name="fold"/>
    /// 2 or 4: exactly rotation-symmetric (field samples of each orbit sorted and summed, symmetric cleanup, lobe 0
    /// in the NW and regions = fundamental domains); fold 1: random orientation, regions = angular sectors of the
    /// lobes. Even sketch side, centre between the four middle tiles. Regions carry the domain, the lobe centre, the
    /// outward harbour direction and the harbour point. Null (with reason) if no outline passes the Huge playability
    /// check within <paramref name="land"/>.</summary>
    public static IslandSketch? Continent(int lobes, int fold, SimRandom rng, (int Min, int Max) land, out string? failure)
    {
        // DD-019 shared mainlands grow with their player count (~2300 land per player): the bound grows with √land.
        var huge = Spec(IslandSizeClass.Huge);
        var spec = huge with { MaxBound = Math.Max(huge.MaxBound, (int)Math.Ceiling(huge.MaxBound * Math.Sqrt(land.Max / 6200.0))) };
        var shape = PickContinent(lobes, rng);
        var u = fold > 1 ? (X: -Diag, Y: -Diag) : IslandPainter.RandomUnit(rng);
        var step = lobes switch { 2 => 180, 3 => 120, _ => 90 };
        var dirs = new List<(double X, double Y)>();
        for (var i = 0; i < lobes; i++) dirs.Add(i == 0 ? u : Rot(dirs[i - 1], step));
        var target = rng.Next(land.Min, land.Max + 1);
        var centres = new List<(double X, double Y)>();
        failure = null;
        for (var attempt = 0; attempt <= Rerolls; attempt++)
        {
            var plan = MakeContinentPlan(shape, dirs, rng, centres);
            var r = Math.Sqrt(target / (plan.Kappa * Math.PI));
            var first = RasteriseContinent(plan, spec, r, fold, out failure);
            if (first is null) continue;
            r = Math.Min(r * Math.Sqrt((double)target / first.Land), r * (spec.MaxBound - 1.5) / Math.Max(1, first.BoundRadius));
            var s = RasteriseContinent(plan, spec, r, fold, out failure);
            if (s is null) continue;
            failure = Playability.Check(s, spec, land);
            if (failure is not null) continue;
            BuildRegions(s, fold, dirs, centres);
            return s;
        }
        return null;
    }

    private static IslandSketch? RasteriseContinent(Plan p, SizeClassSpec spec, double radius, int fold, out string? failure)
    {
        failure = null;
        var reach = (int)Math.Ceiling(radius * (p.Extent + 0.6)) + spec.Opening + 6;
        var size = 2 * reach;
        var half = reach - 0.5;
        var n = size * size;
        var cuts = p.Cut.Select(c => (Prim: c, R: Math.Max(c.Rr * radius, c.RMin))).ToArray();
        var adds = p.Add.Select(c => (Prim: c, R: Math.Max(c.Rr * radius, c.RMin))).ToArray();
        var field = new double[n];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = x - half;
            var dy = y - half;
            var f = double.NegativeInfinity;
            foreach (var (prim, r) in adds)
                f = Math.Max(f, r - SegmentDistance(prim, radius, dx, dy));
            var bays = p.Bays.At(x - reach + 512, y - reach + 512) - 0.5;
            var ripple = p.Ripple.At(x - reach + 512, y - reach + 512) - 0.5;
            var d = Math.Sqrt(dx * dx + dy * dy);
            var c = dx / d;
            var s = dy / d;
            var ck = c;
            var sk = s;
            var harm = 0.0;
            for (var k = 2; k <= Harmonics; k++)
            {
                var nc = ck * c - sk * s;
                var ns = sk * c + ck * s;
                ck = nc;
                sk = ns;
                harm += p.Amps[k] * (sk * p.Pc[k] + ck * p.Ps[k]);
            }
            f += radius * (harm + BayNoise * bays + RippleNoise * ripple);
            foreach (var (prim, r) in cuts)
            {
                var g = r - SegmentDistance(prim, radius, dx, dy) + Math.Min(0.25 * r, 0.12 * radius) * (bays + 0.4 * ripple);
                f = Math.Min(f, -g);
            }
            field[y * size + x] = f;
        }

        // Symmetrise: the same sorted multiset of orbit samples on every orbit tile, so the sum is bit-identical.
        var mask = new bool[n];
        Span<double> orbit = stackalloc double[4];
        for (var i = 0; i < n; i++)
        {
            if (fold == 1) { mask[i] = field[i] > 0; continue; }
            for (var k = 0; k < fold; k++) orbit[k] = field[RotIndex(size, fold, k, i)];
            var o = orbit[..fold];
            o.Sort();
            var sum = 0.0;
            foreach (var v in o) sum += v;
            mask[i] = sum > 0;
        }

        // Symmetric cleanup: closing, opening, keep every component touching the central core disc, fill lakes.
        var m = Erode(Dilate(mask, size, size, p.ClosingR), size, size, p.ClosingR);
        m = Opening(m, size, size, spec.Opening);
        var total = CountTrue(m);
        if (total == 0) { failure = "empty"; return null; }
        var keep = new bool[n];
        var core2 = 0.09 * radius * radius;
        for (var i = 0; i < n; i++)
        {
            if (!m[i] || keep[i]) continue;
            var dx = i % size - half;
            var dy = i / size - half;
            if (dx * dx + dy * dy > core2) continue;
            var comp = Component(m, size, size, i);
            for (var j = 0; j < n; j++)
                if (comp[j]) keep[j] = true;
        }
        var kept = CountTrue(keep);
        if (kept < 0.9 * total) { failure = "fragments"; return null; }
        FillLakes(keep, size, size);
        foreach (var l in p.Land)
        {
            var lx = (int)Math.Floor(half + l.X * radius + 0.5);
            var ly = (int)Math.Floor(half + l.Y * radius + 0.5);
            if (lx < 0 || ly < 0 || lx >= size || ly >= size || !keep[ly * size + lx]) { failure = "feature land"; return null; }
        }

        var t = new char[n];
        for (var i = 0; i < n; i++) t[i] = keep[i] ? Grass : Sea;
        var sketch = new IslandSketch
        {
            W = size, H = size, Cx = reach, Cy = reach, Radius = radius, T = t,
            Archetype = IslandArchetype.Trefoil, SizeClass = IslandSizeClass.Huge,
        };
        IslandPainter.Measure(sketch);
        // The true centre lies half a tile up-left of (Cx, Cy): one tile of slack for placement.
        sketch.BoundRadius++;
        PickAnchor(sketch);
        return sketch;
    }

    /// <summary>Region domains and frames (fold &gt; 1: region k is the rotation image of region 0).</summary>
    private static void BuildRegions(IslandSketch s, int fold, List<(double X, double Y)> dirs, List<(double X, double Y)> centres)
    {
        var size = s.W;
        var n = size * size;
        var half = s.Cx - 0.5;
        var domains = new bool[dirs.Count][];
        for (var r = 0; r < dirs.Count; r++) domains[r] = new bool[n];
        for (var i = 0; i < n; i++)
        {
            var x = i % size;
            var y = i / size;
            if (fold == 4)
            {
                if (x < size / 2 && y < size / 2)
                    for (var k = 0; k < 4; k++) domains[k][RotIndex(size, 4, k, i)] = true;
            }
            else if (fold == 2)
            {
                var first = x + y < size - 1 || (x + y == size - 1 && x < size / 2);
                domains[first ? 0 : 1][i] = true;
            }
            else
            {
                // Angular sectors: strictly the largest projection on a lobe direction (ties belong to no region).
                var dx = x - half;
                var dy = y - half;
                int best = -1;
                double bestDot = double.NegativeInfinity, second = double.NegativeInfinity;
                for (var r = 0; r < dirs.Count; r++)
                {
                    var dot = dx * dirs[r].X + dy * dirs[r].Y;
                    if (dot > bestDot) { second = bestDot; bestDot = dot; best = r; }
                    else if (dot > second) second = dot;
                }
                if (bestDot > second) domains[best][i] = true;
            }
        }

        s.Regions.Clear();
        var count = fold > 1 ? 1 : dirs.Count;
        for (var r = 0; r < count; r++) s.Regions.Add(Frame(s, domains[r], dirs[r], centres[r], half));
        if (fold == 1) return;
        var f0 = s.Regions[0];
        for (var k = 1; k < fold; k++)
        {
            var c = RotIndex(size, fold, k, f0.Centre.Y * size + f0.Centre.X);
            var h = RotIndex(size, fold, k, f0.HarbourPoint.Y * size + f0.HarbourPoint.X);
            var (hx, hy) = (f0.Hx, f0.Hy);
            for (var step = 0; step < k; step++) (hx, hy) = fold == 2 ? (-hx, -hy) : (-hy, hx);
            s.Regions.Add(new RegionFrame(domains[k], new TilePos(c % size, c / size), f0.Radius, hx, hy, new TilePos(h % size, h / size)));
        }
    }

    /// <summary>Frame of one region: centre = lobe centre tile, H = outward lobe direction, harbour point = from
    /// the centre along H to the last land tile of the domain, then 4 tiles back.</summary>
    private static RegionFrame Frame(IslandSketch s, bool[] domain, (double X, double Y) dir, (double X, double Y) centre, double half)
    {
        var cx = (int)Math.Floor(half + centre.X * s.Radius + 0.5);
        var cy = (int)Math.Floor(half + centre.Y * s.Radius + 0.5);
        int lastX = cx, lastY = cy, lastStep = 0;
        for (var k = 1; k < 2 * s.W; k++)
        {
            var x = cx + (int)Math.Round(dir.X * k);
            var y = cy + (int)Math.Round(dir.Y * k);
            if (!s.In(x, y)) break;
            var i = y * s.W + x;
            if (s.IsLand(i) && domain[i]) { lastX = x; lastY = y; lastStep = k; }
        }
        var back = Math.Min(4, lastStep);
        var harbour = new TilePos(lastX - (int)Math.Round(dir.X * back), lastY - (int)Math.Round(dir.Y * back));
        return new RegionFrame(domain, new TilePos(cx, cy), 0.5 * s.Radius, dir.X, dir.Y, harbour);
    }

    // ------------------------------------------------------------------ anchor, harbour

    /// <summary>Anchor = building tile (grass/forest) with the largest sea distance nearest the centre, row-major
    /// tie-break. Bay and lagoon centres lie in water, so the flood-fill anchor is not the geometric centre.</summary>
    public static void PickAnchor(IslandSketch s)
    {
        var dist = IslandPainter.SeaDistance(s);
        for (var i = 0; i < dist.Length; i++)
            if (s.T[i] is not ('g' or 'f')) dist[i] = 0;
        var a = MostInland(dist, s.W, s.Cx, s.Cy);
        if (a < 0) return;
        s.AnchorX = a % s.W;
        s.AnchorY = a / s.W;
    }

    /// <summary>Sets the harbour direction and the harbour point: from the anchor along H to the last land tile,
    /// then 4 tiles back (on bay islands the harbour lies at the back of the bay).</summary>
    public static void SetHarbour(IslandSketch s, double hx, double hy)
    {
        s.Hx = hx;
        s.Hy = hy;
        int lastX = s.AnchorX, lastY = s.AnchorY;
        var lastStep = 0;
        var limit = 2 * Math.Max(s.W, s.H);
        for (var k = 1; k < limit; k++)
        {
            var x = s.AnchorX + (int)Math.Round(hx * k);
            var y = s.AnchorY + (int)Math.Round(hy * k);
            if (!s.In(x, y)) break;
            if (s.IsLand(y * s.W + x)) { lastX = x; lastY = y; lastStep = k; }
        }
        var back = Math.Min(4, lastStep);
        s.HarbourPoint = new TilePos(lastX - (int)Math.Round(hx * back), lastY - (int)Math.Round(hy * back));
    }

    /// <summary>ASCII rendering (one row per line, legend chars; anchor 'A', harbour 'H').</summary>
    public static string Ascii(IslandSketch s)
    {
        var sb = new System.Text.StringBuilder((s.W + 1) * s.H);
        var h = s.Harbour;
        for (var y = 0; y < s.H; y++)
        {
            for (var x = 0; x < s.W; x++)
            {
                var c = s.T[y * s.W + x];
                if (x == s.AnchorX && y == s.AnchorY) c = 'A';
                else if (x == h.X && y == h.Y) c = 'H';
                else if (c == Sea) c = '.';
                else if (c == Grass) c = '#';
                sb.Append(c);
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }
}

/// <summary>DD-018 playability check of a cleaned outline: land range and bound of the class, no narrow necks,
/// compact, a thick enough interior and a not too ragged coast. Returns the first failed rule or null.</summary>
internal static class Playability
{
    public const double MinCompactness = 0.30, MaxCoastRatio = 8.0, NeckKeepShare = 0.9;

    public static string? Check(IslandSketch s, SizeClassSpec spec, (int Min, int Max)? land = null)
    {
        var (min, max) = land ?? (spec.MinLand, spec.MaxLand);
        if (s.Land < min || s.Land > max) return $"land {s.Land}";
        if (s.BoundRadius > spec.MaxBound) return $"bound {s.BoundRadius}";
        if (s.Land < MinCompactness * Math.PI * s.BoundRadius * s.BoundRadius) return "compactness";
        var mask = IslandShapes.LandMask(s);
        var dist = IslandShapes.SeaDistance(mask, s.W, s.H);
        if (dist.Max() < spec.MinSeaDist) return $"sea distance {dist.Max()}";
        if (spec.NeckMin > 0 && !NecksOk(dist, s.W, s.H, spec.NeckMin / 2)) return "neck";
        if (CoastEdges(mask, s.W, s.H) > MaxCoastRatio * Math.Sqrt(s.Land)) return "coast";
        return null;
    }

    /// <summary>Erodes by <paramref name="erode"/> tiles; the largest remaining 4-component must hold ≥ 90 % of the
    /// remaining tiles (no lobe hangs on a neck narrower than ~2·erode+1).</summary>
    private static bool NecksOk(int[] dist, int w, int h, int erode)
    {
        var core = new bool[dist.Length];
        var total = 0;
        for (var i = 0; i < dist.Length; i++)
            if (dist[i] > erode) { core[i] = true; total++; }
        if (total == 0) return false;
        var seen = new bool[dist.Length];
        var stack = new Stack<int>();
        var largest = 0;
        for (var s = 0; s < dist.Length; s++)
        {
            if (!core[s] || seen[s]) continue;
            var size = 0;
            seen[s] = true;
            stack.Push(s);
            while (stack.TryPop(out var i))
            {
                size++;
                var x = i % w;
                var y = i / w;
                foreach (var d in TilePos.Orthogonal)
                {
                    var nx = x + d.X;
                    var ny = y + d.Y;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    var j = ny * w + nx;
                    if (!core[j] || seen[j]) continue;
                    seen[j] = true;
                    stack.Push(j);
                }
            }
            largest = Math.Max(largest, size);
        }
        return largest >= NeckKeepShare * total;
    }

    public static int CoastEdges(bool[] m, int w, int h)
    {
        var edges = 0;
        for (var i = 0; i < m.Length; i++)
        {
            if (!m[i]) continue;
            var x = i % w;
            var y = i / w;
            foreach (var d in TilePos.Orthogonal)
            {
                var nx = x + d.X;
                var ny = y + d.Y;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !m[ny * w + nx]) edges++;
            }
        }
        return edges;
    }
}

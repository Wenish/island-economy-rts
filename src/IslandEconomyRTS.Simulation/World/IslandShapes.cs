using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>DD-018 island size classes (land pre-beach, including rivers and lakes).</summary>
public enum IslandSizeClass
{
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
        new(IslandSizeClass.Small, 150, 499, 16, 2, 0, 3),
        new(IslandSizeClass.Medium, 500, 1099, 24, 2, 9, 5),
        new(IslandSizeClass.Large, 1100, 2399, 34, 3, 11, 7),
        new(IslandSizeClass.Huge, 4400, 7000, 62, 3, 13, 9),
    ];

    public static SizeClassSpec Spec(IslandSizeClass c) => Specs[(int)c];

    /// <summary>Class of an island with <paramref name="land"/> tiles (gaps between ranges go to the lower class).</summary>
    public static IslandSizeClass ClassOf(int land) => land switch
    {
        < 500 => IslandSizeClass.Small,
        < 1100 => IslandSizeClass.Medium,
        < 4400 => IslandSizeClass.Large,
        _ => IslandSizeClass.Huge,
    };

    // Round, Bay, Peninsulas, Dumbbell, Crescent, Lagoon, Trefoil, Fjord.
    private static readonly int[][] ClassWeights =
    [
        [50, 15, 10, 0, 25, 0, 0, 0],
        [25, 20, 15, 10, 15, 0, 5, 10],
        [15, 20, 15, 12, 10, 10, 8, 10],
        [0, 20, 20, 20, 0, 10, 15, 15],
    ];
    private static readonly int[] StartWeights = [25, 35, 15, 0, 10, 0, 0, 15];

    private static int[] Weights(IslandSizeClass c, bool start) => start ? StartWeights : ClassWeights[(int)c];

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
                // Bays between neighbouring headlands stay water (Small: the opening rounds them off).
                if (spec.Class != IslandSizeClass.Small) p.Water.Add(Mul(Rot(dirs[0], 60), 0.85));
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
                var n = spec.Class == IslandSizeClass.Medium || spec.Class == IslandSizeClass.Small ? 1 : rng.Next(1, 4);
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
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = (double)(x - reach);
            var dy = (double)(y - reach);
            var f = double.NegativeInfinity;
            foreach (var (prim, r) in adds)
                f = Math.Max(f, r - SegmentDistance(prim, radius, dx, dy));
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

        var cleaned = Clean(mask, size, size, p.ClosingR, spec.Opening, reach, reach, out failure);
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
        var total = m.Count(b => b);
        if (total == 0) { failure = "empty"; return null; }
        var dist = SeaDistance(m, w, h);
        var anchor = MostInland(dist, w, cx, cy);
        var keep = Component(m, w, h, anchor);
        var kept = keep.Count(b => b);
        if (kept < 0.9 * total) { failure = "fragments"; return null; }
        FillLakes(keep, w, h);
        return keep;
    }

    /// <summary>Morphological opening with the disc dx²+dy² ≤ r²+r (symmetric, so rotation-equivariant).</summary>
    public static bool[] Opening(bool[] mask, int w, int h, int r) => r <= 0 ? (bool[])mask.Clone() : Dilate(Erode(mask, w, h, r), w, h, r);

    private static List<(int X, int Y)> DiscOffsets(int r)
    {
        var list = new List<(int, int)>();
        for (var dy = -r; dy <= r; dy++)
        for (var dx = -r; dx <= r; dx++)
            if (dx * dx + dy * dy <= r * r + r) list.Add((dx, dy));
        return list;
    }

    private static bool[] Dilate(bool[] m, int w, int h, int r)
    {
        var offs = DiscOffsets(r);
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            if (!m[y * w + x]) continue;
            foreach (var (dx, dy) in offs)
            {
                var nx = x + dx;
                var ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h) o[ny * w + nx] = true;
            }
        }
        return o;
    }

    private static bool[] Erode(bool[] m, int w, int h, int r)
    {
        var offs = DiscOffsets(r);
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            if (!m[y * w + x]) continue;
            var all = true;
            foreach (var (dx, dy) in offs)
            {
                var nx = x + dx;
                var ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || !m[ny * w + nx]) { all = false; break; }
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

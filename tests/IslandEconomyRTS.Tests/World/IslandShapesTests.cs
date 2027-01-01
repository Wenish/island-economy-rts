using System.Text;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Tests.World;

/// <summary>DD-018/DD-019 island shape archetypes: size classes, playability, determinism, anchors, harbours, ridges.
/// Set ISLAND_SHAPES_DUMP=&lt;dir&gt; to write ASCII dumps of every archetype × class.</summary>
public class IslandShapesTests
{
    private const int Seeds = 20;

    public static IEnumerable<object[]> Combos()
    {
        foreach (var c in Enum.GetValues<IslandSizeClass>())
        foreach (var a in Enum.GetValues<IslandArchetype>())
            if (IslandShapes.Allowed(c, start: false, a)) yield return [c.ToString(), a.ToString(), false];
        // Start islands: Large, or the largest class when it is below Large (DD-019; the lobby's largest class is at
        // least Small), with the scaled promise.
        foreach (var c in new[] { IslandSizeClass.Small, IslandSizeClass.Medium, IslandSizeClass.Large })
        foreach (var a in Enum.GetValues<IslandArchetype>())
            if (IslandShapes.Allowed(c, start: true, a)) yield return [c.ToString(), a.ToString(), true];
    }

    private static (IslandSizeClass, IslandArchetype) Parse(string c, string a) =>
        (Enum.Parse<IslandSizeClass>(c), Enum.Parse<IslandArchetype>(a));

    private static (int Min, int Max)? StartRange(IslandSizeClass c, bool start) =>
        start ? (StartPromise.For(c).MinLand, StartPromise.For(c).MaxLand) : null;

    private static IslandSketch? Make(IslandSizeClass c, IslandArchetype a, bool start, int seed, out string? failure) =>
        IslandShapes.Generate(a, c, new SimRandom((ulong)seed, stream: 77), start ? (1.0, 0.0) : null, StartRange(c, start), out failure);

    [Fact]
    public void Size_classes_follow_the_design_table()
    {
        Assert.Equal(5, Enum.GetValues<IslandSizeClass>().Length);
        Assert.Equal((350, 550), (IslandShapes.Spec(IslandSizeClass.Tiny).MinLand, IslandShapes.Spec(IslandSizeClass.Tiny).MaxLand));
        Assert.Equal((700, 1000), (IslandShapes.Spec(IslandSizeClass.Small).MinLand, IslandShapes.Spec(IslandSizeClass.Small).MaxLand));
        Assert.Equal((1200, 1700), (IslandShapes.Spec(IslandSizeClass.Medium).MinLand, IslandShapes.Spec(IslandSizeClass.Medium).MaxLand));
        Assert.Equal((2100, 2900), (IslandShapes.Spec(IslandSizeClass.Large).MinLand, IslandShapes.Spec(IslandSizeClass.Large).MaxLand));
        Assert.Equal((4600, 6200), (IslandShapes.Spec(IslandSizeClass.Huge).MinLand, IslandShapes.Spec(IslandSizeClass.Huge).MaxLand));
        // A Huge island holds about two start islands' worth of building land (shared mainlands grow per player).
        Assert.True(IslandShapes.Spec(IslandSizeClass.Huge).MinLand >= 2 * IslesGuarantees.MinLand);
        Assert.Equal(IslandSizeClass.Tiny, IslandShapes.ClassOf(699));
        Assert.Equal(IslandSizeClass.Small, IslandShapes.ClassOf(700));
        Assert.Equal(IslandSizeClass.Small, IslandShapes.ClassOf(1199));
        Assert.Equal(IslandSizeClass.Medium, IslandShapes.ClassOf(1200));
        Assert.Equal(IslandSizeClass.Large, IslandShapes.ClassOf(2100));
        Assert.Equal(IslandSizeClass.Large, IslandShapes.ClassOf(4599));
        Assert.Equal(IslandSizeClass.Huge, IslandShapes.ClassOf(4600));
        Assert.False(IslandShapes.Allowed(IslandSizeClass.Tiny, false, IslandArchetype.Fjord));
        Assert.False(IslandShapes.Allowed(IslandSizeClass.Small, false, IslandArchetype.Lagoon));
        Assert.False(IslandShapes.Allowed(IslandSizeClass.Huge, false, IslandArchetype.Round));
        // Tiny start islands (largest class Tiny is not a lobby option, but Small can be) never use fjords.
        Assert.False(IslandShapes.Allowed(IslandSizeClass.Tiny, true, IslandArchetype.Fjord));
    }

    /// <summary>DD-019 lakes and rivers per class: Tiny never has lakes; lake and river ranges grow with the class.</summary>
    [Fact]
    public void Lakes_and_rivers_scale_with_the_class()
    {
        Assert.Equal((0.50, 12, 12), IslandPainter.LakesFor(IslandSizeClass.Tiny));
        Assert.Equal((0.25, 12, 18), IslandPainter.LakesFor(IslandSizeClass.Small));
        Assert.Equal((0.30, 15, 25), IslandPainter.LakesFor(IslandSizeClass.Medium));
        Assert.Equal((0.35, 20, 32), IslandPainter.LakesFor(IslandSizeClass.Large));
        Assert.Equal((0.40, 28, 45), IslandPainter.LakesFor(IslandSizeClass.Huge));
        Assert.Equal((0, 1), IslandPainter.RiversFor(IslandSizeClass.Tiny));
        Assert.Equal((3, 5), IslandPainter.RiversFor(IslandSizeClass.Huge));
        for (var seed = 1; seed <= 10; seed++)
        {
            // DD-166: a Tiny island has no river or one from a mountain or a lake of 12 tiles.
            var s = Make(IslandSizeClass.Tiny, IslandArchetype.Round, false, seed, out _)!;
            IslandPainter.CarveRivers(s, new SimRandom((ulong)seed, stream: 9));
            Assert.Contains(s.T.Count(c => c == RiverCarver.LakeChar), new[] { 0, 12 });
            Assert.InRange(s.Rivers, 0, 1);
        }
    }

    /// <summary>DD-019 start promises: Large explicit, smaller start classes scaled (forest ≈ 12 %, harbour region
    /// ≈ 45 % of the smallest land), Tiny start islands from the top of the Tiny range.</summary>
    [Fact]
    public void Start_promises_scale_with_the_start_class()
    {
        Assert.Equal(new StartPromise(2100, 2900, 260, 1250), StartPromise.For(IslandSizeClass.Large));
        Assert.Equal(new StartPromise(1200, 1700, 144, 540), StartPromise.For(IslandSizeClass.Medium));
        Assert.Equal(new StartPromise(700, 1000, 84, 315), StartPromise.For(IslandSizeClass.Small));
        Assert.Equal(new StartPromise(480, 550, 58, 216), StartPromise.For(IslandSizeClass.Tiny));
        Assert.Equal(int.MaxValue, StartPromise.Region.MaxLand);
        Assert.Equal(2100, StartPromise.Region.MinLand);
    }

    [Theory]
    [MemberData(nameof(Combos))]
    public void Archetypes_are_playable_in_their_class(string cls, string archetype, bool start)
    {
        var (c, a) = Parse(cls, archetype);
        var spec = IslandShapes.Spec(c);
        var own = 0;
        var failures = new List<string>();
        for (var seed = 1; seed <= Seeds; seed++)
        {
            var s = Make(c, a, start, seed, out var failure);
            Assert.NotNull(s);
            Assert.Null(Playability.Check(s, spec, StartRange(c, start)));
            if (s.Archetype == a) own++;
            else failures.Add(failure ?? "?");

            // One 4-connected land mass, no lakes, already open (cleanup is idempotent), anchor is inland land.
            var mask = IslandShapes.LandMask(s);
            Assert.Equal(mask, IslandShapes.Opening(mask, s.W, s.H, spec.Opening));
            Assert.Equal(s.Land, Reachable(s, s.AnchorX, s.AnchorY));
            Assert.Equal(s.Land, mask.Count(b => b));
            Assert.Equal(s.W * s.H - s.Land, Reachable(s, 0, 0));
            Assert.Equal('g', s.T[s.AnchorY * s.W + s.AnchorX]);
            Assert.Equal(c, s.SizeClass);
        }
        // The archetype itself (not the Round fallback) comes out almost always.
        Assert.True(own >= Seeds - 2, $"{a}/{c}: only {own}/{Seeds} own shapes; failures: {string.Join(", ", failures)}");
    }

    [Theory]
    [MemberData(nameof(Combos))]
    public void Archetypes_are_deterministic(string cls, string archetype, bool start)
    {
        var (c, a) = Parse(cls, archetype);
        var x = Make(c, a, start, 4711, out _)!;
        var y = Make(c, a, start, 4711, out _)!;
        Assert.Equal(x.T, y.T);
        Assert.Equal((x.AnchorX, x.AnchorY, x.Archetype), (y.AnchorX, y.AnchorY, y.Archetype));
    }

    [Fact]
    public void Bay_islands_put_the_harbour_at_the_back_of_the_bay()
    {
        var hits = 0;
        for (var seed = 1; seed <= Seeds; seed++)
        {
            var s = Make(IslandSizeClass.Large, IslandArchetype.Bay, true, seed, out _)!;
            if (s.Archetype != IslandArchetype.Bay) continue;
            // The bay opens towards +x: the geometric centre lies in or next to it, the anchor sits behind it.
            Assert.True(s.AnchorX < s.Cx);
            IslandShapes.SetHarbour(s, 1, 0);
            var h = s.Harbour;
            Assert.True(s.IsLand(h.Y * s.W + h.X));
            // Sea lies straight ahead of the harbour point (the bay), within a few tiles.
            var sea = Enumerable.Range(1, 8).Any(k => s.In(h.X + k, h.Y) && !s.IsLand(h.Y * s.W + h.X + k));
            if (sea) hits++;
        }
        Assert.True(hits >= Seeds - 2, $"harbour faces the bay on {hits}/{Seeds}");
    }

    [Fact]
    public void Region_mountains_fit_on_bay_islands_and_keep_the_promises()
    {
        var ok = 0;
        for (var seed = 1; seed <= Seeds; seed++)
        {
            var s = Make(IslandSizeClass.Large, IslandArchetype.Bay, true, seed, out _)!;
            IslandShapes.SetHarbour(s, 1, 0);
            var frame = RegionFrame.WholeIsland(s);
            var dist = IslandPainter.SeaDistance(s);
            var rng = new SimRandom((ulong)seed, stream: 5);
            Assert.True(IslandPainter.AddMountain(s, dist, iron: true, rng, frame, MountainSize.Large));
            Assert.True(IslandPainter.AddMountain(s, dist, iron: false, rng, frame, MountainSize.Medium));
            var m = s.Iron.Single();
            Assert.Equal('r', s.T[m.Y * s.W + m.X]);
            Assert.True(m.DistanceSquared(s.Harbour) >= 81);
            IslandPainter.PaintForest(s, 0.40, new SimRandom((ulong)seed, stream: 6));
            if (IslesGuarantees.Check(s, StartPromise.Large) is null) ok++;
            Assert.Equal(IslesGuarantees.Check(s), IslesGuarantees.Check(s, StartPromise.Large));
        }
        Assert.True(ok >= Seeds / 2, $"start promises hold on {ok}/{Seeds} bay islands");
    }

    [Fact]
    public void Region_check_counts_only_its_domain()
    {
        var s = Make(IslandSizeClass.Huge, IslandArchetype.Dumbbell, false, 3, out _)!;
        var half = new bool[s.T.Length];
        for (var i = 0; i < half.Length; i++) half[i] = i % s.W < s.Cx;
        var frame = new RegionFrame(half, new TilePos(s.Cx / 2, s.Cy), s.Radius, -1, 0, new TilePos(s.AnchorX, s.AnchorY));
        // No iron in the region yet: mountains fail before anything else, land counts the domain only.
        var reason = IslesGuarantees.Check(s, StartPromise.Region, frame);
        Assert.NotNull(reason);
        var domainLand = Enumerable.Range(0, s.T.Length).Count(i => half[i] && s.IsLand(i));
        Assert.True(domainLand < s.Land);
        Assert.Equal($"land {domainLand}", IslesGuarantees.Check(s, StartPromise.Region with { MinLand = domainLand + 1 }, frame));
    }

    [Fact]
    public void Legacy_shape_keeps_centre_anchor_and_harbour()
    {
        var s = IslandPainter.Shape(22, new SimRandom(5, stream: 3));
        Assert.Equal((s.Cx, s.Cy), (s.AnchorX, s.AnchorY));
        Assert.Null(s.HarbourPoint);
        s.Hx = 0;
        s.Hy = 1;
        Assert.Equal(new TilePos(s.Cx, s.Cy + (int)Math.Round(22 * 0.75)), s.Harbour);
    }

    [Fact]
    public void Dump_every_archetype_and_class()
    {
        var dir = Environment.GetEnvironmentVariable("ISLAND_SHAPES_DUMP");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        var summary = new StringBuilder();
        foreach (var combo in Combos())
        {
            var (c, a) = Parse((string)combo[0], (string)combo[1]);
            var start = (bool)combo[2];
            var sb = new StringBuilder();
            var own = 0;
            var reasons = new Dictionary<string, int>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var seed = 1; seed <= 20; seed++)
            {
                var s = Make(c, a, start, seed, out var failure);
                if (s is null) { reasons["NULL " + failure] = reasons.GetValueOrDefault("NULL " + failure) + 1; continue; }
                if (start) IslandShapes.SetHarbour(s, 1, 0);
                if (s.Archetype == a) own++;
                else reasons[failure ?? "?"] = reasons.GetValueOrDefault(failure ?? "?") + 1;
                if (seed > 6) continue;
                sb.Append($"seed {seed}: {s.Archetype} land {s.Land} bound {s.BoundRadius} {s.W}x{s.H}\n");
                sb.Append(IslandShapes.Ascii(s)).Append('\n');
            }
            var name = $"{(start ? "start" : c.ToString().ToLowerInvariant())}_{a.ToString().ToLowerInvariant()}.txt";
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
            summary.Append($"{name}: own {own}/20 {watch.ElapsedMilliseconds / 20} ms/island {string.Join(",", reasons.Select(r => $"{r.Key}={r.Value}"))}\n");
        }
        File.WriteAllText(Path.Combine(dir, "summary.txt"), summary.ToString());
    }

    private static int Reachable(IslandSketch s, int x0, int y0)
    {
        var start = y0 * s.W + x0;
        var land = s.IsLand(start);
        var seen = new bool[s.T.Length];
        var stack = new Stack<int>();
        seen[start] = true;
        stack.Push(start);
        var n = 0;
        while (stack.TryPop(out var i))
        {
            n++;
            foreach (var d in TilePos.Orthogonal)
            {
                var x = i % s.W + d.X;
                var y = i / s.W + d.Y;
                if (!s.In(x, y)) continue;
                var j = y * s.W + x;
                if (seen[j] || s.IsLand(j) != land) continue;
                seen[j] = true;
                stack.Push(j);
            }
        }
        return n;
    }
}

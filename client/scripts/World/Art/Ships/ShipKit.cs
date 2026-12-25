using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>What lies on deck when a ship is loaded.</summary>
public enum CargoKind { Crate, Barrel, Sack, Bale, Logs, Canvas }

/// <summary>Place for one piece of cargo; <paramref name="At"/> is on the deck.</summary>
public readonly record struct CargoPlace(Vector3 At, CargoKind Kind, float Size = 1f, float Yaw = 0f);

/// <summary>Parts of a ship hull: strakes, trim, decks, raised decks, stern, gun ports. Sails and rigging: <c>ShipKit.Rig.cs</c>.
/// Bow = +X, waterline y = 0, +Z = starboard; everything on the sides is built for both. Guide:
/// <c>docs/art-direction/ships.md</c>.</summary>
public sealed partial class ShipKit
{
    private static readonly float[] Sides = [-1f, 1f];

    public ShipKit(ShipHull hull, float bulwark)
    {
        Hull = hull;
        Main = new Level(hull.Stern, hull.Bow, x => hull.Side(x, 1f), bulwark);
    }

    /// <summary>Off while a bare hull is built: spars, sails and ropes are left out.</summary>
    public static bool Rigged { get; set; } = true;

    public ShipHull Hull { get; }
    /// <summary>The main deck.</summary>
    public Level Main { get; }
    /// <summary>Props of the buildings (barrels, crates, struts); its accent mesh takes the owner's colour.</summary>
    public BuildingKit B { get; } = new(0, 0, 0);
    public MeshKit M => B.M;
    public MeshKit A => B.A;

    /// <summary>Muzzle and outward direction of the gun places on the starboard side, in the order in which they are filled.</summary>
    public List<(Vector3 At, Vector3 Out)> Guns { get; } = [];
    /// <summary>Places for goods and for soldiers (feet), in the order in which they are filled.</summary>
    public List<CargoPlace> Cargo { get; } = [];
    public List<Vector3> Troops { get; } = [];
    public Vector3 MastTop { get; set; }
    public Vector3 Lantern { get; private set; }

    private int _seed = 11;
    private byte NextSeed() => (byte)(_seed = (_seed * 73 + 41) % 251);

    private static Vector3 On(Vector3 p, float side) => p with { Z = p.Z * side };

    /// <summary>Builds something that looks along local +Z on the outside of the hull, on both sides.</summary>
    private void OnSides(Vector3 at, Vector3 normal, Action build)
    {
        foreach (var s in Sides) B.At(On(at, s), Mathf.Atan2(normal.X, normal.Z * s), build);
    }

    // ---------------------------------------------------------------- shell

    /// <summary>The sides from below the water to the rail, one strip per board. <c>Top</c> = upper edge (0 waterline, 1 rail);
    /// <c>Owner</c> puts the strip into the accent mesh.</summary>
    public void Strakes(params (float Top, Paint Paint, bool Owner)[] strakes)
    {
        const float wet = 0.10f;
        Strip(-1f, wet, S.Tarred, M);
        var from = wet;
        foreach (var (top, paint, owner) in strakes)
        {
            Strip(from, top, paint, owner ? A : M);
            from = top;
        }

        void Strip(float v0, float v1, Paint paint, MeshKit kit)
        {
            var height = Hull.Side(0, v1).Y - Hull.Side(0, v0).Y;
            Shell(kit, Hull.Stern, Hull.Bow, x => Hull.Side(x, v0), x => Hull.Side(x, v1), x => Hull.Normal(x, v0), x => Hull.Normal(x, v1), height, paint);
        }
    }

    /// <summary>Strip between two lines along the ship, on both sides.</summary>
    private void Shell(MeshKit kit, float from, float to, Func<float, Vector3> low, Func<float, Vector3> high, Func<float, Vector3> nLow, Func<float, Vector3> nHigh, float height, Paint paint)
    {
        var xs = Hull.Frames(from, to).ToArray();
        var size = new Vector2(Hull.Length, height);
        var seed = NextSeed();
        foreach (var s in Sides)
            for (var i = 0; i + 1 < xs.Length; i++)
            {
                MeshKit.Corner3 C(float x, bool top) => new(On(top ? high(x) : low(x), s), On(top ? nHigh(x) : nLow(x), s), new Vector2(x - Hull.Stern, top ? height : 0));
                kit.Sheet(C(xs[i], false), C(xs[i + 1], false), C(xs[i + 1], true), C(xs[i], true), paint, size, seed);
            }
    }

    /// <summary>Raised beam along the hull (wale, gilded line) at height <paramref name="v"/> of the side.</summary>
    public void Wale(float v, Paint paint, float thick = 0.030f, float height = 0.035f, float from = 0f, float to = 1f, bool owner = false) =>
        Beam(owner ? A : M, Hull.Stern + from * Hull.Length, Hull.Stern + to * Hull.Length, x => Hull.Side(x, v), thick, height, paint);

    /// <summary>Cap on the edge of a deck, wide enough to be read from far away.</summary>
    public void Cap(Level level, Paint paint, float width = 0.055f, float height = 0.035f, bool owner = false) =>
        Beam(owner ? A : M, level.From, level.To, level.Top, width / 2f, height, paint, width / 2f);

    /// <summary>Beam with an outer and an upper face (and an inner one if it is a cap), centred on the line.</summary>
    private void Beam(MeshKit kit, float from, float to, Func<float, Vector3> line, float outer, float height, Paint paint, float inner = 0f)
    {
        var xs = Hull.Frames(from, to).ToArray();
        var seed = NextSeed();
        var size = new Vector2(Hull.Length, height);
        foreach (var s in Sides)
            for (var i = 0; i + 1 < xs.Length; i++)
            {
                Vector3 P(float x, float z, float y) => On(line(x) + new Vector3(0, y, z), s);
                MeshKit.Corner3 C(float x, float z, float y, Vector3 n, float v) => new(P(x, z, y), n, new Vector2(x - Hull.Stern, v));
                var (a, b, h) = (xs[i], xs[i + 1], height / 2f);
                var side = new Vector3(0, 0.25f, s).Normalized();
                kit.Sheet(C(a, outer, -h, side, 0), C(b, outer, -h, side, 0), C(b, outer, h, side, height), C(a, outer, h, side, height), paint, size, seed);
                kit.Sheet(C(a, outer, h, Vector3.Up, 0), C(b, outer, h, Vector3.Up, 0), C(b, -inner, h, Vector3.Up, height), C(a, -inner, h, Vector3.Up, height), paint, size, seed);
                if (inner > 0) kit.Sheet(C(a, -inner, -h, -side, 0), C(b, -inner, -h, -side, 0), C(b, -inner, h, -side, height), C(a, -inner, h, -side, height), paint, size, seed);
            }
    }

    /// <summary>Stem from the keel to a bit above the rail, and the rudder.</summary>
    public void StemAndRudder(Paint paint, float above = 0.07f, float thick = 0.060f)
    {
        var last = Hull.Side(Hull.Bow, -0.9f) with { Z = 0 };
        foreach (var v in new[] { 0f, 0.4f, 0.75f, 1f })
        {
            var p = Hull.Side(Hull.Bow, v) with { Z = 0 } + new Vector3(0.012f, v >= 1f ? above : 0, 0);
            B.Strut(last, p, thick, paint);
            last = p;
        }
        var (low, high) = (Hull.Side(Hull.Stern, -0.9f) with { Z = 0 }, Hull.Side(Hull.Stern, 0.62f) with { Z = 0 });
        B.Strut(low + new Vector3(-0.035f, 0, 0), high + new Vector3(-0.035f, 0, 0), 0.050f, paint);
        B.Strut(low + new Vector3(-0.085f, 0, 0), high + new Vector3(-0.060f, -0.10f, 0), 0.040f, paint);
    }

    /// <summary>Flat stern: one row of boards per pair of edges, from the water up.</summary>
    public void Transom(Paint paint, params Level[] raised)
    {
        var rows = new List<Vector3> { Hull.Side(Hull.Stern, -1f), Hull.Side(Hull.Stern, 0.10f), Hull.Side(Hull.Stern, 0.5f), Hull.Side(Hull.Stern, 1f) };
        rows.AddRange(raised.Select(l => l.Top(l.From)));
        for (var i = 0; i + 1 < rows.Count; i++)
            M.QuadFacing(On(rows[i], -1), rows[i], rows[i + 1], On(rows[i + 1], -1), i == 0 ? S.Tarred : paint.Lightened(0.03f * (i % 2)), Vector3.Left);
    }

    // ---------------------------------------------------------------- decks

    /// <summary>Planks and the inside of the bulwark of a deck between two frames.</summary>
    public void Deck(Level level, float from, float to, Paint planks, Paint inside)
    {
        var xs = Hull.Frames(from, to).ToArray();
        var beam = xs.Max(x => level.Deck(x).Z) * 2f;
        var (size, seed) = (new Vector2(Hull.Length, beam), NextSeed());
        var wall = new Vector2(Hull.Length, level.Bulwark);
        for (var i = 0; i + 1 < xs.Length; i++)
        {
            MeshKit.Corner3 D(float x, float s) => new(On(level.Deck(x), s), Vector3.Up, new Vector2(x - Hull.Stern, level.Deck(x).Z * s + beam / 2f));
            M.Sheet(D(xs[i], -1), D(xs[i + 1], -1), D(xs[i + 1], 1), D(xs[i], 1), planks, size, seed);
            foreach (var s in Sides)
            {
                MeshKit.Corner3 W(float x, bool top) => new(On(top ? level.Top(x) : level.Deck(x), s), new Vector3(0, 0, -s), new Vector2(x - Hull.Stern, top ? level.Bulwark : 0));
                M.Sheet(W(xs[i], false), W(xs[i + 1], false), W(xs[i + 1], true), W(xs[i], true), inside, wall, seed);
            }
        }
    }

    /// <summary>Raises the sides of <paramref name="below"/> by <paramref name="height"/> for a castle, with planks and a front wall.
    /// The edge sweeps up over <paramref name="swoop"/> tiles: at the front of a stern deck, at the back of a <paramref name="fore"/>
    /// deck. <paramref name="overhang"/> = how far the stern reaches out further up.</summary>
    public Level Raise(Level below, float from, float to, float height, float swoop, Paint paint, Paint planks, float inset = 0.02f, float overhang = 0f, float bulwark = 0.06f, bool fore = false, bool owner = false)
    {
        float Rise(float x) => fore ? Mathf.SmoothStep(from, from + swoop, x) : 1f - Mathf.SmoothStep(to - swoop, to, x);
        float Back(float x) => 1f - Mathf.SmoothStep(from, from + Hull.Length * 0.22f, x);
        Vector3 Top(float x)
        {
            var r = Rise(x);
            var p = below.Top(x);
            return new Vector3(p.X - overhang * Back(x) * r, p.Y + height * r, Mathf.Max(p.Z - inset * r, 0.004f));
        }
        var level = new Level(from, to, Top, bulwark);
        Vector3 N(float x) => (Hull.Normal(x, 0.9f) with { Y = 0 }).Normalized();
        Shell(owner ? A : M, from, to, below.Top, Top, N, N, height, paint);
        var (deckFrom, deckTo) = fore ? (from + swoop * 0.8f, to) : (from, to - swoop * 0.8f);
        Deck(level, deckFrom, deckTo, planks, (owner ? S.Wood : paint).Darkened(0.12f));
        // Wall between the two decks.
        var x = fore ? deckFrom : deckTo;
        var (low, high) = (below.Deck(x), level.Deck(x));
        M.QuadFacing(On(low, -1), low, high, On(high, -1), (owner ? S.Wood : paint).Darkened(0.05f), fore ? Vector3.Left : Vector3.Right);
        foreach (var s in Sides) B.Strut(On(high, s) + new Vector3(0, 0.005f, 0), new Vector3(high.X, high.Y + 0.005f, 0), 0.034f, S.WoodLight);
        return level with { From = from, To = to };
    }

    /// <summary>Door and windows in the wall below the front edge of a stern deck.</summary>
    public void CabinFront(Level below, Level above, float x, int windows, Paint door)
    {
        var (low, high) = (below.Deck(x).Y, above.Deck(x).Y);
        var tall = Mathf.Min((high - low) * 0.86f, 0.34f);
        M.Box(new Vector3(x + 0.012f, low, 0), new Vector3(0.03f, tall, 0.17f), door);
        for (var i = 0; i < windows; i++)
            foreach (var s in Sides)
                M.Box(new Vector3(x + 0.012f, low + tall * 0.40f, s * (0.19f + 0.15f * i)), new Vector3(0.03f, tall * 0.50f, 0.11f), S.CabinWindow);
    }

    /// <summary>Balusters and a hand rail on the edge of a deck.</summary>
    public void Railing(Level level, float from, float to, float height, Paint paint, Paint? posts = null, float gap = 0.15f)
    {
        var n = Math.Max(2, Mathf.RoundToInt((to - from) / gap));
        for (var i = 0; i <= n; i++)
            foreach (var s in Sides)
                M.Box(On(level.Top(Mathf.Lerp(from, to, i / (float)n)), s), new Vector3(0.026f, height, 0.026f), posts ?? paint);
        Beam(M, from, to, x => level.Top(x) + new Vector3(0, height, 0), 0.020f, 0.030f, paint, 0.020f);
    }

    /// <summary>Row of windows in the flat stern between the edges of two decks, with a gilded ledge below.</summary>
    public void SternWindows(Level below, Level above, int count, Paint ledge, float share = 0.80f)
    {
        var (low, high) = (below.Top(below.From), above.Top(above.From));
        var h = high.Y - low.Y;
        var mid = (low + high) / 2f;
        var step = mid.Z * 2f * share / count;
        for (var i = 0; i < count; i++)
            M.Box(new Vector3(mid.X - 0.010f, low.Y + h * 0.24f, (i - (count - 1) / 2f) * step), new Vector3(0.045f, h * 0.60f, step * 0.72f), S.CabinWindow);
        M.Box(new Vector3(low.X - 0.015f, low.Y - 0.012f, 0), new Vector3(0.060f, 0.034f, low.Z * 2f + 0.05f), ledge);
    }

    /// <summary>Windows in the sides of a raised deck.</summary>
    public void SideWindows(Level below, Level above, float size, params float[] xs)
    {
        foreach (var x in xs)
        {
            var at = below.Top(x).Lerp(above.Top(x), 0.5f);
            OnSides(at, Hull.Normal(x, 0.9f), () => M.Box(new Vector3(0, -size * 0.55f, 0.004f), new Vector3(size * 0.86f, size * 1.1f, 0.030f), S.CabinWindow));
        }
    }

    public void Hatch(float x, float length, float width)
    {
        var y = Main.Deck(x).Y;
        M.Box(new Vector3(x, y, 0), new Vector3(length, 0.045f, width), S.WoodDark);
        M.Box(new Vector3(x, y + 0.045f, 0), new Vector3(length * 0.84f, 0.010f, width * 0.80f), S.Wood.Darkened(0.25f));
        for (var i = -1; i <= 1; i++) M.Box(new Vector3(x + i * length * 0.25f, y + 0.050f, 0), new Vector3(0.022f, 0.012f, width * 0.80f), S.WoodLight);
    }

    /// <summary>Gun port with its lid shut. Mounted guns open it (<see cref="ShipLoad"/>).</summary>
    public void GunPort(float x, float v, Paint frame, Paint lid, float size = 0.105f)
    {
        var (at, normal) = (Hull.Side(x, v), Hull.Normal(x, v) with { Y = 0 });
        normal = normal.Normalized();
        OnSides(at, normal, () =>
        {
            M.Box(new Vector3(0, -size / 2f, 0), new Vector3(size, size, 0.034f), frame);
            M.Box(new Vector3(0, -size * 0.34f, 0.010f), new Vector3(size * 0.68f, size * 0.68f, 0.034f), lid);
        });
        Guns.Add((at, normal));
    }

    /// <summary>Stern lantern on a short post. The last main one shines on the water at night.</summary>
    public void AddLantern(Vector3 foot, float size = 1f, float post = 0.10f, bool main = true)
    {
        M.Box(foot, new Vector3(0.026f, post, 0.026f), S.Gilt);
        var at = foot + new Vector3(0, post, 0);
        M.Box(at, new Vector3(0.095f, 0.020f, 0.095f) * size, S.Gilt);
        M.TaperedBox(at + new Vector3(0, 0.020f * size, 0), new Vector2(0.060f, 0.060f) * size, new Vector2(0.085f, 0.085f) * size, 0.085f * size, S.Lantern);
        M.Pyramid(at + new Vector3(0, 0.105f * size, 0), 0.125f * size, 0.125f * size, 0.070f * size, S.Gilt);
        if (main) Lantern = at + new Vector3(0, 0.06f * size, 0);
    }
}

using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Rocks in the open sea (DD-174). They stand on the sea floor and come up through the water line, so they have a foot under water and a
/// notch where the waves gnaw at them. What a reef looks like follows only from its tiles and its number on the map: every client builds the same one,
/// nothing is sent or saved.</summary>
public sealed partial class MountainModel
{
    private const float Sea = ArtStyle.SeaLevel - ArtStyle.LandLevel;
    /// <summary>The foot of the rocks, below the floor of the shoal.</summary>
    private const float SeaFoot = -0.85f;
    /// <summary>Water that stays free along the edge of the tiles: ships pass there.</summary>
    private const float Shore = 0.07f;

    /// <summary>Rocks in the open sea instead of a mountain on land.</summary>
    public bool InSea { get; }

    /// <summary>Kinds of reefs, in the order in which they take turns on the map.</summary>
    public enum Reef { Stacks, Skerries, Arch, Table, Fins, Twins, Needle }
    /// <summary>What a reef looks like (<see cref="InSea"/>).</summary>
    public Reef Look { get; private set; }
    private static readonly int ReefKinds = Enum.GetValues<Reef>().Length;

    /// <param name="R">Half width at the water line, in tiles.</param>
    /// <param name="H">Height above the water.</param>
    /// <param name="Top">Width of the top compared with the foot.</param>
    /// <param name="Near">Distance to the rocks beside it compared with both half widths: below 1 they run into each other.</param>
    /// <param name="Long">Length compared with the width, along <paramref name="Turn"/>.</param>
    /// <param name="Tilt">How far the top falls off across its length, as a share of the height.</param>
    /// <param name="Lean">How far the rock leans towards its high side.</param>
    /// <param name="Whole">Nothing has broken off its sides.</param>
    private readonly record struct SeaRock(float R, float H, float Top, float Near = 0.9f, float Long = 1.15f, float Turn = 0f, float Tilt = 0.15f, float Lean = 0f, float Grass = 0f, bool Whole = false);

    private readonly List<(Vector2 At, float R)> _stones = new();

    /// <summary>Puts a reef together. Its kind goes round with the <paramref name="number"/>, so neighbours never look alike; size, place and direction of every rock
    /// follow from the tiles.</summary>
    private void ComposeSea(int number)
    {
        var size = 0.92f + 0.20f * Luck(0, 230);
        // Layers of stone run in one direction through the whole reef.
        var turn = Luck(0, 231) * Mathf.Tau;
        Look = (Reef)(number % ReefKinds);
        switch (Look)
        {
            case Reef.Stacks:
                Stand(new(0.66f, 1.95f * size, 0.74f, Turn: turn, Tilt: 0.14f));
                Stand(new(0.48f, 1.15f * size, 0.76f, 0.80f, Turn: turn + 0.5f, Tilt: 0.20f));
                Stand(new(0.38f, 0.55f * size, 0.74f, 0.85f, 1.3f, turn, 0.3f));
                Stand(Slab(0.30f, 1.05f));
                Stand(Slab(0.22f, 1.20f));
                break;
            case Reef.Skerries:
                // Low backs of rock, all in the same direction.
                float[] backs = [0.74f, 0.50f, 0.36f, 0.24f, 0.18f, 0.14f];
                for (var k = 0; k < backs.Length; k++)
                    Stand(new(0.64f - 0.065f * k, backs[k] * size, 0.66f, 0.95f, 1.75f, turn + 0.25f * (Luck(k, 232) - 0.5f), 0.45f, 0.10f));
                break;
            case Reef.Arch:
                if (!Arch(1.50f * size))
                {
                    Look = Reef.Twins;
                    goto case Reef.Twins;
                }
                Stand(new(0.32f, 0.38f * size, 0.72f, 0.95f, 1.3f, turn, 0.3f));
                Stand(Slab(0.24f, 1.10f));
                break;
            case Reef.Table:
                // Broad and flat with a green cap.
                Stand(new(0.90f, 0.98f * size, 0.88f, Long: 1.05f, Turn: turn, Tilt: 0.08f, Grass: 1f));
                Stand(new(0.42f, 0.60f * size, 0.76f, 0.80f, Turn: turn));
                Stand(Slab(0.30f, 0.95f));
                Stand(Slab(0.22f, 1.20f));
                break;
            case Reef.Fins:
                // Slabs set on edge, one behind the other, lower and lower.
                for (var k = 0; k < 4; k++)
                    Stand(new(0.62f - 0.06f * k, (1.50f - 0.36f * k) * size, 0.70f, 0.74f, 1.75f, turn + 0.2f * (Luck(k, 232) - 0.5f), 0.34f, 0.16f));
                Stand(Slab(0.26f, 1.1f));
                break;
            case Reef.Twins:
                Stand(new(0.56f, 1.62f * size, 0.72f, Turn: turn, Tilt: 0.20f));
                Stand(new(0.52f, 1.22f * size, 0.72f, 1.12f, Turn: turn + 2.6f, Tilt: 0.22f));
                Stand(new(0.34f, 0.40f * size, 0.70f, 0.85f, 1.3f, turn, 0.3f));
                Stand(Slab(0.26f, 1.05f));
                break;
            default:
                // What is left of a larger rock: a needle on its worn foot.
                Stand(new(0.90f, 0.26f, 0.84f, Turn: turn, Tilt: 0.25f));
                Stand(new(0.46f, 2.10f * size, 0.62f, 0.30f, Turn: turn, Tilt: 0.18f, Lean: 0.04f));
                Stand(new(0.38f, 0.85f * size, 0.72f, 0.60f, Turn: turn + 1f));
                Stand(Slab(0.26f, 1.10f));
                break;
        }

        // Worn flat, the waves run over it.
        SeaRock Slab(float r, float near) => new(r, 0.50f * r + 0.03f, 0.62f, near, 1.55f, turn, 0.35f);
    }

    /// <summary>Distance to the edge of the tiles in the closest direction.</summary>
    private float Free(Vector2 p)
    {
        var best = 9f;
        for (var k = 0; k < 16; k++) best = Mathf.Min(best, Reach(p, Vector2.FromAngle(k * Mathf.Tau / 16f), 1.2f));
        return best;
    }

    /// <summary>Finds a place for a rock beside the ones that stand already. Too large for the tiles it gets smaller, without room it is left out.</summary>
    private void Stand(SeaRock rock)
    {
        var k = _stones.Count;
        for (var tries = 0; tries < 4; tries++)
        {
            var (best, at) = (float.MaxValue, Vector2.Zero);
            foreach (var tile in _tiles)
            for (var n = 0; n < 16; n++)
            {
                var p = new Vector2(tile.X + 0.125f + 0.25f * (n % 4), tile.Y + 0.125f + 0.25f * (n / 4));
                var cost = 0.45f * TerrainHeights.Hash01((int)(p.X * 8f), (int)(p.Y * 8f), 233 + k);
                if (k > 0)
                {
                    var near = _stones.Min(s => p.DistanceTo(s.At) / (s.R + rock.R));
                    if (near < rock.Near * 0.8f) continue;
                    cost += 1.6f * Mathf.Abs(near - rock.Near);
                }
                if (cost >= best || Free(p) < rock.R + Shore) continue;
                (best, at) = (cost, p);
            }
            if (best < float.MaxValue)
            {
                Keep(at, rock);
                return;
            }
            rock = rock with { R = rock.R * 0.82f, H = rock.H * 0.90f };
        }
    }

    private void Keep(Vector2 at, SeaRock rock)
    {
        _whole.Add(Stone(at, rock, _stones.Count));
        _stones.Add((at, rock.R));
    }

    /// <summary>One rock: columns of stone around an axis, each with its own width, so the sides get large faces. From the foot it narrows to the water line, has a notch just
    /// above it, a worn step on some sides and a slanting top.</summary>
    private Body Stone(Vector2 centre, SeaRock rock, int k)
    {
        float Roll(int i, int salt) => TerrainHeights.Hash01(_seed + 37 * k, i, salt);
        var n = rock.R > 0.5f ? 9 : rock.R > 0.3f ? 8 : 7;
        // Height above the water (share of the rock, or tiles when it is under or at the water) and width of the rings.
        (float Share, float Tiles, float R)[] rings =
        [
            (0f, SeaFoot, 1.22f), (0f, -0.12f, 1.08f), (0.06f, 0.05f, 0.94f), (0.32f, 0f, Mathf.Lerp(rock.Top, 1f, 0.72f)), (0.64f, 0f, Mathf.Lerp(rock.Top, 1f, 0.42f)),
            (0.90f, 0f, Mathf.Lerp(rock.Top, 1f, 0.16f)), (0.99f, 0f, rock.Top * 0.86f),
        ];
        var axis = Vector2.FromAngle(rock.Turn);
        // The high side of the top lies across the length.
        var high = new Vector2(-axis.Y, axis.X);
        var (turn, step) = (Roll(0, 240) * Mathf.Tau, Mathf.Tau / n);
        // On one or two sides a piece has broken off: a shoulder, with a wall behind it.
        var (broken, down) = (Roll(1, 240) * Mathf.Tau, 0.42f + 0.22f * Roll(2, 240));
        var (second, lower) = (broken + 2.2f + 1.6f * Roll(3, 240), 0.62f + 0.16f * Roll(4, 240));
        var corners = new Corner[rings.Length, n];
        for (var i = 0; i < n; i++)
        {
            var angle = turn + step * (i + 0.5f * (Roll(i, 241) - 0.5f));
            var way = Vector2.FromAngle(angle);
            var wide = 0.84f + 0.28f * Roll(i, 242);
            var crest = wide > 0.99f ? 1f : 0.35f;
            // An ellipse, the longer side along the layers.
            var (u, v) = (way.Dot(axis) * Mathf.Sqrt(rock.Long), way.Dot(high) / Mathf.Sqrt(rock.Long));
            var out2 = (axis * u + high * v) * rock.R * wide;
            var shoulder = rock.Whole || rock.H < 0.45f ? 1f : Mathf.Abs(Mathf.AngleDifference(angle, broken)) < 0.85f ? down : Mathf.Abs(Mathf.AngleDifference(angle, second)) < 0.6f ? lower : 1f;
            for (var r = 0; r < rings.Length; r++)
            {
                var (share, tiles, width) = rings[r];
                if (r >= 3) share += 0.07f * (Roll(i * 7 + r, 244) - 0.5f) * (r == 6 ? 0.4f : 1f);
                // The shoulder is as wide as the rock below it, above it the wall stands back.
                if (shoulder < 1f && r is 3 or 4) (share, width) = (share * shoulder * 1.45f, width * 1.05f);
                if (shoulder < 1f && r == 5) (share, width) = (shoulder + 0.03f, rock.Top * 0.62f);
                if (shoulder < 1f && r == 6) width = rock.Top * 0.50f;
                var side = out2 * width;
                // The top falls off to one side, the rings below it follow less and less.
                var rise = rock.H * share * (1f + rock.Tilt * share * side.Dot(high) / (rock.R * rock.Top));
                var p = Bounded(centre, centre + side + high * (rock.Lean * rock.H * share));
                corners[r, i] = new Corner(new Vector3(p.X, Sea + tiles + rise, p.Y), crest, Mathf.Clamp(share, 0f, 1f));
            }
        }
        var middle = Vector3.Zero;
        for (var i = 0; i < n; i++) middle += corners[rings.Length - 1, i].At / n;
        return Wrap(corners, new Corner(middle + Vector3.Up * (0.05f * rock.H), 0.6f, 1f), rock, k);
    }

    /// <summary>Faces between rings of corners. With a <paramref name="top"/> the last ring is closed.</summary>
    private Body Wrap(Corner[,] rings, Corner? top, SeaRock rock, int k)
    {
        var (rows, n) = (rings.GetLength(0), rings.GetLength(1));
        var faces = new List<Face>(rows * n * 2);
        void Add(Corner a, Corner b, Corner c) => faces.Add(new Face(a, b, c, TerrainHeights.Hash01(faces.Count, _seed + k * 31, 245)));
        for (var r = 0; r + 1 < rows; r++)
        for (var i = 0; i < n; i++)
        {
            Corner a = rings[r, i], b = rings[r, (i + 1) % n], c = rings[r + 1, i], d = rings[r + 1, (i + 1) % n];
            if (TerrainHeights.Hash01(r * 16 + i, _seed + k, 246) < 0.5f) { Add(a, b, d); Add(a, d, c); }
            else { Add(a, b, c); Add(b, d, c); }
        }
        if (top is { } tip)
            for (var i = 0; i < n; i++) Add(rings[rows - 1, i], rings[rows - 1, (i + 1) % n], tip);
        return new Body { Faces = Soften(faces, true, rock.H < 0.45f ? 1 : 2), Grass = rock.Grass, Rise = rock.H, Solid = true }.Measure();
    }

    /// <summary>Keeps a point on the tiles of the reef, with a little water around it.</summary>
    private Vector2 Bounded(Vector2 centre, Vector2 p)
    {
        var way = p - centre;
        var length = way.Length();
        if (length < 1e-3f) return p;
        return centre + way / length * Mathf.Min(length, Mathf.Max(Reach(centre, way / length, length + Shore) - Shore, 0.05f));
    }

    /// <summary>A gate the sea has washed out: two legs and the bow between them. False when the tiles have no room for it.</summary>
    private bool Arch(float height)
    {
        var (best, from, to) = (0f, Vector2.Zero, Vector2.Zero);
        var places = new List<Vector2>();
        foreach (var tile in _tiles)
        for (var n = 0; n < 16; n++)
            if (new Vector2(tile.X + 0.125f + 0.25f * (n % 4), tile.Y + 0.125f + 0.25f * (n / 4)) is var p && Free(p) >= 0.30f + Shore) places.Add(p);
        foreach (var a in places)
        foreach (var b in places)
        {
            var apart = a.DistanceTo(b);
            if (apart is < 1.15f or > 1.75f) continue;
            var worth = apart + 0.5f * TerrainHeights.Hash01((int)(a.X * 8f) + 131 * (int)(b.X * 8f), (int)(a.Y * 8f) + 131 * (int)(b.Y * 8f), 247);
            if (worth <= best || !Inside(a, b)) continue;
            (best, from, to) = (worth, a, b);
        }
        if (best <= 0f) return false;
        // The bow leans on a rock that is higher than itself, its other foot stands alone in the water.
        if (Luck(0, 248) < 0.5f) (from, to) = (to, from);
        var heavy = Mathf.Min(Free(from) - Shore, 0.60f);
        Keep(from, new(heavy, height * 1.16f, 0.74f, Turn: (to - from).Angle(), Tilt: 0.10f, Whole: true));
        const int n2 = 8, rows = 11;
        var along = (to - from).Normalized();
        var across = new Vector2(-along.Y, along.X);
        var span = from.DistanceTo(to);
        var foot = 0.36f;
        // Middle line of the bow from the rock to the foot in the water: distance, height, thickness in its plane, width across.
        (float X, float Y, float Thick, float Wide)[] line =
        [
            (0.05f, 0.62f * height, 0.35f * heavy, 0.45f * heavy), (0.28f * span, 0.76f * height, 0.22f, 0.31f), (0.50f * span, 0.80f * height, 0.20f, 0.30f), (0.70f * span, 0.78f * height, 0.21f, 0.29f),
            (0.88f * span, 0.68f * height, 0.25f, 0.30f), (0.97f * span, 0.50f * height, 0.25f, 0.29f), (0.99f * span, 0.32f * height, 0.24f, 0.29f), (span, 0.14f * height, 0.27f, 0.31f),
            (span, 0.03f, 0.29f, 0.33f), (span, -0.12f, 0.33f, 0.37f), (span, SeaFoot, foot + 0.04f, foot + 0.06f),
        ];
        var rings = new Corner[rows, n2];
        for (var r = 0; r < rows; r++)
        {
            var (x, y, thick, wide) = line[r];
            var (before, after) = (line[Math.Max(r - 1, 0)], line[Math.Min(r + 1, rows - 1)]);
            var way = new Vector2(after.X - before.X, after.Y - before.Y).Normalized();
            for (var i = 0; i < n2; i++)
            {
                // A section with corners, not a pipe.
                var a = Mathf.Tau * (i + 0.5f + 0.5f * (Luck(i, 250) - 0.5f)) / n2;
                var rough = 0.90f + 0.26f * TerrainHeights.Hash01(_seed + r, i, 251);
                var (side, up) = (Mathf.Cos(a) * wide * rough, Mathf.Sin(a) * thick * rough * 1.1f);
                var (px, py) = (x - way.Y * up, y + way.X * up);
                var p = Bounded(from, from + along * px + across * side);
                rings[r, i] = new Corner(new Vector3(p.X, Sea + py, p.Y), i % 3 == 0 ? 1f : 0.4f, Mathf.Clamp(py / height, 0f, 1f));
            }
        }
        _stones.Add((to, foot));
        _whole.Add(Wrap(rings, null, new SeaRock(foot, height, 1f), 90));
        return true;
    }
}

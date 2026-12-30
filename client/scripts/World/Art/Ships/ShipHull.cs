using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Cross section of a hull at <paramref name="X"/> tiles from the middle of the ship (bow = +X): half width at the rail, at the
/// widest point (a bit below the middle) and at the waterline, and height of the rail above the water. A wale wider than the rail
/// gives the round belly of a merchant, equal widths a slab-sided one.</summary>
public readonly record struct Station(float X, float Rail, float Wale, float Water, float Height);

/// <summary>Shape of one hull, lofted through hand-written stations from stern to bow. Every ship has its own stations: never scale one
/// hull into another ship (DD-126).</summary>
public sealed class ShipHull
{
    private const float Belly = 0.45f;
    /// <summary>How far the hull is modelled below the waterline.</summary>
    private const float Draught = 0.30f;

    private readonly Station[] _s;

    /// <summary>How far stem and transom reach further out at the rail than at the water.</summary>
    public required float BowRake { get; init; }
    public required float SternRake { get; init; }

    public ShipHull(params Station[] stations) => _s = stations;

    public float Stern => _s[0].X;
    public float Bow => _s[^1].X;
    public float Length => Bow - Stern;
    /// <summary>Middle between stern and bow: the place of the ship in the match.</summary>
    public float Middle => (Stern + Bow) / 2f;
    public float Beam => _s.Max(s => s.Wale) * 2f;

    /// <summary>Positions along the hull at which it is drawn, closer together where the bow rounds.</summary>
    public IEnumerable<float> Frames(float from, float to)
    {
        ReadOnlySpan<float> steps = [0f, 0.07f, 0.16f, 0.27f, 0.39f, 0.51f, 0.62f, 0.72f, 0.81f, 0.88f, 0.94f, 0.98f, 1f];
        var list = new List<float> { from };
        foreach (var t in steps)
        {
            var x = Stern + t * Length;
            if (x > from + 0.02f && x < to - 0.02f) list.Add(x);
        }
        list.Add(to);
        return list;
    }

    /// <summary>Smooth value of one measure at <paramref name="x"/> (cubic through the stations).</summary>
    private float At(float x, Func<Station, float> of)
    {
        x = Mathf.Clamp(x, Stern, Bow);
        var i = 0;
        while (i < _s.Length - 2 && x > _s[i + 1].X) i++;
        float Slope(int k)
        {
            var (a, b) = (Math.Max(k - 1, 0), Math.Min(k + 1, _s.Length - 1));
            return (of(_s[b]) - of(_s[a])) / (_s[b].X - _s[a].X);
        }
        var w = _s[i + 1].X - _s[i].X;
        var t = (x - _s[i].X) / w;
        float t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * of(_s[i]) + (t3 - 2 * t2 + t) * w * Slope(i) + (3 * t2 - 2 * t3) * of(_s[i + 1]) + (t3 - t2) * w * Slope(i + 1);
    }

    public float Rail(float x) => At(x, s => s.Height);

    /// <summary>Point on the starboard side (+Z). <paramref name="v"/>: 0 = waterline, 1 = rail, -1 = lowest modelled strake.</summary>
    public Vector3 Side(float x, float v)
    {
        float water = At(x, s => s.Water), wale = At(x, s => s.Wale), rail = At(x, s => s.Rail), z, y;
        if (v < 0) (z, y) = (water * (1f + v * 0.7f), Draught * v);
        else
        {
            z = water * (v - Belly) * (v - 1f) / Belly - wale * v * (v - 1f) / (Belly * (1f - Belly)) + rail * v * (v - Belly) / (1f - Belly);
            y = v * Rail(x);
        }
        return new Vector3(x + Lean(x) * v, y, Mathf.Max(z, 0.004f));
    }

    /// <summary>Overhang of the ends per unit of <c>v</c>.</summary>
    private float Lean(float x) => BowRake * Mathf.SmoothStep(Bow - Length * 0.30f, Bow, x) - SternRake * (1f - Mathf.SmoothStep(Stern, Stern + Length * 0.22f, x));

    /// <summary>Outward normal of the starboard side.</summary>
    public Vector3 Normal(float x, float v)
    {
        const float e = 0.02f;
        var along = Side(Mathf.Min(x + e, Bow), v) - Side(Mathf.Max(x - e, Stern), v);
        var up = Side(x, Mathf.Min(v + e, 1f)) - Side(x, v - e);
        var n = along.Cross(up).Normalized();
        return n.Z < 0 ? -n : n;
    }

    /// <summary>How far the water around the hull reaches, in tiles.</summary>
    public const float SkirtReach = 0.9f;

    /// <summary>Points of the hull at the waterline (x, z) with the direction outwards, all around. Stem and corners of the stern come
    /// several times and turn by and by; <c>In</c> is the same for all of them, so that nothing folds over inside the corner.</summary>
    private List<(Vector2 At, Vector2 Out, Vector2 In)> Waterline()
    {
        const int fan = 8;
        var frames = Frames(Stern, Bow).Select(x => new Vector2(x, Side(x, 0f).Z)).ToList();
        var half = new List<(Vector2 At, Vector2 Out, Vector2 In)>();
        Vector2 Out(int i)
        {
            var along = frames[Math.Min(i + 1, frames.Count - 1)] - frames[Math.Max(i - 1, 0)];
            return new Vector2(-along.Y, along.X).Normalized();
        }
        void Turn(Vector2 at, float from, float to)
        {
            for (var i = 0; i < fan; i++) half.Add((at, Vector2.FromAngle(Mathf.Lerp(from, to, i / (fan - 1f))), -Vector2.FromAngle((from + to) / 2f)));
        }
        Turn(frames[0], Mathf.Pi, Out(0).Angle());
        for (var i = 1; i < frames.Count - 1; i++) half.Add((frames[i], Out(i), -Out(i)));
        Turn(frames[^1], Out(frames.Count - 1).Angle(), 0f);
        var all = new List<(Vector2 At, Vector2 Out, Vector2 In)>(half);
        static Vector2 Port(Vector2 v) => v with { Y = -v.Y };
        for (var i = half.Count - 1; i >= 0; i--) all.Add((Port(half[i].At), Port(half[i].Out), Port(half[i].In)));
        return all;
    }

    /// <summary>Flat band on the water around the hull (<see cref="HullWaterRenderer"/>); UV.x = distance to the hull in tiles, UV2 =
    /// direction away from the hull. It begins a little below the hull, so that no gap opens while the ship rolls.</summary>
    public ArrayMesh Skirt()
    {
        const float below = 0.05f;
        const int rows = 3; // below the hull, waterline, outer edge
        var line = Waterline();
        var (vertices, uv, directions, indices) = (new Vector3[line.Count * rows], new Vector2[line.Count * rows], new Vector2[line.Count * rows], new List<int>());
        for (var i = 0; i < line.Count; i++)
        {
            var (at, outwards, inwards) = line[i];
            for (var row = 0; row < rows; row++)
            {
                var (p, away) = row switch { 0 => (at + inwards * below, -below), 1 => (at, 0f), _ => (at + outwards * SkirtReach, SkirtReach) };
                (vertices[i * rows + row], uv[i * rows + row]) = (new Vector3(p.X, 0f, p.Y), new Vector2(away, 0f));
                directions[i * rows + row] = outwards;
            }
            for (var row = 0; row < rows - 1; row++)
            {
                var (a, b) = (i * rows + row, (i + 1) % line.Count * rows + row);
                indices.AddRange([a, a + 1, b, a + 1, b + 1, b]);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = directions;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}

/// <summary>Upper edge of the sides over a part of the hull: the rail, or the top of a raised deck on it. Raised decks stack.</summary>
/// <param name="Top">Edge on the starboard side.</param>
/// <param name="Bulwark">How far the deck lies below that edge.</param>
public sealed record Level(float From, float To, Func<float, Vector3> Top, float Bulwark)
{
    public Vector3 Deck(float x) => Top(x) with { Y = Top(x).Y - Bulwark };
}

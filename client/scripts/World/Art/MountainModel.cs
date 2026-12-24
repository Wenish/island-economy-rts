using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>One mountain (DD-097): peaks of <see cref="MountainShapes"/> put together on a connected group of rock tiles. Every peak is
/// a solid body of flat faces. Bodies run into each other, the highest one counts. The mesh and <see cref="Height"/> use the same
/// triangles, so whatever stands on the rock fits the picture. All heights are above the building land.</summary>
public sealed class MountainModel
{
    /// <summary>Feet end this far below the land, so a face always meets the ground.</summary>
    private const float Sunk = -0.20f;

    /// <summary><paramref name="Crest"/>: 1 on a ridge line, 0 in a gully. <paramref name="Share"/>: height as a share of the body.</summary>
    /// <paramref name="Normal"/> and <paramref name="Tone"/> are filled by <see cref="Soften"/>.
    public readonly record struct Corner(Vector3 At, float Crest, float Share, float Tone = 0.5f, Vector3 Normal = default);
    /// <param name="Cut">Direction the face looks at, only for the sheer walls of a cut. Everything else looks up.</param>
    public readonly record struct Face(Corner A, Corner B, Corner C, float Tone, Vector3 Cut = default);

    public sealed class Body
    {
        public required Face[] Faces { get; init; }
        public required float Grass { get; init; }
        public required float Rise { get; init; }
        public Rect2 Bounds { get; private set; }

        private const float Cell = 0.5f;
        private int _columns, _rows;
        private List<int>?[] _grid = [];

        public Body Measure()
        {
            if (Faces.Length == 0) return this;
            var box = new Rect2(Faces[0].A.At.X, Faces[0].A.At.Z, 0, 0);
            foreach (var f in Faces)
                foreach (var c in (ReadOnlySpan<Corner>)[f.A, f.B, f.C]) box = box.Expand(new Vector2(c.At.X, c.At.Z));
            Bounds = box;
            // Faces by cells of the ground: looking up a height only tests the few faces above it.
            (_columns, _rows) = ((int)(box.Size.X / Cell) + 1, (int)(box.Size.Y / Cell) + 1);
            _grid = new List<int>?[_columns * _rows];
            for (var i = 0; i < Faces.Length; i++)
            {
                if (Faces[i].Cut != default) continue;
                Vector3 a = Faces[i].A.At - Origin, b = Faces[i].B.At - Origin, c = Faces[i].C.At - Origin;
                int x0 = (int)(Mathf.Min(a.X, Mathf.Min(b.X, c.X)) / Cell), x1 = Math.Min((int)(Mathf.Max(a.X, Mathf.Max(b.X, c.X)) / Cell), _columns - 1);
                int z0 = (int)(Mathf.Min(a.Z, Mathf.Min(b.Z, c.Z)) / Cell), z1 = Math.Min((int)(Mathf.Max(a.Z, Mathf.Max(b.Z, c.Z)) / Cell), _rows - 1);
                for (var z = z0; z <= z1; z++)
                for (var x = x0; x <= x1; x++) (_grid[z * _columns + x] ??= new()).Add(i);
            }
            return this;
        }

        private Vector3 Origin => new(Bounds.Position.X, 0f, Bounds.Position.Y);

        /// <summary>Height of the body above the land, below 0 beside it.</summary>
        public float Height(float x, float z)
        {
            var best = -9f;
            if (x < Bounds.Position.X || z < Bounds.Position.Y || x > Bounds.End.X || z > Bounds.End.Y) return best;
            if (_grid.Length == 0) return best;
            var cell = _grid[Math.Min((int)((z - Bounds.Position.Y) / Cell), _rows - 1) * _columns + Math.Min((int)((x - Bounds.Position.X) / Cell), _columns - 1)];
            if (cell is null) return best;
            foreach (var i in cell)
            {
                var f = Faces[i];
                Vector3 a = f.A.At, b = f.B.At, c = f.C.At;
                var area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (Mathf.Abs(area) < 1e-6f) continue;
                var v = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / area;
                var w = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / area;
                if (v < -1e-4f || w < -1e-4f || v + w > 1.0001f) continue;
                best = Mathf.Max(best, a.Y + v * (b.Y - a.Y) + w * (c.Y - a.Y));
            }
            return best;
        }
    }

    private readonly List<Body> _whole = new();
    /// <summary>What is drawn: the peaks, opened for mines and quarries.</summary>
    public List<Body> Bodies { get; private set; } = new();
    public MountainKind Kind { get; }
    /// <summary>Height above the land from which snow lies, far above the summit without snow.</summary>
    public float SnowFrom { get; } = 100f;
    public float Rise { get; }

    /// <summary>Rounds a body made of flat faces like a carved toy: the middle of the faces stays calm, edges, ridges and the summit get
    /// soft. The rim of the body keeps its place, so it still fits the outline and other bodies.</summary>
    private Face[] Soften(List<Face> faces)
    {
        const int splits = 2, rounds = 2;
        // Share of the flat face in the shading: like the tree crowns, round outside with planes that can still be read.
        const float plane = 0.50f;
        var points = new List<Vector3>();
        var paint = new List<(float Crest, float Share, float Tone, int Count)>();
        var known = new Dictionary<Vector3I, int>();
        var triangles = new List<(int A, int B, int C, Vector3 Plane)>();
        foreach (var f in faces)
        {
            int Point(Corner c)
            {
                var key = (Vector3I)(c.At * 500f).Round();
                if (!known.TryGetValue(key, out var i))
                {
                    known[key] = i = points.Count;
                    points.Add(c.At);
                    paint.Add((c.Crest, c.Share, 0f, 0));
                }
                paint[i] = paint[i] with { Tone = paint[i].Tone + f.Tone, Count = paint[i].Count + 1 };
                return i;
            }
            var (a, b, c) = (Point(f.A), Point(f.B), Point(f.C));
            if (a != b && b != c && a != c) triangles.Add((a, b, c, Up((f.B.At - f.A.At).Cross(f.C.At - f.A.At)).Normalized()));
        }
        for (var i = 0; i < paint.Count; i++) paint[i] = paint[i] with { Tone = paint[i].Tone / paint[i].Count };
        for (var s = 0; s < splits; s++)
        {
            var middles = new Dictionary<(int, int), int>();
            int Middle(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (middles.TryGetValue(key, out var m)) return m;
                points.Add((points[a] + points[b]) * 0.5f);
                paint.Add(((paint[a].Crest + paint[b].Crest) * 0.5f, (paint[a].Share + paint[b].Share) * 0.5f, (paint[a].Tone + paint[b].Tone) * 0.5f, 1));
                return middles[key] = points.Count - 1;
            }
            var finer = new List<(int, int, int, Vector3)>(triangles.Count * 4);
            foreach (var (a, b, c, up) in triangles)
            {
                var (d, e, f) = (Middle(a, b), Middle(b, c), Middle(c, a));
                finer.Add((a, d, f, up)); finer.Add((d, b, e, up)); finer.Add((f, e, c, up)); finer.Add((d, e, f, up));
            }
            triangles = finer;
        }
        // Edges with only one face are the rim.
        var edges = new Dictionary<(int, int), int>();
        foreach (var (a, b, c, _) in triangles)
            foreach (var (u, v) in (ReadOnlySpan<(int, int)>)[(a, b), (b, c), (c, a)])
            {
                var key = u < v ? (u, v) : (v, u);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        var rim = new bool[points.Count];
        foreach (var ((u, v), count) in edges)
            if (count == 1) rim[u] = rim[v] = true;
        for (var round = 0; round < rounds; round++)
        {
            var sum = new Vector3[points.Count];
            var near = new int[points.Count];
            foreach (var (u, v) in edges.Keys)
            {
                sum[u] += points[v]; near[u]++;
                sum[v] += points[u]; near[v]++;
            }
            for (var i = 0; i < points.Count; i++)
                if (!rim[i]) points[i] = points[i].Lerp(sum[i] / near[i], 0.55f);
        }
        for (var i = 0; i < points.Count; i++) points[i] = OnRock(points[i]);
        var normals = new Vector3[points.Count];
        foreach (var (a, b, c, _) in triangles)
        {
            var n = Up((points[b] - points[a]).Cross(points[c] - points[a]));
            normals[a] += n; normals[b] += n; normals[c] += n;
        }
        Corner At(int i, Vector3 flat) => new(points[i], paint[i].Crest, paint[i].Share, paint[i].Tone, normals[i].Normalized().Lerp(flat, plane).Normalized());
        return triangles.ConvertAll(t => new Face(At(t.A, t.Plane), At(t.B, t.Plane), At(t.C, t.Plane), 0.5f)).ToArray();

        static Vector3 Up(Vector3 n) => n.Y < 0 ? -n : n;
    }

    private readonly Func<int, int, bool> _rock;
    private readonly int _seed;
    private readonly float _base;

    private float Luck(int k, int salt) => TerrainHeights.Hash01(_seed, k, salt);

    /// <param name="tiles">Tiles of the mountain, in order.</param>
    /// <param name="spots">Possible places of peaks with their distance to the outline.</param>
    public MountainModel(List<Vector2I> tiles, List<(float X, float Z, float Edge)> spots, int seed, float rise, Func<int, int, bool> rock, MountainKind? forced, bool sea)
    {
        // Reefs rise from the slopes of their small island, down to the water.
        if (sea) _base = 0.6f * (ArtStyle.SeaLevel - ArtStyle.LandLevel);
        _rock = rock;
        _seed = seed;
        Kind = forced ?? Choose(tiles, rise);
        Rise = Kind == MountainKind.Forest ? rise * 0.78f : rise;
        if (Kind == MountainKind.Snowy) SnowFrom = Rise * 0.70f;
        Compose(tiles, spots);
        Bodies = [.. _whole];
    }

    /// <summary>Which member of the family suits the group of tiles.</summary>
    private MountainKind Choose(List<Vector2I> tiles, float rise)
    {
        if (tiles.Count <= 6) return MountainKind.Reef;
        var (w, h) = (tiles.Max(t => t.X) - tiles.Min(t => t.X) + 1f, tiles.Max(t => t.Y) - tiles.Min(t => t.Y) + 1f);
        var luck = Luck(0, 201);
        if (Mathf.Max(w, h) / Mathf.Min(w, h) > 1.55f && luck < 0.75f) return MountainKind.Ridge;
        if (rise > 5.5f && luck < 0.30f) return MountainKind.Snowy;
        if (tiles.Count < 30) return luck < 0.45f ? MountainKind.Small : luck < 0.75f ? MountainKind.Double : MountainKind.Forest;
        if (tiles.Count < 65) return luck < 0.45f ? MountainKind.Tall : luck < 0.80f ? MountainKind.Double : MountainKind.Forest;
        return MountainKind.Tall;
    }

    /// <summary>Rock step along the outline: a sheer, angular bank as high as a door, on top a ledge that leads to the peaks. It gives the mountain its weight and
    /// shows exactly which tiles are mountain, so the places for mines and quarries can be read.</summary>
    private void AddStep(List<Vector2I> tiles, List<(float X, float Z, float Edge)> spots)
    {
        var loops = Outlines(tiles);
        // Lower on small mountains, so that their summit still leads.
        var scale = Mathf.Clamp(Rise / 5.5f, 0.60f, 1f);
        var faces = new List<Face>();
        var crests = new List<List<Corner>>();
        var inside = new List<Corner>();
        List<Corner> points;
        List<int> top;
        // A line that crosses itself has no area: then the crest moves closer to the outline.
        var near = 1f;
        while (true)
        {
            Bank(near);
            points = crests[0].ToList();
            top = Geometry2D.TriangulatePolygon(points.ConvertAll(Flat).ToArray()).ToList();
            if (top.Count > 0 || near < 0.05f) break;
            near *= 0.6f;
        }

        void Bank(float near)
        {
            faces.Clear();
            crests.Clear();
            inside.Clear();
            foreach (var loop in loops)
            {
                var n = loop.Count;
                // Foot and crest of the bank, and the first points of the ledge behind it.
                var rings = new Corner[n, 2];
                for (var i = 0; i < n; i++)
                {
                    var (at, inward, corner, deepAt, deepIn) = loop[i];
                    float Roll(int salt) => TerrainHeights.Hash01((int)(deepAt.X * 2), (int)(deepAt.Y * 2), salt);
                    Corner Ring(Vector2 p, float height, float crest) => new(new Vector3(p.X, height, p.Y), crest, 0.15f + 0.10f * crest);
                    var tall = (corner ? 0.50f + 0.25f * Roll(220) : 0.72f + 0.48f * Roll(220)) * scale;
                    rings[i, 0] = Ring(at + inward * (near * (0.03f + 0.07f * Roll(221))), Sunk, 0.4f);
                    rings[i, 1] = Ring(at + inward * (near * (corner ? 0.24f + 0.08f * Roll(222) : 0.20f + 0.26f * Roll(222))), tall, 0.6f);
                    inside.Add(Ring(deepAt + deepIn * (0.82f + 0.13f * Roll(223)), tall + (0.30f + 0.65f * Roll(224)) * scale, 0.5f));
                }
                for (var i = 0; i < n; i++)
                {
                    Corner a = rings[i, 0], b = rings[(i + 1) % n, 0], c = rings[i, 1], d = rings[(i + 1) % n, 1];
                    var tone = TerrainHeights.Hash01(i, _seed, 225);
                    if ((i & 1) == 0) { faces.Add(new Face(a, b, d, tone)); faces.Add(new Face(a, d, c, tone * 0.75f)); }
                    else { faces.Add(new Face(a, b, c, tone)); faces.Add(new Face(b, d, c, tone * 0.75f)); }
                }
                crests.Add(Enumerable.Range(0, n).Select(i => rings[i, 1]).ToList());
            }
        }
        // Top of the bank: it climbs towards the middle. A flat one would show its far edge as a thin rim behind the peaks.
        foreach (var s in spots)
            if (s.Edge >= 1.45f && (((int)s.X + (int)s.Z) & 1) == 0 && s.X % 1f < 0.6f)
                inside.Add(new Corner(new Vector3(s.X, (1.25f + 0.42f * Mathf.Min(s.Edge - 0.9f, 3f) + 0.30f * TerrainHeights.Hash01((int)s.X, (int)s.Z, 229)) * scale, s.Z), 0.5f, 0.35f));
        static Vector2 Flat(Corner c) => new(c.At.X, c.At.Z);
        // The first line runs around the whole mountain, the others around holes in it.
        foreach (var c in crests.Skip(1).SelectMany(c => c)) Insert(points, top, c);
        var border = points.Count;
        foreach (var c in inside)
        {
            // On narrow parts and at steps of the outline the points crowd: one of them is enough.
            var p = Flat(c);
            if (Edge(p) < 0.62f || points.Skip(border).Any(o => Flat(o).DistanceTo(p) < 0.60f) || points.Take(border).Any(o => Flat(o).DistanceTo(p) < 0.25f)) continue;
            Insert(points, top, c);
        }
        var holes = crests.Skip(1).Select(c => c.ConvertAll(Flat).ToArray()).ToList();
        for (var i = 0; i + 2 < top.Count; i += 3)
        {
            Corner a = points[top[i]], b = points[top[i + 1]], c = points[top[i + 2]];
            var centre = (Flat(a) + Flat(b) + Flat(c)) / 3f;
            if (!holes.Exists(h => Geometry2D.IsPointInPolygon(centre, h))) faces.Add(new Face(a, b, c, TerrainHeights.Hash01((int)(centre.X * 9), (int)(centre.Y * 9), 228)));
        }
        _whole.Add(new Body { Faces = Soften(faces), Grass = 0.30f, Rise = 1.6f }.Measure());
    }

    /// <summary>Moves a point that rounding pushed over an inner corner of the outline back onto the nearest rock tile.</summary>
    private Vector3 OnRock(Vector3 p)
    {
        var (x, y) = (Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z));
        if (_rock(x, y)) return p;
        var (best, moved) = (float.MaxValue, p);
        for (var j = y - 1; j <= y + 1; j++)
        for (var i = x - 1; i <= x + 1; i++)
        {
            if (!_rock(i, j)) continue;
            var there = new Vector3(Mathf.Clamp(p.X, i + 0.001f, i + 0.999f), p.Y, Mathf.Clamp(p.Z, j + 0.001f, j + 0.999f));
            if (there.DistanceSquaredTo(p) < best) (best, moved) = (there.DistanceSquaredTo(p), there);
        }
        return moved;
    }

    /// <summary>Distance to the next tile without rock, exact up to one tile.</summary>
    private float Edge(Vector2 p)
    {
        var (x, y) = (Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));
        var best = 1f;
        for (var j = y - 1; j <= y + 1; j++)
        for (var i = x - 1; i <= x + 1; i++)
            if (!_rock(i, j)) best = Mathf.Min(best, new Vector2(Mathf.Max(Mathf.Max(i - p.X, p.X - i - 1f), 0f), Mathf.Max(Mathf.Max(j - p.Y, p.Y - j - 1f), 0f)).Length());
        return best;
    }

    /// <summary>Adds a point to a triangulated area and turns edges until no triangle is thinner than needed (Delaunay). The border stays.</summary>
    private static void Insert(List<Corner> points, List<int> triangles, Corner point)
    {
        Vector2 P(int i) => new(points[i].At.X, points[i].At.Z);
        static float Side(Vector2 a, Vector2 b, Vector2 c) => (b - a).Cross(c - a);
        var at = new Vector2(point.At.X, point.At.Z);
        for (var t = 0; t < triangles.Count; t += 3)
        {
            var (a, b, c) = (triangles[t], triangles[t + 1], triangles[t + 2]);
            float u = Side(P(a), P(b), at), v = Side(P(b), P(c), at), w = Side(P(c), P(a), at);
            if (!(u > 0.01f && v > 0.01f && w > 0.01f) && !(u < -0.01f && v < -0.01f && w < -0.01f)) continue;
            points.Add(point);
            var n = points.Count - 1;
            triangles[t + 2] = n;
            triangles.AddRange([b, c, n, c, a, n]);
            Turn();
            return;
        }

        void Turn()
        {
            for (var pass = 0; pass < 8; pass++)
            {
                var turned = false;
                var edges = new Dictionary<(int, int), (int Triangle, int Apex)>();
                for (var t = 0; t < triangles.Count; t += 3)
                for (var k = 0; k < 3; k++)
                {
                    var (a, b, c) = (triangles[t + k], triangles[t + (k + 1) % 3], triangles[t + (k + 2) % 3]);
                    var key = a < b ? (a, b) : (b, a);
                    if (!edges.TryGetValue(key, out var other)) { edges[key] = (t, c); continue; }
                    // The other triangle may have been turned in this pass.
                    var (o, d) = other;
                    if (o == t || !Has(o, a) || !Has(o, b) || !Has(o, d)) continue;
                    if (Side(P(c), P(d), P(a)) * Side(P(c), P(d), P(b)) >= -1e-4f) continue; // not convex
                    if ((P(a) - P(c)).AngleTo(P(b) - P(c)) is var one && (P(a) - P(d)).AngleTo(P(b) - P(d)) is var two && Mathf.Abs(one) + Mathf.Abs(two) <= Mathf.Pi + 1e-3f) continue;
                    (triangles[t], triangles[t + 1], triangles[t + 2]) = (c, d, a);
                    (triangles[o], triangles[o + 1], triangles[o + 2]) = (c, d, b);
                    turned = true;
                    break;
                }
                if (!turned) return;
            }
        }

        bool Has(int t, int i) => triangles[t] == i || triangles[t + 1] == i || triangles[t + 2] == i;
    }

    /// <summary>Closed lines around the tiles, rock on the right hand. Points at every corner and about every 1.3 tiles between them, with the direction into the rock (longer
    /// at corners, so that parallel lines stay parallel).
    /// <c>DeepAt</c> and <c>DeepIn</c>: the same for the inner ring, where the two points of a cut corner meet again.</summary>
    private List<List<(Vector2 At, Vector2 Inward, bool Corner, Vector2 DeepAt, Vector2 DeepIn)>> Outlines(List<Vector2I> tiles)
    {
        // Edges by their start: the tile lies to the right of the direction.
        var next = new SortedDictionary<(int Y, int X), List<Vector2I>>();
        void Edge(int x, int y, int dx, int dy)
        {
            if (!next.TryGetValue((y, x), out var list)) next[(y, x)] = list = new();
            list.Add(new Vector2I(dx, dy));
        }
        foreach (var t in tiles)
        {
            if (!_rock(t.X, t.Y - 1)) Edge(t.X, t.Y, 1, 0);
            if (!_rock(t.X + 1, t.Y)) Edge(t.X + 1, t.Y, 0, 1);
            if (!_rock(t.X, t.Y + 1)) Edge(t.X + 1, t.Y + 1, -1, 0);
            if (!_rock(t.X - 1, t.Y)) Edge(t.X, t.Y + 1, 0, -1);
        }
        var loops = new List<List<(Vector2, Vector2, bool, Vector2, Vector2)>>();
        while (next.Count > 0)
        {
            var start = next.First().Key;
            var at = new Vector2I(start.X, start.Y);
            var corners = new List<(Vector2I At, Vector2I Out)>();
            var direction = Vector2I.Zero;
            do
            {
                var list = next[(at.Y, at.X)];
                // Where two tiles touch only with their corners, turn right and stay on the same tile.
                var right = new Vector2I(-direction.Y, direction.X);
                var way = list.Contains(right) ? right : list[0];
                list.Remove(way);
                if (list.Count == 0) next.Remove((at.Y, at.X));
                if (way != direction) corners.Add((at, way));
                direction = way;
                at += way;
            }
            while ((at.Y, at.X) != start || next.ContainsKey(start));
            if (corners.Count > 1 && corners[0].Out == direction) corners.RemoveAt(0);
            // Turns to the left: rock on three sides.
            bool Inner(int k) { var (a, b) = (corners[(k + corners.Count - 1) % corners.Count].Out, corners[k].Out); return a.X * b.Y - a.Y * b.X < 0; }
            var points = new List<(Vector2, Vector2, bool, Vector2, Vector2)>();
            for (var i = 0; i < corners.Count; i++)
            {
                var (from, way) = corners[i];
                var before = corners[(i + corners.Count - 1) % corners.Count].Out;
                Vector2 inward = new(-way.Y, way.X), last = new(-before.Y, before.X);
                // Outer corners are cut off, inner ones stay.
                var outer = (Vector2)inward + last == (Vector2)(way - before);
                if (outer)
                {
                    // Steps of a diagonal are cut deeper, so it does not look like a pleated curtain.
                    float Cut(int k) => 0.42f + (corners[(k + 1) % corners.Count].At - corners[k].At is { } edge && Mathf.Abs(edge.X) + Mathf.Abs(edge.Y) == 1 && Inner(k == i ? (k + 1) % corners.Count : k) ? 0.22f : 0f);
                    float cutBefore = Cut((i + corners.Count - 1) % corners.Count), cutAfter = Cut(i);
                    points.Add(((Vector2)from - (Vector2)before * cutBefore + last * 0.02f, last + (Vector2)way * 0.10f, true, from, inward + last));
                    points.Add(((Vector2)from + (Vector2)way * cutAfter + inward * 0.02f, inward - (Vector2)before * 0.10f, true, from, inward + last));
                }
                else
                {
                    // Beside a step the rock comes closer to the corner, the cut corners next to it need the room.
                    var other = corners[(i + corners.Count - 1) % corners.Count].At;
                    var after = corners[(i + 1) % corners.Count].At;
                    var step = Math.Abs(from.X - other.X) + Math.Abs(from.Y - other.Y) == 1 || Math.Abs(after.X - from.X) + Math.Abs(after.Y - from.Y) == 1;
                    points.Add((from, (Vector2)(inward + last) * (step ? 0.45f : 1f), true, from, inward + last));
                }
                var end = corners[(i + 1) % corners.Count].At;
                var length = Mathf.Abs(end.X - from.X) + Mathf.Abs(end.Y - from.Y);
                var parts = Mathf.Max(Mathf.RoundToInt(length / 1.3f), 1);
                for (var k = 1; k < parts; k++)
                {
                    var along = length * (k + 0.5f * (TerrainHeights.Hash01(from.X * 31 + k, from.Y, 226) - 0.5f)) / parts;
                    var here = (Vector2)from + (Vector2)way * along;
                    points.Add((here, inward, false, here, inward));
                }
            }
            loops.Add(points);
        }
        return loops;
    }

    private void Compose(List<Vector2I> tiles, List<(float X, float Z, float Edge)> spots)
    {
        if (Kind == MountainKind.Reef)
        {
            foreach (var (s, k) in spots.Where(s => s.Edge >= 0.4f).Select((s, k) => (s, k)))
                if (k == 0 || Gap(s) > 0.9f) Add(k % 2 == 0 ? MountainShapes.Crag : MountainShapes.Tooth, s, Rise * (k == 0 ? 1f : 0.55f + 0.3f * Luck(k, 210)), k);
            return;
        }
        AddStep(tiles, spots);
        var middle = new Vector2((float)tiles.Average(t => t.X + 0.5), (float)tiles.Average(t => t.Y + 0.5));
        var main = spots.MaxBy(s => s.Edge - (Kind == MountainKind.Small ? 0.45f * middle.DistanceTo(new Vector2(s.X, s.Z)) : 0f) + 0.35f * TerrainHeights.Hash01((int)(s.X * 4), (int)(s.Z * 4), 71));
        var first = (int)(Luck(1, 202) * 2.99f);
        Add(Kind == MountainKind.Forest ? MountainShapes.Terraces : Kind is MountainKind.Snowy or MountainKind.Tall ? (first == 2 ? MountainShapes.Pyramid : MountainShapes.Horn) : MountainShapes.Summits[first], main, Rise, 0);
        // Lower peaks: one clearly second summit, a chain, or a loose group around the main one.
        float[] shares = Kind switch
        {
            MountainKind.Small => [],
            MountainKind.Double => [0.76f],
            MountainKind.Ridge => [0.80f, 0.70f, 0.60f],
            MountainKind.Forest => [0.62f],
            _ => tiles.Count < 30 ? [] : tiles.Count < 65 ? [0.58f] : [0.66f, 0.56f, 0.48f],
        };
        for (var k = 0; k < shares.Length; k++)
        {
            var rise = Rise * (shares[k] + 0.05f * (Luck(k, 203) - 0.5f));
            var apart = Mathf.Max(0.55f * rise + 0.8f, 2f);
            var free = spots.Where(s => s.Edge >= 0.9f && Gap(s) >= apart).ToList();
            if (free.Count == 0) continue;
            // A chain keeps going where the last peak ended, a group fills the widest free place.
            var spot = Kind is MountainKind.Ridge or MountainKind.Double
                ? free.MinBy(s => Gap(s) - 0.9f * s.Edge)
                : free.MaxBy(s => s.Edge + 0.25f * Mathf.Min(Gap(s), 4f) + 0.6f * TerrainHeights.Hash01((int)(s.X * 4), (int)(s.Z * 4), 72 + k));
            Add(MountainShapes.SidePeaks[(k + first) % MountainShapes.SidePeaks.Length], spot, Mathf.Min(rise, 1.3f + 1.7f * spot.Edge), k + 1);
        }
        // Crags break up the foot. They touch a peak, never lie alone in the grass.
        var crags = Mathf.Clamp(tiles.Count / 16, 1, 5);
        for (var k = 0; k < crags; k++)
        {
            var free = spots.Where(s => s.Edge is >= 1.15f and <= 1.8f && Gap(s) >= 1.7f && Whole(s.X, s.Z) < 1.8f).ToList();
            if (free.Count == 0) break;
            var spot = free.MaxBy(s => TerrainHeights.Hash01((int)(s.X * 4), (int)(s.Z * 4), 81) + 0.12f * Mathf.Min(Gap(s), 4f));
            Add(MountainShapes.Crag, spot, 1.5f + 0.7f * Luck(k, 206), 20 + k);
        }
    }

    private readonly List<Vector2> _summits = new();
    private float Gap((float X, float Z, float Edge) s) => _summits.Count == 0 ? 99f : _summits.Min(p => p.DistanceTo(new Vector2(s.X, s.Z)));

    private float Whole(float x, float z) => _whole.Max(b => b.Height(x, z));

    /// <summary>Highest body at a position, below 0 beside the mountain.</summary>
    public float Height(float x, float z)
    {
        var best = -9f;
        foreach (var b in Bodies) best = Mathf.Max(best, b.Height(x, z));
        return best;
    }

    /// <summary>Opens the mountain for its mines and quarries: nothing of the peaks stays in front of a site, and a rock face stands behind it,
    /// also where only the grassy foot was.</summary>
    public void SetSites(IEnumerable<MountainField.Site> sites)
    {
        var open = _whole.ToList();
        var faces = new List<Body>();
        var all = sites.ToList();
        foreach (var site in all)
        {
            Vector2 World(float x, float y) => site.Centre + (site.Rotation & 3) switch { 0 => new(x, y), 1 => new(-y, x), 2 => new(-x, -y), _ => new(y, -x) };
            // Rock stays between a site and the mountain beside it. Beside another site, or where the mountain ends, it would be a thin slab.
            float Half(int way)
            {
                var beside = World(way * 1.5f, 0f);
                return !_rock(Mathf.FloorToInt(beside.X), Mathf.FloorToInt(beside.Y))
                    || all.Any(o => o != site && o.Rotation == site.Rotation && o.Centre.DistanceSquaredTo(World(way * 2f, 0f)) < 0.1f) ? 1.02f : 0.90f;
            }
            var (a, b) = (World(-Half(-1), site.Quarry ? -0.44f : -0.26f), World(Half(1), 0.52f));
            var hole = new Rect2(a, Vector2.Zero).Expand(b);
            open = open.ConvertAll(body => body.Bounds.Intersects(hole) ? Cut(body, hole) : body).Where(body => body.Faces.Length > 0).ToList();
            faces.Add(RockFace(World, 0.96f, site.Quarry ? -0.30f : 0.02f, site.Quarry ? -0.43f : -0.14f, 1.50f, (int)(site.Centre.X * 7 + site.Centre.Y * 13)));
        }
        Bodies = [.. open, .. faces];
    }

    /// <summary>Rock behind the waterfall of a spring (<see cref="SpringMeshes"/>). <paramref name="side"/>: 0 N, 1 E, 2 S, 3 W of the river tile.</summary>
    public void AddSpring(int x, int y, int side)
    {
        var centre = new Vector2(x + 0.5f, y + 0.5f);
        // Local y points from the rock to the river, 0.5 is the border of the two tiles.
        Vector2 World(float u, float v) => centre + side switch { 0 => new(u, v - 1f), 1 => new(1f - v, u), 2 => new(-u, 1f - v), _ => new(v - 1f, -u) };
        _whole.Add(RockFace(World, 0.48f, 0.46f, 0.30f, 1.12f, x * 5 + y * 3));
        Bodies = [.. _whole];
    }

    /// <summary>Upright rock face in local coordinates: foot at <paramref name="foot"/>, upper edge at <paramref name="edge"/>, behind it the crest
    /// and a slope that runs into the mountain as far as there is rock.</summary>
    private Body RockFace(Func<float, float, Vector2> world, float half, float foot, float edge, float height, int seed)
    {
        bool Rock(float u, float v) { var p = world(u, v); return _rock(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y)); }
        var deep = Rock(-half * 0.9f, -1.2f) && Rock(half * 0.9f, -1.2f) && Rock(-half * 0.9f, -0.7f) && Rock(half * 0.9f, -0.7f);
        float[] across = half > 0.7f ? [-1f, -0.68f, -0.26f, 0.20f, 0.62f, 1f] : [-1f, -0.40f, 0.36f, 1f];
        var rows = new Corner[across.Length, 4];
        for (var i = 0; i < across.Length; i++)
        {
            var end = i == 0 || i == across.Length - 1;
            var tall = height * (end ? 0.52f : 0.90f + 0.24f * TerrainHeights.Hash01(seed, i, 211));
            var u = across[i] * half;
            var shift = end ? 0f : 0.05f * (TerrainHeights.Hash01(seed, i, 212) - 0.5f);
            Corner At(float v, float h, float crest) { var p = world(u, v); return new Corner(new Vector3(p.X, h, p.Y), crest, 0.35f); }
            var back = deep ? -1.25f : -0.47f;
            var crestAt = deep ? Mathf.Min(edge - 0.26f, -0.60f + shift) : Mathf.Lerp(edge, back, 0.4f);
            rows[i, 0] = At(foot + shift, Sunk, 0.5f);
            rows[i, 1] = At(edge + shift, tall, 0.8f);
            rows[i, 2] = At(crestAt, tall * (deep ? 1.14f : 1.03f), 1f);
            rows[i, 3] = At(back, deep ? 0.2f : Sunk, 0.4f);
        }
        var faces = new List<Face>();
        for (var i = 0; i + 1 < across.Length; i++)
        for (var j = 0; j < 3; j++)
        {
            var tone = TerrainHeights.Hash01(seed + i, j, 213);
            Corner a = rows[i, j], b = rows[i + 1, j], c = rows[i, j + 1], d = rows[i + 1, j + 1];
            if ((i & 1) == 0) { faces.Add(new Face(a, b, d, tone)); faces.Add(new Face(a, d, c, tone * 0.7f)); }
            else { faces.Add(new Face(a, b, c, tone)); faces.Add(new Face(b, d, c, tone * 0.7f)); }
        }
        var soft = Soften(faces).ToList();
        // Close the two ends down to the ground.
        foreach (var i in (ReadOnlySpan<int>)[0, across.Length - 1])
        {
            var out2 = (world(across[i] * half, 0f) - world(0f, 0f)).Normalized();
            var side = new Vector3(out2.X, 0f, out2.Y);
            for (var j = 0; j < 3; j++) Wall(soft, rows[i, j], rows[i, j + 1], side);
        }
        return new Body { Faces = soft.ToArray(), Grass = 0.5f, Rise = height }.Measure();
    }

    /// <summary>Sheer wall from an edge down into the ground. All walls of one side get the same paint: where two bodies are cut they lie in one plane.</summary>
    private static void Wall(List<Face> faces, Corner a, Corner b, Vector3 look)
    {
        if (Mathf.Max(a.At.Y, b.At.Y) <= Sunk + 0.01f) return;
        Corner Paint(Vector3 at) => new(at, 0.5f, 0.3f, 0.35f, look);
        Vector3 Down(Vector3 at) => new(at.X, Mathf.Min(Sunk, at.Y), at.Z);
        var (p, q) = (Paint(a.At), Paint(b.At));
        var (r, s) = (Paint(Down(a.At)), Paint(Down(b.At)));
        faces.Add(new Face(p, q, s, 0.35f, look));
        faces.Add(new Face(p, s, r, 0.35f, look));
    }

    /// <summary>Takes a rectangle out of a body and closes the cut with sheer walls.</summary>
    private static Body Cut(Body body, Rect2 hole)
    {
        var faces = new List<Face>();
        foreach (var f in body.Faces)
        {
            // Walls of an earlier cut stay, the niche of a neighbour never reaches into them.
            if (f.Cut != default) { faces.Add(f); continue; }
            List<Corner> rest = [f.A, f.B, f.C];
            for (var side = 0; side < 4 && rest.Count > 2; side++)
            {
                var (outside, inside) = Split(rest, side, hole);
                Fan(outside, f.Tone);
                rest = inside;
            }
            if (rest.Count < 3) continue;
            for (var i = 0; i < rest.Count; i++)
            {
                var (a, b) = (rest[i], rest[(i + 1) % rest.Count]);
                for (var side = 0; side < 4; side++)
                    if (Mathf.Abs(Beyond(a, side, hole)) < 1e-4f && Mathf.Abs(Beyond(b, side, hole)) < 1e-4f && a.At.DistanceSquaredTo(b.At) > 1e-8f)
                        Wall(faces, a, b, side switch { 0 => Vector3.Right, 1 => Vector3.Left, 2 => Vector3.Back, _ => Vector3.Forward });
            }
        }
        var cut = new Body { Faces = faces.ToArray(), Grass = body.Grass, Rise = body.Rise };
        return faces.Count == 0 ? cut : cut.Measure();

        void Fan(List<Corner> polygon, float tone)
        {
            for (var i = 1; i + 1 < polygon.Count; i++) faces.Add(new Face(polygon[0], polygon[i], polygon[i + 1], tone));
        }

        // How far a corner lies outside of one side of the rectangle.
        static float Beyond(Corner c, int side, Rect2 r) => side switch
        {
            0 => r.Position.X - c.At.X, 1 => c.At.X - r.End.X, 2 => r.Position.Y - c.At.Z, _ => c.At.Z - r.End.Y,
        };

        static (List<Corner> Outside, List<Corner> Inside) Split(List<Corner> polygon, int side, Rect2 r)
        {
            var (outside, inside) = (new List<Corner>(), new List<Corner>());
            for (var i = 0; i < polygon.Count; i++)
            {
                var (a, b) = (polygon[i], polygon[(i + 1) % polygon.Count]);
                float u = Beyond(a, side, r), v = Beyond(b, side, r);
                if (u >= 0f) outside.Add(a);
                if (u <= 0f) inside.Add(a);
                if (u * v >= 0f) continue;
                var t = u / (u - v);
                var middle = new Corner(a.At.Lerp(b.At, t), Mathf.Lerp(a.Crest, b.Crest, t), Mathf.Lerp(a.Share, b.Share, t), Mathf.Lerp(a.Tone, b.Tone, t), a.Normal.Lerp(b.Normal, t).Normalized());
                outside.Add(middle);
                inside.Add(middle);
            }
            if (outside.All(c => Beyond(c, side, r) <= 0f)) outside.Clear();
            if (inside.All(c => Beyond(c, side, r) >= 0f)) inside.Clear();
            return (outside, inside);
        }
    }

    /// <summary>Turns, mirrors and stretches a peak so that it stands on its rock tiles.</summary>
    private void Add(MountainShapes.Peak peak, (float X, float Z, float Edge) at, float rise, int k)
    {
        var centre = new Vector2(at.X, at.Z);
        _summits.Add(centre);
        var n = peak.Lines.Length;
        var turn = Luck(k, 207) * 360f;
        var mirror = Luck(k, 208) < 0.5f;
        var lines = mirror ? peak.Lines.Reverse().ToArray() : peak.Lines;
        var direction = new Vector2[n];
        var foot = new float[n];
        var angle = new float[n];
        for (var i = 0; i < n; i++)
        {
            var a = Mathf.DegToRad(turn + (mirror ? -lines[i].Turn : lines[i].Turn));
            angle[i] = a;
            direction[i] = Vector2.FromAngle(a);
            // A strip of grass stays free along the outline, wider in the gullies.
            var margin = lines[i].Crest ? 0.22f : 0.42f;
            foot[i] = Mathf.Max(Mathf.Min(rise * peak.Spread * lines[i].Foot + 0.15f, Reach(centre, direction[i], 9f) - margin), 0.45f);
        }
        // No line much longer than its neighbours: such faces look like blades.
        for (var pass = 0; pass < 2; pass++)
            for (var i = 0; i < n; i++) foot[i] = Mathf.Min(foot[i], 1.7f * Mathf.Min(foot[(i + 1) % n], foot[(i + n - 1) % n]));
        // Between two feet the edge may cross an inner corner of the outline.
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            for (var tries = 0; tries < 24 && !Inside(centre + direction[i] * foot[i], centre + direction[j] * foot[j]); tries++)
            {
                if (foot[i] > foot[j]) foot[i] *= 0.92f; else foot[j] *= 0.92f;
            }
        }
        // Squeezed between the edges a peak gets lower, never a needle.
        rise = Mathf.Min(rise, 1.75f * foot.Average());
        Corner At(int i, int ring)
        {
            var line = lines[i];
            var bend = ring switch { 0 => line.Upper, 1 => line.Middle, 2 => line.Lower, _ => new MountainShapes.Bend(1f, 0f, 0f) };
            var p = centre + Vector2.FromAngle(angle[i] + Mathf.DegToRad(mirror ? -bend.Aside : bend.Aside)) * (foot[i] * bend.R);
            return new Corner(new Vector3(p.X, _base + (ring == 3 ? Sunk : rise * bend.H), p.Y), line.Crest ? 1f : 0f, bend.H);
        }
        var top = new Corner(new Vector3(centre.X, _base + rise, centre.Y), 1f, 1f);
        var faces = new List<Face>(n * 5);
        void Face3(Corner a, Corner b, Corner c) => faces.Add(new Face(a, b, c, TerrainHeights.Hash01(faces.Count, _seed + k * 31, 209)));
        for (var i = 0; i < n; i++)
        {
            var j = (i + 1) % n;
            Face3(top, At(i, 0), At(j, 0));
            for (var ring = 0; ring < 3; ring++)
            {
                Corner a = At(i, ring), b = At(j, ring), c = At(i, ring + 1), d = At(j, ring + 1);
                // The diagonal that keeps the rock fuller.
                if (a.At.Y + d.At.Y >= b.At.Y + c.At.Y) { Face3(a, d, b); Face3(a, c, d); }
                else { Face3(a, c, b); Face3(b, c, d); }
            }
        }
        _whole.Add(new Body { Faces = Soften(faces), Grass = Kind switch { MountainKind.Forest => 1f, MountainKind.Reef => 0f, _ => Mathf.Max(peak.Grass, 0.02f) }, Rise = rise }.Measure());
    }

    /// <summary>Distance to the outline in a direction.</summary>
    private float Reach(Vector2 from, Vector2 direction, float max)
    {
        const float step = 0.06f;
        for (var d = step; d < max; d += step)
        {
            var p = from + direction * d;
            if (!_rock(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y))) return d - step;
        }
        return max;
    }

    private bool Inside(Vector2 a, Vector2 b)
    {
        const float margin = 0.10f;
        var steps = Mathf.CeilToInt(a.DistanceTo(b) / 0.15f) + 1;
        for (var i = 0; i <= steps; i++)
        {
            var p = a.Lerp(b, i / (float)steps);
            for (var c = 0; c < 4; c++)
                if (!_rock(Mathf.FloorToInt(p.X + ((c & 1) == 0 ? -margin : margin)), Mathf.FloorToInt(p.Y + ((c & 2) == 0 ? -margin : margin)))) return false;
        }
        return true;
    }

    /// <summary>Mesh arrays: COLOR = tone of the face, ridge line, grass, unused. UV = height above the snow line in tiles, share of the height.</summary>
    public sealed record Shape(Vector3[] Vertices, Vector3[] Normals, Color[] Colors, Vector2[] Uv);

    public Shape Build()
    {
        var count = Bodies.Sum(b => b.Faces.Length) * 3;
        var shape = new Shape(new Vector3[count], new Vector3[count], new Color[count], new Vector2[count]);
        var at = 0;
        foreach (var body in Bodies)
        foreach (var f in body.Faces)
        {
            var (a, b, c) = (f.A, f.B, f.C);
            var normal = (c.At - a.At).Cross(b.At - a.At).Normalized();
            // Godot draws clockwise faces: the visible side is up.
            if (f.Cut == default ? normal.Y < 0 : normal.Dot(f.Cut) < 0) { (b, c) = (c, b); normal = -normal; }
            foreach (var corner in (ReadOnlySpan<Corner>)[a, b, c])
            {
                shape.Vertices[at] = corner.At + new Vector3(0, ArtStyle.LandLevel, 0);
                shape.Normals[at] = corner.Normal;
                shape.Colors[at] = new Color(corner.Tone, corner.Crest, body.Grass, 1f);
                shape.Uv[at++] = new Vector2(corner.At.Y - SnowFrom, corner.Share);
            }
        }
        return shape;
    }

    public static ArrayMesh ToMesh(Shape shape, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = shape.Vertices;
        arrays[(int)Mesh.ArrayType.Normal] = shape.Normals;
        arrays[(int)Mesh.ArrayType.Color] = shape.Colors;
        arrays[(int)Mesh.ArrayType.TexUV] = shape.Uv;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}

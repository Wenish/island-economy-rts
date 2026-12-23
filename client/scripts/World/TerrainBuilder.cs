using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Builds the terrain chunk meshes. Flat inland tiles stay two triangles. Coast and river tiles are subdivided
/// and follow the smooth <see cref="TerrainField"/>, mountain tiles are subdivided and follow the <see cref="MountainField"/>. All
/// colours come from the terrain shader (<see cref="TerrainMaps"/>), so a chunk is rebuilt only when a dock changes the
/// shore (<see cref="ShoreDocks"/>). The shapes are computed on all cores (<see cref="Compute"/> only reads), the meshes are created on the main thread.</summary>
public sealed class TerrainBuilder
{
    public const int ChunkSize = 32;
    /// <summary>Subdivision of coast tiles, and of mountain tiles: ribs and ridges need more.</summary>
    private const int Steps = 5, RockSteps = 8;

    private enum TileClass : byte { Flat, Coast, Rock }

    /// <summary><paramref name="Levels"/>: index lists of simpler versions by deviation, see <see cref="Simplify"/>.</summary>
    public sealed record ChunkShape(int X, int Y, Vector3[] Vertices, Vector3[] Normals, int[] Indices, Godot.Collections.Dictionary Levels);

    private readonly TerrainHeights _heights;
    private readonly TileClass[] _classes;
    private readonly int _columns, _rows;

    public TerrainBuilder(TerrainHeights heights)
    {
        _heights = heights;
        var map = heights.Map;
        (_columns, _rows) = ((map.Width + ChunkSize - 1) / ChunkSize, (map.Height + ChunkSize - 1) / ChunkSize);
        _classes = new TileClass[map.TileCount];
        Parallel.For(0, map.Height, y =>
        {
            for (var x = 0; x < map.Width; x++) _classes[y * map.Width + x] = Classify(heights, x, y);
        });
    }

    /// <summary>Shapes of all chunks with ground above or near the water; open sea has none.</summary>
    public List<ChunkShape> All() => Compute(Enumerable.Range(0, _columns * _rows).ToArray());

    /// <summary>Shapes of the chunks around changed tiles (the coast spline reaches two tiles far).</summary>
    public List<ChunkShape> Around(List<int> tiles)
    {
        var chunks = new SortedSet<int>();
        // Levelled ground needs subdivided tiles around it.
        foreach (var i in tiles)
            for (var y = Math.Max(i / _heights.Width - 1, 0); y <= Math.Min(i / _heights.Width + 1, _heights.Height - 1); y++)
            for (var x = Math.Max(i % _heights.Width - 1, 0); x <= Math.Min(i % _heights.Width + 1, _heights.Width - 1); x++)
                _classes[y * _heights.Width + x] = Classify(_heights, x, y);
        foreach (var i in tiles)
        {
            var (x, y) = (i % _heights.Width, i / _heights.Width);
            for (var cy = Math.Max(y - 2, 0) / ChunkSize; cy <= Math.Min(y + 2, _heights.Height - 1) / ChunkSize; cy++)
            for (var cx = Math.Max(x - 2, 0) / ChunkSize; cx <= Math.Min(x + 2, _heights.Width - 1) / ChunkSize; cx++) chunks.Add(cy * _columns + cx);
        }
        return Compute(chunks.ToArray());
    }

    private List<ChunkShape> Compute(int[] chunks)
    {
        var shapes = new ChunkShape?[chunks.Length];
        Parallel.For(0, chunks.Length, i => shapes[i] = new ChunkBuilder(_heights, _classes, chunks[i] % _columns * ChunkSize, chunks[i] / _columns * ChunkSize).Build());
        return shapes.OfType<ChunkShape>().ToList();
    }

    public static ArrayMesh ToMesh(ChunkShape shape, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = shape.Vertices;
        arrays[(int)Mesh.ArrayType.Normal] = shape.Normals;
        arrays[(int)Mesh.ArrayType.Index] = shape.Indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, shape.Levels);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    /// <summary>Levels of detail (DD-094): the engine takes the simplest version that differs by less than a fraction of a pixel, so
    /// mountains and coasts get cheaper while zooming out without a visible step. The border of a chunk keeps all its vertices,
    /// neighbours always meet.</summary>
    private static Godot.Collections.Dictionary Simplify(Vector3[] vertices, Vector3[] normals, int[] indices)
    {
        var levels = new Godot.Collections.Dictionary();
        if (indices.Length < MinSimplified) return levels;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        using var mesh = new ImporterMesh();
        mesh.AddSurface(Mesh.PrimitiveType.Triangles, arrays);
        mesh.GenerateLods(25f, 0f, []);
        for (var i = 0; i < mesh.GetSurfaceLodCount(0); i++) levels[mesh.GetSurfaceLodSize(0, i) * MeshKit.EngineScale] = mesh.GetSurfaceLodIndices(0, i);
        return levels;
    }

    /// <summary>A chunk of meadow is not worth simplifying.</summary>
    private const int MinSimplified = 3 * 400;

    private static TileClass Classify(TerrainHeights heights, int x, int y)
    {
        var map = heights.Map;
        if (heights.SolidRock(x, y)) return TileClass.Rock;
        var sea = 0;
        var wet = false;
        var count = 0;
        for (var dy = -2; dy <= 2; dy++)
        for (var dx = -2; dx <= 2; dx++)
        {
            if (!map.InBounds(x + dx, y + dy)) continue;
            count++;
            var t = map.GetTerrain(x + dx, y + dy);
            if (TerrainInfo.IsWater(t)) sea++;
            if (t is TerrainType.River or TerrainType.Lake) wet = true;
        }
        return wet || (sea > 0 && sea < count) || (sea == 0 && heights.Field.Stepped(x, y)) ? TileClass.Coast : TileClass.Flat;
    }

    /// <summary>One chunk. Heights are sampled on a lattice of <see cref="Steps"/> points per tile, each at most once.</summary>
    private sealed class ChunkBuilder(TerrainHeights heights, TileClass[] classes, int cx0, int cy0)
    {
        /// <summary>Lattice points per side, with one point around the chunk for the normals.</summary>
        private const int Side = ChunkSize * Steps + 3;

        private readonly TileMap _map = heights.Map;
        private readonly List<Vector3> _v = new();
        private readonly List<Vector3> _n = new();
        private readonly List<int> _index = new();
        private float[]? _field;
        private int[]? _shared;
        /// <summary>The same for mountains, which have their own lattice.</summary>
        private const int RockSide = ChunkSize * RockSteps + 3;
        private float[]? _rock;
        private int[]? _rockShared;
        private readonly int[] _level = new int[(ChunkSize + 1) * (ChunkSize + 1)];
        private readonly Vector3[] _grid = new Vector3[(RockSteps + 1) * (RockSteps + 1)];

        public ChunkShape? Build()
        {
            for (var y = cy0; y < Math.Min(cy0 + ChunkSize, _map.Height); y++)
            for (var x = cx0; x < Math.Min(cx0 + ChunkSize, _map.Width); x++)
            {
                var kind = ClassAt(x, y);
                if (kind == TileClass.Flat && TerrainInfo.IsWater(_map.GetTerrain(x, y))) continue; // the sea is opaque there
                var steps = kind == TileClass.Flat ? 1 : kind == TileClass.Rock ? RockSteps : Steps;
                FillGrid(x, y, kind, steps);
                // Rock is shaded smoothly: with one colour per triangle, ridges across the lattice look like teeth. Hewn walls stay sharp.
                var smoothRock = kind == TileClass.Rock && !heights.Mountains.IsSite(x, y);
                for (var j = 0; j < steps; j++)
                for (var i = 0; i < steps; i++)
                {
                    // Alternate the diagonal so slopes look less regular. On mountains it follows ridges and gullies.
                    var even = ((i + j) & 1) == 0;
                    if (smoothRock)
                    {
                        // Along a ridge or gully the slope keeps its direction, across it changes.
                        Vector3 N(int a, int b) => _n[SharedRock(x, y, a, b)];
                        even = N(i, j).Dot(N(i + 1, j + 1)) >= N(i + 1, j).Dot(N(i, j + 1));
                    }
                    else if (kind == TileClass.Rock)
                    {
                        float H(int a, int b) => _grid[b * (steps + 1) + a].Y;
                        even = Mathf.Abs(H(i, j) - H(i + 1, j + 1)) <= Mathf.Abs(H(i + 1, j) - H(i, j + 1));
                    }
                    if (even) { Tri(i, j, i + 1, j, i + 1, j + 1); Tri(i, j, i + 1, j + 1, i, j + 1); }
                    else { Tri(i, j, i + 1, j, i, j + 1); Tri(i + 1, j, i + 1, j + 1, i, j + 1); }
                }

                // Corner of a flat tile, shared with the flat tiles around it.
                int Level(int i, int j)
                {
                    ref var slot = ref _level[(y - cy0 + j) * (ChunkSize + 1) + x - cx0 + i];
                    if (slot > 0) return slot - 1;
                    _v.Add(_grid[j * 2 + i]);
                    _n.Add(Vector3.Up);
                    slot = _v.Count;
                    return slot - 1;
                }

                void Tri(int pi, int pj, int qi, int qj, int ri, int rj)
                {
                    if (kind == TileClass.Coast)
                    {
                        _index.Add(Shared(x, y, pi, pj));
                        _index.Add(Shared(x, y, qi, qj));
                        _index.Add(Shared(x, y, ri, rj));
                        return;
                    }
                    if (kind == TileClass.Flat)
                    {
                        _index.Add(Level(pi, pj));
                        _index.Add(Level(qi, qj));
                        _index.Add(Level(ri, rj));
                        return;
                    }
                    if (smoothRock)
                    {
                        _index.Add(SharedRock(x, y, pi, pj));
                        _index.Add(SharedRock(x, y, qi, qj));
                        _index.Add(SharedRock(x, y, ri, rj));
                        return;
                    }
                    Vector3 p = _grid[pj * (steps + 1) + pi], q = _grid[qj * (steps + 1) + qi], r = _grid[rj * (steps + 1) + ri];
                    var face = (r - p).Cross(q - p).Normalized();
                    if (face.Y < 0) face = -face;
                    foreach (var corner in (ReadOnlySpan<Vector3>)[p, q, r])
                    {
                        _index.Add(_v.Count);
                        _v.Add(corner);
                        _n.Add(face);
                    }
                }
            }
            if (_v.Count == 0) return null;
            var (vertices, normals, indices) = (_v.ToArray(), _n.ToArray(), _index.ToArray());
            return new ChunkShape(cx0, cy0, vertices, normals, indices, Simplify(vertices, normals, indices));
        }

        private TileClass ClassAt(int x, int y) => _map.InBounds(x, y) ? classes[y * _map.Width + x] : TileClass.Flat;

        /// <summary>Smooth ground height at a lattice point (tile, step), which may lie one step outside the chunk.</summary>
        private float Field(int x, int y, int i, int j)
        {
            if (_field is null)
            {
                _field = new float[Side * Side];
                Array.Fill(_field, float.NaN);
            }
            ref var value = ref _field[((y - cy0) * Steps + j + 1) * Side + (x - cx0) * Steps + i + 1];
            if (float.IsNaN(value)) value = heights.Field.Height(x + i / (float)Steps, y + j / (float)Steps);
            return value;
        }

        /// <summary>Vertex of a coast tile, shared with its neighbours. A lattice point has the same height in every coast
        /// tile that touches it.</summary>
        private int Shared(int x, int y, int i, int j)
        {
            _shared ??= new int[Side * Side];
            ref var slot = ref _shared[((y - cy0) * Steps + j + 1) * Side + (x - cx0) * Steps + i + 1];
            if (slot > 0) return slot - 1;
            const float span = 2f / Steps;
            var dx = Field(x, y, i + 1, j) - Field(x, y, i - 1, j);
            var dz = Field(x, y, i, j + 1) - Field(x, y, i, j - 1);
            _v.Add(_grid[j * (Steps + 1) + i]);
            _n.Add(new Vector3(-dx, span, -dz).Normalized());
            slot = _v.Count;
            return slot - 1;
        }

        /// <summary>Height of a mountain at a lattice point, NaN where none of the tiles around it is rock.</summary>
        private float Rock(int x, int y, int i, int j)
        {
            if (_rock is null)
            {
                _rock = new float[RockSide * RockSide];
                Array.Fill(_rock, float.PositiveInfinity);
            }
            var (gx, gz) = (x * RockSteps + i, y * RockSteps + j);
            ref var value = ref _rock[(gz - cy0 * RockSteps + 1) * RockSide + gx - cx0 * RockSteps + 1];
            if (!float.IsPositiveInfinity(value)) return value;
            value = float.NaN;
            for (var k = 0; k < 4; k++)
            {
                // A point on the border of tiles belongs to all of them.
                var (tx, tz) = (Mathf.FloorToInt((gx - (k & 1)) / (float)RockSteps), Mathf.FloorToInt((gz - (k >> 1)) / (float)RockSteps));
                if (!heights.SolidRock(tx, tz)) continue;
                value = heights.RockHeight(tx, tz, gx / (float)RockSteps - tx, gz / (float)RockSteps - tz);
                break;
            }
            return value;
        }

        /// <summary>Vertex of a mountain tile with the normal of the slope around it. On the outline only the side of the rock counts.</summary>
        private int SharedRock(int x, int y, int i, int j)
        {
            _rockShared ??= new int[RockSide * RockSide];
            ref var slot = ref _rockShared[((y - cy0) * RockSteps + j + 1) * RockSide + (x - cx0) * RockSteps + i + 1];
            if (slot > 0) return slot - 1;
            var at = _grid[j * (RockSteps + 1) + i];
            float Rise(int di, int dj)
            {
                float next = Rock(x, y, i + di, j + dj), last = Rock(x, y, i - di, j - dj);
                if (float.IsNaN(next)) return float.IsNaN(last) ? 0f : (at.Y - last) * RockSteps;
                return float.IsNaN(last) ? (next - at.Y) * RockSteps : (next - last) * RockSteps * 0.5f;
            }
            _v.Add(at);
            _n.Add(new Vector3(-Rise(1, 0), 1f, -Rise(0, 1)).Normalized());
            slot = _v.Count;
            return slot - 1;
        }

        /// <summary>Tile corner as drawn. The game keeps the height without docks for everything that stands there.</summary>
        private float Corner(int cx, int cy) => heights.Field.AtDock(cx, cy) && !Mountain(cx, cy) ? heights.Field.Height(cx, cy) : heights.Corner(cx, cy);

        private bool Mountain(int cx, int cy) =>
            heights.SolidRock(cx - 1, cy - 1) && heights.SolidRock(cx, cy - 1) && heights.SolidRock(cx - 1, cy) && heights.SolidRock(cx, cy);

        /// <summary>Vertex heights of a subdivided tile. An edge shared with a tile of another class is the straight line
        /// between the shared corners, so chunks and classes meet without cracks.</summary>
        private void FillGrid(int x, int y, TileClass kind, int steps)
        {
            float c00 = Corner(x, y), c10 = Corner(x + 1, y), c01 = Corner(x, y + 1), c11 = Corner(x + 1, y + 1);
            var split = steps > 1 && kind != TileClass.Rock;
            var straightW = split && ClassAt(x - 1, y) != kind;
            var straightE = split && ClassAt(x + 1, y) != kind;
            var straightN = split && ClassAt(x, y - 1) != kind;
            var straightS = split && ClassAt(x, y + 1) != kind;
            for (var j = 0; j <= steps; j++)
            for (var i = 0; i <= steps; i++)
            {
                var (fu, fw) = (i / (float)steps, j / (float)steps);
                var line = Mathf.Lerp(Mathf.Lerp(c00, c10, fu), Mathf.Lerp(c01, c11, fu), fw);
                var corner = i % steps == 0 && j % steps == 0;
                var straight = corner || (i == 0 && straightW) || (i == steps && straightE) || (j == 0 && straightN) || (j == steps && straightS);
                // Mountains end at the height of the ground around them, so they need no straight edges.
                var h = kind == TileClass.Rock ? Rock(x, y, i, j) : straight ? line : Field(x, y, i, j);
                _grid[j * (steps + 1) + i] = new Vector3(x + fu, h, y + fw);
            }
        }
    }

    /// <summary>Surface of all rivers and lakes: level inland, stepping down to the sea at the mouths. It reaches one tile under
    /// the banks, the shader cuts it at the bank line. Null without inland water.</summary>
    public static MeshInstance3D? BuildInlandWater(TerrainHeights heights, Material material)
    {
        var (map, field) = (heights.Map, heights.Field);
        var vertices = new List<Vector3>();
        var tiles = new SortedSet<int>();
        for (var i = 0; i < field.Wet.Length; i++)
        {
            if (field.Wet[i] == 0) continue;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
                if (map.InBounds(i % map.Width + dx, i / map.Width + dy)) tiles.Add(i + dy * map.Width + dx);
        }
        foreach (var tile in tiles)
        {
            var (x, y) = (tile % map.Width, tile / map.Width);
            var sea = false;
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                sea |= map.InBounds(x + dx, y + dy) && TerrainInfo.IsWater(map.GetTerrain(x + dx, y + dy));
            var steps = sea ? 6 : 1;
            for (var j = 0; j < steps; j++)
            for (var i = 0; i < steps; i++)
            {
                Vector3 At(int u, int v)
                {
                    var (px, pz) = (x + (i + u) / (float)steps, y + (j + v) / (float)steps);
                    return new Vector3(px, field.InlandSurface(px, pz), pz);
                }
                vertices.AddRange([At(0, 0), At(1, 0), At(1, 1), At(0, 0), At(1, 1), At(0, 1)]);
            }
        }
        if (vertices.Count == 0) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = Enumerable.Repeat(Vector3.Up, vertices.Count).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return new MeshInstance3D { Name = "InlandWater", Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    public static MeshInstance3D BuildWater(TileMap map, Material material)
    {
        const float margin = 400f;
        var plane = new PlaneMesh { Size = new Vector2(map.Width + margin * 2, map.Height + margin * 2) };
        return new MeshInstance3D
        {
            Name = "Water",
            Mesh = plane,
            MaterialOverride = material,
            Position = new Vector3(map.Width / 2f, TerrainHeights.WaterLevel, map.Height / 2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}

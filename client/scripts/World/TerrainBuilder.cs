using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Builds the terrain chunk meshes. Flat inland tiles stay two triangles. Coast and river tiles are subdivided
/// and follow the smooth <see cref="TerrainField"/>, mountain tiles are subdivided and broken into blocks with ledges. All
/// colours come from the terrain shader (<see cref="TerrainMaps"/>), so a chunk never has to be rebuilt. The shapes are
/// computed on all cores (<see cref="Compute"/> only reads), the meshes are created on the main thread.</summary>
public static class TerrainBuilder
{
    public const int ChunkSize = 32;
    /// <summary>Subdivision of coast and mountain tiles.</summary>
    private const int Steps = 4;

    private enum TileClass : byte { Flat, Coast, Rock }

    public sealed record ChunkShape(int X, int Y, Vector3[] Vertices, Vector3[] Normals, int[] Indices);

    /// <summary>Shapes of all chunks with ground above or near the water; open sea has none.</summary>
    public static List<ChunkShape> Compute(TerrainHeights heights)
    {
        var map = heights.Map;
        var classes = new TileClass[map.TileCount];
        Parallel.For(0, map.Height, y =>
        {
            for (var x = 0; x < map.Width; x++) classes[y * map.Width + x] = Classify(heights, x, y);
        });
        var (columns, rows) = ((map.Width + ChunkSize - 1) / ChunkSize, (map.Height + ChunkSize - 1) / ChunkSize);
        var shapes = new ChunkShape?[columns * rows];
        Parallel.For(0, shapes.Length, i => shapes[i] = new ChunkBuilder(heights, classes, i % columns * ChunkSize, i / columns * ChunkSize).Build());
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
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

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
        return wet || (sea > 0 && sea < count) ? TileClass.Coast : TileClass.Flat;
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
        private readonly Vector3[] _grid = new Vector3[(Steps + 1) * (Steps + 1)];

        public ChunkShape? Build()
        {
            for (var y = cy0; y < Math.Min(cy0 + ChunkSize, _map.Height); y++)
            for (var x = cx0; x < Math.Min(cx0 + ChunkSize, _map.Width); x++)
            {
                var kind = ClassAt(x, y);
                if (kind == TileClass.Flat && TerrainInfo.IsWater(_map.GetTerrain(x, y))) continue; // the sea is opaque there
                var steps = kind == TileClass.Flat ? 1 : Steps;
                FillGrid(x, y, kind, steps);
                for (var j = 0; j < steps; j++)
                for (var i = 0; i < steps; i++)
                {
                    // Alternate the diagonal so slopes look less regular.
                    var even = kind == TileClass.Rock ? ((x + y + i + j) & 1) == 0 : ((i + j) & 1) == 0;
                    if (even) { Tri(i, j, i + 1, j, i + 1, j + 1); Tri(i, j, i + 1, j + 1, i, j + 1); }
                    else { Tri(i, j, i + 1, j, i, j + 1); Tri(i + 1, j, i + 1, j + 1, i, j + 1); }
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
            return _v.Count == 0 ? null : new ChunkShape(cx0, cy0, _v.ToArray(), _n.ToArray(), _index.ToArray());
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

        /// <summary>Vertex heights of a subdivided tile. An edge shared with a tile of another class is the straight line
        /// between the shared corners, so chunks and classes meet without cracks.</summary>
        private void FillGrid(int x, int y, TileClass kind, int steps)
        {
            float c00 = heights.Corner(x, y), c10 = heights.Corner(x + 1, y), c01 = heights.Corner(x, y + 1), c11 = heights.Corner(x + 1, y + 1);
            var split = steps > 1;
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
                var h = straight ? line
                    : kind == TileClass.Rock ? TerrainField.RockBlocks(x + fu, y + fw, line, heights.SurfaceAt)
                    : Field(x, y, i, j);
                _grid[j * (steps + 1) + i] = new Vector3(x + fu, h, y + fw);
            }
        }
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

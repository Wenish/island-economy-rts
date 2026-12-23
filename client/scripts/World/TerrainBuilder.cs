using Godot;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Builds the terrain chunk meshes. Flat inland tiles stay two triangles. Coast and river tiles are subdivided
/// and follow the smooth <see cref="TerrainField"/>, mountain tiles are subdivided and broken into blocks with ledges. All
/// colours come from the terrain shader (<see cref="TerrainMaps"/>), so a chunk never has to be rebuilt.</summary>
public static class TerrainBuilder
{
    public const int ChunkSize = 32;
    private const int CoastSteps = 5;
    private const int RockSteps = 4;

    private enum TileClass : byte { Flat, Coast, Rock }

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

    /// <summary>Builds the mesh of one terrain chunk (origin cx0/cy0), or null when it is entirely open sea.</summary>
    public static ArrayMesh? BuildChunk(TerrainHeights heights, int cx0, int cy0, Material material)
    {
        var map = heights.Map;
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var grid = new Vector3[(Math.Max(CoastSteps, RockSteps) + 1) * (Math.Max(CoastSteps, RockSteps) + 1)];
        var normals = new Vector3[grid.Length];
        for (var y = cy0; y < Math.Min(cy0 + ChunkSize, map.Height); y++)
        for (var x = cx0; x < Math.Min(cx0 + ChunkSize, map.Width); x++)
        {
            var kind = Classify(heights, x, y);
            if (kind == TileClass.Flat && TerrainInfo.IsWater(map.GetTerrain(x, y))) continue; // the sea is opaque there
            var steps = kind switch { TileClass.Coast => CoastSteps, TileClass.Rock => RockSteps, _ => 1 };
            FillGrid(heights, x, y, kind, steps, grid);
            if (kind == TileClass.Coast)
                for (var k = 0; k < (steps + 1) * (steps + 1); k++) normals[k] = FieldNormal(heights.Field, grid[k]);
            for (var j = 0; j < steps; j++)
            for (var i = 0; i < steps; i++)
            {
                int a = j * (steps + 1) + i, b = a + 1, d = a + steps + 1, c = d + 1;
                // Alternate the diagonal so slopes look less regular.
                var even = kind == TileClass.Rock ? ((x + y + i + j) & 1) == 0 : ((i + j) & 1) == 0;
                if (even) { Tri(a, b, c); Tri(a, c, d); }
                else { Tri(a, b, d); Tri(b, c, d); }
            }

            void Tri(int ip, int iq, int ir)
            {
                Vector3 p = grid[ip], q = grid[iq], r = grid[ir];
                var face = (r - p).Cross(q - p).Normalized();
                if (face.Y < 0) face = -face;
                v.Add(p); v.Add(q); v.Add(r);
                if (kind == TileClass.Coast)
                {
                    n.Add(normals[ip]); n.Add(normals[iq]); n.Add(normals[ir]);
                }
                else { n.Add(face); n.Add(face); n.Add(face); }
            }
        }
        if (v.Count == 0) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }

    private static Vector3 FieldNormal(TerrainField field, Vector3 p)
    {
        const float e = 0.12f;
        var dx = field.Height(p.X + e, p.Z) - field.Height(p.X - e, p.Z);
        var dz = field.Height(p.X, p.Z + e) - field.Height(p.X, p.Z - e);
        return new Vector3(-dx, 2f * e, -dz).Normalized();
    }

    /// <summary>Vertex heights of a subdivided tile. An edge shared with a tile of another class is the straight line
    /// between the shared corners, so chunks and classes meet without cracks.</summary>
    private static void FillGrid(TerrainHeights heights, int x, int y, TileClass kind, int steps, Vector3[] grid)
    {
        float c00 = heights.Corner(x, y), c10 = heights.Corner(x + 1, y), c01 = heights.Corner(x, y + 1), c11 = heights.Corner(x + 1, y + 1);
        var straightW = steps > 1 && Classify(heights, x - 1, y) != kind;
        var straightE = steps > 1 && Classify(heights, x + 1, y) != kind;
        var straightN = steps > 1 && Classify(heights, x, y - 1) != kind;
        var straightS = steps > 1 && Classify(heights, x, y + 1) != kind;
        for (var j = 0; j <= steps; j++)
        for (var i = 0; i <= steps; i++)
        {
            var (fu, fw) = (i / (float)steps, j / (float)steps);
            var (px, pz) = (x + fu, y + fw);
            var line = Mathf.Lerp(Mathf.Lerp(c00, c10, fu), Mathf.Lerp(c01, c11, fu), fw);
            var corner = i % steps == 0 && j % steps == 0;
            var straight = corner || (i == 0 && straightW) || (i == steps && straightE) || (j == 0 && straightN) || (j == steps && straightS);
            var h = straight ? line
                : kind == TileClass.Rock ? TerrainField.RockBlocks(px, pz, line, heights.SurfaceAt)
                : heights.Field.Height(px, pz);
            grid[j * (steps + 1) + i] = new Vector3(px, h, pz);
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

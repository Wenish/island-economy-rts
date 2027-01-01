using Godot;
using IslandEconomyRTS.Simulation.World;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>All waterfalls of a map: where a river springs from a mountain (DD-017) and where it drops into the sea (DD-089). Both are the same
/// sheet of water (<c>waterfall.gdshader</c>), one mesh for the whole map. A mountain fall also gets the boulders it runs between and the churned
/// water at its foot. The spray in the air is <see cref="WaterfallMist"/>.</summary>
public static class WaterfallMeshes
{
    /// <summary>A waterfall. <paramref name="Foot"/>: middle of the place where it lands, on the surface of the water below. <paramref name="Out"/>: the
    /// way the water goes. <paramref name="Half"/>: half its width at the foot.</summary>
    public readonly record struct Fall(Vector3 Foot, Vector3 Out, float Half, float Drop, bool Sea, float Seed);

    /// <summary>Points across and down a sheet.</summary>
    private const int Columns = 8, Rows = 16;
    /// <summary>A little in front of the rock and the water below, and how far the middle of the sheet bulges.</summary>
    private const float Gap = 0.025f, Bulge = 0.045f;

    private sealed class Sheets
    {
        public readonly List<Vector3> At = new(), Normals = new();
        /// <summary>Place on the sheet in tiles: across from its middle, down from its lip (negative above it).</summary>
        public readonly List<Vector2> Place = new();
        /// <summary>x = share of the way down (0 at the lip), y = seed.</summary>
        public readonly List<Vector2> Way = new();
        /// <summary>r = distance from the middle (1 = edge), g = 1 for the churned water at the foot.</summary>
        public readonly List<Color> Kind = new();
        public readonly List<int> Index = new();

        /// <summary>Adds a grid of points, <paramref name="columns"/> + 1 in a row.</summary>
        public void Grid(int columns, int rows, Func<int, int, (Vector3 At, Vector2 Place, float Way, Color Kind)> point, float seed)
        {
            var first = At.Count;
            for (var j = 0; j <= rows; j++)
            for (var i = 0; i <= columns; i++)
            {
                var p = point(i, j);
                At.Add(p.At);
                Place.Add(p.Place);
                Way.Add(new Vector2(p.Way, seed));
                Kind.Add(p.Kind);
            }
            for (var j = 0; j <= rows; j++)
            for (var i = 0; i <= columns; i++)
            {
                Vector3 P(int u, int v) => At[first + Math.Clamp(v, 0, rows) * (columns + 1) + Math.Clamp(u, 0, columns)];
                var n = (P(i + 1, j) - P(i - 1, j)).Cross(P(i, j + 1) - P(i, j - 1)).Normalized();
                Normals.Add(n.Y < 0f ? -n : n);
            }
            for (var j = 0; j < rows; j++)
            for (var i = 0; i < columns; i++)
            {
                var a = first + j * (columns + 1) + i;
                Index.AddRange([a, a + 1, a + columns + 2, a, a + columns + 2, a + columns + 1]);
            }
        }

        public ArrayMesh ToMesh(Material material)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = At.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = Normals.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = Place.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV2] = Way.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = Kind.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = Index.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(0, material);
            return mesh;
        }
    }

    /// <summary>Water and boulders of all waterfalls, each null if there are none, and where they are.</summary>
    public static (ArrayMesh? Water, ArrayMesh? Rocks, List<Fall> Falls) Build(TerrainHeights heights, Material water)
    {
        var (sheets, rocks, falls) = (new Sheets(), new BuildingKit(1, 1, 0), new List<Fall>());
        var map = heights.Map;
        var flow = RiverFlow.For(map);
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (map.GetTerrain(x, y) != TerrainType.River) continue;
            var seed = TerrainHeights.Hash01(x, y, 61) * 50f;
            if (heights.SpringSide(x, y) is >= 0 and var side) falls.Add(Spring(sheets, rocks, heights, x, y, side, seed));
            for (var s = 0; s < RiverFlow.Sides.Length; s++)
            {
                var (dx, dz) = RiverFlow.Sides[s];
                if (!flow.To(map.Index(x, y), s) || !map.InBounds(x + dx, y + dz) || !TerrainInfo.IsWater(map.GetTerrain(x + dx, y + dz))) continue;
                if (Mouth(sheets, heights.Field, x, y, new Vector3(dx, 0, dz), seed) is { } fall) falls.Add(fall);
            }
        }
        return (sheets.At.Count == 0 ? null : sheets.ToMesh(water), rocks.M.VertexCount == 0 ? null : rocks.M.ToMesh(Materials.Painted), falls);
    }

    /// <summary>Water that rises between boulders on the edge of the mountain, runs to the lip and falls into the head of the river.
    /// <paramref name="side"/>: 0 N, 1 E, 2 S, 3 W, where the rock lies. In local coordinates that is -Z.</summary>
    private static Fall Spring(Sheets sheets, BuildingKit rocks, TerrainHeights heights, int x, int y, int side, float seed)
    {
        const float lipAt = -0.64f, source = -1.10f, lands = -0.20f, half = 0.33f;
        const int above = 4;
        var place = new Transform3D(new Basis(Vector3.Up, -side * Mathf.Pi / 2f), new Vector3(x + 0.5f, 0, y + 0.5f));
        float Rock(float u, float z)
        {
            var at = place * new Vector3(u, 0, z);
            return S.LandLevel + Mathf.Max(heights.Mountains.Rise(at.X, at.Z), 0f);
        }
        // The edge of the wall is a little different on every mountain.
        var lip = 0f;
        for (var z = lipAt - 0.16f; z <= lipAt + 0.01f; z += 0.04f) lip = Mathf.Max(lip, Rock(0f, z));
        lip = Mathf.Clamp(lip + Gap, S.LandLevel + 0.45f, S.LandLevel + 1.45f);
        var drop = lip - S.InlandWaterLevel;
        sheets.Grid(Columns, Rows + above, (i, j) =>
        {
            var s = i / (float)Columns * 2f - 1f;
            if (j < above)
            {
                // The stream above the lip lies on the rock.
                var back = 1f - j / (float)above;
                var z = Mathf.Lerp(lipAt, source, back);
                var wide = Mathf.Lerp(0.24f, 0.15f, back);
                var height = Mathf.Max(lip, Rock(0f, z) + Gap);
                return (place * new Vector3(s * wide, height, z), new Vector2(s * wide, z - lipAt), -back, new Color(Mathf.Abs(s), 0, 0));
            }
            // It leaves the lip level and falls faster and faster.
            var t = (j - above) / (float)Rows;
            var fallen = t * (0.35f + 0.65f * t);
            var width = Mathf.Lerp(0.24f, half, Mathf.Sqrt(t));
            var bulge = Bulge * (1f - s * s) * Mathf.Min(t * 4f, 1f);
            var at = new Vector3(s * width, Mathf.Lerp(lip, S.InlandWaterLevel + 0.012f, fallen), lipAt + (lands - lipAt) * Mathf.Sqrt(fallen) + bulge);
            return (place * at, new Vector2(s * width, fallen * drop), t, new Color(Mathf.Abs(s), 0, 0));
        }, seed);
        // Churned water where it lands, flat on the river. The banks cut it.
        sheets.Grid(4, 6, (i, j) =>
        {
            var (u, z) = (i / 4f * 1.1f - 0.55f, j / 6f * 1.25f - 0.15f);
            return (place * new Vector3(u, S.InlandWaterLevel + 0.014f, lands + z), new Vector2(u, z), 1f, new Color(0, 1, 0));
        }, seed);

        var number = x + y * 31;
        rocks.At(place, () =>
        {
            void Stone(float u, float h, float z, float rx, float ry, float rz, Paint colour, int salt) =>
                rocks.M.Stone(new Vector3(u, h, z), new Vector3(rx, ry, rz), colour, number + salt, 0.18f);
            // The stream comes out from under these.
            Stone(0.02f, lip + 0.06f, source - 0.05f, 0.25f, 0.20f, 0.17f, S.Boulder, 1);
            Stone(-0.24f, lip + 0.01f, source + 0.12f, 0.13f, 0.14f, 0.13f, S.Boulder.Lightened(0.05f), 2);
            foreach (var s in new[] { -1f, 1f })
            {
                // Pillars beside the lip and blocks at the foot of the fall.
                Stone(s * 0.40f, lip - 0.10f, lipAt - 0.02f, 0.15f, 0.21f, 0.17f, S.Boulder.Lightened(0.03f), 4 + (int)s);
                Stone(s * 0.45f, lip * 0.40f, -0.52f, 0.16f, lip * 0.44f, 0.18f, S.Boulder.Darkened(0.05f), 8 + (int)s);
                Stone(s * 0.43f, 0.12f, -0.24f, 0.13f, 0.20f, 0.14f, S.Boulder.Lightened(0.02f), 12 + (int)s);
            }
            // A wet block that parts the water, off the middle.
            var aside = (number & 1) == 0 ? 0.16f : -0.15f;
            Stone(aside, 0.05f, lands + 0.10f, 0.095f, 0.10f, 0.085f, S.Boulder.Darkened(0.14f), 20);
        });
        var outward = place.Basis * Vector3.Back;
        return new Fall(place * new Vector3(0, S.InlandWaterLevel, lands), outward, half, drop, false, seed);
    }

    /// <summary>The river drops over the edge of the island: the sheet lies on the surface of the fresh water (<see cref="TerrainField.InlandSurface(float, float)"/>)
    /// from the lip to the sea. Null if the water does not fall there.</summary>
    private static Fall? Mouth(Sheets sheets, TerrainField field, int x, int y, Vector3 outward, float seed)
    {
        const float half = 0.47f, step = 0.02f, lead = 0.16f;
        var across = new Vector3(outward.Z, 0, -outward.X);
        var middle = new Vector3(x + 0.5f, 0, y + 0.5f);
        Span<float> lips = stackalloc float[Columns + 1], feet = stackalloc float[Columns + 1];
        for (var i = 0; i <= Columns; i++)
        {
            (lips[i], feet[i]) = (float.NaN, float.NaN);
            var u = (i / (float)Columns * 2f - 1f) * half;
            for (var d = -0.5f; d < 1.2f; d += step)
            {
                var at = middle + across * u + outward * d;
                var level = field.InlandSurface(at.X, at.Z);
                if (float.IsNaN(lips[i]) && level < S.InlandWaterLevel - 0.02f) lips[i] = d;
                if (level > S.SeaLevel + 0.01f) continue;
                feet[i] = d;
                break;
            }
            if (float.IsNaN(lips[i]) || float.IsNaN(feet[i])) return null;
        }
        var (from, to) = (lips.ToArray(), feet.ToArray());
        var drop = S.InlandWaterLevel - S.SeaLevel;
        sheets.Grid(Columns, Rows, (i, j) =>
        {
            var s = i / (float)Columns * 2f - 1f;
            var d = Mathf.Lerp(from[i] - lead, to[i] + 0.04f, j / (float)Rows);
            var at = middle + across * (s * half) + outward * d;
            var level = Mathf.Max(field.InlandSurface(at.X, at.Z), S.SeaLevel);
            var t = Mathf.Clamp((S.InlandWaterLevel - level) / drop, 0f, 1f);
            var bulge = Bulge * (1f - s * s) * Mathf.Min(t * 4f, 1f);
            at += outward * bulge + Vector3.Up * (level + Gap * Mathf.Lerp(0.5f, 1.4f, t) + bulge * 0.5f);
            var down = d < from[i] ? d - from[i] : t * drop;
            return (at, new Vector2(s * half, down), d < from[i] ? (d - from[i]) / lead : t, new Color(Mathf.Abs(s), 0, 0));
        }, seed);
        var foot = middle + outward * to[Columns / 2] + Vector3.Up * S.SeaLevel;
        return new Fall(foot, outward, half, drop, true, seed);
    }
}

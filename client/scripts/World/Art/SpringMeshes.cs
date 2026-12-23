using Godot;
using IslandEconomyRTS.Simulation.World;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Waterfalls where rivers spring from a mountain (DD-017): falling water between boulders with foam at the
/// foot. One mesh for the whole map.</summary>
public static class SpringMeshes
{
    public static ArrayMesh? Build(TerrainHeights heights)
    {
        var b = new BuildingKit(1, 1, 0);
        var map = heights.Map;
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            if (map.GetTerrain(x, y) != TerrainType.River) continue;
            var side = heights.SpringSide(x, y);
            if (side < 0) continue;
            // Side 0 N, 1 E, 2 S, 3 W: turn so that the rock lies at local -Z.
            b.At(new Vector3(x + 0.5f, 0, y + 0.5f), -side * Mathf.Pi / 2f, () => Fall(b, x + y * 31));
        }
        return b.M.VertexCount == 0 ? null : b.M.ToMesh(Materials.Painted);
    }

    private static void Fall(BuildingKit b, int seed)
    {
        const float top = S.LandLevel + 0.90f;
        const int steps = 6;
        Vector3 P(float t, float s)
        {
            // Leaves the lip horizontally, then drops.
            var z = -0.66f + 0.44f * Mathf.Sqrt(t);
            var y = Mathf.Lerp(top, 0.0f, t * t * 0.55f + t * 0.45f);
            return new Vector3(s * (0.17f + 0.07f * t), y, z);
        }
        var paint = new Paint(S.River, Surface.Waterfall);
        for (var i = 0; i < steps; i++)
        {
            float a = i / (float)steps, c = (i + 1) / (float)steps;
            b.M.QuadFacing(P(a, -1), P(a, 1), P(c, 1), P(c, -1), paint, Vector3.Back);
        }
        // Rock lip and side walls.
        b.M.Stone(new Vector3(0, top - 0.16f, -0.80f), new Vector3(0.34f, 0.20f, 0.22f), S.Boulder, seed);
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Stone(new Vector3(s * 0.36f, 0.58f, -0.50f), new Vector3(0.21f, 0.80f, 0.25f), S.Boulder.Darkened(0.04f), seed + (int)s + 3, 0.18f);
            b.M.Stone(new Vector3(s * 0.38f, 0.26f, -0.20f), new Vector3(0.18f, 0.40f, 0.19f), S.Boulder.Lightened(0.04f), seed + (int)s + 7);
        }
        // Foam where it lands.
        for (var i = 0; i < 6; i++)
        {
            var at = new Vector3((i - 2.5f) * 0.085f, 0.015f, -0.18f + 0.05f * (i % 2));
            b.M.Lump(at, new Vector3(0.075f, 0.050f, 0.065f), S.Foam, 0, 0.15f, seed + i);
        }
    }
}

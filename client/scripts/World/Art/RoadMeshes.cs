using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Built road pieces, one tile each, deck or slab top at y = 0. They fill the tile to its edge, so
/// neighbours join without gaps.</summary>
public static class RoadMeshes
{
    private static ArrayMesh? _quay, _bridge, _pavedBridge, _plazaBridge;
    private static readonly ArrayMesh?[] Plazas = new ArrayMesh?[3];

    /// <summary>Timber walkway on piles.</summary>
    public static ArrayMesh Quay => _quay ??= Build(k =>
    {
        Planks(k, 7, 1.0f, 0.045f);
        foreach (var z in new[] { -0.36f, 0.36f }) k.Box(new Vector3(0, -0.11f, z), new Vector3(1f, 0.07f, 0.08f), S.WoodDark);
        foreach (var x in new[] { -0.44f, 0.44f })
        foreach (var z in new[] { -0.44f, 0.44f }) k.Cylinder(new Vector3(x, -S.HarbourDepth, z), 0.045f, S.HarbourDepth + 0.01f, S.WoodDark, 6);
    });

    /// <summary>Bridge deck along X with a post-and-rail fence on both sides.</summary>
    public static ArrayMesh Bridge => _bridge ??= Build(k =>
    {
        Planks(k, 7, 0.92f, 0.05f);
        foreach (var z in new[] { -0.32f, 0.32f }) k.Box(new Vector3(0, -0.17f, z), new Vector3(1.04f, 0.12f, 0.11f), S.WoodDark);
        foreach (var z in new[] { -0.43f, 0.43f })
        {
            foreach (var x in new[] { -0.46f, 0f, 0.46f }) k.Box(new Vector3(x, -0.12f, z), new Vector3(0.060f, 0.38f, 0.060f), S.Wood);
            k.Box(new Vector3(0, 0.20f, z), new Vector3(1.0f, 0.040f, 0.050f), S.WoodLight);
            k.Box(new Vector3(0, 0.10f, z), new Vector3(1.0f, 0.028f, 0.030f), S.WoodLight.Darkened(0.08f));
        }
        foreach (var x in new[] { -0.40f, 0.40f }) k.Box(new Vector3(x, -0.86f, 0), new Vector3(0.10f, 0.70f, 0.70f), S.StoneDark);
    });

    /// <summary>DD-093 stone bridge along X with a cobbled deck, for paved roads.</summary>
    public static ArrayMesh PavedBridge => _pavedBridge ??= Build(k => StoneBridge(k, false));

    /// <summary>DD-093 stone bridge along X with a flagstone deck, for plazas.</summary>
    public static ArrayMesh PlazaBridge => _plazaBridge ??= Build(k => StoneBridge(k, true));

    /// <summary>One low arch over the river, a deck and a solid parapet with cap stones on both sides.</summary>
    private static void StoneBridge(MeshKit k, bool flagstones)
    {
        const float side = 0.46f, spring = -0.62f, span = 0.36f;
        const int steps = 8;
        k.Box(new Vector3(0, -0.10f, 0), new Vector3(1f, 0.10f, 2 * side), S.StoneDark, flagstones ? S.StoneDark.On(Surface.Plain).Lightened(0.10f) : S.Cobble);
        if (flagstones)
            for (var x = 0; x < 3; x++)
            for (var z = 0; z < 2; z++)
                k.Box(new Vector3((x - 1) / 3f, 0, (z - 0.5f) * 0.38f), new Vector3(0.305f, 0.010f, 0.352f),
                    ((x + z) % 2 == 0 ? S.StoneLight : S.Stone).On(Surface.Plain).Darkened(0.05f * TerrainHeights.Hash01(x, z, 4)));
        foreach (var x in new[] { -0.43f, 0.43f }) k.Box(new Vector3(x, -0.86f, 0), new Vector3(0.14f, 0.78f, 2 * side), S.Stone);
        // Arch: spandrel walls on both sides and the vault between them.
        for (var i = 0; i < steps; i++)
        {
            float x0 = -span + 2 * span * i / steps, x1 = -span + 2 * span * (i + 1) / steps;
            float y0 = Arch(x0), y1 = Arch(x1);
            foreach (var z in new[] { -side, side })
                k.QuadFacing(new Vector3(x0, y0, z), new Vector3(x1, y1, z), new Vector3(x1, -0.08f, z), new Vector3(x0, -0.08f, z), S.Stone, new Vector3(0, 0, z));
            k.QuadFacing(new Vector3(x0, y0, -side), new Vector3(x1, y1, -side), new Vector3(x1, y1, side), new Vector3(x0, y0, side), S.StoneDark, Vector3.Down);
        }
        foreach (var z in new[] { -0.44f, 0.44f })
        {
            k.Box(new Vector3(0, -0.02f, z), new Vector3(1f, 0.17f, 0.09f), S.Stone);
            k.Box(new Vector3(0, 0.15f, z), new Vector3(1f, 0.035f, 0.12f), S.StoneLight);
        }

        static float Arch(float x) => spring + 0.46f * Mathf.Sqrt(Mathf.Max(0f, 1f - x * x / (span * span)));
    }

    /// <summary>Plaza surfaces: 0 = cobbles, 1 = large flagstones, 2 = flagstones with a terracotta rosette.</summary>
    public static ArrayMesh Plaza(int kind) => Plazas[kind] ??= Build(k =>
    {
        k.Box(new Vector3(0, -0.10f, 0), new Vector3(1f, 0.10f, 1f), S.StoneDark, kind == 0 ? S.Cobble : S.StoneDark.On(Surface.Plain).Lightened(0.10f));
        if (kind == 0) return;
        const int n = 3;
        const float gap = 0.028f;
        const float s = 1f / n - gap;
        for (var x = 0; x < n; x++)
        for (var z = 0; z < n; z++)
        {
            var paint = ((x + z) % 2 == 0 ? S.StoneLight : S.Stone).On(Surface.Plain).Darkened(0.05f * TerrainHeights.Hash01(x, z, kind));
            k.Box(new Vector3((x - 1) / (float)n, 0, (z - 1) / (float)n), new Vector3(s, 0.010f, s), paint);
        }
        if (kind != 2) return;
        k.Cylinder(new Vector3(0, 0.008f, 0), 0.24f, 0.010f, S.RoofOrange.On(Surface.Plain), 8);
        k.Cylinder(new Vector3(0, 0.014f, 0), 0.15f, 0.010f, S.StoneLight.On(Surface.Plain), 8);
        k.Cylinder(new Vector3(0, 0.020f, 0), 0.07f, 0.010f, S.RoofTile.On(Surface.Plain), 8);
    });

    private static void Planks(MeshKit k, int count, float width, float thickness)
    {
        for (var i = 0; i < count; i++)
            k.Box(new Vector3((i + 0.5f) / count - 0.5f, -thickness, 0), new Vector3(1f / count - 0.012f, thickness, width - 0.03f * TerrainHeights.Hash01(i, 1, 9)), S.WoodLight.Darkened(0.16f * TerrainHeights.Hash01(i, 2, 9)));
    }

    private static ArrayMesh Build(Action<MeshKit> build)
    {
        var k = new MeshKit();
        build(k);
        return k.ToMesh(Materials.Painted);
    }
}

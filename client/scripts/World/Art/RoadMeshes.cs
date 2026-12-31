using Godot;
using IslandEconomyRTS.Simulation.State;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Built road pieces, one tile each, deck or slab top at y = 0. They fill the tile to its edge, so
/// neighbours join without gaps.</summary>
public static class RoadMeshes
{
    private static ArrayMesh? _quayTop, _quayWall, _quaySide, _timberTop, _timberWall;

    /// <summary>DD-095 stone quay: paving of large grey flagstones at island level. The pattern repeats per tile, so a row
    /// of quays reads as one promenade.</summary>
    public static ArrayMesh QuayTop => _quayTop ??= Build(k => Flagstones(k, -0.5f, 0.5f, -0.5f, 0.5f));

    /// <summary>DD-095 quay wall for one open side. Faces +Z at the tile edge; the pattern has a period of one tile, so walls
    /// of neighbouring quays join without a seam.</summary>
    public static ArrayMesh QuayWall => _quayWall ??= Build(k => QuayFace(k, -0.5f, 0.5f, WallFace));

    /// <summary>DD-160 side of a quay towards a harbour building with a stone quay of its own: the same masonry without a coping, so
    /// the paving runs on to the coping of the building.</summary>
    public static ArrayMesh QuaySide => _quaySide ??= Build(k => QuayFace(k, -0.5f, 0.5f, 0.5f - Apart, coping: false));

    /// <summary>DD-159 timber deck below palisades and wooden gates at the shore.</summary>
    public static ArrayMesh TimberTop => _timberTop ??= Build(k =>
    {
        k.Box(new Vector3(0, -0.12f, 0), new Vector3(1f - 2f * Apart, 0.08f, 1f - 2f * Apart), S.WoodDark);
        Planks(k, 7, 1f, 0.05f);
    });

    /// <summary>DD-159 timber piling for one open side, the wooden counterpart of <see cref="QuayWall"/>: the stakes of the palisade go on
    /// down to the sea floor, dark where the water reaches them, tied by two walings. Seven piles per tile, so neighbours join
    /// without a seam and two sides share the pile in their corner.</summary>
    public static ArrayMesh TimberWall => _timberWall ??= Build(k =>
    {
        const float r = 1f / 14f, line = 0.5f - r;
        var wet = -S.HarbourWater + 0.26f;
        k.Box(new Vector3(0, -S.HarbourDepth, line - r), new Vector3(1f - 2f * Apart, S.HarbourDepth - 0.05f, 0.06f), S.WoodDark.Darkened(0.25f));
        for (var i = -3; i <= 3; i++)
        {
            var tone = 0.10f * TerrainHeights.Hash01(Mathf.Abs(i), 6, 71);
            k.Cylinder(new Vector3(i * 2f * r, -S.HarbourDepth, line), r, S.HarbourDepth + wet, S.WoodDark.Darkened(0.18f + tone), 8);
            k.Cylinder(new Vector3(i * 2f * r, wet, line), r, -wet - 0.06f, S.Wood.Darkened(tone), 8);
        }
        // Walings hold the piles, the upper one closes the deck.
        k.Box(new Vector3(0, -0.075f, 0.470f), new Vector3(1f, 0.085f, 0.085f), S.WoodLight.Darkened(0.10f), S.WoodLight);
        k.Box(new Vector3(0, -0.56f, 0.492f), new Vector3(1f, 0.075f, 0.045f), S.WoodDark.Lightened(0.06f));
        foreach (var x in new[] { -2f, 2f }) k.Box(new Vector3(x * 2f * r, -0.545f, 0.517f), new Vector3(0.030f, 0.045f, 0.012f), S.Iron.On(Surface.Plain));
    });

    /// <summary>Courses of the quay wall above the water line, how far its face stands out of the tile edge, the coping and
    /// how far it overhangs the face.</summary>
    public const float WallFace = 0.505f;
    private const float Course = 0.15f, WallThick = 0.14f, Coping = 0.075f;
    public const float CopingLip = 0.022f;
    /// <summary>Step between surfaces that would otherwise lie in one plane and flicker.</summary>
    public const float Apart = 0.003f;

    /// <summary>DD-095 quay paving from <paramref name="x0"/> to <paramref name="x1"/> and <paramref name="z0"/> to
    /// <paramref name="z1"/>, top at y = 0: a slab with large grey flagstones, three per tile. The stones follow the tile
    /// grid (borders at <paramref name="edgeX"/> + n and <paramref name="edgeZ"/> + n), so quay roads and harbour buildings
    /// share one pattern.</summary>
    public static void Flagstones(MeshKit k, float x0, float x1, float z0, float z1, float edgeX = -0.5f, float edgeZ = -0.5f)
    {
        k.Box(new Vector3((x0 + x1) / 2f, -0.12f, (z0 + z1) / 2f), new Vector3(x1 - x0, 0.12f, z1 - z0), S.StoneDark, S.StoneDark.On(Surface.Plain).Lightened(0.06f));
        const int n = 3;
        const float size = 1f / n, gap = 0.026f;
        for (var i = Mathf.FloorToInt((x0 - edgeX) / size + 1e-3f); edgeX + i * size < x1 - 1e-3f; i++)
        for (var j = Mathf.FloorToInt((z0 - edgeZ) / size + 1e-3f); edgeZ + j * size < z1 - 1e-3f; j++)
        {
            float a0 = Mathf.Max(edgeX + i * size, x0) + gap / 2f, a1 = Mathf.Min(edgeX + (i + 1) * size, x1) - gap / 2f;
            float c0 = Mathf.Max(edgeZ + j * size, z0) + gap / 2f, c1 = Mathf.Min(edgeZ + (j + 1) * size, z1) - gap / 2f;
            if (a1 - a0 < 0.03f || c1 - c0 < 0.03f) continue;
            int x = ((i % n) + n) % n, z = ((j % n) + n) % n;
            var shade = TerrainHeights.Hash01(x, z, 31);
            var paint = S.Stone.Lerp(S.StoneLight.Color, 0.25f + 0.45f * shade).On(Surface.Plain).Darkened(0.06f * TerrainHeights.Hash01(x, z, 32));
            k.Box(new Vector3((a0 + a1) / 2f, 0, (c0 + c1) / 2f), new Vector3(a1 - a0, 0.010f, c1 - c0), paint);
        }
    }

    /// <summary>DD-095 quay wall from <paramref name="x0"/> to <paramref name="x1"/>, facing +Z at z = <paramref name="face"/>:
    /// ashlar courses from the paving (y = 0) straight down to the sea floor, a light coping on top and a dark wet band at
    /// the water line. Blocks follow the tile grid (borders at <paramref name="edge"/> + n). <paramref name="ends"/> lengthens
    /// the coping at both ends, so two walls meet at a corner without a notch. A wall whose top stands <paramref name="lift"/>
    /// above island level still ends at the water line and the sea floor. <paramref name="endRight"/> is the length at x1 where
    /// it differs from the one at x0.</summary>
    public static void QuayFace(MeshKit k, float x0, float x1, float face, float edge = -0.5f, float ends = 0f, float lift = 0f, float? endRight = null, bool coping = true)
    {
        var water = -S.HarbourWater - lift;
        var mid = (x0 + x1) / 2f;
        // Core of the wall, mortar between the blocks; below the water only this. Its ends lie behind the ends of the blocks.
        k.Box(new Vector3(mid, -S.HarbourDepth - lift, face - WallThick / 2f), new Vector3(x1 - x0 - 2f * Apart, S.HarbourDepth + lift - Coping, WallThick), S.StoneDark.On(Surface.Plain).Darkened(0.35f));
        var row = 0;
        for (var top = -Coping - 0.004f; top > water - 0.20f; top -= Course, row++)
        {
            const float joint = 0.016f;
            var height = Course - joint;
            var wet = Mathf.Clamp((water + 0.42f - (top - height)) / 0.42f, 0f, 1f);
            // Rows of three blocks and rows of four shifted by half a block, so joints never line up. In the shifted rows the
            // tile edge runs through a block, which the neighbour completes.
            ReadOnlySpan<float> cuts = row % 2 == 0 ? [-0.5f, -1f / 6f, 1f / 6f, 0.5f] : [-0.5f, -0.375f, -0.125f, 0.125f, 0.375f, 0.5f];
            for (var t = Mathf.FloorToInt(x0 - edge + 1e-3f); edge + t < x1 - 1e-3f; t++)
            {
                var centre = edge + t + 0.5f;
                for (var i = 0; i + 1 < cuts.Length; i++)
                {
                    var b0 = Mathf.Max(centre + cuts[i] + (row % 2 == 1 && i == 0 ? 0f : joint / 2f), x0);
                    var b1 = Mathf.Min(centre + cuts[i + 1] - (row % 2 == 1 && i + 2 == cuts.Length ? 0f : joint / 2f), x1);
                    if (b1 - b0 < 0.02f) continue;
                    var id = row % 2 == 1 && i + 2 == cuts.Length ? 0 : i; // both halves of a block across the edge alike
                    var shade = TerrainHeights.Hash01(row, id, 41);
                    var paint = S.Stone.Lerp(S.StoneDark.Color, 0.30f + 0.55f * shade).On(Surface.Plain)
                        .Darkened(0.06f * TerrainHeights.Hash01(row, id, 42) + 0.30f * wet);
                    var proud = 0.006f + 0.008f * TerrainHeights.Hash01(row, id, 43);
                    k.Box(new Vector3((b0 + b1) / 2f, top - height, face - 0.05f + proud / 2f), new Vector3(b1 - b0, height, 0.10f + proud), paint);
                }
            }
        }
        if (!coping) return;
        // Coping: lighter cap stones flush with the paving, standing a little out over the face.
        const float depth = 0.17f;
        var (c0, c1) = (x0 - ends, x1 + (endRight ?? ends));
        k.Box(new Vector3((c0 + c1) / 2f, -Coping, face + CopingLip - depth / 2f), new Vector3(c1 - c0, Coping + 0.012f, depth), S.StoneLight.On(Surface.Plain).Darkened(0.04f), S.StoneLight.On(Surface.Plain));
        for (var i = Mathf.FloorToInt((x0 - edge) * 4f) + 1; edge + i / 4f < x1 - 0.02f; i++)
            if (edge + i / 4f > x0 + 0.02f)
                k.Box(new Vector3(edge + i / 4f, -Coping - 0.001f, face + CopingLip + 0.0005f), new Vector3(0.010f, Coping + 0.004f, 0.002f), S.StoneDark.On(Surface.Plain));
    }

    /// <summary>One mesh per deck and pair of exposed sides, in local coordinates along X.</summary>
    public static ArrayMesh Bridge(RoadKind kind, bool left, bool right) => Build(k =>
    {
        if (kind == RoadKind.Bridge) WoodenBridge(k);
        else StoneBridge(k, kind == RoadKind.PlazaBridge);
        if (left) Railing(k, -1f);
        if (right) Railing(k, 1f);

        void Railing(MeshKit kit, float side)
        {
            if (kind == RoadKind.Bridge) Rail(kit, side * 0.43f);
            else Parapet(kit, side * 0.44f);
        }
    });

    private static void WoodenBridge(MeshKit k)
    {
        Planks(k, 7, 1f, 0.05f);
        foreach (var z in new[] { -0.32f, 0.32f }) k.Box(new Vector3(0, -0.17f, z), new Vector3(1.04f, 0.12f, 0.11f), S.WoodDark);
        foreach (var x in new[] { -1f, 1f }) Abutment(k, x, 1f, 0.29f);
    }

    private static void Rail(MeshKit k, float z)
    {
        foreach (var x in new[] { -0.46f, 0f, 0.46f }) k.Box(new Vector3(x, -0.12f, z), new Vector3(0.060f, 0.38f, 0.060f), S.Wood);
        k.Box(new Vector3(0, 0.20f, z), new Vector3(1.0f, 0.040f, 0.050f), S.WoodLight);
        k.Box(new Vector3(0, 0.10f, z), new Vector3(1.0f, 0.028f, 0.030f), S.WoodLight.Darkened(0.08f));
    }

    /// <summary>How far abutments reach below the deck: under the river bed, also where it falls towards the sea.</summary>
    private const float AbutmentDepth = 1.45f;

    /// <summary>DD-096 abutment at the end <paramref name="side"/> (-1 or 1) of a bridge along X, from |x| = <paramref name="inner"/> to the tile edge: masonry from just below the deck
    /// to under the river bed, flush with the tile edge, so the land at island level meets the deck without a gap and the steep
    /// bank behind it is hidden.</summary>
    private static void Abutment(MeshKit k, float side, float width, float inner)
    {
        const float top = -0.05f;
        var x = side * (0.5f + inner) / 2f;
        k.Box(new Vector3(x, -AbutmentDepth, 0), new Vector3(0.5f - inner, AbutmentDepth + top, width), S.StoneDark.On(Surface.Plain).Darkened(0.10f));
        // Courses on the face towards the river, lighter above the water.
        for (var row = 0; row < 5; row++)
        {
            var y = top - 0.03f - row * 0.14f;
            var paint = S.Stone.Lerp(S.StoneDark.Color, 0.35f + 0.4f * TerrainHeights.Hash01(row, 3, 44)).On(Surface.Plain).Darkened(0.05f * row);
            k.Box(new Vector3(side * (inner + 0.005f), y - 0.12f, 0), new Vector3(0.02f, 0.12f, width - 0.02f), paint);
        }
    }

    /// <summary>One low arch over the river, a deck and a solid parapet with cap stones on both sides.</summary>
    private static void StoneBridge(MeshKit k, bool flagstones)
    {
        const float side = 0.5f, spring = -0.62f, span = 0.36f;
        const int steps = 8;
        k.Box(new Vector3(0, -0.10f, 0), new Vector3(1f, 0.10f, 2 * side), S.StoneDark, flagstones ? S.StoneLight.On(Surface.Flagstones) : S.Cobble);
        foreach (var x in new[] { -1f, 1f }) Abutment(k, x, 2 * side, span);
        // Arch: spandrel walls on both sides and the vault between them.
        for (var i = 0; i < steps; i++)
        {
            float x0 = -span + 2 * span * i / steps, x1 = -span + 2 * span * (i + 1) / steps;
            float y0 = Arch(x0), y1 = Arch(x1);
            foreach (var z in new[] { -side, side })
                k.QuadFacing(new Vector3(x0, y0, z), new Vector3(x1, y1, z), new Vector3(x1, -0.08f, z), new Vector3(x0, -0.08f, z), S.Stone, new Vector3(0, 0, z));
            k.QuadFacing(new Vector3(x0, y0, -side), new Vector3(x1, y1, -side), new Vector3(x1, y1, side), new Vector3(x0, y0, side), S.StoneDark, Vector3.Down);
        }
        static float Arch(float x) => spring + 0.46f * Mathf.Sqrt(Mathf.Max(0f, 1f - x * x / (span * span)));
    }

    private static void Parapet(MeshKit k, float z)
    {
        k.Box(new Vector3(0, -0.02f, z), new Vector3(1f, 0.17f, 0.09f), S.Stone);
        k.Box(new Vector3(0, 0.15f, z), new Vector3(1f, 0.035f, 0.12f), S.StoneLight);
    }

    private static void Planks(MeshKit k, int count, float width, float thickness)
    {
        for (var i = 0; i < count; i++)
            k.Box(new Vector3((i + 0.5f) / count - 0.5f, -thickness, 0), new Vector3(1f / count - 0.012f, thickness, width), S.WoodLight.Darkened(0.16f * TerrainHeights.Hash01(i, 2, 9)));
    }

    private static ArrayMesh Build(Action<MeshKit> build)
    {
        var k = new MeshKit();
        build(k);
        return k.ToMesh(Materials.Painted);
    }
}

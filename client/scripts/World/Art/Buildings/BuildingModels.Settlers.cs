using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Settlers: half-timbered houses on a base of field stones, steep brown shingle roofs, flower garden.</summary>
public static partial class BuildingModels
{
    private static readonly Paint SettlerRoof = S.RoofShingle.Darkened(0.08f);

    private static void SettlerResidence(BuildingKit b) => Look(b, SettlerCrossGable, SettlerGableHouse, SettlerCorner, SettlerPorch, SettlerCatslide);

    /// <summary>Wide house with a large gable in the middle.</summary>
    private static void SettlerCrossGable(BuildingKit b)
    {
        var h = b.AddTimberHouse(new Vector3(0, 0, -0.30f), 1.52f, 0.90f, 0.70f, 0.66f, SettlerRoof);
        var front = b.AddTimberHouse(new Vector3(0, 0, 0.05f), 0.70f, 0.56f, 0.78f, 0.56f, SettlerRoof, false);
        b.On(front, Side.Front, () =>
        {
            b.Door(0, 0.21f, 0.40f, S.ShutterGreen);
            b.Window(0, 0.80f, 0.20f, 0.22f, S.ShutterGreen, null, true);
        });
        b.On(h, Side.Front, () => { foreach (var x in new[] { -0.54f, 0.54f }) b.Window(x, 0.36f, 0.19f, 0.21f, S.ShutterGreen, null, true); });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(2, 0.78f, 0.36f, 0.17f, 0.21f, S.ShutterGreen); b.Window(0, 0.84f, 0.16f, 0.19f); });
        b.On(h, Side.Back, () => b.Windows(4, 1.44f, 0.36f, 0.17f, 0.21f));
        b.Chimney(h, -0.52f, -0.14f, 0.14f);
        SettlerGarden(b, 0.94f, 0.18f);
        b.Bush(-0.62f, 0.52f, 0.95f);
        b.Bush(0.60f, 0.54f, 0.85f, S.LeafSun);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.18f, 0.92f), 0.17f);
    }

    /// <summary>Tall gable to the street, the upper floor juts out over a stone ground floor.</summary>
    private static void SettlerGableHouse(BuildingKit b)
    {
        var at = new Vector3(-0.22f, 0, -0.18f);
        const float sx = 1.02f, sz = 1.22f;
        b.Walls(at, sx, sz, 0.42f, S.Stone);
        b.Jetty(at + new Vector3(0, 0.42f, 0), sx, sz, 0.40f, S.Timbered, 0.05f);
        b.GableRoof(at + new Vector3(0, 0.82f, 0), sx + 0.10f, sz + 0.10f, 0.70f, SettlerRoof, S.Timbered, false);
        var h = new BuildingKit.House(at, sx + 0.10f, sz + 0.10f, 0.82f, 0.70f, false, SettlerRoof);
        b.On(at, sx, sz, Side.Front, () =>
        {
            b.Door(0.22f, 0.21f, 0.34f, S.ShutterRed);
            b.Window(-0.20f, 0.17f, 0.22f, 0.18f);
        });
        b.On(h, Side.Front, () =>
        {
            b.Windows(2, 0.86f, 0.53f, 0.18f, 0.21f, S.ShutterRed, null, true);
            b.Window(0, 1.00f, 0.17f, 0.20f);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
        {
            b.On(at, sx, sz, side, () => b.Windows(2, 0.9f, 0.17f, 0.17f, 0.17f));
            b.On(h, side, () => b.Windows(3, 1.16f, 0.53f, 0.17f, 0.21f, S.ShutterRed));
        }
        b.On(h, Side.Back, () => { b.Windows(2, 0.8f, 0.53f, 0.17f, 0.21f); b.Window(0, 1.00f, 0.16f, 0.19f); });
        b.Chimney(h, 0.28f, 0.20f, 0.13f);
        SettlerGarden(b, 0.94f, -0.70f);
        b.Fence(new Vector2(0.94f, 0.92f), new Vector2(0.42f, 0.92f), 0.17f);
        b.Tree(0.68f, -0.62f, 0.80f, S.LeafSun);
        b.FlowerBed(0.68f, 0.22f, 0.30f, 0.66f);
        b.Bush(0.70f, 0.74f, 0.8f);
        b.Bush(-0.80f, 0.74f, 0.75f, S.LeafSun);
    }

    /// <summary>L-shaped house around a small front garden.</summary>
    private static void SettlerCorner(BuildingKit b)
    {
        var h = b.AddTimberHouse(new Vector3(0, 0, -0.44f), 1.58f, 0.78f, 0.70f, 0.62f, SettlerRoof);
        var wing = b.AddTimberHouse(new Vector3(-0.44f, 0, 0.14f), 0.74f, 1.02f, 0.70f, 0.60f, SettlerRoof, false);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.14f, 0.21f, 0.40f, S.ShutterBlue);
            b.Window(0.54f, 0.36f, 0.20f, 0.21f, S.ShutterBlue, null, true);
        });
        b.On(wing, Side.Front, () =>
        {
            b.Window(0, 0.36f, 0.24f, 0.21f, S.ShutterBlue, null, true);
            b.Window(0, 0.82f, 0.17f, 0.20f);
        });
        b.On(wing, Side.Right, () => b.Window(-0.26f, 0.36f, 0.18f, 0.21f));
        b.On(wing, Side.Left, () => b.Windows(3, 0.96f, 0.36f, 0.17f, 0.21f, S.ShutterBlue));
        b.On(h, Side.Right, () => { b.Window(0, 0.36f, 0.19f, 0.21f, S.ShutterBlue); b.Window(0, 0.82f, 0.16f, 0.19f); });
        b.On(h, Side.Left, () => b.Window(0, 0.82f, 0.16f, 0.19f));
        b.On(h, Side.Back, () => b.Windows(4, 1.44f, 0.36f, 0.17f, 0.21f));
        b.Chimney(h, 0.46f, -0.14f, 0.15f);
        SettlerGarden(b, 0.94f, -0.02f);
        b.Fence(new Vector2(0.94f, 0.92f), new Vector2(0.36f, 0.92f), 0.17f);
        b.FlowerBed(0.70f, 0.44f, 0.30f, 0.60f);
        b.Barrel(0.08f, 0.10f, 0.95f);
        b.Bush(0.12f, 0.80f, 0.75f, S.LeafSun);
        b.Bush(-0.44f, 0.80f, 0.8f);
    }

    /// <summary>Wide house with a timber porch along the front.</summary>
    private static void SettlerPorch(BuildingKit b)
    {
        var h = b.AddTimberHouse(new Vector3(0, 0, -0.34f), 1.46f, 0.96f, 0.72f, 0.70f, SettlerRoof);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.26f, 0.21f, 0.42f, S.Door);
            b.Window(0.06f, 0.34f, 0.19f, 0.21f, S.WoodDark);
            b.Window(0.46f, 0.34f, 0.19f, 0.21f, S.WoodDark);
        });
        // Porch: boards, four posts with braces, flower boxes on the rail.
        b.M.Box(new Vector3(0, -BuildingKit.Sink, 0.32f), new Vector3(1.40f, 0.09f + BuildingKit.Sink, 0.36f), S.Stone, S.Wood);
        foreach (var x in new[] { -0.66f, -0.06f, 0.30f, 0.66f })
        {
            b.M.Box(new Vector3(x, 0.05f, 0.46f), new Vector3(0.05f, 0.50f, 0.05f), S.TimberFrame);
            b.Strut(new Vector3(x, 0.40f, 0.46f), new Vector3(x + (x < 0.5f ? 0.13f : -0.13f), 0.54f, 0.46f), 0.032f, S.TimberFrame);
        }
        b.M.Box(new Vector3(0, 0.53f, 0.46f), new Vector3(1.42f, 0.05f, 0.05f), S.TimberFrame);
        b.M.Box(new Vector3(0.30f, 0.25f, 0.46f), new Vector3(0.72f, 0.03f, 0.03f), S.TimberFrame);
        b.At(new Vector3(0, 0, 0.47f), 0, () => { b.FlowerBox(0.12f, 0.28f, 0.28f); b.FlowerBox(0.48f, 0.28f, 0.28f); });
        b.LeanRoof(new Vector3(0, 0.56f, 0.33f), 1.54f, 0.44f, 0.20f, SettlerRoof.Lightened(0.05f));
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(2, 0.84f, 0.36f, 0.17f, 0.21f, S.WoodDark); b.Window(0, 0.86f, 0.17f, 0.20f, S.WoodDark); });
        b.On(h, Side.Back, () => b.Windows(4, 1.36f, 0.36f, 0.17f, 0.21f));
        b.Dormer(h, Side.Front, 0.34f, 0.27f, 0.42f, S.Plaster);
        b.Dormer(h, Side.Front, -0.34f, 0.27f, 0.42f, S.Plaster);
        b.Chimney(h, 0.48f, -0.20f, 0.13f);
        b.Fence(new Vector2(0.94f, 0.92f), new Vector2(0.06f, 0.92f), 0.17f);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.50f, 0.92f), 0.17f);
        b.Bush(0.72f, 0.72f, 0.9f);
        b.Bush(0.36f, 0.72f, 0.7f, S.LeafSun);
        b.Bush(-0.76f, 0.72f, 0.8f, S.LeafSun);
    }

    /// <summary>Gable house whose roof runs down over a low annexe.</summary>
    private static void SettlerCatslide(BuildingKit b)
    {
        var h = b.AddTimberHouse(new Vector3(-0.30f, 0, -0.24f), 0.98f, 1.16f, 0.74f, 0.72f, SettlerRoof, false);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.20f, 0.21f, 0.40f, S.ShutterGreen);
            b.Window(-0.22f, 0.36f, 0.20f, 0.21f, S.ShutterGreen, null, true);
            b.Window(0, 0.86f, 0.19f, 0.22f, S.ShutterGreen);
        });
        b.On(h, Side.Left, () => b.Windows(3, 1.04f, 0.36f, 0.17f, 0.21f, S.ShutterGreen));
        b.On(h, Side.Back, () => { b.Windows(2, 0.8f, 0.36f, 0.17f, 0.21f); b.Window(0, 0.86f, 0.17f, 0.20f); });
        var shed = new Vector3(0.46f, 0, -0.30f);
        b.Walls(shed, 0.58f, 0.96f, 0.36f, S.Stone);
        b.M.Box(shed + new Vector3(-0.14f, 0.34f, 0), new Vector3(0.30f, 0.20f, 0.94f), S.Stone);
        b.At(new Vector3(0.44f, 0.31f, -0.30f), Mathf.Pi / 2f, () => b.LeanRoof(Vector3.Zero, 1.08f, 0.74f, 0.52f, SettlerRoof));
        b.On(shed, 0.58f, 0.96f, Side.Front, () => b.Gate(0.02f, 0.28f, 0.29f, S.Wood));
        b.On(shed, 0.58f, 0.96f, Side.Right, () => b.Windows(2, 0.8f, 0.15f, 0.16f, 0.14f));
        b.On(shed, 0.58f, 0.96f, Side.Back, () => b.Window(0, 0.15f, 0.16f, 0.14f));
        b.Chimney(h, -0.22f, -0.20f, 0.13f);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.22f, 0.92f), 0.17f);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.94f, 0.46f), 0.17f);
        b.FlowerBed(-0.60f, 0.64f, 0.52f, 0.30f);
        b.Barrel(0.20f, 0.36f, 0.95f);
        b.Tree(0.70f, 0.64f, 0.72f);
    }

    /// <summary>Fence along the right side of the front garden.</summary>
    private static void SettlerGarden(BuildingKit b, float x, float back) => b.Fence(new Vector2(x, 0.92f), new Vector2(x, back), 0.17f);
}

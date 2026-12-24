using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Merchants: tall, narrow houses of light stone with a shaped gable and dark red tiles, goods at the door and an awning in the
/// owner's colour.</summary>
public static partial class BuildingModels
{
    private static readonly Paint MerchantRoof = S.RoofWine;
    private static readonly Paint MerchantWall = S.PlasterWarm.Lerp(S.StoneLight.Color, 0.35f);

    private static void MerchantResidence(BuildingKit b) => Look(b, MerchantStepGable, MerchantCurvedGable, MerchantTwinGables, MerchantTurret, MerchantCountingHouse);

    private enum Gable { Step, Curved }

    /// <summary>Three storeys, gable to the street; shaped gables at both ends stand free before the roof.</summary>
    private static BuildingKit.House MerchantHouse(BuildingKit b, Vector3 at, float sx, float sz, Gable gable, float wall = 1.42f, float roof = 0.72f)
    {
        b.Walls(at, sx, sz, 0.52f, S.StoneLight, 0.12f);
        b.M.Box(at + new Vector3(0, 0.52f, 0), new Vector3(sx, wall - 0.52f, sz), MerchantWall);
        b.GableRoof(at + new Vector3(0, wall, 0), sx, sz - 0.14f, roof, MerchantRoof, MerchantWall, false, 0.07f, 0.0f);
        var h = new BuildingKit.House(at, sx, sz, wall, roof, false, MerchantRoof);
        b.Course(h, 0.50f, 0.03f, 0.05f);
        b.Course(h, 0.96f, 0.018f, 0.032f);
        b.Course(h, wall - 0.04f, 0.022f, 0.04f);
        b.Quoins(h, 0.55f, wall - 0.04f);
        foreach (var s in new[] { -1f, 1f })
        {
            var end = at + new Vector3(0, wall, s * (sz / 2f - 0.045f));
            if (gable == Gable.Step) b.StepGable(end, sx, roof, MerchantWall);
            else b.CurvedGable(end, sx, roof, MerchantWall);
        }
        return h;
    }

    /// <summary>Two rows of windows of the upper floors on one side.</summary>
    private static void MerchantWindows(BuildingKit b, BuildingKit.House h, Side side, int count, float span, bool flowers = false) => b.On(h, side, () =>
    {
        b.Windows(count, span, 0.64f, 0.18f, 0.25f, null, null, flowers);
        b.Windows(count, span, 1.06f, 0.18f, 0.23f);
    });

    /// <summary>Stepped gable with the hoist beam of the store under the roof.</summary>
    private static void MerchantStepGable(BuildingKit b)
    {
        var h = MerchantHouse(b, new Vector3(-0.18f, 0, -0.16f), 1.16f, 1.40f, Gable.Step);
        b.On(h, Side.Front, () =>
        {
            b.Gate(0.18f, 0.32f, 0.40f, S.ShutterBlue);
            b.Awning(0.18f, 0.55f, 0.52f, 0.24f);
            b.Window(-0.32f, 0.20f, 0.26f, 0.22f);
            b.Door(0, 0.18f, 0.27f, S.WoodDark, 1.50f, false);
        });
        b.At(new Vector3(0, 0.24f, 0.54f), 0, () => HoistBeam(b, -0.18f));
        MerchantWindows(b, h, Side.Front, 3, 1.02f, true);
        MerchantWindows(b, h, Side.Back, 3, 1.02f);
        foreach (var side in new[] { Side.Right, Side.Left })
        {
            MerchantWindows(b, h, side, 4, 1.32f);
            b.On(h, side, () => b.Windows(3, 1.2f, 0.20f, 0.18f, 0.20f));
            b.Dormer(h, side, 0, 0.29f, 0.36f, MerchantWall);
        }
        b.On(h, Side.Back, () => b.Windows(2, 0.8f, 0.20f, 0.18f, 0.20f));
        b.Chimney(h, 0.36f, 0.20f, 0.10f, S.Brick);
        // Round stair tower at the back corner.
        b.StairTower(new Vector3(0.48f, 0, -0.62f), 0.22f, 1.72f, 0.52f, MerchantWall, MerchantRoof, Mathf.Pi * 0.62f);
        MerchantGoods(b, 0.68f, 0.30f);
        b.LampPost(-0.62f, 0.88f, 0.46f);
        b.Hedge(0.78f, -0.36f, 0.70f, Mathf.Pi / 2f);
    }

    /// <summary>Broad house with a swung gable and a bay window over the door.</summary>
    private static void MerchantCurvedGable(BuildingKit b)
    {
        var h = MerchantHouse(b, new Vector3(0, 0, -0.18f), 1.38f, 1.30f, Gable.Curved, 1.38f, 0.74f);
        b.On(h, Side.Front, () =>
        {
            b.Door(0, 0.24f, 0.42f, S.ShutterGreen);
            foreach (var x in new[] { -0.42f, 0.42f }) { b.Window(x, 0.20f, 0.26f, 0.22f); b.Awning(x, 0.51f, 0.40f, 0.20f); }
            b.Oriel(0, 0.62f, 0.40f, 0.46f, 0.18f, S.PlasterWhite, MerchantRoof);
            foreach (var x in new[] { -0.44f, 0.44f }) { b.Window(x, 0.64f, 0.20f, 0.25f, null, null, true); b.Window(x, 1.04f, 0.20f, 0.23f); }
            b.Windows(2, 0.52f, 1.50f, 0.17f, 0.22f);
        });
        MerchantWindows(b, h, Side.Back, 3, 1.2f);
        foreach (var side in new[] { Side.Right, Side.Left })
        {
            MerchantWindows(b, h, side, 3, 1.16f);
            b.On(h, side, () => b.Windows(3, 1.16f, 0.20f, 0.18f, 0.20f));
            CrossGable(b, h, side, 0, 0.56f);
        }
        b.On(h, Side.Back, () => b.Windows(2, 0.9f, 0.20f, 0.18f, 0.20f));
        b.Chimney(h, 0.34f, -0.22f, 0.12f, S.Brick);
        MerchantGoods(b, 0.72f, 0.72f);
        b.LampPost(-0.30f, 0.88f, 0.46f);
        b.Bush(-0.76f, 0.76f, 0.85f);
    }

    /// <summary>Two narrow houses side by side, one of them set back.</summary>
    private static void MerchantTwinGables(BuildingKit b)
    {
        var h = MerchantHouse(b, new Vector3(-0.42f, 0, -0.12f), 0.84f, 1.44f, Gable.Step, 1.44f, 0.64f);
        var right = MerchantHouse(b, new Vector3(0.43f, 0, -0.24f), 0.84f, 1.20f, Gable.Step, 1.26f, 0.64f);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.16f, 0.21f, 0.40f, S.ShutterRed);
            b.Window(-0.18f, 0.20f, 0.20f, 0.22f);
            b.Window(0, 1.56f, 0.17f, 0.22f);
        });
        MerchantWindows(b, h, Side.Front, 2, 0.72f, true);
        b.On(right, Side.Front, () =>
        {
            b.Gate(0, 0.40f, 0.36f, S.ShutterRed);
            b.Awning(0, 0.55f, 0.66f, 0.26f);
            b.Windows(2, 0.70f, 0.64f, 0.18f, 0.25f, null, null, true);
            b.Windows(2, 0.70f, 1.00f, 0.17f, 0.19f);
            b.Window(0, 1.38f, 0.17f, 0.22f);
        });
        b.On(right, Side.Right, () => { b.Windows(3, 1.1f, 0.20f, 0.18f, 0.20f); b.Windows(3, 1.1f, 0.64f, 0.18f, 0.25f); b.Windows(3, 1.1f, 1.00f, 0.17f, 0.18f); });
        MerchantWindows(b, h, Side.Left, 4, 1.34f);
        b.On(h, Side.Left, () => b.Windows(3, 1.2f, 0.20f, 0.18f, 0.20f));
        MerchantWindows(b, h, Side.Back, 2, 0.72f);
        b.On(right, Side.Back, () => { b.Door(0); b.Windows(2, 0.70f, 0.64f, 0.18f, 0.25f); });
        b.Dormer(right, Side.Right, 0.06f, 0.27f, 0.36f, MerchantWall);
        b.Dormer(h, Side.Left, 0.06f, 0.27f, 0.36f, MerchantWall);
        b.Chimney(h, 0.34f, 0.10f, 0.12f, S.Brick);
        b.Chimney(right, 0.28f, -0.10f, 0.12f, S.Brick, false);
        MerchantGoods(b, 0.72f, 0.68f);
        b.LampPost(0.10f, 0.86f, 0.46f);
        b.Bush(-0.78f, 0.80f, 0.7f);
    }

    /// <summary>Corner house: the long side to the street, a round turret over the corner.</summary>
    private static void MerchantTurret(BuildingKit b)
    {
        var h = MerchantHouse(b, new Vector3(-0.08f, 0, -0.18f), 1.26f, 1.30f, Gable.Curved, 1.38f, 0.70f);
        // Turret on a corbel at the front right corner.
        var at = new Vector3(0.55f, 0, 0.47f);
        b.M.Cylinder(at + new Vector3(0, 0.42f, 0), 0.10f, 0.20f, S.StoneLight.On(Surface.Plain), 10, 0.26f);
        b.M.Cylinder(at + new Vector3(0, 0.62f, 0), 0.245f, 1.06f, MerchantWall, 12);
        foreach (var y in new[] { 0.60f, 1.02f, 1.64f }) b.M.Cylinder(at + new Vector3(0, y, 0), 0.265f, 0.04f, S.StoneLight.On(Surface.Plain), 12);
        b.Spire(at + new Vector3(0, 1.68f, 0), 0.31f, 0.62f, MerchantRoof, 12);
        for (var i = -1; i <= 2; i++)
        {
            var a = Mathf.Pi / 4f + (i - 0.5f) * 0.95f;
            b.At(at + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.238f, a, () => { b.Window(0, 0.70f, 0.13f, 0.24f); b.Window(0, 1.16f, 0.13f, 0.28f); });
        }
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.34f, 0.23f, 0.41f, S.ShutterBlue);
            b.Window(0.08f, 0.20f, 0.30f, 0.22f);
            b.Awning(0.08f, 0.54f, 0.46f, 0.22f);
            b.Windows(2, 0.52f, 1.48f, 0.16f, 0.21f);
            foreach (var x in new[] { -0.42f, -0.08f }) { b.Window(x, 0.64f, 0.19f, 0.25f, null, null, true); b.Window(x, 1.06f, 0.18f, 0.22f); }
        });
        b.On(h, Side.Right, () =>
        {
            b.Windows(3, 1.1f, 0.20f, 0.18f, 0.20f);
            foreach (var x in new[] { 0.02f, 0.40f }) { b.Window(x, 0.64f, 0.19f, 0.25f, null, null, true); b.Window(x, 1.06f, 0.18f, 0.22f); }
        });
        MerchantWindows(b, h, Side.Left, 3, 1.16f);
        MerchantWindows(b, h, Side.Back, 3, 1.1f);
        b.On(h, Side.Left, () => b.Windows(3, 1.16f, 0.20f, 0.18f, 0.20f));
        b.Dormer(h, Side.Right, 0.22f, 0.29f, 0.34f, MerchantWall);
        CrossGable(b, h, Side.Left, 0, 0.54f);
        b.Chimney(h, 0.34f, -0.20f, 0.12f, S.Brick);
        MerchantGoods(b, 0.78f, -0.20f);
        b.LampPost(-0.52f, 0.88f, 0.46f);
        b.Hedge(0.44f, 0.86f, 0.70f);
    }

    /// <summary>Main house with a lower counting house, its shop gate and the scales in front.</summary>
    private static void MerchantCountingHouse(BuildingKit b)
    {
        var h = MerchantHouse(b, new Vector3(-0.34f, 0, -0.16f), 1.00f, 1.36f, Gable.Curved, 1.40f, 0.68f);
        var wing = new Vector3(0.54f, 0, -0.26f);
        b.Walls(wing, 0.72f, 1.10f, 0.62f, S.StoneLight, 0.12f);
        b.M.Box(wing + new Vector3(0, 0.62f, 0), new Vector3(0.72f, 0.36f, 1.10f), MerchantWall);
        var w = new BuildingKit.House(wing, 0.72f, 1.10f, 0.98f, 0.50f, false, MerchantRoof);
        b.Course(w, 0.58f, 0.03f, 0.05f);
        b.GableRoof(wing + new Vector3(0, 0.98f, 0), 0.72f, 0.98f, 0.48f, MerchantRoof, MerchantWall, false, 0.07f, 0f);
        b.StepGable(wing + new Vector3(0, 0.98f, 0.505f), 0.72f, 0.48f, MerchantWall, 3, 0.09f);
        b.StepGable(wing + new Vector3(0, 0.98f, -0.505f), 0.72f, 0.48f, MerchantWall, 3, 0.09f);
        b.On(h, Side.Front, () =>
        {
            b.Door(0.18f, 0.22f, 0.41f, S.ShutterGreen);
            b.Window(-0.22f, 0.20f, 0.24f, 0.22f);
            b.Window(0, 1.52f, 0.18f, 0.23f);
        });
        MerchantWindows(b, h, Side.Front, 2, 0.84f, true);
        MerchantWindows(b, h, Side.Left, 4, 1.28f);
        b.On(h, Side.Left, () => b.Windows(3, 1.2f, 0.20f, 0.18f, 0.20f));
        MerchantWindows(b, h, Side.Back, 2, 0.84f);
        b.On(h, Side.Right, () => b.Windows(3, 1.1f, 1.16f, 0.16f, 0.16f));
        b.On(w, Side.Front, () =>
        {
            b.Gate(0, 0.40f, 0.42f, S.ShutterGreen);
            b.Awning(0, 0.62f, 0.64f, 0.28f);
            b.Windows(2, 0.60f, 0.70f, 0.17f, 0.21f);
        });
        b.On(w, Side.Right, () => { b.Windows(3, 1.0f, 0.22f, 0.18f, 0.22f); b.Windows(3, 1.0f, 0.70f, 0.17f, 0.20f); });
        b.On(w, Side.Back, () => { b.Door(0); b.Windows(2, 0.60f, 0.70f, 0.17f, 0.20f); });
        CrossGable(b, h, Side.Left, 0, 0.52f);
        b.Chimney(h, 0.36f, 0.16f, 0.12f, S.Brick);
        MerchantGoods(b, 0.68f, 0.66f);
        b.LampPost(0.08f, 0.88f, 0.46f);
        b.Hedge(-0.62f, 0.84f, 0.50f);
    }

    /// <summary>Small swung gable that rises from the long wall, with a window of its own and a roof up to the main roof.</summary>
    private static void CrossGable(BuildingKit b, BuildingKit.House h, Side side, float x, float width) => b.On(h, side, () =>
    {
        b.M.Box(new Vector3(x, h.Wall - 0.02f, -0.13f), new Vector3(width, 0.20f, 0.28f), MerchantWall);
        b.GableRoof(new Vector3(x, h.Wall + 0.17f, -0.23f), width, 0.42f, width * 0.62f, MerchantRoof, MerchantWall, false, 0.04f, 0f);
        b.CurvedGable(new Vector3(x, h.Wall + 0.17f, -0.03f), width, width * 0.62f, MerchantWall, 0.08f);
        b.Window(x, h.Wall + 0.08f, 0.17f, 0.24f);
    });

    /// <summary>A few goods beside the shop door.</summary>
    private static void MerchantGoods(BuildingKit b, float x, float z)
    {
        b.Crate(x, z, 0.20f);
        b.Crate(x + 0.02f, z + 0.01f, 0.14f, 0.6f, 0.20f);
        b.Barrel(x - 0.21f, z + 0.03f, 0.95f);
        b.Sack(x + 0.03f, z + 0.18f, 0.9f);
    }

    /// <summary>Hoist beam with rope and a sack in front of a gable; z = 0 is the wall.</summary>
    private static void HoistBeam(BuildingKit b, float x)
    {
        b.M.Box(new Vector3(x, 1.62f, 0.10f), new Vector3(0.045f, 0.045f, 0.28f), S.TimberFrame);
        b.M.Box(new Vector3(x, 1.24f, 0.20f), new Vector3(0.012f, 0.39f, 0.012f), S.WoodLight);
        b.M.Lump(new Vector3(x, 1.20f, 0.20f), new Vector3(0.055f, 0.065f, 0.055f), S.Canvas.On(Surface.Plain), 0);
    }
}

using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Cattle farm, plantations, water mill, quarry and mines. The fields around a plantation are drawn by
/// <c>FieldRenderer</c>; the model here is the farmstead, and its large tool in the front right corner names the crop.</summary>
public static partial class BuildingModels
{
    private static void RegisterFarms()
    {
        Add("building_cattle_farm", CattleFarm);
        Add("building_sugarcane_plantation", SugarcanePlantation);
        Add("building_tobacco_plantation", TobaccoPlantation);
        Add("building_spice_plantation", SpicePlantation);
        Add("building_vineyard", Vineyard);
        Add("building_cotton_plantation", CottonPlantation);
        Add("building_cocoa_plantation", CocoaPlantation);
        Add(WaterMillId, WaterMill, 2); // the wheel turns one way or the other (BuildingMeshFactory.VariantOf)
        Add("building_quarry", Quarry);
        Add("building_iron_mine", IronMine);
        Add("building_gold_mine", GoldMine);
    }

    /// <summary>Thatched barn with the hayloft gable to the front, an open stall at its side and a paddock. The cows live in
    /// <see cref="HerdRenderer"/> and walk out through the open yard in front of the gate (<see cref="YardOf"/>).</summary>
    private static void CattleFarm(BuildingKit b)
    {
        var barn = b.AddHouse(new Vector3(-0.44f, 0, -0.34f), 0.92f, 1.10f, 0.60f, 0.70f, S.WoodLight.Darkened(0.05f), S.Thatch, false, S.Wood, 0.09f, 0.16f);
        b.On(barn, Side.Front, () =>
        {
            b.CornerPosts(barn.Sx, 0.14f, 0.44f);
            b.Gate(-0.06f, 0.46f, 0.44f, S.ShutterRed, true);
            b.M.Box(new Vector3(0, 0.66f, 0.006f), new Vector3(0.26f, 0.26f, 0.03f), S.TimberFrame);
            b.M.Box(new Vector3(0, 0.68f, 0.014f), new Vector3(0.20f, 0.20f, 0.03f), S.Char.On(Surface.Plain));
            b.M.Lump(new Vector3(0, 0.71f, 0.035f), new Vector3(0.11f, 0.055f, 0.05f), S.Straw, 0, 0.1f);
            b.M.Box(new Vector3(0, 1.00f, 0.10f), new Vector3(0.045f, 0.045f, 0.24f), S.TimberFrame);
        });
        b.On(barn, Side.Left, () => { b.Windows(3, 0.96f, 0.26f, 0.15f, 0.15f, null, S.WindowFrameDark); b.CornerPosts(barn.Sz, 0.14f, 0.40f); });
        b.On(barn, Side.Back, () => { b.Windows(2, 0.7f, 0.26f, 0.15f, 0.15f, null, S.WindowFrameDark); b.Window(0, 0.70f, 0.17f, 0.17f, null, S.WindowFrameDark); });
        // Open stall against the barn.
        foreach (var z in new[] { -0.82f, -0.42f, -0.02f }) b.M.Box(new Vector3(0.50f, -BuildingKit.Sink, z), new Vector3(0.055f, 0.40f + BuildingKit.Sink, 0.055f), S.TimberFrame);
        b.M.Box(new Vector3(0.50f, 0.13f, -0.42f), new Vector3(0.034f, 0.045f, 0.82f), S.Wood);
        b.M.Box(new Vector3(0.26f, -0.06f, -0.42f), new Vector3(0.50f, 0.08f, 0.80f), S.Straw.Darkened(0.12f));
        b.At(new Vector3(0.31f, 0.39f, -0.42f), Mathf.Pi / 2f, () => b.LeanRoof(Vector3.Zero, 0.94f, 0.56f, 0.13f, S.Thatch.Darkened(0.06f)));
        // Paddock.
        foreach (var (p, q) in new[] { (new Vector2(-0.16f, 0.93f), new Vector2(0.93f, 0.93f)), (new Vector2(0.93f, 0.93f), new Vector2(0.93f, -0.84f)), (new Vector2(-0.16f, 0.93f), new Vector2(-0.16f, 0.32f)), (new Vector2(0.93f, -0.84f), new Vector2(0.54f, -0.84f)) })
            b.Fence(p, q, 0.22f);
        b.M.Box(new Vector3(0.80f, 0, 0.62f), new Vector3(0.14f, 0.10f, 0.38f), S.Wood, S.Pool);
        // Milk churns, hay, flag.
        foreach (var (x, z, s) in new[] { (-0.80f, 0.40f, 1f), (-0.70f, 0.48f, 1.1f), (-0.82f, 0.53f, 0.95f) }) Churn(b, x, z, s);
        b.Hay(0.04f, 0.74f, 0.85f);
        b.Flag(new Vector3(-0.86f, 0, 0.86f), 0.90f, 0.26f);
    }

    private static void Churn(BuildingKit b, float x, float z, float size)
    {
        b.M.Cylinder(new Vector3(x, 0, z), 0.050f * size, 0.13f * size, S.Steel, 8, 0.050f * size);
        b.M.Cylinder(new Vector3(x, 0.13f * size, z), 0.050f * size, 0.035f * size, S.Steel, 8, 0.028f * size);
        b.M.Cylinder(new Vector3(x, 0.165f * size, z), 0.036f * size, 0.022f * size, S.Steel.Darkened(0.15f), 8);
    }

    /// <summary>Farmhouse with an ox-driven cane press and a boiling hearth with copper pans.</summary>
    private static void SugarcanePlantation(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.38f, 0, -0.44f), 1.00f, 0.84f, 0.50f, 0.60f, S.Plaster, S.Thatch, true, S.Wood);
        b.On(h, Side.Front, () => { b.CornerPosts(h.Sx, 0.10f, 0.38f); b.Door(0.20f, 0.20f, 0.36f, S.ShutterGreen); b.Window(-0.20f, 0.21f, 0.20f, 0.20f, S.ShutterGreen); });
        b.On(h, Side.Left, () => { b.Windows(2, 0.7f, 0.21f, 0.17f, 0.20f, S.ShutterGreen); b.CornerPosts(h.Sz, 0.10f, 0.38f); });
        b.On(h, Side.Right, () => { b.CornerPosts(h.Sz, 0.10f, 0.38f); b.Window(0.08f, 0.21f, 0.17f, 0.20f, S.ShutterGreen); b.Window(0, 0.64f, 0.16f, 0.17f); });
        b.On(h, Side.Back, () => b.Windows(3, 0.9f, 0.21f, 0.16f, 0.19f, S.ShutterGreen));
        // Boiling hearth: brick bench with two copper pans and a stack.
        b.M.Box(new Vector3(0.58f, -BuildingKit.Sink, -0.30f), new Vector3(0.36f, 0.26f + BuildingKit.Sink, 0.66f), S.Brick, S.StoneLight.On(Surface.Plain));
        foreach (var z in new[] { -0.44f, -0.14f })
        {
            b.M.Cylinder(new Vector3(0.58f, 0.25f, z), 0.115f, 0.075f, S.Copper, 11, 0.145f);
            b.M.Cylinder(new Vector3(0.58f, 0.316f, z), 0.108f, 0.014f, S.PlasterWarm.Lerp(S.Ochre.Color, 0.5f).On(Surface.Plain), 11);
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(0.58f, 0.31f, z + s * 0.150f), new Vector3(0.09f, 0.022f, 0.030f), S.Iron);
            b.M.Box(new Vector3(0.765f, 0.03f, z), new Vector3(0.02f, 0.13f, 0.15f), S.Char.On(Surface.Plain));
            b.M.Box(new Vector3(0.772f, 0.03f, z), new Vector3(0.02f, 0.065f, 0.11f), S.Ember);
        }
        b.Chimney(new Vector3(0.58f, -0.05f, -0.74f), 1.16f, S.Brick, true, 0.20f, kind: SmokeKind.Boiler);
        // Press: three upright rollers in a heavy frame, turned by an ox on a long beam.
        var p = new Vector3(0.44f, 0, 0.46f);
        b.M.Cylinder(p + new Vector3(0, -0.08f, 0), 0.24f, 0.16f, S.Stone, 10, 0.23f, S.StoneLight.On(Surface.Plain));
        b.At(p, 0.45f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.20f, 0, 0), new Vector3(0.065f, 0.52f, 0.085f), S.TimberFrame);
            b.M.Box(new Vector3(0, 0.44f, 0), new Vector3(0.50f, 0.075f, 0.11f), S.TimberFrame);
            foreach (var x in new[] { -0.105f, 0f, 0.105f })
            {
                b.M.Cylinder(new Vector3(x, 0.08f, 0), 0.052f, 0.35f, S.WoodLight, 8);
                b.M.Cylinder(new Vector3(x, 0.33f, 0), 0.056f, 0.035f, S.Iron, 8);
            }
            for (var i = 0; i < 3; i++) b.Strut(new Vector3(-0.055f + 0.05f * i, 0.18f + 0.03f * i, 0.36f), new Vector3(-0.055f + 0.05f * i, 0.20f + 0.03f * i, 0.02f), 0.026f, S.Cane.On(Surface.Plain));
        });
        b.M.Cylinder(p + new Vector3(0, 0.48f, 0), 0.040f, 0.12f, S.WoodDark, 7);
        b.Strut(p + new Vector3(0.14f, 0.61f, -0.05f), new Vector3(-0.14f, 0.27f, 0.62f), 0.045f, S.WoodLight);
        b.Cow(-0.20f, 0.64f, -1.25f, AnimalModels.DraughtOx);
        // Cut cane and sugar loaves.
        CaneBundle(b, 0.78f, 0.52f, 0f, 1.45f);
        CaneBundle(b, 0.80f, 0.60f, 0.13f, 1.65f);
        CaneBundle(b, 0.50f, 0.86f, 0f, 0.05f);
        for (var i = 0; i < 3; i++) b.M.Cylinder(new Vector3(-0.72f + 0.12f * i, 0, 0.24f + 0.03f * (i % 2)), 0.055f, 0.19f, S.Canvas.On(Surface.Plain).Lightened(0.15f), 8, 0.012f);
        b.Barrel(-0.36f, 0.24f);
        b.Flag(new Vector3(-0.86f, 0, 0.84f), 0.90f, 0.26f);
        b.Bush(-0.62f, 0.72f, 0.7f);
    }

    /// <summary>Tied bundle of cane with its leaf tufts at one end.</summary>
    private static void CaneBundle(BuildingKit b, float x, float z, float y, float yaw) => b.At(new Vector3(x, y, z), yaw, () =>
    {
        foreach (var (cy, cz) in new[] { (0.03f, -0.055f), (0.03f, 0f), (0.03f, 0.055f), (0.08f, -0.028f), (0.08f, 0.028f) })
            b.M.LogX(new Vector3(0, cy, cz), 0.030f, 0.36f, S.Cane.On(Surface.Plain).Darkened(0.10f * ((int)(cz * 1000) & 1)), 6);
        b.M.Box(new Vector3(0.02f, -0.004f, 0), new Vector3(0.030f, 0.120f, 0.18f), S.Wood.On(Surface.Plain));
        b.M.Lump(new Vector3(-0.17f, 0.055f, 0), new Vector3(0.07f, 0.055f, 0.09f), S.Leaf, 0, 0.2f);
    });

    /// <summary>High open-sided drying barn with two tiers of hanging leaves: the tallest and darkest farmstead.</summary>
    private static void TobaccoPlantation(BuildingKit b)
    {
        var at = new Vector3(-0.20f, 0, -0.36f);
        const float sx = 1.26f, sz = 1.00f, wall = 0.98f;
        b.M.Box(at + new Vector3(0, -BuildingKit.Sink, 0), new Vector3(sx + 0.04f, 0.12f + BuildingKit.Sink, sz + 0.04f), S.StoneDark, S.Stone);
        b.M.Box(at + new Vector3(0, 0.10f, 0), new Vector3(sx - 0.14f, wall - 0.10f, sz - 0.14f), S.WoodDark.Darkened(0.25f));
        var h = new BuildingKit.House(at, sx, sz, wall, 0.64f, true, S.RoofShingle);
        b.GableRoof(at + new Vector3(0, wall, 0), sx, sz, 0.64f, S.RoofShingle, S.Wood);
        foreach (var side in new[] { Side.Front, Side.Right, Side.Back, Side.Left })
        {
            var span = side is Side.Front or Side.Back ? sx : sz;
            b.On(h, side, () => b.At(new Vector3(0, 0, -0.03f), 0, () =>
            {
                b.CornerPosts(span, 0.08f, wall - 0.08f);
                foreach (var y in new[] { 0.10f, 0.50f, 0.90f }) b.M.Box(new Vector3(0, y, 0), new Vector3(span, 0.085f, 0.045f), S.WoodLight.Darkened(0.08f));
                for (var i = 1; i < 3; i++) b.M.Box(new Vector3((i / 3f - 0.5f) * span, 0.10f, 0), new Vector3(0.05f, 0.82f, 0.045f), S.TimberFrame);
                Leaves(b, new Vector3(0, 0, -0.01f), span - 0.12f, 0.92f, 0, side == Side.Left ? 2 : 1);
                if (side == Side.Back) b.M.Box(new Vector3(0, 0.10f, -0.015f), new Vector3(span - 0.04f, 0.44f, 0.03f), S.Wood);
                else if (side != Side.Front) Leaves(b, new Vector3(0, 0, -0.01f), span - 0.12f, 0.52f, 0, 3);
                else foreach (var s in new[] { -1f, 1f }) Leaves(b, new Vector3(s * 0.40f, 0, -0.01f), 0.36f, 0.52f, 0, 3);
            }));
        }
        b.On(h, Side.Front, () => b.Gate(0, 0.38f, 0.44f, S.ShutterGreen));
        b.On(h, Side.Right, () => b.M.Box(new Vector3(0, 1.12f, 0.006f), new Vector3(0.24f, 0.20f, 0.03f), S.Char.On(Surface.Plain)));
        b.On(h, Side.Left, () => b.M.Box(new Vector3(0, 1.12f, 0.006f), new Vector3(0.24f, 0.20f, 0.03f), S.Char.On(Surface.Plain)));
        // Ridge vent.
        b.M.Box(new Vector3(at.X, h.Ridge - 0.06f, at.Z), new Vector3(0.62f, 0.16f, 0.16f), S.WoodDark);
        b.GableRoof(new Vector3(at.X, h.Ridge + 0.09f, at.Z), 0.62f, 0.18f, 0.12f, S.RoofShingle, S.Wood, true, 0.06f, 0.05f);
        // Fresh leaves on a rack, a loaded cart, bales and seedlings.
        b.Rack(0.58f, 0.40f, 0.62f, 0.46f);
        Leaves(b, new Vector3(0.58f, 0, 0.40f), 0.54f, 0.44f, 0f, 0);
        b.HandCart(0.46f, 0.76f, 0.12f, () => { for (var i = 0; i < 4; i++) b.M.Lump(new Vector3(-0.12f + 0.08f * i, 0.175f, 0.02f * (i % 2)), new Vector3(0.075f, 0.050f, 0.10f), S.TobaccoLeaf.Lightened(0.05f * (i % 2)), 0, 0.15f, i); });
        Bale(b, 0.66f, -0.02f, 0, 0.1f);
        Bale(b, 0.70f, -0.26f, 0, -0.1f);
        Bale(b, 0.68f, -0.13f, 0.155f, 0.2f);
        b.Bed(-0.48f, 0.60f, 0.62f, 0.38f, S.TobaccoLeaf);
        b.Flag(new Vector3(-0.88f, 0, 0.86f), 0.90f, 0.26f);
        b.Bush(0.80f, -0.72f, 0.8f);
    }

    /// <summary>Warm plastered house with garlands of pods and a yard full of coloured spice trays.</summary>
    private static void SpicePlantation(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.34f, 0, -0.42f), 1.08f, 0.86f, 0.52f, 0.60f, S.PlasterWarm, S.RoofOrange, true, S.Wood);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.40f);
            b.Door(-0.26f, 0.20f, 0.36f, S.ShutterBlue);
            b.Window(0.20f, 0.20f, 0.36f, 0.20f);
            b.Awning(0.20f, 0.50f, 0.56f, 0.28f);
        });
        b.On(h, Side.Left, () => { b.Windows(2, 0.7f, 0.21f, 0.17f, 0.20f, S.ShutterBlue); b.CornerPosts(h.Sz, 0.10f, 0.40f); b.Window(0, 0.66f, 0.16f, 0.17f); });
        b.On(h, Side.Right, () => { b.CornerPosts(h.Sz, 0.10f, 0.40f); b.Windows(2, 0.7f, 0.21f, 0.17f, 0.20f, S.ShutterBlue); b.Window(0, 0.66f, 0.16f, 0.17f); });
        b.On(h, Side.Back, () => b.Windows(3, 0.96f, 0.21f, 0.16f, 0.20f, S.ShutterBlue));
        // Strings of red pods drying in the sun.
        b.Rack(0.62f, -0.30f, 0.84f, 0.60f, Mathf.Pi / 2f);
        for (var i = 0; i < 5; i++) PodString(b, new Vector3(0.62f, 0.57f, -0.62f + 0.16f * i), i % 2 == 0 ? 6 : 5, i % 3 == 2 ? S.Ochre : S.SpicePod);
        // Trays on trestles and on the ground, one colour each.
        Paint[] spices = [S.SpicePod, S.Wheat.On(Surface.Plain), S.Cow, S.Ochre, S.LeafSun, S.ShutterRed.On(Surface.Plain)];
        b.M.Box(new Vector3(0.36f, 0.16f, 0.36f), new Vector3(0.92f, 0.034f, 0.34f), S.WoodLight);
        foreach (var x in new[] { -0.04f, 0.36f, 0.76f }) b.M.Box(new Vector3(x, -0.05f, 0.36f), new Vector3(0.045f, 0.21f, 0.28f), S.WoodDark);
        for (var i = 0; i < 3; i++) b.Tray(0.06f + 0.30f * i, 0.36f, 0.150f, spices[i], 0.194f);
        for (var i = 0; i < 3; i++) b.Tray(0.16f + 0.30f * i, 0.74f, 0.155f, spices[3 + i], 0.01f);
        // Open sacks and the big sieve on its tripod.
        foreach (var (x, z, i) in new[] { (-0.76f, 0.24f, 1), (-0.62f, 0.32f, 0), (-0.78f, 0.42f, 3) }) SpiceSack(b, x, z, spices[i]);
        var top = new Vector3(-0.36f, 0.66f, 0.60f);
        foreach (var foot in new[] { new Vector3(-0.60f, -0.06f, 0.70f), new Vector3(-0.14f, -0.06f, 0.78f), new Vector3(-0.36f, -0.06f, 0.36f) }) b.Strut(foot, top + (top - foot) * 0.05f, 0.036f, S.Wood);
        b.Tray(-0.36f, 0.62f, 0.165f, S.Wheat.On(Surface.Plain), 0.30f);
        foreach (var s in new[] { -1f, 1f }) b.Strut(top, new Vector3(-0.36f + s * 0.15f, 0.33f, 0.62f), 0.016f, S.Canvas.On(Surface.Plain).Darkened(0.2f));
        b.M.Cylinder(new Vector3(-0.36f, 0, 0.62f), 0.12f, 0.055f, S.Wheat.On(Surface.Plain).Darkened(0.05f), 8, 0.02f);
        b.Flag(new Vector3(-0.88f, 0, 0.88f), 0.90f, 0.26f);
        b.Bush(0.80f, -0.80f, 0.75f, S.SpiceShrub);
    }

    private static void PodString(BuildingKit b, Vector3 top, int count, Paint pod)
    {
        for (var i = 0; i < count; i++)
            b.M.Lump(top + new Vector3(0.020f * (i % 2 * 2 - 1), -0.040f - 0.062f * i, 0.012f * (i % 3 - 1)), new Vector3(0.042f, 0.044f, 0.040f) * (1f - 0.05f * i), pod.Darkened(0.06f * (i % 2)), 0, 0.1f, i + 1);
    }

    private static void SpiceSack(BuildingKit b, float x, float z, Paint goods)
    {
        var cloth = S.Canvas.Darkened(0.08f).On(Surface.Plain);
        b.M.Cylinder(new Vector3(x, 0, z), 0.070f, 0.10f, cloth, 8, 0.085f);
        b.M.Cylinder(new Vector3(x, 0.10f, z), 0.085f, 0.045f, cloth, 8, 0.075f);
        b.M.Cylinder(new Vector3(x, 0.140f, z), 0.072f, 0.045f, goods, 8, 0.01f);
    }

    /// <summary>Stone wine house with a cellar gate, a vine pergola and a big screw press.</summary>
    private static void Vineyard(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.42f, 0, -0.42f), 0.88f, 0.92f, 0.66f, 0.56f, S.StoneLight.Darkened(0.03f), S.RoofTile, false, S.StoneLight.Darkened(0.03f));
        b.On(h, Side.Front, () =>
        {
            b.M.Box(new Vector3(-0.10f, 0, 0.002f), new Vector3(0.54f, 0.46f, 0.03f), S.StoneDark.On(Surface.Plain));
            b.M.GableRoof(new Vector3(-0.10f, 0.46f, 0.002f), 0.54f, 0.03f, 0.12f, S.StoneDark.On(Surface.Plain), false, 0f, S.StoneDark.On(Surface.Plain));
            b.Gate(-0.10f, 0.40f, 0.42f, S.Wood);
            b.Window(0.30f, 0.26f, 0.15f, 0.19f, null, S.WindowFrameDark);
            b.Window(0, 0.72f, 0.20f, 0.20f, S.ShutterGreen);
        });
        b.On(h, Side.Left, () => b.Windows(2, 0.8f, 0.28f, 0.17f, 0.21f, S.ShutterGreen));
        b.On(h, Side.Right, () => b.Windows(2, 0.8f, 0.28f, 0.17f, 0.21f, S.ShutterGreen));
        b.On(h, Side.Back, () => { b.Windows(2, 0.7f, 0.28f, 0.17f, 0.21f, S.ShutterGreen); b.Window(0, 0.72f, 0.18f, 0.19f); });
        b.Chimney(h, -0.24f, 0.14f, 0.12f, S.Stone, false);
        // Pergola: vines on top, grapes hanging from the edges.
        foreach (var x in new[] { 0.24f, 0.86f })
        foreach (var z in new[] { -0.84f, -0.44f, -0.04f })
            b.M.Box(new Vector3(x, -BuildingKit.Sink, z), new Vector3(0.05f, 0.60f + BuildingKit.Sink, 0.05f), S.Wood);
        foreach (var x in new[] { 0.24f, 0.86f }) b.M.Box(new Vector3(x, 0.58f, -0.44f), new Vector3(0.05f, 0.05f, 0.92f), S.Wood);
        for (var i = 0; i < 5; i++) b.M.Box(new Vector3(0.55f, 0.62f, -0.84f + 0.20f * i), new Vector3(0.76f, 0.035f, 0.040f), S.WoodLight);
        var core = new Vector3(0.55f, 0.35f, -0.44f);
        for (var i = 0; i < 12; i++)
        {
            var (x, z) = (0.30f + 0.17f * (i % 4), -0.78f + 0.30f * (i / 4) + 0.06f * (i % 2));
            if (i is 5 or 11) continue;
            b.M.Lump(new Vector3(x, 0.675f + 0.02f * (i % 3), z), new Vector3(0.13f, 0.065f, 0.14f), S.Vine.Lightened(0.06f * (i % 3)), 0, 0.16f, i + 1, core);
        }
        for (var i = 0; i < 4; i++) GrapeBunch(b, new Vector3(0.30f + 0.17f * i, 0.58f, -0.01f), 1f);
        for (var i = 0; i < 4; i++) GrapeBunch(b, new Vector3(0.89f, 0.57f, -0.18f - 0.19f * i), 1f);
        // Screw press with a full basket.
        var p = new Vector3(0.44f, 0, 0.48f);
        b.M.Cylinder(p + new Vector3(0, -0.06f, 0), 0.29f, 0.16f, S.Stone, 12, 0.28f, S.StoneLight.On(Surface.Plain));
        b.M.Cylinder(p + new Vector3(0, 0.10f, 0), 0.235f, 0.012f, S.Grape, 12);
        for (var i = 0; i < 14; i++)
        {
            var a = Mathf.Tau * i / 14f;
            b.At(p + new Vector3(Mathf.Sin(a) * 0.185f, 0.10f, Mathf.Cos(a) * 0.185f), a, () => b.M.Box(Vector3.Zero, new Vector3(0.062f, 0.26f, 0.022f), S.WoodLight.Darkened(0.05f * (i % 2))));
        }
        foreach (var y in new[] { 0.14f, 0.29f }) b.M.Cylinder(p + new Vector3(0, y, 0), 0.203f, 0.028f, S.Iron, 14);
        b.M.Cylinder(p + new Vector3(0, 0.12f, 0), 0.172f, 0.22f, S.Grape, 12, 0.165f);
        b.M.Cylinder(p + new Vector3(0, 0.36f, 0), 0.140f, 0.05f, S.Wood, 10);
        b.At(p, 0.5f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.255f, 0, 0), new Vector3(0.07f, 0.66f, 0.09f), S.TimberFrame);
            b.M.Box(new Vector3(0, 0.60f, 0), new Vector3(0.62f, 0.09f, 0.12f), S.TimberFrame);
        });
        b.M.Cylinder(p + new Vector3(0, 0.40f, 0), 0.040f, 0.46f, S.Iron.Lightened(0.15f), 8);
        b.Strut(p + new Vector3(-0.22f, 0.80f, 0.10f), p + new Vector3(0.22f, 0.80f, -0.10f), 0.045f, S.WoodLight);
        b.M.Cylinder(new Vector3(0.80f, 0, 0.68f), 0.085f, 0.13f, S.Wood, 9, 0.10f, S.Grape.Darkened(0.12f));
        // Casks, baskets of grapes, cypress.
        foreach (var x in new[] { -0.74f, -0.53f }) b.Cask(new Vector3(x, 0.10f, 0.38f), 1f, Mathf.Pi / 2f);
        b.Cask(new Vector3(-0.635f, 0.275f, 0.38f), 1f, Mathf.Pi / 2f);
        b.Basket(-0.10f, 0.60f, 1.05f, S.Grape);
        b.Basket(0.06f, 0.76f, 0.95f, S.Grape.Lightened(0.08f));
        b.Cypress(-0.36f, 0.80f, 0.78f);
        b.Flag(new Vector3(-0.88f, 0, 0.88f), 0.95f, 0.26f);
    }

    private static void GrapeBunch(BuildingKit b, Vector3 top, float size)
    {
        b.M.Lump(top + new Vector3(0, -0.055f, 0) * size, new Vector3(0.050f, 0.055f, 0.045f) * size, S.Grape, 0, 0.12f, 1);
        b.M.Lump(top + new Vector3(0.004f, -0.115f, 0) * size, new Vector3(0.030f, 0.045f, 0.030f) * size, S.Grape.Darkened(0.10f), 0, 0.12f, 2);
    }

    /// <summary>Boarded ginning house with a loading platform of huge white bales and a crib of loose cotton.</summary>
    private static void CottonPlantation(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.40f, 0, -0.36f), 0.96f, 1.02f, 0.58f, 0.62f, S.WoodLight.Lightened(0.12f), S.RoofBrown, false, S.WoodLight.Lightened(0.12f), 0.09f, 0.13f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.12f, 0.44f);
            b.Gate(-0.14f, 0.40f, 0.42f, S.ShutterBlue);
            b.Window(0.27f, 0.24f, 0.16f, 0.19f, S.ShutterBlue);
            b.Window(0, 0.72f, 0.20f, 0.20f, S.ShutterBlue);
            b.Beam(h.Sx, 0.58f);
        });
        b.On(h, Side.Left, () => { b.Windows(3, 0.9f, 0.24f, 0.16f, 0.19f); b.CornerPosts(h.Sz, 0.12f, 0.44f); });
        b.On(h, Side.Right, () => { b.CornerPosts(h.Sz, 0.12f, 0.44f); b.Window(0.24f, 0.24f, 0.16f, 0.19f); });
        b.On(h, Side.Back, () => { b.Windows(2, 0.7f, 0.24f, 0.16f, 0.19f, S.ShutterBlue); b.Window(0, 0.72f, 0.17f, 0.18f); });
        // Loading platform.
        b.M.Box(new Vector3(0.52f, 0.10f, -0.38f), new Vector3(0.78f, 0.05f, 0.94f), S.Wood);
        foreach (var x in new[] { 0.20f, 0.52f, 0.86f }) foreach (var z in new[] { -0.80f, 0.04f }) b.M.Box(new Vector3(x, -BuildingKit.Sink, z), new Vector3(0.07f, 0.25f + BuildingKit.Sink, 0.07f), S.WoodDark);
        CottonBale(b, 0.34f, 0.15f, -0.62f, 0.05f);
        CottonBale(b, 0.70f, 0.15f, -0.60f, -0.06f);
        CottonBale(b, 0.52f, 0.41f, -0.62f, 0.10f);
        CottonBale(b, 0.72f, 0.15f, -0.22f, 0.12f);
        CottonBale(b, 0.32f, 0.15f, -0.20f, -0.08f);
        // Slatted crib heaped with cotton.
        var c = new Vector3(0.50f, 0, 0.54f);
        foreach (var x in new[] { -0.32f, 0f, 0.32f }) foreach (var s in new[] { -1f, 1f }) b.M.Box(c + new Vector3(x, -BuildingKit.Sink, s * 0.24f), new Vector3(0.045f, 0.30f + BuildingKit.Sink, 0.045f), S.WoodDark);
        foreach (var y in new[] { 0.03f, 0.12f, 0.21f })
        {
            foreach (var s in new[] { -1f, 1f })
            {
                b.M.Box(c + new Vector3(0, y, s * 0.24f), new Vector3(0.68f, 0.055f, 0.026f), S.WoodLight);
                b.M.Box(c + new Vector3(s * 0.32f, y, 0), new Vector3(0.026f, 0.055f, 0.50f), S.WoodLight);
            }
        }
        var core = c + new Vector3(0, -0.1f, 0);
        b.M.Lump(c + new Vector3(0, 0.20f, 0), new Vector3(0.34f, 0.15f, 0.26f), S.Wool, 1, 0.08f, 1, core);
        foreach (var (x, y, z, r) in new[] { (-0.14f, 0.31f, 0.02f, 0.15f), (0.12f, 0.33f, -0.03f, 0.17f), (0.0f, 0.29f, 0.12f, 0.13f), (0.22f, 0.26f, 0.09f, 0.11f), (-0.22f, 0.25f, -0.09f, 0.11f) })
            b.M.Lump(c + new Vector3(x, y, z), new Vector3(r, r * 0.8f, r), S.Wool.Darkened(0.02f), 0, 0.12f, (int)(r * 100), core);
        // Gin: a crank drum in a frame. Pickers' baskets.
        b.At(new Vector3(-0.32f, 0, 0.52f), 0.2f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.17f, 0, 0), new Vector3(0.045f, 0.32f, 0.20f), S.Wood);
            b.M.LogX(new Vector3(0, 0.27f, 0), 0.085f, 0.30f, S.WoodLight, 9);
            foreach (var x in new[] { -0.10f, 0f, 0.10f }) b.M.LogX(new Vector3(x, 0.27f, 0), 0.092f, 0.022f, S.Iron, 9);
            b.M.Box(new Vector3(0.24f, 0.26f, 0), new Vector3(0.10f, 0.024f, 0.024f), S.Iron);
            b.M.Box(new Vector3(0.28f, 0.26f, 0.05f), new Vector3(0.024f, 0.024f, 0.12f), S.Iron);
            b.M.Lump(new Vector3(0, 0.06f, 0.14f), new Vector3(0.13f, 0.07f, 0.09f), S.Wool, 0, 0.1f);
        });
        b.Basket(-0.66f, 0.40f, 1.1f, S.Wool);
        b.Basket(-0.56f, 0.70f, 1.2f, S.Wool);
        b.Basket(-0.08f, 0.78f, 1f, S.Wool);
        b.Flag(new Vector3(-0.88f, 0, 0.84f), 0.95f, 0.26f);
    }

    private static void CottonBale(BuildingKit b, float x, float y, float z, float yaw) => b.At(new Vector3(x, y, z), yaw, () =>
    {
        b.M.Box(Vector3.Zero, new Vector3(0.31f, 0.25f, 0.25f), S.Canvas.Lightened(0.08f));
        foreach (var s in new[] { -0.085f, 0.085f }) b.M.Box(new Vector3(s, -0.002f, 0), new Vector3(0.024f, 0.258f, 0.258f), S.Wood.On(Surface.Plain));
        b.M.Lump(new Vector3(0, 0.24f, 0.02f), new Vector3(0.075f, 0.030f, 0.10f), S.Wool, 0, 0.12f);
        b.M.Box(new Vector3(0, 0.03f, 0), new Vector3(0.316f, 0.022f, 0.256f), S.Wood.On(Surface.Plain));
    });

    /// <summary>Rose plastered house beside a long drying deck. Its roof rolls back on rails and shows the brown beans.</summary>
    private static void CocoaPlantation(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.44f, 0, -0.44f), 0.86f, 0.86f, 0.52f, 0.60f, S.PlasterRose, S.Thatch.Darkened(0.08f), false, S.Wood);
        b.On(h, Side.Front, () => { b.CornerPosts(h.Sx, 0.10f, 0.40f); b.Door(-0.18f, 0.20f, 0.36f, S.ShutterGreen); b.Window(0.18f, 0.21f, 0.19f, 0.20f, S.ShutterGreen); b.Window(0, 0.66f, 0.17f, 0.18f); });
        b.On(h, Side.Left, () => { b.Windows(2, 0.7f, 0.21f, 0.17f, 0.20f, S.ShutterGreen); b.CornerPosts(h.Sz, 0.10f, 0.40f); });
        b.On(h, Side.Right, () => { b.CornerPosts(h.Sz, 0.10f, 0.40f); b.Window(0.20f, 0.21f, 0.17f, 0.20f); });
        b.On(h, Side.Back, () => { b.Windows(2, 0.6f, 0.21f, 0.16f, 0.20f, S.ShutterGreen); b.Window(0, 0.66f, 0.16f, 0.17f); });
        // Drying deck along the right side.
        const float dx = 0.55f, z0 = -0.88f, z1 = 0.90f;
        foreach (var s in new[] { -1f, 1f })
        {
            for (var i = 0; i < 5; i++) b.M.Box(new Vector3(dx + s * 0.30f, -BuildingKit.Sink, Mathf.Lerp(z0 + 0.05f, z1 - 0.05f, i / 4f)), new Vector3(0.06f, 0.24f + BuildingKit.Sink, 0.06f), S.TimberFrame);
            b.M.Box(new Vector3(dx + s * 0.33f, 0.20f, (z0 + z1) / 2f), new Vector3(0.045f, 0.075f, z1 - z0), S.WoodDark);
        }
        b.M.Box(new Vector3(dx, 0.17f, (z0 + z1) / 2f), new Vector3(0.64f, 0.045f, z1 - z0 - 0.02f), S.WoodLight);
        b.M.Box(new Vector3(dx, 0.20f, z1 - 0.02f), new Vector3(0.70f, 0.075f, 0.04f), S.WoodDark);
        Paint[] roast = [S.Cow.On(Surface.Soil).Darkened(0.12f), S.Wood.On(Surface.Soil).Darkened(0.20f), S.WoodDark.On(Surface.Soil)];
        for (var i = 0; i < 3; i++)
        {
            var z = 0.10f + 0.29f * i;
            b.M.Box(new Vector3(dx, 0.212f, z), new Vector3(0.58f, 0.030f, 0.26f), roast[i]);
            for (var k = 0; k < 4; k++) b.M.TaperedBox(new Vector3(dx, 0.238f, z - 0.095f + 0.063f * k), new Vector2(0.56f, 0.056f), new Vector2(0.52f, 0.012f), 0.022f, roast[i].Lightened(0.05f * (k % 2)));
        }
        // The roof, rolled back.
        var roof = new Vector3(dx, 0.27f, -0.46f);
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(roof + new Vector3(s * 0.33f, 0, 0), new Vector3(0.05f, 0.05f, 0.78f), S.Wood);
            foreach (var z in new[] { -0.34f, 0f, 0.34f }) b.M.Box(roof + new Vector3(s * 0.33f, 0, z), new Vector3(0.045f, 0.20f, 0.045f), S.TimberFrame);
        }
        b.GableRoof(roof + new Vector3(0, 0.20f, 0), 0.68f, 0.74f, 0.34f, S.RoofShingle, S.Wood, false, 0.05f, 0.05f);
        // Rake, pods, tree.
        b.Strut(new Vector3(0.20f, 0.05f, 0.66f), new Vector3(0.62f, 0.27f, 0.56f), 0.022f, S.WoodLight);
        b.At(new Vector3(0.62f, 0.25f, 0.56f), 0.3f, () => b.M.Box(Vector3.Zero, new Vector3(0.024f, 0.035f, 0.18f), S.WoodLight));
        Pods(b, -0.04f, 0.36f, 1.15f);
        b.Basket(0.02f, 0.66f, 1.05f, S.CocoaPod.Darkened(0.1f));
        for (var i = 0; i < 5; i++) b.At(new Vector3(0.02f + 0.055f * Mathf.Cos(i * 1.4f), 0.175f + 0.02f * (i % 2), 0.66f + 0.055f * Mathf.Sin(i * 1.4f)), i * 1.4f, () => b.M.Lump(Vector3.Zero, new Vector3(0.060f, 0.034f, 0.036f), i % 3 == 1 ? S.SpicePod.Lightened(0.08f) : S.CocoaPod, 0, 0.05f, i));
        b.Sack(-0.10f, 0.84f, 1.05f, S.Hide);
        b.Sack(0.06f, 0.88f, 0.9f, S.Hide);
        b.Tree(-0.54f, 0.54f, 0.84f, S.CocoaLeaf);
        foreach (var (a, y) in new[] { (0.3f, 0.20f), (1.2f, 0.32f), (2.3f, 0.24f), (-0.8f, 0.34f) })
            b.M.Lump(new Vector3(-0.54f + Mathf.Cos(a) * 0.075f, y, 0.54f + Mathf.Sin(a) * 0.075f), new Vector3(0.036f, 0.062f, 0.036f), S.CocoaPod, 0, 0.05f);
        b.Flag(new Vector3(-0.88f, 0, 0.88f), 0.95f, 0.26f);
        b.Bush(-0.84f, 0.16f, 0.6f, S.CocoaLeaf);
    }

    /// <summary>Heap of cocoa pods on the ground, one of them split.</summary>
    private static void Pods(BuildingKit b, float x, float z, float size)
    {
        for (var i = 0; i < 9; i++)
        {
            var a = i * 2.4f;
            var r = 0.045f * Mathf.Sqrt(i) * size;
            var paint = i % 4 == 1 ? S.SpicePod.Lightened(0.08f) : i % 4 == 3 ? S.LeafSun.On(Surface.Plain) : S.CocoaPod;
            b.At(new Vector3(x + Mathf.Cos(a) * r, (i < 4 ? 0.095f : 0.040f) * size, z + Mathf.Sin(a) * r), a, () => b.M.Lump(Vector3.Zero, new Vector3(0.072f, 0.042f, 0.044f) * size, paint, 0, 0.05f, i));
        }
    }

    /// <summary>Wheel of the water mill in the mesh, its axle along Z. The river lies <see cref="S.LandLevel"/> below the ground, the paddles
    /// dip about 0.12 into it. <see cref="MillWater"/> hangs its water on the same numbers.</summary>
    internal static readonly Vector3 MillHub = new(0, -0.04f, 0.40f);
    internal const float MillRadius = 0.70f, MillWidth = 0.40f;
    internal const int MillPaddles = 14;

    /// <summary>Mill house on the land half (-Z), wheel over the river half (+Z). The river flows along X, in variant 1 towards -X.</summary>
    private static void WaterMill(BuildingKit b)
    {
        var at = new Vector3(-0.10f, 0, -0.43f);
        const float sx = 1.36f, sz = 0.82f;
        // River wall below the house.
        b.M.Box(new Vector3(0, -0.85f, -0.43f), new Vector3(1.84f, 0.90f, 0.94f), S.StoneDark, S.Stone.On(Surface.Cobble));
        b.Walls(at, sx, sz, 0.52f, S.Stone);
        b.Jetty(at + new Vector3(0, 0.52f, 0), sx, sz, 0.38f, S.Timbered, 0.04f);
        b.GableRoof(at + new Vector3(0, 0.90f, 0), sx + 0.08f, sz + 0.08f, 0.66f, S.RoofTile, S.Timbered);
        var h = new BuildingKit.House(at, sx + 0.08f, sz + 0.08f, 0.90f, 0.66f, true, S.RoofTile);
        b.On(at, sx, sz, Side.Front, () => { b.Window(-0.46f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark); b.Window(0.52f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark); });
        b.On(h, Side.Front, () => b.Windows(3, 1.24f, 0.60f, 0.17f, 0.20f, S.ShutterBlue));
        b.On(at, sx, sz, Side.Right, () => { b.Door(0.10f, 0.22f, 0.36f, S.ShutterBlue); b.Awning(0.10f, 0.50f, 0.42f, 0.24f); });
        b.On(h, Side.Right, () => { b.Window(0, 0.60f, 0.18f, 0.20f, S.ShutterBlue); b.Window(0, 1.02f, 0.15f, 0.17f); });
        b.On(at, sx, sz, Side.Left, () => { b.Windows(2, 0.7f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark); b.Banner(0, 0.46f, 0.13f, 0.26f); });
        b.On(h, Side.Left, () => { b.Window(0, 0.60f, 0.18f, 0.20f, S.ShutterBlue); b.Window(0, 1.02f, 0.15f, 0.17f); });
        b.On(at, sx, sz, Side.Back, () => { b.Gate(0.20f, 0.42f, 0.42f); b.Window(-0.36f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark); });
        b.On(h, Side.Back, () => b.Windows(3, 1.24f, 0.60f, 0.17f, 0.20f, S.ShutterBlue));
        b.Dormer(h, Side.Front, 0.36f, 0.26f, 0.30f);
        b.Chimney(h, -0.42f, -0.18f, 0.14f, S.Stone, false);
        // Wheel with its outer bearing on two posts in the river.
        var hub = MillHub;
        b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(hub.X, hub.Y, -0.02f)), () => b.M.Cylinder(Vector3.Zero, 0.045f, 0.70f, S.WoodDark, 8));
        b.PaddleWheel(hub, MillRadius, MillWidth, MillPaddles, clockwise: b.Variant == 1);
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.34f, -0.85f, 0.66f), new Vector3(s * 0.035f, hub.Y + 0.04f, 0.66f), 0.065f, S.TimberFrame);
        b.M.Box(new Vector3(0, hub.Y - 0.09f, 0.66f), new Vector3(0.20f, 0.06f, 0.085f), S.TimberFrame);
        // Jetty with flour.
        b.M.Box(new Vector3(0.855f, 0.03f, 0.26f), new Vector3(0.25f, 0.045f, 0.48f), S.WoodLight);
        foreach (var x in new[] { 0.77f, 0.94f }) b.M.Box(new Vector3(x, -0.85f, 0.46f), new Vector3(0.055f, 0.91f, 0.055f), S.WoodDark);
        b.Sack(0.81f, 0.16f, 1.05f, null, 0.075f);
        b.Sack(0.90f, 0.25f, 1f, null, 0.075f);
        b.Sack(0.82f, 0.36f, 0.95f, null, 0.075f);
        b.Barrel(0.80f, -0.12f, 1f, 0.05f);
    }

    /// <summary>Terraces cut into the mountain with a derrick and squared blocks. Masons work in front of it (+Z).</summary>
    private static void Quarry(BuildingKit b)
    {
        // Cut faces: columns of pale blocks in steps, each step set back into the niche of the mountain.
        (float X, float Width, int Tiers, float Shift)[] columns = [(-0.74f, 0.20f, 3, 0.02f), (-0.48f, 0.32f, 4, 0f), (-0.15f, 0.34f, 5, -0.05f), (0.19f, 0.34f, 5, 0.03f), (0.51f, 0.30f, 4, -0.03f), (0.76f, 0.20f, 2, 0.01f)];
        for (var i = 0; i < columns.Length; i++)
        for (var t = 0; t < columns[i].Tiers; t++)
        {
            var (x, width, _, shift) = columns[i];
            var front = 0.16f - 0.13f * t + shift;
            var stone = S.StoneLight.On(Surface.Plain).Darkened(0.05f * ((i + t) % 3));
            var sink = t == 0 ? BuildingKit.Sink : 0;
            b.M.Box(new Vector3(x, 0.25f * t - sink, (front - 0.47f) / 2f), new Vector3(width - 0.012f, 0.244f + sink, front + 0.47f), stone.Darkened(0.05f), stone.Lightened(0.05f));
        }
        // Derrick: mast, jib, block on the rope.
        Vector3 foot = new(-0.62f, -0.10f, 0.22f), head = new(-0.60f, 1.02f, 0.20f), tip = new(0.10f, 1.10f, 0.26f);
        b.Strut(foot, head + new Vector3(0, 0.06f, 0), 0.070f, S.TimberFrame);
        foreach (var f in new[] { new Vector3(-0.90f, -0.10f, 0.12f), new Vector3(-0.60f, -0.10f, 0.44f) }) b.Strut(f, new Vector3(-0.60f, 0.62f, 0.20f), 0.045f, S.Wood);
        b.Strut(new Vector3(-0.60f, 0.52f, 0.20f), tip, 0.055f, S.Wood);
        b.Strut(head, tip, 0.024f, S.Canvas.On(Surface.Plain).Darkened(0.3f));
        b.Strut(tip, new Vector3(tip.X, 0.62f, tip.Z), 0.022f, S.Canvas.On(Surface.Plain).Darkened(0.3f));
        b.M.Box(new Vector3(tip.X, 0.40f, tip.Z), new Vector3(0.25f, 0.18f, 0.19f), S.StoneLight.On(Surface.Plain));
        b.M.Box(new Vector3(tip.X, 0.395f, tip.Z), new Vector3(0.030f, 0.195f, 0.205f), S.Iron);
        // Ladder, loose blocks and rubble.
        foreach (var x in new[] { 0.56f, 0.68f }) b.Strut(new Vector3(x - 0.10f, -0.04f, 0.38f), new Vector3(x - 0.10f, 0.56f, 0.02f), 0.024f, S.WoodLight);
        for (var i = 0; i < 4; i++) b.M.Box(new Vector3(0.52f, 0.06f + 0.13f * i, 0.32f - 0.078f * i), new Vector3(0.13f, 0.022f, 0.022f), S.WoodLight);
        Block(b, -0.28f, 0.32f, 0.20f, 0.14f, 0.15f, 0f, 0.15f);
        Block(b, 0.84f, 0.34f, 0.19f, 0.13f, 0.14f, 0f, -0.1f);
        b.Stones(0.30f, 0.38f, 0.65f, S.StoneLight.On(Surface.Rock));
    }

    private static void MountainRock(BuildingKit b, float x, float y, float z, float rx, float ry, float rz, int seed) =>
        b.M.Stone(new Vector3(x, y, z), new Vector3(rx, ry, rz), S.Boulder.Lerp(S.RockColor, 0.4f), seed, 0.16f, 1);

    /// <summary>Timbered portal with a shingled hood in the rock face. Miners walk along x = 0 from z = 0.1 to the front
    /// edge, so the middle stays free.</summary>
    private static void IronMine(BuildingKit b)
    {
        Massif(b, S.OreIron);
        Tunnel(b, S.TimberFrame, S.Wood);
        // Shingled hood.
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.34f, -BuildingKit.Sink, 0.32f), new Vector3(0.065f, 0.84f + BuildingKit.Sink, 0.065f), S.TimberFrame);
            b.Strut(new Vector3(s * 0.34f, 0.58f, 0.32f), new Vector3(s * 0.16f, 0.82f, 0.32f), 0.040f, S.Wood);
        }
        b.M.Box(new Vector3(0, 0.80f, 0.32f), new Vector3(0.80f, 0.070f, 0.075f), S.TimberFrame);
        b.GableRoof(new Vector3(0, 0.86f, 0.12f), 0.74f, 0.50f, 0.34f, S.RoofShingle, S.Wood, false, 0.07f, 0.05f);
        b.M.Box(new Vector3(0, 0.90f, 0.385f), new Vector3(0.20f, 0.13f, 0.03f), S.WoodLight);
        b.M.Box(new Vector3(0, 0.925f, 0.392f), new Vector3(0.12f, 0.08f, 0.03f), S.OreIron.On(Surface.Plain));
        b.OreCart(0.68f, 0.32f, 0.12f, S.OreIron);
        b.Heap(-0.70f, 0.32f, 0.62f, S.OreIron, 2);
    }

    /// <summary>Portal of dressed stone with gold veins in the rock, a lantern and a washing trough.</summary>
    private static void GoldMine(BuildingKit b)
    {
        Massif(b, S.Gold.On(Surface.Rock));
        Tunnel(b, S.TimberFrame, S.Wood);
        // Stone arch in front of the timbers.
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(s * 0.38f, -BuildingKit.Sink, 0.20f), new Vector3(0.17f, 0.80f + BuildingKit.Sink, 0.22f), S.StoneLight);
            b.M.Box(new Vector3(s * 0.38f, 0.78f, 0.20f), new Vector3(0.22f, 0.07f, 0.26f), S.Stone.On(Surface.Plain));
        }
        b.M.Box(new Vector3(0, 0.85f, 0.20f), new Vector3(0.94f, 0.14f, 0.20f), S.StoneLight);
        b.M.GableRoof(new Vector3(0, 0.99f, 0.20f), 0.94f, 0.20f, 0.20f, S.Stone.On(Surface.Plain), false, 0.02f, S.StoneLight.On(Surface.Plain));
        b.M.Lump(new Vector3(0, 1.055f, 0.31f), new Vector3(0.060f, 0.060f, 0.030f), S.Gold, 0, 0.05f);
        b.At(new Vector3(0.38f, 0.48f, 0.31f), 0, () => { b.M.Box(new Vector3(0, 0, 0.05f), new Vector3(0.065f, 0.10f, 0.065f), S.Lantern); b.M.Box(new Vector3(0, 0.10f, 0.045f), new Vector3(0.09f, 0.022f, 0.09f), S.Iron); });
        // Washing trough and a pan with nuggets.
        b.M.Box(new Vector3(-0.70f, 0.02f, 0.30f), new Vector3(0.36f, 0.12f, 0.17f), S.Wood, S.Pool);
        foreach (var x in new[] { -0.85f, -0.55f }) b.M.Box(new Vector3(x, -BuildingKit.Sink, 0.30f), new Vector3(0.045f, 0.32f, 0.20f), S.WoodDark);
        b.Tray(-0.64f, 0.29f, 0.085f, S.Gold, 0.15f);
        b.OreCart(0.68f, 0.33f, 0.12f, S.Gold.On(Surface.Rock).Darkened(0.05f));
    }

    /// <summary>Thin collar of rock and ore around a portal. The mountain itself is formed around the building
    /// (<see cref="MountainModel"/>): its rock rises from z = 0 to about 1.6 at z = -0.14.</summary>
    private static void Massif(BuildingKit b, Paint ore)
    {
        MountainRock(b, -0.54f, 0.14f, 0.02f, 0.17f, 0.46f, 0.14f, 1);
        MountainRock(b, 0.55f, 0.16f, 0.02f, 0.17f, 0.52f, 0.14f, 4);
        MountainRock(b, -0.80f, 0.06f, 0.06f, 0.14f, 0.28f, 0.13f, 2);
        MountainRock(b, 0.04f, 0.92f, -0.06f, 0.42f, 0.20f, 0.13f, 6);
        foreach (var (x, y, z, r, i) in new[] { (-0.72f, 0.50f, 0.00f, 0.085f, 1), (-0.52f, 0.76f, -0.02f, 0.075f, 2), (0.54f, 0.78f, -0.02f, 0.090f, 3), (0.76f, 0.46f, 0.00f, 0.080f, 4), (-0.30f, 1.10f, -0.08f, 0.080f, 5), (0.28f, 1.12f, -0.08f, 0.070f, 6) })
            b.M.Stone(new Vector3(x, y, z), new Vector3(r, r * 1.2f, r), ore.Lightened(0.05f * (i % 3)), i + 10);
    }

    /// <summary>Dark tunnel with two timber sets and rails up to the front edge.</summary>
    private static void Tunnel(BuildingKit b, Paint frame, Paint lining)
    {
        b.M.Box(new Vector3(0, -0.05f, -0.10f), new Vector3(0.62f, 0.83f, 0.30f), S.Char.On(Surface.Plain).Darkened(0.35f));
        b.M.Box(new Vector3(0, 0.77f, -0.02f), new Vector3(0.64f, 0.12f, 0.24f), S.Boulder);
        foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.30f, -BuildingKit.Sink, 0.12f), new Vector3(0.09f, 0.82f + BuildingKit.Sink, 0.12f), frame);
        b.M.Box(new Vector3(0, 0.74f, 0.12f), new Vector3(0.72f, 0.10f, 0.13f), frame);
        foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.225f, 0, 0.065f), new Vector3(0.05f, 0.74f, 0.05f), lining.Darkened(0.45f));
        for (var i = 0; i < 4; i++) b.M.Box(new Vector3(0, -0.03f, 0.12f + 0.105f * i), new Vector3(0.30f, 0.045f, 0.045f), S.WoodDark);
        foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.085f, 0.005f, 0.27f), new Vector3(0.026f, 0.030f, 0.42f), S.Steel.Darkened(0.15f));
    }
}

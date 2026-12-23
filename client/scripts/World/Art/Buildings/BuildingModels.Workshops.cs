using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Workshops. Every trade has its own silhouette (oven dome, smokehouse, copper still, furnace, powder tower)
/// and one large signature prop in the front right corner, which the default camera sees best.</summary>
public static partial class BuildingModels
{
    private static readonly Side[] Flanks = [Side.Right, Side.Left];

    private static void RegisterWorkshops()
    {
        Add("building_bakery", Bakery);
        Add("building_butcher", Butcher);
        Add("building_weaver", Weaver);
        Add("building_tailor", Tailor);
        Add("building_distillery", Distillery);
        Add("building_tobacco_workshop", TobaccoWorkshop);
        Add("building_stonemason", Stonemason);
        Add("building_iron_smelter", IronSmelter);
        Add("building_swordsmith", Swordsmith);
        Add("building_gunsmith", Gunsmith);
        Add("building_cannon_foundry", CannonFoundry);
        Add("building_goldsmith", Goldsmith);
        Add("building_hunting_lodge", HuntingLodge);
    }

    /// <summary>Cream house with a big domed oven at its side and bread on the counter.</summary>
    private static void Bakery(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.24f, 0, -0.34f), 1.18f, 0.98f, 0.54f, 0.68f, S.Plaster, S.RoofTile, true, S.Timbered);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.42f);
            b.Door(0.36f, 0.20f, 0.36f, S.ShutterGreen);
            b.Window(-0.22f, 0.22f, 0.42f, 0.20f);
            b.Awning(-0.22f, 0.54f, 0.66f, 0.30f);
            b.Sign(0.16f, 0.56f, S.Ochre);
        });
        b.On(h, Side.Left, () => { b.Windows(2, 0.8f, 0.22f, 0.17f, 0.20f, S.ShutterGreen); b.Window(0, 0.70f); b.CornerPosts(h.Sz, 0.10f, 0.42f); });
        b.On(h, Side.Right, () => { b.Window(0.24f, 0.24f); b.Window(0, 0.72f); b.CornerPosts(h.Sz, 0.10f, 0.42f); });
        b.On(h, Side.Back, () => b.Windows(3, 1.0f, 0.22f, 0.17f, 0.20f, S.ShutterGreen));
        b.Dormer(h, Side.Front, -0.20f, 0.26f, 0.34f);
        // The oven: brick drum, plastered dome, glowing mouth and its own stack.
        var o = new Vector3(0.62f, 0, 0.02f);
        b.M.Cylinder(o + new Vector3(0, -BuildingKit.Sink, 0), 0.31f, 0.24f + BuildingKit.Sink, S.Brick, 12, 0.31f, S.Brick);
        (float Y, float R)[] dome = [(0.24f, 0.29f), (0.36f, 0.275f), (0.46f, 0.215f), (0.53f, 0.12f), (0.56f, 0f)];
        for (var i = 0; i + 1 < dome.Length; i++) b.M.Cylinder(o + new Vector3(0, dome[i].Y, 0), dome[i].R, dome[i + 1].Y - dome[i].Y, S.PlasterWarm.Darkened(0.04f), 12, dome[i + 1].R);
        b.At(o + new Vector3(0, 0, 0.25f), 0, () =>
        {
            b.M.Box(new Vector3(0, 0.19f, 0), new Vector3(0.32f, 0.23f, 0.12f), S.Brick);
            b.M.GableRoof(new Vector3(0, 0.42f, 0), 0.32f, 0.12f, 0.07f, S.Brick, false, 0f, S.Brick);
            b.M.Box(new Vector3(0, 0.24f, 0.052f), new Vector3(0.19f, 0.15f, 0.02f), S.Char.On(Surface.Plain));
            b.M.Box(new Vector3(0, 0.24f, 0.058f), new Vector3(0.14f, 0.065f, 0.02f), S.Ember);
            b.M.Box(new Vector3(0, 0.20f, 0.09f), new Vector3(0.34f, 0.035f, 0.09f), S.StoneLight.On(Surface.Plain));
        });
        b.Chimney(o + new Vector3(0, 0.30f, -0.24f), 1.16f, S.Brick, true, 0.17f, kind: SmokeKind.Oven);
        // Counter with loaves, flour, firewood.
        b.Table(-0.46f, 0.52f, 0.50f);
        for (var i = 0; i < 5; i++) Loaf(b, -0.64f + 0.09f * i, 0.18f, 0.49f + 0.055f * (i % 2), 1f);
        for (var i = 0; i < 2; i++) Loaf(b, -0.55f + 0.09f * i, 0.225f, 0.515f, 1f);
        b.Sack(0.24f, 0.36f, 1.15f);
        b.Sack(0.38f, 0.42f, 1f);
        b.Sack(0.29f, 0.50f, 0.95f);
        b.Logs(0.66f, 0.72f, 0.34f, 2, 0.15f, 0.042f);
        b.Flag(new Vector3(-0.82f, 0, 0.80f), 0.95f, 0.28f);
        b.Bush(-0.12f, 0.80f, 0.75f);
        b.Bush(0.74f, -0.66f, 0.95f, S.LeafSun);
    }

    private static void Loaf(BuildingKit b, float x, float y, float z, float size) =>
        b.M.Lump(new Vector3(x, y + 0.022f * size, z), new Vector3(0.042f, 0.032f, 0.056f) * size, S.Ochre.Darkened(0.10f), 0, 0.05f);

    /// <summary>Gable house with a tall smokehouse, a rack of hams and a pig pen.</summary>
    private static void Butcher(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.38f, 0, -0.24f), 0.92f, 1.16f, 0.54f, 0.66f, S.PlasterRose, S.RoofBrown, false, S.Timbered);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.42f);
            b.Door(-0.26f, 0.20f, 0.36f, S.ShutterRed);
            b.Window(0.16f, 0.22f, 0.34f, 0.20f);
            b.Awning(0.16f, 0.52f, 0.50f, 0.26f);
            b.Window(0, 0.70f);
            b.Sign(-0.06f, 0.56f, S.SignalRed);
        });
        foreach (var side in Flanks) b.On(h, side, () => { b.Windows(side == Side.Left ? 3 : 2, 0.96f, 0.22f, 0.17f, 0.20f, S.ShutterRed); b.CornerPosts(h.Sz, 0.10f, 0.42f); });
        b.On(h, Side.Back, () => { b.Windows(2, 0.7f, 0.22f); b.Window(0, 0.70f); });
        b.Chimney(h, -0.32f, -0.18f, 0.12f, S.Brick, false);
        // Smokehouse: narrow, high and boarded on a stone foot, with vents that smoke.
        var smoke = b.AddHouse(new Vector3(0.58f, 0, -0.56f), 0.46f, 0.46f, 0.96f, 0.36f, S.WoodDark.Lightened(0.06f), S.RoofShingle, true, S.WoodDark, 0.08f, 0.26f);
        b.On(smoke, Side.Front, () => { b.Door(0, 0.17f, 0.34f, S.Wood); b.M.Box(new Vector3(0, 0.70f, 0.006f), new Vector3(0.20f, 0.10f, 0.03f), S.Char.On(Surface.Plain)); });
        foreach (var side in new[] { Side.Right, Side.Left, Side.Back }) b.On(smoke, side, () => b.M.Box(new Vector3(0, 0.70f, 0.006f), new Vector3(0.20f, 0.10f, 0.03f), S.Char.On(Surface.Plain)));
        b.M.Box(new Vector3(0.58f, 1.27f, -0.56f), new Vector3(0.17f, 0.12f, 0.17f), S.WoodDark);
        b.M.Pyramid(new Vector3(0.58f, 1.39f, -0.56f), 0.26f, 0.26f, 0.12f, S.RoofShingle);
        b.M.AddSmoke(new Vector3(0.58f, 1.50f, -0.56f), SmokeKind.Smokehouse);
        // Hams and sausages.
        b.Rack(0.56f, 0.04f, 0.66f, 0.50f, 0f, () =>
        {
            for (var i = 0; i < 4; i++)
            {
                var x = -0.23f + 0.155f * i;
                b.M.Box(new Vector3(x, 0.42f, 0), new Vector3(0.018f, 0.06f, 0.018f), S.Canvas.On(Surface.Plain));
                if (i == 2)
                    for (var k = 0; k < 4; k++) b.M.Lump(new Vector3(x + 0.018f * (k % 2 * 2 - 1), 0.385f - 0.062f * k, 0), new Vector3(0.030f, 0.040f, 0.030f), S.ShutterRed.On(Surface.Plain), 0, 0f);
                else
                {
                    b.M.Lump(new Vector3(x, 0.315f, 0), new Vector3(0.068f, 0.115f, 0.060f), S.Flower.Darkened(0.12f), 0, 0.06f);
                    b.M.Lump(new Vector3(x, 0.40f, 0), new Vector3(0.026f, 0.045f, 0.026f), S.Bone, 0, 0f);
                }
            }
        });
        // Chopping block.
        b.M.Cylinder(new Vector3(0.12f, -0.02f, 0.62f), 0.10f, 0.18f, S.Wood, 9, -1f, S.WoodLight);
        b.M.Lump(new Vector3(0.10f, 0.185f, 0.62f), new Vector3(0.06f, 0.03f, 0.045f), S.Flower.Darkened(0.12f), 0, 0.1f);
        b.At(new Vector3(0.17f, 0.15f, 0.60f), 0.5f, () => { b.M.Box(new Vector3(0, 0, 0), new Vector3(0.10f, 0.08f, 0.016f), S.Steel); b.M.Box(new Vector3(0.09f, 0.05f, 0), new Vector3(0.09f, 0.024f, 0.024f), S.WoodDark); });
        foreach (var (p, q) in new[] { (new Vector2(0.34f, 0.92f), new Vector2(0.93f, 0.92f)), (new Vector2(0.93f, 0.92f), new Vector2(0.93f, 0.34f)), (new Vector2(0.34f, 0.92f), new Vector2(0.34f, 0.40f)) }) b.Fence(p, q, 0.17f);
        Pig(b, 0.55f, 0.56f, 0.5f);
        Pig(b, 0.72f, 0.74f, 2.6f);
        b.Barrel(-0.80f, 0.54f);
        b.Bush(-0.74f, 0.78f, 0.8f);
    }

    private static void Pig(BuildingKit b, float x, float z, float yaw) => b.At(new Vector3(x, 0, z), yaw, () =>
    {
        var skin = S.Skin.Lerp(S.Flower.Color, 0.30f);
        foreach (var (lx, lz) in new[] { (-0.055f, -0.035f), (0.055f, -0.035f), (-0.055f, 0.035f), (0.055f, 0.035f) })
            b.M.Box(new Vector3(lx, 0, lz), new Vector3(0.026f, 0.06f, 0.026f), skin.Darkened(0.15f));
        b.M.Lump(new Vector3(0, 0.100f, 0), new Vector3(0.115f, 0.070f, 0.072f), skin, 1, 0.05f);
        b.M.Lump(new Vector3(0.120f, 0.110f, 0), new Vector3(0.050f, 0.046f, 0.046f), skin, 0, 0f);
        b.M.Box(new Vector3(0.170f, 0.085f, 0), new Vector3(0.026f, 0.036f, 0.040f), skin.Darkened(0.12f));
        foreach (var s in new[] { -1f, 1f }) b.M.Pyramid(new Vector3(0.110f, 0.142f, s * 0.030f), 0.030f, 0.026f, 0.040f, skin.Darkened(0.10f));
    });

    /// <summary>L-shaped house with wide windows, a tall drying rack with lengths of cloth and a loom.</summary>
    private static void Weaver(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.12f, 0, -0.48f), 1.42f, 0.78f, 0.52f, 0.56f, S.Plaster, S.RoofOrange);
        var wing = b.AddHouse(new Vector3(-0.50f, 0, 0.12f), 0.62f, 0.72f, 0.48f, 0.46f, S.Plaster, S.RoofOrange, false, S.Timbered, 0.08f);
        b.On(h, Side.Front, () => { b.Door(-0.02f, 0.20f, 0.35f, S.ShutterBlue); b.Window(0.38f, 0.20f, 0.34f, 0.22f, S.ShutterBlue); });
        b.On(h, Side.Right, () => { b.Window(0, 0.22f, 0.20f, 0.20f, S.ShutterBlue); b.Window(0, 0.64f, 0.16f, 0.18f); b.CornerPosts(h.Sz, 0.10f, 0.40f); });
        b.On(h, Side.Left, () => { b.Window(-0.12f, 0.22f, 0.17f, 0.20f, S.ShutterBlue); b.Window(0, 0.64f, 0.16f, 0.18f); });
        b.On(h, Side.Back, () => b.Windows(4, 1.3f, 0.22f, 0.17f, 0.20f, S.ShutterBlue));
        b.On(wing, Side.Front, () => { b.Window(0, 0.18f, 0.32f, 0.22f, S.ShutterBlue); b.Window(0, 0.58f, 0.14f, 0.15f); b.CornerPosts(wing.Sx, 0.10f, 0.36f); });
        b.On(wing, Side.Right, () => b.Window(-0.10f, 0.20f, 0.20f, 0.20f));
        b.On(wing, Side.Left, () => b.Windows(2, 0.6f, 0.20f, 0.16f, 0.20f, S.ShutterBlue));
        b.Chimney(h, 0.44f, -0.16f, 0.14f, S.Brick, kind: SmokeKind.SmallHearth);
        // Lengths of cloth drying: owner's colour, wool white, blue.
        b.Rack(0.52f, 0.12f, 0.80f, 0.74f, 0f, () =>
        {
            b.Drape(-0.26f, 0.735f, 0.20f, 0.60f, S.Cloth, true);
            b.Drape(0f, 0.735f, 0.20f, 0.52f, S.Canvas);
            b.Drape(0.26f, 0.735f, 0.20f, 0.62f, S.ShutterBlue.Lightened(0.12f).On(Surface.Cloth));
        });
        // Upright loom, the finished lower half in the owner's colour, and a spinning wheel.
        b.At(new Vector3(0.64f, 0, 0.68f), 0.35f, () =>
        {
            foreach (var x in new[] { -0.20f, 0.20f })
            {
                b.M.Box(new Vector3(x, -0.05f, 0), new Vector3(0.046f, 0.55f, 0.046f), S.Wood);
                b.M.Box(new Vector3(x, 0, 0.02f), new Vector3(0.046f, 0.040f, 0.24f), S.Wood);
            }
            b.M.LogX(new Vector3(0, 0.47f, 0), 0.036f, 0.48f, S.WoodLight);
            b.M.LogX(new Vector3(0, 0.09f, 0), 0.036f, 0.42f, S.WoodLight);
            b.M.Box(new Vector3(0, 0.28f, 0.02f), new Vector3(0.40f, 0.030f, 0.050f), S.WoodDark);
            b.Drape(0, 0.30f, 0.32f, 0.20f, S.Cloth, true);
            for (var i = 0; i < 6; i++) b.M.Box(new Vector3(-0.1375f + 0.055f * i, 0.29f, 0), new Vector3(0.022f, 0.17f, 0.018f), S.Canvas.On(Surface.Plain));
        });
        b.At(new Vector3(0.22f, 0, 0.44f), 0.2f, () =>
        {
            b.Wheel(new Vector3(0, 0.18f, 0), 0.14f);
            foreach (var z in new[] { -0.035f, 0.035f }) b.Strut(new Vector3(0.02f, 0, z), new Vector3(0, 0.19f, z), 0.026f, S.WoodLight);
            b.Strut(new Vector3(-0.10f, 0.09f, 0), new Vector3(0.24f, 0.13f, 0), 0.034f, S.WoodLight);
            b.Strut(new Vector3(0.22f, 0, 0), new Vector3(0.22f, 0.26f, 0), 0.028f, S.WoodLight);
            b.M.Lump(new Vector3(0.22f, 0.29f, 0), new Vector3(0.036f, 0.060f, 0.036f), S.Wool, 0, 0.05f);
        });
        WoolBasket(b, 0.06f, 0.70f, 1f);
        WoolBasket(b, 0.28f, 0.80f, 0.85f);
        b.Bush(-0.80f, 0.70f, 0.8f);
        b.Bush(0.80f, -0.48f, 0.8f, S.LeafSun);
    }

    private static void WoolBasket(BuildingKit b, float x, float z, float size)
    {
        b.M.Cylinder(new Vector3(x, 0, z), 0.085f * size, 0.12f * size, S.Straw.Darkened(0.12f), 9, 0.115f * size);
        b.M.Lump(new Vector3(x, 0.13f * size, z), new Vector3(0.105f, 0.060f, 0.105f) * size, S.Wool, 1, 0.10f);
    }

    /// <summary>Narrow two-storey town house with a shop window, dressed figures and a line of coats.</summary>
    private static void Tailor(BuildingKit b)
    {
        var at = new Vector3(-0.34f, 0, -0.26f);
        const float sx = 0.92f, sz = 1.04f;
        b.Walls(at, sx, sz, 0.52f, S.Plaster);
        b.Jetty(at + new Vector3(0, 0.52f, 0), sx, sz, 0.40f, S.Timbered);
        b.GableRoof(at + new Vector3(0, 0.92f, 0), sx + 0.1f, sz + 0.1f, 0.70f, S.RoofTile, S.Timbered, false);
        var h = new BuildingKit.House(at, sx + 0.1f, sz + 0.1f, 0.92f, 0.70f, false, S.RoofTile);
        b.On(at, sx, sz, Side.Front, () =>
        {
            b.Door(-0.28f, 0.20f, 0.36f, S.ShutterRed);
            b.Window(0.14f, 0.18f, 0.42f, 0.26f);
            b.Awning(0.14f, 0.52f, 0.60f, 0.28f);
        });
        b.On(h, Side.Front, () => { b.Windows(2, 0.80f, 0.60f, 0.18f, 0.21f, S.ShutterBlue, null, true); b.Window(0, 1.08f, 0.18f, 0.20f, S.ShutterBlue); });
        b.On(at, sx, sz, Side.Right, () => b.Windows(2, 0.8f, 0.22f, 0.19f, 0.20f));
        b.On(at, sx, sz, Side.Left, () => b.Windows(2, 0.8f, 0.22f, 0.19f, 0.20f));
        b.On(at, sx, sz, Side.Back, () => { b.Door(0.22f); b.Window(-0.16f, 0.22f); });
        foreach (var side in Flanks) b.On(h, side, () => b.Windows(3, 1.0f, 0.60f, 0.17f, 0.21f));
        b.On(h, Side.Back, () => { b.Windows(2, 0.76f, 0.60f); b.Window(0, 1.08f, 0.18f, 0.20f); });
        b.Chimney(h, -0.30f, -0.18f, 0.12f, S.Brick, kind: SmokeKind.SmallHearth);
        // Coats on a line, seen from the right.
        b.Rack(0.80f, -0.40f, 0.96f, 0.54f, Mathf.Pi / 2f, () =>
        {
            Coat(b, -0.30f, 0.50f, S.ShutterRed);
            Coat(b, 0f, 0.50f, S.ShutterBlue);
            Coat(b, 0.30f, 0.50f, S.Ochre.On(Surface.Cloth));
        });
        // Dressed figures in front of the shop.
        Mannequin(b, 0.40f, 0.42f, S.Cloth, true);
        Mannequin(b, 0.66f, 0.56f, S.Grape.On(Surface.Cloth).Lightened(0.10f), false);
        // Bolts of cloth on a table.
        b.Table(0.02f, 0.76f, 0.46f);
        Paint[] bolts = [S.ShutterBlue, S.Canvas, S.ShutterRed];
        for (var i = 0; i < 3; i++) b.At(new Vector3(-0.12f + 0.13f * i, 0.225f, 0.76f), Mathf.Pi / 2f, () => b.M.LogX(Vector3.Zero, 0.048f, 0.22f, bolts[i].On(Surface.Cloth), 8));
        b.Bush(-0.80f, 0.60f, 0.8f);
        b.Crate(0.42f, -0.74f, 0.20f, 0.1f);
    }

    /// <summary>Coat with sleeves hanging in the local XY plane.</summary>
    private static void Coat(BuildingKit b, float x, float top, Paint paint)
    {
        var cloth = paint.Lightened(0.14f).On(Surface.Cloth);
        b.Drape(x, top, 0.13f, 0.32f, cloth, false, 0f, 1.45f);
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(x + s * 0.055f, top - 0.03f, 0), new Vector3(x + s * 0.125f, top - 0.18f, 0.01f), 0.05f, cloth.Darkened(0.08f));
    }

    /// <summary>Tailor's dummy with a wide coat.</summary>
    private static void Mannequin(BuildingKit b, float x, float z, Paint coat, bool owner)
    {
        var mesh = owner ? b.A : b.M;
        b.M.Cylinder(new Vector3(x, 0, z), 0.020f, 0.16f, S.WoodDark, 5);
        b.M.Cylinder(new Vector3(x, 0, z), 0.075f, 0.022f, S.WoodDark, 7);
        mesh.Cylinder(new Vector3(x, 0.09f, z), 0.125f, 0.19f, coat, 9, 0.060f);
        mesh.Cylinder(new Vector3(x, 0.28f, z), 0.060f, 0.13f, coat, 9, 0.085f);
        b.M.Cylinder(new Vector3(x, 0.275f, z), 0.066f, 0.022f, S.WoodDark.On(Surface.Plain), 9);
        b.M.Cylinder(new Vector3(x, 0.41f, z), 0.026f, 0.05f, S.WoodLight.On(Surface.Plain), 6);
        b.M.Lump(new Vector3(x, 0.475f, z), Vector3.One * 0.040f, S.WoodLight.On(Surface.Plain), 0, 0f);
    }

    /// <summary>Stone still house with a big copper still over a fire, a cooling tub and stacked casks.</summary>
    private static void Distillery(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.34f, 0, -0.42f), 1.02f, 0.94f, 0.56f, 0.60f, S.Stone, S.RoofBrown, true, S.Wood);
        b.On(h, Side.Front, () => { b.Gate(-0.18f, 0.42f, 0.42f, S.ShutterGreen); b.Window(0.30f, 0.24f, 0.18f, 0.20f, null, S.WindowFrameDark); });
        b.On(h, Side.Left, () => { b.Windows(2, 0.8f, 0.24f, 0.17f, 0.20f, null, S.WindowFrameDark); b.Window(0, 0.70f); });
        b.On(h, Side.Right, () => { b.Window(0, 0.24f, 0.18f, 0.20f, null, S.WindowFrameDark); b.Window(0, 0.70f); });
        b.On(h, Side.Back, () => b.Windows(3, 0.9f, 0.24f, 0.16f, 0.20f, null, S.WindowFrameDark));
        b.Chimney(new Vector3(0.36f, -0.05f, -0.66f), 1.52f, S.Brick, true, 0.22f, kind: SmokeKind.Boiler);
        // The still.
        var p = new Vector3(0.36f, 0, 0.32f);
        b.M.Cylinder(p + new Vector3(0, -BuildingKit.Sink, 0), 0.31f, 0.20f + BuildingKit.Sink, S.Brick, 12, 0.29f, S.StoneDark);
        b.At(p + new Vector3(0, 0, 0.285f), 0, () => { b.M.Box(new Vector3(0, 0.02f, 0), new Vector3(0.18f, 0.15f, 0.05f), S.StoneDark.On(Surface.Plain)); b.M.Box(new Vector3(0, 0.03f, 0.018f), new Vector3(0.12f, 0.10f, 0.03f), S.Ember); });
        (float Y, float R)[] pot = [(0.20f, 0.24f), (0.30f, 0.285f), (0.44f, 0.27f), (0.54f, 0.19f), (0.60f, 0.09f), (0.74f, 0.065f), (0.82f, 0.10f), (0.89f, 0.065f), (0.91f, 0f)];
        for (var i = 0; i + 1 < pot.Length; i++) b.M.Cylinder(p + new Vector3(0, pot[i].Y, 0), pot[i].R, pot[i + 1].Y - pot[i].Y, S.Copper, 12, pot[i + 1].R);
        b.M.Cylinder(p + new Vector3(0, 0.36f, 0), 0.292f, 0.030f, S.Bronze, 12);
        // Swan neck down into the cooling tub.
        var tub = new Vector3(0.76f, 0, -0.10f);
        Vector3[] neck = [p + new Vector3(0, 0.82f, 0), new Vector3(0.52f, 0.86f, 0.14f), new Vector3(0.68f, 0.72f, -0.02f), new Vector3(0.76f, 0.44f, -0.10f)];
        for (var i = 0; i + 1 < neck.Length; i++) b.Strut(neck[i], neck[i + 1], 0.060f - 0.008f * i, S.Copper);
        b.M.Cylinder(tub + new Vector3(0, -0.05f, 0), 0.175f, 0.45f, S.Wood, 11, 0.155f, S.Pool);
        foreach (var y in new[] { 0.08f, 0.30f }) b.M.Cylinder(tub + new Vector3(0, y, 0), 0.178f, 0.026f, S.Iron, 11, 0.174f);
        // Casks.
        foreach (var x in new[] { -0.76f, -0.55f, -0.34f }) b.Cask(new Vector3(x, 0.10f, 0.48f), 1f, Mathf.Pi / 2f);
        foreach (var x in new[] { -0.655f, -0.445f }) b.Cask(new Vector3(x, 0.275f, 0.48f), 1f, Mathf.Pi / 2f);
        b.Barrel(-0.10f, 0.72f);
        b.Barrel(0.08f, 0.80f, 0.9f);
        b.Flag(new Vector3(-0.84f, 0, 0.82f), 0.95f, 0.28f);
        b.Bush(0.78f, 0.78f, 0.8f);
        b.Bush(0.76f, -0.72f, 0.9f, S.LeafSun);
    }

    /// <summary>Long open drying barn full of hanging leaves beside a small rolling house.</summary>
    private static void TobaccoWorkshop(BuildingKit b)
    {
        var barn = new Vector3(0.50f, 0, -0.44f);
        b.OpenShed(barn, 0.74f, 0.80f, 0.62f, 0.54f, S.RoofShingle, false, S.WoodLight, 2);
        b.M.Box(barn + new Vector3(0, -0.06f, 0), new Vector3(0.66f, 0.09f, 0.72f), S.Wood);
        Leaves(b, barn + new Vector3(0, 0, 0.35f), 0.60f, 0.56f, 0f, 3);
        Leaves(b, barn + new Vector3(0.33f, 0, 0), 0.64f, 0.56f, Mathf.Pi / 2f, 5);
        // Racks with bundles of leaves in the open: green in front, cured behind.
        b.Rack(0.52f, 0.26f, 0.80f, 0.56f);
        Leaves(b, new Vector3(0.52f, 0, 0.26f), 0.72f, 0.54f, 0f, 1);
        b.Rack(0.52f, 0.56f, 0.80f, 0.46f);
        Leaves(b, new Vector3(0.52f, 0, 0.56f), 0.72f, 0.44f, 0f, 0);
        var h = b.AddHouse(new Vector3(-0.42f, 0, -0.42f), 0.84f, 0.86f, 0.52f, 0.60f, S.PlasterWarm, S.RoofTile, true, S.Timbered);
        b.On(h, Side.Front, () => { b.Door(0.18f, 0.20f, 0.36f, S.ShutterGreen); b.Window(-0.18f, 0.22f, 0.20f, 0.20f, S.ShutterGreen); b.CornerPosts(h.Sx, 0.10f, 0.40f); b.Sign(0.36f, 0.54f, S.TobaccoLeaf); });
        b.On(h, Side.Left, () => { b.Windows(2, 0.7f, 0.22f, 0.17f, 0.20f, S.ShutterGreen); b.Window(0, 0.68f); b.CornerPosts(h.Sz, 0.10f, 0.40f); });
        b.On(h, Side.Right, () => b.Window(0, 0.68f));
        b.On(h, Side.Back, () => b.Windows(2, 0.7f, 0.22f, 0.17f, 0.20f, S.ShutterGreen));
        b.Chimney(h, -0.20f, 0.16f, 0.14f, S.Brick, kind: SmokeKind.Tobacco);
        // Pressed bales, a rolling table and a bed with young plants.
        Bale(b, -0.24f, 0.38f, 0, 0.1f);
        Bale(b, -0.02f, 0.42f, 0, -0.15f);
        Bale(b, -0.13f, 0.40f, 0.16f, 0.3f);
        b.Bed(-0.60f, 0.58f, 0.46f, 0.36f, S.TobaccoLeaf);
        b.Table(-0.04f, 0.76f, 0.38f);
        for (var i = 0; i < 4; i++) b.M.Box(new Vector3(-0.15f + 0.07f * i, 0.18f, 0.76f), new Vector3(0.036f, 0.034f, 0.12f), S.TobaccoDry.On(Surface.Plain).Darkened(0.05f * (i % 2)));
        b.Barrel(0.34f, 0.82f);
        b.Flag(new Vector3(-0.88f, 0, 0.86f), 0.90f, 0.26f);
        b.Bush(0.78f, 0.82f, 0.65f);
    }

    /// <summary>Row of hanging tobacco bundles; <paramref name="green"/> 0 = fresh, 1 = cured, more = mixed.</summary>
    private static void Leaves(BuildingKit b, Vector3 at, float length, float top, float yaw, int green) => b.At(at, yaw, () =>
    {
        var n = Mathf.RoundToInt(length / 0.12f);
        for (var i = 0; i < n; i++)
        {
            var fresh = green == 0 || (green > 1 && i % green == 0);
            var leaf = fresh ? S.TobaccoLeaf.Lightened(0.05f * (i % 2)) : S.TobaccoDry.On(Surface.Foliage).Lightened(0.04f + 0.08f * (i % 3));
            var x = ((i + 0.5f) / n - 0.5f) * length;
            b.M.Lump(new Vector3(x, top - 0.13f, 0), new Vector3(0.056f, 0.120f, 0.045f), leaf, 0, 0.14f, i + 1);
            b.M.Lump(new Vector3(x + 0.012f, top - 0.235f - 0.02f * (i % 2), 0.012f), new Vector3(0.040f, 0.095f, 0.036f), leaf.Darkened(0.08f), 0, 0.16f, i + 7);
        }
    });

    private static void Bale(BuildingKit b, float x, float z, float y, float yaw) => b.At(new Vector3(x, y, z), yaw, () =>
    {
        b.M.Box(Vector3.Zero, new Vector3(0.20f, 0.155f, 0.17f), S.TobaccoDry.On(Surface.Thatch));
        foreach (var s in new[] { -0.055f, 0.055f }) b.M.Box(new Vector3(s, -0.002f, 0), new Vector3(0.022f, 0.163f, 0.178f), S.Canvas.On(Surface.Plain).Darkened(0.1f));
    });

    /// <summary>Small stone lodge with an open work shed, a tripod hoist with a block and a statue in progress.</summary>
    private static void Stonemason(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.48f, 0, -0.44f), 0.74f, 0.88f, 0.54f, 0.54f, S.StoneLight, S.RoofOrange, false);
        b.On(h, Side.Front, () => { b.Door(-0.12f, 0.20f, 0.36f); b.Window(0.20f, 0.24f, 0.16f, 0.19f); b.Window(0, 0.68f, 0.16f, 0.17f); });
        b.On(h, Side.Left, () => b.Windows(2, 0.8f, 0.24f, 0.17f, 0.20f, S.ShutterGreen));
        b.On(h, Side.Back, () => { b.Windows(2, 0.6f, 0.24f, 0.16f, 0.20f); b.Window(0, 0.68f, 0.16f, 0.17f); });
        b.Chimney(h, -0.22f, -0.14f, 0.12f, S.StoneDark, false);
        // Work shed against the lodge.
        foreach (var x in new[] { 0.10f, 0.50f, 0.90f }) b.M.Box(new Vector3(x, -BuildingKit.Sink, -0.12f), new Vector3(0.055f, 0.46f + BuildingKit.Sink, 0.055f), S.TimberFrame);
        foreach (var x in new[] { 0.50f, 0.90f }) b.M.Box(new Vector3(x, -BuildingKit.Sink, -0.80f), new Vector3(0.055f, 0.74f + BuildingKit.Sink, 0.055f), S.TimberFrame);
        b.M.Box(new Vector3(0.42f, -BuildingKit.Sink, -0.82f), new Vector3(1.00f, 0.42f + BuildingKit.Sink, 0.05f), S.Wood);
        b.At(new Vector3(0.42f, 0.44f, -0.46f), 0, () => b.LeanRoof(Vector3.Zero, 1.06f, 0.82f, 0.32f, S.RoofShingle));
        Block(b, 0.36f, -0.44f, 0.26f, 0.22f, 0.20f, 0f, 0.1f);
        Block(b, 0.70f, -0.36f, 0.22f, 0.18f, 0.22f, 0f, -0.2f);
        // Tripod hoist with a squared block.
        var top = new Vector3(0.52f, 1.02f, 0.34f);
        foreach (var foot in new[] { new Vector3(0.20f, -0.08f, 0.56f), new Vector3(0.88f, -0.08f, 0.52f), new Vector3(0.56f, -0.08f, 0.02f) }) b.Strut(foot, top + (foot - top) * -0.05f, 0.052f, S.Wood);
        b.M.Lump(top + new Vector3(0, -0.06f, 0), Vector3.One * 0.055f, S.Iron, 0, 0f);
        b.Strut(top + new Vector3(0, -0.06f, 0), new Vector3(top.X, 0.50f, top.Z), 0.022f, S.Canvas.On(Surface.Plain).Darkened(0.25f));
        foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(top.X, 0.58f, top.Z), new Vector3(top.X + s * 0.13f, 0.42f, top.Z), 0.020f, S.Canvas.On(Surface.Plain).Darkened(0.25f));
        b.M.Box(new Vector3(top.X, 0.22f, top.Z), new Vector3(0.30f, 0.20f, 0.22f), S.StoneLight.On(Surface.Plain));
        // Finished blocks, column drums.
        Block(b, 0.50f, 0.80f, 0.26f, 0.15f, 0.18f, 0f, 0.05f);
        Block(b, 0.78f, 0.80f, 0.24f, 0.15f, 0.18f, 0f, -0.08f);
        Block(b, 0.64f, 0.80f, 0.24f, 0.14f, 0.17f, 0.15f, 0.12f);
        // Statue half out of the block.
        var st = new Vector3(-0.32f, 0, 0.46f);
        b.M.Box(st + new Vector3(0, -0.05f, 0), new Vector3(0.30f, 0.15f, 0.30f), S.Stone.On(Surface.Plain));
        b.M.Stone(st + new Vector3(0, 0.19f, 0), new Vector3(0.14f, 0.15f, 0.13f), S.StoneLight.On(Surface.Rock), 4);
        var marble = S.StoneLight.On(Surface.Plain).Lightened(0.10f);
        b.M.TaperedBox(st + new Vector3(0, 0.24f, 0), new Vector2(0.17f, 0.14f), new Vector2(0.12f, 0.10f), 0.16f, marble);
        b.M.TaperedBox(st + new Vector3(0, 0.40f, 0), new Vector2(0.12f, 0.10f), new Vector2(0.20f, 0.11f), 0.14f, marble);
        b.M.Lump(st + new Vector3(0, 0.615f, 0), new Vector3(0.056f, 0.068f, 0.056f), marble, 1, 0f);
        b.Strut(st + new Vector3(0.09f, 0.52f, 0), st + new Vector3(0.19f, 0.68f, 0.03f), 0.050f, marble);
        b.Strut(st + new Vector3(-0.09f, 0.52f, 0), st + new Vector3(-0.10f, 0.34f, 0.05f), 0.050f, marble);
        foreach (var (x, y) in new[] { (-0.72f, 0f), (-0.72f, 0.13f) }) b.M.Cylinder(new Vector3(x, y, 0.34f), 0.12f, 0.125f, S.StoneLight.On(Surface.Plain).Darkened(y * 0.3f), 10);
        b.M.Cylinder(new Vector3(-0.60f, 0, 0.66f), 0.12f, 0.125f, S.StoneLight.On(Surface.Plain), 10);
        b.Stones(0.04f, 0.66f, 0.8f, S.StoneLight.On(Surface.Rock));
        b.Flag(new Vector3(-0.86f, 0, 0.84f), 0.90f, 0.26f);
        b.Bush(-0.06f, 0.84f, 0.6f);
    }

    private static void Block(BuildingKit b, float x, float z, float sx, float sy, float sz, float y, float yaw) =>
        b.At(new Vector3(x, y, z), yaw, () => b.M.Box(Vector3.Zero, new Vector3(sx, sy, sz), S.StoneLight.On(Surface.Plain).Darkened(0.04f), S.StoneLight.On(Surface.Plain)));

    /// <summary>Massive blast furnace with a charging ramp and a stream of molten iron.</summary>
    private static void IronSmelter(BuildingKit b)
    {
        // Furnace.
        var f = new Vector3(0.20f, 0, -0.38f);
        b.M.Box(f + new Vector3(0, -BuildingKit.Sink, 0), new Vector3(0.90f, 0.12f + BuildingKit.Sink, 0.90f), S.StoneDark);
        b.M.TaperedBox(f + new Vector3(0, 0.10f, 0), new Vector2(0.84f, 0.84f), new Vector2(0.54f, 0.54f), 0.98f, S.Stone.Darkened(0.10f));
        foreach (var (y, w) in new[] { (0.40f, 0.765f), (0.76f, 0.655f) }) b.M.Box(f + new Vector3(0, y, 0), new Vector3(w, 0.045f, w), S.Iron);
        b.M.Box(f + new Vector3(0, 1.07f, 0), new Vector3(0.66f, 0.06f, 0.66f), S.StoneDark);
        b.M.TaperedBox(f + new Vector3(0, 1.13f, 0), new Vector2(0.44f, 0.44f), new Vector2(0.34f, 0.34f), 0.28f, S.Brick);
        b.M.Box(f + new Vector3(0, 1.40f, 0), new Vector3(0.40f, 0.045f, 0.40f), S.Brick.Lightened(0.08f), S.Char.On(Surface.Plain));
        b.M.Box(f + new Vector3(0, 1.41f, 0), new Vector3(0.22f, 0.045f, 0.22f), S.Ember);
        b.M.AddSmoke(f + new Vector3(0, 1.50f, 0), SmokeKind.Furnace);
        // Tap hole with the stream into sand moulds.
        b.At(f + new Vector3(0, 0, 0.40f), 0, () =>
        {
            b.M.Box(new Vector3(0, -0.05f, 0), new Vector3(0.44f, 0.43f, 0.12f), S.Brick);
            b.M.GableRoof(new Vector3(0, 0.38f, 0), 0.44f, 0.12f, 0.12f, S.Brick, false, 0f, S.Brick);
            b.M.Box(new Vector3(0, 0, 0.055f), new Vector3(0.26f, 0.28f, 0.02f), S.Char.On(Surface.Plain));
            b.M.Box(new Vector3(0, 0, 0.062f), new Vector3(0.18f, 0.17f, 0.02f), S.Ember);
        });
        b.M.Box(new Vector3(0.20f, -0.05f, 0.42f), new Vector3(0.40f, 0.075f, 0.62f), S.SoilPatch);
        b.M.Box(new Vector3(0.20f, -0.05f, 0.36f), new Vector3(0.045f, 0.090f, 0.56f), S.Ember);
        for (var i = 0; i < 3; i++) b.M.Box(new Vector3(0.20f, -0.05f, 0.36f + 0.13f * i), new Vector3(0.30f, 0.088f, 0.040f), S.Ember);
        // Charging ramp along the right side.
        const float rx = 0.80f;
        Vector3 low = new(rx, 0.02f, 0.88f), high = new(rx, 0.98f, -0.30f);
        for (var i = 0; i < 9; i++)
        {
            Vector3 p = low.Lerp(high, i / 9f), q = low.Lerp(high, (i + 1) / 9f - 0.012f);
            var side = new Vector3(0.115f, 0, 0);
            var down = new Vector3(0, -0.035f, 0);
            var mid = (p + q) / 2f + down / 2f;
            b.M.Quad(p - side, p + side, q + side, q - side, S.WoodLight.Darkened(0.05f * (i % 2)), mid);
            b.M.Quad(p - side + down, p + side + down, q + side + down, q - side + down, S.WoodDark, mid);
            b.M.Quad(p - side, q - side, q - side + down, p - side + down, S.WoodDark, mid);
            b.M.Quad(p + side, q + side, q + side + down, p + side + down, S.WoodDark, mid);
        }
        b.M.Box(new Vector3(0.70f, 0.955f, -0.42f), new Vector3(0.44f, 0.045f, 0.28f), S.WoodLight);
        foreach (var t in new[] { 0.34f, 0.67f, 1f })
        foreach (var s in new[] { -1f, 1f })
        {
            var p = low.Lerp(high, t);
            b.M.Box(new Vector3(p.X + s * 0.09f, -BuildingKit.Sink, p.Z), new Vector3(0.042f, p.Y + BuildingKit.Sink - 0.03f, 0.042f), S.TimberFrame);
        }
        for (var i = 0; i < 4; i++) b.M.Stone(new Vector3(0.70f + 0.07f * (i % 2), 1.03f, -0.46f + 0.05f * i), Vector3.One * (0.060f + 0.01f * (i % 2)), S.OreIron, i + 3);
        // Low store house at the left.
        var h = b.AddHouse(new Vector3(-0.60f, 0, -0.40f), 0.54f, 0.92f, 0.44f, 0.40f, S.Stone, S.RoofSlate, false, S.Wood, 0.07f);
        b.On(h, Side.Front, () => { b.Gate(0, 0.30f, 0.34f); b.Window(0, 0.52f, 0.13f, 0.13f, null, S.WindowFrameDark); });
        b.On(h, Side.Left, () => b.Windows(2, 0.8f, 0.20f, 0.17f, 0.17f, null, S.WindowFrameDark));
        b.On(h, Side.Back, () => b.Window(0, 0.20f, 0.17f, 0.17f, null, S.WindowFrameDark));
        // Ore, coal, bars.
        b.Heap(-0.62f, 0.40f, 1f, S.OreIron, 2);
        b.Heap(-0.30f, 0.62f, 0.9f, S.Coal, 5);
        for (var i = 0; i < 3; i++) for (var k = 0; k < 3 - i; k++)
            b.M.Box(new Vector3(0.52f, 0.05f * i, 0.62f + 0.075f * k + 0.037f * i), new Vector3(0.24f, 0.045f, 0.060f), S.Steel.Darkened(0.06f * (k % 2)));
        b.Flag(new Vector3(-0.84f, 0, 0.84f), 0.90f, 0.26f);
    }

    /// <summary>Stone smithy under a hipped slate roof with a bottle-shaped forge and a rack of swords.</summary>
    private static void Swordsmith(BuildingKit b)
    {
        var h = b.AddHipHouse(new Vector3(-0.32f, 0, -0.34f), 1.04f, 0.98f, 0.60f, 0.62f, S.StoneLight, S.RoofSlate);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.24f, 0.22f, 0.38f, S.ShutterRed);
            b.Window(0.20f, 0.24f, 0.20f, 0.21f, S.ShutterRed, S.WindowFrameDark);
            b.CornerPosts(h.Sx, 0.10f, 0.46f, S.StoneDark);
            b.Banner(-0.02f, 0.54f, 0.13f, 0.30f);
        });
        b.On(h, Side.Left, () => { b.Windows(2, 0.8f, 0.24f, 0.17f, 0.21f, S.ShutterRed, S.WindowFrameDark); b.CornerPosts(h.Sz, 0.10f, 0.46f, S.StoneDark); });
        b.On(h, Side.Right, () => { b.Window(0.30f, 0.24f, 0.17f, 0.21f, null, S.WindowFrameDark); b.CornerPosts(h.Sz, 0.10f, 0.46f, S.StoneDark); });
        b.On(h, Side.Back, () => b.Windows(3, 0.94f, 0.24f, 0.17f, 0.21f, null, S.WindowFrameDark));
        // Forge.
        var f = new Vector3(0.52f, 0, -0.26f);
        (float Y, float R)[] bottle = [(-BuildingKit.Sink, 0.36f), (0.44f, 0.34f), (0.72f, 0.24f), (0.96f, 0.14f), (1.40f, 0.115f)];
        for (var i = 0; i + 1 < bottle.Length; i++) b.M.Cylinder(f + new Vector3(0, bottle[i].Y, 0), bottle[i].R, bottle[i + 1].Y - bottle[i].Y, i < 1 ? S.StoneDark : S.Brick, 12, bottle[i + 1].R);
        b.M.Cylinder(f + new Vector3(0, 0.43f, 0), 0.365f, 0.045f, S.StoneLight.On(Surface.Plain), 12);
        b.M.Cylinder(f + new Vector3(0, 1.39f, 0), 0.150f, 0.045f, S.StoneLight.On(Surface.Plain), 10, -1f, S.Char.On(Surface.Plain));
        b.M.AddSmoke(f + new Vector3(0, 1.46f, 0), SmokeKind.Forge);
        b.At(f + new Vector3(0, 0, 0.325f), 0, () =>
        {
            b.M.Box(new Vector3(0, 0.02f, 0), new Vector3(0.36f, 0.33f, 0.08f), S.StoneLight.On(Surface.Plain));
            b.M.GableRoof(new Vector3(0, 0.35f, 0), 0.36f, 0.08f, 0.09f, S.StoneLight.On(Surface.Plain), false, 0f, S.StoneLight.On(Surface.Plain));
            b.M.Box(new Vector3(0, 0.08f, 0.034f), new Vector3(0.25f, 0.25f, 0.02f), S.Char.On(Surface.Plain));
            b.M.Box(new Vector3(0, 0.08f, 0.042f), new Vector3(0.21f, 0.11f, 0.02f), S.Ember);
        });
        b.Anvil(0.44f, 0.36f);
        // Rack with swords and a shield in the owner's colour.
        b.Rack(0.42f, 0.76f, 0.78f, 0.40f, 0f, () =>
        {
            b.M.Box(new Vector3(0, 0.06f, 0.02f), new Vector3(0.74f, 0.034f, 0.09f), S.Wood);
            for (var i = 0; i < 4; i++) Sword(b, new Vector3(-0.29f + 0.135f * i, 0.08f, 0.050f), 0.52f);
            b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0.26f, 0.25f, 0.02f)), () => b.M.Cylinder(Vector3.Zero, 0.125f, 0.035f, S.Iron, 12));
            b.A.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0.26f, 0.25f, 0.03f)), () => b.A.Cylinder(Vector3.Zero, 0.105f, 0.035f, S.Cloth, 12));
            b.M.Lump(new Vector3(0.26f, 0.25f, 0.07f), Vector3.One * 0.036f, S.Gold, 0, 0f);
        });
        b.Grindstone(-0.30f, 0.56f, 0.35f);
        b.Barrel(-0.72f, 0.36f);
        for (var i = 0; i < 3; i++) b.M.Box(new Vector3(-0.68f, 0.04f * i, 0.66f + 0.02f * i), new Vector3(0.32f, 0.036f, 0.05f), S.Steel.Darkened(0.1f));
        b.Bush(-0.80f, 0.84f, 0.65f);
        b.Bush(0.80f, -0.74f, 0.9f, S.LeafSun);
    }

    /// <summary>Upright sword, hilt up.</summary>
    private static void Sword(BuildingKit b, Vector3 at, float length)
    {
        b.M.TaperedBox(at, new Vector2(0.026f, 0.018f), new Vector2(0.062f, 0.022f), length * 0.70f, S.Steel.Lightened(0.35f));
        b.M.Box(at + new Vector3(0, length * 0.70f, 0), new Vector3(0.125f, 0.030f, 0.034f), S.Gold);
        b.M.Box(at + new Vector3(0, length * 0.75f, 0), new Vector3(0.024f, length * 0.16f, 0.024f), S.WoodDark.On(Surface.Plain));
        b.M.Lump(at + new Vector3(0, length * 0.94f, 0), Vector3.One * 0.022f, S.Gold, 0, 0f);
    }

    /// <summary>Half-timbered house with a round powder tower, muskets on a rack and a target.</summary>
    private static void Gunsmith(BuildingKit b)
    {
        var at = new Vector3(0.04f, 0, -0.44f);
        const float sx = 1.36f, sz = 0.80f;
        b.Walls(at, sx, sz, 0.50f, S.Stone);
        b.Jetty(at + new Vector3(0, 0.50f, 0), sx, sz, 0.34f, S.Timbered);
        b.GableRoof(at + new Vector3(0, 0.84f, 0), sx + 0.1f, sz + 0.1f, 0.54f, S.RoofSlate, S.Timbered);
        var h = new BuildingKit.House(at, sx + 0.1f, sz + 0.1f, 0.84f, 0.54f, true, S.RoofSlate);
        b.On(at, sx, sz, Side.Front, () => { b.Gate(0.24f, 0.44f, 0.38f, S.ShutterGreen); b.Window(-0.16f, 0.22f, 0.20f, 0.20f, null, S.WindowFrameDark); });
        b.On(h, Side.Front, () => b.Windows(4, 1.30f, 0.57f, 0.17f, 0.19f));
        foreach (var side in Flanks)
        {
            b.On(at, sx, sz, side, () => b.Windows(2, 0.6f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark));
            b.On(h, side, () => { b.Windows(2, 0.66f, 0.57f, 0.17f, 0.19f); b.Window(0, 0.96f, 0.15f, 0.17f); });
        }
        b.On(at, sx, sz, Side.Back, () => b.Windows(3, 1.2f, 0.22f, 0.17f, 0.20f, null, S.WindowFrameDark));
        b.On(h, Side.Back, () => b.Windows(4, 1.30f, 0.57f, 0.17f, 0.19f));
        b.Chimney(h, 0.40f, -0.18f, 0.16f, S.Brick, kind: SmokeKind.Forge);
        // Powder tower: thick stone, tiny openings, red door.
        var t = new Vector3(-0.60f, 0, 0.28f);
        b.M.Cylinder(t + new Vector3(0, -BuildingKit.Sink, 0), 0.30f, 0.12f + BuildingKit.Sink, S.StoneDark, 11);
        b.M.Cylinder(t + new Vector3(0, 0.12f, 0), 0.275f, 0.60f, S.StoneLight, 11, 0.255f);
        b.Spire(t + new Vector3(0, 0.72f, 0), 0.325f, 0.50f, S.RoofSlate, 11);
        b.On(t, 0.54f, 0.54f, Side.Front, () => b.Door(0, 0.18f, 0.34f, S.ShutterRed));
        b.On(t, 0.53f, 0.53f, Side.Right, () => b.M.Box(new Vector3(0, 0.40f, -0.01f), new Vector3(0.06f, 0.14f, 0.03f), S.Char.On(Surface.Plain)));
        b.On(t, 0.53f, 0.53f, Side.Left, () => b.M.Box(new Vector3(0, 0.40f, -0.01f), new Vector3(0.06f, 0.14f, 0.03f), S.Char.On(Surface.Plain)));
        // Muskets.
        b.Rack(0.22f, 0.44f, 0.62f, 0.36f, 0f, () =>
        {
            b.M.Box(new Vector3(0, 0.03f, 0.06f), new Vector3(0.58f, 0.034f, 0.12f), S.Wood);
            for (var i = 0; i < 5; i++) Musket(b, new Vector3(-0.22f + 0.11f * i, 0.05f, 0.09f));
        });
        // Target.
        b.At(new Vector3(0.76f, 0, 0.44f), Mathf.Pi / 4f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.15f, -0.05f, 0.04f), new Vector3(s * 0.03f, 0.52f, -0.04f), 0.036f, S.Wood);
            b.Strut(new Vector3(0, -0.05f, -0.18f), new Vector3(0, 0.50f, -0.04f), 0.036f, S.Wood);
            var disc = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f - 0.12f), new Vector3(0, 0.31f, 0.02f));
            b.M.Placed(disc, () =>
            {
                b.M.Cylinder(Vector3.Zero, 0.185f, 0.050f, S.Straw.Darkened(0.1f).On(Surface.Plain), 14);
                b.M.Cylinder(new Vector3(0, 0.050f, 0), 0.165f, 0.006f, S.Canvas.On(Surface.Plain), 14);
                b.M.Cylinder(new Vector3(0, 0.056f, 0), 0.115f, 0.006f, S.SignalRed, 14);
                b.M.Cylinder(new Vector3(0, 0.062f, 0), 0.070f, 0.006f, S.Canvas.On(Surface.Plain), 12);
                b.M.Cylinder(new Vector3(0, 0.068f, 0), 0.032f, 0.006f, S.SignalRed, 10);
            });
        });
        // Powder kegs, balls, flag.
        b.Barrel(-0.24f, 0.74f, 0.9f);
        b.Barrel(-0.06f, 0.80f, 0.9f);
        b.Barrel(-0.15f, 0.76f, 0.85f, 0.18f);
        b.Crate(0.32f, 0.78f, 0.20f, 0.3f);
        b.Flag(new Vector3(-0.84f, 0, 0.84f), 0.80f, 0.26f);
        b.Bush(0.80f, 0.80f, 0.7f);
    }

    private static void Musket(BuildingKit b, Vector3 at)
    {
        b.Strut(at, at + new Vector3(0, 0.13f, -0.025f), 0.048f, S.Wood.Lightened(0.05f));
        b.Strut(at + new Vector3(0, 0.12f, -0.022f), at + new Vector3(0, 0.36f, -0.075f), 0.030f, S.Wood.On(Surface.Plain));
        b.Strut(at + new Vector3(0, 0.14f, -0.005f), at + new Vector3(0, 0.45f, -0.075f), 0.022f, S.Steel);
    }

    /// <summary>Fresh bronze: brighter and yellower than <see cref="ArtStyle.Bronze"/>, which reads as wood on large parts.</summary>
    private static readonly Paint Gunmetal = S.Bronze.Lerp(S.Gold.Color, 0.38f);

    /// <summary>Brick foundry hall with a smoke lantern, a round furnace, a casting pit and finished cannons.</summary>
    private static void CannonFoundry(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.38f, 0, -0.68f), 1.92f, 1.26f, 0.82f, 0.74f, S.Brick, S.RoofSlate, true, null, 0.09f, 0.14f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.14f, 0.66f, S.StoneLight.On(Surface.Plain));
            b.Gate(0.10f, 0.52f, 0.58f, S.Wood, true);
            b.M.Box(new Vector3(0.10f, 0.12f, 0.022f), new Vector3(0.40f, 0.16f, 0.02f), S.Ember);
            foreach (var x in new[] { -0.70f, -0.36f, 0.62f }) b.ArchWindow(x, 0.26f, 0.17f, 0.30f);
            b.Banner(0.36f + 0.02f, 0.76f, 0.13f, 0.34f);
        });
        b.On(h, Side.Left, () => { b.CornerPosts(h.Sz, 0.14f, 0.66f, S.StoneLight.On(Surface.Plain)); foreach (var x in new[] { -0.34f, 0f, 0.34f }) b.ArchWindow(x, 0.26f, 0.17f, 0.30f); b.Window(0, 0.98f, 0.24f, 0.22f, null, S.WindowFrameDark); });
        b.On(h, Side.Right, () => { b.CornerPosts(h.Sz, 0.14f, 0.66f, S.StoneLight.On(Surface.Plain)); b.ArchWindow(-0.36f, 0.26f, 0.17f, 0.30f); b.Window(0, 0.98f, 0.24f, 0.22f, null, S.WindowFrameDark); });
        b.On(h, Side.Back, () => { b.CornerPosts(h.Sx, 0.14f, 0.66f, S.StoneLight.On(Surface.Plain)); for (var i = 0; i < 5; i++) b.ArchWindow(-0.72f + 0.36f * i, 0.26f, 0.17f, 0.30f); });
        // Smoke lantern on the ridge.
        var r = new Vector3(-0.38f, h.Ridge - 0.12f, -0.68f);
        b.M.Box(r, new Vector3(0.90f, 0.26f, 0.32f), S.WoodDark);
        for (var i = 0; i < 5; i++) foreach (var s in new[] { -1f, 1f }) b.M.Box(r + new Vector3(-0.34f + 0.17f * i, 0.13f, s * 0.162f), new Vector3(0.11f, 0.10f, 0.012f), S.Char.On(Surface.Plain));
        b.GableRoof(r + new Vector3(0, 0.26f, 0), 0.90f, 0.32f, 0.20f, S.RoofSlate, S.WoodDark, true, 0.06f, 0.05f);
        b.M.AddSmoke(r + new Vector3(-0.2f, 0.52f, 0), SmokeKind.Vent);
        // Round furnace with a high stack.
        var f = new Vector3(0.98f, 0, -0.80f);
        (float Y, float R)[] stack = [(-BuildingKit.Sink, 0.44f), (0.70f, 0.40f), (0.98f, 0.22f), (2.05f, 0.165f)];
        for (var i = 0; i + 1 < stack.Length; i++) b.M.Cylinder(f + new Vector3(0, stack[i].Y, 0), stack[i].R, stack[i + 1].Y - stack[i].Y, i == 0 ? S.StoneDark : S.Brick, 12, stack[i + 1].R);
        foreach (var (y, w) in new[] { (0.34f, 0.432f), (0.69f, 0.42f) }) b.M.Cylinder(f + new Vector3(0, y, 0), w, 0.045f, S.Iron, 12);
        b.M.Cylinder(f + new Vector3(0, 2.02f, 0), 0.21f, 0.07f, S.StoneLight.On(Surface.Plain), 12, -1f, S.Char.On(Surface.Plain));
        b.M.AddSmoke(f + new Vector3(0, 2.12f, 0), SmokeKind.Furnace);
        b.At(f + new Vector3(0, 0, 0.40f), 0, () =>
        {
            b.M.Box(new Vector3(0, -0.05f, 0), new Vector3(0.42f, 0.45f, 0.12f), S.Brick);
            b.M.GableRoof(new Vector3(0, 0.40f, 0), 0.42f, 0.12f, 0.12f, S.Brick, false, 0f, S.Brick);
            b.M.Box(new Vector3(0, 0.02f, 0.055f), new Vector3(0.27f, 0.31f, 0.02f), S.Char.On(Surface.Plain));
            b.M.Box(new Vector3(0, 0.02f, 0.062f), new Vector3(0.21f, 0.20f, 0.02f), S.Ember);
        });
        // Casting pit with standing moulds under a hoist.
        b.M.Box(new Vector3(0.98f, -0.05f, 0.24f), new Vector3(0.72f, 0.10f, 0.62f), S.StoneDark, S.SoilPatch);
        b.M.Box(new Vector3(0.98f, -0.02f, -0.10f), new Vector3(0.060f, 0.095f, 0.48f), S.Ember);
        foreach (var x in new[] { 0.80f, 1.14f })
        {
            b.M.Cylinder(new Vector3(x, 0.04f, 0.24f), 0.105f, 0.30f, S.Mud.Darkened(0.08f), 9, 0.085f, S.Ember);
            foreach (var y in new[] { 0.10f, 0.24f }) b.M.Cylinder(new Vector3(x, y, 0.24f), 0.106f, 0.024f, S.Iron, 9);
        }
        foreach (var x in new[] { 0.60f, 1.36f })
        foreach (var s in new[] { -1f, 1f })
            b.Strut(new Vector3(x, -0.10f, 0.28f + s * 0.24f), new Vector3(x, 1.00f, 0.28f + s * 0.02f), 0.060f, S.Wood);
        b.M.Box(new Vector3(0.98f, 0.96f, 0.28f), new Vector3(0.88f, 0.075f, 0.075f), S.WoodDark);
        b.Strut(new Vector3(0.98f, 0.96f, 0.28f), new Vector3(0.98f, 0.70f, 0.28f), 0.026f, S.Iron);
        b.M.Placed(new Vector3(0.98f, 0, 0.28f), 0, () => b.CannonBarrel(new Vector3(-0.26f, 0.62f, 0), 0.54f, Gunmetal));
        // Finished guns and shot.
        b.Cannon(-0.96f, 0.44f, 0.12f, 1.08f, Gunmetal);
        b.Cannon(-0.88f, 0.86f, 0.05f, 1.08f, Gunmetal);
        b.Cannon(-0.10f, 0.90f, -0.15f, 1.08f, S.Iron.Lightened(0.08f));
        ShotPile(b, 0.42f, 1.10f, 0.055f);
        ShotPile(b, 0.72f, 1.16f, 0.048f);
        b.Heap(1.18f, 0.96f, 1f, S.Coal, 3);
        b.Flag(new Vector3(-1.32f, 0, 1.30f), 1.25f, 0.36f);
        b.Bush(-0.40f, 1.26f, 0.8f);
        b.Bush(-1.24f, 0.16f, 0.8f, S.LeafSun);
    }

    /// <summary>Pyramid of cannon balls.</summary>
    private static void ShotPile(BuildingKit b, float x, float z, float r)
    {
        for (var layer = 0; layer < 3; layer++)
        for (var i = 0; i < 3 - layer; i++)
        for (var k = 0; k < 3 - layer; k++)
            b.M.Lump(new Vector3(x + (i - (2 - layer) / 2f) * r * 2f, r + layer * r * 1.45f, z + (k - (2 - layer) / 2f) * r * 2f), Vector3.One * r, S.Iron.Lightened(0.06f), 0, 0f);
    }

    /// <summary>Elegant white town house with a round corner turret, copper spire and gold trims.</summary>
    private static void Goldsmith(BuildingKit b)
    {
        var at = new Vector3(-0.26f, 0, -0.30f);
        const float sx = 1.08f, sz = 0.98f;
        var h = b.AddHipHouse(at, sx, sz, 0.98f, 0.52f, S.PlasterWhite, S.RoofSlate);
        b.M.Box(at + new Vector3(0, 0.50f, 0), new Vector3(sx + 0.05f, 0.045f, sz + 0.05f), S.StoneLight.On(Surface.Plain));
        b.M.Box(at + new Vector3(0, 0.90f, 0), new Vector3(sx + 0.05f, 0.040f, sz + 0.05f), S.Gold);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.36f, 0.20f, 0.37f, S.ShutterBlue);
            b.Window(0.02f, 0.20f, 0.36f, 0.24f);
            b.Awning(0.02f, 0.52f, 0.48f, 0.26f);
            b.Windows(2, 0.70f, 0.60f, 0.17f, 0.23f, S.ShutterBlue, null, true);
        });
        foreach (var side in Flanks) b.On(h, side, () => { b.Windows(2, 0.72f, 0.20f, 0.17f, 0.22f); b.Windows(2, 0.72f, 0.60f, 0.17f, 0.23f, S.ShutterBlue); });
        b.On(h, Side.Back, () => { b.Windows(3, 0.96f, 0.20f, 0.17f, 0.22f); b.Windows(3, 0.96f, 0.60f, 0.17f, 0.23f, S.ShutterBlue); });
        b.Chimney(new Vector3(-0.56f, 1.10f, -0.46f), 1.62f, S.StoneLight, true, 0.13f, kind: SmokeKind.SmallHearth);
        // Turret.
        var t = new Vector3(0.34f, 0, 0.18f);
        b.M.Cylinder(t + new Vector3(0, -BuildingKit.Sink, 0), 0.275f, 0.12f + BuildingKit.Sink, S.StoneDark, 12);
        b.M.Cylinder(t + new Vector3(0, 0.10f, 0), 0.25f, 1.10f, S.PlasterWhite, 12);
        foreach (var y in new[] { 0.50f, 1.14f }) b.M.Cylinder(t + new Vector3(0, y, 0), 0.272f, 0.045f, y > 1f ? S.Gold : S.StoneLight.On(Surface.Plain), 12);
        b.Spire(t + new Vector3(0, 1.20f, 0), 0.31f, 0.56f, S.CopperGreen, 12);
        foreach (var yaw in new[] { 0f, Mathf.Pi / 2f })
            b.At(t + new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * 0.243f, yaw, () => { b.Window(0, 0.18f, 0.16f, 0.24f); b.Window(0, 0.64f, 0.16f, 0.25f); });
        // Display chest and formal garden.
        b.At(new Vector3(0.16f, 0, 0.68f), 0.15f, () =>
        {
            b.M.Box(new Vector3(0, 0, 0), new Vector3(0.30f, 0.14f, 0.18f), S.WoodDark);
            foreach (var x in new[] { -0.10f, 0.10f }) b.M.Box(new Vector3(x, -0.002f, 0), new Vector3(0.030f, 0.148f, 0.190f), S.Gold);
            for (var i = 0; i < 6; i++) b.M.Lump(new Vector3(-0.10f + 0.04f * i, 0.15f + 0.015f * (i % 2), 0.02f * (i % 3 - 1)), Vector3.One * 0.036f, S.Gold, 0, 0.1f, i);
            b.M.Placed(new Transform3D(new Basis(Vector3.Right, -0.35f), new Vector3(0, 0.14f, -0.10f)), () => b.M.Box(Vector3.Zero, new Vector3(0.30f, 0.17f, 0.04f), S.WoodDark, S.Gold));
        });
        b.Hedge(0.62f, 0.86f, 0.56f);
        b.Hedge(0.86f, 0.52f, 0.60f, Mathf.Pi / 2f);
        b.Cypress(0.78f, -0.20f, 0.80f);
        b.Cypress(0.78f, -0.66f, 0.72f);
        b.Hedge(-0.62f, 0.86f, 0.50f);
        b.LampPost(-0.24f, 0.82f);
        b.Bed(-0.62f, 0.60f, 0.40f, 0.20f, S.Flower.On(Surface.Foliage));
    }

    /// <summary>Tiny log cabin with antlers, a stretched hide and hanging game (one tile).</summary>
    private static void HuntingLodge(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.11f, 0, -0.14f), 0.50f, 0.50f, 0.32f, 0.36f, S.Wood, S.RoofShingle, false, S.WoodDark.Lightened(0.05f), 0.07f, 0.06f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.06f, 0.26f);
            b.Door(-0.08f, 0.14f, 0.24f, S.ShutterGreen);
            b.Window(0.13f, 0.14f, 0.11f, 0.12f);
            foreach (var s in new[] { -1f, 1f })
            {
                b.Strut(new Vector3(s * 0.015f, 0.38f, 0.05f), new Vector3(s * 0.085f, 0.45f, 0.07f), 0.022f, S.Bone);
                b.Strut(new Vector3(s * 0.085f, 0.45f, 0.07f), new Vector3(s * 0.080f, 0.53f, 0.07f), 0.020f, S.Bone);
                b.Strut(new Vector3(s * 0.055f, 0.42f, 0.06f), new Vector3(s * 0.035f, 0.49f, 0.08f), 0.018f, S.Bone);
            }
            b.M.Lump(new Vector3(0, 0.37f, 0.04f), new Vector3(0.028f, 0.040f, 0.030f), S.Bone, 0, 0f);
        });
        foreach (var side in Flanks) b.On(h, side, () => { b.Window(0, 0.14f, 0.12f, 0.12f, S.ShutterGreen); b.CornerPosts(h.Sz, 0.06f, 0.26f); });
        b.On(h, Side.Back, () => b.Window(0, 0.14f, 0.12f, 0.12f));
        b.Chimney(h, -0.10f, -0.10f, 0.08f, S.StoneDark, true, 0.09f, kind: SmokeKind.SmallHearth);
        // Pelt stretched in a frame, turned to the camera: body, four legs, tail.
        b.Rack(0.27f, 0.26f, 0.36f, 0.45f, Mathf.Pi / 4f, () =>
        {
            b.M.Box(new Vector3(0, 0.03f, 0), new Vector3(0.34f, 0.026f, 0.026f), S.Wood);
            var pelt = S.Cow.Lerp(S.Ochre.Color, 0.35f);
            // Flat discs, because lumps shade like balls.
            void Disc(float y, float z, float radius, Paint paint) =>
                b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0, y, z)), () => b.M.Cylinder(Vector3.Zero, radius, 0.012f, paint, 10));
            Disc(0.285f, 0f, 0.090f, pelt);
            Disc(0.190f, 0.001f, 0.095f, pelt);
            Disc(0.275f, 0.006f, 0.050f, S.Hide.On(Surface.Plain).Lightened(0.20f));
            Disc(0.200f, 0.007f, 0.056f, S.Hide.On(Surface.Plain).Lightened(0.20f));
            foreach (var sx in new[] { -1f, 1f })
            foreach (var sy in new[] { -1f, 1f })
                b.Strut(new Vector3(sx * 0.045f, 0.235f + sy * 0.075f, 0), new Vector3(sx * 0.135f, 0.235f + sy * 0.150f, 0), 0.044f, pelt);
            b.Strut(new Vector3(0, 0.13f, 0), new Vector3(0, 0.06f, 0), 0.034f, pelt.Darkened(0.12f));
        });
        b.Logs(-0.27f, 0.32f, 0.24f, 2, 0.1f, 0.032f);
        b.Flag(new Vector3(0.24f, 0, -0.34f), 0.62f, 0.18f);
        b.Bush(0.38f, -0.04f, 0.5f);
    }
}

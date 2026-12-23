using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Residences, one step richer per tier: plank cabin with thatch → plastered cottage → half-timbered town house
/// → merchant house with stone ground floor → white mansion with slate roof.</summary>
public static partial class BuildingModels
{
    private static void RegisterResidences()
    {
        Add("building_pioneer_residence", PioneerResidence, 3);
        Add("building_settler_residence", SettlerResidence, 4);
        Add("building_citizen_residence", CitizenResidence, 4);
        Add("building_merchant_residence", MerchantResidence, 3);
        Add("building_aristocrat_residence", AristocratResidence, 2);
    }

    private static void PioneerResidence(BuildingKit b)
    {
        var m = b.Pick(1f, -1f, 1f); // mirrored plots
        var walls = b.Pick(S.WoodLight.Darkened(0.12f), S.WoodLight, S.WoodLight.Darkened(0.06f));
        var h = b.AddHouse(new Vector3(-0.10f * m, 0, -0.22f), 1.30f, 0.92f, 0.46f, 0.60f, walls, S.Thatch.Darkened(b.Pick(0f, 0.07f, 0.03f)), b.Variant != 2, walls.Darkened(0.06f), 0.12f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.34f);
            b.Door(0.12f * m, 0.20f, 0.33f);
            b.Window(-0.34f * m, 0.20f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark);
            if (b.Variant != 2) b.Window(0.46f * m, 0.20f, 0.14f, 0.16f, null, S.WindowFrameDark);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () =>
            {
                b.Window(0.05f, 0.20f, 0.18f, 0.16f, S.WoodDark, S.WindowFrameDark);
                b.CornerPosts(h.Sz, 0.10f, 0.34f);
            });
        b.On(h, Side.Back, () => b.Windows(2, 0.9f, 0.20f, 0.16f, 0.15f, null, S.WindowFrameDark));
        b.Chimney(h, -0.38f * m, -0.16f, 0.12f, S.StoneDark, kind: SmokeKind.WoodFire);
        // Yard: vegetables, firewood and a fence towards the street.
        b.Bed(-0.52f * m, 0.66f, 0.62f, 0.34f);
        b.Logs(0.78f * m, -0.10f, 0.34f, 2, Mathf.Pi / 2f, 0.045f);
        b.Barrel(0.66f * m, 0.38f);
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.94f, 0.36f));
        b.Fence(new Vector2(-0.94f * m, 0.92f), new Vector2(-0.14f * m, 0.92f));
        b.Bush(0.80f * m, 0.76f, 0.9f);
        b.Bush(0.72f * m, -0.78f, 0.8f, S.LeafSun);
    }

    private static void SettlerResidence(BuildingKit b)
    {
        var m = b.Variant % 2 == 0 ? 1f : -1f;
        var walls = b.Pick(S.Plaster, S.PlasterWarm, S.Plaster, S.PlasterWhite);
        var roof = b.Pick(S.RoofTile, S.RoofOrange, S.RoofTile.Darkened(0.06f), S.RoofOrange.Lerp(S.RoofTile.Color, 0.5f));
        var shutters = b.Pick(S.ShutterGreen, S.Wood, S.ShutterBlue, S.ShutterRed);
        var h = b.AddHouse(new Vector3(-0.08f * m, 0, -0.16f), 1.40f, 1.04f, 0.56f, 0.70f, walls, roof, b.Variant < 3, b.Pick(walls, S.Timbered, S.WoodLight, S.Timbered));
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.44f);
            b.Door(-0.02f * m, 0.21f, 0.37f, b.Pick(S.Door, S.ShutterGreen, S.Door, S.ShutterBlue));
            b.Window(-0.44f * m, 0.22f, 0.19f, 0.20f, shutters, null, true);
            b.Window(0.42f * m, 0.22f, 0.19f, 0.20f, shutters);
            if (!h.RidgeX) b.Window(0, 0.72f, 0.17f, 0.20f, shutters);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () =>
            {
                b.CornerPosts(h.Sz, 0.10f, 0.44f);
                b.Windows(2, 0.86f, 0.22f, 0.17f, 0.20f, shutters);
                b.Beam(h.Sz, 0.53f);
                if (h.RidgeX) b.Window(0, 0.70f, 0.16f, 0.19f);
            });
        b.On(h, Side.Back, () => b.Windows(3, h.Sx, 0.22f, 0.17f, 0.20f, shutters));
        b.Chimney(h, 0.36f * m, -0.20f, 0.14f);
        if (b.Variant is 0 or 2) b.Dormer(h, h.RidgeX ? Side.Front : Side.Right, -0.22f * m, 0.27f, 0.36f, walls);
        // Front garden.
        b.Fence(new Vector2(0.94f * m, 0.92f), new Vector2(0.22f * m, 0.92f), 0.17f);
        b.Fence(new Vector2(0.94f * m, 0.92f), new Vector2(0.94f * m, 0.42f), 0.17f);
        b.Bush(0.62f * m, 0.70f, 0.95f);
        b.Bush(-0.74f * m, 0.58f, 0.85f, S.LeafSun);
        b.Barrel(-0.42f * m, 0.52f, 0.95f);
        if (b.Variant == 1) b.Tree(-0.74f, 0.74f, 0.80f, S.LeafSun);
        if (b.Variant == 3) b.Bed(-0.48f * m, 0.76f, 0.50f, 0.26f);
    }

    private static void CitizenResidence(BuildingKit b)
    {
        var m = b.Variant % 2 == 0 ? 1f : -1f;
        var ground = b.Pick(S.Stone, S.PlasterWarm, S.Stone, S.PlasterWarm);
        var roof = b.Pick(S.RoofTile, S.RoofTile.Darkened(0.08f), S.RoofOrange, S.RoofBrown);
        var gableFront = b.Variant is 1 or 3;
        var at = new Vector3(0, 0, -0.14f);
        const float sx = 1.42f, sz = 1.16f;
        b.Walls(at, sx, sz, 0.54f, ground);
        var up = at + new Vector3(0, 0.54f, 0);
        b.Jetty(up, sx, sz, 0.46f, S.Timbered);
        b.GableRoof(up + new Vector3(0, 0.46f, 0), sx + 0.10f, sz + 0.10f, gableFront ? 0.84f : 0.76f, roof, S.Timbered, !gableFront);
        var h = new BuildingKit.House(at, sx + 0.10f, sz + 0.10f, 1.00f, gableFront ? 0.84f : 0.76f, !gableFront, roof);
        b.On(at, sx, sz, Side.Front, () =>
        {
            b.Door(0.02f * m, 0.22f, 0.40f, b.Pick(S.ShutterGreen, S.Door, S.ShutterRed, S.ShutterBlue));
            b.Window(-0.46f * m, 0.20f, 0.22f, 0.22f);
            b.Window(0.46f * m, 0.20f, 0.22f, 0.22f);
            b.Lantern(0.20f * m, 0.36f);
        });
        b.On(h, Side.Front, () =>
        {
            b.Window(-0.40f, 0.64f, 0.20f, 0.24f, null, null, true);
            b.Window(0, 0.64f, 0.20f, 0.24f);
            b.Window(0.40f, 0.64f, 0.20f, 0.24f, null, null, true);
            if (gableFront) b.Window(0, 1.18f, 0.18f, 0.22f);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
        {
            b.On(at, sx, sz, side, () => b.Windows(2, 0.90f, 0.20f, 0.19f, 0.22f));
            b.On(h, side, () =>
            {
                b.Windows(2, 0.90f, 0.64f, 0.19f, 0.24f);
                if (!gableFront) b.Window(0, 1.16f, 0.17f, 0.21f);
            });
        }
        b.On(h, Side.Back, () => b.Windows(3, 1.2f, 0.64f, 0.18f, 0.23f));
        b.On(at, sx, sz, Side.Back, () => { b.Door(-0.3f); b.Window(0.3f, 0.20f); });
        b.Chimney(h, -0.40f * m, 0.20f, 0.14f, S.Brick);
        b.Chimney(h, 0.44f * m, -0.20f, 0.10f, S.Brick, false);
        if (!gableFront)
        {
            b.Dormer(h, Side.Front, 0.26f, 0.27f, 0.34f, S.PlasterWarm);
            b.Dormer(h, Side.Front, -0.26f, 0.27f, 0.34f, S.PlasterWarm);
        }
        else b.Dormer(h, Side.Right, 0.0f, 0.28f, 0.36f, S.PlasterWarm);
        b.Bush(-0.78f * m, 0.66f, 0.9f);
        b.Bench(0.44f * m, 0.62f);
        b.Barrel(0.80f * m, 0.60f);
        b.StoneWall(new Vector2(-0.94f * m, 0.92f), new Vector2(-0.26f * m, 0.92f), 0.13f);
        if (b.Variant == 2) b.Tree(0.76f * m, 0.76f, 0.75f);
    }

    private static void MerchantResidence(BuildingKit b)
    {
        var m = b.Pick(1f, -1f, 1f);
        var walls = b.Pick(S.PlasterWhite, S.PlasterRose, S.PlasterWarm);
        var roof = b.Pick(S.RoofTile, S.RoofBrown, S.RoofTile.Darkened(0.05f));
        // Main house, gable to the street, with a lower counting-house wing beside it.
        var at = new Vector3(-0.20f * m, 0, -0.10f);
        const float sx = 1.14f, sz = 1.36f;
        b.Walls(at, sx, sz, 0.58f, S.Stone);
        b.Jetty(at + new Vector3(0, 0.58f, 0), sx, sz, 0.52f, walls, 0.035f);
        b.GableRoof(at + new Vector3(0, 1.10f, 0), sx + 0.07f, sz + 0.07f, 0.86f, roof, walls, false);
        var h = new BuildingKit.House(at, sx + 0.07f, sz + 0.07f, 1.10f, 0.86f, false, roof);
        var wing = b.AddHouse(new Vector3(0.62f * m, 0, -0.32f), 0.56f, 0.86f, 0.62f, 0.38f, S.Stone, roof, false, walls, 0.06f);
        b.On(at, sx, sz, Side.Front, () =>
        {
            b.Door(-0.02f, 0.26f, 0.42f, S.ShutterBlue);
            b.Window(-0.36f, 0.22f, 0.20f, 0.24f);
            b.Window(0.36f, 0.22f, 0.20f, 0.24f);
        });
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.62f, 0.48f, S.StoneLight);
            b.Windows(3, 1.02f, 0.72f, 0.19f, 0.26f, null, null, true);
            b.Window(-0.17f, 1.24f, 0.17f, 0.22f);
            b.Window(0.17f, 1.24f, 0.17f, 0.22f);
            // Hoist beam of the store under the roof.
            M_HoistBeam(b);
        });
        b.On(h, Side.Right, () => { b.Windows(3, 1.2f, 0.72f, 0.19f, 0.26f); b.CornerPosts(h.Sz, 0.62f, 0.48f, S.StoneLight); });
        b.On(h, Side.Left, () => { b.Windows(3, 1.2f, 0.72f, 0.19f, 0.26f); b.CornerPosts(h.Sz, 0.62f, 0.48f, S.StoneLight); });
        b.On(h, Side.Back, () => { b.Windows(3, 1.0f, 0.72f, 0.18f, 0.25f); b.Windows(2, 0.9f, 0.22f); });
        b.On(at, sx, sz, m > 0 ? Side.Left : Side.Right, () => b.Windows(3, 1.2f, 0.22f, 0.18f, 0.22f));
        b.On(wing, Side.Front, () =>
        {
            b.Gate(0, 0.30f, 0.36f, S.ShutterBlue);
            b.Awning(0, 0.52f, 0.46f, 0.24f);
        });
        b.On(wing, m > 0 ? Side.Right : Side.Left, () => b.Windows(2, 0.7f, 0.26f, 0.17f, 0.20f));
        b.Chimney(h, -0.36f, 0.22f * m, 0.12f, S.Brick);
        b.Dormer(h, Side.Right, 0.18f, 0.28f, 0.40f, walls);
        b.Dormer(h, Side.Left, -0.18f, 0.28f, 0.40f, walls);
        b.Crate(0.80f * m, 0.36f, 0.19f);
        b.Crate(0.62f * m, 0.42f, 0.15f, 0.6f);
        b.Barrel(0.44f * m, 0.36f);
        b.Hedge(-0.60f * m, 0.84f, 0.56f);
        b.LampPost(0.10f * m, 0.88f, 0.44f);
        b.Bush(0.80f * m, 0.76f, 0.9f);
    }

    /// <summary>Hoist beam with rope and a sack below a gable (wall-local).</summary>
    private static void M_HoistBeam(BuildingKit b)
    {
        b.M.Box(new Vector3(0, 1.60f, 0.10f), new Vector3(0.045f, 0.045f, 0.26f), S.TimberFrame);
        b.M.Box(new Vector3(0, 1.36f, 0.20f), new Vector3(0.012f, 0.25f, 0.012f), S.WoodLight);
        b.M.Lump(new Vector3(0, 1.32f, 0.20f), new Vector3(0.05f, 0.06f, 0.05f), S.Canvas.On(Surface.Plain), 0);
    }

    private static void AristocratResidence(BuildingKit b)
    {
        var walls = b.Pick(S.PlasterWhite, S.PlasterWarm.Lightened(0.15f));
        var roof = b.Pick(S.RoofSlate, S.RoofSlate.Lerp(S.CopperGreen.Color, 0.45f));
        var h = b.AddHipHouse(new Vector3(0, 0, -0.26f), 1.62f, 1.02f, 1.12f, 0.56f, walls, roof, 0.09f, 0.14f, 0.18f);
        // Projecting centre with a pediment and columns.
        var bay = new Vector3(0, 0, 0.20f);
        b.Walls(bay, 0.62f, 0.40f, 1.12f, walls, 0.14f);
        b.GableRoof(bay + new Vector3(0, 1.12f, -0.10f), 0.62f, 0.58f, 0.34f, roof, S.StoneLight.On(Surface.Plain), false, 0.06f, 0.05f);
        foreach (var x in new[] { -0.26f, -0.09f, 0.09f, 0.26f })
            b.M.Cylinder(new Vector3(x, 0, 0.52f), 0.036f, 0.58f, S.PlasterWhite.On(Surface.Plain), 8, 0.030f);
        b.M.Box(new Vector3(0, 0.58f, 0.46f), new Vector3(0.66f, 0.055f, 0.20f), S.StoneLight.On(Surface.Plain));
        b.M.Box(new Vector3(0, 0.635f, 0.54f), new Vector3(0.66f, 0.07f, 0.03f), S.PlasterWhite.On(Surface.Plain));
        b.M.Box(new Vector3(0, -0.10f, 0.50f), new Vector3(0.74f, 0.13f, 0.26f), S.StoneLight);
        b.On(bay, 0.62f, 0.40f, Side.Front, () =>
        {
            b.Door(0, 0.22f, 0.42f, S.ShutterBlue, 0.04f);
            b.Windows(2, 0.44f, 0.72f, 0.16f, 0.27f);
        });
        foreach (var x in new[] { -0.57f, 0.57f })
            b.On(h, Side.Front, () => { b.Window(x, 0.28f, 0.19f, 0.30f); b.Window(x, 0.72f, 0.19f, 0.26f, null, null, true); });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.Windows(2, 0.84f, 0.28f, 0.18f, 0.30f); b.Windows(2, 0.84f, 0.72f, 0.18f, 0.26f); });
        b.On(h, Side.Back, () => { b.Windows(4, 1.5f, 0.28f, 0.17f, 0.28f); b.Windows(4, 1.5f, 0.72f, 0.17f, 0.25f); });
        for (var side = 0; side < 4; side++)
        {
            var s = (Side)side;
            var span = s is Side.Front or Side.Back ? h.Sx : h.Sz;
            b.On(h, s, () =>
            {
                b.M.Box(new Vector3(0, 0.62f, 0.004f), new Vector3(span + 0.04f, 0.035f, 0.035f), S.StoneLight.On(Surface.Plain));
                b.CornerPosts(span, 0.14f, 0.96f, S.StoneLight);
            });
        }
        foreach (var x in new[] { -0.52f, 0.52f }) b.Chimney(new Vector3(x, 1.30f, -0.36f), 1.86f, S.Brick, x < 0, 0.12f);
        // Formal garden with the owner's banner.
        foreach (var x in new[] { -0.62f, 0.62f })
        {
            b.Hedge(x, 0.88f, 0.56f);
            b.Hedge(x * 1.45f, 0.62f, 0.44f, Mathf.Pi / 2f);
            b.Cypress(x, 0.56f, 0.74f);
        }
        b.Flag(new Vector3(-0.30f, 0, 0.86f), 0.86f, 0.24f);
        b.M.Cylinder(new Vector3(0.32f, -0.05f, 0.80f), 0.05f, 0.15f, S.StoneLight.On(Surface.Plain), 8, 0.035f);
        b.M.Lump(new Vector3(0.32f, 0.15f, 0.80f), new Vector3(0.07f, 0.06f, 0.07f), S.LeafSun, 0);
    }
}

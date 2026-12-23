using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Public buildings. They use more stone than houses and carry the owner's banner.</summary>
public static partial class BuildingModels
{
    private static void RegisterPublic()
    {
        Add("building_church", Church);
        Add("building_marketplace", Marketplace);
        Add("building_tavern", Tavern);
    }

    private static void Church(BuildingKit b)
    {
        // Nave along X, bell tower on the left, apse on the right.
        var nave = b.AddHouse(new Vector3(0.28f, 0, 0.02f), 2.20f, 1.36f, 0.92f, 1.02f, S.PlasterWhite, S.RoofSlate, true, S.PlasterWhite, 0.10f, 0.16f);
        foreach (var side in new[] { Side.Front, Side.Back })
            b.On(nave, side, () =>
            {
                for (var i = 0; i < 4; i++) b.ArchWindow(-0.78f + i * 0.52f, 0.30f, 0.15f, 0.34f);
                for (var i = 0; i < 5; i++)
                {
                    var x = -1.04f + i * 0.52f;
                    b.M.TaperedBox(new Vector3(x, 0, 0.05f), new Vector2(0.12f, 0.16f), new Vector2(0.10f, 0.06f), 0.74f, S.Stone);
                }
            });
        b.M.Cylinder(new Vector3(1.38f, -0.1f, 0.02f), 0.44f, 0.86f, S.PlasterWhite, 10);
        b.M.Cylinder(new Vector3(1.38f, -0.1f, 0.02f), 0.47f, 0.26f, S.StoneDark, 10);
        b.Spire(new Vector3(1.38f, 0.76f, 0.02f), 0.52f, 0.52f, S.RoofSlate, 10, false);
        b.On(nave, Side.Right, () => b.ArchWindow(0, 1.12f, 0.16f, 0.26f));
        var tower = new Vector3(-1.24f, 0, 0.02f);
        b.Walls(tower, 0.84f, 0.84f, 1.98f, S.PlasterWhite, 0.24f);
        for (var i = 0; i < 4; i++)
        {
            var front = i is 0 or 3;
            b.On(tower, 0.84f, 0.84f, (Side)i, () =>
            {
                b.CornerPosts(0.84f, 0.20f, 1.76f, S.Stone);
                b.M.Box(new Vector3(0, 1.22f, 0.006f), new Vector3(0.90f, 0.055f, 0.05f), S.StoneLight.On(Surface.Plain));
                b.ArchWindow(0, 1.42f, 0.22f, 0.32f, S.WoodDark);
                b.Window(0, 0.86f, 0.17f, 0.20f, null, S.WindowFrameDark);
                if (!front) return;
                b.M.Box(new Vector3(0, 0, 0.01f), new Vector3(0.40f, 0.60f, 0.05f), S.StoneLight);
                b.M.GableRoof(new Vector3(0, 0.60f, 0.01f), 0.40f, 0.05f, 0.22f, S.StoneLight, false, 0.02f, S.StoneLight);
                b.Door(0, 0.26f, 0.48f, S.Door, 0.04f);
            });
        }
        b.M.Box(tower + new Vector3(0, 1.96f, 0), new Vector3(0.96f, 0.06f, 0.96f), S.StoneLight.On(Surface.Plain));
        b.Spire(tower + new Vector3(0, 2.02f, 0), 0.50f, 1.12f, S.RoofSlate, 4);
        var cross = tower + new Vector3(0, 3.22f, 0);
        b.M.Box(cross, new Vector3(0.028f, 0.22f, 0.028f), S.Gold);
        b.M.Box(cross + new Vector3(0, 0.12f, 0), new Vector3(0.13f, 0.028f, 0.028f), S.Gold);
        // Churchyard.
        b.StoneWall(new Vector2(-0.70f, 1.38f), new Vector2(1.90f, 1.38f));
        b.StoneWall(new Vector2(1.90f, 1.38f), new Vector2(1.90f, 0.30f));
        b.Tree(1.56f, 0.98f, 1.02f);
        b.Tree(-1.58f, 1.08f, 0.85f, S.LeafSun);
        b.Bush(-0.74f, 0.92f, 0.9f);
        b.Bush(0.42f, 1.10f, 0.9f, S.LeafSun);
        for (var i = 0; i < 3; i++) b.M.Box(new Vector3(0.80f + i * 0.20f, -0.05f, 1.14f), new Vector3(0.085f, 0.19f + 0.03f * (i % 2), 0.04f), S.StoneLight.On(Surface.Plain));
        b.Flag(new Vector3(-0.66f, 0, 1.16f), 1.10f, 0.34f);
    }

    private static void Marketplace(BuildingKit b)
    {
        // Cobbled square (the only slab of the game: it is the building itself).
        b.M.Box(new Vector3(0, -0.10f, 0), new Vector3(3.86f, 0.125f, 2.86f), S.StoneDark, S.Cobble);
        var y = 0.025f;
        // Fountain in the middle.
        b.M.Cylinder(new Vector3(0, y, 0), 0.40f, 0.14f, S.Stone, 12, 0.38f, S.StoneLight.On(Surface.Plain));
        b.M.Cylinder(new Vector3(0, y + 0.137f, 0), 0.31f, 0.010f, S.Pool, 12);
        b.M.Cylinder(new Vector3(0, y, 0), 0.07f, 0.44f, S.StoneLight, 8, 0.05f);
        b.M.Cylinder(new Vector3(0, y + 0.42f, 0), 0.06f, 0.05f, S.StoneLight.On(Surface.Plain), 10, 0.17f, S.Pool);
        b.M.Lump(new Vector3(0, y + 0.52f, 0), new Vector3(0.05f, 0.07f, 0.05f), S.StoneLight.On(Surface.Plain), 0);
        Stall(b, new Vector3(-1.28f, y, -0.78f), 0.15f, 0);
        Stall(b, new Vector3(0.10f, y, -0.98f), 0f, 1);
        Stall(b, new Vector3(1.36f, y, -0.62f), -0.20f, 2);
        Stall(b, new Vector3(-1.38f, y, 0.62f), Mathf.Pi / 2f, 3);
        Stall(b, new Vector3(1.34f, y, 0.72f), -Mathf.Pi / 2f + 0.1f, 1);
        b.HandCart(0.16f, 1.02f, 0.3f, () => { b.Sack(0.05f, 0.02f, 0.9f, null, 0.12f); b.Sack(-0.08f, -0.02f, 0.9f, null, 0.12f); });
        b.Barrel(-0.62f, 0.98f, 1f, y);
        b.Barrel(-0.44f, 1.08f, 0.9f, y);
        b.Crate(-0.78f, 1.14f, 0.18f, 0.4f, y);
        b.LampPost(-1.80f, 1.30f);
        b.LampPost(1.80f, -1.30f);
        b.Flag(new Vector3(-1.76f, y, -1.28f), 1.25f, 0.42f);
        b.Flag(new Vector3(1.40f, y, 1.30f), 1.05f, 0.36f);
        b.Tree(-0.62f, -1.18f, 0.72f);
    }

    /// <summary>Market stall: counter with goods under a striped awning on four poles.</summary>
    private static void Stall(BuildingKit b, Vector3 at, float yaw, int goods) => b.At(at, yaw, () =>
    {
        const float w = 0.74f, d = 0.50f;
        foreach (var (x, z, h) in new[] { (-1f, -1f, 0.62f), (1f, -1f, 0.62f), (-1f, 1f, 0.50f), (1f, 1f, 0.50f) })
            b.M.Box(new Vector3(x * (w / 2 - 0.02f), 0, z * (d / 2 - 0.02f)), new Vector3(0.030f, h, 0.030f), S.Wood);
        b.M.Box(new Vector3(0, 0, 0.10f), new Vector3(w - 0.08f, 0.19f, 0.24f), S.WoodLight);
        b.M.Box(new Vector3(0, 0.19f, 0.10f), new Vector3(w - 0.02f, 0.025f, 0.29f), S.Wood);
        var ridge = 0.74f;
        Vector3 r0 = new(-w / 2 - 0.05f, ridge, -0.04f), r1 = new(w / 2 + 0.05f, ridge, -0.04f);
        Vector3 f0 = new(-w / 2 - 0.05f, 0.50f, d / 2 + 0.09f), f1 = new(w / 2 + 0.05f, 0.50f, d / 2 + 0.09f);
        Vector3 k0 = new(-w / 2 - 0.05f, 0.56f, -d / 2 - 0.05f), k1 = new(w / 2 + 0.05f, 0.56f, -d / 2 - 0.05f);
        var hem = new Vector3(0, -0.065f, 0);
        foreach (var (p0, p1) in new[] { (f0, f1), (k0, k1) })
        {
            b.A.QuadFacing(r0, r1, p1, p0, S.Awning, Vector3.Up);
            b.A.QuadFacing(r0, r1, p1, p0, S.Awning.Darkened(0.35f), Vector3.Down);
            b.A.QuadFacing(p0, p1, p1 + hem, p0 + hem, S.Awning, p0.Z > 0 ? Vector3.Back : Vector3.Forward);
            b.A.QuadFacing(p0, p1, p1 + hem, p0 + hem, S.Awning.Darkened(0.2f), p0.Z > 0 ? Vector3.Forward : Vector3.Back);
        }
        for (var i = 0; i < 5; i++)
        {
            var x = -0.26f + i * 0.13f;
            var p = goods switch { 0 => i % 2 == 0 ? S.SpicePod : S.LeafSun, 1 => S.Straw.On(Surface.Plain), 2 => i % 2 == 0 ? S.OreIron.On(Surface.Plain) : S.CocoaPod, _ => i % 2 == 0 ? S.ShutterBlue.On(Surface.Plain) : S.Canvas.On(Surface.Plain) };
            b.M.Lump(new Vector3(x, 0.24f, 0.10f), new Vector3(0.055f, 0.045f, 0.075f), p, 0, 0.12f, i);
        }
        b.Crate(0.26f, -0.12f, 0.15f, 0.2f);
        b.Sack(-0.24f, -0.12f, 0.8f);
    });

    private static void Tavern(BuildingKit b)
    {
        var at = new Vector3(-0.26f, 0, -0.18f);
        const float sx = 1.90f, sz = 1.16f;
        b.Walls(at, sx, sz, 0.56f, S.Stone);
        b.Jetty(at + new Vector3(0, 0.56f, 0), sx, sz, 0.42f, S.Timbered);
        b.GableRoof(at + new Vector3(0, 0.98f, 0), sx + 0.1f, sz + 0.1f, 0.76f, S.RoofTile, S.Timbered);
        var h = new BuildingKit.House(at, sx + 0.1f, sz + 0.1f, 0.98f, 0.76f, true, S.RoofTile);
        b.On(at, sx, sz, Side.Front, () =>
        {
            b.Door(0.10f, 0.26f, 0.42f, S.ShutterGreen);
            foreach (var x in new[] { -0.70f, -0.32f, 0.60f }) b.Window(x, 0.22f, 0.22f, 0.21f);
            b.Lantern(-0.10f, 0.38f);
            b.Sign(0.36f, 0.54f, S.Gold);
        });
        b.On(h, Side.Front, () => b.Windows(5, 1.86f, 0.64f, 0.18f, 0.22f, null, null, true));
        foreach (var side in new[] { Side.Right, Side.Left })
        {
            b.On(at, sx, sz, side, () => b.Windows(2, 0.86f, 0.22f, 0.20f, 0.21f));
            b.On(h, side, () => { b.Windows(2, 0.86f, 0.64f, 0.18f, 0.22f); b.Window(0, 1.14f, 0.17f, 0.21f); });
        }
        b.On(h, Side.Back, () => b.Windows(4, 1.7f, 0.64f, 0.18f, 0.22f));
        b.Chimney(h, -0.60f, 0.20f, 0.16f, S.Brick);
        b.Chimney(h, 0.62f, -0.18f, 0.12f, S.Brick);
        b.Dormer(h, Side.Front, -0.10f, 0.28f, 0.36f);
        // Beer garden.
        b.On(at, sx, sz, Side.Right, () => b.Awning(0, 0.60f, 0.96f, 0.42f, true));
        b.Table(1.06f, -0.30f, 0.32f, Mathf.Pi / 2f);
        b.Table(-0.72f, 0.78f, 0.40f);
        b.Bench(-0.72f, 0.92f, 0.36f);
        b.Table(-0.10f, 0.80f, 0.36f);
        b.Bench(-0.10f, 0.66f, 0.32f);
        b.Barrel(0.98f, 0.46f);
        b.Barrel(1.16f, 0.40f, 0.95f);
        b.Barrel(1.07f, 0.54f, 0.9f);
        b.Tree(1.18f, 0.70f, 0.76f);
        b.Bush(-1.34f, 0.60f, 0.9f);
        b.Flag(new Vector3(0.56f, 0, 0.88f), 1.05f, 0.32f);
    }
}

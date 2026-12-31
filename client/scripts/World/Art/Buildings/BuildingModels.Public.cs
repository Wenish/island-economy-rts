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
        Add("building_chapel", Chapel);
        Add("building_school", School);
        Add("building_doctor", Doctor);
        Add("building_fire_station", FireStation);
        Add("building_public_bath", PublicBath);
        Add("building_college", College);
        Add("building_theatre", Theatre);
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
        // The floor belongs to the ground: market_floor in paving.gdshaderinc, with its rings around the fountain.
        const float y = -0.005f;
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

    private static void Chapel(BuildingKit b)
    {
        // Country chapel: red roof, small apse, and a facade that rises to a bell gable.
        const float x0 = -0.02f, sx = 1.12f, sz = 0.66f, z0 = -0.05f;
        var nave = b.AddHouse(new Vector3(x0, 0, z0), sx, sz, 0.52f, 0.50f, S.PlasterWhite, S.RoofTile, true, S.PlasterWhite, 0.08f, 0.12f);
        foreach (var side in new[] { Side.Front, Side.Back })
            b.On(nave, side, () =>
            {
                foreach (var x in new[] { -0.36f, 0.34f }) b.ArchWindow(x, 0.20f, 0.11f, 0.17f);
                if (side == Side.Back) b.ArchWindow(0, 0.20f, 0.11f, 0.17f);
            });
        b.On(nave, Side.Front, () =>
        {
            b.M.Box(new Vector3(0, 0, 0.02f), new Vector3(0.30f, 0.42f, 0.08f), S.StoneLight.On(Surface.Plain));
            b.M.GableRoof(new Vector3(0, 0.42f, 0.02f), 0.30f, 0.08f, 0.16f, S.RoofTile, false, 0.03f, S.StoneLight.On(Surface.Plain));
            b.At(new Vector3(0, 0, 0.05f), 0, () => b.Door(0, 0.17f, 0.33f, S.Door));
        });
        b.M.Cylinder(new Vector3(x0 - sx / 2f, -0.1f, z0), 0.25f, 0.50f, S.PlasterWhite, 10);
        b.M.Cylinder(new Vector3(x0 - sx / 2f, -0.1f, z0), 0.275f, 0.21f, S.StoneDark, 10);
        b.Spire(new Vector3(x0 - sx / 2f, 0.40f, z0), 0.31f, 0.30f, S.RoofTile, 10, false);
        b.At(new Vector3(x0 + sx / 2f + 0.03f, 0, z0), Mathf.Pi / 2f, () =>
        {
            var trim = S.StoneLight.On(Surface.Plain);
            b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(0.80f, 0.12f + BuildingKit.Sink, 0.17f), S.StoneDark);
            b.M.Box(new Vector3(0, 0.12f, 0), new Vector3(0.76f, 0.56f, 0.13f), S.PlasterWhite);
            b.M.Box(new Vector3(0, 0.68f, 0), new Vector3(0.82f, 0.045f, 0.18f), trim);
            b.M.TaperedBox(new Vector3(0, 0.72f, 0), new Vector2(0.66f, 0.12f), new Vector2(0.42f, 0.12f), 0.32f, S.PlasterWhite);
            b.M.Box(new Vector3(0, 1.03f, 0), new Vector3(0.48f, 0.040f, 0.17f), trim);
            b.ArchBay(new Vector3(0, 1.07f, 0), 0.40f, 0.36f, 0.12f, 0.20f, 0.19f, S.PlasterWhite, 6, 0.03f);
            b.Bell(new Vector3(0, 1.13f, 0), 0.95f);
            b.GableRoof(new Vector3(0, 1.44f, 0), 0.40f, 0.12f, 0.15f, S.RoofTile, S.PlasterWhite, false, 0.05f, 0.04f);
            b.M.Box(new Vector3(0, 1.60f, 0), new Vector3(0.034f, 0.27f, 0.034f), S.Gold.On(Surface.Plain));
            b.M.Box(new Vector3(0, 1.75f, 0), new Vector3(0.17f, 0.034f, 0.034f), S.Gold.On(Surface.Plain));
            b.At(new Vector3(0, 0, 0.065f), 0, () => { b.ArchWindow(0, 0.24f, 0.15f, 0.24f); b.CornerPosts(0.76f, 0.12f, 0.56f, trim); foreach (var s in new[] { -1f, 1f }) b.Banner(s * 0.225f, 0.63f, 0.11f, 0.27f); });
        });
        b.Cypress(-0.72f, 0.30f, 0.80f);
        b.Bush(0.84f, 0.34f, 0.65f);
        b.M.Box(new Vector3(-0.40f, -0.05f, 0.42f), new Vector3(0.08f, 0.20f, 0.04f), S.StoneLight.On(Surface.Plain));
            }

    private static void School(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.20f, 0, -0.34f), 1.36f, 0.98f, 0.62f, 0.62f, S.PlasterWarm, S.RoofTile, true, S.PlasterWarm);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.52f, S.Stone);
            b.Door(-0.02f, 0.24f, 0.40f, S.ShutterGreen);
            foreach (var x in new[] { -0.46f, 0.42f }) b.Window(x, 0.21f, 0.28f, 0.27f, S.ShutterGreen);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(h, side, () => { b.CornerPosts(h.Sz, 0.10f, 0.52f, S.Stone); b.Windows(2, 0.82f, 0.21f, 0.22f, 0.27f, S.ShutterGreen); b.Window(0, 0.74f, 0.17f, 0.20f); });
        b.On(h, Side.Back, () => b.Windows(3, 1.2f, 0.21f, 0.24f, 0.27f));
        b.Chimney(h, 0.48f, -0.20f, 0.12f, S.Brick, kind: SmokeKind.SmallHearth);
        // School bell in a turret on the ridge.
        var t = new Vector3(-0.30f, h.Ridge - 0.12f, h.At.Z);
        b.M.Box(t, new Vector3(0.30f, 0.20f, 0.30f), S.PlasterWhite);
        b.M.Box(t + new Vector3(0, 0.19f, 0), new Vector3(0.35f, 0.035f, 0.35f), S.StoneLight.On(Surface.Plain));
        foreach (var x in new[] { -0.125f, 0.125f })
        foreach (var z in new[] { -0.125f, 0.125f }) b.M.Box(t + new Vector3(x, 0.22f, z), new Vector3(0.045f, 0.32f, 0.045f), S.PlasterWhite.On(Surface.Plain));
        b.Bell(t + new Vector3(0, 0.25f, 0), 1.35f);
        b.Spire(t + new Vector3(0, 0.55f, 0), 0.185f, 0.30f, S.RoofSlate, 4);
        // Open-air class: blackboard and two rows of benches, seen from behind the pupils.
        b.At(new Vector3(0.20f, 0, 0.40f), Mathf.Pi / 4f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(s * 0.20f, -0.05f, 0.05f), new Vector3(s * 0.16f, 0.56f, -0.03f), 0.034f, S.WoodLight);
            b.M.Box(new Vector3(0, 0.17f, 0.030f), new Vector3(0.52f, 0.34f, 0.030f), S.WoodLight);
            b.M.Box(new Vector3(0, 0.20f, 0.040f), new Vector3(0.46f, 0.28f, 0.025f), S.ShutterGreen.On(Surface.Plain).Darkened(0.42f));
            foreach (var (y, w, x) in new[] { (0.40f, 0.30f, -0.04f), (0.33f, 0.36f, 0f), (0.26f, 0.20f, -0.08f) })
                b.M.Box(new Vector3(x, y, 0.050f), new Vector3(w, 0.022f, 0.010f), S.Bone);
        });
        foreach (var (d, n) in new[] { (0.28f, 0), (0.52f, 1) })
            b.At(new Vector3(0.20f + d * 0.7071f, 0, 0.40f + d * 0.7071f), Mathf.Pi / 4f, () =>
            {
                b.Bench(0, 0, 0.50f);
                b.M.Box(new Vector3(-0.12f + n * 0.2f, 0.111f, 0), new Vector3(0.09f, 0.028f, 0.065f), n == 0 ? S.SpicePod : S.ShutterBlue.On(Surface.Plain));
            });
        b.Tree(-0.70f, 0.62f, 0.80f);
        b.Fence(new Vector2(0.90f, -0.60f), new Vector2(0.90f, 0.34f));
        b.Fence(new Vector2(-0.94f, 0.92f), new Vector2(-0.10f, 0.92f));
        b.Bush(0.72f, -0.62f, 0.8f, S.LeafSun);
        b.Flag(new Vector3(-0.92f, 0, 0.86f), 1.15f, 0.32f);
    }

    private static void Doctor(BuildingKit b)
    {
        // Tall town house with a glass house for herbs. The sign is a mortar.
        var at = new Vector3(-0.34f, 0, -0.32f);
        const float sx = 1.02f, sz = 0.92f;
        b.Walls(at, sx, sz, 0.54f, S.PlasterWhite, 0.12f);
        b.Jetty(at + new Vector3(0, 0.54f, 0), sx, sz, 0.40f, S.Timbered);
        b.GableRoof(at + new Vector3(0, 0.94f, 0), sx + 0.1f, sz + 0.1f, 0.68f, S.RoofSlate, S.Timbered, false);
        var h = new BuildingKit.House(at, sx + 0.1f, sz + 0.1f, 0.94f, 0.68f, false, S.RoofSlate);
        b.On(at, sx, sz, Side.Front, () => { b.Door(-0.24f, 0.22f, 0.38f, S.ShutterGreen); b.Window(0.18f, 0.21f, 0.30f, 0.23f, S.ShutterGreen); b.Lantern(-0.04f, 0.34f); });
        b.On(h, Side.Front, () => { b.Windows(2, 0.80f, 0.63f, 0.18f, 0.22f, S.ShutterGreen, null, true); b.Window(0, 1.10f, 0.17f, 0.21f); });
        b.On(h, Side.Back, () => { b.Windows(2, 0.80f, 0.63f, 0.18f, 0.22f); b.Window(0, 1.10f, 0.17f, 0.21f); });
        b.On(at, sx, sz, Side.Back, () => b.Windows(2, 0.76f, 0.20f, 0.18f, 0.22f));
        foreach (var side in new[] { Side.Right, Side.Left }) b.On(h, side, () => b.Windows(2, 0.70f, 0.63f, 0.18f, 0.22f, S.ShutterGreen));
        b.On(at, sx, sz, Side.Left, () => b.Windows(2, 0.70f, 0.20f, 0.18f, 0.22f));
        b.Dormer(h, Side.Right, 0.02f, 0.26f, 0.34f, S.PlasterWhite);
        b.Chimney(h, -0.22f, -0.18f, 0.12f, S.Brick, kind: SmokeKind.SmallHearth);
        // Glass house against the right wall.
        GlassHouse(b, new Vector3(0.52f, 0, -0.36f), 0.62f, 0.76f, 0.30f, 0.26f);
        // Mortar and pestle on a stone block beside the door.
        b.M.Box(new Vector3(0.10f, -BuildingKit.Sink, 0.36f), new Vector3(0.25f, 0.17f + BuildingKit.Sink, 0.25f), S.StoneDark, S.StoneLight.On(Surface.Plain));
        b.M.Cylinder(new Vector3(0.10f, 0.17f, 0.36f), 0.080f, 0.045f, S.Gold, 10, 0.060f);
        b.M.Cylinder(new Vector3(0.10f, 0.21f, 0.36f), 0.070f, 0.165f, S.Gold, 10, 0.125f, S.WoodDark.On(Surface.Plain));
        b.M.Cylinder(new Vector3(0.10f, 0.355f, 0.36f), 0.138f, 0.030f, S.Gold.Lightened(0.08f), 10, 0.142f);
        b.M.Cylinder(new Vector3(0.10f, 0.384f, 0.36f), 0.112f, 0.004f, S.LeafDark.On(Surface.Plain).Darkened(0.25f), 10);
        b.Strut(new Vector3(0.09f, 0.33f, 0.36f), new Vector3(0.24f, 0.62f, 0.30f), 0.058f, S.Bone);
        b.M.Lump(new Vector3(0.24f, 0.62f, 0.30f), Vector3.One * 0.056f, S.Bone, 0, 0f);
        // Herb garden: four beds, each with another herb.
        var beds = new[] { (0.36f, 0.62f, S.LeafSun), (0.74f, 0.62f, S.FlowerBlue), (0.36f, 0.86f, S.Wheat), (0.74f, 0.86f, S.LeafDark) };
        foreach (var (x, z, herb) in beds) b.Bed(x, z, 0.33f, 0.19f, herb);
        b.Rack(-0.70f, 0.52f, 0.42f, 0.44f, 0.5f, () =>
        {
            for (var i = 0; i < 4; i++) b.M.Cylinder(new Vector3(-0.135f + i * 0.09f, 0.22f, 0), 0.046f, 0.19f, i % 2 == 0 ? S.Leaf : S.FlowerBlue.On(Surface.Foliage), 6, 0.012f);
        });
        b.Bush(-0.40f, 0.84f, 0.70f);
        b.Flag(new Vector3(-0.92f, 0, 0.86f), 1.15f, 0.32f);
    }

    /// <summary>Greenhouse with a stone foot, glazed walls and roof, ridge along Z.</summary>
    private static void GlassHouse(BuildingKit b, Vector3 at, float sx, float sz, float wall, float roof)
    {
        b.M.Box(at + new Vector3(0, -BuildingKit.Sink, 0), new Vector3(sx + 0.04f, 0.10f + BuildingKit.Sink, sz + 0.04f), S.StoneDark, S.Stone);
        var glass = S.Pool.On(Surface.Plain).Lightened(0.38f);
        var frame = S.PlasterWhite.On(Surface.Plain);
        b.M.Box(at + new Vector3(0, 0.10f, 0), new Vector3(sx, wall - 0.10f, sz), glass);
        b.M.GableRoof(at + new Vector3(0, wall, 0), sx, sz, roof, glass.Lightened(0.10f), false, 0.02f, glass);
        for (var i = 0; i <= 3; i++)
        {
            var z = (i / 3f - 0.5f) * sz;
            foreach (var s in new[] { -1f, 1f })
            {
                b.Strut(at + new Vector3(s * (sx / 2f + 0.015f), wall, z), at + new Vector3(0, wall + roof + 0.012f, z), 0.032f, frame);
                b.M.Box(at + new Vector3(s * sx / 2f, 0.08f, z), new Vector3(0.034f, wall - 0.06f, 0.034f), frame);
            }
        }
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(at + new Vector3(s * (sx / 2f + 0.01f), wall - 0.02f, 0), new Vector3(0.045f, 0.040f, sz + 0.05f), frame);
            b.M.Box(at + new Vector3(0, wall - 0.02f, s * sz / 2f), new Vector3(sx, 0.036f, 0.034f), frame);
            foreach (var x in new[] { -0.17f, 0.17f }) b.M.Box(at + new Vector3(x * sx, 0.08f, s * sz / 2f), new Vector3(0.028f, wall - 0.06f, 0.034f), frame);
            for (var i = 0; i < 3; i++) b.M.Lump(at + new Vector3(s * (sx / 2f - 0.055f), 0.17f, (i - 1) * sz * 0.33f), new Vector3(0.068f, 0.075f, 0.085f), i == 1 ? S.LeafSun : S.Leaf, 0, 0.1f, i);
        }
        b.M.Box(at + new Vector3(0, wall + roof - 0.005f, 0), new Vector3(0.050f, 0.038f, sz + 0.05f), frame);
    }

    private static void FireStation(BuildingKit b)
    {
        // Engine house with open red gates. The space in front of them stays free for the fire engine.
        // The ridge ends inside the slab of the hose tower: tops in one plane flicker.
        var h = b.AddHouse(new Vector3(0.20f, 0, -0.40f), 1.36f, 0.98f, 0.74f, 0.55f, S.PlasterWarm, S.RoofBrown, true, S.Timbered);
        var red = S.SignalRed.On(Surface.Wood);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.10f, 0.64f, S.Stone);
            foreach (var x in new[] { -0.29f, 0.31f })
            {
                b.Gate(x, 0.44f, 0.54f, null, true);
                b.M.Box(new Vector3(x, 0.01f, 0.014f), new Vector3(0.44f, 0.54f, 0.034f), S.WoodDark.On(Surface.Plain).Darkened(0.50f));
                if (x < 0)
                {
                    // A second engine waits inside.
                    b.M.Box(new Vector3(x, 0.12f, 0.03f), new Vector3(0.24f, 0.17f, 0.10f), red.On(Surface.Plain));
                    b.Bell(new Vector3(x, 0.29f, 0.05f), 0.65f);
                    foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(x + s * 0.145f, 0, 0.03f), new Vector3(0.036f, 0.19f, 0.09f), S.WoodLight);
                }
                foreach (var s in new[] { -1f, 1f })
                    b.At(new Vector3(x + s * 0.225f, 0.015f, 0.02f), s * 0.35f, () =>
                    {
                        b.M.Box(new Vector3(0, 0, 0.11f), new Vector3(0.034f, 0.52f, 0.21f), red);
                        foreach (var y in new[] { 0.10f, 0.40f }) b.M.Box(new Vector3(0, y, 0.11f), new Vector3(0.050f, 0.036f, 0.19f), S.Bone);
                    });
            }
            b.M.Box(new Vector3(0.01f, 0.61f, 0.02f), new Vector3(1.10f, 0.07f, 0.05f), red);
        });
        b.On(h, Side.Right, () =>
        {
            b.CornerPosts(h.Sz, 0.10f, 0.64f, S.Stone);
            b.Window(0, 0.86f, 0.18f, 0.21f, red);
            // Ladder on hooks.
            foreach (var y in new[] { 0.34f, 0.48f }) b.M.Box(new Vector3(0, y, 0.045f), new Vector3(0.88f, 0.034f, 0.034f), red);
            for (var i = 0; i < 6; i++) b.M.Box(new Vector3(-0.36f + i * 0.145f, 0.34f, 0.045f), new Vector3(0.028f, 0.16f, 0.024f), S.WoodDark);
        });
        b.On(h, Side.Back, () => b.Windows(3, 1.1f, 0.26f, 0.19f, 0.22f, red));
        b.Dormer(h, Side.Front, 0.02f, 0.28f, 0.34f, S.PlasterWarm);
        // Hose tower with the alarm bell.
        var t = new Vector3(-0.66f, 0, -0.52f);
        const float w = 0.46f;
        b.Walls(t, w, w, 1.36f, S.PlasterWarm, 0.14f);
        for (var i = 0; i < 4; i++)
            b.On(t, w, w, (Side)i, () => { b.CornerPosts(w, 0.12f, 1.22f, S.Stone); if ((Side)i != Side.Right) b.Window(0, 0.98f, 0.14f, 0.19f); }); // the roof covers the right side
        b.On(t, w, w, Side.Left, () => b.Window(0, 0.48f, 0.14f, 0.19f));
        b.M.Box(t + new Vector3(0, 1.35f, 0), new Vector3(w + 0.09f, 0.045f, w + 0.09f), S.StoneLight.On(Surface.Plain));
        foreach (var x in new[] { -0.18f, 0.18f })
        foreach (var z in new[] { -0.18f, 0.18f }) b.M.Box(t + new Vector3(x, 1.39f, z), new Vector3(0.055f, 0.40f, 0.055f), S.TimberFrame);
        b.Bell(t + new Vector3(0, 1.43f, 0), 1.9f);
        b.Spire(t + new Vector3(0, 1.80f, 0), 0.245f, 0.44f, S.FireRed, 4);
        b.On(t, w, w, Side.Front, () => { foreach (var x in new[] { -0.10f, 0.02f, 0.13f }) b.Drape(x, 0.88f, 0.055f, 0.62f + x, S.Canvas, false, 0.03f); b.M.Box(new Vector3(0, 0.88f, 0.035f), new Vector3(0.38f, 0.035f, 0.07f), S.WoodDark); });
        // Buckets and a water butt, away from the drive.
        b.Rack(-0.64f, 0.38f, 0.50f, 0.36f, 0.12f, () =>
        {
            for (var i = 0; i < 4; i++)
            {
                b.M.Cylinder(new Vector3(-0.165f + i * 0.11f, 0.17f, 0), 0.034f, 0.10f, red.On(Surface.Plain), 8, 0.050f, S.Pool.On(Surface.Plain));
                b.M.Box(new Vector3(-0.165f + i * 0.11f, 0.27f, 0), new Vector3(0.012f, 0.06f, 0.012f), S.Iron);
            }
        });
        b.Barrel(-0.80f, 0.66f, 1.35f);
        b.M.Cylinder(new Vector3(-0.80f, 0.272f, 0.66f), 0.082f, 0.010f, S.Pool, 8);
        b.Flag(new Vector3(-0.92f, 0, 0.88f), 1.15f, 0.32f);
        b.Bush(0.86f, 0.36f, 0.65f);
    }

    private static void PublicBath(BuildingKit b)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        // Domed hall between two lower wings.
        foreach (var s in new[] { -1f, 1f })
        {
            var wing = b.AddHouse(new Vector3(s * 1.20f, 0, -0.92f), 1.16f, 0.82f, 0.60f, 0.46f, S.Plaster, S.RoofOrange, true, S.Plaster, 0.09f, 0.12f);
            b.On(wing, Side.Front, () => { foreach (var x in new[] { -0.28f, 0.10f }) b.ArchWindow(s * (x + 0.10f), 0.20f, 0.15f, 0.20f); });
            b.On(wing, Side.Back, () => { for (var i = 0; i < 3; i++) b.ArchWindow(-0.32f + i * 0.32f, 0.20f, 0.13f, 0.20f); });
            b.On(wing, s > 0 ? Side.Right : Side.Left, () => { b.ArchWindow(0, 0.20f, 0.15f, 0.20f); b.CornerPosts(0.82f, 0.10f, 0.50f, S.StoneLight); });
        }
        b.Chimney(new Vector3(-1.36f, 0.72f, -1.10f), 1.32f, S.Brick, true, 0.16f);
        var hall = new Vector3(0, 0, -0.84f);
        const float w = 1.24f;
        b.Walls(hall, w, 1.10f, 1.00f, S.PlasterWhite, 0.14f);
        b.M.Box(hall + new Vector3(0, 0.99f, 0), new Vector3(w + 0.14f, 0.055f, 1.20f), trim);
        b.HipRoof(hall + new Vector3(0, 1.07f, 0), w, 1.06f, 0.20f, S.RoofOrange, 0.02f, 0.62f);
        b.M.Cylinder(hall + new Vector3(0, 1.10f, 0), 0.47f, 0.30f, S.PlasterWhite, 12);
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 6f;
            b.At(hall + new Vector3(Mathf.Sin(a) * 0.455f, 0, Mathf.Cos(a) * 0.455f), a, () => b.Window(0, 1.24f, 0.13f, 0.13f));
        }
        b.Dome(hall + new Vector3(0, 1.41f, 0), 0.52f, 0.46f, S.CopperGreen);
        b.On(hall, w, 1.10f, Side.Front, () =>
        {
            b.CornerPosts(w, 0.12f, 0.88f, S.StoneLight);
            b.Portico(new Vector3(0, 0, 0), 0.92f, 0.26f, 0.60f, 0.26f, 4, S.RoofOrange, 0.09f, 0.042f);
            b.Door(0, 0.26f, 0.44f, S.ShutterBlue, 0.09f);
            b.Banner(-0.53f, 0.90f, 0.12f, 0.40f);
            b.Banner(0.53f, 0.90f, 0.12f, 0.40f);
        });
        b.On(hall, w, 1.10f, Side.Back, () => { b.CornerPosts(w, 0.12f, 0.88f, S.StoneLight); foreach (var x in new[] { -0.32f, 0.32f }) b.ArchWindow(x, 0.34f, 0.16f, 0.36f); });
        // Large pool with a wide rim.
        Pool(b, new Vector3(-0.06f, 0, 0.62f), 1.70f, 0.86f);
        // Hot tub with steam.
        var tub = new Vector3(1.28f, 0, 0.52f);
        b.M.Cylinder(tub + new Vector3(0, -BuildingKit.Sink, 0), 0.40f, 0.15f + BuildingKit.Sink, S.Stone, 14, 0.39f, trim);
        b.M.Cylinder(tub + new Vector3(0, 0.146f, 0), 0.31f, 0.012f, S.Pool.Lightened(0.12f), 14);
        b.M.AddSmoke(tub + new Vector3(-0.05f, 0.16f, 0), SmokeKind.Steam);
        b.M.AddSmoke(new Vector3(-0.44f, 0.12f, 0.56f), SmokeKind.Steam);
        // Covered colonnade on the left, open one on the right.
        for (var i = 0; i < 5; i++)
        {
            var z = -0.30f + i * 0.39f;
            b.Column(new Vector3(-1.24f, 0, z), 0.040f, 0.56f);
            b.Column(new Vector3(-1.72f, 0, z), 0.040f, 0.56f);
        }
        foreach (var x in new[] { -1.24f, -1.72f }) b.M.Box(new Vector3(x, 0.55f, 0.48f), new Vector3(0.09f, 0.065f, 1.70f), trim);
        b.GableRoof(new Vector3(-1.48f, 0.61f, 0.48f), 0.56f, 1.64f, 0.27f, S.RoofOrange, S.Plaster, false, 0.06f, 0.05f);
        for (var i = 0; i < 4; i++) b.Column(new Vector3(1.84f, 0, -0.18f + i * 0.44f), 0.040f, 0.56f);
        b.M.Box(new Vector3(1.84f, 0.55f, 0.48f), new Vector3(0.10f, 0.070f, 1.46f), trim);
        // Bathing cloths, jars, green.
        b.Rack(0.98f, 1.22f, 0.62f, 0.34f, 0.1f, () => { b.Drape(-0.15f, 0.335f, 0.20f, 0.21f, S.Cloth, true); b.Drape(0.10f, 0.335f, 0.20f, 0.17f, S.Canvas); });
        b.Bench(-0.40f, 1.24f, 0.42f);
        b.Bench(0.20f, 1.24f, 0.42f);
        b.Cypress(0.86f, -0.22f, 0.74f);
        b.Cypress(-0.90f, -0.22f, 0.74f);
        b.Topiary(1.72f, 1.28f, 0.95f);
        b.Topiary(-1.06f, 1.32f, 0.95f);
    }

    /// <summary>Sunk bathing pool: raised stone rim around still water, steps at the front.</summary>
    private static void Pool(BuildingKit b, Vector3 at, float sx, float sz)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        const float rim = 0.13f, high = 0.085f;
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(at + new Vector3(0, -BuildingKit.Sink, s * (sz - rim) / 2f), new Vector3(sx, high + BuildingKit.Sink, rim), trim);
            b.M.Box(at + new Vector3(s * (sx - rim) / 2f, -BuildingKit.Sink, 0), new Vector3(rim, high + BuildingKit.Sink, sz - rim * 2f), trim.Darkened(0.03f));
        }
        b.M.Box(at + new Vector3(0, 0.030f, 0), new Vector3(sx - rim * 1.9f, 0.012f, sz - rim * 1.9f), S.Pool);
        for (var i = 0; i < 2; i++) b.M.Box(at + new Vector3(sx * 0.28f, 0.035f, sz / 2f - rim - 0.05f - i * 0.08f), new Vector3(0.34f, 0.035f - i * 0.016f, 0.08f), trim.Lerp(S.Pool.Color, 0.25f + 0.25f * i));
    }

    private static void College(BuildingKit b)
    {
        // Brick quadrangle: hall at the back, wing on the left, clock tower where they meet.
        var trim = S.StoneLight.On(Surface.Plain);
        var hall = b.AddHouse(new Vector3(0.405f, 0, -0.94f), 1.83f, 0.80f, 1.00f, 0.60f, S.Brick, S.RoofSlate, true, S.Brick, 0.08f, 0.16f);
        var wing = b.AddHouse(new Vector3(-0.98f, 0, 0.41f), 0.80f, 1.76f, 0.94f, 0.56f, S.Brick, S.RoofSlate, false, S.Brick, 0.08f, 0.16f);
        foreach (var side in new[] { Side.Front, Side.Back })
            b.On(hall, side, () =>
            {
                b.M.Box(new Vector3(0, 0.55f, 0.004f), new Vector3(1.84f, 0.045f, 0.04f), trim);
                for (var i = 0; i < 5; i++) b.Window(-0.70f + i * 0.35f, 0.68f, 0.17f, 0.23f);
                if (side == Side.Back) for (var i = 0; i < 5; i++) b.Window(-0.70f + i * 0.35f, 0.24f, 0.17f, 0.23f);
            });
        b.On(hall, Side.Right, () =>
        {
            b.CornerPosts(0.80f, 0.14f, 0.84f, S.StoneLight);
            b.M.Box(new Vector3(0, 0.55f, 0.004f), new Vector3(0.82f, 0.045f, 0.04f), trim);
            foreach (var y in new[] { 0.24f, 0.68f }) b.Windows(2, 0.64f, y, 0.17f, 0.23f);
            b.ArchWindow(0, 1.02f, 0.15f, 0.22f);
        });
        b.On(wing, Side.Front, () =>
        {
            b.CornerPosts(0.80f, 0.14f, 0.78f, S.StoneLight);
            b.ArchWindow(0, 0.30f, 0.26f, 0.44f);
            b.Banner(-0.26f, 0.80f, 0.12f, 0.36f);
            b.Banner(0.26f, 0.80f, 0.12f, 0.36f);
            b.Disc(0, 1.07f, 0.09f, 0.03f, trim, 10);
            b.Disc(0, 1.07f, 0.06f, 0.036f, S.Gold.On(Surface.Plain), 10);
        });
        b.On(wing, Side.Left, () => { b.M.Box(new Vector3(0, 0.55f, 0.004f), new Vector3(1.77f, 0.045f, 0.04f), trim); foreach (var y in new[] { 0.24f, 0.67f }) b.Windows(5, 1.70f, y, 0.17f, 0.22f); });
        b.On(wing, Side.Right, () => b.Windows(4, 1.40f, 0.66f, 0.17f, 0.22f));
        b.Chimney(hall, 0.50f, -0.16f, 0.12f, S.Brick, false);
        // Walls between the tower and the roofs, which end just before it.
        b.M.Box(new Vector3(-0.54f, 0, -0.94f), new Vector3(0.10f, 0.92f, 0.78f), S.Brick);
        b.M.Box(new Vector3(-0.98f, 0, -0.50f), new Vector3(0.78f, 0.86f, 0.10f), S.Brick);
        // Clock tower.
        var t = new Vector3(-0.98f, 0, -0.94f);
        const float w = 0.80f;
        const float top = 2.20f;
        b.Walls(t, w, w, top, S.Brick, 0.20f);
        for (var i = 0; i < 4; i++)
            b.On(t, w, w, (Side)i, () =>
            {
                b.CornerPosts(w, 0.18f, top - 0.20f, S.StoneLight);
                b.M.Box(new Vector3(0, 1.50f, 0.006f), new Vector3(w + 0.06f, 0.05f, 0.05f), trim);
                b.Clock(0, 1.86f, 0.20f);
                b.ArchWindow(0, 0.84f, 0.16f, 0.26f);
                b.Window(0, 0.36f, 0.17f, 0.23f);
            });
        b.M.Box(t + new Vector3(0, top - 0.01f, 0), new Vector3(w + 0.12f, 0.06f, w + 0.12f), trim);
        foreach (var x in new[] { -0.38f, 0.38f })
        foreach (var z in new[] { -0.38f, 0.38f }) b.M.Box(t + new Vector3(x, top + 0.04f, z), new Vector3(0.10f, 0.13f, 0.10f), trim);
        b.M.Cylinder(t + new Vector3(0, top + 0.04f, 0), 0.30f, 0.26f, S.StoneLight.On(Surface.Plain), 8);
        for (var i = 0; i < 4; i++) b.On(t, 0.55f, 0.55f, (Side)i, () => b.ArchWindow(0, top + 0.07f, 0.10f, 0.12f, S.WindowFrameDark));
        b.Spire(t + new Vector3(0, top + 0.30f, 0), 0.36f, 0.68f, S.CopperGreen, 8);
        // Cloister around the court.
        Cloister(b, new Vector3(0.38f, 0, -0.38f), 0f, 5, 0.38f);
        Cloister(b, new Vector3(-0.44f, 0, 0.48f), Mathf.Pi / 2f, 4, 0.38f);
        b.M.Box(new Vector3(0.62f, -0.10f, 0.56f), new Vector3(1.42f, 0.125f, 1.28f), S.Stone.On(Surface.Plain), S.Lawn);
        // Armillary sphere in the middle.
        var c = new Vector3(0.60f, 0.02f, 0.52f);
        b.M.Cylinder(c, 0.20f, 0.06f, trim, 8);
        b.M.Cylinder(c + new Vector3(0, 0.06f, 0), 0.10f, 0.22f, trim, 8, 0.07f);
        b.M.Lump(c + new Vector3(0, 0.46f, 0), Vector3.One * 0.060f, S.ShutterBlue.On(Surface.Plain), 1, 0f);
        foreach (var yaw in new[] { 0f, Mathf.Pi / 3f, Mathf.Pi * 2f / 3f }) Hoop(b, c + new Vector3(0, 0.46f, 0), yaw, 0.185f);
        b.Tree(1.14f, 0.96f, 0.70f);
        b.BoxHedge(0.62f, 1.22f, 1.42f, 0.10f);
        b.StoneWall(new Vector2(1.35f, -0.10f), new Vector2(1.35f, 1.27f), 0.13f);
        foreach (var (x, z, sx, sz) in new[] { (0.60f, 0.90f, 0.20f, 0.50f), (0.60f, 0.12f, 0.20f, 0.40f), (0.14f, 0.52f, 0.50f, 0.20f), (1.04f, 0.52f, 0.46f, 0.20f) }) b.M.Box(new Vector3(x, 0, z), new Vector3(sx, 0.036f, sz), trim, S.DirtPatch);
        b.Bench(0.24f, 0.92f, 0.34f);
        b.LampPost(-0.36f, 1.36f);
        b.Bush(1.16f, 0.16f, 0.7f);
    }

    /// <summary>Vertical gilded ring (globes, crowns).</summary>
    private static void Hoop(BuildingKit b, Vector3 at, float yaw, float radius) => b.At(at, yaw, () =>
    {
        for (var i = 0; i < 12; i++)
        {
            float a0 = Mathf.Tau * i / 12f, a1 = Mathf.Tau * (i + 1.1f) / 12f;
            b.Strut(new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0) * radius, new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0) * radius, 0.024f, S.Gold);
        }
    });

    /// <summary>Arcade walk along local X with a lean roof against the building behind it (-Z).</summary>
    private static void Cloister(BuildingKit b, Vector3 at, float yaw, int bays, float bay) => b.At(at, yaw, () =>
    {
        for (var i = 0; i < bays; i++) b.ArchBay(new Vector3((i - (bays - 1) / 2f) * bay, 0, 0.10f), bay, 0.44f, 0.08f, bay - 0.11f, 0.22f, S.StoneLight.On(Surface.Plain), 6, 0f);
        b.M.Box(new Vector3(0, 0, -0.09f), new Vector3(bays * bay - 0.02f, 0.42f, 0.10f), S.StoneDark.On(Surface.Plain));
        b.LeanRoof(new Vector3(0, 0.43f, 0.03f), bays * bay + 0.04f, 0.30f, 0.13f, S.RoofSlate);
    });

    private static void Theatre(BuildingKit b)
    {
        // Round playhouse, open in the middle: from above you look onto the stage.
        var trim = S.StoneLight.On(Surface.Plain);
        var c = new Vector3(0, 0, -0.16f);
        const int n = 16;
        const float outer = 1.18f, inner = 0.60f, storey = 0.56f, wall = 1.06f, roof = 0.36f, mid = 0.88f, eave = 0.09f;
        static Vector3 D(float k) => new(Mathf.Sin(Mathf.Tau * k / n), 0, Mathf.Cos(Mathf.Tau * k / n));
        var flat = outer * Mathf.Cos(Mathf.Pi / n);
        for (var k = 0; k < n; k++)
        {
            Vector3 d0 = D(k - 0.5f), d1 = D(k + 0.5f), d = D(k);
            Vector3 Y(float y) => new(0, y, 0);
            void Face(float r, float y0, float y1, Paint paint, float sign) => b.M.QuadFacing(c + d0 * r + Y(y0), c + d1 * r + Y(y0), c + d1 * r + Y(y1), c + d0 * r + Y(y1), paint, d * sign);
            Face(outer + 0.03f, -BuildingKit.Sink, 0.13f, S.StoneDark, 1);
            b.M.QuadFacing(c + d0 * outer + Y(0.13f), c + d1 * outer + Y(0.13f), c + d1 * (outer + 0.03f) + Y(0.13f), c + d0 * (outer + 0.03f) + Y(0.13f), S.Stone, Vector3.Up);
            Face(outer, 0.13f, storey, S.PlasterRose, 1);
            Face(outer, storey, wall, S.PlasterWhite, 1);
            Face(inner, 0, 0.42f, S.WoodDark, -1);
            Face(inner, 0.42f, 0.56f, S.WoodLight, -1);
            Face(inner, 0.56f, wall, S.Wood, -1);
            Face(inner - 0.025f, 0.50f, 0.62f, S.ShutterRed, -1);
            b.M.Box(c + d0 * (inner - 0.01f), new Vector3(0.055f, wall, 0.055f), S.WoodLight);
            // Roof ring with thick eaves on both sides.
            Vector3 lift = Y(0.055f), r0 = c + d0 * mid + Y(wall + roof), r1 = c + d1 * mid + Y(wall + roof);
            foreach (var (r, sign) in new[] { (outer + eave, 1f), (inner - eave * 0.6f, -1f) })
            {
                Vector3 e0 = c + d0 * r + Y(wall - 0.08f), e1 = c + d1 * r + Y(wall - 0.08f);
                b.M.QuadFacing(e0 + lift, e1 + lift, r1 + lift, r0 + lift, k % 2 == 0 ? S.RoofTile : S.RoofTile.Darkened(0.04f), Vector3.Up);
                b.M.QuadFacing(e0, e1, r1, r0, S.TimberFrame.Darkened(0.3f), Vector3.Down);
                b.M.QuadFacing(e0, e1, e1 + lift, e0 + lift, S.TimberFrame, d * sign);
            }
            b.Strut(r0 + lift, r1 + lift, 0.075f, S.RoofTile.Lightened(0.10f).On(Surface.Plain));
            // Openings and pilasters.
            var facet = k;
            b.At(c + d * flat, Mathf.Tau * k / n, () =>
            {
                b.M.Box(new Vector3(0, storey - 0.02f, 0.004f), new Vector3(0.49f, 0.050f, 0.05f), trim);
                if (facet is 0 or 1 or 15) return;
                b.ArchWindow(0, 0.20f, 0.16f, 0.17f);
                if (facet % 2 == 0) b.Window(0, 0.70f, 0.18f, 0.23f);
                else b.Banner(0, 1.00f, 0.17f, 0.30f);
            });
            b.At(c + d0 * outer, Mathf.Tau * (k - 0.5f) / n, () => b.M.Box(new Vector3(0, 0.13f, -0.01f), new Vector3(0.07f, wall - 0.13f, 0.06f), trim));
        }
        // Yard, stage, curtain and stage house.
        b.M.Cylinder(c + new Vector3(0, -0.02f, 0), inner, 0.03f, S.Cobble, n);
        b.M.Box(c + new Vector3(0, 0, -0.26f), new Vector3(0.84f, 0.26f, 0.52f), S.Wood, S.WoodLight);
        var house = b.AddHouse(c + new Vector3(0, 0, -0.74f), 0.80f, 0.54f, 1.52f, 0.46f, S.PlasterWhite, S.RoofTile, true, S.PlasterWhite, 0.07f);
        b.On(house, Side.Front, () =>
        {
            b.CornerPosts(0.80f, 0.26f, 1.24f, S.StoneLight);
            b.M.Box(new Vector3(0, 0.26f, 0.01f), new Vector3(0.66f, 0.86f, 0.03f), S.Char.On(Surface.Plain));
            var red = S.SignalRed.On(Surface.Cloth);
            foreach (var s in new[] { -1f, 1f }) b.Drape(s * 0.22f, 1.12f, 0.22f, 0.84f, red, false, 0.04f);
            b.Drape(0, 1.14f, 0.70f, 0.17f, red.Darkened(0.12f), false, 0.06f);
            b.M.Box(new Vector3(0, 1.12f, 0.05f), new Vector3(0.74f, 0.06f, 0.10f), S.Gold.On(Surface.Plain).Darkened(0.10f));
            b.Windows(2, 0.60f, 1.24f, 0.16f, 0.18f);
        });
        foreach (var side in new[] { Side.Left, Side.Right, Side.Back }) b.On(house, side, () => b.Windows(side == Side.Back ? 2 : 1, 0.6f, 1.22f, 0.16f, 0.19f));
        b.Flag(new Vector3(0, house.Ridge + 0.03f, house.At.Z), 0.46f, 0.38f, 0.5f);
        // Entrance.
        b.At(new Vector3(0, 0, c.Z + flat - 0.03f), 0, () =>
        {
            b.M.Box(new Vector3(0, -BuildingKit.Sink, 0), new Vector3(0.90f, 0.72f + BuildingKit.Sink, 0.10f), S.PlasterRose);
            b.At(new Vector3(0, 0, 0.05f), 0, () => { foreach (var x in new[] { -0.24f, 0f, 0.24f }) b.Door(x, 0.15f, 0.40f, S.Door, 0.09f); });
            b.Portico(new Vector3(0, 0, 0.05f), 0.92f, 0.28f, 0.60f, 0.28f, 4, S.RoofTile, 0.09f, 0.045f);
            // Roundel in the pediment.
            b.At(new Vector3(0, 0, 0.345f), 0, () =>
            {
                b.Disc(0, 0.835f, 0.072f, 0.028f, S.Gold.On(Surface.Plain), 10);
                b.Disc(0, 0.835f, 0.044f, 0.036f, S.SignalRed, 10);
            });
        });
        foreach (var k in new[] { 3, 5, 11, 13 }) b.Flag(c + D(k) * mid * Mathf.Cos(Mathf.Pi / n) + new Vector3(0, wall + roof + 0.03f, 0), 0.34f, 0.26f, 0.7f);
        b.Cypress(-1.30f, 1.24f, 0.85f);
        b.Cypress(1.30f, 1.24f, 0.85f);
        b.Bush(1.24f, -1.22f, 0.9f);
        b.Bush(-1.26f, -1.22f, 0.9f, S.LeafSun);
        b.LampPost(-0.74f, 1.32f);
        b.LampPost(0.74f, 1.32f);
    }
}

using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ornaments and the crowning buildings of a city: light stone, slate and copper green, gold in small amounts.</summary>
public static partial class BuildingModels
{
    private static void RegisterMonuments()
    {
        Add("building_ornamental_tree", OrnamentalTree, 3);
        Add("building_monument", Monument);
        Add("building_triumphal_arch", TriumphalArch);
        Add("building_palace", Palace);
        Add("building_cathedral", Cathedral);
    }

    /// <summary>Warm sandstone of the crowning buildings.</summary>
    private static readonly Paint Sandstone = S.StoneLight.Lerp(S.PlasterWarm.Color, 0.45f);

    private static void OrnamentalTree(BuildingKit b)
    {
        // Stone ring with flowers and one round, well-kept crown.
        var trim = S.StoneLight.On(Surface.Plain);
        b.M.Cylinder(new Vector3(0, -BuildingKit.Sink, 0), 0.36f, 0.12f + BuildingKit.Sink, S.Stone, 12, 0.35f, trim);
        b.M.Cylinder(new Vector3(0, 0.115f, 0), 0.28f, 0.012f, S.SoilPatch, 12);
        for (var i = 0; i < 10; i++)
        {
            var a = Mathf.Tau * i / 10f;
            var at = new Vector3(Mathf.Cos(a) * 0.21f, 0.145f, Mathf.Sin(a) * 0.21f);
            b.M.Lump(at, new Vector3(0.060f, 0.045f, 0.060f), S.Leaf, 0, 0.1f, i);
            b.M.Pyramid(at + new Vector3(0, 0.025f, 0), 0.050f, 0.050f, 0.040f, i % 2 == 0 ? b.Pick(S.Flower, S.FlowerBlue, S.CocoaPod) : S.Bone);
        }
        b.M.Cylinder(new Vector3(0, 0.11f, 0), 0.055f, 0.40f, S.Wood, 7, 0.038f);
        var leaf = b.Pick(S.Leaf, S.LeafSun, S.LeafDark.Lightened(0.06f));
        var core = new Vector3(0, 0.60f, 0);
        b.M.Lump(new Vector3(0, 0.72f, 0), new Vector3(0.29f, 0.27f, 0.29f), leaf, 1, 0.07f, 3, core);
        for (var i = 0; i < 6; i++)
        {
            var a = Mathf.Tau * (i + 0.2f) / 6f;
            b.M.Lump(new Vector3(Mathf.Cos(a) * 0.20f, 0.62f + 0.04f * (i % 2), Mathf.Sin(a) * 0.20f), new Vector3(0.17f, 0.15f, 0.17f), leaf.Darkened(0.04f * (i % 3)), 1, 0.09f, i + 4, core);
        }
        b.M.Lump(new Vector3(-0.03f, 0.93f, 0), new Vector3(0.18f, 0.14f, 0.18f), leaf, 1, 0.08f, 9, core);
    }

    private static void Monument(BuildingKit b)
    {
        // The founder on horseback on a stepped plinth.
        var trim = S.StoneLight.On(Surface.Plain);
        for (var i = 0; i < 3; i++)
        {
            var size = 1.50f - i * 0.24f;
            b.M.Box(new Vector3(0, i == 0 ? -BuildingKit.Sink : i * 0.085f, 0), new Vector3(size, 0.085f + (i == 0 ? BuildingKit.Sink : 0), size - 0.20f), i % 2 == 0 ? S.Stone : S.StoneLight, trim.Darkened(0.05f * (2 - i)));
        }
        b.M.Box(new Vector3(0, 0.255f, 0), new Vector3(0.86f, 0.10f, 0.56f), S.StoneDark, trim);
        b.M.TaperedBox(new Vector3(0, 0.355f, 0), new Vector2(0.76f, 0.46f), new Vector2(0.70f, 0.40f), 0.52f, S.StoneLight);
        b.M.Box(new Vector3(0, 0.87f, 0), new Vector3(0.84f, 0.075f, 0.54f), trim);
        for (var i = 0; i < 4; i++)
        {
            var wide = i % 2 == 0;
            b.On(Vector3.Zero, 0.74f, 0.44f, (Side)i, () =>
            {
                if (wide)
                {
                    b.M.Box(new Vector3(0, 0.50f, 0), new Vector3(0.34f, 0.20f, 0.03f), S.Gold.On(Surface.Plain).Darkened(0.12f));
                    foreach (var y in new[] { 0.56f, 0.62f }) b.M.Box(new Vector3(0, y, 0.012f), new Vector3(0.24f, 0.018f, 0.012f), S.WoodDark.On(Surface.Plain));
                }
                else b.Banner(0, 0.84f, 0.20f, 0.30f);
            });
        }
        Horseman(b, new Vector3(-0.02f, 0.945f, 0), 1.18f, S.CopperGreen.On(Surface.Plain).Lightened(0.10f));
        // Flower corners and bollards with chains.
        foreach (var x in new[] { -0.80f, 0.80f })
        foreach (var z in new[] { -0.80f, 0.80f })
        {
            b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, z), 0.055f, 0.24f + BuildingKit.Sink, trim, 8, 0.045f);
            b.M.Lump(new Vector3(x, 0.27f, z), Vector3.One * 0.055f, trim, 0, 0f);
        }
        foreach (var (x0, z0, x1, z1) in new[] { (-0.80f, 0.80f, -0.24f, 0.80f), (0.24f, 0.80f, 0.80f, 0.80f), (0.80f, 0.80f, 0.80f, -0.80f), (-0.80f, -0.80f, 0.80f, -0.80f), (-0.80f, 0.80f, -0.80f, -0.80f) })
        {
            Vector3 p = new(x0, 0.21f, z0), q = new(x1, 0.21f, z1), m = (p + q) / 2f + Vector3.Down * 0.10f;
            b.Strut(p, m, 0.026f, S.Iron);
            b.Strut(m, q, 0.026f, S.Iron);
        }
        foreach (var x in new[] { -0.24f, 0.24f }) b.M.Cylinder(new Vector3(x, -BuildingKit.Sink, 0.80f), 0.045f, 0.24f + BuildingKit.Sink, trim, 8, 0.040f);
        foreach (var s in new[] { -1f, 1f }) b.Bed(s * 0.52f, 0.68f - 0.02f, 0.36f, 0.14f, S.Flower);
    }

    /// <summary>Rider with a raised sword on a pacing horse, looking along +X. About 0.85 high at size 1.</summary>
    private static void Horseman(BuildingKit b, Vector3 at, float size, Paint metal)
    {
        Vector3 P(float x, float y, float z) => at + new Vector3(x, y, z) * size;
        void Lump(float x, float y, float z, float rx, float ry, float rz, Paint? p = null) => b.M.Lump(P(x, y, z), new Vector3(rx, ry, rz) * size, p ?? metal, 1, 0f);
        void Limb(Vector3 from, Vector3 to, float thick, Paint? p = null) => b.Strut(from, to, thick * size, p ?? metal);
        var dark = metal.Darkened(0.14f);
        Lump(0, 0.33f, 0, 0.20f, 0.105f, 0.095f);
        Lump(0.13f, 0.35f, 0, 0.105f, 0.120f, 0.095f);
        Lump(-0.14f, 0.35f, 0, 0.115f, 0.115f, 0.100f);
        // Legs: three on the ground, the right foreleg raised.
        foreach (var (x, z, fx) in new[] { (-0.17f, -0.055f, -0.22f), (-0.13f, 0.055f, -0.10f), (0.15f, -0.055f, 0.15f) })
        {
            Limb(P(x, 0.30f, z), P((x + fx) / 2f + 0.015f, 0.15f, z), 0.060f, dark);
            Limb(P((x + fx) / 2f + 0.015f, 0.16f, z), P(fx, 0.0f, z), 0.044f, dark);
        }
        Limb(P(0.16f, 0.30f, 0.055f), P(0.29f, 0.24f, 0.055f), 0.056f);
        Limb(P(0.29f, 0.25f, 0.055f), P(0.25f, 0.11f, 0.055f), 0.044f);
        // Neck, head, mane, tail.
        Limb(P(0.15f, 0.36f, 0), P(0.285f, 0.65f, 0), 0.105f);
        Lump(0.290f, 0.65f, 0, 0.065f, 0.060f, 0.050f);
        Limb(P(0.27f, 0.67f, 0), P(0.425f, 0.575f, 0), 0.074f);
        Limb(P(0.09f, 0.42f, 0), P(0.235f, 0.715f, 0), 0.045f, dark);
        foreach (var z in new[] { -0.025f, 0.025f }) b.M.Pyramid(P(0.275f, 0.695f, z), 0.028f * size, 0.026f * size, 0.055f * size, metal);
        Limb(P(-0.24f, 0.40f, 0), P(-0.33f, 0.28f, 0), 0.050f, dark);
        Limb(P(-0.33f, 0.29f, 0), P(-0.31f, 0.12f, 0), 0.044f, dark);
        // Rider.
        b.M.Box(P(-0.02f, 0.405f, 0), new Vector3(0.20f, 0.045f, 0.205f) * size, S.Gold.On(Surface.Plain).Darkened(0.15f));
        foreach (var z in new[] { -0.105f, 0.105f })
        {
            Limb(P(-0.01f, 0.45f, z * 0.8f), P(0.065f, 0.33f, z), 0.056f);
            Limb(P(0.065f, 0.34f, z), P(0.035f, 0.20f, z), 0.046f);
        }
        b.M.TaperedBox(P(-0.02f, 0.44f, 0), new Vector2(0.115f, 0.135f) * size, new Vector2(0.125f, 0.185f) * size, 0.195f * size, metal);
        Limb(P(-0.085f, 0.63f, 0), P(-0.20f, 0.42f, 0), 0.130f, dark);
        Lump(-0.015f, 0.715f, 0, 0.058f, 0.062f, 0.055f);
        b.M.Cylinder(P(-0.015f, 0.735f, 0), 0.088f * size, 0.024f * size, dark, 8);
        b.M.Cylinder(P(-0.015f, 0.755f, 0), 0.062f * size, 0.052f * size, dark, 8, 0.050f * size);
        Limb(P(-0.02f, 0.61f, 0.10f), P(0.11f, 0.50f, 0.055f), 0.048f);
        Limb(P(-0.02f, 0.61f, -0.09f), P(0.06f, 0.74f, -0.17f), 0.052f);
        Limb(P(0.055f, 0.72f, -0.165f), P(0.130f, 1.08f, -0.20f), 0.034f, S.Gold);
        Limb(P(0.010f, 0.780f, -0.160f), P(0.120f, 0.760f, -0.185f), 0.030f, S.Gold);
    }

    private static void TriumphalArch(BuildingKit b)
    {
        // The passage runs along X through the middle tile, so a street can lead up to both faces.
        var trim = S.StoneLight.On(Surface.Plain);
        b.At(Vector3.Zero, Mathf.Pi / 2f, () =>
        {
            const float width = 2.56f, depth = 0.62f, open = 0.96f, wall = 1.56f;
            b.ArchBay(Vector3.Zero, width, wall, depth, open, 0.80f, Sandstone, 10, 0.085f);
            foreach (var s in new[] { -1f, 1f })
            {
                var x = s * (open + width) / 4f;
                b.M.Box(new Vector3(x, -BuildingKit.Sink, 0), new Vector3(0.88f, 0.20f + BuildingKit.Sink, 0.84f), S.StoneDark, trim);
                b.M.Box(new Vector3(x, 0.76f, 0), new Vector3(0.84f, 0.045f, 0.66f), trim.Darkened(0.05f));
            }
            b.M.Box(new Vector3(0, wall, 0), new Vector3(width + 0.10f, 0.07f, 0.84f), trim);
            // Attic with inscription.
            b.M.Box(new Vector3(0, wall + 0.07f, 0), new Vector3(width - 0.20f, 0.42f, 0.50f), Sandstone);
            b.M.Box(new Vector3(0, wall + 0.49f, 0), new Vector3(width - 0.06f, 0.065f, 0.62f), trim);
            foreach (var yaw in new[] { 0f, Mathf.Pi })
                b.At(Vector3.Zero, yaw, () =>
                {
                    foreach (var s in new[] { -1f, 1f })
                    {
                        foreach (var x in new[] { 0.57f, 1.19f }) b.Column(new Vector3(s * x, 0.20f, 0.365f), 0.052f, wall - 0.20f);
                        b.At(new Vector3(s * 0.88f, 0, depth / 2f), 0, () => b.Banner(0, 1.36f, 0.30f, 0.62f));
                        foreach (var x in new[] { 0.57f, 1.19f }) b.M.Box(new Vector3(s * x, wall + 0.07f, 0.30f), new Vector3(0.13f, 0.42f, 0.09f), trim);
                    }
                    b.M.Box(new Vector3(0, wall + 0.14f, 0.27f), new Vector3(0.88f, 0.27f, 0.04f), S.Gold.On(Surface.Plain).Darkened(0.10f));
                    b.M.Box(new Vector3(0, wall + 0.165f, 0.275f), new Vector3(0.82f, 0.22f, 0.04f), trim.Darkened(0.12f));
                    foreach (var (y, w) in new[] { (0.305f, 0.60f), (0.215f, 0.44f) }) b.M.Box(new Vector3(0, wall + y, 0.290f), new Vector3(w, 0.030f, 0.02f), S.Gold.On(Surface.Plain).Darkened(0.25f));
                    b.M.TaperedBox(new Vector3(0, 1.27f, 0.32f), new Vector2(0.10f, 0.06f), new Vector2(0.17f, 0.12f), 0.28f, trim);
                });
            // Horseman between two flags on top.
            b.M.Box(new Vector3(0, wall + 0.55f, 0), new Vector3(0.80f, 0.11f, 0.40f), S.Stone, trim);
            b.At(new Vector3(0, wall + 0.66f, 0), 0, () => Horseman(b, new Vector3(-0.02f, 0, 0), 1.0f, S.CopperGreen.On(Surface.Plain).Lightened(0.10f)));
            foreach (var s in new[] { -1f, 1f })
            {
                b.M.Box(new Vector3(s * 0.98f, wall + 0.55f, 0), new Vector3(0.24f, 0.09f, 0.28f), S.Stone, trim);
                b.Flag(new Vector3(s * 0.98f, wall + 0.62f, 0), 0.62f, 0.34f, 0f, new Vector3(0, 0, 1));
            }
        });
    }

    private static void Palace(BuildingKit b)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        var wall = S.PlasterWarm;
        const float storey = 0.70f;
        // Two storeys with cornice band, light corners and framed windows.
        void Facade(float span, int count, float high, float windows)
        {
            b.CornerPosts(span, 0.16f, high - 0.16f, S.StoneLight);
            b.M.Box(new Vector3(0, storey - 0.03f, 0.004f), new Vector3(span + 0.03f, 0.050f, 0.045f), trim);
            b.M.Box(new Vector3(0, high - 0.085f, 0.004f), new Vector3(span + 0.05f, 0.075f, 0.065f), trim);
            for (var i = 0; i < count; i++)
            {
                var x = ((i + 0.5f) / count - 0.5f) * windows;
                b.Window(x, 0.27f, 0.17f, 0.29f);
                b.Window(x, storey + 0.10f, 0.17f, 0.27f);
                b.M.Box(new Vector3(x, 0.575f, 0.015f), new Vector3(0.24f, 0.030f, 0.05f), trim);
            }
        }
        // Main building.
        var main = new Vector3(0, 0, -2.36f);
        b.AddHipHouse(main, 4.40f, 1.36f, 1.34f, 0.62f, wall, S.RoofSlate, 0.07f, 0.16f);
        b.On(main, 4.40f, 1.36f, Side.Back, () => Facade(4.40f, 10, 1.34f, 4.16f));
        b.On(main, 4.40f, 1.36f, Side.Front, () => Facade(4.40f, 8, 1.34f, 3.00f));
        foreach (var side in new[] { Side.Left, Side.Right }) b.On(main, 4.40f, 1.36f, side, () => Facade(1.36f, 3, 1.34f, 1.16f));
        foreach (var x in new[] { -1.40f, -0.98f, 0.98f, 1.40f })
            b.At(new Vector3(x, 1.50f, main.Z + 0.46f), 0, () => PalaceDormer(b));
        foreach (var x in new[] { -1.24f, 1.24f }) b.Chimney(new Vector3(x, 1.72f, main.Z - 0.12f), 2.18f, S.Stone, false, 0.15f);
        // Domed centre.
        var mid = new Vector3(0, 0, -2.26f);
        const float cx = 1.52f, cz = 1.72f, high = 1.62f;
        b.Walls(mid, cx, cz, high, wall, 0.16f);
        b.On(mid, cx, cz, Side.Back, () => { Facade(cx, 3, 1.34f, 1.30f); b.CornerPosts(cx, 0.16f, high - 0.16f, S.StoneLight); });
        b.On(mid, cx, cz, Side.Front, () => b.CornerPosts(cx, 0.16f, high - 0.16f, S.StoneLight));
        b.M.Box(mid + new Vector3(0, high - 0.02f, 0), new Vector3(cx + 0.14f, 0.07f, cz + 0.14f), trim);
        foreach (var (x0, z0, x1, z1) in new[] { (-1f, 1f, 1f, 1f), (1f, 1f, 1f, -1f), (1f, -1f, -1f, -1f), (-1f, -1f, -1f, 1f) })
            b.Balustrade(mid + new Vector3(x0 * cx / 2f, high + 0.05f, z0 * cz / 2f), mid + new Vector3(x1 * cx / 2f, high + 0.05f, z1 * cz / 2f), 0.12f);
        var drum = mid + new Vector3(0, high + 0.05f, 0);
        b.M.Cylinder(drum, 0.66f, 0.10f, S.StoneLight, 16);
        b.M.Cylinder(drum + new Vector3(0, 0.10f, 0), 0.58f, 0.36f, wall, 16);
        for (var i = 0; i < 8; i++)
        {
            var a = Mathf.Tau * i / 8f;
            b.At(drum + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.575f, a, () => b.ArchWindow(0, 0.17f, 0.11f, 0.17f));
            var c = Mathf.Tau * (i + 0.5f) / 8f;
            b.M.Box(drum + new Vector3(Mathf.Sin(c) * 0.60f, 0.10f, Mathf.Cos(c) * 0.60f), new Vector3(0.075f, 0.36f, 0.075f), trim);
        }
        b.M.Cylinder(drum + new Vector3(0, 0.44f, 0), 0.67f, 0.055f, trim, 16);
        b.Dome(drum + new Vector3(0, 0.52f, 0), 0.62f, 0.72f, S.CopperGreen, 16, 6);
        // Portico with grand stairs.
        b.At(mid + new Vector3(0, 0, cz / 2f), 0, () =>
        {
            foreach (var x in new[] { -0.36f, 0f, 0.36f })
            {
                b.Door(x, 0.20f, 0.42f, S.Door, 0.16f);
                b.ArchWindow(x, 0.82f, 0.15f, 0.22f);
            }
            b.Portico(Vector3.Zero, 1.30f, 0.36f, 1.18f, 0.36f, 6, S.RoofSlate, 0.16f, 0.052f);
            b.Steps(new Vector3(0, 0, 0.36f), 1.20f, 0.15f, 4, 0.08f);
            b.At(new Vector3(0, 0, 0.385f), 0, () => { b.Disc(0, 1.465f, 0.085f, 0.030f, S.Gold.On(Surface.Plain).Darkened(0.06f), 12); b.Disc(0, 1.465f, 0.050f, 0.042f, S.ShutterBlue.On(Surface.Plain), 10); });
            foreach (var s in new[] { -1f, 1f }) b.At(new Vector3(s * 0.705f, 0, 0.012f), 0, () => b.Banner(0, 1.42f, 0.11f, 0.66f));
        });
        foreach (var s in new[] { -1f, 1f })
        {
            // Wings that embrace the court, each with a pavilion at its end.
            var inside = s > 0 ? Side.Left : Side.Right;
            var outside = s > 0 ? Side.Right : Side.Left;
            var wing = new Vector3(s * 1.84f, 0, -0.80f);
            b.AddHipHouse(wing, 0.88f, 1.96f, 1.20f, 0.52f, wall, S.RoofSlate, 0.07f, 0.16f);
            foreach (var side in new[] { inside, outside }) b.On(wing, 0.88f, 1.96f, side, () => Facade(1.96f, 5, 1.20f, 1.76f));
            var end = new Vector3(s * 1.84f, 0, 0.50f);
            b.AddHipHouse(end, 1.08f, 1.02f, 1.42f, 0.70f, wall, S.RoofSlate, 0.06f, 0.16f, 0.24f);
            foreach (var side in new[] { Side.Front, inside, outside }) b.On(end, 1.08f, 1.02f, side, () => Facade(1.08f, 2, 1.42f, 0.86f));
            b.M.Box(end + new Vector3(0, 2.10f, 0), new Vector3(0.18f, 0.06f, 0.18f), trim);
            b.Flag(end + new Vector3(0, 2.10f, 0), 0.52f, 0.40f, 0f, new Vector3(s > 0 ? -1 : 1, 0, 0));
            // Garden: lawns with clipped hedges and flowers.
            Parterre(b, new Vector3(s * 1.34f, 0, 2.22f), 1.74f, 1.72f);
            for (var i = 0; i < 2; i++) b.Cypress(s * 0.36f, 1.56f + i * 1.26f, 0.66f);
            b.Topiary(s * 0.78f, -0.42f, 1.15f);
            b.Topiary(s * 1.10f, 0.96f, 1.15f);
            // Railing with stone posts and the gate.
            b.M.Box(new Vector3(s * 1.40f, -BuildingKit.Sink, 3.34f), new Vector3(1.92f, 0.12f + BuildingKit.Sink, 0.12f), S.Stone, trim);
            for (var i = 0; i < 4; i++) GatePost(b, new Vector3(s * (0.44f + i * 0.64f), 0, 3.34f), i == 0 ? 0.52f : 0.34f);
            for (var i = 0; i < 15; i++)
                if (i % 5 != 0) b.M.Box(new Vector3(s * (0.44f + i * 0.128f), 0.12f, 3.34f), new Vector3(0.028f, 0.17f, 0.028f), S.Iron);
            b.M.Box(new Vector3(s * 1.40f, 0.255f, 3.34f), new Vector3(1.90f, 0.030f, 0.032f), S.Iron);
            for (var i = 0; i < 5; i++) b.M.Box(new Vector3(s * 2.36f, -0.05f, 1.36f + i * 0.40f), new Vector3(0.09f, 0.26f, 0.40f), S.LeafDark, S.Leaf);
        }
        b.Fountain(0, 0.42f, 0.44f);
    }

    /// <summary>Small round-headed roof window of the palace, front at local z = 0.</summary>
    private static void PalaceDormer(BuildingKit b)
    {
        b.M.Box(new Vector3(0, -0.06f, -0.09f), new Vector3(0.22f, 0.25f, 0.24f), S.StoneLight.On(Surface.Plain));
        b.GableRoof(new Vector3(0, 0.19f, -0.09f), 0.22f, 0.24f, 0.12f, S.RoofSlate, S.StoneLight.On(Surface.Plain), false, 0.03f, 0.03f);
        b.At(new Vector3(0, 0, 0.03f), 0, () => b.Window(0, 0.02f, 0.13f, 0.14f));
    }

    private static void GatePost(BuildingKit b, Vector3 at, float height)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        b.M.Box(at + new Vector3(0, -BuildingKit.Sink, 0), new Vector3(0.14f, height + BuildingKit.Sink, 0.14f), trim.Darkened(0.05f));
        b.M.Box(at + new Vector3(0, height, 0), new Vector3(0.18f, 0.035f, 0.18f), trim);
        b.M.Lump(at + new Vector3(0, height + 0.075f, 0), Vector3.One * 0.052f, height > 0.4f ? S.Gold : trim, 0, 0f);
    }

    /// <summary>Formal garden bed: lawn, clipped border hedge, flower cross and a ball tree in the middle.</summary>
    private static void Parterre(BuildingKit b, Vector3 at, float sx, float sz)
    {
        b.M.Box(at + new Vector3(0, -0.10f, 0), new Vector3(sx, 0.125f, sz), S.Stone.On(Surface.Plain), S.Lawn);
        const float t = 0.085f;
        foreach (var s in new[] { -1f, 1f })
        {
            b.BoxHedge(at.X, at.Z + s * (sz - t) / 2f, sx, t);
            b.BoxHedge(at.X + s * (sx - t) / 2f, at.Z, t, sz - t * 2f);
        }
        foreach (var (x, z) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
        {
            var c = at + new Vector3(x * sx * 0.235f, 0, z * sz * 0.235f);
            b.M.Cylinder(c + new Vector3(0, 0.01f, 0), 0.215f, 0.075f, S.LeafDark, 10, 0.205f, S.Leaf);
            var paint = x * z > 0 ? S.Flower : S.Bone;
            for (var i = 0; i < 7; i++)
            {
                var a = Mathf.Tau * i / 6f;
                var r = i == 6 ? 0f : 0.125f;
                b.M.Lump(c + new Vector3(Mathf.Cos(a) * r, 0.095f, Mathf.Sin(a) * r), new Vector3(0.050f, 0.036f, 0.050f), i == 6 ? S.CocoaPod : paint, 0, 0.1f, i);
            }
        }
        b.Topiary(at.X, at.Z, 1.25f, 0.02f);
    }

    private static void Cathedral(BuildingKit b)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        var wall = Sandstone;
        const float nave = 1.36f, naveWall = 1.98f, z0 = -1.60f, z1 = 1.90f;
        var length = z1 - z0;
        var centre = (z0 + z1) / 2f;
        // Nave.
        var body = b.AddHouse(new Vector3(0, 0, centre), nave, length, naveWall, 0.98f, wall, S.RoofSlate, false, wall, 0.10f, 0.20f);
        // Aisles, buttresses and flying arches.
        const float aisle = 0.56f, aisleWall = 0.96f;
        float[] bays = [1.44f, 0.86f, 0.28f];
        foreach (var s in new[] { -1f, 1f })
        {
            var x = s * (nave + aisle) / 2f;
            b.Walls(new Vector3(x, 0, centre), aisle, length, aisleWall, wall, 0.20f);
            b.At(new Vector3(x + s * 0.03f, aisleWall - 0.02f, centre), s * Mathf.Pi / 2f, () => b.LeanRoof(Vector3.Zero, length, aisle + 0.08f, 0.36f, S.RoofSlate));
            var side = s > 0 ? Side.Right : Side.Left;
            b.On(new Vector3(0, 0, 0), nave + aisle * 2f, 1f, side, () =>
            {
                foreach (var z in bays) b.ArchWindow(-s * z, 0.34f, 0.18f, 0.32f);
                b.ArchWindow(s * 1.34f, 0.34f, 0.18f, 0.32f);
            });
            b.On(new Vector3(0, 0, 0), nave, 1f, side, () =>
            {
                foreach (var z in bays) b.ArchWindow(-s * z, 1.42f, 0.17f, 0.28f);
                b.ArchWindow(s * 1.34f, 1.42f, 0.17f, 0.28f);
            });
            foreach (var z in new[] { 1.15f, 0.57f, -0.02f, -1.58f })
            {
                var p = new Vector3(s * (nave / 2f + aisle + 0.08f), 0, z);
                b.M.TaperedBox(p + new Vector3(0, -BuildingKit.Sink, 0), new Vector2(0.24f, 0.17f), new Vector2(0.15f, 0.13f), 1.30f + BuildingKit.Sink, S.Stone);
                b.M.Box(p + new Vector3(0, 1.28f, 0), new Vector3(0.18f, 0.04f, 0.17f), trim);
                b.M.Pyramid(p + new Vector3(0, 1.32f, 0), 0.14f, 0.14f, 0.24f, trim);
                b.Strut(p + new Vector3(-s * 0.04f, 1.20f, 0), new Vector3(s * (nave / 2f - 0.02f), 1.74f, z), 0.095f, trim);
            }
        }
        // Transept.
        var cross = new Vector3(0, 0, -0.80f);
        const float tx = 3.50f, tz = 1.00f;
        var transept = b.AddHouse(cross, tx, tz, 1.86f, 0.82f, wall, S.RoofSlate, true, wall, 0.09f, 0.20f);
        foreach (var side in new[] { Side.Left, Side.Right })
            b.On(transept, side, () =>
            {
                b.CornerPosts(tz, 0.18f, 1.66f, S.Stone);
                b.RoseWindow(0, 1.58f, 0.24f);
                foreach (var x in new[] { -0.23f, 0f, 0.23f }) b.ArchWindow(x, 0.72f, 0.12f, 0.36f);
                b.M.Box(new Vector3(0, 0, 0.02f), new Vector3(0.40f, 0.44f, 0.07f), trim);
                b.At(new Vector3(0, 0, 0.045f), 0, () => b.Door(0, 0.26f, 0.38f, S.Door));
                b.M.GableRoof(new Vector3(0, 0.44f, 0.02f), 0.40f, 0.08f, 0.17f, trim, false, 0.02f, trim);
            });
        foreach (var x in new[] { -tx / 2f, tx / 2f })
        foreach (var z in new[] { -tz / 2f, tz / 2f }) Pinnacle(b, cross + new Vector3(x * 0.985f, 0, z), 0.15f, 1.96f, 0.30f);
        // Crossing tower.
        var lantern = cross + new Vector3(0, 2.40f, 0);
        b.M.Cylinder(lantern, 0.43f, 0.84f, wall, 8);
        for (var i = 0; i < 4; i++) b.On(lantern, 0.80f, 0.80f, (Side)i, () => b.At(new Vector3(0, 0, -0.005f), 0, () => b.ArchWindow(0, 0.42f, 0.15f, 0.24f)));
        b.M.Cylinder(lantern + new Vector3(0, 0.83f, 0), 0.48f, 0.05f, trim, 8);
        b.Spire(lantern + new Vector3(0, 0.90f, 0), 0.44f, 1.42f, S.CopperGreen, 8);
        // Choir: high apse with a lower ambulatory around it.
        var apse = new Vector3(0, 0, z0);
        b.M.Cylinder(apse + new Vector3(0, -0.1f, 0), 1.16f, 0.30f, S.StoneDark, 14);
        b.M.Cylinder(apse + new Vector3(0, 0.1f, 0), 1.12f, 0.76f, wall, 14);
        b.M.Cylinder(apse + new Vector3(0, 0.84f, 0), 1.20f, 0.05f, S.TimberFrame, 14);
        b.M.Cylinder(apse + new Vector3(0, 0.88f, 0), 1.20f, 0.42f, S.RoofSlate, 14, 0.62f);
        b.M.Cylinder(apse, 0.66f, naveWall, wall, 12);
        b.Spire(apse + new Vector3(0, naveWall, 0), 0.80f, 1.05f, S.RoofSlate, 12, false);
        for (var i = 0; i < 5; i++)
        {
            var a = Mathf.Pi + (i - 2) * 0.62f;
            var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            b.At(apse + d * 1.10f, a, () => b.ArchWindow(0, 0.32f, 0.17f, 0.28f));
            b.At(apse + d * 0.645f, a, () => b.ArchWindow(0, 1.40f, 0.15f, 0.30f));
        }
        // West front: two towers, portal, rose window, gallery.
        const float tw = 0.92f, towerWall = 3.06f;
        foreach (var s in new[] { -1f, 1f })
        {
            var t = new Vector3(s * 0.98f, 0, 2.14f);
            b.Walls(t, tw, tw, towerWall, wall, 0.24f);
            for (var i = 0; i < 4; i++)
                b.On(t, tw, tw, (Side)i, () =>
                {
                    b.CornerPosts(tw, 0.22f, towerWall - 0.24f, S.Stone);
                    foreach (var y in new[] { 1.02f, 1.96f }) b.M.Box(new Vector3(0, y, 0.006f), new Vector3(tw + 0.07f, 0.055f, 0.055f), trim);
                    b.ArchWindow(0, 0.42f, 0.18f, 0.34f);
                    b.ArchWindow(0, 1.24f, 0.18f, 0.42f);
                    foreach (var x in new[] { -0.16f, 0.16f }) b.ArchWindow(x, 2.18f, 0.17f, 0.48f, S.WoodDark);
                });
            b.On(t, tw, tw, Side.Front, () => b.Banner(0, 1.94f, 0.20f, 0.66f));
            foreach (var x in new[] { -1f, 1f })
            foreach (var z in new[] { -1f, 1f }) Pinnacle(b, t + new Vector3(x, 0, z) * (tw / 2f), 0.15f, towerWall + 0.12f, 0.30f);
            b.M.Box(t + new Vector3(0, towerWall - 0.02f, 0), new Vector3(tw + 0.12f, 0.07f, tw + 0.12f), trim);
            b.Spire(t + new Vector3(0, towerWall + 0.09f, 0), 0.41f, 1.42f, S.RoofSlate, 8);
            var top = t + new Vector3(0, towerWall + 1.60f, 0);
            b.M.Box(top, new Vector3(0.030f, 0.24f, 0.030f), S.Gold);
            b.M.Box(top + new Vector3(0, 0.13f, 0), new Vector3(0.14f, 0.030f, 0.030f), S.Gold);
        }
        var front = new Vector3(0, 0, 2.12f);
        b.Walls(front, 1.08f, 0.76f, 2.22f, wall, 0.24f);
        b.GableRoof(front + new Vector3(0, 2.22f, 0), 1.04f, 0.76f, 0.70f, S.RoofSlate, wall, false, 0.02f, 0.03f);
        b.On(front, 1.08f, 0.76f, Side.Front, () =>
        {
            b.RoseWindow(0, 1.62f, 0.30f, 12);
            b.M.Box(new Vector3(0, 1.08f, 0.01f), new Vector3(1.04f, 0.05f, 0.07f), trim);
            b.M.Box(new Vector3(0, 2.08f, 0.01f), new Vector3(1.04f, 0.05f, 0.07f), trim);
            b.Disc(0, 2.46f, 0.10f, 0.030f, trim, 10);
            b.Disc(0, 2.46f, 0.065f, 0.040f, S.Gold.On(Surface.Plain), 10);
            // Stepped portal under its own gable.
            for (var i = 0; i < 3; i++)
            {
                var (w, h, z) = (0.62f - i * 0.13f, 0.66f - i * 0.07f, 0.18f - i * 0.035f);
                foreach (var x in new[] { -1f, 1f }) b.M.Box(new Vector3(x * (w / 2f - 0.03f), 0, z / 2f), new Vector3(0.065f, h, z), i % 2 == 0 ? trim : S.Stone.On(Surface.Plain));
            }
            b.M.Box(new Vector3(0, 0.62f, 0.10f), new Vector3(0.66f, 0.06f, 0.20f), trim);
            b.GableRoof(new Vector3(0, 0.68f, 0.09f), 0.60f, 0.18f, 0.36f, S.RoofSlate, trim, false, 0.04f, 0.02f);
            b.At(new Vector3(0, 0, 0.185f), 0, () => b.Disc(0, 0.80f, 0.070f, 0.022f, S.ShutterBlue.On(Surface.Plain), 10));
            b.Door(0, 0.34f, 0.54f, S.Door, 0.08f);
            b.Steps(new Vector3(0, 0, 0.14f), 0.86f, 0.09f, 4, 0.075f);
        });
        // Green and lamps in the free corners.
        b.Tree(1.68f, 0.42f, 0.70f);
        b.Tree(-1.68f, 0.52f, 0.70f, S.LeafSun);
        b.Tree(1.58f, -2.42f, 0.90f);
        b.Tree(-1.56f, -2.46f, 0.86f, S.LeafSun);
        b.Bush(1.72f, 1.10f, 0.85f);
        b.Bush(-1.72f, 1.16f, 0.85f);
        b.LampPost(-0.66f, 2.86f);
        b.LampPost(0.66f, 2.86f);
        b.Bush(1.70f, 2.74f, 0.8f, S.LeafSun);
    }

    /// <summary>Square stone shaft with a pointed cap (Gothic corners).</summary>
    private static void Pinnacle(BuildingKit b, Vector3 at, float size, float height, float cap)
    {
        var trim = S.StoneLight.On(Surface.Plain);
        b.M.Box(at + new Vector3(0, -BuildingKit.Sink, 0), new Vector3(size, height + BuildingKit.Sink, size), S.Stone);
        b.M.Box(at + new Vector3(0, height, 0), new Vector3(size + 0.04f, 0.035f, size + 0.04f), trim);
        b.M.Pyramid(at + new Vector3(0, height + 0.035f, 0), size, size, cap, trim);
    }
}

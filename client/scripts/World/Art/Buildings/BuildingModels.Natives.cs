using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Native village: round clay houses with painted bands under high reed cones, carved posts, drying racks and
/// plants on heaped earth beds. No straight ridge anywhere: the cones tell the village from every other settlement.
/// The tribe's colour is on woven banners and hangings.</summary>
public static partial class BuildingModels
{
    private static void RegisterNatives()
    {
        Add("native:native_chief_hut", NativeChiefHut);
        Add("native:native_hut", NativeHut, 3);
        Add("native:native_fisher", NativeFisher);
        Add("native:native_hunting_hut", NativeHuntingHut);
        Add("native:native_wood_gatherer", NativeWoodGatherer);
        Add("native:native_tobacco_field", b => NativeField(b, Tobacco));
        Add("native:native_spice_field", b => NativeField(b, Spice));
        Add("native:native_bast_field", b => NativeField(b, Agave));
        Add("native:native_tobacco_roller", NativeTobaccoRoller);
        Add("native:native_weaving_hut", NativeWeavingHut);
        Add("native:native_brew_hut", NativeBrewHut);
    }

    // ---------------------------------------------------------------- shared parts

    /// <summary>Reed cone in overlapping layers with a tied tuft on top. <paramref name="at"/> is the middle of the wall
    /// tops, <paramref name="radius"/> the eave.</summary>
    private static void ReedCone(BuildingKit b, Vector3 at, float radius, float height, int layers = 3, int segments = 14)
    {
        var drop = height / radius * 0.10f;
        for (var i = 0; i < layers; i++)
        {
            float t0 = i / (float)layers, t1 = (i + 1f) / layers;
            float r0 = radius * (1f - t0) + (i > 0 ? 0.035f : 0), r1 = Mathf.Max(radius * (1f - t1), 0.045f);
            float y0 = height * t0 - (i > 0 ? 0.035f : drop), y1 = height * t1;
            var reed = S.Reed.Darkened(0.05f * (layers - 1 - i));
            b.M.Cylinder(at + new Vector3(0, y0, 0), r0, 0.040f, reed.Darkened(0.20f), segments, r0);
            b.M.Cylinder(at + new Vector3(0, y0 + 0.035f, 0), r0, y1 - y0 - 0.035f, reed, segments, r1);
        }
        // Tied top.
        b.M.Cylinder(at + new Vector3(0, height - 0.03f, 0), 0.052f, 0.055f, S.WoodDark.On(Surface.Plain), 8, 0.045f);
        b.M.Cylinder(at + new Vector3(0, height + 0.02f, 0), 0.036f, 0.13f, S.Reed.Lightened(0.05f), 8, 0.080f);
        for (var i = 0; i < 3; i++)
        {
            var a = Mathf.Tau * i / 3f + 0.5f;
            b.Strut(at + new Vector3(0, height + 0.02f, 0), at + new Vector3(Mathf.Cos(a) * 0.055f, height + 0.20f, Mathf.Sin(a) * 0.055f), 0.020f, S.Wood);
        }
    }

    /// <summary>Clay house: battered round wall between posts, painted band, reed cone, doorway with a hide and a small
    /// canopy towards local +Z. <paramref name="stretch"/> &gt; 1 makes it oval along X.</summary>
    private static void ClayHut(BuildingKit b, Vector3 at, float yaw, float radius, float wall, float roof, Paint band, float stretch = 1f, float eave = 0.08f, bool canopy = true) => b.At(at, yaw, () =>
    {
        const int seg = 14;
        b.M.Placed(new Transform3D(new Basis(new Vector3(stretch, 0, 0), Vector3.Up, Vector3.Back), Vector3.Zero), () =>
        {
            b.M.Cylinder(new Vector3(0, -BuildingKit.Sink, 0), radius + 0.035f, 0.07f + BuildingKit.Sink, S.Mud.Darkened(0.28f), seg, radius + 0.02f);
            b.M.Cylinder(new Vector3(0, 0.06f, 0), radius, wall - 0.06f, S.Mud, seg, radius * 0.95f);
            ReedCone(b, new Vector3(0, wall, 0), radius + eave, roof);
        });
        // Posts and the painted band: triangles in two earth colours around the wall.
        for (var i = 0; i < seg; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / seg;
            var d = new Vector3(Mathf.Sin(a) * stretch, 0, Mathf.Cos(a));
            var n = new Vector3(Mathf.Sin(a) / stretch, 0, Mathf.Cos(a)).Normalized();
            if (n.Z > 0.93f && Mathf.Abs(d.X) * radius < 0.17f) continue;
            var facing = Mathf.Atan2(n.X, n.Z);
            b.At(d * radius * 0.965f, facing, () =>
            {
                var w = Mathf.Tau * radius / seg * 0.40f;
                float y = wall * 0.46f, h = wall * 0.24f;
                var up = i % 2 == 0;
                b.M.TriFacing(new Vector3(-w, up ? y : y + h, 0.026f), new Vector3(w, up ? y : y + h, 0.026f), new Vector3(0, up ? y + h : y, 0.026f), up ? band : S.Bone.Darkened(0.06f), Vector3.Back);
                b.M.Box(new Vector3(0, y - 0.030f, 0.012f), new Vector3(w * 2.4f, 0.018f, 0.020f), band.Darkened(0.12f));
                if (i % 3 == 0) b.M.Box(new Vector3(w * 1.25f, 0, 0.012f), new Vector3(0.042f, wall, 0.042f), S.Wood);
            });
        }
        // Doorway.
        var doorHigh = Mathf.Min(wall * 0.86f, 0.40f);
        b.At(new Vector3(0, 0, radius - 0.005f), 0, () =>
        {
            b.M.Box(new Vector3(0, 0, 0), new Vector3(0.22f, doorHigh, 0.05f), S.Char.On(Surface.Plain).Lightened(0.05f));
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.12f, -0.05f, 0.02f), new Vector3(0.045f, doorHigh + 0.08f, 0.055f), S.WoodDark);
            b.M.Box(new Vector3(0, doorHigh, 0.02f), new Vector3(0.32f, 0.045f, 0.060f), S.WoodDark);
            b.Drape(-0.045f, doorHigh, 0.12f, doorHigh * 0.88f, S.Hide.Darkened(0.05f), false, 0.03f, 0.8f);
            b.M.Box(new Vector3(0, -0.06f, 0.09f), new Vector3(0.26f, 0.085f, 0.13f), S.Boulder.On(Surface.Plain));
            if (!canopy) return;
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.17f, -BuildingKit.Sink, 0.21f), new Vector3(0.034f, doorHigh + 0.10f + BuildingKit.Sink, 0.034f), S.Wood);
            b.M.GableRoof(new Vector3(0, doorHigh + 0.08f, 0.10f), 0.36f, 0.30f, 0.17f, S.Reed.Lightened(0.03f), false, 0.04f, S.Reed.Darkened(0.2f));
        });
    });

    /// <summary>Carved post: painted rings, a notched face of an animal and on tall ones a bird with spread wings.</summary>
    private static void CarvedPost(BuildingKit b, float x, float z, float height, float yaw = 0f, bool bird = true) => b.At(new Vector3(x, 0, z), yaw, () =>
    {
        var r = 0.060f + 0.018f * height;
        b.M.Cylinder(new Vector3(0, -BuildingKit.Sink, 0), r * 1.05f, height + BuildingKit.Sink, S.Wood, 8, r * 0.90f);
        Paint[] rings = [S.SignalRed.Darkened(0.08f), S.Ochre, S.Bone.Darkened(0.05f), S.ShutterBlue.On(Surface.Plain)];
        for (var i = 0; i < 4; i++) b.M.Cylinder(new Vector3(0, height * (0.12f + 0.23f * i), 0), r * 1.22f, height * 0.055f, rings[i], 8, r * 1.18f);
        foreach (var (y, k) in new[] { (0.24f, 0), (0.70f, 1) })
        {
            // Animal head: brow, muzzle, two eyes.
            b.M.Box(new Vector3(0, height * y + 0.075f, r * 0.8f), new Vector3(r * 2.1f, 0.035f, r * 0.7f), S.WoodDark);
            b.M.Box(new Vector3(0, height * y, r * 0.95f), new Vector3(r * 0.9f, 0.065f, r * (k == 0 ? 1.2f : 0.9f)), S.WoodLight);
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * r * 0.62f, height * y + 0.045f, r * 0.92f), new Vector3(r * 0.42f, 0.028f, 0.03f), S.Bone);
        }
        if (!bird) { b.M.Cylinder(new Vector3(0, height, 0), r * 1.1f, 0.05f, S.Ochre, 8, r * 0.3f); return; }
        b.M.Lump(new Vector3(0, height + 0.07f, 0.01f), new Vector3(0.075f, 0.095f, 0.085f), S.Wood.On(Surface.Plain), 0, 0f);
        b.M.Lump(new Vector3(0, height + 0.185f, 0.045f), Vector3.One * 0.055f, S.WoodLight.On(Surface.Plain), 0, 0f);
        b.Strut(new Vector3(0, height + 0.18f, 0.08f), new Vector3(0, height + 0.155f, 0.16f), 0.036f, S.Ochre);
        foreach (var s in new[] { -1f, 1f })
            for (var i = 0; i < 3; i++)
                b.Strut(new Vector3(s * 0.03f, height + 0.045f + 0.030f * i, -0.02f), new Vector3(s * (0.17f + 0.025f * i), height + 0.055f + 0.058f * i, -0.04f), 0.052f, i switch { 0 => S.SignalRed.Darkened(0.08f), 1 => S.Bone.Darkened(0.05f), _ => S.ShutterBlue.On(Surface.Plain) });
    });

    /// <summary>Woven hanging in the tribe's colour between two poles, with a patterned border and feathers.</summary>
    private static void TribeBanner(BuildingKit b, float x, float z, float height, float size = 1f, float yaw = 0f) => b.At(new Vector3(x, 0, z), yaw, () =>
    {
        b.M.Cylinder(new Vector3(0, -BuildingKit.Sink, 0), 0.022f, height + BuildingKit.Sink, S.WoodDark, 5, 0.018f);
        float w = 0.24f * size, h = 0.42f * size, y = height - 0.10f;
        b.M.Box(new Vector3(0, y, 0.02f), new Vector3(w + 0.08f, 0.026f, 0.026f), S.WoodLight);
        b.Drape(0, y, w, h, S.Cloth, true, 0.02f, 0.92f);
        foreach (var s in new[] { -1f, 1f })
        {
            var face = s > 0 ? 0.064f : -0.008f;
            for (var i = 0; i < 3; i++) b.M.TriFacing(new Vector3((i - 1.45f) * w * 0.31f, y - h * 0.62f, face), new Vector3((i - 0.55f) * w * 0.31f, y - h * 0.62f, face), new Vector3((i - 1f) * w * 0.31f, y - h * 0.40f, face), S.Bone, new Vector3(0, 0, s));
            b.M.QuadFacing(new Vector3(-w * 0.46f, y - h * 0.70f, face), new Vector3(w * 0.46f, y - h * 0.70f, face), new Vector3(w * 0.46f, y - h * 0.78f, face), new Vector3(-w * 0.46f, y - h * 0.78f, face), S.Bone, new Vector3(0, 0, s));
        }
        for (var i = -1; i <= 1; i++)
            b.Strut(new Vector3(0, height - 0.03f, 0), new Vector3(i * 0.075f, height + 0.13f - 0.02f * Mathf.Abs(i), 0), 0.030f, i == 0 ? S.Bone : S.SignalRed.Darkened(0.05f));
    });

    /// <summary>Heaped round bed with plants, as in shifting cultivation.</summary>
    private static void EarthBed(BuildingKit b, float x, float z, float radius, Action<BuildingKit, float, float, float, int> plant, int plants, int seed)
    {
        b.M.Cylinder(new Vector3(x, -0.03f, z), radius, 0.065f, S.SoilPatch.Lightened(0.06f), 11, radius * 0.74f);
        b.M.Cylinder(new Vector3(x, 0.035f, z), radius * 0.74f, 0.028f, S.SoilPatch.Lightened(0.10f), 11, radius * 0.35f);
        for (var i = 0; i < plants; i++)
        {
            var center = plants > 3 && i == 0;
            var a = Mathf.Tau * i / (plants > 3 ? plants - 1 : plants) + seed;
            var r = plants == 1 || center ? 0f : radius * 0.56f;
            plant(b, x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r, 0.035f, seed * 5 + i);
        }
    }

    private static void Tobacco(BuildingKit b, float x, float z, float y, int seed)
    {
        var h = 1.05f + 0.35f * TerrainHeights.Hash01(seed, 1, 67);
        for (var layer = 0; layer < 2; layer++)
        for (var i = 0; i < 5; i++)
        {
            var a = Mathf.Tau * (i + layer * 0.5f) / 5f + seed;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var side = new Vector3(-d.Z, 0, d.X) * 0.048f;
            var root = new Vector3(x, y + (0.03f + 0.12f * layer) * h, z);
            var mid = root + d * 0.070f + Vector3.Up * 0.080f * h;
            var tip = root + d * (0.140f - 0.035f * layer) + Vector3.Up * 0.055f * h;
            var n = (Vector3.Up + d * 0.35f).Normalized();
            b.M.TriSmooth(root, mid - side, mid + side, n, n, n, S.TobaccoLeaf.Darkened(0.12f));
            b.M.TriSmooth(mid - side, mid + side, tip, n, n, n, S.TobaccoLeaf);
        }
        b.M.Lump(new Vector3(x, y + 0.24f * h, z), new Vector3(0.032f, 0.05f, 0.032f), S.TobaccoLeaf.Lightened(0.10f), 0);
    }

    private static void Spice(BuildingKit b, float x, float z, float y, int seed)
    {
        var h = 0.26f + 0.08f * TerrainHeights.Hash01(seed, 2, 67);
        b.M.Lump(new Vector3(x, y + h * 0.50f, z), new Vector3(0.095f, h * 0.55f, 0.095f), S.SpiceShrub.Lightened(0.05f), 0, 0.14f, seed + 1, new Vector3(x, y, z));
        for (var i = 0; i < 5; i++)
        {
            var a = Mathf.Tau * i / 5f + seed;
            b.M.Pyramid(new Vector3(x + Mathf.Cos(a) * 0.072f, y + h * (i % 2 == 0 ? 0.92f : 0.62f), z + Mathf.Sin(a) * 0.072f), 0.048f, 0.048f, i % 2 == 0 ? 0.055f : -0.065f, S.SpicePod);
        }
    }

    /// <summary>Fibre plant: a star of stiff pale leaves.</summary>
    private static void Agave(BuildingKit b, float x, float z, float y, int seed)
    {
        for (var i = 0; i < 9; i++)
        {
            var inner = i >= 6;
            var a = Mathf.Tau * i / (inner ? 3f : 6f) + seed + (inner ? 0.5f : 0f);
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var side = new Vector3(-d.Z, 0, d.X) * 0.030f;
            var root = new Vector3(x, y, z);
            var tip = root + d * (inner ? 0.06f : 0.135f) + Vector3.Up * (inner ? 0.30f : 0.21f);
            var mid = root + d * 0.055f + Vector3.Up * 0.075f;
            var leaf = S.Bast.Lerp(S.LeafSun.Color, 0.25f).Lightened(0.10f + 0.06f * (i % 2));
            var n = (Vector3.Up * 0.7f + d).Normalized();
            b.M.TriSmooth(root, mid - side, mid + side, n, n, n, leaf.Darkened(0.14f));
            b.M.TriSmooth(mid - side, mid + side, tip, n, n, n, leaf);
            b.M.TriSmooth(mid - side, mid + side, tip, -n, -n, -n, leaf.Darkened(0.06f));
        }
    }

    /// <summary>Hank of light fibres hanging from a bar.</summary>
    private static void FibreHank(BuildingKit b, float x, float top, float length, Paint paint)
    {
        b.M.Cylinder(new Vector3(x, top - 0.05f, 0), 0.020f, 0.06f, paint.Darkened(0.15f), 6, 0.026f);
        b.M.Cylinder(new Vector3(x, top - length, 0), 0.046f, length - 0.05f, paint, 6, 0.020f);
    }

    // ---------------------------------------------------------------- village

    /// <summary>Oval great house of the chief with a store hut, two carved posts, a fire place with log seats, banners.</summary>
    private static void NativeChiefHut(BuildingKit b)
    {
        ClayHut(b, new Vector3(-0.32f, 0, -0.42f), 0.12f, 0.70f, 0.70f, 1.22f, S.SignalRed.Darkened(0.10f), 1.16f, 0.10f);
        ClayHut(b, new Vector3(1.02f, 0, -0.96f), 0.3f, 0.29f, 0.42f, 0.66f, S.Ochre, 1f, 0.06f, false);
        // Place in front of the house.
        b.Campfire(0.36f, 0.76f, 1.35f, true);
        foreach (var (x, z, a) in new[] { (0.36f, 1.16f, 0.05f), (0.74f, 0.96f, 0.9f), (-0.02f, 1.00f, -0.75f) }) b.At(new Vector3(x, 0.045f, z), a, () => b.M.LogX(Vector3.Zero, 0.058f, 0.34f, S.Wood, 7));
        CarvedPost(b, -0.72f, 0.72f, 1.16f, 0.15f);
        CarvedPost(b, 1.18f, 0.28f, 1.36f, 0.3f);
        TribeBanner(b, -1.18f, 0.82f, 1.30f, 1.45f);
        TribeBanner(b, 0.62f, -0.22f, 1.14f, 1.15f);
        b.HideFrame(1.18f, -0.32f, 0.5f, 1.05f);
        b.ClayPot(-0.98f, 1.10f, 1.35f);
        b.ClayPot(-0.76f, 1.18f, 1.05f, S.Mud);
        b.Basket(-1.18f, 1.16f, 1.1f, S.Ochre);
        b.Basket(1.16f, 1.12f, 1.1f, S.SpicePod);
        b.ClayPot(1.24f, 0.86f, 1.15f, null, S.Ochre);
        b.Bush(-1.22f, -1.20f, 1.2f);
        b.Bush(0.42f, -1.24f, 0.9f, S.LeafSun);
    }

    /// <summary>Family house with a cooking fire and one of three yards: hide, clay pots, garden bed.</summary>
    private static void NativeHut(BuildingKit b)
    {
        ClayHut(b, new Vector3(-0.22f, 0, -0.24f), b.Pick(0.25f, -0.05f, 0.45f), b.Pick(0.50f, 0.48f, 0.52f), b.Pick(0.56f, 0.60f, 0.54f), b.Pick(0.96f, 1.04f, 0.88f), b.Pick(S.Ochre, S.SignalRed.Darkened(0.10f), S.ShutterBlue.On(Surface.Plain)), b.Pick(1f, 1f, 1.12f));
        b.Campfire(b.Pick(0.56f, 0.40f, 0.62f), b.Pick(0.56f, 0.64f, 0.44f), 1f, b.Variant != 1);
        switch (b.Variant)
        {
            case 0:
                b.HideFrame(0.70f, -0.12f, 0.6f, 1f);
                b.ClayPot(-0.62f, 0.60f, 1.2f);
                b.Basket(-0.40f, 0.72f, 0.9f, S.Ochre);
                break;
            case 1:
                b.ClayPot(0.72f, 0.22f, 1.35f, null, S.Ochre);
                b.ClayPot(0.80f, 0.42f, 1f, S.Mud);
                b.ClayPot(0.62f, 0.02f, 0.95f);
                b.At(new Vector3(-0.50f, 0.045f, 0.70f), 0.3f, () => b.M.LogX(Vector3.Zero, 0.055f, 0.34f, S.Wood, 7));
                break;
            default:
                EarthBed(b, -0.50f, 0.66f, 0.23f, (k, x, z, y, s) => k.M.Lump(new Vector3(x, y + 0.05f, z), new Vector3(0.060f, 0.065f, 0.060f), S.LeafSun, 0, 0.14f, s + 1), 5, 2);
                b.Basket(0.16f, 0.78f, 0.9f, S.SpicePod);
                break;
        }
        TribeBanner(b, 0.74f, -0.66f, 0.92f, 0.95f);
        b.Bush(-0.80f, -0.80f, 0.9f, b.Pick(S.Leaf, S.LeafSun, S.LeafDark));
    }

    /// <summary>Small reed hut, a dugout canoe and fish on a rack.</summary>
    private static void NativeFisher(BuildingKit b)
    {
        ClayHut(b, new Vector3(-0.16f, 0, -0.17f), 0.1f, 0.215f, 0.30f, 0.50f, S.ShutterBlue.On(Surface.Plain), 1f, 0.05f, false);
        // Front half over the water (DD-095): a row of driven logs holds the bank, a notched log leads down to a landing of
        // lashed poles, the dugout floats beside it.
        const float face = 0.10f;
        var water = -S.HarbourWater;
        var landing = water + 0.12f;
        b.M.Box(new Vector3(0, -S.HarbourDepth, face - 0.10f), new Vector3(0.94f, S.HarbourDepth + 0.005f, 0.08f), S.WoodDark, S.SoilPatch);
        // Ground of the hut: the whole tile is open water (ShoreDocks).
        b.M.Box(new Vector3(0, -S.HarbourDepth, (face - 0.62f) / 2f), new Vector3(0.94f, S.HarbourDepth, face + 0.34f), S.WoodDark, S.DirtPatch);
        for (var i = 0; i < 12; i++)
        {
            var x = -0.44f + i * 0.08f;
            var h = 0.03f + 0.04f * TerrainHeights.Hash01(i, 5, 71);
            b.M.Cylinder(new Vector3(x, -S.HarbourDepth, face - 0.02f), 0.040f, S.HarbourDepth + h, S.Wood.Darkened(0.10f * TerrainHeights.Hash01(i, 6, 71)), 6, 0.036f, S.WoodLight);
        }
        b.M.LogX(new Vector3(0, -0.10f, face + 0.025f), 0.022f, 0.92f, S.Reed.Darkened(0.25f), 5);
        for (var i = 0; i < 4; i++) b.M.LogX(new Vector3(0.35f, landing - 0.02f, 0.16f + i * 0.085f), 0.040f, 0.24f, S.WoodLight.Darkened(0.10f * (i % 2)), 6);
        foreach (var z in new[] { 0.16f, 0.42f }) foreach (var x in new[] { 0.25f, 0.45f })
            b.M.Cylinder(new Vector3(x, -S.HarbourDepth, z), 0.025f, S.HarbourDepth + landing + 0.06f, S.WoodDark, 5);
        // Steep, in the back of the landing: the front is the place of the fisher (FisherSpot).
        b.Strut(new Vector3(0.40f, landing, 0.21f), new Vector3(0.40f, 0.04f, face + 0.03f), 0.06f, S.Wood);
        for (var i = 1; i < 6; i++)
        {
            var t = i / 6f;
            b.M.Box(new Vector3(0.40f, Mathf.Lerp(landing, 0.04f, t) + 0.02f, Mathf.Lerp(0.21f, face + 0.03f, t) + 0.03f), new Vector3(0.07f, 0.014f, 0.03f), S.WoodLight.Darkened(0.1f));
        }
        // Dugout.
        b.At(new Vector3(-0.10f, water - 0.03f, 0.31f), 0.10f, () =>
        {
            const int n = 6;
            Vector3 P(int i, float s, float y) { var t = i / (float)n * 2f - 1f; return new Vector3(t * 0.31f, y + 0.05f * t * t, s * 0.080f * (1f - Mathf.Pow(Mathf.Abs(t), 2.4f)) * (y > 0.05f ? 1f : 0.65f)); }
            for (var i = 0; i < n; i++)
                foreach (var s in new[] { -1f, 1f })
                {
                    b.M.QuadFacing(P(i, s, 0), P(i + 1, s, 0), P(i + 1, s, 0.10f), P(i, s, 0.10f), S.Wood, new Vector3(0, -0.2f, s));
                    b.M.QuadFacing(P(i, s, 0.10f), P(i + 1, s, 0.10f), P(i + 1, s * 0.5f, 0.055f), P(i, s * 0.5f, 0.055f), S.WoodLight.On(Surface.Plain), new Vector3(0, 1, -s * 0.5f));
                    b.M.QuadFacing(P(i, s * 0.5f, 0.055f), P(i + 1, s * 0.5f, 0.055f), P(i + 1, 0, 0.055f), P(i, 0, 0.055f), S.WoodDark.On(Surface.Plain), Vector3.Up);
                }
            b.Strut(new Vector3(-0.16f, 0.13f, -0.09f), new Vector3(0.20f, 0.15f, 0.07f), 0.022f, S.WoodLight);
        });
        b.Rack(0.31f, -0.14f, 0.44f, 0.34f, Mathf.Pi / 2f, () =>
        {
            for (var i = 0; i < 5; i++) b.M.Lump(new Vector3(-0.15f + i * 0.072f, 0.245f, 0), new Vector3(0.018f, 0.056f, 0.026f), S.Steel.Lightened(0.05f * (i % 2)).On(Surface.Plain), 0, 0f);
        });
        b.Basket(0.30f, 0.24f, 0.7f, S.Steel.On(Surface.Plain), landing);
        TribeBanner(b, 0.12f, -0.38f, 0.60f, 0.55f);
    }

    /// <summary>Hide tent between poles, a stretched skin and game on a tripod.</summary>
    private static void NativeHuntingHut(BuildingKit b)
    {
        var at = new Vector3(-0.13f, 0, -0.13f);
        const int seg = 10;
        for (var i = 0; i < seg; i++)
        {
            // Cone of hides in two rows, open at the front.
            float a0 = Mathf.Tau * (i - 0.5f) / seg, a1 = Mathf.Tau * (i + 0.5f) / seg;
            Vector3 D(float a, float r, float y) => at + new Vector3(Mathf.Sin(a) * r, y, Mathf.Cos(a) * r);
            var tone = S.Hide.Darkened(0.07f * (i % 3));
            var core = at + new Vector3(0, 0.1f, 0);
            if (i != 0) b.M.Quad(D(a0, 0.31f, -0.04f), D(a1, 0.31f, -0.04f), D(a1, 0.175f, 0.34f), D(a0, 0.175f, 0.34f), tone, core);
            else b.M.Quad(D(a0, 0.26f, -0.04f), D(a1, 0.26f, -0.04f), D(a1, 0.150f, 0.34f), D(a0, 0.150f, 0.34f), S.Char.On(Surface.Plain).Lightened(0.05f), core);
            b.M.Quad(D(a0, 0.182f, 0.325f), D(a1, 0.182f, 0.325f), D(a1, 0.028f, 0.76f), D(a0, 0.028f, 0.76f), S.Hide.Lightened(0.06f * ((i + 1) % 3)), core + Vector3.Up * 0.3f);
            if (i % 2 == 0) b.Strut(D(a0, 0.045f, 0.70f), D(a0 + Mathf.Pi, 0.080f, 0.93f), 0.022f, S.Wood);
            if (i != 0) b.M.TriFacing(D(a0 + 0.12f, 0.268f, 0.10f), D(a1 - 0.12f, 0.268f, 0.10f), D((a0 + a1) / 2f, 0.236f, 0.20f), i % 2 == 0 ? S.SignalRed.Darkened(0.1f) : S.Ochre, D((a0 + a1) / 2f, 1f, 0.3f) - at);
        }
        b.HideFrame(0.31f, 0.02f, 0.85f, 0.78f, S.Hide.Darkened(0.10f));
        // Bow and quiver at a post, antlers over it.
        b.M.Box(new Vector3(-0.34f, -BuildingKit.Sink, 0.32f), new Vector3(0.034f, 0.36f + BuildingKit.Sink, 0.034f), S.WoodDark);
        foreach (var s in new[] { -1f, 1f }) { b.Strut(new Vector3(-0.34f, 0.35f, 0.33f), new Vector3(-0.34f + s * 0.075f, 0.44f, 0.34f), 0.020f, S.Bone); b.Strut(new Vector3(-0.34f + s * 0.045f, 0.40f, 0.335f), new Vector3(-0.34f + s * 0.040f, 0.47f, 0.34f), 0.016f, S.Bone); }
        b.M.Cylinder(new Vector3(-0.29f, 0.02f, 0.35f), 0.030f, 0.17f, S.Hide.Darkened(0.2f), 6, 0.036f);
        foreach (var d in new[] { -0.012f, 0.014f }) b.M.Box(new Vector3(-0.29f + d, 0.17f, 0.35f + d), new Vector3(0.014f, 0.09f, 0.014f), S.Bone);
        b.Campfire(0.06f, 0.33f, 0.62f);
        TribeBanner(b, 0.33f, -0.36f, 0.62f, 0.55f);
    }

    /// <summary>Lean-to of reed over cut branches, split wood in front.</summary>
    private static void NativeWoodGatherer(BuildingKit b)
    {
        foreach (var x in new[] { -0.36f, 0.18f }) { b.M.Box(new Vector3(x, -BuildingKit.Sink, -0.34f), new Vector3(0.040f, 0.55f + BuildingKit.Sink, 0.040f), S.Wood); b.M.Box(new Vector3(x, -BuildingKit.Sink, 0.02f), new Vector3(0.040f, 0.34f + BuildingKit.Sink, 0.040f), S.Wood); }
        b.LeanRoof(new Vector3(-0.09f, 0.33f, -0.17f), 0.68f, 0.50f, 0.26f, S.Reed);
        b.M.Box(new Vector3(-0.09f, 0.60f, -0.41f), new Vector3(0.70f, 0.045f, 0.05f), S.Reed.Darkened(0.2f));
        for (var r = 0; r < 3; r++) for (var i = 0; i < 4 - r; i++) b.At(new Vector3((i - (3 - r) / 2f) * 0.105f - 0.09f, 0.045f + r * 0.085f, -0.15f), Mathf.Pi / 2f, () => b.M.LogX(Vector3.Zero, 0.048f, 0.36f, S.Wood.Lightened(0.06f * ((i + r) % 3)), 6));
        // Bundle of branches on a sled, chopping block with a stone axe.
        b.At(new Vector3(0.05f, 0, 0.32f), 0.12f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.Strut(new Vector3(-0.26f, 0.01f, s * 0.07f), new Vector3(0.28f, 0.05f, s * 0.05f), 0.026f, S.WoodDark);
            for (var i = 0; i < 6; i++) b.Strut(new Vector3(-0.20f, 0.05f + 0.030f * (i % 3), -0.07f + 0.028f * i), new Vector3(0.18f, 0.06f + 0.030f * ((i + 1) % 3), 0.07f - 0.026f * i), 0.034f, i % 2 == 0 ? S.WoodLight : S.Wood);
            b.M.Box(new Vector3(0, 0.02f, 0), new Vector3(0.026f, 0.125f, 0.20f), S.Bast.On(Surface.Plain));
        });
        b.M.Cylinder(new Vector3(0.34f, -0.05f, 0.03f), 0.075f, 0.17f, S.Wood, 8, 0.068f, S.WoodLight.Lightened(0.08f));
        b.Strut(new Vector3(0.34f, 0.13f, 0.03f), new Vector3(0.40f, 0.29f, 0.10f), 0.022f, S.WoodLight);
        b.M.Box(new Vector3(0.345f, 0.115f, 0.04f), new Vector3(0.055f, 0.060f, 0.030f), S.Boulder.On(Surface.Plain));
        TribeBanner(b, 0.36f, -0.34f, 0.64f, 0.58f);
    }

    /// <summary>Plants on round earth beds around a small field hut.</summary>
    private static void NativeField(BuildingKit b, Action<BuildingKit, float, float, float, int> plant)
    {
        ClayHut(b, new Vector3(-0.52f, 0, -0.52f), 0.5f, 0.27f, 0.40f, 0.66f, S.Ochre, 1f, 0.06f, false);
        var i = 0;
        foreach (var (x, z, r, n) in new[] { (0.14f, -0.64f, 0.27f, 5), (0.68f, -0.52f, 0.25f, 5), (0.36f, -0.10f, 0.26f, 5), (0.72f, 0.30f, 0.23f, 4), (0.22f, 0.44f, 0.27f, 5), (-0.30f, 0.32f, 0.25f, 5), (-0.70f, 0.54f, 0.24f, 5), (-0.18f, 0.76f, 0.19f, 3), (0.64f, 0.76f, 0.19f, 3) })
            EarthBed(b, x, z, plant == Agave ? r * 0.92f : r, plant, plant == Agave ? Mathf.Min(n, 4) : n, ++i);
        if (plant == Agave)
            b.Rack(-0.74f, 0.08f, 0.44f, 0.42f, 0.2f, () => { for (var k = 0; k < 4; k++) FibreHank(b, -0.13f + k * 0.09f, 0.40f, 0.26f, S.Bast.On(Surface.Cloth).Lightened(0.12f)); });
        else if (plant == Tobacco)
            b.Rack(-0.74f, 0.08f, 0.44f, 0.42f, 0.2f, () => { for (var k = 0; k < 4; k++) b.Drape(-0.13f + k * 0.09f, 0.39f, 0.075f, 0.22f, k % 2 == 0 ? S.TobaccoDry : S.TobaccoLeaf.On(Surface.Cloth), false, 0, 0.5f); });
        else
        {
            b.Basket(-0.76f, 0.06f, 1f, S.SpicePod);
            b.Tray(-0.56f, 0.12f, 0.10f, S.SpicePod, 0f);
        }
        TribeBanner(b, -0.86f, -0.10f, 0.86f, 0.80f);
    }

    /// <summary>Open reed shelter where dried leaves hang and are rolled on a low table.</summary>
    private static void NativeTobaccoRoller(BuildingKit b)
    {
        var at = new Vector3(-0.18f, 0, -0.22f);
        for (var i = 0; i < 8; i++)
        {
            var a = Mathf.Tau * (i + 0.5f) / 8f;
            b.M.Cylinder(at + new Vector3(Mathf.Cos(a) * 0.57f, -BuildingKit.Sink, Mathf.Sin(a) * 0.57f), 0.030f, 0.60f + BuildingKit.Sink, S.Wood, 6, 0.026f);
        }
        b.M.Cylinder(at + new Vector3(0, -0.06f, 0), 0.60f, 0.10f, S.Mud.Darkened(0.12f), 14, 0.58f);
        // Leaves hang between the posts, open towards the front.
        for (var i = 0; i < 8; i++)
        {
            if (i is 1 or 2) continue;
            var a = Mathf.Tau * i / 8f;
            b.At(at + new Vector3(Mathf.Cos(a) * 0.52f, 0, Mathf.Sin(a) * 0.52f), Mathf.Pi / 2f - a, () =>
            {
                b.M.Box(new Vector3(0, 0.50f, 0), new Vector3(0.40f, 0.024f, 0.024f), S.WoodDark);
                for (var k = 0; k < 3; k++) b.Drape(-0.12f + k * 0.12f, 0.50f, 0.10f, 0.30f, (k + i) % 3 == 0 ? S.TobaccoLeaf.On(Surface.Cloth).Darkened(0.1f) : S.TobaccoDry.Darkened(0.06f * k), false, 0, 0.5f);
            });
        }
        ReedCone(b, at + new Vector3(0, 0.58f, 0), 0.70f, 0.98f);
        // Rolling table with leaves and finished rolls.
        b.At(new Vector3(0.50f, 0, 0.54f), 0.5f, () =>
        {
            b.M.Box(new Vector3(0, 0.13f, 0), new Vector3(0.54f, 0.035f, 0.26f), S.WoodLight);
            foreach (var x in new[] { -0.21f, 0.21f }) b.M.Box(new Vector3(x, -0.05f, 0), new Vector3(0.05f, 0.18f, 0.20f), S.WoodDark);
            for (var k = 0; k < 5; k++) b.M.LogX(new Vector3(0.13f, 0.182f, -0.09f + k * 0.042f), 0.019f, 0.17f, S.TobaccoDry.On(Surface.Plain).Darkened(0.06f * (k % 2)), 6);
            for (var k = 0; k < 3; k++) b.M.Box(new Vector3(-0.13f, 0.165f + 0.014f * k, 0), new Vector3(0.17f - 0.02f * k, 0.014f, 0.15f), k == 2 ? S.TobaccoLeaf.On(Surface.Plain) : S.TobaccoDry.On(Surface.Plain));
        });
        b.Basket(0.80f, 0.16f, 1.1f, S.TobaccoDry.On(Surface.Plain));
        b.Basket(0.06f, 0.80f, 1.1f, S.TobaccoLeaf);
        b.ClayPot(-0.62f, 0.66f, 1.2f);
        TribeBanner(b, 0.78f, -0.66f, 1.00f, 1.00f);
        b.Bush(-0.84f, 0.80f, 0.7f);
    }

    /// <summary>House with an upright loom in front, dyed yarn on a rack.</summary>
    private static void NativeWeavingHut(BuildingKit b)
    {
        ClayHut(b, new Vector3(-0.34f, 0, -0.34f), 0.1f, 0.45f, 0.54f, 0.92f, S.Ochre);
        // Loom with a half-woven cloth.
        b.At(new Vector3(0.44f, 0, 0.42f), 0.35f, () => b.Lean(Vector3.Zero, 0, 0, -0.12f, () =>
        {
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.30f, -BuildingKit.Sink, 0), new Vector3(0.050f, 0.68f + BuildingKit.Sink, 0.050f), S.WoodDark);
            foreach (var y in new[] { 0.09f, 0.60f }) b.M.Box(new Vector3(0, y, 0), new Vector3(0.66f, 0.042f, 0.042f), S.Wood);
            for (var i = 0; i < 9; i++) b.M.Box(new Vector3(-0.22f + i * 0.055f, 0.13f, 0), new Vector3(0.012f, 0.47f, 0.012f), S.Bone);
            Paint[] bands = [S.SignalRed.Darkened(0.10f), S.Bone, S.Ochre, S.ShutterBlue.On(Surface.Plain), S.Bone, S.SignalRed.Darkened(0.10f)];
            for (var i = 0; i < 6; i++) b.M.Box(new Vector3(0, 0.13f + i * 0.052f, 0), new Vector3(0.48f, 0.052f, 0.030f), bands[i]);
            b.M.Box(new Vector3(0.03f, 0.45f, 0.02f), new Vector3(0.58f, 0.024f, 0.030f), S.WoodLight);
        }));
        b.Rack(0.72f, -0.36f, 0.62f, 0.50f, Mathf.Pi / 2f, () =>
        {
            Paint[] yarn = [S.SignalRed.Darkened(0.05f), S.Ochre, S.Bast.On(Surface.Plain), S.ShutterBlue.On(Surface.Plain), S.Bone];
            for (var i = 0; i < 5; i++) FibreHank(b, -0.21f + i * 0.105f, 0.48f, 0.28f, yarn[i]);
        });
        b.Basket(0.02f, 0.76f, 1.1f, S.Bast);
        b.Basket(-0.20f, 0.68f, 0.9f, S.Bone);
        b.ClayPot(0.84f, 0.18f, 1.05f, null, S.SignalRed.Darkened(0.1f));
        TribeBanner(b, -0.78f, 0.56f, 0.96f, 0.95f);
        b.Bush(-0.84f, -0.84f, 0.8f, S.LeafSun);
    }

    /// <summary>House with a row of big fermenting jars and a hearth.</summary>
    private static void NativeBrewHut(BuildingKit b)
    {
        ClayHut(b, new Vector3(-0.34f, 0, -0.34f), 0.15f, 0.45f, 0.54f, 0.92f, S.ShutterBlue.On(Surface.Plain));
        // Jars under a small reed roof that leans away.
        b.M.Box(new Vector3(0.66f, -0.05f, -0.26f), new Vector3(0.34f, 0.10f, 0.80f), S.Mud.Darkened(0.18f));
        foreach (var (z, s, c) in new[] { (-0.52f, 1.75f, 0), (-0.24f, 1.95f, 1), (0.03f, 1.65f, 2) }) b.ClayPot(0.66f, z, s, c == 1 ? S.Mud : null, c switch { 0 => S.Ochre, 1 => S.SignalRed.Darkened(0.1f), _ => S.Bone }, 0.05f);
        // Clay hearth with a wide bowl.
        var p = new Vector3(0.40f, 0, 0.54f);
        b.M.Cylinder(p + Vector3.Down * 0.06f, 0.22f, 0.24f, S.Mud.Darkened(0.12f), 10, 0.18f);
        foreach (var a in new[] { 0f, 1.4f }) b.At(p, a, () => { b.M.Box(new Vector3(0, 0.02f, 0.185f), new Vector3(0.12f, 0.09f, 0.04f), S.Char.On(Surface.Plain)); b.M.Box(new Vector3(0, 0.02f, 0.192f), new Vector3(0.08f, 0.05f, 0.04f), S.Ember); });
        b.M.Cylinder(p + new Vector3(0, 0.17f, 0), 0.09f, 0.10f, S.RoofBrown.On(Surface.Plain), 11, 0.155f, S.RoofBrown.On(Surface.Plain).Lightened(0.12f));
        b.M.Cylinder(p + new Vector3(0, 0.262f, 0), 0.125f, 0.012f, S.Wheat.On(Surface.Plain).Darkened(0.12f), 11);
        b.Strut(p + new Vector3(-0.02f, 0.24f, 0), p + new Vector3(0.13f, 0.46f, 0.05f), 0.022f, S.WoodLight);
        b.M.AddSmoke(p + new Vector3(0, 0.32f, 0), SmokeKind.Boiler);
        b.Basket(-0.04f, 0.76f, 1.15f, S.Wheat);
        b.Basket(0.78f, 0.66f, 1f, S.CocoaPod);
        b.ClayPot(-0.52f, 0.62f, 1.1f, S.Mud);
        TribeBanner(b, -0.78f, 0.50f, 0.96f, 0.95f);
        b.Bush(-0.84f, -0.84f, 0.8f);
    }
}

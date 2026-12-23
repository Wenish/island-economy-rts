using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Buildings on the waterfront. The front rows (+Z) stand on water: piers on piles, no ground there.</summary>
public static partial class BuildingModels
{
    private static void RegisterHarbour()
    {
        Add("building_trading_post", TradingPost);
        Add("building_fishermans_hut", FishermansHut);
    }

    /// <summary>Wooden pier deck on piles: planks run across, beams below, posts at the edges.</summary>
    public static void Pier(BuildingKit b, float x0, float x1, float z0, float z1, float top = 0.10f, float pile = 0.62f)
    {
        var (sx, sz) = (x1 - x0, z1 - z0);
        var (cx, cz) = ((x0 + x1) / 2f, (z0 + z1) / 2f);
        b.M.Box(new Vector3(cx, top - 0.09f, cz), new Vector3(sx - 0.10f, 0.05f, sz - 0.06f), S.WoodDark);
        var alongX = sx >= sz;
        var n = Mathf.Max(1, Mathf.RoundToInt((alongX ? sx : sz) / 0.13f));
        for (var i = 0; i < n; i++)
        {
            var t = (i + 0.5f) / n - 0.5f;
            var tone = S.WoodLight.Darkened(0.14f * TerrainHeights.Hash01(i, (int)(x0 * 10), 3));
            var at = alongX ? new Vector3(cx + t * sx, top - 0.04f, cz) : new Vector3(cx, top - 0.04f, cz + t * sz);
            b.M.Box(at, alongX ? new Vector3(sx / n * 0.90f, 0.045f, sz) : new Vector3(sx, 0.045f, sz / n * 0.90f), tone);
        }
        var nx = Mathf.Max(1, Mathf.RoundToInt(sx / 0.75f));
        var nz = Mathf.Max(1, Mathf.RoundToInt(sz / 0.75f));
        for (var i = 0; i <= nx; i++)
        for (var j = 0; j <= nz; j++)
        {
            var edge = i == 0 || i == nx || j == 0 || j == nz;
            if (!edge) continue;
            var at = new Vector3(Mathf.Lerp(x0 + 0.05f, x1 - 0.05f, i / (float)nx), top - pile, Mathf.Lerp(z0 + 0.05f, z1 - 0.05f, j / (float)nz));
            b.M.Cylinder(at, 0.045f, pile + 0.10f, S.WoodDark, 6, 0.040f, S.WoodLight);
        }
    }

    /// <summary>Slewing crane with a wooden jib, rope and a crate, for docks and stores.</summary>
    public static void Crane(BuildingKit b, float x, float z, float yaw, float y = 0.1f, float size = 1f) => b.At(new Vector3(x, y, z), yaw, () =>
    {
        b.M.Cylinder(new Vector3(0, -0.02f, 0), 0.15f * size, 0.07f, S.WoodDark, 8);
        b.M.Box(new Vector3(0, 0, 0), new Vector3(0.09f, 0.92f, 0.09f) * size, S.Wood);
        // Jib and brace in the XY plane.
        b.Strut(new Vector3(-0.10f, 0.80f, 0) * size, new Vector3(0.66f, 1.14f, 0) * size, 0.055f * size, S.Wood);
        b.Strut(new Vector3(0.02f, 0.42f, 0) * size, new Vector3(0.36f, 0.99f, 0) * size, 0.045f * size, S.Wood);
        b.Strut(new Vector3(-0.10f, 0.84f, 0) * size, new Vector3(-0.02f, 0.10f, 0) * size, 0.035f * size, S.WoodDark);
        b.M.Box(new Vector3(0.62f * size, 0.42f * size, 0), new Vector3(0.012f, 0.70f * size, 0.012f), S.Canvas.On(Surface.Plain).Darkened(0.2f));
        b.Crate(0.62f * size, 0, 0.17f * size, 0.2f, 0.27f * size);
        b.M.Cylinder(new Vector3(-0.02f, 0.26f * size, 0.055f * size), 0.05f * size, 0.10f * size, S.Iron, 7);
    });

    private static void TradingPost(BuildingKit b)
    {
        // Back two rows: warehouse and counting house on a quay wall. Front row: pier.
        const float quay = 0.10f;
        b.M.Box(new Vector3(0, -0.55f, -0.50f), new Vector3(2.94f, 0.55f + quay, 1.94f), S.Stone, S.Cobble);
        b.M.Box(new Vector3(0, quay - 0.05f, 0.44f), new Vector3(2.96f, 0.07f, 0.12f), S.StoneLight.On(Surface.Plain));
        var hall = b.AddHouse(new Vector3(-0.42f, quay, -0.78f), 1.80f, 1.12f, 0.80f, 0.82f, S.PlasterWarm, S.RoofTile, true, S.Timbered, 0.10f, 0.18f);
        b.On(hall, Side.Front, () =>
        {
            b.CornerPosts(hall.Sx, 0.18f, 0.60f);
            b.Beam(hall.Sx, 0.52f, 0.045f);
            b.Gate(-0.42f, 0.46f, 0.48f, S.ShutterBlue);
            b.Gate(0.30f, 0.46f, 0.48f, S.ShutterBlue);
            b.Awning(-0.06f, 0.74f, 1.40f, 0.26f);
        });
        foreach (var side in new[] { Side.Right, Side.Left })
            b.On(hall, side, () => { b.CornerPosts(hall.Sz, 0.18f, 0.60f); b.Windows(2, 0.86f, 0.34f, 0.18f, 0.22f, S.ShutterBlue); b.Beam(hall.Sz, 0.77f); b.Window(0, 0.98f, 0.18f, 0.22f); });
        b.On(hall, Side.Back, () => b.Windows(4, 1.6f, 0.36f, 0.17f, 0.20f, S.ShutterBlue));
        b.Dormer(hall, Side.Front, -0.44f, 0.30f, 0.38f, S.PlasterWarm);
        b.Dormer(hall, Side.Front, 0.34f, 0.30f, 0.38f, S.PlasterWarm);
        b.Chimney(hall, 0.70f, -0.22f, 0.14f, S.Brick);
        // Lookout tower of the counting house.
        var tower = new Vector3(0.98f, quay, -0.86f);
        b.Walls(tower, 0.72f, 0.80f, 1.36f, S.Stone, 0.18f);
        for (var i = 0; i < 4; i++)
            b.On(tower, 0.72f, 0.80f, (Side)i, () => { b.Window(0, 0.92f, 0.20f, 0.25f, S.ShutterBlue); if (i == 0) b.Door(0, 0.23f, 0.40f, S.Door); else b.Window(0, 0.40f, 0.17f, 0.21f); });
        b.HipRoof(tower + new Vector3(0, 1.36f, 0), 0.72f, 0.80f, 0.58f, S.RoofTile, 0.10f);
        b.Flag(new Vector3(0.98f, quay + 1.88f, -0.86f), 0.66f, 0.44f, 0f, Vector3.Left);
        // Pier with crane and cargo.
        Pier(b, -1.46f, 1.46f, 0.52f, 1.44f, quay);
        Crane(b, 0.80f, 0.90f, 0.9f, quay);
        b.Crate(-0.30f, 0.76f, 0.22f, 0.2f, quay);
        b.Crate(-0.06f, 0.82f, 0.19f, -0.3f, quay);
        b.Crate(-0.20f, 0.78f, 0.17f, 0.5f, quay + 0.20f);
        b.Barrel(-0.62f, 0.72f, 1.05f, quay);
        b.Barrel(-0.80f, 0.80f, 1.05f, quay);
        b.Barrel(-0.70f, 0.94f, 1f, quay);
        b.Sack(0.28f, 0.10f, 1.1f, null, quay);
        b.Sack(0.42f, 0.18f, 1f, null, quay);
        b.LampPost(-1.32f, 0.66f, 0.62f);
        b.LampPost(1.34f, 1.32f, 0.62f);
    }

    private static void FishermansHut(BuildingKit b)
    {
        var h = b.AddHouse(new Vector3(-0.10f, 0, -0.17f), 0.60f, 0.46f, 0.34f, 0.40f, S.WoodLight.Darkened(0.06f), S.Thatch, true, S.Wood, 0.07f, 0.07f);
        b.On(h, Side.Front, () => { b.Door(0.10f, 0.15f, 0.26f, S.ShutterBlue); b.Window(-0.15f, 0.15f, 0.12f, 0.12f, null, S.WindowFrame); });
        b.On(h, Side.Right, () => b.Window(0, 0.15f, 0.12f, 0.12f, null, S.WindowFrame));
        b.On(h, Side.Left, () => b.Window(0, 0.15f, 0.12f, 0.12f, null, S.WindowFrame));
        b.Chimney(h, -0.14f, -0.08f, 0.08f, S.StoneDark, true, 0.09f);
        // Drying rack with fish and a small landing stage.
        foreach (var x in new[] { 0.29f, 0.43f }) b.M.Box(new Vector3(x, -BuildingKit.Sink, 0.02f), new Vector3(0.022f, 0.30f + BuildingKit.Sink, 0.022f), S.Wood);
        b.M.Box(new Vector3(0.36f, 0.27f, 0.02f), new Vector3(0.20f, 0.018f, 0.018f), S.Wood);
        for (var i = 0; i < 3; i++) b.M.Lump(new Vector3(0.31f + i * 0.05f, 0.21f, 0.02f), new Vector3(0.014f, 0.045f, 0.022f), S.Steel.On(Surface.Plain), 0, 0f);
        Pier(b, -0.36f, 0.10f, 0.16f, 0.48f, 0.05f, 0.40f);
        b.Barrel(-0.40f, 0.10f, 0.75f);
        b.Crate(0.30f, 0.26f, 0.12f, 0.4f);
        b.Flag(new Vector3(0.10f, 0, 0.42f), 0.56f, 0.18f);
    }
}

using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Buildings on the waterfront. They stand level with the island (DD-095, y = 0 is island level, the sea
/// <see cref="S.HarbourWater"/> below). Their front row (+Z) lies over the water: a stone quay with flagstones and an ashlar
/// wall down to the sea floor, the same as quay roads (<see cref="RoadMeshes"/>). Wood only where it is needed: the fisher's
/// landing at the water and the shipyard slip.</summary>
public static partial class BuildingModels
{
    private static void RegisterHarbour()
    {
        Add("building_trading_post", TradingPost);
        Add("building_fishermans_hut", FishermansHut);
        Add("building_small_shipyard", SmallShipyard);
        Add("building_large_shipyard", LargeShipyard);
        Add("building_harbour_office", HarbourOffice);
        Add("building_storage_extension", StorageExtension);
    }

    /// <summary>Wooden pier deck on piles: planks run across, beams below, posts at the edges.</summary>
    public static void Pier(BuildingKit b, float x0, float x1, float z0, float z1, float top = 0.10f, float pile = S.HarbourDepth)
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
        // Back two rows: warehouse and counting house on a cobbled yard. Front row: stone quay over the water (DD-095).
        const float quay = 0f;
        b.M.Box(new Vector3(0, -0.10f, -0.485f), new Vector3(2.92f, 0.11f, 1.97f), S.StoneDark, S.Cobble);
        StoneQuay(b, -1.5f, 1.5f, 0.5f, 1.5f, true, true, true, row: Row.Both);
        SideWalls(b, 3f, -1.48f, 0.5f);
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
        b.Chimney(hall, 0.70f, -0.22f, 0.14f, S.Brick, kind: SmokeKind.SmallHearth);
        // Lookout tower of the counting house.
        var tower = new Vector3(0.98f, quay, -0.86f);
        b.Walls(tower, 0.72f, 0.80f, 1.36f, S.Stone, 0.18f);
        for (var i = 0; i < 4; i++)
            b.On(tower, 0.72f, 0.80f, (Side)i, () => { b.Window(0, 0.92f, 0.20f, 0.25f, S.ShutterBlue); if (i == 0) b.Door(0, 0.23f, 0.40f, S.Door); else b.Window(0, 0.40f, 0.17f, 0.21f); });
        b.HipRoof(tower + new Vector3(0, 1.36f, 0), 0.72f, 0.80f, 0.58f, S.RoofTile, 0.10f);
        b.Flag(new Vector3(0.98f, quay + 1.88f, -0.86f), 0.66f, 0.44f, 0f, Vector3.Left);
        // Quay with crane, bollards and cargo.
        Crane(b, 0.80f, 0.90f, 0.9f, quay);
        foreach (var x in new[] { -1.22f, -0.10f, 1.24f }) Bollard(b, x, 1.30f, quay);
        b.Crate(-0.30f, 0.76f, 0.22f, 0.2f, quay);
        b.Crate(-0.06f, 0.82f, 0.19f, -0.3f, quay);
        b.Crate(-0.20f, 0.78f, 0.17f, 0.5f, quay + 0.20f);
        b.Barrel(-0.62f, 0.72f, 1.05f, quay);
        b.Barrel(-0.80f, 0.80f, 1.05f, quay);
        b.Barrel(-0.70f, 0.94f, 1f, quay);
        b.Sack(0.28f, 0.10f, 1.1f, null, quay);
        b.Sack(0.42f, 0.18f, 1f, null, quay);
        b.LampPost(-1.30f, 0.66f, 0.62f);
        b.LampPost(1.30f, 0.62f, 0.62f);
    }

    /// <summary>Where the fisher stands on the landing of his hut, looking at the sea (+Z).</summary>
    public static Vector3 FisherSpot(bool native) => native ? new(0.35f, -S.HarbourWater + 0.14f, 0.35f) : new(0.31f, -S.HarbourWater + 0.13f, 0.36f);

    /// <summary>Tall, narrow fisher's house over a stone quay that fills its tile (DD-159), so walls, towers and other harbour buildings join
    /// it on both sides. Steps in the quay wall lead down to a landing at the water, solid down to the sea floor.</summary>
    private static void FishermansHut(BuildingKit b)
    {
        const float face = 0.27f, front = 0.5f, side = 0.5f - QuayInset, edge = 0.5f - RoadMeshes.Apart, turn = 0.14f;
        const int steps = 9;
        var landing = -S.HarbourWater + 0.15f;
        // The whole tile is open water (ShoreDocks): one masonry block carries house and quay, ashlar on the sides that show.
        // Surfaces in one plane flicker: block, paving and faces end a little apart.
        b.M.Box(new Vector3(0, -S.HarbourDepth, (face - side) / 2f), new Vector3(2f * side - 0.02f, S.HarbourDepth - 0.13f, face + side - 0.02f), S.Stone);
        RoadMeshes.Flagstones(b.M, -side + 0.01f, side - 0.01f, -side + 0.01f, face - 0.01f);
        RoadMeshes.QuayFace(b.M, -side + RoadMeshes.Apart, side - RoadMeshes.Apart, face, -0.5f, RoadMeshes.CopingLip);
        SideWalls(b, 1f, -side, face - RoadMeshes.Apart);
        // Steps along the front from the left end of the quay down to the landing on the right, the place of the fisher (FisherSpot).
        const float x0 = -edge, tread = (turn - x0) / steps;
        for (var i = 0; i < steps; i++)
        {
            var top = landing * (i + 1) / steps;
            b.M.Box(new Vector3(x0 + (i + 0.5f) * tread, -S.HarbourDepth, (face + front) / 2f), new Vector3(tread, S.HarbourDepth + top, front - face),
                S.Stone.Darkened(0.05f + 0.04f * (i % 2)), S.StoneLight.On(Surface.Plain).Darkened(0.04f * (i % 2)));
        }
        b.M.Box(new Vector3((turn + edge) / 2f, -S.HarbourDepth, (face + front) / 2f), new Vector3(edge - turn, S.HarbourDepth + landing - 0.03f, front - face), S.StoneDark.On(Surface.Plain).Darkened(0.12f));
        for (var i = 0; i < 3; i++)
            b.M.Box(new Vector3((turn + edge) / 2f, landing - 0.035f, face + (i + 0.5f) * (front - face) / 3f), new Vector3(edge - turn, 0.035f, (front - face) / 3f - 0.008f), S.WoodLight.Darkened(0.06f * i));
        // Mooring posts, a hand rope along the steps.
        foreach (var x in new[] { turn + 0.03f, side - 0.04f }) b.M.Cylinder(new Vector3(x, landing - 0.3f, front - 0.035f), 0.030f, 0.46f, S.WoodDark, 6, 0.027f, S.WoodLight);

        // House: a stone ground floor for boat gear, boards above, almost as wide as the tile.
        var at = new Vector3(0, 0, -0.225f);
        const float sx = 0.82f, sz = 0.42f, low = 0.24f, high = 0.58f;
        b.Walls(at, sx - 0.03f, sz - 0.03f, low, S.Stone, 0.06f);
        b.M.Box(at + new Vector3(0, low, 0), new Vector3(sx, high - low, sz), S.WoodLight.Darkened(0.06f));
        b.GableRoof(at + new Vector3(0, high, 0), sx, sz, 0.40f, S.Thatch, S.Wood, true, 0.055f);
        var h = new BuildingKit.House(at, sx, sz, high, 0.40f, true, S.Thatch);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(sx, low, high - low);
            b.Beam(sx, low, 0.04f);
            b.Door(0.22f, 0.16f, 0.27f, S.ShutterBlue, step: false);
            b.Window(-0.20f, 0.36f, 0.13f, 0.13f, S.ShutterBlue, S.WindowFrame);
            b.Window(0.22f, 0.38f, 0.12f, 0.12f, null, S.WindowFrame);
        });
        foreach (var s in new[] { Side.Left, Side.Right }) b.On(h, s, () => { b.CornerPosts(sz, low, high - low); b.Beam(sz, low, 0.04f); b.Window(0, 0.37f, 0.12f, 0.13f, null, S.WindowFrame); b.Window(0, 0.66f, 0.10f, 0.11f, null, S.WindowFrame); });
        b.On(h, Side.Back, () => { b.CornerPosts(sx, low, high - low); b.Beam(sx, low, 0.04f); b.Windows(2, 0.46f, 0.36f, 0.12f, 0.13f, null); });
        b.Chimney(h, -0.22f, -0.06f, 0.09f, S.StoneDark, true, 0.10f, kind: SmokeKind.SmallHearth);
        // Fish drying on a pole under the eaves, gear on the quay.
        b.M.Box(new Vector3(-0.24f, 0.245f, 0.075f), new Vector3(0.36f, 0.018f, 0.018f), S.Wood);
        for (var i = 0; i < 5; i++) b.M.Lump(new Vector3(-0.38f + i * 0.07f, 0.185f, 0.075f), new Vector3(0.015f, 0.048f, 0.022f), S.Steel.Lightened(0.05f * (i % 2)).On(Surface.Plain), 0, 0f);
        b.Barrel(-0.37f, 0.17f, 0.72f);
        b.Basket(-0.20f, 0.18f, 0.62f, S.Steel.On(Surface.Plain));
        b.Crate(0.39f, 0.14f, 0.11f, 0.3f);
        b.Flag(new Vector3(0.42f, 0, 0.21f), 0.62f, 0.18f, 0f, Vector3.Left);
    }

    /// <summary>How far quay walls of buildings stand inside the footprint edge, so the coping stays inside it.</summary>
    private const float QuayInset = 0.03f;

    /// <summary>DD-160: which parts of a building's quay line up with quay roads beside it. The front wall stands in one line with theirs, and
    /// at an outer side it runs on to the edge of the footprint.</summary>
    [Flags]
    public enum Row { None = 0, Front = 1, Left = 3, Right = 5, Both = 7 }

    /// <summary>DD-095 stone quay from <paramref name="x0"/> to <paramref name="x1"/> and <paramref name="z0"/> to
    /// <paramref name="z1"/>: flagstones at <paramref name="top"/> (0 = level with quay roads), ashlar walls down to the sea
    /// floor on the open sides, <see cref="QuayInset"/> inside the given edges. <paramref name="edgeX"/> and
    /// <paramref name="edgeZ"/> are tile borders (0.5 for odd footprints, 0 for even ones), so stones and blocks line up with
    /// the quay roads beside the building.</summary>
    public static void StoneQuay(BuildingKit b, float x0, float x1, float z0, float z1, bool front, bool left, bool right, bool back = false,
        float top = 0f, float edgeX = 0.5f, float edgeZ = 0.5f, Row row = Row.None) => b.At(new Vector3(0, top, 0), 0, () =>
    {
        var (fx0, fx1) = (left ? x0 + QuayInset : x0, right ? x1 - QuayInset : x1);
        var (fz0, fz1) = (back ? z0 + QuayInset : z0, !front ? z1 : row == Row.None ? z1 - QuayInset : z1 - 0.5f + RoadMeshes.WallFace);
        b.M.Box(new Vector3((fx0 + fx1) / 2f, -S.HarbourDepth - top, (fz0 + fz1) / 2f), new Vector3(fx1 - fx0 - 0.02f, S.HarbourDepth + top - 0.11f, fz1 - fz0 - 0.02f), S.Stone);
        // The slab ends under the coping, and at a corner each wall ends just behind the face of the other one.
        const float lip = RoadMeshes.CopingLip, under = 0.01f, apart = RoadMeshes.Apart;
        RoadMeshes.Flagstones(b.M, left ? fx0 + under : fx0, right ? fx1 - under : fx1, back ? fz0 + under : fz0, front ? fz1 - under : fz1, edgeX, edgeZ);
        var (wx0, wx1) = (left ? fx0 + apart : fx0, right ? fx1 - apart : fx1);
        var (wz0, wz1) = (back ? fz0 + apart : fz0, front ? fz1 - apart : fz1);
        if (front)
        {
            bool outer0 = row.HasFlag(Row.Left), outer1 = row.HasFlag(Row.Right);
            RoadMeshes.QuayFace(b.M, outer0 ? x0 : wx0, outer1 ? x1 : wx1, fz1, edgeX, outer0 ? 0f : lip, top, outer1 ? 0f : lip);
        }
        if (back) b.At(Vector3.Zero, Mathf.Pi, () => RoadMeshes.QuayFace(b.M, -wx1, -wx0, -fz0, -edgeX, lip, top));
        if (right) b.At(Vector3.Zero, Mathf.Pi / 2f, () => RoadMeshes.QuayFace(b.M, -wz1, -wz0, fx1, -edgeZ, lip, top));
        if (left) b.At(Vector3.Zero, -Mathf.Pi / 2f, () => RoadMeshes.QuayFace(b.M, wz0, wz1, -fx0, edgeZ, lip, top));
    });

    /// <summary>Retaining walls on both sides of the dry rows (<paramref name="z0"/> to <paramref name="z1"/>) of a building
    /// <paramref name="width"/> wide. Where the coast bank lies beside the yard they hold it; beside level land they stay in
    /// the ground.</summary>
    private static void SideWalls(BuildingKit b, float width, float z0, float z1, float edgeZ = 0.5f)
    {
        var x = width / 2f - QuayInset;
        b.At(Vector3.Zero, Mathf.Pi / 2f, () => RoadMeshes.QuayFace(b.M, -z1, -z0, x, -edgeZ));
        b.At(Vector3.Zero, -Mathf.Pi / 2f, () => RoadMeshes.QuayFace(b.M, z0, z1, x, edgeZ));
    }

    private static void Bollard(BuildingKit b, float x, float z, float y)
    {
        b.M.Cylinder(new Vector3(x, y, z), 0.038f, 0.10f, S.Iron, 7, 0.032f);
        b.M.Cylinder(new Vector3(x, y + 0.095f, z), 0.050f, 0.030f, S.Iron, 7, 0.042f);
    }

    private static void SmallShipyard(BuildingKit b)
    {
        // Left: joiner's workshop and timber yard. Right: slipway with a trader in frame, her stern towards the sea. Front row:
        // stone quay with the crane, the slip runs down between quay walls into the water.
        const float quay = 0f;
        var shop = b.AddHouse(new Vector3(-0.74f, 0, -0.80f), 1.16f, 1.02f, 0.58f, 0.66f, S.WoodLight.Darkened(0.08f), S.RoofTile, true, S.Wood, 0.09f, 0.12f);
        b.On(shop, Side.Front, () =>
        {
            b.CornerPosts(shop.Sx, 0.12f, 0.46f);
            b.Gate(-0.18f, 0.50f, 0.42f, null, true);
            b.Window(0.34f, 0.24f, 0.18f, 0.20f, S.ShutterBlue);
            b.Sign(0.14f, 0.55f, S.ShutterBlue.On(Surface.Plain));
        });
        b.On(shop, Side.Right, () => { b.CornerPosts(shop.Sz, 0.12f, 0.46f); b.Windows(2, 0.80f, 0.24f, 0.18f, 0.20f, S.ShutterBlue); b.Window(0, 0.72f, 0.16f, 0.18f); });
        b.On(shop, Side.Left, () => { b.CornerPosts(shop.Sz, 0.12f, 0.46f); b.Windows(2, 0.80f, 0.24f, 0.18f, 0.20f, S.ShutterBlue); });
        b.On(shop, Side.Back, () => b.Windows(3, 0.98f, 0.24f, 0.17f, 0.20f));
        b.Chimney(shop, 0.34f, -0.20f, 0.14f, S.Brick, kind: SmokeKind.SmallHearth);
        b.Dormer(shop, Side.Front, -0.10f, 0.28f, 0.36f, S.WoodLight);
        // Slipway: ways of heavy timber on the yard that run down a stone ramp into the water.
        const float slip = 0.71f, hull = -0.25f, lip = 0.5f, toe = 1.47f, half = 0.56f;
        var low = -S.HarbourWater - 0.25f;
        StoneQuay(b, -1.5f, slip - half + QuayInset, lip, 1.5f, true, true, true, row: Row.Left);
        StoneQuay(b, slip + half - QuayInset, 1.5f, lip, 1.5f, true, true, true, row: Row.Right);
        SideWalls(b, 3f, -1.48f, lip);
        {
            float rx0 = slip - half, rx1 = slip + half;
            var core = new Vector3(slip, -1f, 1f);
            b.M.Quad(new Vector3(rx0, 0, lip), new Vector3(rx1, 0, lip), new Vector3(rx1, low, toe), new Vector3(rx0, low, toe), S.Stone.Darkened(0.06f), core);
            b.M.Quad(new Vector3(rx0, low, toe), new Vector3(rx1, low, toe), new Vector3(rx1, -S.HarbourDepth, toe), new Vector3(rx0, -S.HarbourDepth, toe), S.StoneDark, core);
        }
        Vector3 Ramp(float x, float z, float lift) => new(x, Mathf.Lerp(0, low, (z - lip) / (toe - lip)) + lift, z);
        foreach (var s in new[] { -1f, 1f })
        {
            b.M.Box(new Vector3(slip + s * 0.24f, quay - 0.02f, (lip - 1.46f) / 2f), new Vector3(0.085f, 0.07f, lip + 1.46f), S.WoodDark);
            b.Strut(Ramp(slip + s * 0.24f, lip - 0.02f, 0.02f), Ramp(slip + s * 0.24f, toe - 0.03f, 0.02f), 0.085f, S.WoodDark);
            for (var i = 0; i < 4; i++) b.M.Cylinder(new Vector3(slip + s * 0.56f, -BuildingKit.Sink, -1.28f + i * 0.50f), 0.030f, 0.80f + BuildingKit.Sink, S.WoodLight.Darkened(0.05f), 6);
            // Scaffold walk beside the hull.
            b.M.Box(new Vector3(slip + s * 0.55f, quay + 0.40f, -0.40f), new Vector3(0.11f, 0.028f, 1.76f), S.WoodLight);
        }
        for (var i = 0; i < 8; i++) b.M.Box(new Vector3(slip, -0.04f, -1.40f + i * 0.25f), new Vector3(0.92f, 0.10f, 0.09f), S.Wood.Darkened(0.06f * (i % 2)));
        for (var i = 0; i < 4; i++)
        {
            var z = lip + 0.12f + i * 0.24f;
            b.Strut(Ramp(slip - 0.46f, z, 0.0f), Ramp(slip + 0.46f, z, 0.0f), 0.07f, S.Wood.Darkened(0.06f * (i % 2)));
        }
        b.HullOnStocks(new Vector3(slip, quay + 0.03f, hull), Mathf.Pi / 2f, 2.10f, 0.76f, 0.46f, 0.36f);
        b.M.Cylinder(new Vector3(slip, quay + 0.30f, hull + 0.28f), 0.036f, 0.95f, S.Wood, 6, 0.026f);
        // Timber yard with a tar kettle, deck with the crane.
        b.Logs(-1.02f, 0.16f, 0.66f, 3, 0.05f, 0.062f);
        b.Planks(-0.42f, -0.02f, 0.44f, 4, 0.5f);
        b.Barrel(-1.36f, -0.10f, 0.95f);
        b.M.Cylinder(new Vector3(-0.16f, -0.02f, 0.30f), 0.11f, 0.07f, S.StoneDark, 8);
        b.M.Cylinder(new Vector3(-0.16f, 0.045f, 0.30f), 0.085f, 0.015f, S.Ember, 8);
        b.M.Cylinder(new Vector3(-0.16f, 0.07f, 0.30f), 0.070f, 0.11f, S.Iron, 9, 0.095f, S.Tarred.On(Surface.Plain));
        b.M.AddSmoke(new Vector3(-0.16f, 0.22f, 0.30f), SmokeKind.Tar);
        Crane(b, -0.30f, 0.98f, 0.25f, quay, 1.05f);
        foreach (var x in new[] { -1.26f, -0.62f }) Bollard(b, x, 1.32f, quay);
        b.RopeCoil(-0.96f, 0.80f, 1.1f, quay);
        b.Crate(-1.22f, 1.06f, 0.21f, 0.3f, quay);
        b.Crate(-0.98f, 1.10f, 0.18f, -0.2f, quay);
        b.Flag(new Vector3(-1.34f, quay, 0.66f), 1.15f, 0.40f);
    }

    private static void LargeShipyard(BuildingKit b)
    {
        // Right: walled dry dock with a warship. Left: sail loft, gun park and a stone quay at the water.
        const float quay = 0.20f, deck = 0f, dock0 = 0.22f, dock1 = 1.66f, back = -1.62f;
        StoneQuay(b, dock0 - 0.24f, dock0, back, 2f, true, false, false, false, quay, 0f, 0f, Row.Front);
        StoneQuay(b, dock0 - 0.24f, dock1, back - 0.30f, back, false, false, false, false, quay, 0f, 0f);
        StoneQuay(b, dock1, 2f, back - 0.30f, 2f, true, false, true, false, quay, 0f, 0f, Row.Right);
        StoneQuay(b, -2f, dock0 - 0.24f, 1f, 2f, true, true, false, false, deck, 0f, 0f, Row.Left);
        b.At(Vector3.Zero, -Mathf.Pi / 2f, () => RoadMeshes.QuayFace(b.M, -1.98f, 1f, 2f - QuayInset, 0f));
        const float mid = (dock0 + dock1) / 2f;
        b.M.Box(new Vector3(mid, -S.HarbourDepth, (back + 1.90f) / 2f), new Vector3(dock1 - dock0, S.HarbourDepth + 0.02f, 1.90f - back), S.StoneDark, S.Wood.Darkened(0.05f));
        // Dock gate against the sea.
        b.M.Box(new Vector3(mid, -S.HarbourDepth, 1.90f), new Vector3(dock1 - dock0, S.HarbourDepth + quay + 0.04f, 0.09f), S.WoodDark.Lightened(0.08f));
        foreach (var s in new[] { -0.52f, 0f, 0.52f }) b.M.Box(new Vector3(mid + s, -S.HarbourDepth, 1.945f), new Vector3(0.09f, S.HarbourDepth + quay + 0.07f, 0.03f), S.TimberFrame);
        const float length = 2.90f, beam = 0.96f;
        b.HullOnStocks(new Vector3(mid, 0.02f, 0.12f), Mathf.Pi / 2f, length, beam, 0.62f, 0.60f, true, true);
        // Lower masts with tops.
        foreach (var (z, high) in new[] { (0.98f, 1.55f), (0.20f, 1.90f) })
        {
            b.M.Cylinder(new Vector3(mid, 0.55f, z), 0.052f, high - 0.45f, S.Wood, 7, 0.038f);
            b.M.Cylinder(new Vector3(mid, high - 0.10f, z), 0.085f, 0.055f, S.WoodDark, 8, 0.125f);
            foreach (var s in new[] { -1f, 1f }) foreach (var o in new[] { -0.12f, 0.06f }) b.Strut(new Vector3(mid + s * beam * 0.45f, 0.72f, z + o), new Vector3(mid, high - 0.10f, z), 0.014f, S.WoodDark);
        }
        foreach (var s in new[] { -1f, 1f })
        {
            for (var i = 0; i < 3; i++) b.M.Box(new Vector3(mid + s * 0.60f, 0, -1.30f + i * 0.55f), new Vector3(0.045f, 0.94f, 0.045f), S.WoodLight.Darkened(0.05f));
            b.M.Box(new Vector3(mid + s * 0.60f, 0.58f, -0.75f), new Vector3(0.13f, 0.030f, 1.26f), S.WoodLight);
        }
        // Sail loft: brick store below, light loft with wide windows above.
        var at = new Vector3(-1.02f, 0, -1.10f);
        const float sx = 1.60f, sz = 1.24f;
        b.Walls(at, sx, sz, 0.56f, S.Brick, 0.12f);
        b.Jetty(at + new Vector3(0, 0.56f, 0), sx, sz, 0.48f, S.Timbered, 0.04f);
        b.GableRoof(at + new Vector3(0, 1.04f, 0), sx + 0.08f, sz + 0.08f, 0.80f, S.RoofSlate, S.Timbered);
        var loft = new BuildingKit.House(at, sx + 0.08f, sz + 0.08f, 1.04f, 0.80f, true, S.RoofSlate);
        b.On(loft, Side.Front, () =>
        {
            b.Gate(-0.40f, 0.48f, 0.44f, S.ShutterBlue);
            b.Window(0.10f, 0.22f, 0.18f, 0.22f, S.ShutterBlue);
            b.Window(0.50f, 0.22f, 0.18f, 0.22f, S.ShutterBlue);
            b.Windows(4, 1.44f, 0.72f, 0.22f, 0.22f);
        });
        b.On(loft, Side.Right, () => { b.Door(0.24f); b.Window(-0.20f, 0.22f, 0.18f, 0.22f, S.ShutterBlue); b.Windows(3, 1.10f, 0.72f, 0.20f, 0.22f); b.Window(0, 1.24f, 0.18f, 0.22f); b.Banner(0.44f, 1.02f, 0.18f, 0.44f); });
        foreach (var side in new[] { Side.Back, Side.Left }) b.On(loft, side, () => { b.Windows(3, 1.10f, 0.22f, 0.18f, 0.22f, S.ShutterBlue); b.Windows(3, 1.10f, 0.72f, 0.20f, 0.22f); });
        b.Dormer(loft, Side.Front, -0.40f, 0.32f, 0.38f);
        b.Dormer(loft, Side.Front, 0.36f, 0.32f, 0.38f);
        b.Chimney(loft, -0.52f, -0.20f, 0.16f, S.Brick, kind: SmokeKind.SmallHearth);
        b.Flag(at + new Vector3(0.62f, 1.84f, 0), 0.62f, 0.50f, 0f, Vector3.Left);
        // Yard: sail on the drying frame, guns, shot, rope, spars.
        b.Rack(-1.44f, 0.04f, 0.80f, 0.74f, 0f, () => { b.Drape(-0.18f, 0.70f, 0.36f, 0.54f, S.Canvas, false, 0f, 1.12f); b.Drape(0.20f, 0.70f, 0.34f, 0.54f, S.Awning, true, 0f, 1.08f); });
        b.Cannon(-0.62f, 0.10f, -0.5f, 0.95f);
        b.Cannon(-0.66f, 0.50f, -0.5f, 0.95f);
        b.CannonBalls(-0.22f, 0.74f, 1.1f);
        b.RopeCoil(-1.72f, 0.70f, 1.2f);
        b.RopeCoil(-1.46f, 0.82f, 1.0f);
        b.Anchor(-1.12f, 0.74f, 0.4f, 1.1f);
        b.Sheerlegs(new Vector3(0.10f, quay, 0.58f), 0, 0.72f, 1.62f, 0.52f, () => b.At(new Vector3(0, -0.12f, 0), 1.2f, () => b.CannonBarrel(new Vector3(-0.22f, 0, 0), 0.48f, S.Bronze)));
        Crane(b, -0.52f, 1.46f, 2.6f, deck, 1.15f);
        b.At(new Vector3(0, deck, 0), 0, () => { b.Logs(-1.40f, 1.70f, 0.90f, 2, 0f, 0.060f); b.Planks(-0.50f, 1.76f, 0.56f, 3, 0.1f); });
        b.Barrel(-1.78f, 1.22f, 1.05f, deck);
        b.Barrel(-1.60f, 1.30f, 1.0f, deck);
        foreach (var z in new[] { 1.30f, 0.30f, -0.80f }) Bollard(b, 1.82f, z, quay);
        b.LampPost(1.82f, 1.78f, 0.72f);
    }

    private static void HarbourOffice(BuildingKit b)
    {
        // Quay house of the harbour master with a small light and a signal mast on a stone quay.
        const float quay = 0f;
        var at = new Vector3(-0.28f, 0, -0.44f);
        const float sx = 1.06f, sz = 0.80f;
        b.Walls(at, sx, sz, 0.50f, S.Stone, 0.12f);
        b.M.Box(at + new Vector3(0, 0.49f, 0), new Vector3(sx + 0.05f, 0.045f, sz + 0.05f), S.StoneLight.On(Surface.Plain));
        b.M.Box(at + new Vector3(0, 0.53f, 0), new Vector3(sx, 0.40f, sz), S.PlasterWhite);
        b.HipRoof(at + new Vector3(0, 0.93f, 0), sx, sz, 0.56f, S.RoofTile, 0.09f);
        var h = new BuildingKit.House(at, sx, sz, 0.93f, 0.56f, true, S.RoofTile);
        b.On(h, Side.Front, () =>
        {
            b.Door(-0.02f, 0.22f, 0.36f, S.ShutterBlue);
            foreach (var x in new[] { -0.34f, 0.32f }) { b.Window(x, 0.20f, 0.17f, 0.20f, S.ShutterBlue); b.Window(x, 0.64f, 0.17f, 0.20f, S.ShutterBlue); }
            b.Window(-0.02f, 0.64f, 0.17f, 0.20f);
            b.Awning(-0.02f, 0.53f, 0.44f, 0.20f);
        });
        b.On(h, Side.Left, () => { b.Window(-0.18f, 0.20f); b.Window(0.18f, 0.20f); b.Windows(2, 0.72f, 0.64f, 0.17f, 0.20f, S.ShutterBlue); });
        b.On(h, Side.Back, () => { b.Windows(3, 0.98f, 0.20f); b.Windows(3, 0.98f, 0.64f, 0.17f, 0.20f, S.ShutterBlue); });
        b.Chimney(new Vector3(-0.56f, quay + 1.10f, -0.58f), quay + 1.62f, S.Brick, kind: SmokeKind.SmallHearth);
        // Light tower.
        var light = new Vector3(0.52f, 0, -0.46f);
        const float top = 1.42f;
        b.M.Cylinder(light + new Vector3(0, -BuildingKit.Sink, 0), 0.34f, 0.14f + BuildingKit.Sink, S.StoneDark, 12, 0.32f);
        b.M.Cylinder(light + new Vector3(0, 0.13f, 0), 0.30f, top - 0.13f, S.PlasterWhite, 12, 0.235f);
        b.M.Cylinder(light + new Vector3(0, 0.62f, 0), 0.284f, 0.24f, S.ShutterRed.On(Surface.Plaster), 12, 0.270f);
        b.M.Cylinder(light + new Vector3(0, top - 0.04f, 0), 0.24f, 0.06f, S.StoneLight.On(Surface.Plain), 12, 0.32f);
        for (var i = 0; i < 10; i++)
        {
            var a = Mathf.Tau * i / 10f;
            Vector3 p = light + new Vector3(Mathf.Cos(a) * 0.295f, top + 0.02f, Mathf.Sin(a) * 0.295f), q = light + new Vector3(Mathf.Cos(a + Mathf.Tau / 10f) * 0.295f, top + 0.14f, Mathf.Sin(a + Mathf.Tau / 10f) * 0.295f);
            b.M.Box(p, new Vector3(0.022f, 0.13f, 0.022f), S.Iron);
            b.Strut(p + new Vector3(0, 0.12f, 0), q, 0.022f, S.Iron);
        }
        b.M.Cylinder(light + new Vector3(0, top + 0.02f, 0), 0.155f, 0.24f, S.Lantern, 8);
        for (var i = 0; i < 8; i++) b.M.Box(light + new Vector3(Mathf.Cos(Mathf.Tau * i / 8f) * 0.158f, top + 0.02f, Mathf.Sin(Mathf.Tau * i / 8f) * 0.158f), new Vector3(0.024f, 0.25f, 0.024f), S.Iron);
        b.Spire(light + new Vector3(0, top + 0.27f, 0), 0.23f, 0.24f, S.CopperGreen, 8);
        b.At(light + new Vector3(0, 0, 0.27f), 0, () => b.Window(0, 1.00f, 0.13f, 0.18f));
        b.At(light + new Vector3(0.285f, 0, 0), Mathf.Pi / 2f, () => { b.Window(0, 0.28f, 0.14f, 0.19f); b.Window(-0.0f, 1.00f, 0.13f, 0.18f); });
        // Quay, signal mast and a few goods.
        StoneQuay(b, -1f, 1f, 0f, 1f, true, true, true, false, quay, 0f, 0f, Row.Both);
        SideWalls(b, 2f, -0.98f, 0f, 0f);
        var mast = new Vector3(-0.62f, quay, 0.60f);
        b.M.Cylinder(mast, 0.032f, 1.50f, S.WoodLight, 6, 0.020f);
        b.M.Lump(mast + new Vector3(0, 1.52f, 0), Vector3.One * 0.034f, S.Gold, 0, 0f);
        b.Strut(mast + new Vector3(-0.26f, 1.02f, 0.10f), mast + new Vector3(0.40f, 1.02f, -0.15f), 0.026f, S.Wood);
        b.Flag(mast + new Vector3(0, 1.10f, 0), 0.40f, 0.34f);
        b.SignalFlags(mast + new Vector3(0.38f, 1.02f, -0.14f), mast + new Vector3(0.86f, 0.06f, 0.20f), 6, 0.13f);
        b.SignalFlags(mast + new Vector3(-0.24f, 1.02f, 0.09f), mast + new Vector3(-0.20f, 0.10f, 0.26f), 4, 0.12f);
        b.Crate(0.62f, 0.34f, 0.20f, 0.3f, quay);
        b.Barrel(0.82f, 0.46f, 0.95f, quay);
        b.RopeCoil(0.52f, 0.70f, 0.95f, quay);
        foreach (var x in new[] { -0.05f, 0.84f }) Bollard(b, x, 0.86f, quay);
        b.Bush(-0.84f, -0.84f, 0.6f);
    }

    private static void StorageExtension(BuildingKit b)
    {
        // Tall gabled warehouse with a hoist over two loading doors, goods stacked under a lean-to and in the yard.
        var h = b.AddHouse(new Vector3(-0.24f, 0, -0.22f), 1.16f, 1.30f, 0.80f, 0.82f, S.PlasterWarm, S.RoofOrange, false, S.WoodLight.Darkened(0.05f), 0.08f, 0.16f);
        b.On(h, Side.Front, () =>
        {
            b.CornerPosts(h.Sx, 0.16f, 0.64f);
            b.Gate(0, 0.50f, 0.46f, S.ShutterGreen);
            b.Beam(h.Sx, 0.77f, 0.055f);
            foreach (var x in new[] { -0.41f, 0.41f }) b.Window(x, 0.36f, 0.14f, 0.18f);
            // Loading door in the gable below the hoist beam.
            b.M.Box(new Vector3(0, 0.84f, 0.004f), new Vector3(0.34f, 0.35f, 0.034f), S.TimberFrame);
            b.M.Box(new Vector3(0, 0.86f, 0.014f), new Vector3(0.27f, 0.30f, 0.034f), S.Char.On(Surface.Plain));
            foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(s * 0.215f, 0.86f, 0.05f), new Vector3(0.030f, 0.30f, 0.14f), S.ShutterGreen);
            b.M.Box(new Vector3(0, 1.26f, 0.13f), new Vector3(0.060f, 0.065f, 0.36f), S.Wood);
            b.M.Box(new Vector3(0, 0.80f, 0.27f), new Vector3(0.014f, 0.47f, 0.014f), S.Canvas.On(Surface.Plain).Darkened(0.2f));
            b.Crate(0, 0.27f, 0.20f, 0.35f, 0.62f);
        });
        foreach (var side in new[] { Side.Left, Side.Right }) b.On(h, side, () => { b.CornerPosts(h.Sz, 0.16f, 0.64f); b.Beam(h.Sz, 0.74f, 0.05f); });
        b.On(h, Side.Left, () => b.Windows(3, 1.10f, 0.36f, 0.16f, 0.19f, S.ShutterGreen));
        b.On(h, Side.Back, () => { b.CornerPosts(h.Sx, 0.16f, 0.64f); b.Beam(h.Sx, 0.77f, 0.055f); b.Windows(2, 0.80f, 0.36f, 0.16f, 0.19f, S.ShutterGreen); b.Window(0, 0.92f, 0.18f, 0.20f); });
        // Lean-to on the right.
        b.At(new Vector3(0.61f, 0, -0.34f), Mathf.Pi / 2f, () =>
        {
            b.LeanRoof(new Vector3(0, 0.48f, -0.01f), 1.00f, 0.50f, 0.24f, S.RoofShingle);
            foreach (var x in new[] { -0.46f, 0f, 0.46f }) b.M.Box(new Vector3(x, -BuildingKit.Sink, 0.19f), new Vector3(0.050f, 0.49f + BuildingKit.Sink, 0.050f), S.TimberFrame);
        });
        foreach (var (z, y) in new[] { (-0.62f, 0.10f), (-0.34f, 0.10f), (-0.48f, 0.28f) }) b.Cask(new Vector3(0.62f, y, z), 1.05f);
        b.Crate(0.60f, -0.02f, 0.22f, 0.1f);
        b.Crate(0.58f, 0.0f, 0.19f, 0.4f, 0.20f);
        // Yard.
        b.Crate(-0.78f, 0.60f, 0.22f, 0.2f);
        b.Crate(-0.56f, 0.74f, 0.19f, -0.3f);
        b.Crate(-0.70f, 0.66f, 0.17f, 0.6f, 0.19f);
        b.Barrel(0.38f, 0.60f, 1.0f);
        b.Barrel(0.54f, 0.70f, 1.0f);
        b.Sack(0.74f, 0.46f, 1.1f);
        b.Sack(0.80f, 0.62f, 1.0f);
        b.Sack(0.70f, 0.60f, 0.95f, S.Hide);
        b.Flag(new Vector3(-0.92f, 0, 0.88f), 1.00f, 0.34f);
        b.Bush(-0.84f, -0.84f, 0.7f);
    }
}

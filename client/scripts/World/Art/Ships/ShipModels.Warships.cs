using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public static partial class ShipModels
{
    /// <summary>Galleon: tallest stern, three towers of sails, a gilded lion and one long row of guns.</summary>
    private static ShipKit LargeWarship()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-1.62f, 0.33f, 0.41f, 0.26f, 0.64f),
            new Station(-1.15f, 0.41f, 0.51f, 0.41f, 0.57f),
            new Station(-0.45f, 0.44f, 0.55f, 0.47f, 0.50f),
            new Station(0.30f, 0.44f, 0.55f, 0.47f, 0.49f),
            new Station(0.90f, 0.38f, 0.47f, 0.38f, 0.54f),
            new Station(1.32f, 0.23f, 0.27f, 0.19f, 0.62f),
            new Station(1.52f, 0.03f, 0.03f, 0.02f, 0.68f)) { BowRake = 0.24f, SternRake = 0.22f }, 0.11f) { Weight = 2.4f };
        k.Strakes((0.36f, S.WoodDark, false), (0.44f, S.WoodDark.Lightened(0.06f), false), (0.76f, S.GunStrake, false), (1f, S.Wood, false));
        k.Wale(0.42f, S.Gilt, 0.032f, 0.036f);
        k.Wale(0.79f, S.Gilt, 0.032f, 0.036f);
        k.StemAndRudder(S.WoodDark, 0.10f, 0.075f);
        var quarter = k.Raise(k.Main, -1.62f, -0.50f, 0.27f, 0.16f, OwnerWood, S.WoodLight, 0.02f, 0.05f, 0.06f, owner: true);
        var poop = k.Raise(quarter, -1.62f, -0.92f, 0.28f, 0.14f, S.Wood, S.WoodLight, 0.03f, 0.05f, 0.05f);
        var house = k.Raise(poop, -1.62f, -1.30f, 0.24f, 0.10f, OwnerWood, S.WoodLight, 0.03f, 0.05f, 0.05f, owner: true);
        var fore = k.Raise(k.Main, 0.80f, 1.46f, 0.13f, 0.14f, S.Wood, S.WoodLight, 0.01f, fore: true);
        k.Transom(S.WoodDark.Lightened(0.05f), quarter, poop, house);
        k.Deck(k.Main, -0.70f, 0.95f, S.WoodLight, S.Wood.Darkened(0.12f));
        k.Cap(k.Main, S.Gilt, 0.060f, 0.040f);
        k.Cap(quarter, S.Gilt, 0.055f, 0.040f);
        k.Cap(poop, S.Gilt, 0.055f, 0.040f);
        k.Cap(house, S.Gilt, 0.055f, 0.040f);
        k.Cap(fore, S.Gilt, 0.055f, 0.036f);
        k.CabinFront(k.Main, quarter, -0.63f, 1, S.Door);
        k.CabinFront(quarter, poop, -1.03f, 1, S.Door);
        k.CabinFront(poop, house, -1.38f, 0, S.Door);
        k.SternWindows(k.Main, quarter, 4, S.Gilt);
        k.SternWindows(quarter, poop, 4, S.Gilt);
        k.SternWindows(poop, house, 3, S.Gilt);
        k.SideWindows(k.Main, quarter, 0.15f, -1.46f, -1.24f, -1.02f, -0.80f);
        k.SideWindows(quarter, poop, 0.15f, -1.47f, -1.26f);
        k.Railing(quarter, -0.90f, -0.66f, 0.09f, S.Gilt);
        k.Hatch(0.38f, 0.30f, 0.34f);
        k.Hatch(-0.22f, 0.24f, 0.34f);
        for (var i = 0; i < 8; i++) k.GunPort(new[] { -0.10f, 0.18f, -0.38f, 0.46f, -0.66f, 0.74f, -0.94f, 1.00f }[i], 0.60f, S.Gilt, S.GunStrake.Darkened(0.35f));
        k.LionHead(new Vector3(1.86f, 0.58f, 0), 1.45f);
        k.Bowsprit(1.24f, new Vector3(2.42f, 1.22f, 0), 0.044f);
        k.SquareSail(new Vector3(2.24f, 0.72f, 0), 0.56f, 0.50f, 0.32f, 0.09f, S.Canvas, 2.24f);

        k.WarMast(1.04f, 2.30f, 0.90f, 1.08f, 0.62f, 0.40f, 0.052f);
        k.WarMast(-0.86f, 2.50f, 1.24f, 0.92f, 0.52f, 0.36f, 0.048f);
        k.MastTop = k.WarMast(0.12f, 2.80f, 0.86f, 1.34f, 0.82f, 0.52f, 0.064f);
        k.Line(new Vector3(1.04f, 2.12f, 0), new Vector3(2.36f, 1.20f, 0), 0.020f);
        k.Line(new Vector3(0.12f, 2.55f, 0), new Vector3(1.04f, 1.62f, 0), 0.020f);
        k.Line(new Vector3(-0.86f, 2.30f, 0), new Vector3(0.12f, 1.78f, 0), 0.020f);
        var rail = house.Top(-1.60f);
        foreach (var s in new[] { -1f, 1f }) k.AddLantern(rail with { Z = s * rail.Z * 0.72f }, 1.0f, 0.07f, false);
        k.AddLantern(rail with { Z = 0 }, 1.25f, 0.14f);
        foreach (var (x, a, b) in new[] { (0.66f, CargoKind.Crate, CargoKind.Barrel), (-0.46f, CargoKind.Barrel, CargoKind.Crate) }) k.CargoRow(x, 0.24f, a, b);
        k.TroopBlock(-0.30f, 0.62f, 4, 2, 0.16f);
        return k;
    }

    /// <summary>Mast of the large warship: main sail with the owner's band, topsail, crow's nest and pennant.</summary>
    private static Vector3 WarMast(this ShipKit k, float x, float top, float foot, float wide, float lower, float upper, float radius)
    {
        var mast = k.Mast(x, top, radius);
        var main = k.SquareSail(new Vector3(x + 0.08f, foot, 0), wide, wide * 0.86f, lower, wide * 0.21f, S.Canvas, x);
        k.SailBand(main, 0.86f, 0.14f, 0.27f);
        var second = foot + lower + 0.08f;
        var topsail = k.SquareSail(new Vector3(x + 0.07f, second, 0), wide * 0.74f, wide * 0.58f, upper, wide * 0.14f, S.Canvas, x);
        k.SailBand(topsail, 0.90f, 0.10f, 0.30f);
        k.CrowsNest(new Vector3(x, second + upper + 0.09f, 0), 0.085f + wide * 0.03f);
        k.Shrouds(new Vector3(x, foot + lower, 0), k.Main, x - 0.18f, 0.26f, 3, 3);
        k.Pennant(mast, 0.42f + wide * 0.14f, 0.15f);
        return mast;
    }

    /// <summary>Fast escort: long, low and narrow, with a very long bowsprit, one tall mast and a small raked mizzen.</summary>
    private static ShipKit SmallWarship()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-1.14f, 0.20f, 0.25f, 0.16f, 0.50f),
            new Station(-0.78f, 0.28f, 0.34f, 0.27f, 0.40f),
            new Station(-0.20f, 0.32f, 0.375f, 0.33f, 0.33f),
            new Station(0.36f, 0.30f, 0.35f, 0.30f, 0.33f),
            new Station(0.80f, 0.20f, 0.23f, 0.17f, 0.39f),
            new Station(1.06f, 0.07f, 0.08f, 0.05f, 0.45f),
            new Station(1.14f, 0.02f, 0.02f, 0.02f, 0.48f)) { BowRake = 0.22f, SternRake = 0.14f }, 0.09f) { Weight = 1.25f };
        k.Strakes((0.34f, S.WoodDark, false), (0.78f, S.GunStrake, false), (1f, S.Wood.Darkened(0.05f), false));
        k.Wale(0.35f, S.Gilt, 0.026f, 0.030f);
        k.StemAndRudder(S.WoodDark, 0.08f, 0.060f);
        var stern = k.Raise(k.Main, -1.14f, -0.56f, 0.15f, 0.18f, OwnerWood, S.WoodLight, overhang: 0.06f, owner: true);
        k.Transom(S.Wood.Darkened(0.05f), stern);
        k.Deck(k.Main, -0.74f, k.Hull.Bow, S.WoodLight, S.Wood.Darkened(0.12f));
        k.Cap(k.Main, S.Gilt, 0.052f, 0.034f);
        k.Cap(stern, S.Gilt, 0.052f, 0.034f);
        k.CabinFront(k.Main, stern, -0.70f, 0, S.Door);
        k.SternWindows(k.Main, stern, 2, S.Gilt);
        k.Hatch(0.52f, 0.22f, 0.24f);
        foreach (var x in new[] { -0.12f, 0.16f, -0.40f, 0.44f }) k.GunPort(x, 0.56f, S.Gilt, S.GunStrake.Darkened(0.35f), 0.098f);
        k.Bowsprit(0.84f, new Vector3(2.08f, 0.94f, 0), 0.036f);

        const float mast = 0.14f;
        k.MastTop = k.Mast(mast, 2.04f, 0.050f);
        var main = k.SquareSail(new Vector3(mast + 0.07f, 0.62f, 0), 1.16f, 0.98f, 0.76f, 0.25f, S.Canvas, mast);
        k.SailBand(main, 0.86f, 0.14f, 0.27f);
        var topsail = k.SquareSail(new Vector3(mast + 0.06f, 1.46f, 0), 0.84f, 0.66f, 0.42f, 0.15f, S.Canvas, mast);
        k.SailBand(topsail, 0.90f, 0.10f, 0.30f);
        var mizzen = k.Mast(-0.58f, 1.36f, 0.032f, 0.16f);
        k.LateenYard(new Vector3(-0.26f, 0.72f, 0), new Vector3(-0.88f, 1.44f, 0), 0.022f, 0.016f);
        k.TriangleSail(new Vector3(-0.26f, 0.72f, ShipKit.Beside), new Vector3(-0.88f, 1.44f, ShipKit.Beside), new Vector3(-1.06f, 0.82f, ShipKit.Beside), 0.10f, S.Canvas);
        k.Pennant(k.MastTop, 0.56f, 0.15f);
        k.Pennant(mizzen, 0.34f, 0.12f);
        k.Shrouds(new Vector3(mast, 1.42f, 0), k.Main, mast - 0.18f, 0.24f);
        k.Line(new Vector3(mast, 1.90f, 0), new Vector3(2.02f, 0.94f, 0));
        k.Line(new Vector3(mast, 1.42f, 0), new Vector3(1.60f, 0.78f, 0));
        k.AddLantern(stern.Top(-1.12f) with { Z = 0 }, 1f, 0.10f);
        k.CargoRow(0.72f, 0.10f, CargoKind.Barrel, CargoKind.Crate, 0.9f);
        k.CargoRow(-0.30f, 0.17f, CargoKind.Crate, CargoKind.Barrel, 0.9f);
        k.TroopBlock(-0.10f, 0.36f, 2, 2, 0.20f);
        return k;
    }
}

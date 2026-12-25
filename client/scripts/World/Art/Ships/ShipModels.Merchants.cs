using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public static partial class ShipModels
{
    /// <summary>Round little coaster: one mast, one big sail. Smallest ship at sea, so everything on it is large and plain.</summary>
    private static ShipKit SmallTrader()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-0.90f, 0.25f, 0.29f, 0.20f, 0.46f),
            new Station(-0.60f, 0.33f, 0.38f, 0.30f, 0.38f),
            new Station(-0.15f, 0.36f, 0.41f, 0.35f, 0.32f),
            new Station(0.30f, 0.34f, 0.39f, 0.33f, 0.33f),
            new Station(0.62f, 0.24f, 0.29f, 0.22f, 0.39f),
            new Station(0.80f, 0.12f, 0.14f, 0.09f, 0.45f),
            new Station(0.88f, 0.02f, 0.02f, 0.02f, 0.49f)) { BowRake = 0.16f, SternRake = 0.08f }, 0.09f) { Weight = 1f };
        k.Strakes((0.36f, S.Wood.Darkened(0.12f), false), (0.58f, S.Wood, false), (0.88f, OwnerWood, true), (1f, S.WoodLight, false));
        k.Wale(0.57f, S.Trim);
        k.StemAndRudder(S.WoodDark);
        var stern = k.Raise(k.Main, -0.90f, -0.40f, 0.15f, 0.14f, S.Wood.Lightened(0.05f), S.WoodLight, overhang: 0.04f);
        k.Transom(S.Wood, stern);
        k.Deck(k.Main, -0.55f, k.Hull.Bow, S.WoodLight, S.Wood.Darkened(0.10f));
        k.Cap(k.Main, S.Trim);
        k.Cap(stern, S.Trim);
        k.CabinFront(k.Main, stern, -0.51f, 0, S.Door);
        k.SternWindows(k.Main, stern, 2, S.Trim);
        k.Hatch(0.42f, 0.20f, 0.26f);
        k.GunPort(-0.10f, 0.73f, S.Trim, S.WoodDark, 0.095f);
        k.Bowsprit(0.66f, new Vector3(1.32f, 0.70f, 0), 0.030f);

        const float mast = 0.08f;
        k.MastTop = k.Mast(mast, 1.76f, 0.050f);
        var sail = k.SquareSail(new Vector3(mast + 0.07f, 0.56f, 0), 1.28f, 1.06f, 1.00f, 0.30f, S.Canvas, mast);
        k.SailBand(sail, 0.90f, 0.90f, 0.12f);
        k.Shrouds(new Vector3(mast, 1.56f, 0), k.Main, -0.16f, 0.24f);
        k.Line(new Vector3(mast, 1.66f, 0), new Vector3(1.28f, 0.70f, 0));
        k.Line(new Vector3(mast, 1.66f, 0), stern.Top(-0.86f) with { Z = 0 });
        k.Pennant(k.MastTop, 0.50f, 0.15f);
        k.AddLantern(stern.Top(-0.88f) with { Z = 0 }, 1f, 0.09f);
        k.CargoRow(0.20f, 0.14f, CargoKind.Crate, CargoKind.Barrel);
        k.CargoRow(-0.16f, 0.15f, CargoKind.Sack, CargoKind.Crate);
        return k;
    }

    /// <summary>Fluyt: deep, round and slow, with a belly much wider than its deck, a high stern in steps and room for goods everywhere.</summary>
    private static ShipKit LargeTrader()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-1.38f, 0.30f, 0.42f, 0.28f, 0.68f),
            new Station(-1.02f, 0.38f, 0.53f, 0.43f, 0.58f),
            new Station(-0.40f, 0.42f, 0.57f, 0.50f, 0.50f),
            new Station(0.35f, 0.42f, 0.57f, 0.50f, 0.49f),
            new Station(0.88f, 0.36f, 0.49f, 0.40f, 0.54f),
            new Station(1.20f, 0.20f, 0.27f, 0.19f, 0.61f),
            new Station(1.36f, 0.03f, 0.03f, 0.02f, 0.66f)) { BowRake = 0.16f, SternRake = 0.12f }, 0.10f) { Weight = 2.0f };
        k.Strakes((0.34f, S.Wood.Darkened(0.16f), false), (0.56f, S.Wood, false), (0.84f, OwnerWood, true), (1f, S.WoodLight, false));
        k.Wale(0.35f, S.Trim.Darkened(0.08f));
        k.Wale(0.56f, S.Trim);
        k.StemAndRudder(S.WoodDark, 0.10f, 0.075f);
        var quarter = k.Raise(k.Main, -1.38f, -0.52f, 0.20f, 0.18f, S.Wood.Lightened(0.05f), S.WoodLight, 0.03f, 0.05f, 0.06f);
        var poop = k.Raise(quarter, -1.38f, -0.90f, 0.22f, 0.14f, OwnerWood, S.WoodLight, 0.04f, 0.05f, 0.05f, owner: true);
        var fore = k.Raise(k.Main, 0.78f, 1.32f, 0.09f, 0.12f, S.WoodLight, S.WoodLight, 0.01f, fore: true);
        k.Transom(S.Wood, quarter, poop);
        k.Deck(k.Main, -0.70f, 0.92f, S.WoodLight, S.Wood.Darkened(0.10f));
        foreach (var level in new[] { k.Main, quarter, poop, fore }) k.Cap(level, S.Trim, 0.058f, 0.038f);
        k.CabinFront(k.Main, quarter, -0.66f, 1, S.Door);
        k.CabinFront(quarter, poop, -1.01f, 1, S.Door);
        k.SternWindows(k.Main, quarter, 3, S.Trim);
        k.SternWindows(quarter, poop, 3, S.Trim);
        k.SideWindows(k.Main, quarter, 0.13f, -1.20f, -0.92f);
        k.SideWindows(quarter, poop, 0.13f, -1.20f);
        k.Hatch(0.42f, 0.32f, 0.38f);
        k.Hatch(-0.26f, 0.24f, 0.38f);
        foreach (var x in new[] { -0.08f, 0.52f }) k.GunPort(x, 0.70f, S.Trim, S.WoodDark, 0.110f);
        k.Bowsprit(1.06f, new Vector3(1.96f, 0.98f, 0), 0.040f);

        k.MerchantMast(0.92f, 2.10f, 0.92f, 1.06f, 0.58f, 0.38f, 0.050f, false);
        k.MastTop = k.MerchantMast(0.04f, 2.46f, 0.86f, 1.30f, 0.74f, 0.46f, 0.060f, true);
        var mizzen = k.Mast(-0.86f, 1.98f, 0.040f);
        k.LateenYard(new Vector3(-0.42f, 1.02f, 0), new Vector3(-1.24f, 2.00f, 0), 0.026f, 0.018f);
        k.TriangleSail(new Vector3(-0.42f, 1.02f, ShipKit.Beside), new Vector3(-1.24f, 2.00f, ShipKit.Beside), new Vector3(-1.30f, 1.24f, ShipKit.Beside), 0.13f, S.Canvas);
        k.Pennant(mizzen, 0.44f, 0.14f);
        k.Line(new Vector3(0.92f, 1.92f, 0), new Vector3(1.92f, 0.98f, 0), 0.020f);
        k.Line(new Vector3(0.04f, 2.26f, 0), new Vector3(0.92f, 1.55f, 0), 0.020f);
        k.Line(new Vector3(-0.86f, 1.86f, 0), new Vector3(0.04f, 1.66f, 0), 0.020f);
        k.AddLantern(poop.Top(-1.36f) with { Z = 0 }, 1.25f, 0.12f);
        k.CargoRow(0.64f, 0.20f, CargoKind.Crate, CargoKind.Barrel, 1.15f);
        k.CargoRow(0.18f, 0.24f, CargoKind.Bale, CargoKind.Crate, 1.15f);
        k.CargoRow(-0.06f, 0.24f, CargoKind.Barrel, CargoKind.Sack, 1.15f);
        k.CargoRow(-0.48f, 0.22f, CargoKind.Crate, CargoKind.Bale, 1.15f);
        return k;
    }

    /// <summary>Mast of the large trader: two plain square sails, the main one with the owner's thin band along its yard.</summary>
    private static Vector3 MerchantMast(this ShipKit k, float x, float top, float foot, float wide, float lower, float upper, float radius, bool band)
    {
        var mast = k.Mast(x, top, radius);
        var main = k.SquareSail(new Vector3(x + 0.08f, foot, 0), wide, wide * 0.88f, lower, wide * 0.23f, S.Canvas, x);
        if (band) k.SailBand(main, 0.89f, 0.89f, 0.14f);
        k.SquareSail(new Vector3(x + 0.07f, foot + lower + 0.08f, 0), wide * 0.76f, wide * 0.62f, upper, wide * 0.15f, S.Canvas, x);
        k.Shrouds(new Vector3(x, foot + lower, 0), k.Main, x - 0.18f, 0.26f, 3, 3);
        k.Pennant(mast, 0.50f, 0.15f);
        return mast;
    }
}

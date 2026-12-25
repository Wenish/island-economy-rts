using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public static partial class ShipModels
{
    /// <summary>Two swept lateen sails leave the open middle deck free: there the soldiers stand below their banner.</summary>
    private static ShipKit TroopTransport()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-1.10f, 0.25f, 0.31f, 0.21f, 0.52f),
            new Station(-0.74f, 0.36f, 0.42f, 0.34f, 0.41f),
            new Station(-0.20f, 0.41f, 0.45f, 0.40f, 0.34f),
            new Station(0.36f, 0.40f, 0.44f, 0.38f, 0.34f),
            new Station(0.78f, 0.27f, 0.31f, 0.24f, 0.41f),
            new Station(1.00f, 0.13f, 0.15f, 0.10f, 0.48f),
            new Station(1.10f, 0.02f, 0.02f, 0.02f, 0.52f)) { BowRake = 0.18f, SternRake = 0.12f }, 0.10f) { Weight = 1.4f };
        k.Strakes((0.40f, S.Wood.Darkened(0.12f), false), (0.66f, S.Wood, false), (0.90f, OwnerWood, true), (1f, S.WoodLight, false));
        k.Wale(0.65f, S.Trim);
        k.StemAndRudder(S.WoodDark, 0.09f, 0.062f);
        var stern = k.Raise(k.Main, -1.10f, -0.62f, 0.20f, 0.14f, S.Wood.Lightened(0.05f), S.WoodLight, overhang: 0.05f);
        k.Transom(S.Wood, stern);
        k.Deck(k.Main, -0.78f, k.Hull.Bow, S.WoodLight, S.Wood.Darkened(0.10f));
        k.Cap(k.Main, S.Trim);
        k.Cap(stern, S.Trim);
        k.CabinFront(k.Main, stern, -0.73f, 1, S.Door);
        k.SternWindows(k.Main, stern, 3, S.Trim);
        k.SideWindows(k.Main, stern, 0.12f, -0.92f);
        k.Railing(k.Main, -0.44f, 0.40f, 0.10f, S.Trim);
        k.Bowsprit(0.82f, new Vector3(1.72f, 0.84f, 0), 0.034f);

        var foremast = k.Mast(0.62f, 1.86f, 0.044f, 0.10f);
        k.MastTop = k.Mast(-0.60f, 1.96f, 0.044f, 0.10f);
        k.TransportSail(new Vector3(1.26f, 0.66f, ShipKit.Beside), new Vector3(0.10f, 1.98f, ShipKit.Beside), new Vector3(0.28f, 0.84f, ShipKit.Beside));
        k.TransportSail(new Vector3(-0.02f, 0.86f, ShipKit.Beside), new Vector3(-1.10f, 2.10f, ShipKit.Beside), new Vector3(-0.98f, 0.98f, ShipKit.Beside));
        k.Pennant(foremast, 0.42f, 0.14f);
        k.Pennant(k.MastTop, 0.42f, 0.14f);
        foreach (var x in new[] { 0.62f, -0.62f }) k.Shrouds(new Vector3(x - 0.06f, 1.52f, 0), k.Main, x - 0.10f, 0.20f, 2, 0);
        k.Line(foremast, new Vector3(1.68f, 0.84f, 0));
        // Banner of the company in the middle of the deck.
        k.CrewFlag(k.Main.Deck(-0.38f) with { Z = 0 }, 0.92f, 1.35f);
        k.AddLantern(stern.Top(-1.08f) with { Z = 0 }, 1f, 0.10f);
        k.CargoRow(0.72f, 0.12f, CargoKind.Barrel, CargoKind.Sack, 0.9f);
        k.TroopBlock(-0.28f, 0.42f, 4, 3, 0.20f);
        return k;
    }

    private static void TransportSail(this ShipKit k, Vector3 tack, Vector3 peak, Vector3 clew)
    {
        k.LateenYard(tack, peak, 0.028f, 0.018f);
        k.TriangleSail(tack, peak, clew, 0.17f, S.Canvas);
    }
}

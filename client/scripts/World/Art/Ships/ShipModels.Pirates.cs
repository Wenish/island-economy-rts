using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

public static partial class ShipModels
{
    /// <summary>Low, narrow raider: long bowsprit and one huge dark lateen sail that hides half the ship.</summary>
    private static ShipKit PirateShip()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-1.22f, 0.17f, 0.20f, 0.13f, 0.46f),
            new Station(-0.80f, 0.26f, 0.30f, 0.24f, 0.36f),
            new Station(-0.20f, 0.30f, 0.34f, 0.30f, 0.28f),
            new Station(0.40f, 0.27f, 0.31f, 0.26f, 0.29f),
            new Station(0.90f, 0.15f, 0.18f, 0.13f, 0.37f),
            new Station(1.18f, 0.02f, 0.02f, 0.02f, 0.46f)) { BowRake = 0.26f, SternRake = 0.18f }, 0.09f) { Weight = 1.05f, Pirate = true };
        k.Strakes((0.38f, S.Tarred.Lightened(0.05f), false), (0.76f, S.PirateRed.On(Surface.Wood).Darkened(0.28f), false), (1f, S.WoodDark.Lightened(0.04f), false));
        k.Wale(0.38f, S.Trim.Darkened(0.12f));
        k.StemAndRudder(S.WoodDark, 0.08f, 0.055f);
        var stern = k.Raise(k.Main, -1.22f, -0.66f, 0.12f, 0.20f, S.WoodDark.Lightened(0.06f), S.Driftwood, overhang: 0.07f);
        k.Transom(S.WoodDark, stern);
        k.Deck(k.Main, -0.84f, k.Hull.Bow, S.Driftwood.Lightened(0.12f), S.WoodDark);
        k.Cap(k.Main, S.Trim.Darkened(0.08f));
        k.Cap(stern, S.Trim.Darkened(0.08f));
        k.SternWindows(k.Main, stern, 2, S.Trim.Darkened(0.08f));
        foreach (var x in new[] { -0.10f, 0.14f, -0.34f, 0.38f, -0.58f }) k.GunPort(x, 0.57f, S.WoodDark, S.Char, 0.090f);
        k.Bowsprit(0.92f, new Vector3(2.10f, 0.66f, 0), 0.034f);
        k.Hatch(0.10f, 0.22f, 0.24f);

        k.MastTop = k.Mast(-0.22f, 1.95f, 0.050f, 0.30f);
        var (tack, peak) = (new Vector3(1.06f, 0.56f, 0.06f), new Vector3(-0.92f, 2.20f, 0.06f));
        k.LateenYard(tack, peak, 0.032f, 0.022f);
        var main = k.TriangleSail(tack, peak, new Vector3(-0.98f, 0.70f, 0.10f), 0.26f, S.TarredSail);
        k.SkullMark(main, new Vector2(-0.12f, 0.02f), 0.74f);
        var fore = k.Mast(0.98f, 1.22f, 0.030f);
        k.TriangleSail(new Vector3(2.02f, 0.68f, 0), fore + new Vector3(0, -0.06f, 0), new Vector3(1.02f, 0.58f, 0.05f), 0.10f, S.PirateRed);
        k.Line(k.MastTop, new Vector3(2.06f, 0.66f, 0));
        k.Shrouds(new Vector3(-0.44f, 1.70f, 0), k.Main, -0.56f, 0.26f);
        k.Pennant(k.MastTop, 0.86f, 0.17f, S.PirateRed);
        k.AddLantern(stern.Top(-1.18f) with { Z = 0 }, 1f, 0.09f);
        k.CrewFlag(stern.Top(-1.10f), 0.40f);
        k.CargoRow(0.62f, 0.09f, CargoKind.Barrel, CargoKind.Crate);
        k.CargoRow(-0.42f, 0.13f, CargoKind.Crate, CargoKind.Sack);
        return k;
    }

    /// <summary>Broad, worn ship with everything a new hideout needs: patched square sail, crow's nest and goods under canvas.</summary>
    private static ShipKit PirateSettler()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-1.06f, 0.29f, 0.35f, 0.24f, 0.56f),
            new Station(-0.70f, 0.38f, 0.45f, 0.36f, 0.46f),
            new Station(-0.15f, 0.41f, 0.47f, 0.41f, 0.39f),
            new Station(0.36f, 0.39f, 0.45f, 0.38f, 0.39f),
            new Station(0.76f, 0.26f, 0.31f, 0.23f, 0.46f),
            new Station(0.98f, 0.12f, 0.14f, 0.09f, 0.53f),
            new Station(1.06f, 0.02f, 0.02f, 0.02f, 0.57f)) { BowRake = 0.18f, SternRake = 0.10f }, 0.10f) { Weight = 1.5f, Pirate = true };
        var (old, trim) = (S.Driftwood.Darkened(0.08f), S.Driftwood.Lightened(0.10f));
        k.Strakes((0.34f, S.WoodDark, false), (0.56f, S.Driftwood.Darkened(0.24f), false), (0.78f, old, false), (1f, S.Wood.Darkened(0.24f), false));
        k.Wale(0.56f, trim);
        k.StemAndRudder(S.WoodDark, 0.10f, 0.070f);
        var stern = k.Raise(k.Main, -1.06f, -0.48f, 0.22f, 0.12f, old.Lightened(0.06f), S.Driftwood.Lightened(0.12f), overhang: 0.04f);
        k.Transom(S.Wood.Darkened(0.14f), stern);
        k.Deck(k.Main, -0.62f, k.Hull.Bow, S.Driftwood.Lightened(0.12f), S.WoodDark);
        k.Cap(k.Main, trim);
        k.Cap(stern, trim);
        k.CabinFront(k.Main, stern, -0.57f, 1, S.Door);
        k.SternWindows(k.Main, stern, 2, trim);
        k.SideWindows(k.Main, stern, 0.12f, -0.84f);
        k.Railing(stern, -1.04f, -0.66f, 0.11f, trim, S.WoodDark);
        k.Bowsprit(0.80f, new Vector3(1.60f, 0.90f, 0), 0.036f);

        const float mast = 0.14f;
        k.MastTop = k.Mast(mast, 2.02f, 0.054f);
        var sail = k.SquareSail(new Vector3(mast + 0.07f, 0.66f, 0), 1.26f, 1.10f, 1.02f, 0.25f, S.TarredSail, mast, ragged: 0.05f);
        k.SkullMark(sail, new Vector2(0.02f, 0.53f), 0.66f);
        k.Patch(sail, new Vector2(-0.42f, 0.86f), new Vector2(0.22f, 0.20f), 0.12f, S.PatchCanvas);
        k.Patch(sail, new Vector2(0.44f, 0.62f), new Vector2(0.18f, 0.22f), -0.10f, S.PatchCanvas.Darkened(0.12f));
        k.Patch(sail, new Vector2(-0.40f, 0.20f), new Vector2(0.24f, 0.18f), 0.20f, S.PatchCanvas);
        k.CrowsNest(new Vector3(mast, 1.86f, 0), 0.115f);
        var mizzen = k.Mast(-0.66f, 1.52f, 0.034f, 0.05f);
        k.LateenYard(new Vector3(-0.34f, 0.92f, 0), new Vector3(-0.90f, 1.62f, 0), 0.022f, 0.016f);
        k.TriangleSail(new Vector3(-0.34f, 0.92f, ShipKit.Beside), new Vector3(-0.90f, 1.62f, ShipKit.Beside), new Vector3(-1.08f, 0.96f, ShipKit.Beside), 0.09f, S.PatchCanvas.Lightened(0.25f));
        k.Pennant(k.MastTop, 0.56f, 0.16f, S.PirateRed);
        k.Pennant(mizzen, 0.36f, 0.13f, S.PirateRed);
        k.Shrouds(new Vector3(mast, 1.66f, 0), k.Main, mast - 0.20f, 0.26f, 3, 3);
        k.Line(new Vector3(mast, 1.86f, 0), new Vector3(1.55f, 0.90f, 0));
        k.AddLantern(stern.Top(-1.04f) with { Z = 0 }, 1f, 0.12f);
        k.CrewFlag(stern.Top(-0.98f), 0.40f);
        k.CargoRow(0.56f, 0.16f, CargoKind.Barrel, CargoKind.Crate, 1.1f);
        k.CargoRow(-0.10f, 0.20f, CargoKind.Logs, CargoKind.Canvas, 1.1f);
        k.CargoRow(-0.36f, 0.20f, CargoKind.Sack, CargoKind.Barrel, 1.1f);
        k.CargoRow(0.34f, 0.18f, CargoKind.Canvas, CargoKind.Sack, 1.1f);
        return k;
    }
}

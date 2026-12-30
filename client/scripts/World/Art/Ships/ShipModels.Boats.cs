using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Whose fishing boat it is.</summary>
public enum BoatKind { Rowing, Pirate, Canoe }

/// <summary>Small boats of the fishing huts (DD-151): open, without mast and owner's colour, a person kneels in the middle.</summary>
public static partial class ShipModels
{
    /// <param name="Oar">Oar with its blade out along +Z and its rowlock at the origin.</param>
    /// <param name="Rowlock">Where the oar on the starboard side turns, mirrored to port.</param>
    /// <param name="Paddle">Only one oar, first on one side and then on the other one.</param>
    /// <param name="Catch">Basket with fish, on the floor.</param>
    public sealed record Boat(Model Hull, ArrayMesh Oar, Vector3 Rowlock, bool Paddle, ArrayMesh Catch);

    /// <summary>Height of the floor above the water.</summary>
    public const float BoatFloor = 0.045f;

    private static readonly Dictionary<BoatKind, Boat> Boats = [];

    public static Boat GetBoat(BoatKind kind)
    {
        if (Boats.TryGetValue(kind, out var boat)) return boat;
        var kit = kind switch { BoatKind.Pirate => PirateBoat(), BoatKind.Canoe => Canoe(), _ => RowingBoat() };
        var model = new Model(kit.M.ToMesh(Materials.Ship), new Vector3(0, 0.6f, 0), kit.Hull.Length, Vector3.Zero)
        {
            Beam = kit.Hull.Beam, Height = 0.6f, Weight = 0.6f, Skirt = kit.Hull.Skirt(), Hull = kit.Hull, Pirate = kind == BoatKind.Pirate,
        };
        var (paint, blade) = kind switch
        {
            BoatKind.Pirate => (S.Driftwood, S.Driftwood.Darkened(0.12f)),
            BoatKind.Canoe => (S.WoodLight, S.Ochre),
            _ => (S.WoodLight, S.PlasterWarm),
        };
        var paddle = kind == BoatKind.Canoe;
        var middle = kit.Hull.Side(0f, 1f);
        return Boats[kind] = new Boat(model, Oar(paint, blade, paddle), new Vector3(paddle ? 0.10f : 0.02f, middle.Y + 0.03f, middle.Z + (paddle ? 0.05f : 0f)), paddle, Haul());
    }

    private static ShipKit RowingBoat()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-0.34f, 0.095f, 0.105f, 0.070f, 0.165f),
            new Station(-0.20f, 0.145f, 0.155f, 0.120f, 0.145f),
            new Station(0.02f, 0.165f, 0.175f, 0.140f, 0.135f),
            new Station(0.20f, 0.120f, 0.130f, 0.095f, 0.155f),
            new Station(0.34f, 0.015f, 0.018f, 0.012f, 0.200f)) { BowRake = 0.05f, SternRake = 0.03f }, 0.09f) { Weight = 0.6f };
        k.Strakes((0.62f, S.PlasterWarm.On(Surface.Wood), false), (1f, S.ShutterBlue, false));
        OpenBoat(k, S.PlasterWarm.On(Surface.Wood), S.WoodLight, S.Wood, S.WoodLight);
        return k;
    }

    /// <summary>Broader and lower, black with tar, one new board in the side.</summary>
    private static ShipKit PirateBoat()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-0.34f, 0.115f, 0.125f, 0.090f, 0.150f),
            new Station(-0.18f, 0.155f, 0.170f, 0.130f, 0.130f),
            new Station(0.04f, 0.165f, 0.180f, 0.140f, 0.125f),
            new Station(0.22f, 0.105f, 0.120f, 0.085f, 0.150f),
            new Station(0.34f, 0.015f, 0.018f, 0.012f, 0.230f)) { BowRake = 0.07f, SternRake = 0.01f }, 0.08f) { Weight = 0.6f, Pirate = true };
        k.Strakes((0.55f, S.Tarred, false), (1f, S.Tarred.Lightened(0.08f), false));
        OpenBoat(k, S.Tarred, S.Driftwood.Darkened(0.15f), S.Driftwood, S.Driftwood);
        var at = k.Hull.Side(-0.12f, 0.6f);
        k.M.Box(at + new Vector3(0, -0.025f, 0.002f), new Vector3(0.13f, 0.045f, 0.012f), S.Driftwood.Lightened(0.15f));
        return k;
    }

    /// <summary>Slender trunk, pointed and drawn up at both ends.</summary>
    private static ShipKit Canoe()
    {
        var k = new ShipKit(new ShipHull(
            new Station(-0.36f, 0.015f, 0.018f, 0.012f, 0.200f),
            new Station(-0.20f, 0.095f, 0.110f, 0.080f, 0.130f),
            new Station(0f, 0.125f, 0.140f, 0.110f, 0.115f),
            new Station(0.20f, 0.095f, 0.110f, 0.080f, 0.130f),
            new Station(0.36f, 0.015f, 0.018f, 0.012f, 0.220f)) { BowRake = 0.05f, SternRake = 0.05f }, 0.07f) { Weight = 0.6f };
        k.Strakes((0.60f, S.Wood, false), (0.82f, S.Ochre.On(Surface.Wood), false), (1f, S.Wood.Lightened(0.05f), false));
        k.Deck(k.Main, k.Hull.Stern, k.Hull.Bow, S.WoodDark, S.WoodDark.Lightened(0.08f));
        k.Cap(k.Main, S.WoodLight, 0.022f, 0.018f);
        return k;
    }

    /// <summary>Floor, gunwale, flat stern, stem and the two seats before and behind the rower.</summary>
    private static void OpenBoat(ShipKit k, Paint stern, Paint floor, Paint inside, Paint trim)
    {
        k.Transom(stern);
        k.Deck(k.Main, k.Hull.Stern, k.Hull.Bow, floor, inside);
        k.Cap(k.Main, trim, 0.028f, 0.020f);
        var (low, high) = (k.Hull.Side(k.Hull.Bow, 0f) with { Z = 0 }, k.Hull.Side(k.Hull.Bow, 1f) with { Z = 0 });
        k.B.Strut(low, high + new Vector3(0.004f, 0.020f, 0), 0.026f, trim);
        foreach (var x in new[] { -0.20f, 0.19f })
        {
            var side = k.Main.Top(x);
            k.M.Box(new Vector3(x, side.Y - 0.045f, 0), new Vector3(0.060f, 0.016f, side.Z * 1.9f), trim);
        }
    }

    private static ArrayMesh Oar(Paint pole, Paint blade, bool paddle)
    {
        var b = new BuildingKit(0, 0, 0);
        var (inner, outer) = paddle ? (0.20f, 0.20f) : (0.12f, 0.30f);
        b.Strut(new Vector3(0, 0, -inner), new Vector3(0, 0, outer), 0.020f, pole);
        b.M.Box(new Vector3(0, -0.028f, outer + 0.04f), new Vector3(0.014f, 0.056f, 0.12f), blade);
        return b.M.ToMesh(Materials.Ship);
    }

    private static ArrayMesh Haul()
    {
        var b = new BuildingKit(0, 0, 0);
        b.Basket(0, 0, 0.75f, S.Steel.On(Surface.Plain));
        return b.M.ToMesh(Materials.Ship);
    }
}

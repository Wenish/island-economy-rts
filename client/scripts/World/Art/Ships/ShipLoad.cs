using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Everything on a ship that changes during a match: goods on deck, mounted guns and soldiers (DD-126). One mesh per state,
/// shared by all ships of the type. Surface 1 = owner's colour (tunics).</summary>
public static class ShipLoad
{
    /// <summary>What a ship shows: filled cargo places, guns run out and soldiers on deck.</summary>
    public readonly record struct Shown(int Cargo, int Guns, int Troops)
    {
        /// <summary>Filled places for a hold of which <paramref name="share"/> (0 to 1) is in use; any goods show at least one.</summary>
        public static Shown Of(ShipModels.Model model, float share, int guns, int troops) => new(
            share <= 0f ? 0 : Math.Clamp(Mathf.RoundToInt(share * model.Cargo.Count), 1, model.Cargo.Count),
            Math.Clamp(guns, 0, model.Guns.Count * 2), Math.Clamp(troops, 0, model.Troops.Count));
    }

    /// <summary>How far a gun barrel sticks out of the hull.</summary>
    public const float Barrel = 0.16f;

    private static readonly Dictionary<(ShipModels.Model, Shown), ArrayMesh?> Cache = [];

    /// <summary>Gun <paramref name="i"/> in the order of mounting: starboard and port in turns, from the middle outwards.</summary>
    public static (Vector3 At, Vector3 Out) Gun(ShipModels.Model model, int i)
    {
        var (at, dir) = model.Guns[i / 2];
        return i % 2 == 0 ? (at, dir) : (at with { Z = -at.Z }, dir with { Z = -dir.Z });
    }

    public static ArrayMesh? Get(ShipModels.Model model, Shown shown)
    {
        if (shown == default) return null;
        if (Cache.TryGetValue((model, shown), out var mesh)) return mesh;
        var b = new BuildingKit(0, 0, 0);
        for (var i = 0; i < shown.Cargo; i++) Goods(b, model.Cargo[i]);
        for (var i = 0; i < shown.Guns; i++)
        {
            var (at, dir) = Gun(model, i);
            b.At(at, Mathf.Atan2(dir.X, dir.Z), () => RunOut(b));
        }
        for (var i = 0; i < shown.Troops; i++) Soldier(b, model.Troops[i], i);
        mesh = b.M.ToMesh(Materials.Ship);
        b.A.CommitTo(mesh, Materials.ForShip("#ffffff"));
        return Cache[(model, shown)] = mesh;
    }

    /// <summary>Open port with its lid up and a short dark barrel, looking along local +Z.</summary>
    private static void RunOut(BuildingKit b)
    {
        b.M.Box(new Vector3(0, -0.040f, 0.012f), new Vector3(0.082f, 0.080f, 0.036f), S.Char.On(Surface.Plain));
        b.M.Box(new Vector3(0, 0.048f, 0.034f), new Vector3(0.092f, 0.018f, 0.050f), S.GunStrake.Darkened(0.10f));
        b.M.Placed(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f - 0.05f), new Vector3(0, 0, 0.01f)), () =>
        {
            b.M.Cylinder(Vector3.Zero, 0.042f, Barrel, S.Iron, 7, 0.034f, S.Char.On(Surface.Plain));
            b.M.Cylinder(new Vector3(0, Barrel - 0.030f, 0), 0.043f, 0.030f, S.Iron.Lightened(0.12f), 7, -1f, S.Char.On(Surface.Plain));
        });
    }

    /// <summary>Pikeman on deck, looking at the bow. Smaller than soldiers on land, otherwise the ship would look like a boat.</summary>
    private static void Soldier(BuildingKit b, Vector3 at, int i) => b.At(at, i % 3 * 0.25f - 0.25f, () =>
    {
        foreach (var s in new[] { -1f, 1f }) b.M.Box(new Vector3(0, 0, s * 0.026f), new Vector3(0.040f, 0.090f, 0.036f), S.Trousers);
        b.A.TaperedBox(new Vector3(0, 0.080f, 0), new Vector2(0.080f, 0.125f), new Vector2(0.070f, 0.110f), 0.120f, S.Cloth);
        b.M.Lump(new Vector3(0.006f, 0.232f, 0), new Vector3(0.042f, 0.044f, 0.042f), S.Skin, 0, 0f);
        b.M.Cylinder(new Vector3(0, 0.240f, 0), 0.062f, 0.012f, S.Steel, 7);
        b.M.Cylinder(new Vector3(0, 0.250f, 0), 0.045f, 0.045f, S.Steel, 6, 0.012f);
        if (i % 2 == 1) return;
        b.M.Box(new Vector3(0.035f, 0.01f, 0.080f), new Vector3(0.022f, 0.42f, 0.022f), S.WoodLight.On(Surface.Plain));
        b.M.Pyramid(new Vector3(0.035f, 0.43f, 0.080f), 0.040f, 0.030f, 0.070f, S.Steel);
    });

    private static void Goods(BuildingKit b, CargoPlace place) => b.At(place.At, place.Yaw, () =>
    {
        var s = place.Size;
        switch (place.Kind)
        {
            case CargoKind.Crate:
                b.Crate(0, 0, 0.17f * s);
                b.Crate(-0.165f * s, 0.02f, 0.13f * s, 0.5f);
                break;
            case CargoKind.Barrel:
                b.Barrel(0, 0, 0.92f * s);
                b.Barrel(-0.155f * s, 0.01f, 0.86f * s);
                break;
            case CargoKind.Sack:
                b.Sack(0, 0, 1.0f * s, S.PatchCanvas.Lightened(0.15f));
                b.Sack(-0.13f * s, 0.02f, 0.9f * s);
                b.Sack(-0.06f * s, 0.01f, 0.8f * s, S.PatchCanvas, 0.10f * s);
                break;
            case CargoKind.Bale:
                b.M.Box(Vector3.Zero, new Vector3(0.24f, 0.15f, 0.17f) * s, S.PatchCanvas.Lightened(0.20f));
                foreach (var x in new[] { -0.06f, 0.06f }) b.M.Box(new Vector3(x * s, 0, 0), new Vector3(0.022f, 0.158f * s, 0.178f * s), S.Rope.Darkened(0.20f));
                break;
            case CargoKind.Logs:
                b.Logs(0, 0, 0.34f * s, 2, 0f, 0.036f * s);
                break;
            default: // goods lashed down below canvas
                b.M.TaperedBox(Vector3.Zero, new Vector2(0.32f, 0.22f) * s, new Vector2(0.23f, 0.14f) * s, 0.16f * s, S.PatchCanvas.Darkened(0.05f));
                foreach (var x in new[] { -0.07f, 0.07f }) b.M.TaperedBox(new Vector3(x * s, 0, 0), new Vector2(0.022f, 0.236f * s), new Vector2(0.022f, 0.156f * s), 0.168f * s, S.Rope.Darkened(0.20f));
                break;
        }
    });
}

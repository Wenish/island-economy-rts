using Godot;
using S = IslandEconomyRTS.Client.World.ArtStyle;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ship models by content visual id. Every type is a design of its own on the parts of <see cref="ShipKit"/> (DD-126, guide:
/// <c>docs/art-direction/ships.md</c>). Bow = +X, waterline y = 0, lengths in tiles. Surface 1 = owner's colour.</summary>
public static partial class ShipModels
{
    /// <summary>A ship and the places on it.</summary>
    /// <param name="MastTop">Top of the main mast; extra flags hang there.</param>
    /// <param name="Length">Length of the hull without the bowsprit.</param>
    /// <param name="Lantern">Stern lantern, it shines at night.</param>
    /// <param name="Weight">How calmly the ship moves: 1 = small trader, more = slower and less.</param>
    /// <param name="Guns">Starboard gun places (muzzle, outward direction), mirrored to port; filled in this order.</param>
    /// <param name="Pirate">Dark sails and red pennants of its own, needs no extra skull flag.</param>
    public sealed record Model(ArrayMesh Mesh, Vector3 MastTop, float Length, Vector3 Lantern)
    {
        public float Beam { get; init; } = 0.7f;
        public float Height { get; init; } = 1.6f;
        public float Weight { get; init; } = 1f;
        public bool Pirate { get; init; }
        public IReadOnlyList<(Vector3 At, Vector3 Out)> Guns { get; init; } = [];
        public IReadOnlyList<CargoPlace> Cargo { get; init; } = [];
        public IReadOnlyList<Vector3> Troops { get; init; } = [];
        public int Triangles { get; init; }
    }

    private static readonly Dictionary<string, Model> Cache = new(StringComparer.Ordinal);

    public static Model Get(string visualId)
    {
        if (Cache.TryGetValue(visualId, out var model)) return model;
        ShipKit? kit = visualId switch
        {
            "ship_small_trading" => SmallTrader(),
            "ship_large_warship" => LargeWarship(),
            "ship_pirate" => PirateShip(),
            "ship_large_trading" => LargeTrader(),
            "ship_small_warship" => SmallWarship(),
            "ship_troop_transport" => TroopTransport(),
            "ship_pirate_settler" => PirateSettler(),
            _ => null,
        };
        if (kit is null)
        {
            var old = OldShipModels.Get(visualId);
            return Cache[visualId] = new Model(old.Mesh, old.MastTop, old.Length, old.Lantern);
        }
        var mesh = kit.M.ToMesh(Materials.Ship);
        kit.A.CommitTo(mesh, Materials.ForShip("#ffffff"));
        return Cache[visualId] = new Model(mesh, kit.MastTop, kit.Hull.Length, kit.Lantern)
        {
            Beam = kit.Hull.Beam, Height = kit.MastTop.Y, Weight = kit.Weight, Pirate = kit.Pirate,
            Guns = kit.Guns, Cargo = kit.Cargo, Troops = kit.Troops,
            Triangles = Enumerable.Range(0, mesh.GetSurfaceCount()).Sum(i => (int)mesh.SurfaceGetArrayLen(i)) / 3,
        };
    }

    /// <summary>Owner's colour on wood: white in the accent mesh, a bit darker so that the strake is quieter than the sails.</summary>
    private static readonly Paint OwnerWood = new(new Color(0.86f, 0.86f, 0.86f), Surface.Wood);
}

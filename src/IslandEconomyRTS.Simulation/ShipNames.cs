using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Simulation;

/// <summary>DD-146. Each role has a distinct vocabulary, even when two roles share a hull.</summary>
internal static class ShipNames
{
    private sealed record Pool(string[] First, string[] Last, params string[] Specials)
    {
        private int Combinations => First.Length * Last.Length;
        public int Count => Combinations + Specials.Length;
        public string NameAt(int index) => index < Combinations
            ? $"{First[index / Last.Length]} {Last[index % Last.Length]}"
            : Specials[index - Combinations];
    }

    private static readonly Pool Merchant = new(
        ["Golden", "Silver", "Amber", "Ivory", "Scarlet", "White", "Azure", "Gilded", "Emerald", "Velvet", "Eastern", "Venetian"],
        ["Rose", "Crown", "Lily", "Pearl", "Swan", "Hind", "Dove", "Star", "Tulip", "Bell", "Lion", "Fleece"]);
    private static readonly Pool War = new(
        ["Royal", "Sovereign", "Valiant", "Noble", "Imperial", "Gallant", "Mighty", "Victorious", "Resolute", "Fearless", "Proud", "Bold"],
        ["Eagle", "Griffin", "Dragon", "Falcon", "Champion", "Bulwark", "Defender", "Vanguard", "Phoenix", "Leopard", "Guardian", "Knight"]);
    private static readonly Pool Transport = new(
        ["Stout", "Steady", "Faithful", "Sturdy", "Trusty", "Loyal", "Patient", "Constant", "Worthy", "Good", "Strong", "True"],
        ["Ox", "Bear", "Mare", "Hound", "Heart", "Companion", "Servant", "Pilgrim", "Shepherd", "Porter", "Giant", "Stallion"]);
    private static readonly Pool FreeTrader = new(
        ["Merry", "Lucky", "Wandering", "Jolly", "Happy", "Swift", "Restless", "Gentle", "Lively", "Daring", "Flying", "Carefree"],
        ["Gull", "Swallow", "Dolphin", "Lark", "Sparrow", "Otter", "Petrel", "Minnow", "Martin", "Albatross", "Kingfisher", "Cormorant"]);
    private static readonly Pool Pirate = new(
        ["Black", "Bloody", "Crimson", "Wicked", "Savage", "Cursed", "Silent", "Merciless", "Dread", "Red", "Hollow", "Grim"],
        ["Raven", "Viper", "Skull", "Dagger", "Shark", "Corsair", "Serpent", "Wolf", "Widow", "Spectre", "Scorpion", "Cutlass"],
        "Black Pearl");

    public static string Generate(GameState state, ShipState ship)
    {
        var pool = ship.DefId switch
        {
            "pirate_ship" or "pirate_settler_ship" => Pirate,
            _ when SimConstants.IsPirate(ship.OwnerId) => Pirate,
            _ when ship.OwnerId == SimConstants.NoPlayer => FreeTrader,
            "small_warship" or "large_warship" => War,
            "troop_transport" => Transport,
            _ => Merchant
        };

        // Local stream keeps names independent of combat, trade and other gameplay draws.
        var random = new SimRandom(state.Match.Seed, stream: (ulong)ship.Id);
        var count = pool.Count;
        var start = random.Next(count);
        var taken = state.Ships.Values.Where(s => s.Id != ship.Id)
            .Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < count; i++)
        {
            var name = pool.NameAt((start + i) % count);
            if (!taken.Contains(name)) return name;
        }
        // An exhausted pool can repeat a name, but never adds a number.
        return pool.NameAt(start);
    }
}

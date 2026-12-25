using System.Globalization;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Ship scenes of the art lab (DD-126), on open sea around <c>38,38</c>. <c>--art-lab=ships</c> shows all types in a comparison
/// formation. Options after a colon, separated by commas: ids of ships (only these), "turned" (one row per direction), "loads" (deck
/// empty, partly loaded, full), "full" (everything aboard), "silhouette" (dark outlines), "harbour" (at the quays of the coast scene,
/// see its positions), "fleet50" (that many ships, also with <c>--bench</c>), "red" (another owner), "battle"
/// (<see cref="BattleShots"/>, with <c>--ship-shots=&lt;dir&gt;</c>).</summary>
public static partial class ArtLab
{
    /// <summary>Bow to the lower left of the default view, like on the concept sheet.</summary>
    private const double SheetHeading = 1.95;

    private static readonly string[][] ShipRows =
    [
        ["small_trading_ship", "large_trading_ship"],
        ["small_warship", "large_warship"],
        ["troop_transport", "pirate_ship", "pirate_settler_ship"],
    ];

    private static bool IsShips(string mode) => mode == "ships" || mode.StartsWith("ships:", StringComparison.Ordinal);

    private static string[] SeaMap()
    {
        var rows = new string[SheetSize];
        for (var y = 0; y < SheetSize; y++)
            rows[y] = string.Concat(Enumerable.Range(0, SheetSize).Select(x => x is >= 2 and <= 7 && y is >= 2 and <= 7 ? (x is 2 or 7 || y is 2 or 7 ? '.' : 'g') : x < 10 && y < 10 ? ':' : '~'));
        return rows;
    }

    private static void FillShips(GameSimulation sim, int player, string[] options)
    {
        foreach (var ship in sim.State.Ships.Values.ToList()) (ship.X, ship.Y) = (1.5, SheetSize - 2);
        if (options.Contains("red")) sim.State.Players[player].Color = "#c23b2e";
        ShipFigure.Silhouette = options.Contains("silhouette");
        var full = options.Contains("full");
        var picked = options.Where(o => sim.Content.FindShip(o) is not null).ToArray();
        var ids = picked.Length > 0 ? picked : ShipRows.SelectMany(r => r).ToArray();

        if (options.Contains("harbour"))
        {
            // Berths of the coast scene: in front of the four trading posts and the shipyards, then on the roads.
            (string Id, double X, double Y, double R)[] berths =
            [
                ("small_trading_ship", 14.5, 34.5, 0), ("large_trading_ship", 34.5, 14.5, 1.571), ("small_warship", 14.5, 5.5, 3.142), ("troop_transport", 5.5, 14.5, 4.712),
                ("large_warship", 21, 4.0, 0), ("pirate_ship", 20.5, 35.0, 0.1), ("pirate_settler_ship", 26, 37, 0.4),
            ];
            foreach (var (id, x, y, r) in berths) Lab(id, x, y, r, 2);
            return;
        }
        if (options.Contains("battle"))
        {
            Lab("large_warship", 35.0, 39.5, -0.6, 2);
            Lab("small_warship", 40.5, 34.5, -0.9, 2);
            Lab("pirate_ship", 38.6, 41.6, 2.4, 2);
            Lab("pirate_settler_ship", 42.4, 38.0, 0.8, 2);
            foreach (var ship in sim.State.Ships.Values)
                if (ship.OwnerId < 0) ship.Health = 30;
            return;
        }
        if (options.FirstOrDefault(o => o.StartsWith("fleet", StringComparison.Ordinal)) is { } fleet)
        {
            var count = int.Parse(fleet["fleet".Length..], CultureInfo.InvariantCulture);
            var columns = (int)Math.Ceiling(Math.Sqrt(count));
            for (var i = 0; i < count; i++)
            {
                var (x, y) = OnSheet((i % columns - (columns - 1) / 2d) * 4.3, (i / columns - (columns - 1) / 2d) * 3.9);
                Lab(ids[i % ids.Length], x, y, SheetHeading + i % 5 * 0.3, i % 3);
            }
            return;
        }
        if (options.Contains("turned") || options.Contains("loads"))
        {
            var loads = options.Contains("loads");
            var lines = loads ? 3 : 4;
            for (var line = 0; line < lines; line++)
            for (var i = 0; i < ids.Length; i++)
            {
                var (x, y) = OnSheet((i - (ids.Length - 1) / 2d) * 4.4, (line - (lines - 1) / 2d) * 4.4);
                Lab(ids[i], x, y, loads ? SheetHeading : Math.PI / 4 + line * Math.PI / 2 + 0.35, loads ? line : full ? 2 : 0);
            }
            return;
        }
        if (picked.Length > 0)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                var (x, y) = OnSheet((i - (ids.Length - 1) / 2d) * 4.4, 0);
                Lab(ids[i], x, y, SheetHeading, full ? 2 : 0);
            }
            return;
        }
        for (var row = 0; row < ShipRows.Length; row++)
        for (var i = 0; i < ShipRows[row].Length; i++)
        {
            var (x, y) = OnSheet((i - (ShipRows[row].Length - 1) / 2d) * 5.0, (row - 1) * 4.6);
            Lab(ShipRows[row][i], x, y, SheetHeading, full ? 2 : 0);
        }

        // Load: 0 = empty, 1 = half, 2 = everything the ship can carry.
        void Lab(string id, double x, double y, double heading, int load)
        {
            var def = sim.Content.FindShip(id)!;
            var owner = player;
            if (def.FactionOnly == "pirates") owner = (sim.State.PirateCrews.FirstOrDefault() ?? Simulation.Systems.Pirates.PirateRules.AddCrew(sim.State, sim.Content)).Id;
            var ship = sim.SpawnLabShip(owner, id, x, y, heading);
            ship.Health = def.MaxHealth;
            ship.Cargo.Clear();
            for (var i = 0; i < def.CargoSlots; i++) ship.Cargo.Add(new CargoSlot());
            if (load == 0) return;
            for (var i = 0; i < Math.Max(1, def.CargoSlots * load / 2); i++) (ship.Cargo[i].Resource, ship.Cargo[i].Amount) = ("wood", def.SlotCapacity);
            ship.MountedCannons = def.MaxCannons * load / 2;
            if (def.UnitCapacity > 0) ship.EmbarkedUnitIds = Enumerable.Range(0, def.UnitCapacity * load / 2).Select(i => 900000 + i).ToList();
        }
    }

    /// <summary>Tile that is so far right of and below the middle of the sheet in the default view.</summary>
    private static (double X, double Y) OnSheet(double right, double down) =>
        (SheetSize / 2d + (right + down) * 0.7071, SheetSize / 2d + (down - right) * 0.7071);
}

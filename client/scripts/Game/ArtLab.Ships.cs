using System.Globalization;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Ship scenes of the art lab (DD-126), on open sea around <c>38,38</c>. <c>--art-lab=ships</c> shows all types in a comparison
/// formation. Options after a colon, separated by commas: ids of ships (only these), "turned" (one row per direction), "loads" (deck
/// empty, partly loaded, full), "damaged" (one row each with 100, 70, 40 and 15 % health, DD-157), "full" (everything aboard), "silhouette" (dark outlines), "harbour" (at the quays of the coast scene,
/// see its positions), "fleet50" (that many ships, also with <c>--bench</c> and "damaged"), "red" (another owner), "battle"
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

        if (LaunchOptions.ArtLab == "impacts")
        {
            FillImpacts(sim, player);
            return;
        }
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
                Lab(ids[i % ids.Length], x, y, SheetHeading + i % 5 * 0.3, i % 3, options.Contains("damaged") ? HealthRows[i % HealthRows.Length] : 1.0);
            }
            return;
        }
        var damaged = options.Contains("damaged");
        if (damaged || options.Contains("turned") || options.Contains("loads"))
        {
            var loads = options.Contains("loads");
            var lines = loads ? 3 : 4;
            for (var line = 0; line < lines; line++)
            for (var i = 0; i < ids.Length; i++)
            {
                var (x, y) = OnSheet((i - (ids.Length - 1) / 2d) * 4.4, (line - (lines - 1) / 2d) * 4.4);
                Lab(ids[i], x, y, loads || damaged ? SheetHeading : Math.PI / 4 + line * Math.PI / 2 + 0.35, loads ? line : full ? 2 : 0, damaged ? HealthRows[line] : 1.0);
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
        void Lab(string id, double x, double y, double heading, int load, double health = 1.0)
        {
            var def = sim.Content.FindShip(id)!;
            var owner = player;
            if (def.FactionOnly == "pirates") owner = (sim.State.PirateCrews.FirstOrDefault() ?? Simulation.Systems.Pirates.PirateRules.AddCrew(sim.State, sim.Content)).Id;
            var ship = sim.SpawnLabShip(owner, id, x, y, heading);
            ship.Health = (int)(def.MaxHealth * health);
            ship.Cargo.Clear();
            for (var i = 0; i < def.CargoSlots; i++) ship.Cargo.Add(new CargoSlot());
            if (load == 0) return;
            for (var i = 0; i < Math.Max(1, def.CargoSlots * load / 2); i++) (ship.Cargo[i].Resource, ship.Cargo[i].Amount) = ("wood", def.SlotCapacity);
            ship.MountedCannons = def.MaxCannons * load / 2;
            if (def.UnitCapacity > 0) ship.EmbarkedUnitIds = Enumerable.Range(0, def.UnitCapacity * load / 2).Select(i => 900000 + i).ToList();
        }
    }

    private static readonly double[] HealthRows = [1.0, 0.70, 0.40, 0.15];

    private static readonly float[] ImpactAges = [0.05f, 0.15f, 0.35f, 0.65f, 1.0f];

    /// <summary>Land on the upper right of <see cref="SeaMap"/> cannot be hit, so the ground row lies on the small island.</summary>
    private static void FillImpacts(GameSimulation sim, int player)
    {
        for (var i = 0; i < ImpactAges.Length; i++)
        {
            var (x, y) = OnSheet((i - 2) * 3.4, -2);
            var ship = sim.SpawnLabShip(player, i % 2 == 0 ? "small_warship" : "large_trading_ship", x, y, SheetHeading - Math.PI);
            ship.Health = sim.Content.FindShip(ship.DefId)!.MaxHealth;
        }
    }

    /// <summary>Every kind of impact at five moments, older from left to right: ship, water, and on the island of the map ground,
    /// stone and wood.</summary>
    public static void ShowImpacts(ImpactRenderer impacts, TerrainHeights heights)
    {
        for (var i = 0; i < ImpactAges.Length; i++)
        {
            impacts.StartAge = ImpactAges[i];
            var (x, y) = OnSheet((i - 2) * 3.4, 1.2);
            impacts.Water(new Godot.Vector3((float)x, TerrainHeights.WaterLevel, (float)y));
            (x, y) = OnSheet((i - 2) * 3.4, -2);
            impacts.Ship(new Godot.Vector3((float)x + 0.25f, TerrainHeights.WaterLevel + 0.3f, (float)y + 0.25f), new Godot.Vector3(0.7f, 0.1f, 0.7f), new Godot.Color("#3a6fd0"));
            for (var row = 0; row < 3; row++)
            {
                var (gx, gy) = (4.9f + (i - 2) * 0.85f + (row - 1) * 1.1f, 4.9f - (i - 2) * 0.85f + (row - 1) * 1.1f);
                var at = new Godot.Vector3(gx, heights.MarkerHeight(gx, gy), gy);
                if (row == 0) impacts.Ground(at, Godot.Vector3.Right);
                else impacts.Building(at + Godot.Vector3.Up * 0.3f, new Godot.Vector3(0.6f, 0.4f, 0.6f).Normalized(), at.Y, row == 2);
            }
        }
        impacts.StartAge = 0f;
    }

    /// <summary>Tile that is so far right of and below the middle of the sheet in the default view.</summary>
    private static (double X, double Y) OnSheet(double right, double down) =>
        (SheetSize / 2d + (right + down) * 0.7071, SheetSize / 2d + (down - right) * 0.7071);
}

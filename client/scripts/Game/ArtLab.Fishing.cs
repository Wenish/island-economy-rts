using System.Globalization;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.World;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Ships that pass the fishing huts of the coast scene (DD-173): <c>--art-lab=fishing:34,pass=2</c> shows all huts 34 s into their
/// cycle and the ships 2 s before they are in front of the middle hut (negative = after it). The seconds before are played first, so the
/// boats are where they would be in a match.</summary>
public static partial class ArtLab
{
    public static void ShowGiveWay(GameSimulation sim, FishingBoats boats)
    {
        if (LaunchOptions.ArtLab!.Split(',', ':').FirstOrDefault(o => o.StartsWith("pass=", StringComparison.Ordinal)) is not { } option) return;
        const double speed = 2.5;
        const int before = 12 * SimConstants.TicksPerSecond;
        var left = double.Parse(option["pass=".Length..], CultureInfo.InvariantCulture);
        var player = sim.State.Players.Keys.First();
        (string Id, double X, double Y, double DirX, double DirY)[] fleet = [("large_trading_ship", 37.2, 20, 0, 1), ("small_warship", 20, 37.4, 1, 0), ("large_warship", 20, 1.6, -1, 0)];
        var ships = new List<(ShipState Ship, double X, double Y, double DirX, double DirY)>();
        foreach (var (id, x, y, dirX, dirY) in fleet)
        {
            var ship = new ShipState { Id = sim.State.AllocateEntityId(), DefId = id, OwnerId = player, Name = id, Rotation = Math.Atan2(dirY, dirX), Speed = speed, Health = sim.Content.GetShip(id).MaxHealth };
            sim.State.Ships[ship.Id] = ship;
            ships.Add((ship, x, y, dirX, dirY));
        }
        var huts = sim.State.Buildings.Values.Where(b => b.ProductionTicks > before).ToList();
        sim.State.Tick -= before;
        foreach (var b in huts) b.ProductionTicks -= before;
        for (var i = before; ; i--)
        {
            var way = -speed * (left + i / (double)SimConstants.TicksPerSecond);
            foreach (var (ship, x, y, dirX, dirY) in ships) (ship.X, ship.Y) = (x + way * dirX, y + way * dirY);
            boats.GiveWay.Step(sim);
            if (i == 0) break;
            sim.State.Tick++;
            foreach (var b in huts) b.ProductionTicks++;
        }
        Godot.GD.Print($"ART LAB: {boats.GiveWay.Busy} boats give way");
    }
}

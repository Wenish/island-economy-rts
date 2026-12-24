using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>Economy layout on west_isle around the Trading Post at (57,40) rot 3 (x 57..58, y 40..42, quay east):
/// main road column x=55, y 34..54, spur (56,41) to the Trading Post, spur (56..57,46) to the fisherman.
/// Left of the road (x 52..54): forester (53,35), marketplace (51,37), residences (53,40..50 step 2),
/// sheep farm (53,52). Right (x 56..57): chapel (56,36), residence (56,44), fisherman (58,46),
/// weaver (56,48), residences (56,50), (56,52).</summary>
internal static class Eco
{
    public static readonly TilePos Forester = new(53, 35);
    public static readonly TilePos Marketplace = new(51, 37);
    public static readonly TilePos[] LeftResidences = [new(53, 40), new(53, 42), new(53, 44), new(53, 46), new(53, 48), new(53, 50)];
    public static readonly TilePos[] RightResidences = [new(56, 44), new(56, 50), new(56, 38)]; // (56,52) would touch beach (DD-015)
    public static readonly TilePos SheepFarm = new(53, 52);
    public static readonly TilePos Chapel = new(56, 36);
    public static readonly TilePos Fisherman = new(58, 46);
    public static readonly TilePos Weaver = new(56, 48);

    public static List<TilePos> MainRoad()
    {
        var tiles = new List<TilePos>();
        for (var y = 34; y <= 54; y++) tiles.Add(new TilePos(55, y));
        tiles.Add(new TilePos(56, 41)); // touches the Trading Post's west edge (x=57)
        tiles.Add(new TilePos(56, 46));
        tiles.Add(new TilePos(57, 46));
        return tiles;
    }

    /// <summary>Founded settlement with the main road built (ExecuteNow, test setup). The Trading Post is at the highest
    /// tier with the whole starting cargo stored (<see cref="Sites.FoundedLargeStorage"/>), so stocks have headroom.</summary>
    public static GameSimulation WithRoads(ulong seed = 42)
    {
        var sim = Sites.FoundedLargeStorage(seed);
        Ok(sim, new PlaceRoadCommand(MainRoad()));
        return sim;
    }

    public static void Ok(GameSimulation sim, IGameCommand cmd, int player = 1)
    {
        var r = sim.ExecuteNow(player, cmd);
        Assert.True(r.Success, $"{cmd.GetType().Name}: {r}");
    }

    /// <summary>Places through the command and runs until it is completed.</summary>
    public static BuildingState Build(GameSimulation sim, string defId, TilePos origin)
    {
        Ok(sim, new PlaceBuildingCommand(defId, origin));
        var b = Sites.LastBuilding(sim);
        Sites.CompleteAll(sim);
        Assert.Equal(ConstructionState.Completed, b.Construction);
        return b;
    }

    /// <summary>Test-only shortcut: creates a completed building without costs/unlock checks.</summary>
    public static BuildingState Force(GameSimulation sim, string defId, TilePos origin, int player = 1, int rotation = 0)
    {
        var def = sim.Content.GetBuilding(defId);
        var settlement = Sites.Settlement(sim, player);
        var b = ConstructionRules.CreateBuilding(sim, def, player, settlement.Id, origin, rotation);
        if (b.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, b, def, emit: false);
        sim.Grid.UpdateConnectivityFlags();
        return b;
    }

    /// <summary>DD-121 test setup: while the result is not disposed, the player has enough residents of the highest tier
    /// for every unlock. They live in a building outside the grid, so the match itself does not change. Do not tick inside.</summary>
    public static IDisposable Unlocks(GameSimulation sim, int player = 1)
    {
        const int id = int.MaxValue;
        var tier = sim.Content.Tiers.Where(t => t.FactionOnly is null).MaxBy(t => t.Order)!;
        sim.State.Buildings[id] = new BuildingState
        {
            Id = id, DefId = "aristocrat_residence", OwnerId = player, Construction = ConstructionState.Completed,
            Residence = new ResidenceState { TierId = tier.Id, Residents = 100_000 },
        };
        return new Cleanup(() => sim.State.Buildings.Remove(id));
    }

    private sealed class Cleanup(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    /// <summary>Plants fields of <paramref name="crop"/> as if its farm was unlocked (<see cref="Unlocks"/>).</summary>
    public static CommandResult PlantField(GameSimulation sim, IReadOnlyList<TilePos> tiles, string crop, int player = 1)
    {
        using var _ = Unlocks(sim, player);
        return sim.ExecuteNow(player, new PlantCommand(tiles, crop));
    }

    /// <summary>DD-011 test setup: plants fields of the farm's crop (or trees for a forester) on every plantable
    /// tile of its harvest area through <see cref="PlantCommand"/> and makes them ripe/grown right away.
    /// Returns the planted tiles.</summary>
    public static List<TilePos> PlantRipe(GameSimulation sim, BuildingState building, int max = int.MaxValue)
    {
        var def = sim.Content.GetBuilding(building.DefId);
        var harvest = def.Harvest!;
        var crop = harvest.Target == IslandEconomyRTS.Simulation.Content.HarvestTarget.Field ? harvest.Crop : null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, building.Rotation);
        var planted = new List<TilePos>();
        var check = new PlacementPreview();
        using var unlocks = Unlocks(sim, building.OwnerId);
        for (var y = building.Origin.Y - harvest.Radius; y < building.Origin.Y + h + harvest.Radius && planted.Count < max; y++)
        for (var x = building.Origin.X - harvest.Radius; x < building.Origin.X + w + harvest.Radius && planted.Count < max; x++)
        {
            var tile = new TilePos(x, y);
            if (!HarvestRules.InArea(sim, building.OwnerId, building.Origin, w, h, harvest.Radius, tile)) continue;
            if (!PlacementCheck.CheckPlanting(sim, building.OwnerId, [tile], crop, check) || check.ValidCount == 0) continue;
            Ok(sim, new PlantCommand([tile], crop), building.OwnerId);
            planted.Add(tile);
        }
        foreach (var tile in planted) sim.Grid.VegetationAt(tile)!.ReadyTick = sim.State.Tick;
        return planted;
    }

    public static int Inv(GameSimulation sim, string res) => Sites.Settlement(sim).GetAmount(res);

    /// <summary>All units of a good owned by the settlement: inventory + building storages + cart and carrier cargo.</summary>
    public static int Total(GameSimulation sim, string res)
    {
        var s = Sites.Settlement(sim);
        var total = s.GetAmount(res);
        foreach (var b in sim.State.Buildings.Values)
        {
            if (b.SettlementId != s.Id) continue;
            total += b.InputStorage.GetOrDefault(res) + b.OutputStorage.GetOrDefault(res);
            if (b.CarrierReturning && b.CarrierResource == res) total += b.CarrierAmount;
        }
        foreach (var c in sim.State.Carts.Values)
            if (c.SettlementId == s.Id && c.CargoResource == res) total += c.CargoAmount;
        return total;
    }

    public static void RunSeconds(GameSimulation sim, double seconds) => sim.RunTicks(SimTime.SecondsToTicks(seconds));

    /// <summary>Runs until no cart is busy (bounded).</summary>
    public static void RunUntilCartsIdle(GameSimulation sim, int maxTicks = 4000)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (sim.State.Carts.Values.All(c => c.Activity == CartActivity.Idle) && sim.State.TransportJobs.Count == 0) return;
            sim.Tick();
        }
        Assert.Fail("carts did not become idle");
    }

    public static void AssertNoReservations(GameSimulation sim)
    {
        var s = Sites.Settlement(sim);
        Assert.All(s.ReservedIn.Values, v => Assert.Equal(0, v));
        Assert.All(s.ReservedOut.Values, v => Assert.Equal(0, v));
        foreach (var b in sim.State.Buildings.Values)
        {
            Assert.All(b.IncomingReserved.Values, v => Assert.Equal(0, v));
            Assert.All(b.OutgoingReserved.Values, v => Assert.Equal(0, v));
        }
    }
}

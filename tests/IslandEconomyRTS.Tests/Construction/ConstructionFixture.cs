using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Tests.Construction;

/// <summary>Known sites on archipelago_01 (west_isle, player 1 ship spawns at (64,42)).</summary>
internal static class Sites
{
    /// <summary>Trading Post 3×2 turned to 2×3 at x 57..58, y 40..42, quay facing east (DD-021); x=58 is beach next to
    /// water at x=59.</summary>
    public static readonly TilePos TradingPost = new(57, 40);
    /// <summary>Rotation of <see cref="TradingPost"/>: front +X.</summary>
    public const int TradingPostRotation = 3;
    /// <summary>Grass, inside the Trading Post territory.</summary>
    public static readonly TilePos Residence = new(50, 41);
    /// <summary>Forest 2×2 (x 44..45, y 40..41), inside territory.</summary>
    public static readonly TilePos ForestSite = new(44, 40);
    /// <summary>Rock tile on west_isle.</summary>
    public static readonly TilePos Rock = new(43, 36);
    /// <summary>Coastal tile at (58,46).</summary>
    public static readonly TilePos CoastalSite = new(58, 46);
    /// <summary>Inland grass 2×2, no forest within 4 tiles.</summary>
    public static readonly TilePos InlandGrass = new(50, 48);
    /// <summary>Second founding site on west_isle's south coast (x 46..48, y 62..63, quay facing south), outside P1
    /// territory.</summary>
    public static readonly TilePos SouthTradingPost = new(46, 62);
    /// <summary>Rotation of <see cref="SouthTradingPost"/>: front +Y.</summary>
    public const int SouthTradingPostRotation = 0;

    public static GameSimulation NewSim(ulong seed = 42) => TestUtil.NewQuickPlay(seed);

    public static ShipState Ship(GameSimulation sim, int playerId) => sim.State.Ships.Values.First(s => s.OwnerId == playerId);

    /// <summary>Quick Play with player 1's settlement founded at <see cref="TradingPost"/>.</summary>
    public static GameSimulation Founded(ulong seed = 42)
    {
        var sim = NewSim(seed);
        var r = sim.ExecuteNow(1, new FoundSettlementCommand(Ship(sim, 1).Id, TradingPost, TradingPostRotation));
        Assert.True(r.Success, r.ToString());
        return sim;
    }

    /// <summary>DD-034 test setup: sets the Trading Post tier directly (no cost, no unlock) and recomputes the capacity.</summary>
    public static void SetTradingPostTier(GameSimulation sim, SettlementState s, int tier)
    {
        s.TradingPostTier = tier;
        ConstructionRules.RecomputeCapacity(sim, s);
    }

    /// <summary>Test setup for a large stock: raises the Trading Post to the highest tier (capacity 100) and moves the
    /// founding ship's remaining cargo into the inventory (the pre-DD-034 founding result: 74 wood, 27 tools, 20 food).</summary>
    public static void ToLargeStorage(GameSimulation sim, SettlementState s, ShipState ship)
    {
        SetTradingPostTier(sim, s, sim.Content.Balance.TradingPostTiers.Count);
        foreach (var slot in ship.Cargo)
        {
            if (slot.Resource is null || slot.Amount <= 0) continue;
            slot.Amount -= ConstructionRules.AddToInventory(s, slot.Resource, slot.Amount);
            if (slot.Amount == 0) slot.Resource = null;
        }
    }

    /// <summary><see cref="Founded"/> followed by <see cref="ToLargeStorage"/>.</summary>
    public static GameSimulation FoundedLargeStorage(ulong seed = 42)
    {
        var sim = Founded(seed);
        ToLargeStorage(sim, Settlement(sim), Ship(sim, 1));
        return sim;
    }

    public static SettlementState Settlement(GameSimulation sim, int playerId = 1) =>
        sim.State.Settlements.Values.First(s => s.OwnerId == playerId);

    public static BuildingState LastBuilding(GameSimulation sim) => sim.State.Buildings.Values.Last();

    /// <summary>Runs until all buildings are completed (bounded).</summary>
    public static void CompleteAll(GameSimulation sim)
    {
        for (var i = 0; i < 2000 && sim.State.Buildings.Values.Any(b => b.Construction == ConstructionState.UnderConstruction); i++) sim.Tick();
        sim.Tick();
    }

    /// <summary>Gives the settlement residents of a tier by inserting completed dummy residence state into an
    /// existing residence (test setup only).</summary>
    public static void SetResidents(GameSimulation sim, BuildingState residence, int residents)
    {
        residence.Residence!.Residents = residents;
    }
}

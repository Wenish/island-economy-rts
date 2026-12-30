using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;
using Xunit;

namespace IslandEconomyRTS.Tests.Maritime;

public sealed class NavalCombatTests
{
    private static GameSimulation CreateTwoPlayerSim(int team1 = 0, int team2 = 0)
    {
        var content = ContentLoader.LoadEmbedded();
        var config = new MatchConfig
        {
            MapId = "archipelago_01",
            Seed = 42,
            Slots =
            [
                new PlayerSlotConfig { SlotIndex = 0, Kind = SlotKind.Human, Name = "P1", Team = team1 },
                new PlayerSlotConfig { SlotIndex = 1, Kind = SlotKind.Human, Name = "P2", Team = team2 },
            ],
        };
        return GameSimulation.CreateNew(content, config);
    }

    [Fact]
    public void Warships_AreDefinedAndBuildableInShipyards()
    {
        var content = ContentLoader.LoadEmbedded();
        var small = content.GetShip("small_warship");
        var large = content.GetShip("large_warship");
        Assert.Equal(8, small.MaxCannons);
        Assert.Equal(16, large.MaxCannons);
        Assert.Contains("small_warship", content.GetBuilding("small_shipyard").BuildableShips);
        Assert.Contains("large_warship", content.GetBuilding("large_shipyard").BuildableShips);
    }

    [Fact]
    public void MountAndUnmountCannons_ValidatesCapacityAndCargo()
    {
        var sim = CreateTwoPlayerSim();
        var shipDef = sim.Content.GetShip("small_warship");
        var ship = GameSimulation.CreateShip(sim.State, shipDef, 1, 5.5, 5.5, 0);
        MaritimeRules.AddCargo(ship, shipDef, NavalCombatSystem.CannonResourceId, 10);

        Assert.True(sim.ExecuteNow(1, new MountCannonsCommand(ship.Id, 6)).Success);
        Assert.Equal(6, ship.MountedCannons);
        Assert.Equal(4, ship.CargoAmount(NavalCombatSystem.CannonResourceId));

        // Exceeding MaxCannons (8) is rejected.
        Assert.False(sim.ExecuteNow(1, new MountCannonsCommand(ship.Id, 3)).Success);

        // Unmounting returns cannons to cargo.
        Assert.True(sim.ExecuteNow(1, new MountCannonsCommand(ship.Id, -2)).Success);
        Assert.Equal(4, ship.MountedCannons);
        Assert.Equal(6, ship.CargoAmount(NavalCombatSystem.CannonResourceId));

        // Unmounting more than mounted is rejected.
        Assert.False(sim.ExecuteNow(1, new MountCannonsCommand(ship.Id, -5)).Success);
    }

    private const string Cannons = NavalCombatSystem.CannonResourceId;

    /// <summary>Player 1's small trading ship (2 cannon places) docked at the own Trading Post, no cannons on board.</summary>
    private static (GameSimulation Sim, SettlementState S, ShipState Ship) DockedWithStock(int cannons)
    {
        var sim = Sites.FoundedLargeStorage();
        var s = Sites.Settlement(sim);
        var ship = Sites.Ship(sim, 1);
        Sea.Dock(sim, 1, ship, s.Id);
        s.Inventory[Cannons] = cannons;
        Assert.Equal(0, ship.CargoAmount(Cannons));
        Assert.Equal(0, ship.MountedCannons);
        return (sim, s, ship);
    }

    private static void AssertMountRejected(GameSimulation sim, int player, SettlementState s, ShipState ship, int delta)
    {
        var (stock, cargo, mounted) = (s.GetAmount(Cannons), ship.CargoAmount(Cannons), ship.MountedCannons);
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(player, new MountCannonsCommand(ship.Id, delta)).Reason);
        Assert.Equal((stock, cargo, mounted), (s.GetAmount(Cannons), ship.CargoAmount(Cannons), ship.MountedCannons));
    }

    [Fact]
    public void Mount_Docked_TakesCannonsFromIslandStock_AndSurvivesSaveLoad()
    {
        var (sim, s, ship) = DockedWithStock(5);
        Sea.Ok(sim, 1, new MountCannonsCommand(ship.Id, 2));
        Assert.Equal((2, 3, 0), (ship.MountedCannons, s.GetAmount(Cannons), ship.CargoAmount(Cannons)));

        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        var loadedShip = loaded.State.Ships[ship.Id];
        Assert.Equal((2, 3), (loadedShip.MountedCannons, loaded.State.Settlements[s.Id].GetAmount(Cannons)));

        // Unmounted cannons go into the holds and are mounted from there again before the store is touched.
        Sea.Ok(loaded, 1, new MountCannonsCommand(ship.Id, -1));
        Assert.Equal(1, loadedShip.CargoAmount(Cannons));
        Sea.Ok(loaded, 1, new MountCannonsCommand(ship.Id, 1));
        Assert.Equal((2, 3, 0), (loadedShip.MountedCannons, loaded.State.Settlements[s.Id].GetAmount(Cannons), loadedShip.CargoAmount(Cannons)));
    }

    [Fact]
    public void Mount_Docked_UsesCargoFirst_StockCoversTheRest()
    {
        var (sim, s, ship) = DockedWithStock(5);
        MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), Cannons, 1);
        Sea.Ok(sim, 1, new MountCannonsCommand(ship.Id, 2));
        Assert.Equal((2, 4, 0), (ship.MountedCannons, s.GetAmount(Cannons), ship.CargoAmount(Cannons)));
    }

    [Fact]
    public void Mount_Docked_WorksWithFullHolds()
    {
        var (sim, s, ship) = DockedWithStock(5);
        var def = sim.Content.GetShip(ship.DefId);
        MaritimeRules.AddCargo(ship, def, "wood", MaritimeRules.FreeCargoSpace(ship, def, "wood"));
        Assert.Equal(0, MaritimeRules.FreeCargoSpace(ship, def, Cannons));
        Sea.Ok(sim, 1, new MountCannonsCommand(ship.Id, 1));
        Assert.Equal((1, 4), (ship.MountedCannons, s.GetAmount(Cannons)));
    }

    [Fact]
    public void Mount_FromIslandStock_IsRejected_WhenReservedOrNotDocked()
    {
        var (sim, s, ship) = DockedWithStock(5);
        s.ReservedOut[Cannons] = 4;
        AssertMountRejected(sim, 1, s, ship, 2);
        s.ReservedOut[Cannons] = 5;
        AssertMountRejected(sim, 1, s, ship, 1);
        s.ReservedOut.Remove(Cannons);

        MaritimeRules.Undock(ship);
        AssertMountRejected(sim, 1, s, ship, 1);
    }

    [Fact]
    public void Mount_NeverTakesFromAnotherPlayersIsland()
    {
        var (sim, s, _) = DockedWithStock(5);
        DiplomacyRules.SetStatus(sim, 1, 2, DiplomaticStatus.TradeAgreement, 1);
        var dock = MaritimeRules.SettlementDockTile(sim, s)!.Value;
        var visitor = Sea.Spawn(sim, 2, dock.X + 0.5, dock.Y + 0.5);
        Sea.Dock(sim, 2, visitor, s.Id);
        AssertMountRejected(sim, 2, s, visitor, 1);
    }

    [Fact]
    public void BroadsideCombat_DamagesAndSinksHostileShip_AlliedTeamDoesNotFire()
    {
        var alliedSim = CreateTwoPlayerSim(team1: 1, team2: 1);
        var warshipDef = alliedSim.Content.GetShip("small_warship");
        var a1 = GameSimulation.CreateShip(alliedSim.State, warshipDef, 1, 5.5, 5.5, 0);
        var a2 = GameSimulation.CreateShip(alliedSim.State, warshipDef, 2, 8.5, 5.5, 0);
        a1.MountedCannons = 8;
        alliedSim.RunTicks(40);
        Assert.Equal(warshipDef.MaxHealth, a2.Health);

        var hostileSim = CreateTwoPlayerSim(team1: 1, team2: 2);
        Assert.True(hostileSim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        var h1 = GameSimulation.CreateShip(hostileSim.State, warshipDef, 1, 5.5, 5.5, 0);
        var h2 = GameSimulation.CreateShip(hostileSim.State, hostileSim.Content.GetShip("small_trading_ship"), 2, 8.5, 5.5, 0);
        h1.MountedCannons = 8; // 8 * 4 = 32 damage per broadside

        hostileSim.Tick();
        Assert.Equal(100, h2.Health); // the balls are in the air
        Sea.RunUntil(hostileSim, () => hostileSim.State.Cannonballs.Count == 0, 40);
        Assert.Equal(100 - 32, h2.Health);
        Assert.True(h1.AttackCooldownTicks > 0);

        // Run until h2 sinks (4 broadsides * 3s = 12s -> 240 ticks).
        for (var i = 0; i < 260 && hostileSim.State.Ships.ContainsKey(h2.Id); i++) hostileSim.Tick();
        Assert.False(hostileSim.State.Ships.ContainsKey(h2.Id));
        Assert.Contains(hostileSim.PendingEvents, e => e.Type == SimEventType.ShipDestroyed && e.EntityId == h2.Id);
    }

    [Fact]
    public void SaveLoad_PreservesMountedCannonsAndCombatState()
    {
        var sim = CreateTwoPlayerSim(team1: 1, team2: 2);
        Assert.True(sim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        var warshipDef = sim.Content.GetShip("small_warship");
        var s1 = GameSimulation.CreateShip(sim.State, warshipDef, 1, 5.5, 5.5, 0);
        var s2 = GameSimulation.CreateShip(sim.State, warshipDef, 2, 9.5, 5.5, 0);
        s1.MountedCannons = 5;
        Assert.True(sim.ExecuteNow(1, new AttackShipCommand([s1.Id], s2.Id)).Success);
        sim.Tick();

        var bytes = SaveGameSerializer.SerializeState(sim.State);
        var loaded = GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(bytes));
        var loadedShip = loaded.State.Ships[s1.Id];
        Assert.Equal(5, loadedShip.MountedCannons);
        Assert.Equal(s2.Id, loadedShip.AttackTargetShipId);
        Assert.Equal(s1.AttackCooldownTicks, loadedShip.AttackCooldownTicks);
    }

    private static GameSimulation CreateHumanVsAiSim(int humanTeam = 1, int aiTeam = 2)
    {
        var content = ContentLoader.LoadEmbedded();
        var config = new MatchConfig
        {
            MapId = "archipelago_01",
            Seed = 42,
            DisastersEnabled = false,
            Slots =
            [
                new PlayerSlotConfig { SlotIndex = 0, Kind = SlotKind.Human, Name = "P1", Team = humanTeam },
                new PlayerSlotConfig { SlotIndex = 1, Kind = SlotKind.Ai, Name = "AI", Team = aiTeam, AiDifficultyId = "medium" },
            ],
        };
        var sim = GameSimulation.CreateNew(content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    [Fact]
    public void AiPlayers_AreHostileUnlessAllied_NeutralShipsNever()
    {
        var sim = CreateHumanVsAiSim();
        Assert.False(NavalCombatSystem.AreHostile(sim, 1, 2)); // DD-068: starts at Peace
        Assert.True(sim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        Assert.True(NavalCombatSystem.AreHostile(sim, 1, 2));
        Assert.True(NavalCombatSystem.AreHostile(sim, 2, 1));
        Assert.False(NavalCombatSystem.AreHostile(sim, 1, 0));
        Assert.False(NavalCombatSystem.AreHostile(sim, 2, 0));
        Assert.False(NavalCombatSystem.AreHostile(CreateHumanVsAiSim(humanTeam: 3, aiTeam: 3), 1, 2));
    }

    [Fact]
    public void HumanWarship_SinksAiShip_ArmedAiShipFiresBack()
    {
        var sim = CreateHumanVsAiSim();
        Assert.True(sim.ExecuteNow(1, new DeclareWarCommand(2)).Success);
        var warshipDef = sim.Content.GetShip("small_warship");
        var human = GameSimulation.CreateShip(sim.State, warshipDef, 1, 5.5, 5.5, 0);
        var ai = GameSimulation.CreateShip(sim.State, sim.Content.GetShip("small_trading_ship"), 2, 8.5, 5.5, 0);
        human.MountedCannons = 8;
        ai.MountedCannons = 2;

        Sea.FireAndLand(sim);
        Assert.True(ai.Health < sim.Content.GetShip("small_trading_ship").MaxHealth);
        Assert.True(human.Health < warshipDef.MaxHealth);

        for (var i = 0; i < 400 && sim.State.Ships.ContainsKey(ai.Id); i++) sim.Tick();
        Assert.False(sim.State.Ships.ContainsKey(ai.Id));
        Assert.True(sim.State.Ships.ContainsKey(human.Id));
    }
}

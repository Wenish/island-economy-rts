using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Maritime;

/// <summary>DD-069: player watchtower, towers firing at hostile ships, ships bombarding buildings, repairs.</summary>
public class BuildingCombatTests
{
    private static readonly TilePos TowerOrigin = new(56, 45);

    /// <summary>Player 1's founded settlement with a completed watchtower at (56,45) (test setup, no placement rules),
    /// AI paused, plenty of coins and bricks.</summary>
    private static (GameSimulation Sim, BuildingState Tower, SettlementState S) WithTower(bool war = true)
    {
        var sim = Sites.FoundedLargeStorage();
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        foreach (var id in sim.State.Ships.Values.Where(x => x.OwnerId > 0).Select(x => x.Id).ToList()) sim.State.Ships.Remove(id);
        var s = Sites.Settlement(sim);
        var def = sim.Content.GetBuilding("watchtower");
        var tower = ConstructionRules.CreateBuilding(sim, def, 1, s.Id, TowerOrigin, 0);
        ConstructionRules.OnCompleted(sim, tower, def);
        sim.State.Players[1].Treasury = 100_000;
        s.Inventory["bricks"] = 100;
        if (war) Sea.Ok(sim, 1, new DeclareWarCommand(2));
        return (sim, tower, s);
    }

    private static ShipState Warship(GameSimulation sim, int owner, string defId, double x, double y)
    {
        var def = sim.Content.GetShip(defId);
        var ship = GameSimulation.CreateShip(sim.State, def, owner, x, y, 0);
        ship.MountedCannons = def.MaxCannons;
        return ship;
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    [Fact]
    public void Watchtower_content_matches_the_spec()
    {
        var def = TestUtil.Content.GetBuilding("watchtower");
        Assert.Equal((2, 2), (def.Footprint.Width, def.Footprint.Height));
        Assert.False(def.RequiresCoast); // DD-076: inland too
        Assert.True(def.Placeable);
        Assert.Equal(600, def.BuildCost.Coins);
        Assert.Equal([("wood", 8), ("bricks", 12), ("tools", 4), ("cannons", 2)], def.BuildCost.Goods.Select(g => (g.Resource, g.Amount)));
        Assert.Equal(("settlers", 100), (def.Unlock!.TierId, def.Unlock.MinResidents));
        var d = def.Defense!;
        Assert.Equal(300, d.MaxHealth);
        Assert.Equal(9, d.Range);
        Assert.True(d.CanFire);
        Assert.Equal(["bricks"], d.RepairCost!.Goods.Select(g => g.Resource));
        Assert.Null(TestUtil.Content.GetBuilding("harbour_office").Defense);
    }

    [Fact]
    public void Tower_fires_at_hostile_ships_in_range_only_and_sinks_them()
    {
        var (sim, tower, _) = WithTower();
        var damage = sim.Content.GetBuilding("watchtower").Defense!.Damage;
        var near = Sea.Spawn(sim, 2, 60.5, 46.5);
        var far = Sea.Spawn(sim, 2, 70.5, 46.5);
        var own = Sea.Spawn(sim, 1, 59.5, 46.5);
        Sea.FireAndLand(sim);
        Assert.Equal(100 - damage, near.Health);
        Assert.Equal(100, far.Health);
        Assert.Equal(100, own.Health);
        Assert.True(tower.AttackCooldownTicks > 0);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingFired && e.EntityId == tower.Id && e.Value == near.Id);

        Assert.True(Sea.RunUntil(sim, () => !sim.State.Ships.ContainsKey(near.Id), 600));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.ShipDestroyed && e.EntityId == near.Id && e.Value == tower.Id);
        Assert.True(sim.State.Ships.ContainsKey(far.Id));
    }

    [Fact]
    public void Tower_does_not_fire_at_peace()
    {
        var (sim, _, _) = WithTower(war: false);
        var ship = Sea.Spawn(sim, 2, 60.5, 46.5);
        sim.RunTicks(100);
        Assert.Equal(100, ship.Health);
    }

    [Fact]
    public void Disabled_tower_does_not_fire()
    {
        var (sim, tower, _) = WithTower();
        tower.Enabled = false;
        var ship = Sea.Spawn(sim, 2, 60.5, 46.5);
        sim.RunTicks(10);
        Assert.Equal(100, ship.Health);
    }

    [Fact]
    public void Warships_auto_target_and_destroy_a_hostile_tower_which_becomes_a_ruin()
    {
        var (sim, tower, _) = WithTower();
        var attacker = Warship(sim, 2, "large_warship", 61.5, 46.5);
        Sea.FireAndLand(sim);
        Assert.True(tower.Damage > 0);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingAttacked && e.EntityId == tower.Id && e.Value == attacker.Id);

        Assert.True(Sea.RunUntil(sim, () => tower.IsRuin, 1200));
        Assert.Equal(ProductionStatus.Ruin, tower.Status);
        Assert.Equal(0, tower.Damage);
        Assert.True(sim.State.Buildings.ContainsKey(tower.Id)); // the ruin keeps its footprint until demolished
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingDestroyed && e.EntityId == tower.Id && e.Value == attacker.Id);
        Assert.True(sim.State.Ships.ContainsKey(attacker.Id));

        // A ruin is no target any more and does not fire.
        Sea.RunUntil(sim, () => sim.State.Cannonballs.Count == 0, 40);
        var health = attacker.Health;
        var damage = tower.Damage;
        sim.RunTicks(200);
        Assert.Equal(health, attacker.Health);
        Assert.Equal(damage, tower.Damage);
    }

    [Fact]
    public void AttackBuilding_prefers_the_ordered_building_over_nearby_ships_and_sails_into_range()
    {
        var (sim, tower, _) = WithTower();
        var attacker = Warship(sim, 2, "small_warship", 72.5, 42.5);
        Sea.Ok(sim, 2, new AttackBuildingCommand([attacker.Id], tower.Id));
        Assert.Equal(tower.Id, attacker.AttackTargetBuildingId);
        Assert.Equal(ShipOrderKind.AttackBuilding, attacker.Orders[0].Kind);
        var range = sim.Content.GetShip("small_warship").AttackRange;
        var def = sim.Content.GetBuilding("watchtower");
        Assert.True(Sea.RunUntil(sim, () => tower.Damage > 0, 2000), $"ship at {attacker.X:F1},{attacker.Y:F1}");
        Assert.True(FleetRules.DistanceToFootprint(attacker, tower, def) <= range);

        // A hostile ship next to it does not distract the ordered bombardment.
        var bystander = Sea.Spawn(sim, 1, attacker.X + 1, attacker.Y);
        var damage = tower.Damage;
        Assert.True(Sea.RunUntil(sim, () => tower.Damage > damage || tower.IsRuin, 200));
        Assert.Equal(100, bystander.Health);
    }

    [Fact]
    public void AttackBuilding_rejects_own_peaceful_and_undefended_targets()
    {
        var (sim, tower, s) = WithTower(war: false);
        var own = Warship(sim, 1, "small_warship", 72.5, 42.5);
        var foe = Warship(sim, 2, "small_warship", 74.5, 42.5);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new AttackBuildingCommand([own.Id], tower.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new AttackBuildingCommand([foe.Id], tower.Id)).Reason); // peace
        Sea.Ok(sim, 1, new DeclareWarCommand(2));
        var post = sim.State.Buildings[s.TradingPostBuildingId];
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(2, new AttackBuildingCommand([foe.Id], post.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(1, new AttackBuildingCommand([foe.Id], tower.Id)).Reason); // not their ship
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(2, new AttackBuildingCommand([foe.Id], 999_999)).Reason);
        Assert.Empty(foe.Orders);
        Assert.Equal(0, foe.AttackTargetBuildingId);
    }

    [Fact]
    public void Repair_pays_the_missing_share_and_restores_health_over_time()
    {
        var (sim, tower, s) = WithTower(war: false);
        var def = sim.Content.GetBuilding("watchtower");
        tower.Damage = 150;
        var treasury = sim.State.Players[1].Treasury;
        Sea.Ok(sim, 1, new RepairBuildingCommand(tower.Id));
        Assert.Equal(treasury - 150, sim.State.Players[1].Treasury);
        Assert.Equal(100 - 6, s.Inventory["bricks"]);
        Assert.True(BuildingCombatRules.IsRepairing(tower));
        var ticks = tower.RepairTicksRemaining;
        Assert.Equal(SimTime.SecondsToTicks(def.Defense!.RepairSeconds) / 2, ticks);

        sim.RunTicks(ticks / 2);
        Assert.InRange(tower.Damage, 70, 80);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new RepairBuildingCommand(tower.Id)).Reason);
        sim.RunTicks(ticks - ticks / 2);
        Assert.Equal(0, tower.Damage);
        Assert.False(BuildingCombatRules.IsRepairing(tower));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.BuildingRepaired && e.EntityId == tower.Id);
    }

    [Fact]
    public void Repair_is_rejected_without_damage_ownership_or_goods_and_changes_nothing()
    {
        var (sim, tower, s) = WithTower(war: false);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new RepairBuildingCommand(tower.Id)).Reason);
        tower.Damage = 300;
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new RepairBuildingCommand(tower.Id)).Reason);
        s.Inventory["bricks"] = 11;
        Assert.Equal(CommandRejectReason.InsufficientResources, sim.ExecuteNow(1, new RepairBuildingCommand(tower.Id)).Reason);
        sim.State.Players[1].Treasury = 299;
        s.Inventory["bricks"] = 100;
        Assert.Equal(CommandRejectReason.InsufficientFunds, sim.ExecuteNow(1, new RepairBuildingCommand(tower.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new RepairBuildingCommand(s.TradingPostBuildingId)).Reason);
        Assert.Equal(299, sim.State.Players[1].Treasury);
        Assert.Equal(100, s.Inventory["bricks"]);
        Assert.Equal(300, tower.Damage);
        Assert.False(BuildingCombatRules.IsRepairing(tower));
    }

    [Fact]
    public void Save_round_trip_keeps_damage_cooldown_repair_and_targets_and_continues_identically()
    {
        var (sim, tower, _) = WithTower();
        var attacker = Warship(sim, 2, "small_warship", 72.5, 42.5);
        Sea.Ok(sim, 2, new AttackBuildingCommand([attacker.Id], tower.Id));
        Assert.True(Sea.RunUntil(sim, () => tower.Damage > 0, 2000));
        Sea.Ok(sim, 1, new RepairBuildingCommand(tower.Id));
        sim.Tick();

        var loaded = Reload(sim);
        var lt = loaded.State.Buildings[tower.Id];
        Assert.Equal(tower.Damage, lt.Damage);
        Assert.Equal(tower.AttackCooldownTicks, lt.AttackCooldownTicks);
        Assert.Equal(tower.RepairHealth, lt.RepairHealth);
        Assert.Equal(tower.RepairTotalTicks, lt.RepairTotalTicks);
        Assert.Equal(tower.RepairTicksRemaining, lt.RepairTicksRemaining);
        Assert.Equal(tower.Id, loaded.State.Ships[attacker.Id].AttackTargetBuildingId);

        sim.RunTicks(300);
        loaded.RunTicks(300);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Undamaged_buildings_serialize_without_combat_fields()
    {
        var (sim, _, _) = WithTower(war: false);
        var json = System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeStateJson(sim.State));
        Assert.DoesNotContain("RepairHealth", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AttackTargetBuildingId", json, StringComparison.OrdinalIgnoreCase);
        Assert.True(SaveGameSerializer.CurrentFormatVersion >= 14);
    }
}

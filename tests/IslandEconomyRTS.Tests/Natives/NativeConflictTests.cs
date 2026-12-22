using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Natives;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Natives;

/// <summary>DD-083 conflict, curse and relocation (WP-7): confirmed-only attacks, per-tribe war, peaceful mode, curse
/// with drought, disasters and gold removal, peaceful relocation, save continuation.</summary>
public class NativeConflictTests
{
    private const string BigMap = "proc_isles_g5_rand_ns_10_1_80_lh";
    private const int Player = 1;

    private static GameSimulation NewSim(string mapId = BigMap)
    {
        var config = MatchConfigs.QuickPlay("Tester", 42).Calm();
        config.NativeMode = NativeMode.Normal;
        config.MapId = mapId;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Copy(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static NativeTribeState CoastalTribe(GameSimulation sim) => sim.State.NativeTribes.First(t => t.Coastal);

    private static BuildingState ChiefHut(GameSimulation sim, NativeTribeState tribe) => sim.State.Buildings[tribe.ChiefHutBuildingId];

    private static CommandResult Run(GameSimulation sim, IGameCommand cmd, int player = Player) => sim.ExecuteNow(player, cmd);

    /// <summary>A ship of <paramref name="owner"/> on the navigable tile nearest to the chief hut.</summary>
    private static ShipState ShipAtVillage(GameSimulation sim, NativeTribeState tribe, int owner = Player, string? warship = null)
    {
        var hut = ChiefHut(sim, tribe);
        var nav = WaterNavigation.For(sim);
        TilePos? best = null;
        var bestDist = double.MaxValue;
        for (var dy = -8; dy <= 10; dy++)
        for (var dx = -8; dx <= 10; dx++)
        {
            var t = hut.Origin.Offset(dx, dy);
            if (!sim.Map.InBounds(t) || !nav.IsNavigable(t)) continue;
            var d = NativeTradeRules.DistanceToFootprint(sim, t.X + 0.5, t.Y + 0.5, hut);
            if (d < bestDist) { bestDist = d; best = t; }
        }
        Assert.NotNull(best);
        if (warship is null) return Sea.Spawn(sim, owner, best!.Value.X + 0.5, best.Value.Y + 0.5);
        var def = sim.Content.GetShip(warship);
        var ship = GameSimulation.CreateShip(sim.State, def, owner, best!.Value.X + 0.5, best.Value.Y + 0.5, 0);
        ship.MountedCannons = def.MaxCannons;
        return ship;
    }

    /// <summary>A musketeer of <paramref name="owner"/> standing next to the chief hut.</summary>
    private static UnitState UnitAtVillage(GameSimulation sim, NativeTribeState tribe, int owner = Player)
    {
        var hut = ChiefHut(sim, tribe);
        var tile = UnitRulesGround(sim, hut, owner);
        return GameSimulation.CreateUnit(sim.State, sim.Content.GetUnit("musketeer"), owner, tile.X + 0.5, tile.Y + 0.5, 0);
    }

    private static TilePos UnitRulesGround(GameSimulation sim, BuildingState hut, int owner)
    {
        var tile = IslandEconomyRTS.Simulation.Systems.Land.UnitRules.GroundNextTo(sim, hut, sim.Content.GetBuilding(hut.DefId), owner);
        Assert.NotNull(tile);
        return tile!.Value;
    }

    private static UnitState Warrior(GameSimulation sim, NativeTribeState tribe) =>
        sim.State.Units.Values.First(u => u.OwnerId == tribe.Id);

    // ---------------------------------------------------------------- attack and war

    [Fact]
    public void UnconfirmedAttacks_AreRejected_ConfirmedOnesStartWarWithThatTribeOnly()
    {
        var sim = NewSim();
        Assert.True(sim.State.NativeTribes.Count >= 2);
        var tribe = CoastalTribe(sim);
        var other = sim.State.NativeTribes.First(t => t.Id != tribe.Id);
        var ship = ShipAtVillage(sim, tribe, warship: "small_warship");
        var unit = UnitAtVillage(sim, tribe);
        var warrior = Warrior(sim, tribe);
        var hut = ChiefHut(sim, tribe);
        var before = SaveGameSerializer.SerializeStateJson(sim.State);

        Assert.Equal(CommandRejectReason.InvalidState, Run(sim, new AttackBuildingCommand([ship.Id], hut.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidState, Run(sim, new AttackBuildingUnitsCommand([unit.Id], hut.Id)).Reason);
        Assert.Equal(CommandRejectReason.InvalidState, Run(sim, new AttackUnitCommand([unit.Id], warrior.Id)).Reason);
        Assert.Equal(before, SaveGameSerializer.SerializeStateJson(sim.State));
        Assert.False(tribe.IsAtWarWith(Player));

        sim.DrainEvents();
        Sea.Ok(sim, Player, new AttackUnitCommand([unit.Id], warrior.Id, Confirmed: true));
        Assert.True(tribe.IsAtWarWith(Player));
        Assert.False(tribe.IsAtWarWith(2));
        Assert.False(other.IsAtWarWith(Player));
        Assert.True(DiplomacyRules.AreHostile(sim, Player, tribe.Id));
        Assert.False(DiplomacyRules.AreHostile(sim, Player, other.Id));
        var e = Assert.Single(sim.DrainEvents(), x => x.Type == SimEventType.NativeWarDeclared);
        Assert.Equal((Player, tribe.Id), (e.PlayerId, (int)e.Value));
        // Still confirmation only; the war is declared once.
        Assert.Equal(CommandRejectReason.InvalidState, Run(sim, new AttackBuildingCommand([ship.Id], hut.Id)).Reason);
        Sea.Ok(sim, Player, new AttackBuildingCommand([ship.Id], hut.Id, Confirmed: true));
        Assert.DoesNotContain(sim.DrainEvents(), x => x.Type == SimEventType.NativeWarDeclared);
        // Barter with the other tribe stays open; with the attacked tribe it is closed.
        Assert.True(NativeTradeRules.CheckTribe(sim, Player, other.Id, out _, out _, out _).Success);
        Assert.Equal(CommandRejectReason.NotAuthorized, NativeTradeRules.CheckTribe(sim, Player, tribe.Id, out _, out _, out _).Reason);
    }

    [Fact]
    public void PeacefulMode_RejectsEvenConfirmedAttacks()
    {
        var sim = NewSim();
        sim.State.Match.PeacefulMode = true;
        var tribe = CoastalTribe(sim);
        var ship = ShipAtVillage(sim, tribe, warship: "small_warship");
        var unit = UnitAtVillage(sim, tribe);
        Assert.Equal(CommandRejectReason.NotAuthorized, Run(sim, new AttackBuildingCommand([ship.Id], tribe.ChiefHutBuildingId, true)).Reason);
        Assert.Equal(CommandRejectReason.NotAuthorized, Run(sim, new AttackUnitCommand([unit.Id], Warrior(sim, tribe).Id, true)).Reason);
        Assert.False(tribe.IsAtWarWith(Player));
    }

    [Fact]
    public void Proximity_NeverStartsAWar_AndWarriorsDefendAtWar()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var unit = UnitAtVillage(sim, tribe);
        ShipAtVillage(sim, tribe, warship: "small_warship");
        var health = unit.Health;
        sim.RunTicks(400);
        Assert.False(tribe.IsAtWarWith(Player));
        Assert.Equal(0, ChiefHut(sim, tribe).Damage);
        Assert.Equal(health, unit.Health);
        Assert.All(sim.State.Units.Values.Where(u => u.OwnerId == tribe.Id), w => Assert.Equal(0, w.AttackTargetUnitId));

        // At war the warriors fight the player's unit next to their village.
        Sea.Ok(sim, Player, new HoldUnitsCommand([unit.Id]));
        tribe.Relation(Player).AtWar = true;
        Assert.True(Sea.RunUntil(sim, () => !sim.State.Units.ContainsKey(unit.Id) || unit.Health < health, 1200));
    }

    // ---------------------------------------------------------------- curse

    [Fact]
    public void DestroyingTheChiefHut_EndsTheTribe_CursesTheAttacker_AndRemovesGold()
    {
        var sim = NewSim();
        var tribe = CoastalTribe(sim);
        var village = NativeVillageRules.Village(sim.State, tribe)!;
        var other = sim.State.NativeTribes.First(t => t.Id != tribe.Id);
        var ship = ShipAtVillage(sim, tribe, warship: "large_warship");
        var hut = ChiefHut(sim, tribe);
        var expectedDrought = NativeConflictRules.DroughtSettlement(sim, Player);
        Sea.Ok(sim, Player, new AttackBuildingCommand([ship.Id], hut.Id, Confirmed: true));
        hut.Damage = sim.Content.GetBuilding(hut.DefId).Defense!.MaxHealth - 1;
        sim.DrainEvents();
        Assert.True(Sea.RunUntil(sim, () => tribe.Status == NativeTribeStatus.Destroyed, 2000));

        var relation = tribe.FindRelation(Player)!;
        var duration = SimTime.SecondsToTicks(sim.Content.Natives.Curse.DurationSeconds);
        Assert.InRange(relation.CurseExpiresTick, sim.State.Tick + duration - 2, sim.State.Tick + duration);
        Assert.Equal(expectedDrought, relation.CurseSettlementId);
        Assert.True(relation.IsCursed(sim.State.Tick));
        Assert.True(NativeConflictRules.CurseEndTick(sim, Player) > sim.State.Tick);
        Assert.False(sim.State.Settlements.ContainsKey(village.Id));
        Assert.DoesNotContain(sim.State.Buildings.Values, b => b.OwnerId == tribe.Id);
        Assert.DoesNotContain(sim.State.Units.Values, u => u.OwnerId == tribe.Id);
        Assert.DoesNotContain(sim.State.Roads.Values, r => r.OwnerId == tribe.Id);
        Assert.DoesNotContain(sim.State.Vegetation.Values, v => v.OwnerId == tribe.Id);
        Assert.DoesNotContain(sim.State.TerritorySettlement, s => s == village.Id);
        Assert.True(NativeConflictRules.GoldRemoved(sim, tribe.IslandId));
        Assert.False(NativeConflictRules.GoldRemoved(sim, other.IslandId));
        Assert.Equal(NativeTribeStatus.Active, other.Status);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.NativeVillageDestroyed && e.PlayerId == Player && e.Value == tribe.Id);
        Assert.Equal(CommandRejectReason.InvalidState, NativeTradeRules.CheckTribe(sim, 2, tribe.Id, out _, out _, out _).Reason);

        // The curse survives a save and runs out after 15 minutes.
        var loaded = Copy(sim);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        var cursed = new HashSet<int>();
        NativeConflictRules.CollectCursedPlayers(loaded, cursed);
        Assert.Equal(new[] { Player }, cursed);
        loaded.State.Tick = relation.CurseExpiresTick;
        NativeConflictRules.CollectCursedPlayers(loaded, cursed);
        Assert.Empty(cursed);
        Assert.Equal(0, NativeConflictRules.CurseEndTick(loaded, Player));
    }

    /// <summary>Player 1's sheep farm in its founded settlement plus a (destroyed) tribe whose curse hits that settlement.</summary>
    private static (GameSimulation Sim, BuildingState Farm, NativeRelationState Curse) DroughtSetup(bool cursed)
    {
        var sim = Eco.WithRoads();
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        var farm = Eco.Force(sim, "sheep_farm", Eco.SheepFarm);
        var settlement = Construction.Sites.Settlement(sim);
        var tribe = new NativeTribeState { Id = SimConstants.NativeOwnerId(0), Name = "Test", Status = NativeTribeStatus.Destroyed, IslandId = "none" };
        sim.State.NativeTribes.Add(tribe);
        var relation = tribe.Relation(Player);
        if (cursed)
        {
            relation.CurseExpiresTick = sim.State.Tick + 300;
            relation.CurseSettlementId = settlement.Id;
        }
        return (sim, farm, relation);
    }

    [Fact]
    public void Drought_HalvesFarmProgress_OnTheCursedSettlement_UntilTheCurseEnds()
    {
        var (control, controlFarm, _) = DroughtSetup(cursed: false);
        var (sim, farm, curse) = DroughtSetup(cursed: true);
        Assert.Equal(Construction.Sites.Settlement(sim).Id, NativeConflictRules.DroughtSettlement(sim, Player));
        Assert.True(NativeConflictRules.IsFarm(sim.Content.Natives.Curse, sim.Content.GetBuilding("sheep_farm")));
        Assert.True(NativeConflictRules.IsFarm(sim.Content.Natives.Curse, sim.Content.GetBuilding("grain_farm")));
        Assert.False(NativeConflictRules.IsFarm(sim.Content.Natives.Curse, sim.Content.GetBuilding("weaver")));

        control.RunTicks(200);
        sim.RunTicks(200);
        Assert.True(controlFarm.ProductionTicks >= 150, $"control progress {controlFarm.ProductionTicks}");
        Assert.InRange(farm.ProductionTicks * 2, controlFarm.ProductionTicks - 2, controlFarm.ProductionTicks + 2);

        // After the curse (tick 300 from the start) the farm works at full speed again.
        sim.RunTicks(150);
        control.RunTicks(150);
        Assert.False(curse.IsCursed(sim.State.Tick));
        var (a, b) = (farm.ProductionTicks, controlFarm.ProductionTicks);
        sim.RunTicks(50);
        control.RunTicks(50);
        Assert.Equal(controlFarm.ProductionTicks - b, farm.ProductionTicks - a);
    }

    [Fact]
    public void DroughtFactor_AdvancesEveryOtherTick()
    {
        var advanced = Enumerable.Range(0, 100).Count(t => NativeConflictRules.AdvancesOn(t, 0.5));
        Assert.Equal(50, advanced);
        Assert.All(Enumerable.Range(0, 10), t => Assert.True(NativeConflictRules.AdvancesOn(t, 1.0)));
        Assert.All(Enumerable.Range(0, 10), t => Assert.False(NativeConflictRules.AdvancesOn(t, 0)));
    }

    // ---------------------------------------------------------------- relocation

    private static void MakeFriends(GameSimulation sim, NativeTribeState tribe)
    {
        var tiers = sim.Content.Natives.Trade.FriendshipTiers;
        tribe.Relation(Player).Friendship = tiers[sim.Content.Natives.Relocation.MinFriendshipTier].MinTons * sim.Content.Natives.Trade.FriendshipPerTon;
    }

    private static void LoadCost(GameSimulation sim, ShipState ship)
    {
        var def = sim.Content.GetShip(ship.DefId);
        foreach (var g in sim.Content.Natives.Relocation.Cost) MaritimeRules.AddCargo(ship, def, g.Resource, g.Amount);
    }

    /// <summary>Lowers the village stock of the relocation cost goods until the full cost fits.</summary>
    private static void MakeRoom(GameSimulation sim, NativeTribeState tribe)
    {
        var village = NativeVillageRules.Village(sim.State, tribe)!;
        foreach (var g in sim.Content.Natives.Relocation.Cost)
        {
            var missing = g.Amount - ConstructionRules.FreeCapacity(village, g.Resource);
            if (missing > 0) ConstructionRules.RemoveFromInventory(village, g.Resource, missing);
        }
    }

    /// <summary>A coastal tribe that has a relocation site and room for the cost, with a ship of player 1 next to it.</summary>
    private static (GameSimulation Sim, NativeTribeState Tribe, ShipState Ship) RelocationSetup()
    {
        var sim = NewSim();
        var tribe = sim.State.NativeTribes.First(t => t.Coastal && NativeRelocationRules.FindSite(sim, t) is not null);
        MakeRoom(sim, tribe);
        var ship = ShipAtVillage(sim, tribe);
        return (sim, tribe, ship);
    }

    [Fact]
    public void Relocation_IsRejected_WhenTheVillageStorageCannotTakeTheFullCost()
    {
        var (sim, tribe, ship) = RelocationSetup();
        MakeFriends(sim, tribe);
        LoadCost(sim, ship);
        var village = NativeVillageRules.Village(sim.State, tribe)!;
        var request = new RequestNativeRelocationCommand(TradeVehicle.Ship, ship.Id, tribe.Id);
        Assert.True(sim.Validate(Player, request).Success);
        var wood = sim.Content.Natives.Relocation.Cost.Single(g => g.Resource == "wood");
        ConstructionRules.AddToInventory(village, "wood", ConstructionRules.FreeCapacity(village, "wood") - wood.Amount + 1);
        var stock = village.GetAmount("wood");
        Assert.Equal(CommandRejectReason.StorageFull, Run(sim, request).Reason);
        Assert.Equal(stock, village.GetAmount("wood"));
        Assert.Equal(wood.Amount, ship.CargoAmount("wood"));
        Assert.Equal(NativeTribeStatus.Active, tribe.Status);
    }

    [Fact]
    public void Relocation_cost_fits_the_village_storage() =>
        Assert.All(TestUtil.Content.Natives.Relocation.Cost, g => Assert.True(g.Amount <= TestUtil.Content.Natives.Village.StorageCapacity, g.Resource));

    [Fact]
    public void Relocation_IsRejected_WithoutFriendship_Cargo_Range_OrAtWar()
    {
        var (sim, tribe, ship) = RelocationSetup();
        var request = new RequestNativeRelocationCommand(TradeVehicle.Ship, ship.Id, tribe.Id);
        LoadCost(sim, ship);
        Assert.Equal(CommandRejectReason.NotAuthorized, Run(sim, request).Reason);
        MakeFriends(sim, tribe);
        Assert.True(sim.Validate(Player, request).Success);

        var empty = ShipAtVillage(sim, tribe);
        Assert.Equal(CommandRejectReason.InsufficientResources, Run(sim, request with { VehicleId = empty.Id }).Reason);
        tribe.Relation(2).Friendship = tribe.Relation(Player).Friendship;
        Assert.Equal(CommandRejectReason.NotOwner, Run(sim, request, player: 2).Reason);
        Assert.Equal(CommandRejectReason.NotFound, Run(sim, request with { TribeId = -40 }).Reason);
        var x = ship.X;
        ship.X -= 40;
        Assert.Equal(CommandRejectReason.OutOfRange, Run(sim, request).Reason);
        ship.X = x;
        tribe.Relation(Player).AtWar = true;
        Assert.Equal(CommandRejectReason.NotAuthorized, Run(sim, request).Reason);
        tribe.Relation(Player).AtWar = false;

        Sea.Ok(sim, Player, request);
        Assert.Equal(NativeTribeStatus.Relocating, tribe.Status);
        Assert.Equal(CommandRejectReason.InvalidState, Run(sim, request).Reason);
    }

    [Fact]
    public void Relocation_PaysIntoTheStock_RebuildsAtTheNewSite_AndFreesTheOldTerritory()
    {
        var (sim, tribe, ship) = RelocationSetup();
        MakeFriends(sim, tribe);
        LoadCost(sim, ship);
        var village = NativeVillageRules.Village(sim.State, tribe)!;
        var content = sim.Content;
        var woodBefore = village.GetAmount("wood");
        var clothBefore = village.GetAmount("cloth");
        var friendship = tribe.Relation(Player).Friendship;
        var oldHut = tribe.ChiefHutBuildingId;
        var site = NativeRelocationRules.FindSite(sim, tribe)!.Value;
        sim.DrainEvents();
        Sea.Ok(sim, Player, new RequestNativeRelocationCommand(TradeVehicle.Ship, ship.Id, tribe.Id));
        Assert.Equal(0, ship.CargoAmount("cloth"));
        Assert.Equal(clothBefore + 20, village.GetAmount("cloth"));
        Assert.Equal(woodBefore + 30, village.GetAmount("wood"));
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.NativeRelocationRequested && e.PlayerId == Player);

        // Exact bookkeeping of the move: stock + demolition refund + stored goods − chief hut − one hut per hut.
        var old = sim.State.Buildings.Values.Where(b => b.SettlementId == village.Id).ToList();
        var fraction = content.Balance.DemolishRefundFraction;
        var huts = old.Count(b => b.Residence is not null && b.Construction == ConstructionState.Completed && !b.IsRuin);
        var residents = old.Where(b => b.Residence is not null && b.Construction == ConstructionState.Completed && !b.IsRuin).Sum(b => b.Residence!.Residents);
        var wood = village.GetAmount("wood");
        foreach (var b in old.Where(b => !b.IsRuin))
        {
            var share = b.Construction == ConstructionState.Completed ? fraction : 1.0;
            wood += content.GetBuilding(b.DefId).BuildCost.Goods.Where(g => g.Resource == "wood").Sum(g => (int)Math.Floor(g.Amount * share));
            wood += b.InputStorage.GetOrDefault("wood") + b.OutputStorage.GetOrDefault("wood");
        }
        wood = Math.Min(village.Capacity, wood);
        wood -= content.GetBuilding(content.Natives.Village.ChiefHutBuildingId).BuildCost.Goods.Where(g => g.Resource == "wood").Sum(g => g.Amount);
        var hutWood = content.GetBuilding(content.Natives.Village.HutBuildingId).BuildCost.Goods.Where(g => g.Resource == "wood").Sum(g => g.Amount);

        Assert.True(NativeRelocationRules.TryMove(sim, tribe));
        var newHuts = NativeVillageRules.Huts(sim.State, village).ToList();
        Assert.Equal(huts, newHuts.Count);
        Assert.Equal(wood - huts * hutWood, village.GetAmount("wood"));
        Assert.Equal(residents, newHuts.Sum(h => h.Residence!.Residents));
        Assert.Equal(residents, tribe.Workforce);

        Assert.Equal(NativeTribeStatus.Active, tribe.Status);
        Assert.NotEqual(oldHut, tribe.ChiefHutBuildingId);
        Assert.False(sim.State.Buildings.ContainsKey(oldHut));
        var hut = ChiefHut(sim, tribe);
        Assert.Equal(site.Origin, hut.Origin);
        Assert.Equal(sim.Map.Islands[site.IslandIndex].Id, tribe.IslandId);
        Assert.Equal(tribe.IslandId, village.IslandId);
        Assert.Equal(friendship, tribe.Relation(Player).Friendship);
        Assert.Null(tribe.RelocationIslandId);
        Assert.All(sim.State.Units.Values.Where(u => u.OwnerId == tribe.Id), u => Assert.Equal(sim.Map.GetIslandIndex(tribe.IslandId), sim.Map.GetIslandIndex(u.Tile)));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.NativeVillageRelocated && e.EntityId == hut.Id && e.PlayerId == Player);

        // Old territory freed: every village tile lies in the new chief hut's territory disc.
        var def = content.GetBuilding(hut.DefId);
        var (cx2, cy2, r) = (2 * hut.Origin.X + def.Footprint.Width, 2 * hut.Origin.Y + def.Footprint.Height, def.TerritoryRadius);
        for (var i = 0; i < sim.State.TerritorySettlement.Length; i++)
        {
            if (sim.State.TerritorySettlement[i] != village.Id) continue;
            var p = sim.Map.PosOf(i);
            var (dx, dy) = (2 * p.X + 1 - cx2, 2 * p.Y + 1 - cy2);
            Assert.True(dx * dx + dy * dy <= 4 * r * r, $"old territory tile {p} still claimed");
        }
        Assert.All(sim.State.Buildings.Values.Where(b => b.OwnerId == tribe.Id), b => Assert.Equal(village.Id, b.SettlementId));

        // The village rebuilds its workshops from the stock with normal costs.
        var workshops = sim.State.Buildings.Values.Count(b => b.SettlementId == village.Id && b.Residence is null);
        sim.RunTicks(SimTime.SecondsToTicks(content.Natives.Village.StepSeconds * 3 + 1));
        Assert.True(sim.State.Buildings.Values.Count(b => b.SettlementId == village.Id && b.Residence is null) > workshops);
    }

    [Fact]
    public void Relocation_SurvivesSave_AndContinuesIdentically()
    {
        var (sim, tribe, ship) = RelocationSetup();
        MakeFriends(sim, tribe);
        LoadCost(sim, ship);
        Sea.Ok(sim, Player, new RequestNativeRelocationCommand(TradeVehicle.Ship, ship.Id, tribe.Id));
        var loaded = Copy(sim);
        Assert.Equal(NativeTribeStatus.Relocating, loaded.State.NativeTribes.Single(t => t.Id == tribe.Id).Status);
        sim.RunTicks(600);
        loaded.RunTicks(600);
        Assert.Equal(NativeTribeStatus.Active, tribe.Status);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Commands_RoundTripAsJson()
    {
        IGameCommand[] cmds =
        [
            new RequestNativeRelocationCommand(TradeVehicle.MarketCart, 4, -10),
            new AttackBuildingCommand([3], 9, true),
            new AttackBuildingUnitsCommand([3, 4], 9, true),
            new AttackUnitCommand([3], 7, true),
        ];
        foreach (var cmd in cmds)
        {
            var back = CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd));
            Assert.Equal(CommandSerializer.Serialize(cmd), CommandSerializer.Serialize(back));
        }
        // Older clients without the flag deserialize as unconfirmed.
        var legacy = (AttackBuildingCommand)CommandSerializer.Deserialize(CommandSerializer.Serialize(new AttackBuildingCommand([3], 9)));
        Assert.False(legacy.Confirmed);
    }
}

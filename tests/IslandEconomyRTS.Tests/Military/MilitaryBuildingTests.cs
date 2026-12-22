using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Land;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-071/DD-076: castles, training, healing, dismissing, walls and gates, military finance.</summary>
public class MilitaryBuildingTests
{
    private static readonly TilePos CastleOrigin = new(50, 48);

    /// <summary>Player 1 founded with a large store, 200 settlers (castle and infantry unlocked), 30 swords, plenty of
    /// coins and a completed castle at <see cref="CastleOrigin"/>.</summary>
    private static (GameSimulation Sim, BuildingState Castle, SettlementState S) WithCastle(int settlers = 200)
    {
        var sim = Sites.FoundedLargeStorage();
        sim.State.Match.DevMode = true;
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        var s = Sites.Settlement(sim);
        if (settlers > 0)
        {
            var house = Eco.Force(sim, "settler_residence", Sites.Residence);
            house.Residence!.MaxResidents = settlers;
            house.Residence.Residents = settlers;
        }
        var castle = Eco.Force(sim, "castle", CastleOrigin);
        sim.State.Players[1].Treasury = 100_000;
        s.Inventory["swords"] = 30;
        return (sim, castle, s);
    }

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    // ---- content ----

    [Fact]
    public void Content_DefinesCastlesWallsAndGates_AndTheInlandWatchtower()
    {
        var db = TestUtil.Content;
        var castle = db.GetBuilding("castle");
        Assert.Equal((BuildingCategory.Military, 3, 3, 60.0, true, true), (castle.Category, castle.UnitsPerOrder, castle.Footprint.Width, castle.TrainSecondsPerUnit, castle.TrainsUnits, castle.Heals));
        Assert.Equal((5, 45.0, 900), (db.GetBuilding("large_castle").UnitsPerOrder, db.GetBuilding("large_castle").TrainSecondsPerUnit, db.GetBuilding("large_castle").Defense!.MaxHealth));
        Assert.Equal((8, 30.0, 5), (db.GetBuilding("fortress").UnitsPerOrder, db.GetBuilding("fortress").TrainSecondsPerUnit, db.GetBuilding("fortress").Footprint.Width));
        Assert.False(castle.Defense!.CanFire);
        Assert.True(db.GetBuilding("gate").Gate);
        Assert.True(db.GetBuilding("city_gate").Gate);
        Assert.True(db.GetBuilding("wooden_gate").Gate);
        Assert.False(db.GetBuilding("wall").Gate);
        Assert.Equal(("settlers", 30), (db.GetBuilding("palisade").Unlock!.TierId, db.GetBuilding("palisade").Unlock!.MinResidents));
        Assert.True(db.GetBuilding("doctor").Heals);
        Assert.False(db.GetBuilding("watchtower").RequiresCoast);
        Assert.Equal((5, 8, 4.0, 0.5), (db.Military.TrainingQueueMax, db.Military.HealCapacityPerBuilding, db.Military.HealPercentPerSecond, db.Military.DismissWeaponRefundFraction));
        Assert.All(new[] { "castle", "wall", "gate", "watchtower" }, id => Assert.True(FinanceRules.IsMilitaryBuilding(db.GetBuilding(id))));
        Assert.False(FinanceRules.IsMilitaryBuilding(db.GetBuilding("doctor")));
        Assert.False(FinanceRules.IsMilitaryBuilding(db.GetBuilding("pirate_tower")));
    }

    [Theory]
    [InlineData("Content/Data/buildings.json", "\"unitsPerOrder\": 3,", "", "trainsUnits")]
    [InlineData("Content/Data/units.json", "\"towerBuildingId\": \"watchtower\"", "\"towerBuildingId\": \"castle\"", "towerBuildingId")]
    [InlineData("Content/Data/units.json", "\"healCapacityPerBuilding\": 8", "\"healCapacityPerBuilding\": 0", "healCapacityPerBuilding")]
    public void Validation_RejectsInvalidMilitaryContent(string file, string from, string to, string error)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        Assert.Contains(from, files[file]);
        files[file] = files[file].Replace(from, to);
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Watchtower_CanBePlacedInland()
    {
        var (sim, _, s) = WithCastle();
        foreach (var g in sim.Content.GetBuilding("watchtower").BuildCost.Goods) s.Inventory[g.Resource] = g.Amount;
        // An origin whose 2×2 footprint and its ring of neighbours are all land (no water within one tile).
        bool Inland(TilePos o)
        {
            for (var y = o.Y - 1; y <= o.Y + 2; y++)
            for (var x = o.X - 1; x <= o.X + 2; x++)
                if (!sim.Map.InBounds(x, y) || TerrainInfo.IsWater(sim.Map.GetTerrain(new TilePos(x, y)))) return false;
            return true;
        }
        var placed = 0;
        var reasons = new HashSet<string>();
        for (var y = 40; y <= 56 && placed == 0; y++)
        for (var x = 40; x <= 58 && placed == 0; x++)
        {
            var origin = new TilePos(x, y);
            if (!Inland(origin)) continue;
            var r = sim.Validate(1, new PlaceBuildingCommand("watchtower", origin));
            if (r.Success) placed++;
            else reasons.Add(r.ToString());
        }
        Assert.True(placed == 1, string.Join("; ", reasons));
    }

    // ---- training ----

    [Fact]
    public void Training_PaysWeaponsAndCoinsUpFront_AndSpawnsUnitsNextToTheCastle()
    {
        var (sim, castle, s) = WithCastle();
        var player = sim.State.Players[1];
        var coins = player.Treasury;
        Sea.Ok(sim, 1, new TrainUnitsCommand(castle.Id, "infantry", 3));
        Assert.Equal(coins - 120, player.Treasury);
        Assert.Equal(30 - 9, s.GetAmount("swords"));
        Assert.Equal(3, UnitRules.CountQueuedUnits(sim.State, 1));
        Assert.Empty(sim.State.Units);

        sim.DrainEvents();
        for (var i = 0; i < Ticks(60) + 1; i++) sim.Tick();
        var unit = Assert.Single(sim.State.Units.Values);
        Assert.Equal(("infantry", 1, 100), (unit.DefId, unit.OwnerId, unit.Health));
        Assert.True(LandNavigation.For(sim).IsPassable(unit.Tile, 1));
        Assert.True(UnitRules.DistanceToFootprint(unit.X, unit.Y, castle, sim.Content.GetBuilding("castle")) <= 2.5);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.UnitTrained && e.EntityId == unit.Id && e.Value == castle.Id);
        Assert.Equal(2, castle.Training!.Single().Remaining);

        for (var i = 0; i < Ticks(120) + 1; i++) sim.Tick();
        Assert.Equal(3, sim.State.Units.Count);
        Assert.Null(castle.Training);
        Assert.Equal(30 - 9, s.GetAmount("swords"));
    }

    [Fact]
    public void Training_IsRejected_WithoutWeapons_Unlock_Room_OrOwnership()
    {
        var (sim, castle, s) = WithCastle();
        CommandRejectReason Reject(int player, IGameCommand cmd) => sim.ExecuteNow(player, cmd).Reason;
        var coins = sim.State.Players[1].Treasury;

        Assert.Equal(CommandRejectReason.NotOwner, Reject(2, new TrainUnitsCommand(castle.Id, "infantry", 1)));
        Assert.Equal(CommandRejectReason.NotFound, Reject(1, new TrainUnitsCommand(999999, "infantry", 1)));
        Assert.Equal(CommandRejectReason.InvalidTarget, Reject(1, new TrainUnitsCommand(sim.State.Buildings.Values.First(b => b.DefId == "trading_post").Id, "infantry", 1)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(1, new TrainUnitsCommand(castle.Id, "dragoon", 1)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(1, new TrainUnitsCommand(castle.Id, "native_warrior", 1))); // DD-083 faction unit
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(1, new TrainUnitsCommand(castle.Id, "infantry", 4)));
        Assert.Equal(CommandRejectReason.InvalidArgument, Reject(1, new TrainUnitsCommand(castle.Id, "infantry", 0)));
        Assert.Equal(CommandRejectReason.NotUnlocked, Reject(1, new TrainUnitsCommand(castle.Id, "musketeer", 1)));
        s.Inventory["swords"] = 5;
        Assert.Equal(CommandRejectReason.InsufficientResources, Reject(1, new TrainUnitsCommand(castle.Id, "infantry", 2)));
        s.Inventory["swords"] = 30;
        sim.State.Players[1].Treasury = 50;
        Assert.Equal(CommandRejectReason.InsufficientFunds, Reject(1, new TrainUnitsCommand(castle.Id, "infantry", 2)));
        sim.State.Players[1].Treasury = coins;
        Assert.Null(castle.Training);
        Assert.Equal(30, s.GetAmount("swords"));

        // Queue of at most 5 orders.
        s.Inventory["swords"] = 100;
        for (var i = 0; i < 5; i++) Sea.Ok(sim, 1, new TrainUnitsCommand(castle.Id, "infantry", 1));
        Assert.Equal(CommandRejectReason.LimitReached, Reject(1, new TrainUnitsCommand(castle.Id, "infantry", 1)));

        // 99-unit limit counts queued training: 5 queued + 93 spawned = 98, one more fits, two do not.
        var other = Eco.Force(sim, "castle", new TilePos(44, 50));
        Troops.Spawn(sim, "infantry", 64, Troops.WestX, Troops.RowY + 4);
        Troops.Spawn(sim, "infantry", 29, Troops.WestX, Troops.RowY + 4);
        Assert.Equal(CommandRejectReason.LimitReached, Reject(1, new TrainUnitsCommand(other.Id, "infantry", 2)));
        Sea.Ok(sim, 1, new TrainUnitsCommand(other.Id, "infantry", 1));
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new DevSpawnUnitsCommand(1, "infantry", 1, Troops.WestX, Troops.RowY)).Reason);
    }

    [Fact]
    public void Training_IsLocked_WithoutSettlers_AndNeedsACompletedCastle()
    {
        var (sim, castle, _) = WithCastle(settlers: 0);
        Assert.Equal(CommandRejectReason.NotUnlocked, sim.ExecuteNow(1, new TrainUnitsCommand(castle.Id, "infantry", 1)).Reason);
        var def = sim.Content.GetBuilding("castle");
        var site = ConstructionRules.CreateBuilding(sim, def, 1, castle.SettlementId, new TilePos(44, 50), 0);
        Assert.Equal(ConstructionState.UnderConstruction, site.Construction);
        Assert.Equal(CommandRejectReason.InvalidState, sim.Validate(1, new TrainUnitsCommand(site.Id, "infantry", 1)).Reason);
    }

    [Fact]
    public void CancelTraining_RefundsTheUnitsNotYetTrained()
    {
        var (sim, castle, s) = WithCastle();
        var player = sim.State.Players[1];
        var coins = player.Treasury;
        Sea.Ok(sim, 1, new TrainUnitsCommand(castle.Id, "infantry", 3));
        Sea.Ok(sim, 1, new TrainUnitsCommand(castle.Id, "cavalry", 2));
        Assert.Equal(coins - 120 - 160, player.Treasury);
        Assert.Equal(30 - 15, s.GetAmount("swords"));

        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new CancelTrainingCommand(castle.Id, 2)).Reason);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new CancelTrainingCommand(castle.Id, 0)).Reason);
        Sea.Ok(sim, 1, new CancelTrainingCommand(castle.Id, 1));
        Assert.Equal(coins - 120, player.Treasury);
        Assert.Equal(30 - 9, s.GetAmount("swords"));

        for (var i = 0; i < Ticks(60) + 1; i++) sim.Tick();
        Assert.Single(sim.State.Units);
        var before = player.Treasury;
        Sea.Ok(sim, 1, new CancelTrainingCommand(castle.Id, 0));
        Assert.Null(castle.Training);
        Assert.Equal(before + 80, player.Treasury);
        Assert.Equal(30 - 3, s.GetAmount("swords"));
    }

    [Fact]
    public void Training_ContinuesIdenticallyAfterSaveAndLoad()
    {
        var (sim, castle, _) = WithCastle();
        Sea.Ok(sim, 1, new TrainUnitsCommand(castle.Id, "cavalry", 3));
        for (var i = 0; i < Ticks(70); i++) sim.Tick();
        var loaded = Troops.Reload(sim);
        Assert.Equal(castle.Training!.Single().TicksRemaining, loaded.State.Buildings[castle.Id].Training!.Single().TicksRemaining);
        for (var i = 0; i < Ticks(60); i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Equal(2, sim.State.Units.Count);
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
        Assert.Equal(castle.Training!.Single().Remaining, loaded.State.Buildings[castle.Id].Training!.Single().Remaining);
    }

    // ---- healing ----

    [Fact]
    public void Healing_UnitsEnterTheCastle_HealWithoutUpkeep_AndStepOutAtFullHealth()
    {
        var (sim, castle, _) = WithCastle();
        var units = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        units[0].Health = 40;
        units[1].Health = 100;
        var upkeepAll = FinanceRules.MilitaryUpkeepPerMinute(sim, 1);
        Sea.Ok(sim, 1, new HealUnitsCommand(Troops.Ids(units), castle.Id));
        Assert.Equal(castle.Id, units[0].HealTargetId);
        Assert.Equal(0, units[1].HealTargetId); // at full health: left out

        Assert.True(Sea.RunUntil(sim, () => units[0].HealingAtId == castle.Id, Ticks(30)), "unit did not enter");
        Assert.False(units[0].IsOnLand);
        Assert.Equal(upkeepAll - 5, FinanceRules.MilitaryUpkeepPerMinute(sim, 1), 6);
        var hp = units[0].Health;
        for (var i = 0; i < Ticks(5); i++) sim.Tick();
        Assert.InRange(units[0].Health, hp + 16, hp + 24); // 4 HP per second

        Assert.True(Sea.RunUntil(sim, () => units[0].HealingAtId == 0, Ticks(30)), "unit did not leave");
        Assert.Equal(100, units[0].Health);
        Assert.True(units[0].IsOnLand);
        Assert.True(LandNavigation.For(sim).IsPassable(units[0].Tile, 1));
        Assert.Equal(upkeepAll, FinanceRules.MilitaryUpkeepPerMinute(sim, 1), 6);
    }

    [Fact]
    public void Healing_HoldsAtMostEightUnits_AndReleasesThemWhenTheBuildingIsLost()
    {
        var (sim, castle, _) = WithCastle();
        var units = Troops.Spawn(sim, "infantry", 10, Troops.WestX, Troops.RowY);
        foreach (var u in units) u.Health = 10;
        Sea.Ok(sim, 1, new HealUnitsCommand(Troops.Ids(units), castle.Id));
        Assert.True(Sea.RunUntil(sim, () => HealingRules.Occupants(sim.State, castle.Id) == 8, Ticks(40)), "castle did not fill");
        for (var i = 0; i < Ticks(2); i++) sim.Tick();
        Assert.Equal(8, HealingRules.Occupants(sim.State, castle.Id));
        Assert.Equal(2, units.Count(u => u.HealTargetId == castle.Id && u.IsOnLand)); // waiting outside

        // Save continuation with units inside.
        var loaded = Troops.Reload(sim);
        for (var i = 0; i < Ticks(3); i++)
        {
            sim.Tick();
            loaded.Tick();
        }
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));

        castle.IsRuin = true;
        sim.Tick();
        Assert.Equal(0, HealingRules.Occupants(sim.State, castle.Id));
        Assert.All(units, u =>
        {
            Assert.True(u.IsOnLand);
            Assert.Equal(1, u.OwnerId);
            Assert.True(LandNavigation.For(sim).IsPassable(u.Tile, 1));
        });
    }

    [Fact]
    public void Healing_IsRejected_ForUnhurtUnits_ForeignOrNonHealingBuildings()
    {
        var (sim, castle, _) = WithCastle();
        var units = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        var ids = Troops.Ids(units);
        var before = Troops.UnitsJson(sim);
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new HealUnitsCommand(ids, castle.Id)).Reason);
        units[0].Health = 50;
        before = Troops.UnitsJson(sim);
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new HealUnitsCommand(ids, castle.Id)).Reason);
        var tradingPost = sim.State.Buildings.Values.First(b => b.DefId == "trading_post");
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new HealUnitsCommand(ids, tradingPost.Id)).Reason);
        Assert.Equal(CommandRejectReason.NotFound, sim.ExecuteNow(1, new HealUnitsCommand(ids, 999999)).Reason);
        Assert.Equal(before, Troops.UnitsJson(sim));

        // A new move order drops the healing target.
        Sea.Ok(sim, 1, new HealUnitsCommand(ids, castle.Id));
        Sea.Ok(sim, 1, new MoveUnitsCommand(ids, Troops.WestX, Troops.RowY + 2));
        Assert.All(units, u => Assert.Equal(0, u.HealTargetId));
    }

    // ---- dismiss ----

    [Fact]
    public void Dismiss_RemovesUnits_AndReturnsHalfTheWeaponsInOwnTerritoryOnly()
    {
        var (sim, _, s) = WithCastle();
        s.Inventory["swords"] = 0;
        var inside = Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        Assert.Equal(s.Id, sim.Grid.TerritoryAt(inside[0].Tile));
        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new DismissUnitsCommand(Troops.Ids(inside))).Reason);
        Sea.Ok(sim, 1, new DismissUnitsCommand(Troops.Ids(inside)));
        Assert.Empty(sim.State.Units);
        Assert.Equal(2, s.GetAmount("swords")); // floor(3 × 0.5) per unit

        var nav = LandNavigation.For(sim);
        var island = sim.Map.GetIslandIndex(Sites.InlandGrass);
        TilePos? outside = null;
        for (var y = 0; y < sim.Map.Height && outside is null; y++)
        for (var x = 0; x < sim.Map.Width && outside is null; x++)
        {
            var t = new TilePos(x, y);
            if (sim.Map.GetIslandIndex(t) == island && nav.IsPassable(t, 1) && sim.Grid.TerritoryAt(t) == 0) outside = t;
        }
        Assert.NotNull(outside);
        var stray = Troops.Spawn(sim, "infantry", 1, outside!.Value.X + 0.5, outside.Value.Y + 0.5).Single();
        Assert.Equal(0, sim.Grid.TerritoryAt(stray.Tile));
        Sea.Ok(sim, 1, new DismissUnitsCommand([stray.Id]));
        Assert.Empty(sim.State.Units);
        Assert.Equal(2, s.GetAmount("swords"));

        var healing = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY).Single();
        healing.HealingAtId = 4242;
        Assert.Equal(CommandRejectReason.InvalidState, sim.ExecuteNow(1, new DismissUnitsCommand([healing.Id])).Reason);
    }

    // ---- walls and gates ----

    [Fact]
    public void Gate_IsOpenForItsOwner_ClosedForOthers_AndCanBeClosedForEveryone()
    {
        var (sim, castle, _) = WithCastle();
        var wall = Eco.Force(sim, "wall", new TilePos(45, 48));
        var gate = Eco.Force(sim, "gate", new TilePos(46, 48));
        var nav = LandNavigation.For(sim);
        Assert.False(nav.IsPassable(wall.Origin, 1));
        Assert.False(nav.IsPassable(wall.Origin, 2));
        Assert.True(nav.IsPassable(gate.Origin, 1));
        Assert.False(nav.IsPassable(gate.Origin, 2));

        Assert.Equal(CommandRejectReason.NotOwner, sim.ExecuteNow(2, new SetGateOpenCommand(gate.Id, false)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetGateOpenCommand(wall.Id, false)).Reason);
        Assert.Equal(CommandRejectReason.InvalidTarget, sim.ExecuteNow(1, new SetGateOpenCommand(castle.Id, false)).Reason);

        var unit = Troops.Spawn(sim, "infantry", 1, 46.5, 48.5).Single();
        Assert.Equal(gate.Origin, unit.Tile);
        Sea.Ok(sim, 1, new SetGateOpenCommand(gate.Id, false));
        Assert.True(gate.GateClosed);
        Assert.False(nav.IsPassable(gate.Origin, 1));
        Assert.NotEqual(gate.Origin, unit.Tile);
        Assert.True(nav.IsPassable(unit.Tile, 1));

        var loaded = Troops.Reload(sim);
        Assert.True(loaded.State.Buildings[gate.Id].GateClosed);
        Sea.Ok(sim, 1, new SetGateOpenCommand(gate.Id, true));
        Assert.True(nav.IsPassable(gate.Origin, 1));
    }

    // ---- finance ----

    [Fact]
    public void MilitaryUpkeep_HasItsOwnLine_WithUnitsAndTowerScaling()
    {
        var (sim, castle, _) = WithCastle();
        var buildingUpkeep = FinanceRules.BuildingUpkeepPerMinute(sim, 1);
        Assert.Equal(55, FinanceRules.MilitaryUpkeepPerMinute(sim, 1), 6);
        Troops.Spawn(sim, "infantry", 2, Troops.WestX, Troops.RowY);
        Assert.Equal(55 + 10, FinanceRules.MilitaryUpkeepPerMinute(sim, 1), 6);
        Assert.Equal(55 + 10, FinanceRules.GetRates(sim, 1).MilitaryUpkeep, 6);

        // DD-076: 10 towers → every tower costs 15 × 1.2.
        for (var i = 0; i < 10; i++)
        {
            var id = sim.State.AllocateEntityId();
            sim.State.Buildings[id] = new BuildingState { Id = id, DefId = "watchtower", OwnerId = 1, SettlementId = castle.SettlementId };
        }
        Assert.Equal(10, FinanceRules.TowerCount(sim, 1));
        Assert.Equal(1.2, FinanceRules.TowerUpkeepFactor(sim, 1), 9);
        Assert.Equal(55 + 10 + 10 * 15 * 1.2, FinanceRules.MilitaryUpkeepPerMinute(sim, 1), 6);
        Assert.Equal(buildingUpkeep, FinanceRules.BuildingUpkeepPerMinute(sim, 1), 6);

        for (var i = 0; i < Ticks(121); i++) sim.Tick();
        var last = sim.State.Players[1].Finance.LastWindow;
        Assert.InRange(last.MilitaryUpkeep, 240, 250);
        Assert.True(last.Expenses >= last.MilitaryUpkeep + last.BuildingUpkeep);
    }

    [Fact]
    public void MilitaryCommands_RoundTripThroughTheSerializer()
    {
        IGameCommand[] commands =
        [
            new TrainUnitsCommand(5, "infantry", 3),
            new CancelTrainingCommand(5, 1),
            new HealUnitsCommand([1, 2], 7),
            new DismissUnitsCommand([3]),
            new SetGateOpenCommand(9, false),
        ];
        foreach (var cmd in commands)
            Assert.Equal(CommandSerializer.Serialize(cmd), CommandSerializer.Serialize(CommandSerializer.Deserialize(CommandSerializer.Serialize(cmd))));
    }
}

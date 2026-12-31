using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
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
using IslandEconomyRTS.Tests.Military;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-133: the AI gathers an attack force at war and takes enemy Trading Posts over land and by sea.</summary>
public class AiOffenseTests(ITestOutputHelper output)
{
    private sealed class Fixture
    {
        public required GameSimulation Sim { get; set; }
        public required AiState Ai { get; set; }
        public required AiDifficultyDefinition Diff { get; init; }
        public required int HomeId { get; init; }
        public required int TargetId { get; init; }
        public SettlementState Home => Sim.State.Settlements[HomeId];
        public SettlementState Target => Sim.State.Settlements[TargetId];
        public OffenseStage Stage => MediumAi.OffenseStageOf(Ai);
        public MediumAi Brain() => new(Sim, Ai, Diff);
        public void Decide() => Brain().ManageMilitary(Home);

        public List<UnitState> Force() => Sim.State.Units.Values
            .Where(u => Ai.Memory.ContainsKey(MediumAi.OffUnitPrefix + u.Id)).ToList();

        public bool RunUntil(Func<bool> done, double seconds)
        {
            var every = SimTime.SecondsToTicks(2);
            for (var i = 0; i < SimTime.SecondsToTicks(seconds); i++)
            {
                if (i % every == 0) Decide();
                if (done()) return true;
                Sim.Tick();
            }
            return done();
        }
    }

    private static ShipState Founder(GameSimulation sim, int player, double x, double y)
    {
        var ship = Sea.Spawn(sim, player, x, y);
        ship.Cargo[0].Resource = "wood"; ship.Cargo[0].Amount = 30;
        ship.Cargo[1].Resource = "tools"; ship.Cargo[1].Amount = 10;
        return ship;
    }

    private static SettlementState Found(GameSimulation sim, int player, double x, double y, TilePos origin, int rotation) =>
        Found(sim, player, Founder(sim, player, x, y), origin, rotation);

    private static SettlementState Found(GameSimulation sim, int player, ShipState ship, TilePos origin, int rotation)
    {
        var before = sim.State.Settlements.Keys.ToHashSet();
        Sea.Ok(sim, player, new FoundSettlementCommand(ship.Id, origin, rotation));
        var s = sim.State.Settlements.Values.Single(v => !before.Contains(v.Id));
        sim.State.Ships.Remove(ship.Id);
        return s;
    }

    private static SettlementState FoundSugar(GameSimulation sim, int player)
    {
        var ship = Founder(sim, player, Sea.SugarApproachX, Sea.SugarApproachY);
        var (origin, rotation) = Sea.SugarSite(sim, player, ship);
        return Found(sim, player, ship, origin, rotation);
    }

    private static SettlementState FoundSouth(GameSimulation sim, int player) =>
        Found(sim, player, 45.5, 66.5, Sites.SouthTradingPost, Sites.SouthTradingPostRotation);

    /// <summary>Player 1 on west_isle with a castle; player 2 has a home and a secondary settlement, the target.</summary>
    private static Fixture Setup(bool sea, string difficulty = "medium", bool war = true, bool instant = true, int warships = 0)
    {
        var sim = Troops.NewSim();
        var home = Sites.Settlement(sim);
        Sites.SetTradingPostTier(sim, home, sim.Content.Balance.TradingPostTiers.Count);
        var house = Eco.Force(sim, "pioneer_residence", Sites.Residence);
        house.Residence!.TierId = "settlers";
        house.Residence.Residents = 200;
        Eco.Force(sim, MediumAi.CastleId, Sites.InlandGrass);
        foreach (var res in new[] { "wood", "bricks", "tools", "cloth" }) home.Inventory[res] = 80;
        sim.State.Players[1].Treasury = 50_000;

        // The enemy home comes first so the later settlement counts as secondary.
        var enemyHome = sea ? FoundSouth(sim, 2) : FoundSugar(sim, 2);
        var target = sea ? FoundSugar(sim, 2) : FoundSouth(sim, 2);
        Assert.True(enemyHome.Id < target.Id);
        if (sea)
        {
            var yard = Eco.Force(sim, AiContentIds.Shipyard, new TilePos(56, 45));
            Sea.Ok(sim, 1, new PlaceRoadCommand([new TilePos(57, 43), new TilePos(57, 44)]));
            sim.Tick();
            Assert.True(yard.IsRoadConnected);
        }
        if (war) Sea.Ok(sim, 2, new DeclareWarCommand(1));
        var diff = sim.Content.FindAiDifficulty(difficulty)!;
        if (instant) diff = diff with { AttackDelaySeconds = 0, ReactionDelaySeconds = 0 };
        if (warships > 0) diff = diff with { Warships = warships };
        var ai = new AiState { PlayerId = 1, HomeSettlementId = home.Id, Phase = AiPhases.Develop, DifficultyId = difficulty };
        sim.State.AiStates[1] = ai;
        sim.DrainEvents();
        return new Fixture { Sim = sim, Ai = ai, Diff = diff, HomeId = home.Id, TargetId = target.Id };
    }

    /// <summary>Garrison plus the attack force next to the castle.</summary>
    private static void Army(Fixture f) =>
        Troops.Spawn(f.Sim, MediumAi.InfantryId, f.Brain().GarrisonTarget() + Math.Max(6, f.Diff.AttackForceSize), Troops.WestX, Troops.RowY);

    private void Dump(Fixture f)
    {
        foreach (var e in f.Ai.Log) output.WriteLine($"{e.Tick / 20}s {e.Text}");
    }

    private static void AssertClean(Fixture f) =>
        Assert.DoesNotContain(f.Ai.Memory.Keys, k => k.StartsWith("off", StringComparison.Ordinal) && k != MediumAi.OffCooldownKey);

    [Fact]
    public void The_attack_waits_for_the_delay_and_trains_extra_units()
    {
        var f = Setup(sea: false, instant: false);
        f.Decide();
        Assert.False(f.Brain().OffenseRunning());
        var rel = f.Sim.State.Diplomacy[DiplomacyRules.PairKey(1, 2)];
        rel.LastStatusChangeTick -= SimTime.SecondsToTicks(f.Diff.AttackDelaySeconds + f.Diff.ReactionDelaySeconds);
        f.Decide();
        Assert.Equal(OffenseStage.Gather, f.Stage);
        Assert.Equal(f.TargetId, f.Ai.Memory[MediumAi.OffTargetKey]);
        Assert.Equal(f.Brain().GarrisonTarget() + 6, f.Brain().ArmyTarget());
        Assert.Equal(33, f.Brain().SwordsToBuy(f.Home)); // 11 infantry × 3 swords
        f.Home.Inventory[MediumAi.SwordsId] = 40;
        f.Decide();
        Assert.Contains(f.Sim.State.Buildings.Values, b => b.Training is { Count: > 0 });
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void A_land_attack_conquers_an_undefended_trading_post_and_comes_home()
    {
        var f = Setup(sea: false);
        Army(f);
        f.Decide();
        f.Decide();
        Assert.Equal(OffenseStage.Siege, f.Stage);
        var force = f.Force();
        Assert.Equal(6, force.Count);
        Assert.All(force, u => Assert.Equal(UnitOrderKind.AttackMove, u.Orders[^1].Kind));
        var e = Assert.Single(f.Sim.PendingEvents, x => x.Type == SimEventType.AiInvasionLaunched);
        Assert.Equal((2, f.Target.TradingPostBuildingId, 1L), (e.PlayerId, e.EntityId, e.Value));

        var conquered = f.RunUntil(() => f.Target.OwnerId == 1, 180);
        Dump(f);
        Assert.True(conquered, "trading post not conquered");
        Assert.True(f.RunUntil(() => f.Stage == OffenseStage.Idle, 120), "force did not come home");
        Assert.True(f.Ai.Memory.ContainsKey(MediumAi.OffCooldownKey));
        AssertClean(f);
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void A_sea_attack_builds_a_transport_and_lands_the_force()
    {
        var f = Setup(sea: true);
        Army(f);
        var landed = f.RunUntil(() => f.Stage == OffenseStage.Siege, 300);
        Dump(f);
        Assert.True(landed, $"force did not land ({f.Stage})");
        var ship = f.Sim.State.Ships[(int)f.Ai.Memory[MediumAi.OffShipKey]];
        Assert.Equal(MediumAi.TransportId, ship.DefId);
        var island = f.Sim.Map.GetIslandIndex(f.Target.IslandId);
        Assert.All(f.Force(), u => Assert.Equal(island, UnitRules.IslandIndex(f.Sim, u)));
        Assert.True(f.RunUntil(() => f.Target.OwnerId == 1, 180), "trading post not conquered");
        var home = f.RunUntil(() => f.Stage == OffenseStage.Idle, 300);
        Dump(f);
        Assert.True(home, "force did not sail home");
        var homeIsland = f.Sim.Map.GetIslandIndex(f.Home.IslandId);
        Assert.All(f.Sim.State.Units.Values.Where(u => u.OwnerId == 1), u => Assert.Equal(homeIsland, UnitRules.IslandIndex(f.Sim, u)));
        AssertClean(f);
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void Blocking_towers_are_attacked_first()
    {
        var f = Setup(sea: false);
        var post = f.Sim.State.Buildings[f.Target.TradingPostBuildingId];
        var def = f.Sim.Content.GetBuilding("watchtower");
        var tower = ConstructionRules.CreateBuilding(f.Sim, def, 2, f.TargetId, new TilePos(post.Origin.X + 4, post.Origin.Y - 4), 0);
        if (tower.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(f.Sim, tower, def, emit: false);
        f.Sim.Grid.UpdateConnectivityFlags();
        Army(f);
        f.Decide();
        f.Decide();
        Assert.Equal(OffenseStage.Siege, f.Stage);
        Assert.All(f.Force(), u => Assert.Equal(tower.Id, u.AttackTargetBuildingId));
    }

    [Fact]
    public void Heavy_losses_send_the_force_home()
    {
        var f = Setup(sea: false);
        Army(f);
        f.Decide();
        f.Decide();
        for (var i = 0; i < 100; i++) f.Sim.Tick();
        var force = f.Force();
        foreach (var u in force.Take(4)) f.Sim.State.Units.Remove(u.Id);
        f.Decide();
        Assert.Equal(OffenseStage.Return, f.Stage);
        Assert.Equal(2, f.Ai.Memory.Keys.Count(k => k.StartsWith(MediumAi.OffUnitPrefix, StringComparison.Ordinal)));
        Assert.True(f.RunUntil(() => f.Stage == OffenseStage.Idle, 120));
        Assert.Equal(2, f.Target.OwnerId);
        AssertClean(f);
    }

    [Fact]
    public void Peace_ends_the_attack()
    {
        var f = Setup(sea: false);
        Army(f);
        f.Decide();
        f.Decide();
        f.Sim.State.Diplomacy[DiplomacyRules.PairKey(1, 2)].Status = DiplomaticStatus.Peace;
        f.Decide();
        Assert.True(f.Stage is OffenseStage.Return or OffenseStage.Idle);
        Assert.True(f.RunUntil(() => f.Stage == OffenseStage.Idle, 120));
        AssertClean(f);
    }

    [Fact]
    public void No_attack_in_peaceful_mode_or_on_easy()
    {
        var easy = Setup(sea: false, difficulty: "easy");
        Army(easy);
        easy.RunUntil(() => easy.Stage != OffenseStage.Idle, 20);
        Assert.Equal(OffenseStage.Idle, easy.Stage);

        var peaceful = Setup(sea: false);
        Army(peaceful);
        peaceful.Sim.State.Match.PeacefulMode = true;
        peaceful.RunUntil(() => peaceful.Stage != OffenseStage.Idle, 20);
        Assert.Equal(OffenseStage.Idle, peaceful.Stage);
        Assert.Equal(0, peaceful.Ai.CommandsIssued);
    }

    [Fact]
    public void Medium_spares_enemy_home_islands_and_hard_does_not()
    {
        var f = Setup(sea: false);
        SettlementTransfer.Transfer(f.Sim, f.Target, 1);
        f.Decide();
        Assert.Equal(OffenseStage.Idle, f.Stage);
        var hard = f.Sim.Content.FindAiDifficulty("hard")! with { AttackDelaySeconds = 0, ReactionDelaySeconds = 0 };
        new MediumAi(f.Sim, f.Ai, hard).ManageMilitary(f.Home);
        Assert.Equal(OffenseStage.Gather, f.Stage);
    }

    [Fact]
    public void A_save_during_the_transport_continues_identically()
    {
        var f = Setup(sea: true);
        Army(f);
        var ship = GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(MediumAi.TransportId), 1, 62.5, 42.5, 0);
        Assert.True(f.RunUntil(() => f.Stage == OffenseStage.Land, 120), $"not sailing ({f.Stage})");
        Assert.Equal(6, ship.EmbarkedCount);
        for (var i = 0; i < 40; i++) f.Sim.Tick();

        var loaded = Troops.Reload(f.Sim);
        var g = new Fixture { Sim = loaded, Ai = loaded.State.AiStates[1], Diff = f.Diff, HomeId = f.HomeId, TargetId = f.TargetId };
        Assert.Equal(OffenseStage.Land, g.Stage);
        Assert.Equal(f.Ai.Memory.ToList(), g.Ai.Memory.ToList());
        for (var i = 0; i < 20; i++)
        {
            f.Decide();
            g.Decide();
            for (var t = 0; t < 40; t++) { f.Sim.Tick(); g.Sim.Tick(); }
        }
        Assert.Equal(f.Stage, g.Stage);
        Assert.Equal(f.Ai.Memory.ToList(), g.Ai.Memory.ToList());
        Assert.Equal(Troops.UnitsJson(f.Sim), Troops.UnitsJson(g.Sim));
        Assert.True(g.RunUntil(() => g.Target.OwnerId == 1, 180), "loaded attack did not conquer");
    }

    [Fact]
    public void A_sunk_transport_ends_the_attack()
    {
        var f = Setup(sea: true);
        Army(f);
        var ship = GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(MediumAi.TransportId), 1, 62.5, 42.5, 0);
        Assert.True(f.RunUntil(() => f.Stage == OffenseStage.Land, 120));
        EmbarkRules.KillPassengers(f.Sim, ship, 0);
        f.Sim.State.Ships.Remove(ship.Id);
        f.Decide();
        Assert.Equal(OffenseStage.Idle, f.Stage);
        AssertClean(f);
    }

    /// <summary>DD-158/DD-159: every shore tile of the target island on which somebody could land gets a palisade of the enemy.</summary>
    private static List<BuildingState> WallTheShore(Fixture f)
    {
        var sim = f.Sim;
        var island = f.Sim.Map.GetIslandIndex(f.Target.IslandId);
        var land = LandNavigation.For(sim);
        var water = WaterNavigation.For(sim);
        var shore = new List<TilePos>();
        for (var y = 0; y < sim.Map.Height; y++)
        for (var x = 0; x < sim.Map.Width; x++)
        {
            var p = new TilePos(x, y);
            if (sim.Map.GetIslandIndex(p) == island && land.IsPassable(p, 1)
                && TilePos.AllNeighbours.Any(d => water.IsNavigable(new TilePos(x + d.X, y + d.Y)))) shore.Add(p);
        }
        var def = sim.Content.GetBuilding("palisade");
        var walls = new List<BuildingState>();
        foreach (var p in shore)
        {
            var b = ConstructionRules.CreateBuilding(sim, def, 2, f.TargetId, p, 0);
            if (b.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, b, def, emit: false);
            walls.Add(b);
        }
        sim.Grid.UpdateConnectivityFlags();
        return walls;
    }

    private static ShipState Warship(Fixture f, int cannons)
    {
        var ship = GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(MediumAi.WarshipId), 1, 63.5, 44.5, 0);
        ship.MountedCannons = cannons;
        return ship;
    }

    [Fact]
    public void Warships_open_a_breach_in_a_walled_shore_and_the_force_lands_there()
    {
        var f = Setup(sea: true, warships: 1);
        Army(f);
        GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(MediumAi.TransportId), 1, 62.5, 42.5, 0);
        Warship(f, 8);
        var walls = WallTheShore(f);
        var ordered = f.RunUntil(() => f.Ai.Memory.ContainsKey(MediumAi.OffBreachKey), 180);
        Dump(f);
        Assert.True(ordered, $"no breach ordered ({f.Stage})");
        var first = (int)f.Ai.Memory[MediumAi.OffBreachKey];
        Assert.Contains(walls, w => w.Id == first);

        // A save in the middle of the bombardment goes on in the same way.
        var loaded = Troops.Reload(f.Sim);
        var g = new Fixture { Sim = loaded, Ai = loaded.State.AiStates[1], Diff = f.Diff, HomeId = f.HomeId, TargetId = f.TargetId };
        foreach (var run in new[] { f, g })
        {
            var landed = run.RunUntil(() => run.Stage == OffenseStage.Siege, 300);
            Dump(run);
            Assert.True(landed, $"force did not land ({run.Stage})");
            Assert.True(run.Sim.State.Buildings[first].IsRuin);
            Assert.InRange(run.Sim.State.Buildings.Values.Count(b => b.DefId == "palisade" && b.IsRuin), 1, 3);
            Assert.DoesNotContain(MediumAi.OffBreachKey, run.Ai.Memory.Keys);
            Assert.True(run.RunUntil(() => run.Target.OwnerId == 1, 240), "trading post not conquered");
            Assert.Equal(0, run.Ai.CommandsRejected);
        }
        Assert.Equal(f.Sim.State.Tick, g.Sim.State.Tick);
        Assert.Equal(Troops.UnitsJson(f.Sim), Troops.UnitsJson(g.Sim));
    }

    /// <summary>A closed ring of walls with one gate around the Trading Post, at a distance of one tile.</summary>
    [Fact]
    public void A_walled_trading_post_with_a_gate_is_broken_open_over_land()
    {
        var f = Setup(sea: false);
        Army(f);
        var sim = f.Sim;
        var post = sim.State.Buildings[f.Target.TradingPostBuildingId];
        var gate = false;
        var before = LandNavigation.For(sim);
        var free = Enumerable.Range(0, sim.Map.Width * sim.Map.Height).Select(i => before.IsPassable(new TilePos(i % sim.Map.Width, i / sim.Map.Width), 1)).ToArray();
        bool Free(int x, int y) => free[y * sim.Map.Width + x];
        var pieces = new List<BuildingState>();
        for (var y = post.Origin.Y - 2; y <= post.Origin.Y + 4; y++)
        for (var x = post.Origin.X - 2; x <= post.Origin.X + 4; x++)
        {
            var p = new TilePos(x, y);
            if (x != post.Origin.X - 2 && x != post.Origin.X + 4 && y != post.Origin.Y - 2 && y != post.Origin.Y + 4) continue;
            if (!LandNavigation.For(sim).IsPassable(p, 1)) continue;
            // The gate stands in a straight run with free ground on both sides.
            var here = !gate && y == post.Origin.Y - 2 && x == post.Origin.X + 1 && Free(x, y - 1) && Free(x, y + 1);
            gate |= here;
            var def = sim.Content.GetBuilding(here ? "wooden_gate" : "palisade");
            var b = ConstructionRules.CreateBuilding(sim, def, 2, f.TargetId, p, 0);
            if (b.Construction != ConstructionState.Completed) ConstructionRules.OnCompleted(sim, b, def, emit: false);
            pieces.Add(b);
        }
        sim.Grid.UpdateConnectivityFlags();
        Assert.True(gate, "no place for the gate");
        var conquered = f.RunUntil(() => f.Target.OwnerId == 1, 300);
        Dump(f);
        Assert.True(conquered, $"trading post not conquered ({f.Stage})");
        Assert.InRange(pieces.Count(b => b.IsRuin), 1, 2);
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void Without_a_warship_nobody_sails_to_a_walled_shore()
    {
        var f = Setup(sea: true);
        Army(f);
        GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(MediumAi.TransportId), 1, 62.5, 42.5, 0);
        Assert.NotNull(f.Brain().ChooseTarget(f.Sim.State.Buildings.Values.First(b => b.OwnerId == 1 && b.DefId == MediumAi.CastleId)));
        WallTheShore(f);
        f.RunUntil(() => f.Stage != OffenseStage.Idle, 20);
        Assert.Equal(OffenseStage.Idle, f.Stage);
        Assert.All(f.Sim.State.Units.Values, u => Assert.Equal(0, u.EmbarkedShipId));
    }

    [Fact]
    public void Losing_the_last_warship_before_the_breach_brings_the_force_home()
    {
        var f = Setup(sea: true, warships: 1);
        Army(f);
        GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(MediumAi.TransportId), 1, 62.5, 42.5, 0);
        var warship = Warship(f, 8);
        WallTheShore(f);
        var ordered = f.RunUntil(() => f.Ai.Memory.ContainsKey(MediumAi.OffBreachKey), 180);
        Dump(f);
        Assert.True(ordered, $"no breach ordered ({f.Stage})");
        f.Sim.State.Ships.Remove(warship.Id);
        f.Decide();
        Assert.Equal(OffenseStage.Return, f.Stage);
        Assert.True(f.RunUntil(() => f.Stage == OffenseStage.Idle, 300), "force did not come home");
        AssertClean(f);
    }

    [Fact]
    public void Hard_keeps_a_scaled_standing_army_and_reacts_after_its_delay()
    {
        var f = Setup(sea: false, difficulty: "hard", war: false, instant: false);
        Assert.Equal(6, f.Brain().GarrisonTarget()); // 5 × 1.25
        f.Home.Inventory[MediumAi.SwordsId] = 30;
        f.Decide();
        Assert.Contains(f.Sim.State.Buildings.Values, b => b.Training is { Count: > 0 });

        var unit = Troops.Spawn(f.Sim, MediumAi.InfantryId, 1, Troops.WestX, Troops.RowY)[0];
        Sea.Ok(f.Sim, 2, new DeclareWarCommand(1));
        var enemy = Troops.Spawn(f.Sim, MediumAi.InfantryId, 1, 55.5, 41.5, owner: 2)[0];
        Sea.Ok(f.Sim, 2, new HoldUnitsCommand([enemy.Id]));
        f.Decide();
        Assert.DoesNotContain(unit.Orders, o => o.Kind == UnitOrderKind.AttackMove);
        f.Ai.Memory["milThreat"] -= SimTime.SecondsToTicks(f.Diff.ReactionDelaySeconds);
        f.Decide();
        Assert.Contains(unit.Orders, o => o.Kind == UnitOrderKind.AttackMove);
    }

    [Fact]
    public void Warships_are_built_armed_and_patrol()
    {
        var f = Setup(sea: true, difficulty: "hard", war: false);
        f.Home.Inventory["cannons"] = 8;
        var ok = f.RunUntil(() => f.Sim.State.Ships.Values.Any(s => s.OwnerId == 1 && s.DefId == MediumAi.WarshipId
            && s.MountedCannons == 8 && s.Orders.Count > 0 && s.Orders[0].Kind == ShipOrderKind.Patrol), 240);
        Dump(f);
        Assert.True(ok, "no patrolling warship");
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void Surplus_units_are_dismissed_after_a_war_when_the_balance_is_negative()
    {
        var f = Setup(sea: false, war: false);
        Army(f);
        f.Sim.State.Players[1].Finance.LastWindow.MilitaryUpkeep = 100;
        f.Decide();
        Assert.Equal(f.Brain().GarrisonTarget(), UnitRules.CountUnits(f.Sim.State, 1));
    }

    [Fact]
    public void The_adaptive_mix_counters_the_enemy()
    {
        var f = Setup(sea: false, difficulty: "unbeatable");
        var post = f.Sim.State.Buildings[f.Target.TradingPostBuildingId];
        Troops.Spawn(f.Sim, MediumAi.CannoneerId, 2, post.Origin.X + 0.5, post.Origin.Y - 3.5, owner: 2);
        Assert.Equal(MediumAi.CavalryId, f.Brain().CounterUnit()?.Id);
    }
}

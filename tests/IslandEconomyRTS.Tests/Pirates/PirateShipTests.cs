using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-6): pirate ship behaviour (patrol, hunt, leash, raids, loot, return) and the nest's building
/// repairs and stage III towers.</summary>
public class PirateShipTests
{
    private sealed record Fixture(GameSimulation Sim, PirateCrewState Crew, SettlementState Home, SettlementState Colony);

    /// <summary>Player 1 with a home settlement (west_isle) and a colony (sugar_isle); an active crew without nest whose
    /// revier is centred on the colony and that knows both islands. All player ships are removed.</summary>
    private static Fixture Setup()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.Match.PirateMode = PirateMode.Normal;
        PirateRules.EnsureCrews(sim.State, sim.Content, Math.Max(sim.Map.Width, sim.Map.Height));
        var (home, colony, _) = Sea.TwoSettlements(sim);
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId > 0).Select(s => s.Id).ToList()) sim.State.Ships.Remove(id);
        var crew = sim.State.PirateCrews[0];
        crew.Status = PirateCrewStatus.Active;
        crew.HasRevier = true;
        (crew.RevierX, crew.RevierY) = KontorCentre(sim, colony);
        crew.ExploredIslands[home.IslandId] = 0;
        crew.ExploredIslands[colony.IslandId] = 0;
        return new Fixture(sim, crew, home, colony);
    }

    private static (double X, double Y) KontorCentre(GameSimulation sim, SettlementState s)
    {
        var kontor = sim.State.Buildings[s.TradingPostBuildingId];
        var def = sim.Content.GetBuilding(kontor.DefId);
        return Footprint.Center(kontor.Origin, def.Footprint.Width, def.Footprint.Height, kontor.Rotation);
    }

    private static ShipState SpawnPirate(Fixture f, double x, double y, int cannons = 3)
    {
        var ship = GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(f.Sim.Content.Pirates.Wave.PirateShipId), f.Crew.Id, x, y, 0);
        ship.MountedCannons = cannons;
        return ship;
    }

    private static ShipState SpawnPlayerShip(Fixture f, string defId, double x, double y, int cannons = 0)
    {
        var ship = GameSimulation.CreateShip(f.Sim.State, f.Sim.Content.GetShip(defId), 1, x, y, 0);
        ship.MountedCannons = cannons;
        return ship;
    }

    private static HarbourInfo Harbour(Fixture f, SettlementState s)
    {
        Assert.True(MaritimeRules.TryGetHarbour(f.Sim, s.Id, out var h));
        return h;
    }

    /// <summary>Runs ticks and collects every event until the condition holds.</summary>
    private static bool RunCollecting(GameSimulation sim, List<SimEvent> events, Func<bool> condition, int maxTicks)
    {
        sim.DrainEvents();
        for (var i = 0; i < maxTicks; i++)
        {
            if (condition()) return true;
            sim.Tick();
            events.AddRange(sim.DrainEvents());
        }
        return condition();
    }

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    [Fact]
    public void Fixture_has_a_home_island_and_a_secondary_island()
    {
        var f = Setup();
        Assert.True(PirateRaidRules.IsHomeIsland(f.Sim, f.Home));
        Assert.False(PirateRaidRules.IsHomeIsland(f.Sim, f.Colony));
    }

    [Fact]
    public void Raid_warns_plunders_a_quarter_of_each_good_and_conserves_goods()
    {
        var f = Setup();
        f.Colony.Inventory.Clear();
        f.Colony.Inventory["wood"] = 40;
        f.Colony.Inventory["tools"] = 21;
        f.Colony.Inventory["food"] = 12;
        var before = f.Colony.Inventory.ToDictionary(kv => kv.Key, kv => kv.Value);
        var pirate = SpawnPirate(f, Sea.SugarApproachX - 3, Sea.SugarApproachY);

        var events = new List<SimEvent>();
        Assert.True(RunCollecting(f.Sim, events, () => events.Any(e => e.Type == SimEventType.PirateRaid), Ticks(120)), "no raid");
        var warning = events.FindIndex(e => e.Type == SimEventType.PirateRaidWarning && e.EntityId == f.Colony.Id && e.Value == f.Crew.Id && e.PlayerId == 1);
        var raid = events.FindIndex(e => e.Type == SimEventType.PirateRaid && e.EntityId == f.Colony.Id && e.Value == f.Crew.Id);
        Assert.InRange(warning, 0, raid - 1);
        Assert.Single(events, e => e.Type == SimEventType.PirateRaidWarning);

        Assert.Equal(10, pirate.CargoAmount("wood"));
        Assert.Equal(5, pirate.CargoAmount("tools"));
        Assert.Equal(3, pirate.CargoAmount("food"));
        foreach (var (res, amount) in before) Assert.Equal(amount, f.Colony.GetAmount(res) + pirate.CargoAmount(res));
        Assert.Equal(1, f.Crew.RaidCursorPlayerId);
        Assert.True(f.Crew.NextRaidTick > f.Sim.State.Tick);
        Assert.Equal(PirateShipTask.Patrol, pirate.PirateTask); // no nest to return to
    }

    [Fact]
    public void Raid_takes_valuable_goods_first_when_the_cargo_is_short()
    {
        var f = Setup();
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        pirate.Cargo[0].Resource = "wood";
        pirate.Cargo[0].Amount = 50;
        pirate.Cargo[1].Resource = "wood";
        pirate.Cargo[1].Amount = 50;
        f.Colony.Inventory.Clear();
        f.Colony.Inventory["wood"] = 40;
        f.Colony.Inventory["tools"] = 40;
        var taken = PirateLootRules.Plunder(f.Sim, pirate, f.Colony, 0.25);
        var first = PirateNestRules.GoodValue(f.Sim.Content, "tools") > PirateNestRules.GoodValue(f.Sim.Content, "wood") ? "tools" : "wood";
        var other = first == "tools" ? "wood" : "tools";
        // The one free slot takes the more valuable good; the other no longer fits.
        Assert.Equal([(first, 10)], taken);
        Assert.Equal(30, f.Colony.GetAmount(first));
        Assert.Equal(40, f.Colony.GetAmount(other));
        Assert.Equal(first == "wood" ? 110 : 100, pirate.CargoAmount("wood"));
    }

    [Fact]
    public void Home_islands_are_raided_only_under_contract_and_defended_targets_are_skipped()
    {
        var f = Setup();
        var (hx, hy) = KontorCentre(f.Sim, f.Home);
        var (cx, cy) = KontorCentre(f.Sim, f.Colony);
        var half = Math.Sqrt((hx - cx) * (hx - cx) + (hy - cy) * (hy - cy)) / 2;
        Assert.True(half < f.Sim.Content.Pirates.RevierRadius, "both settlements must fit one revier");
        (f.Crew.RevierX, f.Crew.RevierY) = ((hx + cx) / 2, (hy + cy) / 2);
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        var ctx = new PirateRaidRules.Context(f.Sim);

        Assert.Equal(f.Colony.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);

        var harbour = Harbour(f, f.Colony);
        var guard = SpawnPlayerShip(f, "small_warship", harbour.DockX, harbour.DockY, cannons: 4);
        Assert.True(PirateRaidRules.IsDefended(f.Sim, f.Colony, ctx));
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)); // the home island is off limits

        f.Crew.Contracts.Add(new PirateContractState { PlayerId = 2, TargetPlayerId = 1, ExpiresTick = f.Sim.State.Tick + 100 });
        Assert.Equal(f.Home.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);

        // Undefended again: both qualify, the nearer colony wins (same owner, same defence).
        f.Sim.State.Ships.Remove(guard.Id);
        Assert.Equal(f.Colony.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);

        f.Crew.Tributes.Add(new PirateContractState { PlayerId = 1, ExpiresTick = f.Sim.State.Tick + 100 });
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx));
    }

    [Fact]
    public void Unexplored_islands_are_not_raided()
    {
        var f = Setup();
        f.Crew.ExploredIslands.Remove(f.Colony.IslandId);
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, new PirateRaidRules.Context(f.Sim)));
    }

    [Fact]
    public void An_intact_tower_covering_the_dock_defends_the_kontor()
    {
        var f = Setup();
        var harbour = Harbour(f, f.Colony);
        var def = f.Sim.Content.GetBuilding("watchtower");
        TilePos? site = null;
        for (var dy = -6; dy <= 6 && site is null; dy++)
        for (var dx = -6; dx <= 6 && site is null; dx++)
        {
            var o = new TilePos(harbour.DockTile.X + dx, harbour.DockTile.Y + dy);
            var ok = true;
            for (var y = 0; y < 2 && ok; y++)
            for (var x = 0; x < 2 && ok; x++)
            {
                var t = o.Offset(x, y);
                ok = f.Sim.Map.InBounds(t) && f.Sim.State.TerritorySettlement[f.Sim.Map.Index(t)] == f.Colony.Id && f.Sim.Grid.IsFree(f.Sim.Map.Index(t));
            }
            if (ok) site = o;
        }
        Assert.NotNull(site);
        var tower = ConstructionRules.CreateBuilding(f.Sim, def, 1, f.Colony.Id, site.Value, 0);
        Assert.False(PirateRaidRules.IsDefended(f.Sim, f.Colony, new PirateRaidRules.Context(f.Sim))); // under construction
        tower.Construction = ConstructionState.Completed;
        Assert.True(PirateRaidRules.IsDefended(f.Sim, f.Colony, new PirateRaidRules.Context(f.Sim)));
        tower.Enabled = false;
        Assert.False(PirateRaidRules.IsDefended(f.Sim, f.Colony, new PirateRaidRules.Context(f.Sim)));
    }

    [Fact]
    public void Raid_is_aborted_when_an_armed_ship_guards_the_kontor()
    {
        var f = Setup();
        var pirate = SpawnPirate(f, Sea.SugarApproachX - 2, Sea.SugarApproachY);
        f.Colony.Inventory["wood"] = 40;
        var events = new List<SimEvent>();
        Assert.True(RunCollecting(f.Sim, events, () => pirate.PirateTask == PirateShipTask.Raid, Ticks(5)));
        var harbour = Harbour(f, f.Colony);
        SpawnPlayerShip(f, "small_warship", harbour.DockX, harbour.DockY, cannons: 4);
        Assert.True(RunCollecting(f.Sim, events, () => events.Any(e => e.Type == SimEventType.PirateRaidAborted), Ticks(5)), "raid not aborted");
        Assert.Contains(events, e => e.Type == SimEventType.PirateRaidAborted && e.EntityId == f.Colony.Id && e.Value == f.Crew.Id && e.PlayerId == 1);
        Assert.DoesNotContain(events, e => e.Type == SimEventType.PirateRaid);
        Assert.NotEqual(PirateShipTask.Raid, pirate.PirateTask);
        Assert.Equal(40, f.Colony.GetAmount("wood"));
    }

    [Fact]
    public void Hunters_prefer_unarmed_ships_and_respect_tribute()
    {
        var f = Setup();
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        var armed = SpawnPlayerShip(f, "small_warship", pirate.X - 2, pirate.Y, cannons: 4);
        var trader = SpawnPlayerShip(f, "small_trading_ship", pirate.X - 6, pirate.Y);
        Assert.Equal(trader.Id, PirateShipSystem.FindHuntTarget(f.Sim, f.Crew, pirate)?.Id);
        trader.SurrenderedUntilTick = f.Sim.State.Tick + 100;
        Assert.Equal(armed.Id, PirateShipSystem.FindHuntTarget(f.Sim, f.Crew, pirate)?.Id);
        f.Crew.Tributes.Add(new PirateContractState { PlayerId = 1, ExpiresTick = f.Sim.State.Tick + 100 });
        Assert.Null(PirateShipSystem.FindHuntTarget(f.Sim, f.Crew, pirate));
    }

    [Fact]
    public void Hunt_ends_at_the_leash_and_the_ship_returns_to_patrol()
    {
        var f = Setup();
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        var prey = SpawnPlayerShip(f, "small_trading_ship", pirate.X - 5, pirate.Y);
        prey.Health = 10_000; // survives the broadsides
        prey.AutoSurrender = false;
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Hunt, Ticks(3)));
        Assert.Equal(prey.Id, pirate.PirateTargetId);

        // The prey escapes beyond revier radius + leash margin.
        var p = f.Sim.Content.Pirates;
        var nav = WaterNavigation.For(f.Sim);
        TilePos? far = null;
        for (var r = p.RevierRadius + p.Behaviour.LeashMargin + 2; far is null && r < 400; r += 4)
        for (var a = 0; a < 16 && far is null; a++)
        {
            var t = WaterNavigation.TileAt(f.Crew.RevierX + Math.Cos(a * Math.PI / 8) * r, f.Crew.RevierY + Math.Sin(a * Math.PI / 8) * r);
            if (nav.IsNavigable(t)) far = t;
        }
        Assert.NotNull(far);
        prey.X = far.Value.X + 0.5;
        prey.Y = far.Value.Y + 0.5;
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Patrol, Ticks(2)));
        Assert.Equal(0, pirate.AttackTargetShipId);
        Assert.True(pirate.Orders.Count == 0 || pirate.Orders[0].Kind == ShipOrderKind.Move);
        Assert.All(pirate.Orders, o => Assert.True(PirateShipSystem.InRevier(f.Sim, f.Crew, o.TargetX, o.TargetY, 0)));
    }

    [Fact]
    public void A_surrendered_target_is_boarded_and_its_cargo_taken_without_sinking_it()
    {
        var f = Setup();
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        var prey = SpawnPlayerShip(f, "small_trading_ship", pirate.X - 3, pirate.Y);
        MaritimeRules.AddCargo(prey, f.Sim.Content.GetShip(prey.DefId), "tools", 30);
        MaritimeRules.AddCargo(prey, f.Sim.Content.GetShip(prey.DefId), "wood", 120);
        pirate.PirateTask = PirateShipTask.Hunt;
        pirate.PirateTargetId = prey.Id;
        prey.SurrenderedUntilTick = f.Sim.State.Tick + Ticks(180);
        var health = prey.Health;
        var events = new List<SimEvent>();
        Assert.True(RunCollecting(f.Sim, events, () => pirate.PirateTask != PirateShipTask.Hunt, Ticks(10)));

        Assert.True(f.Sim.State.Ships.ContainsKey(prey.Id));
        Assert.Equal(health, prey.Health);
        Assert.Equal(30, pirate.CargoAmount("tools") + prey.CargoAmount("tools"));
        Assert.Equal(120, pirate.CargoAmount("wood") + prey.CargoAmount("wood"));
        var toolsFirst = PirateNestRules.GoodValue(f.Sim.Content, "tools") > PirateNestRules.GoodValue(f.Sim.Content, "wood");
        Assert.Equal(toolsFirst ? (30, 100) : (0, 120), (pirate.CargoAmount("tools"), pirate.CargoAmount("wood")));
        Assert.Contains(events, e => e.Type == SimEventType.PirateShipPlundered && e.EntityId == prey.Id && e.PlayerId == 1 && e.Value == f.Crew.Id);
    }

    [Fact]
    public void Ship_tasks_continue_identically_after_a_save()
    {
        var f = Setup();
        PirateRevier.EnsureComputed(f.Sim); // as loading does: the hand-made crew gets its island list
        f.Colony.Inventory["wood"] = 40;
        var pirate = SpawnPirate(f, Sea.SugarApproachX - 3, Sea.SugarApproachY);
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Raid && pirate.PirateTaskTicks > 0, Ticks(60)));
        var copy = GameSimulation.FromState(f.Sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(f.Sim.State)));
        var copyPirate = copy.State.Ships[pirate.Id];
        Assert.Equal((pirate.PirateTask, pirate.PirateTargetId, pirate.PirateTaskTicks, pirate.PirateWarned),
            (copyPirate.PirateTask, copyPirate.PirateTargetId, copyPirate.PirateTaskTicks, copyPirate.PirateWarned));
        f.Sim.RunTicks(Ticks(60));
        copy.RunTicks(Ticks(60));
        Assert.Equal((pirate.X, pirate.Y, pirate.PirateTask, pirate.CargoAmount("wood")), (copyPirate.X, copyPirate.Y, copyPirate.PirateTask, copyPirate.CargoAmount("wood")));
        Assert.Equal(f.Crew.NextRaidTick, copy.State.PirateCrews[0].NextRaidTick);
        Assert.Equal(f.Sim.State.PirateRng.State, copy.State.PirateRng.State);
    }

    // ---------------------------------------------------------------- with a nest

    private const int MaxFoundingTicks = 30_000;

    private static readonly Lazy<byte[]> FoundedSave = new(() =>
    {
        var config = MatchConfigs.QuickPlay("Tester", 42);
        config.DisastersEnabled = false;
        config.PirateMode = PirateMode.Normal;
        config.DevMode = true;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        Sea.Ok(sim, 1, new DevSpawnPirateCrewCommand());
        var crew = sim.State.PirateCrews[0];
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId != 0, MaxFoundingTicks), "nest was not founded");
        return SaveGameSerializer.SerializeState(sim.State);
    });

    private sealed record NestFixture(GameSimulation Sim, PirateCrewState Crew, SettlementState Nest, BuildingState Kontor);

    /// <summary>Quick Play (seed 42) right after crew -1 founded its nest (built once per test run).</summary>
    internal static GameSimulation FoundedSim() => GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(FoundedSave.Value));

    private static NestFixture Founded()
    {
        var sim = FoundedSim();
        var crew = sim.State.PirateCrews[0];
        var kontor = sim.State.Buildings[crew.NestBuildingId];
        return new NestFixture(sim, crew, sim.State.Settlements[kontor.SettlementId], kontor);
    }

    private static void Step(NestFixture f)
    {
        f.Crew.NextNestStepTick = 1;
        f.Sim.Tick();
    }

    private static void Rich(NestFixture f)
    {
        f.Crew.Treasury = 100_000;
        foreach (var res in new[] { "wood", "tools", "cannons", "food", "cloth" }) f.Nest.Inventory[res] = f.Nest.Capacity;
    }

    [Fact]
    public void Returning_ship_unloads_loot_into_the_nest_and_keeps_what_does_not_fit()
    {
        var f = Founded();
        var ship = f.Sim.State.Ships.Values.First(s => s.OwnerId == f.Crew.Id && s.DefId == f.Sim.Content.Pirates.Wave.PirateShipId);
        foreach (var slot in ship.Cargo) { slot.Resource = null; slot.Amount = 0; }
        var def = f.Sim.Content.GetShip(ship.DefId);
        MaritimeRules.AddCargo(ship, def, "cloth", 30);
        MaritimeRules.AddCargo(ship, def, "wood", 20);
        f.Crew.Treasury = 0; // the nest builds nothing meanwhile
        f.Nest.Inventory["wood"] = f.Nest.Capacity - 5;
        f.Nest.Inventory.Remove("cloth");
        ship.Health = def.MaxHealth;
        ship.PirateTask = PirateShipTask.Return;
        MaritimeRules.StopShip(ship, manual: false);
        Assert.True(Sea.RunUntil(f.Sim, () => ship.PirateTask == PirateShipTask.Patrol, Ticks(240)), "ship did not finish its return");
        Assert.Equal((30, 0), (f.Nest.GetAmount("cloth"), ship.CargoAmount("cloth")));
        Assert.Equal((f.Nest.Capacity, 15), (f.Nest.GetAmount("wood"), ship.CargoAmount("wood")));
    }

    /// <summary>Runs up to <paramref name="maxTicks"/>, refilling the nest every second, until the condition holds.</summary>
    private static bool RunRich(NestFixture f, Func<bool> condition, int maxTicks)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            if (condition()) return true;
            if (i % SimConstants.TicksPerSecond == 0) Rich(f);
            f.Sim.Tick();
        }
        return condition();
    }

    [Fact]
    public void Badly_damaged_ship_retreats_to_the_nest_and_waits_for_its_repair()
    {
        var f = Founded();
        Rich(f);
        var ship = f.Sim.State.Ships.Values.First(s => s.OwnerId == f.Crew.Id && s.DefId == f.Sim.Content.Pirates.Wave.PirateShipId);
        var def = f.Sim.Content.GetShip(ship.DefId);
        ship.Health = (int)(def.MaxHealth * 0.2);
        Assert.True(Sea.RunUntil(f.Sim, () => ship.PirateTask == PirateShipTask.Return, Ticks(2)));
        Assert.True(RunRich(f, () => ship.Health >= def.MaxHealth, Ticks(1200)), $"ship was not repaired ({ship.Health}, {ship.PirateTask})");
        Assert.True(Sea.RunUntil(f.Sim, () => ship.PirateTask == PirateShipTask.Patrol, Ticks(2)));
    }

    [Fact]
    public void Nest_repairs_damaged_buildings_from_its_stock_and_treasury()
    {
        var f = Founded();
        var def = f.Sim.Content.GetBuilding(f.Kontor.DefId);
        f.Kontor.Damage = def.Defense!.MaxHealth / 2;
        f.Crew.Treasury = 0;
        f.Nest.Inventory.Clear();
        Step(f);
        Assert.False(BuildingCombatRules.IsRepairing(f.Kontor));

        Rich(f);
        var (coins, _) = BuildingCombatRules.RepairCost(def, f.Kontor);
        Step(f);
        Assert.True(BuildingCombatRules.IsRepairing(f.Kontor));
        Assert.True(f.Crew.Treasury <= 100_000 - coins);
        Assert.True(Sea.RunUntil(f.Sim, () => f.Kontor.Damage == 0, Ticks(def.Defense.RepairSeconds + 5)));
    }

    [Fact]
    public void Fortress_builds_and_reinforces_fortified_towers()
    {
        var f = Founded();
        var stages = f.Sim.Content.Pirates.NestStages;
        for (var i = 0; i < 8; i++) { Rich(f); Step(f); }
        f.Sim.RunTicks(Ticks(60));
        var palisade = f.Sim.State.Buildings.Values.Single(b => b.OwnerId == f.Crew.Id && b.DefId == "pirate_tower");
        Assert.Equal(ConstructionState.Completed, palisade.Construction);

        f.Crew.NestStage = stages.Count - 1;
        f.Kontor.DefId = stages[^1].BuildingId;
        f.Nest.TradingPostTier = stages.Count;
        ConstructionRules.RecomputeCapacity(f.Sim, f.Nest);
        for (var i = 0; i < 30 && f.Sim.State.Buildings.Values.Any(b => b.OwnerId == f.Crew.Id && b.DefId == "pirate_tower"); i++)
        {
            Rich(f);
            Step(f);
        }
        var towers = f.Sim.State.Buildings.Values.Where(b => b.OwnerId == f.Crew.Id && !b.IsRuin && b.DefId.StartsWith("pirate_tower", StringComparison.Ordinal)).ToList();
        Assert.Equal(stages[^1].MaxTowers, towers.Count);
        Assert.All(towers, t => Assert.Equal("pirate_tower_fortified", t.DefId));
        Assert.Equal("pirate_tower_fortified", palisade.DefId);
        Assert.True(f.Sim.Content.GetBuilding("pirate_tower_fortified").Defense!.MaxHealth > f.Sim.Content.GetBuilding("pirate_tower").Defense!.MaxHealth);
    }
}

using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-070 (WP-3): ship behaviour, raids and intel on the natural revier: patrol and leash, secondary islands
/// first, home islands only on resource need with a per-player cooldown.</summary>
public class PirateRevierBehaviourTests
{
    private sealed record Fixture(GameSimulation Sim, PirateCrewState Crew, SettlementState Home, SettlementState Colony, int HomeIsland, int ColonyIsland);

    /// <summary>Player 1 with a home settlement (west_isle) and a colony (sugar_isle); an active crew without nest whose
    /// revier is the given islands (colony island by default) and that knows both islands. Player ships are removed.</summary>
    private static Fixture Setup(bool withHome = false)
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.Match.PirateMode = PirateMode.Normal;
        PirateRules.EnsureCrews(sim.State, sim.Content, Math.Max(sim.Map.Width, sim.Map.Height));
        var (home, colony, _) = Sea.TwoSettlements(sim);
        foreach (var id in sim.State.Ships.Values.Where(s => s.OwnerId > 0).Select(s => s.Id).ToList()) sim.State.Ships.Remove(id);
        var crew = sim.State.PirateCrews[0];
        crew.Status = PirateCrewStatus.Active;
        crew.HasRevier = true;
        var homeIsland = sim.Map.GetIslandIndex(home.IslandId);
        var colonyIsland = sim.Map.GetIslandIndex(colony.IslandId);
        (crew.RevierX, crew.RevierY) = PirateRevier.Zones(sim).IslandCentre(colonyIsland);
        crew.RevierIslands = withHome ? [colonyIsland, homeIsland] : [colonyIsland];
        crew.ExploredIslands[home.IslandId] = 0;
        crew.ExploredIslands[colony.IslandId] = 0;
        return new Fixture(sim, crew, home, colony, homeIsland, colonyIsland);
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

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    /// <summary>Navigable tile of the ship's water body that satisfies the condition, nearest to the ship first.</summary>
    private static TilePos? FindWater(GameSimulation sim, ShipState ship, Func<TilePos, bool> accept)
    {
        var nav = WaterNavigation.For(sim);
        var component = nav.ComponentOf(nav.NearestNavigable(WaterNavigation.TileAt(ship.X, ship.Y), 3)!.Value);
        TilePos? best = null;
        var bestSq = double.MaxValue;
        for (var idx = 0; idx < sim.Map.TileCount; idx++)
        {
            var t = sim.Map.PosOf(idx);
            if (!nav.IsNavigable(t) || nav.ComponentOf(t) != component || !accept(t)) continue;
            var d = (t.X + 0.5 - ship.X) * (t.X + 0.5 - ship.X) + (t.Y + 0.5 - ship.Y) * (t.Y + 0.5 - ship.Y);
            if (d < bestSq) (best, bestSq) = (t, d);
        }
        return best;
    }

    [Fact]
    public void Patrol_targets_stay_in_the_revier_zones()
    {
        var f = Setup();
        f.Crew.ExploredIslands.Clear(); // no raids
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        Assert.True(PirateRevier.IsInRevier(f.Sim, f.Crew, pirate.X, pirate.Y));
        var targets = new HashSet<(double, double)>();
        for (var i = 0; i < Ticks(240); i++)
        {
            f.Sim.Tick();
            if (pirate.Orders.Count > 0) targets.Add((pirate.Orders[0].TargetX, pirate.Orders[0].TargetY));
        }
        Assert.True(targets.Count >= 2, $"only {targets.Count} patrol targets");
        Assert.All(targets, t => Assert.True(PirateRevier.IsInRevier(f.Sim, f.Crew, t.Item1, t.Item2), $"patrol target {t} outside the revier"));
        Assert.True(PirateShipSystem.InRevier(f.Sim, f.Crew, pirate.X, pirate.Y, f.Sim.Content.Pirates.Behaviour.LeashMargin));
    }

    [Fact]
    public void Leash_measures_the_distance_to_the_revier_zones()
    {
        var f = Setup();
        var margin = f.Sim.Content.Pirates.Behaviour.LeashMargin;
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        // Just outside: not in the revier, but a revier tile within the margin.
        var near = FindWater(f.Sim, pirate, t => !PirateRevier.IsInRevier(f.Sim, f.Crew, t)
            && PirateRevier.IsInRevier(f.Sim, f.Crew, t.Offset(2, 0)));
        Assert.NotNull(near);
        Assert.False(PirateShipSystem.InRevier(f.Sim, f.Crew, near.Value.X + 0.5, near.Value.Y + 0.5, 0));
        Assert.True(PirateShipSystem.InRevier(f.Sim, f.Crew, near.Value.X + 0.5, near.Value.Y + 0.5, margin));

        var far = FindWater(f.Sim, pirate, t => !PirateShipSystem.InRevier(f.Sim, f.Crew, t.X + 0.5, t.Y + 0.5, margin + 3));
        Assert.NotNull(far);
        var prey = SpawnPlayerShip(f, "small_trading_ship", pirate.X - 5, pirate.Y);
        prey.Health = 10_000;
        prey.AutoSurrender = false;
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Hunt, Ticks(3)));
        prey.X = far.Value.X + 0.5;
        prey.Y = far.Value.Y + 0.5;
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Patrol, Ticks(2)));
        Assert.All(pirate.Orders, o => Assert.True(PirateRevier.IsInRevier(f.Sim, f.Crew, o.TargetX, o.TargetY)));
    }

    [Fact]
    public void Islands_outside_the_revier_zones_are_not_raided()
    {
        var f = Setup();
        f.Crew.RumShortage = true;
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        var ctx = new PirateRaidRules.Context(f.Sim);
        Assert.Equal(f.Colony.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);
        f.Crew.RevierIslands = [f.HomeIsland];
        Assert.Equal(f.Home.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);
        f.Crew.RevierIslands = [Enumerable.Range(0, f.Sim.Map.Islands.Count).First(i => i != f.HomeIsland && i != f.ColonyIsland)];
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx));
    }

    [Fact]
    public void Secondary_islands_come_first_and_home_islands_only_on_need()
    {
        var f = Setup(withHome: true);
        var pirate = SpawnPirate(f, Sea.SugarApproachX, Sea.SugarApproachY);
        var ctx = new PirateRaidRules.Context(f.Sim);
        Assert.False(PirateRaidRules.NeedsResources(f.Sim, f.Crew));

        Assert.Equal(f.Colony.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);
        f.Crew.RumShortage = true;
        Assert.Equal(f.Colony.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id); // secondary first even on need

        var harbour = Harbour(f, f.Colony);
        var guard = SpawnPlayerShip(f, "small_warship", harbour.DockX, harbour.DockY, cannons: 4);
        Assert.Equal(f.Home.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id); // no unprotected secondary left

        f.Crew.RumShortage = false;
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)); // no need: home stays off limits

        // A defended home island is never raided, need or not.
        f.Crew.RumShortage = true;
        var homeHarbour = Harbour(f, f.Home);
        SpawnPlayerShip(f, "small_warship", homeHarbour.DockX, homeHarbour.DockY, cannons: 4);
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx));

        // Tribute protects the home island too.
        f.Sim.State.Ships.Remove(f.Sim.State.Ships.Values.Last(s => s.OwnerId == 1).Id);
        Assert.Equal(f.Home.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx)?.Id);
        f.Crew.Tributes.Add(new PirateContractState { PlayerId = 1, ExpiresTick = f.Sim.State.Tick + 100 });
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, pirate, ctx));
        Assert.True(f.Sim.State.Ships.ContainsKey(guard.Id));
    }

    [Fact]
    public void Need_comes_from_the_nest_build_plan_and_hut_shortages()
    {
        var sim = PirateShipTests.FoundedSim();
        var crew = sim.State.PirateCrews[0];
        var nest = PirateNestRules.NestSettlement(sim.State, crew)!;
        nest.Inventory.Clear();
        crew.RumShortage = false;
        Assert.NotNull(PirateFenceRules.PlannedCost(sim, crew, nest, sim.State.Buildings[crew.NestBuildingId]));
        Assert.True(PirateRaidRules.NeedsResources(sim, crew)); // planned goods missing

        var setup = Setup();
        Assert.False(PirateRaidRules.NeedsResources(setup.Sim, setup.Crew)); // no nest, no shortage
        setup.Crew.RumShortage = true;
        Assert.True(PirateRaidRules.NeedsResources(setup.Sim, setup.Crew));
    }

    [Fact]
    public void Home_raid_starts_the_per_player_home_cooldown()
    {
        var f = Setup(withHome: true);
        f.Crew.RevierIslands = [f.HomeIsland];
        f.Crew.RumShortage = true;
        f.Home.Inventory["wood"] = 40;
        var harbour = Harbour(f, f.Home);
        var nav = WaterNavigation.For(f.Sim);
        var start = nav.NearestNavigable(new TilePos((int)harbour.DockX, (int)harbour.DockY), 8)!.Value;
        var pirate = SpawnPirate(f, start.X + 0.5, start.Y + 0.5);
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Raid, Ticks(5)), "no home raid started");
        Assert.Equal(f.Home.Id, pirate.PirateTargetId);
        var raid = f.Sim.Content.Pirates.Raid;
        var started = f.Crew.NextRaidTick - Ticks(raid.CooldownSeconds);
        Assert.Equal(started + Ticks(raid.HomeRaidCooldownSeconds), f.Crew.NextHomeRaidTicks![1]);
        Assert.True(PirateRaidRules.HomeRaidCoolingDown(f.Sim, f.Crew, 1));

        // The general cooldown runs out first; the home cooldown still blocks the home island.
        var other = SpawnPirate(f, start.X + 0.5, start.Y + 0.5);
        var ctx = new PirateRaidRules.Context(f.Sim);
        f.Crew.NextRaidTick = f.Sim.State.Tick;
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, other, ctx));
        // A contract against the owner ignores the home cooldown (not a home raid).
        f.Crew.Contracts.Add(new PirateContractState { PlayerId = 2, TargetPlayerId = 1, ExpiresTick = f.Sim.State.Tick + 100 });
        Assert.Equal(f.Home.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, other, ctx)?.Id);
        f.Crew.Contracts.Clear();

        f.Crew.NextHomeRaidTicks[1] = f.Sim.State.Tick + 1;
        Assert.Null(PirateRaidRules.ChooseTarget(f.Sim, f.Crew, other, ctx));
        f.Sim.Tick();
        Assert.False(PirateRaidRules.HomeRaidCoolingDown(f.Sim, f.Crew, 1));
        Assert.Equal(f.Home.Id, PirateRaidRules.ChooseTarget(f.Sim, f.Crew, other, ctx)?.Id);
    }

    [Fact]
    public void Home_cooldown_survives_a_save_and_the_match_continues_identically()
    {
        var f = Setup(withHome: true);
        f.Crew.RevierIslands = [f.HomeIsland];
        f.Crew.RumShortage = true;
        f.Home.Inventory["wood"] = 40;
        var harbour = Harbour(f, f.Home);
        var start = WaterNavigation.For(f.Sim).NearestNavigable(new TilePos((int)harbour.DockX, (int)harbour.DockY), 8)!.Value;
        var pirate = SpawnPirate(f, start.X + 0.5, start.Y + 0.5);
        Assert.True(Sea.RunUntil(f.Sim, () => pirate.PirateTask == PirateShipTask.Raid, Ticks(5)));

        var copy = GameSimulation.FromState(f.Sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(f.Sim.State)));
        Assert.Equal(f.Crew.NextHomeRaidTicks, copy.State.PirateCrews[0].NextHomeRaidTicks);
        Assert.Equal(f.Crew.RevierIslands, copy.State.PirateCrews[0].RevierIslands);
        f.Sim.RunTicks(Ticks(60));
        copy.RunTicks(Ticks(60));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(f.Sim.State), SaveGameSerializer.SerializeStateJson(copy.State));

        // Saves without the field (before DD-070) load with no home cooldown.
        var fresh = Setup();
        Assert.Null(fresh.Crew.NextHomeRaidTicks);
        Assert.DoesNotContain("NextHomeRaidTicks", System.Text.Encoding.UTF8.GetString(SaveGameSerializer.SerializeStateJson(fresh.Sim.State)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rumor_circle_contains_the_revier_bounds()
    {
        var f = Setup(withHome: true);
        PirateIntelRules.NoteSighting(f.Sim, 1, f.Crew.Id);
        var intel = PirateIntelRules.Get(f.Sim.State.Players[1], f.Crew.Id)!;
        var (x, y, r) = PirateIntelRules.RumorCircle(f.Sim, f.Crew, intel);
        var (minX, minY, maxX, maxY) = PirateRevier.Bounds(f.Sim, f.Crew)!.Value;
        foreach (var (cx, cy) in new[] { (minX, minY), (maxX + 1, minY), (minX, maxY + 1), (maxX + 1, maxY + 1) })
            Assert.True((cx - x) * (cx - x) + (cy - y) * (cy - y) <= r * r + 1e-6, $"corner ({cx},{cy}) outside the rumor circle");
        // A shrunk revier clamps the stored offset, so the circle still contains it.
        f.Crew.RevierIslands = [f.ColonyIsland];
        (x, y, r) = PirateIntelRules.RumorCircle(f.Sim, f.Crew, intel);
        (minX, minY, maxX, maxY) = PirateRevier.Bounds(f.Sim, f.Crew)!.Value;
        foreach (var (cx, cy) in new[] { (minX, minY), (maxX + 1, minY), (minX, maxY + 1), (maxX + 1, maxY + 1) })
            Assert.True((cx - x) * (cx - x) + (cy - y) * (cy - y) <= r * r + 1e-6);
    }
}

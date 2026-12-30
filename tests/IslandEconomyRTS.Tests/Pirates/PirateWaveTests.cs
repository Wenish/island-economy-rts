using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-4): wave trigger, nest site, founding, destruction with bounty, refounding and returns.</summary>
public class PirateWaveTests
{
    private const int MaxFoundingTicks = 30_000;

    /// <summary>Quick Play with pirates in <paramref name="mode"/>; AI paused, disasters off, dev commands on.</summary>
    private static GameSimulation NewSim(PirateMode mode = PirateMode.Normal, ulong seed = 42,
        PirateReturns returns = PirateReturns.Limited, int limit = MatchConfig.DefaultPirateReturnLimit)
    {
        var config = MatchConfigs.QuickPlay("Tester", seed);
        config.DisastersEnabled = false;
        config.PirateMode = mode;
        config.PirateReturns = returns;
        config.PirateReturnLimit = limit;
        config.DevMode = true;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static int Ticks(double seconds) => SimTime.SecondsToTicks(seconds);

    /// <summary>A residence outside any settlement that only counts for the player's resident total.</summary>
    private static void FakeResidents(GameSimulation sim, int playerId, int residents)
    {
        var id = sim.State.AllocateEntityId();
        sim.State.Buildings[id] = new BuildingState
        {
            Id = id,
            DefId = "pioneer_residence",
            OwnerId = playerId,
            Construction = ConstructionState.Completed,
            Residence = new ResidenceState { TierId = "pioneers", Residents = residents, MaxResidents = residents },
        };
    }

    private static PirateCrewState Spawned(GameSimulation sim)
    {
        Sea.Ok(sim, 1, new DevSpawnPirateCrewCommand());
        sim.Tick();
        var crew = sim.State.PirateCrews[0];
        Assert.Equal(PirateCrewStatus.Active, crew.Status);
        return crew;
    }

    private static PirateCrewState Founded(GameSimulation sim)
    {
        var crew = Spawned(sim);
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId != 0, MaxFoundingTicks), "nest was not founded");
        return crew;
    }

    private static List<ShipState> CrewShips(GameSimulation sim, int crewId) =>
        sim.State.Ships.Values.Where(s => s.OwnerId == crewId).ToList();

    [Fact]
    public void First_wave_needs_residents_and_game_time()
    {
        var minTicks = Ticks(TestUtil.Content.Pirates.Activation.MinSeconds);
        var sim = NewSim();
        FakeResidents(sim, 1, 250);
        sim.State.Tick = minTicks - 100;
        sim.RunTicks(80);
        Assert.Equal(PirateCrewStatus.Waiting, sim.State.PirateCrews[0].Status);
        sim.RunTicks(100);
        var crew = sim.State.PirateCrews[0];
        Assert.Equal(PirateCrewStatus.Active, crew.Status);
        Assert.InRange(crew.LastWaveTick, minTicks, minTicks + 40);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateWaveArrived && e.Value == -1 && e.Message is null);

        var few = NewSim();
        FakeResidents(few, 2, 249);
        few.State.Tick = minTicks;
        few.RunTicks(200);
        Assert.Equal(PirateCrewStatus.Waiting, few.State.PirateCrews[0].Status);
        Assert.DoesNotContain(few.State.Ships.Values, s => s.OwnerId < 0);
    }

    [Fact]
    public void Further_crews_arrive_staggered_and_keep_their_distance()
    {
        var a = TestUtil.Content.Pirates.Activation;
        var sim = NewSim(PirateMode.Plague);
        FakeResidents(sim, 1, 300);
        sim.State.Tick = Ticks(a.MinSeconds);
        Assert.True(Sea.RunUntil(sim, () => sim.State.PirateCrews[0].Status == PirateCrewStatus.Active, 40));
        var first = sim.State.PirateCrews[0];
        var second = sim.State.PirateCrews[1];
        var due = first.LastWaveTick + Ticks(a.StaggerSeconds);
        sim.RunTicks(100);
        Assert.Equal(PirateCrewStatus.Waiting, second.Status);

        sim.State.Tick = due - 100;
        sim.RunTicks(80);
        Assert.Equal(PirateCrewStatus.Waiting, second.Status);
        sim.RunTicks(100);
        Assert.Equal(PirateCrewStatus.Active, second.Status);
        Assert.True(second.LastWaveTick >= due);

        // DD-070: never on the first crew's island; outside its revier whenever a free island outside it allows it.
        var secondIsland = second.RevierIslands![0];
        Assert.NotEqual(first.RevierIslands![0], secondIsland);
        var minHome = sim.Content.Pirates.NestSite.MinDistanceFromHomes;
        var anyOutside = PirateNestRules.RankSites(sim, second).Any(s =>
        {
            var (x, y) = PirateNestRules.SiteCentre(sim, s);
            return !PirateRevier.ContainsIsland(sim, first, s.IslandIndex) && PirateNestRules.HomeDistance(sim, x, y) >= minHome;
        });
        if (anyOutside) Assert.DoesNotContain(secondIsland, first.RevierIslands);
    }

    [Fact]
    public void Debug_spawn_brings_the_documented_wave_at_the_nearest_map_edge()
    {
        var sim = NewSim();
        var crew = Spawned(sim);
        var wave = sim.Content.Pirates.Wave;
        Assert.False(crew.ArrivalRequested);
        Assert.Equal(wave.Treasury, crew.Treasury);
        Assert.True(crew.HasSite && crew.HasRevier);

        var ships = CrewShips(sim, -1);
        Assert.Equal(wave.SettlerShips + wave.PirateShips, ships.Count);
        var settler = Assert.Single(ships, s => s.DefId == wave.SettlerShipId);
        Assert.Equal(crew.FounderShipId, settler.Id);
        Assert.All(ships.Where(s => s.DefId == wave.PirateShipId), s => Assert.Equal(wave.MountedCannonsPerShip, s.MountedCannons));
        foreach (var c in wave.Cargo)
        {
            var total = ships.Sum(s => s.CargoAmount(c.Resource)) + (c.Resource == "cannons" ? ships.Sum(s => s.MountedCannons) : 0);
            Assert.Equal(c.Amount, total);
        }
        Assert.Equal(40, settler.CargoAmount("wood"));

        var edge = PirateNestRules.EdgeSearchDepth + 4;
        Assert.All(ships, s => Assert.True(Math.Min(Math.Min(s.X, sim.Map.Width - s.X), Math.Min(s.Y, sim.Map.Height - s.Y)) <= edge,
            $"ship at {s.X:F1},{s.Y:F1} is not at the map edge"));
        Assert.All(ships, s => Assert.Single(s.Orders));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateWaveArrived && e.EntityId == settler.Id && e.Value == -1);
    }

    [Fact]
    public void Settler_ship_founds_the_nest_from_its_cargo()
    {
        var sim = NewSim();
        var crew = Founded(sim);
        var def = sim.Content.GetBuilding(sim.Content.Pirates.NestBuildingId);
        var kontor = sim.State.Buildings[crew.NestBuildingId];
        var nest = sim.State.Settlements[kontor.SettlementId];
        var settler = sim.State.Ships.Values.Single(s => s.OwnerId == -1 && s.DefId == sim.Content.Pirates.Wave.SettlerShipId);

        Assert.Equal("pirate_trading_post", kontor.DefId);
        Assert.Equal((-1, -1), (kontor.OwnerId, nest.OwnerId));
        Assert.Equal("Red Sharks", nest.Name);
        Assert.Equal(sim.Content.Pirates.Wave.Treasury - def.BuildCost.Coins, crew.Treasury);
        Assert.Equal(sim.Content.Pirates.NestStages[0].StorageCapacity, nest.Capacity);
        Assert.Equal((34, 12, 10, 2), (nest.GetAmount("wood"), nest.GetAmount("tools"), nest.GetAmount("food"), nest.GetAmount("cannons")));
        Assert.Equal(0, MaritimeRules.CargoTotal(settler));
        Assert.Contains(nest.Id, sim.State.TerritorySettlement);
        Assert.True(BuildingCombatRules.IsAttackable(def, kontor));
        Assert.Equal(400, BuildingCombatRules.Health(def, kontor));
        Assert.False(crew.HasSite);
        Assert.Equal(0, crew.FounderShipId);
        var (cx, cy) = Footprint.Center(kontor.Origin, def.Footprint.Width, def.Footprint.Height, kontor.Rotation);
        Assert.Equal((cx, cy), (crew.RevierX, crew.RevierY));
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateNestFounded && e.EntityId == kontor.Id && e.Value == -1);

        var island = sim.Map.GetIsland(nest.IslandId)!;
        Assert.True(island.Settleable);
        Assert.Single(sim.State.Settlements.Values, s => s.IslandId == island.Id);
        Assert.Null(MaritimeRules.DockedOwnSettlement(sim, settler, 1));
        Assert.True(MaritimeRules.TryGetHarbour(sim, nest.Id, out _));
    }

    [Fact]
    public void Nest_site_is_deterministic_and_fair()
    {
        var a = NewSim(seed: 7);
        var b = NewSim(seed: 7);
        var crewA = Spawned(a);
        var crewB = Spawned(b);
        Assert.Equal((crewA.SiteX, crewA.SiteY, crewA.SiteRotation), (crewB.SiteX, crewB.SiteY, crewB.SiteRotation));
        Assert.Equal(a.State.Ships.Values.Select(s => (s.X, s.Y)), b.State.Ships.Values.Select(s => (s.X, s.Y)));

        var minHome = a.Content.Pirates.NestSite.MinDistanceFromHomes;
        var ranked = PirateNestRules.RankSites(a, crewA);
        Assert.NotEmpty(ranked);
        var chosen = ranked.First(s => PirateNestRules.EdgeSpawn(a, s.Water) is not null);
        Assert.Equal((chosen.Origin.X, chosen.Origin.Y, chosen.Rotation), (crewA.SiteX, crewA.SiteY, crewA.SiteRotation));
        var island = a.Map.Islands[chosen.IslandIndex];
        Assert.True(island.Settleable);
        Assert.DoesNotContain(a.State.Settlements.Values, s => s.IslandId == island.Id);

        double Home(PirateNestSite s) { var (x, y) = PirateNestRules.SiteCentre(a, s); return PirateNestRules.HomeDistance(a, x, y); }
        if (ranked.Any(s => Home(s) >= minHome)) Assert.True(Home(chosen) >= minHome);
        else Assert.Equal(ranked.Max(Home), Home(chosen));
    }

    [Fact]
    public void Destroyed_nest_pays_the_top_damager_and_conserves_the_treasury()
    {
        var sim = NewSim();
        var crew = Founded(sim);
        crew.NextNestStepTick = long.MaxValue; // the nest builds and spends nothing during the fight
        foreach (var s in CrewShips(sim, -1).Where(s => s.DefId == sim.Content.Pirates.Wave.PirateShipId)) sim.State.Ships.Remove(s.Id);
        var kontor = sim.State.Buildings[crew.NestBuildingId];
        var nest = sim.State.Settlements[kontor.SettlementId];
        var dock = MaritimeRules.SettlementDockTile(sim, nest)!.Value;
        var warDef = sim.Content.GetShip("small_warship");
        var strong = GameSimulation.CreateShip(sim.State, warDef, 1, dock.X + 0.5, dock.Y + 0.5, 0);
        strong.MountedCannons = warDef.MaxCannons;
        strong.AttackTargetBuildingId = kontor.Id;
        var weak = GameSimulation.CreateShip(sim.State, warDef, 2, dock.X + 0.5, dock.Y + 0.5, 0);
        weak.MountedCannons = 1;
        weak.AttackTargetBuildingId = kontor.Id;
        foreach (var s in CrewShips(sim, -1)) s.Health = 100_000; // DD-156: the settler ship lies at the Kontor and gets splinters
        strong.Stance = weak.Stance = UnitStance.Hold; // DD-155: they would hunt down the settler ship on their own
        var treasury = crew.Treasury;
        var income1 = sim.State.Players[1].Finance.Lifetime.TradeIncome;
        var income2 = sim.State.Players[2].Finance.Lifetime.TradeIncome;
        var nestGoods = nest.Inventory.Where(g => g.Value > 0).ToDictionary(g => g.Key, g => g.Value);

        Assert.True(Sea.RunUntil(sim, () => kontor.Damage >= 300, 6000));
        Assert.True(crew.DamageByPlayer[1] > crew.DamageByPlayer[2] && crew.DamageByPlayer[2] > 0);
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId == 0, 6000));

        Assert.Equal(0, crew.Treasury);
        Assert.Equal(treasury, sim.State.Players[1].Finance.Lifetime.TradeIncome - income1);
        Assert.Equal(income2, sim.State.Players[2].Finance.Lifetime.TradeIncome);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateNestDestroyed && e.EntityId == kontor.Id && e.Message == "1");

        // Nest goods go to the winner's ships nearby, valuable first, never more than the nest held.
        foreach (var (res, amount) in nestGoods) Assert.InRange(strong.CargoAmount(res), 0, amount);
        Assert.Equal(nestGoods["cannons"], strong.CargoAmount("cannons"));
        Assert.Equal(0, MaritimeRules.CargoTotal(weak));

        Assert.True(kontor.IsRuin);
        Assert.Equal(0, kontor.SettlementId);
        Assert.False(sim.State.Settlements.ContainsKey(nest.Id));
        Assert.DoesNotContain(nest.Id, sim.State.TerritorySettlement);
        Assert.Equal(PirateCrewStatus.Active, crew.Status); // the settler ship is still afloat
        Assert.Empty(crew.DamageByPlayer);
    }

    [Fact]
    public void Ship_with_kontor_material_refounds_a_destroyed_nest()
    {
        var sim = NewSim();
        var crew = Founded(sim);
        var oldKontor = crew.NestBuildingId;
        sim.State.Buildings[oldKontor].Damage = 400;
        BuildingCombatRules.Destroy(sim, sim.State.Buildings[oldKontor], 0);
        sim.Tick();
        Assert.Equal(0, crew.NestBuildingId);
        crew.Treasury = 0;
        var settler = sim.State.Ships.Values.Single(s => s.OwnerId == -1 && s.DefId == sim.Content.Pirates.Wave.SettlerShipId);
        MaritimeRules.AddCargo(settler, sim.Content.GetShip(settler.DefId), "wood", 6);
        MaritimeRules.AddCargo(settler, sim.Content.GetShip(settler.DefId), "tools", 3);

        sim.RunTicks(200);
        Assert.Equal(0, crew.NestBuildingId); // no coins for the Kontor: nothing from nothing
        crew.Treasury = 100;
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId != 0, MaxFoundingTicks));
        Assert.NotEqual(oldKontor, crew.NestBuildingId);
        Assert.Equal(0, crew.Treasury);
        Assert.Equal(0, MaritimeRules.CargoTotal(settler));
    }

    [Fact]
    public void Fully_destroyed_wave_returns_after_the_delay_at_a_new_site()
    {
        var sim = NewSim();
        var crew = Spawned(sim);
        foreach (var s in CrewShips(sim, -1)) sim.State.Ships.Remove(s.Id);
        sim.Tick();
        Assert.Equal(PirateCrewStatus.Returning, crew.Status);
        Assert.Equal(1, crew.DefeatCount);
        Assert.False(crew.HasRevier);
        var returnTick = sim.State.Tick + Ticks(sim.Content.Pirates.Activation.ReturnDelaySeconds);
        Assert.Equal(returnTick, crew.NextWaveTick);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateWaveDefeated && e.Value == -1 && e.Message == "returns");
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateIntelUpdated && e.Value == -1 && e.Message == "reset");

        sim.State.Tick = returnTick - 50;
        sim.RunTicks(49);
        Assert.Equal(PirateCrewStatus.Returning, crew.Status);
        sim.RunTicks(1);
        Assert.Equal(PirateCrewStatus.Active, crew.Status);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateWaveArrived && e.Value == -1 && e.Message == "return");
        Assert.Equal(3, CrewShips(sim, -1).Count);
        Assert.Equal(2 * sim.Content.Pirates.Wave.Treasury, crew.Treasury); // the first wave's coins stay with the crew
    }

    [Theory]
    [InlineData(PirateReturns.Limited, 1, PirateCrewStatus.Defeated, "final")]
    [InlineData(PirateReturns.Limited, 2, PirateCrewStatus.Returning, "returns")]
    [InlineData(PirateReturns.Always, 1, PirateCrewStatus.Returning, "returns")]
    public void Return_limit_decides_between_returning_and_final_defeat(PirateReturns returns, int limit, PirateCrewStatus expected, string message)
    {
        var sim = NewSim(returns: returns, limit: limit);
        var crew = Spawned(sim);
        foreach (var s in CrewShips(sim, -1)) sim.State.Ships.Remove(s.Id);
        sim.Tick();
        Assert.Equal(expected, crew.Status);
        Assert.Contains(sim.PendingEvents, e => e.Type == SimEventType.PirateWaveDefeated && e.Message == message);
        if (expected == PirateCrewStatus.Defeated)
        {
            Assert.Null(PirateRules.NextSpawnableCrew(sim.State));
            sim.State.Tick += Ticks(sim.Content.Pirates.Activation.ReturnDelaySeconds) * 2;
            sim.RunTicks(40);
            Assert.Equal(PirateCrewStatus.Defeated, crew.Status);
        }
    }

    [Fact]
    public void Wave_survives_without_nest_while_a_ship_is_afloat()
    {
        var sim = NewSim();
        var crew = Spawned(sim);
        var settler = sim.State.Ships[crew.FounderShipId];
        sim.State.Ships.Remove(settler.Id);
        sim.RunTicks(100);
        Assert.Equal(PirateCrewStatus.Active, crew.Status);
        Assert.Equal(0, crew.NestBuildingId);
        Assert.Equal(0, crew.FounderShipId); // the pirate ships carry no Kontor material
    }

    [Fact]
    public void Waves_continue_identically_after_save_and_load()
    {
        var sim = NewSim();
        var crew = Spawned(sim);
        sim.RunTicks(300);
        var loaded = Reload(sim);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(Sea.RunUntil(sim, () => crew.NestBuildingId != 0, MaxFoundingTicks));
        var ticks = (int)(sim.State.Tick - loaded.State.Tick) + 100;
        sim.RunTicks(100);
        loaded.RunTicks(ticks);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));

        crew.DamageByPlayer[1] = 12;
        var again = Reload(sim);
        Assert.Equal(12, again.State.FindPirateCrew(-1)!.DamageByPlayer[1]);
        sim.RunTicks(50);
        again.RunTicks(50);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(again.State));
    }

    [Fact]
    public void Pirate_nest_buildings_never_catch_the_plague()
    {
        var sim = NewSim();
        var residence = new BuildingState { OwnerId = -1, Residence = new ResidenceState { TierId = "citizens", Residents = 10 } };
        Assert.False(PlagueRules.IsSusceptible(sim, residence));
    }

    [Fact]
    public void Pirate_trading_post_content_matches_the_player_kontor()
    {
        var db = TestUtil.Content;
        var nest = db.GetBuilding(db.Pirates.NestBuildingId);
        var core = db.SettlementCoreBuilding;
        Assert.Equal(ContentValidator.PirateFaction, nest.FactionOnly);
        Assert.False(nest.Placeable);
        Assert.False(nest.IsSettlementCore);
        Assert.Equal(core.Footprint, nest.Footprint);
        Assert.Equal(core.BuildCost.Coins, nest.BuildCost.Coins);
        Assert.Equal(core.BuildCost.Goods.Select(g => (g.Resource, g.Amount)), nest.BuildCost.Goods.Select(g => (g.Resource, g.Amount)));
        Assert.Equal(16, nest.TerritoryRadius);
        Assert.Equal(db.Pirates.NestStages[0].BuildingId, nest.Id);
        Assert.True(nest.IsWarehouse);
    }

    [Theory]
    [InlineData("Content/Data/pirates.json", "\"nestBuildingId\": \"pirate_trading_post\"", "\"nestBuildingId\": \"watchtower\"")]
    [InlineData("Content/Data/pirates.json", "\"lootShipRadius\": 15", "\"lootShipRadius\": -1")]
    [InlineData("Content/Data/buildings.json", "\"factionOnly\": \"pirates\"", "\"factionOnly\": \"ninjas\"")]
    public void Invalid_nest_content_is_rejected(string key, string from, string to)
    {
        var files = ContentLoader.ReadEmbeddedFiles();
        Assert.Contains(from, files[key]);
        files[key] = files[key].Replace(from, to);
        Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
    }
}

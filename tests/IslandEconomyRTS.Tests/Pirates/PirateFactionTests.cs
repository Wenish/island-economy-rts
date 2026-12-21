using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Pirates;

/// <summary>DD-069 (WP-3): pirate crews as factions, lobby config, content, hostility, save and debug spawn.</summary>
public class PirateFactionTests
{
    /// <summary>Quick Play (160×160) with pirates in <paramref name="mode"/>; AI paused, disasters off.</summary>
    private static GameSimulation NewSim(PirateMode mode, bool devMode = false)
    {
        var config = MatchConfigs.QuickPlay("Tester", 42);
        config.DisastersEnabled = false;
        config.PirateMode = mode;
        config.DevMode = devMode;
        var sim = GameSimulation.CreateNew(TestUtil.Content, config);
        foreach (var ai in sim.State.AiStates.Values) ai.Paused = true;
        return sim;
    }

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    [Fact]
    public void Lobby_defaults_are_normal_pirates_limited_to_three_returns()
    {
        foreach (var config in new[] { new MatchConfig(), MatchConfigs.QuickPlay(), MatchConfigs.Singleplayer() })
        {
            Assert.Equal(PirateMode.Normal, config.PirateMode);
            Assert.Equal(PirateReturns.Limited, config.PirateReturns);
            Assert.Equal(3, config.PirateReturnLimit);
            Assert.True(config.PiratesEnabled);
        }
        Assert.False(new MatchConfig { PeacefulMode = true }.PiratesEnabled);
        Assert.False(new MatchConfig { PirateMode = PirateMode.Off }.PiratesEnabled);
    }

    [Fact]
    public void Dev_scenarios_have_pirates_off()
    {
        foreach (var id in new[] { "exploration", "skirmish" })
        {
            var sim = ScenarioCatalog.Build(TestUtil.Content, id);
            Assert.Equal(PirateMode.Off, sim.State.Match.PirateMode);
            Assert.Empty(sim.State.PirateCrews);
        }
    }

    [Fact]
    public void Invalid_return_limit_is_rejected_at_match_creation()
    {
        var config = MatchConfigs.QuickPlay();
        config.PirateReturnLimit = 11;
        Assert.Throws<ArgumentException>(() => GameSimulation.CreateNew(TestUtil.Content, config));
        config.PirateReturnLimit = 0;
        Assert.Throws<ArgumentException>(() => GameSimulation.CreateNew(TestUtil.Content, config));
    }

    [Theory]
    [InlineData(160, PirateMode.Normal, 1)]
    [InlineData(399, PirateMode.Normal, 1)]
    [InlineData(400, PirateMode.Normal, 2)]
    [InlineData(519, PirateMode.Normal, 2)]
    [InlineData(520, PirateMode.Normal, 3)]
    [InlineData(1000, PirateMode.Normal, 3)]
    [InlineData(160, PirateMode.Plague, 2)]
    [InlineData(500, PirateMode.Plague, 3)]
    [InlineData(1000, PirateMode.Plague, 4)]
    [InlineData(1000, PirateMode.Off, 0)]
    public void Crew_count_follows_map_side_and_mode(int side, PirateMode mode, int expected)
    {
        var config = new MatchConfig { PirateMode = mode };
        Assert.Equal(expected, PirateRules.CrewCount(TestUtil.Content.Pirates, side, config));
        config.PeacefulMode = true;
        Assert.Equal(0, PirateRules.CrewCount(TestUtil.Content.Pirates, side, config));
    }

    [Fact]
    public void New_match_creates_waiting_crews_with_negative_ids_in_content_order()
    {
        var sim = NewSim(PirateMode.Plague);
        Assert.Equal([-1, -2], sim.State.PirateCrews.Select(c => c.Id));
        Assert.Equal(["red_sharks", "black_gulls"], sim.State.PirateCrews.Select(c => c.DefId));
        Assert.All(sim.State.PirateCrews, c =>
        {
            Assert.Equal(PirateCrewStatus.Waiting, c.Status);
            Assert.Equal(0, c.Treasury);
            Assert.Empty(c.Stock);
        });
        Assert.True(SimConstants.IsPirate(-1) && SimConstants.IsPirate(-4));
        Assert.False(SimConstants.IsPirate(0) || SimConstants.IsPirate(1) || SimConstants.IsPirate(-5));
        Assert.NotEqual(0UL, sim.State.PirateRng.State);
        Assert.Empty(NewSim(PirateMode.Off).State.PirateCrews);
    }

    [Fact]
    public void Pirate_stream_does_not_change_the_main_random_sequence()
    {
        var on = NewSim(PirateMode.Normal);
        var off = NewSim(PirateMode.Off);
        Assert.Equal(off.State.Rng.State, on.State.Rng.State);
        Assert.Equal(off.State.DisasterRng.State, on.State.DisasterRng.State);
        Assert.NotEqual(on.State.Rng.State, on.State.PirateRng.State);
    }

    [Fact]
    public void Hostility_matrix_pirates_players_neutral_and_tribute()
    {
        var sim = NewSim(PirateMode.Plague);
        Assert.False(DiplomacyRules.AreHostile(sim, 1, 2)); // players start at peace
        Assert.True(DiplomacyRules.AreHostile(sim, -1, 1));
        Assert.True(DiplomacyRules.AreHostile(sim, 1, -1));
        Assert.True(DiplomacyRules.AreHostile(sim, -2, 2));
        Assert.True(DiplomacyRules.AreHostile(sim, -1, -2));
        Assert.True(DiplomacyRules.AreHostile(sim, -2, -1));
        Assert.False(DiplomacyRules.AreHostile(sim, -1, -1));
        Assert.False(DiplomacyRules.AreHostile(sim, -1, 0));
        Assert.False(DiplomacyRules.AreHostile(sim, 0, -2));
        Assert.False(DiplomacyRules.AreHostile(sim, -3, 1)); // crew not in this match
        Assert.False(DiplomacyRules.AreHostile(sim, -3, -1));

        var crew = sim.State.FindPirateCrew(-1)!;
        crew.Tributes.Add(new PirateContractState { PlayerId = 1, ExpiresTick = sim.State.Tick + 100 });
        Assert.False(DiplomacyRules.AreHostile(sim, -1, 1));
        Assert.False(DiplomacyRules.AreHostile(sim, 1, -1));
        Assert.True(DiplomacyRules.AreHostile(sim, -2, 1)); // tribute only covers the crew that was paid
        Assert.True(DiplomacyRules.AreHostile(sim, -1, 2));
        sim.State.Tick += 100;
        Assert.True(DiplomacyRules.AreHostile(sim, -1, 1)); // expired
    }

    [Fact]
    public void Surrendered_ships_are_untouchable_for_pirates_only()
    {
        var sim = NewSim(PirateMode.Plague);
        var ship = sim.State.Ships.Values.First(s => s.OwnerId == 1);
        Assert.True(DiplomacyRules.CanAttackShip(sim, -1, ship));
        ship.SurrenderedUntilTick = sim.State.Tick + 10;
        Assert.False(DiplomacyRules.CanAttackShip(sim, -1, ship));
        Assert.False(DiplomacyRules.CanAttackShip(sim, -2, ship));
        Sea.Ok(sim, 2, new DeclareWarCommand(1));
        Assert.True(DiplomacyRules.CanAttackShip(sim, 2, ship)); // a war enemy may still shoot
        sim.State.Tick += 10;
        Assert.True(DiplomacyRules.CanAttackShip(sim, -1, ship));
    }

    [Fact]
    public void Armed_pirate_ship_fires_at_player_ships_but_not_at_surrendered_or_neutral_ones()
    {
        var sim = NewSim(PirateMode.Normal);
        var victim = sim.State.Ships.Values.First(s => s.OwnerId == 1);
        victim.AutoSurrender = false;
        var neutral = Sea.Spawn(sim, 0, victim.X, victim.Y);
        var pirateDef = sim.Content.GetShip("pirate_ship");
        var pirate = GameSimulation.CreateShip(sim.State, pirateDef, -1, victim.X, victim.Y, 0);
        pirate.MountedCannons = 3;

        victim.SurrenderedUntilTick = sim.State.Tick + 1000;
        sim.RunTicks(80);
        Assert.Equal(sim.Content.GetShip(victim.DefId).MaxHealth, victim.Health);
        Assert.Equal(sim.Content.GetShip(neutral.DefId).MaxHealth, neutral.Health);

        victim.SurrenderedUntilTick = 0;
        sim.RunTicks(80);
        Assert.True(victim.Health < sim.Content.GetShip(victim.DefId).MaxHealth);
        Assert.Equal(sim.Content.GetShip(neutral.DefId).MaxHealth, neutral.Health);
    }

    [Fact]
    public void Crews_and_pirate_fields_survive_save_and_continue_identically()
    {
        var sim = NewSim(PirateMode.Plague);
        var crew = sim.State.FindPirateCrew(-2)!;
        crew.Status = PirateCrewStatus.Returning;
        crew.Treasury = 1234;
        crew.Stock["wood"] = 17;
        crew.NestStage = 1;
        crew.HasRevier = true;
        crew.RevierX = 80.5;
        crew.RevierY = 40.25;
        crew.RevierIslands = [1, 0];
        crew.NoSiteReason = PirateNoSiteReason.NoValidSite;
        crew.DefeatCount = 2;
        crew.NextWaveTick = 5000;
        crew.ArrivalRequested = true;
        crew.Tributes.Add(new PirateContractState { PlayerId = 1, ExpiresTick = 9000 });
        crew.Contracts.Add(new PirateContractState { PlayerId = 2, TargetPlayerId = 1, ExpiresTick = 9500 });
        crew.ExploredIslands["sugar_isle"] = 12;
        var ship = sim.State.Ships.Values.First(s => s.OwnerId == 1);
        ship.SurrenderedUntilTick = 777;
        sim.State.PirateRng.NextUInt();

        var loaded = Reload(sim);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        var lc = loaded.State.FindPirateCrew(-2)!;
        Assert.Equal((PirateCrewStatus.Returning, 1234, 17, 2, true), (lc.Status, lc.Treasury, lc.Stock["wood"], lc.DefeatCount, lc.ArrivalRequested));
        Assert.Equal(1, lc.Contracts.Single().TargetPlayerId);
        Assert.Equal([1, 0], lc.RevierIslands);
        Assert.Equal(PirateNoSiteReason.NoValidSite, lc.NoSiteReason);
        Assert.Equal(777, loaded.State.Ships[ship.Id].SurrenderedUntilTick);
        Assert.Equal(sim.State.PirateRng.State, loaded.State.PirateRng.State);
        Assert.Equal(PirateMode.Plague, loaded.State.Match.PirateMode);

        sim.RunTicks(200);
        loaded.RunTicks(200);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void State_without_pirate_fields_gets_its_stream_and_crews_on_load()
    {
        var sim = NewSim(PirateMode.Normal);
        sim.State.PirateCrews.Clear();
        sim.State.PirateRng = new SimRandom();
        var loaded = Reload(sim);
        Assert.Equal([-1], loaded.State.PirateCrews.Select(c => c.Id));
        Assert.Equal(GameSimulation.CreatePirateRng(42).State, loaded.State.PirateRng.State);
    }

    [Fact]
    public void Debug_spawn_requests_the_next_waiting_crew_in_order()
    {
        var sim = NewSim(PirateMode.Plague, devMode: true);
        Assert.True(sim.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Success);
        Assert.Equal([true, false], sim.State.PirateCrews.Select(c => c.ArrivalRequested));
        Assert.True(sim.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Success);
        Assert.Equal([true, true], sim.State.PirateCrews.Select(c => c.ArrivalRequested));
        // DD-070: beyond the map's crew count the unused crew definitions join (debug only), then the limit applies.
        Assert.True(sim.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Success);
        Assert.True(sim.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Success);
        Assert.Equal([-1, -2, -3, -4], sim.State.PirateCrews.Select(c => c.Id));
        Assert.Equal(sim.Content.Pirates.Crews.Select(c => c.Id), sim.State.PirateCrews.Select(c => c.DefId));
        Assert.All(sim.State.PirateCrews, c => Assert.True(c.ArrivalRequested && c.Status == PirateCrewStatus.Waiting));
        Assert.Equal(CommandRejectReason.LimitReached, sim.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Reason);

        var active = NewSim(PirateMode.Normal, devMode: true);
        active.State.PirateCrews[0].Status = PirateCrewStatus.Returning;
        Assert.True(active.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Success);
        Assert.True(active.State.PirateCrews[0].ArrivalRequested);
        Assert.Single(active.State.PirateCrews); // a returning crew comes before an unused definition
    }

    [Fact]
    public void Debug_spawn_is_rejected_without_pirates_or_outside_dev_mode()
    {
        var off = NewSim(PirateMode.Off, devMode: true);
        Assert.Equal(CommandRejectReason.InvalidState, off.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Reason);
        Assert.Empty(off.State.PirateCrews);

        var normal = NewSim(PirateMode.Normal, devMode: true);
        normal.State.Match.PeacefulMode = true;
        Assert.Equal(CommandRejectReason.InvalidState, normal.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Reason);
        Assert.False(normal.State.PirateCrews[0].ArrivalRequested);

        var noDev = NewSim(PirateMode.Normal);
        Assert.Equal(CommandRejectReason.DevOnly, noDev.ExecuteNow(1, new DevSpawnPirateCrewCommand()).Reason);
        Assert.False(noDev.State.PirateCrews[0].ArrivalRequested);
    }

    [Fact]
    public void Pirate_content_matches_the_spec()
    {
        var p = TestUtil.Content.Pirates;
        Assert.Equal(["Rote Haie", "Schwarze Möwen", "Knochenbrecher", "Sturmkrähen"], p.Crews.Select(c => c.Name));
        Assert.All(p.Crews, c => Assert.Matches("^#[0-9A-Fa-f]{6}$", c.Color));
        Assert.Equal(4, p.Crews.Select(c => c.Color).Distinct().Count());
        Assert.Equal(60, p.RevierRadius);
        Assert.Equal((250, 1800.0, 1200.0, 2700.0),
            (p.Activation.MinResidents, p.Activation.MinSeconds, p.Activation.StaggerSeconds, p.Activation.ReturnDelaySeconds));
        Assert.Equal((2, 1, 1500), (p.Wave.PirateShips, p.Wave.SettlerShips, p.Wave.Treasury));
        Assert.Equal([("wood", 40), ("tools", 15), ("food", 10), ("cannons", 8)], p.Wave.Cargo.Select(c => (c.Resource, c.Amount)));
        Assert.Equal(["Piratenlager", "Piratenversteck", "Piratenfestung"], p.NestStages.Select(s => s.Name));
        Assert.Equal([400, 650, 1000], p.NestStages.Select(s => TestUtil.Content.GetBuilding(s.BuildingId).Defense!.MaxHealth));
        Assert.Equal([2, 3, 5], p.NestStages.Select(s => s.MaxShips));
        Assert.Equal([2, 4, 6], p.NestStages.Select(s => s.MaxShipsPlague));
        Assert.Contains(p.NestStages[2].UpgradeCost!.Goods, g => g.Resource == "bricks");
        Assert.Equal((300, 1, 900.0), (p.Tribute.BaseCoins, p.Tribute.CoinsPerResident, p.Tribute.DurationSeconds));
        Assert.Equal((800, 1200.0), (p.Contract.Coins, p.Contract.DurationSeconds));
        Assert.Equal(300, p.Fence.SurplusValueThreshold);
        Assert.Equal(0.2, p.Clash.HealthFloorFraction);

        var ship = TestUtil.Content.GetShip("pirate_ship");
        Assert.Equal((3, 50, 200, 10), (ship.CargoSlots, ship.SlotCapacity, ship.MaxHealth, ship.MaxCannons));
        Assert.Equal(1000, ship.BuildCost.Coins);
        Assert.Equal([("wood", 25), ("cloth", 15), ("cannons", 6)], ship.BuildCost.Goods.Select(g => (g.Resource, g.Amount)));
        Assert.True(ship.MaxSpeed > TestUtil.Content.GetShip("small_warship").MaxSpeed);
        foreach (var id in new[] { "pirate_ship", "pirate_settler_ship" })
        {
            Assert.Equal(ContentValidator.PirateFaction, TestUtil.Content.GetShip(id).FactionOnly);
            Assert.DoesNotContain(TestUtil.Content.Buildings, b => b.FactionOnly is null && b.BuildableShips.Contains(id));
        }
    }

    [Fact]
    public void Players_cannot_dev_spawn_pirate_ships()
    {
        var sim = NewSim(PirateMode.Normal, devMode: true);
        var ship = sim.State.Ships.Values.First(s => s.OwnerId == 1);
        Assert.Equal(CommandRejectReason.InvalidArgument, sim.ExecuteNow(1, new DevSpawnShipCommand("pirate_ship", ship.X, ship.Y)).Reason);
    }

    [Theory]
    [InlineData("\"buildingId\": \"pirate_hideout\"", "\"buildingId\": \"watchtower\"")]
    [InlineData("\"stepSeconds\": 5", "\"stepSeconds\": 0")]
    [InlineData("{ \"building\": \"pirate_fisher\", \"count\": 1 }", "{ \"building\": \"pirate_fisher\" }")]
    [InlineData("{ \"ship\": \"pirate_ship\" }", "{ \"ship\": \"pirate_ship\", \"upgrade\": true }")]
    [InlineData("\"rumResource\": \"alcohol\"", "\"rumResource\": \"spices\"")]
    [InlineData("\"color\": \"#C0262D\"", "\"color\": \"red\"")]
    [InlineData("\"mountedCannonsPerShip\": 3", "\"mountedCannonsPerShip\": 5")]
    [InlineData("\"plunderShare\": 0.25", "\"plunderShare\": 1.5")]
    [InlineData("\"settlerShipId\": \"pirate_settler_ship\"", "\"settlerShipId\": \"small_trading_ship\"")]
    public void Invalid_pirate_content_is_rejected(string from, string to)
    {
        var files = ContentLoader.ReadEmbeddedFiles();
        const string key = "Content/Data/pirates.json";
        Assert.Contains(from, files[key]);
        files[key] = files[key].Replace(from, to);
        Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
    }
}

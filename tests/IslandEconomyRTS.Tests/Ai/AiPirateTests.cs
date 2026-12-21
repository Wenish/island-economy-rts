using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.Systems.Pirates;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Maritime;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-069 (WP-10): the Medium AI reacts to pirates with normal commands and only its own intel.</summary>
public class AiPirateTests(ITestOutputHelper output)
{
    /// <summary>AI-only match (seed 3) a few minutes into the Develop phase, pirates still off.</summary>
    private static readonly Lazy<byte[]> DevelopedSave = new(() =>
    {
        var sim = MatchFactory.Create(TestUtil.Content, MatchConfigs.AiOnly(1, seed: 3).Calm());
        var ai = sim.State.AiStates[1];
        for (var m = 0; m < 30 && ai.Phase != AiPhases.Develop; m++) sim.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(AiPhases.Develop, ai.Phase);
        sim.RunTicks(SimConstants.TicksPerMinute * 3);
        return SaveGameSerializer.SerializeState(sim.State);
    });

    private sealed record Fixture(GameSimulation Sim, AiState Ai, SettlementState Home, PirateCrewState Crew);

    /// <summary>The developed match with pirates on; crew -1 active with its revier on the AI's home dock (no ships,
    /// no nest), the other crews never arrive. The AI knows nothing about pirates yet.</summary>
    private static Fixture Developed()
    {
        var state = SaveGameSerializer.DeserializeState(DevelopedSave.Value);
        state.Match.PirateMode = PirateMode.Normal;
        var sim = GameSimulation.FromState(TestUtil.Content, state);
        var ai = sim.State.AiStates[1];
        var home = sim.State.Settlements[ai.HomeSettlementId];
        foreach (var c in sim.State.PirateCrews) c.NextWaveTick = long.MaxValue / 2;
        var crew = sim.State.PirateCrews[0];
        crew.Status = PirateCrewStatus.Active;
        crew.HasRevier = true;
        Assert.True(MaritimeRules.TryGetHarbour(sim, home.Id, out var dock));
        (crew.RevierX, crew.RevierY) = (dock.DockX, dock.DockY);
        sim.State.Players[1].Treasury = 20_000;
        return new Fixture(sim, ai, home, crew);
    }

    private static MediumAi Brain(Fixture f) =>
        new(f.Sim, f.Ai, MatchFactory.EffectiveAiDifficulty(f.Sim.Content, f.Ai.DifficultyId));

    private static GameSimulation Reload(GameSimulation sim) =>
        GameSimulation.FromState(sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));

    private static void Raid(Fixture f, string goods, int settlementId = 0, int playerId = 1, long tick = -1) =>
        f.Sim.Emit(new SimEvent(tick < 0 ? f.Sim.State.Tick : tick, SimEventType.PirateRaid, playerId)
        {
            EntityId = settlementId == 0 ? f.Home.Id : settlementId,
            Value = f.Crew.Id,
            Message = goods,
        });

    private static List<BuildingState> Towers(Fixture f) =>
        f.Sim.State.Buildings.Values.Where(b => b.SettlementId == f.Home.Id && b.DefId == MediumAi.WatchtowerId).ToList();

    private void Dump(Fixture f, int n = 15)
    {
        foreach (var e in f.Ai.Log.TakeLast(n)) output.WriteLine($"{e.Tick / 20}s {e.Text}");
    }

    [Fact]
    public void Raids_and_plundered_ships_are_remembered_per_crew_and_expire_after_twenty_minutes()
    {
        var f = Developed();
        var content = f.Sim.Content;
        Raid(f, "tools:99", tick: f.Sim.State.Tick - 1); // already seen last tick
        Raid(f, "tools:10,wood:5");
        f.Sim.Emit(new SimEvent(f.Sim.State.Tick, SimEventType.PirateShipPlundered, 1) { EntityId = 1, Value = f.Crew.Id, Message = "cloth:4" });
        Raid(f, "tools:99", playerId: 2);               // not an AI player
        MediumAi.RecordPirateEvents(f.Sim);

        var expected = 10L * PirateNestRules.GoodValue(content, "tools") + 5L * PirateNestRules.GoodValue(content, "wood")
            + 4L * PirateNestRules.GoodValue(content, "cloth");
        Assert.True(expected > 0);
        Assert.Equal(expected, Brain(f).RecentPirateLosses(f.Crew.Id));
        Assert.Equal(0, Brain(f).RecentPirateLosses(-2));
        Assert.Equal(f.Sim.State.Tick, f.Ai.Memory[$"pirRaid:{f.Home.Id}"]);

        var copy = Reload(f.Sim);
        Assert.Equal(expected, new MediumAi(copy, copy.State.AiStates[1], MatchFactory.EffectiveAiDifficulty(content, f.Ai.DifficultyId))
            .RecentPirateLosses(f.Crew.Id));

        f.Sim.State.Tick += SimTime.SecondsToTicks(MediumAi.LossWindowSeconds) + SimConstants.TicksPerMinute;
        Assert.Equal(0, Brain(f).RecentPirateLosses(f.Crew.Id));
        Brain(f).ManagePirates(f.Home);
        Assert.DoesNotContain(f.Ai.Memory.Keys, k => k.StartsWith("pirLoss:") || k.StartsWith("pirRaid:"));
    }

    [Fact]
    public void A_ship_sunk_by_pirates_emits_PirateShipSunk_and_counts_as_a_loss()
    {
        var f = Developed();
        var sim = f.Sim;
        var content = sim.Content;
        Assert.True(MaritimeRules.TryGetHarbour(sim, f.Home.Id, out var dock));
        var victim = Sea.Spawn(sim, 1, dock.DockX + 0.5, dock.DockY + 0.5);
        victim.AutoSurrender = false;
        victim.Health = 1;
        MaritimeRules.AddCargo(victim, content.GetShip(victim.DefId), "tools", 5);
        var pirate = GameSimulation.CreateShip(sim.State, content.GetShip(content.Pirates.Wave.PirateShipId), f.Crew.Id,
            victim.X + 1.5, victim.Y, 0);
        pirate.MountedCannons = content.Pirates.Wave.MountedCannonsPerShip;
        sim.DrainEvents();

        Assert.True(Sea.RunUntil(sim, () => !sim.State.Ships.ContainsKey(victim.Id), 200), "ship not sunk");
        var events = sim.DrainEvents();
        Assert.Contains(events, e => e.Type == SimEventType.ShipDestroyed && e.EntityId == victim.Id);
        var sunk = Assert.Single(events, e => e.Type == SimEventType.PirateShipSunk);
        Assert.Equal((1, victim.Id, (long)f.Crew.Id, $"{victim.DefId};tools:5"), (sunk.PlayerId, sunk.EntityId, sunk.Value, sunk.Message));

        var def = content.GetShip(victim.DefId);
        var expected = def.BuildCost.Coins + def.BuildCost.Goods.Sum(g => (long)g.Amount * PirateNestRules.GoodValue(content, g.Resource))
            + 5L * PirateNestRules.GoodValue(content, "tools");
        Assert.Equal(expected, Brain(f).RecentPirateLosses(f.Crew.Id));
    }

    [Fact]
    public void A_raid_makes_the_ai_build_one_watchtower_once_unlocked_and_affordable()
    {
        var f = Developed();
        foreach (var res in new[] { "wood", "bricks", "tools", "cannons" }) f.Home.Inventory[res] = 30;
        Brain(f).ManagePirates(f.Home);
        Assert.Empty(Towers(f)); // no raid, no tower

        Raid(f, "wood:3");
        MediumAi.RecordPirateEvents(f.Sim);
        Brain(f).ManagePirates(f.Home);
        Assert.Empty(Towers(f)); // not unlocked (settlers)
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("not unlocked"));

        var house = f.Sim.State.Buildings.Values.First(b => b.OwnerId == 1 && b.Residence is not null);
        house.Residence!.TierId = "settlers";
        house.Residence.Residents = 200;
        var rejected = f.Ai.CommandsRejected;
        Brain(f).ManagePirates(f.Home);
        Dump(f);
        var tower = Assert.Single(Towers(f));
        Assert.Equal(1, tower.OwnerId);
        Assert.Equal(rejected, f.Ai.CommandsRejected);
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("watchtower"));

        Brain(f).ManagePirates(f.Home);
        Assert.Single(Towers(f)); // at most one per raid and cooldown
    }

    [Fact]
    public void Without_tower_goods_the_main_ship_fetches_them_from_the_trader()
    {
        var f = Developed();
        var house = f.Sim.State.Buildings.Values.First(b => b.OwnerId == 1 && b.Residence is not null);
        house.Residence!.TierId = "settlers";
        house.Residence.Residents = 200;
        f.Home.Inventory.Remove("cannons");
        foreach (var res in new[] { "wood", "bricks", "tools" }) f.Home.Inventory[res] = 30;
        f.Ai.ShipTask = "";
        Raid(f, "wood:3");
        MediumAi.RecordPirateEvents(f.Sim);
        Brain(f).ManagePirates(f.Home);
        Assert.Equal("PirateTowerSupply", f.Ai.ShipTask);

        Assert.True(Sea.RunUntil(f.Sim, () => Towers(f).Count > 0, SimConstants.TicksPerMinute * 12), "no watchtower");
        Dump(f);
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("for the watchtower"));
    }

    [Fact]
    public void Route_ships_in_known_pirate_waters_surrender_unless_armed_and_unknown_waters_change_nothing()
    {
        var f = Developed();
        var ship = f.Sim.State.Ships.Values.First(s => s.OwnerId == 1);
        var route = new TradeRouteState
        {
            Id = 9001,
            OwnerId = 1,
            Name = "Pirate Run",
            Stops = [new TradeRouteStop { Kind = RouteStopKind.Settlement, TargetId = f.Home.Id }],
        };
        f.Sim.State.TradeRoutes[route.Id] = route;
        ship.TradeRouteId = route.Id;
        ship.AutoSurrender = false;

        Brain(f).ManagePirates(f.Home);
        Assert.False(ship.AutoSurrenders); // the AI knows nothing about the crew

        PirateIntelRules.NoteSighting(f.Sim, 1, f.Crew.Id);
        Assert.Equal(PirateIntelLevel.Rumor, PirateIntelRules.Level(f.Sim, 1, f.Crew.Id));
        Brain(f).ManagePirates(f.Home);
        Assert.True(ship.AutoSurrenders);

        ship.MountedCannons = f.Sim.Content.Pirates.Wave.MountedCannonsPerShip;
        Brain(f).ManagePirates(f.Home);
        Assert.False(ship.AutoSurrenders);
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("crosses pirate waters"));
    }

    [Fact]
    public void Colony_candidates_inside_known_reviers_rank_lower()
    {
        var f = Developed();
        var (x, y) = (f.Crew.RevierX, f.Crew.RevierY);
        var far = f.Sim.Content.Pirates.RevierRadius * f.Sim.Content.Pirates.Intel.RumorRadiusFactor * 3;
        Assert.Equal(0, Brain(f).PirateIslandPenalty(x, y));
        PirateIntelRules.NoteSighting(f.Sim, 1, f.Crew.Id);
        Assert.Equal(MediumAi.RumorRevierPenalty, Brain(f).PirateIslandPenalty(x, y));
        PirateIntelRules.MarkKnown(f.Sim, 1, f.Crew.Id);
        Assert.Equal(MediumAi.KnownRevierPenalty, Brain(f).PirateIslandPenalty(x, y));
        Assert.Equal(0, Brain(f).PirateIslandPenalty(x + far, y + far));
    }

    /// <summary>Founds crew -1's nest on the best site the AI's ships can reach (no crew ships remain).</summary>
    private static SettlementState FoundNest(Fixture f)
    {
        var sim = f.Sim;
        var nav = WaterNavigation.For(sim);
        Assert.True(MaritimeRules.TryGetHarbour(sim, f.Home.Id, out var dock));
        var component = nav.ComponentOf(dock.DockTile);
        var site = PirateNestRules.RankSites(sim, f.Crew).First(s => nav.ComponentOf(s.Water) == component);
        var ship = GameSimulation.CreateShip(sim.State, sim.Content.GetShip(sim.Content.Pirates.Wave.SettlerShipId), f.Crew.Id,
            site.Water.X + 0.5, site.Water.Y + 0.5, 0);
        foreach (var g in PirateNestRules.NestDefinition(sim.Content).BuildCost.Goods)
            MaritimeRules.AddCargo(ship, sim.Content.GetShip(ship.DefId), g.Resource, g.Amount);
        f.Crew.Treasury = 5000;
        f.Crew.HasSite = true;
        (f.Crew.SiteX, f.Crew.SiteY, f.Crew.SiteRotation) = (site.Origin.X, site.Origin.Y, site.Rotation);
        Assert.True(PirateNestRules.CanFound(sim, f.Crew, ship, new PlacementPreview()), "nest site not foundable");
        var nest = PirateNestRules.Found(sim, f.Crew, ship);
        sim.State.Ships.Remove(ship.Id);
        return nest;
    }

    [Fact]
    public void Losses_above_the_tribute_price_send_the_unarmed_main_ship_to_pay_a_known_crew()
    {
        var f = Developed();
        FoundNest(f);
        var ship = f.Sim.State.Ships.Values.First(s => s.OwnerId == 1 && s.TradeRouteId == 0);
        ship.MountedCannons = 0;
        f.Ai.ShipTask = "";
        Raid(f, "tools:200");
        MediumAi.RecordPirateEvents(f.Sim);
        var price = PirateVisitRules.TributePrice(f.Sim, 1);
        Assert.True(Brain(f).RecentPirateLosses(f.Crew.Id) > price);

        PirateIntelRules.NoteSighting(f.Sim, 1, f.Crew.Id);
        Brain(f).ManagePirates(f.Home);
        Assert.NotEqual("PirateTribute", f.Ai.ShipTask); // a rumor does not reveal the nest

        PirateIntelRules.MarkKnown(f.Sim, 1, f.Crew.Id);
        Brain(f).ManagePirates(f.Home);
        Assert.Equal("PirateTribute", f.Ai.ShipTask);
        Assert.NotEmpty(ship.Orders);

        var copy = Reload(f.Sim);
        f.Sim.RunTicks(SimConstants.TicksPerMinute);
        copy.RunTicks(SimConstants.TicksPerMinute);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(f.Sim.State), SaveGameSerializer.SerializeStateJson(copy.State));

        Assert.True(Sea.RunUntil(f.Sim, () => f.Crew.HasTributeFrom(1, f.Sim.State.Tick), SimConstants.TicksPerMinute * 10), "tribute not paid");
        Dump(f);
        Assert.Contains(f.Ai.Log, e => e.Text.Contains("Paid tribute"));
        Assert.True(f.Ai.Memory.ContainsKey($"pirTribTry:{f.Crew.Id}"));
    }
}

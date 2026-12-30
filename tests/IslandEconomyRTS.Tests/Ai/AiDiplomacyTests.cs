using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Ai;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;
using IslandEconomyRTS.Tests.Military;

namespace IslandEconomyRTS.Tests.Ai;

/// <summary>DD-133: ultimatum thresholds per difficulty, land-unit strength and wars for land.</summary>
public class AiDiplomacyTests
{
    private sealed class Fixture
    {
        public required GameSimulation Sim { get; init; }
        public required AiState Ai { get; init; }
        public required AiDifficultyDefinition Diff { get; init; }
        public SettlementState Home => Sim.State.Settlements[Ai.HomeSettlementId];
        public MediumAi Brain() => new(Sim, Ai, Diff);
        public void Step() => Brain().StepDiplomacy();
        public DiplomaticRelationState Rel(int other = 2) => DiplomacyRules.GetRelation(Sim, 1, other)!;
        public DiplomaticOfferKind? Offer(int other = 2) => Rel(other).PendingOffer?.Kind;
    }

    /// <summary>Player 1 is the AI under test on west_isle; the other players are passive.</summary>
    private static Fixture Setup(string difficulty, SlotKind second = SlotKind.Human, bool third = false)
    {
        var slots = new List<PlayerSlotConfig>
        {
            new() { SlotIndex = 0, Kind = SlotKind.Ai, Name = "P1", AiDifficultyId = difficulty },
            new() { SlotIndex = 1, Kind = second, Name = "P2", AiDifficultyId = "medium" },
        };
        if (third) slots.Add(new PlayerSlotConfig { SlotIndex = 2, Kind = SlotKind.Ai, Name = "P3", AiDifficultyId = "medium" });
        var sim = GameSimulation.CreateNew(TestUtil.Content, new MatchConfig { Seed = 42, Slots = slots }.Calm());
        foreach (var a in sim.State.AiStates.Values) a.Paused = true;
        sim.State.Match.DevMode = true;
        Sea.Ok(sim, 1, new FoundSettlementCommand(Sites.Ship(sim, 1).Id, Sites.TradingPost, Sites.TradingPostRotation));
        var ai = sim.State.AiStates[1];
        ai.HomeSettlementId = Sites.Settlement(sim).Id;
        ai.Phase = AiPhases.Develop;
        sim.DrainEvents();
        return new Fixture { Sim = sim, Ai = ai, Diff = sim.Content.FindAiDifficulty(difficulty)! };
    }

    private static void Opinion(Fixture f, int opinion, int other = 2)
    {
        var rel = f.Rel(other);
        rel.ProvocationModifier = 0;
        rel.ProvocationModifier = opinion - DiplomacyRules.GetOpinion(f.Sim, 1, other);
        Assert.Equal(opinion, DiplomacyRules.GetOpinion(f.Sim, 1, other));
    }

    private static void Occupy(GameSimulation sim, int player, string islandId)
    {
        var ship = Sea.Spawn(sim, player, 64.5, 42.5);
        var index = sim.Map.GetIslandIndex(islandId);
        var (origin, rotation) = FoundingSites.Best(sim, player, index, ship, nearShip: false, new PlacementPreview())!.Value;
        var core = sim.Content.SettlementCoreBuilding;
        var nav = WaterNavigation.For(sim);
        var water = Footprint.FrontTiles(origin, core.Footprint.Width, core.Footprint.Height, rotation).First(nav.IsNavigable);
        new ScenarioBuilder(sim).TeleportShip(ship, water.X + 0.5, water.Y + 0.5);
        for (var i = 0; i < core.BuildCost.Goods.Count; i++)
        {
            ship.Cargo[i].Resource = core.BuildCost.Goods[i].Resource;
            ship.Cargo[i].Amount = core.BuildCost.Goods[i].Amount;
        }
        sim.State.Players[player].Treasury = Math.Max(sim.State.Players[player].Treasury, 5000);
        Sea.Ok(sim, player, new FoundSettlementCommand(ship.Id, origin, rotation));
        sim.State.Ships.Remove(ship.Id);
    }

    private static void FillHome(Fixture f)
    {
        var until = f.Sim.State.Tick + SimTime.SecondsToTicks(3600);
        f.Ai.Memory[$"nosite:{AiContentIds.Marketplace}:{f.Home.Id}"] = until;
        f.Ai.Memory[$"nosite:{AiContentIds.PioneerResidence}:{f.Home.Id}"] = until;
    }

    /// <summary>An hour into the match with a castle, an army, a full home and every island taken.</summary>
    private static Fixture Crowded(string difficulty = "hard", SlotKind second = SlotKind.Ai, bool third = false, bool leaveFree = false)
    {
        var f = Setup(difficulty, second, third);
        var house = Eco.Force(f.Sim, "pioneer_residence", Sites.Residence);
        house.Residence!.TierId = "settlers";
        house.Residence.Residents = 200;
        Eco.Force(f.Sim, MediumAi.CastleId, Sites.InlandGrass);
        Troops.Spawn(f.Sim, MediumAi.InfantryId, 6, Troops.WestX, Troops.RowY);
        Occupy(f.Sim, 2, "east_isle");
        Occupy(f.Sim, third ? 3 : 2, "timber_isle");
        if (!leaveFree) Occupy(f.Sim, 2, "sugar_isle");
        f.Sim.State.Tick = SimTime.SecondsToTicks(MediumAi.LandWarAfterSeconds);
        FillHome(f);
        f.Sim.DrainEvents();
        return f;
    }

    [Theory]
    [InlineData("medium", 25, true)]
    [InlineData("medium", 26, false)]
    [InlineData("hard", 35, true)]
    [InlineData("hard", 36, false)]
    [InlineData("unbeatable", 40, true)]
    [InlineData("unbeatable", 41, false)]
    [InlineData("easy", 0, false)]
    public void Ultimatums_follow_the_difficulty(string difficulty, int opinion, bool issued)
    {
        var f = Setup(difficulty);
        Opinion(f, opinion);
        f.Step();
        Assert.Equal(issued, f.Offer() == DiplomaticOfferKind.Ultimatum);
    }

    [Theory]
    [InlineData("medium", 30, true)]
    [InlineData("medium", 31, false)]
    [InlineData("hard", 42, true)]
    [InlineData("hard", 43, false)]
    [InlineData("unbeatable", 48, true)]
    [InlineData("easy", 0, false)]
    public void Trade_agreement_ultimatums_scale_with_the_threshold(string difficulty, int opinion, bool issued)
    {
        var f = Setup(difficulty);
        f.Rel().Status = DiplomaticStatus.TradeAgreement;
        Opinion(f, opinion);
        f.Step();
        Assert.Equal(issued, f.Offer() == DiplomaticOfferKind.Ultimatum);
    }

    [Fact]
    public void Land_units_add_to_the_ai_strength_only()
    {
        var f = Setup("hard");
        var plain = DiplomacyRules.ComputeStrength(f.Sim, 1);
        Assert.Equal(plain, MediumAi.AiStrength(f.Sim, 1));
        var units = Troops.Spawn(f.Sim, MediumAi.InfantryId, 2, Troops.WestX, Troops.RowY);
        Assert.Equal(plain, DiplomacyRules.ComputeStrength(f.Sim, 1));
        var full = MediumAi.AiStrength(f.Sim, 1);
        Assert.True(full > plain);
        units[0].Health /= 2;
        Assert.True(MediumAi.AiStrength(f.Sim, 1) < full);
    }

    [Theory]
    [InlineData("medium", false)]
    [InlineData("easy", false)]
    [InlineData("hard", true)]
    [InlineData("unbeatable", true)]
    public void Only_the_harder_levels_weigh_land_units_for_peace(string difficulty, bool offers)
    {
        var f = Setup(difficulty);
        Troops.Spawn(f.Sim, MediumAi.InfantryId, 8, Troops.WestX, Troops.RowY);
        Sea.Ok(f.Sim, 2, new DeclareWarCommand(1));
        f.Step();
        Assert.Equal(offers, f.Offer() == DiplomaticOfferKind.ReparationsPeace);
    }

    [Fact]
    public void No_reparations_peace_during_an_attack()
    {
        var f = Setup("medium");
        Eco.Force(f.Sim, "pioneer_residence", Sites.Residence).Residence!.Residents = 400;
        Sea.Ok(f.Sim, 2, new DeclareWarCommand(1));
        f.Ai.Memory[MediumAi.OffStageKey] = (long)OffenseStage.Siege;
        f.Step();
        Assert.Null(f.Offer());
        f.Ai.Memory.Remove(MediumAi.OffStageKey);
        f.Step();
        Assert.Equal(DiplomaticOfferKind.ReparationsPeace, f.Offer());
    }

    [Fact]
    public void No_reparations_peace_before_the_first_attack_of_a_land_war()
    {
        var f = Setup("medium");
        Eco.Force(f.Sim, "pioneer_residence", Sites.Residence).Residence!.Residents = 400;
        Sea.Ok(f.Sim, 2, new DeclareWarCommand(1));
        f.Ai.Memory[MediumAi.LandWarKey] = 2;
        f.Ai.Memory[MediumAi.LandWarHoldKey] = f.Sim.State.Tick + 10_000;
        f.Step();
        Assert.Null(f.Offer());
        f.Ai.Memory.Remove(MediumAi.LandWarHoldKey);
        f.Step();
        Assert.Equal(DiplomaticOfferKind.ReparationsPeace, f.Offer());
    }

    [Fact]
    public void A_crowded_ai_declares_war_on_another_ai()
    {
        var f = Crowded();
        Assert.True(f.Brain().HomeIslandFull(f.Home));
        Assert.False(f.Brain().FreeIslandInReach(f.Home));
        f.Step();
        Assert.Equal(DiplomaticStatus.War, f.Rel().Status);
        Assert.Equal(2, f.Ai.Memory[MediumAi.LandWarKey]);
        Assert.Equal(0, f.Ai.CommandsRejected);
    }

    [Fact]
    public void Humans_get_an_ultimatum_before_a_war_for_land()
    {
        var f = Crowded("unbeatable", SlotKind.Human);
        f.Rel().Status = DiplomaticStatus.TradeAgreement;
        f.Step();
        Assert.Equal(DiplomaticStatus.Peace, f.Rel().Status);
        Assert.Equal(DiplomaticOfferKind.Ultimatum, f.Offer());
        Sea.Ok(f.Sim, 2, new RespondDiplomacyCommand(1, false));
        Assert.Equal(DiplomaticStatus.War, f.Rel().Status);
        f.Step();
        Assert.Equal(2, f.Ai.Memory[MediumAi.LandWarKey]);
    }

    [Fact]
    public void A_paid_ultimatum_holds_off_the_next_war_for_land()
    {
        var f = Crowded(second: SlotKind.Human);
        f.Step();
        f.Sim.State.Players[2].Treasury = 5000;
        Sea.Ok(f.Sim, 2, new RespondDiplomacyCommand(1, true));
        f.Step();
        Assert.False(f.Ai.Memory.ContainsKey(MediumAi.LandWarKey));
        f.Sim.State.Tick += SimTime.SecondsToTicks(120);
        f.Step();
        Assert.NotEqual(DiplomaticOfferKind.Ultimatum, f.Offer());
        Assert.Equal(DiplomaticStatus.Peace, f.Rel().Status);
    }

    [Fact]
    public void Only_one_war_for_land_at_a_time()
    {
        var f = Crowded(third: true);
        f.Step();
        var first = (int)f.Ai.Memory[MediumAi.LandWarKey];
        var second = first == 2 ? 3 : 2;
        Assert.Equal(DiplomaticStatus.War, f.Rel(first).Status);
        f.Sim.State.Tick += SimTime.SecondsToTicks(1200);
        FillHome(f);
        f.Step();
        Assert.NotEqual(DiplomaticStatus.War, f.Rel(second).Status);

        var loaded = Troops.Reload(f.Sim);
        Assert.Equal(first, loaded.State.AiStates[1].Memory[MediumAi.LandWarKey]);

        DiplomacyRules.SetStatus(f.Sim, 1, first, DiplomaticStatus.Peace, first);
        f.Step();
        Assert.False(f.Ai.Memory.ContainsKey(MediumAi.LandWarKey));
        f.Sim.State.Tick = f.Ai.Memory[MediumAi.LandWarNextKey];
        FillHome(f);
        f.Step();
        Assert.True(f.Ai.Memory.ContainsKey(MediumAi.LandWarKey));
    }

    [Fact]
    public void No_war_for_land_without_its_conditions()
    {
        var early = Crowded();
        early.Sim.State.Tick -= 1;
        early.Step();
        Assert.Equal(DiplomaticStatus.Peace, early.Rel().Status);

        var roomy = Crowded();
        roomy.Ai.Memory.Remove($"nosite:{AiContentIds.Marketplace}:{roomy.Home.Id}");
        roomy.Step();
        Assert.Equal(DiplomaticStatus.Peace, roomy.Rel().Status);

        var free = Crowded(leaveFree: true);
        Assert.True(free.Brain().FreeIslandInReach(free.Home));
        free.Step();
        Assert.Equal(DiplomaticStatus.Peace, free.Rel().Status);

        var weak = Crowded();
        var post = weak.Sim.State.Buildings[Sites.Settlement(weak.Sim, 2).TradingPostBuildingId];
        Troops.Spawn(weak.Sim, MediumAi.InfantryId, 12, post.Origin.X + 0.5, post.Origin.Y + 0.5, owner: 2);
        weak.Step();
        Assert.Equal(DiplomaticStatus.Peace, weak.Rel().Status);

        var medium = Crowded("medium");
        medium.Step();
        Assert.Equal(DiplomaticStatus.Peace, medium.Rel().Status);

        var peaceful = Crowded();
        peaceful.Sim.State.Match.PeacefulMode = true;
        peaceful.Step();
        Assert.Equal(DiplomaticStatus.Peace, peaceful.Rel().Status);
    }
}

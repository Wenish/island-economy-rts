using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Tests.Natives;

/// <summary>DD-083: native content, config, tribe state and save versions.</summary>
public class NativeContentTests
{
    private static ContentDatabase Db => TestUtil.Content;
    private static readonly DateTime Created = new(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Natives_ContentLoads()
    {
        var n = Db.Natives;
        Assert.Equal(["tobacco_products", "spices"], n.Offers.Select(o => o.Resource));
        Assert.Equal("native_tobacco_roller", n.FindOffer("tobacco")!.ProcessorBuildingId);
        Assert.Null(n.FindOffer("spices")!.ProcessorBuildingId);
        Assert.Equal((12, 7, 4), (n.Count.FewDivisor, n.Count.NormalDivisor, n.Count.ManyDivisor));
        Assert.Equal(["Stranger", "Acquainted", "Friend", "Trusted"], n.Trade.FriendshipTiers.Select(t => t.Name));
        Assert.Equal(1.5, n.Trade.FriendshipTiers[0].CreditPerDeliveredTon);
        Assert.Equal(2.0, n.Trade.FriendshipTiers[^1].CreditPerDeliveredTon);
        Assert.Equal("Friend", n.Trade.FriendshipTiers[n.Relocation.MinFriendshipTier].Name);
        Assert.Equal(900, n.Curse.DurationSeconds);
        Assert.Equal(0.5, n.Curse.DroughtFactor);
        Assert.Equal((3, 6), (n.Village.StartHuts, n.Village.MaxHuts));
        Assert.Equal(2, n.Warriors.Start);

        var chief = Db.GetBuilding(n.Village.ChiefHutBuildingId);
        Assert.Equal(7, chief.TerritoryRadius);
        Assert.True(chief.IsWarehouse);
        Assert.NotNull(chief.Defense);

        var tier = Db.GetTier("natives");
        Assert.DoesNotContain(Db.Tiers, t => t.Id == "natives");
        Assert.Equal("native_hut", tier.ResidenceBuildingId);
        Assert.Equal(4, tier.MaxResidentsPerResidence);
        Assert.Equal(new FootprintDefinition { Width = 2, Height = 2 }, Db.GetBuilding("native_hut").Footprint);
        Assert.Equal(["food", "cloth", "alcohol"], tier.Needs.Select(x => x.Target));
        Assert.True(tier.Needs.Single(x => x.Target == "food").RequiredForGrowth);
    }

    [Fact]
    public void NativeBuildings_FactionOnlyAndCostOnlyWoodAndFood()
    {
        var natives = Db.Buildings.Where(b => b.FactionOnly == ContentValidator.NativeFaction).ToList();
        Assert.Equal(11, natives.Count);
        Assert.All(natives, b =>
        {
            Assert.False(b.Placeable, b.Id);
            Assert.Equal(0, b.BuildCost.Coins);
            Assert.All(b.BuildCost.Goods, g => Assert.Contains(g.Resource, new[] { "wood", "food" }));
            Assert.Equal(0, b.UpkeepPerMinute);
        });
        Assert.Equal([("bast", 2)], Db.GetBuilding("native_weaving_hut").Recipe!.Inputs.Select(i => (i.Resource, i.Amount)));
        Assert.Equal([("food", 2)], Db.GetBuilding("native_brew_hut").Recipe!.Inputs.Select(i => (i.Resource, i.Amount)));
        Assert.Equal("tobacco", Db.GetBuilding("native_tobacco_field").RequiredFertility);
        Assert.Equal("spices", Db.GetBuilding("native_spice_field").RequiredFertility);
    }

    [Fact]
    public void NativeWarrior_IsFactionUnitNotListedForPlayers()
    {
        var warrior = Db.FindUnit("native_warrior");
        Assert.NotNull(warrior);
        Assert.Equal(ContentValidator.NativeFaction, warrior.FactionOnly);
        Assert.DoesNotContain(Db.Units, u => u.Id == "native_warrior");
        Assert.All(Db.Units, u => Assert.Null(u.FactionOnly));
        Assert.Equal(0, warrior.Cost.Coins);
    }

    [Fact]
    public void Bast_IsNotTradable()
    {
        Assert.False(Db.FindResource("bast")!.Tradable);
        Assert.All(Db.Traders, t => Assert.DoesNotContain(t.Goods, g => g.Resource == "bast"));
        Assert.All(Db.Buildings.Where(b => b.FactionOnly is null),
            b => Assert.DoesNotContain("bast", (b.Recipe?.Inputs ?? []).Concat(b.Recipe?.Outputs ?? []).Select(g => g.Resource)));
    }

    [Theory]
    [InlineData("natives.json", "\"buildGoods\": [ \"wood\", \"food\" ]", "\"buildGoods\": [ \"wood\" ]", "may only cost the village buildGoods")]
    [InlineData("natives.json", "\"buildGoods\": [ \"wood\", \"food\" ]", "\"buildGoods\": [ \"wood\", \"food\", \"tools\" ]", "build good 'tools' is produced by no native building")]
    [InlineData("natives.json", ", \"processorBuildingId\": \"native_tobacco_roller\"", "", "the field must produce the offered good")]
    [InlineData("natives.json", "\"acceptedGoods\": [ \"cloth\", \"alcohol\" ]", "\"acceptedGoods\": [ \"cloth\", \"bast\" ]", "accepted good 'bast' must be tradable")]
    [InlineData("natives.json", "\"creditPerDeliveredTon\": 2.0", "\"creditPerDeliveredTon\": 1.0", "non-decreasing creditPerDeliveredTon")]
    [InlineData("natives.json", "\"unitId\": \"native_warrior\"", "\"unitId\": \"infantry\"", "must be a native faction unit")]
    [InlineData("natives.json", "\"minFriendshipTier\": 2", "\"minFriendshipTier\": 4", "minFriendshipTier must index")]
    [InlineData("buildings.json", "\"factionOnly\": \"natives\"", "\"factionOnly\": \"aliens\"", "unknown factionOnly 'aliens'")]
    [InlineData("buildings.json", "\"inputs\": [ { \"resource\": \"food\", \"amount\": 2 } ], \"outputs\": [ { \"resource\": \"alcohol\"",
        "\"inputs\": [ { \"resource\": \"cattle\", \"amount\": 2 } ], \"outputs\": [ { \"resource\": \"alcohol\"", "input 'cattle' is produced by no native building")]
    [InlineData("buildings.json", "\"inputs\": [ { \"resource\": \"wool\", \"amount\": 2 } ], \"outputs\": [ { \"resource\": \"cloth\"",
        "\"inputs\": [ { \"resource\": \"bast\", \"amount\": 2 } ], \"outputs\": [ { \"resource\": \"cloth\"", "player buildings cannot use non-tradable goods")]
    [InlineData("traders.json", "{ \"resource\": \"wood\",", "{ \"resource\": \"bast\",", "non-tradable good 'bast'")]
    [InlineData("units.json", "\"role\": \"melee\", \"factionOnly\": \"natives\",", "\"role\": \"melee\",", "factionUnits need a known factionOnly")]
    public void Validation_RejectsInvalidNativeContent(string file, string from, string to, string error)
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        var key = ContentLoader.DataPrefix + file;
        var text = files[key].ReplaceLineEndings("\n");
        Assert.Contains(from, text);
        files[key] = text.Replace(from, to);
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains(error));
    }

    [Fact]
    public void Validation_RejectsMissingNativesFile()
    {
        var files = new Dictionary<string, string>(ContentLoader.ReadEmbeddedFiles());
        files.Remove(ContentLoader.DataPrefix + "natives.json");
        var ex = Assert.Throws<ContentValidationException>(() => ContentLoader.LoadFromFiles(files));
        Assert.Contains(ex.Errors, e => e.Contains("natives.json"));
    }

    [Fact]
    public void OwnerIds_NativesDisjointFromPiratesAndPlayers()
    {
        Assert.Equal(-10, SimConstants.NativeOwnerId(0));
        Assert.Equal(-11, SimConstants.NativeOwnerId(1));
        Assert.True(SimConstants.IsNative(SimConstants.NativeOwnerId(SimConstants.MaxNativeTribes - 1)));
        Assert.False(SimConstants.IsNative(SimConstants.NativeOwnerId(SimConstants.MaxNativeTribes)));
        for (var id = -SimConstants.MaxPirateCrews; id <= 10; id++) Assert.False(SimConstants.IsNative(id), id.ToString());
        for (var i = 0; i < SimConstants.MaxNativeTribes; i++) Assert.False(SimConstants.IsPirate(SimConstants.NativeOwnerId(i)));
    }

    [Fact]
    public void MatchConfig_NativeModeDefaultsToNormal()
    {
        var config = new MatchConfig();
        Assert.Equal(NativeMode.Normal, config.NativeMode);
        Assert.True(config.NativesEnabled);
        config.PeacefulMode = true;
        Assert.True(config.NativesEnabled);
        config.NativeMode = NativeMode.Off;
        Assert.False(config.NativesEnabled);
        Assert.Equal([NativeMode.Off, NativeMode.Few, NativeMode.Normal, NativeMode.Many], Enum.GetValues<NativeMode>());
    }

    [Fact]
    public void Save_RoundTripsTribesAndFractionalCredit()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.Match.NativeMode = NativeMode.Many;
        var tribe = new NativeTribeState
        {
            Id = SimConstants.NativeOwnerId(0), Name = "Arawak", IslandId = "timber_isle", OfferResource = "spices",
            SettlementId = 77, ChiefHutBuildingId = 78, Coastal = true, Workforce = 12, NextStepTick = 400,
        };
        var rel = tribe.Relation(1);
        rel.Credit = 1.0 / 3.0;
        rel.Friendship = 12.5;
        rel.Discovered = true;
        tribe.Relation(2).AtWar = true;
        tribe.Relation(2).CurseExpiresTick = 18000;
        tribe.Relation(2).CurseSettlementId = 5;
        sim.State.NativeTribes.Add(tribe);

        var loaded = SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State));
        Assert.Equal(NativeMode.Many, loaded.Match.NativeMode);
        var t = Assert.Single(loaded.NativeTribes);
        Assert.Same(t, loaded.FindNativeTribe(-10));
        Assert.Null(loaded.FindNativeTribe(-11));
        Assert.Equal(("Arawak", "timber_isle", "spices", 77, 78, true), (t.Name, t.IslandId, t.OfferResource, t.SettlementId, t.ChiefHutBuildingId, t.Coastal));
        Assert.Equal(1.0 / 3.0, t.FindRelation(1)!.Credit);
        Assert.Equal(12.5, t.FindRelation(1)!.Friendship);
        Assert.False(t.IsAtWarWith(1));
        Assert.True(t.IsAtWarWith(2));
        Assert.True(t.FindRelation(2)!.IsCursed(17999));
        Assert.False(t.FindRelation(2)!.IsCursed(18000));
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded));
    }

    [Fact]
    public void Save_OlderFormatLoadsWithNativesOff()
    {
        Assert.True(SaveGameSerializer.CurrentFormatVersion >= 18);
        var sim = TestUtil.NewQuickPlay();
        sim.State.Match.NativeMode = NativeMode.Normal;

        Assert.Equal(NativeMode.Normal, ReadBack(SaveGameSerializer.CurrentFormatVersion).Match.NativeMode);
        Assert.Equal(NativeMode.Off, ReadBack(17).Match.NativeMode);

        // DD-154: warriors stay with their village, soldiers of players keep the aggressive stance.
        var warrior = GameSimulation.CreateUnit(sim.State, Db.GetUnit("native_warrior"), -10, 40, 40, 0);
        var soldier = GameSimulation.CreateUnit(sim.State, Db.GetUnit("infantry"), 1, 42, 40, 0);
        foreach (var (format, expected) in new[] { (20, UnitStance.Defensive), (SaveGameSerializer.CurrentFormatVersion, UnitStance.Normal) })
        {
            var units = ReadBack(format).Units;
            Assert.Equal((expected, UnitStance.Normal), (units[warrior.Id].Stance, units[soldier.Id].Stance));
        }

        GameState ReadBack(int format)
        {
            var header = SaveGameSerializer.CreateHeader(sim.State, "natives", Created);
            header.FormatVersion = format;
            using var ms = new MemoryStream();
            SaveGameSerializer.Write(ms, header, sim.State);
            ms.Position = 0;
            return SaveGameSerializer.Read(ms, TestUtil.Content).State;
        }
    }

    [Fact]
    public void Save_ContinuesAfterLoadWithNativeState()
    {
        var sim = TestUtil.NewQuickPlay();
        sim.State.NativeTribes.Add(new NativeTribeState { Id = SimConstants.NativeOwnerId(0), Name = "Taino", IslandId = "x", OfferResource = "spices" });
        sim.RunTicks(20);
        var copy = GameSimulation.FromState(TestUtil.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        sim.RunTicks(40);
        copy.RunTicks(40);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(copy.State));
    }
}

using System.Globalization;
using IslandEconomyRTS.Client.UI.Guide;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.Scenarios;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.Systems.Maritime;
using IslandEconomyRTS.Simulation.World;
using Xunit.Abstractions;

namespace IslandEconomyRTS.Tests;

/// <summary>DD-130: part 2 of the beginner guide leads to the first Citizen house with a working economy.</summary>
public class GuideCitizensTests(ITestOutputHelper output)
{
    private const int Player = 1;

    /// <summary>A player who does nothing but what the guide points to, exactly on its suggestions, with the start cargo, real
    /// building times and no dev commands.</summary>
    internal sealed class Follower
    {
        public GameSimulation Sim { get; private set; }
        public GuideProgress Guide { get; private set; }
        public readonly List<string> Log = [];
        public int LowestTreasury = int.MaxValue;
        private int _second;
        private GuideStep? _last;
        private string _lastHint = "";

        /// <param name="mapId">Empty for the standard map.</param>
        /// <param name="seed">Seed of the match.</param>
        /// <param name="lively">With rivals, disasters, pirates and natives like a real match.</param>
        /// <param name="content">Null for the content of the game.</param>
        public Follower(string mapId, ulong seed = 7, bool lively = false, ContentDatabase? content = null)
        {
            var config = MatchConfigs.QuickPlay("Tester", seed);
            if (!lively) config.Calm();
            if (mapId.Length > 0) config.MapId = mapId;
            Sim = MatchFactory.Create(content ?? TestUtil.Content, config);
            foreach (var ai in Sim.State.AiStates.Values) ai.Paused = !lively;
            Guide = new GuideProgress(() => Sim, Player);
        }

        /// <summary>Saves and loads the match and starts a new guide at the same step, as the client does.</summary>
        public void Reload()
        {
            var step = Guide.Current;
            Sim = GameSimulation.FromState(Sim.Content, SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(Sim.State)));
            Guide = new GuideProgress(() => Sim, Player, step);
        }

        public double Minutes => _second / 60.0;

        /// <summary>Plays until the guide ends, <paramref name="until"/> is reached or the guide asks for <paramref name="wanted"/>.</summary>
        public void Play(double maxMinutes, GuideStep? until = null, string? wanted = null)
        {
            for (; _second < maxMinutes * 60; _second++)
            {
                Guide.Update();
                if (Guide.Finished || Guide.Current >= until) return;
                var view = Guide.Describe();
                if (wanted is not null && view.Target.Kind == GuideTargetKind.Build && view.Target.DefId == wanted) return;
                Note(view);
                Do(view.Target);
                for (var i = 0; i < SimTime.SecondsToTicks(1); i++) Sim.Tick();
                LowestTreasury = Math.Min(LowestTreasury, Sim.State.Players[Player].Treasury);
            }
        }

        private void Note(GuideView view)
        {
            if (Guide.Current != _last)
            {
                _last = Guide.Current;
                Log.Add($"== {Time} {Guide.Current} {Facts()}");
            }
            var hint = new string(view.Hint.Where(c => !char.IsDigit(c)).ToArray()) + view.Target.Kind + view.Target.DefId;
            if (hint == _lastHint) return;
            _lastHint = hint;
            Log.Add($"   {Time} {view.Target.Kind} {view.Target.DefId} {view.Hint}");
        }

        private string Time => Minutes.ToString("0.0", CultureInfo.InvariantCulture);

        public string Facts()
        {
            var home = Sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == Player);
            var rates = FinanceRules.GetRates(Sim, Player);
            var houses = Sim.State.Buildings.Values.Where(b => b.OwnerId == Player && b.Residence is not null).GroupBy(b => b.Residence!.TierId)
                .Select(g => $"{g.Key} {g.Count()}/{g.Sum(b => b.Residence!.Residents)}");
            return $"coins {Sim.State.Players[Player].Treasury} ({rates.Taxes - rates.BuildingUpkeep - rates.ShipUpkeep - rates.MilitaryUpkeep:0.0}/min), {string.Join(", ", houses)}"
                + $"; {(home is null ? "" : string.Join(" ", home.Inventory.Where(g => g.Value > 0).Select(g => $"{g.Key} {g.Value}")))}";
        }

        private void Do(GuideTarget target)
        {
            var home = Sim.State.Settlements.Values.FirstOrDefault(s => s.OwnerId == Player);
            var there = target.Settlement == 0 ? home : Sim.State.Settlements[target.Settlement];
            switch (target.Kind)
            {
                case GuideTargetKind.Found:
                    Found(Sim.State.Ships[target.Entity]);
                    break;
                case GuideTargetKind.Build:
                    var sites = Guide.Sites.Suggest(target.DefId, there!);
                    if (sites.Count == 0) Log.Add($"   {Time} !! no suggestion for {target.DefId}");
                    foreach (var site in sites)
                    {
                        Roads(site.Roads, site.Quays, site.Bridges);
                        Try(new PlaceBuildingCommand(target.DefId, site.Origin, site.Rotation));
                    }
                    break;
                case GuideTargetKind.Road:
                    var building = Sim.State.Buildings[target.Entity];
                    if (Guide.Sites.RoadTo(there!, building) is { } road) Roads(road.Roads, road.Quays, road.Bridges);
                    break;
                case GuideTargetKind.Unload:
                    var ship = Sim.State.Ships[target.Entity];
                    if (!Docked(ship, there!)) break;
                    foreach (var good in ship.Cargo.Where(c => c.Amount > 0).Select(c => c.Resource!).Distinct().ToList())
                        if (Math.Min(ship.CargoAmount(good), ConstructionRules.FreeCapacity(there!, good)) is > 0 and var amount) Try(new UnloadCargoCommand(ship.Id, good, amount));
                    break;
                case GuideTargetKind.LoadShip:
                    var trader = Sim.State.Ships[target.Entity];
                    if (!Docked(trader, home!)) break;
                    var cargo = Guide.Cargo.First(c => c.Good == target.DefId);
                    if (Math.Min(cargo.Need - cargo.Have, ConstructionRules.Available(home!, cargo.Good)) is > 0 and var load) Try(new LoadCargoCommand(trader.Id, cargo.Good, load));
                    break;
                case GuideTargetKind.Finance:
                    Guide.FinanceSeen = true;
                    break;
                case GuideTargetKind.BuyOffer:
                    Try(new SetTradeOfferCommand(target.Entity, target.DefId, TradeOfferMode.Buy, home!.Capacity, TradeOfferRules.DefaultPrice(Sim.Content, target.DefId, TradeOfferMode.Buy)));
                    break;
                case GuideTargetKind.Upgrade:
                    Sim.ExecuteNow(Player, new UpgradeResidenceCommand(target.Entity)); // rejected until the house is ready
                    break;
                case GuideTargetKind.House:
                    Guide.Skip(); // Continue
                    break;
                case GuideTargetKind.Demolish:
                    Try(new DemolishBuildingCommand(target.Entity));
                    break;
                case GuideTargetKind.Explore:
                    var water = Guide.NextWater!.Value;
                    Try(new MoveShipCommand([target.Entity], water.X + 0.5, water.Y + 0.5));
                    break;
                case GuideTargetKind.Plant:
                    Try(new PlantCommand(Guide.PlantTiles(Sim.State.Buildings[target.Entity]), target.DefId));
                    break;
                case GuideTargetKind.Route:
                    RouteStopSpec Stop(int settlement, IEnumerable<string> goods, CargoAction action) =>
                        new(RouteStopKind.Settlement, settlement, goods.Select(g => new CargoInstructionSpec(g, action)).ToList());
                    var loads = Guide.RouteLoads;
                    Try(new CreateTradeRouteCommand("Supplies", loads.GroupBy(l => l.Settlement).Select(l => Stop(l.Key, l.Select(x => x.Good), CargoAction.Load))
                        .Append(Stop(home!.Id, loads.Select(l => l.Good), CargoAction.Unload)).ToList()));
                    Try(new AssignShipToRouteCommand(Sim.State.TradeRoutes.Keys.Max(), target.Entity));
                    break;
            }
        }

        private void Found(ShipState ship)
        {
            var site = Guide.Sites.Founding(ship);
            Assert.True(site is not null, "no place to settle");
            Try(new FoundSettlementCommand(ship.Id, site!.Origin, site.Rotation));
        }

        private bool Docked(ShipState ship, SettlementState s)
        {
            if (MaritimeRules.DockedOwnSettlement(Sim, ship, Player)?.Id == s.Id) return true;
            if (ship.Orders.Count == 0) Try(new MoveShipCommand([ship.Id], ship.X, ship.Y, s.Id));
            return false;
        }

        private void Roads(IReadOnlyList<TilePos> roads, IReadOnlyList<TilePos> quays, IReadOnlyList<TilePos> bridges)
        {
            if (roads.Count > 0) Try(new PlaceRoadCommand(roads));
            if (quays.Count > 0) Try(new PlaceRoadCommand(quays, RoadKind.Quay));
            if (bridges.Count > 0) Try(new PlaceRoadCommand(bridges, RoadKind.Bridge));
        }

        private void Try(IGameCommand command)
        {
            var result = Sim.ExecuteNow(Player, command);
            if (!result.Success) Log.Add($"   {Time} !! {command.GetType().Name} {result.Reason} {result.Detail}");
        }
    }

    /// <summary>The generated maps hold what went wrong before: no mountain edge at home, fish only behind a beach, a single place for
    /// the mason, crops on two islands, farms behind a river, a small home island.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("proc_isles_g6_fair_ns_2_11_a_shj")]
    [InlineData("proc_isles_g6_rand_ns_4_7_a_lh")]
    [InlineData("proc_isles_g6_fair_rc_2_914_a_th")]
    [InlineData("proc_isles_g6_fair_rc_2_470_a_sm")]
    [InlineData("proc_isles_g6_fair_fc_2_2838_a_tl")]
    [InlineData("proc_isles_g6_fair_ns_2_2542_a_ts")]
    [InlineData("proc_isles_g6_rand_rc_2_137_a_tl")]
    public void FollowingTheGuideLeadsToTheFirstCitizens(string map) => ReachesTheEnd(new Follower(map));

    /// <summary>With rivals, fires, pirates and natives.</summary>
    [Fact]
    public void ItWorksInALivelyMatchToo() => ReachesTheEnd(new Follower("", lively: true));

    private void ReachesTheEnd(Follower player)
    {
        player.Play(75);
        output.WriteLine($"{player.Minutes:0.0} minutes, lowest treasury {player.LowestTreasury}, {player.Facts()}");
        foreach (var line in player.Log) output.WriteLine(line);
        Assert.True(player.Guide.Finished, $"stuck in {player.Guide.Current}: {player.Guide.Describe()}");
        Assert.True(player.LowestTreasury >= 0, $"treasury fell to {player.LowestTreasury}");
        var rates = FinanceRules.GetRates(player.Sim, Player);
        Assert.True(rates.Taxes >= rates.BuildingUpkeep + rates.ShipUpkeep, "the town lives on its reserves");
    }

    private const string CropMap = "guide_crops";

    /// <summary>The standard map with other crops on some islands.</summary>
    private static ContentDatabase Crops(params (string Island, string[] Fertilities)[] change)
    {
        var source = TestUtil.Content;
        var map = source.Maps.Single(m => m.Id == "archipelago_01");
        map = map with { Id = CropMap, Islands = map.Islands.Select(i => change.FirstOrDefault(c => c.Island == i.Id) is { Island: not null } c ? i with { Fertilities = c.Fertilities } : i).ToList() };
        return new ContentDatabase
        {
            Resources = source.Resources, Fertilities = source.Fertilities, NaturalResources = source.NaturalResources, Crops = source.Crops,
            Tiers = source.Tiers, Buildings = source.Buildings, Ships = source.Ships, Traders = source.Traders, AiDifficulties = source.AiDifficulties,
            StartingConditions = source.StartingConditions, VictoryConditions = source.VictoryConditions, Balance = source.Balance,
            Pirates = source.Pirates, Natives = source.Natives, Maps = [map, .. source.Maps], ContentHash = source.ContentHash,
        };
    }

    private static readonly GuideStep[] ColonySteps = [GuideStep.Explore, GuideStep.Colony, GuideStep.Route];

    [Fact]
    public void TwoColoniesShareOneShipWhenNoIslandGrowsEverything()
    {
        var player = new Follower(CropMap, content: Crops(("sugar_isle", ["grain", "sugarcane"]), ("timber_isle", ["grain", "spices"])));
        ReachesTheEnd(player);
        Assert.All(ColonySteps, s => Assert.Contains(s, player.Guide.Steps));
        Assert.Equal(3, player.Sim.State.Settlements.Values.Count(s => s.OwnerId == Player));
        var route = Assert.Single(player.Sim.State.TradeRoutes.Values, r => r.OwnerId == Player);
        Assert.Equal(3, route.Stops.Count);
    }

    /// <summary>What grows at home is built at home, so nobody has to leave.</summary>
    [Fact]
    public void WithoutNeedForAColonyItsStepsAreLeftOut()
    {
        var player = new Follower(CropMap, content: Crops(("west_isle", ["grain", "sugarcane", "spices"])));
        ReachesTheEnd(player);
        Assert.All(ColonySteps, s => Assert.DoesNotContain(s, player.Guide.Steps));
        Assert.Single(player.Sim.State.Settlements.Values, s => s.OwnerId == Player);
    }

    /// <summary>The guide keeps nothing but its step, so a loaded game goes on in the middle of part 2.</summary>
    [Theory]
    [InlineData(GuideStep.Bricks)]
    [InlineData(GuideStep.Colony)]
    [InlineData(GuideStep.Crops)]
    [InlineData(GuideStep.School)]
    public void ALoadedGameGoesOn(GuideStep step)
    {
        var player = new Follower("");
        player.Play(75, until: step);
        Assert.Equal(step, player.Guide.Current);
        var before = player.Guide.Describe();
        player.Reload();
        Assert.Equal(step, player.Guide.Current);
        Assert.Equal((before.Hint, before.Target), (player.Guide.Describe().Hint, player.Guide.Describe().Target));
        ReachesTheEnd(player);
    }

    [Fact]
    public void WithoutAMountainEdgeTheBricksAreBought()
    {
        var player = new Follower("proc_isles_g6_fair_ns_2_11_a_shj");
        player.Play(60, until: GuideStep.Bricks);
        Assert.Equal(GuideStep.Bricks, player.Guide.Current);
        Assert.Equal((GuideTargetKind.BuyOffer, "bricks"), (player.Guide.Describe().Target.Kind, player.Guide.Describe().Target.DefId));
    }

    [Fact]
    public void ABuildingTheTaxesDoNotPayForHasToWait()
    {
        var player = new Follower("");
        player.Play(60, until: GuideStep.FireStation);
        Assert.Equal(new GuideTarget(GuideTargetKind.Build, "fire_station"), player.Guide.Describe().Target);

        ScenarioBuilder.SetTreasury(player.Sim, Player, GuideEconomy.Reserve);
        var view = player.Guide.Describe();
        Assert.NotEqual("fire_station", view.Target.DefId);
        Assert.Contains("You need more taxes first.", view.Hint);
        Assert.DoesNotContain("run low", view.Hint);

        ScenarioBuilder.SetTreasury(player.Sim, Player, 50);
        Assert.StartsWith("Your coins run low.", player.Guide.Describe().Hint);
    }

    /// <summary>The player builds the weaver behind a river, where his carrier reaches neither sheep nor store. The guide does not
    /// wait for cloth that never comes, but leads to the road with the bridge.</summary>
    [Fact]
    public void AWorkshopOutOfReachGetsItsGoodsInTheEnd()
    {
        var player = new Follower("proc_isles_g6_fair_rc_2_914_a_th");
        player.Play(60, wanted: "weaver");
        var sim = player.Sim;
        var home = sim.State.Settlements.Values.First(s => s.OwnerId == Player);
        var sources = sim.State.Buildings.Values.Where(b => b.OwnerId == Player && (b.DefId == "sheep_farm" || sim.Content.GetBuilding(b.DefId).IsWarehouse)).ToList();
        var def = sim.Content.GetBuilding("weaver");
        var preview = new PlacementPreview();
        var far = Enumerable.Range(0, sim.Map.Width * sim.Map.Height).Select(sim.Map.PosOf)
            .Where(t => sim.Grid.TerritoryAt(t) == home.Id && sources.TrueForAll(b => !CarrierRules.Reaches(sim, def, t, 0, b)))
            .First(t => PlacementCheck.CheckBuilding(sim, Player, def.Id, t, 0, preview) && player.Guide.Sites.CanReach(home, def, t, 0));
        Assert.True(sim.ExecuteNow(Player, new PlaceBuildingCommand(def.Id, far)).Success);
        var weaver = sim.State.Buildings.Values.Single(b => b.OwnerId == Player && b.DefId == def.Id);
        Assert.False(player.Guide.Sites.IsFed(weaver));
        Assert.Equal(GuideStep.Cloth, player.Guide.Current);
        player.Play(player.Minutes + 5, until: GuideStep.Chapel);
        Assert.Equal(GuideStep.Chapel, player.Guide.Current);
        Assert.True(player.Guide.Sites.IsFed(weaver));
        ReachesTheEnd(player);
    }
}

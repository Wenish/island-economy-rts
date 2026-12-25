using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Save;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Tests.Construction;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-011: forester and crop farm workers walk to a grown tree / ripe field, fell or harvest it and carry
/// the goods back; the plant regrows.</summary>
public class HarvestTests
{
    // Open grass south of the forest belt, touching the main road at x=55 (no forest within radius 4).
    private static readonly TilePos Site = new(53, 48);
    private static readonly TilePos Near = new(52, 49);
    private static readonly TilePos Far = new(50, 46);

    private static int Idx(GameSimulation sim, TilePos p) => sim.Map.Index(p);
    private static int Out(BuildingState b, string res) => ProductionRules.Amount(b.OutputStorage, res);

    /// <summary>Plants through the command and makes the plant grown/ripe now.</summary>
    private static void PlantReady(GameSimulation sim, TilePos tile, string? crop, bool ready = true)
    {
        using (Eco.Unlocks(sim)) Eco.Ok(sim, new PlantCommand([tile], crop));
        if (ready) sim.Grid.VegetationAt(tile)!.ReadyTick = sim.State.Tick;
    }

    private static (GameSimulation Sim, BuildingState Forester) BareForester()
    {
        var sim = Eco.WithRoads();
        var forester = Eco.Force(sim, "forester", Site);
        Assert.True(forester.IsRoadConnected);
        Assert.Equal(0, HarvestRules.CountTargets(sim, 1, sim.Content.GetBuilding("forester"), Site, 0, readyOnly: false));
        return (sim, forester);
    }

    [Fact]
    public void Forester_FellsNearestGrownTree_WoodOnlyAfterReturn_TreeRegrows()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Far, null);
        PlantReady(sim, Near, null);
        sim.Tick();
        Assert.Equal(ProductionStatus.Producing, forester.Status);
        Assert.Equal(Near, forester.HarvestPath![^1]);
        var walk = HarvestRules.WalkTicks(forester.HarvestPath);
        var worker = HarvestRules.GetWorker(sim, forester)!.Value;
        Assert.Equal(Near, worker.Target);
        Assert.False(worker.Extracting);
        Assert.False(worker.Returning);

        // DD-124: the tree stands until the last tick of the work.
        var work = HarvestRules.WorkTicks(sim.Content.GetBuilding("forester").Harvest!);
        for (var i = 0; i < work; i++)
        {
            sim.RunTicks(i == 0 ? walk : 1);
            Assert.True(HarvestRules.GetWorker(sim, forester) is { } w && (w.Extracting || i == work - 1));
            Assert.True(sim.Grid.HasGrownTree(Idx(sim, Near), sim.State.Tick), $"felled after {i} of {work} ticks");
        }
        sim.Tick();
        var tree = sim.Grid.TreeAt(Idx(sim, Near))!;
        var growth = SimTime.SecondsToTicks(sim.Content.Balance.TreeGrowthSeconds);
        Assert.False(sim.Grid.HasGrownTree(Idx(sim, Near), sim.State.Tick));
        // The regrowth counts from the start of the work, so yields do not depend on how long the work takes.
        Assert.InRange(tree.ReadyTick - sim.State.Tick, growth - work - 1, growth - work);
        Assert.True(HarvestRules.GetWorker(sim, forester)!.Value.Returning);
        Assert.True(sim.Grid.HasGrownTree(Idx(sim, Far), sim.State.Tick));

        // Wood is credited at the end of the 21 s cycle (DD-048), after the worker came back.
        var cycle = ProductionRules.CycleTicks(sim.Content.GetBuilding("forester"), forester);
        Assert.Equal(SimTime.SecondsToTicks(21), cycle);
        sim.RunTicks(cycle - forester.ProductionTicks - 1);
        Assert.Null(HarvestRules.GetWorker(sim, forester));
        Assert.Equal(0, Out(forester, "wood"));
        sim.Tick();
        Assert.Equal(1, Out(forester, "wood"));

        // The next trip goes to the remaining grown tree; the felled one regrows.
        sim.Tick();
        Assert.Equal(Far, forester.HarvestPath![^1]);
        sim.RunTicks((int)(tree.ReadyTick - sim.State.Tick));
        Assert.True(sim.Grid.HasGrownTree(Idx(sim, Near), sim.State.Tick));
    }

    /// <summary>DD-124: tree removed under the axe: no wood, the forester looks for the next one.</summary>
    [Fact]
    public void ClearingTheTreeDuringTheWork_EndsTheTripWithoutWood()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Near, null);
        sim.Tick();
        sim.RunTicks(HarvestRules.WalkTicks(forester.HarvestPath!) + 10);
        Assert.True(HarvestRules.GetWorker(sim, forester)!.Value.Extracting);
        Eco.Ok(sim, new ClearVegetationCommand([Near]));
        sim.Tick();
        Assert.Null(forester.HarvestPath);
        Eco.RunSeconds(sim, 30);
        Assert.Equal(0, Out(forester, "wood"));
        Assert.Null(sim.Grid.TreeAt(Idx(sim, Near)));
    }

    /// <summary>DD-124: a paused building keeps its tree standing and the worker finishes it afterwards.</summary>
    [Fact]
    public void PausingDuringTheWork_KeepsTheTreeAndTheTrip()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Near, null);
        sim.Tick();
        sim.RunTicks(HarvestRules.WalkTicks(forester.HarvestPath!) + 10);
        forester.Enabled = false;
        Eco.RunSeconds(sim, 20);
        Assert.NotNull(forester.HarvestPath);
        Assert.True(sim.Grid.HasGrownTree(Idx(sim, Near), sim.State.Tick));
        forester.Enabled = true;
        Eco.RunSeconds(sim, 21);
        Assert.False(sim.Grid.HasGrownTree(Idx(sim, Near), sim.State.Tick));
        Assert.Equal(1, Out(forester, "wood"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveDuringTheWork_ContinuesIdentically(bool planting)
    {
        var (sim, forester) = BareForester();
        if (planting) Eco.Ok(sim, new SetAutoPlantCommand(forester.Id, true));
        else PlantReady(sim, Near, null);
        sim.Tick();
        Assert.Equal(planting, forester.HarvestPlanting);
        var tile = Idx(sim, forester.HarvestPath![^1]);
        sim.RunTicks(HarvestRules.WalkTicks(forester.HarvestPath) + 10);
        Assert.True(HarvestRules.GetWorker(sim, forester)!.Value.Extracting);
        // A sapling is not there before the forester has planted it.
        Assert.Equal(!planting, sim.Grid.HasTree(tile));
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        foreach (var game in new[] { sim, loaded })
        {
            Eco.RunSeconds(game, 5);
            Assert.False(game.Grid.HasGrownTree(tile, game.State.Tick));
            Assert.True(game.Grid.HasTree(tile));
            Eco.RunSeconds(game, 25);
        }
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void Forester_WithoutGrownTrees_IsMissingResource()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Near, null, ready: false);
        Eco.RunSeconds(sim, 3);
        Assert.Equal(ProductionStatus.MissingResource, forester.Status);
        Assert.Null(forester.HarvestPath);
        Assert.Null(HarvestRules.GetWorker(sim, forester));

        sim.Grid.VegetationAt(Near)!.ReadyTick = sim.State.Tick;
        Eco.RunSeconds(sim, 1);
        Assert.Equal(ProductionStatus.Producing, forester.Status);
        Assert.Equal(Near, forester.HarvestPath![^1]);
    }

    [Fact]
    public void Forester_WithAutoPlantEnabled_PlantsTreesAutomatically()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Near, null, ready: false);
        Eco.Ok(sim, new SetAutoPlantCommand(forester.Id, true));
        var coinsBefore = sim.State.Players[1].Treasury;
        sim.Tick();
        Assert.Equal(ProductionStatus.Producing, forester.Status);
        Assert.True(forester.HarvestPlanting);
        Assert.NotNull(forester.HarvestPath);
        var plantedTile = forester.HarvestPath![^1];
        Assert.NotEqual(Near, plantedTile);

        var cycle = ProductionRules.CycleTicks(sim.Content.GetBuilding("forester"), forester);
        sim.RunTicks(cycle - 1);
        Assert.Equal(coinsBefore, sim.State.Players[1].Treasury);
        Assert.Equal(0, Out(forester, "wood"));
        Assert.False(forester.HarvestPlanting);
        var sapling = sim.Grid.TreeAt(Idx(sim, plantedTile));
        Assert.NotNull(sapling);
        Assert.False(sapling!.IsReady(sim.State.Tick));

        // Once a tree is ready, felling takes priority over planting.
        sim.Grid.VegetationAt(Near)!.ReadyTick = sim.State.Tick;
        sim.Tick();
        Assert.Equal(ProductionStatus.Producing, forester.Status);
        Assert.False(forester.HarvestPlanting);
        Assert.Equal(Near, forester.HarvestPath![^1]);
    }

    [Fact]
    public void NaturalForest_IsFelledAndRegrowsAsNaturalTree()
    {
        var sim = Eco.WithRoads();
        var forester = Eco.Force(sim, "forester", Eco.Forester);
        var wood = Eco.Total(sim, "wood");
        sim.Tick();
        var target = forester.HarvestPath![^1];
        Assert.True(sim.Grid.IsStandingForest(target));
        Assert.Null(sim.Grid.VegetationAt(target));
        sim.RunTicks(HarvestRules.WalkTicks(forester.HarvestPath) + HarvestRules.WorkTicks(sim.Content.GetBuilding("forester").Harvest!));
        var stump = sim.Grid.TreeAt(Idx(sim, target))!;
        Assert.Null(stump.OwnerId);
        Assert.False(sim.Grid.HasGrownTree(Idx(sim, target), sim.State.Tick));
        Assert.True(sim.Grid.HasGrownTree(Idx(sim, target), stump.ReadyTick));
        Eco.RunSeconds(sim, 30);
        Assert.Equal(wood + 1, Eco.Total(sim, "wood"));
    }

    [Fact]
    public void Farmer_HarvestsOnlyRipeFieldsOfItsCrop()
    {
        var sim = Eco.WithRoads();
        var farm = Eco.Force(sim, "grain_farm", Site);
        PlantReady(sim, Near, null);                                   // grown tree: not a farm target
        PlantReady(sim, new TilePos(52, 48), "grain", ready: false);   // unripe grain
        sim.Grid.Plant(new TilePos(53, 50), "sugarcane", 1, sim.State.Tick); // ripe, but the wrong crop
        Eco.RunSeconds(sim, 2);
        Assert.Equal(ProductionStatus.MissingResource, farm.Status);
        Assert.Null(farm.HarvestPath);

        var ripe = new TilePos(54, 50);
        PlantReady(sim, ripe, "grain");
        Eco.RunSeconds(sim, 1);
        Assert.Equal(ProductionStatus.Producing, farm.Status);
        Assert.Equal(ripe, farm.HarvestPath![^1]);
        Eco.RunSeconds(sim, 20);
        Assert.Equal(1, Out(farm, "grain"));
        var field = sim.Grid.FieldAt(ripe)!;
        Assert.False(field.IsReady(sim.State.Tick));
        Assert.Equal("grain", field.Crop);
        Assert.True(sim.Grid.TreeAt(Idx(sim, Near))!.IsReady(sim.State.Tick));
        Assert.True(sim.Grid.IsRipeField(Idx(sim, new TilePos(53, 50)), "sugarcane", sim.State.Tick));
    }

    /// <summary>DD-101: a grain farm reaches exactly the ring of 12 tiles touching its 2×2 footprint, corners included.</summary>
    [Fact]
    public void GrainFarm_HarvestsOnlyTheRingOfTouchingTiles()
    {
        var sim = Eco.WithRoads();
        var def = sim.Content.GetBuilding("grain_farm");
        var area = new List<TilePos>();
        for (var y = Site.Y - 3; y < Site.Y + 5; y++)
        for (var x = Site.X - 3; x < Site.X + 5; x++)
            if (HarvestRules.InArea(sim, 1, Site, 2, 2, def.Harvest!.Radius, new TilePos(x, y))) area.Add(new TilePos(x, y));
        Assert.Equal(12, area.Count);
        Assert.All(area, t => Assert.True(t.X >= Site.X - 1 && t.X <= Site.X + 2 && t.Y >= Site.Y - 1 && t.Y <= Site.Y + 2));
        // Enough fields for the full rate on green soil.
        Assert.True(area.Count >= sim.Content.FindCrop("grain")!.GrowthSeconds / def.Recipe!.CycleSeconds);

        var farm = Eco.Force(sim, "grain_farm", Site);
        PlantReady(sim, new TilePos(51, 48), "grain"); // two tiles off
        Eco.RunSeconds(sim, 2);
        Assert.Equal(ProductionStatus.MissingResource, farm.Status);
        Assert.Equal(0, HarvestRules.CountTargets(sim, 1, def, Site, 0, readyOnly: false));

        var corner = new TilePos(52, 50);
        PlantReady(sim, corner, "grain");
        Eco.RunSeconds(sim, 1);
        Assert.Equal(corner, farm.HarvestPath![^1]);
        Eco.RunSeconds(sim, 20);
        Assert.Equal(1, Out(farm, "grain"));
    }

    [Fact]
    public void TwoForesters_NeverShareATree()
    {
        var sim = Eco.WithRoads();
        var first = Eco.Force(sim, "forester", Site);
        var second = Eco.Force(sim, "forester", Site.Offset(0, 2));
        PlantReady(sim, Near, null);
        sim.Tick();
        Assert.Equal(Near, first.HarvestPath![^1]);
        Assert.Null(second.HarvestPath);
        Assert.Equal(ProductionStatus.MissingResource, second.Status);

        var other = new TilePos(52, 51);
        PlantReady(sim, other, null);
        Eco.RunSeconds(sim, 1);
        Assert.Equal(Near, first.HarvestPath![^1]);
        Assert.Equal(other, second.HarvestPath![^1]);
    }

    [Fact]
    public void BuildingOnTheTarget_SendsTheOutboundWorkerHome_WithoutWood()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Far, null);
        sim.Tick();
        Assert.Equal(Far, forester.HarvestPath![^1]);
        Eco.Ok(sim, new PlaceRoadCommand([Far]));
        sim.Tick();
        Assert.Null(forester.HarvestPath);
        Assert.Equal(ProductionStatus.MissingResource, forester.Status);
        Eco.RunSeconds(sim, 40);
        Assert.Equal(0, Out(forester, "wood"));
    }

    [Fact]
    public void DemolishDuringTrip_DropsTheWorker_TreeStaysUnfelled()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Far, null);
        sim.Tick();
        Eco.Ok(sim, new DemolishBuildingCommand(forester.Id));
        Eco.RunSeconds(sim, 10);
        Assert.True(sim.Grid.HasGrownTree(Idx(sim, Far), sim.State.Tick));
    }

    [Fact]
    public void SaveDuringTrip_ContinuesIdentically()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Far, null);
        PlantReady(sim, Near, null);
        Eco.RunSeconds(sim, 2.5);
        Assert.NotNull(forester.HarvestPath);
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.Equal(forester.HarvestPath, loaded.State.Buildings[forester.Id].HarvestPath);
        foreach (var game in new[] { sim, loaded }) Eco.RunSeconds(game, 70);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
        Assert.True(Out(forester, "wood") + Eco.Inv(sim, "wood") > 0);
    }

    [Fact]
    public void WorkerWalksDiagonally_AndLongWalksStretchTheCycle()
    {
        var (sim, forester) = BareForester();
        PlantReady(sim, Far, null);
        var path = HarvestRules.FindPath(sim, forester)!;
        Assert.Equal(Far, path[^1]);
        Assert.Contains(Enumerable.Range(1, path.Count - 1), i => FootPaths.IsDiagonal(path[i - 1], path[i]));
        Assert.Equal(FootPaths.Ticks(FootPaths.Cost(path), SimConstants.TicksPerSecond), HarvestRules.WalkTicks(path));

        var def = sim.Content.GetBuilding("forester");
        var harvest = def.Harvest!;
        var recipe = SimTime.SecondsToTicks(def.Recipe!.CycleSeconds);
        var shortTrip = new BuildingState { DefId = def.Id, HarvestPath = path };
        Assert.Equal(recipe, ProductionRules.CycleTicks(def, shortTrip));
        var longPath = Enumerable.Range(0, 20).Select(i => new TilePos(i, 0)).ToList();
        var longTrip = new BuildingState { DefId = def.Id, HarvestPath = longPath };
        Assert.Equal(2 * HarvestRules.WalkTicks(longPath) + HarvestRules.WorkTicks(harvest), ProductionRules.CycleTicks(def, longTrip));
    }

    [Fact]
    public void TwoForesters_NeverShareAPlantingTile()
    {
        var sim = Eco.WithRoads();
        var first = Eco.Force(sim, "forester", Site);
        var second = Eco.Force(sim, "forester", Site.Offset(0, 2));
        Eco.Ok(sim, new SetAutoPlantCommand(first.Id, true));
        Eco.Ok(sim, new SetAutoPlantCommand(second.Id, true));
        sim.Tick();
        Assert.True(first.HarvestPlanting);
        Assert.True(second.HarvestPlanting);
        Assert.NotNull(first.HarvestPath);
        Assert.NotNull(second.HarvestPath);
        Assert.NotEqual(first.HarvestPath![^1], second.HarvestPath![^1]);
    }

    [Fact]
    public void SaveDuringPlantingTrip_ContinuesIdentically()
    {
        var (sim, forester) = BareForester();
        Eco.Ok(sim, new SetAutoPlantCommand(forester.Id, true));
        sim.Tick();
        Assert.True(forester.HarvestPlanting);
        Assert.NotNull(forester.HarvestPath);
        var loaded = GameSimulation.FromState(sim.Content,
            SaveGameSerializer.DeserializeState(SaveGameSerializer.SerializeState(sim.State)));
        Assert.True(loaded.State.Buildings[forester.Id].AutoPlant);
        Assert.True(loaded.State.Buildings[forester.Id].HarvestPlanting);
        Assert.Equal(forester.HarvestPath, loaded.State.Buildings[forester.Id].HarvestPath);
        foreach (var game in new[] { sim, loaded }) Eco.RunSeconds(game, 30);
        Assert.Equal(SaveGameSerializer.SerializeStateJson(sim.State), SaveGameSerializer.SerializeStateJson(loaded.State));
    }

    [Fact]
    public void SetAutoPlant_ValidatesTargetAndCancelsOutboundPlantTrip()
    {
        var (sim, forester) = BareForester();
        var farm = Eco.Force(sim, "grain_farm", Site.Offset(0, 4));
        Assert.False(new SetAutoPlantCommand(farm.Id, true).Validate(sim, 1).Success);
        Assert.False(new SetAutoPlantCommand(forester.Id, true).Validate(sim, 2).Success);

        Eco.Ok(sim, new SetAutoPlantCommand(forester.Id, true));
        sim.Tick();
        Assert.True(forester.HarvestPlanting);
        Eco.Ok(sim, new SetAutoPlantCommand(forester.Id, false));
        sim.Tick();
        Assert.Null(forester.HarvestPath);
        Assert.False(forester.HarvestPlanting);
    }
}

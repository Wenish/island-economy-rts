using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Commands;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using IslandEconomyRTS.Tests.Construction;
using IslandEconomyRTS.Tests.Economy;
using IslandEconomyRTS.Tests.Maritime;

namespace IslandEconomyRTS.Tests.Military;

/// <summary>DD-159: ruins of walls, gates and palisades are a breach for everyone, all other ruins keep blocking.</summary>
public class WallBreachTests
{
    private static readonly TilePos Yard = new(50, 48);

    /// <summary>Closed ring of 16 wall pieces of player 1 around a 3×3 yard; the piece in the middle of the west side is <paramref name="west"/>.</summary>
    private static BuildingState Ring(GameSimulation sim, string west)
    {
        BuildingState? piece = null;
        for (var dy = -2; dy <= 2; dy++)
        for (var dx = -2; dx <= 2; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != 2) continue;
            var here = dx == -2 && dy == 0;
            var b = Eco.Force(sim, here ? west : "wall", Yard.Offset(dx, dy));
            if (here) piece = b;
        }
        return piece!;
    }

    /// <summary>A path leads to the tile itself (blocked goals snap to the nearest free tile, here outside the ring).</summary>
    private static bool Reaches(LandNavigation nav, TilePos from, TilePos to, int player) =>
        nav.FindPath(from.X + 0.5, from.Y + 0.5, to.X + 0.5, to.Y + 0.5, player, 0.3) is [.., var end] && end == (to.X + 0.5, to.Y + 0.5);

    [Fact]
    public void Exactly_walls_gates_and_palisades_leave_a_passable_ruin()
    {
        var passable = TestUtil.Content.Buildings.Where(b => b.RuinPassable).Select(b => b.Id).Order(StringComparer.Ordinal);
        Assert.Equal(["city_gate", "gate", "palisade", "wall", "wooden_gate"], passable);
    }

    [Theory]
    [InlineData("wall")]
    [InlineData("gate")]
    [InlineData("palisade")]
    [InlineData("wooden_gate")]
    public void A_shot_down_piece_opens_the_ring_for_every_player(string id)
    {
        var sim = Troops.NewSim();
        var piece = Ring(sim, id);
        var nav = LandNavigation.For(sim);
        var outside = Yard.Offset(-5, 0);
        Assert.False(nav.IsPassable(piece.Origin, 2));
        Assert.False(Reaches(nav, outside, Yard, 2));

        FireRules.MakeRuin(sim, piece);

        foreach (var player in new[] { SimConstants.NoPlayer, 1, 2 }) Assert.True(nav.IsPassable(piece.Origin, player));
        Assert.Equal(nav.IslandComponentOf(outside), nav.IslandComponentOf(Yard));
        Assert.True(Reaches(nav, outside, Yard, 2));
        Assert.Equal(piece.Id, sim.Grid.BuildingAt(piece.Origin)); // still a building tile: nothing else can be built there
    }

    [Fact]
    public void A_ruined_gate_is_open_even_when_it_was_closed()
    {
        var sim = Troops.NewSim();
        var gate = Ring(sim, "gate");
        Sea.Ok(sim, 1, new SetGateOpenCommand(gate.Id, false));
        var nav = LandNavigation.For(sim);
        Assert.False(nav.IsPassable(gate.Origin, 1));
        FireRules.MakeRuin(sim, gate);
        Assert.True(nav.IsPassable(gate.Origin, 1));
        Assert.True(nav.IsPassable(gate.Origin, 2));
    }

    [Theory]
    [InlineData("watchtower")]
    [InlineData("pioneer_residence")]
    public void Other_ruins_keep_blocking(string id)
    {
        var sim = Troops.NewSim();
        var b = Eco.Force(sim, id, Yard);
        FireRules.MakeRuin(sim, b);
        var nav = LandNavigation.For(sim);
        Assert.False(nav.IsPassable(Yard, 1));
        Assert.False(nav.IsPassable(Yard, 2));
    }

    [Fact]
    public void A_wall_under_construction_blocks()
    {
        var sim = Troops.NewSim();
        var wall = Ring(sim, "wall");
        wall.Construction = ConstructionState.UnderConstruction;
        sim.Grid.BuildingConditionChanged();
        Assert.False(LandNavigation.For(sim).IsPassable(wall.Origin, 1));
    }

    [Fact]
    public void Enemies_shoot_a_breach_and_walk_through_it_also_after_loading()
    {
        var sim = Troops.NewSim();
        var wall = Ring(sim, "wall");
        Sea.Ok(sim, 2, new DeclareWarCommand(1));
        var guns = Troops.Spawn(sim, "cannoneer", 2, Troops.WestX - 1, Troops.RowY, owner: 2);
        Sea.Ok(sim, 2, new AttackBuildingUnitsCommand(Troops.Ids(guns), wall.Id));
        Assert.True(Sea.RunUntil(sim, () => wall.IsRuin, SimTime.SecondsToTicks(120)), "wall still stands");

        var loaded = Troops.Reload(sim);
        foreach (var s in new[] { sim, loaded })
        {
            Sea.Ok(s, 2, new MoveUnitsCommand([guns[0].Id], Yard.X + 0.5, Yard.Y + 0.5));
            var walker = s.State.Units[guns[0].Id];
            Assert.True(Sea.RunUntil(s, () => walker.Tile == Yard, SimTime.SecondsToTicks(60)), $"stuck at {walker.X:F1},{walker.Y:F1}");
        }
        Assert.Equal(Troops.UnitsJson(sim), Troops.UnitsJson(loaded));
    }

    [Fact]
    public void Units_attack_walls_only_on_command()
    {
        var sim = Troops.NewSim();
        var walls = Enumerable.Range(0, 4).Select(i => Eco.Force(sim, "wall", new TilePos(48 + i, 50))).ToList();
        Sea.Ok(sim, 2, new DeclareWarCommand(1));
        var unit = Troops.Spawn(sim, "infantry", 1, Troops.WestX, Troops.RowY, owner: 2).Single();
        Sea.Ok(sim, 2, new AttackMoveUnitsCommand([unit.Id], Troops.EastX, Troops.RowY, Formation: false));
        Assert.True(Sea.RunUntil(sim, () => unit.X > Troops.EastX - 1, SimTime.SecondsToTicks(20)), $"stopped at {unit.X:F1},{unit.Y:F1}");
        Assert.All(walls, w => Assert.Equal(0, w.Damage));
        Assert.True(Sea.RunUntil(sim, () => unit.Orders.Count == 0, SimTime.SecondsToTicks(20)));
        for (var i = 0; i < SimTime.SecondsToTicks(10); i++) sim.Tick();
        Assert.All(walls, w => Assert.Equal(0, w.Damage));
        Sea.Ok(sim, 2, new AttackBuildingUnitsCommand([unit.Id], walls[3].Id));
        Assert.True(Sea.RunUntil(sim, () => walls[3].Damage > 0, SimTime.SecondsToTicks(20)), "the order is not carried out");
    }

    [Fact]
    public void A_demolished_breach_can_be_walled_up_again()
    {
        var sim = Troops.NewSim();
        var wall = Ring(sim, "wall");
        FireRules.MakeRuin(sim, wall);
        Sea.Ok(sim, 1, new DemolishBuildingCommand(wall.Id));
        Eco.Force(sim, "wall", wall.Origin);
        Assert.False(LandNavigation.For(sim).IsPassable(wall.Origin, 2));
        Assert.False(Reaches(LandNavigation.For(sim), Yard.Offset(-5, 0), Yard, 2));
    }
}

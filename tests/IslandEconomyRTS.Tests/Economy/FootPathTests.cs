using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems;

namespace IslandEconomyRTS.Tests.Economy;

/// <summary>DD-010: pedestrians walk in eight directions without cutting corners; diagonal steps cost 14/10.</summary>
public class FootPathTests
{
    private static List<TilePos> Find(TilePos start, TilePos goal, Func<TilePos, bool> walkable)
    {
        var search = new FootPaths.Search(10, 10);
        var found = false;
        search.Run([start], walkable, (_, cost) => cost < 500, (node, _) => found = node == goal);
        Assert.True(found);
        return search.PathTo(goal);
    }

    private static bool Open(TilePos t) => t.X is >= 0 and < 10 && t.Y is >= 0 and < 10;

    [Fact]
    public void OpenField_WalksDiagonally()
    {
        var path = Find(new TilePos(0, 0), new TilePos(4, 4), Open);
        Assert.Equal(5, path.Count);
        Assert.Equal(FootPaths.Straight + 4 * FootPaths.Diagonal, FootPaths.Cost(path));
        for (var i = 1; i < path.Count; i++) Assert.True(FootPaths.IsDiagonal(path[i - 1], path[i]));
    }

    [Fact]
    public void DoesNotSqueezeBetweenTwoBuildingCorners()
    {
        // (1,0) and (0,1) are blocked: the diagonal (0,0)->(1,1) would cut between them.
        bool Walk(TilePos t) => Open(t) && t != new TilePos(1, 0) && t != new TilePos(0, 1);
        Assert.False(FootPaths.StepAllowed(new TilePos(0, 0), new TilePos(1, 1), Walk));
        var search = new FootPaths.Search(10, 10);
        var reached = false;
        search.Run([new TilePos(0, 0)], Walk, (_, _) => true, (node, _) => reached |= node == new TilePos(1, 1));
        Assert.False(reached);

        // One free corner is not enough either.
        bool OneCorner(TilePos t) => Open(t) && t != new TilePos(1, 0);
        Assert.False(FootPaths.StepAllowed(new TilePos(0, 0), new TilePos(1, 1), OneCorner));
        var detour = Find(new TilePos(0, 0), new TilePos(1, 1), OneCorner);
        Assert.Equal([new TilePos(0, 0), new TilePos(0, 1), new TilePos(1, 1)], detour);
    }

    [Fact]
    public void DiagonalStepTakesLongerThanStraight_AndPositionsFollowThePath()
    {
        List<TilePos> straight = [new(1, 0), new(2, 0)];
        List<TilePos> diagonal = [new(1, 0), new(2, 1)];
        Assert.True(FootPaths.Ticks(FootPaths.Cost(diagonal), 20) > FootPaths.Ticks(FootPaths.Cost(straight), 20));
        Assert.Equal(48, FootPaths.Ticks(FootPaths.Cost(diagonal), 20));
        Assert.Equal(0, FootPaths.IndexAt(diagonal, 20, 20));
        Assert.Equal(1, FootPaths.IndexAt(diagonal, 21, 20));

        var exit = new TilePos(0, 0);
        Assert.Equal((0.5, 0.5), FootPaths.Position(diagonal, exit, 0, 20));
        Assert.Equal((1.5, 0.5), FootPaths.Position(diagonal, exit, 20, 20));
        var (x, y) = FootPaths.Position(diagonal, exit, 34, 20);
        Assert.Equal(2.0, x, 3);
        Assert.Equal(1.0, y, 3);
        Assert.Equal((2.5, 1.5), FootPaths.Position(diagonal, exit, 48, 20));
    }

    [Fact]
    public void EqualCostRoutes_AreChosenDeterministically()
    {
        var a = Find(new TilePos(0, 0), new TilePos(3, 1), Open);
        var b = Find(new TilePos(0, 0), new TilePos(3, 1), Open);
        Assert.Equal(a, b);
        Assert.Equal(FootPaths.Straight * 3 + FootPaths.Diagonal, FootPaths.Cost(a));
    }
}

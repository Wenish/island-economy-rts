using System.Numerics;
using IslandEconomyRTS.Client.UI.Guide;

namespace IslandEconomyRTS.Tests;

/// <summary>DD-118: the arrow of the beginner guide leads to a place at any distance.</summary>
public class GuideEdgeTests
{
    private static readonly Vector2 Min = new(20, 76), Max = new(1900, 1060), FreeMin = new(60, 106), FreeMax = new(1560, 950);

    private static GuideEdge At(Vector2 p) => GuideEdge.For(p, Min, Max, FreeMin, FreeMax);

    [Fact]
    public void APlaceInViewIsMarkedDirectly()
    {
        var edge = At(new Vector2(700, 500));
        Assert.True(edge.OnScreen);
        Assert.Equal(new Vector2(700, 500), edge.At);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(5000)]
    [InlineData(200000)]
    public void OutOfViewTheArrowLeadsStraightToThePlace(float distance)
    {
        var centre = (FreeMin + FreeMax) / 2;
        for (var degrees = 0; degrees < 360; degrees += 15)
        {
            var dir = new Vector2(MathF.Cos(degrees * MathF.PI / 180), MathF.Sin(degrees * MathF.PI / 180));
            var edge = At(centre + dir * distance);
            if (edge.OnScreen) continue;
            Assert.True(Vector2.Dot(edge.Direction, dir) > 0.999f, $"{degrees} degrees");
            Assert.InRange(edge.At.X, FreeMin.X - 0.5f, FreeMax.X + 0.5f);
            Assert.InRange(edge.At.Y, FreeMin.Y - 0.5f, FreeMax.Y + 0.5f);
        }
    }
}

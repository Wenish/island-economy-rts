using System.Numerics;

namespace IslandEconomyRTS.Client.UI.Guide;

/// <summary>DD-118: where the arrow of the beginner guide stands for a place in the world. Free of Godot, so the tests can
/// use it. <paramref name="OnScreen"/>: the place itself is in view and <paramref name="At"/> is the place, otherwise At lies
/// on the edge of the free part of the screen and <paramref name="Direction"/> leads from there to the place.</summary>
public readonly record struct GuideEdge(bool OnScreen, Vector2 At, Vector2 Direction)
{
    /// <param name="point">The place on the screen, any distance outside of it. The camera is orthographic: also a place
    /// behind it keeps its true direction, nothing is mirrored as with a perspective camera.</param>
    /// <param name="viewMin">Visible part of the world, top left.</param>
    /// <param name="viewMax">Visible part of the world, bottom right.</param>
    /// <param name="freeMin">Part without fixed panels, top left.</param>
    /// <param name="freeMax">Part without fixed panels, bottom right.</param>
    public static GuideEdge For(Vector2 point, Vector2 viewMin, Vector2 viewMax, Vector2 freeMin, Vector2 freeMax)
    {
        if (point.X >= viewMin.X && point.Y >= viewMin.Y && point.X <= viewMax.X && point.Y <= viewMax.Y)
            return new GuideEdge(true, point, Vector2.UnitY);
        var centre = (freeMin + freeMax) / 2;
        var half = (freeMax - freeMin) / 2;
        var way = point - centre;
        if (way.LengthSquared() < 1) way = Vector2.UnitY;
        var scale = MathF.Min(half.X / MathF.Max(1, MathF.Abs(way.X)), half.Y / MathF.Max(1, MathF.Abs(way.Y)));
        return new GuideEdge(false, centre + way * scale, Vector2.Normalize(way));
    }
}

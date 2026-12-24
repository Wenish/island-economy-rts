using Godot;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-122: figures never walk through walls. Their paths start and end inside a building, so they are drawn only outside of
/// it: in front of the wall they pop out small, hop and grow, and on the way back they hop and shrink away. The pose follows the
/// position, not a timer, so it is right at every speed, while paused and after loading.</summary>
internal static class Doorstep
{
    /// <summary>Distance to the wall in tiles at which a figure is gone, and from which it has its full size. Everything that passes
    /// a building walks through the middle of the tiles (0.5), so it must be complete there.</summary>
    private const float Gone = 0.10f, Whole = 0.46f;
    /// <summary>Height of the hop of a person and of a cart.</summary>
    public const float WalkerHop = 0.13f, CartHop = 0.07f;
    /// <summary>A figure that comes or goes with a larger presence was only out of view: no puff.</summary>
    private const float PuffBelow = 0.7f;

    /// <summary>Distance from a ground point to the closest building in the four directions, 0 on a building, at most 1.</summary>
    public static float Outside(GridIndex grid, float x, float z)
    {
        var (tx, tz) = (Mathf.FloorToInt(x), Mathf.FloorToInt(z));
        if (Solid(tx, tz)) return 0f;
        var (fx, fz) = (x - tx, z - tz);
        var distance = 1f;
        // Only the closer side can be below 0.5, and only that matters.
        if (fx < 0.5f ? Solid(tx - 1, tz) : Solid(tx + 1, tz)) distance = Mathf.Min(fx, 1f - fx);
        if (fz < 0.5f ? Solid(tx, tz - 1) : Solid(tx, tz + 1)) distance = Mathf.Min(distance, Mathf.Min(fz, 1f - fz));
        return distance;

        bool Solid(int ax, int az)
        {
            var tile = new TilePos(ax, az);
            return grid.BuildingAt(tile) != 0 && !grid.HasRoad(tile);
        }
    }

    /// <summary>How much of a figure is there at this distance from the wall: 0 gone, 1 complete.</summary>
    public static float Presence(float outside) => Mathf.Clamp((outside - Gone) / (Whole - Gone), 0f, 1f);

    public static float Presence(GridIndex grid, float x, float z) => Presence(Outside(grid, x, z));

    /// <summary>Whether a figure that had the presence <paramref name="before"/> comes out or goes in now.</summary>
    public static bool Crosses(float before, float now) => before > 0f != now > 0f && Mathf.Max(before, now) < PuffBelow;

    /// <summary>Size and height above the ground: stretched while jumping up, a little too large, squashed on landing.</summary>
    public static (Vector3 Scale, float Lift) Pose(float presence, float hop)
    {
        if (presence >= 1f) return (Vector3.One, 0f);
        var rest = presence - 1f;
        var size = Mathf.Max(0.02f, 1f + 2.7f * rest * rest * rest + 1.7f * rest * rest);
        var stretch = 0.20f * Mathf.Sin(presence * Mathf.Tau);
        var wide = size * (1f - 0.6f * stretch);
        return (new Vector3(wide, size * (1f + stretch), wide), hop * Mathf.Sin(presence * Mathf.Pi));
    }
}

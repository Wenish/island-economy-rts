using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Grid footprint helpers (DD-001). A footprint W×H is anchored at its min-corner tile;
/// rotation 0–3 in 90° steps, odd rotations swap W and H.</summary>
public static class Footprint
{
    public static int NormalizeRotation(int rotation) => ((rotation % 4) + 4) % 4;

    public static (int Width, int Height) RotatedSize(int width, int height, int rotation) =>
        NormalizeRotation(rotation) % 2 == 0 ? (width, height) : (height, width);

    /// <summary>Footprint tiles in row-major order.</summary>
    public static List<TilePos> Tiles(TilePos origin, int width, int height, int rotation)
    {
        var (w, h) = RotatedSize(width, height, rotation);
        var tiles = new List<TilePos>(w * h);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            tiles.Add(new TilePos(origin.X + x, origin.Y + y));
        return tiles;
    }

    /// <summary>Tiles orthogonally adjacent to the footprint (outside it), in a fixed order.</summary>
    public static List<TilePos> AdjacentTiles(TilePos origin, int width, int height, int rotation)
    {
        var (w, h) = RotatedSize(width, height, rotation);
        var result = new List<TilePos>(2 * (w + h));
        for (var x = 0; x < w; x++) result.Add(new TilePos(origin.X + x, origin.Y - 1));
        for (var y = 0; y < h; y++) result.Add(new TilePos(origin.X - 1, origin.Y + y));
        for (var y = 0; y < h; y++) result.Add(new TilePos(origin.X + w, origin.Y + y));
        for (var x = 0; x < w; x++) result.Add(new TilePos(origin.X + x, origin.Y + h));
        return result;
    }

    /// <summary>Footprint centre in tile coordinates (e.g. 2×2 at (4,4) → (5,5)); used for radii.</summary>
    public static (double X, double Y) Center(TilePos origin, int width, int height, int rotation)
    {
        var (w, h) = RotatedSize(width, height, rotation);
        return (origin.X + w / 2.0, origin.Y + h / 2.0);
    }
}

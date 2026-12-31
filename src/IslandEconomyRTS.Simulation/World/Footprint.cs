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

    /// <summary>Tiles just outside the building's front edge, in a fixed order. The front is the local +Y side of
    /// the unrotated footprint (the client mesh's +Z side): rotation 0 faces +Y, 1 faces −X, 2 faces −Y, 3 faces +X.
    /// Used for the Trading Post quay (DD-021).</summary>
    public static List<TilePos> FrontTiles(TilePos origin, int width, int height, int rotation)
    {
        var rot = NormalizeRotation(rotation);
        var (w, h) = RotatedSize(width, height, rot);
        var result = new List<TilePos>(Math.Max(w, h));
        switch (rot)
        {
            case 0: for (var x = 0; x < w; x++) result.Add(new TilePos(origin.X + x, origin.Y + h)); break;
            case 1: for (var y = 0; y < h; y++) result.Add(new TilePos(origin.X - 1, origin.Y + y)); break;
            case 2: for (var x = 0; x < w; x++) result.Add(new TilePos(origin.X + x, origin.Y - 1)); break;
            default: for (var y = 0; y < h; y++) result.Add(new TilePos(origin.X + w, origin.Y + y)); break;
        }
        return result;
    }

    /// <summary>True if <paramref name="p"/> lies in the footprint row along the front edge (see <see cref="FrontTiles"/>):
    /// the Trading Post's quay row, which may stand over the sea (DD-022).</summary>
    public static bool IsFrontRow(TilePos origin, int width, int height, int rotation, TilePos p)
    {
        var rot = NormalizeRotation(rotation);
        var (w, h) = RotatedSize(width, height, rot);
        return rot switch
        {
            0 => p.Y == origin.Y + h - 1,
            1 => p.X == origin.X,
            2 => p.Y == origin.Y,
            _ => p.X == origin.X + w - 1,
        };
    }

    /// <summary>DD-161: the way through a gate runs from front to back along the middle column of the unrotated footprint. A gate
    /// one tile wide is all passage; the columns beside the middle of a wider one are solid.</summary>
    public static bool IsPassage(TilePos origin, int width, int height, int rotation, TilePos p)
    {
        var (w, h) = RotatedSize(width, height, rotation);
        if (p.X < origin.X || p.Y < origin.Y || p.X >= origin.X + w || p.Y >= origin.Y + h) return false;
        return (NormalizeRotation(rotation) % 2 == 0 ? p.X - origin.X : p.Y - origin.Y) == (width - 1) / 2;
    }

    /// <summary>Middle tile of the footprint row opposite the front edge (the land side of a Trading Post).</summary>
    public static TilePos BackCenter(TilePos origin, int width, int height, int rotation)
    {
        var rot = NormalizeRotation(rotation);
        var (w, h) = RotatedSize(width, height, rot);
        return rot switch
        {
            0 => new TilePos(origin.X + (w - 1) / 2, origin.Y),
            1 => new TilePos(origin.X + w - 1, origin.Y + (h - 1) / 2),
            2 => new TilePos(origin.X + (w - 1) / 2, origin.Y + h - 1),
            _ => new TilePos(origin.X, origin.Y + (h - 1) / 2),
        };
    }

    /// <summary>Footprint centre in tile coordinates (e.g. 2×2 at (4,4) → (5,5)); used for radii.</summary>
    public static (double X, double Y) Center(TilePos origin, int width, int height, int rotation)
    {
        var (w, h) = RotatedSize(width, height, rotation);
        return (origin.X + w / 2.0, origin.Y + h / 2.0);
    }
}

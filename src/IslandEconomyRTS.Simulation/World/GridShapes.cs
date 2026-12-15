using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Drag shapes for the build tools (DD-001). All methods fill a caller-provided buffer (cleared
/// first) so they can run every frame without allocating.</summary>
public static class GridShapes
{
    /// <summary>Upper bound for drag results; longer drags are truncated.</summary>
    public const int MaxDragTiles = 1024;

    /// <summary>L-shaped road path from <paramref name="start"/> to <paramref name="end"/>: first along X
    /// (at start.Y), then along Y (at end.X); with <paramref name="horizontalFirst"/> = false the other way
    /// round. Contains both endpoints, no duplicates, in walking order.</summary>
    public static void LPath(TilePos start, TilePos end, List<TilePos> buffer, bool horizontalFirst = true)
    {
        buffer.Clear();
        var x = start.X;
        var y = start.Y;
        buffer.Add(start);
        if (horizontalFirst)
        {
            StepX(ref x, y, end.X, buffer);
            StepY(x, ref y, end.Y, buffer);
        }
        else
        {
            StepY(x, ref y, end.Y, buffer);
            StepX(ref x, y, end.X, buffer);
        }
    }

    private static void StepX(ref int x, int y, int targetX, List<TilePos> buffer)
    {
        var sx = Math.Sign(targetX - x);
        while (x != targetX && buffer.Count < MaxDragTiles)
        {
            x += sx;
            buffer.Add(new TilePos(x, y));
        }
    }

    private static void StepY(int x, ref int y, int targetY, List<TilePos> buffer)
    {
        var sy = Math.Sign(targetY - y);
        while (y != targetY && buffer.Count < MaxDragTiles)
        {
            y += sy;
            buffer.Add(new TilePos(x, y));
        }
    }

    /// <summary>Origins (min corners) of non-overlapping footprints tiling the drag rectangle from the footprint
    /// at <paramref name="start"/> towards <paramref name="end"/>, step = rotated footprint size. The first
    /// origin is always <paramref name="start"/>; dragging left/up extends in that direction. Order: rows outward from start, columns outward within a row.</summary>
    public static void RectangleFill(TilePos start, TilePos end, int width, int height, int rotation, List<TilePos> buffer)
    {
        buffer.Clear();
        var (w, h) = Footprint.RotatedSize(width, height, rotation);
        if (w <= 0 || h <= 0) return;
        var dxTiles = end.X - start.X;
        var dyTiles = end.Y - start.Y;
        var sx = dxTiles < 0 ? -1 : 1;
        var sy = dyTiles < 0 ? -1 : 1;
        var cols = Math.Abs(dxTiles) / w + 1;
        var rows = Math.Abs(dyTiles) / h + 1;
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < cols; c++)
        {
            if (buffer.Count >= MaxDragTiles) return;
            buffer.Add(new TilePos(start.X + sx * c * w, start.Y + sy * r * h));
        }
    }
}

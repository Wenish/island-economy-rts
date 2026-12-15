namespace IslandEconomyRTS.Simulation.Core;

/// <summary>Integer tile coordinate. World X = X + 0.5, world Z = Y + 0.5 at the tile centre (DD-001).</summary>
public readonly record struct TilePos(int X, int Y) : IComparable<TilePos>
{
    public static readonly TilePos Zero = new(0, 0);

    public TilePos Offset(int dx, int dy) => new(X + dx, Y + dy);

    public int ManhattanDistance(TilePos other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);

    public int ChebyshevDistance(TilePos other) => Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));

    /// <summary>Squared Euclidean distance between tile centres (exact integer, deterministic).</summary>
    public int DistanceSquared(TilePos other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        return dx * dx + dy * dy;
    }

    /// <summary>Orthogonal neighbours in fixed order: +X, -X, +Y, -Y.</summary>
    public static readonly TilePos[] Orthogonal = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    /// <summary>All 8 neighbours in fixed order.</summary>
    public static readonly TilePos[] AllNeighbours =
        [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)];

    /// <summary>Row-major ordering (Y then X); used for stable iteration.</summary>
    public int CompareTo(TilePos other) => Y != other.Y ? Y.CompareTo(other.Y) : X.CompareTo(other.X);

    public override string ToString() => $"({X},{Y})";
}

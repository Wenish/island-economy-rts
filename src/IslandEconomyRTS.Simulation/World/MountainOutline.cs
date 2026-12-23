using IslandEconomyRTS.Simulation.Core;

namespace IslandEconomyRTS.Simulation.World;

/// <summary>Size of a generated mountain (DD-090).</summary>
internal enum MountainSize { Small, Medium, Large }

/// <summary>Outlines of generated mountains (DD-090): every side consists of straight faces of 2 or more tiles where a mine or quarry
/// fits, set off against each other so that a mountain is no rectangle. Outlines with too few sites are drawn again.</summary>
internal static class MountainOutline
{
    /// <param name="Core">Tiles that every row keeps at least: no necks, and room for sites on both ends.</param>
    /// <param name="Inset">How far a face may stand back behind the outermost one of its side.</param>
    /// <param name="Sites">Sites that can be used at the same time.</param>
    /// <param name="PerSide">Sites on each of the four sides.</param>
    /// <param name="Face">Length of the longest straight face.</param>
    public sealed record Spec(int MinWidth, int MaxWidth, int MinRows, int MaxRows, int Core, int Inset, int Sites, int PerSide, int Face);

    private static readonly Spec[] Specs =
    [
        new(3, 7, 5, 7, 2, 2, 4, 1, 2),
        new(5, 8, 6, 9, 3, 2, 6, 1, 3),
        new(7, 11, 8, 12, 4, 3, 10, 2, 4),
    ];

    public static Spec For(MountainSize size) => Specs[(int)size];

    /// <summary>Tiles of a new mountain around (0, 0) in row-major order.</summary>
    public static List<TilePos> Draw(MountainSize size, SimRandom rng)
    {
        var spec = For(size);
        while (true)
        {
            var width = rng.Next(spec.MinWidth, spec.MaxWidth + 1);
            var rows = rng.Next(spec.MinRows, spec.MaxRows + 1);
            var vertical = rng.Chance(0.5);
            var room = width - spec.Core;
            var leftRoom = Math.Min(spec.Inset, rng.Next(room / 2, room - room / 2 + 1));
            var left = Side(rows, leftRoom, rng);
            var right = Side(rows, Math.Min(spec.Inset, room - leftRoom), rng);
            var tiles = new List<TilePos>(width * rows);
            for (var r = 0; r < rows; r++)
            for (var a = left[r]; a < width - right[r]; a++)
                tiles.Add(vertical ? new TilePos(a - width / 2, r - rows / 2) : new TilePos(r - rows / 2, a - width / 2));
            tiles.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
            if (Suits(tiles, spec)) return tiles;
        }
    }

    /// <summary>How far one long side stands back in each row: faces of 2 to 4 rows, neighbouring faces never in line, the
    /// outermost one at 0. A side without room stays straight.</summary>
    private static int[] Side(int rows, int room, SimRandom rng)
    {
        var side = new int[rows];
        if (room <= 0) return side;
        var last = -1;
        for (var r = 0; r < rows;)
        {
            var rest = rows - r;
            // Never leave a single row for the next face.
            int face;
            do face = rng.Next(2, 5); while (face > rest || rest - face == 1);
            // The ends of a mountain stand back more often than its middle.
            var end = r == 0 || face == rest;
            int inset;
            do inset = end ? Math.Max(rng.Next(room + 1), rng.Next(room + 1)) : Math.Min(rng.Next(room + 1), rng.Next(room + 1)); while (inset == last);
            for (var k = 0; k < face; k++) side[r + k] = inset;
            last = inset;
            r += face;
        }
        var outermost = side.Min();
        for (var r = 0; r < rows; r++) side[r] -= outermost;
        return side;
    }

    /// <summary>The mountain has the promised sites as long as the land around it is open.</summary>
    public static bool Suits(IReadOnlyCollection<TilePos> tiles, Spec spec)
    {
        var rock = tiles.ToHashSet();
        var (total, perSide) = MountainSites.Count(tiles, rock.Contains, t => !rock.Contains(t));
        return total >= spec.Sites && perSide.All(n => n >= spec.PerSide) && LongestFace(tiles, rock) >= spec.Face;
    }

    /// <summary>Length of the longest straight face in tiles.</summary>
    public static int LongestFace(IReadOnlyCollection<TilePos> tiles, HashSet<TilePos> rock)
    {
        var best = 0;
        foreach (var d in TilePos.Orthogonal)
        foreach (var start in tiles)
        {
            bool Edge(TilePos t) => rock.Contains(t) && !rock.Contains(t.Offset(d.X, d.Y));
            if (!Edge(start) || Edge(start.Offset(-Math.Abs(d.Y), -Math.Abs(d.X)))) continue;
            var length = 1;
            while (Edge(start.Offset(length * Math.Abs(d.Y), length * Math.Abs(d.X)))) length++;
            best = Math.Max(best, length);
        }
        return best;
    }
}

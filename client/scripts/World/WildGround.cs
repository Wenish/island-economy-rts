using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>The land as the game of the woods sees it (DD-163): where it can walk, hide and be undisturbed.</summary>
internal sealed class WildGround(Func<GameSimulation> sim)
{
    /// <summary>Tiles that have to lie between the game and the next building or road.</summary>
    public const int QuietDistance = 6;
    /// <summary>Smaller woods have no game.</summary>
    public const int WoodTiles = 40;

    /// <summary>Game of this far away moves to the hunting ground of a lodge: near enough to be shot now and then, and out of earshot
    /// of most shots. Otherwise hunters in a town would hardly ever meet any.</summary>
    private const float LodgeReach = 24f, LodgeDistance = 9f;

    private readonly List<Vector2> _lodges = [];
    private int _layout = int.MinValue;

    private static readonly (int X, int Y)[] Sides = [(0, 1), (1, 0), (0, -1), (-1, 0)];

    private GameSimulation Sim => sim();
    private static (int X, int Y) Tile(Vector2 p) => (Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));

    /// <summary>Land without building, road or field. Trees do not matter.</summary>
    public bool Open(int x, int y)
    {
        var map = Sim.Map;
        if (!map.InBounds(x, y)) return false;
        var i = map.Index(x, y);
        return map.GetTerrain(i) is var t && t != TerrainType.Beach && TerrainInfo.IsBuildable(t) && Sim.Grid.IsFree(i) && Sim.Grid.FieldAt(i) is null;
    }

    public bool Open(Vector2 p) { var (x, y) = Tile(p); return Open(x, y); }

    /// <summary>A tile with trees, natural or planted (as for the hunting lodge, DD-105).</summary>
    public bool Wood(int x, int y) => Sim.Map.InBounds(x, y) && Sim.Map.Index(x, y) is var i && Sim.Grid.HasTree(i) && Sim.Grid.IsFree(i);

    public bool Wood(Vector2 p) { var (x, y) = Tile(p); return Wood(x, y); }

    /// <summary>Trees on all four sides too: nobody sees an animal come or go here.</summary>
    public bool Deep(int x, int y) => Wood(x, y) && Wood(x + 1, y) && Wood(x - 1, y) && Wood(x, y + 1) && Wood(x, y - 1);

    /// <summary>Middle of the closest tile with a building or road in <see cref="QuietDistance"/>, null if it is quiet here.</summary>
    public Vector2? Noise(Vector2 at)
    {
        var (cx, cy) = Tile(at);
        var (best, closest) = ((Vector2?)null, QuietDistance * QuietDistance + 1);
        for (var y = cy - QuietDistance; y <= cy + QuietDistance; y++)
        for (var x = cx - QuietDistance; x <= cx + QuietDistance; x++)
        {
            var d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
            if (d >= closest || !Sim.Map.InBounds(x, y) || Sim.Grid.IsFree(Sim.Map.Index(x, y))) continue;
            (best, closest) = (new Vector2(x + 0.5f, y + 0.5f), d);
        }
        return best;
    }

    private bool IsLarge(int x, int y)
    {
        var seen = new HashSet<(int, int)> { (x, y) };
        var queue = new Queue<(int X, int Y)>(seen);
        while (seen.Count < WoodTiles && queue.TryDequeue(out var t))
            foreach (var (dx, dy) in Sides)
                if (Wood(t.X + dx, t.Y + dy) && seen.Add((t.X + dx, t.Y + dy))) queue.Enqueue((t.X + dx, t.Y + dy));
        return seen.Count >= WoodTiles;
    }

    private Vector2? Lodge(Vector2 near)
    {
        if (_layout != Sim.Grid.LayoutVersion)
        {
            _layout = Sim.Grid.LayoutVersion;
            _lodges.Clear();
            foreach (var b in Sim.State.Buildings.Values)
                if (!b.IsRuin && Sim.Content.FindBuilding(b.DefId) is { } def && HuntingTrips.IsHunter(def)) _lodges.Add(new Vector2(b.Origin.X + 0.5f, b.Origin.Y + 0.5f));
        }
        var (best, distance) = ((Vector2?)null, LodgeReach);
        foreach (var lodge in _lodges)
            if (lodge.DistanceTo(near) is var d && d < distance) (best, distance) = (lodge, d);
        return best;
    }

    /// <summary>A quiet place to live, reached on foot from <paramref name="from"/>: in the open right beside a large enough wood, because
    /// in the wood itself the crowns hide everything. Inside the wood only if no edge is quiet.</summary>
    public Vector2? Edge(Vector2 from, float reach, Random random)
    {
        var (edges, woods) = (new List<(int X, int Y)>(), new List<(int X, int Y)>());
        Search(from, reach, (x, y) =>
        {
            if (Wood(x, y)) woods.Add((x, y));
            else if (Wood(x + 1, y) || Wood(x - 1, y) || Wood(x, y + 1) || Wood(x, y - 1)) edges.Add((x, y));
        });
        var lodge = Lodge(from);
        return Quiet(edges, lodge, random) ?? Quiet(woods, lodge, random);
    }

    private Vector2? Quiet(List<(int X, int Y)> places, Vector2? lodge, Random random)
    {
        for (var i = 0; i < (lodge is null ? 24 : 80) && places.Count > 0; i++)
        {
            var pick = random.Next(places.Count);
            if (lodge is { } hut)
            {
                float Off(int p) => Math.Abs(new Vector2(places[p].X + 0.5f, places[p].Y + 0.5f).DistanceTo(hut) - LodgeDistance);
                var best = Off(pick);
                for (var p = 0; p < places.Count; p++)
                    if (Off(p) + 2f * random.NextSingle() is var off && off < best) (pick, best) = (p, off);
            }
            var (x, y) = places[pick];
            places[pick] = places[^1];
            places.RemoveAt(places.Count - 1);
            if (Noise(new Vector2(x + 0.5f, y + 0.5f)) is not null) continue;
            var (wx, wy) = Wood(x, y) ? (x, y) : Wood(x + 1, y) ? (x + 1, y) : Wood(x - 1, y) ? (x - 1, y) : Wood(x, y + 1) ? (x, y + 1) : (x, y - 1);
            if (IsLarge(wx, wy)) return Spot(x, y);
        }
        return null;
    }

    /// <summary>Distance to the closest trunk, at most 1.</summary>
    public float ToTrunk(Vector2 p)
    {
        var (tx, ty) = Tile(p);
        var best = 1f;
        for (var y = ty - 1; y <= ty + 1; y++)
        for (var x = tx - 1; x <= tx + 1; x++)
        {
            if (!Wood(x, y)) continue;
            for (var k = 0; k < 2; k++) best = Math.Min(best, NatureRenderer.Trunk(x, y, k).DistanceTo(p));
        }
        return best;
    }

    /// <summary>Place on a tile with the most room between the trunks.</summary>
    public Vector2 Spot(int x, int y)
    {
        var (best, room) = (new Vector2(x + 0.5f, y + 0.5f), 0f);
        if (!Wood(x, y)) return best;
        for (var i = 0; i < 9; i++)
        {
            var p = new Vector2(x + 0.2f + i % 3 * 0.3f, y + 0.2f + i / 3 * 0.3f);
            var free = ToTrunk(p);
            if (free > room) (best, room) = (p, free);
        }
        return best;
    }

    /// <summary>The straight way is open and stays <paramref name="room"/> away from all trunks.</summary>
    public bool Straight(Vector2 from, Vector2 to, float room)
    {
        var steps = Math.Max(1, Mathf.CeilToInt(from.DistanceTo(to) / 0.12f));
        for (var i = 1; i <= steps; i++)
        {
            var p = from.Lerp(to, i / (float)steps);
            if (!Open(p) || room > 0f && ToTrunk(p) < room) return false;
        }
        return true;
    }

    /// <summary>A hunter sees and hits what is there: only buildings and rock are in the way. He often stands on a road.</summary>
    public bool Sight(Vector2 from, Vector2 to)
    {
        var steps = Math.Max(1, Mathf.CeilToInt(from.DistanceTo(to) / 0.2f));
        for (var i = 0; i <= steps; i++)
        {
            var (x, y) = Tile(from.Lerp(to, i / (float)steps));
            if (!Sim.Map.InBounds(x, y) || Sim.Map.GetTerrain(x, y) == TerrainType.Rock || Sim.Grid.BuildingAt(Sim.Map.Index(x, y)) != 0) return false;
        }
        return true;
    }

    private Dictionary<(int X, int Y), (int X, int Y)> Search(Vector2 from, float reach, Action<int, int> visit, (Vector2 At, float Radius)? avoid = null)
    {
        var start = Tile(from);
        var way = new Dictionary<(int X, int Y), (int X, int Y)> { [start] = start };
        var queue = new Queue<(int X, int Y)>([start]);
        while (queue.TryDequeue(out var t))
        {
            if (Open(t.X, t.Y)) visit(t.X, t.Y);
            foreach (var (dx, dy) in Sides)
            {
                (int X, int Y) next = (t.X + dx, t.Y + dy);
                var middle = new Vector2(next.X + 0.5f, next.Y + 0.5f);
                if (way.ContainsKey(next) || middle.DistanceTo(from) > reach || !Open(next.X, next.Y)
                    || avoid is { } danger && middle.DistanceTo(danger.At) < danger.Radius) continue;
                way.Add(next, t);
                queue.Enqueue(next);
            }
        }
        return way;
    }

    /// <summary>Way to the tile in reach with the highest score above 0, null if there is none.</summary>
    public List<Vector2>? Route(Vector2 from, float reach, Func<int, int, float> score, (Vector2 At, float Radius)? avoid = null)
    {
        var (best, goal) = (0f, (X: 0, Y: 0));
        var way = Search(from, reach, (x, y) =>
        {
            var s = score(x, y);
            if (s > best) (best, goal) = (s, (x, y));
        }, avoid);
        if (best <= 0f) return null;
        var path = new List<Vector2>();
        for (var t = goal; ; t = way[t])
        {
            if (way[t] == t && path.Count > 0) break;
            path.Add(Spot(t.X, t.Y));
            if (way[t] == t) break;
        }
        path.Reverse();
        // Leaves out what can be skipped, otherwise they would run in stairs.
        for (var i = 0; i < path.Count; from = path[i++])
            while (i + 1 < path.Count && Straight(from, path[i + 1], 0.09f)) path.RemoveAt(i);
        return path;
    }
}

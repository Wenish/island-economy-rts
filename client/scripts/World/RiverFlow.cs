using System.Runtime.CompilerServices;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.World;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Direction of the water in all rivers (DD-166), derived from the terrain alone: every river runs from its lakes and
/// springs to its mouths, a river without a mouth at the sea runs into its lake. Free of Godot, so the tests can follow it.
/// Sides are 0 west, 1 east, 2 north, 3 south.</summary>
public sealed class RiverFlow
{
    public enum Kind { None, Lake, River }

    public static readonly (int Dx, int Dy)[] Sides = [(-1, 0), (1, 0), (0, -1), (0, 1)];
    /// <summary>How far along its tile a stone lies, from the side the water comes from.</summary>
    public const float StoneAlong = 0.30f;
    private const byte LakeKind = 64, RiverKind = 128;

    private static readonly ConditionalWeakTable<TileMap, RiverFlow> Cache = new();

    private readonly TileMap _map;

    public static RiverFlow For(TileMap map) => Cache.GetValue(map, m => new RiverFlow(m));

    /// <summary>One texel per tile for <c>inland_water.gdshader</c>. R: sides the water comes from (bits 0–3) and goes to (bits 4–7).
    /// G: tiles since the source, modulo 256. B: a stone in the river, 0 none, else 128 + 255 × its place across (left positive, as seen
    /// with the current). A: 0 no fresh water, 64 lake, 128 + tiles to the mouth (at most 127) river. Sea tiles at a mouth belong to the river.</summary>
    public byte[] Texels { get; }

    public static int Opposite(int side) => side ^ 1;

    public Kind KindAt(int tile) => Texels[tile * 4 + 3] switch { >= RiverKind => Kind.River, LakeKind => Kind.Lake, _ => Kind.None };
    public bool From(int tile, int side) => (Texels[tile * 4] & 1 << side) != 0;
    public bool To(int tile, int side) => (Texels[tile * 4] & 16 << side) != 0;
    public int Distance(int tile) => Texels[tile * 4 + 1];
    /// <summary>Tiles to the mouth; the sea tile in front of the river has 0.</summary>
    public int ToMouth(int tile) => Texels[tile * 4 + 3] - RiverKind;

    /// <summary>Where a stone lies in the river, in tiles on the map. Null without one.</summary>
    public (float X, float Z)? StoneAt(int tile)
    {
        if (Texels[tile * 4 + 2] is not (> 0 and var at)) return null;
        var side = 0;
        while (!To(tile, side)) side++;
        var (dx, dz) = Sides[side];
        var (along, left) = (StoneAlong - 0.5f, (at - 128) / 255f);
        return (tile % _map.Width + 0.5f + dx * along + dz * left, tile / _map.Width + 0.5f + dz * along - dx * left);
    }

    /// <summary>True if the river runs from right to left in front of a building that stands on it with its front row (water mill).</summary>
    public bool RunsLeft(TilePos origin, int width, int height, int rotation)
    {
        var left = Footprint.NormalizeRotation(rotation) switch { 0 => 0, 1 => 2, 2 => 1, _ => 3 };
        foreach (var tile in Footprint.Tiles(origin, width, height, rotation))
            if (Footprint.IsFrontRow(origin, width, height, rotation, tile) && _map.InBounds(tile)) return To(_map.Index(tile), left);
        return false;
    }

    private RiverFlow(TileMap map)
    {
        _map = map;
        Texels = new byte[map.TileCount * 4];
        var seen = new HashSet<int>();
        for (var i = 0; i < map.TileCount; i++)
            if (map.GetTerrain(i) == TerrainType.Lake) Texels[i * 4 + 3] = LakeKind;
        for (var i = 0; i < map.TileCount; i++)
            if (map.GetTerrain(i) == TerrainType.River && !seen.Contains(i)) Trace(i, seen);
    }

    private int Next(int tile, int side)
    {
        var (x, y) = (tile % _map.Width + Sides[side].Dx, tile / _map.Width + Sides[side].Dy);
        return _map.InBounds(x, y) ? _map.Index(x, y) : -1;
    }

    private bool Is(int tile, TerrainType terrain) => tile >= 0 && _map.GetTerrain(tile) == terrain;
    private bool Sea(int tile) => tile >= 0 && TerrainInfo.IsWater(_map.GetTerrain(tile));

    private void Trace(int first, HashSet<int> seen)
    {
        // Ends of the river. Those at the sea are mouths, all others are sources.
        var tiles = new List<int> { first };
        seen.Add(first);
        for (var k = 0; k < tiles.Count; k++)
            for (var s = 0; s < 4; s++)
                if (Next(tiles[k], s) is var n && Is(n, TerrainType.River) && seen.Add(n)) tiles.Add(n);
        var (heads, mouths) = (new List<int>(), new List<int>());
        foreach (var tile in tiles)
        {
            var (river, sea, lake) = (0, false, false);
            for (var s = 0; s < 4; s++)
            {
                var n = Next(tile, s);
                if (Is(n, TerrainType.River)) river++;
                sea |= Sea(n);
                lake |= Is(n, TerrainType.Lake);
            }
            if (river > 1) continue;
            if (sea) mouths.Add(tile);
            if (!sea || river == 0 && lake) heads.Add(tile);
        }
        if (mouths.Count == 0)
        {
            // It does not reach the sea: a stream from the mountain that feeds a lake.
            mouths.AddRange(heads.Where(t => Enumerable.Range(0, 4).Any(s => Is(Next(t, s), TerrainType.Lake))));
            if (mouths.Count == heads.Count && mouths.Count > 1) mouths.RemoveAt(0);
            if (mouths.Count == 0) mouths.Add(heads.Count > 0 ? heads[^1] : tiles[^1]);
            if (tiles.Count > 1) heads.RemoveAll(mouths.Contains);
        }

        // A tree from the first mouth: parents lie closer to it. Loops are cut open.
        var index = new Dictionary<int, int>();
        var (order, parent, side) = (new List<int>(), new List<int>(), new List<int>());
        void Add(int tile, int p, int s) { index.Add(tile, order.Count); order.Add(tile); parent.Add(p); side.Add(s); }
        Add(mouths[0], -1, -1);
        for (var k = 0; k < order.Count; k++)
            for (var s = 0; s < 4; s++)
                if (Next(order[k], s) is var n && Is(n, TerrainType.River) && !index.ContainsKey(n)) Add(n, k, Opposite(s));
        var count = order.Count;
        var spring = heads.Count > 0 ? -1 : order[count / 2]; // from coast to coast on a hand-made map: it rises in the middle
        var (sources, outlets) = (new int[count], new int[count]);
        foreach (var t in heads) sources[index[t]]++;
        if (spring >= 0) sources[index[spring]]++;
        foreach (var t in mouths) outlets[index[t]]++;
        for (var k = count - 1; k > 0; k--)
        {
            sources[parent[k]] += sources[k];
            outlets[parent[k]] += outlets[k];
        }

        // Every joint runs from the side with the source to the side with the mouth.
        for (var k = 1; k < count; k++)
        {
            var down = sources[k] > 0 && outlets[0] > outlets[k] || outlets[k] == 0 || sources[0] == sources[k];
            var (up, below, towards) = down ? (order[k], order[parent[k]], side[k]) : (order[parent[k]], order[k], Opposite(side[k]));
            Join(up, below, towards);
        }
        foreach (var t in heads) Texels[t * 4] |= (byte)(1 << EndSide(t, 4, n => Is(n, TerrainType.Lake), n => Is(n, TerrainType.Rock)));
        var feedsLake = !tiles.Any(t => Enumerable.Range(0, 4).Any(s => Sea(Next(t, s))));
        foreach (var t in mouths) Texels[t * 4] |= (byte)(16 << EndSide(t, 0, n => feedsLake ? Is(n, TerrainType.Lake) : Sea(n), _ => false));

        // Distances follow the current, so neighbouring tiles always match.
        var flow = new List<int>();
        var open = new Dictionary<int, int>();
        foreach (var t in order)
        {
            var above = Enumerable.Range(0, 4).Count(s => From(t, s) && Is(Next(t, s), TerrainType.River));
            open[t] = above;
            if (above == 0) flow.Add(t);
        }
        var (since, left) = (new Dictionary<int, int>(), new Dictionary<int, int>());
        foreach (var t in flow) since[t] = 1;
        for (var k = 0; k < flow.Count; k++)
            foreach (var n in Below(flow[k]))
            {
                since[n] = Math.Max(since.GetValueOrDefault(n), since[flow[k]] + 1);
                if (--open[n] == 0) flow.Add(n);
            }
        for (var k = flow.Count - 1; k >= 0; k--)
        {
            var t = flow[k];
            left[t] = Below(t).Select(n => left[n] + 1).DefaultIfEmpty(1).Min();
            Texels[t * 4 + 1] = (byte)since[t];
            Texels[t * 4 + 3] = (byte)(RiverKind + Math.Min(left[t], 127));
            Texels[t * 4 + 2] = Stone(t, since[t], left[t]);
        }

        // The water a river leaves or reaches: a lake begins to draw, the rapids run on into the sea.
        foreach (var t in flow)
            for (var s = 0; s < 4; s++)
            {
                var n = Next(t, s);
                if (n < 0 || Is(n, TerrainType.River) || Texels[n * 4] != 0) continue;
                if (From(t, s) && Is(n, TerrainType.Lake)) Mark(n, s, Opposite(s), since[t] - 1, LakeKind);
                else if (To(t, s) && Is(n, TerrainType.Lake)) Mark(n, Opposite(s), s, since[t] + 1, LakeKind);
                else if (To(t, s) && Sea(n)) Mark(n, Opposite(s), s, since[t] + 1, RiverKind);
            }
    }

    private IEnumerable<int> Below(int tile)
    {
        for (var s = 0; s < 4; s++)
            if (To(tile, s) && Next(tile, s) is var n && Is(n, TerrainType.River)) yield return n;
    }

    private void Join(int up, int below, int towards)
    {
        Texels[up * 4] |= (byte)(16 << towards);
        Texels[below * 4] |= (byte)(1 << Opposite(towards));
    }

    /// <summary>Other water beside the end of a river: the current crosses this tile in a straight line.</summary>
    private void Mark(int tile, int from, int to, int distance, byte kind)
    {
        Texels[tile * 4] = (byte)(1 << from | 16 << to);
        Texels[tile * 4 + 1] = (byte)distance;
        Texels[tile * 4 + 3] = kind;
    }

    /// <summary>Side through which the water enters or leaves at the end of a river: straight ahead if possible.</summary>
    private int EndSide(int tile, int shift, Func<int, bool> best, Func<int, bool> second)
    {
        var other = -1;
        for (var s = 3; s >= 0; s--)
            if ((Texels[tile * 4] >> shift & 1 << s) != 0) other = s;
        foreach (var fits in new[] { best, second, _ => true })
        {
            if (other >= 0 && fits(Next(tile, Opposite(other)))) return Opposite(other);
            for (var s = 0; s < 4; s++)
                if (s != other && fits(Next(tile, s))) return s;
        }
        return 0;
    }

    /// <summary>Flat stones lie in some straight stretches, away from springs and rapids.</summary>
    private byte Stone(int tile, int since, int left)
    {
        if (since < 2 || left < 3) return 0;
        var sides = Texels[tile * 4];
        if (sides is not (0b0010_0001 or 0b0001_0010 or 0b1000_0100 or 0b0100_1000)) return 0;
        var hash = (uint)tile * 2654435761u;
        hash = (hash ^ hash >> 15) * 2246822519u;
        hash ^= hash >> 13;
        if (hash % 100 >= 20) return 0;
        // A little beside the middle. Close to the bank the bank would hide one arm of the wake.
        var across = 0.04f + 0.12f * (hash >> 8 & 255) / 255f;
        return (byte)(128 + 255f * ((hash >> 20 & 1) == 0 ? across : -across));
    }
}

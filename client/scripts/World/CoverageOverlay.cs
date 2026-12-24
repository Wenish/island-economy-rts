using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.Core;
using IslandEconomyRTS.Simulation.Systems;
using IslandEconomyRTS.Simulation.World;
using SimTileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Grid-aligned, terrain-following coverage overlay (translucent tile fill and a crisp perimeter border, dashed
/// for the carrier reach as in H03) for building placement previews and selected buildings. Uses exact simulation
/// tile-inclusion rules.</summary>
public static class CoverageOverlay
{
    private const float BaseLift = 0.038f;
    private const float LayerStep = 0.006f;
    private const float BorderWidth = 0.16f;
    private const float DashedBorderWidth = 0.26f;

    private static readonly Color TerritoryFill = new(1.0f, 0.90f, 0.45f, 0.14f);
    private static readonly Color TerritoryBorder = new(1.0f, 0.92f, 0.50f, 0.88f);
    private static readonly Color ServiceFill = new(0.40f, 0.80f, 1.0f, 0.16f);
    private static readonly Color ServiceBorder = new(0.50f, 0.88f, 1.0f, 0.92f);
    // H03: the carrier reach is a focus blue area (12 %) with a dashed outline. The frame uses 80 % on a dark map,
    // the bright island terrain needs the full colour and wider dashes to read at a distance.
    private static readonly Color FetchFill = new(0.549f, 0.765f, 0.839f, 0.12f);
    private static readonly Color FetchBorder = new(0.549f, 0.765f, 0.839f, 1f);
    private static readonly Color HarvestFill = new(0.45f, 0.92f, 0.45f, 0.12f);
    private static readonly Color HarvestBorder = new(0.50f, 0.95f, 0.50f, 0.85f);
    private static readonly Color DefenseFill = new(1.0f, 0.38f, 0.34f, 0.13f);
    private static readonly Color DefenseBorder = new(1.0f, 0.42f, 0.38f, 0.88f);

    /// <summary>Builds a combined coverage mesh for all applicable radii of <paramref name="def"/> at
    /// <paramref name="origin"/>/<paramref name="rotation"/>, or null if the building has no coverage area.</summary>
    public static ArrayMesh? Build(
        GameSimulation sim,
        TerrainHeights heights,
        BuildingDefinition def,
        TilePos origin,
        int rotation,
        int playerId)
    {
        if (!sim.Map.InBounds(origin)) return null;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, rotation);
        var island = FootprintIsland(sim.Map, origin, w, h);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var any = false;
        var lift = BaseLift;

        if (def.TerritoryRadius > 0 && island >= 0)
        {
            var r = def.TerritoryRadius;
            var cx2 = 2 * origin.X + w;
            var cy2 = 2 * origin.Y + h;
            var limit = 4L * r * r;
            any |= EmitLayer(st, heights, sim.Map, origin.X - r - 1, origin.Y - r - 1, origin.X + w + r, origin.Y + h + r,
                (x, y) =>
                {
                    if (sim.Map.GetIslandIndex(sim.Map.Index(x, y)) != island) return false;
                    long dx = 2 * x + 1 - cx2;
                    long dy = 2 * y + 1 - cy2;
                    return dx * dx + dy * dy <= limit;
                },
                TerritoryFill, TerritoryBorder, lift);
            lift += LayerStep;
        }

        if (def.ServiceRadius > 0 && island >= 0)
        {
            var r = def.ServiceRadius;
            var cx2 = 2 * origin.X + w;
            var cy2 = 2 * origin.Y + h;
            var limit = 4L * r * r;
            any |= EmitLayer(st, heights, sim.Map, origin.X - r - 1, origin.Y - r - 1, origin.X + w + r, origin.Y + h + r,
                (x, y) =>
                {
                    if (sim.Map.GetIslandIndex(sim.Map.Index(x, y)) != island) return false;
                    long dx = 2 * x + 1 - cx2;
                    long dy = 2 * y + 1 - cy2;
                    return dx * dx + dy * dy <= limit;
                },
                ServiceFill, ServiceBorder, lift);
            lift += LayerStep;
        }

        if (def.FetchRadius > 0)
        {
            var r = def.FetchRadius;
            any |= EmitLayer(st, heights, sim.Map, origin.X - r, origin.Y - r, origin.X + w + r - 1, origin.Y + h + r - 1,
                (x, y) => island < 0 ? sim.Map.GetIslandIndex(sim.Map.Index(x, y)) >= 0
                    : sim.Map.GetIslandIndex(sim.Map.Index(x, y)) == island,
                FetchFill, FetchBorder, lift, dashed: true);
            lift += LayerStep;
        }

        if (def.Harvest is { Radius: > 0 } hv)
        {
            var r = hv.Radius;
            any |= EmitLayer(st, heights, sim.Map, origin.X - r, origin.Y - r, origin.X + w + r - 1, origin.Y + h + r - 1,
                (x, y) => HarvestRules.InArea(sim, playerId, origin, w, h, r, new TilePos(x, y)),
                HarvestFill, HarvestBorder, lift);
            lift += LayerStep;
        }

        // Only the tiles that count for the yield: rounded range, right terrain, free of buildings, roads and plants.
        if (def.NaturalResource is { Radius: > 0 } nr && sim.Content.FindNaturalResource(nr.Resource) is { } resource)
        {
            var r = nr.Radius;
            any |= EmitLayer(st, heights, sim.Map, origin.X - r, origin.Y - r, origin.X + w + r - 1, origin.Y + h + r - 1,
                (x, y) => sim.Grid.IsUsableResourceTile(resource, origin, w, h, r, new TilePos(x, y)),
                HarvestFill, HarvestBorder, lift);
            lift += LayerStep;
        }

        if (def.Defense is { CanFire: true } defense)
        {
            var r = (int)Math.Ceiling(defense.Range);
            var r2 = defense.Range * defense.Range;
            any |= EmitLayer(st, heights, sim.Map, origin.X - r, origin.Y - r, origin.X + w + r - 1, origin.Y + h + r - 1,
                (x, y) =>
                {
                    var px = Math.Clamp(x + 0.5, origin.X, origin.X + w);
                    var py = Math.Clamp(y + 0.5, origin.Y, origin.Y + h);
                    var dx = x + 0.5 - px;
                    var dy = y + 0.5 - py;
                    return dx * dx + dy * dy <= r2;
                },
                DefenseFill, DefenseBorder, lift);
        }

        return any ? st.Commit() : null;
    }

    private static int FootprintIsland(SimTileMap map, TilePos origin, int w, int h)
    {
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var tile = origin.Offset(x, y);
            if (!map.InBounds(tile)) continue;
            var island = map.GetIslandIndex(tile);
            if (island >= 0) return island;
        }
        return -1;
    }

    private static bool EmitLayer(
        SurfaceTool st,
        TerrainHeights heights,
        SimTileMap map,
        int minX,
        int minY,
        int maxX,
        int maxY,
        Func<int, int, bool> predicate,
        Color fill,
        Color border,
        float lift,
        bool dashed = false)
    {
        minX = Math.Max(0, minX);
        minY = Math.Max(0, minY);
        maxX = Math.Min(map.Width - 1, maxX);
        maxY = Math.Min(map.Height - 1, maxY);
        if (minX > maxX || minY > maxY) return false;

        var width = maxX - minX + 1;
        var height = maxY - minY + 1;
        var mask = new bool[width * height];
        var any = false;

        for (var ly = 0; ly < height; ly++)
        for (var lx = 0; lx < width; lx++)
        {
            if (!predicate(minX + lx, minY + ly)) continue;
            mask[ly * width + lx] = true;
            any = true;
        }
        if (!any) return false;

        bool Covered(int lx, int ly) => lx >= 0 && ly >= 0 && lx < width && ly < height && mask[ly * width + lx];
        float Y(int cx, int cy) => heights.CornerTop(cx, cy);

        var borderLift = lift + 0.004f;
        var innerBorder = border with { A = border.A * 0.4f };

        for (var ly = 0; ly < height; ly++)
        for (var lx = 0; lx < width; lx++)
        {
            if (!mask[ly * width + lx]) continue;
            var x = minX + lx;
            var y = minY + ly;

            // Terrain-following fill quad (same diagonal split as terrain and PreviewRenderer).
            var a = new Vector3(x, Y(x, y) + lift, y);
            var b = new Vector3(x + 1, Y(x + 1, y) + lift, y);
            var c = new Vector3(x + 1, Y(x + 1, y + 1) + lift, y + 1);
            var d = new Vector3(x, Y(x, y + 1) + lift, y + 1);
            var even = ((x + y) & 1) == 0;
            st.SetColor(fill); st.AddVertex(a);
            st.SetColor(fill); st.AddVertex(b);
            st.SetColor(fill); st.AddVertex(even ? c : d);
            st.SetColor(fill); st.AddVertex(even ? a : b);
            st.SetColor(fill); st.AddVertex(c);
            st.SetColor(fill); st.AddVertex(d);

            // Crisp perimeter strips on the inner side of boundary grid edges (dashed: the middle half of each edge).
            var (t0, t1) = dashed ? (0.25f, 0.75f) : (0f, 1f);
            var bw = dashed ? DashedBorderWidth : BorderWidth;
            if (!Covered(lx, ly - 1)) Strip(st, Y, x, y, x + 1, y, 0, 1, borderLift, border, innerBorder, t0, t1, bw);
            if (!Covered(lx, ly + 1)) Strip(st, Y, x, y + 1, x + 1, y + 1, 0, -1, borderLift, border, innerBorder, t0, t1, bw);
            if (!Covered(lx - 1, ly)) Strip(st, Y, x, y, x, y + 1, 1, 0, borderLift, border, innerBorder, t0, t1, bw);
            if (!Covered(lx + 1, ly)) Strip(st, Y, x + 1, y, x + 1, y + 1, -1, 0, borderLift, border, innerBorder, t0, t1, bw);
        }

        return true;
    }

    private static void Strip(
        SurfaceTool st,
        Func<int, int, float> yAt,
        int x0,
        int y0,
        int x1,
        int y1,
        int ix,
        int iy,
        float lift,
        Color outer,
        Color inner,
        float t0 = 0f,
        float t1 = 1f,
        float width = BorderWidth)
    {
        var p0 = new Vector3(x0, yAt(x0, y0) + lift, y0);
        var p1 = new Vector3(x1, yAt(x1, y1) + lift, y1);
        var a = p0.Lerp(p1, t0);
        var b = p0.Lerp(p1, t1);
        var off = new Vector3(ix * width, 0, iy * width);
        st.SetColor(outer); st.AddVertex(a);
        st.SetColor(outer); st.AddVertex(b);
        st.SetColor(inner); st.AddVertex(b + off);
        st.SetColor(outer); st.AddVertex(a);
        st.SetColor(inner); st.AddVertex(b + off);
        st.SetColor(inner); st.AddVertex(a + off);
    }
}

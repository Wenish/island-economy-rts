using Godot;
using IslandEconomyRTS.Client.UI;
using IslandEconomyRTS.Simulation.Content;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.Menu;

/// <summary>Map preview pixels for the menus (match setup, Steam lobby details). <see cref="Build"/> may run on a
/// background task: generated maps take up to ~1.5 s and <see cref="ContentDatabase.FindMap"/> is lock-safe.</summary>
public static class MapPreview
{
    /// <summary>Longest preview image side in pixels; bigger maps are downsampled (DD-019, up to 1000×1000).</summary>
    public const int MaxPixels = 320;

    /// <summary>Result of a map generation for the preview; <see cref="Map"/> is null when the id has no valid map.
    /// <see cref="Starts"/> are the start harbours (ship spawn points) in start index order as fractions of the map
    /// size (0..1), so views can mark them in player colours without regenerating the image.</summary>
    public sealed record Result(string Id, MapDefinition? Map, byte[] Rgba, int Width, int Height, int Rivers, IReadOnlyList<Vector2> Starts)
    {
        public static Result Empty(string id) => new(id, null, [], 0, 0, 0, []);
    }

    /// <summary>Generates (or fetches) the map and renders the preview pixels (terrain only), downsampled to at most
    /// <see cref="MaxPixels"/> per side.</summary>
    public static Result Build(ContentDatabase content, string id)
    {
        var m = content.FindMap(id);
        if (m is null) return Result.Empty(id);
        var tiles = content.GetTileMap(m.Id);
        var f = Math.Max(1, (Math.Max(m.Width, m.Height) + MaxPixels - 1) / MaxPixels);
        var (w, h) = ((m.Width + f - 1) / f, (m.Height + f - 1) / f);
        var rgba = new byte[w * h * 4];
        for (var py = 0; py < h; py++)
        for (var px = 0; px < w; px++)
        {
            var (x, y) = (Math.Min(px * f + f / 2, m.Width - 1), Math.Min(py * f + f / 2, m.Height - 1));
            Put(rgba, py * w + px, Minimap.TerrainColor(tiles.GetTerrain(x, y), x, y));
        }
        var starts = m.StartPositions.OrderBy(s => s.Index)
            .Select(s => new Vector2((s.ShipSpawn.X + 0.5f) / m.Width, (s.ShipSpawn.Y + 0.5f) / m.Height))
            .ToList();
        var rivers = 0;
        for (var i = 0; i < tiles.TileCount; i++)
            if (tiles.GetTerrain(i) == TerrainType.River) rivers++;
        return new Result(id, m, rgba, w, h, rivers, starts);
    }

    /// <summary>Main thread: the preview image as a texture, or null without a map.</summary>
    public static ImageTexture? ToTexture(Result r) =>
        r.Map is null ? null : ImageTexture.CreateFromImage(Image.CreateFromData(r.Width, r.Height, false, Image.Format.Rgba8, r.Rgba));

    private static void Put(byte[] buffer, int index, Color c)
    {
        var o = index * 4;
        buffer[o] = (byte)Math.Clamp(MathF.Round(c.R * 255f), 0f, 255f);
        buffer[o + 1] = (byte)Math.Clamp(MathF.Round(c.G * 255f), 0f, 255f);
        buffer[o + 2] = (byte)Math.Clamp(MathF.Round(c.B * 255f), 0f, 255f);
        buffer[o + 3] = 255;
    }
}

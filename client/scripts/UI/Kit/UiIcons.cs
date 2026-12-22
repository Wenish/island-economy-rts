using Godot;
using IslandEconomyRTS.Client.Core;

namespace IslandEconomyRTS.Client.UI.Kit;

/// <summary>Goods icons (<c>assets/icons/goods/icon_&lt;id&gt;.svg</c>, 64 px master, full colour) and UI icons
/// (<c>assets/icons/ui/ui_&lt;name&gt;.svg</c>, 24 px monoline, white strokes). The SVG sources are exported as is
/// (importer "keep", see tools/ui/clean_svg.py) and rasterised here at the exact physical pixel size, so icons stay
/// crisp at every UI scale. Textures are cached per (icon, size, tint).</summary>
public static class UiIcons
{
    private const string GoodsDir = "res://assets/icons/goods/icon_";
    private const string UiDir = "res://assets/icons/ui/ui_";
    private static readonly Dictionary<string, string?> Sources = new();
    private static readonly Dictionary<(string Path, int Px, uint Tint), Texture2D?> Cache = new();

    /// <summary>Physical pixels per UI pixel right now (UI scale incl. window stretch).</summary>
    public static float PixelRatio => Math.Max(0.5f, AppSettings.EffectiveUiScale);

    /// <summary>Goods icon for a resource id (e.g. "wood", "iron_ore"), <paramref name="size"/> UI px square.
    /// Returns null when the id has no icon; use <see cref="HasGoods"/> to check.</summary>
    public static Texture2D? Goods(string id, int size = 32) => Raster(GoodsDir + id + ".svg", 64, size, null);

    /// <summary>True when a goods icon exists for <paramref name="id"/>.</summary>
    public static bool HasGoods(string id) => Source(GoodsDir + id + ".svg") is not null;

    /// <summary>UI icon (e.g. "close", "chevronDown", "tier_settlers") at <paramref name="size"/> UI px, tinted with
    /// <paramref name="tint"/> (default <see cref="UiTokens.Text"/>). Tint is baked into the raster; for state
    /// changes on a live TextureRect prefer a white icon plus <c>SelfModulate</c>.</summary>
    public static Texture2D? Icon(string name, int size = 24, Color? tint = null) =>
        Raster(UiDir + name + ".svg", 24, size, tint ?? UiTokens.Text);

    /// <summary>True when a UI icon exists for <paramref name="name"/>.</summary>
    public static bool HasIcon(string name) => Source(UiDir + name + ".svg") is not null;

    /// <summary>Small glyphs the Penpot set does not export, drawn in the same 24 px monoline style:
    /// "more" (three dots, row menu), "check" (done), "chevronUp", "chevronLeft".</summary>
    private static readonly Dictionary<string, string> Builtin = new()
    {
        ["more"] = """<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24"><circle cx="6" cy="12" r="2" fill="#ffffff"/><circle cx="12" cy="12" r="2" fill="#ffffff"/><circle cx="18" cy="12" r="2" fill="#ffffff"/></svg>""",
        ["check"] = """<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24"><path d="M5 12.5l4.5 4.5L19 7.5" fill="none" stroke="#ffffff" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"/></svg>""",
        ["chevronUp"] = """<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24"><path d="M6 15l6-6 6 6" fill="none" stroke="#ffffff" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"/></svg>""",
        ["chevronLeft"] = """<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24"><path d="M15 6l-6 6 6 6" fill="none" stroke="#ffffff" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"/></svg>""",
    };

    /// <summary>Rasterises an inline SVG string (theme shapes such as the toggle and radio). <paramref name="width"/>
    /// is the UI px width the texture lays out at, <paramref name="designWidth"/> the SVG's own width. Cached by key.</summary>
    public static Texture2D? FromSvg(string key, string svg, int width, int designWidth)
    {
        Sources[key] = svg;
        return Raster(key, designWidth, width, null);
    }

    private static string? Source(string path)
    {
        if (Sources.TryGetValue(path, out var cached)) return cached;
        string? text = null;
        var builtin = path.StartsWith(UiDir, StringComparison.Ordinal) ? path[UiDir.Length..^4] : null;
        if (builtin is not null && Builtin.TryGetValue(builtin, out var inline)) text = inline;
        else if (Godot.FileAccess.FileExists(path)) text = Godot.FileAccess.GetFileAsString(path);
        Sources[path] = string.IsNullOrEmpty(text) ? null : text;
        return Sources[path];
    }

    private static Texture2D? Raster(string path, int designPx, int size, Color? tint)
    {
        var px = Math.Max(1, (int)Math.Ceiling(size * PixelRatio));
        var key = (path, px, tint?.ToRgba32() ?? 0u);
        if (Cache.TryGetValue(key, out var tex)) return tex;
        var svg = Source(path);
        if (svg is null)
        {
            if (!path.StartsWith("res://assets/icons/goods/", StringComparison.Ordinal)) GD.PushWarning($"UI icon missing: {path}");
            Cache[key] = null;
            return null;
        }
        if (tint is { } c) svg = svg.Replace("#ffffff", "#" + c.ToHtml(false)).Replace("#FFFFFF", "#" + c.ToHtml(false));
        var image = new Image();
        var err = image.LoadSvgFromString(svg, px / (float)designPx);
        if (err != Error.Ok)
        {
            GD.PushWarning($"SVG raster failed ({err}): {path}");
            Cache[key] = null;
            return null;
        }
        image.GenerateMipmaps();
        var it = ImageTexture.CreateFromImage(image);
        // Hi-res pixels, logical size: the texture lays out at `size` UI px but samples the dense raster.
        var ratio = px / (float)size;
        it.SetSizeOverride(new Vector2I(Math.Max(1, (int)Math.Round(image.GetWidth() / ratio)), Math.Max(1, (int)Math.Round(image.GetHeight() / ratio))));
        tex = it;
        Cache[key] = tex;
        return tex;
    }
}

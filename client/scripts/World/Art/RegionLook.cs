using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using TileMap = IslandEconomyRTS.Simulation.World.TileMap;

namespace IslandEconomyRTS.Client.World;

/// <summary>Regional colours of one map (DD-167), ready for the renderers: one mixed palette per island for the ground (shader globals
/// <c>region_*</c>), a wide gradient for the sea and tints for everything that grows or lies around. Light and camera never get to know them.</summary>
public sealed class RegionLook
{
    private static readonly ConditionalWeakTable<TileMap, RegionLook> Cache = new();

    public static RegionLook For(TileMap map) => Cache.GetValue(map, m => new RegionLook(m));

    /// <summary>Strength for comparisons, 1 = as in <see cref="RegionStyle"/>, 0 = default palette everywhere. <c>--regions</c> and the F8 panel.</summary>
    public static float Strength { get; private set; } = Core.LaunchOptions.Regions is { } wanted ? wanted / RegionStyle.MaxInfluence : 1f;

    /// <summary>Counts up when <see cref="Strength"/> changes, so renderers tint their plants again.</summary>
    public static int Version { get; private set; }

    /// <summary>Texels of the sea gradient in each direction. Must equal SEA_TEXELS in painterly.gdshaderinc.</summary>
    private const int SeaTexels = 128;

    private readonly TileMap _map;
    private readonly RegionWeights[] _weights;
    private readonly ImageTexture _rows, _sea;
    private ImageTexture? _palette;
    private Tint[] _tints = [];
    private int _mixed = -1;

    /// <summary>Factors on the tints of plants and loose stones of one island.</summary>
    private readonly record struct Tint(Color Crown, Color Fir, Color Herb, Color Stone);

    private RegionLook(TileMap map)
    {
        _map = map;
        _weights = new RegionWeights[map.Islands.Count + 1]; // 0 = no island, default palette
        for (var i = 0; i < map.Islands.Count; i++) _weights[i + 1] = RegionField.Island(map.Width, map.Height, map.IslandTileIndices(i));
        var (rows, w, h) = RegionField.Rows(map);
        _rows = Texture(w, h, Image.Format.R8, rows);
        _sea = Texture(SeaTexels, SeaTexels, Image.Format.Rgbah, SeaWeights());
    }

    private static ImageTexture Texture(int w, int h, Image.Format format, byte[] data)
    {
        using var image = Image.CreateFromData(w, h, false, format, data);
        return ImageTexture.CreateFromImage(image);
    }

    private static byte[] SeaWeights()
    {
        var data = new Half[SeaTexels * SeaTexels * 4];
        for (var y = 0; y < SeaTexels; y++)
        for (var x = 0; x < SeaTexels; x++)
        {
            var w = RegionField.Sea((x + 0.5f) / SeaTexels * 2f - 1f, (y + 0.5f) / SeaTexels * 2f - 1f);
            var i = (y * SeaTexels + x) * 4;
            (data[i], data[i + 1], data[i + 2], data[i + 3]) = ((Half)w.North, (Half)w.East, (Half)w.South, (Half)w.West);
        }
        return MemoryMarshal.AsBytes(data.AsSpan()).ToArray();
    }

    private void Mix()
    {
        if (_mixed == Version) return;
        _mixed = Version;
        var influence = RegionStyle.MaxInfluence * Strength;
        var colours = Enum.GetValues<RegionColour>();
        var data = new Half[colours.Length * _weights.Length * 4];
        _tints = new Tint[_weights.Length];
        for (var row = 0; row < _weights.Length; row++)
        {
            var w = _weights[row];
            foreach (var colour in colours)
            {
                var c = RegionStyle.Mix(p => p.Ground[(int)colour], w, influence * RegionStyle.ShareOf(colour)).SrgbToLinear();
                if (colour <= RegionColour.ForestFloor) c *= 1f + w.Tone * RegionStyle.ToneVariation * Strength;
                var i = (row * colours.Length + (int)colour) * 4;
                (data[i], data[i + 1], data[i + 2], data[i + 3]) = ((Half)c.R, (Half)c.G, (Half)c.B, Half.One);
            }
            Color Factor(Func<RegionPalette, Color> pick, float share)
            {
                var (now, own) = (RegionStyle.Mix(pick, w, influence * share), pick(RegionStyle.Default));
                return new Color(now.R / own.R, now.G / own.G, now.B / own.B);
            }
            _tints[row] = influence <= 0f ? new Tint(Colors.White, Colors.White, Colors.White, Colors.White) : new Tint(Factor(p => p.Crown, RegionStyle.FoliageShare), Factor(p => p.Fir, RegionStyle.FoliageShare),
                Factor(p => p.Herb, RegionStyle.GrassShare), Factor(p => p.Ground[(int)RegionColour.MountainRock], RegionStyle.RockShare));
        }
        _palette = Texture(colours.Length, _weights.Length, Image.Format.Rgbah, MemoryMarshal.AsBytes(data.AsSpan()).ToArray());
    }

    /// <summary>Plants and stones stand on an island or in the water around it, which belongs to the nearest one.</summary>
    private Tint At(int x, int y)
    {
        Mix();
        var island = _map.GetIslandIndex(_map.Index(x, y));
        if (island >= 0) return _tints[island + 1];
        for (var reach = 1; reach <= 3; reach++)
        for (var dy = -reach; dy <= reach; dy++)
        for (var dx = -reach; dx <= reach; dx++)
            if (_map.InBounds(x + dx, y + dy) && _map.GetIslandIndex(_map.Index(x + dx, y + dy)) is >= 0 and var near) return _tints[near + 1];
        return _tints[0];
    }

    public Color Crown(int x, int y) => At(x, y).Crown;
    public Color Fir(int x, int y) => At(x, y).Fir;
    public Color Herb(int x, int y) => At(x, y).Herb;
    public Color Stone(int x, int y) => At(x, y).Stone;

    /// <summary>Hands the colours of this map to the shaders.</summary>
    public void Publish()
    {
        Mix();
        Set("region_rows", _rows);
        Set("region_palette", _palette!);
        Set("region_sea", _sea);
        Set("region_sea_strength", RegionStyle.SeaInfluence * Strength);
        Set("region_on", Strength > 0f ? 1f : 0f);
    }

    /// <summary>Menus and previews show the default palette.</summary>
    public static void Clear()
    {
        Set("region_on", 0f);
        Set("region_sea_strength", 0f);
    }

    /// <summary>Another strength while the match runs (F8 panel).</summary>
    public void Show(float strength)
    {
        if (Mathf.IsEqualApprox(strength, Strength)) return;
        Strength = strength;
        Version++;
        Publish();
    }

    private static void Set(StringName name, Variant value) => RenderingServer.GlobalShaderParameterSet(name, value);
}

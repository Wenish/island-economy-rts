using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Sim;
using IslandEconomyRTS.Simulation.State;
using IslandEconomyRTS.Simulation.World;

namespace IslandEconomyRTS.Client.World;

/// <summary>Warm light around lived-in buildings at night (DD-117): one texture over the whole map that every world shader reads
/// (<c>lamp_light</c> in painterly.gdshaderinc). It costs one lookup per pixel for any number of buildings, real lamps would not.
/// Buildings are stamped into it when they are finished; the map is only touched while lamps burn.</summary>
public sealed class LightMap
{
    /// <summary>Texels per tile.</summary>
    private const int Fine = 2;
    private const double RefreshSeconds = 1.5;
    /// <summary>How far the light reaches beyond the walls, in tiles.</summary>
    private const float Reach = 2.1f;

    private readonly SimDriver _driver;
    private readonly int _width, _height;
    private readonly byte[] _light;
    private readonly Dictionary<int, (int X, int Y, int Rotation)> _lit = new();
    private readonly ImageTexture _texture;
    private double _wait;

    /// <summary>Buildings that give light (diagnostics).</summary>
    public int Count => _lit.Count;

    public LightMap(SimDriver driver)
    {
        _driver = driver;
        var map = driver.Sim.Map;
        (_width, _height) = (map.Width * Fine, map.Height * Fine);
        _light = new byte[_width * _height];
        using var image = ToImage();
        _texture = ImageTexture.CreateFromImage(image);
        RenderingServer.GlobalShaderParameterSet("air_lights", _texture);
        RenderingServer.GlobalShaderParameterSet("air_map_size", new Vector2(map.Width, map.Height));
    }

    private Image ToImage() => Image.CreateFromData(_width, _height, false, Image.Format.R8, _light);

    public void Update(double delta, bool burning)
    {
        if (!burning || (_wait -= delta) > 0) return;
        _wait = RefreshSeconds;
        var started = ClientProfile.Now();
        var buildings = _driver.Sim.State.Buildings;
        // A building that is gone or moved leaves a hole that only a new start can fill.
        var gone = false;
        foreach (var (id, at) in _lit)
            if (!buildings.TryGetValue(id, out var b) || b.IsRuin || at != Place(b)) { gone = true; break; }
        if (gone)
        {
            _lit.Clear();
            Array.Clear(_light);
        }
        var changed = gone;
        foreach (var b in buildings.Values)
        {
            if (b.Construction != ConstructionState.Completed || b.IsRuin || _lit.ContainsKey(b.Id)) continue;
            _lit[b.Id] = Place(b);
            changed |= Stamp(b);
        }
        if (!changed) return;
        using var image = ToImage();
        _texture.Update(image);
        ClientProfile.Add("light map", started);
    }

    private static (int, int, int) Place(BuildingState b) => (b.Origin.X, b.Origin.Y, b.Rotation);

    private bool Stamp(BuildingState b)
    {
        if (_driver.Sim.Content.FindBuilding(b.DefId) is not { } def) return false;
        var strength = AirStyle.LampLight(def);
        if (strength <= 0f) return false;
        var (w, h) = Footprint.RotatedSize(def.Footprint.Width, def.Footprint.Height, b.Rotation);
        // People and lanterns are at the door, so the light leans to the front.
        var front = Footprint.NormalizeRotation(b.Rotation) switch { 0 => new Vector2(0, 1), 1 => new Vector2(-1, 0), 2 => new Vector2(0, -1), _ => new Vector2(1, 0) };
        var centre = new Vector2(b.Origin.X + w / 2f, b.Origin.Y + h / 2f) + front * 0.35f;
        var (hx, hy) = (w / 2f - 0.45f, h / 2f - 0.45f);
        int x0 = Math.Max(0, (int)((centre.X - hx - Reach) * Fine)), x1 = Math.Min(_width - 1, (int)((centre.X + hx + Reach) * Fine));
        int y0 = Math.Max(0, (int)((centre.Y - hy - Reach) * Fine)), y1 = Math.Min(_height - 1, (int)((centre.Y + hy + Reach) * Fine));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var dx = Math.Max(0f, Math.Abs((x + 0.5f) / Fine - centre.X) - hx);
            var dy = Math.Max(0f, Math.Abs((y + 0.5f) / Fine - centre.Y) - hy);
            var near = 1f - MathF.Sqrt(dx * dx + dy * dy) / Reach;
            if (near <= 0f) continue;
            var i = y * _width + x;
            // Overlapping lights hardly add up: the lanes of a dense town stay darker than its doors and squares.
            var (here, there) = (strength * near * near, _light[i] / 255f);
            _light[i] = (byte)(255f * Math.Min(1f, Math.Max(here, there) + 0.15f * Math.Min(here, there)) + 0.5f);
        }
        return true;
    }
}

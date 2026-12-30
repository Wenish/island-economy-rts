using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Ships on show for the F8 panel (DD-126): one type or all of them in formation, with any load, colour and heading. They exist
/// only on this screen and never in the match, so no rule, save or other player sees them.</summary>
public sealed partial class ShipPreview : Node3D
{
    /// <summary>Formation of all types, by class in rows: small ones left, large ones right.</summary>
    private static readonly string[][] Rows =
    [
        ["ship_small_trading", "ship_large_trading"], ["ship_small_warship", "ship_large_warship"],
        ["ship_troop_transport", "ship_pirate", "ship_pirate_settler"],
    ];

    private readonly List<(ShipFigure Figure, Vector2 Place)> _ships = new();
    private readonly HullWaterRenderer _hullWater = new() { Name = "HullWaterRenderer" };
    private double _time;
    private float _sinking = -1f;

    /// <summary>Visual id of the ship on show, null = all.</summary>
    public string? Type { get; set; }
    public Vector2 Centre { get; private set; }
    public float Heading { get; set; } = 1.95f;
    public string Colour { get; set; } = "#3a6fd0";
    /// <summary>Shares from 0 to 1 of what each type can carry.</summary>
    public float Cargo { get; set; }
    public float Guns { get; set; }
    public float Troops { get; set; }
    /// <summary>Share of the health that is lost (DD-157).</summary>
    public float Damage { get; set; }
    public bool Moves { get; set; } = true;
    public bool Rigged { get; set; } = true;
    public bool Silhouette { get; set; }
    public Atmosphere? Air { get; init; }
    public ImpactRenderer? Impacts { get; init; }

    /// <summary>Bands of water around ships and where ships have left (tests).</summary>
    internal int WaterBands => _hullWater.Count;

    public override void _Ready() => AddChild(_hullWater);

    public int Count => _ships.Count;
    public IEnumerable<ShipFigure> Figures => _ships.Select(s => s.Figure);

    /// <summary>Places the chosen ships around a point of the sea.</summary>
    public void Display(Vector3 centre)
    {
        Centre = new Vector2(centre.X, centre.Z);
        Rebuild();
    }

    /// <summary>Applies a changed type, rig or outline; does nothing while no ship is on show.</summary>
    public void Refresh()
    {
        if (_ships.Count > 0) Rebuild();
    }

    public void Clear()
    {
        foreach (var (figure, _) in _ships) figure.QueueFree();
        _ships.Clear();
        _hullWater.Clear();
        _sinking = -1f;
    }

    public void Sink() => _sinking = 0f;

    /// <summary>A ball from the viewer's side strikes every ship on show.</summary>
    public void Hit()
    {
        foreach (var (figure, _) in _ships)
        {
            var side = GetViewport().GetCamera3D() is { } camera && (figure.GlobalTransform.AffineInverse() * camera.GlobalPosition).Z < 0f ? -1f : 1f;
            figure.Strike(Impacts, figure.Model.Hull.Middle, side, 0.6f, new Color(Colour));
        }
    }

    private void Rebuild()
    {
        Clear();
        var rows = Type is null ? Rows : [[Type]];
        ShipFigure.Silhouette = Silhouette;
        for (var r = 0; r < rows.Length; r++)
            for (var i = 0; i < rows[r].Length; i++)
            {
                var figure = new ShipFigure(rows[r][i], Rigged);
                AddChild(figure);
                _ships.Add((figure, new Vector2((i - (rows[r].Length - 1) / 2f) * 5.0f, (r - (rows.Length - 1) / 2f) * 4.6f)));
            }
        ShipFigure.Silhouette = false;
    }

    public override void _Process(double delta)
    {
        if (_ships.Count == 0) return;
        if (Moves) _time += delta;
        if (_sinking >= 0f && (_sinking += (float)delta / ShipFigure.SinkSeconds) > 1.2f) _sinking = -1f;
        var view = ShipRenderer.ViewAngle(this);
        // Rows across the screen, whichever way the camera looks.
        var (down, right) = (Vector2.FromAngle(view + Mathf.Pi), Vector2.FromAngle(view + Mathf.Pi / 2f));
        _hullWater.Begin(_time, (float)delta);
        for (var i = 0; i < _ships.Count; i++)
        {
            var (figure, place) = _ships[i];
            var at = Centre + right * place.X + down * place.Y;
            figure.SetOwner(Colour, false);
            figure.SetLoad(Cargo, Mathf.RoundToInt(Guns * figure.Model.Guns.Count * 2), Mathf.RoundToInt(Troops * figure.Model.Troops.Count));
            figure.SetDamage(_sinking < 0f ? Damage : 1f, i * 7 + 3, (float)delta, _sinking < 0.22f);
            figure.Pose(at, Heading, _time, Moves ? Air?.Air.Sea ?? 0f : 0f, i * 7 + 3);
            var left = _sinking < 0f ? 1f : 1f - Mathf.SmoothStep(0f, 0.5f, _sinking);
            _hullWater.Track(i * 7 + 3, figure.Model, at, Heading, true, left, rests: _sinking < 0f);
            if (_sinking >= 0f) figure.Sink(new Vector3(at.X, TerrainHeights.WaterLevel, at.Y), Heading, i % 2 == 0 ? 1f : -1f, Mathf.Min(_sinking, 1f));
            figure.TrimSails(Heading - view, (float)delta);
            if (_sinking < 0.45f) figure.Smoke(Impacts, (float)delta);
            figure.LightLantern(Air is { Air.Lamps: > 0.01f } && _sinking < 0f);
        }
        _hullWater.End();
    }
}

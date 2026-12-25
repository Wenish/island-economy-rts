using Godot;
using IslandEconomyRTS.Simulation;
using IslandEconomyRTS.Simulation.State;

namespace IslandEconomyRTS.Client.World;

/// <summary>DD-124: now and then the shepherd of a working sheep farm walks out to a woolly sheep, shears it and carries the wool home.
/// The sheep stands still for it, is thin afterwards and grows its wool back.</summary>
internal sealed partial class Herd
{
    internal enum ShepherdState { Home, Out, Shearing, Back }

    public const float ShearSeconds = 6f, WoolSeconds = 60f;
    private const float ShepherdPace = 0.95f;
    /// <summary>Distance between the middle of the sheep and the shepherd kneeling beside it.</summary>
    private const float Beside = 0.30f;

    private readonly List<Vector2> _walk = [];
    private Animal? _sheep;
    private float _rest;

    /// <summary>Only farms that sell wool have one, not the bast fields of the natives that look like them.</summary>
    public bool HasShepherd { get; }
    public ShepherdState Shepherd { get; private set; }
    public Vector2 ShepherdAt { get; private set; }
    /// <summary>Seconds of the current shearing.</summary>
    public float Shorn { get; private set; }
    public bool CarriesWool { get; private set; }
    /// <summary>From the shepherd to the sheep he shears.</summary>
    public Vector2 ToSheep => _sheep is { } sheep && sheep.At.DistanceTo(ShepherdAt) > 0.01f ? (sheep.At - ShepherdAt).Normalized() : Vector2.Down;

    private void AdvanceShepherd(float dt)
    {
        foreach (var a in Animals)
            if (a.Wool < 1f && !(a == _sheep && Shepherd == ShepherdState.Shearing)) a.Wool = Math.Min(1f, a.Wool + dt / WoolSeconds);
        if (!HasShepherd) return;
        if (Shepherd is ShepherdState.Out or ShepherdState.Shearing && (!_open || !Waits(_sheep))) CallHome();
        switch (Shepherd)
        {
            case ShepherdState.Home:
                if (!_open || (_rest -= dt) > 0f) return;
                if (!SetOut()) _rest = 5f;
                break;
            case ShepherdState.Out:
                if (Stride(dt)) return;
                (Shepherd, Shorn) = (ShepherdState.Shearing, 0f);
                break;
            case ShepherdState.Shearing:
                Shorn += dt;
                _sheep!.Wool = Math.Min(_sheep.Wool, 1f - Shorn / ShearSeconds);
                if (Shorn < ShearSeconds) return;
                (_sheep.Wool, CarriesWool) = (0f, true);
                CallHome();
                break;
            case ShepherdState.Back:
                if (Stride(dt)) return;
                (Shepherd, CarriesWool, _rest) = (ShepherdState.Home, false, Next(40f, 80f));
                break;
        }
    }

    private bool Waits(Animal? a) => a is { Leaving: false, Pose: not Pose.Walk } && Animals.Contains(a) && OnPasture(a.At);

    /// <summary>Off to a sheep that stands around in its full wool; false if there is none in reach.</summary>
    private bool SetOut()
    {
        var candidates = Animals.FindAll(a => a is { Yard: false, Young: false, Leaving: false, Wool: >= 1f, Pose: not Pose.Walk } && OnPasture(a.At));
        if (candidates.Count == 0) return false;
        var sheep = candidates[_random.Next(candidates.Count)];
        WayFromHome(TileAt(sheep.At), _walk);
        if (_walk.Count == 0) return false;
        // Kneels at the flank he comes to first.
        var flank = new Vector2(Mathf.Cos(sheep.Yaw), -Mathf.Sin(sheep.Yaw)) * Beside;
        var from = _walk.Count > 1 ? _walk[^2] : _walk[0];
        if (from.DistanceSquaredTo(sheep.At - flank) < from.DistanceSquaredTo(sheep.At + flank)) flank = -flank;
        if (!OnPasture(sheep.At + flank)) flank = -flank;
        if (!OnPasture(sheep.At + flank)) return false;
        ShepherdAt = _walk[0];
        _walk.RemoveAt(0);
        // Not through the sheep: the last tile centre is where it stands.
        if (_walk.Count > 0) _walk.RemoveAt(_walk.Count - 1);
        _walk.Add(sheep.At + flank);
        Shorten(ShepherdAt, _walk);
        (_sheep, sheep.Held, Shepherd) = (sheep, true, ShepherdState.Out);
        return true;
    }

    /// <summary>Way from the edge of the farm to a tile of the pasture. The yard belongs to the building, nobody walks in there.</summary>
    private void WayFromHome(int tile, List<Vector2> way)
    {
        way.Clear();
        WayHome(tile, way);
        // The first point inside is only kept where it lies at the wall itself.
        while (way.Count > 1 && Inside(way[^1]) && Inside(way[^2])) way.RemoveAt(way.Count - 1);
        if (way.Count > 1 && Inside(way[^1]) && !OnPasture(way[^2])) way.RemoveAt(way.Count - 1);
        way.Reverse();
    }

    private bool Inside(Vector2 p) => p.X >= _origin.X && p.Y >= _origin.Y && p.X <= _origin.X + _w && p.Y <= _origin.Y + _h;

    private void CallHome()
    {
        if (_sheep is { } sheep) sheep.Held = false;
        _sheep = null;
        Shepherd = ShepherdState.Back;
        if (!OnPasture(ShepherdAt)) return; // still at the wall, or cut off: see CheckShepherd
        WayFromHome(TileAt(ShepherdAt), _walk);
        _walk.Reverse();
        Shorten(ShepherdAt, _walk);
    }

    /// <summary>After something was built: finds another way, or is gone where there is none.</summary>
    private void CheckShepherd()
    {
        if (Shepherd == ShepherdState.Home) return;
        if (OnPasture(ShepherdAt))
        {
            var from = ShepherdAt;
            var clear = true;
            foreach (var p in _walk)
            {
                clear &= !OnPasture(p) || Straight(from, p);
                from = p;
            }
            if (!clear || Shepherd == ShepherdState.Back) CallHome();
            return;
        }
        if (_sheep is { } sheep) sheep.Held = false;
        _sheep = null;
        _walk.Clear();
        (Shepherd, CarriesWool, _rest) = (ShepherdState.Home, false, Next(20f, 40f));
    }

    /// <summary>Goes on; false when he has arrived.</summary>
    private bool Stride(float dt)
    {
        var reach = ShepherdPace * dt;
        while (_walk.Count > 0)
        {
            var left = ShepherdAt.DistanceTo(_walk[0]);
            if (left > reach)
            {
                ShepherdAt += (_walk[0] - ShepherdAt) / left * reach;
                return true;
            }
            ShepherdAt = _walk[0];
            reach -= left;
            _walk.RemoveAt(0);
        }
        return false;
    }
}

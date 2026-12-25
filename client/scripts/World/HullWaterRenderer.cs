using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Water around the hulls (DD-128): a dark edge that moves with every ship, foam seam and rings where a ship rests. Seam and
/// rings belong to the water: when the ship turns or leaves they stay behind and dissolve. One MultiMesh per ship type with
/// <see cref="ShipModels.Model.Skirt"/>, level on the sea while the ship rolls. In every frame: <see cref="Begin"/>, <see cref="Track"/>
/// for every ship, <see cref="End"/>. The weather is up to the shader. Foam behind sailing ships: <see cref="WakeRenderer"/>.</summary>
public sealed partial class HullWaterRenderer : Node3D
{
    /// <summary>Lift above the sea, just below the wakes.</summary>
    private const float Lift = 0.008f;
    /// <summary>A ship that moves (tiles) or turns (radians) further has left its rings.</summary>
    private const float Slack = 0.015f;
    /// <summary>Seconds of game time that a ship lies still before new rings begin, until they are at full strength, and until rings
    /// that were left behind are gone.</summary>
    private const float Settle = 0.5f, Grow = 2.2f, Dissolve = 1.8f;
    /// <summary>Larger than any map: ships out of view are not drawn in the first place.</summary>
    private static readonly Aabb Everywhere = new(new Vector3(-4096, -4, -4096), new Vector3(8192, 8, 8192));

    /// <summary>Numbers per instance.</summary>
    private const int Stride = 16;

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        /// <summary>All instances as the engine keeps them: three rows of the transform, then the custom data. Written in one go, which
        /// costs far less than two calls per ship.</summary>
        public float[] Data = [];
        public int Bands;
    }

    /// <summary>Rings in the water: where the ship lay when they began, and how strong they are.</summary>
    private readonly record struct Rings(ShipModels.Model Model, Vector2 At, float Heading, int Id, float Strength);

    private sealed class Berth
    {
        public Rings Rings;
        public float Still;
        public bool Seen, Visible;
    }

    private readonly Dictionary<Mesh, Batch> _batches = new();
    private readonly Dictionary<int, Berth> _ships = new();
    private readonly List<Rings> _left = new();
    private readonly List<int> _gone = new();
    private double _time;
    private float _gameDelta;

    /// <summary>Bands of water in this frame: ships in view and rings that were left behind (tests).</summary>
    internal int Count { get; private set; }

    /// <param name="time">Clock of the bobbing.</param>
    /// <param name="gameDelta">Elapsed game time, 0 while paused.</param>
    public void Begin(double time, float gameDelta)
    {
        (_time, _gameDelta, Count) = (time, gameDelta, 0);
        foreach (var batch in _batches.Values) batch.Bands = 0;
        foreach (var ship in _ships.Values) ship.Seen = false;
    }

    /// <summary>Displayed pose of a ship in this frame, also of one out of view.</summary>
    /// <param name="contact">Strength of the dark edge.</param>
    /// <param name="rests">False for a ship that sails or goes down: it makes no rings even if it stays in its place. A ship that
    /// already rests when it is first seen (loaded game) has them at once.</param>
    public void Track(int id, ShipModels.Model model, Vector2 at, float heading, bool visible, float contact = 1f, bool rests = true)
    {
        if (!_ships.TryGetValue(id, out var ship)) _ships[id] = ship = new Berth { Rings = new Rings(model, at, heading, id, rests ? 1f : 0f) };
        (ship.Seen, ship.Visible) = (true, visible);
        if (!rests || at.DistanceTo(ship.Rings.At) > Slack || Mathf.Abs(Mathf.AngleDifference(ship.Rings.Heading, heading)) > Slack)
        {
            Leave(ship);
            (ship.Rings, ship.Still) = (new Rings(model, at, heading, id, 0f), 0f);
        }
        else
        {
            ship.Still += _gameDelta;
            if (ship.Still > Settle) ship.Rings = ship.Rings with { Strength = Mathf.Min(1f, ship.Rings.Strength + _gameDelta / Grow) };
        }
        if (visible) Add(ship.Rings with { At = at, Heading = heading }, contact);
    }

    public void End()
    {
        // Ships that are gone (sold, sunk) leave their rings as well.
        _gone.Clear();
        foreach (var (id, ship) in _ships)
            if (!ship.Seen) _gone.Add(id);
        foreach (var id in _gone)
        {
            Leave(_ships[id]);
            _ships.Remove(id);
        }
        var kept = 0;
        for (var i = 0; i < _left.Count; i++)
        {
            var next = _left[i] with { Strength = _left[i].Strength - _gameDelta / Dissolve };
            if (next.Strength <= 0f) continue;
            Add(next, 0f);
            _left[kept++] = next;
        }
        _left.RemoveRange(kept, _left.Count - kept);
        Write();
    }

    /// <summary>Forgets all ships and rings at once.</summary>
    public void Clear()
    {
        _ships.Clear();
        _left.Clear();
        Begin(_time, 0f);
        Write();
    }

    private void Leave(Berth ship)
    {
        if (ship.Visible && ship.Rings.Strength > 0.05f) _left.Add(ship.Rings);
    }

    private void Add(in Rings rings, float contact)
    {
        if (contact <= 0f && rings.Strength <= 0f) return;
        var model = rings.Model;
        if (!_batches.TryGetValue(model.Skirt, out var batch))
        {
            var node = NatureRenderer.NewMultiMesh($"HullWater_{_batches.Count}", model.Skirt);
            node.MaterialOverride = Materials.HullWater;
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.CustomAabb = Everywhere;
            AddChild(node);
            _batches[model.Skirt] = batch = new Batch { Mesh = node.Multimesh };
        }
        // A ring leaves the hull when it is at its lowest.
        var turns = (float)Mathf.PosMod(ShipFigure.Bobbing(model, _time, rings.Id) / Math.Tau + 0.25, 1.0);
        if ((batch.Bands + 1) * Stride > batch.Data.Length) Array.Resize(ref batch.Data, Math.Max(8, batch.Bands * 2) * Stride);
        var (cos, sin) = (Mathf.Cos(rings.Heading), Mathf.Sin(rings.Heading));
        ReadOnlySpan<float> band =
        [
            cos, 0f, -sin, rings.At.X,
            0f, 1f, 0f, TerrainHeights.WaterLevel + Lift,
            sin, 0f, cos, rings.At.Y,
            turns, rings.Strength, contact, TerrainHeights.Hash01(rings.Id, 5, 23),
        ];
        band.CopyTo(batch.Data.AsSpan(batch.Bands++ * Stride));
        Count++;
    }

    private void Write()
    {
        foreach (var batch in _batches.Values)
        {
            var (mesh, room) = (batch.Mesh, batch.Data.Length / Stride);
            if (mesh.InstanceCount != room) mesh.InstanceCount = room;
            if (batch.Bands > 0) RenderingServer.MultimeshSetBuffer(mesh.GetRid(), batch.Data);
            if (mesh.VisibleInstanceCount != batch.Bands) mesh.VisibleInstanceCount = batch.Bands;
        }
    }
}

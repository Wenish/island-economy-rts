using Godot;

namespace IslandEconomyRTS.Client.World;

/// <summary>Wakes of all ships in one mesh (one draw call). Every ship drops samples along its path: two bow waves that run
/// outwards from where the bow was, and churned water where the stern was. So the track bends with every turn and a swinging
/// stern draws its arc. Ages run on game time: a paused match keeps its wakes. Presentation only.</summary>
public sealed partial class WakeRenderer : Node3D
{
    /// <summary>Seconds of game time until the foam is gone.</summary>
    private const float Life = 3.0f;
    /// <summary>Way of bow or stern between two samples, in tiles.</summary>
    private const float Spacing = 0.20f;
    /// <summary>A longer way in one frame is a jump (loaded game, correction), not a voyage.</summary>
    private const float JumpDistance = 3f;
    /// <summary>Speed (tiles per second) with full foam.</summary>
    private const float FullSpeed = 2.6f;
    /// <summary>Lift above the sea.</summary>
    private const float Lift = 0.012f;
    /// <summary>Beyond this camera zoom every second sample is enough: a step is then shorter than five pixels.</summary>
    private const float CoarseZoom = 44f;
    /// <summary>Strips per wake: two bow waves, the churned water and the stirred water between the bow waves (drawn first).</summary>
    private const int Strips = 4, Port = 0, Starboard = 1, Churn = 2, Between = 3;

    private readonly record struct Sample(Vector2 Bow, Vector2 Stern, Vector2 Right, float Born, float Drift, float Port, float Starboard, float Churn, int Serial);

    private sealed class Trail
    {
        public readonly List<Sample> Samples = new();
        public Sample Head;
        public float Length, Beam;
        public int Serial;
        public bool Started;
    }

    private readonly Dictionary<int, Trail> _trails = new();
    private readonly List<int> _gone = new();
    private readonly List<Sample> _line = new();
    private readonly ArrayMesh _mesh = new();
    private readonly Godot.Collections.Array _arrays = new();
    private Vector3[] _vertices = [];
    private Vector2[] _uv = [], _uv2 = [];
    private int[] _indices = [];
    private int _vertexCount, _indexCount, _lastIndexCount;
    private float _clock;

    public override void _Ready()
    {
        _arrays.Resize((int)Mesh.ArrayType.Max);
        AddChild(new MeshInstance3D { Name = "Wakes", Mesh = _mesh, MaterialOverride = Materials.Wake, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>Starts a frame; <paramref name="gameDelta"/> = elapsed game time (0 while paused).</summary>
    public void Advance(float gameDelta) => _clock += gameDelta;

    /// <summary>Pose of a ship in this frame. <paramref name="turn"/> = radians per second of game time, positive towards
    /// starboard (+Z for a ship that heads to +X).</summary>
    public void Track(int shipId, Vector2 at, float heading, float length, float beam, float speed, float turn)
    {
        if (!_trails.TryGetValue(shipId, out var trail)) _trails[shipId] = trail = new Trail();
        trail.Length = length;
        trail.Beam = beam;
        var ahead = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
        var right = new Vector2(-ahead.Y, ahead.X);
        var way = Mathf.Clamp(speed / FullSpeed, 0f, 1f);
        // The outer side of a turn pushes more water, and the stern skids through it.
        var push = Mathf.Clamp(turn * 0.45f, -1f, 1f) * Mathf.Min(1f, speed * 1.5f);
        var head = new Sample(at + ahead * (length * 0.44f), at - ahead * (length * 0.40f), right, _clock, 0.05f + 0.36f * speed,
            Mathf.Clamp(way + Mathf.Max(0f, push), 0f, 1f), Mathf.Clamp(way + Mathf.Max(0f, -push), 0f, 1f),
            Mathf.Clamp(way + Mathf.Abs(push) * 0.8f, 0f, 1f), trail.Serial);
        if (trail.Started && head.Bow.DistanceTo(trail.Head.Bow) > JumpDistance)
        {
            trail.Samples.Clear();
            trail.Started = false;
        }
        trail.Head = head;
        var last = trail.Samples.Count > 0 ? trail.Samples[^1] : default;
        if (!trail.Started || trail.Samples.Count == 0 || head.Bow.DistanceTo(last.Bow) >= Spacing || head.Stern.DistanceTo(last.Stern) >= Spacing)
        {
            trail.Started = true;
            // A resting ship keeps its last sample fresh, so a new voyage does not start with an old one.
            trail.Samples.Add(head);
            trail.Serial++;
        }
        else if (trail.Samples.Count == 1) trail.Samples[0] = last with { Born = _clock };
        var expired = 0;
        while (expired < trail.Samples.Count && _clock - trail.Samples[expired].Born > Life) expired++;
        if (expired > 0) trail.Samples.RemoveRange(0, expired);
    }

    /// <summary>Forgets ships that are gone.</summary>
    public void Forget(Func<int, bool> exists)
    {
        _gone.Clear();
        foreach (var id in _trails.Keys)
            if (!exists(id)) _gone.Add(id);
        foreach (var id in _gone) _trails.Remove(id);
    }

    /// <summary>Builds the mesh of all wakes in view.</summary>
    public void Build()
    {
        _vertexCount = _indexCount = 0;
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var from = camera.GlobalPosition;
        var look = -camera.GlobalBasis.Z;
        var centre = from + look * ((TerrainHeights.WaterLevel - from.Y) / Mathf.Min(look.Y, -0.01f));
        var view = GetViewport().GetVisibleRect().Size;
        var radius = camera.Size * (0.65f + 0.5f * view.X / Mathf.Max(view.Y, 1f)) + FullSpeed * Life;
        var coarse = ViewDetail.Zoom > CoarseZoom;
        if (camera is Input.PhotoCamera photo) (centre, radius) = (photo.Focus, 160f);
        foreach (var trail in _trails.Values)
        {
            if (trail.Samples.Count < 2 || trail.Head.Bow.DistanceTo(new Vector2(centre.X, centre.Z)) > radius) continue;
            _line.Clear();
            for (var i = 0; i < trail.Samples.Count; i++)
                if (!coarse || (trail.Samples[i].Serial & 1) == 0) _line.Add(trail.Samples[i]);
            _line.Add(trail.Head);
            if (_line.Count < 2) continue;
            for (var strip = Strips - 1; strip >= 0; strip--) AddStrip(trail.Beam / 0.34f, strip);
        }
        if (_indexCount == 0 && _lastIndexCount == 0) return;
        _mesh.ClearSurfaces();
        // Unused indices collapse into one point, so the arrays keep their size.
        if (_lastIndexCount > _indexCount) Array.Clear(_indices, _indexCount, _lastIndexCount - _indexCount);
        _lastIndexCount = _indexCount;
        if (_indexCount == 0) return;
        _arrays[(int)Mesh.ArrayType.Vertex] = _vertices;
        _arrays[(int)Mesh.ArrayType.TexUV] = _uv;
        _arrays[(int)Mesh.ArrayType.TexUV2] = _uv2;
        _arrays[(int)Mesh.ArrayType.Index] = _indices;
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
    }

    /// <param name="length">Measure of the foam: length of a ship of common proportions with this beam.</param>
    private void AddStrip(float length, int strip)
    {
        Reserve(_line.Count * 2, _line.Count * 6);
        var normal = _line[^1].Right;
        for (var i = 0; i < _line.Count; i++)
        {
            var sample = _line[i];
            var age = Mathf.Clamp((_clock - sample.Born) / Life, 0f, 1f);
            var along = Point(_line[Math.Min(i + 1, _line.Count - 1)], length, strip) - Point(_line[Math.Max(i - 1, 0)], length, strip);
            if (along.LengthSquared() > 1e-5f) normal = new Vector2(-along.Y, along.X).Normalized();
            var width = strip == Churn ? length * (0.10f + 0.16f * age) : length * (0.040f + 0.070f * age);
            var strength = strip switch { Port => sample.Port, Starboard => sample.Starboard, _ => sample.Churn };
            if (strip == Between) strength *= Unfolded(i, length);
            var at = Point(sample, length, strip);
            for (var side = -1; side <= 1; side += 2)
            {
                var p = strip == Between ? Point(sample, length, side < 0 ? Port : Starboard) : at + normal * (width * side);
                _vertices[_vertexCount] = new Vector3(p.X, TerrainHeights.WaterLevel + Lift, p.Y);
                _uv[_vertexCount] = new Vector2(side, age);
                _uv2[_vertexCount++] = new Vector2(strength, strip switch { Churn => 1f, Between => 2f, _ => 0f });
            }
            if (i == 0) continue;
            var v = _vertexCount - 4;
            _indices[_indexCount++] = v;
            _indices[_indexCount++] = v + 1;
            _indices[_indexCount++] = v + 2;
            _indices[_indexCount++] = v + 1;
            _indices[_indexCount++] = v + 3;
            _indices[_indexCount++] = v + 2;
        }
    }

    /// <summary>1 on a straight track, 0 where the inner bow wave runs backwards in a tight bend: the water between the bow
    /// waves would overlap itself there.</summary>
    private float Unfolded(int i, float length)
    {
        var (before, after) = (_line[Math.Max(i - 1, 0)], _line[Math.Min(i + 1, _line.Count - 1)]);
        var ahead = new Vector2(_line[i].Right.Y, -_line[i].Right.X);
        var way = Math.Max(before.Bow.DistanceTo(after.Bow), 0.001f);
        var port = (Point(after, length, Port) - Point(before, length, Port)).Dot(ahead);
        var starboard = (Point(after, length, Starboard) - Point(before, length, Starboard)).Dot(ahead);
        return Mathf.SmoothStep(0.25f, 0.75f, Mathf.Min(port, starboard) / way);
    }

    /// <summary>Where the foam of a sample is now: bow waves run outwards and slow down, churned water stays.</summary>
    private Vector2 Point(in Sample sample, float length, int strip)
    {
        if (strip is Churn or Between) return sample.Stern;
        const float slowing = 2.0f;
        var run = sample.Drift * slowing * (1f - Mathf.Exp(-(_clock - sample.Born) / slowing));
        return sample.Bow + sample.Right * ((strip == Port ? -1f : 1f) * (length * 0.04f + run));
    }

    private void Reserve(int vertices, int indices)
    {
        if (_vertexCount + vertices > _vertices.Length)
        {
            var size = Math.Max(512, (_vertexCount + vertices) * 2);
            Array.Resize(ref _vertices, size);
            Array.Resize(ref _uv, size);
            Array.Resize(ref _uv2, size);
        }
        if (_indexCount + indices > _indices.Length) Array.Resize(ref _indices, Math.Max(1536, (_indexCount + indices) * 2));
    }
}

using Godot;
using IslandEconomyRTS.Client.Core;
using IslandEconomyRTS.Client.Input;

namespace IslandEconomyRTS.Client.World;

/// <summary>What weather adds to the picture (DD-117): the pass for fog and clouds, strokes of rain and lightning. Hidden while there is
/// nothing to show, so clear weather costs nothing. Child of <see cref="Atmosphere"/>.</summary>
public sealed partial class WeatherEffects : Node3D
{
    private const int FullRain = 3600, MediumRain = 2400, SimpleRain = 1250;
    /// <summary>Seconds of real time between two lightnings. Rare and soft on purpose, for people who are sensitive to flashes.</summary>
    private const float MinPause = 8f, MaxPause = 22f, FlashSeconds = 0.75f;
    /// <summary>Falling strokes over a moving picture make people sick, so they grow faint while the camera moves. Speeds in heights of the
    /// picture per second (panning with the keys is about 1.1), then what is left at full speed and the seconds to fade and to return.</summary>
    private const float SlowCamera = 0.15f, FastCamera = 0.9f, MovingRain = 0.2f, ThinSeconds = 0.2f, ReturnSeconds = 0.9f;

    private readonly MeshInstance3D _air = new() { Name = "FogAndClouds" }, _rain = new() { Name = "Rain" }, _bolt = new() { Name = "Lightning", Visible = false };
    private ShaderMaterial _airMaterial = null!, _boltMaterial = null!, _rainMaterial = null!;
    private readonly RandomNumberGenerator _random = new() { Seed = 1602 };
    private float _pause = 4f, _since = float.MaxValue;
    private bool _simple;
    private int _strokes;
    private (Vector3, float) _heldAt;
    private (Vector3 Focus, float Yaw, float Zoom) _view;

    /// <summary>Brightness of the current lightning (0..1).</summary>
    public float Flash { get; private set; }

    /// <summary>Strength of the falling strokes: 1 while the camera rests, <see cref="MovingRain"/> while it moves fast.</summary>
    public float Calm { get; private set; } = 1f;

    /// <summary>Pictures: one lightning that stays.</summary>
    public bool Hold { get; set; }

    /// <summary>Camera of the photo mode (DD-170): lightning strikes far out, over the sea or the land behind.</summary>
    public PhotoCamera? Eye { get; set; }

    /// <summary>Direction of the last lightning, seen from the photo camera.</summary>
    public Vector3 BoltDirection { get; private set; } = Vector3.Forward;

    /// <summary>Lightnings so far (tests).</summary>
    public int Strikes { get; private set; }

    public override void _Ready()
    {
        _airMaterial = ArtStyle.NewMaterial("atmosphere");
        _airMaterial.SetShaderParameter("sea_level", ArtStyle.SeaLevel);
        _airMaterial.RenderPriority = Materials.AirPriority;
        _air.Mesh = new QuadMesh { Size = Vector2.One, Material = _airMaterial };
        _boltMaterial = ArtStyle.NewMaterial("lightning");
        _boltMaterial.SetShaderParameter("c_bolt", AirStyle.Bolt);
        _boltMaterial.RenderPriority = Materials.AirPriority;
        foreach (var node in new[] { _air, _rain, _bolt })
        {
            // The shaders place them around the camera.
            node.CustomAabb = new Aabb(Vector3.One * -5000f, Vector3.One * 10000f);
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            AddChild(node);
        }
        GraphicsSettings.Changed += ApplyQuality;
        ApplyQuality();
    }

    public override void _ExitTree() => GraphicsSettings.Changed -= ApplyQuality;

    private void ApplyQuality()
    {
        var level = GraphicsSettings.Options.Effects;
        var strokes = level switch { GraphicsLevel.Low => SimpleRain, GraphicsLevel.Medium => MediumRain, _ => FullRain };
        if (strokes == _strokes) return;
        _strokes = strokes;
        var simple = _simple = level == GraphicsLevel.Low;
        _airMaterial.SetShaderParameter("simple", simple);
        RenderingServer.GlobalShaderParameterSet("air_puddles", simple ? 0f : 1f);
        _rain.Mesh = Strokes(strokes);
    }

    private ArrayMesh Strokes(int count)
    {
        var (points, uv, seeds) = (new Vector3[count * 6], new Vector2[count * 6], new Vector2[count * 6]);
        ReadOnlySpan<Vector2> corners = [new(-1, -0.5f), new(1, -0.5f), new(1, 0.5f), new(-1, -0.5f), new(1, 0.5f), new(-1, 0.5f)];
        for (var i = 0; i < count; i++)
        for (var c = 0; c < 6; c++)
        {
            uv[i * 6 + c] = corners[c];
            // Rising first value: light rain shows the first strokes only.
            seeds[i * 6 + c] = new Vector2((i + 0.5f) / count, i * 0.618034f % 1f);
        }
        var mesh = Commit(points, uv, seeds);
        _rainMaterial = ArtStyle.NewMaterial("rain");
        _rainMaterial.RenderPriority = Materials.AirPriority;
        mesh.SurfaceSetMaterial(0, _rainMaterial);
        return mesh;
    }

    private static ArrayMesh Commit(Vector3[] points, Vector2[] uv, Vector2[]? uv2 = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        if (uv2 is not null) arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>Shows the weather of this moment; <paramref name="strike"/> asks for a lightning right now.</summary>
    public void Show(in AirState air, float delta, bool strike, Vector3 focus, float yaw, float zoom)
    {
        _air.Visible = Eye is not null || air.Fog > 0.004f || (air.Cloud > 0.004f && !_simple);
        if (_air.Visible)
        {
            _airMaterial.SetShaderParameter("fog", air.Fog);
            _airMaterial.SetShaderParameter("cloud", air.Cloud);
        }
        FollowCamera(delta, focus, yaw, zoom);
        _rain.Visible = air.Rain > 0.01f;
        if (_rain.Visible) _rainMaterial.SetShaderParameter("calm", Calm);

        _since += delta;
        if (air.Storm > 0.4f && (_pause -= delta) <= 0f) strike = true;
        if (Hold && (focus, zoom) != _heldAt)
        {
            _heldAt = (focus, zoom); // the camera moved between two pictures
            strike = true;
        }
        if (strike)
        {
            _pause = _random.RandfRange(MinPause, MaxPause);
            _since = 0f;
            Strikes++;
            BuildBolt(focus, yaw, zoom);
        }
        // One flash that dies down, with a faint afterglow: never a flicker.
        var t = Hold ? 0.12f : _since / FlashSeconds;
        Flash = t >= 1f ? 0f : Mathf.Min(t * 12f, 1f) * Mathf.Pow(1f - t, 2.2f);
        _bolt.Visible = Flash > 0.03f;
        if (_bolt.Visible) _boltMaterial.SetShaderParameter("glow", Mathf.Min(1f, Flash * 1.6f));
    }

    private void FollowCamera(float delta, Vector3 focus, float yaw, float zoom)
    {
        var before = _view;
        _view = (focus, yaw, zoom);
        if (delta <= 0f || before.Zoom <= 0f) return;
        // Turning and zooming move the edge of the picture, about half its size away from the middle.
        var way = focus.DistanceTo(before.Focus) / zoom + 0.6f * (Mathf.Abs(yaw - before.Yaw) + Mathf.Abs(Mathf.Log(zoom / before.Zoom)));
        if (way > 0.5f) way = 0f; // a jump (minimap, messages) is a new picture, not a movement
        var wanted = Mathf.Lerp(1f, MovingRain, Mathf.SmoothStep(SlowCamera, FastCamera, way / delta));
        Calm = Mathf.MoveToward(Calm, wanted, delta / (wanted < Calm ? ThinSeconds : ReturnSeconds));
    }

    /// <summary>A jagged stroke with a few branches behind the middle of the picture. Its size follows the zoom like the rain.</summary>
    private void BuildBolt(Vector3 focus, float yaw, float zoom)
    {
        var ahead = new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
        var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        var side = _random.Randf() < 0.5f ? -1f : 1f;
        var foot = focus + ahead * zoom * _random.RandfRange(0.05f, 0.45f) + right * zoom * side * _random.RandfRange(0.25f, 0.75f);
        foot.Y = ArtStyle.SeaLevel;
        if (Eye is { } eye)
        {
            var far = _random.RandfRange(420f, 620f);
            // Within the picture, but seldom in its middle. As high as a third of the picture.
            var aside = Mathf.DegToRad(eye.Lens * _random.RandfRange(0.15f, 0.62f)) * side;
            (ahead, right) = (ahead.Rotated(Vector3.Up, -aside), right.Rotated(Vector3.Up, -aside));
            foot = new Vector3(eye.Position.X, ArtStyle.SeaLevel, eye.Position.Z) + ahead * far;
            zoom = far * Mathf.Tan(Mathf.DegToRad(Mathf.Min(eye.Lens, 50f) * 0.5f)) * 1.15f;
            BoltDirection = (foot + Vector3.Up * zoom * 0.62f - eye.Position).Normalized();
        }
        var points = new List<Vector3>();
        var uv = new List<Vector2>();
        void Stroke(Vector3 from, Vector3 to, int steps, float width, bool branches)
        {
            var at = from;
            for (var i = 1; i <= steps; i++)
            {
                var next = from.Lerp(to, i / (float)steps);
                if (i < steps) next += right * zoom * _random.RandfRange(-0.028f, 0.028f) * (branches ? 1f : 0.6f);
                var half = right * width * Mathf.Lerp(1f, 0.55f, i / (float)steps);
                points.AddRange([at - half, at + half, next + half, at - half, next + half, next - half]);
                var glow = branches ? 1f : 0.6f;
                uv.AddRange([new(-1, glow), new(1, glow), new(1, glow), new(-1, glow), new(1, glow), new(-1, glow)]);
                if (branches && i > 2 && i < steps - 1 && _random.Randf() < 0.38f)
                    Stroke(next, next + right * zoom * _random.RandfRange(-0.13f, 0.13f) + Vector3.Down * zoom * _random.RandfRange(0.10f, 0.20f), 4, width * 0.55f, false);
                at = next;
            }
        }
        // It comes from above the picture, but stays in front of the camera.
        Stroke(foot + Vector3.Up * zoom * 0.70f + right * zoom * _random.RandfRange(-0.12f, 0.12f), foot, 13, zoom * 0.0085f, true);
        var mesh = Commit([.. points], [.. uv]);
        mesh.SurfaceSetMaterial(0, _boltMaterial);
        _bolt.Mesh = mesh;
    }
}

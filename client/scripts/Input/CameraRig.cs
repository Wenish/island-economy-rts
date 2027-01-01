using IslandEconomyRTS.Client.Core;
using Godot;

namespace IslandEconomyRTS.Client.Input;

/// <summary>Orthographic strategy camera at an isometric-style angle. WASD/arrows, edge scroll (toggle),
/// middle-drag pan, wheel zoom towards the cursor, Q/E 90° rotation, bounded to the map. Runs on real
/// frame time, independent of game speed and pause.</summary>
public sealed partial class CameraRig : Node3D
{
    private static float MinZoom => AppSettings.ZoomMin;
    private static float MaxZoom => AppSettings.ZoomMax;
    private const float Pitch = 52f;
    private const int EdgeMargin = 6;

    private Camera3D _camera = null!;
    private Vector3 _focus, _targetFocus;
    private float _yaw = 45f, _targetYaw = 45f;
    private float _zoom = 26f, _targetZoom = 26f;
    private Vector2 _boundsMin, _boundsMax;
    private bool _dragging;

    public Camera3D Camera => _camera;
    public bool EdgeScrollEnabled { get; set; } = true;

    /// <summary>True while the player drags a window: the map must not scroll when it reaches the screen edge.</summary>
    public bool HoldEdgeScroll { get; set; }
    public float PanSpeed { get; set; } = 1.1f;
    /// <summary>Camera of the photo mode while it is on (DD-170). This one rests meanwhile, and whoever asks for the view (weather, sounds)
    /// gets that of the photo camera.</summary>
    public PhotoCamera? Photo
    {
        get => _photo;
        set
        {
            _photo = value;
            _dragging = false;
            if (value is not null) return;
            _camera.MakeCurrent();
            UpdateCamera();
        }
    }
    private PhotoCamera? _photo;

    public Vector3 Focus => _photo?.Focus ?? _focus;

    /// <summary>Current (smoothed) view height in tiles.</summary>
    public float Zoom => _photo?.EquivalentZoom ?? _zoom;

    /// <summary>Current (smoothed) yaw in radians; the minimap turns with it (DD-023).</summary>
    public float YawRadians => _photo?.YawRadians ?? Mathf.DegToRad(_yaw);

    public override void _Ready()
    {
        _camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = _zoom,
            Near = 1f,
            Far = 600f,
            Current = true,
        };
        AddChild(_camera);
        UpdateCamera();
    }

    public void SetBounds(Vector2 min, Vector2 max)
    {
        _boundsMin = min;
        _boundsMax = max;
    }

    public void JumpTo(Vector3 focus, float? zoom = null)
    {
        _targetFocus = _focus = Clamp(new Vector3(focus.X, 0, focus.Z));
        if (zoom is { } z) _targetZoom = _zoom = Mathf.Clamp(z, MinZoom, MaxZoom);
        UpdateCamera();
    }

    public void FocusOn(Vector3 focus) => _targetFocus = Clamp(new Vector3(focus.X, 0, focus.Z));

    public void Rotate90(int dir) => _targetYaw += 90f * dir;

    private Vector3 Clamp(Vector3 p) =>
        new(Mathf.Clamp(p.X, _boundsMin.X, _boundsMax.X), 0, Mathf.Clamp(p.Z, _boundsMin.Y, _boundsMax.Y));

    /// <summary>Ground-plane directions for panning (camera forward/right projected on XZ).</summary>
    private (Vector3 Forward, Vector3 Right) PanAxes()
    {
        var yaw = Mathf.DegToRad(_yaw);
        var forward = new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
        var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        return (forward, right);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_photo is not null) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } when GetViewport().GuiGetHoveredControl() is not null:
                // Wheel over a UI panel (e.g. scrolled to the end of the build menu) must not zoom the camera.
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } wu:
                ZoomAt(wu.Position, 0.87f);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } wd:
                ZoomAt(wd.Position, 1.0f / 0.87f);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } mb:
                _dragging = mb.Pressed;
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseMotion mm when _dragging:
                var worldPerPixel = _zoom / GetViewport().GetVisibleRect().Size.Y;
                var (f, r) = PanAxes();
                var groundFactor = 1f / Mathf.Sin(Mathf.DegToRad(Pitch));
                _targetFocus = Clamp(_targetFocus - r * mm.Relative.X * worldPerPixel + f * mm.Relative.Y * worldPerPixel * groundFactor);
                _focus = _targetFocus;
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true, Echo: false } when e.IsActionPressed("cam_rotate_left"):
                Rotate90(-1);
                break;
            case InputEventKey { Pressed: true, Echo: false } when e.IsActionPressed("cam_rotate_right"):
                Rotate90(1);
                break;
        }
    }

    private void ZoomAt(Vector2 screen, float factor)
    {
        var before = GroundPoint(screen);
        var oldZoom = _targetZoom;
        _targetZoom = Mathf.Clamp(_targetZoom * Mathf.Pow(factor, AppSettings.CameraZoomSpeed), MinZoom, MaxZoom);
        if (before is { } p && oldZoom > 0)
        {
            // Keep the point under the cursor roughly fixed.
            var k = 1f - _targetZoom / oldZoom;
            _targetFocus = Clamp(_targetFocus + (new Vector3(p.X, 0, p.Z) - _targetFocus) * k);
        }
    }

    public override void _Process(double delta)
    {
        if (_photo is not null) return;
        _targetZoom = Mathf.Clamp(_targetZoom, MinZoom, MaxZoom);
        var dt = (float)delta;
        var move = Vector2.Zero;
        // Typing in a text field (route name, amounts) must not pan the camera.
        var typing = GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;
        if (!typing)
        {
            if (Godot.Input.IsActionPressed("cam_left")) move.X -= 1;
            if (Godot.Input.IsActionPressed("cam_right")) move.X += 1;
            if (Godot.Input.IsActionPressed("cam_forward")) move.Y += 1;
            if (Godot.Input.IsActionPressed("cam_back")) move.Y -= 1;
            if (Godot.Input.IsActionPressed("cam_zoom_in")) _targetZoom = Mathf.Clamp(_targetZoom * (1f - dt * 1.5f * AppSettings.CameraZoomSpeed), MinZoom, MaxZoom);
            if (Godot.Input.IsActionPressed("cam_zoom_out")) _targetZoom = Mathf.Clamp(_targetZoom * (1f + dt * 1.5f * AppSettings.CameraZoomSpeed), MinZoom, MaxZoom);
        }

        if (EdgeScrollEnabled && !HoldEdgeScroll && !_dragging && DisplayServer.WindowIsFocused())
        {
            var vp = GetViewport();
            var mouse = vp.GetMousePosition();
            var size = vp.GetVisibleRect().Size;
            if (mouse.X >= 0 && mouse.Y >= 0 && mouse.X <= size.X && mouse.Y <= size.Y)
            {
                if (mouse.X < EdgeMargin) move.X -= 1;
                else if (mouse.X > size.X - EdgeMargin) move.X += 1;
                if (mouse.Y < EdgeMargin) move.Y += 1;
                else if (mouse.Y > size.Y - EdgeMargin) move.Y -= 1;
            }
        }

        if (move != Vector2.Zero)
        {
            var (f, r) = PanAxes();
            var speed = PanSpeed * _zoom;
            _targetFocus = Clamp(_targetFocus + (r * move.X + f * move.Y).Normalized() * speed * dt);
        }

        var smooth = 1f - Mathf.Exp(-dt * 12f);
        _focus = _focus.Lerp(_targetFocus, smooth);
        _zoom = Mathf.Lerp(_zoom, _targetZoom, smooth);
        _yaw = Mathf.Lerp(_yaw, _targetYaw, 1f - Mathf.Exp(-dt * 10f * AppSettings.CameraRotateSpeed));
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        if (_camera is null || _photo is not null) return;
        var yaw = Mathf.DegToRad(_yaw);
        var pitch = Mathf.DegToRad(Pitch);
        var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        _camera.Size = _zoom;
        // Orthographic: the distance does not change the picture. Staying close keeps the shadow map sharp.
        var distance = _zoom * 0.62f + 14f;
        _camera.Far = distance + _zoom * 0.62f + 30f;
        World.WorldLight.FitShadows(_zoom, distance);
        _camera.GlobalPosition = _focus + dir * distance;
        _camera.LookAt(_focus, Vector3.Up);
    }

    /// <summary>Height field for <see cref="TerrainPoint"/> (set by GameRoot).</summary>
    public World.TerrainHeights? Heights { get; set; }

    /// <summary>First point where the screen ray hits the terrain surface (islands are raised above the water): marches
    /// the ray through the height field in small steps and refines the crossing by bisection. Falls back to the water
    /// plane when nothing is hit (open sea) and to the land plane without a height field.</summary>
    public Vector3? TerrainPoint(Vector2 screen)
    {
        if (_camera is null) return null;
        var camera = (Camera3D?)_photo ?? _camera;
        if (Heights is not { } h) return GroundPoint(screen);
        var from = camera.ProjectRayOrigin(screen);
        var dir = camera.ProjectRayNormal(screen);
        if (dir.Y > -1e-4f) return GroundPoint(screen, World.TerrainHeights.WaterLevel);
        var top = h.MaxHeight + 0.1f;
        var t0 = Mathf.Max(0, (top - from.Y) / dir.Y);
        var t1 = (World.TerrainHeights.WaterLevel - 0.01f - from.Y) / dir.Y;
        const float step = 0.2f;
        var prev = t0;
        for (var t = t0; t <= t1 + step; t += step)
        {
            var p = from + dir * Mathf.Min(t, t1);
            if (p.Y > h.SurfaceAt(p.X, p.Z)) { prev = t; continue; }
            float lo = prev, hi = Mathf.Min(t, t1);
            for (var i = 0; i < 8; i++)
            {
                var mid = (lo + hi) * 0.5f;
                var q = from + dir * mid;
                if (q.Y > h.SurfaceAt(q.X, q.Z)) lo = mid;
                else hi = mid;
            }
            var hit = from + dir * hi;
            return new Vector3(hit.X, h.SurfaceAt(hit.X, hit.Z), hit.Z);
        }
        return GroundPoint(screen, World.TerrainHeights.WaterLevel);
    }

    /// <summary>Intersection of the screen ray with the land plane (y = land level).</summary>
    public Vector3? GroundPoint(Vector2 screen, float planeY = World.TerrainHeights.LandLevel)
    {
        if (_camera is null) return null;
        var camera = (Camera3D?)_photo ?? _camera;
        var from = camera.ProjectRayOrigin(screen);
        var dir = camera.ProjectRayNormal(screen);
        if (Mathf.Abs(dir.Y) < 1e-5f) return null;
        var t = (planeY - from.Y) / dir.Y;
        return t < 0 ? null : from + dir * t;
    }
}

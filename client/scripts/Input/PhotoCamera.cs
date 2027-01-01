using Godot;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.Input;

/// <summary>Free camera with real perspective for the photo mode (DD-170). WASD flies where the camera looks, Q and E sink and rise, the right
/// mouse button looks around, the wheel sets the speed, + and - the lens. Runs on real time, independent of game speed and pause.</summary>
public sealed partial class PhotoCamera : Camera3D
{
    /// <summary>The camera stays this far above ground and water, below this height and this close to the map.</summary>
    private const float Clearance = 0.35f, Ceiling = 220f, Margin = 160f;
    public const float MinSpeed = 0.5f, MaxSpeed = 80f;
    private const float FastFactor = 4f, DegreesPerPixel = 0.16f;

    private readonly CameraRig _rig;
    private readonly Vector2 _map;
    private CameraPose _pose, _target;
    private bool _looking;

    /// <summary>Tiles per second.</summary>
    public float Speed { get; set; } = 8f;
    /// <summary>How long the camera glides on, 0 = stops at once.</summary>
    public float Glide { get; set; } = 0.35f;
    /// <summary>False while a path moves the camera.</summary>
    public bool Free { get; set; } = true;

    /// <summary>Where the camera is right now.</summary>
    public CameraPose Pose => _pose;

    public PhotoCamera(CameraRig rig, Vector2 map)
    {
        (_rig, _map) = (rig, map);
        (Name, Projection, Near, Far) = ("PhotoCamera", ProjectionType.Perspective, 0.1f, 9000f);
        SetCullMaskValue(BuildingRenderer.HealthBarLayer, false);
    }

    /// <summary>Jumps to a pose, without gliding.</summary>
    public void Show(CameraPose pose)
    {
        _pose = _target = Bounded(pose);
        Place();
    }

    /// <summary>The lens changes at once for the player, but glides like everything else.</summary>
    public float Lens
    {
        get => _target.Lens;
        set => _target = _target with { Lens = Mathf.Clamp(value, CameraPath.MinLens, CameraPath.MaxLens) };
    }

    public float Roll { get => _target.Roll; set => _target = _target with { Roll = value }; }

    private readonly CameraAttributesPractical _lensEffects = new();

    /// <summary>Distance that stays sharp, in tiles.</summary>
    public float FocusDistance { get; private set; } = 30f;
    /// <summary>Strength of the depth of field, 0 = everything is sharp.</summary>
    public float Blur { get; private set; }

    /// <summary>Depth of field (DD-170), only ever on this camera. The sharp range grows with the distance.</summary>
    public void Focused(float distance, float blur)
    {
        (FocusDistance, Blur) = (Mathf.Clamp(distance, 1f, 400f), Mathf.Clamp(blur, 0f, 1f));
        var on = Blur > 0.01f;
        Attributes = on ? _lensEffects : null;
        if (!on) return;
        (_lensEffects.DofBlurFarEnabled, _lensEffects.DofBlurNearEnabled, _lensEffects.DofBlurAmount) = (true, true, 0.16f * Blur);
        (_lensEffects.DofBlurFarDistance, _lensEffects.DofBlurFarTransition) = (FocusDistance * 1.25f, FocusDistance * 1.6f);
        (_lensEffects.DofBlurNearDistance, _lensEffects.DofBlurNearTransition) = (FocusDistance * 0.72f, FocusDistance * 0.5f);
    }

    /// <summary>A first view from the place the player was looking at: low over the land, with a strip of sky.</summary>
    public static CameraPose FirstView(Vector3 focus, float yawRadians, float zoom)
    {
        var away = Mathf.Clamp(zoom * 1.15f, 14f, 60f);
        return new CameraPose(focus.X + Mathf.Sin(yawRadians) * away, Mathf.Clamp(zoom * 0.34f, 5f, 20f), focus.Z + Mathf.Cos(yawRadians) * away, Mathf.RadToDeg(yawRadians), -11f);
    }

    /// <summary>Point on the ground the camera looks at, or one in the distance: stands in for the focus of the strategy camera.</summary>
    public Vector3 Focus
    {
        get
        {
            var ahead = -Basis.Z;
            var flat = new Vector3(ahead.X, 0, ahead.Z).Normalized();
            var reach = ahead.Y < -0.02f ? Mathf.Min(Position.Y / -ahead.Y * new Vector2(ahead.X, ahead.Z).Length(), FocusReach) : FocusReach;
            return new Vector3(Position.X, 0, Position.Z) + flat * reach;
        }
    }

    private const float FocusReach = 45f;

    /// <summary>Tiles over the height of the picture at the nearest ground in view, like the zoom of the strategy camera.</summary>
    public float EquivalentZoom
    {
        get
        {
            var lowest = Mathf.DegToRad(Mathf.Clamp(_pose.Lens * 0.5f - _pose.Pitch, 4f, 90f));
            return Mathf.Clamp(Mathf.Max(Position.Y, 1f) / Mathf.Sin(lowest) * 2f * Mathf.Tan(Mathf.DegToRad(_pose.Lens * 0.5f)), 6f, 120f);
        }
    }

    public float YawRadians => Mathf.DegToRad(_pose.Yaw);

    public override void _Process(double delta)
    {
        if (!Current) return;
        var dt = (float)delta;
        if (Free) Fly(dt);
        var keep = Glide <= 0.01f || !Free ? 0f : Mathf.Exp(-dt * 3f / Glide);
        _pose = Blend(_target, _pose, keep);
        Place();
    }

    private void Fly(float dt)
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        var move = Vector3.Zero;
        if (Godot.Input.IsActionPressed("cam_left")) move.X -= 1;
        if (Godot.Input.IsActionPressed("cam_right")) move.X += 1;
        if (Godot.Input.IsActionPressed("cam_forward")) move.Z -= 1;
        if (Godot.Input.IsActionPressed("cam_back")) move.Z += 1;
        var rise = 0f;
        if (Godot.Input.IsActionPressed("cam_rotate_right")) rise += 1;
        if (Godot.Input.IsActionPressed("cam_rotate_left")) rise -= 1;
        if (Godot.Input.IsActionPressed("cam_zoom_in")) Lens *= 1f - dt * 0.6f;
        if (Godot.Input.IsActionPressed("cam_zoom_out")) Lens *= 1f + dt * 0.6f;
        if (move == Vector3.Zero && rise == 0f) return;
        // Forward stays level: whoever looks down on a town wants to glide over it, not into it.
        var way = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(_target.Yaw), 0)) * move;
        way.Y = rise;
        way = way.Normalized() * Speed * (Godot.Input.IsKeyPressed(Key.Shift) ? FastFactor : 1f) * dt;
        _target = Bounded(_target with { X = _target.X + way.X, Y = _target.Y + way.Y, Z = _target.Z + way.Z });
    }

    /// <summary>Mouse of the photo mode; true if it was used.</summary>
    public bool Mouse(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                Look(button.Pressed && Free);
                return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                Speed = Mathf.Clamp(Speed * (wheel.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1f / 1.2f), MinSpeed, MaxSpeed);
                return true;
            case InputEventMouseMotion motion when _looking:
                // A long lens turns more slowly, so the picture follows the hand equally fast.
                var turn = DegreesPerPixel * _target.Lens / 40f;
                _target = _target with { Yaw = _target.Yaw - motion.Relative.X * turn, Pitch = Mathf.Clamp(_target.Pitch - motion.Relative.Y * turn, -89f, 60f) };
                return true;
            default:
                return false;
        }
    }

    /// <summary>The pointer disappears while the player looks around.</summary>
    public void Look(bool on)
    {
        if (_looking == on) return;
        _looking = on;
        Godot.Input.MouseMode = on ? Godot.Input.MouseModeEnum.Captured : Godot.Input.MouseModeEnum.Visible;
    }

    private CameraPose Bounded(CameraPose p)
    {
        var (x, z) = (Mathf.Clamp(p.X, -Margin, _map.X + Margin), Mathf.Clamp(p.Z, -Margin, _map.Y + Margin));
        var ground = TerrainHeights.WaterLevel;
        if (_rig.Heights is { } h && x >= 0 && z >= 0 && x < _map.X && z < _map.Y) ground = Mathf.Max(ground, h.SurfaceAt(x, z));
        return p with { X = x, Z = z, Y = Mathf.Clamp(p.Y, ground + Clearance, Ceiling) };
    }

    private static CameraPose Blend(in CameraPose to, in CameraPose from, float keep) => keep <= 0f ? to : new(
        Mathf.Lerp(to.X, from.X, keep), Mathf.Lerp(to.Y, from.Y, keep), Mathf.Lerp(to.Z, from.Z, keep),
        Mathf.Lerp(to.Yaw, from.Yaw, keep), Mathf.Lerp(to.Pitch, from.Pitch, keep), Mathf.Lerp(to.Roll, from.Roll, keep), Mathf.Lerp(to.Lens, from.Lens, keep));

    private void Place()
    {
        Position = new Vector3(_pose.X, _pose.Y, _pose.Z);
        RotationDegrees = new Vector3(_pose.Pitch, _pose.Yaw, _pose.Roll);
        Fov = _pose.Lens;
        WorldLight.FitShadows(Position.Y);
    }

    public override void _ExitTree() => Look(false);
}

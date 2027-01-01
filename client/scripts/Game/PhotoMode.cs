using Godot;
using IslandEconomyRTS.Client.Input;
using IslandEconomyRTS.Client.UI.Kit;
using IslandEconomyRTS.Client.World;

namespace IslandEconomyRTS.Client.Game;

/// <summary>Photo mode (DD-170): F6 or the match menu swaps the strategy camera for a free one with perspective and shows the painted sky.
/// Nothing here sends a command. Time, weather and light are chosen for this view only, and everything is as before when it ends.
/// Added after <see cref="HiddenUi"/>, so it sees input first.</summary>
public sealed partial class PhotoMode : Node
{
    public const string ToggleAction = "photo_mode";

    private readonly GameRoot _game;
    private readonly HiddenUi _hidden;
    private readonly MatchControls _controls;
    private readonly TerrainRenderer _terrain;
    private readonly StringName[] _speedKeys;
    private Atmosphere.Choice _before;
    private bool _heldBefore;

    public bool Active => Camera is not null;
    public PhotoCamera? Camera { get; private set; }

    public PhotoMode(GameRoot game, HiddenUi hidden, MatchControls controls, TerrainRenderer terrain)
    {
        (_game, _hidden, _controls, _terrain) = (game, hidden, controls, terrain);
        _speedKeys = InputMap.GetActions().Where(a => a.ToString().StartsWith("speed_", StringComparison.Ordinal)).ToArray();
    }

    public void Enter()
    {
        if (Active || _controls.NeedsPlayer) return;
        var rig = _game.CameraRig;
        var (focus, yaw, zoom) = (rig.Focus, rig.YawRadians, rig.Zoom);
        if (!_hidden.EnterPhoto()) return;
        var map = _game.Driver.Sim.Map;
        Camera = new PhotoCamera(rig, new Vector2(map.Width, map.Height));
        AddChild(Camera);
        Camera.Show(PhotoCamera.FirstView(focus, yaw, zoom));
        Camera.MakeCurrent();
        rig.Photo = Camera;
        _terrain.ShowHorizon(true);
        (_before, _heldBefore) = (_game.Atmosphere.Chosen, _controls.Held);
        _game.Atmosphere.Eye = Camera;
    }

    public void Exit()
    {
        if (Camera is not { } camera) return;
        Camera = null;
        camera.Look(false);
        _game.CameraRig.Photo = null;
        _game.Atmosphere.Chosen = _before;
        _game.Atmosphere.Eye = null;
        _terrain.ShowHorizon(false);
        // An open menu holds the match by itself.
        if (!_controls.MenuOpen) _controls.Held = _heldBefore;
        camera.QueueFree();
        _hidden.Set(false);
    }

    public override void _Process(double delta)
    {
        if (Active && _hidden.NeedsPlayer) Exit();
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed(ToggleAction))
        {
            if (Active) Exit();
            else if (!_controls.MenuOpen && !(Godot.Input.IsMouseButtonPressed(MouseButton.Left) || Godot.Input.IsMouseButtonPressed(MouseButton.Right))) Enter();
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!Active || e is not InputEventKey key) return;
        // Somebody types the name of a path.
        if (GetViewport().GuiGetFocusOwner() is LineEdit edit)
        {
            if (!e.IsActionPressed("cancel")) return;
            edit.ReleaseFocus();
        }
        else if (e.IsActionPressed("cancel")) Exit();
        else if (_speedKeys.Any(a => e.IsAction(a))) return;
        // The camera asks for its keys by itself, every other key belongs to the hidden game.
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active || e is not InputEventMouse) return;
        Camera!.Mouse(e);
        GetViewport().SetInputAsHandled();
    }
}
